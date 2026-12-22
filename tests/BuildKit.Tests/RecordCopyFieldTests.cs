using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;

namespace BuildKit.Tests;

// A link in every field that is one FormID, of every record type xEdit defines (LinkFields.cs), copied into a plugin with
// another master order. The donor lists A.esm and B.esm, the new plugin B.esm and A.esm, so a link to B's record is 01xxxxxx in
// one and 00xxxxxx in the other. Each field gets a record of its own, because a link that Mutagen lists is renumbered
// everywhere in its record and would hide a missed one. The donors are put together from bytes, so a field that Mutagen
// doesn't have, or a record type that it can't write empty, is there as another tool would store it.
// No field is left out in silence: a copy that stops must be on the lists below with its reason, one that stops being a stop
// fails the test too, and the run prints what it covered.
public class RecordCopyFieldTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // ---- what can't be copied, with a part of the message it stops with ----

    // Mutagen has no class for these record types, so a donor's record of one isn't found.
    static readonly HashSet<string> NoSuchType = ["ASTP", "DUAL", "INGR", "LVSP", "PLYR", "RELA", "SCRL", "TACT"];

    static readonly Dictionary<string, string> Stops = new()
    {
        // xEdit has a start scene's node here, and Mutagen none.
        ["SCEN ANAM TNAM UNAM CNAM"] = "Unexpected header type: UNAM",
        // Mutagen reads no components in these types, so it takes a component's field for the type's own of that name.
        ["INNR BGSPlanetContentManagerContentProperties_Component ZNAM UNAM"] = "out of the range",
        ["ZOOM BGSPlanetContentManagerContentProperties_Component ZNAM UNAM"] = "out of the range",
        ["ZOOM BGSPlanetContentManagerContentProperties_Component ZNAM NAM2"] = "out of the range",
        ["ZOOM BGSPlanetContentManagerContentProperties_Component ZNAM NAM5"] = "out of the range",
        ["ZOOM BGSPlanetContentManagerContentProperties_Component ZNAM NAM6"] = "out of the range",
        ["ZOOM BGSPlanetContentManagerContentProperties_Component ZNAM NAM7"] = "out of the range",
    };

    // The same, where only a copy that goes through Mutagen's write stops (one that is changed, or made as a new record).
    static readonly HashSet<string> StopsInMutagensWrite =
    [
        "AAMD BGSWorldSpaceOverlay_Component SNAM BNAM", "ASPC BGSWorldSpaceOverlay_Component SNAM BNAM", "RSPJ BGSWorldSpaceOverlay_Component SNAM BNAM",
        "CAMS TESImageSpaceModifiableForm_Component MNAM", "LCTN TESImageSpaceModifiableForm_Component MNAM", "LTEX TESImageSpaceModifiableForm_Component MNAM",
        "SPEL TESImageSpaceModifiableForm_Component MNAM", "WATR TESImageSpaceModifiableForm_Component MNAM",
        "OTFT BGSAddToInventoryOnDestroy_Component INAM", "PMFT BGSAddToInventoryOnDestroy_Component INAM",
        "IRES BGSPlanetContentManagerContentProperties_Component ZNAM NAM2", "WATR BGSPlanetContentManagerContentProperties_Component ZNAM UNAM",
    ];

    static string? TypeStop(string type, string mode) =>
        mode == "new" && (Placed.Contains(type) || type is "CELL" or "WRLD") ? "can't be copied as new records"
        : type == "NAVM" ? "Unknown major record type"
        : NoSuchType.Contains(type) ? "isn't in Donor.esm" : null;

    static string? FieldStop(string name, string mode) =>
        Stops.TryGetValue(name, out var reason) ? reason : mode != "override" && StopsInMutagensWrite.Contains(name) ? "" : null;

    // The types that have no FormID by xEdit's definitions.
    static readonly string[] WithoutLinks = ["DLVW", "EYES", "GMST", "GPOG", "IMAD", "MOVT", "NOCM", "PSDC", "PTST", "TDED"];

    [Theory]
    [InlineData("override")]
    [InlineData("changed")]   // the builder changes the copy too, so it is compared with Mutagen's write
    [InlineData("new")]
    public void EveryLinkFieldFollowsTheMastersOrder(string mode)
    {
        var (trials, structures, without) = Read();
        Assert.Equal(WithoutLinks, without);
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        // One copy for each type, and one for each field that is expected to stop. A type that stops as a whole needs only one.
        var batches = trials.GroupBy(t => t.Type).SelectMany(g => TypeStop(g.Key, mode) != null ? [[g.First()]]
            : g.Where(t => FieldStop(t.Name, mode) != null).Select(t => new List<Trial> { t }).Append(g.Where(t => FieldStop(t.Name, mode) == null).ToList())).Where(b => b.Count > 0).ToList();
        var outcomes = batches.AsParallel().SelectMany(b => b.Zip(Copy(masters.Path, version, b, mode))).ToList();
        var wrong = outcomes.Where(o => (TypeStop(o.First.Type, mode) ?? FieldStop(o.First.Name, mode)) is { } stop ? o.Second?.StartsWith("stopped") != true || !o.Second.Contains(stop) : o.Second != null)
            .Select(o => $"{o.First.Name}: {o.Second ?? "copied right, but it is on the list of stops"}").ToList();
        var copied = outcomes.Count(o => o.Second == null);
        output.WriteLine($"{mode}: {copied} of {trials.Count} fields followed the masters, {trials.Count - copied} can't be copied (named above); {structures.Count} fields that hold a FormID among other values are not covered here");
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join("\n", wrong)}");
    }

    // ALLA is a record in a camera action, and an alias number in others.
    [Fact]
    public void AliasNumberOfASceneActionStays()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var action = Written(Action(6, "ALLA=05000000 REPL:4 HNAM:4 VCLR:4"));
        Assert.Equal("wrong: 05000000", Assert.Single(Copy(masters.Path, version, [new Trial("SCEN", "alias", action, action.FindIndex(s => s.Sig == "ALLA"))], "override")));
    }

    const uint Target = 0x01000800, FirstRecord = 0x01000900, Parent = 0x01000801, Topic = 0x01000802;

    /// <summary>A record to copy: the subrecords after its EditorID, and which of them is the link.</summary>
    internal sealed record Trial(string Type, string Name, List<(string Sig, byte[] Data)> Subrecords, int Link);

    // ---- the table ----

    sealed record Node(string Sig, char Mark, int Size, List<Node>? Members);

    static List<Node> Parse(string text, Dictionary<string, string> shared)
    {
        var at = 0;
        List<Node> Members()
        {
            var list = new List<Node>();
            while (at < text.Length && text[at] != ')')
            {
                if (text[at] == ' ') { at++; continue; }
                if (text[at] == '(') { at++; list.Add(new Node("", ' ', 0, Members())); at++; continue; }
                var end = text.IndexOfAny([' ', ')'], at);
                var word = text[at..(end < 0 ? text.Length : end)];
                at += word.Length;
                if (word == "+components") { list.Add(new Node(word, '+', 0, null)); continue; }
                if (word[0] == '+') { list.AddRange(Parse(shared[word], shared)); continue; }
                list.Add(new Node(word[..4], word.Length > 4 && word[4] is '@' or '#' ? word[4] : ' ', word.Contains(':') ? int.Parse(word[(word.IndexOf(':') + 1)..]) : word.Contains('@') ? 4 : 0, null));
            }
            return list;
        }
        return Members();
    }

    static Node First(Node n) => n.Members == null ? n : First(n.Members[0]);

    static readonly string Race = $"DAT2:221 {string.Join(" ", Enumerable.Repeat("NAME:1", 64))} RBPC:256";

    // What a record must have before Mutagen can read or write it, in the table's notation, with = before given bytes.
    static readonly Dictionary<string, string> Always = new()
    {
        ["AOPS"] = "ANAM:44",
        ["CLFM"] = "CNAM:4 FNAM:4",
        ["INNR"] = "UNAM:4",
        ["NOTE"] = "DNAM=01",
        ["NPC_"] = "ACBS:16 AIDT:7 DNAM:8",
        ["OMOD"] = "DATA=0000000000000000000006000000204E4F4E45000000000000000000000000000000",   // for no kind of item
        ["PACK"] = "PKDT:12 PSDT:12 PKCU:12 XNAM:1",
        ["PROJ"] = "PROD:114",
        ["RACE"] = Race,
    };

    // A scene action: its type decides which subrecords can follow the ones that every action has.
    static string Action(int type, string rest) => $"ANAM={type:X2}00 NAM0:1 ALID:4 INAM:4 FNAM:4 SNAM:4 ENAM:4 {rest} ANAM";

    // The fields that Mutagen reads only among others than the first of their group, with all of them.
    static readonly Dictionary<string, string> Among = new()
    {
        ["TMLM ISIZ ITXT TNAM"] = "ISIZ=01000000 ITXT:1 ISTX:1 ISET=0100000000000000 ITID:2 TNAM@",   // a menu
        ["TMLM ISIZ ITXT BNAM"] = "ISIZ=01000000 ITXT:1 ISTX:1 ISET=0500000000000000 ITID:2 BNAM@",   // a data slate
        // Three groups of a race start with these two markers; the head parts are in the last.
        ["RACE MNAM INDX HEAD"] = Race + " MNAM BSTT:1 FNAM BSTT:1 PTOP:4 NTOP:4 MNAM INDX:4 HEAD@",
        ["RACE MNAM BNAM"] = Race + " MNAM BSTT:1 FNAM BSTT:1 PTOP:4 NTOP:4 MNAM BNAM@",
        ["RACE MNAM FNAM INDX HEAD"] = Race + " MNAM BSTT:1 FNAM BSTT:1 PTOP:4 NTOP:4 MNAM FNAM INDX:4 HEAD@",
        ["RACE MNAM FNAM BNAM"] = Race + " MNAM BSTT:1 FNAM BSTT:1 PTOP:4 NTOP:4 MNAM FNAM BNAM@",
        ["PACK ANAM STSC"] = "PKDT:12 PSDT:12 PKCU=010000000000000000000000 ANAM=5363656E6500 STSC@ UNAM:1 XNAM:1",
        ["SCEN ANAM DATA"] = Action(0, "DATA@ DMAX:4 DMIN:4"),
        ["SCEN ANAM DATA VENC"] = Action(0, "DATA:4 DMAX:4 DMIN:4 VENC@"),
        ["SCEN ANAM PNAM"] = Action(1, "PNAM@"),
        ["SCEN ANAM WED0 ESCE"] = Action(3, "DTGT:4 ESCE@ ESCS:4"),
        ["SCEN ANAM WED0 ESCE ESCS"] = Action(3, "DTGT:4 ESCE:4 ESCS@"),
        ["SCEN ANAM WED0 ESCE PPST"] = Action(3, "DTGT:4 ESCE:4 PPST@"),
        ["SCEN ANAM WED0 ESCE PNST"] = Action(3, "DTGT:4 ESCE:4 PNST@"),
        ["SCEN ANAM WED0 ESCE PASP"] = Action(3, "DTGT:4 ESCE:4 PASP@"),
        ["SCEN ANAM LCEP"] = Action(4, "LCEP@ INTT:2 CITC:4"),
        ["SCEN ANAM LCEP STSC"] = Action(4, "STSC@ INTT:2 CITC:4"),
        ["SCEN ANAM DNAM REPL"] = Action(6, "ALLA:4 REPL@ HNAM:4 VCLR:4"),
        ["SCEN ANAM CNAM"] = Action(7, "CNAM@ ALLA:4"),
        ["SCEN ANAM CNAM ALLA"] = Action(7, "ALLA@ REPL:4 HNAM:4 VCLR:4"),
        ["SCEN ANAM CNAM REPL"] = Action(7, "ALLA:4 REPL@ HNAM:4 VCLR:4"),
        ["SCEN ANAM REPL"] = Action(8, "REPL@ HNAM:4 VCLR:4"),
        ["SCEN ANAM REPL BIPL"] = Action(8, "REPL:4 HNAM:4 VCLR:4 BIPL@"),
        ["SCEN ANAM BNAM"] = Action(9, "BNAM@ VCLR:4"),
        ["SCEN ANAM BNAM VCLR"] = Action(9, "BNAM:4 VCLR@"),
        ["SCEN ANAM BNAM FLMV"] = Action(9, "BNAM:4 VCLR:4 FLMV@"),
        ["SCEN ANAM BNAM FLAV"] = Action(9, "BNAM:4 VCLR:4 FLMV:4 FLAV@"),
        ["SCEN ANAM BNAM ATAC"] = Action(9, "BNAM:4 VCLR:4 FLMV:4 FLAV:4 ATAC@"),
        ["SCEN ANAM TNAM UNAM CNAM"] = Action(2, "SNAM:4 TNAM:4 UNAM:4 LNAM:4 CNAM@"),
    };

    static byte[] Bytes(string word) => word.Length == 4 ? [] : word[4] switch
    {
        '=' => Convert.FromHexString(word[5..]),
        ':' => new byte[int.Parse(word[5..])],
        _ => BitConverter.GetBytes(Target),   // @
    };

    static List<(string Sig, byte[] Data)> Written(string text) => text.Split(' ').Select(w => (w[..4], Bytes(w))).ToList();

    // The subrecords that end a group, without which Mutagen doesn't read it to its end.
    static readonly HashSet<string> Ends = ["ALED", "BFCE", "PRKF", "PRRF"];

    static IEnumerable<(List<Node> Before, Node Field, List<Node> After)> Fields(List<Node> members, bool group)
    {
        foreach (var (m, i) in members.Select((m, i) => (m, i)))
        {
            List<Node> before = group && i > 0 ? [First(members[0])] : [], after = group && m != members[^1] && Ends.Contains(members[^1].Sig) ? [members[^1]] : [];
            if (m.Members == null) yield return (before, m, after);
            else foreach (var f in Fields(m.Members, true)) yield return ([.. before, .. f.Before], f.Field, [.. f.After, .. after]);
        }
    }

    internal static (List<Trial> Trials, List<string> Structures, List<string> Without) Read()
    {
        var lines = LinkFields.Table.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        var shared = lines.Where(l => l[0] == '+').ToDictionary(l => l[..l.IndexOf(' ')], l => l[(l.IndexOf(' ') + 1)..]);
        var components = lines.Where(l => l.StartsWith("component ")).Select(l => l.Split(' ', 3)).Select(p => (Class: p[1], Members: Parse(p[2], shared))).ToList();
        var trials = new List<Trial>();
        List<string> structures = [], without = [];
        var link = BitConverter.GetBytes(Target);
        foreach (var line in lines.Where(l => l[0] != '+' && !l.StartsWith("component ")))
        {
            var type = line[..4];
            if (!line.AsSpan().ContainsAny('@', '#', '+')) { without.Add(type); continue; }
            var seen = new HashSet<string>();
            void Add(string start, (List<Node> Before, Node Field, List<Node> After) f, byte[]? component)
            {
                var name = $"{type} {start}{string.Concat(f.Before.Select(b => b.Sig + " "))}{f.Field.Sig}";
                if (f.Field.Mark == ' ' || !seen.Add(name)) return;
                if (f.Field.Mark == '#') { structures.Add(name); return; }
                List<(string, byte[])> subs = component == null ? [] : [("BFCB", component)];
                subs.AddRange(f.Before.Select(b => (b.Sig, new byte[b.Size])));
                var at = subs.Count;
                subs.Add((f.Field.Sig, link));
                subs.AddRange(f.After.Select(b => (b.Sig, new byte[b.Size])));
                if (component != null) subs.Add(("BFCE", []));
                if (Among.TryGetValue(name, out var all)) (subs, at) = (Written(all), all.Split(' ').ToList().FindIndex(w => w.EndsWith('@')));
                else if (Always.TryGetValue(type, out var needed))
                {
                    var before = Written(needed);
                    subs = [.. before, .. subs];
                    at += before.Count;
                }
                trials.Add(new Trial(type, name, subs, at));
            }
            foreach (var f in Fields(Parse(line[5..], shared), false))
                if (f.Field.Mark != '+') Add("", f, null);
                else foreach (var (name, members) in components)
                        foreach (var c in Fields(members, members.Count > 1)) Add(name + " ", c, Encoding.ASCII.GetBytes(name + "\0"));
        }
        return (trials, structures, without);
    }

    // ---- the donor ----

    static byte[] GroupHeader(byte[] label, int type) => [.. "GRUP"u8, 0, 0, 0, 0, .. label, .. BitConverter.GetBytes(type), 0, 0, 0, 0, 0, 0, 0, 0];

    static RawGroup Group(byte[] label, int type, params IEnumerable<IRawItem> items)
    {
        var g = new RawGroup(GroupHeader(label, type));
        g.Items.AddRange(items);
        return g;
    }

    static RawRecord Record(string type, uint formId, ushort version, IEnumerable<(string, byte[])> subrecords)
    {
        byte[] header = [.. Encoding.ASCII.GetBytes(type), 0, 0, 0, 0, 0, 0, 0, 0, .. BitConverter.GetBytes(formId), 0, 0, 0, 0, .. BitConverter.GetBytes(version), 0, 0];
        return new RawRecord(type, formId, 0, header).WithSubrecords(subrecords);
    }

    static (string, byte[]) EditorId(string id) => ("EDID", Encoding.ASCII.GetBytes(id + "\0"));

    static readonly HashSet<string> Placed = ["ACHR", "REFR", "PARW", "PBAR", "PBEA", "PCON", "PFLA", "PGRE", "PHZD", "PMIS", "NAVM"], OfQuests = ["DIAL", "DLBR", "SCEN", "INFO"];

    static RawGroup Top(string type, ushort version, List<RawRecord> records)
    {
        byte[] Label(uint id) => BitConverter.GetBytes(id);
        RawGroup Cells(params IEnumerable<IRawItem> items) => Group("CELL"u8.ToArray(), 0, Group(Label(0), 2, Group(Label(0), 3, items)));
        (string, byte[]) interior = ("DATA", [1, 0]);
        if (type == "CELL") return Cells(records);
        if (Placed.Contains(type)) return Cells(Record("CELL", Parent, version, [EditorId("Parent"), interior]), Group(Label(Parent), 6, Group(Label(Parent), 9, records)));
        if (!OfQuests.Contains(type)) return Group(Encoding.ASCII.GetBytes(type), 0, records);
        IEnumerable<IRawItem> children = type != "INFO" ? records : [Record("DIAL", Topic, version, [EditorId("Topic")]), Group(Label(Topic), 7, records)];
        return Group("QUST"u8.ToArray(), 0, Record("QUST", Parent, version, [EditorId("Parent")]), Group(Label(Parent), 10, children));
    }

    // ---- the copy ----

    /// <summary>The folder with the masters: A.esm, and B.esm with the record that every link goes to.</summary>
    internal static ushort Masters(string dir)
    {
        foreach (var name in new[] { "A.esm", "B.esm" })
        {
            var m = Plugin.New(name, PluginStyle.Full, "test", name);
            m.Keywords.AddNew("Target" + name[0]);
            using var game = new GameData(dir);
            PluginWriter.Write(m, dir, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(dir))
        {
            foreach (var name in new[] { "A.esm", "B.esm" }) game.Open(name);
            PluginWriter.Write(Plugin.New("Empty.esm", PluginStyle.Full, "test", "donor"), dir, game,
                new WriteOptions { GapCheck = false, Masters = [ModKey.FromFileName("A.esm"), ModKey.FromFileName("B.esm")] });
        }
        return RawPlugin.Read(Path.Combine(dir, "B.esm")).Records().Single().FormVersion;
    }

    /// <summary>What became of each trial's link: null when it is right, else what is wrong or why the copy stopped.</summary>
    internal static List<string?> Copy(string masters, ushort version, List<Trial> trials, string mode)
    {
        try { return CopyAll(masters, version, trials, mode); }
        catch (Exception e)
        {
            if (trials.Count == 1) return [$"stopped: {e.GetType().Name}: {e.Message.Split('\n')[0].TrimEnd('\r')}"];
            var half = trials.Count / 2;
            return [.. Copy(masters, version, trials[..half], mode), .. Copy(masters, version, trials[half..], mode)];
        }
    }

    static List<string?> CopyAll(string masters, ushort version, List<Trial> trials, string mode)
    {
        using var temp = new TempDir();
        foreach (var name in new[] { "A.esm", "B.esm" }) File.Copy(Path.Combine(masters, name), Path.Combine(temp.Path, name));
        var type = trials[0].Type;
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        var donor = RawPlugin.Read(Path.Combine(masters, "Empty.esm"));
        donor.Groups.Add(Top(type, version, trials.Select((t, i) => Record(type, FirstRecord + (uint)i, version, [EditorId("Record" + i), .. t.Subrecords])).ToList()));
        donor.Write(donorPath);

        ModKey am = ModKey.FromFileName("A.esm"), bm = ModKey.FromFileName("B.esm");
        FormKey Key(uint stored) => new(bm, stored & 0xFFFFFF);
        List<CopyRecord> list = [];
        FormKey? parent = null;
        if (Placed.Contains(type) || OfQuests.Contains(type))
        {
            parent = Key(Parent);
            list.Add(new CopyRecord(Key(Parent), Placed.Contains(type) ? "CELL" : "QUST", "Parent", IsParent: true));
            if (type == "INFO") { list.Add(new CopyRecord(Key(Topic), "DIAL", "Topic", parent, IsParent: true)); parent = Key(Topic); }
        }
        list.AddRange(trials.Select((_, i) => new CopyRecord(Key(FirstRecord + (uint)i), type, "Record" + i, type == "NAVM" ? null : parent)));

        using var game = new GameData(temp.Path);
        game.Open("A.esm");
        game.Open("B.esm");
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        if (mode == "new") RecordCopy.AsNew(mod, game, donorPath, list.Select(r => (r, "New" + r.EditorId)).ToList());
        else
        {
            var plan = RecordCopy.Override(mod, game, donorPath, list);
            if (mode == "changed")
                foreach (var record in mod.EnumerateMajorRecords().Where(r => r.EditorID!.StartsWith("Record")).ToList())
                {
                    record.EditorID = "Changed" + record.EditorID;
                    plan.Declare(record.FormKey, "EDID");
                }
        }
        var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = [bm, am] });

        var copies = RawPlugin.Read(path).Records().Where(r => r.Type == type).Select(r => r.Subrecords()).ToDictionary(s => Encoding.ASCII.GetString(s[0].Data).TrimEnd('\0'));
        return trials.Select((t, i) =>
        {
            var copy = copies[mode switch { "new" => "New", "changed" => "Changed", _ => "" } + "Record" + i];
            if (!copy.Skip(1).Select(s => s.Sig).SequenceEqual(t.Subrecords.Select(s => s.Sig))) return $"other subrecords: {string.Join(" ", copy.Select(s => s.Sig))}";
            var link = copy[1 + t.Link].Data;
            return link.AsSpan().SequenceEqual(BitConverter.GetBytes(Target & 0xFFFFFF)) ? null : $"wrong: {Convert.ToHexString(link)}";
        }).ToList();
    }
}

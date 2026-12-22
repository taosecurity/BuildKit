using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

// A changed copy of a record that Mutagen writes otherwise than the donor stores it (since 0.10.1). The donor's package has
// its data inputs stored 2, 0, 1, as many of the game's own packages have theirs in another order than by index, which is
// how Mutagen writes them. All plugins are made up and written by the tests.
public class RecordEditsTests
{
    static readonly ModKey Base = ModKey.FromFileName("Base.esm");
    static readonly CopyRecord Entry = new(new FormKey(Base, 0x800), "PACK", "BasePackage");

    internal static bool SameSubrecord((string Sig, byte[] Data) x, (string Sig, byte[] Data) y) => x.Sig == y.Sig && x.Data.SequenceEqual(y.Data);

    static List<(string Sig, byte[] Data)> Stored(string path) => RawPlugin.Read(path).Records().Single(r => r.Type == "PACK").Subrecords();

    /// <summary>The donor's package: one condition, and the inputs 0 (Bool false), 1 (sameTypes: Bool true, else Float 1.5)
    /// and 2 (Bool true), stored in the order 2, 0, 1.</summary>
    static string Donor(string dir, bool sameTypes)
    {
        using (var game = new GameData(dir))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            b.Packages.AddNew("BasePackage");
            b.Globals.AddNew("BaseGlobal");
            PluginWriter.Write(b, dir, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(dir);
        var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
        var p = data.Open("Base.esm").Packages.Single().DeepCopy();
        AddInputs(p, sameTypes);
        d.Packages.Add(p);
        var path = PluginWriter.Write(d, dir, data, Fixtures.NoGapCheck);
        StoreInputsMoved(path);
        return path;
    }

    internal static void AddInputs(Package p, bool sameTypes)
    {
        p.Conditions.Add(new ConditionFloat { Data = new GetStageDoneConditionData { SecondParameter = 10 }, ComparisonValue = 1 });
        p.Data[0] = new PackageDataBool { Data = false };
        p.Data[1] = sameTypes ? new PackageDataBool { Data = true } : new PackageDataFloat { Data = 1.5f };
        p.Data[2] = new PackageDataBool { Data = true };
    }

    /// <summary>Stores the inputs of the plugin's package in the order 2, 0, 1.</summary>
    internal static void StoreInputsMoved(string path)
    {
        var raw = RawPlugin.Read(path);
        var r = raw.Records().Single(x => x.Type == "PACK");
        var subs = r.Subrecords();
        // Three inputs of ANAM and CNAM each, then their three index numbers (UNAM).
        int first = subs.FindIndex(s => s.Sig == "ANAM"), index = subs.FindIndex(s => s.Sig == "UNAM");
        Assert.Equal(["ANAM", "CNAM", "ANAM", "CNAM", "ANAM", "CNAM"], subs.Skip(first).Take(6).Select(s => s.Sig));
        Assert.Equal([0, 1, 2], subs.Skip(index).Take(3).Select(s => (int)s.Data[0]));
        var moved = subs.ToList();
        for (var i = 0; i < 3; i++)
        {
            var from = (i + 2) % 3;
            (moved[first + 2 * i], moved[first + 2 * i + 1], moved[index + i]) = (subs[first + 2 * from], subs[first + 2 * from + 1], subs[index + from]);
        }
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(moved) });
        raw.Write(path);
    }

    static string Build(string dir, string donor, Action<Package> change, params string[] declare)
    {
        using var game = new GameData(dir);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var plan = RecordCopy.Override(mod, game, donor, [Entry]);
        change(mod.Packages.Single());
        foreach (var sig in declare) plan.Declare(Entry.FormKey, sig);
        return PluginWriter.Write(mod, Path.Combine(dir, "out"), game, Fixtures.NoGapCheck);
    }

    static string Stopped(string dir, string donor, Action<Package> change, params string[] declare) =>
        Assert.Throws<InvalidOperationException>(() => Build(dir, donor, change, declare)).Message;

    internal static void AddCondition(Package p) =>
        p.Conditions.Add(new ConditionFloat { Data = new GetStageDoneConditionData { SecondParameter = 20 }, ComparisonValue = 1 });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AChangeOutsideTheMovedPartKeepsTheDonorsOrder(bool sameTypes)
    {
        using var temp = new TempDir();
        var donor = Donor(temp.Path, sameTypes);
        var theirs = Stored(donor);
        var ours = Stored(Build(temp.Path, donor, AddCondition, "CTDA", "CITC"));
        // One more subrecord, right after the donor's condition; every other one is the donor's, in its order.
        var added = theirs.FindLastIndex(s => s.Sig == "CTDA") + 1;
        Assert.Equal(theirs.Count + 1, ours.Count);
        Assert.Equal("CTDA", ours[added].Sig);
        ours.RemoveAt(added);
        Assert.Equal(theirs, ours, SameSubrecord);
    }

    [Fact]
    public void AnUndeclaredChangeStillStops()
    {
        using var temp = new TempDir();
        var donor = Donor(temp.Path, sameTypes: false);
        Assert.Contains("(undeclared subrecord", Stopped(temp.Path, donor, AddCondition));
        Assert.Contains("CNAM #2 differs from Donor.esm's and isn't declared", Stopped(temp.Path, donor, p =>
        {
            AddCondition(p);
            ((PackageDataFloat)p.Data[1]).Data = 2;
        }, "CTDA", "CITC"));
        Assert.Contains("If you took it out of the copy, declare it", Stopped(temp.Path, donor, p => p.Conditions.Clear(), "PKDT"));
    }

    // The input 0 is stored second and written first by Mutagen, so its value's place among Mutagen's subrecords is input 2's
    // among the donor's.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AChangeInTheMovedPartNeverLandsOnAnotherInput(bool sameTypes)
    {
        using var temp = new TempDir();
        var donor = Donor(temp.Path, sameTypes);
        static void Change(Package p) => ((PackageDataBool)p.Data[0]).Data = true;
        var message = Stopped(temp.Path, donor, Change, "CNAM");
        Assert.Contains("(BasePackage): your change can't be placed among Donor.esm's subrecords", message);
        // The way out the message names gives Mutagen's order, with the change on the right input.
        string[] rest = ["ANAM", "UNAM"];
        Assert.Contains($"declare {string.Join(", ", rest)} with CopyPlan.Declare too", message);
        var path = Build(temp.Path, donor, Change, ["CNAM", .. rest]);
        using var game = new GameData(temp.Path);
        game.Open("Base.esm");
        using var back = game.OpenPlugin(path);
        var data = back.Packages.Single().Data;
        Assert.True(((IPackageDataBoolGetter)data[0]).Data);
        Assert.True(((IPackageDataBoolGetter)data[2]).Data);
        if (sameTypes) Assert.True(((IPackageDataBoolGetter)data[1]).Data);
        else Assert.Equal(1.5f, ((IPackageDataFloatGetter)data[1]).Data);
    }

    /// <summary>The donor again, with its package owned by a quest of Second.esm (its only link there), and the package's
    /// subrecords.</summary>
    static (string Donor, List<(string Sig, byte[] Data)> Stored) OwnedDonor(string dir)
    {
        FormKey quest;
        using (var game = new GameData(dir))
        {
            var s = Plugin.New("Second.esm", PluginStyle.Full, "test", "second master");
            quest = s.Quests.AddNew("SecondQuest").FormKey;
            PluginWriter.Write(s, dir, game, Fixtures.NoGapCheck);
        }
        var donor = Donor(dir, sameTypes: false);
        // The donor again, with Second.esm as a master and the package owned by its quest.
        var raw = RawPlugin.Read(donor);
        var moved = raw.Records().Single(r => r.Type == "PACK").Subrecords();
        using (var game = new GameData(dir))
        {
            game.Open("Base.esm"); game.Open("Second.esm");
            Package p;
            using (var old = game.OpenPlugin(donor)) p = old.Packages.Single().DeepCopy();
            p.OwnerQuest.SetTo(quest);
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            d.Packages.Add(p);
            PluginWriter.Write(d, dir, game, Fixtures.NoGapCheck);
        }
        raw = RawPlugin.Read(donor);
        var written = raw.Records().Single(r => r.Type == "PACK");
        var owner = written.Subrecords().FindIndex(s => s.Sig == "QNAM");
        moved.Insert(owner, written.Subrecords()[owner]);
        raw.Splice(new Dictionary<uint, RawRecord> { [written.FormId] = written.WithSubrecords(moved) });
        raw.Write(donor);
        return (donor, moved);
    }

    // The change takes out the only link into Second.esm, so the plugin has no such master, and the copy as it was before
    // the change can't be written with that link.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChangeThatTakesOutAMastersOnlyLinkPasses(bool declared)
    {
        using var temp = new TempDir();
        var (donor, moved) = OwnedDonor(temp.Path);
        static void Change(Package p) => p.OwnerQuest.Clear();
        if (!declared)
        {
            Assert.Contains("QNAM", Stopped(temp.Path, donor, Change, "CTDA"));
            return;
        }
        var path = Build(temp.Path, donor, Change, "QNAM");
        Assert.Equal(["Base.esm"], GameData.HeaderMasters(path));
        Assert.Equal(moved.Where(s => s.Sig != "QNAM"), Stored(path).Where(s => s.Sig != "QNAM"), SameSubrecord);
    }

    // The same link pointed at a record of the plugin's own, whatever its FormID.
    [Fact]
    public void AMastersOnlyLinkCanPointAtAnyOwnRecord()
    {
        using var temp = new TempDir();
        var (donor, _) = OwnedDonor(temp.Path);
        for (var i = 0; i < 6; i++)
        {
            using var game = new GameData(temp.Path);
            var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
            var own = Enumerable.Range(0, 6).Select(n => mod.Quests.AddNew($"OwnQuest{n}").FormKey).ToList();
            var plan = RecordCopy.Override(mod, game, donor, [Entry]);
            mod.Packages.Single().OwnerQuest.SetTo(own[i]);
            plan.Declare(Entry.FormKey, "QNAM");
            var path = PluginWriter.Write(mod, Path.Combine(temp.Path, "out"), game, Fixtures.NoGapCheck);
            Assert.Equal(own[i].ID, BitConverter.ToUInt32(Stored(path).Single(s => s.Sig == "QNAM").Data) & 0xFFFFFF);
        }
    }

    // A placed person with a pack-in group, which Mutagen can't write, and a rotation of -0.0, which it writes as 0: the change
    // lies between the two.
    [Fact]
    public void AChangeBetweenADroppedFieldAndARewrittenOneIsPlaced()
    {
        using var temp = new TempDir();
        FormKey cell, person;
        string donor;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            var c = new Cell(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BaseCell", Flags = Cell.Flag.IsInteriorCell };
            var p = new PlacedNpc(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BasePerson" };
            p.Base.SetTo(b.Npcs.AddNew("BaseNpc").FormKey);
            p.Layer.SetTo(b.Layers.AddNew("BaseLayer").FormKey);
            c.Temporary.Add(p);
            RecordCopyMastersPlainByteTests.AddCell(b, c);
            (cell, person) = (c.FormKey, p.FormKey);
            donor = PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        var raw = RawPlugin.Read(donor);
        var r = raw.Records().Single(x => x.Type == "ACHR");
        var subs = r.Subrecords();
        BitConverter.GetBytes(-0f).CopyTo(subs.Single(s => s.Sig == "DATA").Data, 12);
        subs.InsertRange(subs.FindIndex(s => s.Sig == "XLYR"), [("XWPK", []), ("GNAM", new byte[4]), ("LNAM", new byte[4]), ("XWPK", [])]);
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(subs) });
        raw.Write(donor);

        using var open = new GameData(temp.Path);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var plan = RecordCopy.Override(mod, open, donor, [new CopyRecord(cell, "CELL", "BaseCell") { IsParent = true },
            new CopyRecord(person, "ACHR", "BasePerson") { Parent = cell }], [Base]);
        mod.EnumerateMajorRecords().OfType<PlacedNpc>().Single().Scale = 1.5f;
        plan.Declare(person, "XSCL");
        var ours = RawPlugin.Read(PluginWriter.Write(mod, Path.Combine(temp.Path, "out"), open, Fixtures.NoGapCheck)).Records().Single(x => x.Type == "ACHR").Subrecords();
        var added = ours.FindIndex(s => s.Sig == "XSCL");
        Assert.Equal("XLYR", ours[added - 1].Sig);
        ours.RemoveAt(added);
        Assert.Equal(subs, ours, SameSubrecord);
    }

    // An NPC's five package lists that Mutagen can't write stand on both sides of the one it can.
    [Fact]
    public void AnNpcsCombatPackageListGoesBetweenTheOthers()
    {
        using var temp = new TempDir();
        string donor;
        FormKey npc, list;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            var n = b.Npcs.AddNew("BaseNpc");
            (npc, list) = (n.FormKey, b.FormLists.AddNew("BaseList").FormKey);
            n.SpectatorOverridePackageList.SetTo(list);
            donor = PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        var raw = RawPlugin.Read(donor);
        var r = raw.Records().Single(x => x.Type == "NPC_");
        var subs = r.Subrecords();
        subs.InsertRange(subs.FindIndex(s => s.Sig == "SPOR") + 1, new[] { "OCOR", "GWOR", "RCLR", "RPLD", "RPLI" }.Select(s => (s, BitConverter.GetBytes(list.ID))));
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(subs) });
        raw.Write(donor);

        using var open = new GameData(temp.Path);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var plan = RecordCopy.Override(mod, open, donor, [new CopyRecord(npc, "NPC_", "BaseNpc")], [Base]);
        mod.Npcs.Single().CombatOverridePackageList.SetTo(list);
        plan.Declare(npc, "ECOR");
        var ours = RawPlugin.Read(PluginWriter.Write(mod, Path.Combine(temp.Path, "out"), open, Fixtures.NoGapCheck)).Records().Single().Subrecords();
        Assert.Equal(["SPOR", "OCOR", "GWOR", "ECOR", "RCLR", "RPLD", "RPLI"], ours.Select(s => s.Sig).Where(s => s is "SPOR" or "ECOR" or "OCOR" or "GWOR" or "RCLR" or "RPLD" or "RPLI"));
    }

    [Fact]
    public void AChangedNewCopyKeepsTheDonorsOrder()
    {
        using var temp = new TempDir();
        var donor = Donor(temp.Path, sameTypes: false);
        using var game = new GameData(temp.Path);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var plan = RecordCopy.AsNew(mod, game, donor, [(Entry, "BejPackage")]);
        AddCondition(mod.Packages.Single());
        plan.Declare(plan.NewKey("BejPackage"), "CTDA");
        var ours = Stored(PluginWriter.Write(mod, Path.Combine(temp.Path, "out"), game, Fixtures.NoGapCheck));
        var theirs = Stored(donor);
        ours.RemoveAt(theirs.FindLastIndex(s => s.Sig == "CTDA") + 1);
        Assert.Equal(theirs.Where(s => s.Sig != "EDID"), ours.Where(s => s.Sig != "EDID"), SameSubrecord);
    }

    // Mutagen stores a percent as a whole number of steps, so 0.3 reads back as a slightly different number.
    [Fact]
    public void AValueMutagenRoundsPassesInARecordMutagenRewrites()
    {
        using var temp = new TempDir();
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            b.MiscItems.AddNew("BaseItem").Name = "Lamp";
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        string donor;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            d.MiscItems.Add(game.Open("Base.esm").MiscItems.Single().DeepCopy());
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        // DATA before FULL, where Mutagen writes it after.
        var raw = RawPlugin.Read(donor);
        var r = raw.Records().Single();
        var subs = r.Subrecords();
        int full = subs.FindIndex(s => s.Sig == "FULL"), data = subs.FindIndex(s => s.Sig == "DATA");
        Assert.InRange(subs.FindIndex(s => s.Sig == "ODTY"), 0, full);
        (subs[full], subs[data]) = (subs[data], subs[full]);
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(subs) });
        raw.Write(donor);

        using var open = new GameData(temp.Path);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var key = new FormKey(Base, r.FormId);
        var plan = RecordCopy.Override(mod, open, donor, [new CopyRecord(key, "MISC", "BaseItem")]);
        mod.MiscItems.Single().DirtinessScale = new Percent(0.3);
        plan.Declare(key, "ODTY");
        var ours = RawPlugin.Read(PluginWriter.Write(mod, Path.Combine(temp.Path, "out"), open, Fixtures.NoGapCheck)).Records().Single().Subrecords();
        Assert.Equal(subs.Select(s => s.Sig), ours.Select(s => s.Sig));
        Assert.Equal(["ODTY"], subs.Zip(ours).Where(z => !SameSubrecord(z.First, z.Second)).Select(z => z.First.Sig));
    }

    /// <summary>A donor whose impact holds a hazard and an explosion (NAM2 and NAM3), which Mutagen can't write. moved: its model
    /// is stored after the subrecords Mutagen writes behind it.</summary>
    static (string Donor, CopyRecord Entry, List<string> Sigs) ImpactDonor(string dir, bool moved)
    {
        using (var game = new GameData(dir))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            b.Impacts.AddNew("BaseImpact");
            b.Globals.AddNew("BaseGlobal");
            PluginWriter.Write(b, dir, game, Fixtures.NoGapCheck);
        }
        string donor;
        using (var game = new GameData(dir))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var i = game.Open("Base.esm").Impacts.Single().DeepCopy();
            i.Model = new Model { File = "Example\\Old.nif" };
            d.Impacts.Add(i);
            donor = PluginWriter.Write(d, dir, game, Fixtures.NoGapCheck);
        }
        var raw = RawPlugin.Read(donor);
        var r = raw.Records().Single();
        List<(string Sig, byte[] Data)> subs = [.. r.Subrecords(), ("NAM2", BitConverter.GetBytes(0x801)), ("NAM3", BitConverter.GetBytes(0x801))];
        // The model last but for the two, where Mutagen writes it earlier.
        if (moved)
        {
            var model = subs.Single(s => s.Sig == "MODL");
            subs.Remove(model);
            subs.Insert(subs.Count - 2, model);
        }
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(subs) });
        raw.Write(donor);
        return (donor, new CopyRecord(new FormKey(Base, r.FormId), "IPCT", "BaseImpact"), subs.Select(s => s.Sig).ToList());
    }

    static (string Path, string Printed) BuildImpact(string dir, string donor, CopyRecord entry, params string[] declare)
    {
        using var game = new GameData(dir);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var plan = RecordCopy.Override(mod, game, donor, [entry]);
        mod.Impacts.Single().Model!.File = "Example\\New.nif";
        foreach (var sig in declare) plan.Declare(entry.FormKey, sig);
        var (path, old, report) = ("", Console.Out, new StringWriter());
        Console.SetOut(report);
        try { path = PluginWriter.Write(mod, Path.Combine(dir, "out"), game, Fixtures.NoGapCheck); } finally { Console.SetOut(old); }
        return (path, report.ToString());
    }

    // One of the two is declared, to drop it, and the other stays.
    [Fact]
    public void ADeclaredFieldMutagenCannotWriteIsLeftOutBesideAnUndeclaredOne()
    {
        using var temp = new TempDir();
        var (donor, entry, sigs) = ImpactDonor(temp.Path, moved: false);
        var (path, printed) = BuildImpact(temp.Path, donor, entry, "MODL", "NAM2");
        Assert.Equal(sigs.Where(s => s != "NAM2"), RawPlugin.Read(path).Records().Single().Subrecords().Select(s => s.Sig));
        Assert.Contains("NAM2 is declared and Mutagen's write has none", printed);
        Assert.DoesNotContain("NAM3 is declared", printed);
    }

    // The way out the message names loses the two fields, so it says so.
    [Fact]
    public void TheMessageSaysWhichFieldsDeclaringLoses()
    {
        using var temp = new TempDir();
        var (donor, entry, sigs) = ImpactDonor(temp.Path, moved: true);
        var message = Assert.Throws<InvalidOperationException>(() => BuildImpact(temp.Path, donor, entry, "MODL")).Message;
        Assert.Contains("your change can't be placed", message);
        Assert.Contains("Mutagen can't write NAM2, NAM3, so declaring them leaves them out of the copy", message);
        var rest = message[(message.IndexOf("declare ", StringComparison.Ordinal) + 8)..].Split(" with ")[0].Split(", ");
        var (path, printed) = BuildImpact(temp.Path, donor, entry, ["MODL", .. rest]);
        Assert.DoesNotContain(RawPlugin.Read(path).Records().Single().Subrecords(), s => s.Sig is "NAM2" or "NAM3");
        Assert.Contains("NAM3 is declared and Mutagen's write has none", printed);
    }

    // A copy keeps the donor's record header, also one that is read back.
    [Fact]
    public void AFormVersionTheBuilderSetDoesNotStopAPlacedChange()
    {
        using var temp = new TempDir();
        var donor = Donor(temp.Path, true);
        var path = Build(temp.Path, donor, p => { AddCondition(p); p.FormVersion = 570; }, "CTDA", "CITC");
        Assert.Equal(RawPlugin.Read(donor).Records().Single().Bytes[20..24], RawPlugin.Read(path).Records().Single().Bytes[20..24]);
    }
}

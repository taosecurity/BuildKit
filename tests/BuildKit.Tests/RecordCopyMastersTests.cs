using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

// RecordCopy with light and medium masters, a link to the donor's own record, the donor's order of child records, and
// BuildKit's own pre-write fixes (0.9.0 code review round 1). All plugins are made up by the fixture (no game files).
public sealed class RecordCopyMastersFixture : IDisposable
{
    readonly TempDir temp = new();
    public string Dir => temp.Path;
    public string DonorPath => Path.Combine(Dir, "Donor.esm");
    public FormKey BaseList, BaseList2, Quest, Topic, Topic2, Line1, Line2, Alch, ExtraGlobal, LightGlobal, Light2Global, MedList, DonorOwn;

    // Base.esm's effects and topics are written without BuildKit's fixes, as a plugin made by another tool may be.
    static readonly WriteOptions Raw = new() { GapCheck = false, FixEffects = false, FixDialogSubtypes = false };

    public RecordCopyMastersFixture()
    {
        // Base.esm (full): two form lists, a quest with two topics (the first with two lines), an Aid item with one effect.
        var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base");
        var bl = b.FormLists.AddNew("BaseList");
        var bl2 = b.FormLists.AddNew("BaseList2");
        var q = b.Quests.AddNew("BaseQuest");
        var t = new DialogTopic(b) { EditorID = "BaseTopic" }; q.DialogTopics.Add(t);
        var t2 = new DialogTopic(b) { EditorID = "BaseTopic2" }; q.DialogTopics.Add(t2);
        var i1 = new DialogResponses(b) { EditorID = "BaseLine1" }; t.Responses.Add(i1);
        var i2 = new DialogResponses(b) { EditorID = "BaseLine2" }; t.Responses.Add(i2);
        var mgef = b.MagicEffects.AddNew("BaseEffect");
        var alch = b.Ingestibles.AddNew("BaseAlch");
        alch.Effects.Add(new Effect { BaseEffect = mgef.ToNullableLink() });
        using (var game = new GameData(Dir)) PluginWriter.Write(b, Dir, game, Raw);
        (BaseList, BaseList2, Quest, Topic, Topic2, Line1, Line2, Alch) = (bl.FormKey, bl2.FormKey, q.FormKey, t.FormKey, t2.FormKey, i1.FormKey, i2.FormKey, alch.FormKey);

        ExtraGlobal = Master("Extra.esm", PluginStyle.Full).Globals.Single().FormKey;
        LightGlobal = Master("Light.esm", PluginStyle.Light).Globals.Single().FormKey;
        Light2Global = Master("Light2.esm", PluginStyle.Light).Globals.Single().FormKey;
        var med = Plugin.New("Medium.esm", PluginStyle.Medium, "test", "medium");
        MedList = med.FormLists.AddNew("MedList").FormKey;
        using (var game = new GameData(Dir)) PluginWriter.Write(med, Dir, game, Raw);

        // Donor.esm (masters Base, Extra, Light, Light2, Medium): Light2.esm is its second light master (FE001xxx) and
        // its own records are 02xxxxxx (two full masters). Overrides: both lists (one links to Light2's global, one to
        // the donor's own global), Medium's list (links to Light2's global), the quest with all its topics and lines,
        // the Aid item, and Extra's and Light's globals.
        using (var game = new GameData(Dir))
        {
            var bm = game.Open("Base.esm");
            foreach (var m in new[] { "Extra.esm", "Light.esm", "Light2.esm", "Medium.esm" }) game.Open(m);
            var donor = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var own = donor.Globals.AddNew("DonorOwn");
            DonorOwn = own.FormKey;
            var l = bm.FormLists.First(r => r.EditorID == "BaseList").DeepCopy();
            l.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(Light2Global)); donor.FormLists.Add(l);
            var l2 = bm.FormLists.First(r => r.EditorID == "BaseList2").DeepCopy();
            l2.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(own.FormKey)); donor.FormLists.Add(l2);
            var ml = game.Open("Medium.esm").FormLists.Single().DeepCopy();
            ml.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(Light2Global)); donor.FormLists.Add(ml);
            donor.Quests.Add(bm.Quests.Single().DeepCopy());
            donor.Ingestibles.Add(bm.Ingestibles.Single().DeepCopy());
            donor.Globals.Add((Global)game.Open("Extra.esm").Globals.Single().DeepCopy());
            donor.Globals.Add((Global)game.Open("Light.esm").Globals.Single().DeepCopy());
            PluginWriter.Write(donor, Dir, game, Raw);
        }
    }

    StarfieldMod Master(string name, PluginStyle style)
    {
        var m = Plugin.New(name, style, "test", name);
        m.Globals.AddNew(Path.GetFileNameWithoutExtension(name) + "Global");
        using var game = new GameData(Dir);
        PluginWriter.Write(m, Dir, game, Raw);
        return m;
    }

    public void Dispose() => temp.Dispose();
}

public class RecordCopyMastersTests(RecordCopyMastersFixture f) : IClassFixture<RecordCopyMastersFixture>
{
    static StarfieldMod NewMod() => Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
    static ModKey K(string name) => ModKey.FromFileName(name);
    static readonly WriteOptions NoFixes = new() { GapCheck = false, FixEffects = false, FixDialogSubtypes = false };

    GameData Game()
    {
        var game = new GameData(f.Dir);
        foreach (var m in new[] { "Base.esm", "Extra.esm", "Light.esm", "Light2.esm", "Medium.esm" }) game.Open(m);
        return game;
    }

    [Fact]
    public void CopyOfAMediumMastersRecordAndLinksToALightMasterAreMappedInTheirForms()
    {
        // The donor stores Medium's list as FD000800 and Light2's global as FE001800 (its second light master); Out.esm
        // lists Light2.esm as its only light master, so the link must come out as FE000800.
        Assert.Contains(RawPlugin.Read(f.DonorPath).Records(), r => r.Type == "FLST" && r.FormId == 0xFD000800);
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        RecordCopy.Override(mod, game, f.DonorPath, [new CopyRecord(f.MedList, "FLST", "MedList"), new CopyRecord(f.BaseList, "FLST", "BaseList")]);
        var path = PluginWriter.Write(mod, temp.Path, game,
            new WriteOptions { GapCheck = false, Masters = [K("Base.esm"), K("Light2.esm"), K("Medium.esm")] });
        using var back = game.OpenPlugin(path);
        Assert.Equal([f.Light2Global], back.FormLists.Single(l => l.FormKey == f.MedList).Items.Select(l => l.FormKey));
        Assert.Equal([f.Light2Global], back.FormLists.Single(l => l.FormKey == f.BaseList).Items.Select(l => l.FormKey));
    }

    [Fact]
    public void LinkToTheDonorsOwnRecordFollowsTheDonorsPlaceInTheMasters()
    {
        // The donor stores its own global as 02000800; Out.esm, with masters Base.esm and Donor.esm, as 01000800.
        using var temp = new TempDir();
        using var game = Game();
        game.Open("Donor.esm");
        var mod = NewMod();
        RecordCopy.Override(mod, game, f.DonorPath, [new CopyRecord(f.BaseList2, "FLST", "BaseList2")], [K("Base.esm"), K("Donor.esm")]);
        var path = PluginWriter.Write(mod, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [K("Base.esm"), K("Donor.esm")] });
        using var back = game.OpenPlugin(path);
        Assert.Equal([f.DonorOwn], back.FormLists.Single().Items.Select(l => l.FormKey));
    }

    [Fact]
    public void ChildRecordsKeepTheDonorsOrderWhateverTheListOrder()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        RecordCopy.Override(mod, game, f.DonorPath, [
            new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true),
            new CopyRecord(f.Topic2, "DIAL", "BaseTopic2", f.Quest),
            new CopyRecord(f.Topic, "DIAL", "BaseTopic", f.Quest, IsParent: true),
            new CopyRecord(f.Line2, "INFO", "BaseLine2", f.Topic),
            new CopyRecord(f.Line1, "INFO", "BaseLine1", f.Topic)]);
        var path = PluginWriter.Write(mod, temp.Path, game, NoFixes);
        using var back = game.OpenPlugin(path);
        var q = back.Quests.Single();
        Assert.Equal([f.Topic, f.Topic2], q.DialogTopics.Select(d => d.FormKey));
        Assert.Equal([f.Line1, f.Line2], q.DialogTopics.First().Responses.Select(i => i.FormKey));
    }

    [Fact]
    public void BuildKitsOwnFixesLeaveCopiesAlone()
    {
        // The donor's Aid item has an effect with no EFIF or MUID and its topics a blank SNAM: Write's default fixes
        // would fill them, but a copy stays the donor's.
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        RecordCopy.Override(mod, game, f.DonorPath, [
            new CopyRecord(f.Alch, "ALCH", "BaseAlch"),
            new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true),
            new CopyRecord(f.Topic, "DIAL", "BaseTopic", f.Quest, IsParent: true),
            new CopyRecord(f.Line1, "INFO", "BaseLine1", f.Topic)]);
        var path = PluginWriter.Write(mod, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [K("Base.esm")] });
        var donor = RawPlugin.Read(f.DonorPath).ByFormId();
        var ours = RawPlugin.Read(path).ByFormId();
        foreach (var id in new[] { f.Alch.ID, f.Topic.ID })
            Assert.Equal(donor[id].Bytes, ours[id].Bytes);   // Base.esm is master 0 in both
    }
}

// More links Mutagen keeps as plain bytes or can't write: a placed object's Ship Arrival target (XSAD), the items of a legendary
// item's costs (FNAM, KNAM, JNAM; 12 bytes an entry: rank slot, count, item), and an NPC's race overrides (ONA2). The donor lists A.esm and B.esm, so B's
// records are 01xxxxxx there; the plugin being built lists B.esm first, so they must come out as 00xxxxxx.
public class RecordCopyMastersPlainByteTests
{
    static readonly WriteOptions NoGap = new() { GapCheck = false };
    static StarfieldMod NewMod() => Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");

    static byte[] Arrival(uint target)
    {
        var bytes = new byte[17];
        BitConverter.GetBytes(target).CopyTo(bytes, 0);
        return bytes;
    }

    static byte[] Cost(uint item) => [.. BitConverter.GetBytes(1u), .. BitConverter.GetBytes(25u), .. BitConverter.GetBytes(item)];

    internal static void AddCell(StarfieldMod m, Cell c)
    {
        var sub = new CellSubBlock { BlockNumber = 0, GroupType = GroupTypeEnum.InteriorCellSubBlock };
        sub.Cells.Add(c);
        var block = new CellBlock { BlockNumber = 0, GroupType = GroupTypeEnum.InteriorCellBlock };
        block.SubBlocks.Add(sub);
        m.Cells.Records.Add(block);
    }

    static (FormKey Cell, FormKey Marker, FormKey Target, FormKey Legendary) Plugins(string dir)
    {
        using (var game = new GameData(dir))
        {
            var a = Plugin.New("A.esm", PluginStyle.Full, "test", "a");
            a.Globals.AddNew("AGlobal");
            PluginWriter.Write(a, dir, game, NoGap);
        }
        FormKey cellKey, markerKey, targetKey, legendaryKey;
        using (var game = new GameData(dir))
        {
            var b = Plugin.New("B.esm", PluginStyle.Full, "test", "b");
            var stat = b.Statics.AddNew("BStatic");
            var cell = new Cell(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BCell", Flags = Cell.Flag.IsInteriorCell };
            var target = new PlacedObject(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BTarget" };
            target.Base.SetTo(stat.FormKey);
            var marker = new PlacedObject(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BMarker" };
            marker.Base.SetTo(stat.FormKey);
            cell.Persistent.Add(target);
            cell.Persistent.Add(marker);
            AddCell(b, cell);
            var legendary = b.LegendaryItems.AddNew("BLegendary");
            (cellKey, markerKey, targetKey, legendaryKey) = (cell.FormKey, marker.FormKey, target.FormKey, legendary.FormKey);
            PluginWriter.Write(b, dir, game, NoGap);
        }
        using (var game = new GameData(dir))
        {
            var am = game.Open("A.esm");
            var bm = game.Open("B.esm");
            var donor = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            donor.Globals.Add((Global)am.Globals.Single().DeepCopy());
            var source = bm.EnumerateMajorRecords<ICellGetter>().Single();
            var cell = new Cell(source.FormKey, StarfieldRelease.Starfield) { EditorID = source.EditorID, Flags = source.Flags };
            var marker = (PlacedObject)source.Persistent.OfType<IPlacedObjectGetter>().Single(r => r.EditorID == "BMarker").DeepCopy();
            marker.ShipArrival = new PlacedObjectShipArrival { Data = Arrival(0x01000000 | targetKey.ID) };
            cell.Persistent.Add(marker);
            AddCell(donor, cell);
            var legendary = bm.LegendaryItems.Single().DeepCopy();
            legendary.FNAM = Cost(0x01000000 | targetKey.ID);
            legendary.KNAM = Cost(0x01000000 | markerKey.ID);
            legendary.JNAM = Cost(am.Globals.Single().FormKey.ID);   // A's record, 00xxxxxx in the donor
            donor.LegendaryItems.Add(legendary);
            PluginWriter.Write(donor, dir, game, NoGap);
        }
        return (cellKey, markerKey, targetKey, legendaryKey);
    }

    static byte[] Stored(string plugin, string type, string sig) =>
        RawPlugin.Read(plugin).Records().Where(r => r.Type == type).SelectMany(r => r.Subrecords()).Single(s => s.Sig == sig).Data;

    static uint FirstLink(string plugin, string type, string sig, int at = 0) => BitConverter.ToUInt32(Stored(plugin, type, sig), at);

    [Fact]
    public void ShipArrivalTargetFollowsTheMastersOrder()
    {
        using var temp = new TempDir();
        var f = Plugins(temp.Path);
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        Assert.Equal(0x01000000 | f.Target.ID, FirstLink(donorPath, "REFR", "XSAD"));
        using var game = new GameData(temp.Path);
        game.Open("A.esm");
        game.Open("B.esm");
        var mod = NewMod();
        RecordCopy.Override(mod, game, donorPath,
            [new CopyRecord(f.Cell, "CELL", "BCell") { IsParent = true }, new CopyRecord(f.Marker, "REFR", "BMarker") { Parent = f.Cell }]);
        var path = PluginWriter.Write(mod, temp.Sub("out"), game, NoGap);
        Assert.Equal(f.Target.ID, FirstLink(path, "REFR", "XSAD"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegendaryCostItemsFollowTheMastersOrder(bool asNew)
    {
        using var temp = new TempDir();
        var f = Plugins(temp.Path);
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        using var game = new GameData(temp.Path);
        game.Open("A.esm");
        game.Open("B.esm");
        var mod = NewMod();
        var record = new CopyRecord(f.Legendary, "LGDI", "BLegendary");
        if (asNew) RecordCopy.AsNew(mod, game, donorPath, [(record, "BejLegendary")]);
        else RecordCopy.Override(mod, game, donorPath, [record]);
        var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = [ModKey.FromFileName("B.esm"), ModKey.FromFileName("A.esm")] });
        Assert.Equal(f.Target.ID, FirstLink(path, "LGDI", "FNAM", 8));
        Assert.Equal(f.Marker.ID, FirstLink(path, "LGDI", "KNAM", 8));
        Assert.Equal(0x01000800u, FirstLink(path, "LGDI", "JNAM", 8));   // A is listed second now
        Assert.Equal(25u, FirstLink(path, "LGDI", "FNAM", 4));   // the count beside it is left alone
    }

    // The builder sets a declared field to its own record, and the bytes happen to be the donor's: 01000802 is B's record in the
    // donor and the plugin's own in Out.esm. The copy looks as if nothing changed, so the build stops where the number would.
    [Theory]
    [InlineData("REFR", "XSAD")]
    [InlineData("LGDI", "KNAM")]
    public void ADeclaredLinkWithTheDonorsBytesStopsTheBuild(string type, string sig)
    {
        using var temp = new TempDir();
        var f = Plugins(temp.Path);
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        ModKey am = ModKey.FromFileName("A.esm"), bm = ModKey.FromFileName("B.esm");
        var link = sig == "XSAD" ? f.Target : f.Marker;   // what the donor has there
        // own: the number the builder sets, or null to leave the field alone.
        byte[] Built(uint? own, bool declare, params ModKey[] masters)
        {
            using var game = new GameData(temp.Path);
            game.Open("A.esm");
            game.Open("B.esm");
            var mod = NewMod();
            var plan = RecordCopy.Override(mod, game, donorPath, type == "LGDI" ? [new CopyRecord(f.Legendary, "LGDI", "BLegendary")]
                : [new CopyRecord(f.Cell, "CELL", "BCell") { IsParent = true }, new CopyRecord(f.Marker, "REFR", "BMarker") { Parent = f.Cell }]);
            if (own is uint id && type == "LGDI") mod.LegendaryItems.Single().KNAM = Cost(id);
            else if (own is uint target) mod.EnumerateMajorRecords<PlacedObject>().Single().ShipArrival = new PlacedObjectShipArrival { Data = Arrival(target) };
            if (declare) plan.Declare(type == "LGDI" ? f.Legendary : f.Marker, sig);
            return Stored(PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = masters }), type, sig);
        }
        uint Link(byte[] data) => BitConverter.ToUInt32(data, sig == "XSAD" ? 0 : 8);

        var e = Assert.Throws<InvalidOperationException>(() => Built(0x01000000 | link.ID, true, bm, am));
        Assert.Contains($"{sig} is declared, but it has the same bytes as in Donor.esm, and {0x01000000 | link.ID:X8} in it is Donor.esm's FormID of {link}, which Out.esm stores as {link.ID:X8}", e.Message);
        // The ways out that the message names.
        Assert.Contains("don't declare it", e.Message);
        Assert.Equal(link.ID, Link(Built(null, false, bm, am)));
        Assert.Contains("name the masters in WriteOptions.Masters as Donor.esm has them (A.esm, B.esm)", e.Message);
        Assert.Equal(0x02000000 | link.ID, Link(Built(0x02000000 | link.ID, true, am, bm)));
        // The number stays when the masters keep their places, so there is nothing to stop for.
        Assert.Equal(0x01000000 | link.ID, Link(Built(0x01000000 | link.ID, true, am, bm)));
    }

    // A field that Mutagen has no property for can't be set in the copy, so its declared bytes are the donor's.
    [Fact]
    public void ADeclaredFieldThatMutagenCantWriteFollowsTheMastersOrder()
    {
        using var temp = new TempDir();
        var f = Plugins(temp.Path);
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        var raw = RawPlugin.Read(donorPath);
        var r = raw.Records().Single(r => r.Type == "LGDI");
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(r.Subrecords().Append(("INAM", Cost(0x01000000 | f.Target.ID)))) });
        raw.Write(donorPath);
        using var game = new GameData(temp.Path);
        var mod = NewMod();
        RecordCopy.Override(mod, game, donorPath, [new CopyRecord(f.Legendary, "LGDI", "BLegendary")]).Declare(f.Legendary, "INAM");
        var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = [ModKey.FromFileName("B.esm"), ModKey.FromFileName("A.esm")] });
        Assert.Equal(f.Target.ID, FirstLink(path, "LGDI", "INAM", 8));
    }

    // Race overrides: a flags field, then only the parts whose flag is set: size (1 byte), movement (16), flight (4), unarmed
    // weapon (8, the weapon in the last 4), race flags (16), bleedout (24), general (106) and electromagnetic (29).
    static (byte[] Data, int[] Links) RaceOverrides(uint flags, uint link)
    {
        int[] sizes = [1, 16, 4, 8, 16, 24, 106, 29];
        var data = new List<byte>(BitConverter.GetBytes(flags));
        var links = new List<int>();
        for (var part = 0; part < sizes.Length; part++)
        {
            if ((flags >> part & 1) == 0) continue;
            // General: the material, two sounds (two 16-byte IDs, a condition and a sound form each), explosion, debris, impact.
            foreach (var at in part switch { 3 => new[] { 4 }, 6 => [0, 36, 40, 76, 80, 84, 88, 92], _ => [] }) links.Add(data.Count + at);
            data.AddRange(new byte[sizes[part]]);
        }
        var bytes = data.ToArray();
        foreach (var at in links) BitConverter.GetBytes(link).CopyTo(bytes, at);
        return (bytes, links.ToArray());
    }

    [Theory]
    [InlineData(0xFFu, false)]
    [InlineData(0xCDu, false)]
    [InlineData(0x48u, false)]
    [InlineData(0x07u, false)]
    [InlineData(0xDFu, true)]
    public void RaceOverrideLinksFollowTheMastersOrder(uint flags, bool asNew)
    {
        using var temp = new TempDir();
        FormKey weapon, npc;
        using (var game = new GameData(temp.Path))
        {
            var a = Plugin.New("A.esm", PluginStyle.Full, "test", "a");
            a.Globals.AddNew("AGlobal");
            PluginWriter.Write(a, temp.Path, game, NoGap);
            var b = Plugin.New("B.esm", PluginStyle.Full, "test", "b");
            (weapon, npc) = (b.Weapons.AddNew("BClaws").FormKey, b.Npcs.AddNew("BNpc").FormKey);
            PluginWriter.Write(b, temp.Path, game, NoGap);
        }
        ModKey am = ModKey.FromFileName("A.esm"), bm = ModKey.FromFileName("B.esm");
        var (theirs, links) = RaceOverrides(flags, 0x01000000 | weapon.ID);
        using (var game = new GameData(temp.Path))
        {
            game.Open("A.esm");
            var donor = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var copy = game.Open("B.esm").Npcs.Single().DeepCopy();
            copy.ONA2 = theirs;
            donor.Npcs.Add(copy);
            PluginWriter.Write(donor, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [am, bm] });
        }
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        Assert.Equal(theirs, Stored(donorPath, "NPC_", "ONA2"));
        using (var game = new GameData(temp.Path))
        {
            var mod = NewMod();
            var record = new CopyRecord(npc, "NPC_", "BNpc");
            if (asNew) RecordCopy.AsNew(mod, game, donorPath, [(record, "MyNpc")]);
            else RecordCopy.Override(mod, game, donorPath, [record]);
            var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = [bm, am] });
            var expected = (byte[])theirs.Clone();
            foreach (var at in links) BitConverter.GetBytes(weapon.ID).CopyTo(expected, at);
            Assert.Equal(expected, Stored(path, "NPC_", "ONA2"));
        }
    }

    static byte[] U(params uint[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    // A condition: flags (4 = the parameters are alias numbers, 0x02), the value, the function, two parameters, run on.
    static byte[] Condition(byte flags, uint function, uint first, uint second) => U(flags, 0, function, first, second, 0, 0, 0xFFFFFFFF);

    // A record of B.esm with these subrecords added in the donor, where B is the second master, and the places of the
    // links to B's keyword in the last one.
    public static TheoryData<string, string, int[]> PlainLinks => new()
    {
        { "LGDI", "INAM", [8, 20] },
        { "NPC_", "OCOR", [0] },
        { "NPC_", "GWOR", [0] },
        { "NPC_", "RCLR", [0] },
        { "NPC_", "RPLD", [0] },
        { "NPC_", "RPLI", [0] },
        { "RACE", "NAM8", [0] },
        { "PACK", "KWDA", [0, 4] },
        { "PACK", "PLDT", [4] },
        { "CNDF", "CTDA alias", [16] },
        { "CNDF", "CTDA twice", [16] },
        { "CNDF", "CTDA option", [12] },
        { "ACHR", "GNAM", [0] },
        { "ACHR", "HNAM", [0] },
        { "ACHR", "JNAM", [0] },
        { "REFR", "XVL2", [0, 4] },
        { "REFR", "XSL1", [4, 28, 36] },
        { "LCRT", "DATA", [0] },
        { "NPC_", "FCPL", [0] },
        { "NPC_", "CS3K", [0] },
        { "ACHR", "XATR", [0] },
        { "ACHR", "XLMS", [0, 4] },
        { "RACE", "SNMV", [0] },
        { "LSCR", "NNAM", [0] },
        { "LSCR", "TNAM", [0] },
        { "OMOD", "NAM2", [0] },
        { "OMOD", "NAM3", [0] },
        { "STDT", "SNAM", [0] },
        { "STDT", "HNAM", [0] },
        { "STMP", "HNAM", [0] },
        { "TERM", "WTFM", [0] },
        { "WATR", "INAM image", [0] },
        { "REFR", "JNAM pack-in", [0] },
        { "CNDF", "CTDA equip type", [12] },
        { "CNDF", "CTDA level option", [12] },
    };

    static (string Sig, byte[] Data)[] Added(string field, uint link) => field switch
    {
        "INAM" => [("INAM", U(1, 0, link, 2, 0, link))],
        "INAM image" => [("INAM", U(link))],
        "KWDA" => [("KSIZ", U(2)), ("KWDA", U(link, link))],
        "PLDT" => [("PLDT", U(16, link, 0, 0))],   // near a keyword's record, a type Mutagen doesn't know
        "CTDA alias" => [("CTDA", Condition(2, 650, 5, link))],   // IsLinkedTo: alias 5, and a keyword Mutagen takes for an alias too
        "CTDA twice" => [("CTDA", Condition(0, 560, link, 0)), ("CTDA", Condition(2, 650, 5, link))],   // the keyword as a link Mutagen lists too
        "CTDA option" => [("CTDA", Condition(0, 961, link, 0))],   // a function Mutagen doesn't know
        "CTDA equip type" => [("CTDA", Condition(0, 479, link, 0))],   // Mutagen takes the equip type for flags
        "CTDA level option" => [("CTDA", Condition(0, 967, link, 0))],   // another function Mutagen doesn't know
        // Mutagen has a placed object's pack-in links, but reads them only inside their block.
        "JNAM pack-in" => [("XWPK", []), ("GNAM", U(link)), ("HNAM", U(link)), ("INAM", [1, 0]), ("JNAM", U(link))],
        "XLMS" => [("XLMS", U(link, link))],
        "XVL2" => [("XVL2", [.. U(link, link), .. new byte[77]])],
        "XSL1" => [("XSL1", U(3, link, 2, 7, 8, 9, 10, link, 0, link, 1, 11, 12))],   // three links with 2, 0 and 1 node pairs
        _ => [(field, U(link))],
    };

    [Theory]
    [MemberData(nameof(PlainLinks))]
    public void LinkMutagenDoesNotListFollowsTheMastersOrder(string type, string field, int[] links)
    {
        using var temp = new TempDir();
        ModKey am = ModKey.FromFileName("A.esm"), bm = ModKey.FromFileName("B.esm"), cm = ModKey.FromFileName("C.esm");
        FormKey target, cell;
        var ids = new Dictionary<string, FormKey>();
        using (var game = new GameData(temp.Path))
        {
            foreach (var name in new[] { "A.esm", "C.esm" })
            {
                var m = Plugin.New(name, PluginStyle.Full, "test", name);
                m.Globals.AddNew("Global" + name[0]);
                PluginWriter.Write(m, temp.Path, game, NoGap);
            }
            var b = Plugin.New("B.esm", PluginStyle.Full, "test", "b");
            target = b.Keywords.AddNew("BTarget").FormKey;
            ids["LGDI"] = b.LegendaryItems.AddNew("BRecord").FormKey;
            var npc = b.Npcs.AddNew("BRecord2");
            ids["NPC_"] = npc.FormKey;
            ids["RACE"] = b.Races.AddNew("BRecord3").FormKey;
            ids["PACK"] = b.Packages.AddNew("BRecord4").FormKey;
            ids["CNDF"] = b.ConditionRecords.AddNew("BRecord5").FormKey;
            ids["LCRT"] = b.LocationReferenceTypes.AddNew("BRecord8").FormKey;
            ids["LSCR"] = b.LoadScreens.AddNew("BRecord9").FormKey;
            var modification = new WeaponModification(b) { EditorID = "BRecord10" };
            b.ObjectModifications.Add(modification);
            ids["OMOD"] = modification.FormKey;
            ids["STDT"] = b.Stars.AddNew("BRecord11").FormKey;
            ids["STMP"] = b.SnapTemplates.AddNew("BRecord12").FormKey;
            ids["TERM"] = b.Terminals.AddNew("BRecord13").FormKey;
            ids["WATR"] = b.Waters.AddNew("BRecord14").FormKey;
            var c = new Cell(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BCell", Flags = Cell.Flag.IsInteriorCell };
            var placed = new PlacedObject(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BRecord6" };
            placed.Base.SetTo(b.Statics.AddNew("BStatic").FormKey);
            var person = new PlacedNpc(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BRecord7" };
            person.Base.SetTo(npc.FormKey);
            c.Temporary.Add(placed);
            c.Temporary.Add(person);
            AddCell(b, c);
            (ids["REFR"], ids["ACHR"], cell) = (placed.FormKey, person.FormKey, c.FormKey);
            PluginWriter.Write(b, temp.Path, game, NoGap);
        }
        // The donor: B's record as an override, then the subrecords put in as another tool would store them.
        var made = new CopyRecord(ids[type], type, null);
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        List<CopyRecord> List(string? editorId) => type is "REFR" or "ACHR"
            ? [new CopyRecord(cell, "CELL", "BCell") { IsParent = true }, made with { EditorId = editorId, Parent = cell }] : [made with { EditorId = editorId }];
        using (var game = new GameData(temp.Path))
        {
            game.Open("A.esm");
            var from = game.Open("B.esm");
            made = made with { EditorId = from.EnumerateMajorRecords().Single(r => r.FormKey == made.FormKey).EditorID };
            var donor = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            RecordCopy.Override(donor, game, Path.Combine(temp.Path, "B.esm"), List(made.EditorId), [am, bm]);
            PluginWriter.Write(donor, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [am, bm] });
        }
        var raw = RawPlugin.Read(donorPath);
        var record = raw.Records().Single(r => r.Type == type);
        var added = Added(field, 0x01000000 | target.ID);
        raw.Splice(new Dictionary<uint, RawRecord> { [record.FormId] = record.WithSubrecords(record.Subrecords().Concat(added)) });
        raw.Write(donorPath);

        using (var game = new GameData(temp.Path))
        {
            foreach (var name in new[] { "A.esm", "B.esm", "C.esm" }) game.Open(name);
            var mod = NewMod();
            RecordCopy.Override(mod, game, donorPath, List(made.EditorId), [am, bm]);
            var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = [am, cm, bm] });
            var expected = (byte[])added[^1].Data.Clone();
            foreach (var at in links) BitConverter.GetBytes(0x02000000 | target.ID).CopyTo(expected, at);
            Assert.Equal(expected, RawPlugin.Read(path).Records().Single(r => r.Type == type).Subrecords().Last(s => s.Sig == added[^1].Sig).Data);
        }
    }

    // Mutagen lists a few parameters as links even when the condition uses aliases, such as GetValue's actor value (14), and
    // renumbers them itself.
    [Theory]
    [InlineData(14, 12, false)]
    [InlineData(494, 12, false)]
    [InlineData(576, 16, false)]
    [InlineData(14, 12, true)]
    public void ParameterMutagenListsInAnAliasConditionFollowsTheCopy(int function, int at, bool asNew)
    {
        using var temp = new TempDir();
        FormKey target, condition;
        using (var game = new GameData(temp.Path))
        {
            foreach (var name in new[] { "A.esm", "C.esm" })
            {
                var m = Plugin.New(name, PluginStyle.Full, "test", name);
                m.Globals.AddNew("Global" + name[0]);
                PluginWriter.Write(m, temp.Path, game, NoGap);
            }
            game.Open("A.esm");
            var b = Plugin.New("B.esm", PluginStyle.Full, "test", "b");
            b.Globals.AddNew("BGlobal");   // so the copies get other numbers
            target = b.ActorValueInformation.AddNew("BTarget").FormKey;
            condition = b.ConditionRecords.AddNew("BCondition").FormKey;
            PluginWriter.Write(b, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [ModKey.FromFileName("A.esm")] });
        }
        var donorPath = Path.Combine(temp.Path, "B.esm");
        var raw = RawPlugin.Read(donorPath);
        var record = raw.Records().Single(r => r.Type == "CNDF");
        var stored = raw.Records().Single(r => r.Type == "AVIF").FormId;
        var bytes = Condition(2, (uint)function, at == 12 ? stored : 0, at == 16 ? stored : 0);
        raw.Splice(new Dictionary<uint, RawRecord> { [record.FormId] = record.WithSubrecords(record.Subrecords().Append(("CTDA", bytes))) });
        raw.Write(donorPath);

        using (var game = new GameData(temp.Path))
        {
            foreach (var name in new[] { "A.esm", "B.esm", "C.esm" }) game.Open(name);
            var mod = NewMod();
            if (asNew) RecordCopy.AsNew(mod, game, donorPath, [(new CopyRecord(target, "AVIF", "BTarget"), "MyTarget"), (new CopyRecord(condition, "CNDF", "BCondition"), "MyCondition")]);
            else
            {
                var plan = RecordCopy.Override(mod, game, donorPath, [new CopyRecord(condition, "CNDF", "BCondition")], [ModKey.FromFileName("A.esm"), condition.ModKey]);
                mod.ConditionRecords.Single().EditorID = "Changed";
                plan.Declare(condition, "EDID");
            }
            ModKey[] masters = asNew ? [ModKey.FromFileName("A.esm"), ModKey.FromFileName("C.esm")] : [ModKey.FromFileName("A.esm"), ModKey.FromFileName("C.esm"), condition.ModKey];
            var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = masters });
            var expected = (byte[])bytes.Clone();
            BitConverter.GetBytes(asNew ? RawPlugin.Read(path).Records().Single(r => r.Type == "AVIF").FormId : 0x02000000 | target.ID).CopyTo(expected, at);
            Assert.NotEqual(bytes, expected);
            Assert.Equal(expected, Stored(path, "CNDF", "CTDA"));
        }
    }

    // Mutagen's comparison of two records throws when neither has this field, as nearly all snap templates in the game.
    [Theory]
    [InlineData("STMP", false)]
    [InlineData("STMP", true)]
    [InlineData("WTHR", false)]
    public void RecordWithoutAFieldMutagenCannotCompareIsCopied(string type, bool change)
    {
        using var temp = new TempDir();
        FormKey key;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("B.esm", PluginStyle.Full, "test", "b");
            if (type == "STMP") { var s = b.SnapTemplates.AddNew("BRecord"); (s.BNAM, s.NextNodeID, key) = (null, 3, s.FormKey); }
            else { var w = b.Weathers.AddNew("BRecord"); (w.NAM4, key) = (null, w.FormKey); }
            PluginWriter.Write(b, temp.Path, game, NoGap);
        }
        using (var game = new GameData(temp.Path))
        {
            game.Open("B.esm");
            var mod = NewMod();
            var plan = RecordCopy.Override(mod, game, Path.Combine(temp.Path, "B.esm"), [new CopyRecord(key, type, "BRecord")], [key.ModKey]);
            if (change) { mod.SnapTemplates.Single().NextNodeID = 4; plan.Declare(key, "INAM"); }
            var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = [key.ModKey] });
            if (type == "STMP") Assert.Equal(U(change ? 4u : 3u), Stored(path, type, "INAM"));
            else Assert.Equal(RawPlugin.Read(Path.Combine(temp.Path, "B.esm")).Records().Single().Bytes, RawPlugin.Read(path).Records().Single().Bytes);
        }
    }

    // B's records of this type, one for each list of subrecords data that add gives, with those added in a donor that lists
    // [A, B], copied into a plugin that lists [B, A], so records of both change their numbers: the data in each copy.
    static List<List<byte[]>> CopiedWithTheFirstMasterMoved(string type, string sig, Func<FormKey, FormKey, List<byte[][]>> add, Action<IStarfieldMajorRecord, CopyPlan>? change = null,
        Action<PlacedObject, FormKey>? place = null, bool withoutA = false, bool otherOrder = false, string? read = null)
    {
        using var temp = new TempDir();
        ModKey am = ModKey.FromFileName("A.esm"), bm = ModKey.FromFileName("B.esm");
        FormKey first, second, cell;
        List<FormKey> keys;
        List<byte[][]> added;
        using (var game = new GameData(temp.Path))
        {
            var a = Plugin.New("A.esm", PluginStyle.Full, "test", "a");
            first = a.Keywords.AddNew("ATarget").FormKey;
            PluginWriter.Write(a, temp.Path, game, NoGap);
            var b = Plugin.New("B.esm", PluginStyle.Full, "test", "b");
            b.Globals.AddNew("BGlobal");
            second = b.Keywords.AddNew("BTarget").FormKey;
            added = add(first, second);
            var c = new Cell(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BCell", Flags = Cell.Flag.IsInteriorCell };
            var placed = new PlacedObject(b.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = "BRecord0" };
            placed.Base.SetTo(b.Statics.AddNew("BStatic").FormKey);
            place?.Invoke(placed, second);
            c.Temporary.Add(placed);
            AddCell(b, c);
            cell = c.FormKey;
            keys = type == "REFR" ? [placed.FormKey] : added.Select((_, i) => b.ConditionRecords.AddNew("BRecord" + i).FormKey).ToList();
            PluginWriter.Write(b, temp.Path, game, NoGap);
        }
        var list = keys.Select((k, i) => new CopyRecord(k, type, "BRecord" + i)).ToList();
        if (type == "REFR") list = [new CopyRecord(cell, "CELL", "BCell") { IsParent = true }, list[0] with { Parent = cell }];
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        using (var game = new GameData(temp.Path))
        {
            foreach (var name in new[] { "A.esm", "B.esm" }) game.Open(name);
            var donor = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            RecordCopy.Override(donor, game, Path.Combine(temp.Path, "B.esm"), list, [am, bm]);
            PluginWriter.Write(donor, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [am, bm] });
        }
        var raw = RawPlugin.Read(donorPath);
        var changed = new Dictionary<uint, RawRecord>();
        foreach (var record in raw.Records().Where(r => r.Type == type))
        {
            var subrecords = record.Subrecords().ToList();
            // A placed object's after its EditorID, where Mutagen writes its snap links too.
            subrecords.InsertRange(type == "REFR" ? 1 : subrecords.Count, added[keys.FindIndex(k => k.ID == (record.FormId & 0xFFFFFF))].Select(d => (sig, d)));
            // In another order than Mutagen writes them, so BuildKit also asks Mutagen for the copy from before the change.
            if (otherOrder) subrecords.Reverse(subrecords.Count - 2, 2);
            changed[record.FormId] = record.WithSubrecords(subrecords);
        }
        Assert.Equal(added.Count, changed.Count);
        raw.Splice(changed);
        raw.Write(donorPath);
        using (var game = new GameData(temp.Path))
        {
            foreach (var name in new[] { "A.esm", "B.esm" }) game.Open(name);
            var mod = NewMod();
            var plan = RecordCopy.Override(mod, game, donorPath, list, [am, bm]);
            change?.Invoke((IStarfieldMajorRecord)mod.EnumerateMajorRecords().Single(r => r.FormKey == keys[0]), plan);
            var path = PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, Masters = withoutA ? [bm] : [bm, am] });
            var copies = RawPlugin.Read(path).Records().Where(r => r.Type == type).ToDictionary(r => r.FormId & 0xFFFFFF);
            return keys.Select(k => copies[k.ID].Subrecords().Where(s => s.Sig == (read ?? sig)).Select(s => s.Data).ToList()).ToList();
        }
    }

    // The parameters that hold a record, by Mutagen's classes, and the three functions it knows none for.
    internal static List<(uint Function, int At)> RecordParameters()
    {
        var all = new List<(uint, int)> { (479, 12), (961, 12), (967, 12) };
        foreach (var function in Enum.GetValues<Condition.Function>())
            if (typeof(Condition).Assembly.GetType($"Mutagen.Bethesda.Starfield.{function}ConditionData") is { } data)
                all.AddRange(data.GetProperties().Where(p => p.PropertyType.Name.StartsWith("IFormLink") && p.Name != "Reference")
                    .Select(p => ((uint)function, p.Name is "SecondParameter" or "Record" ? 16 : 12)));
        return all;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]   // the condition uses aliases
    [InlineData(8)]   // or package data
    public void EveryRecordParameterFollowsBothMasters(byte flags)
    {
        var parameters = RecordParameters();
        Assert.Equal(248, parameters.Count);   // 244 that xEdit's table names too, GetEventData's record and the three
        byte[] Of((uint Function, int At) p, uint link) => Condition(flags, p.Function, p.At == 12 ? link : 0, p.At == 16 ? link : 0);
        List<byte[][]> expected = [];
        // One record each: a link that Mutagen lists elsewhere in a record is renumbered in all of it.
        var copied = CopiedWithTheFirstMasterMoved("CNDF", "CTDA", (first, second) =>
        {
            expected = parameters.Select(p => new[] { Of(p, 0x01000000 | first.ID), Of(p, second.ID) }).ToList();
            return parameters.Select(p => new[] { Of(p, first.ID), Of(p, 0x01000000 | second.ID) }).ToList();
        });
        var wrong = parameters.Where((_, i) => copied[i].Count != 2 || !copied[i][0].SequenceEqual(expected[i][0]) || !copied[i][1].SequenceEqual(expected[i][1])).ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong: {string.Join(", ", wrong)}");
    }

    // An alias number, a package data index and a quest stage are numbers, also when a record of the first master has the
    // same one (A's keyword is 800, as the stage).
    [Theory]
    [InlineData(2, 560, 5, 0)]
    [InlineData(8, 560, 5, 0)]
    [InlineData(2, 650, 5, 6)]
    [InlineData(2, 59, 5, 0x800)]
    [InlineData(8, 59, 5, 0x800)]
    [InlineData(2, 961, 5, 0)]
    public void NumberInAnAliasConditionStaysWhenTheFirstMasterMoves(byte flags, uint function, uint parameter1, uint parameter2)
    {
        var bytes = Condition(flags, function, parameter1, parameter2);
        var copied = CopiedWithTheFirstMasterMoved("CNDF", "CTDA", (first, _) => { Assert.Equal(0x800u, first.ID); return [[bytes]]; });
        Assert.Equal(bytes, Assert.Single(Assert.Single(copied)));
    }

    // Mutagen takes the count of snap links for a link: record 1 of the first master.
    [Theory]
    [InlineData("unchanged")]
    [InlineData("changed")]
    [InlineData("declared")]
    public void SnapLinkCountStaysWhenTheFirstMasterMoves(string copy)
    {
        byte[] expected = [];
        var copied = CopiedWithTheFirstMasterMoved("REFR", "XSL1", (first, second) =>
        {
            // Two links, with 2 and 1 node pairs: the numbers of pairs and nodes can be the count too.
            expected = U(2, second.ID, 2, 1, 2, 2, 3, 0x01000000 | first.ID, 1, 2, 2);
            return [[U(2, 0x01000000 | second.ID, 2, 1, 2, 2, 3, first.ID, 1, 2, 2)]];
        }, copy == "unchanged" ? null : (record, plan) =>
        {
            ((PlacedObject)record).Scale = 2;
            plan.Declare(record.FormKey, "XSCL");
            // A declared subrecord is taken as it is in the copy, its links included; only the count isn't Mutagen's.
            if (copy == "declared") plan.Declare(record.FormKey, "XSL1");
        });
        var data = Assert.Single(Assert.Single(copied));
        if (copy == "declared") Assert.Equal(U(2), data[..4]);
        else Assert.Equal(expected, data);
    }

    // A keyword count or an item count that is the same number as the count of snap links stays a count.
    [Theory]
    [InlineData("KSIZ", false)]
    [InlineData("KSIZ", true)]
    [InlineData("XCNT", false)]
    [InlineData("XCNT", true)]
    public void CountEqualToTheSnapLinkCountStaysWhenTheFirstMasterMoves(string sig, bool changed)
    {
        var copied = CopiedWithTheFirstMasterMoved("REFR", "XSL1", (_, second) => [[U(1, 0x01000000 | second.ID, 1, 2, 3)]],
            changed ? (record, plan) => { ((PlacedObject)record).Scale = 2; plan.Declare(record.FormKey, "XSCL"); } : null,
            (placed, keyword) => { placed.Components.Add(new KeywordFormComponent { Keywords = [new FormLink<IKeywordGetter>(keyword)] }); placed.Count = 1; }, read: sig);
        Assert.Equal(U(1), Assert.Single(Assert.Single(copied)));
    }

    // Taking the snap links out also takes out the master that Mutagen needs to write their count. In a record that Mutagen writes in
    // another order, BuildKit also writes the copy from before the change: the message must still say what to declare.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SnapLinksCanBeTakenOutWithTheirCountsMaster(bool otherOrder)
    {
        List<List<byte[]>> Copied() => CopiedWithTheFirstMasterMoved("REFR", "XSL1", (_, second) => [[U(1, 0x01000000 | second.ID, 1, 2, 3)]], (record, plan) =>
        {
            ((PlacedObject)record).SnapLinks = null;
            plan.Declare(record.FormKey, "XSL1");
        }, (placed, _) => { placed.Count = 1; placed.Scale = 2; }, withoutA: true, otherOrder: otherOrder);
        if (otherOrder) Assert.Contains("your change can't be placed among", Assert.Throws<InvalidOperationException>(Copied).Message);
        else Assert.Empty(Assert.Single(Copied()));
    }
}

using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;
using static BuildKit.Tests.RecordCopyFieldTests;

namespace BuildKit.Tests;

// Two links of one record whose numbers can overlap: after 0002B714 (14 B7 02 00) and a zero field, the bytes from the third on
// read as 00000002. The new plugin lists the donor's two masters the other way around, so both numbers have to change.
public class RecordCopyOverlapTests
{
    static byte[] U(params uint[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    // Two conditions (HasKeyword), each with one link and zeros after it.
    static List<(string, byte[])> Conditions(uint first, uint second) =>
        [.. new[] { first, second }.Select(link => ("CTDA", U(0, 0x3F800000, 448, link, 0, 0, 0, 0xFFFFFFFF)))];

    static string? CopyOne(uint first, uint second, string mode)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        uint Now(uint link) => mode == "same order" ? link : link ^ 0x01000000;
        return Assert.Single(Copy(masters.Path, version, [new Trial("CNDF", "two links", Conditions(first, second), 0, [], Conditions(Now(first), Now(second)))], mode));
    }

    [Theory]
    [InlineData(0x0002B714, 0x00000002, "override")]
    [InlineData(0x0002B714, 0x00000002, "changed")]
    [InlineData(0x0002B714, 0x00000002, "new")]
    [InlineData(0x0008B714, 0x000008B7, "override")]
    [InlineData(0x0008B714, 0x000008B7, "changed")]
    [InlineData(0x0008B714, 0x000008B7, "new")]
    public void LinksThatOverlapFollowTheirRecords(uint first, uint second, string mode)
    {
        Assert.Null(CopyOne(first, second, mode));
        Assert.Null(CopyOne(second, first, mode));
    }

    // Before the link 00000002 stand two zero bytes of the function's field, which read as 00020000 with it, and that is a link
    // of this record too. The first match isn't the link here. Mutagen's write shows it.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    [InlineData("new")]
    public void TheNumberThatMutagenWritesAsALinkIsTheLink(string mode) => Assert.Null(CopyOne(0x00000002, 0x00020000, mode));

    // A script's property on alias 8 of the mod's second record, a quest, is stored as 00 00 08 00 01 08 00 01. From the second byte
    // on that reads as 01000800, the mod's first record, and the quest links to that one too. In a light mod whose first record is
    // the quest it is stored as 00 00 08 00 00 08 00 FE, which reads as 00000800 there, a record of the first master.
    [Theory]
    [InlineData(PluginStyle.Full, false)]
    [InlineData(PluginStyle.Full, true)]
    [InlineData(PluginStyle.Light, false)]
    [InlineData(PluginStyle.Light, true)]
    public void AnAliasPropertyKeepsItsAliasAndItsQuest(PluginStyle style, bool changed)
    {
        using var temp = new TempDir();
        ModKey first = ModKey.FromFileName("First.esm"), extra = ModKey.FromFileName("Extra.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey quest = new(donor, style == PluginStyle.Full ? 0x801u : 0x800), key = new(style == PluginStyle.Full ? donor : first, 0x800);
        // For the full donor its own place moves; for the light one its first master's.
        ModKey[] order = style == PluginStyle.Full ? [first, extra, donor] : [extra, first, donor];
        using (var game = new GameData(temp.Path))
        {
            foreach (var m in new[] { first, extra })
            {
                var master = Plugin.New(m.FileName, PluginStyle.Full, "test", "master");
                master.Keywords.AddNew("K" + m.Name);
                PluginWriter.Write(master, temp.Path, game, Fixtures.NoGapCheck);
            }
            var d = Plugin.New("Donor.esm", style, "test", "donor");
            if (style == PluginStyle.Full) d.Keywords.AddNew("Own");
            var q = d.Quests.AddNew("Quest");
            Assert.Equal(quest, q.FormKey);
            var script = new ScriptEntry { Name = "Test" };
            script.Properties.Add(new ScriptObjectProperty { Name = "Guard", Alias = 8, Object = q.ToLink<IStarfieldMajorRecordGetter>() });
            script.Properties.Add(new ScriptObjectProperty { Name = "Key", Alias = -1, Object = new FormLink<IStarfieldMajorRecordGetter>(key) });
            q.VirtualMachineAdapter = new QuestAdapter { Version = 6, ObjectFormat = 2, Scripts = [script] };
            game.Open("First.esm");
            PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [first] });
        }
        var path = Path.Combine(temp.Path, "Donor.esm");
        using var data = new GameData(temp.Path);
        foreach (var m in order) data.Open(m.FileName);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        var plan = RecordCopy.Override(mod, data, path, [new CopyRecord(quest, "QUST", "Quest")], order);
        if (changed) { mod.Quests.Single().Name = "Changed"; plan.Declare(quest, "FULL"); }
        var written = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [.. order] });
        using var read = data.OpenPlugin(written);
        var properties = read.Quests.Single().VirtualMachineAdapter!.Scripts.Single().Properties.Cast<IScriptObjectPropertyGetter>().Select(p => (p.Name, p.Alias, p.Object.FormKey));
        Assert.Equal([("Guard", 8, quest), ("Key", -1, key)], properties.Select(p => (p.Name, (int)p.Alias, p.FormKey)));
    }

    // Mutagen can't write a legendary item's INAM, so nothing shows which of the two numbers in its first 8 bytes is a link.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    [InlineData("new")]
    public void LinksThatOverlapStopWhereMutagenDoesNotWriteTheField(string mode)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        List<(string, byte[])> fields = [("ANAM", U(0x0002B714)), ("ENAM", U(0x00000002)), ("INAM", U(0x0002B714, 0, 0))];
        Assert.Contains("INAM holds 0002B714 at byte 0 and 00000002 at byte 2. Both are Donor.esm's FormIDs of links that Out.esm stores under other numbers, and they overlap, " +
            "so BuildKit can't tell which of them is the link: name the masters in WriteOptions.Masters as Donor.esm has them (A.esm, B.esm), or leave this record out",
            Assert.Single(Copy(masters.Path, version, [new Trial("LGDI", "two links", fields, 0, [], fields)], mode)));
        Assert.Null(Assert.Single(Copy(masters.Path, version, [new Trial("LGDI", "two links", fields, 0, [], fields)], "same order")));
    }

    // Mutagen sorts a package's inputs by index, so for each of these two targets (PTDA) it has the other one's at that place. The link
    // 00020000 and the zeros behind it read as 00000002 too, which is the other link.
    [Fact]
    public void LinksThatOverlapStopWhereMutagenWritesTheFieldsInAnotherOrder()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var name = "SingleRef\0"u8.ToArray();
        List<(string, byte[])> Fields(uint first, uint second) => [("PKDT", new byte[12]), ("PSDT", new byte[12]), ("PKCU", U(2, 0, 0)),
            ("ANAM", name), ("PTDA", U(0, first, 0)), ("ANAM", name), ("PTDA", U(0, second, 0)), ("UNAM", [1]), ("UNAM", [0]), ("XNAM", [0])];
        string? Copied(uint first, uint second) =>
            Assert.Single(Copy(masters.Path, version, [new Trial("PACK", "two inputs", Fields(first, second), 0, [], Fields(first | 0x01000000, second | 0x01000000))], "override"));
        Assert.Contains("PTDA holds 00020000 at byte 4 and 00000002 at byte 6. Both are Donor.esm's FormIDs", Copied(0x00020000, 0x00000002));
        Assert.Null(Copied(0x0002B714, 0x00000900));
    }

    // The link of an entry of INAM is always its last 4 bytes, so the zeros of the next entry behind it make no second link.
    [Fact]
    public void ALinkAtAKnownPlaceDoesNotOverlap()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        List<(string, byte[])> Fields(uint big, uint small) => [("ANAM", U(big)), ("ENAM", U(small)), ("INAM", U(0, 0, big, 0, 0, big))];
        Assert.Null(Assert.Single(Copy(masters.Path, version, [new Trial("LGDI", "two links", Fields(0x0002B714, 0x00000002), 0, [], Fields(0x0102B714, 0x01000002))], "override")));
    }

    // Mutagen writes -0.0 as 0.0, here in the rotation of a door's destination, so its write differs from the donor's in more than links.
    // It still shows that the flags (2) are no link, although the object's base is the record 00000002.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    public void ANumberBesideAValueThatMutagenWritesOtherwiseStays(string mode)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        List<(string, byte[])> Fields(uint first) => [("NAME", U(first | 2)), ("XTEL", U(first | 0x2B714, 0, 0, 0, 0x80000000, 0, 0, 2, 0))];
        Assert.Null(Assert.Single(Copy(masters.Path, version, [new Trial("REFR", "door", Fields(0), 0, [], Fields(0x01000000))], mode)));
    }

    // The first master stays in its place; no link to a small ID; links into the second master, which end in 01.
    [Theory]
    [InlineData(0x0002B714, 0x00000002, "same order")]
    [InlineData(0x0002B714, 0x00000900, "override")]
    [InlineData(0x0002B714, 0x00000900, "changed")]
    [InlineData(0x0002B714, 0x00000900, "new")]
    [InlineData(0x0102B714, 0x01000002, "override")]
    [InlineData(0x0102B714, 0x01000002, "changed")]
    [InlineData(0x0102B714, 0x01000002, "new")]
    public void LinksThatDoNotOverlapCopy(uint first, uint second, string mode) => Assert.Null(CopyOne(first, second, mode));

    // Mutagen takes the number of water rows for a link into the donor's first master.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    public void ACountOfWaterRowsStopsWhenTheFirstMasterMoves(string mode)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        List<(string, byte[])> rows = [("XWCN", U(3)), ("XWCU", new byte[48])], none = [("XWCN", U(0))];
        string? Copied(List<(string, byte[])> fields, string how) => Assert.Single(Copy(masters.Path, version, [new Trial("REFR", "water", fields, 0, [], fields)], how));
        Assert.Equal("stopped: InvalidOperationException: REFR 000900:B.esm (Record0): XWCN holds 3, the number of its water rows, which Mutagen takes for a link to 000003:A.esm, so the copy would have another number there: " +
            "name the masters in WriteOptions.Masters as Donor.esm has them (A.esm, B.esm), or leave this record out", Copied(rows, mode));
        Assert.Null(Copied(rows, "same order"));
        Assert.Null(Copied(none, mode));
    }

    // A donor without masters, such as Starfield.esm, has none to name.
    [Fact]
    public void AStopForADonorWithoutMastersSaysToNameItFirst()
    {
        using var temp = new TempDir();
        ModKey other = ModKey.FromFileName("Other.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey room, water;
        using (var game = new GameData(temp.Path))
        {
            var o = Plugin.New("Other.esm", PluginStyle.Full, "test", "another plugin");
            o.Keywords.AddNew("K");
            PluginWriter.Write(o, temp.Path, game, Fixtures.NoGapCheck);
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor without masters");
            var cell = new Cell(d) { EditorID = "Room" };
            var placed = new PlacedObject(d) { EditorID = "Water" };
            cell.Temporary.Add(placed);
            d.Cells.Add(new CellBlock { GroupType = GroupTypeEnum.InteriorCellBlock, SubBlocks = [new CellSubBlock { GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = [cell] }] });
            (room, water) = (cell.FormKey, placed.FormKey);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        var path = Path.Combine(temp.Path, "Donor.esm");
        var raw = RawPlugin.Read(path);
        var r = raw.Records().Single(r => r.Type == "REFR");
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords([.. r.Subrecords(), ("XWCN", U(3)), ("XWCU", new byte[48])]) });
        raw.Write(path);
        using var data = new GameData(temp.Path);
        data.Open("Other.esm");
        data.Open("Donor.esm");
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        RecordCopy.Override(mod, data, path, [new CopyRecord(room, "CELL", "Room", IsParent: true), new CopyRecord(water, "REFR", "Water", room)], [other, donor]);
        var e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [other, donor] }));
        Assert.Contains("another number there: name Donor.esm first in WriteOptions.Masters, or leave this record out", e.Message);
    }

    public static TheoryData<PluginStyle, uint, bool, string> CountsWithoutAFullMaster()
    {
        var data = new TheoryData<PluginStyle, uint, bool, string>();
        foreach (var style in new[] { PluginStyle.Light, PluginStyle.Medium })
            foreach (var count in new uint[] { 1, 3, 2048 })
                foreach (var behind in new[] { false, true })
                    foreach (var mode in new[] { "override", "changed", "declared", "set" }) data.Add(style, count, behind, mode);
        return data;
    }

    // In a light or medium donor without a full master, Mutagen takes the count for a link to the donor's own record of that number
    // (2048 is the ID of its first record). The donor is the new plugin's only master, or stands behind another of its style.
    [Theory]
    [MemberData(nameof(CountsWithoutAFullMaster))]
    public void ACountOfWaterRowsStaysForADonorWithoutAFullMaster(PluginStyle style, uint count, bool behind, string mode)
    {
        using var temp = new TempDir();
        ModKey other = ModKey.FromFileName("Other.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey room, water;
        using (var game = new GameData(temp.Path))
        {
            var o = Plugin.New("Other.esm", style, "test", "another plugin");
            o.Keywords.AddNew("K");
            PluginWriter.Write(o, temp.Path, game, Fixtures.NoGapCheck);
            var d = Plugin.New("Donor.esm", style, "test", "donor without a full master");
            var cell = new Cell(d) { EditorID = "Room" };
            var placed = new PlacedObject(d) { EditorID = "Water" };
            cell.Temporary.Add(placed);
            Fixtures.AddInteriorCell(d, cell);
            (room, water) = (cell.FormKey, placed.FormKey);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        var path = Path.Combine(temp.Path, "Donor.esm");
        var raw = RawPlugin.Read(path);
        var r = raw.Records().Single(r => r.Type == "REFR");
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords([.. r.Subrecords(), ("XWCN", U(count)), ("XWCU", new byte[count * 16])]) });
        raw.Write(path);
        ModKey[] order = behind ? [other, donor] : [donor];
        using var data = new GameData(temp.Path);
        foreach (var m in order) data.Open(m.FileName);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        var plan = RecordCopy.Override(mod, data, path, [new CopyRecord(room, "CELL", "Room", IsParent: true), new CopyRecord(water, "REFR", "Water", room)], order);
        var copy = mod.EnumerateMajorRecords<IPlacedObject>().Single();
        if (mode != "override") { copy.EditorID = "Changed"; plan.Declare(water, "EDID"); }
        if (mode is "declared" or "set") plan.Declare(water, "XWCN");
        if (mode == "set")   // one row less
        {
            count--;
            copy.XWCN.SetTo(count > 0 ? new FormKey(donor, count) : null);
            copy.XWCU = new byte[count * 16];
            plan.Declare(water, "XWCU");
        }
        var written = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [.. order] });
        var fields = RawPlugin.Read(written).Records().Single(r => r.Type == "REFR").Subrecords();
        Assert.Equal(count == 0 ? [] : [Convert.ToHexString(U(count))], fields.Where(s => s.Sig == "XWCN").Select(s => Convert.ToHexString(s.Data)));
        Assert.Equal(count * 16, (uint)fields.Where(s => s.Sig == "XWCU").Sum(s => s.Data.Length));
    }

    // The same donors, and the count of snap links: Mutagen takes it for a link to the donor's own record too.
    [Theory]
    [InlineData(PluginStyle.Light, false, false)]
    [InlineData(PluginStyle.Light, false, true)]
    [InlineData(PluginStyle.Light, true, false)]
    [InlineData(PluginStyle.Light, true, true)]
    [InlineData(PluginStyle.Medium, false, false)]
    [InlineData(PluginStyle.Medium, false, true)]
    [InlineData(PluginStyle.Medium, true, false)]
    [InlineData(PluginStyle.Medium, true, true)]
    public void ACountOfSnapLinksStaysForADonorWithoutAFullMaster(PluginStyle style, bool behind, bool declared)
    {
        using var temp = new TempDir();
        ModKey other = ModKey.FromFileName("Other.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey room, wall;
        using (var game = new GameData(temp.Path))
        {
            var o = Plugin.New("Other.esm", style, "test", "another plugin");
            o.Keywords.AddNew("K");
            PluginWriter.Write(o, temp.Path, game, Fixtures.NoGapCheck);
            var d = Plugin.New("Donor.esm", style, "test", "donor without a full master");
            var cell = new Cell(d) { EditorID = "Room" };
            var placed = new PlacedObject(d) { EditorID = "Wall" };
            cell.Temporary.Add(placed);
            Fixtures.AddInteriorCell(d, cell);
            (room, wall) = (cell.FormKey, placed.FormKey);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        var path = Path.Combine(temp.Path, "Donor.esm");
        var raw = RawPlugin.Read(path);
        var r = raw.Records().Single(r => r.Type == "REFR");
        var links = U(3, r.FormId, 1, 2, 3, r.FormId, 0, r.FormId, 0);   // three links, the first with a pair of nodes
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords([.. r.Subrecords().TakeWhile(s => s.Sig != "DATA"), ("XSL1", links), .. r.Subrecords().SkipWhile(s => s.Sig != "DATA")]) });
        raw.Write(path);
        ModKey[] order = behind ? [other, donor] : [donor];
        using var data = new GameData(temp.Path);
        foreach (var m in order) data.Open(m.FileName);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        var plan = RecordCopy.Override(mod, data, path, [new CopyRecord(room, "CELL", "Room", IsParent: true), new CopyRecord(wall, "REFR", "Wall", room)], order);
        if (declared)
        {
            mod.EnumerateMajorRecords<IPlacedObject>().Single().EditorID = "Changed";
            foreach (var sig in new[] { "EDID", "XSL1" }) plan.Declare(wall, sig);
        }
        var written = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [.. order] });
        var copy = RawPlugin.Read(written).Records().Single(r => r.Type == "REFR");
        var stored = copy.Subrecords().Single(s => s.Sig == "XSL1").Data;
        Assert.Equal(U(3), stored[..4]);
        // A declared field is taken as it is in the copy, the links that Mutagen doesn't list included.
        if (!declared) Assert.Equal(U(3, copy.FormId, 1, 2, 3, copy.FormId, 0, copy.FormId, 0), stored);
    }

    // A donor with a full master: there the builder's count is a link into its first one, which this plugin lists second.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACountOfWaterRowsThatTheBuilderAddsStaysWhenTheFirstMasterMoves(bool moved)
    {
        using var temp = new TempDir();
        ModKey a = ModKey.FromFileName("A.esm"), b = ModKey.FromFileName("B.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey room, dry;
        using (var game = new GameData(temp.Path))
        {
            foreach (var name in new[] { "A.esm", "B.esm" })
            {
                var m = Plugin.New(name, PluginStyle.Full, "test", "a master");
                m.Keywords.AddNew("K");
                PluginWriter.Write(m, temp.Path, game, Fixtures.NoGapCheck);
                game.Open(name);
            }
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor with two masters");
            var cell = new Cell(d) { EditorID = "Room" };
            var placed = new PlacedObject(d) { EditorID = "Dry" };
            cell.Temporary.Add(placed);
            Fixtures.AddInteriorCell(d, cell);
            (room, dry) = (cell.FormKey, placed.FormKey);
            PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [a, b] });
        }
        using var data = new GameData(temp.Path);
        foreach (var name in new[] { "A.esm", "B.esm", "Donor.esm" }) data.Open(name);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        var plan = RecordCopy.Override(mod, data, Path.Combine(temp.Path, "Donor.esm"), [new CopyRecord(room, "CELL", "Room", IsParent: true), new CopyRecord(dry, "REFR", "Dry", room)], [a, b, donor]);
        var copy = mod.EnumerateMajorRecords<IPlacedObject>().Single();
        copy.XWCN.SetTo(new FormKey(a, 3));
        copy.XWCU = new byte[48];
        foreach (var sig in new[] { "XWCN", "XWCU" }) plan.Declare(dry, sig);
        var written = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = moved ? [b, a, donor] : [a, b, donor] });
        Assert.Equal(U(3), RawPlugin.Read(written).Records().Single(r => r.Type == "REFR").Subrecords().Single(s => s.Sig == "XWCN").Data);
    }

    // A builder that takes the water out of the copy, and declares it, has no count left that could be wrong. Declaring alone keeps it.
    [Fact]
    public void WaterRowsThatTheBuilderTookOutDoNotStop()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        List<(string, byte[])> rows = [("NAME", U(0)), ("XWCN", U(3)), ("XWCU", new byte[48]), ("DATA", new byte[24])];
        string? Copied(bool take) => Assert.Single(Copy(masters.Path, version, [new Trial("REFR", "water", rows, 0, [], rows)], "changed", change: (mod, plan) =>
        {
            var placed = mod.EnumerateMajorRecords<IPlacedObject>().Single();
            if (take) { placed.XWCN.Clear(); placed.XWCU = null; }
            foreach (var sig in new[] { "XWCN", "XWCU" }) plan.Declare(placed.FormKey, sig);
        }));
        Assert.Equal("other subrecords: EDID NAME DATA", Copied(true));
        Assert.Contains("XWCN holds 3, the number of its water rows", Copied(false));
    }

    // In a cell Mutagen reads the count as plain data, so it stays, also when it equals the ID of the cell's owner.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    public void ACellsCountOfWaterRowsStays(string mode)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        List<(string, byte[])> Fields(uint first) => [("XOWN", U(first | 7, 0, 0)), ("XWCN", U(7)), ("XWCU", new byte[7 * 16])];
        Assert.Null(Assert.Single(Copy(masters.Path, version, [new Trial("CELL", "water", Fields(0), 0, [], Fields(0x01000000))], mode)));
    }

    // Mutagen writes a planet without the length of its text, so a builder can't add one: to a sound without planets, or with a sound
    // to a set that has none. A sound without planets is written right.
    [Theory]
    [InlineData(false, "changed")]
    [InlineData(false, "same order")]
    [InlineData(true, "changed")]
    [InlineData(true, "same order")]
    public void PlanetsThatTheBuilderAddsStop(bool newSound, string mode)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        var trial = newSound ? new Trial("AMBS", "no sounds", [("ASMB", new byte[4])], 0, []) : Read().Trials.Single(t => t.Name == "AMBS ASAS ASAE kind 0");
        string? Copied(bool planet) => Assert.Single(Copy(masters.Path, version, [trial], mode, change: (mod, plan) =>
        {
            var set = mod.AmbienceSets.Single();
            if (newSound) (set.Sounds ??= []).Add(new AmbientSoundEvent { Sound = new SoundReference() });
            if (planet) set.Sounds![0].PlanetCustomizations.Add(new AmbientSoundPlanetCustomization { SwitchState = "Abc" });
            else set.Sounds![0].ReEvaluateIntervalSeconds = 5;
            foreach (var sig in new[] { "ASAS", "ASAE" }) plan.Declare(set.FormKey, sig);
        }));
        Assert.Contains("ASAE is declared and holds planets, which Mutagen misreads, so what it writes there would be wrong: take the planets out of the copy (PlanetCustomizations)", Copied(true));
        Assert.DoesNotContain("stopped", Copied(false));
    }

    // Mutagen misreads the planets of an ambience set. A light donor's own record moves behind another light plugin; when the donor
    // stores the link in the full form, no order of the masters keeps it.
    [Theory]
    [InlineData(false, "override")]
    [InlineData(false, "changed")]
    [InlineData(true, "override")]
    [InlineData(true, "changed")]
    [InlineData(false, "new")]
    public void APlanetsLinkStopsWhenItsNumberChanges(bool fullLinks, string mode)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        OwnMasters(masters.Path);
        var trials = Read().Trials.Where(t => t.Name.StartsWith("AMBS ASAS ASAE")).ToList();
        Assert.Equal(["AMBS ASAS ASAE kind 0", "AMBS ASAS ASAE kind 1"], trials.Select(t => t.Name));
        var own = new OwnLinks(PluginStyle.Light, fullLinks);
        Assert.Null(Assert.Single(Copy(masters.Path, version, [trials[0]], mode, own)));   // no planets
        Assert.Equal($"stopped: InvalidOperationException: AMBS {(mode == "new" ? "000800:Out.esm (NewRecord0, copied from 000900:B.esm)" : "000900:B.esm (Record0)")}: ASAE holds planets, which Mutagen misreads, and Out.esm stores a record that it links to under another number than Donor.esm, so the copy would have a wrong link there: " +
            (fullLinks || mode == "new" ? "" : "name the masters in WriteOptions.Masters as Donor.esm has them (A.esm, B.esm, and Donor.esm after them), or ") + "leave this record out", Assert.Single(Copy(masters.Path, version, [trials[1]], mode, own)));
        // A builder that gives the set another sound without planets, and declares it, has the sound it set.
        void Replace(StarfieldMod mod, CopyPlan plan)
        {
            var set = mod.AmbienceSets.Single();
            set.Sounds.Clear();
            set.Sounds.Add(new AmbientSoundEvent());
            plan.Declare(set.FormKey, "ASAE");
        }
        if (mode == "changed") Assert.Matches("^wrong: \\d+ bytes for ", Assert.Single(Copy(masters.Path, version, [trials[1]], mode, own, Replace)));
        // The same when no other link of the set changes its number, so that BuildKit has no other need of Mutagen's write.
        var planet = (byte[])trials[1].Subrecords[trials[1].Link].Data.Clone();
        foreach (var place in trials[1].Places.SkipLast(1)) planet.AsSpan(place, 4).Clear();
        var alone = trials[1] with { Subrecords = trials[1].Subrecords.Select((s, i) => i == trials[1].Link ? (s.Sig, planet) : s).ToList(), Places = [trials[1].Places[^1]] };
        if (mode == "changed") Assert.Matches("^wrong: \\d+ bytes for ", Assert.Single(Copy(masters.Path, version, [alone], mode, own, Replace)));
        // Mutagen writes planets otherwise than it read them, so a change that keeps them stops, also when no number has to change (below).
        void Edit(StarfieldMod mod, CopyPlan plan)
        {
            var set = mod.AmbienceSets.Single();
            set.Sounds[0].ReEvaluateIntervalSeconds = 5;
            plan.Declare(set.FormKey, "ASAE");
        }
        const string misread = "ASAE is declared and holds planets, which Mutagen misreads, so what it writes there would be wrong: take the planets out of the copy";
        if (mode == "changed") Assert.Contains(misread, Assert.Single(Copy(masters.Path, version, [trials[1]], mode, own, Edit)));
        // Planets without a link: no number has to change.
        var data = (byte[])trials[1].Subrecords[trials[1].Link].Data.Clone();
        foreach (var place in trials[1].Places) data.AsSpan(place, 4).Clear();
        var unlinked = trials[1] with { Subrecords = trials[1].Subrecords.Select((s, i) => i == trials[1].Link ? (s.Sig, data) : s).ToList(), Places = [] };
        Assert.Null(Assert.Single(Copy(masters.Path, version, [unlinked], mode, own)));
        if (mode == "changed") Assert.Contains(misread, Assert.Single(Copy(masters.Path, version, [unlinked], mode, own, Edit)));
    }
}

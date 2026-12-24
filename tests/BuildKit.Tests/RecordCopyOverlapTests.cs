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
    [Fact]
    public void LinksThatOverlapStopWhereMutagenDoesNotWriteTheField()
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        List<(string, byte[])> fields = [("ANAM", U(0x0002B714)), ("ENAM", U(0x00000002)), ("INAM", U(0x0002B714, 0, 0))];
        Assert.Contains("INAM holds 0002B714 at byte 0 and 00000002 at byte 2. Both are Donor.esm's FormIDs of links that Out.esm stores under other numbers, and they overlap, " +
            "so BuildKit can't tell which of them is the link: name the masters in WriteOptions.Masters as Donor.esm has them (A.esm, B.esm), or leave this record out",
            Assert.Single(Copy(masters.Path, version, [new Trial("LGDI", "two links", fields, 0, [], fields)], "override")));
        Assert.Null(Assert.Single(Copy(masters.Path, version, [new Trial("LGDI", "two links", fields, 0, [], fields)], "same order")));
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

    // Mutagen misreads the planets of an ambience set. A light donor's own record moves behind another light plugin; when the donor
    // stores the link in the full form, no order of the masters keeps it.
    [Theory]
    [InlineData(false, "override")]
    [InlineData(false, "changed")]
    [InlineData(true, "override")]
    [InlineData(true, "changed")]
    public void APlanetsLinkStopsWhenItsNumberChanges(bool fullLinks, string mode)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        OwnMasters(masters.Path);
        var trials = Read().Trials.Where(t => t.Name.StartsWith("AMBS ASAS ASAE")).ToList();
        Assert.Equal(["AMBS ASAS ASAE kind 0", "AMBS ASAS ASAE kind 1"], trials.Select(t => t.Name));
        var own = new OwnLinks(PluginStyle.Light, fullLinks);
        Assert.Null(Assert.Single(Copy(masters.Path, version, [trials[0]], mode, own)));   // no planets
        Assert.Equal("stopped: InvalidOperationException: AMBS 000900:B.esm (Record0): ASAE holds planets, which Mutagen misreads, and Out.esm stores a record that it links to under another number than Donor.esm, so the copy would have a wrong link there: " +
            (fullLinks ? "" : "name the masters in WriteOptions.Masters as Donor.esm has them (A.esm, B.esm, and Donor.esm after them), or ") + "leave this record out", Assert.Single(Copy(masters.Path, version, [trials[1]], mode, own)));
        // Planets without a link: no number has to change.
        var data = (byte[])trials[1].Subrecords[trials[1].Link].Data.Clone();
        foreach (var place in trials[1].Places) data.AsSpan(place, 4).Clear();
        Assert.Null(Assert.Single(Copy(masters.Path, version, [trials[1] with { Subrecords = trials[1].Subrecords.Select((s, i) => i == trials[1].Link ? (s.Sig, data) : s).ToList(), Places = [] }], mode, own)));
    }
}

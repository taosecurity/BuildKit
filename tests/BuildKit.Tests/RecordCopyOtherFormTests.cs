using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;
using static BuildKit.Tests.RecordCopyFieldTests;

namespace BuildKit.Tests;

// A light or medium donor whose link to a record of its own is stored in another form than the record: 02000900, as a full
// plugin with its two masters would store it, for FE000900 or FD000900, or the other way around. The new plugin has one more
// plugin of the donor's style before the donor, so every such link has to change.
public class RecordCopyOtherFormTests
{
    static byte[] U(params uint[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    // Two snap links with node pairs, which Mutagen reads as numbers, a form list's record, which it lists as a link, and a
    // condition's keyword (HasKeyword), which it misses because the condition uses aliases.
    static readonly Trial SnapLinks = new("REFR", "snap links", [("XSL1", U(2, 0, 1, 2, 3, 0, 0))], 0, [4, 20]);
    static readonly Trial FormList = new("FLST", "form list", [("LNAM", U(0))], 0, [0]);
    static readonly Trial AliasCondition = new("QUST", "condition", [("CTDA", U(2, 0x3F800000, 448, 0, 0, 0, 0, 0xFFFFFFFF))], 0, [12]);
    static readonly Trial NavigationMap = Read().Trials.First(t => t.Name.StartsWith("NAVI NVMI"));

    static string? CopyOne(Trial trial, string mode, OwnLinks own)
    {
        using var masters = new TempDir();
        var version = Masters(masters.Path);
        OwnMasters(masters.Path);
        return Assert.Single(Copy(masters.Path, version, [trial], mode, own));
    }

    public static TheoryData<PluginStyle, bool, string> OtherForms()
    {
        var data = new TheoryData<PluginStyle, bool, string>();
        foreach (var style in new[] { PluginStyle.Light, PluginStyle.Medium })
            foreach (var fullLinks in new[] { true, false })
                foreach (var mode in new[] { "override", "changed", "new" }) data.Add(style, fullLinks, mode);
        return data;
    }

    [Theory]
    [MemberData(nameof(OtherForms))]
    public void ALinkInTheOtherFormFollowsItsRecord(PluginStyle style, bool fullLinks, string mode)
    {
        var own = new OwnLinks(style, fullLinks, FullRecords: !fullLinks);
        foreach (var trial in new[] { SnapLinks, FormList, AliasCondition }.Where(t => mode != "new" || !CantBeNew(t.Type)))
            Assert.Null(CopyOne(trial, mode, own));
    }

    // Where BuildKit can't renumber a field, the copy stops and names the link.
    [Theory]
    [MemberData(nameof(OtherForms))]
    public void ALinkInTheOtherFormStopsInAFieldThatCannotBeRenumbered(PluginStyle style, bool fullLinks, string mode)
    {
        var own = new OwnLinks(style, fullLinks, FullRecords: !fullLinks);
        var stopped = CopyOne(NavigationMap, mode, own);
        Assert.StartsWith("stopped: InvalidOperationException: NAVI ", stopped);
        Assert.Contains($"NVMI holds {own.Links | 0x900:X8}, a link to Donor.esm's own record 000900:Donor.esm, while Donor.esm stores that record as {own.Records | 0x900:X8}, and BuildKit can't renumber the links in this field: leave this record out", stopped);
    }

    // A donor that has its records and its links in one form is right, whichever form that is.
    [Theory]
    [InlineData(PluginStyle.Light, false)]
    [InlineData(PluginStyle.Light, true)]
    [InlineData(PluginStyle.Medium, false)]
    [InlineData(PluginStyle.Medium, true)]
    public void ADonorWithOneFormCopies(PluginStyle style, bool full)
    {
        foreach (var trial in new[] { SnapLinks, FormList, AliasCondition })
            foreach (var mode in new[] { "override", "changed" })
                Assert.Null(CopyOne(trial, mode, new OwnLinks(style, full, full)));
    }

    // The new plugin doesn't have the donor as a master, so it can't have the link.
    [Theory]
    [InlineData(PluginStyle.Light, "override")]
    [InlineData(PluginStyle.Light, "changed")]
    [InlineData(PluginStyle.Medium, "override")]
    [InlineData(PluginStyle.Medium, "changed")]
    public void ALinkInTheOtherFormStopsWhenTheDonorIsNoMaster(PluginStyle style, string mode)
    {
        var own = new OwnLinks(style, FullLinks: true, Listed: false);
        Assert.Contains("XSL1 holds a link to 000900:Donor.esm that Mutagen doesn't list, and Donor.esm isn't one of Out.esm's masters", CopyOne(SnapLinks, mode, own));
        // Mutagen lists this one, so the check of the allowed masters stops it. Its second line names the link.
        Assert.StartsWith("stopped: InvalidOperationException: 1 links in the copies point outside A.esm, B.esm", CopyOne(FormList, mode, own));
    }

    // A full donor whose links to its own records are in the light form, as when a light plugin was made full. The number then reads
    // as a record of the first light plugin among the new plugin's masters.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    [InlineData("new")]
    public void ALightLinkOfAFullDonorFollowsItsRecord(string mode)
    {
        using var temp = new TempDir();
        ModKey light = ModKey.FromFileName("Light.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey item, key, far;
        using (var game = new GameData(temp.Path))
        {
            var l = Plugin.New("Light.esm", PluginStyle.Light, "test", "a light plugin");
            l.Keywords.AddNew("Before");
            PluginWriter.Write(l, temp.Path, game, Fixtures.NoGapCheck);
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "full donor");
            key = d.Keywords.AddNew("Own").FormKey;
            far = new FormKey(donor, 0x1801);   // too large for a light plugin
            d.Keywords.Add(new Keyword(far, StarfieldRelease.Starfield) { EditorID = "Far" });
            var m = d.MiscItems.AddNew("Item");
            (m.Keywords, item) = ([key.ToLink<IKeywordGetter>(), far.ToLink<IKeywordGetter>()], m.FormKey);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        var path = Path.Combine(temp.Path, "Donor.esm");
        static byte[] Field(string plugin) => RawPlugin.Read(plugin).Records().Single(r => r.Type == "MISC").Subrecords().Single(s => s.Sig == "KWDA").Data;
        var raw = RawPlugin.Read(path);
        var r = raw.Records().Single(r => r.Type == "MISC");
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(r.Subrecords().Select(s => s.Sig == "KWDA" ? ("KWDA", U(0xFE000800, 0x1801)) : s)) });
        raw.Write(path);
        using var data = new GameData(temp.Path);
        data.Open("Light.esm");
        data.Open("Donor.esm");
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        if (mode == "new")
        {
            var made = RecordCopy.AsNew(mod, data, path, [(new CopyRecord(key, "KYWD", "Own"), "NewOwn"), (new CopyRecord(far, "KYWD", "Far"), "NewFar"), (new CopyRecord(item, "MISC", "Item"), "NewItem")]);
            var file = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [light] });
            Assert.Equal(U(made.NewKey("NewOwn").ID, made.NewKey("NewFar").ID), Field(file));
            return;
        }
        var plan = RecordCopy.Override(mod, data, path, [new CopyRecord(item, "MISC", "Item")], [light, donor]);
        if (mode == "changed") { mod.MiscItems.Single().Value = 7; plan.Declare(item, "DATA"); }
        Assert.Equal(U(0x800, 0x1801), Field(PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [light, donor] })));
    }

    // The full form of a light donor's record is a likely plain number too, here an item's value. Mutagen's write shows that it isn't a link.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlainNumberInTheFullFormStays(bool changed)
    {
        using var temp = new TempDir();
        ModKey first = ModKey.FromFileName("First.esm"), light = ModKey.FromFileName("Light.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey item;
        using (var game = new GameData(temp.Path))
        {
            foreach (var (name, style) in new[] { ("First.esm", PluginStyle.Full), ("Light.esm", PluginStyle.Light) })
            {
                var m = Plugin.New(name, style, "test", "master");
                m.Keywords.AddNew("K" + style);
                PluginWriter.Write(m, temp.Path, game, Fixtures.NoGapCheck);
            }
            game.Open("First.esm");
            var d = Plugin.New("Donor.esm", PluginStyle.Light, "test", "donor");
            var k = d.Keywords.AddNew("Own");
            var i = d.MiscItems.AddNew("Item");
            (i.Value, i.Keywords, item) = (0x01000800, [k.ToLink<IKeywordGetter>()], i.FormKey);
            PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [first] });
        }
        using var data = new GameData(temp.Path);
        foreach (var m in new[] { first, light, donor }) data.Open(m.FileName);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        var plan = RecordCopy.Override(mod, data, Path.Combine(temp.Path, "Donor.esm"), [new CopyRecord(item, "MISC", "Item")], [first, light, donor]);
        if (changed) { mod.MiscItems.Single().EditorID = "Changed"; plan.Declare(item, "EDID"); }
        var written = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [first, light, donor] });
        var fields = RawPlugin.Read(written).Records().Single(r => r.Type == "MISC").Subrecords().ToDictionary(s => s.Sig, s => s.Data);
        Assert.Equal(U(0xFE001800), fields["KWDA"]);
        Assert.Equal(0x01000800, BitConverter.ToInt32(fields["DATA"]));
    }

    // Mutagen can't write a legendary item's INAM, so nothing shows whether the number in it is a link. The record links to it in ANAM.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    public void ANumberInTheOtherFormStopsWhereMutagenDoesNotWriteTheField(string mode)
    {
        var own = new OwnLinks(PluginStyle.Light, FullLinks: true);
        Assert.Equal("stopped: InvalidOperationException: LGDI 000900:B.esm (Record0): INAM holds 02000900 at byte 0. That is Donor.esm's own record 000900:Donor.esm in the form that its records don't have, or only a number, " +
            "and Mutagen doesn't write this field as Donor.esm has it, so BuildKit can't tell which: leave this record out",
            CopyOne(new Trial("LGDI", "own", [("ANAM", U(0)), ("INAM", U(0x02000900, 0, 0))], 0, [0]), mode, own));
    }

    // The same when the builder took the link out and the finished plugin doesn't have the donor as a master.
    [Fact]
    public void APlainNumberStaysWhenTheDonorIsNoMaster()
    {
        using var temp = new TempDir();
        ModKey first = ModKey.FromFileName("First.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey item;
        using (var game = new GameData(temp.Path))
        {
            var m = Plugin.New("First.esm", PluginStyle.Full, "test", "master");
            var kept = m.Keywords.AddNew("Kept");
            PluginWriter.Write(m, temp.Path, game, Fixtures.NoGapCheck);
            game.Open("First.esm");
            var d = Plugin.New("Donor.esm", PluginStyle.Light, "test", "donor");
            var k = d.Keywords.AddNew("Own");
            var i = d.MiscItems.AddNew("Item");
            (i.Value, i.Keywords, item) = (0x01000800, [kept.ToLink<IKeywordGetter>(), k.ToLink<IKeywordGetter>()], i.FormKey);
            PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [first] });
        }
        using var data = new GameData(temp.Path);
        data.Open("First.esm");
        data.Open("Donor.esm");
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        var made = RecordCopy.AsNew(mod, data, Path.Combine(temp.Path, "Donor.esm"), [(new CopyRecord(item, "MISC", "Item"), "NewItem")], [first, donor]);
        mod.MiscItems.Single().Keywords!.RemoveAt(1);
        foreach (var sig in new[] { "KWDA", "KSIZ" }) made.Declare(made.NewKey("NewItem"), sig);
        var written = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [first] });
        var fields = RawPlugin.Read(written).Records().Single(r => r.Type == "MISC").Subrecords().ToDictionary(s => s.Sig, s => s.Data);
        Assert.Equal(U(0x800), fields["KWDA"]);
        Assert.Equal(0x01000800, BitConverter.ToInt32(fields["DATA"]));
    }

    // Mutagen writes -0.0 as 0.0, so its write of a door's destination differs from the donor's in more than the link, but it shows the link.
    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    public void ALinkBesideAValueThatMutagenWritesOtherwiseFollowsItsRecord(string mode) =>
        Assert.Null(CopyOne(new Trial("REFR", "door", [("XTEL", U(0, 0, 0, 0, 0x80000000, 0, 0, 0, 0))], 0, [0]), mode, new OwnLinks(PluginStyle.Light, FullLinks: true)));

    // A donor without a full master: the other form of its record 800 is 00000800, which is 2048 as a plain number.
    [Theory]
    [InlineData(false, false, 0xFE001800u, 2048)]
    [InlineData(false, true, 0xFE001800u, 2048)]
    [InlineData(true, false, 0xFE001800u, 2049)]
    [InlineData(true, true, 0xFE001800u, 2049)]
    public void APlainNumberIsNotTakenForALinkInTheOtherForm(bool otherForm, bool changed, uint keyword, int value)
    {
        using var temp = new TempDir();
        ModKey light = ModKey.FromFileName("Light.esm"), donor = ModKey.FromFileName("Donor.esm");
        FormKey item;
        using (var game = new GameData(temp.Path))
        {
            var l = Plugin.New("Light.esm", PluginStyle.Light, "test", "another light plugin");
            l.Keywords.AddNew("Before");
            PluginWriter.Write(l, temp.Path, game, Fixtures.NoGapCheck);
            var d = Plugin.New("Donor.esm", PluginStyle.Light, "test", "donor without masters");
            var k = d.Keywords.AddNew("Own");
            var m = d.MiscItems.AddNew("Item");
            (m.Value, m.Keywords, item) = (value, [k.ToLink<IKeywordGetter>()], m.FormKey);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        var path = Path.Combine(temp.Path, "Donor.esm");
        static byte[] Field(string plugin, string sig) => RawPlugin.Read(plugin).Records().Single(r => r.Type == "MISC").Subrecords().Single(s => s.Sig == sig).Data;
        Assert.Equal(U(0xFE000800), Field(path, "KWDA"));
        if (otherForm)
        {
            var raw = RawPlugin.Read(path);
            var r = raw.Records().Single(r => r.Type == "MISC");
            raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(r.Subrecords().Select(s => s.Sig == "KWDA" ? ("KWDA", U(0x800)) : s)) });
            raw.Write(path);
        }
        using var data = new GameData(temp.Path);
        data.Open("Light.esm");
        data.Open("Donor.esm");
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");
        var plan = RecordCopy.Override(mod, data, path, [new CopyRecord(item, "MISC", "Item")], [light, donor]);
        if (changed) { mod.MiscItems.Single().EditorID = "Changed"; plan.Declare(item, "EDID"); }
        var written = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = [light, donor] });
        Assert.Equal(U(keyword), Field(written, "KWDA"));
        Assert.Equal(value, BitConverter.ToInt32(Field(written, "DATA")));
    }
}

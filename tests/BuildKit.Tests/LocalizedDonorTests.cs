using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

// RecordCopy.Override straight from a localized master, for its own records (since 0.10.1), as an edit of one of the game's
// records needs. All plugins are made up and written by the tests.
public class LocalizedDonorTests
{
    static readonly ModKey Base = ModKey.FromFileName("Base.esm");

    /// <summary>Base.esm, localized. "Eel" is 4 bytes as a text and as a string ID. BaseNoText has the string ID 0 and
    /// BaseLost one that is in no table.</summary>
    static string Master(string dir)
    {
        using var game = new GameData(dir);
        var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "localized master", localized: true);
        foreach (var (id, name) in new[] { ("BaseEel", "Eel"), ("BaseLamp", "Old brass lamp"), ("BaseNoText", "x"), ("BaseLost", "y") })
        {
            var item = b.MiscItems.AddNew(id);
            item.Name = Localized.Text(name);
            item.Value = 7;
        }
        b.Npcs.AddNew("BaseNpc").Name = Localized.Text("Ann Example");   // stored compressed
        var cell = new Cell(b) { EditorID = "BaseCell", Flags = Cell.Flag.IsInteriorCell, Name = Localized.Text("Boiler room") };
        cell.Temporary.Add(new PlacedObject(b) { EditorID = "BasePlaced" });
        Fixtures.AddInteriorCell(b, cell);
        var world = b.Worldspaces.AddNew("BaseWorld");
        world.TopCell = new Cell(b) { EditorID = "BaseWorldTop" };
        var path = PluginWriter.Write(b, dir, game, Fixtures.NoGapCheck);
        var raw = RawPlugin.Read(path);
        RawRecord Named(string edid, uint id)
        {
            var r = raw.Records().Single(r => Edid(r) == edid);
            return r.WithSubrecords(r.Subrecords().Select(s => s.Sig == "FULL" ? (s.Sig, BitConverter.GetBytes(id)) : s));
        }
        raw.Splice(new[] { Named("BaseNoText", 0), Named("BaseLost", 0x00ABCDEF) }.ToDictionary(r => r.FormId));
        raw.Write(path);
        return path;
    }

    static string Edid(RawRecord r) => r.Subrecords().Where(s => s.Sig == "EDID").Select(s => System.Text.Encoding.ASCII.GetString(s.Data).TrimEnd('\0')).FirstOrDefault() ?? "";

    static RawRecord Stored(string path, string edid) => RawPlugin.Read(path).Records().Single(r => Edid(r) == edid);

    static CopyRecord Entry(string master, string edid, FormKey? parent = null, bool isParent = false) =>
        Stored(master, edid) is var r ? new CopyRecord(new FormKey(Base, r.FormId), r.Type, edid, parent, isParent) : null!;

    static string Build(string dir, string master, CopyRecord[] list, Action<StarfieldMod, CopyPlan>? change = null)
    {
        using var game = new GameData(dir);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var plan = RecordCopy.Override(mod, game, master, list, [Base]);
        change?.Invoke(mod, plan);
        return PluginWriter.Write(mod, Path.Combine(dir, "out"), game, Fixtures.NoGapCheck);
    }

    static void SameButForFull(RawRecord theirs, RawRecord ours, string text, params string[] changed)
    {
        Assert.Equal(theirs.Subrecords().Select(s => s.Sig), ours.Subrecords().Select(s => s.Sig));
        foreach (var (a, b) in theirs.Subrecords().Zip(ours.Subrecords()))
            if (a.Sig == "FULL") Assert.Equal(text + "\0", System.Text.Encoding.UTF8.GetString(b.Data));
            else if (changed.Contains(a.Sig)) Assert.NotEqual(a.Data, b.Data);
            else Assert.Equal(a.Data, b.Data);
        Assert.Equal(theirs.Bytes.AsSpan(8, 16).ToArray(), ours.Bytes.AsSpan(8, 16).ToArray());   // flags, FormID, stamp, form version
    }

    [Theory]
    [InlineData("BaseEel", "Eel")]
    [InlineData("BaseLamp", "Old brass lamp")]
    [InlineData("BaseNoText", "")]
    public void AnEditedRecordHasTheTextAndTheMastersOtherBytes(string edid, string text)
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        var entry = Entry(master, edid);
        SameButForFull(Stored(master, edid), Stored(Build(temp.Path, master, [entry]), edid), text);
        var path = Build(temp.Path, master, [entry], (mod, plan) =>
        {
            mod.MiscItems.Single().Value = 9;
            plan.Declare(entry.FormKey, "DATA");
        });
        SameButForFull(Stored(master, edid), Stored(path, edid), text, "DATA");
        Assert.Equal(["Base.esm"], GameData.HeaderMasters(path));
    }

    [Fact]
    public void AnUndeclaredChangeAndAChangedTextAreCheckedAsUsual()
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        var entry = Entry(master, "BaseLamp");
        Assert.Contains("DATA #1 differs from Base.esm's and isn't declared", Assert.Throws<InvalidOperationException>(() =>
            Build(temp.Path, master, [entry], (mod, _) => mod.MiscItems.Single().Value = 9)).Message);
        void Rename(StarfieldMod mod) => mod.MiscItems.Single().Name = "New lamp";
        Assert.Contains("FULL #1 differs from Base.esm's and isn't declared", Assert.Throws<InvalidOperationException>(() =>
            Build(temp.Path, master, [entry], (mod, _) => Rename(mod))).Message);
        var path = Build(temp.Path, master, [entry], (mod, plan) => { Rename(mod); plan.Declare(entry.FormKey, "FULL"); });
        SameButForFull(Stored(master, "BaseLamp"), Stored(path, "BaseLamp"), "New lamp");
    }

    [Fact]
    public void AStringIdWithNoTextGivesAnEmptyTextAndANote()
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        var entry = Entry(master, "BaseLost");
        var (path, old, report) = ("", Console.Out, new StringWriter());
        Console.SetOut(report);
        try { path = Build(temp.Path, master, [entry]); } finally { Console.SetOut(old); }
        Assert.Contains("FULL holds the string ID 00ABCDEF, which has no English text in Base.esm's string tables", report.ToString());
        Assert.Contains("1 with English text in place of string IDs", report.ToString());
        SameButForFull(Stored(master, "BaseLost"), Stored(path, "BaseLost"), "");
    }

    [Fact]
    public void ACompressedRecordAndAnInteriorCellWithAPlacedObjectAreCopied()
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        Assert.True(Stored(master, "BaseNpc").IsCompressed);
        var cell = Entry(master, "BaseCell", isParent: true);
        var path = Build(temp.Path, master, [Entry(master, "BaseNpc"), cell, Entry(master, "BasePlaced", cell.FormKey)]);
        SameButForFull(Stored(master, "BaseNpc"), Stored(path, "BaseNpc"), "Ann Example");
        SameButForFull(Stored(master, "BaseCell"), Stored(path, "BaseCell"), "Boiler room");
        Assert.Equal(Stored(master, "BasePlaced").Bytes, Stored(path, "BasePlaced").Bytes);
    }

    [Fact]
    public void APackageStoredInAnotherOrderKeepsIt()
    {
        using var temp = new TempDir();
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "localized master", localized: true);
            var package = b.Packages.AddNew("BasePackage");
            RecordEditsTests.AddInputs(package, sameTypes: false);
            // Mutagen's zero byte for input 2 then stands where the master has the 4 bytes of input 1.
            package.Data[2] = new PackageDataBool { Data = false };
            b.MiscItems.AddNew("BaseItem").Name = Localized.Text("So that there are string tables");
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        var master = Path.Combine(temp.Path, "Base.esm");
        RecordEditsTests.StoreInputsMoved(master);
        var entry = Entry(master, "BasePackage");
        var path = Build(temp.Path, master, [entry], (mod, plan) =>
        {
            RecordEditsTests.AddCondition(mod.Packages.Single());
            plan.Declare(entry.FormKey, "CTDA");
            plan.Declare(entry.FormKey, "CITC");
        });
        var (theirs, ours) = (Stored(master, "BasePackage").Subrecords(), Stored(path, "BasePackage").Subrecords());
        ours.RemoveAt(theirs.FindLastIndex(s => s.Sig == "CTDA") + 1);
        Assert.Equal(theirs, ours, RecordEditsTests.SameSubrecord);
    }

    InvalidOperationException Refused(string dir, string master, CopyRecord entry, IEnumerable<ModKey>? masters, params string[] open)
    {
        using var game = new GameData(dir);
        foreach (var m in open) game.Open(m);
        return Assert.Throws<InvalidOperationException>(() =>
            RecordCopy.Override(Plugin.New("Out.esm", PluginStyle.Full, "test", "out"), game, master, [entry], masters));
    }

    [Fact]
    public void RefusesWhatCantBeAnEditOfTheMastersRecord()
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        var lamp = Entry(master, "BaseLamp");
        Assert.Contains("or Base.esm named in masters", Refused(temp.Path, master, lamp, null).Message);
        Assert.Contains("isn't one of Base.esm's GLOB records; check its FormKey and type", Refused(temp.Path, master, lamp with { Type = "GLOB" }, [Base]).Message);
        Assert.Contains("none in a worldspace", Refused(temp.Path, master, Entry(master, "BaseWorldTop"), [Base]).Message);

        // A plugin opened after the master changes the lamp too: its copy is the one to edit.
        using (var game = new GameData(temp.Path))
        {
            var later = Plugin.New("Later.esm", PluginStyle.Full, "test", "changes the lamp");
            var changed = game.Open("Base.esm").MiscItems.Single(m => m.EditorID == "BaseLamp").DeepCopy();
            changed.Value = 100;
            later.MiscItems.Add(changed);
            PluginWriter.Write(later, temp.Path, game, Fixtures.NoGapCheck);
        }
        Assert.Contains("BaseLamp) is also in Later.esm, which you opened after Base.esm", Refused(temp.Path, master, lamp, [Base], "Base.esm", "Later.esm").Message);
        using (var game = new GameData(temp.Path))
        {
            game.Open("Later.esm");
            RecordCopy.Override(Plugin.New("Out.esm", PluginStyle.Full, "test", "out"), game, master, [Entry(master, "BaseEel")], [Base]);   // not in Later.esm
        }

        Directory.Delete(Path.Combine(temp.Path, "Strings"), true);
        Assert.Contains("Base.esm is localized, and its string tables aren't beside it", Refused(temp.Path, master, lamp, [Base]).Message);
    }
}

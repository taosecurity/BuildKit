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

        // The worldspace's own copy would bring the cells in it.
        Assert.Contains("holds other records in Base.esm", Refused(temp.Path, master, Entry(master, "BaseWorld"), [Base]).Message);

        // Tables in other languages only would give every copy blank text.
        foreach (var english in Directory.GetFiles(Path.Combine(temp.Path, "Strings"), "*_en.*")) File.Delete(english);
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(temp.Path, "Strings"), "Base_de.*"));
        Assert.Contains("Base.esm is localized, and its English string tables aren't beside it", Refused(temp.Path, master, lamp, [Base]).Message);
        Directory.Delete(Path.Combine(temp.Path, "Strings"), true);
        Assert.Contains("Base.esm is localized, and its English string tables aren't beside it", Refused(temp.Path, master, lamp, [Base]).Message);
    }

    // The plugin's own last release, open in game (as a master of a patch for it, for example), isn't a later plugin's change.
    [Fact]
    public void AnEarlierBuildOfTheSamePluginDoesNotStopTheCopy()
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        var lamp = Entry(master, "BaseLamp");
        File.Copy(Build(temp.Path, master, [lamp], (mod, plan) =>
        {
            mod.MiscItems.Single().Value = 9;
            plan.Declare(lamp.FormKey, "DATA");
        }), Path.Combine(temp.Path, "Out.esm"));
        using var game = new GameData(temp.Path);
        game.Open("Out.esm");
        var next = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        RecordCopy.Override(next, game, master, [lamp], [Base]);
        Assert.Equal(7, next.MiscItems.Single().Value);
    }

    /// <summary>Later.esm: a partial form of BaseCell with a placed object of its own, as the game's DLCs store a master's
    /// cell they add to. With more, the partial form has a name too.</summary>
    static void PartialCell(string dir, bool more)
    {
        using var game = new GameData(dir);
        var key = game.Open("Base.esm").Cells.SelectMany(b => b.SubBlocks).SelectMany(s => s.Cells).Single(c => c.EditorID == "BaseCell").FormKey;
        var later = Plugin.New("Later.esm", PluginStyle.Full, "test", "adds to the cell");
        var cell = new Cell(key, StarfieldRelease.Starfield) { EditorID = "BaseCell", Name = "Engine room" };
        cell.Temporary.Add(new PlacedObject(later) { EditorID = "LaterPlaced" });
        Fixtures.AddInteriorCell(later, cell);
        var path = PluginWriter.Write(later, dir, game, Fixtures.NoGapCheck);
        var raw = RawPlugin.Read(path);
        var r = raw.Records().Single(r => Edid(r) == "BaseCell");
        r = r.WithSubrecords(r.Subrecords().Where(s => s.Sig == "EDID" || more && s.Sig == "FULL"));
        BitConverter.TryWriteBytes(r.Bytes.AsSpan(8), r.Flags | 0x4000);
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r with { Flags = r.Flags | 0x4000 } });
        raw.Write(path);
    }

    [Fact]
    public void ALaterPartialFormStopsTheCopyOnlyWhenItChangesSomething()
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        var cell = Entry(master, "BaseCell");
        PartialCell(temp.Path, more: false);
        using (var game = new GameData(temp.Path))
        {
            game.Open("Later.esm");
            var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
            RecordCopy.Override(mod, game, master, [cell], [Base]);
            SameButForFull(Stored(master, "BaseCell"), Stored(PluginWriter.Write(mod, Path.Combine(temp.Path, "out"), game, Fixtures.NoGapCheck), "BaseCell"), "Boiler room");
        }
        PartialCell(temp.Path, more: true);
        var message = Refused(temp.Path, master, cell, [Base], "Later.esm").Message;
        Assert.Contains("BaseCell) is also in Later.esm, which you opened after Base.esm, as a partial form with only its FULL", message);
        Assert.DoesNotContain("Copy the record from", message);
        // The way out that the message gives: a partial form from the later plugin, with the builder's change to its field.
        Assert.Contains("To change only what Later.esm holds, name Later.esm as the donor", message);
        using var data = new GameData(temp.Path);
        data.Open("Later.esm");
        var partial = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var plan = RecordCopy.Override(partial, data, Path.Combine(temp.Path, "Later.esm"), [cell]);
        partial.Cells.Records.Single().SubBlocks.Single().Cells.Single().Name = "Pump room";
        plan.Declare(cell.FormKey, "FULL");
        var stored = Stored(PluginWriter.Write(partial, Path.Combine(temp.Path, "out"), data, Fixtures.NoGapCheck), "BaseCell");
        Assert.NotEqual(0u, stored.Flags & 0x4000);
        Assert.Equal(["EDID", "FULL"], stored.Subrecords().Select(s => s.Sig));
        Assert.Equal("Pump room\0"u8.ToArray(), stored.Subrecords().Single(s => s.Sig == "FULL").Data);
    }

    // The item's value is the same number as the FormID the master stores for its keyword. It stays, also when the builder declares
    // DATA for a copy that didn't change, as BuildKit asked for before 0.11.1.
    [Fact]
    public void ANumberEqualToALinksFormIdStaysInAnUnchangedCopy()
    {
        using var temp = new TempDir();
        var other = ModKey.FromFileName("Other.esm");
        using (var game = new GameData(temp.Path))
        {
            var o = Plugin.New("Other.esm", PluginStyle.Full, "test", "other");
            o.Globals.AddNew("OtherGlobal");
            PluginWriter.Write(o, temp.Path, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(temp.Path))
        {
            game.Open("Other.esm");
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "localized master", localized: true);
            var keyword = b.Keywords.AddNew("BaseKeyword");
            var item = b.MiscItems.AddNew("BaseItem");
            item.Name = Localized.Text("Old brass lamp");
            item.Keywords = [keyword.ToLink<IKeywordGetter>()];
            item.Value = (int)(0x01000000 | keyword.FormKey.ID);
            PluginWriter.Write(b, temp.Path, game, new WriteOptions { GapCheck = false, Masters = [other] });
        }
        var master = Path.Combine(temp.Path, "Base.esm");
        var stored = Stored(master, "BaseItem");
        var entry = new CopyRecord(new FormKey(Base, stored.FormId & 0xFFFFFF), "MISC", "BaseItem");
        string Copied(bool declare)
        {
            using var game = new GameData(temp.Path);
            game.Open("Other.esm");
            var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
            var plan = RecordCopy.Override(mod, game, master, [entry], [Base, other]);
            if (declare) plan.Declare(entry.FormKey, "DATA");
            return PluginWriter.Write(mod, Path.Combine(temp.Path, "out"), game, new WriteOptions { GapCheck = false, Masters = [Base, other] });
        }
        foreach (var declare in new[] { false, true })
        {
            var ours = Stored(Copied(declare), "BaseItem").Subrecords();
            Assert.Equal(stored.Subrecords().Single(s => s.Sig == "DATA").Data, ours.Single(s => s.Sig == "DATA").Data);
            Assert.Equal(BitConverter.ToUInt32(stored.Subrecords().Single(s => s.Sig == "KWDA").Data) & 0xFFFFFF, BitConverter.ToUInt32(ours.Single(s => s.Sig == "KWDA").Data));
        }
    }

    // A record with two names, its own before the one in its components. Mutagen writes them the other way around, so each string ID
    // stands where Mutagen has the other's text, and BuildKit can't tell which text belongs where.
    [Fact]
    public void TextsThatMutagenWritesInAnotherOrderStopAndCanBeDeclared()
    {
        using var temp = new TempDir();
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "localized master", localized: true);
            var item = b.MiscItems.AddNew("BaseItem");
            item.Name = Localized.Text("Old brass lamp");
            item.Components.Add(new FullNameComponent { Name = Localized.Text("Lamp") });
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        var master = Path.Combine(temp.Path, "Base.esm");
        var raw = RawPlugin.Read(master);
        var r = raw.Records().Single();
        var fields = r.Subrecords().ToList();
        var last = fields.FindLastIndex(s => s.Sig == "FULL");
        fields.Insert(1, fields[last]);
        fields.RemoveAt(last + 1);
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(fields) });
        raw.Write(master);
        var entry = Entry(master, "BaseItem");
        Assert.EndsWith("read back from Out.esm it isn't Base.esm's record with your changes. BuildKit couldn't tell where the text belongs in it; declare these with CopyPlan.Declare to take Mutagen's version of them: FULL",
            Assert.Throws<InvalidOperationException>(() => Build(temp.Path, master, [entry])).Message);
        var declared = Stored(Build(temp.Path, master, [entry], (_, plan) => plan.Declare(entry.FormKey, "FULL")), "BaseItem").Subrecords();
        Assert.Equal(["Lamp\0", "Old brass lamp\0"], declared.Where(s => s.Sig == "FULL").Select(s => System.Text.Encoding.UTF8.GetString(s.Data)));
        Assert.Equal("BFCB", declared[declared.FindIndex(s => s.Sig == "FULL") - 1].Sig);   // the first is the component's
    }

    [Fact]
    public void ATerminalWithAnActivateTextIsRefused()
    {
        using var temp = new TempDir();
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "localized master", localized: true);
            b.Terminals.AddNew("BaseTerminal").Name = Localized.Text("Old terminal");
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        var master = Path.Combine(temp.Path, "Base.esm");
        var entry = Entry(master, "BaseTerminal");
        SameButForFull(Stored(master, "BaseTerminal"), Stored(Build(temp.Path, master, [entry]), "BaseTerminal"), "Old terminal");
        var raw = RawPlugin.Read(master);
        var r = raw.Records().Single();
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(r.Subrecords().Append(("ATTX", BitConverter.GetBytes(1u)))) });
        raw.Write(master);
        Assert.Contains("BaseTerminal): its activate text (ATTX) is a string ID", Assert.Throws<InvalidOperationException>(() => Build(temp.Path, master, [entry])).Message);
    }

    // Other texts that Mutagen has no property for: the name of three record types, and those in the components of a type whose
    // components it doesn't read (PACK). It reads the components of a COBJ, so a name there is copied.
    [Theory]
    [InlineData("CLFM", null, "FULL", "name")]
    [InlineData("COBJ", null, "FULL", "name")]
    [InlineData("LCRT", null, "FULL", "name")]
    [InlineData("PACK", "TESFullName_Component", "FULL", "name")]
    [InlineData("PACK", "BGSSpaceshipHullCode_Component", "HULL", "hull code")]
    [InlineData("COBJ", "TESFullName_Component", "FULL", null)]
    public void ATextThatMutagenCantReadIsRefused(string type, string? component, string sig, string? refused)
    {
        using var temp = new TempDir();
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "localized master", localized: true);
            b.MiscItems.AddNew("BaseMisc").Name = Localized.Text("Old lamp");   // string ID 1
            _ = type switch
            {
                "CLFM" => b.Colors.AddNew("BaseRecord").FormKey,
                "COBJ" => b.ConstructibleObjects.AddNew("BaseRecord").FormKey,
                "LCRT" => b.LocationReferenceTypes.AddNew("BaseRecord").FormKey,
                _ => b.Packages.AddNew("BaseRecord").FormKey,
            };
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        var master = Path.Combine(temp.Path, "Base.esm");
        var entry = Entry(master, "BaseRecord");
        Build(temp.Path, master, [entry]);   // without the text it copies
        var raw = RawPlugin.Read(master);
        var r = raw.Records().Single(r => r.Type == type);
        var subs = r.Subrecords().ToList();
        subs.InsertRange(1, component == null ? [(sig, BitConverter.GetBytes(1u))]
            : [("BFCB", System.Text.Encoding.ASCII.GetBytes(component + "\0")), (sig, BitConverter.GetBytes(1u)), ("BFCE", [])]);
        raw.Splice(new Dictionary<uint, RawRecord> { [r.FormId] = r.WithSubrecords(subs) });
        raw.Write(master);
        if (refused == null)
            Assert.Equal("Old lamp\0"u8.ToArray(), Stored(Build(temp.Path, master, [entry]), "BaseRecord").Subrecords().Single(s => s.Sig == sig).Data);
        else
            Assert.Contains($"BaseRecord): its {refused} ({sig}) is a string ID that Mutagen can't read", Assert.Throws<InvalidOperationException>(() => Build(temp.Path, master, [entry])).Message);
    }

    // A copy keeps the master's record header, so a header field the builder set isn't a reason to stop.
    [Theory]
    [InlineData("BaseLamp", false)]
    [InlineData("BaseNoText", false)]
    [InlineData("BaseNpc", true)]
    public void AHeaderFieldTheBuilderSetDoesNotStopTheCopy(string edid, bool uncompress)
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        var path = Build(temp.Path, master, [Entry(master, edid)], (mod, _) =>
        {
            var r = mod.EnumerateMajorRecords<IStarfieldMajorRecord>().Single();
            r.FormVersion = 570;
            r.Version2 = 3;
            r.VersionControl = 0x1234;
            if (uncompress) r.MajorRecordFlagsRaw &= ~0x40000;
        });
        Assert.Equal(Stored(master, edid).Bytes[8..24], Stored(path, edid).Bytes[8..24]);
    }

    [Fact]
    public void ATextTheBuilderSetsInPlaceOfALostOneGivesNoNote()
    {
        using var temp = new TempDir();
        var master = Master(temp.Path);
        var entry = Entry(master, "BaseLost");
        var (path, old, report) = ("", Console.Out, new StringWriter());
        Console.SetOut(report);
        try
        {
            path = Build(temp.Path, master, [entry], (mod, plan) => { mod.MiscItems.Single().Name = "Found lamp"; plan.Declare(entry.FormKey, "FULL"); });
        }
        finally { Console.SetOut(old); }
        SameButForFull(Stored(master, "BaseLost"), Stored(path, "BaseLost"), "Found lamp");
        Assert.DoesNotContain("has an empty text there", report.ToString());
    }
}

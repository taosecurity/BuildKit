using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

// RecordCopy.AsNew (since 0.10.0): a donor's records copied as new records of the plugin. All plugins are made up by the
// fixture (no game files).
public sealed class RecordCopyNewFixture : IDisposable
{
    readonly TempDir temp = new();
    public string Dir => temp.Path;
    public string DonorPath => Path.Combine(Dir, "Donor.esm");
    /// <summary>A light donor whose own records are stored in Bethesda's form (FE000800), as the Creation Kit writes them.</summary>
    public string LightDonorPath => Path.Combine(Dir, "DonorFE.esm");
    /// <summary>A light donor whose own records are stored in Mutagen's form (01000800).</summary>
    public string LightDonorFullFormPath => Path.Combine(Dir, "DonorLF.esm");
    public string LocalizedDonorPath => Path.Combine(Dir, "DonorL.esm");
    public FormKey BaseGlobal, BaseList, BaseLine, BaseTopic, BaseQuest, Global, List, Quest, Scene, Topic, Line1, Line2, Word, Misc, Misc2, Unlinked, Cell, Placed;

    // The donor is written without BuildKit's own fixes, as a plugin made by another tool may be.
    static readonly WriteOptions Raw = new() { GapCheck = false, FixEffects = false, FixDialogSubtypes = false, FillBethesdaFields = false, CkFormVersion = false, CompressNpcs = false };

    public RecordCopyNewFixture()
    {
        var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
        BaseGlobal = b.Globals.AddNew("BaseGlobal").FormKey;
        BaseList = b.FormLists.AddNew("BaseList").FormKey;
        var bq = b.Quests.AddNew("BaseQuest");
        var bt = new DialogTopic(b) { EditorID = "BaseTopic" }; bq.DialogTopics.Add(bt);
        var bl = new DialogResponses(b) { EditorID = "BaseLine" }; bt.Responses.Add(bl);
        bt.TopicInfoList = [bl.ToLink<IDialogResponsesGetter>()];
        (BaseQuest, BaseTopic, BaseLine) = (bq.FormKey, bt.FormKey, bl.FormKey);
        using (var game = new GameData(Dir)) PluginWriter.Write(b, Dir, game, Raw);

        // Donor.esm (master Base.esm): its own global, form list (its global, Base's global, itself), quest with a scene, a
        // topic and two lines (the second without an EditorID), a script on the quest with an object property and a struct
        // member that link to its own records, a keyword with empty fields, two misc items, a cell with a placed object;
        // and overrides of BaseList (linking to its own global) and of BaseQuest with its topic and line.
        using (var game = new GameData(Dir))
        {
            var bm = game.Open("Base.esm");
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var g = d.Globals.AddNew("DonorGlobal"); g.Data = 5; Global = g.FormKey;
            Unlinked = d.Globals.AddNew("DonorUnlinked").FormKey;
            var l = d.FormLists.AddNew("DonorList"); List = l.FormKey;
            foreach (var k in new[] { Global, BaseGlobal, List }) l.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(k));
            var q = d.Quests.AddNew("DonorQuest"); q.Name = "Donor quest"; Quest = q.FormKey;
            (q.Aliases ??= new ExtendedList<AQuestAlias>()).Add(new QuestReferenceAlias { ID = 0, Name = "DonorAlias" });
            q.VirtualMachineAdapter = new QuestAdapter();
            q.VirtualMachineAdapter.Scripts.Add(new ScriptEntry
            {
                Name = "DonorQuestScript",
                Properties =
                {
                    new ScriptObjectProperty { Name = "TheGlobal", Object = new FormLink<IStarfieldMajorRecordGetter>(Global) },
                    new ScriptStructProperty
                    {
                        Name = "TheStruct",
                        Members = { new ScriptEntry { Name = "Pair", Properties = { new ScriptObjectProperty { Name = "TheList", Object = new FormLink<IStarfieldMajorRecordGetter>(List) } } } },
                    },
                },
            });
            var s = new Scene(d) { EditorID = "DonorScene" }; s.Quest.SetTo(q); q.Scenes.Add(s); Scene = s.FormKey;
            var t = new DialogTopic(d) { EditorID = "DonorTopic" }; t.Quest.SetTo(q); q.DialogTopics.Add(t); Topic = t.FormKey;
            var i1 = new DialogResponses(d) { EditorID = "DonorLine1" }; t.Responses.Add(i1); Line1 = i1.FormKey;
            var i2 = new DialogResponses(d); t.Responses.Add(i2); Line2 = i2.FormKey;
            t.TopicInfoList = [i1.ToLink<IDialogResponsesGetter>(), i2.ToLink<IDialogResponsesGetter>()];
            Word = d.Keywords.AddNew("DonorWord").FormKey;
            // DonorMisc links to the keyword and its value is the FormID the plugin stores for that keyword; DonorMisc2's
            // value is the FormID of a global it doesn't link to.
            var m = d.MiscItems.AddNew("DonorMisc"); Misc = m.FormKey;
            (m.Keywords ??= []).Add(new FormLink<IKeywordGetter>(Word));
            m.Value = (int)(0x01000000 | Word.ID);
            var m2 = d.MiscItems.AddNew("DonorMisc2"); Misc2 = m2.FormKey;
            m2.Value = (int)(0x01000000 | Unlinked.ID);
            var cell = new Cell(d) { EditorID = "DonorCell", Flags = Mutagen.Bethesda.Starfield.Cell.Flag.IsInteriorCell };
            var p = new PlacedObject(d) { EditorID = "DonorPlaced" }; cell.Temporary.Add(p);
            Fixtures.AddInteriorCell(d, cell); (Cell, Placed) = (cell.FormKey, p.FormKey);
            var over = bm.FormLists.Single().DeepCopy();
            over.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(Global)); d.FormLists.Add(over);
            d.Quests.Add(bm.Quests.Single().DeepCopy());
            PluginWriter.Write(d, Dir, game, Raw);
        }

        foreach (var (path, bethesda) in new[] { (LightDonorPath, true), (LightDonorFullFormPath, false) })
        {
            using var game = new GameData(Dir);
            game.Open("Base.esm");
            var d = Plugin.New(Path.GetFileName(path), PluginStyle.Light, "test", "light donor");
            var g = d.Globals.AddNew("DonorGlobal"); g.Data = 5;
            var l = d.FormLists.AddNew("DonorList");
            foreach (var k in new[] { g.FormKey, BaseGlobal }) l.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(k));
            PluginWriter.Write(d, Dir, game, new WriteOptions { GapCheck = false, BethesdaFormIds = bethesda });
            // A builder meets a donor another tool wrote, so Mutagen doesn't know which form it stores.
            BethesdaFormIds.Disable(d.ModKey);
        }
        using (var game = new GameData(Dir))
        {
            var d = Plugin.New("DonorL.esm", PluginStyle.Full, "test", "localized donor", localized: true);
            d.Globals.AddNew("DonorGlobal");
            PluginWriter.Write(d, Dir, game, Raw);
        }
    }

    public void Dispose() => temp.Dispose();
}

public class RecordCopyNewTests(RecordCopyNewFixture f) : IClassFixture<RecordCopyNewFixture>
{
    static StarfieldMod NewMod(PluginStyle style = PluginStyle.Full, string name = "Out.esm") => Plugin.New(name, style, "test", "copies");

    GameData Game() { var g = new GameData(f.Dir); g.Open("Base.esm"); return g; }

    (CopyRecord, string) GlobalRec => (new CopyRecord(f.Global, "GLOB", "DonorGlobal"), "BejGlobal");
    (CopyRecord, string) ListRec => (new CopyRecord(f.List, "FLST", "DonorList"), "BejList");
    (CopyRecord, string)[] QuestRecs =>
    [
        (new CopyRecord(f.Quest, "QUST", "DonorQuest", IsParent: true), "BejQuest"),
        (new CopyRecord(f.Scene, "SCEN", "DonorScene", f.Quest), "BejScene"),
        (new CopyRecord(f.Topic, "DIAL", "DonorTopic", f.Quest, IsParent: true), "BejTopic"),
        (new CopyRecord(f.Line2, "INFO", null, f.Topic), "BejLine2"),
        (new CopyRecord(f.Line1, "INFO", "DonorLine1", f.Topic), "BejLine1"),
    ];

    InvalidOperationException Refused(params (CopyRecord, string)[] list)
    {
        using var game = Game();
        return Assert.Throws<InvalidOperationException>(() => RecordCopy.AsNew(NewMod(), game, f.DonorPath, list));
    }

    static string Printed(Action a)
    {
        var old = Console.Out;
        var w = new StringWriter();
        Console.SetOut(w);
        try { a(); } finally { Console.SetOut(old); }
        return w.ToString();
    }

    static RawRecord Stored(string path, string edid) => RawPlugin.Read(path).Records().Single(r =>
        r.Subrecords().Any(s => s.Sig == "EDID" && Encoding.ASCII.GetString(s.Data) == edid + "\0"));

    static uint[] Values(RawRecord r, string sig) =>
        r.Subrecords().Where(s => s.Sig == sig).SelectMany(s => s.Data.Chunk(4)).Select(b => BitConverter.ToUInt32(b)).ToArray();

    [Fact]
    public void LinksBetweenTheCopiesFollowThemAndTheRestIsTheDonors()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        mod.Globals.AddNew("BejOwn");   // so the copies get other FormIDs than the donor's records
        var plan = RecordCopy.AsNew(mod, game, f.DonorPath, [ListRec, GlobalRec]);
        Assert.Same(plan, RecordCopy.PlanFor(mod));
        var (list, global) = (plan.NewKey("BejList"), plan.NewKey("BejGlobal"));
        Assert.Equal((mod.ModKey, mod.ModKey), (list.ModKey, global.ModKey));
        Assert.NotEqual(f.Global.ID, global.ID);
        var c = plan.Copies[list];
        Assert.True(c.IsNew);
        Assert.Equal((f.List, "BejList"), (c.DonorFormKey, c.EditorId));
        string path = "";
        var line = Printed(() => path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains("BuildKit: copied 2 records from Donor.esm as new records: 2 the donor's apart from EditorID, FormID and links, 0 with declared changes", line);
        Assert.DoesNotContain("kept as the donor's stored bytes", line);

        using var back = game.OpenPlugin(path);
        Assert.Equal(["BejGlobal", "BejList", "BejOwn"], back.EnumerateMajorRecords().Select(r => r.EditorID).Order());
        // The donor's global becomes the copy, Base's global stays, and the list's link to itself is the new list.
        Assert.Equal([global, f.BaseGlobal, list], back.FormLists.Single().Items.Select(i => i.FormKey));
        Assert.Equal(["Base.esm"], GameData.HeaderMasters(path));   // not the donor
        // Byte for byte the donor's record, but for the name, the FormID and the links.
        var (theirs, ours) = (Stored(f.DonorPath, "DonorGlobal"), Stored(path, "BejGlobal"));
        Assert.Equal(theirs.Bytes.AsSpan(16, 8).ToArray(), ours.Bytes.AsSpan(16, 8).ToArray());   // stamp and form version
        Assert.Equal(theirs.Subrecords().Where(s => s.Sig != "EDID"), ours.Subrecords().Where(s => s.Sig != "EDID"), (x, y) => x.Sig == y.Sig && x.Data.SequenceEqual(y.Data));
        Assert.Equal([0x01000000 | global.ID, f.BaseGlobal.ID, 0x01000000 | list.ID], Values(Stored(path, "BejList"), "LNAM"));
    }

    [Fact]
    public void QuestBringsItsListedChildrenAndItsScriptLinksFollow()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        mod.Globals.AddNew("BejOwn");
        var plan = RecordCopy.AsNew(mod, game, f.DonorPath, [.. QuestRecs, GlobalRec, ListRec]);
        var path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(path);
        var q = back.Quests.Single();
        Assert.Equal((plan.NewKey("BejQuest"), "BejQuest", "Donor quest"), (q.FormKey, q.EditorID, q.Name?.String));
        Assert.Equal(q.FormKey, q.Scenes.Single().Quest.FormKey);
        var t = q.DialogTopics.Single();
        Assert.Equal(q.FormKey, t.Quest.FormKey);
        // The donor's order, whatever the list's; a line without a name in the donor gets its new one.
        FormKey[] lines = [plan.NewKey("BejLine1"), plan.NewKey("BejLine2")];
        Assert.Equal(lines, t.Responses.Select(r => r.FormKey));
        Assert.Equal(lines, t.TopicInfoList!.Select(r => r.FormKey));
        Assert.Equal("EDID", Stored(path, "BejLine2").Subrecords()[0].Sig);
        var props = q.VirtualMachineAdapter!.Scripts.Single().Properties;
        Assert.Equal(plan.NewKey("BejGlobal"), ((IScriptObjectPropertyGetter)props[0]).Object.FormKey);
        var member = ((IScriptStructPropertyGetter)props[1]).Members.Single().Properties.Single();
        Assert.Equal(plan.NewKey("BejList"), ((IScriptObjectPropertyGetter)member).Object.FormKey);
        Assert.DoesNotContain(back.EnumerateFormLinks(), l => l.FormKey.ModKey == f.Global.ModKey);
    }

    [Fact]
    public void AnOverrideInTheDonorBecomesANewRecordToo()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        var plan = RecordCopy.AsNew(mod, game, f.DonorPath, [(new CopyRecord(f.BaseList, "FLST", "BaseList"), "BejBaseList"), GlobalRec]);
        var path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(path);
        var l = back.FormLists.Single();   // no override of BaseList
        Assert.Equal((plan.NewKey("BejBaseList"), "BejBaseList"), (l.FormKey, l.EditorID));
        Assert.Equal([plan.NewKey("BejGlobal")], l.Items.Select(i => i.FormKey));
    }

    [Fact]
    public void OverrideAndNewCopiesShareAPlanAndTwoSetsStayApart()
    {
        using var temp = new TempDir();
        using var game = Game();
        game.Open("Donor.esm");
        var mod = NewMod();
        ModKey[] masters = [f.BaseGlobal.ModKey, f.Global.ModKey];
        var plan = RecordCopy.Override(mod, game, f.DonorPath, [new CopyRecord(f.BaseList, "FLST", "BaseList")], masters);
        Assert.Same(plan, RecordCopy.AsNew(mod, game, f.DonorPath, [ListRec, GlobalRec]));
        // A second copy of the list alone, with the donor as a master: its link to the donor's global stays.
        RecordCopy.AsNew(mod, game, f.DonorPath, [(ListRec.Item1, "BejList2")], masters);
        string path = "";
        var line = Printed(() => path = PluginWriter.Write(mod, temp.Path, game, new WriteOptions { GapCheck = false, Masters = masters }));
        Assert.Contains("BuildKit: copied 1 records from Donor.esm: 1 kept as the donor's stored bytes, 0 rebuilt from its subrecords", line);
        Assert.Contains("BuildKit: copied 3 records from Donor.esm as new records", line);
        using var back = game.OpenPlugin(path);
        IEnumerable<FormKey> Items(string edid) => back.FormLists.Single(l => l.EditorID == edid).Items.Select(i => i.FormKey);
        Assert.Equal([f.Global], Items("BaseList"));   // an override doesn't follow the new copies
        Assert.Equal([plan.NewKey("BejGlobal"), f.BaseGlobal, plan.NewKey("BejList")], Items("BejList"));
        Assert.Equal([f.Global, f.BaseGlobal, plan.NewKey("BejList2")], Items("BejList2"));
    }

    [Fact]
    public void ARecordAlreadyCopiedAsAnOverrideCanBeCopiedAsNewToo()
    {
        using var temp = new TempDir();
        using var game = Game();
        game.Open("Donor.esm");
        var mod = NewMod();
        ModKey[] masters = [f.BaseGlobal.ModKey, f.Global.ModKey];
        var entry = new CopyRecord(f.BaseList, "FLST", "BaseList");
        var plan = RecordCopy.Override(mod, game, f.DonorPath, [entry], masters);
        mod.FormLists.Single().Items.Clear();   // a change to the override doesn't reach the new copy, made from the donor
        plan.Declare(f.BaseList, "LNAM");
        RecordCopy.AsNew(mod, game, f.DonorPath, [(entry, "BejBaseList"), GlobalRec]);
        var path = PluginWriter.Write(mod, temp.Path, game, new WriteOptions { GapCheck = false, Masters = masters });
        using var back = game.OpenPlugin(path);
        Assert.Empty(back.FormLists.Single(l => l.FormKey == f.BaseList).Items);
        Assert.Equal([plan.NewKey("BejGlobal")], back.FormLists.Single(l => l.FormKey == plan.NewKey("BejBaseList")).Items.Select(i => i.FormKey));
        // An override of the same record is still made only once.
        Assert.Contains("is already in Out.esm", Assert.Throws<InvalidOperationException>(() => RecordCopy.Override(mod, game, f.DonorPath, [entry], masters)).Message);
    }

    [Fact]
    public void TheIdLockFileKeepsTheCopiesFormIds()
    {
        using var temp = new TempDir();
        var lockPath = Path.Combine(temp.Path, "ids.lock.json");
        Dictionary<string, uint> Build(string sub, bool reversed)
        {
            using var game = Game();
            var mod = NewMod();
            if (reversed) mod.Globals.AddNew("BejLater");   // takes the FormID a copy had in the first build
            (CopyRecord, string)[] list = [.. QuestRecs, GlobalRec, ListRec];
            var plan = RecordCopy.AsNew(mod, game, f.DonorPath, reversed ? list.Reverse() : list);
            var before = plan.NewKey("BejGlobal");
            plan.Declare(before, "FLTV");
            IdLock.Apply(mod, lockPath);
            if (reversed) Assert.NotEqual(before, plan.NewKey("BejGlobal"));
            Assert.Equal(["FLTV"], plan.Declared(plan.NewKey("BejGlobal")));   // the declaration moved with it
            ((Global)mod.Globals.Single(g => g.FormKey == plan.NewKey("BejGlobal"))).Data = 9;
            var path = PluginWriter.Write(mod, temp.Sub(sub), game, Fixtures.NoGapCheck);
            using var back = game.OpenPlugin(path);
            Assert.Equal([plan.NewKey("BejGlobal"), f.BaseGlobal, plan.NewKey("BejList")], back.FormLists.Single().Items.Select(i => i.FormKey));
            var t = back.Quests.Single().DialogTopics.Single();
            Assert.Equal([plan.NewKey("BejLine1"), plan.NewKey("BejLine2")], t.TopicInfoList!.Select(i => i.FormKey));
            Assert.Equal(t.TopicInfoList!.Select(i => i.FormKey), t.Responses.Select(i => i.FormKey));
            return back.EnumerateMajorRecords().ToDictionary(r => r.EditorID!, r => r.FormKey.ID);
        }
        var first = Build("first", reversed: false);
        var second = Build("second", reversed: true);
        Assert.Equal(7, first.Count);
        foreach (var (name, id) in first) Assert.Equal(id, second[name]);
        Assert.Contains("\"BejLine2\"", File.ReadAllText(lockPath));
    }

    [Fact]
    public void AnUndeclaredChangeStopsTheBuildAndADeclaredOnePasses()
    {
        using var temp = new TempDir();
        using var game = Game();
        (StarfieldMod Mod, CopyPlan Plan, FormKey Key) Start()
        {
            var mod = NewMod();
            var plan = RecordCopy.AsNew(mod, game, f.DonorPath, [GlobalRec]);
            return (mod, plan, plan.NewKey("BejGlobal"));
        }
        var (mod, plan, key) = Start();
        ((Global)mod.Globals.Single()).Data = 7;
        var e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains($"GLOB {key} (BejGlobal, copied from {f.Global}): FLTV #1 differs from Donor.esm's and isn't declared", e.Message);
        plan.Declare(key, "FLTV");
        string path = "";
        var line = Printed(() => path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains("copied 1 records from Donor.esm as new records: 0 the donor's apart from EditorID, FormID and links, 1 with declared changes", line);
        using (var back = game.OpenPlugin(path)) Assert.Equal(7f, ((IGlobalGetter)back.Globals.Single()).Data);
        // The name given to AsNew is part of the copy: another one is a change.
        (mod, plan, key) = Start();
        mod.Globals.Single().EditorID = "BejRenamed";
        e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains("EDID #1 differs", e.Message);
    }

    [Fact]
    public void AFormIdMutagenDoesNotListStopsTheBuildUntilDeclared()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        mod.Globals.AddNew("BejOwn");
        var plan = RecordCopy.AsNew(mod, game, f.DonorPath, [(new CopyRecord(f.Misc2, "MISC", "DonorMisc2"), "BejMisc2")]);
        var key = plan.NewKey("BejMisc2");
        var e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains($"DATA holds Donor.esm's FormID of {f.Unlinked} at byte 0, which Mutagen doesn't list as a link", e.Message);
        Assert.Contains($"CopyPlan.Declare({key}, \"DATA\")", e.Message);
        plan.Declare(key, "DATA");
        var path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(path);
        Assert.Equal(0x01000000u | f.Unlinked.ID, (uint)back.MiscItems.Single().Value);
    }

    // A donor made up for the two tests below: an override of a master's record with the reserved ID 7 (the player's in the
    // game), keywords whose stored FormIDs are 01017473 ("st", type 1, status 1 in script data), 01017400, 01012345 (the
    // quest's script links to it) and 012345FF (that link's bytes read one byte early), and the quest and misc item the
    // test fills in.
    static string OddDonor(string dir, Action<Quest, MiscItem> fill)
    {
        var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
        var g = b.Globals.AddNew("BaseGlobal");
        using (var game = new GameData(dir)) PluginWriter.Write(b, dir, game, Fixtures.NoGapCheck);
        using (var game = new GameData(dir))
        {
            var d = Plugin.New("Odd.esm", PluginStyle.Full, "test", "donor");
            game.Open("Base.esm");
            d.Keywords.Add(new Keyword(new FormKey(b.ModKey, 7), StarfieldRelease.Starfield) { EditorID = "BaseSeven" });
            foreach (var id in new uint[] { 0x17473, 0x17400, 0x12345, 0x2345FF })
                d.Keywords.Add(new Keyword(new FormKey(d.ModKey, id), StarfieldRelease.Starfield) { EditorID = $"DonorWord{id:X}" });
            var q = d.Quests.AddNew("DonorQuest"); q.VirtualMachineAdapter = new QuestAdapter();
            q.VirtualMachineAdapter.Scripts.Add(new ScriptEntry { Name = "DonorQuestScript", Properties =
            {
                new ScriptObjectProperty { Name = "NextQuest", Object = new FormLink<IStarfieldMajorRecordGetter>(g.FormKey) },
                new ScriptObjectProperty { Name = "OtherWord", Alias = -1, Object = new FormLink<IStarfieldMajorRecordGetter>(new FormKey(d.ModKey, 0x12345)) },
            } });
            fill(q, d.MiscItems.AddNew("DonorMisc"));
            return PluginWriter.Write(d, dir, game, Fixtures.NoGapCheck);
        }
    }

    static string WriteCopiesOf(string dir, string donorPath)
    {
        using var game = new GameData(dir);
        game.Open("Base.esm");
        var list = new List<(CopyRecord, string)>();
        using (var donor = game.OpenPlugin(donorPath))
            foreach (var r in donor.EnumerateMajorRecords())
                list.Add((new CopyRecord(r.FormKey, r is IKeywordGetter ? "KYWD" : r is IQuestGetter ? "QUST" : "MISC", r.EditorID), $"Bej{r.EditorID}"));
        var mod = NewMod();
        mod.Globals.AddNew("BejOwn");
        RecordCopy.AsNew(mod, game, donorPath, list);
        return PluginWriter.Write(mod, dir, game, Fixtures.NoGapCheck);
    }

    [Fact]
    public void NumbersWhereNoLinkCanSitDontStopTheBuild()
    {
        using var temp = new TempDir();
        var donorPath = OddDonor(temp.Path, (q, m) =>
        {
            m.Value = 7;   // a small number, not the master's record 7
            // A condition's padding after its operator byte, left over by the tool that wrote it.
            q.DialogConditions.Add(new ConditionFloat { Unknown1 = new byte[] { 0x74, 0x01, 0x01 }, Data = new GetValueConditionData(), ComparisonValue = 1 });
        });
        var quest = Stored(donorPath, "DonorQuest").Subrecords();
        Assert.Equal(0x01017400u, BitConverter.ToUInt32(quest.Single(s => s.Sig == "CTDA").Data));
        Assert.Contains("st\u0001\u0001", Encoding.Latin1.GetString(quest.Single(s => s.Sig == "VMAD").Data));
        var path = WriteCopiesOf(temp.Path, donorPath);
        // The donor's bytes, but for the name and the script's link to the copied keyword.
        var copy = Stored(path, "BejDonorQuest").Subrecords();
        Assert.Equal(quest.Where(s => s.Sig is not ("EDID" or "VMAD")), copy.Where(s => s.Sig is not ("EDID" or "VMAD")), (x, y) => x.Sig == y.Sig && x.Data.SequenceEqual(y.Data));
        using var game = new GameData(temp.Path);
        game.Open("Base.esm");
        using var back = game.OpenPlugin(path);
        Assert.Equal(back.Keywords.Single(k => k.EditorID == "BejDonorWord12345").FormKey,
            ((IScriptObjectPropertyGetter)back.Quests.Single().VirtualMachineAdapter!.Scripts.Single().Properties[1]).Object.FormKey);
    }

    [Theory]
    [InlineData("VMAD")]
    [InlineData("CTDA")]
    public void AFormIdInALinksPlaceStillStopsTheBuild(string sig)
    {
        using var temp = new TempDir();
        var donorPath = OddDonor(temp.Path, (q, m) =>
        {
            // Two numbers that look like an object property's value (no alias, then the FormID).
            if (sig == "VMAD") q.VirtualMachineAdapter!.Scripts[0].Properties.Add(new ScriptIntListProperty { Name = "Numbers", Data = { unchecked((int)0xFFFF0000), 0x01017400 } });
            else q.DialogConditions.Add(new ConditionFloat { Data = new GetStageDoneConditionData { SecondParameter = 0x01017400 }, ComparisonValue = 1 });
        });
        var e = Assert.Throws<InvalidOperationException>(() => WriteCopiesOf(temp.Path, donorPath));
        Assert.Contains($"{sig} holds Odd.esm's FormID of 017400:Odd.esm", e.Message);
    }

    [Fact]
    public void ANumberEqualToALinksFormIdIsNotRenumberedWithIt()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        mod.Globals.AddNew("BejOwn");
        var plan = RecordCopy.AsNew(mod, game, f.DonorPath,
            [(new CopyRecord(f.Word, "KYWD", "DonorWord"), "BejWord"), (new CopyRecord(f.Misc, "MISC", "DonorMisc"), "BejMisc")]);
        Assert.NotEqual(f.Word.ID, plan.NewKey("BejWord").ID);
        // The item also has the keyword, so its value could be a second link to it that Mutagen misses.
        var e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains("(BejMisc, copied from", e.Message);
        Assert.Contains($"DATA holds Donor.esm's FormID of {f.Word} at byte 0, which Mutagen doesn't list as a link there", e.Message);
        Assert.False(File.Exists(Path.Combine(temp.Path, "Out.esm")));   // since 0.10.2 a stopped build leaves no plugin
        plan.Declare(plan.NewKey("BejMisc"), "DATA");
        var path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(path);
        var m = back.MiscItems.Single();
        Assert.Equal(0x01000000u | f.Word.ID, (uint)m.Value);
        Assert.Equal([plan.NewKey("BejWord")], m.Keywords!.Select(k => k.FormKey));
    }

    [Fact]
    public void BuildKitsOwnFixesLeaveNewCopiesAlone()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        RecordCopy.AsNew(mod, game, f.DonorPath, [(new CopyRecord(f.Word, "KYWD", "DonorWord"), "BejWord"), .. QuestRecs, GlobalRec, ListRec]);
        var path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck);
        var (theirs, ours) = (Stored(f.DonorPath, "DonorWord"), Stored(path, "BejWord"));
        Assert.Equal(theirs.Subrecords().Select(s => s.Sig), ours.Subrecords().Select(s => s.Sig));   // no CNAM, TNAM or FNAM filled in
        Assert.Equal(BethesdaFields.MutagenDefaultFormVersion, ours.FormVersion);                     // the donor's form version
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LightDonorAndLightPluginInEitherForm(bool bethesdaForm)
    {
        var donorPath = bethesdaForm ? f.LightDonorPath : f.LightDonorFullFormPath;
        var donor = ModKey.FromFileName(Path.GetFileName(donorPath));
        Assert.Equal(bethesdaForm ? 0xFE000800u : 0x01000800u, Stored(donorPath, "DonorGlobal").FormId);
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod(PluginStyle.Light, "OutLight.esm");
        mod.Globals.AddNew("BejOwn");
        var plan = RecordCopy.AsNew(mod, game, donorPath,
            [(new CopyRecord(new FormKey(donor, 0x800), "GLOB", "DonorGlobal"), "BejGlobal"), (new CopyRecord(new FormKey(donor, 0x801), "FLST", "DonorList"), "BejList")]);
        var path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck);
        Assert.Equal(0xFE000000u | plan.NewKey("BejList").ID, Stored(path, "BejList").FormId);
        Assert.Equal([0xFE000000u | plan.NewKey("BejGlobal").ID, f.BaseGlobal.ID], Values(Stored(path, "BejList"), "LNAM"));
    }

    [Fact]
    public void RefusesWhatItCantCopy()
    {
        Assert.Contains($"BejList points at {f.Global} (one of Donor.esm's own records; list it too)", Refused(ListRec).Message);
        Assert.Contains("cells, worldspaces and the records in them can't be copied as new records", Refused((new CopyRecord(f.Cell, "CELL", "DonorCell"), "BejCell")).Message);
        Assert.Contains("is a REFR; cells, worldspaces", Refused((new CopyRecord(f.Placed, "REFR", "DonorPlaced", f.Cell), "BejPlaced")).Message);
        Assert.Contains($"its quest {f.Quest} isn't in the list", Refused(QuestRecs[1]).Message);
        // A topic whose line list names a line that isn't copied, the donor's own or a master's.
        Assert.Contains($"has the line {f.Line2} in its line list", Refused([.. QuestRecs.Where(r => r.Item2 != "BejLine2"), GlobalRec, ListRec]).Message);
        Assert.Contains($"has the line {f.BaseLine} in its line list", Refused(
            (new CopyRecord(f.BaseQuest, "QUST", "BaseQuest"), "BejQ"), (new CopyRecord(f.BaseTopic, "DIAL", "BaseTopic", f.BaseQuest), "BejT")).Message);
        // The same checks of the list as Override's.
        Assert.Contains("is a GLOB in Donor.esm, listed as QUST", Refused((new CopyRecord(f.Global, "QUST", "DonorGlobal"), "BejGlobal")).Message);
    }

    [Fact]
    public void RefusesABadOrUsedNewName()
    {
        foreach (var bad in new[] { "", "Bej Global", "Bej\u00e9" })
            Assert.Contains("can't be the EditorID of its copy", Refused((GlobalRec.Item1, bad)).Message);
        Assert.Contains("the new EditorID bejglobal is given to two records", Refused(GlobalRec, (ListRec.Item1, "bejglobal")).Message);
        Assert.Contains("is listed twice (to copy it under two names, call AsNew twice)", Refused(GlobalRec, (GlobalRec.Item1, "BejGlobal2")).Message);
        using var game = Game();
        var mod = NewMod();
        mod.Globals.AddNew("BejGlobal");
        var e = Assert.Throws<InvalidOperationException>(() => RecordCopy.AsNew(mod, game, f.DonorPath, [GlobalRec]));
        Assert.Contains("the new EditorID BejGlobal is already in Out.esm", e.Message);
        Assert.Contains("no record was copied as new", Assert.Throws<ArgumentException>(() =>
            RecordCopy.AsNew(mod, game, f.DonorPath, [(GlobalRec.Item1, "BejOther")]).NewKey("BejNone")).Message);
    }

    [Fact]
    public void RefusesALocalizedDonorOrPlugin()
    {
        using var game = Game();
        var rec = (new CopyRecord(new FormKey(ModKey.FromFileName("DonorL.esm"), 0x800), "GLOB", "DonorGlobal"), "BejGlobal");
        Assert.Contains("DonorL.esm is localized", Assert.Throws<InvalidOperationException>(() => RecordCopy.AsNew(NewMod(), game, f.LocalizedDonorPath, [rec])).Message);
        var mod = Plugin.New("OutL.esm", PluginStyle.Full, "test", "copies", localized: true);
        Assert.Contains("OutL.esm is localized", Assert.Throws<InvalidOperationException>(() => RecordCopy.AsNew(mod, game, f.DonorPath, [GlobalRec])).Message);
    }

    static MemorySlice<byte> Refl(uint formId) => new byte[] { 0x42, 0x45, 0x54, 0x48, 0x0D, 0xFF, 0xFF, 0xFF }.Concat(BitConverter.GetBytes(formId)).ToArray();

    [Fact]
    public void DialogueBranchesComeOnlyWhenListed()
    {
        using var temp = new TempDir();
        FormKey quest, topic, branch, baseQuest;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            var q = b.Quests.AddNew("BaseQuest"); baseQuest = q.FormKey;
            var br = new DialogBranch(b) { EditorID = "BaseBranch" }; br.Quest.SetTo(q); q.DialogBranches.Add(br);
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            d.Quests.Add(game.Open("Base.esm").Quests.Single().DeepCopy());
            var q = d.Quests.AddNew("DonorQuest"); quest = q.FormKey;
            var br = new DialogBranch(d) { EditorID = "DonorBranch" }; branch = br.FormKey;
            var t = new DialogTopic(d) { EditorID = "DonorTopic" }; topic = t.FormKey;
            t.Quest.SetTo(q); t.Branch.SetTo(br); q.DialogTopics.Add(t);
            br.Quest.SetTo(q); br.StartingTopic.SetTo(t); q.DialogBranches.Add(br);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        using var data = new GameData(temp.Path);
        data.Open("Base.esm");
        (CopyRecord, string)[] two = [(new CopyRecord(quest, "QUST", "DonorQuest"), "BejQuest"), (new CopyRecord(topic, "DIAL", "DonorTopic", quest), "BejTopic")];
        Assert.Contains($"BejTopic points at {branch} (one of Donor.esm's own records; list it too)",
            Assert.Throws<InvalidOperationException>(() => RecordCopy.AsNew(NewMod(), data, donorPath, two)).Message);
        var mod = NewMod();
        mod.Globals.AddNew("BejOwn");
        var plan = RecordCopy.AsNew(mod, data, donorPath, [.. two, (new CopyRecord(branch, "DLBR", "DonorBranch", quest), "BejBranch"),
            (new CopyRecord(baseQuest, "QUST", "BaseQuest"), "BejQuest2")]);
        using (var back = data.OpenPlugin(PluginWriter.Write(mod, temp.Sub("new"), data, Fixtures.NoGapCheck)))
        {
            Assert.Empty(back.Quests.Single(q => q.EditorID == "BejQuest2").DialogBranches);   // not listed, so not brought along
            var q = back.Quests.Single(q => q.EditorID == "BejQuest");
            var b = q.DialogBranches.Single();
            Assert.Equal((plan.NewKey("BejBranch"), "BejBranch", q.FormKey, plan.NewKey("BejTopic")), (b.FormKey, b.EditorID, b.Quest.FormKey, b.StartingTopic.FormKey));
            Assert.Equal(b.FormKey, q.DialogTopics.Single().Branch.FormKey);
        }
        mod = NewMod();
        RecordCopy.Override(mod, data, donorPath, [new CopyRecord(baseQuest, "QUST", "BaseQuest")]);
        using (var back = data.OpenPlugin(PluginWriter.Write(mod, temp.Sub("override"), data, Fixtures.NoGapCheck)))
            Assert.Empty(back.Quests.Single().DialogBranches);
    }

    [Fact]
    public void RefusesAPartialOrDeletedOverride()
    {
        using var temp = new TempDir();
        FormKey partial, deleted;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            partial = b.Quests.AddNew("BaseQuest").FormKey;
            deleted = b.Globals.AddNew("BaseGlobal").FormKey;
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(temp.Path))
        {
            var bm = game.Open("Base.esm");
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var q = bm.Quests.Single().DeepCopy(); q.MajorRecordFlagsRaw |= 0x4000; d.Quests.Add(q);
            var g = (Global)bm.Globals.Single().DeepCopy(); g.MajorRecordFlagsRaw |= 0x20; d.Globals.Add(g);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        data.Open("Base.esm");
        string Message(CopyRecord r) => Assert.Throws<InvalidOperationException>(() => RecordCopy.AsNew(NewMod(), data, Path.Combine(temp.Path, "Donor.esm"), [(r, "BejCopy")])).Message;
        Assert.Contains($"{partial} (BaseQuest) is a partial form in Donor.esm", Message(new CopyRecord(partial, "QUST", "BaseQuest")));
        Assert.Contains($"{deleted} (BaseGlobal) is deleted in Donor.esm", Message(new CopyRecord(deleted, "GLOB", "BaseGlobal")));
    }

    // A setting's type is the first letter of its EditorID.
    [Fact]
    public void AGameSettingKeepsItsTypeLetter()
    {
        using var temp = new TempDir();
        FormKey key;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var s = new GameSettingFloat(d) { EditorID = "fDonorSetting", Data = 1.5f }; key = s.FormKey;
            d.GameSettings.Add(s);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        CopyPlan New(StarfieldMod mod, string name) => RecordCopy.AsNew(mod, data, Path.Combine(temp.Path, "Donor.esm"), [(new CopyRecord(key, "GMST", "fDonorSetting"), name)]);
        foreach (var name in new[] { "BejSetting", "iBejSetting", "FBejSetting" })
        {
            var refused = NewMod();
            var message = Assert.Throws<InvalidOperationException>(() => New(refused, name)).Message;
            Assert.Equal($"{key} (fDonorSetting) is a game setting, and the first letter of its EditorID is its type; give its copy a name that starts with \"f\", not \"{name}\"", message);
            Assert.Empty(refused.EnumerateMajorRecords());
        }
        var mod = NewMod();
        New(mod, "fBejSetting");
        using var back = data.OpenPlugin(PluginWriter.Write(mod, temp.Sub("out"), data, Fixtures.NoGapCheck));
        Assert.Equal(1.5f, Assert.IsAssignableFrom<IGameSettingFloatGetter>(back.GameSettings.Single()).Data);
    }

    [Fact]
    public void ACopyNeverTakesAFormIdTheBuilderGaveARecord()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        mod.Keywords.Add(new Keyword(new FormKey(mod.ModKey, 0x800), StarfieldRelease.Starfield) { EditorID = "BejFixed" });
        var plan = RecordCopy.AsNew(mod, game, f.DonorPath, [GlobalRec, ListRec]);
        IdLock.Apply(mod, Path.Combine(temp.Path, "ids.lock.json"));
        using var back = game.OpenPlugin(PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Equal(0x800u, back.Keywords.Single().FormKey.ID);
        Assert.Equal(plan.NewKey("BejGlobal"), back.Globals.Single().FormKey);
        Assert.Equal(3, back.EnumerateMajorRecords().Select(r => r.FormKey).Distinct().Count());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOverrideOfALightDonorIsCheckedForTheDonorsOwnFormIdsToo(bool asNew)
    {
        using var temp = new TempDir();
        FormKey swap;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            swap = b.LayeredMaterialSwaps.AddNew("BaseSwap").FormKey;
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(temp.Path))
        {
            var bm = game.Open("Base.esm");
            var d = Plugin.New("DonorFE.esm", PluginStyle.Light, "test", "light donor");
            d.Globals.AddNew("DonorGlobal");
            var s = bm.LayeredMaterialSwaps.Single().DeepCopy(); s.REFL = Refl(0xFE000800); d.LayeredMaterialSwaps.Add(s);
            PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, BethesdaFormIds = true });
            BethesdaFormIds.Disable(d.ModKey);
        }
        using var data = new GameData(temp.Path);
        data.Open("Base.esm");
        var mod = NewMod();
        var entry = new CopyRecord(swap, "LMSW", "BaseSwap");
        var plan = asNew ? RecordCopy.AsNew(mod, data, Path.Combine(temp.Path, "DonorFE.esm"), [(entry, "BejSwap")])
            : RecordCopy.Override(mod, data, Path.Combine(temp.Path, "DonorFE.esm"), [entry]);
        var message = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck)).Message;
        Assert.Contains("REFL holds a link to 000800:DonorFE.esm that Mutagen doesn't list", message);
        if (asNew) return;
        // Declaring alone isn't enough, since the link would still point nowhere; the way out the message names works.
        Assert.Contains("set another FormID there in the copy and declare it", message);
        plan.Declare(swap, "REFL");
        Assert.Contains("REFL links into a master Out.esm doesn't list",
            Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck)).Message);
        mod.LayeredMaterialSwaps.Single().REFL = Refl(swap.ID);
        var path = PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck);
        Assert.Equal(swap.ID, BitConverter.ToUInt32(Stored(path, "BaseSwap").Subrecords().Single(s => s.Sig == "REFL").Data, 8));
    }

    // Mutagen doesn't list the link, so nothing makes the donor a master although the builder allowed links to it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUnlistedLinkIntoTheDonorAsksForTheDonorAsAMaster(bool asNew)
    {
        using var temp = new TempDir();
        FormKey swap;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            swap = b.LayeredMaterialSwaps.AddNew("BaseSwap").FormKey;
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        ModKey[] masters = [swap.ModKey, ModKey.FromFileName("Donor.esm")];
        using (var game = new GameData(temp.Path))
        {
            var s = game.Open("Base.esm").LayeredMaterialSwaps.Single().DeepCopy(); s.REFL = Refl(0x01000800);
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            d.Globals.AddNew("DonorGlobal");
            d.LayeredMaterialSwaps.Add(s);
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        foreach (var m in masters) data.Open(m.FileName);
        var mod = NewMod();
        var (donorPath, entry) = (Path.Combine(temp.Path, "Donor.esm"), new CopyRecord(swap, "LMSW", "BaseSwap"));
        if (asNew) RecordCopy.AsNew(mod, data, donorPath, [(entry, "BejSwap")], masters);
        else RecordCopy.Override(mod, data, donorPath, [entry], masters);
        var message = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck)).Message;
        Assert.Contains("REFL holds a link to 000800:Donor.esm that Mutagen doesn't list", message);
        Assert.Contains("name it as a master in WriteOptions.Masters", message);
        // The way out the message names works, and keeps the link.
        var path = PluginWriter.Write(mod, temp.Path, data, new WriteOptions { GapCheck = false, Masters = masters });
        Assert.Equal(0x01000800u, BitConverter.ToUInt32(RawPlugin.Read(path).Records().Single().Subrecords().Single(s => s.Sig == "REFL").Data, 8));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALinkMutagenKeepsAsBytesFollowsItsMaster(bool asNew)
    {
        using var temp = new TempDir();
        FormKey swap = default;
        foreach (var name in new[] { "Base.esm", "Second.esm" })
            using (var game = new GameData(temp.Path))
            {
                var b = Plugin.New(name, PluginStyle.Full, "test", "master");
                b.Globals.AddNew("Global" + name[..4]);
                if (name == "Second.esm") swap = b.LayeredMaterialSwaps.AddNew("SecondSwap").FormKey;
                PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
            }
        ModKey[] masters = [ModKey.FromFileName("Base.esm"), swap.ModKey];
        using (var game = new GameData(temp.Path))
        {
            game.Open("Base.esm");
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var s = game.Open("Second.esm").LayeredMaterialSwaps.Single().DeepCopy(); s.REFL = Refl(0x01000800); d.LayeredMaterialSwaps.Add(s);
            PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, Masters = masters });
        }
        using var data = new GameData(temp.Path);
        foreach (var m in masters) data.Open(m.FileName);
        var mod = NewMod();
        var entry = new CopyRecord(swap, "LMSW", "SecondSwap");
        if (asNew) RecordCopy.AsNew(mod, data, Path.Combine(temp.Path, "Donor.esm"), [(entry, "BejSwap")]);
        else RecordCopy.Override(mod, data, Path.Combine(temp.Path, "Donor.esm"), [entry]);
        uint Stored(string path) => BitConverter.ToUInt32(RawPlugin.Read(path).Records().Single().Subrecords().Single(s => s.Sig == "REFL").Data, 8);
        if (asNew)
        {
            // Mutagen lists a plugin's masters by the links it knows, so nothing makes Second.esm a master here.
            var e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck));
            Assert.Contains($"REFL holds a link to 000800:Second.esm that Mutagen doesn't list", e.Message);
            Assert.Contains("WriteOptions.Masters", e.Message);
        }
        else Assert.Equal(0x00000800u, Stored(PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck)));   // Second.esm is the only master
        Assert.Equal(0x01000800u, Stored(PluginWriter.Write(mod, temp.Path, data, new WriteOptions { GapCheck = false, Masters = masters })));
    }

    // A donor whose misc item links to the keyword DonorWord in KWDA (Mutagen lists it) and, at places Mutagen keeps as
    // bytes or numbers, to the same keyword (REFL) and to two globals (DAMC's third field, DSDL).
    static (string Path, FormKey Word, FormKey Curve, FormKey List, FormKey Misc) HiddenLinkDonor(string dir)
    {
        using var game = new GameData(dir);
        var d = Plugin.New("Hidden.esm", PluginStyle.Full, "test", "donor");
        var w = d.Keywords.AddNew("DonorWord").FormKey;
        var c = d.Globals.AddNew("DonorCurve").FormKey;
        var l = d.Globals.AddNew("DonorDamageList").FormKey;
        var m = d.MiscItems.AddNew("DonorMisc");
        m.Name = "Donor name";
        (m.Keywords ??= []).Add(new FormLink<IKeywordGetter>(w));
        m.Components.Add(new EffectSequenceComponent { REFL = Refl(w.ID) });
        m.Destructible = new Destructible { Data = new DestructableData(), DSDL = BitConverter.GetBytes(l.ID) };
        for (var i = 0; i < 2; i++) (m.Destructible.Resistances ??= []).Add(new ResistanceDestructible { Value = 5, Unknown = i == 1 ? c.ID : 0 });
        return (PluginWriter.Write(d, dir, game, Fixtures.NoGapCheck), w, c, l, m.FormKey);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LinksMutagenDoesNotListFollowTheCopiesToo(bool changed)
    {
        using var temp = new TempDir();
        var h = HiddenLinkDonor(temp.Path);
        using var game = new GameData(temp.Path);
        var mod = NewMod();
        for (var i = 0; i < 5; i++) mod.Globals.AddNew($"BejOwn{i}");
        var plan = RecordCopy.AsNew(mod, game, h.Path, [
            (new CopyRecord(h.Misc, "MISC", "DonorMisc"), "BejMisc"), (new CopyRecord(h.Word, "KYWD", "DonorWord"), "BejWord"),
            (new CopyRecord(h.Curve, "GLOB", "DonorCurve"), "BejCurve"), (new CopyRecord(h.List, "GLOB", "DonorDamageList"), "BejDamageList")]);
        if (changed)
        {
            mod.MiscItems.Single().Name = "My name";
            plan.Declare(plan.NewKey("BejMisc"), "FULL");
        }
        var misc = Stored(PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck), "BejMisc");
        byte[] Data(string sig) => misc.Subrecords().Single(s => s.Sig == sig).Data;
        Assert.NotEqual(h.Word.ID, plan.NewKey("BejWord").ID);
        Assert.Equal(plan.NewKey("BejWord").ID, Values(misc, "KWDA").Single());
        Assert.Equal(plan.NewKey("BejWord").ID, BitConverter.ToUInt32(Data("REFL"), 8));
        Assert.Equal(plan.NewKey("BejDamageList").ID, BitConverter.ToUInt32(Data("DSDL")));
        Assert.Equal([0u, 5u, 0u, 0u, 5u, plan.NewKey("BejCurve").ID], Values(misc, "DAMC"));
        Assert.Equal((changed ? "My name" : "Donor name") + "\0", Encoding.ASCII.GetString(Data("FULL")));
    }

    [Fact]
    public void AnUnlistedLinkToARecordThatIsNotCopiedStopsTheBuild()
    {
        using var temp = new TempDir();
        var h = HiddenLinkDonor(temp.Path);
        using var game = new GameData(temp.Path);
        var mod = NewMod();
        RecordCopy.AsNew(mod, game, h.Path, [
            (new CopyRecord(h.Misc, "MISC", "DonorMisc"), "BejMisc"), (new CopyRecord(h.Word, "KYWD", "DonorWord"), "BejWord"),
            (new CopyRecord(h.Curve, "GLOB", "DonorCurve"), "BejCurve")]);
        var e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains($"DSDL holds a link to {h.List} that Mutagen doesn't list", e.Message);
        Assert.Contains("list that record too", e.Message);
    }

    [Fact]
    public void ADeclaredSubrecordThatStillHoldsTheDonorsLinkIsNamed()
    {
        using var temp = new TempDir();
        var h = HiddenLinkDonor(temp.Path);
        using var game = new GameData(temp.Path);
        var mod = NewMod();
        for (var i = 0; i < 5; i++) mod.Globals.AddNew($"BejOwn{i}");
        var plan = RecordCopy.AsNew(mod, game, h.Path, [
            (new CopyRecord(h.Misc, "MISC", "DonorMisc"), "BejMisc"), (new CopyRecord(h.Word, "KYWD", "DonorWord"), "BejWord"),
            (new CopyRecord(h.Curve, "GLOB", "DonorCurve"), "BejCurve"), (new CopyRecord(h.List, "GLOB", "DonorDamageList"), "BejDamageList")]);
        plan.Declare(plan.NewKey("BejMisc"), "DSDL");
        var note = $"DSDL is declared and still holds {h.List.ID:X8}, Hidden.esm's FormID of {h.List}";
        Assert.Contains(note, Printed(() => PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck)));
        mod.MiscItems.Single().Destructible!.DSDL = BitConverter.GetBytes(plan.NewKey("BejDamageList").ID);
        Assert.DoesNotContain("is declared and still holds", Printed(() => PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck)));
    }

    // Reflection data is kept in several subrecords: REFL, a weather setting's RDIF, a particle system's PTCL.
    [Theory]
    [InlineData("REFL")]
    [InlineData("PTCL")]
    [InlineData("RDIF")]
    public void LinksInReflectionDataFollowTheCopiesAndNumbersAreLeftAlone(string sig)
    {
        using var temp = new TempDir();
        FormKey word, holder; string donor; byte[] refl;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Numbers.esm", PluginStyle.Full, "test", "donor");
            word = d.Keywords.AddNew("DonorWord").FormKey;
            var other = d.Keywords.AddNew("DonorOther").FormKey;
            // The class table's entry for a field of the link's type, whose offset and size look like the keyword's FormID;
            // then the data: a link to the keyword, and two numbers, the keyword's FormID and that of one that isn't copied.
            byte[] Chunk(string name, params uint[] values) => [.. System.Text.Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes(4 * values.Length), .. values.SelectMany(BitConverter.GetBytes)];
            refl = [.. Chunk("BETH", 4, 3), .. Chunk("CLAS", 0xA6, 0xFFFFFF0D, word.ID), .. Chunk("OBJT", 0xFFFFFF0D, word.ID, word.ID, other.ID)];
            if (sig == "RDIF")
            {
                var w = d.WeatherSettings.AddNew("DonorHolder"); holder = w.FormKey;
                w.ReflectionDiff = refl;
            }
            else
            {
                var m = d.MiscItems.AddNew("DonorHolder"); holder = m.FormKey;
                (m.Keywords ??= []).Add(new FormLink<IKeywordGetter>(word));
                m.Components.Add(sig == "PTCL" ? new ParticleSystemComponent { PTCL = refl } : new EffectSequenceComponent { REFL = refl });
            }
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        for (var i = 0; i < 5; i++) mod.Globals.AddNew($"BejOwn{i}");
        var plan = RecordCopy.AsNew(mod, data, donor, [(new CopyRecord(holder, sig == "RDIF" ? "WTHS" : "MISC", "DonorHolder"), "BejHolder"), (new CopyRecord(word, "KYWD", "DonorWord"), "BejWord")]);
        BitConverter.GetBytes(plan.NewKey("BejWord").ID).CopyTo(refl, refl.Length - 12);
        Assert.Equal(refl, Stored(PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck), "BejHolder").Subrecords().Single(s => s.Sig == sig).Data);
    }

    [Fact]
    public void EveryFormIdMutagenDoesNotListInASubrecordIsNamedAtOnce()
    {
        using var temp = new TempDir();
        FormKey[] globals; FormKey misc; string donor;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Two.esm", PluginStyle.Full, "test", "donor");
            globals = [d.Globals.AddNew("DonorOne").FormKey, d.Globals.AddNew("DonorTwo").FormKey];
            var m = d.MiscItems.AddNew("DonorMisc"); misc = m.FormKey;
            m.Value = (int)globals[0].ID;
            m.Weight = BitConverter.UInt32BitsToSingle(globals[1].ID);
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        RecordCopy.AsNew(mod, data, donor, [(new CopyRecord(misc, "MISC", "DonorMisc"), "BejMisc")]);
        Assert.Contains($"DATA holds Two.esm's FormID of {globals[0]} at byte 0 and {globals[1]} at byte 4, which Mutagen doesn't list as a link",
            Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck)).Message);
    }

    [Fact]
    public void ANewSceneOnACopiedQuestGetsAFreeSceneNumber()
    {
        using var temp = new TempDir();
        FormKey quest; string donor; var scenes = new List<FormKey>();
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Scenes.esm", PluginStyle.Full, "test", "donor");
            var q = d.Quests.AddNew("DonorQuest"); quest = q.FormKey;
            for (uint i = 0; i < 3; i++)
            {
                var s = new Scene(d) { EditorID = $"DonorScene{i}", Index = i }; s.Quest.SetTo(q); q.Scenes.Add(s); scenes.Add(s.FormKey);
            }
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        RecordCopy.AsNew(mod, data, donor, [(new CopyRecord(quest, "QUST", "DonorQuest"), "BejQuest"),
            (new CopyRecord(scenes[1], "SCEN", "DonorScene1", quest), "BejScene1"), (new CopyRecord(scenes[2], "SCEN", "DonorScene2", quest), "BejScene2")]);
        var mine = mod.Quests.Single();
        var a = Quests.ForcedAlias(mine, "A", new FormLink<IPlacedGetter>(FormKey.Null)); var b = Quests.ForcedAlias(mine, "B", new FormLink<IPlacedGetter>(FormKey.Null));
        Assert.Equal(3u, Quests.Scene(mod, mine, "BejTalk", a, b, [new SceneLine(0, "Hello.")]).Index);
    }

    [Fact]
    public void FragmentsNeverReplaceTheStageFragmentsOfACopiedQuest()
    {
        using var temp = new TempDir();
        FormKey quest; string donor;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Frags.esm", PluginStyle.Full, "test", "donor");
            var q = d.Quests.AddNew("DonorQuest"); quest = q.FormKey;
            Quests.Stage(d, q, 10);
            Quests.Fragments(d, q).Line(10, "Debug.Trace(\"ten\")").Apply();
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        RecordCopy.AsNew(mod, data, donor, [(new CopyRecord(quest, "QUST", "DonorQuest"), "BejQuest")]);
        var mine = mod.Quests.Single();
        Assert.Contains("BejQuest already has stage fragments of the script Fragments:Quests:QF_DonorQuest_",
            Assert.Throws<ArgumentException>(() => Quests.Fragments(mod, mine)).Message);
        mine.VirtualMachineAdapter!.Fragments.Clear();
        Quests.Fragments(mod, mine).Line(10, "Debug.Trace(\"mine\")").Apply();
        Quests.Fragments(mod, mine);   // its own fragments don't stop it
    }

    // The donor's name for a stage script is QF_ + EditorID + FormID, so a copy that keeps both would share the file.
    [Fact]
    public void FragmentsRefuseACopiedQuestWhoseScriptWouldHaveTheDonorsName()
    {
        using var temp = new TempDir();
        FormKey quest; string donor;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Frags.esm", PluginStyle.Full, "test", "donor");
            var q = d.Quests.AddNew("DonorQuest"); quest = q.FormKey;
            Quests.Stage(d, q, 10);
            Quests.Fragments(d, q).Line(10, "Debug.Trace(\"ten\")").Apply();
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        RecordCopy.AsNew(mod, data, donor, [(new CopyRecord(quest, "QUST", "DonorQuest"), "DonorQuest")]);
        var mine = mod.Quests.Single();
        Assert.Equal(quest.ID, mine.FormKey.ID);
        for (var i = 0; i < 2; i++)
        {
            Assert.Contains("give the copy another EditorID", Assert.Throws<ArgumentException>(() => Quests.Fragments(mod, mine)).Message);
            mine.VirtualMachineAdapter!.Fragments.Clear();   // clearing them doesn't change the script's name
        }
    }

    [Fact]
    public void FragmentsCanBeWrittenAgainAfterIdLockMovedTheQuest()
    {
        using var temp = new TempDir();
        var lockPath = Path.Combine(temp.Path, "ids.lock.json");
        File.WriteAllText(lockPath, "{ \"BejOwnQuest\": \"900\" }");
        var mod = NewMod();
        var q = Quests.New(mod, "BejOwnQuest");
        Quests.Stage(mod, q, 10);
        Quests.Fragments(mod, q).Line(10, "Debug.Trace(\"ten\")").Apply();
        IdLock.Apply(mod, lockPath);
        q = mod.Quests.Single();
        Quests.Fragments(mod, q).Line(10, "Debug.Trace(\"ten\")").Apply();
        Assert.Equal("Fragments:Quests:QF_BejOwnQuest_00000900", q.VirtualMachineAdapter!.Fragments.Single().ScriptName);
    }

    // A patch for the plugin being built holds that plugin's released FormIDs, in links Mutagen doesn't list too, and
    // this build's records get theirs only later.
    [Fact]
    public void ADonorThatIsAPatchForThePluginBeingBuiltIsRefused()
    {
        using var temp = new TempDir();
        FormKey quest, scene, swap; string donor;
        using (var game = new GameData(temp.Path))
        {
            var o = NewMod();
            var q = o.Quests.AddNew("BejQuest"); quest = q.FormKey;
            var s = new Scene(o) { EditorID = "BejScene" }; s.Quest.SetTo(q); q.Scenes.Add(s); scene = s.FormKey;
            PluginWriter.Write(o, temp.Path, game, Fixtures.NoGapCheck);
            var released = game.Open("Out.esm");
            var d = Plugin.New("Patch.esm", PluginStyle.Full, "test", "a patch for Out.esm");
            var l = d.LayeredMaterialSwaps.AddNew("PatchSwap"); swap = l.FormKey;
            l.REFL = Refl(quest.ID);
            d.Quests.Add(released.Quests.Single().DeepCopy());
            donor = PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, Masters = ["Out.esm"] });
        }
        using var data = new GameData(temp.Path);
        foreach (var list in new (CopyRecord, string)[][]
        {
            [(new CopyRecord(scene, "SCEN", "BejScene", quest), "BejScene2"), (new CopyRecord(quest, "QUST", "BejQuest", IsParent: true), "BejQuest2")],
            [(new CopyRecord(swap, "LMSW", "PatchSwap"), "BejSwap")],
        })
        {
            var e = Assert.Throws<InvalidOperationException>(() =>
            {
                var mod = NewMod();
                RecordCopy.AsNew(mod, data, donor, list);
                PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = ["Out.esm"] });
            });
            Assert.Contains("Patch.esm has Out.esm, the plugin being built, as a master", e.Message);
        }
    }

    // The same for overrides: IdLock moved the copy's link along with the record that had that number in this build, and a
    // declared field was written with it.
    [Fact]
    public void AnOverrideFromAPatchForThePluginBeingBuiltIsRefused()
    {
        using var temp = new TempDir();
        var lockPath = Path.Combine(temp.Path, "ids.lock.json");
        FormKey misc, second; string donor;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "a master");
            misc = b.MiscItems.AddNew("BaseMisc").FormKey;
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
            var o = NewMod();
            o.Keywords.AddNew("BejFirst"); second = o.Keywords.AddNew("BejSecond").FormKey;
            IdLock.Apply(o, lockPath);
            PluginWriter.Write(o, temp.Path, game, Fixtures.NoGapCheck);
            game.Open("Out.esm");
            var d = Plugin.New("Patch.esm", PluginStyle.Full, "test", "a patch for Out.esm");
            var m = game.Open("Base.esm").MiscItems.Single().DeepCopy();
            m.Keywords = [new FormLink<IKeywordGetter>(second)];
            d.MiscItems.Add(m);
            donor = PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, Masters = ["Base.esm", "Out.esm"] });
        }
        using var data = new GameData(temp.Path);
        var e = Assert.Throws<InvalidOperationException>(() =>
        {
            var mod = NewMod();
            mod.Keywords.AddNew("BejSecond"); mod.Keywords.AddNew("BejFirst");   // this build makes them the other way round
            var plan = RecordCopy.Override(mod, data, donor, [new CopyRecord(misc, "MISC", "BaseMisc")]);
            IdLock.Apply(mod, lockPath);
            plan.Declare(misc, "KWDA");
            PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = ["Base.esm"] });
        });
        Assert.Contains("Patch.esm has Out.esm, the plugin being built, as a master", e.Message);
    }

    // The links of a quest's lines aren't the quest's: a number in the quest that equals one of them is only a number.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANumberInAQuestThatEqualsALinkOfItsLineStays(bool asNew)
    {
        using var temp = new TempDir();
        FormKey global, quest, topic, line; string donor;
        using (var game = new GameData(temp.Path))
        {
            var a = Plugin.New("Extra.esm", PluginStyle.Full, "test", "the donor's first master");
            a.Globals.AddNew("ExtraGlobal");
            PluginWriter.Write(a, temp.Path, game, Fixtures.NoGapCheck);
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "a master");
            global = b.Globals.AddNew("BaseGlobal").FormKey;
            var q = b.Quests.AddNew("BaseQuest"); quest = q.FormKey;
            var t = new DialogTopic(b) { EditorID = "BaseTopic" }; t.Quest.SetTo(q); q.DialogTopics.Add(t); topic = t.FormKey;
            var i = new DialogResponses(b) { EditorID = "BaseLine" }; t.Responses.Add(i); line = i.FormKey;
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        var number = 0x01000000 | (int)global.ID;   // the global's FormID in the donor
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            d.Globals.Add(game.Open("Extra.esm").Globals.Single().DeepCopy());
            var q = game.Open("Base.esm").Quests.Single().DeepCopy();
            q.VirtualMachineAdapter = new QuestAdapter { Scripts = [new ScriptEntry { Name = "BaseScript", Properties = [new ScriptIntProperty { Name = "Number", Data = number }] }] };
            q.DialogTopics.Single().Responses.Single().ResetGlobal.SetTo(global);
            d.Quests.Add(q);
            donor = PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, Masters = ["Extra.esm", "Base.esm"] });
        }
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        CopyRecord[] list = [new(quest, "QUST", "BaseQuest"), new(topic, "DIAL", "BaseTopic", quest), new(line, "INFO", "BaseLine", topic)];
        if (asNew) RecordCopy.AsNew(mod, data, donor, list.Select(e => (e, "Bej" + e.EditorId)));
        else RecordCopy.Override(mod, data, donor, list);
        var path = PluginWriter.Write(mod, temp.Sub("out"), data, new WriteOptions { GapCheck = false, Masters = ["Base.esm"] });
        using var back = data.OpenPlugin(path);
        var copy = back.Quests.Single();
        Assert.Equal(number, ((IScriptIntPropertyGetter)copy.VirtualMachineAdapter!.Scripts.Single().Properties.Single()).Data);
        Assert.Equal(global, copy.DialogTopics.Single().Responses.Single().ResetGlobal.FormKey);
    }

    // A builder that catches the refusal and goes on must not write what was copied before it.
    [Theory]
    [InlineData(false, "holds no listed record")]
    [InlineData(true, "holds no listed record")]
    [InlineData(false, "isn't in the list")]
    [InlineData(true, "isn't in the list")]
    [InlineData(false, "point outside")]
    [InlineData(true, "point outside")]
    public void ARefusedCopyAddsNothing(bool asNew, string problem)
    {
        using var temp = new TempDir();
        FormKey cell, list, quest, topic; string donor;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "a master");
            var l = b.FormLists.AddNew("BaseList"); list = l.FormKey;
            l.Items.Add(b.Globals.AddNew("BaseGlobal").ToLink<IStarfieldMajorRecordGetter>());
            var q = b.Quests.AddNew("BaseQuest"); quest = q.FormKey;
            var t = new DialogTopic(b) { EditorID = "BaseTopic" }; t.Quest.SetTo(q); q.DialogTopics.Add(t); topic = t.FormKey;
            var c = new Cell(b) { EditorID = "BaseCell", Flags = Cell.Flag.IsInteriorCell }; cell = c.FormKey;
            b.Cells.Records.Add(new CellBlock { GroupType = GroupTypeEnum.InteriorCellBlock, SubBlocks = [new CellSubBlock { GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = [c] }] });
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var b = game.Open("Base.esm");
            d.FormLists.Add(b.FormLists.Single().DeepCopy());
            d.Quests.Add(b.Quests.Single().DeepCopy());
            d.Cells.Records.Add(b.Cells.Records.Single().DeepCopy());
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        var records = new List<CopyRecord> { new(list, "FLST", "BaseList") };
        if (!asNew) records.Add(new(cell, "CELL", "BaseCell"));   // cells can't be copied as new
        if (problem == "isn't in the list") records.Add(new(topic, "DIAL", "BaseTopic", quest));
        else records.Add(new(quest, "QUST", "BaseQuest", IsParent: problem == "holds no listed record"));
        ModKey[]? masters = problem == "point outside" ? [ModKey.FromFileName("Other.esm")] : null;
        var e = Assert.Throws<InvalidOperationException>(() => asNew
            ? RecordCopy.AsNew(mod, data, donor, records.Select(r => (r, "Bej" + r.EditorId)), masters)
            : RecordCopy.Override(mod, data, donor, records, masters));
        Assert.Contains(problem, e.Message);
        Assert.Empty(mod.EnumerateMajorRecords());
        Assert.Empty(mod.Cells.Records);
        Assert.Null(RecordCopy.PlanFor(mod));
    }

    // A copy keeps the donor's record header, so a header field the builder set isn't a change to its subrecords.
    [Fact]
    public void ACopyWhoseFormVersionTheBuilderSetIsWritten()
    {
        using var temp = new TempDir();
        using var game = Game();
        var mod = NewMod();
        RecordCopy.AsNew(mod, game, f.DonorPath, [GlobalRec]);
        mod.Globals.Single().FormVersion = Plugin.CkFormVersion;
        var path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(path);
        Assert.Equal(5f, ((IGlobalGetter)back.Globals.Single()).Data);
        Assert.Equal(576, back.Globals.Single().FormVersion);   // the donor's
    }

    // An armor addon's bone modifiers: Mutagen reads them as links but doesn't list or remap them.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnArmorAddonsBoneModifiersFollowTheCopies(bool changed)
    {
        using var temp = new TempDir();
        FormKey bone, addon; string donor;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Bones.esm", PluginStyle.Full, "test", "donor");
            bone = d.BoneModifiers.AddNew("DonorBone").FormKey;
            var a = d.ArmorAddons.AddNew("DonorAddon"); addon = a.FormKey;
            a.BoneDataModifiers = new GenderedItem<ExtendedList<IFormLinkGetter<IBoneModifierGetter>>>(null!, [new FormLink<IBoneModifierGetter>(bone)]);
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        var lockPath = Path.Combine(temp.Path, "ids.lock.json");
        File.WriteAllText(lockPath, "{ \"BejBone\": \"900\" }");
        var mod = NewMod();
        var boneRec = (new CopyRecord(bone, "BMOD", "DonorBone"), "BejBone");
        var addonRec = (new CopyRecord(addon, "ARMA", "DonorAddon"), "BejAddon");
        Assert.Contains("one of Bones.esm's own records; list it too",
            Assert.Throws<InvalidOperationException>(() => RecordCopy.AsNew(NewMod(), data, donor, [addonRec])).Message);
        var plan = RecordCopy.AsNew(mod, data, donor, [boneRec, addonRec]);
        IdLock.Apply(mod, lockPath);
        if (changed)
        {
            mod.ArmorAddons.Single().Race.SetTo(FormKey.Null);
            plan.Declare(plan.NewKey("BejAddon"), "RNAM");
        }
        Assert.Equal([0x900u], Values(Stored(PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck), "BejAddon"), "BNAM"));
    }

    // Links Mutagen has no field for (an impact's hazard) or keeps as numbers (planet content properties).
    [Theory]
    [InlineData("IPCT", "NAM2")]
    [InlineData("WTHR", "HNAM")]
    [InlineData("WTHR", "CLDC")]
    [InlineData("AVMD", "GNAM")]
    [InlineData("PKIN", "UNAM")]
    [InlineData("PKIN", "NAM5")]
    [InlineData("PKIN", "NAM6")]
    [InlineData("PKIN", "NAM7")]
    public void LinksMutagenHasNoLinkFieldForFollowTheCopies(string type, string sig)
    {
        using var temp = new TempDir();
        FormKey target, holder; string donor;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Fields.esm", PluginStyle.Full, "test", "donor");
            target = d.Globals.AddNew("DonorTarget").FormKey;
            if (type == "IPCT") holder = d.Impacts.AddNew("DonorHolder").FormKey;
            else if (type == "WTHR") holder = d.Weathers.AddNew("DonorHolder").FormKey;
            else if (type == "AVMD") holder = d.ActorValueModulations.AddNew("DonorHolder").FormKey;
            else
            {
                var p = d.PackIns.AddNew("DonorHolder"); holder = p.FormKey;
                p.Components.Add(new PlanetContentManagerContentPropertiesComponent { UNAM = target.ID, NAM5 = target.ID, NAM6 = target.ID, NAM7 = target.ID });
            }
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        if (type != "PKIN")
        {
            var raw = RawPlugin.Read(donor);
            var r = raw.ByFormId()[holder.ID];
            var link = BitConverter.GetBytes(target.ID);
            // Mutagen can compare a weather only when it has every field, as real ones do.
            (string Sig, int Size)[] weather = [("LNAM", 4), ("MNAM", 4), ("NNAM", 4), ("CLDC", 4), ("RNAM", 32), ("QNAM", 32), ("PNAM", 1024), ("JNAM", 1024),
                ("NAM0", 608), ("NAM4", 128), ("FNAM", 72), ("DATA", 20), ("NAM1", 4), ("IMSP", 32), ("HNAM", 32), .. Enumerable.Repeat(("DALC", 24), 8), ("GNAM", 4), ("UNAM", 24), ("VNAM", 4), ("WNAM", 4)];
            var subs = type == "WTHR"
                ? r.Subrecords().Where(s => s.Sig == "EDID").Concat(weather.Select(s => (s.Sig, s.Sig == sig ? Enumerable.Repeat(link, s.Size / 4).SelectMany(b => b).ToArray() : new byte[s.Size])))
                : r.Subrecords().Append((sig, link));
            raw.Splice(new Dictionary<uint, RawRecord> { [holder.ID] = r.WithSubrecords(subs) });
            raw.Write(donor);
        }
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        for (var i = 0; i < 5; i++) mod.Globals.AddNew($"BejOwn{i}");
        var plan = RecordCopy.AsNew(mod, data, donor, [(new CopyRecord(holder, type, "DonorHolder"), "BejHolder"), (new CopyRecord(target, "GLOB", "DonorTarget"), "BejTarget")]);
        Assert.NotEqual(target.ID, plan.NewKey("BejTarget").ID);
        Assert.Equal(Enumerable.Repeat(plan.NewKey("BejTarget").ID, sig == "HNAM" ? 8 : 1), Values(Stored(PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck), "BejHolder"), sig));
    }

    [Fact]
    public void AnOverriddenArmorAddonsBoneModifierFollowsItsMaster()
    {
        using var temp = new TempDir();
        FormKey bone = default, addon = default;
        foreach (var name in new[] { "Base.esm", "Second.esm" })
            using (var game = new GameData(temp.Path))
            {
                var b = Plugin.New(name, PluginStyle.Full, "test", "master");
                b.Globals.AddNew("Global" + name[..4]);
                if (name == "Second.esm")
                {
                    bone = b.BoneModifiers.AddNew("SecondBone").FormKey;
                    var a = b.ArmorAddons.AddNew("SecondAddon"); addon = a.FormKey;
                    a.BoneDataModifiers = new GenderedItem<ExtendedList<IFormLinkGetter<IBoneModifierGetter>>>([new FormLink<IBoneModifierGetter>(bone)], null!);
                }
                PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
            }
        ModKey[] masters = [ModKey.FromFileName("Base.esm"), bone.ModKey];
        using var data = new GameData(temp.Path);
        foreach (var m in masters) data.Open(m.FileName);
        var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
        d.ArmorAddons.Add(data.Open("Second.esm").ArmorAddons.Single().DeepCopy());
        var donor = PluginWriter.Write(d, temp.Path, data, new WriteOptions { GapCheck = false, Masters = masters });
        Assert.Equal([0x01000000u | bone.ID], Values(Stored(donor, "SecondAddon"), "BNAM"));
        var mod = NewMod();
        RecordCopy.Override(mod, data, donor, [new CopyRecord(addon, "ARMA", "SecondAddon")]);
        Assert.Equal([bone.ID], Values(Stored(PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck), "SecondAddon"), "BNAM"));   // Second.esm is the only master
    }

    // An effect the builder adds to a copied spell needs a MUID like any other; the donor's own effects stay as they are.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void AnEffectAddedToACopiedSpellGetsItsMuid(bool asNew, bool replace)
    {
        using var temp = new TempDir();
        FormKey effect, spell;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            effect = b.MagicEffects.AddNew("BaseEffect").FormKey;
            var s = b.Spells.AddNew("BaseSpell"); spell = s.FormKey;
            s.Effects.Add(Effects.New(effect.ToLink<IMagicEffectGetter>(), 1));   // no MUID: made with another tool
            PluginWriter.Write(b, temp.Path, game, new WriteOptions { GapCheck = false, FixEffects = false });
        }
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            d.Spells.Add(game.Open("Base.esm").Spells.Single().DeepCopy());
            PluginWriter.Write(d, temp.Path, game, new WriteOptions { GapCheck = false, FixEffects = false });
        }
        using var data = new GameData(temp.Path);
        data.Open("Base.esm");
        var mod = NewMod();
        var (donor, entry) = (Path.Combine(temp.Path, "Donor.esm"), new CopyRecord(spell, "SPEL", "BaseSpell"));
        var plan = asNew ? RecordCopy.AsNew(mod, data, donor, [(entry, "BejSpell")]) : RecordCopy.Override(mod, data, donor, [entry]);
        string Write() => PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck);
        string[] Sigs(string path) => RawPlugin.Read(path).Records().Single(r => r.Type == "SPEL").Subrecords().Select(s => s.Sig).ToArray();
        Assert.DoesNotContain("MUID", Sigs(Write()));

        var copy = mod.Spells.Single();
        if (replace) copy.Effects.Clear();
        copy.Effects.Add(Effects.New(effect.ToLink<IMagicEffectGetter>(), 2));
        foreach (var sig in new[] { "EFID", "EFIT", "EFIF" }) plan.Declare(copy.FormKey, sig);
        Assert.Contains("MUID", Assert.Throws<InvalidOperationException>(Write).Message);
        plan.Declare(copy.FormKey, "MUID");
        Assert.Equal(replace ? 1 : 2, Sigs(Write()).Count(s => s == "MUID"));
    }

    // An effect the builder made itself, with a MUID but no EFIF, doesn't work in the game either.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEffectAddedToACopiedSpellGetsItsEfif(bool asNew)
    {
        using var temp = new TempDir();
        FormKey effect, spell;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            effect = b.MagicEffects.AddNew("BaseEffect").FormKey;
            var s = b.Spells.AddNew("BaseSpell"); spell = s.FormKey;
            s.Effects.Add(Effects.New(effect.ToLink<IMagicEffectGetter>(), 1));
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            d.Spells.Add(game.Open("Base.esm").Spells.Single().DeepCopy());
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        using var data = new GameData(temp.Path);
        data.Open("Base.esm");
        var mod = NewMod();
        var (donor, entry) = (Path.Combine(temp.Path, "Donor.esm"), new CopyRecord(spell, "SPEL", "BaseSpell"));
        var plan = asNew ? RecordCopy.AsNew(mod, data, donor, [(entry, "BejSpell")]) : RecordCopy.Override(mod, data, donor, [entry]);
        var copy = mod.Spells.Single();
        copy.Effects.Add(new Effect { BaseEffect = effect.ToNullableLink<IMagicEffectGetter>(), Data = new EffectData { Magnitude = 2 }, MUID = 2 });
        foreach (var sig in new[] { "EFID", "EFIT", "MUID" }) plan.Declare(copy.FormKey, sig);
        string Write() => PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck);
        Assert.Contains("EFIF", Assert.Throws<InvalidOperationException>(Write).Message);
        plan.Declare(copy.FormKey, "EFIF");
        Assert.Equal(2, RawPlugin.Read(Write()).Records().Single(r => r.Type == "SPEL").Subrecords().Count(s => s.Sig == "EFIF"));
    }

    // Mutagen has no field for these, so its write leaves them out: a changed copy keeps the donor's (since 0.10.1).
    [Theory]
    [InlineData("IPCT", "NAM2")]
    [InlineData("IPCT", "NAM3")]
    [InlineData("AVMD", "GNAM")]
    public void AChangedCopyKeepsAFieldMutagenDoesNotHave(string type, string sig)
    {
        using var temp = new TempDir();
        FormKey target, holder; string donor;
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Fields.esm", PluginStyle.Full, "test", "donor");
            target = d.Globals.AddNew("DonorTarget").FormKey;
            holder = type == "IPCT" ? d.Impacts.AddNew("DonorHolder").FormKey : d.ActorValueModulations.AddNew("DonorHolder").FormKey;
            donor = PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        var raw = RawPlugin.Read(donor);
        var r = raw.ByFormId()[holder.ID];
        raw.Splice(new Dictionary<uint, RawRecord> { [holder.ID] = r.WithSubrecords(r.Subrecords().Append((sig, BitConverter.GetBytes(target.ID)))) });
        raw.Write(donor);
        using var data = new GameData(temp.Path);
        var mod = NewMod();
        var plan = RecordCopy.AsNew(mod, data, donor, [(new CopyRecord(holder, type, "DonorHolder"), "BejHolder"), (new CopyRecord(target, "GLOB", "DonorTarget"), "BejTarget")]);
        plan.Declare(plan.NewKey("BejHolder"), "MODL");
        // With the link following the copy.
        Assert.Equal([plan.NewKey("BejTarget").ID], Values(Stored(PluginWriter.Write(mod, temp.Sub("kept"), data, Fixtures.NoGapCheck), "BejHolder"), sig));
        plan.Declare(plan.NewKey("BejHolder"), sig);
        Assert.Contains($"{sig} is declared and Mutagen's write has none", Printed(() => PluginWriter.Write(mod, temp.Path, data, Fixtures.NoGapCheck)));
    }
}

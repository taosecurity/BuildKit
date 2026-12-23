using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

// RecordCopy.Override (since 0.9.0). The master, a second master and the donor are made-up plugins written by the
// fixture with Mutagen (no game files).
public sealed class RecordCopyFixture : IDisposable
{
    readonly TempDir temp = new();
    public string Dir => temp.Path;
    public string DonorPath => Path.Combine(Dir, "Donor.esm");
    /// <summary>Donor.esm with its Shared global stored compressed at another zlib level than Mutagen writes, and a
    /// version-control stamp in its record header.</summary>
    public string ZippedDonorPath => Path.Combine(Dir, "DonorZ.esm");
    /// <summary>A donor whose masters are Extra.esm, Base.esm (the other order), overriding Shared and BaseList2.</summary>
    public string SwappedDonorPath => Path.Combine(Dir, "DonorSwap.esm");
    /// <summary>Donor.esm with BasePlaced1's rotation X stored as -0.0, which Mutagen writes back as 0.0 (seen on real
    /// placed actors), so even an unchanged copy comes out of Mutagen's write different from the donor.</summary>
    public string QuirkDonorPath => Path.Combine(Dir, "DonorQ.esm");
    /// <summary>A localized donor (master Base.esm) overriding BaseQuest with a new name, stored as a string ID into
    /// its own .strings files.</summary>
    public string LocalizedDonorPath => Path.Combine(Dir, "DonorL.esm");
    public FormKey Quest, Scene, Topic, Topic2, Line1, Line2, Cell, Placed1, Placed2, Placed3, WorldTop, WorldPlaced,
        Shared, List, List2, DonorOwn, Extra;

    public RecordCopyFixture()
    {
        // Base.esm: a quest with a scene and two topics (the first with two lines), an interior cell in block 3,
        // sub-block 5 with two temporary placed objects and a persistent one, a worldspace whose top cell holds a
        // placed object, a global and two form lists.
        var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
        var q = b.Quests.AddNew("BaseQuest");
        (q.Aliases ??= new ExtendedList<AQuestAlias>()).Add(new QuestReferenceAlias { ID = 0, Name = "BaseAlias" });   // so Mutagen writes ANAM (DonorQ.esm)
        var s = new Scene(b) { EditorID = "BaseScene" }; q.Scenes.Add(s);
        var d = new DialogTopic(b) { EditorID = "BaseTopic" }; q.DialogTopics.Add(d);
        var d2 = new DialogTopic(b) { EditorID = "BaseTopic2" }; q.DialogTopics.Add(d2);
        var i1 = new DialogResponses(b) { EditorID = "BaseLine1" }; d.Responses.Add(i1);
        var i2 = new DialogResponses(b) { EditorID = "BaseLine2" }; d.Responses.Add(i2);
        var cell = new Cell(b) { EditorID = "BaseCell", Flags = Mutagen.Bethesda.Starfield.Cell.Flag.IsInteriorCell };
        var p1 = new PlacedObject(b) { EditorID = "BasePlaced1" }; cell.Temporary.Add(p1);
        var p2 = new PlacedObject(b) { EditorID = "BasePlaced2" }; cell.Persistent.Add(p2);
        var p3 = new PlacedObject(b) { EditorID = "BasePlaced3" }; cell.Temporary.Add(p3);
        b.Cells.Add(new CellBlock
        {
            BlockNumber = 3, GroupType = GroupTypeEnum.InteriorCellBlock,
            SubBlocks = new ExtendedList<CellSubBlock> { new CellSubBlock { BlockNumber = 5, GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = new ExtendedList<Cell> { cell } } },
        });
        var w = b.Worldspaces.AddNew("BaseWorld");
        w.TopCell = new Cell(b) { EditorID = "BaseWorldTop" };
        var wp = new PlacedObject(b) { EditorID = "BaseWorldPlaced" }; w.TopCell.Persistent.Add(wp);
        var g = b.Globals.AddNew("Shared"); g.Data = 1;
        var fl = b.FormLists.AddNew("BaseList");
        var fl2 = b.FormLists.AddNew("BaseList2");
        (Quest, Scene, Topic, Topic2, Line1, Line2) = (q.FormKey, s.FormKey, d.FormKey, d2.FormKey, i1.FormKey, i2.FormKey);
        (Cell, Placed1, Placed2, Placed3, WorldTop, WorldPlaced) = (cell.FormKey, p1.FormKey, p2.FormKey, p3.FormKey, w.TopCell.FormKey, wp.FormKey);
        (Shared, List, List2) = (g.FormKey, fl.FormKey, fl2.FormKey);
        using (var game = new GameData(Dir)) PluginWriter.Write(b, Dir, game, Fixtures.NoGapCheck);

        // Extra.esm: a second master with one global.
        var x = Plugin.New("Extra.esm", PluginStyle.Full, "test", "second master");
        var extra = x.Globals.AddNew("ExtraGlobal");
        using (var game = new GameData(Dir)) PluginWriter.Write(x, Dir, game, Fixtures.NoGapCheck);

        // Donor.esm (masters Base.esm, Extra.esm): overrides of all of the above with changes, and one new global.
        using (var game = new GameData(Dir))
        {
            var bm = game.Open("Base.esm");
            game.Open("Extra.esm");
            var donor = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            var own = donor.Globals.AddNew("DonorOwn");
            DonorOwn = own.FormKey;
            var dq = bm.Quests.First().DeepCopy(); dq.Name = "Donor quest"; donor.Quests.Add(dq);
            var bc = bm.Cells.First();
            var dc = bc.SubBlocks.First().Cells.First().DeepCopy(); dc.Name = "Donor cell";
            donor.Cells.Add(new CellBlock
            {
                BlockNumber = 3, GroupType = GroupTypeEnum.InteriorCellBlock,
                SubBlocks = new ExtendedList<CellSubBlock> { new CellSubBlock { BlockNumber = 5, GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = new ExtendedList<Cell> { dc } } },
            });
            donor.Worldspaces.Add(bm.Worldspaces.First().DeepCopy());
            var dg = (Global)bm.Globals.First(r => r.EditorID == "Shared").DeepCopy(); dg.Data = 5; donor.Globals.Add(dg);
            var dl = bm.FormLists.First(r => r.EditorID == "BaseList").DeepCopy();
            dl.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(own.FormKey)); donor.FormLists.Add(dl);
            var dl2 = bm.FormLists.First(r => r.EditorID == "BaseList2").DeepCopy();
            dl2.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(extra.FormKey)); donor.FormLists.Add(dl2);
            PluginWriter.Write(donor, Dir, game, Fixtures.NoGapCheck);
        }
        Extra = extra.FormKey;

        // DonorZ.esm: Donor.esm with Shared stored compressed (zlib with no compression, which Mutagen doesn't write) and
        // with a version-control stamp.
        var raw = RawPlugin.Read(DonorPath);
        var zg = raw.Records().Single(r => r.Type == "GLOB" && r.FormId == Shared.ID);   // Base.esm is master 0
        var data = zg.Data();
        using (var z = new MemoryStream())
        {
            z.Write(BitConverter.GetBytes(data.Length));
            using (var zs = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.NoCompression, leaveOpen: true)) zs.Write(data);
            var bytes = zg.Bytes.AsSpan(0, 24).ToArray().Concat(z.ToArray()).ToArray();
            BitConverter.GetBytes(bytes.Length - 24).CopyTo(bytes, 4);
            BitConverter.GetBytes(zg.Flags | RawRecord.Compressed).CopyTo(bytes, 8);
            BitConverter.GetBytes(0x00C0FFEEu).CopyTo(bytes, 16);   // a version-control stamp (Mutagen keeps it too)
            raw.Splice(new Dictionary<uint, RawRecord> { [zg.FormId] = zg with { Flags = zg.Flags | RawRecord.Compressed, Bytes = bytes } });
        }
        raw.Write(ZippedDonorPath);

        // DonorQ.esm: Donor.esm with BasePlaced1's DATA rotation X (bytes 12 to 15) stored as -0.0.
        var rq = RawPlugin.Read(DonorPath);
        var qp = rq.Records().Single(r => r.Type == "REFR" && r.FormId == Placed1.ID);
        var qs = qp.Subrecords().Select(s =>
        {
            if (s.Sig != "DATA") return s;
            var neg = (byte[])s.Data.Clone();
            if (BitConverter.ToSingle(neg, 12) != 0f) throw new InvalidOperationException("BasePlaced1's rotation X isn't 0");
            BitConverter.GetBytes(0x80000000u).CopyTo(neg, 12);
            return (s.Sig, neg);
        }).ToList();
        // And BaseQuest's ANAM (next alias ID) raised by 2, which Mutagen recomputes on writing (seen on a real quest).
        var qq = rq.Records().Single(r => r.Type == "QUST" && r.FormId == Quest.ID);
        var qqs = qq.Subrecords().Select(s =>
            s.Sig == "ANAM" ? (s.Sig, BitConverter.GetBytes(BitConverter.ToUInt32(s.Data) + 2)) : s).ToList();
        if (!qqs.Any(s => s.Sig == "ANAM")) throw new InvalidOperationException("BaseQuest has no ANAM");
        // And BaseCell's and BaseTopic's last subrecord moved to just after EDID, which Mutagen writes back in its own
        // order (seen on a real cell).
        RawRecord Moved(string type, uint id)
        {
            var r = rq.Records().Single(x => x.Type == type && x.FormId == id);
            var s = r.Subrecords();
            if (s.Count < 3 || s[0].Sig != "EDID" || s[1].Sig == s[^1].Sig) throw new InvalidOperationException($"{type} {id:X8}: no subrecord to move");
            return r.WithSubrecords(s.Take(1).Append(s[^1]).Concat(s.Skip(1).Take(s.Count - 2)));
        }
        var qc = Moved("CELL", Cell.ID);
        var qt = Moved("DIAL", Topic.ID);
        rq.Splice(new Dictionary<uint, RawRecord>
        {
            [qp.FormId] = qp.WithSubrecords(qs), [qq.FormId] = qq.WithSubrecords(qqs), [qc.FormId] = qc, [qt.FormId] = qt,
        });
        // And a version-control stamp on the child groups of BaseQuest, BaseTopic and BaseCell (Mutagen keeps them on the
        // parent record; WriteOptions.ZeroGroupStamps zeroes them; real donors have them).
        void Stamp(IEnumerable<IRawItem> items)
        {
            foreach (var g in items.OfType<RawGroup>())
            {
                if (g.GroupType is 6 or 7 or 8 or 9 or 10 && (g.Label == Quest.ID || g.Label == Topic.ID || g.Label == Cell.ID))
                    BitConverter.GetBytes(0x00BEEF01u).CopyTo(g.Header, 16);
                Stamp(g.Items);
            }
        }
        Stamp(rq.Groups);
        rq.Write(QuirkDonorPath);

        // DonorSwap.esm (masters Extra.esm, Base.esm): Shared = 5, BaseList2 holding Shared and ExtraGlobal.
        using (var game = new GameData(Dir))
        {
            var xm = game.Open("Extra.esm");
            var bm = game.Open("Base.esm");
            var donor = Plugin.New("DonorSwap.esm", PluginStyle.Full, "test", "donor, masters swapped");
            var dg = (Global)bm.Globals.First(r => r.EditorID == "Shared").DeepCopy(); dg.Data = 5; donor.Globals.Add(dg);
            var dl2 = bm.FormLists.First(r => r.EditorID == "BaseList2").DeepCopy();
            dl2.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(Shared));
            dl2.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(Extra));
            donor.FormLists.Add(dl2);
            PluginWriter.Write(donor, Dir, game, new WriteOptions { GapCheck = false, Masters = [xm.ModKey, bm.ModKey] });
        }

        // DonorL.esm (localized, master Base.esm): BaseQuest renamed.
        using (var game = new GameData(Dir))
        {
            var bm = game.Open("Base.esm");
            var donor = Plugin.New("DonorL.esm", PluginStyle.Full, "test", "localized donor", localized: true);
            var lq = bm.Quests.First().DeepCopy(); lq.Name = Localized.For(donor, "Localized quest"); donor.Quests.Add(lq);
            PluginWriter.Write(donor, Dir, game, Fixtures.NoGapCheck);
        }
    }

    public void Dispose() => temp.Dispose();
}

public class RecordCopyTests(RecordCopyFixture f) : IClassFixture<RecordCopyFixture>
{
    static StarfieldMod NewMod() => Plugin.New("Out.esm", PluginStyle.Full, "test", "copies");

    CopyPlan Copy(StarfieldMod mod, GameData game, params CopyRecord[] list) =>
        RecordCopy.Override(mod, game, f.DonorPath, list);

    InvalidOperationException Refused(params CopyRecord[] list)
    {
        using var game = new GameData(f.Dir);
        return Assert.Throws<InvalidOperationException>(() => Copy(NewMod(), game, list));
    }

    // A localized plugin stores its text as string IDs into its own .strings files, an unlocalized one inline. The copy of a
    // localized donor's record has the text (LocalizedDonorTests has the rest).
    [Fact]
    public void ACopyFromALocalizedDonorHasItsText()
    {
        using var temp = new TempDir();
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        RecordCopy.Override(mod, game, f.LocalizedDonorPath, [new CopyRecord(f.Quest, "QUST", "BaseQuest")]);
        using var back = game.OpenPlugin(PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Equal("Localized quest", back.Quests.Single().Name?.String);
    }

    // A record kept as the donor's bytes would show garbled or wrong text in a localized plugin.
    [Fact]
    public void LocalizedModIsRefused()
    {
        using var game = new GameData(f.Dir);
        var mod = Plugin.New("OutL.esm", PluginStyle.Full, "test", "copies", localized: true);
        var e = Assert.Throws<InvalidOperationException>(() => Copy(mod, game, new CopyRecord(f.Shared, "GLOB", "Shared")));
        Assert.Contains("OutL.esm is localized", e.Message);
        Assert.Empty(mod.EnumerateMajorRecords());
    }

    [Fact]
    public void QuestBringsOnlyItsListedChildren()
    {
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        var plan = Copy(mod, game,
            new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true),
            new CopyRecord(f.Scene, "SCEN", "BaseScene", f.Quest),
            new CopyRecord(f.Topic, "DIAL", "BaseTopic", f.Quest, IsParent: true),
            new CopyRecord(f.Line1, "INFO", "BaseLine1", f.Topic));
        var q = mod.Quests.Single();
        Assert.Equal(f.Quest, q.FormKey);
        Assert.Equal("Donor quest", q.Name?.String);   // the donor's version, not the master's
        Assert.Equal([f.Scene], q.Scenes.Select(s => s.FormKey));
        Assert.Equal([f.Topic], q.DialogTopics.Select(d => d.FormKey));   // BaseTopic2 left out
        Assert.Equal([f.Line1], q.DialogTopics.Single().Responses.Select(i => i.FormKey));   // BaseLine2 left out
        Assert.Equal(4, plan.Copies.Count);
        var c = plan.Copies[f.Line1];
        Assert.Equal("INFO", c.Type);
        Assert.Equal(Path.GetFullPath(f.DonorPath), c.DonorPath);
        Assert.Equal(["Base.esm", "Extra.esm"], c.DonorMasters.Select(m => m.FileName.String));

        // Written and read back, the plugin holds the four records and nothing else.
        PluginWriter.Write(mod, f.Dir, game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(Path.Combine(f.Dir, "Out.esm"));
        Assert.Equal(new[] { f.Quest, f.Scene, f.Topic, f.Line1 }.Order(), back.EnumerateMajorRecords().Select(r => r.FormKey).Order());
    }

    [Fact]
    public void InteriorCellBringsOnlyItsListedPlacedObjects()
    {
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        Copy(mod, game,
            new CopyRecord(f.Cell, "CELL", "BaseCell", IsParent: true),
            new CopyRecord(f.Placed1, "REFR", "BasePlaced1", f.Cell),
            new CopyRecord(f.Placed2, "REFR", "BasePlaced2", f.Cell));
        var block = mod.Cells.Records.Single();
        Assert.Equal(3, block.BlockNumber);
        var sub = block.SubBlocks.Single();
        Assert.Equal(5, sub.BlockNumber);
        var cell = sub.Cells.Single();
        Assert.Equal("Donor cell", cell.Name?.String);
        Assert.Equal([f.Placed1], cell.Temporary.Select(p => p.FormKey));   // BasePlaced3 left out
        Assert.Equal([f.Placed2], cell.Persistent.Select(p => p.FormKey));  // persistent as in the donor
    }

    [Fact]
    public void TopLevelRecordGoesToItsGroup()
    {
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        Copy(mod, game, new CopyRecord(f.Shared, "GLOB", "Shared"));
        Assert.Equal(5f, ((Global)mod.Globals.Single()).Data);
    }

    [Fact]
    public void AFormIdStoredTwiceElsewhereInTheDonorDoesNotStopTheCopy()
    {
        using var temp = new TempDir();
        var raw = RawPlugin.Read(f.DonorPath);
        RawGroup Holder(IEnumerable<IRawItem> items) => items.OfType<RawGroup>().Select(g => g.Items.OfType<RawRecord>().Any(r => r.FormId == f.Placed1.ID) ? g : Holder(g.Items)).FirstOrDefault(g => g != null)!;
        var cell = Holder(raw.Groups);
        cell.Items.Add(cell.Items.OfType<RawRecord>().First(r => r.FormId == f.Placed1.ID));
        var donor = Path.Combine(temp.Path, "Donor.esm");
        raw.Write(donor);
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        RecordCopy.Override(mod, game, donor, [new CopyRecord(f.List2, "FLST", "BaseList2")]);
        using var back = game.OpenPlugin(PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Equal([f.Extra], back.FormLists.Single().Items.Select(l => l.FormKey));
    }

    [Fact]
    public void RefusesAWorldspaceCellAndItsPlacedObjects()
    {
        Assert.Contains("worldspace BaseWorld", Refused(new CopyRecord(f.WorldTop, "CELL", "BaseWorldTop")).Message);
        Assert.Contains("worldspace BaseWorld", Refused(new CopyRecord(f.WorldPlaced, "REFR", "BaseWorldPlaced", f.WorldTop)).Message);
    }

    [Fact]
    public void RefusesTheDonorsOwnRecordAndALinkToIt()
    {
        Assert.Contains("Donor.esm's own new records", Refused(new CopyRecord(f.DonorOwn, "GLOB", "DonorOwn")).Message);
        var e = Refused(new CopyRecord(f.List, "FLST", "BaseList"));
        Assert.Contains($"BaseList points at {f.DonorOwn} (one of Donor.esm's own records)", e.Message);
    }

    [Fact]
    public void RefusesALinkOutsideTheAllowedMasters()
    {
        var list = new[] { new CopyRecord(f.List2, "FLST", "BaseList2") };
        using (var game = new GameData(f.Dir)) RecordCopy.Override(NewMod(), game, f.DonorPath, list);   // both masters allowed
        using var g2 = new GameData(f.Dir);
        var e = Assert.Throws<InvalidOperationException>(() =>
            RecordCopy.Override(NewMod(), g2, f.DonorPath, list, [ModKey.FromFileName("Base.esm")]));
        Assert.Contains("BaseList2 points at", e.Message);
        Assert.Contains("Extra.esm isn't an allowed master", e.Message);
    }

    [Fact]
    public void RefusesATypeMismatch() =>
        Assert.Contains("is a GLOB in Donor.esm, listed as QUST", Refused(new CopyRecord(f.Shared, "QUST", "Shared")).Message);

    [Fact]
    public void RefusesAnEditorIdMismatch()
    {
        Assert.Contains("is Shared in Donor.esm, listed as Other", Refused(new CopyRecord(f.Shared, "GLOB", "Other")).Message);
        Assert.Contains("listed as (no EditorID)", Refused(new CopyRecord(f.Shared, "GLOB", null)).Message);
    }

    [Fact]
    public void RefusesAParentMismatch()
    {
        var e = Refused(
            new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true),
            new CopyRecord(f.Topic2, "DIAL", "BaseTopic2", f.Quest, IsParent: true),
            new CopyRecord(f.Line1, "INFO", "BaseLine1", f.Topic2));
        Assert.Contains($"sits under {f.Topic} in Donor.esm, listed under {f.Topic2}", e.Message);
        // A child listed as top-level is refused too, not copied into a group of its own.
        Assert.Contains("listed under none", Refused(new CopyRecord(f.Scene, "SCEN", "BaseScene")).Message);
    }

    [Fact]
    public void RefusesAParentWithNoListedChildren()
    {
        Assert.Contains("listed as a parent but holds no listed record", Refused(new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true)).Message);
        Assert.Contains("listed as a parent but holds no listed record", Refused(new CopyRecord(f.Cell, "CELL", "BaseCell", IsParent: true)).Message);
        Assert.Contains("listed as a parent but holds no listed record", Refused(
            new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true),
            new CopyRecord(f.Scene, "SCEN", "BaseScene", f.Quest),
            new CopyRecord(f.Topic, "DIAL", "BaseTopic", f.Quest, IsParent: true)).Message);
        Assert.Contains("only a quest, topic or interior cell", Refused(new CopyRecord(f.Shared, "GLOB", "Shared", IsParent: true)).Message);
    }

    [Fact]
    public void RefusesAChildWhoseParentIsNotListed() =>
        Assert.Contains($"its quest {f.Quest} isn't in the list", Refused(new CopyRecord(f.Scene, "SCEN", "BaseScene", f.Quest)).Message);

    [Fact]
    public void PlanIsSharedAndDeclaresOnlyCopiedRecords()
    {
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        Assert.Null(RecordCopy.PlanFor(mod));
        var plan = Copy(mod, game, new CopyRecord(f.Shared, "GLOB", "Shared"));
        Assert.Same(plan, RecordCopy.PlanFor(mod));
        Assert.Same(plan, Copy(mod, game, new CopyRecord(f.Cell, "CELL", "BaseCell")));
        Assert.Equal(2, plan.Copies.Count);
        Assert.Empty(plan.Declared(f.Shared));
        plan.Declare(f.Shared, "FLTV");
        Assert.Equal(["FLTV"], plan.Declared(f.Shared));
        Assert.Contains("wasn't copied", Assert.Throws<ArgumentException>(() => plan.Declare(f.Quest, "FULL")).Message);
        Assert.Contains("isn't a subrecord type", Assert.Throws<ArgumentException>(() => plan.Declare(f.Shared, "FULLX")).Message);
        // The same record copied twice into one mod is refused, in one list or across calls.
        Assert.Contains("is already in Out.esm", Assert.Throws<InvalidOperationException>(() => Copy(mod, game, new CopyRecord(f.Shared, "GLOB", "Shared"))).Message);
        Assert.Contains("is listed twice", Refused(new CopyRecord(f.Shared, "GLOB", "Shared"), new CopyRecord(f.Shared, "GLOB", "Shared")).Message);
    }

    // ---- PluginWriter.Write: the splice and the byte proof --------------------------------------------------------

    CopyRecord SharedRec => new(f.Shared, "GLOB", "Shared");

    /// <summary>Runs a and returns what it printed. Other test classes may print in between; the tests look only for
    /// their own lines.</summary>
    static string Printed(Action a)
    {
        var old = Console.Out;
        var w = new StringWriter();
        Console.SetOut(w);
        try { a(); } finally { Console.SetOut(old); }
        return w.ToString();
    }

    static RawRecord Stored(string path, string type, uint formId) =>
        RawPlugin.Read(path).Records().Single(r => r.Type == type && r.FormId == formId);

    [Fact]
    public void CopiedRecordKeepsTheDonorsBytesAndNothingElseChanges()
    {
        using var temp = new TempDir();
        var (withCopy, without) = (temp.Sub("copy"), temp.Sub("plain"));
        // The same plugin twice: an own global, then Shared from DonorZ.esm, once through RecordCopy and once by hand
        // (no copy plan, so Mutagen's write stays as it is).
        using (var game = new GameData(f.Dir))
        {
            var mod = NewMod();
            mod.Globals.AddNew("BejOwn");
            RecordCopy.Override(mod, game, f.ZippedDonorPath, [SharedRec]);
            var line = Printed(() => PluginWriter.Write(mod, withCopy, game, Fixtures.NoGapCheck));
            Assert.Contains("BuildKit: copied 1 records from DonorZ.esm: 1 kept as the donor's stored bytes, 0 rebuilt from its subrecords " +
                            "(0 with declared changes, 0 with FormIDs renumbered for Out.esm's master order)", line);
        }
        using (var game = new GameData(f.Dir))
        {
            game.Open("Base.esm"); game.Open("Extra.esm");
            using var donor = game.OpenPlugin(f.ZippedDonorPath);
            var mod = NewMod();
            mod.Globals.AddNew("BejOwn");
            mod.Globals.Add((Global)donor.Globals.Single(g => g.FormKey == f.Shared).DeepCopy());
            var line = Printed(() => PluginWriter.Write(mod, without, game, Fixtures.NoGapCheck));
            Assert.DoesNotContain("BuildKit: copied", line);   // no copy, no splice
        }
        var copied = Path.Combine(withCopy, "Out.esm");
        var plain = Path.Combine(without, "Out.esm");
        var theirs = Stored(f.ZippedDonorPath, "GLOB", f.Shared.ID);
        Assert.True(theirs.IsCompressed);
        Assert.Equal(theirs.Bytes, Stored(copied, "GLOB", f.Shared.ID).Bytes);           // the donor's stored bytes
        Assert.NotEqual(theirs.Bytes, Stored(plain, "GLOB", f.Shared.ID).Bytes);         // which Mutagen doesn't write
        // Everything else is Mutagen's write: the plain build with only that record put back is the same file.
        var expect = RawPlugin.Read(plain);
        expect.Splice(new Dictionary<uint, RawRecord> { [theirs.FormId] = theirs });
        Assert.Equal(expect.ToBytes(), File.ReadAllBytes(copied));
    }

    // PluginWriter takes the compressed flag off deleted records (Mutagen issue #771), but not off a copy: its bytes are the donor's.
    [Fact]
    public void ACopyOfADeletedCompressedRecordKeepsTheDonorsBytes()
    {
        using var temp = new TempDir();
        var donorPath = Path.Combine(temp.Path, "Donor.esm");
        FormKey key;
        using (var game = new GameData(temp.Path))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            key = b.Npcs.AddNew("BaseNpc").FormKey;
            PluginWriter.Write(b, temp.Path, game, Fixtures.NoGapCheck);
        }
        using (var game = new GameData(temp.Path))
        {
            var d = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            d.Npcs.GetOrAddAsOverride(game.Open("Base.esm").Npcs.Single());
            PluginWriter.Write(d, temp.Path, game, Fixtures.NoGapCheck);
        }
        // Deleted, with its compressed data still there, as another tool may write it.
        var raw = RawPlugin.Read(donorPath);
        var npc = raw.Records().Single(r => r.Type == "NPC_");
        var bytes = (byte[])npc.Bytes.Clone();
        bytes[8] |= 0x20;
        raw.Splice(new Dictionary<uint, RawRecord> { [npc.FormId] = npc with { Flags = npc.Flags | 0x20, Bytes = bytes } });
        raw.Write(donorPath);
        using var data = new GameData(temp.Path);
        data.Open("Base.esm");
        var mod = NewMod();
        RecordCopy.Override(mod, data, donorPath, [new CopyRecord(key, "NPC_", "BaseNpc")]);
        var copy = Stored(PluginWriter.Write(mod, temp.Sub("out"), data, Fixtures.NoGapCheck), "NPC_", key.ID);
        Assert.True(copy.IsCompressed);
        Assert.Equal(bytes, copy.Bytes);
        Assert.True(mod.Npcs.Single().IsCompressed);
    }

    [Fact]
    public void DonorWithAnotherMasterOrderIsRenumbered()
    {
        using var temp = new TempDir();
        using var game = new GameData(f.Dir);
        game.Open("Base.esm"); game.Open("Extra.esm");   // Out.esm lists Base.esm, Extra.esm; the donor the other way
        var mod = NewMod();
        RecordCopy.Override(mod, game, f.SwappedDonorPath, [SharedRec, new CopyRecord(f.List2, "FLST", "BaseList2")]);
        string path = "";
        var line = Printed(() => path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains("copied 2 records from DonorSwap.esm: 1 kept as the donor's stored bytes, 1 rebuilt from its subrecords " +
                        "(0 with declared changes, 1 with FormIDs renumbered for Out.esm's master order)", line);
        Assert.Equal(["Base.esm", "Extra.esm"], GameData.HeaderMasters(path));
        // Shared: the donor's bytes, its FormID as Out.esm stores it (Base.esm is master 1 in the donor, 0 here).
        var theirs = Stored(f.SwappedDonorPath, "GLOB", 0x01000000 | f.Shared.ID);
        var ours = Stored(path, "GLOB", f.Shared.ID);
        Assert.Equal(theirs.Bytes.AsSpan(0, 12).ToArray(), ours.Bytes.AsSpan(0, 12).ToArray());
        Assert.Equal(theirs.Bytes.AsSpan(16).ToArray(), ours.Bytes.AsSpan(16).ToArray());
        // BaseList2 read back points at the same records.
        using var back = game.OpenPlugin(path);
        Assert.Equal(5f, ((IGlobalGetter)back.Globals.Single()).Data);
        Assert.Equal([f.Shared, f.Extra], back.FormLists.Single().Items.Select(l => l.FormKey));

        // A changed link in a renumbered record is still a change.
        using var g2 = new GameData(f.Dir);
        g2.Open("Base.esm"); g2.Open("Extra.esm");
        var mod2 = NewMod();
        RecordCopy.Override(mod2, g2, f.SwappedDonorPath, [new CopyRecord(f.List2, "FLST", "BaseList2")]);
        mod2.FormLists.Single().Items[1] = new FormLink<IStarfieldMajorRecordGetter>(f.List);
        var e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod2, temp.Sub("changed"), g2, Fixtures.NoGapCheck));
        Assert.Contains($"FLST {f.List2} (BaseList2): LNAM #2 differs from DonorSwap.esm's and isn't declared", e.Message);
        // So is a link moved to the record with the same ID in the other master, though its bytes are the donor's:
        // DonorSwap.esm stores ExtraGlobal as 00000800, and Out.esm stores BaseQuest so.
        Assert.Equal(f.Extra.ID, f.Quest.ID);
        var mod3 = NewMod();
        RecordCopy.Override(mod3, g2, f.SwappedDonorPath, [new CopyRecord(f.List2, "FLST", "BaseList2")]);
        mod3.FormLists.Single().Items[1] = new FormLink<IStarfieldMajorRecordGetter>(f.Quest);
        e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod3, temp.Sub("same-id"), g2,
            new WriteOptions { GapCheck = false, Masters = [ModKey.FromFileName("Base.esm"), ModKey.FromFileName("Extra.esm")] }));
        Assert.Contains($"FLST {f.List2} (BaseList2): LNAM #2 differs from DonorSwap.esm's and isn't declared", e.Message);
        // And with Extra.esm left out of the masters (no record points into it any more).
        var mod4 = NewMod();
        RecordCopy.Override(mod4, g2, f.SwappedDonorPath, [new CopyRecord(f.List2, "FLST", "BaseList2")]);
        mod4.FormLists.Single().Items[1] = new FormLink<IStarfieldMajorRecordGetter>(f.Quest);
        e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod4, temp.Sub("same-id-2"), g2, Fixtures.NoGapCheck));
        Assert.Contains($"FLST {f.List2} (BaseList2): LNAM #2 differs from DonorSwap.esm's and isn't declared", e.Message);
    }

    [Fact]
    public void DeclaredChangePasses()
    {
        using var temp = new TempDir();
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        var plan = RecordCopy.Override(mod, game, f.ZippedDonorPath, [SharedRec]);
        ((Global)mod.Globals.Single()).Data = 7;
        plan.Declare(f.Shared, "FLTV");
        string path = "";
        var line = Printed(() => path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains("copied 1 records from DonorZ.esm: 0 kept as the donor's stored bytes, 1 rebuilt from its subrecords (1 with declared changes, 0 with", line);
        var theirs = Stored(f.ZippedDonorPath, "GLOB", f.Shared.ID);
        var ours = Stored(path, "GLOB", f.Shared.ID);
        Assert.True(ours.IsCompressed);                                                  // compressed like the donor's
        Assert.Equal(theirs.Bytes.AsSpan(8, 16).ToArray(), ours.Bytes.AsSpan(8, 16).ToArray());   // the donor's header
        var (ts, os) = (theirs.Subrecords(), ours.Subrecords());
        Assert.Equal(ts.Select(s => s.Sig), os.Select(s => s.Sig));
        for (var i = 0; i < ts.Count; i++)
            if (ts[i].Sig == "FLTV") Assert.Equal(7f, BitConverter.ToSingle(os[i].Data));
            else Assert.Equal(ts[i].Data, os[i].Data);
    }

    [Fact]
    public void UndeclaredChangeStopsTheBuild()
    {
        using var temp = new TempDir();
        InvalidOperationException Stopped(Action<StarfieldMod, CopyPlan> change, params CopyRecord[] list)
        {
            using var game = new GameData(f.Dir);
            var mod = NewMod();
            var plan = RecordCopy.Override(mod, game, f.DonorPath, list);
            change(mod, plan);
            return Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        }
        // A changed field.
        var e = Stopped((m, _) => ((Global)m.Globals.Single()).Data = 7, SharedRec);
        Assert.Contains($"GLOB {f.Shared} (Shared): FLTV #1 differs from Donor.esm's and isn't declared; declare it with CopyPlan.Declare({f.Shared}, \"FLTV\")", e.Message);
        // A field declared on another record doesn't count.
        var list2 = new CopyRecord(f.List2, "FLST", "BaseList2");
        e = Stopped((m, p) => { ((Global)m.Globals.Single()).Data = 7; p.Declare(f.List2, "FLTV"); }, SharedRec, list2);
        Assert.Contains("FLTV #1 differs from Donor.esm's", e.Message);
        // An added subrecord.
        e = Stopped((m, _) => m.FormLists.Single().Items.Add(new FormLink<IStarfieldMajorRecordGetter>(f.Shared)), list2);
        Assert.Contains($"FLST {f.List2} (BaseList2): Mutagen's write has LNAM where Donor.esm has ANAM (undeclared subrecord 3); declare the subrecord with CopyPlan.Declare", e.Message);
        // A removed subrecord.
        e = Stopped((m, _) => m.FormLists.Single().Items.Clear(), list2);
        Assert.Contains($"Mutagen's write has no LNAM, which Donor.esm has. If you took it out of the copy, declare it with CopyPlan.Declare({f.List2}, \"LNAM\")", e.Message);
        // Changed record flags.
        e = Stopped((m, _) => m.Globals.Single().MajorRecordFlagsRaw |= 0x800, SharedRec);
        Assert.Contains("record flags are 00000000 in Donor.esm and 00000800 in Mutagen's write", e.Message);
    }

    [Fact]
    public void UnchangedCopyKeepsTheDonorsBytesThoughMutagenWritesThemDifferently()
    {
        using var temp = new TempDir();
        CopyRecord[] list = [new CopyRecord(f.Cell, "CELL", "BaseCell", IsParent: true), new CopyRecord(f.Placed1, "REFR", "BasePlaced1", f.Cell)];
        var theirs = Stored(f.QuirkDonorPath, "REFR", f.Placed1.ID);
        Assert.Equal(0x80, theirs.Subrecords().Single(s => s.Sig == "DATA").Data[15]);   // -0.0 in the donor
        using (var game = new GameData(f.Dir))
        {
            // Mutagen alone writes it as 0.0: copied by hand (no plan), the record isn't the donor's.
            game.Open("Base.esm"); game.Open("Extra.esm");
            using var donor = game.OpenPlugin(f.QuirkDonorPath);
            var plain = NewMod();
            var cell = donor.Cells.Single().SubBlocks.Single().Cells.Single().DeepCopy();
            cell.Persistent.Clear();
            cell.Temporary.RemoveAll(p => p.FormKey != f.Placed1);
            plain.Cells.Add(new CellBlock
            {
                BlockNumber = 3, GroupType = GroupTypeEnum.InteriorCellBlock,
                SubBlocks = new ExtendedList<CellSubBlock> { new CellSubBlock { BlockNumber = 5, GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = new ExtendedList<Cell> { cell } } },
            });
            var plainPath = PluginWriter.Write(plain, temp.Sub("plain"), game, Fixtures.NoGapCheck);
            Assert.Equal(0, Stored(plainPath, "REFR", f.Placed1.ID).Subrecords().Single(s => s.Sig == "DATA").Data[15]);
        }
        using (var game = new GameData(f.Dir))
        {
            // Through RecordCopy, unchanged: the donor's stored bytes.
            var mod = NewMod();
            RecordCopy.Override(mod, game, f.QuirkDonorPath, list);
            string path = "";
            var line = Printed(() => path = PluginWriter.Write(mod, temp.Sub("copy"), game, Fixtures.NoGapCheck));
            Assert.Contains("copied 2 records from DonorQ.esm: 2 kept as the donor's stored bytes, 0 rebuilt", line);
            Assert.Equal(theirs.Bytes, Stored(path, "REFR", f.Placed1.ID).Bytes);
        }
        using (var game = new GameData(f.Dir))
        {
            // A change to it still goes through the proof.
            var mod = NewMod();
            RecordCopy.Override(mod, game, f.QuirkDonorPath, list);
            ((PlacedObject)mod.Cells.Single().SubBlocks.Single().Cells.Single().Temporary.Single()).Position = new P3Float(1, 0, 0);
            var e = Assert.Throws<InvalidOperationException>(() => PluginWriter.Write(mod, temp.Sub("changed"), game, Fixtures.NoGapCheck));
            Assert.Contains($"REFR {f.Placed1} (BasePlaced1): DATA #1 differs from DonorQ.esm's and isn't declared", e.Message);
        }
        using (var game = new GameData(f.Dir))
        {
            // A copied quest, topic or cell the builder adds its own child under is unchanged as a record: the donor's
            // bytes (the quest's ANAM, the topic's and cell's subrecord order kept).
            var mod = NewMod();
            RecordCopy.Override(mod, game, f.QuirkDonorPath,
            [
                new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true), new CopyRecord(f.Scene, "SCEN", "BaseScene", f.Quest),
                new CopyRecord(f.Topic, "DIAL", "BaseTopic", f.Quest, IsParent: true), new CopyRecord(f.Line1, "INFO", "BaseLine1", f.Topic),
                .. list,
            ]);
            mod.Quests.Single().DialogTopics.Add(new DialogTopic(mod) { EditorID = "BejOwnTopic" });
            mod.Quests.Single().DialogTopics.Single(d => d.FormKey == f.Topic).Responses.Add(new DialogResponses(mod) { EditorID = "BejOwnLine" });
            mod.Cells.Single().SubBlocks.Single().Cells.Single().Temporary.Add(new PlacedObject(mod) { EditorID = "BejOwnPlaced" });
            string path = "";
            var line = Printed(() => path = PluginWriter.Write(mod, temp.Sub("quest"), game, Fixtures.NoGapCheck));
            Assert.Contains("copied 6 records from DonorQ.esm: 6 kept as the donor's stored bytes", line);
            foreach (var (type, fk) in new[] { ("QUST", f.Quest), ("DIAL", f.Topic), ("CELL", f.Cell) })
                Assert.Equal(Stored(f.QuirkDonorPath, type, fk.ID).Bytes, Stored(path, type, fk.ID).Bytes);
            using var back = game.OpenPlugin(path);
            Assert.Equal(["BejOwnLine", "BejOwnPlaced", "BejOwnTopic"],
                back.EnumerateMajorRecords().Select(r => r.EditorID).Where(n => n?.StartsWith("BejOwn") == true).Order());
        }
    }

    // Since 0.10.1: the quest's next alias ID and the placed object's -0.0, which Mutagen writes otherwise, stay the donor's
    // when another field changes, and the copies listed with them (a scene, a topic, a line, a cell) stay whole.
    [Fact]
    public void ADeclaredChangeKeepsWhatMutagenWritesDifferently()
    {
        using var temp = new TempDir();
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        var plan = RecordCopy.Override(mod, game, f.QuirkDonorPath,
        [
            new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true), new CopyRecord(f.Scene, "SCEN", "BaseScene", f.Quest),
            new CopyRecord(f.Topic, "DIAL", "BaseTopic", f.Quest, IsParent: true), new CopyRecord(f.Line1, "INFO", "BaseLine1", f.Topic),
            new CopyRecord(f.Cell, "CELL", "BaseCell", IsParent: true), new CopyRecord(f.Placed1, "REFR", "BasePlaced1", f.Cell),
        ]);
        mod.Quests.Single().Name = "New name";
        plan.Declare(f.Quest, "FULL");
        ((PlacedObject)mod.Cells.Single().SubBlocks.Single().Cells.Single().Temporary.Single()).Scale = 2;
        plan.Declare(f.Placed1, "XSCL");
        var path = "";
        var line = Printed(() => path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck));
        Assert.Contains("copied 6 records from DonorQ.esm: 4 kept as the donor's stored bytes, 2 rebuilt from its subrecords (2 with declared changes, 0 with", line);
        foreach (var (type, fk, sig) in new[] { ("QUST", f.Quest, "FULL"), ("REFR", f.Placed1, "XSCL") })
        {
            var (theirs, ours) = (Stored(f.QuirkDonorPath, type, fk.ID).Subrecords(), Stored(path, type, fk.ID).Subrecords());
            Assert.Equal(theirs.Where(s => s.Sig != sig), ours.Where(s => s.Sig != sig), (x, y) => x.Sig == y.Sig && x.Data.SequenceEqual(y.Data));
            Assert.Single(ours, s => s.Sig == sig);
        }
        using var back = game.OpenPlugin(path);
        Assert.Equal("New name", back.Quests.Single().Name?.String);
    }

    [Fact]
    public void DeclaredAddedSubrecordPasses()
    {
        using var temp = new TempDir();
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        var plan = RecordCopy.Override(mod, game, f.DonorPath, [new CopyRecord(f.List2, "FLST", "BaseList2")]);
        mod.FormLists.Single().Items.Add(new FormLink<IStarfieldMajorRecordGetter>(f.Shared));
        plan.Declare(f.List2, "LNAM");
        var path = PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(path);
        Assert.Equal([f.Extra, f.Shared], back.FormLists.Single().Items.Select(l => l.FormKey));
    }

    // ---- A line added under a copied topic: the topic's line list (TIFL, one FormID per line, and TIFC, their count) ---------------

    /// <summary>What the donor's topic has as its line list: both its lines, no list, or an empty one (TIFC 0, as some real plugins have).</summary>
    public enum DonorList { BothLines, None, Empty }

    /// <summary>DonorT.esm in dir: BaseQuest overridden, with BaseTopic (two lines) and the given line list.</summary>
    string TopicListDonor(string dir, DonorList has)
    {
        using var game = new GameData(f.Dir);
        var donor = Plugin.New("DonorT.esm", PluginStyle.Full, "test", "donor with a topic line list");
        var q = game.Open("Base.esm").Quests.First().DeepCopy();
        q.DialogTopics.Single(d => d.FormKey == f.Topic).TopicInfoList = has switch
        {
            DonorList.BothLines => [new FormLink<IDialogResponsesGetter>(f.Line1), new FormLink<IDialogResponsesGetter>(f.Line2)],
            DonorList.Empty => [],
            _ => null,
        };
        donor.Quests.Add(q);
        return PluginWriter.Write(donor, dir, game, Fixtures.NoGapCheck);
    }

    /// <summary>Copies BaseTopic from DonorT.esm, adds a line of the mod's own under it (setList: and to its list, as the
    /// README's example does, which leaves a topic without a list alone), and writes the plugin.
    /// Returns the line's stored FormID and the written topic's subrecords.</summary>
    (uint Line, List<(string Sig, byte[] Data)> Topic) AddLine(string dir, bool setList, string[] declare, DonorList has = DonorList.BothLines)
    {
        var donorPath = TopicListDonor(dir, has);
        using var game = new GameData(f.Dir);
        var mod = NewMod();
        var plan = RecordCopy.Override(mod, game, donorPath,
        [
            new CopyRecord(f.Quest, "QUST", "BaseQuest", IsParent: true), new CopyRecord(f.Topic, "DIAL", "BaseTopic", f.Quest, IsParent: true),
            new CopyRecord(f.Line1, "INFO", "BaseLine1", f.Topic), new CopyRecord(f.Line2, "INFO", "BaseLine2", f.Topic),
        ]);
        var topic = mod.Quests.Single().DialogTopics.Single();
        var line = new DialogResponses(mod) { EditorID = "BejOwnLine" };
        topic.Responses.Add(line);
        if (setList && topic.TopicInfoList is { Count: > 0 } list)
        {
            list.Add(new FormLink<IDialogResponsesGetter>(line.FormKey));
            foreach (var sig in declare) plan.Declare(f.Topic, sig);
        }
        var path = PluginWriter.Write(mod, dir, game, Fixtures.NoGapCheck);
        var own = RawPlugin.Read(path).Records().Single(r => r.Type == "INFO" && r.FormId != f.Line1.ID && r.FormId != f.Line2.ID);
        return (own.FormId, Stored(path, "DIAL", f.Topic.ID).Subrecords().ToList());
    }

    static uint[] Values(List<(string Sig, byte[] Data)> subs, string sig) =>
        subs.Single(s => s.Sig == sig).Data.Chunk(4).Select(b => BitConverter.ToUInt32(b)).ToArray();

    [Fact]
    public void LineAddedToACopiedTopicIsInItsListWhenSetAndDeclared()
    {
        using var temp = new TempDir();
        var (line, topic) = AddLine(temp.Path, setList: true, ["TIFL", "TIFC"]);
        Assert.Equal([f.Line1.ID, f.Line2.ID, line], Values(topic, "TIFL"));   // Base.esm is master 0
        Assert.Equal([3u], Values(topic, "TIFC"));
    }

    [Fact]
    public void LineAddedToACopiedTopicStopsTheBuildWhenTheListIsNotDeclared()
    {
        using var temp = new TempDir();
        foreach (var declare in new string[][] { [], ["TIFL"], ["TIFC"] })
        {
            var e = Assert.Throws<InvalidOperationException>(() => AddLine(temp.Path, setList: true, declare));
            Assert.Contains($"DIAL {f.Topic} (BaseTopic): ", e.Message);
            Assert.Contains("CopyPlan.Declare", e.Message);
        }
    }

    [Fact]
    public void LineAddedToACopiedTopicWithoutTheListKeepsTheDonorsList()
    {
        using var temp = new TempDir();
        var (_, topic) = AddLine(temp.Path, setList: false, []);
        Assert.Equal([f.Line1.ID, f.Line2.ID], Values(topic, "TIFL"));
        Assert.Equal([2u], Values(topic, "TIFC"));
    }

    [Theory]
    [InlineData(DonorList.None)]
    [InlineData(DonorList.Empty)]
    public void LineAddedToACopiedTopicThatHasNoListStartsNone(DonorList has)
    {
        using var temp = new TempDir();
        var (_, topic) = AddLine(temp.Path, setList: true, ["TIFL", "TIFC"], has);
        Assert.DoesNotContain(topic, s => s.Sig == "TIFL" && s.Data.Length > 0);   // a list here would name only the new line
    }
}

using System.Reflection;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

// A copy brings no record the builder didn't list (since 0.10.2): the bytes of such a record aren't proved, and its links
// that Mutagen doesn't list would keep the donor's numbers. All plugins are made up by the fixture (no game files).
public sealed class RecordCopyChildrenFixture : IDisposable
{
    readonly TempDir temp = new();
    public string Dir => temp.Path;
    public FormKey Keyword, Place, EmptyWorld;

    static readonly ModKey First = ModKey.FromFileName("First.esm"), Base = ModKey.FromFileName("Base.esm");

    public RecordCopyChildrenFixture()
    {
        using (var game = new GameData(Dir))
        {
            var a = Plugin.New("First.esm", PluginStyle.Full, "test", "first master");
            a.Globals.AddNew("FirstGlobal");
            PluginWriter.Write(a, Dir, game, Fixtures.NoGapCheck);
        }

        // Base.esm: a record of each kind that can hold others, with one record of each kind in it.
        using (var game = new GameData(Dir))
        {
            var b = Plugin.New("Base.esm", PluginStyle.Full, "test", "base master");
            Keyword = b.Keywords.AddNew("BaseKeyword").FormKey;
            Place = b.Locations.AddNew("BasePlace").FormKey;
            var q = b.Quests.AddNew("BaseQuest");
            q.Scenes.Add(new Scene(b) { EditorID = "BaseScene" });
            q.DialogBranches.Add(new DialogBranch(b) { EditorID = "BaseBranch" });
            var t = new DialogTopic(b) { EditorID = "BaseTopic" };
            t.Responses.Add(new DialogResponses(b) { EditorID = "BaseLine" });
            q.DialogTopics.Add(t);
            var room = Filled(b, "BaseRoom");
            room.Flags = Cell.Flag.IsInteriorCell;
            Fixtures.AddInteriorCell(b, room);
            b.Worldspaces.AddNew("TopWorld").TopCell = Filled(b, "TopWorldCell");
            var outside = Filled(b, "OutsideWorldCell");
            outside.Grid = new CellGrid();
            var sub = new WorldspaceSubBlock { GroupType = GroupTypeEnum.ExteriorCellSubBlock };
            sub.Items.Add(outside);
            var block = new WorldspaceBlock { GroupType = GroupTypeEnum.ExteriorCellBlock };
            block.Items.Add(sub);
            b.Worldspaces.AddNew("OutsideWorld").SubCells.Add(block);
            var empty = b.Worldspaces.AddNew("EmptyWorld");
            empty.Location.SetTo(Place);
            EmptyWorld = empty.FormKey;
            PluginWriter.Write(b, Dir, game, Fixtures.NoGapCheck);
        }

        // Overrides of all of it, with First.esm listed before Base.esm: Patch.esm, and PatchL.esm, which is localized.
        foreach (var name in new[] { "Patch.esm", "PatchL.esm" })
        {
            using var game = new GameData(Dir);
            game.Open("First.esm");
            var b = game.Open("Base.esm");
            var d = Plugin.New(name, PluginStyle.Full, "test", "donor", localized: name == "PatchL.esm");
            var quest = b.Quests.Single().DeepCopy();
            if (d.UsingLocalization) quest.Name = Localized.Text("Quest");   // a text, so it has string tables
            d.Quests.Add(quest);
            Fixtures.AddInteriorCell(d, b.Cells.Single().SubBlocks.Single().Cells.Single().DeepCopy());
            foreach (var w in b.Worldspaces) d.Worldspaces.Add(w.DeepCopy());
            PluginWriter.Write(d, Dir, game, new WriteOptions { GapCheck = false, Masters = [First, Base] });
        }
    }

    static Cell Filled(StarfieldMod b, string name)
    {
        var c = new Cell(b) { EditorID = name };
        c.Persistent.Add(new PlacedObject(b) { EditorID = name + "Kept" });
        c.Temporary.Add(new PlacedObject(b) { EditorID = name + "Placed" });
        c.Temporary.Add(new PlacedNpc(b) { EditorID = name + "Person" });
        c.NavigationMeshes.Add(new NavigationMesh(b) { EditorID = name + "Mesh" });
        return c;
    }

    public void Dispose() => temp.Dispose();
}

public class RecordCopyChildrenTests(RecordCopyChildrenFixture f) : IClassFixture<RecordCopyChildrenFixture>
{
    static readonly ModKey Base = ModKey.FromFileName("Base.esm");

    static string Edid(RawRecord r) => r.Subrecords().Where(s => s.Sig == "EDID").Select(s => System.Text.Encoding.ASCII.GetString(s.Data).TrimEnd('\0')).FirstOrDefault() ?? "";

    /// <summary>The donor's record with this EditorID, as a list entry (Base.esm is the donor's last master, or the donor).</summary>
    CopyRecord Entry(string edid, FormKey? parent = null)
    {
        var r = RawPlugin.Read(Path.Combine(f.Dir, "Base.esm")).Records().Single(r => Edid(r) == edid);
        return new CopyRecord(new FormKey(Base, r.FormId), r.Type, edid, parent);
    }

    /// <summary>Copies the entries out of the donor and returns the written plugin's records.</summary>
    List<RawRecord> Copied(string donor, bool asNew, params CopyRecord[] list)
    {
        using var temp = new TempDir();
        using var game = new GameData(f.Dir);
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "out");
        var path = Path.Combine(f.Dir, donor);
        if (asNew) RecordCopy.AsNew(mod, game, path, list.Select(e => (e, "New" + e.EditorId)), [Base]);
        else RecordCopy.Override(mod, game, path, list, [Base]);
        return RawPlugin.Read(PluginWriter.Write(mod, temp.Path, game, Fixtures.NoGapCheck)).Records().ToList();
    }

    /// <summary>The donor with a Ship Arrival link to Base.esm's keyword added to one placed object, as a new file.</summary>
    string WithShipArrival(string placed)
    {
        var raw = RawPlugin.Read(Path.Combine(f.Dir, "Patch.esm"));
        var r = raw.Records().Single(r => Edid(r) == placed);
        raw.Splice(new Dictionary<uint, RawRecord>
        {
            [r.FormId] = r.WithSubrecords(r.Subrecords().Append(("XSAD", [.. BitConverter.GetBytes(0x01000000 | f.Keyword.ID), .. new byte[13]]))),
        });
        var name = $"Patch{placed}.esm";
        raw.Write(Path.Combine(f.Dir, name));
        return name;
    }

    [Theory]
    [InlineData("OutsideWorld", "OutsideWorldCellPlaced")]
    [InlineData("TopWorld", "TopWorldCellPlaced")]
    public void AWorldspaceDoesntBringAPlacedObjectWithAWrongLink(string world, string placed)
    {
        // Base.esm is the donor's second master and Out.esm's first, so the link 01000800 has to become 00000800.
        var donor = WithShipArrival(placed);
        var e = Assert.Throws<InvalidOperationException>(() => Copied(donor, false, Entry(world)));
        Assert.Contains($"({world}) holds other records in {donor}", e.Message);
        Assert.Contains("in a plugin editor such as the Creation Kit", e.Message);
    }

    [Theory]
    [InlineData("Patch.esm")]
    [InlineData("PatchL.esm")]
    [InlineData("Base.esm")]
    public void AWorldspaceThatHoldsRecordsIsRefusedFromEveryDonor(string donor)
    {
        foreach (var world in new[] { "OutsideWorld", "TopWorld" })
        {
            Assert.Contains("holds other records in " + donor, Assert.Throws<InvalidOperationException>(() => Copied(donor, false, Entry(world))).Message);
            Assert.Throws<InvalidOperationException>(() => Copied(donor, true, Entry(world)));
        }
    }

    [Theory]
    [InlineData("Patch.esm")]
    [InlineData("PatchL.esm")]
    [InlineData("Base.esm")]
    public void AWorldspaceWithoutRecordsStillCopies(string donor)
    {
        var r = Assert.Single(Copied(donor, false, Entry("EmptyWorld")));
        Assert.Equal(("WRLD", f.EmptyWorld.ID), (r.Type, r.FormId));   // Base.esm is Out.esm's first master
        Assert.Contains(r.Subrecords(), s => s.Data.SequenceEqual(BitConverter.GetBytes(f.Place.ID)));
    }

    [Theory]
    [InlineData("Patch.esm")]
    [InlineData("PatchL.esm")]
    [InlineData("Base.esm")]
    public void ACopiedParentBringsNoRecordThatIsntListed(string donor)
    {
        var there = RawPlugin.Read(Path.Combine(f.Dir, donor)).Records().Select(r => r.Type).ToHashSet();
        Assert.Superset(new HashSet<string> { "QUST", "SCEN", "DLBR", "DIAL", "INFO", "CELL", "REFR", "ACHR", "NAVM", "WRLD" }, there);
        var quest = Entry("BaseQuest");
        var topic = Entry("BaseTopic", quest.FormKey);
        void Same(bool asNew, params CopyRecord[] list) => Assert.Equal(list.Select(e => e.Type).Order(), Copied(donor, asNew, list).Select(r => r.Type).Order());
        Same(false, quest);
        Same(false, quest, topic);
        Same(false, Entry("BaseRoom"));
        if (donor == "PatchL.esm") return;   // AsNew refuses a localized donor
        Same(true, quest);
        Same(true, quest, topic);
        Assert.Contains("can't be copied as new records", Assert.Throws<InvalidOperationException>(() => Copied(donor, true, Entry("BaseRoom"))).Message);
    }

    // The tests above copy every kind of record that can hold others. This one fails when a Mutagen update adds a kind, or a
    // new place for records in one of these.
    [Fact]
    public void TheseAreAllTheRecordsThatCanHoldOthers()
    {
        var asm = typeof(StarfieldMod).Assembly;
        var classes = asm.GetTypes().Where(t => t is { IsClass: true, IsPublic: true, IsAbstract: false, IsGenericTypeDefinition: false } && typeof(Loqui.ILoquiObject).IsAssignableFrom(t)).ToList();
        static bool Major(Type t) => typeof(IMajorRecordGetter).IsAssignableFrom(t);
        static IEnumerable<Type> Parts(Type t) => t.Name.Contains("FormLink") ? [] : t.IsArray ? Parts(t.GetElementType()!) : t.IsGenericType ? t.GetGenericArguments().SelectMany(Parts) : [t];
        var madeAs = new Dictionary<Type, List<Type>>();
        List<Type> MadeAs(Type p) => madeAs.TryGetValue(p, out var l) ? l : madeAs[p] = classes.Where(p.IsAssignableFrom).ToList();
        var fields = classes.ToDictionary(c => c, c => c.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(p => Parts(p.PropertyType).Where(x => x.Assembly == asm && !x.IsEnum).SelectMany(MadeAs).Distinct().Select(to => (p.Name, To: to))).ToList());
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var record in classes.Where(Major))
        {
            var seen = new HashSet<Type> { record };
            var next = new Queue<(Type Type, string Field)>([(record, "")]);
            while (next.TryDequeue(out var at))
                foreach (var (name, to) in fields[at.Type])
                {
                    var field = at.Field == "" ? name : at.Field;   // the record's own field, whatever lies between
                    if (Major(to)) found.Add($"{record.Name}.{field}");
                    else if (seen.Add(to)) next.Enqueue((to, field));
                }
        }
        Assert.Equal(["Cell.NavigationMeshes", "Cell.Persistent", "Cell.Temporary", "DialogTopic.Responses", "Quest.DialogBranches",
            "Quest.DialogTopics", "Quest.Scenes", "Worldspace.SubCells", "Worldspace.TopCell"], found);
    }
}

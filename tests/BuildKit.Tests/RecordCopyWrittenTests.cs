using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;
using Activator = System.Activator;
using Trial = BuildKit.Tests.RecordCopyFieldTests.Trial;

namespace BuildKit.Tests;

// Records that Mutagen itself writes, with every property set that it can write, of every type it has. RecordCopyFieldTests puts
// its records together from bytes, with little beside the field it is about, and Mutagen can read a field otherwise when
// another one is missing: a book's perk, for example, only when the book has its DATA. A real donor's records are whole, so
// these are too. Each is written twice, under the donor's master order and under the new plugin's, and the copy of the first
// must be the second. The run names what it couldn't set. A property that Mutagen has without a way to set it is left out.
public class RecordCopyWrittenTests(Xunit.Abstractions.ITestOutputHelper output)
{
    static readonly ModKey A = ModKey.FromFileName("A.esm"), B = ModKey.FromFileName("B.esm");

    [Theory]
    [InlineData("override")]
    [InlineData("changed")]
    [InlineData("new")]
    public void ARecordThatMutagenWroteFollowsTheMastersOrder(string mode)
    {
        using var masters = new TempDir();
        var version = RecordCopyFieldTests.Masters(masters.Path);
        var made = Made.Value;
        var trials = made.Trials.Where(t => mode != "new" || !RecordCopyFieldTests.CantBeNew(t.Type)).ToList();
        var outcomes = trials.GroupBy(t => t.Type).AsParallel().SelectMany(g => g.Zip(RecordCopyFieldTests.Copy(masters.Path, version, g.ToList(), mode))).ToList();
        output.WriteLine($"{mode}: {outcomes.Count(o => o.Second == null)} of {trials.Count} records of {trials.Select(t => t.Type).Distinct().Count()} types, {trials.Sum(t => t.Places.Count)} links");
        foreach (var line in made.Left) output.WriteLine("not set: " + line);
        var wrong = outcomes.Where(o => o.Second != null).Select(o => $"{o.First.Name}: {o.Second}").Order().ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join("\n", wrong)}");
    }

    // RecordCopy refuses these (a navmesh, and the map of all navmeshes). A game setting has no links.
    static readonly HashSet<Type> NotCopied = [typeof(NavigationMesh), typeof(NavigationMeshInfoMap)];

    static readonly Lazy<(List<Trial> Trials, List<string> Left)> Made = new(() =>
    {
        var left = new ConcurrentBag<string>();
        var types = typeof(Npc).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsPublic && typeof(StarfieldMajorRecord).IsAssignableFrom(t) && !NotCopied.Contains(t) && !typeof(GameSetting).IsAssignableFrom(t)).OrderBy(t => t.Name).ToList();
        using var masters = new TempDir();
        RecordCopyFieldTests.Masters(masters.Path);
        var trials = types.AsParallel().AsOrdered().SelectMany(t => Records(masters.Path, t, left)).ToList();
        return (trials, left.Distinct().Order().ToList());
    });

    // The records of one type: as many as the most kinds that one of its properties can hold.
    static List<Trial> Records(string masters, Type type, ConcurrentBag<string> left)
    {
        var trials = new List<Trial>();
        for (var (kind, kinds) = (0, 1); kind < kinds; kind++)
        {
            var filler = new Filler(kind);
            var set = new List<PropertyInfo>();
            var why = new Dictionary<PropertyInfo, string>();
            StarfieldMajorRecord Record(IEnumerable<PropertyInfo> properties)
            {
                filler.Restart();
                var r = (StarfieldMajorRecord)Activator.CreateInstance(type, new FormKey(A, 0x900), StarfieldRelease.Starfield)!;
                r.EditorID = "Record";
                foreach (var p in properties) filler.Fill(r, p);
                return r;
            }
            string? problem = null;
            List<(string Sig, byte[] Data)>? Written(StarfieldMajorRecord r, bool donor)
            {
                try { return Write(masters, r, donor ? [A, B] : [B, A]); }
                catch (Exception e) { problem = (e.InnerException ?? e).Message.Split('\n')[0].Trim(); return null; }
            }
            // A property that Mutagen can't write, or can't read back, is left out. One can need another that comes later.
            var all = type.GetProperties().Where(Filler.CanSet).OrderBy(p => p.MetadataToken).ToList();
            if (Written(Record(all), true) != null) set = all;
            else
                for (var found = true; found;)
                {
                    found = false;
                    foreach (var p in all.Except(set).ToList())
                        if (Written(Record([.. set, p]), true) != null) { set.Add(p); found = true; }
                        else if (kind == 0) why[p] = problem!;
                }
            if (kind == 0) foreach (var p in all.Except(set)) left.Add($"{type.Name}.{p.Name}, {why[p]}");
            var (first, second) = (Written(Record(set), true), Written(Record(set), false));
            if (first == null || second == null) { left.Add($"{type.Name}: {problem}"); return trials; }
            kinds = filler.Kinds;
            foreach (var t in filler.Unset) left.Add(t);
            Assert.Equal(first.Select(s => (s.Sig, s.Data.Length)), second.Select(s => (s.Sig, s.Data.Length)));
            var places = first.Zip(second).SelectMany(s => Enumerable.Range(0, s.First.Data.Length).Where(i => s.First.Data[i] != s.Second.Data[i])).ToList();
            trials.Add(new Trial(TypeOf(type), $"{type.Name} {kind}", first.Skip(1).ToList(), 0, places, second.Skip(1).ToList()));
        }
        return trials;
    }

    static string TypeOf(Type type)
    {
        var r = ((Loqui.ILoquiObject)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type)).Registration;
        return ((RecordType)(r.GetType().GetProperty("TriggeringRecordType")?.GetValue(r) ?? r.GetType().GetField("TriggeringRecordType")!.GetValue(r))!).Type;
    }

    // Mutagen's write of a plugin with the record, read back whole.
    static List<(string Sig, byte[] Data)> Write(string masters, StarfieldMajorRecord record, List<ModKey> order)
    {
        using var temp = new TempDir();
        using var game = new GameData(masters);
        game.Open("A.esm");
        game.Open("B.esm");
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "written");
        var topic = record as DialogTopic ?? new DialogTopic(mod) { EditorID = "Topic" };
        if (record is DialogResponses line) topic.Responses.Add(line);
        if (record is IPlaced or NavigationMesh)
        {
            var cell = new Cell(mod) { EditorID = "Parent" };
            if (record is IPlaced placed) cell.Temporary.Add(placed); else cell.NavigationMeshes.Add((NavigationMesh)(object)record);
            Fixtures.AddInteriorCell(mod, cell);
        }
        else if (record is Cell c) { c.Flags |= Cell.Flag.IsInteriorCell; Fixtures.AddInteriorCell(mod, c); }
        else if (record is Scene or DialogTopic or DialogBranch or DialogResponses)
        {
            var quest = mod.Quests.AddNew("Parent");
            if (record is Scene s) quest.Scenes.Add(s); else if (record is DialogBranch b) quest.DialogBranches.Add(b); else quest.DialogTopics.Add(topic);
        }
        else (mod.TryGetTopLevelGroup(record.GetType()) ?? mod.TryGetTopLevelGroup(record.GetType().BaseType!) ?? throw new InvalidOperationException("no group")).AddUntyped(record);
        var path = PluginWriter.Write(mod, temp.Path, game, new WriteOptions { GapCheck = false, Masters = order });
        using (var back = game.OpenPlugin(path))
            foreach (var r in back.EnumerateMajorRecords()) { r.DeepCopy(); _ = r.EnumerateFormLinks().Count(); }
        return RawPlugin.Read(path).Records().Single(r => (r.FormId & 0xFFFFFF) == 0x900 && r.FormId >> 24 != 2).Subrecords();
    }

    // Sets properties: every link to a record of its own in B.esm, two entries in each list (one of each kind when the kinds differ),
    // text, and the usual value elsewhere.
    sealed class Filler(int kind)
    {
        uint links;
        public int Kinds { get; private set; } = 1;
        public HashSet<string> Unset { get; } = [];
        public void Restart() => links = 0;

        // The header, what sits in groups of its own, and what Mutagen counts or keeps for itself.
        // Mutagen writes the count of snap links as a link (IsSnapLink), and that of water rows (XWCN), and a cell's navmesh with a number where its worldspace
        // stands as a worldspace's. A topic's lines are records that would have to be copied too.
        static readonly HashSet<string> Not = ["PlacedObject.SnapLinks", "PlacedObject.XWCN", "CellNavmeshParent.UnusedWorldspaceParent", "DialogTopic.TopicInfoList"];
        static readonly HashSet<string> Header = ["EditorID", "FormKey", "FormVersion", "Version2", "VersionControl", "MajorRecordFlagsRaw", "StarfieldMajorRecordFlags", "MajorFlags", "IsCompressed", "IsDeleted"];

        public static bool CanSet(PropertyInfo p) => p.GetIndexParameters().Length == 0 && !Not.Contains($"{p.DeclaringType!.Name}.{p.Name}") && !Header.Contains(p.Name) && p.GetMethod?.IsStatic == false && !p.Name.Contains("Timestamp") && !p.Name.Contains("GroupData")
            && !(p.PropertyType.IsGenericType && p.PropertyType.GetGenericArguments().Any(a => !typeof(IFormLinkGetter).IsAssignableFrom(p.PropertyType) && typeof(IMajorRecordGetter).IsAssignableFrom(a)))
            && !typeof(IMajorRecordGetter).IsAssignableFrom(p.PropertyType)
            && (p.CanWrite && p.SetMethod!.IsPublic || typeof(IFormLinkGetter).IsAssignableFrom(p.PropertyType) || typeof(IEnumerable).IsAssignableFrom(p.PropertyType));

        public void Fill(object o, PropertyInfo p, Type[]? inside = null)
        {
            var now = p.GetValue(o);
            if (now is IList list && p.PropertyType is { IsArray: false })
            {
                foreach (var e in Elements(p.PropertyType, inside ?? [])) list.Add(e);
                return;
            }
            if (now is IDictionary table)
            {
                var (key, of) = (table.GetType().GetGenericArguments()[0], table.GetType().GetGenericArguments()[1]);
                var values = typeof(Loqui.ILoquiObject).IsAssignableFrom(of) ? Classes(of).Select(c => Object(c, inside ?? [])) : [Make(of, inside ?? [])];
                foreach (var (value, i) in values.Select((v, i) => (v, i)).ToList())
                    if (value != null) table[key.IsEnum ? Enum.ToObject(key, i) : Convert.ChangeType(i, key)] = value;
                return;
            }
            if (Make(p.PropertyType, inside ?? []) is not { } made) return;
            if (p.CanWrite && p.SetMethod!.IsPublic) p.SetValue(o, made);
            else if (made is IFormLinkGetter link) now!.GetType().GetMethod("SetTo", [typeof(FormKey?)])!.Invoke(now, [link.FormKeyNullable]);
        }

        IEnumerable<object> Elements(Type list, Type[] inside)
        {
            var e = list.GetInterfaces().Append(list).First(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IList<>)).GetGenericArguments()[0];
            if (e.IsAbstract && e.IsClass && e != typeof(Condition) && Classes(e) is { Count: > 0 } all)
            {
                // Components: one kind a record would be 60 records of a type, so all in one.
                foreach (var c in e == typeof(AComponent) ? all : [all[kind % all.Count]])
                    if (Object(c, inside) is { } made) yield return made;
                Kinds = Math.Max(Kinds, e == typeof(AComponent) ? 1 : all.Count);
                yield break;
            }
            for (var i = 0; i < 2; i++)
                if (Make(e, inside) is { } made) yield return made;
        }

        static readonly ConcurrentDictionary<Type, List<Type>> Known = new();
        static List<Type> Classes(Type t) => Known.GetOrAdd(t, t => t.Assembly.GetTypes().Where(c => !c.IsAbstract && c.IsPublic && !c.IsGenericTypeDefinition && t.IsAssignableFrom(c)).OrderBy(c => c.Name).ToList());

        object? Make(Type t, Type[] inside)
        {
            if (Nullable.GetUnderlyingType(t) is { } v) return Activator.CreateInstance(v);
            if (typeof(IFormLinkGetter).IsAssignableFrom(t) && t.IsGenericType)
            {
                var link = t.Name.Contains("Nullable") ? typeof(FormLinkNullable<>) : typeof(FormLink<>);
                return Activator.CreateInstance(link.MakeGenericType(t.GetGenericArguments()[0]), new FormKey(B, 0x2000 + ++links));
            }
            if (t == typeof(string)) return "x";
            if (t == typeof(Mutagen.Bethesda.Strings.TranslatedString)) return new Mutagen.Bethesda.Strings.TranslatedString(Mutagen.Bethesda.Strings.Language.English, "x");
            if (typeof(Mutagen.Bethesda.Plugins.Assets.IAssetLinkGetter).IsAssignableFrom(t)) return Activator.CreateInstance(t.IsInterface ? typeof(Mutagen.Bethesda.Plugins.Assets.AssetLink<>).MakeGenericType(t.GetGenericArguments()) : t, "x");
            if (t.IsValueType || t.IsArray) return null;   // the value it has; raw bytes have no known length
            if (t.IsGenericType && t.GetGenericTypeDefinition() is var g && (g == typeof(IGenderedItem<>) || g == typeof(GenderedItem<>)))
            {
                var of = t.GetGenericArguments()[0];
                return Activator.CreateInstance(typeof(GenderedItem<>).MakeGenericType(of), Make(of, inside), Make(of, inside));
            }
            if (typeof(IList).IsAssignableFrom(t) && !t.IsAbstract)
            {
                var list = (IList)Activator.CreateInstance(t)!;
                foreach (var e in Elements(t, inside)) list.Add(e);
                return list;
            }
            if (t == typeof(Condition))
                // One with all four links that Mutagen lists: a global, a reference to run on, and a function with two records.
                return new ConditionGlobal
                {
                    ComparisonValue = new FormLink<IGlobalGetter>(new FormKey(B, 0x2000 + ++links)),
                    Data = new GetFactionRankDifferenceConditionData
                    {
                        RunOnType = Condition.RunOnType.Reference, Reference = new FormLink<IStarfieldMajorRecordGetter>(new FormKey(B, 0x2000 + ++links)),
                        FirstParameter = new FormLinkOrIndex<IFactionGetter>(new GetFactionRankDifferenceConditionData(), new FormKey(B, 0x2000 + ++links)),
                        SecondParameter = new FormLinkOrIndex<IPlacedNpcGetter>(new GetFactionRankDifferenceConditionData(), new FormKey(B, 0x2000 + ++links)),
                    },
                };
            if (t == typeof(OwnerTarget) || t == typeof(ExtraData) || !typeof(Loqui.ILoquiObject).IsAssignableFrom(t)) { Unset.Add(t.ToString()); return null; }   // an owner can't be read without a link cache
            if (t is { IsAbstract: true } or { IsInterface: true })
            {
                var all = Classes(t);
                if (all.Count == 0) return null;
                Kinds = Math.Max(Kinds, all.Count);
                t = all[kind % all.Count];
            }
            return Object(t, inside);
        }

        object? Object(Type t, Type[] inside)
        {
            if (t.GetConstructor([]) == null) Unset.Add(t.ToString());
            if (inside.Contains(t) || t.GetConstructor([]) == null) return null;
            var o = Activator.CreateInstance(t)!;
            foreach (var p in t.GetProperties().Where(CanSet).OrderBy(p => p.MetadataToken)) Fill(o, p, [.. inside, t]);
            return o;
        }
    }
}

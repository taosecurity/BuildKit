// Copies records from another plugin (the donor) into a new plugin as overrides, in their groups. A quest brings only
// the scenes, topics and dialogue branches listed with it, a topic only its listed lines, and an interior cell only
// its listed placed objects, so a parent copied to hold a fix brings nothing the list didn't pick; a worldspace that holds
// records can't be copied. The copy is refused, naming the record and the fix, when a listed record isn't in the donor, is one of the donor's own new records (unless the donor is
// named in masters), has another type, EditorID or parent than listed, sits in a worldspace, or points at a plugin outside the allowed masters; and
// when a record listed as a parent holds no listed child. Each call registers a copy plan on the mod (CopyPlan), where
// the builder declares the fields it changes on purpose.
// RecordCopy.AsNew copies them as new records of the plugin instead: each under its own new EditorID and FormID, with
// the links between the copies pointing at the copies. IdLock's lock file keeps their FormIDs from build to build.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace BuildKit;

/// <summary>One record to copy, with what the builder expects it to be: its four-letter type, its EditorID (null when
/// it has none) and, for a scene, topic, dialogue branch, line or placed object, the quest, topic or cell it sits
/// under (null for a top-level record). <paramref name="IsParent"/> marks a quest, topic or cell copied to hold listed children: the copy
/// is refused if none of its children is listed.</summary>
public sealed record CopyRecord(FormKey FormKey, string Type, string? EditorId, FormKey? Parent = null, bool IsParent = false);

/// <summary>A copied record as the plan knows it: its type and EditorID, the donor file it came from, the donor's
/// masters in header order (what its stored FormIDs' master indexes refer to) and the records the donor's copy links
/// to (so the byte proof can tell a FormID renumbered for another master order from a change).</summary>
public sealed record CopiedRecord(FormKey FormKey, string Type, string? EditorId, string DonorPath, IReadOnlyList<ModKey> DonorMasters,
    IReadOnlySet<FormKey> Links)
{
    /// <summary>The record's FormKey in the donor: the same as <see cref="CopiedRecord.FormKey"/> for an override, the
    /// record it was copied from for a new record.</summary>
    public FormKey DonorFormKey { get; init; } = FormKey;

    /// <summary>True when the copy is a new record of the plugin (RecordCopy.AsNew), under the EditorID given there.</summary>
    public bool IsNew => Set != null;

    internal CopySet? Set { get; init; }

    /// <summary>A new record of the donor's own, which shows how the donor stores its FormIDs; a null key when it has none.</summary>
    internal FormKey DonorOwn { get; init; }

    /// <summary>True when the donor stores its text as string IDs (LocalizedDonor.cs).</summary>
    internal bool Localized { get; init; }
}

/// <summary>The records one RecordCopy.AsNew call copied together: links between them follow the copies.</summary>
internal sealed class CopySet
{
    /// <summary>The donor's FormKey of each record to its copy's (IdLock may move the copies).</summary>
    public readonly Dictionary<FormKey, FormKey> Keys = new();
    /// <summary>The records whose FormID in a copy's bytes must be a link Mutagen knows: every new record of the donor,
    /// and every record of the set.</summary>
    public readonly HashSet<FormKey> Watched = new();
}

/// <summary>The records copied into one mod, and the fields the builder declared it changes in them.</summary>
public sealed class CopyPlan
{
    readonly Dictionary<FormKey, CopiedRecord> copies = new();
    readonly Dictionary<FormKey, HashSet<string>> declared = new();
    // Each copy as Override left it, so the write can tell a copy the builder changed from one Mutagen only writes
    // differently (subrecord order, -0.0, a recomputed count: 13 of 188 real copies).
    internal readonly Dictionary<FormKey, IMajorRecordGetter> Snapshots = new();

    /// <summary>Every copied record, by FormKey.</summary>
    public IReadOnlyDictionary<FormKey, CopiedRecord> Copies => copies;

    /// <summary>The subrecord types declared as changed on purpose in a copied record (empty when none).</summary>
    public IReadOnlySet<string> Declared(FormKey formKey) =>
        declared.TryGetValue(formKey, out var s) ? s : new HashSet<string>();

    /// <summary>Declares that the builder changes the subrecord <paramref name="signature"/> (four characters, for
    /// example "FULL") in the copied record <paramref name="formKey"/>. Every other subrecord must stay the donor's.</summary>
    /// <exception cref="ArgumentException">The record wasn't copied, or the signature isn't four characters.</exception>
    public void Declare(FormKey formKey, string signature)
    {
        if (!copies.ContainsKey(formKey))
            throw new ArgumentException($"{formKey} wasn't copied with RecordCopy, so there is nothing to declare a change in (IdLock.Apply may have moved a new record: take its FormKey from CopyPlan.NewKey)", nameof(formKey));
        if (signature is null || signature.Length != 4 || signature.Any(c => c < 0x20 || c > 0x7E))
            throw new ArgumentException($"\"{GameData.Printable(signature ?? "")}\" isn't a subrecord type: give its four characters, for example FULL", nameof(signature));
        if (!declared.TryGetValue(formKey, out var s)) declared[formKey] = s = new HashSet<string>(StringComparer.Ordinal);
        s.Add(signature);
    }

    internal void Add(CopiedRecord r)
    {
        if (!copies.TryAdd(r.FormKey, r))
            throw new InvalidOperationException($"{r.FormKey} was already copied (from {Path.GetFileName(copies[r.FormKey].DonorPath)}); list it once");
    }

    /// <summary>The FormKey now of the record copied with RecordCopy.AsNew under this EditorID. IdLock.Apply can move a
    /// new record to its locked FormID, so ask again after it.</summary>
    /// <exception cref="ArgumentException">No record was copied as new under that EditorID.</exception>
    public FormKey NewKey(string editorId) =>
        copies.Values.FirstOrDefault(c => c.IsNew && string.Equals(c.EditorId, editorId, StringComparison.OrdinalIgnoreCase))?.FormKey
        ?? throw new ArgumentException($"no record was copied as new under the EditorID \"{GameData.Printable(editorId ?? "")}\"", nameof(editorId));

    /// <summary>IdLock moved the plugin's records to other FormIDs: the plan follows them.</summary>
    internal void Moved(IReadOnlyDictionary<FormKey, FormKey> remap)
    {
        // Every key is taken out before any is put back: two records can swap FormIDs.
        var moved = copies.Values.Where(c => remap.ContainsKey(c.FormKey))
            .Select(c => (Copy: c, Declared: declared.GetValueOrDefault(c.FormKey), Snapshot: Snapshots[c.FormKey])).ToList();
        foreach (var (c, _, _) in moved) { copies.Remove(c.FormKey); declared.Remove(c.FormKey); Snapshots.Remove(c.FormKey); }
        foreach (var (c, d, snapshot) in moved)
        {
            var to = remap[c.FormKey];
            copies[to] = c with { FormKey = to };
            if (d != null) declared[to] = d;
            Snapshots[to] = snapshot.Duplicate(to);
        }
        foreach (var c in copies.Values.Where(c => c.IsNew)) RecordCopy.Remap((IMajorRecord)Snapshots[c.FormKey], remap);
        foreach (var set in copies.Values.Select(c => c.Set).OfType<CopySet>().Distinct())
            foreach (var (from, at) in set.Keys.ToList())
                if (remap.TryGetValue(at, out var to)) set.Keys[from] = to;
    }
}

public static partial class RecordCopy
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StarfieldMod, CopyPlan> plans = new();

    /// <summary>The copy plan registered on a mod, or null when nothing was copied into it.</summary>
    public static CopyPlan? PlanFor(StarfieldMod mod) => plans.TryGetValue(mod, out var p) ? p : null;

    /// <summary>The record's four-letter type, from Mutagen's registration for its class (QUST for a quest).</summary>
    internal static string Sig(IMajorRecordGetter r) => Sig(r.Registration);

    static string Sig(Loqui.ILoquiRegistration reg)
    {
        var t = reg.GetType();
        var v = t.GetProperty("TriggeringRecordType")?.GetValue(reg) ?? t.GetField("TriggeringRecordType")?.GetValue(reg)
            ?? throw new InvalidOperationException($"no record type for {t.Name}");
        return ((RecordType)v).Type;
    }

    // The record types that Mutagen has a class for (not TACT, for one). A donor's records of another type aren't in what it reads.
    internal static readonly Lazy<HashSet<string>> RecordTypes = new(() => typeof(IStarfieldMajorRecord).Assembly.GetTypes()
        .Where(t => t.IsClass && !t.IsAbstract && typeof(IStarfieldMajorRecord).IsAssignableFrom(t))
        .Select(t => t.GetProperty("StaticRegistration")?.GetValue(null)).OfType<Loqui.ILoquiRegistration>().Select(Sig).ToHashSet());

    /// <summary>Copies each listed record of the donor plugin into <paramref name="mod"/> as an override, in its group:
    /// top-level records into their group, an interior cell into its block and sub-block (without its placed objects),
    /// listed placed objects into their copied cell (persistent or temporary as in the donor), scenes, topics and dialogue
    /// branches under their copied quest (which keeps none of its own), lines under their copied topic. A worldspace
    /// that holds records is refused (since 0.10.2, from every donor), and so is a donor that has the mod as a master. The donor's masters are opened
    /// in <paramref name="game"/> first. Links in the copies may point only at <paramref name="masters"/> (default: the
    /// donor's masters) and at the mod itself. Returns the mod's copy plan (one per mod, shared by every call).
    /// <para>To change a record of a master itself, such as Starfield.esm, give the master as the donor and name it in
    /// <paramref name="masters"/> (since 0.10.1). Only the groups of the listed types are read. The donor may be localized
    /// (since 0.10.1): the copies then hold its English text. In both cases a record that another plugin opened in
    /// <paramref name="game"/> after the donor also holds is refused. That check needs the donor open in
    /// <paramref name="game"/>: it is opened for you only when you list records of its own.</para></summary>
    /// <exception cref="InvalidOperationException">A listed record can't be copied; the message names it and why.</exception>
    /// <exception cref="FileNotFoundException">The donor or one of its masters isn't there.</exception>
    public static CopyPlan Override(StarfieldMod mod, GameData game, string donorPath, IEnumerable<CopyRecord> records,
        IEnumerable<ModKey>? masters = null) => CopyOrName(mod, game, donorPath, records.ToList(), null, masters);

    /// <summary>Copies each listed record of the donor plugin into <paramref name="mod"/> as a new record of the mod,
    /// under the EditorID given with it and the mod's next free FormID: top-level records into their group, scenes,
    /// topics and dialogue branches under their copied quest (which keeps none of its own), lines under their
    /// copied topic. The records can be
    /// the donor's own new ones or its overrides. A link from one copy to another record of the same call points at that
    /// record's copy; every other link stays, and may point only at <paramref name="masters"/> (default: the donor's
    /// masters). Call <see cref="IdLock.Apply"/> before writing, as for every new record: its lock file keeps the copies'
    /// FormIDs the same from build to build. Files aren't copied: scripts, models and sounds keep the donor's names, and
    /// a copied line has no voice file under its new FormID. Returns the mod's copy plan (one per mod, shared with
    /// <see cref="Override"/>).</summary>
    /// <exception cref="InvalidOperationException">A listed record can't be copied; the message names it and why.</exception>
    /// <exception cref="FileNotFoundException">The donor or one of its masters isn't there.</exception>
    public static CopyPlan AsNew(StarfieldMod mod, GameData game, string donorPath,
        IEnumerable<(CopyRecord Record, string NewEditorId)> records, IEnumerable<ModKey>? masters = null)
    {
        var list = records.ToList();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (e, name) in list)
        {
            if (string.IsNullOrEmpty(name) || name.Any(c => c <= 0x20 || c > 0x7E))
                throw new InvalidOperationException($"{e.FormKey}: \"{GameData.Printable(name ?? "")}\" can't be the EditorID of its copy; give each copy a name of letters, digits and underscores (IdLock keeps FormIDs by name)");
            if (!names.Add(name)) throw new InvalidOperationException($"the new EditorID {name} is given to two records");
        }
        var used = mod.EnumerateMajorRecords().FirstOrDefault(r => r.EditorID != null && names.Contains(r.EditorID));
        if (used != null) throw new InvalidOperationException($"the new EditorID {used.EditorID} is already in {mod.ModKey.FileName} ({used.FormKey})");
        var twice = list.GroupBy(e => e.Record.FormKey).FirstOrDefault(g => g.Count() > 1);
        if (twice != null) throw new InvalidOperationException($"{twice.Key} is listed twice (to copy it under two names, call AsNew twice)");
        return CopyOrName(mod, game, donorPath, list.Select(e => e.Record).ToList(), list.ToDictionary(e => e.Record.FormKey, e => e.NewEditorId), masters);
    }

    // Mutagen's message about a record that it can't read doesn't name the record, so this one does.
    static CopyPlan CopyOrName(StarfieldMod mod, GameData game, string donorPath, List<CopyRecord> list,
        Dictionary<FormKey, string>? newNames, IEnumerable<ModKey>? masters)
    {
        try { return Copy(mod, game, donorPath, list, newNames, masters); }
        catch (RecordException e) when (e.FormKey is { } key)
        {
            var listed = list.Any(r => r.FormKey == key);
            throw new InvalidOperationException($"{key}{(e.EditorID == null ? "" : $" ({GameData.Printable(e.EditorID)})")} can't be read from {Path.GetFileName(donorPath)}: {Reason(e)}. " +
                $"The record is damaged, or Mutagen can't read one of its fields, as in a ship that BuildKit marked (README.md, \"Ship files\"); {(listed ? "leave it out of the list, or " : "")}look at it in a plugin editor such as the Creation Kit and correct it there", e);
        }
    }

    static string Reason(RecordException e) => GameData.Printable(e.Message.TrimEnd('.', ' '));

    /// <summary>The error for a copy that Mutagen can't read back from the finished plugin: its own message names no record.</summary>
    internal static InvalidOperationException NotReadBack(RecordException e, CopiedRecord copy) =>
        new($"{copy.Type} {copy.FormKey}{(copy.EditorId == null ? "" : $" ({GameData.Printable(copy.EditorId)})")}: Mutagen can't read this copy back, so BuildKit can't check it: {Reason(e)}. " +
            "An item with an owner (COED) in a container, person or leveled list is a known case; " +
            (copy.IsNew ? $"leave {copy.DonorFormKey} out of the list, or make the new record in a plugin editor such as the Creation Kit" : "copy the record without changing it, or change it in a plugin editor such as the Creation Kit"), e);

    // newNames: null copies overrides; else the new EditorID of each record's copy.
    static CopyPlan Copy(StarfieldMod mod, GameData game, string donorPath, List<CopyRecord> list,
        Dictionary<FormKey, string>? newNames, IEnumerable<ModKey>? masters)
    {
        if (!File.Exists(donorPath)) throw new FileNotFoundException($"no donor plugin {donorPath}", donorPath);
        var donorName = Path.GetFileName(donorPath);
        // Such a donor holds this plugin's released FormIDs, and IdLock gives this build's records theirs only later, so a
        // copied link could end up at another record.
        if (GameData.HeaderMasters(donorPath).Any(m => ModKey.FromFileName(m) == mod.ModKey))
            throw new InvalidOperationException($"{donorName} has {mod.ModKey.FileName}, the plugin being built, as a master; it links to your records by their released FormIDs, which this build's records may not have yet, so records of a patch or add-on for your own plugin can't be copied: make them in your builder instead");
        var donorMasters = GameData.HeaderMasters(donorPath).Select(m => game.Open(m).ModKey).ToList();
        using var donor = game.OpenPlugin(donorPath);
        if (donor.ModKey == mod.ModKey) throw new InvalidOperationException($"{donorName} is the plugin being built; copy from another plugin");
        // A localized plugin stores its text as string IDs into its own .strings files, an unlocalized one inline, so a
        // copy kept as the donor's bytes would show garbled or wrong text in either other plugin. Override puts the text
        // in (LocalizedDonor.cs).
        if (donor.UsingLocalization && newNames != null)
            throw new InvalidOperationException($"{donorName} is localized (its text is string IDs into its own .strings files); records can be copied as new only from an unlocalized plugin");
        if (mod.UsingLocalization)
            throw new InvalidOperationException($"{mod.ModKey.FileName} is localized; records can be copied only into an unlocalized plugin (Plugin.New with localized: false)");
        if (donor.UsingLocalization && !HasEnglish(StringTables(donorPath)))
            throw new InvalidOperationException($"{donorName} is localized, and its English string tables aren't beside it (a Strings folder, or its Localization .ba2); copy from the {donorName} in the game's Data folder");
        var allowed = (masters ?? donorMasters).ToHashSet();
        var dup = list.GroupBy(e => e.FormKey).FirstOrDefault(g => g.Count() > 1);
        if (dup != null) throw new InvalidOperationException($"{dup.Key} is listed twice");

        // Records of a master itself: the donor is then one of the plugin's masters, and only the groups of the listed types
        // are read.
        var types = list.Select(e => e.Type).ToHashSet();
        var ofMaster = newNames == null && allowed.Contains(donor.ModKey) && list.Any(e => e.FormKey.ModKey == donor.ModKey);
        if (ofMaster) game.Open(donorName);
        bool Reads(HashSet<string> group) => !ofMaster || types.Overlaps(group);

        var all = new Dictionary<FormKey, IStarfieldMajorRecordGetter>();
        var donorOrder = new Dictionary<FormKey, int>();
        foreach (var r in ofMaster ? OfTypes(donor, types) : donor.EnumerateMajorRecords<IStarfieldMajorRecordGetter>()) { all[r.FormKey] = r; donorOrder.TryAdd(r.FormKey, donorOrder.Count); }
        // Where each scene, topic, line and interior placed object sits in the donor, and which records sit in a worldspace.
        var parentOf = new Dictionary<FormKey, FormKey>();
        if (Reads(QuestTypes)) foreach (var q in donor.Quests)
        {
            foreach (var s in q.Scenes) parentOf[s.FormKey] = q.FormKey;
            foreach (var b in q.DialogBranches) parentOf[b.FormKey] = q.FormKey;
            foreach (var d in q.DialogTopics)
            {
                parentOf[d.FormKey] = q.FormKey;
                foreach (var i in d.Responses) parentOf[i.FormKey] = d.FormKey;
            }
        }
        var cellAt = new Dictionary<FormKey, (ICellBlockGetter Block, ICellSubBlockGetter Sub)>();
        var persistent = new HashSet<FormKey>();
        if (Reads(CellTypes)) foreach (var b in donor.Cells)
            foreach (var sb in b.SubBlocks)
                foreach (var c in sb.Cells)
                {
                    cellAt[c.FormKey] = (b, sb);
                    foreach (var p in c.Persistent) { parentOf[p.FormKey] = c.FormKey; persistent.Add(p.FormKey); }
                    foreach (var p in c.Temporary) parentOf[p.FormKey] = c.FormKey;
                }
        var worldOf = new Dictionary<FormKey, string>();
        if (!ofMaster) foreach (var w in donor.Worldspaces)
            foreach (var r in w.EnumerateMajorRecords()) worldOf[r.FormKey] = w.EditorID ?? w.FormKey.ToString();

        string Name(CopyRecord e) => e.EditorId == null ? e.FormKey.ToString() : $"{e.FormKey} ({GameData.Printable(e.EditorId)})";
        IStarfieldMajorRecordGetter Source(CopyRecord e)
        {
            var fk = e.FormKey;
            if (newNames == null && e.Type == "NAVM")
                throw new InvalidOperationException($"{Name(e)} is a navmesh; BuildKit can't copy navmeshes, so leave it out of the list and change it in the Creation Kit");
            if (newNames == null && fk.ModKey == donor.ModKey && !ofMaster)
                throw new InvalidOperationException($"{Name(e)} is one of {donorName}'s own new records; an override copy needs it to come from one of its masters, or {donorName} named in masters (your plugin then needs it as a master)");
            if (worldOf.TryGetValue(fk, out var world))
                throw new InvalidOperationException($"{Name(e)} sits in the worldspace {GameData.Printable(world)} in {donorName}; only interior cells and their placed objects can be copied");
            if (!all.TryGetValue(fk, out var r) && !RecordTypes.Value.Contains(e.Type))
                throw new InvalidOperationException($"{Name(e)} is listed as {GameData.Printable(e.Type)}, a record type that Mutagen has no class for, so BuildKit can't find or copy it; check the type, or change the record in a plugin editor such as the Creation Kit");
            if (r == null)
                throw new InvalidOperationException(!ofMaster ? $"{Name(e)} isn't in {donorName}"
                    : $"{Name(e)} isn't one of {donorName}'s {GameData.Printable(e.Type)} records; check its FormKey and type{(CellTypes.Contains(e.Type) ? " (only interior cells and their placed objects can be copied, none in a worldspace)" : "")}");
            // A partial form holds only some fields, and the game takes the rest from the master's record of the same FormID.
            if (newNames != null && fk.ModKey != donor.ModKey && (r.MajorRecordFlagsRaw & PartialForm) != 0)
                throw new InvalidOperationException($"{Name(e)} is a partial form in {donorName}: it holds only some of the record's fields, so it can't become a record of its own; copy the record from {fk.ModKey.FileName}, or from a plugin that has all of it");
            // Before the EditorID check: Mutagen reads a deleted record without its fields.
            if (newNames != null && (r.MajorRecordFlagsRaw & Deleted) != 0)
                throw new InvalidOperationException($"{Name(e)} is deleted in {donorName}, so a copy of it would be a deleted record; leave it out of the list");
            if (Sig(r) != e.Type) throw new InvalidOperationException($"{fk} is a {Sig(r)} in {donorName}, listed as {GameData.Printable(e.Type)}");
            if ((e.EditorId ?? "") != (r.EditorID ?? ""))
                throw new InvalidOperationException($"{fk} is {GameData.Printable(r.EditorID ?? "(no EditorID)")} in {donorName}, listed as {GameData.Printable(e.EditorId ?? "(no EditorID)")}");
            // The game and Mutagen take a setting's type from the first letter of its EditorID (f, i, s, u or b).
            if (newNames != null && r is IGameSettingGetter && r.EditorID is { Length: > 0 } setting && newNames[fk][0] != setting[0])
                throw new InvalidOperationException($"{Name(e)} is a game setting, and the first letter of its EditorID is its type; give its copy a name that starts with \"{setting[0]}\", not \"{newNames[fk]}\"");
            FormKey? actual = parentOf.TryGetValue(fk, out var p) ? p : null;
            if (e.Parent != actual)
                throw new InvalidOperationException($"{Name(e)} sits under {actual?.ToString() ?? "no parent"} in {donorName}, listed under {e.Parent?.ToString() ?? "none"}");
            if (newNames != null && r is ICellGetter or IPlacedGetter or IWorldspaceGetter or INavigationMeshGetter)
                throw new InvalidOperationException($"{Name(e)} is a {Sig(r)}; cells, worldspaces and the records in them can't be copied as new records");
            // Its copy would bring those records along, none of them listed: their bytes wouldn't be proved, and links in them
            // that Mutagen doesn't list would keep the donor's numbers. The three types here are copied without theirs, below.
            if (r is not (IQuestGetter or IDialogTopicGetter or ICellGetter) && r.EnumerateMajorRecords().Any())
                throw new InvalidOperationException($"{Name(e)} holds other records in {donorName}, as a worldspace holds its cells; BuildKit can't copy it without them, so change it in a plugin editor such as the Creation Kit");
            return r;
        }

        var sources = list.Select(e => (Entry: e, Record: Source(e))).ToList();
        if (ofMaster || donor.UsingLocalization) RefuseChangedLater(game, donor, mod.ModKey, list, types, Name);
        // Child records go under their parent in the donor's order whatever the list's order (the game checks a topic's
        // lines in their order); top-level records keep the list's order.
        var children = sources.OrderBy(s => donorOrder[s.Entry.FormKey]).ToList();
        CopySet? set = null;
        var already = mod.EnumerateMajorRecords().Select(r => r.FormKey).ToHashSet();
        if (newNames != null)
        {
            set = new CopySet();
            // Mutagen's counter doesn't know the FormIDs a builder gave its records itself (the key: argument).
            FormKey Free() { FormKey k; do k = mod.GetNextFormKey(); while (already.Contains(k)); return k; }
            foreach (var e in list) set.Keys[e.FormKey] = Free();
            set.Watched.UnionWith(all.Keys.Where(k => k.ModKey == donor.ModKey));
            set.Watched.UnionWith(set.Keys.Keys);
        }
        // The copy to put into the mod: the record as it is, or under its new FormKey and EditorID.
        T Made<T>(IMajorRecordGetter r) where T : class, IMajorRecord
        {
            if (set == null) return (T)(IMajorRecord)r.DeepCopy();
            var copy = (T)(IMajorRecord)r.Duplicate(set.Keys[r.FormKey]);
            copy.EditorID = newNames![r.FormKey];
            return copy;
        }
        // Only an override takes the donor record's own FormKey; a new copy has one of its own.
        var taken = sources.FirstOrDefault(s => set == null && already.Contains(s.Entry.FormKey));
        if (taken.Entry != null) throw new InvalidOperationException($"{Name(taken.Entry)} is already in {mod.ModKey.FileName}; copy it before changing it, and only once");

        var quests = new Dictionary<FormKey, Quest>();
        var topics = new Dictionary<FormKey, DialogTopic>();
        var cells = new Dictionary<FormKey, Cell>();
        var copies = new List<IMajorRecordGetter>();
        // The copies go into the mod only after every check below, so a refused call adds nothing to it.
        var add = new List<Action>();
        // Interior cells first: a copy without its placed objects, in the same block and sub-block as in the donor.
        foreach (var (e, r) in sources.Where(s => s.Record is ICellGetter))
        {
            var at = cellAt[e.FormKey];
            var copy = ((ICellGetter)r).DeepCopy();
            copy.Persistent.Clear();
            copy.Temporary.Clear();
            copy.NavigationMeshes.Clear();
            add.Add(() =>
            {
                var block = mod.Cells.Records.FirstOrDefault(b => b.BlockNumber == at.Block.BlockNumber);
                if (block == null)
                {
                    block = new CellBlock { BlockNumber = at.Block.BlockNumber, GroupType = at.Block.GroupType, LastModified = at.Block.LastModified, Unknown = at.Block.Unknown };
                    mod.Cells.Records.Add(block);
                }
                var sub = block.SubBlocks.FirstOrDefault(s => s.BlockNumber == at.Sub.BlockNumber);
                if (sub == null)
                {
                    sub = new CellSubBlock { BlockNumber = at.Sub.BlockNumber, GroupType = at.Sub.GroupType, LastModified = at.Sub.LastModified, Unknown = at.Sub.Unknown };
                    block.SubBlocks.Add(sub);
                }
                sub.Cells.Add(copy);
            });
            cells[e.FormKey] = copy;
            copies.Add(copy);
        }
        foreach (var (e, r) in children.Where(s => s.Record is IPlacedGetter))
        {
            if (!cells.TryGetValue(e.Parent!.Value, out var cell)) throw new InvalidOperationException($"{Name(e)}: its cell {e.Parent} isn't in the list");
            var placed = (IPlaced)((IMajorRecordGetter)r).DeepCopy();
            (persistent.Contains(e.FormKey) ? cell.Persistent : cell.Temporary).Add(placed);
            copies.Add(placed);
        }
        foreach (var (e, r) in sources.Where(s => s.Record is not (ICellGetter or IPlacedGetter or IDialogTopicGetter or ISceneGetter or IDialogBranchGetter or IDialogResponsesGetter)))
        {
            if (r is IQuestGetter q)
            {
                var copy = Made<Quest>(q);
                copy.Scenes.Clear();
                copy.DialogTopics.Clear();
                copy.DialogBranches.Clear();
                add.Add(() => mod.Quests.Add(copy));
                quests[e.FormKey] = copy;
                copies.Add(copy);
            }
            else
            {
                var copy = Made<IMajorRecord>(r);
                var group = mod.GetTopLevelGroup(r.Registration.GetterType);
                add.Add(() => group.AddUntyped(copy));
                copies.Add(copy);
            }
        }
        Quest QuestFor(CopyRecord e) => quests.TryGetValue(e.Parent!.Value, out var q) ? q
            : throw new InvalidOperationException($"{Name(e)}: its quest {e.Parent} isn't in the list");
        foreach (var (e, r) in children.Where(s => s.Record is IDialogTopicGetter))
        {
            var d = Made<DialogTopic>(r);
            d.Responses.Clear();
            QuestFor(e).DialogTopics.Add(d);
            topics[e.FormKey] = d;
            copies.Add(d);
        }
        foreach (var (e, r) in children.Where(s => s.Record is ISceneGetter))
        {
            var s = Made<Scene>(r);
            QuestFor(e).Scenes.Add(s);
            copies.Add(s);
        }
        foreach (var (e, r) in children.Where(s => s.Record is IDialogBranchGetter))
        {
            var b = Made<DialogBranch>(r);
            QuestFor(e).DialogBranches.Add(b);
            copies.Add(b);
        }
        foreach (var (e, r) in children.Where(s => s.Record is IDialogResponsesGetter))
        {
            var i = Made<DialogResponses>(r);
            if (!topics.TryGetValue(e.Parent!.Value, out var d)) throw new InvalidOperationException($"{Name(e)}: its topic {e.Parent} isn't in the list");
            d.Responses.Add(i);
            copies.Add(i);
        }
        // A listed parent must hold at least one listed child.
        foreach (var e in list.Where(e => e.IsParent))
        {
            var empty = quests.TryGetValue(e.FormKey, out var q) ? q.Scenes.Count + q.DialogTopics.Count + q.DialogBranches.Count == 0
                      : topics.TryGetValue(e.FormKey, out var d) ? d.Responses.Count == 0
                      : cells.TryGetValue(e.FormKey, out var c) ? c.Persistent.Count + c.Temporary.Count == 0
                      : throw new InvalidOperationException($"{Name(e)} is listed as a parent, but only a quest, topic or interior cell can hold copied records");
            if (empty) throw new InvalidOperationException($"{Name(e)} is listed as a parent but holds no listed record");
        }
        if (set != null)
        {
            // A topic lists its lines (TIFL): a new topic that listed another topic's lines would be wrong in game.
            foreach (var (donorKey, d) in topics)
                if (d.TopicInfoList?.FirstOrDefault(l => !l.IsNull && !set.Keys.ContainsKey(l.FormKey)) is { } left)
                    throw new InvalidOperationException($"{donorKey} ({GameData.Printable(all[donorKey].EditorID ?? "no EditorID")}) has the line {left.FormKey} in its line list, and that line isn't in the list to copy; a topic is copied as new only with every line it lists");
            foreach (var c in copies) Remap((IMajorRecord)c, set.Keys);
        }
        // Every link in a copy points at an allowed master or at the mod itself (a quest's links include its listed children's).
        var bad = new List<string>();
        foreach (var r in copies)
            foreach (var l in Links(r).Distinct())
                if (l.ModKey != mod.ModKey && !allowed.Contains(l.ModKey))
                    bad.Add($"{GameData.Printable(r.EditorID ?? r.FormKey.ToString())} points at {l} ({(l.ModKey == donor.ModKey ? $"one of {donorName}'s own records{(set == null ? "" : "; list it too")}" : $"{l.ModKey.FileName} isn't an allowed master")})");
        if (bad.Count > 0)
            throw new InvalidOperationException($"{bad.Count} links in the copies point outside {string.Join(", ", allowed.Select(m => m.FileName.String))} and {mod.ModKey.FileName}:\n  " + string.Join("\n  ", bad.Distinct()));

        var plan = plans.GetValue(mod, _ => new CopyPlan());
        var donorOwn = list.Select(e => e.FormKey).Concat(all.Keys).FirstOrDefault(k => k.ModKey == donor.ModKey);
        foreach (var (e, r) in sources)
            plan.Add((set == null
                ? new CopiedRecord(e.FormKey, e.Type, e.EditorId, Path.GetFullPath(donorPath), donorMasters,
                    Links(r, nested: false).ToHashSet())
                : new CopiedRecord(set.Keys[e.FormKey], e.Type, newNames![e.FormKey], Path.GetFullPath(donorPath), donorMasters,
                    Links(r, nested: false).ToHashSet())
                { DonorFormKey = e.FormKey, Set = set }) with { DonorOwn = donorOwn, Localized = donor.UsingLocalization });
        foreach (var a in add) a();
        foreach (var c in copies) plan.Snapshots[c.FormKey] = WithoutChildren(c);
        return plan;
    }

    // A copy of the record without its child records (a quest's scenes, topics and dialogue branches, a topic's
    // lines, a cell's placed objects and navmeshes): they are records of their own, checked on their own, and
    // the builder may add more. The
    // header words of the child groups, which Mutagen keeps on the parent (WriteOptions.ZeroGroupStamps zeroes them),
    // aren't in the record's bytes either.
    static IMajorRecordGetter WithoutChildren(IMajorRecordGetter r)
    {
        var c = (IMajorRecord)r.DeepCopy();
        switch (c)
        {
            case Quest q: q.Scenes.Clear(); q.DialogTopics.Clear(); q.DialogBranches.Clear(); q.Timestamp = 0; q.Unknown = 0; break;
            case DialogTopic d: d.Responses.Clear(); d.Timestamp = 0; d.Unknown = 0; break;
            case Cell cell:
                cell.Persistent.Clear(); cell.Temporary.Clear(); cell.NavigationMeshes.Clear();
                cell.Timestamp = 0; cell.UnknownGroupData = 0; cell.PersistentTimestamp = 0; cell.PersistentUnknownGroupData = 0;
                cell.TemporaryTimestamp = 0; cell.TemporaryUnknownGroupData = 0;
                break;
        }
        return c;
    }

    /// <summary>Run by <see cref="PluginWriter.Write"/> after Mutagen has written the plugin at path: puts every copied
    /// record back as the donor's stored bytes and proves that only the declared subrecords changed. A copy the builder
    /// didn't change after Override (Mutagen's deep equality with a snapshot, child records and child-group header
    /// words left out) is taken from the donor alone, since Mutagen may write even an unchanged record differently; a
    /// changed one is compared subrecord by subrecord with Mutagen's write, and when Mutagen writes that record otherwise
    /// than the donor stores it, with Mutagen's write of it from before the change (RecordEdits.cs). A copied record
    /// whose subrecords all match the donor's keeps the donor's stored bytes (its compression included); one with a
    /// declared change, or with FormIDs renumbered because the plugin lists its masters in another order than the
    /// donor, is rebuilt from the donor's subrecords plus only those from Mutagen's write. The record header (flags,
    /// version-control stamp, form version) is always the donor's, with the FormID as this plugin stores it. Records
    /// the copy didn't touch keep Mutagen's bytes. A copy made as a new record (AsNew) is the donor's subrecords with its
    /// new EditorID and the links to its set's records changed to their copies, those Mutagen doesn't list included; elsewhere its bytes may hold no FormID of a watched
    /// record that Mutagen doesn't see as a link, at a place where a link can sit, and an unchanged one, like a changed copy placed with RecordEdits.cs, is read back from the finished plugin (in memory, before the file is written) and must equal
    /// the copy in memory. A copy from a localized donor has the donor's text in place of its string IDs
    /// (LocalizedDonor.cs) and is always read back. Returns the summary, a line per kind of copy.</summary>
    /// <exception cref="InvalidOperationException">A copied record can't be found or mapped, or differs from the
    /// donor's in a way not declared; the message names the record and the subrecord.</exception>
    internal static string Splice(string path, CopyPlan plan, StarfieldMod mod, GameData game, BinaryWriteParameters parameters)
    {
        var outName = Path.GetFileName(path);
        var now = mod.EnumerateMajorRecords().Where(r => plan.Snapshots.ContainsKey(r.FormKey)).ToDictionary(r => r.FormKey);
        RawPlugin? read = null;
        PluginWriter.WhenFree(() => read = RawPlugin.Read(path));
        var written = read!;
        var ours = written.ByFormId();
        var writtenMasters = GameData.HeaderMasters(path);
        var ourForms = Forms(path, game);
        var replace = new Dictionary<uint, RawRecord>();
        int verbatim = 0, declaredChanges = 0, renumbered = 0, withText = 0, overrides = 0, news = 0, newsDeclared = 0;
        var afterReadBack = new Dictionary<uint, RawRecord>();
        var notes = new List<string>();
        var donorNames = new List<string>();
        var newDonorNames = new List<string>();
        // The copies to read back: what each must equal, and what to say when it doesn't. OrWritten: Mutagen's write of the
        // copy, read the same way, will do too, because Mutagen rounds some values it writes (a percent), and because the copy
        // in memory has no text at all where a localized donor's string ID is 0, and the file has an empty one.
        var readBack = new List<(FormKey FormKey, IMajorRecordGetter Expected, bool OrWritten, string Problem)>();
        var beforeChanges = new Lazy<Dictionary<uint, RawRecord>>(() => WrittenBeforeChanges(plan, mod, writtenMasters, parameters));
        foreach (var fromDonor in plan.Copies.Values.GroupBy(c => c.DonorPath, StringComparer.OrdinalIgnoreCase))
        {
            var donorName = Path.GetFileName(fromDonor.Key);
            if (fromDonor.Any(c => !c.IsNew)) donorNames.Add(donorName);
            if (fromDonor.Any(c => c.IsNew)) newDonorNames.Add(donorName);
            var donorGroups = RawPlugin.ReadGroups(fromDonor.Key, fromDonor.Select(c => c.Type).ToHashSet());
            var theirs = donorGroups.ByFormId();
            var forms = DonorForms(fromDonor.Key, Forms(fromDonor.Key, game), fromDonor.First(), theirs);
            var donorRecords = new FormKey(ModKey.FromFileName(donorName), 0);
            var own = forms(donorRecords)!.Value;
            // The FormIDs of the donor's own records, read only for a field that BuildKit can't renumber (HasUnplacedLinks) and for
            // a number in the donor's other form.
            var ownRecords = new Lazy<HashSet<uint>>(() => RawPlugin.Read(fromDonor.Key).Records().Select(r => r.FormId).Where(f => IsFrom(f, own)).ToHashSet());
            var otherForm = OtherForm((StarfieldModHeader.HeaderFlag)donorGroups.Header.Flags, own, fromDonor.First().DonorMasters.Select(m => forms(new FormKey(m, 0))!.Value >> 24).ToList());
            // The donor's own record that a number in its other form names, or null.
            FormKey? InOtherForm(uint v) => IsFrom(v, otherForm) && ownRecords.Value.Contains(own + (v - otherForm)) ? new FormKey(donorRecords.ModKey, v - otherForm) : null;
            // False for a light or medium donor whose records are stored in the full form: this plugin stores them in its own form in any
            // order of its masters.
            var orderHelps = own >> 24 is 0xFE or 0xFD || (donorGroups.Header.Flags & (uint)(StarfieldModHeader.HeaderFlag.Light | StarfieldModHeader.HeaderFlag.Medium)) == 0;
            var tables = fromDonor.First().Localized ? StringTables(fromDonor.Key) : null;
            var watchedForms = new Dictionary<CopySet, Dictionary<uint, FormKey>>();
            foreach (var c in fromDonor)
            {
                var name = $"{c.Type} {c.FormKey}{(c.EditorId == null ? "" : $" ({GameData.Printable(c.EditorId)}{(c.IsNew ? $", copied from {c.DonorFormKey}" : "")})")}";
                if (!c.IsNew && !c.DonorMasters.Contains(c.FormKey.ModKey) && c.DonorOwn.ModKey != c.FormKey.ModKey) throw new InvalidOperationException($"{name}: {c.FormKey.ModKey.FileName} isn't one of {donorName}'s masters");
                var donorFid = forms(c.DonorFormKey)!.Value;
                var ourFid = ourForms(c.FormKey) ?? throw new InvalidOperationException(
                    $"{name}: its master {c.FormKey.ModKey.FileName} isn't in {outName}'s masters ({string.Join(", ", writtenMasters)}); write the plugin with it as a master");
                if (!theirs.TryGetValue(donorFid, out var d))
                    throw new InvalidOperationException($"{name}: {donorName} stores no {c.Type} record at {donorFid:X8}");
                if (!ours.TryGetValue(ourFid, out var o))
                    throw new InvalidOperationException($"{name}: Mutagen's write of {outName} has no record at {ourFid:X8}");
                if (d.Type != o.Type) throw new InvalidOperationException($"{name}: {donorName} stores a {d.Type}, Mutagen wrote a {o.Type}");
                // The donor's stored FormID of each link, and what this plugin stores for it (null when the link's
                // plugin isn't one of this plugin's masters: the link can't be there unchanged).
                var renumber = new Dictionary<uint, uint?>();
                uint? Ours(FormKey link) => ourForms(c.Set?.Keys.TryGetValue(link, out var copied) == true ? copied : link);
                foreach (var l in c.Links)
                    if (forms(l) is uint ld) renumber[ld] = Ours(l);
                var declared = plan.Declared(c.FormKey);
                var raw = d.Subrecords();
                var unread = plan.Snapshots[c.FormKey].GetType().GetProperty("Components")?.PropertyType != typeof(Noggog.ExtendedList<AComponent>);
                IEnumerable<(string Place, string Sig, byte[] Data)> InPlaces(IEnumerable<(string Sig, byte[] Data)> subs)
                {
                    var place = new Place(d.Type, unread);
                    foreach (var (sig, data) in subs) yield return (place.Of(sig, data), sig, data);
                }
                if (tables != null && InPlaces(raw).Select(s => (s.Sig, What: UnreadText(s.Place, s.Sig))).FirstOrDefault(t => t.What != null) is { What: not null } text)
                    throw new InvalidOperationException($"{name}: its {text.What} ({text.Sig}) is a string ID that Mutagen can't read, so a copy would show wrong text; change this record in a plugin editor such as the Creation Kit");
                var ds = tables == null ? raw.ToList() : WithText(raw, beforeChanges.Value[ourFid].Subrecords(), o.Subrecords(), tables, name, donorName, notes);
                // The same for the links Mutagen doesn't list, at the places where one always sits (UnlistedLinkSits).
                var unlisted = new Dictionary<uint, uint?>();
                var unlistedLinks = new Dictionary<uint, FormKey>();
                FormKey? InDonor(uint v)
                {
                    var from = c.DonorMasters.Append(donorRecords.ModKey).FirstOrDefault(m => IsFrom(v, forms(new FormKey(m, 0))!.Value));
                    return v == 0 ? null : from.IsNull ? InOtherForm(v) : new FormKey(from, v - forms(new FormKey(from, 0))!.Value);
                }
                // Mutagen lists a link the same in both forms. In the full form it is a likely plain number too, such as 01000800, so it
                // counts as a link only where Mutagen's write has the new number (LinksIn).
                var inOtherForm = c.Links.Where(l => l.ModKey == donorRecords.ModKey && IsFrom(otherForm + l.ID, otherForm)).Distinct().ToDictionary(l => otherForm + l.ID, Ours);
                foreach (var (place, sig, data) in InPlaces(ds))
                {
                    var sits = UnlistedLinks(place, sig, data);
                    for (var s = 0; s + 4 <= data.Length; s++)
                    {
                        if (!sits[s]) continue;
                        var v = U32(data, s);
                        if (InDonor(v) is not { } link) continue;
                        var from = link.ModKey;
                        var to = Ours(link);
                        if (to == null && !declared.Contains(sig))
                            throw new InvalidOperationException($"{name}: {GameData.Printable(sig)} holds a link to {link} that Mutagen doesn't list, and {from.FileName} isn't one of {outName}'s masters ({string.Join(", ", writtenMasters)}); " +
                                (c.DonorMasters.Contains(from) ? "name it as a master in WriteOptions.Masters"
                                    : c.IsNew ? "list that record too, or, to link to the donor's, name it as a master in WriteOptions.Masters"
                                    : $"name it as a master in WriteOptions.Masters to keep the link, or set another FormID there in the copy and declare it with CopyPlan.Declare({c.FormKey}, \"{GameData.Printable(sig)}\")"));
                        (unlisted[v], unlistedLinks[v]) = (to, link);
                    }
                }
                // Mutagen writes the count of snap links as a link into the donor's first master, and Links leaves it out.
                var snapLinks = new Dictionary<uint, uint?>();
                if (d.Type == "REFR")
                    foreach (var (_, data) in ds.Where(s => s.Sig == "XSL1" && s.Data.Length >= 4))
                        if (InDonor(U32(data, 0)) is { } count) snapLinks[U32(data, 0)] = ourForms(count);
                string DonorsOrder(bool own) => c.DonorMasters.Count == 0 ? $"name {donorName} first in WriteOptions.Masters"
                    : $"name the masters in WriteOptions.Masters as {donorName} has them ({string.Join(", ", c.DonorMasters)}{(own ? $", and {donorName} after them" : "")})";
                string WayOut(bool own) => own && (c.IsNew || !orderHelps) ? "leave this record out" : $"{DonorsOrder(own)}, or leave this record out";
                Dictionary<uint, uint?> Listed(string sig) => (d.Type, sig) == ("REFR", "XSL1") ? snapLinks : renumber;
                // A new copy, or one from a localized donor, with a declared subrecord always goes through the comparison:
                // declaring is how the builder takes Mutagen's version of a subrecord the checks above and below stopped on.
                var unchanged = now.TryGetValue(c.FormKey, out var current) && !((c.IsNew || tables != null) && declared.Count > 0) && Unchanged(current, plan.Snapshots[c.FormKey]);
                // Mutagen's write of each of the donor's subrecords, where it has as many of that type in that place and this one with the same length; for a
                // changed copy its write from before the change, which could be a link. Needed only when a number has to change.
                var mutagenHas = new Dictionary<byte[], byte[]>(ReferenceEqualityComparer.Instance);
                var linkPlaces = new Dictionary<byte[], Dictionary<int, uint?>>(ReferenceEqualityComparer.Instance);
                var evidence = renumber.Concat(inOtherForm).Concat(snapLinks).All(n => n.Value == n.Key) ? null : unchanged ? o : beforeChanges.Value[ourFid];
                // Mutagen writes a deleted record without data, compressed or not.
                var mutagens = InPlaces(evidence?.Bytes.Length > 24 ? evidence.Subrecords() : []).ToLookup(s => (s.Place, s.Sig), s => s.Data);
                foreach (var type in InPlaces(ds).GroupBy(s => (s.Place, s.Sig), s => s.Data).Where(g => g.Count() == mutagens[g.Key].Count()))
                    foreach (var (theirData, data) in type.Zip(mutagens[type.Key]))
                        if (theirData.Length == data.Length)
                        {
                            mutagenHas[theirData] = data;
                            if (LinksIn(theirData, data, Listed(type.Key.Sig), inOtherForm) is { } found) linkPlaces[theirData] = found;
                        }
                byte[]? InOurs(string place, string sig, byte[] data, Dictionary<uint, uint?>? others) => Renumbered(place, sig, data, Listed(sig), others, linkPlaces.GetValueOrDefault(data));
                // Two fields that Mutagen misreads. It takes the count of water rows for a link into the donor's first master, and the planets
                // of an ambience set for other data, so numbers in it change that must not, planets stay behind, and Mutagen's own write of planets is
                // broken. A builder that took the water or the planets out of the copy and declared the field has none left that could be wrong.
                var waterIsSet = declared.Contains("XWCN") && o.Subrecords().Where(s => s.Sig == "XWCN").All(s => s.Data[^1] == 0);
                foreach (var (_, _, data) in InPlaces(ds).Where(s => (s.Place, s.Sig) == ("REFR", "XWCN") && !waterIsSet && s.Data.Length == 4 && s.Data[3] == 0))
                    if (renumber.TryGetValue(U32(data, 0), out var rows) && rows != U32(data, 0))
                        throw new InvalidOperationException($"{name}: XWCN holds {U32(data, 0)}, the number of its water rows, which Mutagen takes for a link to {InDonor(U32(data, 0))}, so the copy would have another number there: {WayOut(InDonor(U32(data, 0))?.ModKey == donorRecords.ModKey)}");
                var soundsAreSet = d.Type == "AMBS" && declared.Contains("ASAE") && !unchanged;
                if (soundsAreSet && o.Subrecords().Any(s => { var left = 0u; if (s.Sig == "ASAE") PlanetLinks(s.Data, out left); return left > 0; }))
                    throw new InvalidOperationException($"{name}: ASAE is declared and holds planets, which Mutagen misreads, so what it writes there would be wrong: take the planets out of the copy (PlanetCustomizations), or leave ASAE as it is and don't declare it");
                foreach (var (place, sig, data) in InPlaces(ds).Where(s => (s.Place, s.Sig) == ("AMBS", "ASAE") && !soundsAreSet))
                {
                    var links = PlanetLinks(data, out _).Select(s => (At: s, Link: InDonor(U32(data, s)))).Where(l => l.Link != null).ToList();
                    var right = (byte[])data.Clone();
                    foreach (var (s, link) in links) System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(right.AsSpan(s), Ours(link!.Value) ?? 0);
                    if (links.Count == 0 || InOurs(place, sig, data, unlisted) is { } made && made.AsSpan().SequenceEqual(right)) continue;
                    throw new InvalidOperationException($"{name}: ASAE holds planets, which Mutagen misreads, and {outName} stores a record that it links to under another number than {donorName}, so the copy would have a wrong link there: " +
                        (links.Any(l => InOtherForm(U32(data, l.At)) != null) ? "leave this record out" : WayOut(links.Any(l => l.Link!.Value.ModKey == donorRecords.ModKey))));
                }
                // A link to one of its masters whose place changed, or to a record of the donor's own that this plugin stores under
                // another number or can't link to.
                var moved = c.DonorMasters.Select(m => new FormKey(m, 0)).Where(m => ourForms(m) != forms(m)).Select(m => forms(m)!.Value).ToList();
                var ownMoved = ourForms(donorRecords) != own;
                var leftOut = new HashSet<string>();   // declared, as the message below says
                foreach (var (place, sig, data) in InPlaces(ds).Where(s => HasUnplacedLinks(s.Place, s.Sig, s.Data)))
                {
                    // The old form of script data (object format 1) has the FormID before the alias, where LinkCanSit expects none, and
                    // in a spline with an unknown layout a link can be anywhere.
                    var anywhere = sig == "XNSE" || sig == "VMAD" && data.Length > 2 && data[2] == 1;
                    var values = Enumerable.Range(0, Math.Max(0, data.Length - 3)).Where(s => anywhere || LinkCanSit(sig, data, s)).Select(s => U32(data, s)).Where(v => v >= FirstModId).ToHashSet();
                    var inMaster = values.Any(v => moved.Any(m => IsFrom(v, m)));
                    var inOther = values.FirstOrDefault(v => InOtherForm(v) is { } link && Ours(link) != v);
                    if (!inMaster && inOther == 0 && !(ownMoved && ownRecords.Value.Overlaps(values))) continue;
                    // Mutagen has a spline as plain bytes and writes the donor's, so to declare it isn't enough: the builder must have taken
                    // it out or set another.
                    if (declared.Contains(sig) && !(sig == "XNSE" && o.Subrecords().Any(s => s.Sig == sig && s.Data.AsSpan().SequenceEqual(data)))) { leftOut.Add(sig); continue; }
                    var without = (sig == "XNSE" ? "take the field out of the copy (XNSE = null) and declare it" : "copy it without that field by declaring it") + $" with CopyPlan.Declare({c.FormKey}, \"{GameData.Printable(sig)}\")";
                    if (inOther != 0)
                        throw new InvalidOperationException($"{name}: {GameData.Printable(sig)} holds {inOther:X8}, a link to {donorName}'s own record {InOtherForm(inOther)}, while {donorName} stores that record as {own + InOtherForm(inOther)!.Value.ID:X8}, and BuildKit can't renumber the links in this field: " +
                            $"leave this record out, or {without}");
                    throw new InvalidOperationException($"{name}: {GameData.Printable(sig)} holds links that Mutagen doesn't read here and BuildKit can't renumber, and {outName} stores them otherwise than {donorName}: " +
                        (c.IsNew || !inMaster && !orderHelps ? "leave this record out" : DonorsOrder(!inMaster)) +
                        $", or {without}");
                }
                if (c.Set != null)
                {
                    if (!watchedForms.TryGetValue(c.Set, out var watched))
                        watchedForms[c.Set] = watched = c.Set.Watched.Where(k => forms(k) >= FirstModId).ToDictionary(k => forms(k)!.Value);
                    foreach (var byType in InPlaces(ds).Where(s => !declared.Contains(s.Sig)).GroupBy(s => s.Sig))
                    {
                        // All of them in one message: declaring the subrecord takes every one as it is in the copy. A number that equals
                        // one of the record's links is one of them too, where Mutagen's write shows that no link stands there.
                        var hidden = new List<string>();
                        foreach (var (place, _, data) in byType)
                        {
                            var sits = UnlistedLinks(place, byType.Key, data);
                            for (var s = 0; s + 4 <= data.Length; s++)
                                if (LinkCanSit(byType.Key, data, s) && !sits[s] && watched.TryGetValue(U32(data, s), out var h) &&
                                    (!c.Links.Contains(h) || Ours(h) != U32(data, s) && linkPlaces.TryGetValue(data, out var found) && !Enumerable.Range(s - 3, 7).Any(found.ContainsKey)))
                                    hidden.Add($"{h} at byte {s}");
                        }
                        if (hidden.Count > 0)
                            throw new InvalidOperationException($"{name}: {GameData.Printable(byType.Key)} holds {donorName}'s FormID of {string.Join(" and ", hidden)}, which Mutagen doesn't list as a link there, so it can't follow the copy; " +
                                $"if it is only a number, declare it with CopyPlan.Declare({c.FormKey}, \"{GameData.Printable(byType.Key)}\"), else set it in the copy and declare it");
                    }
                    // The new EditorID, in the place of the donor's (first when it has none).
                    var edid = ("EDID", System.Text.Encoding.ASCII.GetBytes(c.EditorId + "\0"));
                    var old = ds.FindIndex(s => s.Sig == "EDID");
                    if (old < 0) ds.Insert(0, edid); else ds[old] = edid;
                }
                // What this plugin stores, and the same with the unlisted links as the donor has them, which is how Mutagen
                // writes and reads them.
                var result = new List<(string Sig, byte[] Data)>();
                var asMutagen = new List<(string Sig, byte[] Data)>();
                var wasRenumbered = false;
                string? misplaced = null;   // for a changed copy placed with RecordEdits: what to say when it reads back otherwise
                var at = new Place(d.Type, unread);
                void Keep(string sig, byte[] data)
                {
                    var place = at.Of(sig, data);
                    // A changed or new copy is compared with Mutagen's write or read back, which proves every field that Mutagen has.
                    if (!linkPlaces.ContainsKey(data) && (unchanged && !c.IsNew || !mutagens.Contains((place, sig)))) StopIfUnclear(place, sig, data);
                    var r = InOurs(place, sig, data, unlisted) ?? throw new InvalidOperationException(
                        $"{name}: {GameData.Printable(sig)} links into a master {outName} doesn't list ({string.Join(", ", writtenMasters)}); write the plugin with it as a master");
                    if (!ReferenceEquals(r, data)) wasRenumbered = true;
                    result.Add((sig, r));
                    asMutagen.Add((sig, InOurs(place, sig, data, null)!));
                }
                void Take(string sig, byte[] data)
                {
                    var place = at.Of(sig, data);
                    asMutagen.Add((sig, data));
                    // Mutagen writes the counts of snap links and of water rows as links into the donor's first full master, or to the donor's own
                    // record when it has none. The record's number is the count.
                    if ((d.Type, sig) == ("REFR", "XSL1") && data.Length >= 4 || (place, sig) == ("REFR", "XWCN") && data.Length == 4)
                        data = [.. BitConverter.GetBytes(U32(data, 0) & (data[3] switch { 0xFE => 0xFFFu, 0xFD => 0xFFFFu, _ => 0xFFFFFFu })), .. data[4..]];
                    var sits = UnlistedLinks(place, sig, data);
                    for (var s = 0; s + 4 <= data.Length; s++)
                        if (sits[s] && unlisted.TryGetValue(U32(data, s), out var to) && to != U32(data, s))
                            notes.Add($"  BuildKit: note: {name}: {GameData.Printable(sig)} is declared and still holds {U32(data, s):X8}, {donorName}'s FormID of {unlistedLinks[U32(data, s)]}; unless you set it yourself, it points at the wrong record");
                    result.Add((sig, data));
                }
                string Holds(string sig, byte[] data, int s) => $"{name}: {GameData.Printable(sig)} holds {U32(data, s):X8} at byte {s}";
                // Mutagen's write can't tell where the links are in a field that it doesn't write, or has otherwise, so there every number that
                // equals a link's is taken for one. That isn't good enough for a likely plain number and for two that overlap.
                void StopIfUnclear(string place, string sig, byte[] data)
                {
                    var sits = UnlistedLinks(place, sig, data);
                    if (Enumerable.Range(0, Math.Max(0, data.Length - 3)).FirstOrDefault(s => !sits[s] && MayHoldListed(place, sig, data, s, unlisted) && inOtherForm.TryGetValue(U32(data, s), out var to) && to != U32(data, s), -1) is >= 0 and var other)
                        throw new InvalidOperationException($"{Holds(sig, data, other)}. That is {donorName}'s own record {InOtherForm(U32(data, other))} in the form that its records don't have, or only a number, " +
                            $"and Mutagen doesn't write this field as {donorName} has it, so BuildKit can't tell which: leave this record out");
                    var all = Matches(place, sig, data, Listed(sig), unlisted, null, overlapping: true).ToList();
                    if (all.Zip(all.Skip(1)).FirstOrDefault(x => x.Second.At < x.First.At + 4 && new[] { x.First, x.Second }.Any(m => m.To != U32(data, m.At))) is { Second.At: > 0 } both)
                        throw new InvalidOperationException($"{Holds(sig, data, both.First.At)} and {U32(data, both.Second.At):X8} at byte {both.Second.At}. Both are {donorName}'s FormIDs of links that {outName} stores under other numbers, " +
                            $"and they overlap, so BuildKit can't tell which of them is the link: {WayOut(new[] { both.First.At, both.Second.At }.Any(s => InDonor(U32(data, s))?.ModKey == donorRecords.ModKey))}");
                }
                // An unchanged copy isn't compared with Mutagen's write, so its links are proven here: a number that names a record in the
                // donor must name the same one in this plugin, at each place where a link always sits (UnlistedLinks), and wherever Mutagen,
                // which reads a link where it stands, wrote that record's new number over it.
                void ProveLinks()
                {
                    var kept = ds.Where(s => !leftOut.Contains(s.Sig)).ToList();
                    foreach (var ((place, sig, data), n) in InPlaces(kept).Select((s, n) => (s, n)))
                    {
                        var sits = UnlistedLinks(place, sig, data);
                        var write = mutagenHas.GetValueOrDefault(data);
                        for (var s = 0; s + 4 <= data.Length; s++)
                        {
                            var copy = sits[s] ? result[n].Data : asMutagen[n].Data;
                            if (!sits[s] && (write == null || U32(copy, s) == U32(write, s)) || InDonor(U32(data, s)) is not { } link || Ours(link) is not { } to || !sits[s] && (U32(write!, s) != to || !c.Links.Contains(link)) || U32(copy, s) == to) continue;
                            throw new InvalidOperationException($"{Holds(sig, data, s)}, {donorName}'s FormID of {link}. {outName} stores that record as {to:X8}, but the copy would have {U32(copy, s):X8} there, because another number beside it looks like a link too: {WayOut(link.ModKey == donorRecords.ModKey)}");
                        }
                    }
                }
                void NoteLost(string sig) => notes.Add($"  BuildKit: note: {name}: {GameData.Printable(sig)} is declared and Mutagen's write has none, so the copy is without {donorName}'s; if you didn't take it out yourself, Mutagen can't write that field");
                if (unchanged)
                {
                    // Unchanged since the copy: the donor's subrecords with their links renumbered. Mutagen's write of the
                    // record isn't used, so how Mutagen writes it (order, -0.0, recomputed counts) doesn't matter.
                    // A declared field can hold the builder's own record under the number the donor has there, and nothing in
                    // the copy tells that from the donor's link. (A field Mutagen can't write can't have been set.)
                    foreach (var (place, sig, data) in InPlaces(ds).Where(s => declared.Contains(s.Sig) && o.Subrecords().Any(m => m.Sig == s.Sig)))
                    {
                        var sits = UnlistedLinks(place, sig, data);
                        for (var s = 0; s + 4 <= data.Length; s++)
                            if (sits[s] && unlisted.TryGetValue(U32(data, s), out var to) && to is uint t && t != U32(data, s))
                                throw new InvalidOperationException($"{name}: {GameData.Printable(sig)} is declared, but it has the same bytes as in {donorName}, and {U32(data, s):X8} in it is {donorName}'s FormID of {unlistedLinks[U32(data, s)]}, " +
                                    $"which {outName} stores as {t:X8}. BuildKit can't tell which record you mean. If you didn't change {GameData.Printable(sig)}, don't declare it, and BuildKit changes the number for you. " +
                                    $"If you set your own record there, name the masters in WriteOptions.Masters as {donorName} has them ({string.Join(", ", c.DonorMasters)}), and set your record's FormID as {outName} stores it then");
                    }
                    foreach (var (sig, data) in ds)
                        if (leftOut.Contains(sig)) NoteLost(sig);
                        else Keep(sig, data);
                    if (!c.IsNew) ProveLinks();
                }
                else
                {
                    if ((d.Flags & ~RawRecord.Compressed) != (o.Flags & ~RawRecord.Compressed))
                        throw new InvalidOperationException($"{name}: record flags are {d.Flags:X8} in {donorName} and {o.Flags:X8} in Mutagen's write; a copy keeps the donor's record flags");
                    var mine = o.Subrecords();
                    // What Mutagen should write for the donor's subrecords: their links renumbered for this master order. Mutagen
                    // writes the links it doesn't list as the donor has them, so those are renumbered after the comparison.
                    var stored = InPlaces(ds).Select(s => (s.Sig, Data: InOurs(s.Place, s.Sig, s.Data, null))).ToList();
                    if (Undeclared(stored, mine, declared, donorName, c.FormKey) is not { } undeclared)
                    {
                        foreach (var lost in ds.Select(s => s.Sig).Where(s => declared.Contains(s) && mine.All(m => m.Sig != s))) NoteLost(lost);
                        var kept = new Queue<(string Sig, byte[] Data)>(ds.Where(s => !declared.Contains(s.Sig)));
                        foreach (var (sig, data) in mine)
                            if (declared.Contains(sig)) Take(sig, data);
                            else Keep(sig, kept.Dequeue().Data);
                    }
                    else
                    {
                        var before = beforeChanges.Value[ourFid].Subrecords();
                        if (Undeclared(stored, before, declared, donorName, c.FormKey) == null) throw new InvalidOperationException($"{name}: {undeclared}");
                        // Mutagen writes this record otherwise than the donor stores it, changed or not.
                        if (Undeclared(before.Select(s => (s.Sig, (byte[]?)s.Data)).ToList(), mine, declared, donorName, c.FormKey, "the copy before your change") is { } yours)
                            throw new InvalidOperationException($"{name}: {yours}");
                        // A declared field that Mutagen can't write is in neither write, so it is left out here.
                        bool Lost(string sig) => declared.Contains(sig) && before.Concat(mine).All(m => m.Sig != sig);
                        foreach (var lost in ds.Select(s => s.Sig).Where(Lost)) NoteLost(lost);
                        var kept = ds.Where(s => !Lost(s.Sig)).ToList();
                        var (edits, rewritten) = Edits(stored.Where(s => !Lost(s.Sig)).ToList(), before, mine, declared);
                        var unwritable = rewritten.Where(s => before.All(m => m.Sig != s)).Select(GameData.Printable).ToList();
                        misplaced = $"{name}: your change can't be placed among {donorName}'s subrecords, because Mutagen writes part of this record in another order or with other values than {donorName} has ({string.Join(", ", rewritten.Select(GameData.Printable))}). " +
                            $"Leave that part of the copy as it is, or take Mutagen's version of it: declare {string.Join(", ", rewritten.Where(s => !declared.Contains(s)).Select(GameData.Printable))} with CopyPlan.Declare too" +
                            (unwritable.Count == 0 ? "" : $". Mutagen can't write {string.Join(", ", unwritable)}, so declaring {(unwritable.Count == 1 ? "it leaves it" : "them leaves them")} out of the copy");
                        if (edits == null) throw new InvalidOperationException(misplaced);
                        var next = 0;
                        foreach (var e in edits)
                        {
                            for (; next < e.Start; next++) Keep(kept[next].Sig, kept[next].Data);
                            foreach (var (sig, data) in mine.GetRange(e.From, e.To - e.From)) Take(sig, data);
                            next = e.End;
                        }
                        for (; next < kept.Count; next++) Keep(kept[next].Sig, kept[next].Data);
                    }
                }
                var same = !c.IsNew && result.SequenceEqual(raw, SubrecordEquality.Instance);
                var changed = !result.Where(s => declared.Contains(s.Sig)).SequenceEqual(ds.Where(s => declared.Contains(s.Sig)), SubrecordEquality.Instance);
                if (c.IsNew)
                {
                    news++;
                    if (changed) newsDeclared++;
                    if (unchanged)
                    {
                        var differs = asMutagen.Except(o.Subrecords(), SubrecordEquality.Instance).Select(s => GameData.Printable(s.Sig)).Distinct().ToList();
                        readBack.Add((c.FormKey, plan.Snapshots[c.FormKey], false, $"{name}: read back from {outName} it isn't the copy made from {donorName}. A number in it is probably the same as the FormID of a record it links to, and was changed with the link " +
                            $"(BuildKit and Mutagen write these differently: {(differs.Count == 0 ? "none" : string.Join(", ", differs))}); declare that subrecord with CopyPlan.Declare to take Mutagen's version"));
                    }
                }
                else
                {
                    overrides++;
                    if (same) verbatim++;
                    if (wasRenumbered) renumbered++;
                    if (changed) declaredChanges++;
                    if (!ds.SequenceEqual(raw, SubrecordEquality.Instance)) withText++;
                }
                if (tables != null)
                    readBack.Add((c.FormKey, WithoutChildren(current!), true, misplaced ?? $"{name}: read back from {outName} it isn't {donorName}'s record with your changes. BuildKit couldn't tell where the text belongs in it; declare these with CopyPlan.Declare to take Mutagen's version of them: " +
                        string.Join(", ", asMutagen.Except(o.Subrecords(), SubrecordEquality.Instance).Select(s => GameData.Printable(s.Sig)).Distinct())));
                else if (misplaced != null) readBack.Add((c.FormKey, WithoutChildren(current!), true, misplaced));
                RawRecord AsOurs(RawRecord copy)
                {
                    var bytes = (byte[])copy.Bytes.Clone();
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), ourFid);
                    return copy with { FormId = ourFid, Bytes = bytes };
                }
                replace[ourFid] = AsOurs(same ? d : d.WithSubrecords(result));
                // Read back with the unlisted links as in the copy in memory, then written with them renumbered.
                if ((tables != null || misplaced != null || c.IsNew && unchanged) && !result.SequenceEqual(asMutagen, SubrecordEquality.Instance))
                {
                    afterReadBack[ourFid] = replace[ourFid];
                    replace[ourFid] = AsOurs(d.WithSubrecords(asMutagen));
                }
            }
        }
        var asWritten = readBack.Any(r => r.OrWritten) ? written.ToBytes() : null;
        written.Splice(replace);
        if (readBack.Count > 0)
        {
            // From memory, so the file is written once.
            using var back = game.OpenBytes(written.ToBytes(), mod.ModKey);
            var inFile = back.EnumerateMajorRecords().ToDictionary(r => r.FormKey);
            using var mutagens = asWritten == null ? null : game.OpenBytes(asWritten, mod.ModKey);
            var inWrite = mutagens?.EnumerateMajorRecords().ToDictionary(r => r.FormKey);
            foreach (var (key, expected, orWritten, problem) in readBack)
                if (!inFile.TryGetValue(key, out var r) || !Unchanged(r, WithHeaderOf(expected, r)) && !(orWritten && Unchanged(r, WithHeaderOf(inWrite![key], r)))) throw new InvalidOperationException(problem);
        }
        written.Splice(afterReadBack);
        PluginWriter.WhenFree(() => written.Write(path));
        var lines = new List<string>();
        if (overrides > 0)
            lines.Add($"  BuildKit: copied {overrides} records from {string.Join(", ", donorNames)}: {verbatim} kept as the donor's stored bytes, " +
                $"{overrides - verbatim} rebuilt from its subrecords ({declaredChanges} with declared changes, {renumbered} with FormIDs renumbered for {outName}'s master order{(withText > 0 ? $", {withText} with English text in place of string IDs" : "")})");
        if (news > 0)
            lines.Add($"  BuildKit: copied {news} records from {string.Join(", ", newDonorNames)} as new records: {news - newsDeclared} the donor's apart from EditorID, FormID and links, " +
                $"{newsDeclared} with declared changes");
        return string.Join(Environment.NewLine, lines.Concat(notes.Distinct()));
    }

    // The FormIDs a donor stores, its own new records' included. A light or medium plugin stores those either in
    // Bethesda's form (FE or FD and its place after its light or medium masters, as the Creation Kit does) or as a full
    // plugin would; Mutagen assumes one of the two by the plugin's name. A record of the donor's own found in the file
    // decides (CopiedRecord.DonorOwn); copied holds the records of the copied types.
    static Func<FormKey, uint?> DonorForms(string path, Func<FormKey, uint?> forms, CopiedRecord copy, Dictionary<uint, RawRecord> copied)
    {
        var (own, masters) = (copy.DonorOwn, copy.DonorMasters);
        if (own.IsNull || copied.ContainsKey(forms(own)!.Value)) return forms;
        var stored = RawPlugin.Read(path).Records().Select(r => r.FormId).ToHashSet();
        if (stored.Contains(forms(own)!.Value)) return forms;
        var self = own.ModKey;
        foreach (var (style, marker) in new[] { (MasterStyle.Small, 0xFEu), (MasterStyle.Medium, 0xFDu) })
        {
            var place = (uint)masters.Count(m => forms(new FormKey(m, 0x800)) >> 24 == marker);
            if (stored.Contains(FormID.Factory(style, place, own.ID).Raw))
                return k => k.ModKey == self ? FormID.Factory(style, place, k.ID).Raw : forms(k);
        }
        var full = (uint)masters.Count(m => forms(new FormKey(m, 0x800)) >> 24 is not (0xFE or 0xFD));
        return k => k.ModKey == self ? FormID.Factory(MasterStyle.Full, full, k.ID).Raw : forms(k);
    }

    // Where the numbers of a donor's own records start in the form that its records don't have (DonorForms has the one they have). A
    // link can be stored in it: a tool that made a full plugin light or medium, or a light one full, renumbers its records, and leaves
    // a link that it only knows as a number as it was.
    static uint OtherForm(StarfieldModHeader.HeaderFlag flags, uint own, List<uint> masters) =>
        own >> 24 is 0xFE or 0xFD ? (uint)masters.Count(m => m is not (0xFE or 0xFD)) << 24
        : flags.HasFlag(StarfieldModHeader.HeaderFlag.Medium) ? 0xFD000000 | (uint)masters.Count(m => m == 0xFD) << 16
        : 0xFE000000 | (uint)masters.Count(m => m == 0xFE) << 12;

    // The FormID a plugin stores for a record, or null when the record's plugin is neither the plugin nor one of its
    // masters: Mutagen's own mapping, which counts full, medium (FD) and light (FE) masters each in their own list,
    // as the game and the Creation Kit do.
    static Func<FormKey, uint?> Forms(string path, GameData game)
    {
        var p = Mutagen.Bethesda.Plugins.Masters.SeparatedMasterPackage.Factory(GameRelease.Starfield, new ModPath(path), game.MasterStyles);
        return k => p.TryLookupModKey(k.ModKey, true, out var style, out var index) ? FormID.Factory(style, index, k.ID).Raw : null;
    }

    // True when the record is as Override copied it (Mutagen's own deep equality; child records left out). Mutagen 0.55.0's
    // equality throws when neither record has the one field below, so both get an empty one for the comparison.
    static bool Unchanged(IMajorRecordGetter now, IMajorRecordGetter snapshot)
    {
        var a = WithoutChildren(now);
        if (a is SnapTemplate { BNAM: null } s && snapshot is ISnapTemplateGetter { BNAM: null })
        {
            var b = (SnapTemplate)snapshot.DeepCopy();
            (s.BNAM, b.BNAM) = (new float[6], new float[6]);
            return s.Equals(b);
        }
        if (a is Weather { NAM4: null } w && snapshot is IWeatherGetter { NAM4: null })
        {
            var b = (Weather)snapshot.DeepCopy();
            (w.NAM4, b.NAM4) = (new float[32], new float[32]);
            return w.Equals(b);
        }
        return a.Equals(snapshot);
    }

    // A copy of the record with the other's header fields: a copied record keeps the donor's, whatever the builder set.
    static IMajorRecord WithHeaderOf(IMajorRecordGetter r, IMajorRecordGetter header)
    {
        var (c, h) = ((IStarfieldMajorRecord)WithoutChildren(r), (IStarfieldMajorRecordGetter)header);
        (c.FormVersion, c.Version2, c.VersionControl) = (h.FormVersion, h.Version2, h.VersionControl);
        c.MajorRecordFlagsRaw = c.MajorRecordFlagsRaw & ~(int)RawRecord.Compressed | h.MajorRecordFlagsRaw & (int)RawRecord.Compressed;
        return c;
    }

    // The record flags Mutagen names only for some types.
    const int PartialForm = 0x4000, Deleted = 0x20;

    /// <summary>The links of a record, an armor addon's bone modifiers included, which Mutagen 0.55.0 reads and writes
    /// as links but leaves out of EnumerateFormLinks and RemapLinks. The only link Mutagen lists in a placed
    /// object's snap links is their count, which snapCount leaves out: a keyword count that is the same number isn't a link either.</summary>
    static IEnumerable<FormKey> Links(IMajorRecordGetter r, bool nested = true, bool snapCount = false) =>
        (!snapCount && r is IPlacedObjectGetter { SnapLinks.Count: > 0 } ? WithoutSnapLinks(r) : r).EnumerateFormLinks(iterateNestedRecords: nested).Select(l => l.FormKey)
            .Concat(r is IArmorAddonGetter { BoneDataModifiers: { } bones } ? new[] { bones.Male, bones.Female }.SelectMany(b => b ?? []).Select(l => l.FormKey) : [])
            .Where(k => !k.IsNull);

    static PlacedObject WithoutSnapLinks(IMajorRecordGetter r)
    {
        var copy = (PlacedObject)r.DeepCopy();
        copy.SnapLinks = null;
        return copy;
    }

    /// <summary>Remaps the links <see cref="Links"/> gives.</summary>
    internal static void Remap(IMajorRecord r, IReadOnlyDictionary<FormKey, FormKey> remap)
    {
        r.RemapLinks(remap);
        if (r is ArmorAddon a) RemapBones(a, remap);
    }

    internal static void RemapBones(ArmorAddon a, IReadOnlyDictionary<FormKey, FormKey> remap)
    {
        if (a.BoneDataModifiers is not { } bones) return;
        foreach (var list in new[] { bones.Male, bones.Female }.OfType<ExtendedList<IFormLinkGetter<IBoneModifierGetter>>>())
            for (var i = 0; i < list.Count; i++)
                if (remap.TryGetValue(list[i].FormKey, out var to)) list[i] = new FormLink<IBoneModifierGetter>(to);
    }

    static uint U32(byte[] data, int at) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));

    // Whether a stored FormID is of the plugin whose record 0 is stored as first (FE and FD plugins share a first byte).
    static bool IsFrom(uint formId, uint first) => (formId & ((first >> 24) switch { 0xFE => 0xFFFFF000, 0xFD => 0xFFFF0000, _ => 0xFF000000 })) == first;

    // Whether a subrecord holds reflection data, which starts with BETH: REFL, the RDIF of weather settings, atmospheres,
    // image spaces and sun presets, and the PTCL of particle systems (impacts, projectiles).
    static bool IsReflection(byte[] data) => data.AsSpan().StartsWith("BETH"u8);

    // Whether a place in reflection data is in its class table (CLAS), which describes the fields: there the type is
    // followed by the field's offset and size, not by a value. The data is chunks: four letters, a size, that many bytes.
    static bool InClassTable(byte[] data, int at)
    {
        for (long o = 0, next; o + 8 <= at; o = next)
            if ((next = o + 8 + U32(data, (int)o + 4)) > at) return data.AsSpan((int)o).StartsWith("CLAS"u8);
        return false;
    }

    // Where a subrecord sits, for UnlistedLinkSits: the record's type, or inside component data (BFCB to BFCE) the component's
    // class name, because a component's fields share their names with fields of the record. "unread " stands before the class
    // where Mutagen's class for the record type has no components, and so lists none of their links. Of is asked about every
    // subrecord of a record in turn.
    sealed class Place(string type, bool unread)
    {
        string? component;
        public string Of(string sig, byte[] data)
        {
            if (sig == "BFCB") component = (unread ? "unread " : "") + System.Text.Encoding.ASCII.GetString(data).TrimEnd('\0');
            else if (sig == "BFCE") component = null;
            return component ?? type;
        }
    }

    // The places where a link always sits and that Mutagen 0.55.0 keeps as plain bytes, can't read or doesn't list as a link:
    // in reflection data after the type FFFFFF0D (but not in its class table, and a placed object's spline, XNSE, has its links in a
    // list: SplineLinks), in an impact's NAM3 (an explosion) and NAM2 (a
    // hazard), a line's TPIC (a topic), a destructible object's DSDL (a damage list), DMDS (a material swap) and the third field of
    // each DAMC entry (a curve table), a weather's CLDC (clouds) and HNAM (8 volumetric lights), the body part data of an AVMD, planet content
    // properties: UNAM (a global) and NAM5 to NAM7 (curve tables), an NPC's race overrides (ONA2, IsRaceOverrideLink) and five
    // of its package lists, a race's NAM8 (its morph race), a legendary item's costs (FNAM, KNAM and JNAM) and disallowed
    // keywords (INAM; 12 bytes an entry, the link last), a package's keywords and a location near a keyword's record (type 16),
    // a placed person's pack-in links (GNAM, HNAM, JNAM; Mutagen has a placed object's), its attach reference (XATR) and its
    // layered material swaps (XLMS), a placed object's Ship Arrival target (XSAD), snap links (XSL1, UnlistedLinks) and volume data (XVL2),
    // a condition's parameters (IsParameterLink), and one field each of a few more types: LCRT DATA (an attraction rule), NPC_
    // FCPL (a package list) and CS3K (a sound's keyword), RACE SNMV (sneak movement), LSCR NNAM (the model) and TNAM (its
    // transform), OMOD NAM2 and NAM3 (morphable objects), STDT SNAM (the binary star) and HNAM (time of day data), STMP HNAM
    // (the behavior), TERM WTFM (water) and WATR INAM (an image space), INFO TROI, MESG INAM, OSWP KNAM and VNAM, SPEL MDOB,
    // TERM NTRM, the location of a placed trap or projectile (XLRL), and snap data (SNTP, SNBH, DEFL) on the types whose class
    // in Mutagen lacks it. A scene's ALLA is the target of a camera action, and in other actions an alias number, which is small.
    // Where Mutagen's class has no components ("unread"), every link of a component is here too, but for HasUnplacedLinks.
    // Most were found by comparing the subrecords of Starfield.esm, its DLCs and some Creations (20 plugins for 0.10.1) with
    // Mutagen's links: a place counts when the numbers there with the plugin's own first byte are its records. The rest (NAM2,
    // CLDC, UNAM, NAM5, XSAD, ONA2, NAM8, PLVD, the legendary item fields, the package lists, XATR, XLMS and the
    // few more types' fields) come from the community's record definitions (see NOTICE), which RecordCopyFieldTests checks place by place. A place that Mutagen
    // does list must not be here: it stops a changed or new copy that is right. RecordCopyWrittenTests checks that with whole records,
    // because Mutagen misses some links only in a record that lacks another field.
    static bool UnlistedLinkSits(string place, string sig, byte[] data, int at) => (place, sig) switch
    {
        _ when IsReflection(data) => at >= 4 && U32(data, at - 4) == 0xFFFFFF0D && !InClassTable(data, at),
        ("IPCT", "NAM2" or "NAM3") or ("INFO", "TPIC") or ("AVMD", "GNAM") or ("WTHR", "CLDC") or ("REFR", "XSAD") or (_, "DSDL" or "DMDS") => at == 0,
        ("ACHR", "GNAM" or "HNAM" or "JNAM") or ("ACHR", "XATR") or ("RACE", "NAM8" or "SNMV") => at == 0,
        ("NPC_", "OCOR" or "GWOR" or "RCLR" or "RPLD" or "RPLI" or "FCPL" or "CS3K") or ("LCRT", "DATA") or ("LSCR", "NNAM" or "TNAM") => at == 0,
        ("OMOD", "NAM2" or "NAM3") or ("STDT", "SNAM" or "HNAM") or ("STMP", "HNAM") or ("TERM", "WTFM") or ("WATR", "INAM") => at == 0,
        ("INFO", "TROI") or ("MESG", "INAM") or ("OSWP", "KNAM" or "VNAM") or ("SPEL", "MDOB") or ("TERM", "NTRM") => at == 0,
        ("PARW" or "PBAR" or "PBEA" or "PCON" or "PFLA" or "PGRE" or "PHZD" or "PMIS", "XLRL") => at == 0,
        ("AMMO" or "AOPF" or "BMMO" or "HAZD" or "LGDI" or "LVLB" or "NOTE" or "PROJ" or "SECH" or "STND", "SNTP" or "SNBH" or "DEFL") => at == 0,
        ("LVLI" or "NPC_" or "TERM", "SNBH" or "DEFL") or ("MISC", "SNTP" or "SNBH") or ("PDCL", "SNTP" or "DEFL") => at == 0,
        ("REFR", "XVL2") => at is 0 or 4,
        // One link among other values: an enchantment's base and worn restrictions, a projectile's PROD, a reference of an NPC
        // (RDSA, 80 bytes an entry), the traversals of a cell or placed object, and the worldspace of two of a location's lists.
        ("ENCH", "ENIT") => at is 19 or 23,
        ("PROJ", "PROD") => at == 77,
        ("NPC_", "RDSA") => at % 80 == 60,
        ("LCTN", "ACEC" or "RCEC") => at == 0,
        // Lists of links, and a sound's condition and form, on the types whose class in Mutagen lacks them.
        ("LCTN", "RCUN") or ("DIAL", "INOA" or "INOM") or ("PCMT", "KWDA") or ("RACE", "APPR") or ("SFTR", "ENAM") => at % 4 == 0,
        ("AOPF" or "BMMO" or "HAZD" or "LVLI" or "LVLP" or "PROJ" or "SECH" or "STMP" or "STND", "PTT2") => at % 4 == 0,
        ("TERM", "ACSH" or "ALSH") or ("SECH", "ECHL") or ("STDT", "WED0") or ("WTHR", "WSLD") => at is 32 or 36,
        ("AMMO" or "DOOR" or "NPC_" or "TERM" or "WEAP", "DSTD") => at is 8 or 12,
        ("AMMO" or "DOOR" or "NPC_" or "TERM" or "WEAP", "DAMC") => at % 12 is 0 or 8,
        ("SCEN", "ALLA") => at == 0 && U32(data, 0) >= FirstModId,
        (_, "PLDT" or "PLVD") => at == 4 && U32(data, 0) == 16,
        (_, "CTDA") => IsParameterLink(data, at) || (place.StartsWith("unread ") || place is "PMFT" or "SECH" or "TERM" or "WTHS") && IsConditionLink(data, at),
        ("BGSDisplayCase", "DCSD") => at % 16 == 4,
        ("unread BGSDisplayCase", "DCSD") => at % 16 is 0 or 4,
        ("SurfaceTreePatternSwapInfo_Component", "DAT2") => at > 4 && at % 9 == 4,   // Mutagen has the first
        ("unread SurfaceTreePatternSwapInfo_Component", "DAT2") => at % 9 == 4,
        ("unread UniqueOverlayList_Component" or "unread BGSOverlayDesignatedPlacementInfo_Component", "DATA") => at % 12 == 4,
        ("unread UniquePatternPlacementInfo_Component", "DATA") => at == 0,
        ("unread BGSPropertySheet_Component" or "unread BGSCrowdComponent_Component", "PRPS") => at % 12 is 0 or 8,
        ("unread BGSDestructibleObject_Component", "DSTD") => at is 8 or 12,
        ("unread BGSDestructibleObject_Component", "DAMC") => at % 12 is 0 or 8,
        ("unread BGSAttachParentArray_Component", "APPR") or ("unread BGSQualityUpgrade_Component", "QUPA") or ("unread BGSForcedLocRefType_Component", "FTYP") => at % 4 == 0,
        ("unread BGSVehicleConfig", "VCSB") => at % 4 == 0,
        ("unread BGSVehicleConfig", "VWWD") => at % 40 is 32 or 36,
        ("unread Blueprint_Component", "BUO4") => at % 36 is 0 or 4,
        // An item's owner, and after it a global when the owner is a person, or a rank, which is small.
        ("unread TESContainer_Component", "CNTO") => at == 0,
        ("unread TESContainer_Component", "COED") => at == 0 || at == 4 && U32(data, 4) >= FirstModId,
        ("BGSPlanetContentManagerContentProperties_Component" or "unread BGSPlanetContentManagerContentProperties_Component", "UNAM" or "NAM5" or "NAM6" or "NAM7") => at == 0,
        ("unread BGSPlanetContentManagerContentProperties_Component", "NAM2") or ("unread BGSWorldSpaceOverlay_Component", "BNAM") => at == 0,
        ("unread BGSExternalComponentDataSource_Component", "EXDC" or "EXCI") or ("unread BGSFormLinkData_Component", "FLKW" or "FLFM") => at == 0,
        ("unread BGSLinkedVoiceType_Component", "FCTF") or ("unread BGSSoundTag_Component", "STCP") or ("unread BGSSpaceshipAIActor_Component", "SAIA") => at == 0,
        ("unread BGSSpawnOnDestroy_Component", "SODA") or ("unread BGSAddToInventoryOnDestroy_Component", "INAM") => at == 0,
        ("unread BGSVehicleConfig", "VCMT") or ("unread TESImageSpaceModifiableForm_Component", "MNAM") => at == 0,
        ("WTHR", "HNAM") or ("PACK" or "unread BGSKeywordForm_Component", "KWDA") or ("ACHR", "XLMS") => at % 4 == 0,
        ("NPC_", "ONA2") => IsRaceOverrideLink(data, at),
        (_, "DAMC") or ("LGDI", "FNAM" or "KNAM" or "JNAM" or "INAM") => at % 12 == 8,
        _ => false,
    };

    // An NPC's race overrides: a flags field, then only the parts whose flag is set, in this order: size (1 byte), movement
    // (16), flight (4), unarmed weapon (8), race flags (16), bleedout (24), general (106), electromagnetic (29). Every ONA2
    // in Starfield.esm and seven other plugins (381) has the length this gives. The links are the weapon, and in the general
    // part the material, each of two sounds' condition and form, the explosion, the debris and the impact data set.
    static bool IsRaceOverrideLink(byte[] data, int at)
    {
        if (data.Length < 4) return false;
        var flags = U32(data, 0);
        int Size(int part, int size) => (flags >> part & 1) != 0 ? size : 0;
        var weapon = 4 + Size(0, 1) + Size(1, 16) + Size(2, 4);
        var general = weapon + Size(3, 8) + Size(4, 16) + Size(5, 24);
        return Size(3, 8) > 0 && at == weapon + 4
            || Size(6, 106) > 0 && at - general is 0 or 36 or 40 or 76 or 80 or 84 or 88 or 92;
    }

    // The places of a subrecord where UnlistedLinkSits, or one of the three lists here, has a link. The lists have entries of
    // different lengths, so they are walked once, from the start: a cell's traversals can take more than 1.5 MB.
    static bool[] UnlistedLinks(string place, string sig, byte[] data)
    {
        var sits = new bool[data.Length];
        if ((place, sig) is ("REFR", "XNSE"))
            foreach (var s in SplineLinks(data) ?? []) sits[s] = true;
        else if ((place, sig) is ("REFR", "XSL1"))
            // A placed object's snap links: a count, then for each the linked object, a count of node pairs and the pairs (8 bytes each).
            // Mutagen 0.55.0 reads the first count as the object, and the rest as numbers.
            for (long o = 4; o + 8 <= data.Length; o += 8 + 8L * U32(data, (int)o + 4)) sits[o] = true;
        else if ((place, sig) is ("CELL" or "REFR", "XTV2"))
            // Traversals: 56 bytes each with the link at 44, or 52 without it when flag 4 at 40 is set.
            for (var o = 0; o + 48 <= data.Length;)
            {
                var without = (data[o + 40] & 4) != 0;
                if (!without) sits[o + 44] = true;
                o += without ? 52 : 56;
            }
        else
            for (var s = 0; s + 4 <= data.Length; s++) sits[s] = UnlistedLinkSits(place, sig, data, s);
        return sits;
    }

    // The places of the links in a placed object's navmesh spline (XNSE), or null when the data has another layout. It is reflection
    // data whose links are in a list at its end: a count, then for each a text with its length in front in 2 bytes ("Start" or "End")
    // and the link. All 11,400 splines in the official plugins have these chunks, and nothing after the last link.
    static List<int>? SplineLinks(byte[] data)
    {
        string[] chunks = ["BETH", "STRT", "TYPE", "CLAS", "CLAS", "OBJT", "LIST"];
        long at = 0;
        int names = 0, list = 0;
        foreach (var chunk in chunks)
        {
            if (at + 8 > data.Length || System.Text.Encoding.ASCII.GetString(data, (int)at, 4) != chunk) return null;
            if (chunk == "STRT") names = (int)at + 8;
            list = (int)at + 8;
            at = list + (long)U32(data, list - 4);
        }
        if (at != data.Length || at < list + 8) return null;
        var name = names + (long)U32(data, list);
        if (name >= data.Length || !data.AsSpan((int)name).StartsWith("NavMeshSplineExtraData::ChunkDataRef\0"u8)) return null;
        List<int> places = [];
        at = list + 8;
        for (var left = U32(data, list + 4); left > 0; left--)
        {
            if (at + 2 > data.Length || (at += 2 + BitConverter.ToUInt16(data, (int)at)) + 4 > data.Length) return null;
            places.Add((int)at);
            at += 4;
        }
        return at == data.Length ? places : null;
    }

    // The places of the links in an ambience set's sounds (ASAE) when it has planets, else none: two after 32 bytes, two lists, and
    // after 21 bytes the planets, each with a text behind its link. By the community's record definitions. None too when the data has another layout.
    static List<int> PlanetLinks(byte[] data, out uint planets)
    {
        List<int> places = [32, 36];
        long at = 40;
        uint Count() { var n = at + 4 <= data.Length ? U32(data, (int)at) : 0; at += 4; return n; }
        for (var list = 0; list < 2; list++)
            for (var n = Count(); n > 0 && at + 4 <= data.Length; n--, at += 4) places.Add((int)at);
        at += 21;
        planets = Count();
        if (planets == 0) return [];
        var left = planets;
        for (; left > 0 && at + 8 <= data.Length; left--) { places.Add((int)at); at += 4; var text = Count(); at += text; }
        return left == 0 && at == data.Length ? places : [];
    }

    // What the text is that Mutagen 0.55.0 can't read there, or null: a copy from a localized donor would keep its string ID.
    // By the community's record definitions these are all. Starfield.esm and its DLCs have none, and neither has any of the 173 plugins checked for
    // 0.10.1 a name in CLFM, COBJ or LCRT.
    static string? UnreadText(string place, string sig) => (place, sig) switch
    {
        ("TERM", "ATTX") => "activate text",
        ("CLFM" or "COBJ" or "LCRT", "FULL") => "name",
        (_, "FULL") when place.StartsWith("unread ") => "name",
        (_, "HULL") when place.StartsWith("unread ") => "hull code",
        _ => null,
    };

    // The fields with links that BuildKit can't renumber: Mutagen doesn't read them on these types, and their layout varies
    // with what they hold, or it is a spline with a layout that SplineLinks doesn't know. A copy that would have to change a number
    // in one is refused.
    static bool HasUnplacedLinks(string place, string sig, byte[] data) => (place, sig) is
        ("CELL" or "GWED" or "LMSW", "VMAD") or ("CONT" or "TERM", "OBTS") or ("NAVI", "NVMI")
        or ("unread BGSStoredTraversals_Component", "STRD") or ("unread BGSVehicleConfig", "VMRT")
        || (place, sig) is ("REFR", "XNSE") && SplineLinks(data) == null;

    // A condition's parameters, where Mutagen misses a link. The third is the keyword when the condition runs on a linked
    // reference (4), and Mutagen has a number there. Of the first two, it takes both for alias numbers when the condition uses aliases
    // (flag 2) or package data (flag 8), takes the equip type of function 479 (GetIsUsedItemEquipType) for flags, and doesn't
    // know functions 961 (GetGamePlayOptionCurrentValue) and 967 (IsLevelGreaterThanGameplayOption). An alias number and a
    // package data index are small, so only a number of 800 or more counts. One without a first byte can be a record of the
    // first master or a plain number, such as a quest stage, so there the function decides (RecordParameters): in Starfield.esm
    // all 48 such numbers in a record's parameter are records. A few functions' parameters Mutagen 0.55.0 lists as links whatever
    // the flags (found by reading a FormID in each function's parameters back): the first of ten, such as GetValue (14), and
    // the second of 576.
    static bool IsParameterLink(byte[] data, int at)
    {
        if (at == 28) return U32(data, 20) == 4;
        if (at is not (12 or 16) || U32(data, at) < FirstModId) return false;
        var function = BitConverter.ToUInt16(data, 8);
        if (function is 479 or 961 or 967) return at == 12;
        if ((data[0] & 0x0A) == 0) return false;
        if (IsListedWithAliases(function, at)) return false;
        return data[at + 3] != 0 || RecordParameters.Value.Contains((function, at));
    }

    static bool IsListedWithAliases(int function, int at) =>
        at == 12 ? function is 14 or 109 or 277 or 494 or 511 or 640 or 661 or 696 or 923 or 960 : function == 576;

    // The links of a condition that Mutagen doesn't read at all: the global it compares with (flag 4), its parameters (but not an
    // alias number or a package data index, as above), and the reference it runs on (2). The keyword of a linked reference (4)
    // is in IsParameterLink, because Mutagen misses it everywhere.
    static bool IsConditionLink(byte[] data, int at) => data.Length >= 28 && at switch
    {
        4 => (data[0] & 4) != 0,
        12 or 16 => RecordParameters.Value.Contains((BitConverter.ToUInt16(data, 8), at))
            && ((data[0] & 0x0A) == 0 || U32(data, at) >= FirstModId || IsListedWithAliases(BitConverter.ToUInt16(data, 8), at)),
        24 => U32(data, 20) == 2,
        _ => false,
    };

    // The condition parameters that hold a record, by the types Mutagen gives them (a voice type's and
    // GetEventData's, 576, have names of their own).
    // The community's table of the functions names the same ones, and those IsParameterLink lists itself.
    static readonly Lazy<HashSet<(int Function, int At)>> RecordParameters = new(() => Enum.GetValues<Condition.Function>()
        .SelectMany(f => new[] { ("FirstParameter", 12), ("VoiceTypeOrList", 12), ("SecondParameter", 16), ("Record", 16) }
            .Where(p => typeof(Condition).Assembly.GetType($"Mutagen.Bethesda.Starfield.{f}ConditionData")?.GetProperty(p.Item1)?.PropertyType.Name.StartsWith("IFormLink") == true)
            .Select(p => ((int)f, p.Item2))).ToHashSet());

    // The first ID a mod's record can have. A stored FormID below it is one of Starfield.esm's reserved records, such as
    // the player (7), and in the data almost always a plain number: an alias ID, a count or a stage.
    const uint FirstModId = 0x800;

    // Whether a link can sit at this place of a subrecord, for the subrecords where other data often looks like a
    // FormID. In script data (VMAD) an object value is two zero bytes, the alias ID and the FormID, and a property name's
    // last two letters with its type and status 1 make a FormID of a plugin with one master ("st", 1, 1 = 01017473).
    // A condition (CTDA) is made of 4-byte fields, and the first is the operator byte with padding that can hold anything.
    // Measured on five real plugins: every link to a record of 800 or more sat at such a place (14,859 places in all),
    // and none of the 1,096 other matches in the two did. In the reflection data of REFL a link follows its type: in five
    // real plugins all 4,853 own-numbered values there were records, and the 15,111 matches elsewhere were other data.
    static bool LinkCanSit(string sig, byte[] data, int at) => sig switch
    {
        "VMAD" => at >= 4 && data[at - 4] == 0 && data[at - 3] == 0,
        "CTDA" => at > 0 && at % 4 == 0,
        _ when IsReflection(data) => false,   // but at the places of UnlistedLinks
        _ => true,
    };

    // The subrecord data with the donor's stored FormID of each link replaced by this plugin's (Matches finds them, in the donor's
    // bytes); null when it holds a link whose master this plugin lacks. The same array when nothing is renumbered. Where Mutagen
    // writes the field otherwise (links is null), four bytes of other data that happen to equal such a FormID are treated as the
    // link too. In a changed copy the result is compared with Mutagen's write, so such a match stops the build and a change can't
    // pass as a renumbering; an unchanged copy isn't compared, so there it would be renumbered as well (only when the plugin lists
    // that master at another place than the donor does).
    // At the places where Mutagen misses a link (UnlistedLinkSits), unlisted is used instead; null leaves them as they are and
    // gives the bytes as Mutagen writes them. The other numbers of snap links (XSL1) aren't links, but Mutagen writes the count as one.
    // In a component of a type whose components Mutagen doesn't read, it can take a count for a link of the record's own field of that name.
    static byte[]? Renumbered(string place, string sig, byte[] a, Dictionary<uint, uint?> renumber, Dictionary<uint, uint?>? unlisted, Dictionary<int, uint?>? links)
    {
        byte[]? r = null;
        foreach (var (s, to) in Matches(place, sig, a, renumber, unlisted, links))
        {
            if (to is not uint t) return null;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian((r ??= (byte[])a.Clone()).AsSpan(s), t);
        }
        return r ?? a;
    }

    // The links in a field by Mutagen's write of it, and what each becomes: a number is a link where the write has its new number (or,
    // when this plugin can't store the record, another one: WrittenBeforeChanges), and none where the write has the donor's bytes. Null when
    // the write has neither for one of them. Other values don't matter: Mutagen writes -0.0 as 0.0, for example.
    static Dictionary<int, uint?>? LinksIn(byte[] a, byte[] write, Dictionary<uint, uint?> renumber, Dictionary<uint, uint?> inOtherForm)
    {
        var links = new Dictionary<int, uint?>();
        var end = 0;   // of the last number that looked like a link and isn't one by the write
        for (var s = 0; s < a.Length; s++)
        {
            if (s + 4 <= a.Length && (renumber.TryGetValue(U32(a, s), out var to) || inOtherForm.TryGetValue(U32(a, s), out to)))
            {
                if (U32(write, s) != U32(a, s) && (to ?? U32(write, s)) == U32(write, s))
                {
                    links[s] = to;
                    s += 3;
                    continue;
                }
                end = s + 4;
            }
            if (s < end && a[s] != write[s]) return null;
        }
        return links;
    }

    // The places of the numbers that Renumbered changes, in order, and what each becomes: where a link always sits (UnlistedLinks), and
    // the links by Mutagen's write (LinksIn). When that is null, every number that equals one. Two of those can overlap: after 0002B714
    // and a zero field, the bytes from the third on read as 00000002. The first is taken then, and StopIfUnclear stops the copy.
    // overlapping gives them all, those that keep their number too, but none that starts inside a link that always sits there.
    static IEnumerable<(int At, uint? To)> Matches(string place, string sig, byte[] a, Dictionary<uint, uint?> renumber, Dictionary<uint, uint?>? unlisted, Dictionary<int, uint?>? links, bool overlapping = false)
    {
        var sits = UnlistedLinks(place, sig, a);
        for (var s = 0; s + 4 <= a.Length; s++)
        {
            if (!sits[s] && (sits[s + 1] || sits[s + 2] || sits[s + 3])) continue;
            uint? to = null;
            if ((sits[s] ? unlisted?.TryGetValue(U32(a, s), out to) == true
                : MayHoldListed(place, sig, a, s, unlisted) && (links != null ? links.TryGetValue(s, out to) : renumber.TryGetValue(U32(a, s), out to))) && (overlapping || to != U32(a, s)))
            {
                yield return (s, to);
                if (!overlapping || sits[s]) s += 3;
            }
            else if (sits[s]) s += 3;
        }
    }

    // False where none of the links that Mutagen lists can be: reflection data, the numbers behind the count of snap links, a
    // component that Mutagen doesn't read, and a placed object's count of water rows, which Mutagen writes as a link.
    static bool MayHoldListed(string place, string sig, byte[] a, int at, Dictionary<uint, uint?>? unlisted) =>
        !IsReflection(a) && !((place, sig) == ("REFR", "XSL1") && (unlisted != null || at > 0)) && !(unlisted != null && (place.StartsWith("unread ") || (place, sig) == ("REFR", "XWCN")));

    sealed class SubrecordEquality : IEqualityComparer<(string Sig, byte[] Data)>
    {
        public static readonly SubrecordEquality Instance = new();
        public bool Equals((string Sig, byte[] Data) x, (string Sig, byte[] Data) y) => x.Sig == y.Sig && x.Data.AsSpan().SequenceEqual(y.Data);
        public int GetHashCode((string Sig, byte[] Data) x) => x.Sig.GetHashCode();
    }
}

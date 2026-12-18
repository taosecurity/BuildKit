// Copies records from another plugin (the donor) into a new plugin as overrides, in their groups. A quest brings only
// the scenes and topics listed with it, a topic only its listed lines, and an interior cell only its listed placed
// objects, so a parent copied to hold a fix brings nothing the list didn't pick. The copy is refused, naming the
// record and the fix, when a listed record isn't in the donor, is one of the donor's own new records, has another
// type, EditorID or parent than listed, sits in a worldspace, or points at a plugin outside the allowed masters; and
// when a record listed as a parent holds no listed child. Each call registers a copy plan on the mod (CopyPlan), where
// the builder declares the fields it changes on purpose.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

/// <summary>One record to copy, with what the builder expects it to be: its four-letter type, its EditorID (null when
/// it has none) and, for a scene, topic, line or placed object, the quest, topic or cell it sits under (null for a
/// top-level record). <paramref name="IsParent"/> marks a quest, topic or cell copied to hold listed children: the copy
/// is refused if none of its children is listed.</summary>
public sealed record CopyRecord(FormKey FormKey, string Type, string? EditorId, FormKey? Parent = null, bool IsParent = false);

/// <summary>A copied record as the plan knows it: its type and EditorID, the donor file it came from, the donor's
/// masters in header order (what its stored FormIDs' master indexes refer to) and the records the donor's copy links
/// to (so the byte proof can tell a FormID renumbered for another master order from a change).</summary>
public sealed record CopiedRecord(FormKey FormKey, string Type, string? EditorId, string DonorPath, IReadOnlyList<ModKey> DonorMasters,
    IReadOnlySet<FormKey> Links);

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
            throw new ArgumentException($"{formKey} wasn't copied with RecordCopy.Override, so there is nothing to declare a change in", nameof(formKey));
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
}

public static class RecordCopy
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StarfieldMod, CopyPlan> plans = new();

    /// <summary>The copy plan registered on a mod, or null when nothing was copied into it.</summary>
    public static CopyPlan? PlanFor(StarfieldMod mod) => plans.TryGetValue(mod, out var p) ? p : null;

    /// <summary>The record's four-letter type, from Mutagen's registration for its class (QUST for a quest).</summary>
    internal static string Sig(IMajorRecordGetter r)
    {
        var reg = r.Registration;
        var t = reg.GetType();
        var v = t.GetProperty("TriggeringRecordType")?.GetValue(reg) ?? t.GetField("TriggeringRecordType")?.GetValue(reg)
            ?? throw new InvalidOperationException($"no record type for {t.Name}");
        return ((RecordType)v).Type;
    }

    /// <summary>Copies each listed record of the donor plugin into <paramref name="mod"/> as an override, in its group:
    /// top-level records into their group, an interior cell into its block and sub-block (without its placed objects),
    /// listed placed objects into their copied cell (persistent or temporary as in the donor), scenes and topics under
    /// their copied quest (which keeps none of its own), lines under their copied topic. The donor's masters are opened
    /// in <paramref name="game"/> first. Links in the copies may point only at <paramref name="masters"/> (default: the
    /// donor's masters) and at the mod itself. Returns the mod's copy plan (one per mod, shared by every call).</summary>
    /// <exception cref="InvalidOperationException">A listed record can't be copied; the message names it and why.</exception>
    /// <exception cref="FileNotFoundException">The donor or one of its masters isn't there.</exception>
    public static CopyPlan Override(StarfieldMod mod, GameData game, string donorPath, IEnumerable<CopyRecord> records,
        IEnumerable<ModKey>? masters = null)
    {
        var list = records.ToList();
        if (!File.Exists(donorPath)) throw new FileNotFoundException($"no donor plugin {donorPath}", donorPath);
        var donorName = Path.GetFileName(donorPath);
        var donorMasters = GameData.HeaderMasters(donorPath).Select(m => game.Open(m).ModKey).ToList();
        using var donor = game.OpenPlugin(donorPath);
        if (donor.ModKey == mod.ModKey) throw new InvalidOperationException($"{donorName} is the plugin being built; copy from another plugin");
        // A localized plugin stores its text as string IDs into its own .strings files, an unlocalized one inline, so a
        // copy kept as the donor's bytes would show garbled or wrong text in either other plugin.
        if (donor.UsingLocalization)
            throw new InvalidOperationException($"{donorName} is localized (its text is string IDs into its own .strings files); records can be copied only from an unlocalized plugin");
        if (mod.UsingLocalization)
            throw new InvalidOperationException($"{mod.ModKey.FileName} is localized; records can be copied only into an unlocalized plugin (Plugin.New with localized: false)");
        var allowed = (masters ?? donorMasters).ToHashSet();
        var dup = list.GroupBy(e => e.FormKey).FirstOrDefault(g => g.Count() > 1);
        if (dup != null) throw new InvalidOperationException($"{dup.Key} is listed twice");

        var all = new Dictionary<FormKey, IStarfieldMajorRecordGetter>();
        var donorOrder = new Dictionary<FormKey, int>();
        foreach (var r in donor.EnumerateMajorRecords<IStarfieldMajorRecordGetter>()) { all[r.FormKey] = r; donorOrder.TryAdd(r.FormKey, donorOrder.Count); }
        // Where each scene, topic, line and interior placed object sits in the donor, and which records sit in a worldspace.
        var parentOf = new Dictionary<FormKey, FormKey>();
        foreach (var q in donor.Quests)
        {
            foreach (var s in q.Scenes) parentOf[s.FormKey] = q.FormKey;
            foreach (var d in q.DialogTopics)
            {
                parentOf[d.FormKey] = q.FormKey;
                foreach (var i in d.Responses) parentOf[i.FormKey] = d.FormKey;
            }
        }
        var cellAt = new Dictionary<FormKey, (ICellBlockGetter Block, ICellSubBlockGetter Sub)>();
        var persistent = new HashSet<FormKey>();
        foreach (var b in donor.Cells)
            foreach (var sb in b.SubBlocks)
                foreach (var c in sb.Cells)
                {
                    cellAt[c.FormKey] = (b, sb);
                    foreach (var p in c.Persistent) { parentOf[p.FormKey] = c.FormKey; persistent.Add(p.FormKey); }
                    foreach (var p in c.Temporary) parentOf[p.FormKey] = c.FormKey;
                }
        var worldOf = new Dictionary<FormKey, string>();
        foreach (var w in donor.Worldspaces)
            foreach (var r in w.EnumerateMajorRecords()) worldOf[r.FormKey] = w.EditorID ?? w.FormKey.ToString();

        string Name(CopyRecord e) => e.EditorId == null ? e.FormKey.ToString() : $"{e.FormKey} ({GameData.Printable(e.EditorId)})";
        IStarfieldMajorRecordGetter Source(CopyRecord e)
        {
            var fk = e.FormKey;
            if (fk.ModKey == donor.ModKey)
                throw new InvalidOperationException($"{Name(e)} is one of {donorName}'s own new records; an override copy needs it to come from one of its masters");
            if (worldOf.TryGetValue(fk, out var world))
                throw new InvalidOperationException($"{Name(e)} sits in the worldspace {GameData.Printable(world)} in {donorName}; only interior cells and their placed objects can be copied");
            if (!all.TryGetValue(fk, out var r)) throw new InvalidOperationException($"{Name(e)} isn't in {donorName}");
            if (Sig(r) != e.Type) throw new InvalidOperationException($"{fk} is a {Sig(r)} in {donorName}, listed as {GameData.Printable(e.Type)}");
            if ((e.EditorId ?? "") != (r.EditorID ?? ""))
                throw new InvalidOperationException($"{fk} is {GameData.Printable(r.EditorID ?? "(no EditorID)")} in {donorName}, listed as {GameData.Printable(e.EditorId ?? "(no EditorID)")}");
            FormKey? actual = parentOf.TryGetValue(fk, out var p) ? p : null;
            if (e.Parent != actual)
                throw new InvalidOperationException($"{Name(e)} sits under {actual?.ToString() ?? "no parent"} in {donorName}, listed under {e.Parent?.ToString() ?? "none"}");
            return r;
        }

        var sources = list.Select(e => (Entry: e, Record: Source(e))).ToList();
        // Child records go under their parent in the donor's order whatever the list's order (the game checks a topic's
        // lines in their order); top-level records keep the list's order.
        var children = sources.OrderBy(s => donorOrder[s.Entry.FormKey]).ToList();
        var already = mod.EnumerateMajorRecords().Select(r => r.FormKey).ToHashSet();
        var taken = sources.FirstOrDefault(s => already.Contains(s.Entry.FormKey));
        if (taken.Entry != null) throw new InvalidOperationException($"{Name(taken.Entry)} is already in {mod.ModKey.FileName}; copy it before changing it, and only once");

        var quests = new Dictionary<FormKey, Quest>();
        var topics = new Dictionary<FormKey, DialogTopic>();
        var cells = new Dictionary<FormKey, Cell>();
        var copies = new List<IMajorRecordGetter>();
        // Interior cells first: a copy without its placed objects, in the same block and sub-block as in the donor.
        foreach (var (e, r) in sources.Where(s => s.Record is ICellGetter))
        {
            var at = cellAt[e.FormKey];
            var copy = ((ICellGetter)r).DeepCopy();
            copy.Persistent.Clear();
            copy.Temporary.Clear();
            copy.NavigationMeshes.Clear();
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
        foreach (var (e, r) in sources.Where(s => s.Record is not (ICellGetter or IPlacedGetter or IDialogTopicGetter or ISceneGetter or IDialogResponsesGetter)))
        {
            if (r is IQuestGetter q)
            {
                var copy = q.DeepCopy();
                copy.Scenes.Clear();
                copy.DialogTopics.Clear();
                mod.Quests.Add(copy);
                quests[e.FormKey] = copy;
                copies.Add(copy);
            }
            else
            {
                var copy = (IMajorRecord)r.DeepCopy();
                mod.GetTopLevelGroup(r.Registration.GetterType).AddUntyped(copy);
                copies.Add(copy);
            }
        }
        Quest QuestFor(CopyRecord e) => quests.TryGetValue(e.Parent!.Value, out var q) ? q
            : throw new InvalidOperationException($"{Name(e)}: its quest {e.Parent} isn't in the list");
        foreach (var (e, r) in children.Where(s => s.Record is IDialogTopicGetter))
        {
            var d = ((IDialogTopicGetter)r).DeepCopy();
            d.Responses.Clear();
            QuestFor(e).DialogTopics.Add(d);
            topics[e.FormKey] = d;
            copies.Add(d);
        }
        foreach (var (e, r) in children.Where(s => s.Record is ISceneGetter))
        {
            var s = ((ISceneGetter)r).DeepCopy();
            QuestFor(e).Scenes.Add(s);
            copies.Add(s);
        }
        foreach (var (e, r) in children.Where(s => s.Record is IDialogResponsesGetter))
        {
            var i = ((IDialogResponsesGetter)r).DeepCopy();
            if (!topics.TryGetValue(e.Parent!.Value, out var d)) throw new InvalidOperationException($"{Name(e)}: its topic {e.Parent} isn't in the list");
            d.Responses.Add(i);
            copies.Add(i);
        }
        // A listed parent must hold at least one listed child.
        foreach (var e in list.Where(e => e.IsParent))
        {
            var empty = quests.TryGetValue(e.FormKey, out var q) ? q.Scenes.Count + q.DialogTopics.Count == 0
                      : topics.TryGetValue(e.FormKey, out var d) ? d.Responses.Count == 0
                      : cells.TryGetValue(e.FormKey, out var c) ? c.Persistent.Count + c.Temporary.Count == 0
                      : throw new InvalidOperationException($"{Name(e)} is listed as a parent, but only a quest, topic or interior cell can hold copied records");
            if (empty) throw new InvalidOperationException($"{Name(e)} is listed as a parent but holds no listed record");
        }
        // Every link in a copy points at an allowed master or at the mod itself (a quest's links include its listed children's).
        var bad = new List<string>();
        foreach (var r in copies)
            foreach (var l in r.EnumerateFormLinks().Where(l => !l.IsNull).Select(l => l.FormKey).Distinct())
                if (l.ModKey != mod.ModKey && !allowed.Contains(l.ModKey))
                    bad.Add($"{GameData.Printable(r.EditorID ?? r.FormKey.ToString())} points at {l} ({(l.ModKey == donor.ModKey ? $"one of {donorName}'s own records" : $"{l.ModKey.FileName} isn't an allowed master")})");
        if (bad.Count > 0)
            throw new InvalidOperationException($"{bad.Count} links in the copies point outside {string.Join(", ", allowed.Select(m => m.FileName.String))} and {mod.ModKey.FileName}:\n  " + string.Join("\n  ", bad.Distinct()));

        var plan = plans.GetValue(mod, _ => new CopyPlan());
        foreach (var (e, r) in sources)
            plan.Add(new CopiedRecord(e.FormKey, e.Type, e.EditorId, Path.GetFullPath(donorPath), donorMasters,
                r.EnumerateFormLinks().Where(l => !l.IsNull).Select(l => l.FormKey).ToHashSet()));
        foreach (var c in copies) plan.Snapshots[c.FormKey] = WithoutChildren(c);
        return plan;
    }

    // A copy of the record without its child records (a quest's scenes and topics, a topic's lines, a cell's placed
    // objects and navmeshes): they are records of their own, checked on their own, and the builder may add more. The
    // header words of the child groups, which Mutagen keeps on the parent (WriteOptions.ZeroGroupStamps zeroes them),
    // aren't in the record's bytes either.
    static IMajorRecordGetter WithoutChildren(IMajorRecordGetter r)
    {
        var c = (IMajorRecord)r.DeepCopy();
        switch (c)
        {
            case Quest q: q.Scenes.Clear(); q.DialogTopics.Clear(); q.Timestamp = 0; q.Unknown = 0; break;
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
    /// changed one is compared subrecord by subrecord with Mutagen's write. A copied record
    /// whose subrecords all match the donor's keeps the donor's stored bytes (its compression included); one with a
    /// declared change, or with FormIDs renumbered because the plugin lists its masters in another order than the
    /// donor, is rebuilt from the donor's subrecords plus only those from Mutagen's write. The record header (flags,
    /// version-control stamp, form version) is always the donor's, with the FormID as this plugin stores it. Records
    /// the copy didn't touch keep Mutagen's bytes. The file is written once. Returns the summary line.</summary>
    /// <exception cref="InvalidOperationException">A copied record can't be found or mapped, or differs from the
    /// donor's in a way not declared; the message names the record and the subrecord.</exception>
    internal static string Splice(string path, CopyPlan plan, StarfieldMod mod, GameData game)
    {
        var outName = Path.GetFileName(path);
        var now = mod.EnumerateMajorRecords().Where(r => plan.Snapshots.ContainsKey(r.FormKey)).ToDictionary(r => r.FormKey);
        var written = RawPlugin.Read(path);
        var ours = written.ByFormId();
        var writtenMasters = GameData.HeaderMasters(path);
        var ourForms = Forms(path, game);
        var replace = new Dictionary<uint, RawRecord>();
        int verbatim = 0, declaredChanges = 0, renumbered = 0;
        var donorNames = new List<string>();
        foreach (var fromDonor in plan.Copies.Values.GroupBy(c => c.DonorPath, StringComparer.OrdinalIgnoreCase))
        {
            var donorName = Path.GetFileName(fromDonor.Key);
            donorNames.Add(donorName);
            var theirs = RawPlugin.ReadGroups(fromDonor.Key, fromDonor.Select(c => c.Type).ToHashSet()).ByFormId();
            var theirForms = Forms(fromDonor.Key, game);
            foreach (var c in fromDonor)
            {
                var name = $"{c.Type} {c.FormKey}{(c.EditorId == null ? "" : $" ({GameData.Printable(c.EditorId)})")}";
                if (!c.DonorMasters.Contains(c.FormKey.ModKey)) throw new InvalidOperationException($"{name}: {c.FormKey.ModKey.FileName} isn't one of {donorName}'s masters");
                var donorFid = theirForms(c.FormKey)!.Value;
                var ourFid = ourForms(c.FormKey) ?? throw new InvalidOperationException(
                    $"{name}: its master {c.FormKey.ModKey.FileName} isn't in {outName}'s masters ({string.Join(", ", writtenMasters)}); write the plugin with it as a master");
                if (!theirs.TryGetValue(donorFid, out var d))
                    throw new InvalidOperationException($"{name}: {donorName} stores no {c.Type} record at {donorFid:X8}");
                if (!ours.TryGetValue(ourFid, out var o))
                    throw new InvalidOperationException($"{name}: Mutagen's write of {outName} has no record at {ourFid:X8}");
                if (d.Type != o.Type) throw new InvalidOperationException($"{name}: {donorName} stores a {d.Type}, Mutagen wrote a {o.Type}");
                // The donor's stored FormID of each link, and what this plugin stores for it when that differs (null
                // when the link's plugin isn't one of this plugin's masters: the link can't be there unchanged).
                var renumber = new Dictionary<uint, uint?>();
                foreach (var l in c.Links)
                    if (theirForms(l) is uint ld && ourForms(l) is var lw && lw != ld) renumber[ld] = lw;
                var declared = plan.Declared(c.FormKey);
                var ds = d.Subrecords();
                var result = new List<(string Sig, byte[] Data)>();
                var wasRenumbered = false;
                if (now.TryGetValue(c.FormKey, out var current) && Unchanged(current, plan.Snapshots[c.FormKey]))
                {
                    // Unchanged since the copy: the donor's subrecords with their links renumbered. Mutagen's write of the
                    // record isn't used, so how Mutagen writes it (order, -0.0, recomputed counts) doesn't matter.
                    foreach (var (sig, data) in ds)
                    {
                        var r = Renumbered(data, renumber) ?? throw new InvalidOperationException(
                            $"{name}: {GameData.Printable(sig)} links into a master {outName} doesn't list ({string.Join(", ", writtenMasters)}); write the plugin with it as a master");
                        if (!ReferenceEquals(r, data)) wasRenumbered = true;
                        result.Add((sig, r));
                    }
                }
                else
                {
                    if ((d.Flags & ~RawRecord.Compressed) != (o.Flags & ~RawRecord.Compressed))
                        throw new InvalidOperationException($"{name}: record flags are {d.Flags:X8} in {donorName} and {o.Flags:X8} in Mutagen's write; a copy keeps the donor's record flags");
                    var kept = ds.Where(s => !declared.Contains(s.Sig)).ToList();
                    var mine = o.Subrecords();
                    // The undeclared subrecords must be the donor's, in its order: none added, removed or moved.
                    var mineKept = mine.Where(s => !declared.Contains(s.Sig)).ToList();
                    var at = Enumerable.Range(0, Math.Max(kept.Count, mineKept.Count))
                        .FirstOrDefault(i => i >= kept.Count || i >= mineKept.Count || kept[i].Sig != mineKept[i].Sig, -1);
                    if (at >= 0)
                    {
                        string Sig(List<(string Sig, byte[] Data)> l) => at < l.Count ? GameData.Printable(l[at].Sig) : "nothing";
                        throw new InvalidOperationException($"{name}: Mutagen's write has {Sig(mineKept)} where {donorName} has {Sig(kept)} " +
                            $"(undeclared subrecord {at + 1}); declare the subrecord with CopyPlan.Declare if the change is meant");
                    }
                    var k = 0;
                    var seen = new Dictionary<string, int>();
                    foreach (var (sig, data) in mine)
                    {
                        if (declared.Contains(sig)) { result.Add((sig, data)); continue; }
                        var n = seen[sig] = seen.GetValueOrDefault(sig) + 1;
                        // What this plugin must store: the donor's bytes with its links renumbered for this master order.
                        var expect = Renumbered(kept[k++].Data, renumber);
                        if (expect == null || !expect.AsSpan().SequenceEqual(data))
                            throw new InvalidOperationException($"{name}: {GameData.Printable(sig)} #{n} differs from {donorName}'s and isn't declared; " +
                                $"declare it with CopyPlan.Declare({c.FormKey}, \"{GameData.Printable(sig)}\") if the change is meant");
                        result.Add((sig, expect));
                        if (!ReferenceEquals(expect, kept[k - 1].Data)) wasRenumbered = true;
                    }
                }
                var same = result.SequenceEqual(ds, SubrecordEquality.Instance);
                if (same) verbatim++;
                if (wasRenumbered) renumbered++;
                if (!result.Where(s => declared.Contains(s.Sig)).SequenceEqual(ds.Where(s => declared.Contains(s.Sig)), SubrecordEquality.Instance)) declaredChanges++;
                var copy = same ? d : d.WithSubrecords(result);
                var bytes = (byte[])copy.Bytes.Clone();
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), ourFid);
                replace[ourFid] = copy with { FormId = ourFid, Bytes = bytes };
            }
        }
        written.Splice(replace);
        written.Write(path);
        return $"  BuildKit: copied {replace.Count} records from {string.Join(", ", donorNames)}: {verbatim} kept as the donor's stored bytes, " +
               $"{replace.Count - verbatim} rebuilt from its subrecords ({declaredChanges} with declared changes, {renumbered} with FormIDs renumbered for {outName}'s master order)";
    }

    // The FormID a plugin stores for a record, or null when the record's plugin is neither the plugin nor one of its
    // masters: Mutagen's own mapping, which counts full, medium (FD) and light (FE) masters each in their own list,
    // as the game and the Creation Kit do.
    static Func<FormKey, uint?> Forms(string path, GameData game)
    {
        var p = Mutagen.Bethesda.Plugins.Masters.SeparatedMasterPackage.Factory(GameRelease.Starfield, new ModPath(path), game.MasterStyles);
        return k => p.TryLookupModKey(k.ModKey, true, out var style, out var index) ? FormID.Factory(style, index, k.ID).Raw : null;
    }

    // True when the record is as Override copied it (Mutagen's own deep equality; child records left out).
    static bool Unchanged(IMajorRecordGetter now, IMajorRecordGetter snapshot) => WithoutChildren(now).Equals(snapshot);

    // The subrecord data with every 4 bytes that hold the donor's stored FormID of a link in renumber replaced by this
    // plugin's (read from the donor's bytes, at every offset); null when it holds a link whose master this plugin
    // lacks. The same array when nothing is renumbered. Four bytes of other data that happen to equal such a FormID
    // are treated as the link too. In a changed copy the result is compared with Mutagen's write, so such a match
    // stops the build and a change can't pass as a renumbering; an unchanged copy isn't compared, so there it would be
    // renumbered as well (only when the plugin lists that master at another place than the donor does).
    static byte[]? Renumbered(byte[] a, Dictionary<uint, uint?> renumber)
    {
        if (renumber.Count == 0) return a;
        byte[]? r = null;
        for (var s = 0; s + 4 <= a.Length; s++)
            if (renumber.TryGetValue(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(a.AsSpan(s)), out var to))
            {
                if (to is not uint t) return null;
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian((r ??= (byte[])a.Clone()).AsSpan(s), t);
            }
        return r ?? a;
    }

    sealed class SubrecordEquality : IEqualityComparer<(string Sig, byte[] Data)>
    {
        public static readonly SubrecordEquality Instance = new();
        public bool Equals((string Sig, byte[] Data) x, (string Sig, byte[] Data) y) => x.Sig == y.Sig && x.Data.AsSpan().SequenceEqual(y.Data);
        public int GetHashCode((string Sig, byte[] Data) x) => x.Sig.GetHashCode();
    }
}

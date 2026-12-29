// Stable FormIDs between builds, kept in an ids.lock.json file committed next to the builder.
// The lock file maps every own record's EditorID to its FormID (hex). Locked records get their locked ID back, new
// records keep the ID Mutagen gave them when it's free (otherwise the next free ID) and are added to the lock. The
// build stops if a locked record disappears (another plugin or a save may still link to it), if two records share an
// EditorID, or if an own record has none. Call it after every record exists and before writing.
// The FormID of a record that was given up stays in the file as "retired:801": "<the EditorID it had>", and no record
// gets it again: in a save that still has the old record, the new one would take its place.
using System.Text;
using System.Text.Json;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public sealed record IdLockResult(int Locked, int Added, int Moved, string LockPath)
{
    /// <summary>True when there was no lock file at <see cref="LockPath"/>, so this build started one.</summary>
    public bool NewFile { get; init; }

    public override string ToString() => $"ID lock: {Locked} records, {Added} new, {Moved} moved back to their locked IDs ({(NewFile ? $"a new file: there was none at {Path.GetFullPath(LockPath)}" : LockPath)})";
}

public static class IdLock
{
    /// <summary>How the name of an entry for a retired FormID starts in the lock file: <c>"retired:801": "MM_Old"</c>. No
    /// record gets that FormID again. In every other entry the name is a live record's EditorID.</summary>
    public const string Retired = "retired:";

    /// <summary>What the lock file holds: the FormID of each live record, and the retired FormIDs with the name each had.</summary>
    sealed record Content(Dictionary<string, uint> Live, SortedDictionary<uint, string> Retired);

    /// <summary>What was given up in the lock files that a plugin has had so far.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StarfieldMod, SortedDictionary<uint, string>> GivenUp = [];

    /// <summary>update = false only checks: it throws if the build would add or move anything, and writes nothing. On a build server use
    /// <see cref="ApplyCommitted"/>, which moves records.</summary>
    public static IdLockResult Apply(StarfieldMod mod, string lockPath, bool update = true) => ApplyAndRetire(mod, lockPath, [], update);

    /// <summary>For a build server such as GitHub Actions, where a changed lock file is lost when the build ends: gives every record its FormID
    /// from the lock file, and never writes the file. It throws, before it changes the plugin, when the file is missing or has no FormID for
    /// a record.</summary>
    /// <exception cref="FileNotFoundException">There is no file at <paramref name="lockPath"/>.</exception>
    public static IdLockResult ApplyCommitted(StarfieldMod mod, string lockPath)
    {
        if (!File.Exists(lockPath))
            throw new FileNotFoundException($"there is no ID lock at {Path.GetFullPath(lockPath)}. Fix: correct the path, or build once on your own PC with IdLock.Apply and commit the file that it writes", lockPath);
        return ApplyAndRetire(mod, lockPath, [], committed: true);
    }

    /// <summary>As <see cref="Apply"/>, and first retires the FormIDs of the names in retire: no record gets them again, not even one with the
    /// same name. The file is written once, at the end, so it stays as it was when this throws.</summary>
    internal static IdLockResult ApplyAndRetire(StarfieldMod mod, string lockPath, IReadOnlyCollection<string> retire, bool update = true, bool committed = false)
    {
        var newFile = !File.Exists(lockPath);
        var (first, last) = Plugin.IdRange(Plugin.StyleOf(mod));
        var own = mod.EnumerateMajorRecords().Where(r => r.FormKey.ModKey == mod.ModKey).ToList();
        var noEdid = own.Where(r => string.IsNullOrEmpty(r.EditorID)).Select(r => r.FormKey.ToString()).ToList();
        if (noEdid.Count > 0) throw new Exception($"records without EditorID can't be locked: {string.Join(", ", noEdid)}");
        var dupEdids = own.GroupBy(r => r.EditorID!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => P(g.Key)).ToList();
        if (dupEdids.Count > 0) throw new Exception($"duplicate EditorIDs: {string.Join(", ", dupEdids)}");

        var file = Read(lockPath);
        var locked = file.Live;
        foreach (var name in retire)
            if (locked.Remove(name, out var id)) file.Retired[id] = name;
        // A quest or ship file's Build has a lock file of its own. What was given up there is given up in a second file too, under the FormID
        // that the second file has for it.
        var made = own.Select(r => r.EditorID!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var givenUp = GivenUp.GetOrCreateValue(mod);
        foreach (var (id, name) in givenUp)
            if (!made.Contains(name) && locked.Remove(name, out var here)) file.Retired[here] = name;
            else if (!locked.ContainsValue(id)) file.Retired.TryAdd(id, name);
        foreach (var (id, name) in file.Retired) givenUp.TryAdd(id, name);
        var gone = locked.Keys.Where(k => !made.Contains(k)).ToList();
        if (gone.Count > 0) throw new Exception($"locked records in {lockPath} are missing from the build: {string.Join(", ", gone.Select(P))}. Fix: make them again under their old names, or give up their FormIDs for good (README, \"FormIDs that were given up\")");
        var taken = locked.Values.ToHashSet();
        if (taken.Count != locked.Count) throw new Exception($"{lockPath} gives two records the same FormID. Fix: put back your last good copy");
        var both = locked.Where(kv => file.Retired.ContainsKey(kv.Value)).Select(kv => $"{P(kv.Key)}={kv.Value:X}").ToList();
        if (both.Count > 0) throw new Exception($"{lockPath} gives records a FormID that it also lists as retired: {string.Join(", ", both)}. Fix: put back your last good copy");
        var outside = locked.Where(kv => kv.Value < first || kv.Value > last).Select(kv => $"{P(kv.Key)}={kv.Value:X}").ToList();
        if (outside.Count > 0) throw new Exception($"locked IDs outside {first:X}-{last:X} in {lockPath}: {string.Join(", ", outside)}. Fix: put back your last good copy, or the plugin style it was made with");
        var retiredOutside = file.Retired.Where(kv => kv.Key < first || kv.Key > last).Select(kv => $"{Retired}{kv.Key:X} ({P(kv.Value)})").ToList();
        if (retiredOutside.Count > 0) throw new Exception($"retired IDs outside {first:X}-{last:X} in {lockPath}: {string.Join(", ", retiredOutside)}. Fix: write the number as the lock file had it for the live record, such as {Retired}{first + 1:X}");
        taken.UnionWith(file.Retired.Keys);
        var unlocked = own.Where(r => !locked.ContainsKey(r.EditorID!)).Select(r => P(r.EditorID!)).ToList();
        if (committed && unlocked.Count > 0)
            throw new Exception($"{lockPath} has no FormID for {unlocked.Count} of the build's {own.Count} records ({string.Join(", ", unlocked.Take(10))}{(unlocked.Count > 10 ? ", ..." : "")}). Fix: build once on your own PC with IdLock.Apply and commit the file");

        var target = new Dictionary<FormKey, uint>();
        uint free = first;
        var added = 0;
        // A new record keeps the ID Mutagen gave it when no locked record owns that ID (the first run locks every ID as is).
        foreach (var r in own.Where(r => !locked.ContainsKey(r.EditorID!)).OrderBy(r => r.FormKey.ID))
            if (r.FormKey.ID >= first && r.FormKey.ID <= last && taken.Add(r.FormKey.ID))
            {
                locked[r.EditorID!] = r.FormKey.ID;
                added++;
            }
        foreach (var r in own.OrderBy(r => r.FormKey.ID))
        {
            if (!locked.TryGetValue(r.EditorID!, out var id))
            {
                while (taken.Contains(free)) free++;
                if (free > last) throw new Exception($"this plugin has room for {last - first + 1} records, and the build has {own.Count}{(file.Retired.Count > 0 ? $" (FormIDs given up: {file.Retired.Count})" : "")}. Fix: put some of them in a second plugin; each ship of a ship file is 4 records");
                id = free;
                taken.Add(id);
                locked[r.EditorID!] = id;
                added++;
            }
            target[r.FormKey] = id;
        }
        var moves = own.Where(r => target[r.FormKey] != r.FormKey.ID).ToList();
        if (!update)
        {
            if (added > 0 || moves.Count > 0)
                throw new Exception($"{lockPath}: the build would add {added} and move {moves.Count} records ({string.Join(", ", moves.Select(m => P(m.EditorID!)).Take(10))})");
            return new IdLockResult(locked.Count, 0, 0, lockPath);
        }
        if (moves.Count > 0)
        {
            var remap = moves.ToDictionary(r => r.FormKey, r => new FormKey(mod.ModKey, target[r.FormKey]));
            // Records inside another record or a cell block (a quest's topics and scenes, a topic's responses, cells
            // and their references) are replaced in their parent's list, children first, so a moved parent's copy
            // carries its moved children.
            var original = new HashSet<object>(own, ReferenceEqualityComparer.Instance);
            var nested = new HashSet<object>(ReferenceEqualityComparer.Instance);
            MoveChildren(mod.Cells, remap, original, nested);   // interior cells live in blocks, not a plain group
            // Every record, overrides too: an own reference can sit in an override of a vanilla cell or worldspace.
            foreach (var r in mod.EnumerateMajorRecords().ToList()) MoveChildren(r, remap, original, nested);
            var topMoves = moves.Where(r => !nested.Contains(r)).ToList();
            // Remove each original from the group its copy goes into. mod.Remove(key, type) found nothing for a
            // subtype that shares a group (a WeaponModification in the OMOD group), so the original stayed (row 18).
            // IGroup has no untyped Remove; the group's own Remove(FormKey) (IGroup<T>) is called by reflection. Every
            // group's Remove is looked up before any original is removed, so a missing one stops before that. A throw
            // here leaves the plugin half moved (nested records are already replaced): don't write it.
            var copies = topMoves.Select(r =>
            {
                var group = mod.GetTopLevelGroup(r.Registration.GetterType);
                var remove = group.GetType().GetMethod("Remove", [typeof(FormKey)])
                    ?? throw new Exception($"{P(r.EditorID!)}: can't move {r.FormKey} to its locked ID (its group has no Remove)");
                return (r, Copy: (IMajorRecord)r.Duplicate(remap[r.FormKey]), group, remove);
            }).ToList();
            foreach (var (r, _, group, remove) in copies)
            {
                remove.Invoke(group, [r.FormKey]);
                if (group.ContainsKey(r.FormKey)) throw new Exception($"{P(r.EditorID!)}: can't move {r.FormKey} to its locked ID (the original stays in its group)");
            }
            foreach (var (_, copy, group, _) in copies) group.AddUntyped(copy);
            mod.RemapLinks(remap);
            foreach (var a in mod.ArmorAddons) RecordCopy.RemapBones(a, remap);   // Mutagen leaves these links out
            RecordCopy.PlanFor(mod)?.Moved(remap);   // records copied with RecordCopy.AsNew
            ShipMark.Moved(mod, remap);
        }
        if (taken.Count > 0 && mod.ModHeader.Stats.NextFormID <= taken.Max()) mod.ModHeader.Stats.NextFormID = taken.Max() + 1;
        if (!committed) WriteLock(lockPath, file);
        return new IdLockResult(locked.Count, added, moves.Count, lockPath) { NewFile = newFile };
    }

    static void WriteLock(string lockPath, Content file)
    {
        var ordered = file.Live.OrderBy(kv => kv.Value).Select(kv => KeyValuePair.Create(kv.Key, kv.Value.ToString("X3")))
            .Concat(file.Retired.Select(kv => KeyValuePair.Create($"{Retired}{kv.Key:X3}", kv.Value))).ToDictionary();
        var json = JsonSerializer.Serialize(ordered, new JsonSerializerOptions { WriteIndented = true }) + "\n";
        if (!File.Exists(lockPath) || File.ReadAllText(lockPath) != json) Replace(lockPath, Encoding.UTF8.GetBytes(json));
    }

    /// <summary>Writes the lock file beside its place first, so that a write that fails (a full disk) leaves the old one whole. That file has a
    /// random name and is always a new one, so no file or link that is there already is written to.</summary>
    internal static void Replace(string lockPath, byte[] content)
    {
        var temp = $"{lockPath}.{Path.GetRandomFileName()}.tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew)) file.Write(content);
            PluginWriter.WhenFree(() => File.Move(temp, lockPath, true));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(temp)) File.Delete(temp);
            throw new IOException($"the ID lock {lockPath} couldn't be written: {e.Message.TrimEnd('.')}. Fix: if the file or its folder is read-only, make it writable; if another program has the file open, close that program. Then build again", e);
        }
    }

    /// <summary>The names of live records in the lock file that <paramref name="mod"/> has no record for (none without a lock file).</summary>
    internal static List<string> Removed(StarfieldMod mod, string lockPath)
    {
        var made = mod.EnumerateMajorRecords().Select(r => r.EditorID).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Read(lockPath).Live.Keys.Where(k => !made.Contains(k)).ToList();
    }

    static string P(string s) => GameData.Printable(s);

    /// <summary>Reads the lock file: a JSON object of EditorID to hex FormID, and of <see cref="Retired"/> + hex FormID to the EditorID
    /// it had. A file that is empty, cut short, not an object or holding a FormID that isn't a hex number is refused with a message
    /// that names the file. No file = no entries.</summary>
    static Content Read(string lockPath)
    {
        var file = new Content(new(StringComparer.OrdinalIgnoreCase), []);
        if (!File.Exists(lockPath)) return file;
        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(lockPath))
                ?? throw new InvalidDataException("it holds null, not an object");
            // EditorIDs are matched without regard to case, so two keys that differ only in case would be merged.
            var twin = raw.Keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (twin != null)
                throw new InvalidDataException($"the keys {string.Join(" and ", twin.Select(k => $"\"{GameData.Printable(k)}\""))} differ only in case");
            foreach (var (key, value) in raw)
                if (key.StartsWith(Retired, StringComparison.OrdinalIgnoreCase)) file.Retired[ParseId(key, key[Retired.Length..])] = value ?? "";
                else file.Live[key] = ParseId(key, value);
            return file;
        }
        catch (Exception e) when (e is JsonException or FormatException or OverflowException or ArgumentException or InvalidDataException or NotSupportedException)
        {
            throw new InvalidDataException($"{lockPath} is not a valid ID lock file (a JSON object of EditorID to hex ID): {GameData.Printable(e.Message.TrimEnd('.'))}. Fix: put back your last good copy", e);
        }
    }

    /// <summary>One lock entry's hex ID; a value that is missing or isn't a hex number is refused with its key.</summary>
    static uint ParseId(string key, string? value)
    {
        if (value == null) throw new InvalidDataException($"\"{P(key)}\" has no ID");
        try { return Convert.ToUInt32(value, 16); }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
        {
            throw new InvalidDataException($"\"{P(key)}\" has the ID \"{P(value)}\", which is not a hex number of up to 8 digits", e);
        }
    }

    /// <summary>Replaces every original record in <paramref name="parent"/>'s lists of records (and theirs, deepest
    /// first) that <paramref name="remap"/> moves with a copy under its new FormKey, and notes each one found as
    /// nested.</summary>
    static void MoveChildren(object parent, Dictionary<FormKey, FormKey> remap, HashSet<object> original, HashSet<object> nested)
    {
        foreach (var p in parent.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0) continue;
            // A single record held in a property (a cell's landscape, a worldspace's top cell).
            if (typeof(IMajorRecordGetter).IsAssignableFrom(p.PropertyType))
            {
                if (p.CanWrite && p.GetValue(parent) is IMajorRecord one && original.Contains(one))
                {
                    nested.Add(one);
                    MoveChildren(one, remap, original, nested);
                    if (remap.TryGetValue(one.FormKey, out var oneTo)) p.SetValue(parent, one.Duplicate(oneTo));
                }
                continue;
            }
            if (!p.PropertyType.IsGenericType) continue;
            var item = p.PropertyType.GetGenericArguments();
            // Lists of records, and the cell blocks and sub-blocks (not records) that hold cells.
            if (item.Length != 1 || !(typeof(IMajorRecordGetter).IsAssignableFrom(item[0]) || item[0].Name.EndsWith("Block"))) continue;
            if (p.GetValue(parent) is not System.Collections.IList list) continue;
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] is { } block && block is not IMajorRecordGetter) { MoveChildren(block, remap, original, nested); continue; }
                if (list[i] is not IMajorRecord child || !original.Contains(child)) continue;
                nested.Add(child);
                MoveChildren(child, remap, original, nested);
                if (remap.TryGetValue(child.FormKey, out var to)) list[i] = child.Duplicate(to);
            }
        }
    }
}

/// <summary>The ID lock during a <c>build</c> command: <c>using</c> puts the file back as it was, unless the plugin was <see cref="Written"/>.</summary>
internal sealed class IdLockGuard : IDisposable
{
    readonly string lockPath;
    readonly byte[]? before;

    public bool Written { private get; set; }

    /// <exception cref="IOException">There is no lock file, but the plugin of an earlier build is there.</exception>
    public IdLockGuard(string lockPath, string plugin)
    {
        this.lockPath = lockPath;
        before = File.Exists(lockPath) ? File.ReadAllBytes(lockPath) : null;
        if (before == null && File.Exists(plugin))
            throw new IOException($"{Path.GetFullPath(plugin)} is there from an earlier build, but its ID lock wasn't found: there is no {lockPath}. With a new one, records could get other FormIDs, and saves would lose them. " +
                "Fix: put the ID lock back there (for ship files: or give the ship file that it lies beside too). If nobody has played with that plugin, delete it and build again");
    }

    public void Dispose()
    {
        if (Written) return;
        // The command says why the build stopped: a problem here must not take the place of that.
        try
        {
            if (before == null) PluginWriter.WhenFree(() => File.Delete(lockPath));
            else if (!File.ReadAllBytes(lockPath).AsSpan().SequenceEqual(before)) IdLock.Replace(lockPath, before);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"  BuildKit: the ID lock {lockPath} couldn't be put back as it was ({e.GetBaseException().Message}). It has the FormIDs of this build; build again to put the plugin in place");
        }
    }
}

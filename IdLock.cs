// Stable FormIDs between builds, kept in an ids.lock.json file committed next to the builder.
// The lock file maps every own record's EditorID to its FormID (hex). Locked records get their locked ID back, new
// records keep the ID Mutagen gave them when it's free (otherwise the next free ID) and are added to the lock. The
// build stops if a locked record disappears (another plugin or a save may still link to it), if two records share an
// EditorID, or if an own record has none. Call it after every record exists and before writing.
using System.Text.Json;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public sealed record IdLockResult(int Locked, int Added, int Moved, string LockPath)
{
    public override string ToString() => $"ID lock: {Locked} records, {Added} new, {Moved} moved back to their locked IDs ({LockPath})";
}

public static class IdLock
{
    /// <summary>update = false only checks: it throws if the build would add or move anything, and writes nothing.</summary>
    public static IdLockResult Apply(StarfieldMod mod, string lockPath, bool update = true)
    {
        var (first, last) = Plugin.IdRange(Plugin.StyleOf(mod));
        var own = mod.EnumerateMajorRecords().Where(r => r.FormKey.ModKey == mod.ModKey).ToList();
        var noEdid = own.Where(r => string.IsNullOrEmpty(r.EditorID)).Select(r => r.FormKey.ToString()).ToList();
        if (noEdid.Count > 0) throw new Exception($"records without EditorID can't be locked: {string.Join(", ", noEdid)}");
        var dupEdids = own.GroupBy(r => r.EditorID!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => P(g.Key)).ToList();
        if (dupEdids.Count > 0) throw new Exception($"duplicate EditorIDs: {string.Join(", ", dupEdids)}");

        var locked = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(lockPath))
            foreach (var kv in ReadLock(lockPath))
                locked[kv.Key] = kv.Value;
        var gone = locked.Keys.Where(k => !own.Any(r => string.Equals(r.EditorID, k, StringComparison.OrdinalIgnoreCase))).ToList();
        if (gone.Count > 0) throw new Exception($"locked records in {lockPath} are missing from the build: {string.Join(", ", gone.Select(P))}");
        var taken = locked.Values.ToHashSet();
        if (taken.Count != locked.Count) throw new Exception($"{lockPath} gives two records the same FormID");
        var outside = locked.Where(kv => kv.Value < first || kv.Value > last).Select(kv => $"{P(kv.Key)}={kv.Value:X}").ToList();
        if (outside.Count > 0) throw new Exception($"locked IDs outside {first:X}-{last:X} in {lockPath}: {string.Join(", ", outside)}");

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
                if (free > last) throw new Exception($"no free FormIDs left in {first:X}-{last:X}");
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
        }
        if (taken.Count > 0 && mod.ModHeader.Stats.NextFormID <= taken.Max()) mod.ModHeader.Stats.NextFormID = taken.Max() + 1;
        WriteLock(lockPath, locked);
        return new IdLockResult(locked.Count, added, moves.Count, lockPath);
    }

    static void WriteLock(string lockPath, IEnumerable<KeyValuePair<string, uint>> locked)
    {
        var ordered = locked.OrderBy(kv => kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value.ToString("X3"));
        var json = JsonSerializer.Serialize(ordered, new JsonSerializerOptions { WriteIndented = true }) + "\n";
        if (!File.Exists(lockPath) || File.ReadAllText(lockPath) != json) File.WriteAllText(lockPath, json);
    }

    /// <summary>The names in the lock file that <paramref name="mod"/> has no record for (none without a lock file).</summary>
    internal static List<string> Removed(StarfieldMod mod, string lockPath)
    {
        if (!File.Exists(lockPath)) return [];
        var made = mod.EnumerateMajorRecords().Select(r => r.EditorID).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return ReadLock(lockPath).Select(kv => kv.Key).Where(k => !made.Contains(k)).ToList();
    }

    /// <summary>Takes <paramref name="names"/> out of the lock file, so their FormIDs are free again.</summary>
    internal static void Forget(string lockPath, IReadOnlyCollection<string> names)
    {
        if (names.Count > 0) WriteLock(lockPath, ReadLock(lockPath).Where(kv => !names.Contains(kv.Key)));
    }

    static string P(string s) => GameData.Printable(s);

    /// <summary>Reads the lock file: a JSON object of EditorID to hex FormID. A file that is empty, cut short, not an
    /// object or holding a value that isn't a hex number is refused with a message that names the file.</summary>
    static List<KeyValuePair<string, uint>> ReadLock(string lockPath)
    {
        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(lockPath))
                ?? throw new InvalidDataException("it holds null, not an object");
            // EditorIDs are matched without regard to case, so two keys that differ only in case would be merged.
            var twin = raw.Keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (twin != null)
                throw new InvalidDataException($"the keys {string.Join(" and ", twin.Select(k => $"\"{GameData.Printable(k)}\""))} differ only in case");
            return raw.Select(kv => new KeyValuePair<string, uint>(kv.Key, ParseId(kv.Key, kv.Value))).ToList();
        }
        catch (Exception e) when (e is JsonException or FormatException or OverflowException or ArgumentException or InvalidDataException or NotSupportedException)
        {
            throw new InvalidDataException($"{lockPath} is not a valid ID lock file (a JSON object of EditorID to hex ID): {GameData.Printable(e.Message)}", e);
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

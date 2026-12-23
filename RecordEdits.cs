// A changed copy of a record that Mutagen writes otherwise than the donor stores it (a package's data inputs sorted by
// index, a quest's next alias ID counted again, a field Mutagen doesn't know). Comparing the donor's bytes with Mutagen's
// write can't tell such a difference from the builder's change, so RecordCopy.Splice also has Mutagen write the copy as
// it was before the change. Where the two writes agree, the donor's subrecords stay; where they differ, the subrecord
// must be declared, and the change is put at the same place among the donor's. A place among subrecords Mutagen moved can
// belong to another part of the record, so the finished record is read back and must equal the copy in memory.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace BuildKit;

public static partial class RecordCopy
{
    // Whether the undeclared subrecords of Mutagen's write are those of from, in its order, none added, removed or moved:
    // null, or what is wrong (fromName is what the message calls from when it isn't the donor's). A null in from is a link whose master the plugin lacks, which no write can equal.
    static string? Undeclared(List<(string Sig, byte[]? Data)> from, List<(string Sig, byte[] Data)> write, IReadOnlySet<string> declared, string donorName, FormKey key, string? fromName = null)
    {
        var a = from.Where(s => !declared.Contains(s.Sig)).ToList();
        var b = write.Where(s => !declared.Contains(s.Sig)).ToList();
        var at = Enumerable.Range(0, Math.Max(a.Count, b.Count)).FirstOrDefault(i => i >= a.Count || i >= b.Count || a[i].Sig != b[i].Sig, -1);
        if (at >= 0)
        {
            if (at < a.Count && a[at].Sig is var lost && write.All(s => s.Sig != lost))
                return $"Mutagen's write has no {GameData.Printable(lost)}, which {donorName} has. If you took it out of the copy, declare it with CopyPlan.Declare({key}, \"{GameData.Printable(lost)}\")";
            return $"Mutagen's write has {(at < b.Count ? GameData.Printable(b[at].Sig) : "nothing")} where {fromName ?? donorName} has {(at < a.Count ? GameData.Printable(a[at].Sig) : "nothing")} " +
                $"(undeclared subrecord {at + 1}); declare the subrecord with CopyPlan.Declare if the change is meant";
        }
        for (var i = 0; i < a.Count; i++)
            if (a[i].Data is not { } data || !data.AsSpan().SequenceEqual(b[i].Data))
                return $"{GameData.Printable(a[i].Sig)} #{a.Take(i + 1).Count(s => s.Sig == a[i].Sig)} differs from {donorName}'s and isn't declared; " +
                    $"declare it with CopyPlan.Declare({key}, \"{GameData.Printable(a[i].Sig)}\") if the change is meant";
        return null;
    }

    // The builder's changes: the subrecords Start to End (not included) of the donor's give way to From to To of Mutagen's
    // write of the changed copy. before is its write of the unchanged one, and its undeclared subrecords are the same as
    // after's. The edits are null when one falls among subrecords that before has in another order than the donor, or takes
    // the place of subrecords with one between them that Mutagen can't write.
    // Rewritten holds the subrecord types from the first difference between donor and before to the last.
    static (List<(int Start, int End, int From, int To)>? Edits, List<string> Rewritten) Edits(List<(string Sig, byte[]? Data)> donor,
        List<(string Sig, byte[] Data)> before, List<(string Sig, byte[] Data)> after, IReadOnlySet<string> declared)
    {
        static bool Same((string Sig, byte[]? Data) x, (string Sig, byte[] Data) y) => x.Sig == y.Sig && x.Data != null && x.Data.AsSpan().SequenceEqual(y.Data);
        int front = 0, back = 0, shorter = Math.Min(donor.Count, before.Count);
        while (front < shorter && Same(donor[front], before[front])) front++;
        while (back < shorter - front && Same(donor[^(back + 1)], before[^(back + 1)])) back++;
        var rewritten = donor.Take(donor.Count - back).Skip(front).Select(s => s.Sig).Concat(before.Take(before.Count - back).Skip(front).Select(s => s.Sig)).Distinct().ToList();
        // The place among the donor's of each of before's, when before only lacks the types Mutagen can't write.
        var types = before.Select(s => s.Sig).ToHashSet();
        var places = Enumerable.Range(0, donor.Count).Where(i => types.Contains(donor[i].Sig)).ToList();
        var aligned = places.Select(i => donor[i].Sig).SequenceEqual(before.Select(s => s.Sig));
        var edits = new List<(int, int, int, int)>();
        for (int b = 0, a = 0; ; b++, a++)
        {
            // The declared subrecords up to the next undeclared one, without those that are the same at either end.
            int start = b, from = a;
            while (b < before.Count && declared.Contains(before[b].Sig)) b++;
            while (a < after.Count && declared.Contains(after[a].Sig)) a++;
            int end = b, to = a;
            while (start < end && from < to && Same(before[start], after[from])) { start++; from++; }
            while (start < end && from < to && Same(before[end - 1], after[to - 1])) { end--; to--; }
            if (start < end || from < to)
            {
                int at;
                if (aligned && (start == end || places[end - 1] - places[start] == end - 1 - start)) at = start < end ? places[start] : start == 0 ? 0 : places[start - 1] + 1;
                else if (end <= front) at = start;
                else if (start >= before.Count - back) at = start + donor.Count - before.Count;
                else return (null, rewritten);
                // The one added field known to belong after some that Mutagen can't write: an NPC's combat package list.
                if (start == end && after[from].Sig == "ECOR") while (at < donor.Count && donor[at].Sig is "OCOR" or "GWOR") at++;
                edits.Add((at, at + end - start, from, to));
            }
            if (b == before.Count) return (edits, rewritten);
        }
    }

    // Mutagen's write of every copy as it was before the builder's changes, by stored FormID: a plugin of only the
    // copies, in memory, with the finished plugin's masters in its order, so the FormIDs are stored alike.
    static Dictionary<uint, RawRecord> WrittenBeforeChanges(CopyPlan plan, StarfieldMod mod,
        IEnumerable<string> masters, BinaryWriteParameters parameters)
    {
        var before = new StarfieldMod(mod.ModKey, StarfieldRelease.Starfield);
        before.ModHeader.Flags = mod.ModHeader.Flags;
        var order = masters.Select(m => ModKey.FromFileName(m)).ToList();
        foreach (var m in order) before.ModHeader.MasterReferences.Add(new MasterReference { Master = m });
        // Parents for the child records, with FormIDs no copy has.
        FormKey Free() { FormKey k; do k = before.GetNextFormKey(); while (plan.Snapshots.ContainsKey(k)); return k; }
        var quest = new Quest(Free(), StarfieldRelease.Starfield);
        var topic = new DialogTopic(Free(), StarfieldRelease.Starfield);
        var cell = new Cell(Free(), StarfieldRelease.Starfield);
        quest.DialogTopics.Add(topic);
        before.Quests.Add(quest);
        var cells = new ExtendedList<Cell> { cell };
        before.Cells.Add(new CellBlock
        {
            GroupType = GroupTypeEnum.InteriorCellBlock,
            SubBlocks = new ExtendedList<CellSubBlock> { new CellSubBlock { GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = cells } },
        });
        // A link into a master the finished plugin doesn't need is one the builder took out. It can't be written, so it
        // points at a record nothing else links to, and counts as changed.
        var gone = new Lazy<FormKey>(() =>
        {
            var own = mod.EnumerateMajorRecords().Select(r => r.FormKey).ToHashSet();
            FormKey k; do k = Free(); while (own.Contains(k)); return k;
        });
        foreach (var snapshot in plan.Snapshots.Values)
        {
            var r = snapshot;
            var taken = Links(r, snapCount: true).Where(k => k.ModKey != mod.ModKey && !order.Contains(k.ModKey)).Distinct().ToDictionary(k => k, _ => gone.Value);
            var compressed = (r.MajorRecordFlagsRaw & (int)RawRecord.Compressed) != 0;
            if (taken.Count > 0 || compressed) r = r.DeepCopy();
            if (taken.Count > 0) Remap((IMajorRecord)r, taken);
            // Mutagen 0.55.0 closes the stream it writes to after a compressed record. Only the subrecords are used here.
            if (compressed) ((IMajorRecord)r).MajorRecordFlagsRaw &= ~(int)RawRecord.Compressed;
            switch (r)
            {
                case Scene s: quest.Scenes.Add(s); break;
                case DialogTopic d: quest.DialogTopics.Add(d); break;
                case DialogBranch b: quest.DialogBranches.Add(b); break;
                case DialogResponses i: topic.Responses.Add(i); break;
                case Cell c: cells.Add(c); break;
                case IPlaced p: cell.Temporary.Add(p); break;
                default: before.GetTopLevelGroup(r.Registration.GetterType).AddUntyped((IMajorRecord)r); break;
            }
        }
        using var file = new MemoryStream();
        before.WriteToBinary(file, parameters with
        {
            MastersListContent = MastersListContentOption.NoCheck,
            MastersListOrdering = new MastersListOrderingByLoadOrder(order),
        });
        return RawPlugin.Read(file.ToArray(), $"{mod.ModKey.FileName} before the changes").ByFormId();
    }
}

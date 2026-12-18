// Two record fixes every Creation Kit plugin has and a plain Mutagen record lacks (0.54.4 and 0.55.0):
// - a quest made with AddNew has null condition and alias lists, so Mutagen writes no NEXT and no ANAM (the Creation
//   Kit always writes both). Quests.New gives empty lists instead.
// - a dialogue topic whose SubtypeName (SNAM) was never set is written with a blank SNAM; vanilla topics carry the
//   four-letter code that matches their Subtype. DialogTopics.FixSubtypeNames fills it, and PluginWriter.Write calls
//   it for you (WriteOptions.FixDialogSubtypes).
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace BuildKit;

public static partial class Quests
{
    /// <summary>A new quest with empty (not null) UnusedConditions and Aliases, so Mutagen writes NEXT and ANAM as
    /// the Creation Kit does. Flags, stages and aliases are left to the caller.</summary>
    public static Quest New(StarfieldMod mod, string editorId, FormKey? key = null, ushort? formVersion = Plugin.CkFormVersion)
    {
        var q = key is { } k ? new Quest(k, StarfieldRelease.Starfield) { EditorID = editorId } : mod.Quests.AddNew(editorId);
        if (key != null) mod.Quests.Add(q);
        if (formVersion is { } fv) q.FormVersion = fv;
        q.UnusedConditions = new ExtendedList<Condition>();
        q.Aliases = new ExtendedList<AQuestAlias>();
        return q;
    }
}

public static class DialogTopics
{
    /// <summary>Sets SubtypeName (SNAM) from Subtype on every dialogue topic in the plugin whose SNAM is blank.
    /// Topics that already have one, and topics copied with RecordCopy.Override (a copy stays the donor's), are left
    /// alone. Returns (fixed, unmatched): unmatched counts blank topics whose
    /// Subtype has no SNAM code of the same name (Mutagen 0.54.4 and 0.55.0: CustomCommand and ShootBow), or is a number
    /// Mutagen doesn't name; they stay blank.</summary>
    public static (int Fixed, int Unmatched) FixSubtypeNames(StarfieldMod mod)
    {
        int fixedCount = 0, unmatched = 0;
        var copies = RecordCopy.PlanFor(mod)?.Copies;
        foreach (var topic in mod.EnumerateMajorRecords<DialogTopic>().Where(t => t.SubtypeName == 0 && copies?.ContainsKey(t.FormKey) != true))
        {
            // Only a named Subtype that parses to a named SNAM code counts: Enum.TryParse also accepts a bare number,
            // and a Subtype Mutagen doesn't name prints as one (12345), which would have been written as a code
            // that means nothing.
            if (Enum.IsDefined(topic.Subtype)
                && Enum.TryParse<DialogTopic.SubtypeNameEnum>(topic.Subtype.ToString(), out var name)
                && Enum.IsDefined(name))
            {
                topic.SubtypeName = name;
                fixedCount++;
            }
            else unmatched++;
        }
        return (fixedCount, unmatched);
    }
}

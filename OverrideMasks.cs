// Keeps a quest's dialogue conditions when a builder makes a quest override (2026-12-14, Mutagen 0.55.0).
//
// Mutagen 0.55.0 (#726) started applying its Starfield "override masks" in GetOrAddAsOverride. The quest mask
// (ModContextExt.QuestCopyMask) leaves out DialogConditions, the quest's own CTDA list, so an override of a vanilla
// quest that has dialogue conditions silently loses them (Mutagen 0.54.4 copied them). The mask also leaves out the
// quest's scenes and dialogue branches, which are separate records in the quest's child group: that part is right
// and stays. This turns DialogConditions back on in the one shared mask object, the first time any BuildKit type is
// used, and clears the mask's cached copy plan so the change counts even after Mutagen has used the mask. Both are
// internal fields, so a Mutagen version that moves them stops here with a clear message.
using System.Reflection;
using System.Runtime.CompilerServices;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public static class OverrideMasks
{
    const string TypeName = "Mutagen.Bethesda.Starfield.ModContextExt";
    const string FieldName = "QuestCopyMask";
    const string CrystalField = "_crystal";

    /// <summary>True once quest overrides keep their dialogue conditions in this process.</summary>
    public static bool QuestDialogConditionsKept { get; private set; }

    // CA2255 warns against module initializers in libraries; here it is the point: the mask must be fixed before a
    // builder's first GetOrAddAsOverride, without the builder having to call anything.
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Init() => KeepQuestDialogConditions();
#pragma warning restore CA2255

    /// <summary>Make GetOrAddAsOverride copy a quest's dialogue conditions. Safe to call more than once.</summary>
    public static void KeepQuestDialogConditions()
    {
        if (QuestDialogConditionsKept) return;
        var mask = typeof(Quest).Assembly.GetType(TypeName)
            ?.GetField(FieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            ?.GetValue(null) as Quest.TranslationMask;
        if (mask == null)
            throw new InvalidOperationException(
                $"BuildKit: Mutagen's {TypeName}.{FieldName} was not found, so quest overrides can't be made to keep " +
                "their dialogue conditions with this Mutagen version. Use the Mutagen version BuildKit pins.");
        mask.DialogConditions = new Condition.TranslationMask(true);
        // The mask caches its "crystal" the first time Mutagen copies with it, and the setter above doesn't clear
        // that cache. A builder that made a quest override before touching BuildKit would keep losing the
        // conditions, so drop the cache and let Mutagen build it again with DialogConditions on.
        var crystal = typeof(Mutagen.Bethesda.Plugins.Records.MajorRecord.TranslationMask)
            .GetField(CrystalField, BindingFlags.NonPublic | BindingFlags.Instance);
        if (crystal == null)
            throw new InvalidOperationException(
                $"BuildKit: Mutagen's TranslationMask.{CrystalField} was not found, so quest overrides can't be made to " +
                "keep their dialogue conditions with this Mutagen version. Use the Mutagen version BuildKit pins.");
        crystal.SetValue(mask, null);
        QuestDialogConditionsKept = true;
    }
}

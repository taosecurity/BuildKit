// Every vanilla effect entry carries EFIF and a MUID. A new Effect object has neither, and in game such effects never
// apply (seen on spells and enchantments built with Mutagen). BuildKit gives each entry its own number in the list,
// though some game records repeat one. PluginWriter.Write calls FixAll for you.
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public static class Effects
{
    /// <summary>A new effect entry. EFIF is set here; the MUID is given by Fix / FixAll (it depends on the list).
    /// <paramref name="area"/> is the area itself (20, or 4.5): the game stores it as a float.</summary>
    public static Effect New(IFormLinkGetter<IMagicEffectGetter> baseEffect, float magnitude, float area = 0, int duration = 0) => new()
    {
        BaseEffect = new FormLinkNullable<IMagicEffectGetter>(baseEffect.FormKey),
        Data = new EffectData { Magnitude = magnitude, Area = AreaBits(area), Duration = duration },
        EFIF = 0,
    };

    // Mutagen types EffectData.Area as a whole number, but the game reads those four bytes as a float. The bits of an
    // area, passed as if they were the area, are far above the limit (20 is 1,101,004,800).
    static int AreaBits(float area) => area is >= 0 and < 1_000_000
        ? BitConverter.SingleToInt32Bits(area)
        : throw new ArgumentOutOfRangeException(nameof(area),
            FormattableString.Invariant($"An effect's area is a number from 0 to below 1,000,000, not {area}. Pass the area itself, such as 20, ") +
            "not BitConverter.SingleToInt32Bits(20f). For the area of an effect that Mutagen read, pass BitConverter.Int32BitsToSingle(effect.Data.Area).");

    /// <summary>Fills a missing EFIF with 0 and a missing MUID with the entry's position + 1 (or the next unused
    /// number, if another entry already has that one). Returns how many entries changed.</summary>
    public static int Fix(IList<Effect> effects)
    {
        var changed = 0;
        var used = effects.Where(e => e.MUID != null).Select(e => e.MUID!.Value).ToHashSet();
        for (var i = 0; i < effects.Count; i++)
        {
            var e = effects[i];
            var before = (e.EFIF, e.MUID);
            e.EFIF ??= 0;
            if (e.MUID == null)
            {
                var id = i + 1;
                while (used.Contains(id)) id = used.Max() + 1;
                e.MUID = id;
                used.Add(id);
            }
            if (before != (e.EFIF, e.MUID)) changed++;
        }
        return changed;
    }

    /// <summary>Fix on every spell, object effect (enchantment) and ingestible in the plugin. A record copied with
    /// RecordCopy stays the donor's, unless it has an effect without a MUID or an EFIF that the builder added or changed.</summary>
    public static int FixAll(StarfieldMod mod)
    {
        var donors = RecordCopy.PlanFor(mod)?.Snapshots;
        int FixOwn<T>(IEnumerable<T> records, Func<T, IList<Effect>> effects) where T : IMajorRecordGetter => records
            .Where(r => donors?.GetValueOrDefault(r.FormKey) is not T donor || effects(r).Any(e => (e.MUID == null || e.EFIF == null) && !effects(donor).Contains(e)))
            .Sum(r => Fix(effects(r)));
        return FixOwn(mod.Spells, s => s.Effects) + FixOwn(mod.ObjectEffects, o => o.Effects) + FixOwn(mod.Ingestibles, i => i.Effects);
    }
}

// Every vanilla effect entry carries EFIF and a MUID unique within its list. A new Effect object has neither, and
// in game such effects never apply (seen on spells and enchantments built with Mutagen). PluginWriter.Write calls
// FixAll for you.
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public static class Effects
{
    /// <summary>A new effect entry. EFIF is set here; the MUID is given by Fix / FixAll (it depends on the list).</summary>
    public static Effect New(IFormLinkGetter<IMagicEffectGetter> baseEffect, float magnitude, int area = 0, int duration = 0) => new()
    {
        BaseEffect = new FormLinkNullable<IMagicEffectGetter>(baseEffect.FormKey),
        Data = new EffectData { Magnitude = magnitude, Area = area, Duration = duration },
        EFIF = 0,
    };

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
    /// RecordCopy stays the donor's, unless the builder added an effect without a MUID to it.</summary>
    public static int FixAll(StarfieldMod mod)
    {
        var donors = RecordCopy.PlanFor(mod)?.Snapshots;
        int FixOwn<T>(IEnumerable<T> records, Func<T, IList<Effect>> effects) where T : IMajorRecordGetter => records
            .Where(r => donors?.GetValueOrDefault(r.FormKey) is not T donor || Blank(effects(r)) > Blank(effects(donor)))
            .Sum(r => Fix(effects(r)));
        return FixOwn(mod.Spells, s => s.Effects) + FixOwn(mod.ObjectEffects, o => o.Effects) + FixOwn(mod.Ingestibles, i => i.Effects);
    }

    static int Blank(IList<Effect> effects) => effects.Count(e => e.MUID == null);
}

// New named characters made from a vanilla template, and quest aliases that create a group of them.
// Field order and fixed values copy the vanilla layout (sampled from
// SFBGS003.esm and ShatteredSpace.esm):
//   NPC_   ACBS (flags, XP offset, level, disposition 35, template flags 0x7F7F = everything but base data, which holds
//          the name), TPLT the template and no TPTA, NAM5 FF 00, and the values the Creation Kit repeats from the template
//          (OBND, VTCK, RNAM, PRPS, AIDT, CNAM, DNAM, ZNAM, NAM6, NAM4, MWGT, STON, PRON); EDCT 0 (no tints of its own)
//   alias  as Quests.CreatedAlias, one per character; FNAM also AllowDead 0x10 and, for characters a script enables later,
//          AllowDisabled 0x80 and InitiallyDisabled 0x8000 (samples: SFBGS001_WNPC_Pilgrims_LC23_26, SFBGS001_MS01)
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;
using Noggog;

namespace BuildKit;

public static class Characters
{
    /// <summary>Everything from the template except base data, which holds the character's own name.</summary>
    const Npc.TemplateActorType AllButBaseData = (Npc.TemplateActorType)0x7F7F;

    /// <summary>A new character called <paramref name="name"/> that takes everything else (face, voice, stats, factions,
    /// behavior, weapons, scripts) from <paramref name="template"/>, a character record of the game or of this plugin.
    /// Pick a template that fights the way you want: the new character has its factions and aggression. With aggression 0 it
    /// may stand still, even as the player's enemy; to be sure of a fight, have a script raise its aggression and start it
    /// (<c>SetValue(Game.GetAggressionAV(), 2.0)</c>, then <c>StartCombat(Game.GetPlayer(), true)</c>). It is never Unique,
    /// Essential or Protected, and a template that can't be hurt (IsGhost, Invulnerable) is refused. To give it an item a
    /// quest can point at, create the item inside it with <see cref="Quests.CreatedAlias"/>. key = a fixed FormID (otherwise
    /// the next free one); text = how to make the name (default: <see cref="Localized.For"/>); formVersion null = leave
    /// as is.</summary>
    public static Npc Npc(StarfieldMod mod, string editorId, INpcGetter template, string name,
        FormKey? key = null, Func<string, TranslatedString>? text = null, ushort? formVersion = Plugin.CkFormVersion)
    {
        if (string.IsNullOrWhiteSpace(editorId)) throw new ArgumentException("A character needs an EditorID.", nameof(editorId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException($"Character \"{GameData.Printable(editorId)}\" needs a name.", nameof(name));
        if (mod.EnumerateMajorRecords().FirstOrDefault(r => string.Equals(r.EditorID, editorId, StringComparison.OrdinalIgnoreCase)) is { } taken)
            throw new ArgumentException($"{mod.ModKey.FileName} already has a record named {GameData.Printable(taken.EditorID!)} " +
                $"({taken.GetType().Name}; EditorIDs must differ even in case): pick another EditorID.", nameof(editorId));
        var from = GameData.Printable(template.EditorID ?? template.FormKey.ToString());
        foreach (var flag in new[] { Mutagen.Bethesda.Starfield.Npc.Flag.IsGhost, Mutagen.Bethesda.Starfield.Npc.Flag.Invulnerable })
            if (template.Flags.HasFlag(flag))
                throw new ArgumentException($"Template {from} has the {flag} flag: pick a template that can be hurt.", nameof(template));
        if (template.Race.IsNull)
            throw new ArgumentException($"Template {from} has no race: pick a complete character as the template.", nameof(template));

        var n = new Npc(key ?? mod.GetNextFormKey(), StarfieldRelease.Starfield)
        {
            EditorID = editorId,
            Name = Localized.For(mod, name, text),
            Flags = template.Flags & Mutagen.Bethesda.Starfield.Npc.Flag.Female,
            UseTemplateActors = AllButBaseData,
            DispositionBase = 35,                     // on every sampled vanilla character
            NAM5 = new byte[] { 0xFF, 0x00 },         // the same
            ObjectBounds = template.ObjectBounds.DeepCopy(),
            XpValueOffset = template.XpValueOffset,
            Level = template.Level.DeepCopy(),
            CalcMinLevel = template.CalcMinLevel,
            CalcMaxLevel = template.CalcMaxLevel,
            Properties = template.Properties?.Select(p => p.DeepCopy()).ToExtendedList(),
            Aggression = template.Aggression,
            Confidence = template.Confidence,
            EnergyLevel = template.EnergyLevel,
            Responsibility = template.Responsibility,
            Mood = template.Mood,
            Assistance = template.Assistance,
            UnknownAIDT = template.UnknownAIDT,
            CalculatedHealth = template.CalculatedHealth,
            CalculatedActionPoints = template.CalculatedActionPoints,
            FarAwayModelDistance = template.FarAwayModelDistance,
            GearedUpWeapons = template.GearedUpWeapons,
            Unused = template.Unused,
            HeightMin = template.HeightMin,
            HeightMax = template.HeightMax,
            Weight = template.Weight?.DeepCopy(),
            Tints = [],                               // EDCT 0: every vanilla character has the count, null leaves it out
            SkinToneIndex = template.SkinToneIndex,
            Pronoun = template.Pronoun,
        };
        n.DefaultTemplate.SetTo(template.FormKey);
        n.Race.SetTo(template.Race.FormKey);
        n.Voice.SetTo(template.Voice.FormKeyNullable);
        n.Class.SetTo(template.Class.FormKeyNullable);
        n.CombatStyle.SetTo(template.CombatStyle.FormKeyNullable);
        if (formVersion is { } fv) n.FormVersion = fv;
        mod.Npcs.Add(n);
        return n;
    }
}

public static partial class Quests
{
    /// <summary>A group of <paramref name="count"/> new characters created at the reference in <paramref name="at"/>, an
    /// alias of the same quest: one reference alias per character, named <c>&lt;name&gt;01</c>, <c>&lt;name&gt;02</c> and
    /// so on, as the game's own quests make them. The game creates them when the quest starts, not at a stage: with
    /// startDisabled (the default) they are hidden until a script enables them (<c>Alias_Name01.TryToEnable()</c>), so a
    /// stage can bring them in. An alias keeps its character after a death. optional = the quest still starts if a
    /// character can't be created.</summary>
    public static IReadOnlyList<QuestReferenceAlias> SpawnedAliases(Quest quest, string name, IFormLinkGetter<INpcGetter> npc,
        QuestReferenceAlias at, int count = 1, bool startDisabled = true, bool optional = false)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A group of characters needs a name for its aliases.", nameof(name));
        if (count is < 1 or > 99)
            throw new ArgumentOutOfRangeException(nameof(count), $"\"{name}\": a group is from 1 to 99 characters, not {count}.");
        if (!HasAlias(quest, at))
            throw new ArgumentException($"Alias \"{at.Name}\" is not on {quest.EditorID}: add it first.", nameof(at));
        var names = Enumerable.Range(1, count).Select(i => $"{name}{i:D2}").ToList();
        foreach (var n in names) CheckName(quest, n);   // all of them first, so a refusal leaves no part of the group
        var flags = AQuestAlias.Flag.AllowDead;
        if (startDisabled) flags |= AQuestAlias.Flag.AllowDisabled | AQuestAlias.Flag.InitiallyDisabled;
        return names.Select(n =>
        {
            var a = CreatedAlias(quest, n, npc, at, optional: optional);
            a.Flags |= flags;
            return a;
        }).ToList();
    }
}

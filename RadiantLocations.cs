// A quest that picks its location when it starts, and the marker inside the picked location (a
// "radiant" quest). Field order and fixed values copy the vanilla layout (the planet searches of the RQ_ quests in Starfield.esm, such as RQ_Settlement_KillCreature_01 02E9F1):
//   search  ALLS ID, ALID, FNAM 0x40000100 (ALPN is used 0x40000000, StoresText 0x100; AllowCleared 0x10000 and
//           Optional 0x2 when asked), ALFG 0, CTDA..., ALCC closest to this alias, ALPN on this alias's
//           planet, ALED. The player is alias ID -2.
//   marker  ALST ID, ALID, FNAM flags, ALFG 0, ALFA the location alias, ALRT the marker type (LCRT), VTCK 0, ALED
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace BuildKit;

public static partial class Quests
{
    /// <summary>What a planet search has in FNAM: 0x40000000 goes with ALPN on every vanilla location alias (Mutagen has
    /// no name for it), and StoresText lets the quest's text show the location's name.</summary>
    const AQuestAlias.Flag PlanetSearch = (AQuestAlias.Flag)0x40000000 | AQuestAlias.Flag.StoresText;

    /// <summary>A location alias the quest fills when it starts, with the closest matching location on the planet of the
    /// reference in <paramref name="near"/>, an alias of the same quest (none: the player's planet), as the game's own
    /// radiant quests pick a dungeon. The quest's text can show its name with <c>&lt;Alias=Name&gt;</c>. The location must
    /// have every keyword in <paramref name="keywords"/> and a marker of every type in <paramref name="markerTypes"/>; list
    /// the type a <see cref="MarkerAlias"/> needs here, so a location without it isn't picked. maxDistance = a global
    /// holding the farthest distance in game units (the game's radiant quests always set one). conditions = more
    /// conditions, run on the location. allowCleared = a location the player has already cleared can be picked too.
    /// optional = the quest still starts when no location matches; otherwise it doesn't start.</summary>
    public static QuestLocationAlias FindLocationAlias(Quest quest, string name,
        IEnumerable<IFormLinkGetter<IKeywordGetter>>? keywords = null,
        IEnumerable<IFormLinkGetter<ILocationReferenceTypeGetter>>? markerTypes = null,
        QuestReferenceAlias? near = null, IFormLinkGetter<IGlobalGetter>? maxDistance = null,
        IEnumerable<Condition>? conditions = null, bool allowCleared = false, bool optional = false)
    {
        CheckName(quest, name);
        if (near != null && !HasAlias(quest, near))
            throw new ArgumentException($"Alias \"{near.Name}\" is not on {quest.EditorID}: add it first.", nameof(near));
        var match = new List<Condition>();
        foreach (var k in keywords ?? [])
        {
            var d = new LocationHasKeywordConditionData { RunOnType = Condition.RunOnType.Subject };
            d.FirstParameter.Link.SetTo(k.FormKey);
            match.Add(new ConditionFloat { CompareOperator = CompareOperator.EqualTo, ComparisonValue = 1f, Data = d });
        }
        foreach (var m in markerTypes ?? [])
        {
            var d = new LocationHasRefTypeConditionData { RunOnType = Condition.RunOnType.Subject };
            d.FirstParameter.Link.SetTo(m.FormKey);
            match.Add(new ConditionFloat { CompareOperator = CompareOperator.EqualTo, ComparisonValue = 1f, Data = d });
        }
        var own = (conditions ?? []).ToList();
        if (match.Count + own.Count == 0)
            throw new ArgumentException($"Location alias \"{name}\" on {quest.EditorID} would match any location: give it a keyword, " +
                "a marker type or a condition.", nameof(keywords));
        var nearId = near == null ? -2 : checked((int)near.ID);   // -2 is the player
        if (maxDistance != null)
        {
            var d = new GetDistanceConditionData { RunOnType = Condition.RunOnType.Subject, UseAliases = true };
            d.FirstParameter.Index = unchecked((uint)nearId);
            match.Add(new ConditionGlobal
            {
                CompareOperator = CompareOperator.LessThan, ComparisonValue = new FormLink<IGlobalGetter>(maxDistance.FormKey), Data = d,
            });
        }
        var flags = PlanetSearch;
        if (allowCleared) flags |= AQuestAlias.Flag.AllowCleared;
        if (optional) flags |= AQuestAlias.Flag.Optional;
        return Add(quest, new QuestLocationAlias
        {
            ID = NextAliasId(quest),
            Name = name,
            Flags = flags,
            ALFG = 0,
            Conditions = [.. match, .. own],
            ClosestToAlias = nearId,
            ParentSystemLocationAliasID = nearId,   // Mutagen's name for ALPN, the planet (ALSY is the system)
        });
    }

    /// <summary>A reference alias filled with the marker of type <paramref name="markerType"/> in the location that
    /// <paramref name="location"/> holds, a location alias of the same quest. With the game's MapMarkerRefType an objective
    /// can point at the site on the map; other types reach the boss, a container or the center marker. optional = the quest
    /// still starts if the location has no such marker.</summary>
    public static QuestReferenceAlias MarkerAlias(Quest quest, string name, QuestLocationAlias location,
        IFormLinkGetter<ILocationReferenceTypeGetter> markerType, bool optional = false)
    {
        if (!HasAlias(quest, location))
            throw new ArgumentException($"Alias \"{location.Name}\" is not on {quest.EditorID}: add it first.", nameof(location));
        var a = RefAlias(quest, name, 0, optional);
        a.Location = new LocationAliasReference
        {
            AliasID = checked((int)location.ID), RefType = new FormLinkNullable<ILocationReferenceTypeGetter>(markerType.FormKey),
        };
        return Add(quest, a);
    }
}

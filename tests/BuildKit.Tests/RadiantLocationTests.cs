// Quests.FindLocationAlias and Quests.MarkerAlias: a location the quest picks when it starts, and a marker inside it.
// The expected fields are the vanilla layout, typed in here: no game
// files are read.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;
using static BuildKit.Tests.QuestHelpersTests;

namespace BuildKit.Tests;

public class RadiantLocationTests
{
    sealed record Sample(StarfieldMod Mod, Quest Quest, QuestReferenceAlias Start, Keyword Dungeon, LocationReferenceType Boss,
        LocationReferenceType MapMarker, Global MaxDistance);

    static Sample New(bool extraFirst = false)
    {
        var mod = Plugin.New("RadiantTest.esm", PluginStyle.Light, "test", "radiant");
        if (extraFirst) mod.Keywords.AddNew("RT_AddedLater");   // moves every FormID made after it
        var dungeon = mod.Keywords.AddNew("RT_Dungeon");
        var boss = mod.LocationReferenceTypes.AddNew("RT_Boss");
        var marker = mod.LocationReferenceTypes.AddNew("RT_MapMarker");
        var far = mod.Globals.AddNew("RT_MaxDistance");
        var q = Quests.Basic(mod, "RT_Quest", "Radiant");
        Quests.FindAlias(q, "Other", mod.Keywords.AddNew("RT_Other").ToLink());
        var start = Quests.FindAlias(q, "Start", mod.Keywords.AddNew("RT_Start").ToLink());
        return new(mod, q, start, dungeon, boss, marker, far);
    }

    static List<(string Sig, byte[] Data)> Alias(List<(string Sig, byte[] Data)> fields, string sig, int n = 0)
    {
        var at = Enumerable.Range(0, fields.Count).Where(i => fields[i].Sig == sig).ElementAt(n);
        return fields.Skip(at).Take(fields.FindIndex(at, f => f.Sig == "ALED") - at + 1).ToList();
    }

    static List<(string Sig, byte[] Data)> QuestFields(Sample s, TempDir t, GameData game) =>
        Records(File.ReadAllBytes(Write(s.Mod, t, game)), "QUST").Single().Fields;

    static byte[] U32(uint v) => BitConverter.GetBytes(v);

    /// <summary>One condition as the file stores it: compare byte, function, value or global, first parameter.</summary>
    static void AssertCondition(byte[] ctda, byte op, ushort function, byte[] value, byte[] first)
    {
        Assert.Equal(32, ctda.Length);
        Assert.Equal(op, ctda[0]);
        Assert.Equal(value, ctda[4..(4 + value.Length)]);
        Assert.Equal(function, BitConverter.ToUInt16(ctda, 8));
        Assert.Equal(first, ctda[12..(12 + first.Length)]);
        Assert.Equal(new byte[12], ctda[16..28]);                          // parameter 2, run on Subject, no reference
        Assert.Equal(U32(0xFFFFFFFF), ctda[28..32]);
    }

    [Theory]
    [InlineData(false, false, 0x40000100u)]
    [InlineData(true, false, 0x40010100u)]
    [InlineData(false, true, 0x40000102u)]
    public void SearchNearAnAliasHasTheVanillaFields(bool allowCleared, bool optional, uint flags)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var s = New();
        var site = Quests.FindLocationAlias(s.Quest, "Site", [s.Dungeon.ToLink()], [s.Boss.ToLink(), s.MapMarker.ToLink()],
            near: s.Start, maxDistance: s.MaxDistance.ToLink<IGlobalGetter>(), allowCleared: allowCleared, optional: optional);
        Assert.Equal(2u, site.ID);
        Assert.Same(site, s.Quest.Aliases![2]);

        var a = Alias(QuestFields(s, t, game), "ALLS");
        Assert.Equal("ALLS,ALID,FNAM,ALFG,CTDA,CTDA,CTDA,CTDA,ALCC,ALPN,ALED", string.Join(",", a.Select(f => f.Sig)));
        Assert.Equal(U32(2), a[0].Data);
        Assert.Equal("Site\0"u8.ToArray(), a[1].Data);
        Assert.Equal(U32(flags), a[2].Data);
        Assert.Equal(U32(0), a[3].Data);
        var one = BitConverter.GetBytes(1f);
        AssertCondition(a[4].Data, 0x00, 562, one, Id(s.Dungeon.FormKey));             // LocationHasKeyword == 1
        AssertCondition(a[5].Data, 0x00, 563, one, Id(s.Boss.FormKey));                // LocationHasRefType == 1
        AssertCondition(a[6].Data, 0x00, 563, one, Id(s.MapMarker.FormKey));
        AssertCondition(a[7].Data, 0x86, 1, Id(s.MaxDistance.FormKey), U32(1));        // GetDistance(alias 1) < global
        Assert.Equal(U32(1), a[8].Data);
        Assert.Equal(U32(1), a[9].Data);
    }

    [Fact]
    public void SearchWithoutAnAliasIsNearThePlayer()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var s = New();
        Quests.FindLocationAlias(s.Quest, "Site", [s.Dungeon.ToLink()], maxDistance: s.MaxDistance.ToLink<IGlobalGetter>());
        var a = Alias(QuestFields(s, t, game), "ALLS");
        Assert.Equal("ALLS,ALID,FNAM,ALFG,CTDA,CTDA,ALCC,ALPN,ALED", string.Join(",", a.Select(f => f.Sig)));
        AssertCondition(a[5].Data, 0x86, 1, Id(s.MaxDistance.FormKey), U32(0xFFFFFFFE));   // -2, the player
        Assert.Equal(U32(0xFFFFFFFE), a[6].Data);
        Assert.Equal(U32(0xFFFFFFFE), a[7].Data);
    }

    [Theory]
    [InlineData(false, 0u)]
    [InlineData(true, 0x2u)]
    public void MarkerInThePickedLocationHasTheVanillaFieldsAndCanBeAnObjectivesTarget(bool optional, uint flags)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var s = New();
        var site = Quests.FindLocationAlias(s.Quest, "Site", markerTypes: [s.MapMarker.ToLink()]);
        var marker = Quests.MarkerAlias(s.Quest, "SiteMarker", site, s.MapMarker.ToLink(), optional);
        Quests.Stage(s.Mod, s.Quest, 10);
        Quests.Objective(s.Mod, s.Quest, 10, "Search the site", [marker]);

        var fields = QuestFields(s, t, game);
        var a = Alias(fields, "ALST", 2);
        Assert.Equal("ALST,ALID,FNAM,ALFG,ALFA,ALRT,VTCK,ALED", string.Join(",", a.Select(f => f.Sig)));
        Assert.Equal(U32(3), a[0].Data);
        Assert.Equal("SiteMarker\0"u8.ToArray(), a[1].Data);
        Assert.Equal(U32(flags), a[2].Data);
        Assert.Equal(U32(0), a[3].Data);
        Assert.Equal(U32(2), a[4].Data);                                               // the location alias
        Assert.Equal(Id(s.MapMarker.FormKey), Low(a[5].Data));
        Assert.Equal(U32(0), a[6].Data);
        Assert.Equal(U32(3), fields.Single(f => f.Sig == "QSTA").Data[..4]);
    }

    [Fact]
    public void AliasesReadBackWithTheCallersConditionsLast()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var s = New();
        var own = new LocationHasKeywordConditionData { RunOnType = Condition.RunOnType.Subject };
        own.FirstParameter.Link.SetTo(s.Dungeon.FormKey);
        var site = Quests.FindLocationAlias(s.Quest, "Site", markerTypes: [s.Boss.ToLink()], near: s.Start,
            maxDistance: s.MaxDistance.ToLink<IGlobalGetter>(), conditions: [new ConditionFloat { ComparisonValue = 0, Data = own }]);
        Quests.MarkerAlias(s.Quest, "SiteMarker", site, s.Boss.ToLink());

        using var back = game.OpenPlugin(Write(s.Mod, t, game));
        var aliases = back.Quests.Single().Aliases!;
        var read = Assert.IsAssignableFrom<IQuestLocationAliasGetter>(aliases[2]);
        Assert.True(read.SpecificLocation.IsNull);
        Assert.Equal(3, read.Conditions.Count);
        var type = Assert.IsAssignableFrom<ILocationHasRefTypeConditionDataGetter>(read.Conditions[0].Data);
        Assert.Equal(s.Boss.FormKey, type.FirstParameter.Link.FormKey);
        var distance = Assert.IsAssignableFrom<IConditionGlobalGetter>(read.Conditions[1]);
        Assert.Equal(s.MaxDistance.FormKey, distance.ComparisonValue.FormKey);
        Assert.Equal(CompareOperator.LessThan, distance.CompareOperator);
        Assert.IsAssignableFrom<IGetDistanceConditionDataGetter>(distance.Data);
        var last = Assert.IsAssignableFrom<ILocationHasKeywordConditionDataGetter>(read.Conditions[2].Data);
        Assert.Equal(s.Dungeon.FormKey, last.FirstParameter.Link.FormKey);
        var marker = Assert.IsAssignableFrom<IQuestReferenceAliasGetter>(aliases[3]);
        Assert.Equal(s.Boss.FormKey, marker.Location!.RefType.FormKey);
        Assert.Equal(2, marker.Location.AliasID);
    }

    [Fact]
    public void BadInputIsRefusedAndAddsNothing()
    {
        var s = New();
        var other = Quests.Basic(s.Mod, "RT_Elsewhere");
        var elsewhere = Quests.FindAlias(other, "Start", s.Dungeon.ToLink());
        var otherSite = Quests.LocationAlias(other, "Site", s.Mod.Locations.AddNew("RT_Place").ToLink());
        var before = s.Quest.Aliases!.Count;
        void Refused(string expected, Action a)
        {
            Assert.Contains(expected, Assert.Throws<ArgumentException>(a).Message);
            Assert.Equal(before, s.Quest.Aliases!.Count);
        }
        Refused("needs a name", () => Quests.FindLocationAlias(s.Quest, " ", [s.Dungeon.ToLink()]));
        Refused("already has an alias named \"Start\"", () => Quests.FindLocationAlias(s.Quest, "Start", [s.Dungeon.ToLink()]));
        Refused("\"Site\" on RT_Quest would match any location", () => Quests.FindLocationAlias(s.Quest, "Site"));
        Refused("would match any location", () => Quests.FindLocationAlias(s.Quest, "Site", [], [], maxDistance: s.MaxDistance.ToLink<IGlobalGetter>()));
        Refused("is not on RT_Quest", () => Quests.FindLocationAlias(s.Quest, "Site", [s.Dungeon.ToLink()], near: elsewhere));
        Refused("is not on RT_Quest", () => Quests.MarkerAlias(s.Quest, "SiteMarker", otherSite, s.MapMarker.ToLink()));
        var site = Quests.FindLocationAlias(s.Quest, "Site", [s.Dungeon.ToLink()]);
        before++;
        Refused("needs a name", () => Quests.MarkerAlias(s.Quest, "", site, s.MapMarker.ToLink()));
        Refused("already has an alias named \"Site\"", () => Quests.MarkerAlias(s.Quest, "Site", site, s.MapMarker.ToLink()));
    }

    [Fact]
    public void IdLockMovesEveryLinkOfTheSearch()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        Sample Build(bool extraFirst)
        {
            var s = New(extraFirst);
            var site = Quests.FindLocationAlias(s.Quest, "Site", [s.Dungeon.ToLink()], [s.Boss.ToLink()], s.Start, s.MaxDistance.ToLink<IGlobalGetter>());
            Quests.MarkerAlias(s.Quest, "SiteMarker", site, s.MapMarker.ToLink());
            return s;
        }
        var first = Build(false);
        Assert.Equal(0, IdLock.Apply(first.Mod, lockPath).Moved);
        var again = Build(true);
        Assert.NotEqual(first.Boss.FormKey, again.Boss.FormKey);
        Assert.True(IdLock.Apply(again.Mod, lockPath).Moved > 0);
        var aliases = again.Mod.Quests.Single().Aliases!;
        var site = (QuestLocationAlias)aliases[2];
        Assert.Equal(first.Dungeon.FormKey, ((LocationHasKeywordConditionData)site.Conditions[0].Data).FirstParameter.Link.FormKey);
        Assert.Equal(first.Boss.FormKey, ((LocationHasRefTypeConditionData)site.Conditions[1].Data).FirstParameter.Link.FormKey);
        Assert.Equal(first.MaxDistance.FormKey, ((ConditionGlobal)site.Conditions[2]).ComparisonValue.FormKey);
        Assert.Equal(first.MapMarker.FormKey, ((QuestReferenceAlias)aliases[3]).Location!.RefType.FormKey);
    }
}

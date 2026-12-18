using Mutagen.Bethesda.Starfield;
using Xunit;

namespace BuildKit.Tests;

// MutagenNames (since 0.8.1): checked against Mutagen 0.55.0 types whose members are known.
public class MutagenNamesTests
{
    static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void SceneGetterShowsQuestPhasesAndThePhaseStageEnd()
    {
        var text = MutagenNames.Describe<ISceneGetter>();
        var lines = Lines(text);
        Assert.Equal("ISceneGetter", lines[0]);
        Assert.Contains("  Quest: IFormLinkNullableGetter<IQuestGetter>", lines);
        Assert.Contains("  Phases: IReadOnlyList<IScenePhaseGetter>", lines);
        Assert.Contains("  Flags: Scene.Flag?", lines);
        Assert.Contains("  Actions: IReadOnlyList<IASceneActionGetter>?", lines);   // nullable in Mutagen
        Assert.Contains("  Notes: string?", lines);
        Assert.DoesNotContain(lines, l => l.Contains("BinaryWriteTranslator"));
        // Phases -> PhaseSetParentQuestStage -> OnEnd, each one level deeper.
        var phase = Array.IndexOf(lines, "    PhaseSetParentQuestStage: ISceneSetParentQuestStageGetter?");
        Assert.True(phase > 0, "no PhaseSetParentQuestStage line under Phases");
        Assert.StartsWith("      OnBegin: ", lines[phase + 1]);
        Assert.StartsWith("      OnEnd: ", lines[phase + 2]);
        Assert.DoesNotContain(lines, l => l.Contains("StaticRegistration"));
    }

    [Fact]
    public void EnumPropertiesListEveryValueInHex()
    {
        var lines = Lines(MutagenNames.Describe<ISceneGetter>(depth: 1));
        var at = Array.IndexOf(lines, "  Flags: Scene.Flag?");
        var values = Enum.GetValues<Scene.Flag>();
        for (var i = 0; i < values.Length; i++)
            Assert.Equal($"    = {values[i]} 0x{(long)values[i]:X}", lines[at + 1 + i]);
    }

    [Fact]
    public void RecordGettersNameTheirInheritedMembersOnce()
    {
        var lines = Lines(MutagenNames.Describe<ISceneGetter>(depth: 1));
        var from = lines.Where(l => l.StartsWith("  from ")).ToList();
        Assert.Contains(from, l => l.StartsWith("  from IMajorRecordGetter: ") && l.Contains("EditorID"));
        Assert.Contains(from, l => l.Contains("FormKey"));
        var names = from.SelectMany(l => l[(l.IndexOf(": ") + 2)..].Split(", ")).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void DepthOneLeavesSubrecordsClosedAndLinksAreNeverOpened()
    {
        var one = MutagenNames.Describe<ISceneGetter>(depth: 1);
        Assert.DoesNotContain("PhaseSetParentQuestStage", one);
        var three = MutagenNames.Describe<ISceneGetter>(depth: 3);
        // Quest is a form link: the quest's own members (such as its stages) are not listed under it.
        Assert.DoesNotContain("Stages:", three);
    }

    [Fact]
    public void AnActionListNamesItsKinds()
    {
        var lines = Lines(MutagenNames.Describe<IASceneActionGetter>());
        var kinds = Assert.Single(lines, l => l.StartsWith("  kinds: "));
        Assert.Contains("IPlayerDialogueSceneActionGetter", kinds);
        Assert.Contains("IDialogueSceneActionGetter", kinds);
        Assert.Contains("  StartPhase: uint", lines);
    }

    [Fact]
    public void AKindShowsItsSharedMembersFromTheBase()
    {
        var lines = Lines(MutagenNames.Describe<IPlayerDialogueSceneActionGetter>(depth: 1));
        Assert.Contains(lines, l => l.StartsWith("  from IASceneActionGetter: ") && l.Contains("StartPhase"));
    }

    [Theory]
    [InlineData("Scene")]
    [InlineData("ISceneGetter")]
    [InlineData(" iscenegetter ")]
    [InlineData("Mutagen.Bethesda.Starfield.Scene")]            // a full name, as an IDE shows it (since 0.8.3)
    [InlineData("Mutagen.Bethesda.Starfield.ISceneGetter")]
    public void NamesFindTheGetter(string name) =>
        Assert.Equal(MutagenNames.Describe<ISceneGetter>(2), MutagenNames.Describe(name, 2));

    // A record class given as a Type is read as its getter, as a name is (since 0.8.3).
    [Fact]
    public void ARecordClassTypeIsReadAsItsGetter() =>
        Assert.Equal(MutagenNames.Describe<ISceneGetter>(2), MutagenNames.Describe(typeof(Scene), 2));

    [Theory]
    [InlineData("Scene.Flag")]
    [InlineData("Scene+Flag")]
    [InlineData("Mutagen.Bethesda.Starfield.Scene+Flag")]
    public void ANestedEnumByNameListsItsValues(string name)
    {
        var lines = Lines(MutagenNames.Describe(name));
        Assert.Equal("Scene.Flag", lines[0]);
        Assert.Equal(Enum.GetValues<Scene.Flag>().Length, lines.Length - 1);
        Assert.All(lines.Skip(1), l => Assert.StartsWith("  = ", l));
    }

    [Fact]
    public void AnEnumShownTwiceSaysValuesAbove()
    {
        // Conditions hold a CompareOperator in several places; a repeated enum is listed once.
        var text = MutagenNames.Describe<IScenePhaseGetter>(depth: 3);
        Assert.Contains("(values above)", text);
    }

    [Fact]
    public void ALongEnumIsNamedByReferenceAndListedInFullOnItsOwn()
    {
        var count = Enum.GetNames<Condition.Function>().Length;
        Assert.True(count > 40);
        var lines = Lines(MutagenNames.Describe<IConditionDataGetter>(depth: 1));
        var at = Array.IndexOf(lines, "  Function: Condition.Function");
        Assert.True(at > 0);
        Assert.Equal($"    ({count} values: Describe(\"Condition.Function\") lists them)", lines[at + 1]);
        Assert.Equal(count + 1, Lines(MutagenNames.Describe("Condition.Function")).Length);
        var kinds = Assert.Single(lines, l => l.StartsWith("  kinds: "));
        Assert.Matches(@"^  kinds: \d+ types, such as I\w+Getter(, I\w+Getter){4}$", kinds);
    }

    [Fact]
    public void ALongEnumShownTwiceIsNamedByReferenceEachTime()
    {
        // A long enum is never listed, so a second sighting must not point at a list "above".
        var count = Enum.GetNames<Condition.Function>().Length;
        var lines = Lines(MutagenNames.Describe<IScenePhaseGetter>(depth: 3));
        var at = Enumerable.Range(0, lines.Length).Where(i => lines[i].TrimStart() == "Function: Condition.Function").ToList();
        Assert.True(at.Count > 1);
        foreach (var i in at)
            Assert.Equal($"({count} values: Describe(\"Condition.Function\") lists them)", lines[i + 1].Trim());
    }

    [Fact]
    public void AnUnknownNameSaysSoAndOffersNearNames()
    {
        var e = Assert.Throws<ArgumentException>(() => MutagenNames.Describe("ScenePhas"));
        Assert.Equal("typeName", e.ParamName);
        Assert.Contains("ScenePhase", e.Message);
        var none = Assert.Throws<ArgumentException>(() => MutagenNames.Describe("NoSuchTypeAnywhere"));
        Assert.Contains("NoSuchTypeAnywhere", none.Message);
    }

    [Fact]
    public void ASharedNestedNameAsksForItsOwner()
    {
        var e = Assert.Throws<ArgumentException>(() => MutagenNames.Describe("Flag"));
        Assert.Equal("typeName", e.ParamName);
        Assert.Contains("write it with its owner", e.Message);
        Assert.Contains(".Flag", e.Message);
    }

    [Fact]
    public void BadArgumentsAreRefusedByName()
    {
        Assert.Equal("typeName", Assert.Throws<ArgumentNullException>(() => MutagenNames.Describe((string)null!)).ParamName);
        Assert.Equal("type", Assert.Throws<ArgumentNullException>(() => MutagenNames.Describe((Type)null!)).ParamName);
        Assert.Equal("typeName", Assert.Throws<ArgumentException>(() => MutagenNames.Describe("  ")).ParamName);
        Assert.Equal("depth", Assert.Throws<ArgumentOutOfRangeException>(() => MutagenNames.Describe<ISceneGetter>(0)).ParamName);
        Assert.Equal("depth", Assert.Throws<ArgumentOutOfRangeException>(() => MutagenNames.Describe("Scene", MutagenNames.MaxDepth + 1)).ParamName);
        var control = Assert.Throws<ArgumentException>(() => MutagenNames.Describe("Sc\u202Eene"));
        Assert.Contains("\\u202E", control.Message);
    }

    [Fact]
    public void TheDeepestLevelFinishesOnABigRecord()
    {
        // A type already open on the path is not opened again, so the deepest level ends.
        var text = MutagenNames.Describe<IQuestGetter>(MutagenNames.MaxDepth);
        Assert.StartsWith("IQuestGetter\n", text);
        Assert.Contains("  Stages: IReadOnlyList<IQuestStageGetter>", text);
    }
}

// Quests.Conversation: a scene with player choices, as a talk-menu entry or started by the quest. The expected field
// orders and fixed values are the vanilla layouts (scenes 05798A,
// 000856 and 006E06, responses 006E29, 015B61 and 03C672 of Starfield.esm), typed in here as fixed lists: no game files are
// read.
using System.Security.Cryptography;
using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;
using static BuildKit.Tests.QuestHelpersTests;

namespace BuildKit.Tests;

public class ConversationTests
{
    static readonly Choice[] AllChoices =
    [
        new("I'm on it.", "Good. Don't be late.", SetStage: 25),
        new("Who sent it?", "Can't say.", Show: [Conditions.StageNotDone(new FormLink<IQuestGetter>(FormKey.Null), 30)]),
        new("Is it far?", "Not very."),
        new("Bye.", "See you.", Goodbye: true),
    ];

    /// <summary>The made-up conversation: quest CT_Courier with stages 10, 20, 25 and 30, a "Box" alias (ID 0) and the
    /// speaker "Clerk" (ID 1, so a mix-up of alias IDs shows), one opening line and the first
    /// <paramref name="choices"/> of <see cref="AllChoices"/>. talkMenu = a talk-menu entry shown at stage 20 until 30.</summary>
    static (StarfieldMod Mod, Quest Quest, QuestReferenceAlias Speaker, Scene Scene) Sample(int choices = 2, bool talkMenu = true,
        ushort? endStage = 30, bool extraFirst = false)
    {
        var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
        if (extraFirst) mod.Keywords.AddNew("CT_AddedLater");   // a later build adds a record first: every ID shifts
        var kw = mod.Keywords.AddNew("CT_Kw").ToLink();
        var q = Quests.Basic(mod, "CT_Courier", "Courier");
        foreach (ushort st in new ushort[] { 10, 20, 25, 30 }) Quests.Stage(mod, q, st, startUp: st == 10);
        Quests.FindAlias(q, "Box", kw);
        var clerk = Quests.FindAlias(q, "Clerk", kw, actorsOnly: true);
        var list = AllChoices.Take(choices).Select(c => c.Show == null ? c : c with { Show = [Conditions.StageNotDone(q.ToLink(), 30)] });
        var s = Quests.Conversation(mod, q, "CT_Note", clerk, ["You got the courier's note?"], list, endStage: endStage,
            talkMenu: talkMenu ? new TalkMenu("About the courier's note.", [Conditions.StageDone(q.ToLink(), 20), Conditions.StageNotDone(q.ToLink(), 30)]) : null);
        return (mod, q, clerk, s);
    }

    static string Text(IQuestGetter q, IFormLinkGetter<IDialogTopicGetter> topic) =>
        q.DialogTopics.Single(d => d.FormKey == topic.FormKey).Responses.Single().Responses.Single().ResponseText.String!;

    static IDialogResponsesGetter Info(IQuestGetter q, IFormLinkGetter<IDialogTopicGetter> topic) =>
        q.DialogTopics.Single(d => d.FormKey == topic.FormKey).Responses.Single();

    static void IsStage(IConditionGetter c, FormKey quest, int stage, float done)
    {
        var d = Assert.IsAssignableFrom<IGetStageDoneConditionDataGetter>(c.Data);
        Assert.Equal(quest, d.FirstParameter.Link.FormKey);
        Assert.Equal(stage, d.SecondParameter);
        Assert.Equal(Condition.RunOnType.Subject, d.RunOnType);
        Assert.Equal(CompareOperator.EqualTo, c.CompareOperator);
        Assert.Equal(done, ((IConditionFloatGetter)c).ComparisonValue);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void TalkMenuConversationReadsBack(int choices)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var (mod, _, _, _) = Sample(choices);
        using var back = game.OpenPlugin(Write(mod, t, game));
        var q = back.Quests.Single();
        var s = q.Scenes.Single();
        Assert.Equal("CT_Note", s.EditorID);
        Assert.Equal((Scene.Flag)0x2814, s.Flags);                                   // as in a talk-menu scene that was played
        Assert.Equal(new uint[] { 1, 0xFFFFFFFE }, s.Actors.Select(a => a.ID));       // the speaker, then the player
        Assert.All(s.Actors, a => Assert.Equal(SceneActor.Flag.NoCommandState, a.Flags));
        Assert.All(s.Actors, a => Assert.Equal((SceneActor.BehaviorFlag)0x10A, a.BehaviorFlags));
        Assert.Equal(3, s.Phases.Count);
        Assert.Equal(3u, s.LastActionIndex);
        Assert.Equal(0u, s.Index);
        Assert.Equal((short)30, s.SetParentQuestStage!.OnEnd);

        var actions = s.Actions!;
        Assert.Equal(3, actions.Count);
        var prompt = Assert.IsAssignableFrom<IDialogueSceneActionGetter>(actions[0]);
        Assert.Equal(-2, prompt.AliasID);                                             // the player says the menu line
        Assert.Equal("About the courier's note.", Text(q, prompt.Topic));
        var opening = Assert.IsAssignableFrom<IDialogueSceneActionGetter>(actions[1]);
        Assert.Equal(1, opening.AliasID);
        Assert.Equal([-2], opening.HNAM!.Aliases);                                    // looks at the player
        Assert.Equal("You got the courier's note?", Text(q, opening.Topic));
        var choice = Assert.IsAssignableFrom<IPlayerDialogueSceneActionGetter>(actions[2]);
        Assert.Equal(1, choice.AliasID);
        Assert.Equal(1, choice.DialogueTargetActor);
        Assert.Equal([-2], choice.HNAM!.Aliases);
        Assert.Equal(new uint?[] { 1, 2, 3 }, actions.Select(a => a.Index));
        Assert.Equal(new uint[] { 0, 1, 2 }, actions.Select(a => a.StartPhase));
        Assert.Equal(new uint[] { 0, 1, 2 }, actions.Select(a => a.EndPhase));

        Assert.Equal(choices, choice.DialogueList.Count);
        for (var i = 0; i < choices; i++)
        {
            Assert.Equal(AllChoices[i].Player, Text(q, choice.DialogueList[i].PlayerChoice));
            Assert.Equal(AllChoices[i].Reply, Text(q, choice.DialogueList[i].NpcResponse));
        }
        Assert.Equal(2 + 2 * choices, q.DialogTopics.Count);
        Assert.All(q.DialogTopics, d =>
        {
            Assert.Equal(q.FormKey, d.Quest.FormKey);
            Assert.Equal(DialogTopic.CategoryEnum.Scene, d.Category);
            Assert.Equal(DialogTopic.SubtypeEnum.CustomScene, d.Subtype);
        });

        // A choice's stage is TIQS on the speaker's reply; a choice's conditions sit on the player's line.
        var stage = Info(q, choice.DialogueList[0].NpcResponse).SetParentQuestStage!;
        Assert.Equal((short)-1, stage.OnBegin);
        Assert.Equal((short)25, stage.OnEnd);
        Assert.Empty(Info(q, choice.DialogueList[0].PlayerChoice).Conditions);
        IsStage(Info(q, choice.DialogueList[1].PlayerChoice).Conditions.Single(), q.FormKey, 30, 0);
        Assert.Null(Info(q, choice.DialogueList[1].NpcResponse).SetParentQuestStage);

        // A question's reply starts the scene again at the choice; a stage or a goodbye doesn't, so the scene ends.
        Assert.Equal(["", "", "Loop01"], s.Phases.Select(p => p.Name));
        for (var i = 0; i < choices; i++)
        {
            var reply = Info(q, choice.DialogueList[i].NpcResponse);
            var question = i is 1 or 2;
            Assert.Equal(question ? s.FormKey : FormKey.Null, reply.StartScene.FormKey);
            Assert.Equal(question ? "Loop01" : "", reply.StartScenePhase ?? "");
            Assert.Equal(question ? [2, 0, 0, 0] : null, reply.INTV?.ToArray());      // the phase's index
            Assert.True(Info(q, choice.DialogueList[i].PlayerChoice).StartScene.IsNull);
        }

        // The scene's conditions: the automatic GetIsAliasRef(speaker) == 1, then the TalkMenu's own.
        Assert.Equal(3, s.Conditions.Count);
        var alias = Assert.IsAssignableFrom<IGetIsAliasRefConditionDataGetter>(s.Conditions[0].Data);
        Assert.Equal(1, alias.FirstParameter);
        Assert.Equal(Condition.RunOnType.Subject, alias.RunOnType);
        Assert.Equal(1f, ((IConditionFloatGetter)s.Conditions[0]).ComparisonValue);
        IsStage(s.Conditions[1], q.FormKey, 20, 1);
        IsStage(s.Conditions[2], q.FormKey, 30, 0);
    }

    [Fact]
    public void QuestStartedConversationReadsBack()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
        var kw = mod.Keywords.AddNew("CT_Kw").ToLink();
        var q = Quests.Basic(mod, "CT_Start", "Start");
        Quests.Stage(mod, q, 10, startUp: true);
        var guard = Quests.FindAlias(q, "Guard", kw, actorsOnly: true);
        Quests.Conversation(mod, q, "CT_Hello", guard, ["Halt.", "State your business."],
            [new("Just passing.", "Move along.", Goodbye: true), new("Trade.", "Over there.", Goodbye: true)], beginOnQuestStart: true);
        using var back = game.OpenPlugin(Write(mod, t, game));
        var s = back.Quests.Single().Scenes.Single();
        // 0x1 begins with the quest (as Quests.Scene) and 0x10 is player dialogue, and not 0x2, which would stop the quest when the scene
        // ends; the speaker is the only actor
        // (vanilla 006E06), with no scene conditions and no end stage.
        Assert.Equal((Scene.Flag)0x11, s.Flags);
        Assert.Equal(new uint[] { 0 }, s.Actors.Select(a => a.ID));
        Assert.Equal((SceneActor.BehaviorFlag)0x10A, s.Actors.Single().BehaviorFlags);
        Assert.Empty(s.Conditions);
        Assert.Null(s.SetParentQuestStage);
        Assert.Equal(3, s.Phases.Count);
        Assert.Equal(new[] { "DialogueSceneAction", "DialogueSceneAction", "PlayerDialogueSceneAction" },
            s.Actions!.Select(a => a.GetType().Name.Replace("BinaryOverlay", "")));
        Assert.Equal(2, ((IPlayerDialogueSceneActionGetter)s.Actions![2]).DialogueList.Count);
        Assert.Equal(6, back.Quests.Single().DialogTopics.Count);
        // No question: nothing loops, and the choice's phase has no name.
        Assert.All(s.Phases, p => Assert.Equal("", p.Name));
        Assert.All(back.Quests.Single().DialogTopics.SelectMany(d => d.Responses), r => Assert.True(r.StartScene.IsNull));
    }

    [Fact]
    public void TheLoopFollowsTheOpeningLines()
    {
        // Three opening lines and no menu prompt: the choice is phase 3, and the question comes back to that one.
        var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
        var q = Quests.Basic(mod, "CT_Q");
        var a = Quests.FindAlias(q, "A", mod.Keywords.AddNew("CT_Kw").ToLink());
        var s = Quests.Conversation(mod, q, "C", a, ["One.", "Two.", "Three."], [new("Why?", "Because."), new("Bye.", "Bye.", Goodbye: true)]);
        var pick = Assert.IsType<PlayerDialogueSceneAction>(s.Actions![3]);
        Assert.Equal(["", "", "", "Loop01"], s.Phases.Select(p => p.Name));
        Assert.Equal(3u, pick.StartPhase);
        var reply = Info(q, pick.DialogueList[0].NpcResponse);
        Assert.Equal(s.FormKey, reply.StartScene.FormKey);
        Assert.Equal([3, 0, 0, 0], reply.INTV!.Value.ToArray());
    }

    [Fact]
    public void AChoiceWithAnIdKeepsItsFormIdsWhenChoicesMove()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        StarfieldMod Build(params Choice[] choices)
        {
            var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
            var q = Quests.Basic(mod, "CT_Q");
            var a = Quests.FindAlias(q, "A", mod.Keywords.AddNew("CT_Kw").ToLink());
            Quests.Conversation(mod, q, "C", a, ["Hi."], choices);
            IdLock.Apply(mod, lockPath);
            return mod;
        }
        Choice who = new("Who?", "Him.", Id: "Who"), bye = new("Bye.", "Bye.", Goodbye: true, Id: "Bye"), why = new("Why?", "Because.", Id: "Why");
        Dictionary<string, FormKey> Ids(StarfieldMod m) => m.EnumerateMajorRecords().ToDictionary(r => r.EditorID!, r => r.FormKey);
        var before = Ids(Build(who, bye));
        foreach (var name in new[] { "C_Choice_Who_Player", "C_Choice_Who_Player_Info", "C_Choice_Bye_Reply", "C_Choice_Bye_Reply_Info" })
            Assert.Contains(name, before.Keys);
        var later = Build(bye, why, who with { Player = "Who was it?" });
        var after = Ids(later);
        Assert.All(before, b => Assert.Equal(b.Value, after[b.Key]));
        // The moved question still restarts its own scene, at the scene's locked FormID.
        var info = later.Quests.Single().DialogTopics.Single(d => d.EditorID == "C_Choice_Who_Reply").Responses.Single();
        Assert.Equal(after["C"], info.StartScene.FormKey);
    }

    [Fact]
    public void ConversationFieldsComeInTheVanillaOrder()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var (mod, q, _, _) = Sample();
        var bytes = File.ReadAllBytes(Write(mod, t, game));
        var scen = Records(bytes, "SCEN").Single().Fields;
        const string phase = "HNAM,NAM0,NEXT,NEXT,WNAM,HNAM,";
        const string actor = "ALID,LNAM,DNAM,";
        const string prompt = "ANAM,NAM0,ALID,INAM,FNAM,SNAM,ENAM,DATA,DMAX,DMIN,HNAM,HNAM,ANAM,";       // 05798A action 1
        const string line = "ANAM,NAM0,ALID,INAM,FNAM,SNAM,ENAM,DATA,DMAX,DMIN,HNAM,HTID,HNAM,ANAM,";   // head tracking, no ForceRotate
        const string choice = "ANAM,NAM0,ALID,INAM,FNAM,SNAM,ENAM,HNAM,HTID,HNAM,DTGT,ESCE,ESCS,ESCE,ESCS,ANAM,";   // 000856
        Assert.Equal("EDID,FNAM," + phase + phase + phase + actor + actor + prompt + line + choice
            + "PNAM,INAM,VNAM,CTDA,CTDA,CTDA,SCQS,BOLV,XNAM", string.Join(",", scen.Select(f => f.Sig)));
        Assert.Equal(["\0", "\0", "Loop01\0"], scen.Where(f => f.Sig == "NAM0").Take(3).Select(f => Encoding.ASCII.GetString(f.Data)));   // the phases

        byte[] Get(string sig, int n = 0) => scen.Where(f => f.Sig == sig).ElementAt(n).Data;
        byte[] U32(uint v) => BitConverter.GetBytes(v);
        Assert.Equal(U32(0x2814), Get("FNAM", 0));
        Assert.All(scen.Where(f => f.Sig == "DNAM"), f => Assert.Equal(U32(0x10A), f.Data));
        Assert.Equal(U32(1), Get("ALID", 0));                                         // the actors
        Assert.Equal(U32(0xFFFFFFFE), Get("ALID", 1));
        Assert.Equal(U32(0xFFFFFFFE), Get("ALID", 2));                                // action 1: the player
        Assert.Equal(U32(1), Get("ALID", 3));
        Assert.Equal(U32(1), Get("ALID", 4));
        Assert.Equal(new byte[] { 3, 0 }, scen.Where(f => f.Sig == "ANAM" && f.Data.Length == 2).ElementAt(2).Data);
        Assert.All(scen.Where(f => f.Sig == "HTID"), f => Assert.Equal(U32(0xFFFFFFFE), f.Data));
        Assert.Equal(U32(1), Get("DTGT"));
        Assert.Equal(new byte[] { 0xFF, 0xFF, 30, 0 }, Get("SCQS"));
        Assert.Equal(U32(0), Get("XNAM"));

        // Topics: the Quests.Scene shape. ESCE and ESCS point at each choice's player and reply topics, in order.
        var dials = Records(bytes, "DIAL");
        string Edid(List<(string Sig, byte[] Data)> f) => Encoding.ASCII.GetString(f[0].Data).TrimEnd('\0');
        uint IdOf(string edid) => dials.Single(d => Edid(d.Fields) == edid).FormId;
        Assert.Equal(6, dials.Count);
        foreach (var d in dials)
        {
            Assert.Equal("EDID,PNAM,QNAM,DATA,SNAM,TIFL,TIFC", string.Join(",", d.Fields.Select(f => f.Sig)));
            Assert.Equal(new byte[] { 0, 2, 0x11, 0 }, d.Fields.Single(f => f.Sig == "DATA").Data);
            Assert.Equal(Id(q.FormKey), Low(d.Fields.Single(f => f.Sig == "QNAM").Data));
        }
        Assert.Equal(BitConverter.GetBytes(IdOf("CT_Note_Prompt"))[..3], Low(Get("DATA", 0)));
        Assert.Equal(BitConverter.GetBytes(IdOf("CT_Note_Line01"))[..3], Low(Get("DATA", 1)));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(BitConverter.GetBytes(IdOf($"CT_Note_Choice{i + 1:D2}_Player"))[..3], Low(Get("ESCE", i)));
            Assert.Equal(BitConverter.GetBytes(IdOf($"CT_Note_Choice{i + 1:D2}_Reply"))[..3], Low(Get("ESCS", i)));
        }

        // Responses (vanilla 015B61 and 006E29): conditions, then TIQS, then NAM0 and INAM.
        var infos = Records(bytes, "INFO");
        List<(string Sig, byte[] Data)> InfoNamed(string edid) => infos.Single(r => Edid(r.Fields) == edid).Fields;
        Assert.Equal("EDID,ENAM,TRDA,NAM1,NAM2,NAM3,NAM4,TIQS,NAM0,INAM", string.Join(",", InfoNamed("CT_Note_Choice01_Reply_Info").Select(f => f.Sig)));
        Assert.Equal(new byte[] { 0xFF, 0xFF, 25, 0 }, InfoNamed("CT_Note_Choice01_Reply_Info").Single(f => f.Sig == "TIQS").Data);
        Assert.Equal("EDID,ENAM,TRDA,NAM1,NAM2,NAM3,NAM4,CTDA,NAM0,INAM", string.Join(",", InfoNamed("CT_Note_Choice02_Player_Info").Select(f => f.Sig)));
        foreach (var name in new[] { "CT_Note_Prompt_Info", "CT_Note_Line01_Info", "CT_Note_Choice01_Player_Info" })
            Assert.Equal("EDID,ENAM,TRDA,NAM1,NAM2,NAM3,NAM4,NAM0,INAM", string.Join(",", InfoNamed(name).Select(f => f.Sig)));
        // The question's reply (vanilla 03C672): the scene, the phase's index and its name.
        var again = InfoNamed("CT_Note_Choice02_Reply_Info");
        Assert.Equal("EDID,ENAM,TRDA,NAM1,NAM2,NAM3,NAM4,TSCE,INTV,NAM0,INAM", string.Join(",", again.Select(f => f.Sig)));
        Assert.Equal(BitConverter.GetBytes(Records(bytes, "SCEN").Single().FormId)[..3], Low(again.Single(f => f.Sig == "TSCE").Data));
        Assert.Equal(U32(2), again.Single(f => f.Sig == "INTV").Data);
        Assert.Equal("Loop01\0", Encoding.ASCII.GetString(again.Single(f => f.Sig == "NAM0").Data));
        Assert.All(infos, r => Assert.Equal(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, r.Fields[2].Data[..4]));   // no emotion
    }

    [Fact]
    public void ConversationRecordsCanBeLocked()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        var (mod, _, _, _) = Sample(4);
        Assert.Equal(0, IdLock.Apply(mod, lockPath).Moved);
        var ids = mod.EnumerateMajorRecords().ToDictionary(r => r.EditorID!, r => r.FormKey);
        Assert.Contains("CT_Note_Choice04_Reply_Info", ids.Keys);
        var (moved, _, _, _) = Sample(4, extraFirst: true);
        Assert.True(IdLock.Apply(moved, lockPath).Moved > 0);
        using var game = new GameData(t.Path);
        var back = StarfieldMod.CreateFromBinaryOverlay(Write(moved, t, game), StarfieldRelease.Starfield);
        foreach (var r in back.EnumerateMajorRecords().Where(r => ids.ContainsKey(r.EditorID!)))
            Assert.Equal(ids[r.EditorID!].ID, r.FormKey.ID);
        var q = back.Quests.Single();
        var choice = q.Scenes.Single().Actions!.OfType<IPlayerDialogueSceneActionGetter>().Single();
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(AllChoices[i].Player, Text(q, choice.DialogueList[i].PlayerChoice));
            Assert.Equal(AllChoices[i].Reply, Text(q, choice.DialogueList[i].NpcResponse));
        }
    }

    [Fact]
    public void ConversationMistakesThrowAndAddNothing()
    {
        var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
        var kw = mod.Keywords.AddNew("CT_Kw").ToLink();
        var q = Quests.Basic(mod, "CT_Q");
        Quests.Stage(mod, q, 10, startUp: true);
        var a = Quests.FindAlias(q, "A", kw);
        var other = Quests.FindAlias(Quests.Basic(mod, "CT_Other"), "X", kw);
        string[] hi = ["Hi."];
        Choice[] two = [new("Yes.", "Good.", Goodbye: true), new("No.", "Fine.", Goodbye: true)];
        int Count() => mod.EnumerateMajorRecords().Count();
        var before = Count();
        string Refuse(Action make) => Assert.Throws<ArgumentException>(make).Message;

        Assert.Contains("at least one choice", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, [])));
        Assert.Contains("10 choices", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, Enumerable.Range(1, 10).Select(i => new Choice($"P{i}", $"R{i}")))));
        Assert.Contains("opening line", Refuse(() => Quests.Conversation(mod, q, "C", a, [], two)));
        Assert.Contains("opening line", Refuse(() => Quests.Conversation(mod, q, "C", a, [" "], two)));
        Assert.Contains("is not on CT_Q", Refuse(() => Quests.Conversation(mod, q, "C", other, hi, two)));
        Assert.Contains("no stage 99", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, two, endStage: 99)));
        Assert.Contains("no stage 98", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, [new("Yes.", "Good.", SetStage: 98)])));
        Assert.Contains("choice 2", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, [new("Yes.", "Good."), new("", "Fine.")])));
        Assert.Contains("choice 1", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, [new("Yes.", " ")])));
        Assert.Contains("talk-menu", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, two, talkMenu: new TalkMenu("Hey."), beginOnQuestStart: true)));
        Assert.Contains("prompt", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, two, talkMenu: new TalkMenu(""))));
        Assert.Contains("EditorID", Refuse(() => Quests.Conversation(mod, q, " ", a, hi, two)));
        var stuck = Refuse(() => Quests.Conversation(mod, q, "C", a, hi, [new("Who?", "Him."), new("Why?", "Because.")]));
        Assert.Contains("never leave", stuck);
        Assert.Contains("Goodbye: true", stuck);
        foreach (var bad in new[] { "", "a b", "caf\u00e9", "A-1" })
            Assert.Contains("the Id of choice 2", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, [two[0], two[1] with { Id = bad }])));
        Assert.Contains("choices 1 and 2 have the same Id", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, [two[0] with { Id = "End" }, two[1] with { Id = "end" }])));
        mod.Keywords.AddNew("c_choice02_reply_INFO");                                 // a made name, other case, any record
        before = Count();
        Assert.Contains("c_choice02_reply_INFO (Keyword)", Refuse(() => Quests.Conversation(mod, q, "C", a, hi, two)));
        mod.Keywords.AddNew("D_Prompt");                                              // only a talk-menu entry makes _Prompt
        before = Count();
        Assert.Contains("D_Prompt", Refuse(() => Quests.Conversation(mod, q, "D", a, hi, two, talkMenu: new TalkMenu("Hey."))));
        Assert.Equal(before, Count());
        Assert.Empty(q.Scenes);
        Assert.Empty(q.DialogTopics);

        Quests.Conversation(mod, q, "D", a, hi, two);                                 // no talk menu: no _Prompt name
        Assert.Contains("already has a record named D", Refuse(() => Quests.Conversation(mod, q, "d", a, hi, two)));
        Assert.Equal(1u, Quests.Conversation(mod, q, "E", a, hi, Enumerable.Range(1, 9).Select(i => new Choice($"P{i}", $"R{i}", Goodbye: i == 9))).Index);
    }

    [Fact]
    public void ConversationRefusesAStageItCantStoreAndAddsNothing()
    {
        var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
        var kw = mod.Keywords.AddNew("CT_Kw").ToLink();
        var q = Quests.Basic(mod, "CT_Q");
        Quests.Stage(mod, q, 32767);
        Quests.Stage(mod, q, 40000);
        var a = Quests.FindAlias(q, "A", kw);
        var before = mod.EnumerateMajorRecords().Count();
        var end = Assert.Throws<ArgumentException>(() => Quests.Conversation(mod, q, "C", a, ["Hi."], [new("Yes.", "Good.", Goodbye: true)], endStage: 40000));
        Assert.Contains("stage 40000", end.Message);
        Assert.Contains("32767", end.Message);
        var choice = Assert.Throws<ArgumentException>(() => Quests.Conversation(mod, q, "C", a, ["Hi."],
            [new("Yes.", "Good."), new("No.", "Fine.", SetStage: 40000)]));
        Assert.Contains("choice 2", choice.Message);
        Assert.Contains("32767", choice.Message);
        Assert.Equal(before, mod.EnumerateMajorRecords().Count());
        Assert.Empty(q.Scenes);
        Quests.Conversation(mod, q, "C", a, ["Hi."], [new("Yes.", "Good.", SetStage: 32767)], endStage: 32767);
    }

    [Fact]
    public void ConversationRefusesAQuestFromAMaster()
    {
        var master = Plugin.New("Master.esm", PluginStyle.Full, "test", "quests");
        var kw = master.Keywords.AddNew("CT_Kw").ToLink();
        var vq = Quests.Basic(master, "CT_Vanilla");
        Quests.FindAlias(vq, "A", kw);
        var mod = Plugin.New("Mod.esm", PluginStyle.Light, "test", "quests");
        var o = mod.Quests.GetOrAddAsOverride((IQuestGetter)vq);
        var e = Assert.Throws<ArgumentException>(() =>
            Quests.Conversation(mod, o, "CT_New", o.Aliases!.OfType<QuestReferenceAlias>().Single(), ["Hi."], [new("Yes.", "Good.")]));
        Assert.Contains("Master.esm", e.Message);
        Assert.Empty(o.Scenes);
    }

    [Fact]
    public void ConditionHelpersMakeTheVanillaConditions()
    {
        var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
        var q = Quests.Basic(mod, "CT_Q");
        var g = mod.Globals.AddNew("CT_Global");
        var npc = mod.Npcs.AddNew("CT_Npc");
        var kw = mod.Keywords.AddNew("CT_Kw").ToLink();
        var alias = Quests.FindAlias(q, "A", kw);
        Quests.FindAlias(q, "B", kw);
        var b = Quests.FindAlias(q, "C", kw);

        IsStage(Conditions.StageDone(q.ToLink(), 20), q.FormKey, 20, 1);
        IsStage(Conditions.StageNotDone(q.ToLink(), 30), q.FormKey, 30, 0);

        var isActor = Conditions.IsActor(npc.ToLink());
        var id = Assert.IsType<GetIsIDConditionData>(isActor.Data);
        Assert.Equal(npc.FormKey, id.FirstParameter.Link.FormKey);
        Assert.Equal(Condition.RunOnType.Subject, id.RunOnType);
        Assert.Equal(1f, ((ConditionFloat)isActor).ComparisonValue);

        var isAlias = Conditions.IsAliasRef(b);
        Assert.Equal(2, Assert.IsType<GetIsAliasRefConditionData>(isAlias.Data).FirstParameter);
        Assert.Equal(1f, ((ConditionFloat)isAlias).ComparisonValue);
        Assert.Equal(0, ((GetIsAliasRefConditionData)Conditions.IsAliasRef(alias).Data).FirstParameter);

        var global = Conditions.GlobalValue(g.ToLink(), CompareOperator.GreaterThanOrEqualTo, 2);
        Assert.Equal(g.FormKey, Assert.IsType<GetGlobalValueConditionData>(global.Data).FirstParameter.Link.FormKey);
        Assert.Equal(CompareOperator.GreaterThanOrEqualTo, global.CompareOperator);
        Assert.Equal(2f, ((ConditionFloat)global).ComparisonValue);
        Assert.All([isActor, isAlias, global], c => Assert.Equal((Condition.Flag)0, c.Flags));
    }

    [Fact]
    public void SharedConditionsAreCopiedPerRecord()
    {
        // One list passed to two choices and the talk menu: each record gets its own copies, so editing one later
        // can't change the others.
        var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
        var kw = mod.Keywords.AddNew("CT_Kw").ToLink();
        var q = Quests.Basic(mod, "CT_Q");
        Quests.Stage(mod, q, 20);
        var a = Quests.FindAlias(q, "A", kw);
        Condition[] shared = [Conditions.StageDone(q.ToLink(), 20)];
        var s = Quests.Conversation(mod, q, "C", a, ["Hi."], [new("Yes.", "Good.", Show: shared), new("No.", "Fine.", Show: shared, Goodbye: true)],
            talkMenu: new TalkMenu("Hey.", shared));
        var used = q.DialogTopics.SelectMany(d => d.Responses).SelectMany(r => r.Conditions).Concat(s.Conditions).ToList();
        Assert.Equal(4, used.Count);                                                  // 2 choices + GetIsAliasRef + 1
        Assert.DoesNotContain(used, c => ReferenceEquals(c, shared[0]));
        Assert.Equal(used.Count, used.Distinct(ReferenceEqualityComparer.Instance).Count());
    }

    [Fact]
    public void AScriptStartedSceneLeavesItsQuestRunning()
    {
        // Neither helper sets 0x2 ("Stop quest on end") on a scene that a script starts.
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = Plugin.New("ConvTest.esm", PluginStyle.Light, "test", "conversations");
        var kw = mod.Keywords.AddNew("CT_Kw").ToLink();
        var q = Quests.Basic(mod, "CT_Q");
        var (a, b) = (Quests.FindAlias(q, "A", kw), Quests.FindAlias(q, "B", kw));
        Quests.Scene(mod, q, "CT_Scene", a, b, [new SceneLine(0, "Hi.")], beginOnQuestStart: false);
        Quests.Conversation(mod, q, "CT_Talk", a, ["Hi."], [new("Bye.", "Bye.", Goodbye: true)]);
        var flags = Records(File.ReadAllBytes(Write(mod, t, game)), "SCEN").Select(s => s.Fields.First(f => f.Sig == "FNAM").Data);
        Assert.Equal([0u, 0x10u], flags.Select(d => BitConverter.ToUInt32(d)).Order());
    }

    [Fact]
    public void ASceneOnlyBuildKeepsItsBytes()
    {
        // Quests.Scene's output before the conversation helper (pinned 2026-12-18 from tools 6a019ab): the helper
        // shares its topic and response making, so a builder that uses only Quests.Scene must still get these bytes.
        // 0.12.1: a new hash, because the scene flag 0x2 is gone; with it put back, the file has the old hash.
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var (mod, _, _) = SceneSample();
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Write(mod, t, game))));
        Assert.Equal("44ACE07EDC3088BB0592DB4A504AF1C5526C16B5846F1A53133B46CFFC061212", hash);
    }
}

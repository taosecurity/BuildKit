// Conversations with player choices : a scene where the speaker talks, then the player picks a reply
// and the speaker answers it, either as an entry in the speaker's talk menu or started by the quest. Field order and
// fixed values copy the vanilla layout (Starfield.esm scenes
// FFNeonZ09_010_TL_QuestStart 05798A, CREW_EliteCrew_RosieTannehill_TopLevel_Family 000856 and
// OE_CECSuperfan_Scene_Reconsider 006E06; responses 006E29 and 015B61):
//   SCEN   FNAM 0x2814 for a talk-menu entry (see TalkMenuSceneFlags), otherwise 0x10, the player dialogue flag
//          (| BeginOnQuestStart); one phase per action;
//          actors: the speaker, plus the player (ID -2) on a talk-menu entry, each LNAM 8, DNAM 0x10A
//   actions  talk menu only: the player's line (ANAM 0, ALID -2, no head tracking); the speaker's opening lines
//          (ANAM 0, head tracking the player, HTID -2); the choice (ANAM 3: ALID and DTGT the speaker, HTID -2, one
//          ESCE player topic and ESCS reply topic per choice, closing ANAM)
//   tail   PNAM, INAM, VNAM, CTDA (talk menu: GetIsAliasRef(speaker) == 1, then the TalkMenu's own), SCQS, BOLV, XNAM
//   INFO   a choice's conditions on the player's line (CTDA), a choice's stage on the speaker's reply (TIQS, on begin -1);
//          the reply to a question starts the same scene again at the choice's phase (TSCE the scene, INTV the phase's
//          index, NAM0 its name "Loop01"), as 03C672 does in 05798A
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace BuildKit;

/// <summary>One player reply of a <see cref="Quests.Conversation"/>: what the player says and what the speaker answers.
/// With <paramref name="SetStage"/> (a quest stage set when the answer ends) or <paramref name="Goodbye"/> the
/// conversation ends after the answer; without either the choice is a question, and the player comes back to the same
/// choices. <paramref name="Show"/> = conditions that hide the reply while any of them is false (all must hold unless a
/// condition has the OR flag). <paramref name="Id"/> = a short name (letters, digits and _) used in the EditorIDs of the
/// two lines instead of the choice's position, so <see cref="IdLock"/> keeps their FormIDs when choices are added or
/// moved.</summary>
public record Choice(string Player, string Reply, ushort? SetStage = null, IEnumerable<Condition>? Show = null,
    bool Goodbye = false, string? Id = null)
{
    /// <summary>The conversation is over after this choice's answer.</summary>
    internal bool Ends => SetStage != null || Goodbye;
}

/// <summary>Makes a <see cref="Quests.Conversation"/> an entry in the speaker's talk menu: <paramref name="Prompt"/> is
/// the player's line the menu shows, and the entry shows only while every condition in <paramref name="When"/> holds
/// (for example <see cref="Conditions.StageDone"/> 20 and <see cref="Conditions.StageNotDone"/> 30).</summary>
public record TalkMenu(string Prompt, IEnumerable<Condition>? When = null);

/// <summary>The conditions quests use most, as vanilla writes them (run on Subject, the character spoken to or the
/// alias being filled). Any Mutagen <see cref="Condition"/> can be used as well.</summary>
public static class Conditions
{
    /// <summary>GetStageDone(quest, stage) == 1: the stage has been set.</summary>
    public static Condition StageDone(IFormLinkGetter<IQuestGetter> quest, ushort stage) => Stage(quest, stage, 1);

    /// <summary>GetStageDone(quest, stage) == 0: the stage has not been set.</summary>
    public static Condition StageNotDone(IFormLinkGetter<IQuestGetter> quest, ushort stage) => Stage(quest, stage, 0);

    /// <summary>GetIsID(npc) == 1: the subject is this character.</summary>
    public static Condition IsActor(IFormLinkGetter<INpcGetter> npc)
    {
        var d = new GetIsIDConditionData { RunOnType = Condition.RunOnType.Subject };
        d.FirstParameter.Link.SetTo(npc.FormKey);
        return Is(d, CompareOperator.EqualTo, 1);
    }

    /// <summary>GetIsAliasRef(alias) == 1: the subject is the reference in this alias of the condition's own quest.</summary>
    public static Condition IsAliasRef(QuestReferenceAlias alias) =>
        Is(new GetIsAliasRefConditionData { RunOnType = Condition.RunOnType.Subject, FirstParameter = checked((int)alias.ID) },
            CompareOperator.EqualTo, 1);

    /// <summary>GetGlobalValue(global) compared with <paramref name="value"/>.</summary>
    public static Condition GlobalValue(IFormLinkGetter<IGlobalGetter> global, CompareOperator op, float value)
    {
        var d = new GetGlobalValueConditionData { RunOnType = Condition.RunOnType.Subject };
        d.FirstParameter.Link.SetTo(global.FormKey);
        return Is(d, op, value);
    }

    static Condition Stage(IFormLinkGetter<IQuestGetter> quest, ushort stage, float done)
    {
        var d = new GetStageDoneConditionData { RunOnType = Condition.RunOnType.Subject, SecondParameter = stage };
        d.FirstParameter.Link.SetTo(quest.FormKey);
        return Is(d, CompareOperator.EqualTo, done);
    }

    static Condition Is(ConditionData data, CompareOperator op, float value) =>
        new ConditionFloat { CompareOperator = op, ComparisonValue = value, Data = data };
}

public static partial class Quests
{
    /// <summary>The most choices one conversation offers: the longest list in the vanilla scenes sampled (9, in
    /// BQ01_Scene_LINK_0420_Ellie_Motive).</summary>
    public const int MaxChoices = 9;

    /// <summary>Scene flags of a talk-menu entry, as a talk-menu scene that was played in the game has them. By
    /// number, because Mutagen 0.55.0 has some names wrong: 0x4 top level topics on end, 0x10 player dialogue, 0x800 no follower idle
    /// chatter, 0x2000 top level.</summary>
    const Scene.Flag TalkMenuSceneFlags = (Scene.Flag)0x2814;

    /// <summary>Scene actor behavior flags of every vanilla choice scene sampled (DNAM 0x10A: death end, combat end and
    /// a bit above Mutagen's named flags).</summary>
    const SceneActor.BehaviorFlag ConversationActorBehavior = (SceneActor.BehaviorFlag)0x10A;

    /// <summary>The name of the choice's phase when a question comes back to it: the most used one in vanilla.</summary>
    const string LoopPhase = "Loop01";

    /// <summary>The player's alias ID in a scene (stored 0xFFFFFFFE).</summary>
    const int PlayerAliasId = -2;

    /// <summary>A conversation with player choices in <paramref name="quest"/>, a quest this plugin makes (a master's
    /// quest is refused). <paramref name="speaker"/> (a reference alias of the quest) says each line of
    /// <paramref name="opening"/>, one phase each; then the player picks one of <paramref name="choices"/> (1 to
    /// <see cref="MaxChoices"/>) and the speaker says that choice's reply. A choice's SetStage is set when its reply
    /// ends (no script needed). A choice that sets a stage or has Goodbye ends the conversation; any other is a question,
    /// after which the player gets the same choices again. At least one choice must end it, and one that does must be on
    /// show at any time: BuildKit doesn't check the Show conditions, and a player who sees only questions can't leave.
    /// talkMenu = an entry in the speaker's talk menu: the player says the prompt first, and the entry shows only
    /// while the speaker is talked to and talkMenu.When holds. Without it, start the scene from a fragment with
    /// <c>Scene.Start()</c>, or with beginOnQuestStart when the quest starts (refused together with talkMenu).
    /// The quest goes on when the scene ends; the scene stops when the quest stops. endStage = the quest stage set when the scene ends (it must exist on the quest). Stages a
    /// conversation sets go up to 32767.
    /// key = a fixed FormID for the scene. Its topics and responses get the next free ones, with the EditorIDs
    /// <c>&lt;editorId&gt;_Prompt</c>, <c>_Line01</c>, <c>_Choice01_Player</c> and <c>_Choice01_Reply</c> (with an Id
    /// <c>_Choice_&lt;Id&gt;_Player</c> and <c>_Reply</c>; each with an <c>_Info</c> response) and so on, so <see cref="IdLock"/> can lock them; a name already in the plugin, in any
    /// case, is refused. text = how to make the text (default: <see cref="Localized.For"/>). The lines have no voice
    /// files, so they show as subtitles.</summary>
    public static Scene Conversation(StarfieldMod mod, Quest quest, string editorId, QuestReferenceAlias speaker,
        IEnumerable<string> opening, IEnumerable<Choice> choices, ushort? endStage = null, TalkMenu? talkMenu = null,
        bool beginOnQuestStart = false, FormKey? key = null, Func<string, TranslatedString>? text = null,
        ushort? formVersion = Plugin.CkFormVersion)
    {
        if (string.IsNullOrWhiteSpace(editorId)) throw new ArgumentException("A conversation needs an EditorID.", nameof(editorId));
        var name = GameData.Printable(editorId);
        if (quest.FormKey.ModKey != mod.ModKey)
            throw new ArgumentException(
                $"Quests.Conversation adds scenes only to quests this plugin makes; {GameData.Printable(quest.EditorID ?? "")} comes from " +
                $"{GameData.Printable(quest.FormKey.ModKey.FileName)}, and its override holds none of that quest's scenes, so the new " +
                "scene's number could clash with one of them.", nameof(quest));
        if (!HasAlias(quest, speaker))
            throw new ArgumentException($"Alias \"{speaker.Name}\" is not on {quest.EditorID}: add it first.", nameof(speaker));
        var lines = opening.ToList();
        if (lines.Count == 0)
            throw new ArgumentException($"Conversation \"{name}\" needs at least one opening line for the speaker before the choice.", nameof(opening));
        if (lines.FindIndex(string.IsNullOrWhiteSpace) is var blank and >= 0)
            throw new ArgumentException($"Conversation \"{name}\": opening line {blank + 1} is empty; give the speaker's text.", nameof(opening));
        var list = choices.ToList();
        if (list.Count == 0) throw new ArgumentException($"Conversation \"{name}\" needs at least one choice.", nameof(choices));
        if (list.Count > MaxChoices)
            throw new ArgumentException($"Conversation \"{name}\" has {list.Count} choices; the most one conversation offers is " +
                $"{MaxChoices} (the longest vanilla list). Split it into two conversations.", nameof(choices));
        for (var i = 0; i < list.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(list[i].Player) || string.IsNullOrWhiteSpace(list[i].Reply))
                throw new ArgumentException($"Conversation \"{name}\": choice {i + 1} needs both the player's line and the speaker's reply.", nameof(choices));
            if (list[i].SetStage is { } cs && !quest.Stages.Any(s => s.Index == cs))
                throw new ArgumentException($"{quest.EditorID} has no stage {cs} (set by choice {i + 1} of \"{name}\"): add it with Quests.Stage first.", nameof(choices));
            if (list[i].SetStage is { } high) CheckSceneStage(high, $"the stage set by choice {i + 1}", editorId, nameof(choices));
            if (list[i].Id is { } id && (id == "" || !id.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_')))
                throw new ArgumentException($"Conversation \"{name}\": the Id of choice {i + 1}, \"{GameData.Printable(id)}\", becomes part of " +
                    "EditorIDs: use letters, digits and _ only, or leave it out.", nameof(choices));
            if (list[i].Id is { } own && list.FindIndex(x => string.Equals(x.Id, own, StringComparison.OrdinalIgnoreCase)) is var first && first < i)
                throw new ArgumentException($"Conversation \"{name}\": choices {first + 1} and {i + 1} have the same Id, \"{own}\" " +
                    "(Ids must differ even in case): give one of them another.", nameof(choices));
        }
        if (!list.Any(c => c.Ends))
            throw new ArgumentException($"Conversation \"{name}\" has only questions, which all come back to the choices, so the player " +
                "could never leave it: give one choice a SetStage or Goodbye: true.", nameof(choices));
        if (endStage is { } es && !quest.Stages.Any(s => s.Index == es))
            throw new ArgumentException($"{quest.EditorID} has no stage {es}: add it with Quests.Stage first.", nameof(endStage));
        if (endStage is { } highEnd) CheckSceneStage(highEnd, "the end stage", editorId, nameof(endStage));
        if (talkMenu != null && beginOnQuestStart)
            throw new ArgumentException($"Conversation \"{name}\" is a talk-menu entry, which the player starts from the speaker's " +
                "dialogue menu, so it can't also begin when the quest starts: drop beginOnQuestStart or talkMenu.", nameof(beginOnQuestStart));
        if (talkMenu != null && string.IsNullOrWhiteSpace(talkMenu.Prompt))
            throw new ArgumentException($"Conversation \"{name}\": the talk-menu prompt is empty; give the line the player picks in the menu.", nameof(talkMenu));
        var names = new List<string> { editorId };
        if (talkMenu != null) names.AddRange([$"{editorId}_Prompt", $"{editorId}_Prompt_Info"]);
        for (var i = 1; i <= lines.Count; i++) names.AddRange([$"{editorId}_Line{i:D2}", $"{editorId}_Line{i:D2}_Info"]);
        string ChoiceName(int i) => list[i].Id is { } own ? $"{editorId}_Choice_{own}" : $"{editorId}_Choice{i + 1:D2}";
        for (var i = 0; i < list.Count; i++)
            foreach (var part in new[] { "Player", "Reply" }) names.AddRange([$"{ChoiceName(i)}_{part}", $"{ChoiceName(i)}_{part}_Info"]);
        CheckNewNames(mod, names, "Quests.Conversation", editorId);

        var scene = new Scene(key ?? mod.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = editorId };
        if (formVersion is { } fv) scene.FormVersion = fv;
        scene.Flags = talkMenu != null
            ? TalkMenuSceneFlags
            : (beginOnQuestStart ? Mutagen.Bethesda.Starfield.Scene.Flag.BeginOnQuestStart : 0)
              | (Scene.Flag)0x10;   // player dialogue (Mutagen 0.55.0 calls it Interruptable); not 0x2, see Quests.Scene
        scene.Actions = new ExtendedList<ASceneAction>();   // null in a new Scene (Mutagen 0.54.4 and 0.55.0)
        var speakerId = checked((int)speaker.ID);
        scene.Actors.Add(new SceneActor { ID = speaker.ID, Flags = SceneActor.Flag.NoCommandState, BehaviorFlags = ConversationActorBehavior });
        if (talkMenu != null)
            scene.Actors.Add(new SceneActor { ID = unchecked((uint)PlayerAliasId), Flags = SceneActor.Flag.NoCommandState, BehaviorFlags = ConversationActorBehavior });

        void Say(int alias, string lineId, string said, HeadTracking lookAt)
        {
            var (topic, _) = SceneTopic(mod, quest, lineId, said, text, formVersion);
            AddAction(scene, new DialogueSceneAction
            {
                AliasID = alias, Topic = new FormLinkNullable<IDialogTopicGetter>(topic.FormKey), LoopingMax = 10f, LoopingMin = 1f, HNAM = lookAt,
            });
        }
        if (talkMenu != null) Say(PlayerAliasId, $"{editorId}_Prompt", talkMenu.Prompt, new HeadTracking());
        for (var i = 0; i < lines.Count; i++) Say(speakerId, $"{editorId}_Line{i + 1:D2}", lines[i], LookAtPlayer());

        var choicePhase = scene.Phases.Count;   // the choice's action, added last, gets this phase
        var pick = new PlayerDialogueSceneAction { AliasID = speakerId, DialogueTargetActor = speakerId, HNAM = LookAtPlayer() };
        for (var i = 0; i < list.Count; i++)
        {
            var c = list[i];
            var choiceId = ChoiceName(i);
            var (player, playerInfo) = SceneTopic(mod, quest, choiceId + "_Player", c.Player, text, formVersion);
            playerInfo.Conditions.AddRange(Copies(c.Show));
            var (reply, replyInfo) = SceneTopic(mod, quest, choiceId + "_Reply", c.Reply, text, formVersion);
            if (c.SetStage is { } st) replyInfo.SetParentQuestStage = new DialogSetParentQuestStage { OnBegin = -1, OnEnd = checked((short)st) };
            if (!c.Ends)
            {
                replyInfo.StartScene.SetTo(scene.FormKey);                                 // TSCE
                replyInfo.INTV = BitConverter.GetBytes((uint)choicePhase);
                replyInfo.StartScenePhase = LoopPhase;                                     // NAM0
            }
            pick.DialogueList.Add(new PlayerDialogueSceneActionItem
            {
                PlayerChoice = new FormLinkNullable<IDialogTopicGetter>(player.FormKey),   // ESCE
                NpcResponse = new FormLink<IDialogTopicGetter>(reply.FormKey),             // ESCS
            });
        }
        AddAction(scene, pick);
        if (list.Any(c => !c.Ends)) scene.Phases[choicePhase].Name = LoopPhase;

        scene.Quest = new FormLinkNullable<IQuestGetter>(quest.FormKey);
        scene.LastActionIndex = (uint)scene.Actions.Count;
        scene.VNAM = SceneVnam;
        if (talkMenu != null)
        {
            scene.Conditions.Add(Conditions.IsAliasRef(speaker));   // every vanilla talk-menu entry checks who is spoken to
            scene.Conditions.AddRange(Copies(talkMenu.When));
        }
        if (endStage is { } end) scene.SetParentQuestStage = new SceneSetParentQuestStage { OnBegin = -1, OnEnd = checked((short)end) };
        scene.BOLV = Array.Empty<byte>();
        scene.Index = Quests.NextSceneIndex(quest);
        quest.Scenes.Add(scene);
        return scene;
    }

    /// <summary>Adds <paramref name="action"/> in a phase of its own, numbered after the actions before it.</summary>
    static void AddAction(Scene scene, ASceneAction action)
    {
        var phase = (uint)scene.Phases.Count;
        scene.Phases.Add(new ScenePhase { Name = "", EditorWidth = 500 });
        action.Name = "";
        action.Index = (uint)scene.Actions!.Count + 1;
        action.Flags = 0;
        action.StartPhase = phase;
        action.EndPhase = phase;
        scene.Actions.Add(action);
    }

    /// <summary>Head tracking on the player (HTID -2), as on the speaker's lines and the choice in vanilla.</summary>
    static HeadTracking LookAtPlayer() => new() { Aliases = new ExtendedList<int> { PlayerAliasId } };

    /// <summary>Own copies of the caller's conditions, so one list can serve several records.</summary>
    static IEnumerable<Condition> Copies(IEnumerable<Condition>? conditions) =>
        (conditions ?? []).Select(c => (Condition)c.DeepCopy());
}

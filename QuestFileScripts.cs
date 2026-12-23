// The Papyrus a quest file needs. The lines are those of a small
// made-up quest's scripts that were played in the game; README.md, "Quest files", says what was not played.
//   QuestFile:<quest EditorID>Script         on the quest: OnStageSet does what a stage's "do" and "end" say; the reads, the
//                                            deaths and the checks of "when" set stages
//   QuestFile:<quest EditorID>PlayerScript   on the Player alias, only for "arrives" and "has": tells the quest script where the
//                                            player is and what was picked up
//   QuestFile:<quest EditorID>ItemScript     on the alias of each item that a stage waits to be read and a character carries, or no stage gives:
//                                            tells the quest script. The game's own quests watch such an item from its alias (RI02's
//                                            dossiers); registering for its OnRead from the quest's script failed in play.
// Of the file's texts only "papyrus" lines go into a script. The rest are its ids (letters, digits and _) and its numbers.
using System.Globalization;
using System.Text;

namespace BuildKit;

/// <summary>A script this file makes: where it is attached (as one of the modder's own would be), at least once, and its source.</summary>
internal sealed record QuestFileMadeScript(List<QuestFileScript> Attach, string Source);

internal sealed class QuestFileScripts
{
    /// <summary>In every source BuildKit makes, the terminals' fragments too.</summary>
    internal const string Marker = "Made by BuildKit";
    /// <summary>Seconds before a message, so the pickup notices are gone (as played in an ending stage).</summary>
    const string MessageDelay = "3.0";
    /// <summary>Brought characters stand 4 m apart (as played) in rows of five, the first row 12 m ahead of the player.</summary>
    const int RowOf = 5;
    /// <summary>Of the stage that is being written: how many characters and terminals it brings, and how many have their place.</summary>
    int toBring, brought, toPlace, placedSoFar;

    readonly QuestFileModel file;
    readonly string questScript;
    readonly StringBuilder text = new();
    readonly List<QuestFileProperty> properties = [];
    readonly List<string> variables = [];

    QuestFileScripts(QuestFileModel file) => (this.file, questScript) = (file, QuestScriptName(file));

    static string QuestScriptName(QuestFileModel file) => $"QuestFile:{file.Prefix}{file.QuestId}Script";
    static string PlayerScriptName(QuestFileModel file) => $"QuestFile:{file.Prefix}{file.QuestId}PlayerScript";
    static string ItemScriptName(QuestFileModel file) => $"QuestFile:{file.Prefix}{file.QuestId}ItemScript";

    /// <summary>Where a script's source goes under the script source folder.</summary>
    internal static string SourcePath(string scriptName) => Path.Combine(scriptName.Split(':')) + ".psc";

    /// <summary>The sources a build of this file could have made before, needed now or not.</summary>
    internal static IEnumerable<string> PossiblePaths(QuestFileModel file) => [SourcePath(QuestScriptName(file)), SourcePath(PlayerScriptName(file)), SourcePath(ItemScriptName(file))];

    /// <summary>The start of a log line, such as [MYM].</summary>
    internal static string LogMark(QuestFileModel file) => $"[{file.Prefix.TrimEnd('_')}]";

    /// <summary>The scripts the file needs. None when the modder's own script is on the quest and no stage has a "do" or a "when":
    /// then that script does the quest's work, its ending too.</summary>
    internal static List<QuestFileMadeScript> Make(QuestFileModel file)
    {
        if (file.Stages.All(s => s.When == null && s.Do.Count == 0) && file.Scripts.Any(s => s.On == "quest")) return [];
        var made = new List<QuestFileMadeScript> { new QuestFileScripts(file).QuestScript() };
        if (Whens(file, "arrives", "has").Any()) made.Add(new QuestFileScripts(file).PlayerScript());
        var maker = new QuestFileScripts(file);
        if (file.Items.Where(i => maker.IsWatchedOnAlias(i.Id)).Select(i => i.Id).ToList() is { Count: > 0 } watched) made.Add(maker.ItemScript(watched));
        return made;
    }

    static IEnumerable<(QuestFileStage Stage, QuestFileWhen When)> Whens(QuestFileModel file, params string[] kinds) =>
        file.Stages.Where(s => s.When is { } when && kinds.Contains(when.Kind)).Select(s => (s, s.When!));

    // ---- writing ----

    void Line(int tabs, string line) => text.Append('\t', tabs).Append(line).Append("\r\n");
    void Line(string line = "") => Line(0, line);

    static string N(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>The name of a property, which is declared the first time it is used.</summary>
    string Property(string type, string name, string kind, string value)
    {
        if (properties.All(p => p.Name != name))
        {
            properties.Add(new(0, name, kind, value));
            variables.Add($"{type} Property {name} Auto Const Mandatory");
        }
        return name;
    }

    string Record(string type, string id) => Property(type, "Record_" + id, "record", id);
    string Alias(string name) => Property("ReferenceAlias", "Alias_" + name, "alias", name);

    /// <summary>A variable that keeps a reference the script made.</summary>
    string Kept(string name)
    {
        var line = $"ObjectReference {name}";
        if (!variables.Contains(line)) variables.Add(line);
        return name;
    }

    /// <summary>The aliases of a character: its own name, or one with a number for each new one of a group.</summary>
    List<string> AliasesOf(string id)
    {
        var character = file.Characters.First(c => c.Id == id);
        return character.Template == null ? [Alias(id)] : Enumerable.Range(1, character.Count).Select(i => Alias($"{id}{i:D2}")).ToList();
    }

    QuestFileMadeScript Finish(string name, IEnumerable<string> on, string extends, IEnumerable<string> about)
    {
        var head = new StringBuilder();
        head.Append($"Scriptname {name} extends {extends}\r\n");
        head.Append($"{{{Marker} from a quest file. Don't change this script: the next build writes it again.\r\n");
        head.Append(string.Join("\r\n", about)).Append("}\r\n\r\n");
        foreach (var variable in variables.OrderBy(v => !v.Contains(" Property "))) head.Append(variable).Append("\r\n");
        if (variables.Count > 0) head.Append("\r\n");
        return new(on.Select(o => new QuestFileScript(0, name, o, properties)).ToList(), head.ToString() + text.ToString().TrimEnd('\r', '\n') + "\r\n");
    }

    // ---- the quest's script ----

    bool IsBrought(string character) => file.Stages.Any(s => s.Do.Any(a => a.Kind == "bring" && a.Name == character));
    bool IsRead(string item) => Whens(file, "read").Any(w => w.When.Name == item);
    bool IsGiven(string item) => file.Stages.Any(s => s.Do.Any(a => a.Kind == "give" && a.Name == item));
    /// <summary>A stage waits for it to be read, and it comes from a character's inventory or from the modder's own code: the script
    /// on its alias notices that. Of an item that a stage gives, the quest's script does.</summary>
    bool IsWatchedOnAlias(string item) => IsRead(item) && (!IsGiven(item) || file.Items.Any(i => i.Id == item && i.CarriedBy != null));
    bool IsKilled(string character) => Whens(file, "killed").Any(w => w.When.Name == character);

    QuestFileMadeScript QuestScript()
    {
        // The debug option comes first among the properties, as in a script that was played.
        var debug = file.DebugGroup == null ? null : Record("GameplayOption", QuestFileRules.DebugOption);
        // Two, because OnStageSet can come after the check that set the ending: EndIsSet stops the checks at once, QuestOver the stages.
        variables.Add("Bool QuestOver = false");
        variables.Add("Bool EndIsSet = false");
        var checks = new List<string>();
        if (Whens(file, "arrives").Any()) checks.Add("CheckPlace(Game.GetPlayer().GetCurrentLocation())");
        if (Whens(file, "has").Any()) checks.Add("CheckItems()");
        if (Whens(file, "read").Any()) checks.Add("CheckRead()");
        if (Whens(file, "killed").Any()) checks.Add("CheckKilled()");

        Line("Event OnQuestInit()");
        Line(1, "Log(\"the quest started\")");
        foreach (var character in file.Characters.Where(c => IsKilled(c.Id) && !IsBrought(c.Id)))
            foreach (var alias in AliasesOf(character.Id)) Line(1, $"WatchDeath({alias})");
        if (Whens(file, "killed").Any()) Line(1, "CheckKilled()");
        Line("EndEvent");
        Line();

        var busy = file.Stages.Where(s => s.Do.Count > 0 || s.End != StageEnd.None).ToList();
        Line("Event OnStageSet(int auiStageID, int auiItemID)");
        Line(1, "Log(\"stage \" + auiStageID + \" is set\")");
        // The terminal that ended the quest is still there, and another entry of it may set a stage.
        Line(1, "If QuestOver");
        Line(2, "Return");
        Line(1, "EndIf");
        foreach (var (stage, i) in busy.Select((s, i) => (s, i)))
        {
            Line(1, $"{(i == 0 ? "If" : "ElseIf")} auiStageID == {N(stage.Stage)}");
            Line(2, $"Stage{N(stage.Stage)}()");
        }
        if (busy.Count > 0) Line(1, "EndIf");
        if (checks.Count > 0) Line(1, "; What sets a later stage may be true already.");
        foreach (var check in checks) Line(1, check);
        Line("EndEvent");
        Line();

        foreach (var stage in busy) StageFunction(stage);
        ReadEvents();
        if (Whens(file, "killed").Any()) DeathEvent();
        if (Whens(file, "arrives").Any()) CheckPlace();
        if (Whens(file, "has").Any()) CheckItems();
        if (file.Stages.Any(s => s.Do.Any(a => a.Kind == "bring"))) BringFunction();
        if (file.Stages.Any(s => s.Do.Any(a => a.Fight))) FightFunction();
        LogFunction(debug);
        return Finish(questScript, ["quest"], "Quest", [
            "The stages do their work here, and what happens in the game sets the next ones.",
            $"Log lines start with \"{LogMark(file)}\"." + (debug == null ? "" :
                " To also see them on screen (PC only), turn on Show Debug Messages\r\nin this mod's group in Settings > Gameplay Options."),
        ]);
    }

    void StageFunction(QuestFileStage stage)
    {
        var mark = $"stage {N(stage.Stage)}: ";
        var ends = stage.End != StageEnd.None;
        (toBring, brought) = (stage.Do.Where(a => a.Kind == "bring").Sum(a => AliasesOf(a.Name!).Count), 0);
        (toPlace, placedSoFar) = (stage.Do.Count(a => a.Kind == "place"), 0);
        Line($"Function Stage{N(stage.Stage)}()");
        Line(1, "Actor player = Game.GetPlayer()");
        if (ends)
        {
            Line(1, "; From here nothing sets another stage.");
            Line(1, "QuestOver = true");
            Line(1, "EndIsSet = true");
        }
        // The notices of an ending, an item or credits would hide a message that comes at once.
        var wait = ends || stage.Do.Any(a => a.Kind is "give" or "pay");
        var late = stage.Do.Where(a => wait && a.Kind == "message").ToList();
        foreach (var action in stage.Do.Where(a => !wait || a.Kind != "message")) Act(action, mark);
        // The fights come last: each waits until its character is in the world.
        foreach (var bring in stage.Do.Where(a => a.Fight))
            foreach (var alias in AliasesOf(bring.Name!)) Line(1, $"Fight({alias})");
        if (ends) End(stage, mark);
        if (late.Count > 0)
        {
            Line(1, "; The pickup notices would hide a message that comes at once.");
            Line(1, $"Utility.Wait({MessageDelay})");
            foreach (var message in late) Act(message, mark);
        }
        Line("EndFunction");
        Line();
    }

    void Act(QuestFileAction action, string mark)
    {
        switch (action.Kind)
        {
            case "show": Line(1, $"SetObjectiveDisplayed({N(action.Number)})"); break;
            case "complete": Line(1, $"SetObjectiveCompleted({N(action.Number)})"); break;
            case "pay":
                Line(1, $"player.AddItem(Game.GetCredits(), {N(action.Number)})");
                Line(1, $"Log(\"{mark}{N(action.Number)} credits paid\")");
                break;
            case "message": Line(1, $"{Record("Message", action.Name!)}.Show()"); break;
            case "startScene":
                Line(1, $"{Record("Scene", action.Name!)}.Start()");
                Line(1, $"Log(\"{mark}scene {action.Name} started\")");
                break;
            case "papyrus": Line(1, action.Name!); break;
            case "give": Give(action.Name!, mark); break;
            case "place":
                // Ahead of the player, 2 m from the stage's next one, with the player's heading: the screen side faces the player.
                var (terminal, placed) = (Record("Terminal", action.Name!), Kept("Placed_" + action.Name));
                if (file.Stages.Sum(s => s.Do.Count(a => a.Kind == "place" && a.Name == action.Name)) > 1) RemovePlaced(placed);
                Line(1, $"{placed} = player.PlaceAtMe({terminal}, 1, true, true)");
                Line(1, $"{placed}.MoveTo(player, {N(2 * placedSoFar++ - (toPlace - 1))}.0, 1.5, 0.0, true, true)");
                Line(1, $"{placed}.Enable()");
                Line(1, $"Log(\"{mark}terminal {action.Name} placed (\" + {placed} + \")\")");
                break;
            case "bring": Bring(action.Name!); break;
            default: throw new InvalidOperationException($"no script lines for the action \"{action.Kind}\"");
        }
    }

    void Give(string item, string mark)
    {
        var (record, alias, given) = (Record("Book", item), Alias(item), Kept("Given_" + item));
        Line(1, "; Placed hidden, kept in a variable so the game keeps it, then put in the inventory and in its alias.");
        Line(1, $"{given} = player.PlaceAtMe({record}, 1, true, true)");
        Line(1, $"player.AddItem({given}, 1, false)");
        Line(1, $"{alias}.ForceRefTo({given})");
        if (IsRead(item)) Line(1, $"RegisterForRemoteEvent({given}, \"OnRead\")");
        Line(1, $"Log(\"{mark}item {item} given (\" + {given} + \")\")");
    }

    void Bring(string character)
    {
        var group = AliasesOf(character);
        if (IsKilled(character)) foreach (var alias in group) Line(1, $"WatchDeath({alias})");
        foreach (var alias in group)
        {
            var row = brought / RowOf;
            var inRow = Math.Min(RowOf, toBring - row * RowOf);
            var right = 4 * (brought++ % RowOf) - 2 * (inRow - 1);
            Line(1, $"Bring({alias}, {N(right)}.0, {N(12 + 3 * row)}.0)");
        }
    }

    void End(QuestFileStage stage, string mark)
    {
        // A terminal with an entry that sets this stage stays: the player may still be using it.
        foreach (var id in file.Stages.SelectMany(s => s.Do).Where(a => a.Kind == "place").Select(a => a.Name!).Distinct())
        {
            if (file.Terminals.First(t => t.Id == id).Entries.Any(e => e.Stage == stage.Stage)) continue;
            RemovePlaced(Kept("Placed_" + id));
        }
        // Papyrus can't fail a quest: the stage's log entry does (its Fail Quest flag). The game's own scripts fail the objectives.
        Line(1, stage.End == StageEnd.CompleteQuest ? "CompleteQuest()" : "FailAllObjectives()");
        var questItems = file.Items.Where(i => i.QuestItem).ToList();
        if (questItems.Count > 0) Line(1, "; Out of their aliases, the quest items are normal items again.");
        foreach (var item in questItems) Line(1, $"{Alias(item.Id)}.Clear()");
        Line(1, "Stop()");
        Line(1, $"Log(\"{mark}the quest {(stage.End == StageEnd.CompleteQuest ? "is complete" : "failed")} and stopped\")");
    }

    void RemovePlaced(string placed)
    {
        Line(1, $"If {placed} != None");
        Line(2, $"{placed}.Disable()");
        Line(2, $"{placed}.Delete()");
        Line(2, $"{placed} = None");
        Line(1, "EndIf");
    }

    // ---- what sets a stage ----

    /// <summary>The condition of a trigger: no ending is set, the stage before it is done, and its own isn't.</summary>
    static string Open(QuestFileStage stage, QuestFileWhen when) =>
        "!EndIsSet && " + (when.After is { } after ? $"GetStageDone({N(after)}) && " : "") + $"!GetStageDone({N(stage.Stage)})";

    void Set(int tabs, QuestFileStage stage, string why)
    {
        Line(tabs, $"Log(\"{why}: setting stage {N(stage.Stage)}\")");
        if (stage.End != StageEnd.None) Line(tabs, "EndIsSet = true");
        Line(tabs, $"SetStage({N(stage.Stage)})");
    }

    /// <summary>A variable that says that the player has read the item.</summary>
    string ReadFlag(string item)
    {
        var line = $"Bool Read_{item} = false";
        if (!variables.Contains(line)) variables.Add(line);
        return "Read_" + item;
    }

    void ReadEvents()
    {
        var read = Whens(file, "read").Select(w => w.When.Name).Distinct().ToList();
        if (read.Count == 0) return;
        // An item the player was given: the quest's script registered for its OnRead (as played).
        var given = read.Where(IsGiven).ToList();
        if (given.Count > 0)
        {
            Line("Event ObjectReference.OnRead(ObjectReference akSender)");
            Line(1, "Log(\"OnRead from \" + akSender)");
            Reads(given, item => $"(akSender == {Kept("Given_" + item)} || akSender == {Alias(item)}.GetRef())");
            Line("EndEvent");
            Line();
        }
        var watched = read.Where(IsWatchedOnAlias).ToList();
        if (watched.Count > 0)
        {
            Line("; The script on the item's alias calls this.");
            Line("Function ItemRead(ReferenceAlias akAlias)");
            Line(1, "Log(\"OnRead from \" + akAlias.GetRef() + \" in \" + akAlias)");
            Reads(watched, item => $"akAlias == {Alias(item)}");
            Line("EndFunction");
            Line();
        }
        Line("; A read counts from then on, also when the stage before it isn't done yet.");
        Line("Function CheckRead()");
        foreach (var (stage, when) in Whens(file, "read"))
        {
            Line(1, $"If {Open(stage, when)} && {ReadFlag(when.Name)}");
            Set(2, stage, $"item {when.Name} was read");
            Line(1, "EndIf");
        }
        Line("EndFunction");
        Line();
    }

    void Reads(List<string> items, Func<string, string> isIt)
    {
        foreach (var (item, i) in items.Select((item, i) => (item, i)))
        {
            Line(1, $"{(i == 0 ? "If" : "ElseIf")} {isIt(item)}");
            Line(2, $"{ReadFlag(item)} = true");
        }
        Line(1, "EndIf");
        Line(1, "CheckRead()");
    }

    void DeathEvent()
    {
        Line("Event Actor.OnDeath(Actor akSender, ObjectReference akKiller)");
        Line(1, "Log(\"\" + akSender + \" was killed by \" + akKiller)");
        Line(1, "CheckKilled()");
        Line("EndEvent");
        Line();
        Line("Function WatchDeath(ReferenceAlias akAlias)");
        Line(1, "Actor who = akAlias.GetActorRef()");
        Line(1, "If who != None");
        Line(2, "RegisterForRemoteEvent(who, \"OnDeath\")");
        Line(1, "Else");
        Line(2, "Log(\"the character of \" + akAlias + \" is missing\")");
        Line(1, "EndIf");
        Line("EndFunction");
        Line();
        Line("; A character the game couldn't make doesn't count, but at least one of the group must be there.");
        Line("Function CheckKilled()");
        Line(1, "Int there");
        Line(1, "Int dead");
        foreach (var (stage, when) in Whens(file, "killed"))
        {
            var group = AliasesOf(when.Name);
            Line(1, $"If {Open(stage, when)}");
            Line(2, "there = 0");
            Line(2, "dead = 0");
            foreach (var alias in group)
            {
                Line(2, $"there += CountThere({alias})");
                Line(2, $"dead += CountDead({alias})");
            }
            Line(2, $"Log(\"{when.Name}: \" + dead + \" of \" + there + \" dead\")");
            Line(2, "If there > 0 && dead == there");
            Set(3, stage, $"{when.Name} dead");
            Line(2, "EndIf");
            Line(1, "EndIf");
        }
        Line("EndFunction");
        Line();
        Line("Int Function CountThere(ReferenceAlias akAlias)");
        Line(1, "If akAlias.GetActorRef() != None");
        Line(2, "Return 1");
        Line(1, "EndIf");
        Line(1, "Return 0");
        Line("EndFunction");
        Line();
        Line("Int Function CountDead(ReferenceAlias akAlias)");
        Line(1, "Actor who = akAlias.GetActorRef()");
        Line(1, "If who != None && who.IsDead()");
        Line(2, "Return 1");
        Line(1, "EndIf");
        Line(1, "Return 0");
        Line("EndFunction");
        Line();
    }

    void CheckPlace()
    {
        Line("; The player is in a location when it is this one or one inside it.");
        Line("Function CheckPlace(Location akLoc)");
        Line(1, "If akLoc == None");
        Line(2, "Return");
        Line(1, "EndIf");
        foreach (var (stage, when) in Whens(file, "arrives"))
        {
            var place = Property("Location", $"Stage{N(stage.Stage)}_Location", "record", when.Name);
            Line(1, $"If {Open(stage, when)} && (akLoc == {place} || akLoc.IsChild({place}))");
            Set(2, stage, "the player arrived");
            Line(1, "EndIf");
        }
        Line("EndFunction");
        Line();
    }

    static string ItemProperty(QuestFileStage stage) => $"Stage{N(stage.Stage)}_Item";

    void CheckItems()
    {
        Line("Function CheckItems()");
        Line(1, "Int count");
        foreach (var (stage, when) in Whens(file, "has"))
        {
            Line(1, $"If {Open(stage, when)}");
            Line(2, $"count = Game.GetPlayer().GetItemCount({Property("Form", ItemProperty(stage), "record", when.Name)})");
            Line(2, $"Log(\"stage {N(stage.Stage)} needs {N(when.Count)} of its item, the player has \" + count)");
            Line(2, $"If count >= {N(when.Count)}");
            Set(3, stage, "the player has enough");
            Line(2, "EndIf");
            Line(1, "EndIf");
        }
        Line("EndFunction");
        Line();
    }

    // ---- helpers of the script ----

    void BringFunction()
    {
        Line("Function Bring(ReferenceAlias akAlias, Float afRight, Float afAhead)");
        Line(1, "Actor who = akAlias.GetActorRef()");
        Line(1, "If who == None");
        Line(2, "Log(\"the character of \" + akAlias + \" is missing\")");
        Line(2, "Return");
        Line(1, "EndIf");
        Line(1, "who.MoveTo(Game.GetPlayer(), afRight, afAhead, 0.0, true, true)");
        Line(1, "who.Enable()");
        Line(1, "Log(\"\" + who + \" brought in\")");
        Line("EndFunction");
        Line();
    }

    void FightFunction()
    {
        Line("Function Fight(ReferenceAlias akAlias)");
        Line(1, "Actor who = akAlias.GetActorRef()");
        Line(1, "If who == None");
        Line(2, "Return");
        Line(1, "EndIf");
        Line(1, "; Only a character that is in the world can fight: wait for it, up to 10 seconds.");
        Line(1, "Int tries = 0");
        Line(1, "While !who.Is3DLoaded() && tries < 40");
        Line(2, "Utility.Wait(0.25)");
        Line(2, "tries += 1");
        Line(1, "EndWhile");
        Line(1, "; 2 = very aggressive: attacks enemies and strangers.");
        Line(1, "who.SetValue(Game.GetAggressionAV(), 2.0)");
        Line(1, "Log(\"StartCombat returned \" + who.StartCombat(Game.GetPlayer(), true) + \" for \" + who)");
        Line("EndFunction");
        Line();
    }

    void LogFunction(string? debug)
    {
        Line("Function Log(String asText)");
        Line(1, $"Debug.Trace(\"{LogMark(file)} \" + asText)");
        if (debug != null)
        {
            Line(1, $"If {debug}.GetValue() != 0.0");
            Line(2, $"Debug.Notification(\"{LogMark(file)} \" + asText)");
            Line(1, "EndIf");
        }
        Line("EndFunction");
    }

    // ---- the script of the items that characters carry, or that the modder's own code hands over ----

    QuestFileMadeScript ItemScript(List<string> items)
    {
        var quest = $"(GetOwningQuest() as {questScript})";
        Line("Event OnAliasInit()");
        Line(1, $"Debug.Trace(\"{LogMark(file)} watching the item \" + GetRef() + \" in \" + self)");
        Line("EndEvent");
        Line();
        Line("Event OnContainerChanged(ObjectReference akNewContainer, ObjectReference akOldContainer)");
        Line(1, $"{quest}.Log(\"item \" + GetRef() + \" moved from \" + akOldContainer + \" to \" + akNewContainer)");
        Line("EndEvent");
        Line();
        Line("Event OnRead()");
        Line(1, $"{quest}.ItemRead(self)");
        Line("EndEvent");
        return Finish(ItemScriptName(file), items, "ReferenceAlias",
            ["It tells the quest's script that the player read the item in this alias."]);
    }

    // ---- the player's script ----

    QuestFileMadeScript PlayerScript()
    {
        var (arrives, has) = (Whens(file, "arrives").Any(), Whens(file, "has").ToList());
        var quest = $"(GetOwningQuest() as {questScript})";
        Line("Event OnAliasInit()");
        Line(1, $"Debug.Trace(\"{LogMark(file)} watching the player\")");
        if (has.Count > 0)
        {
            Line(1, "; Only these items reach OnItemAdded.");
            foreach (var (stage, when) in has) Line(1, $"AddInventoryEventFilter({Property("Form", ItemProperty(stage), "record", when.Name)})");
            Line(1, $"{quest}.CheckItems()");
        }
        if (arrives) Line(1, $"{quest}.CheckPlace(Game.GetPlayer().GetCurrentLocation())");
        Line("EndEvent");
        Line();
        if (arrives)
        {
            Line("Event OnLocationChange(Location akOldLoc, Location akNewLoc)");
            Line(1, $"{quest}.CheckPlace(akNewLoc)");
            Line("EndEvent");
            Line();
        }
        if (has.Count > 0)
        {
            Line("Event OnItemAdded(Form akBaseItem, int aiItemCount, ObjectReference akItemReference, ObjectReference akSourceContainer, int aiTransferReason)");
            Line(1, $"{quest}.CheckItems()");
            Line("EndEvent");
        }
        return Finish(PlayerScriptName(file), [QuestFileRules.Player], "ReferenceAlias",
            ["It tells the quest's script where the player goes and what the player picks up."]);
    }
}

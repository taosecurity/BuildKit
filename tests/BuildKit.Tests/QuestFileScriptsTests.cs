// The Papyrus sources of a quest file (QuestFileScripts.cs), how they are attached, and the build command. That the sources
// compile was tried with the game's compiler: no test here can do that.
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;

namespace BuildKit.Tests;

[Collection("GapCheckEnv")]   // these tests redirect the console, as the gap check's do
public class QuestFileScriptsTests
{
    const string QuestSource = "QuestFile/MYM_QuestScript.psc", PlayerSource = "QuestFile/MYM_QuestPlayerScript.psc", ItemSource = "QuestFile/MYM_QuestItemScript.psc";

    /// <summary>A mod folder with a quest file and the made-up game.</summary>
    sealed class Mod : IDisposable
    {
        readonly TempDir temp = new();
        public string Data { get; }
        public string QuestPath => At(QuestFileTests.FileName);
        public string PluginPath => At("dist/LostParcel.esm");
        public string At(string name) => Path.GetFullPath(Path.Combine(temp.Path, name));
        public string Source(string name) => At("Source/" + name);

        public Mod()
        {
            Data = temp.Sub("Data");
            QuestFileBuilderTests.WriteGame(Data);
        }

        public (int Code, string Out, string Err) Build(string text, params string[] more) => Build(text, 0, more);

        /// <summary>Runs the build command, with a made-up sf-mod-check that gives that exit code.</summary>
        public (int Code, string Out, string Err) Build(string text, int gapCheck, params string[] more)
        {
            File.WriteAllText(QuestPath, text);
            var before = Environment.GetEnvironmentVariable(PluginWriter.GapCheckExeVariable);
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, GapCheckTests.Stub(At("stub"), gapCheck));
            try { return QuestFileTests.Run(["build", QuestPath, Data, At("dist"), At("Source"), .. more]); }
            finally { Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, before); }
        }

        /// <summary>Every source under the script source folder, by its name with / in it.</summary>
        public Dictionary<string, string> Sources() => !Directory.Exists(At("Source")) ? [] :
            Directory.GetFiles(At("Source"), "*", SearchOption.AllDirectories)
                .ToDictionary(f => Path.GetRelativePath(At("Source"), f).Replace('\\', '/'), File.ReadAllText);

        public StarfieldMod Read()
        {
            using var game = new GameData(Data);
            game.Open("Starfield.esm");
            using var written = game.OpenPlugin(PluginPath);
            return (StarfieldMod)written.DeepCopy();
        }

        public FormKey Game(string editorId)
        {
            using var game = new GameData(Data);
            game.Open("Starfield.esm");
            return game.EditorIds[editorId].FormKey;
        }

        public void Dispose() => temp.Dispose();
    }

    static string Edit(string text, params string[] edits) => QuestFileBuilderTests.Edit(text, edits);

    static Dictionary<string, string> SourcesOf(string text)
    {
        using var mod = new Mod();
        var (code, output, error) = mod.Build(text);
        Assert.True(code == 3, output + error);
        return mod.Sources();
    }

    /// <summary>One function or event of a source, without its first and last line.</summary>
    static string[] Body(string source, string start)
    {
        var lines = source.Split("\r\n").ToList();
        var from = lines.FindIndex(l => l.StartsWith(start, StringComparison.Ordinal));
        Assert.True(from >= 0, $"no {start} in\n{source}");
        return lines.Skip(from + 1).TakeWhile(l => l is not ("EndFunction" or "EndEvent")).Select(l => l[1..]).ToArray();
    }

    [Fact]
    public void ASmallFileGivesExactlyTheseScripts()
    {
        var sources = SourcesOf("""
            {
              "questFile": 1,
              "plugin": { "file": "LostParcel.esm", "author": "A Modder" },
              "masters": ["Starfield.esm"],
              "prefix": "MYM_",
              "quest": { "id": "Quest", "name": "Iron" },
              "messages": [ { "id": "Done", "text": "Enough." } ],
              "stages": [
                { "stage": 10, "when": { "arrives": "CityNewAtlantisLocation" }, "do": [ { "show": 10 } ] },
                { "stage": 20, "when": { "has": "InorgCommonIron", "count": 5, "after": 10 }, "end": "complete", "do": [ { "message": "Done" }, { "pay": 100 } ] }
              ],
              "objectives": [ { "objective": 10, "text": "Collect 5 Iron" } ]
            }
            """);
        Assert.Equal([PlayerSource, QuestSource], sources.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("""
            Scriptname QuestFile:MYM_QuestScript extends Quest
            {Made by BuildKit from a quest file. Don't change this script: the next build writes it again.
            The stages do their work here, and what happens in the game sets the next ones.
            Log lines start with "[MYM]".}

            Message Property Record_Done Auto Const Mandatory
            Location Property Stage10_Location Auto Const Mandatory
            Form Property Stage20_Item Auto Const Mandatory
            Bool QuestOver = false
            Bool EndIsSet = false

            Event OnQuestInit()
            	Log("the quest started")
            EndEvent

            Event OnStageSet(int auiStageID, int auiItemID)
            	Log("stage " + auiStageID + " is set")
            	If QuestOver
            		Return
            	EndIf
            	If auiStageID == 10
            		Stage10()
            	ElseIf auiStageID == 20
            		Stage20()
            	EndIf
            	; What sets a later stage may be true already.
            	CheckPlace(Game.GetPlayer().GetCurrentLocation())
            	CheckItems()
            EndEvent

            Function Stage10()
            	Actor player = Game.GetPlayer()
            	SetObjectiveDisplayed(10)
            EndFunction

            Function Stage20()
            	Actor player = Game.GetPlayer()
            	; From here nothing sets another stage.
            	QuestOver = true
            	EndIsSet = true
            	player.AddItem(Game.GetCredits(), 100)
            	Log("stage 20: 100 credits paid")
            	CompleteQuest()
            	Stop()
            	Log("stage 20: the quest is complete and stopped")
            	; The pickup notices would hide a message that comes at once.
            	Utility.Wait(3.0)
            	Record_Done.Show()
            EndFunction

            ; The player is in a location when it is this one or one inside it.
            Function CheckPlace(Location akLoc)
            	If akLoc == None
            		Return
            	EndIf
            	If !EndIsSet && !GetStageDone(10) && (akLoc == Stage10_Location || akLoc.IsChild(Stage10_Location))
            		Log("the player arrived: setting stage 10")
            		SetStage(10)
            	EndIf
            EndFunction

            Function CheckItems()
            	Int count
            	If !EndIsSet && GetStageDone(10) && !GetStageDone(20)
            		count = Game.GetPlayer().GetItemCount(Stage20_Item)
            		Log("stage 20 needs 5 of its item, the player has " + count)
            		If count >= 5
            			Log("the player has enough: setting stage 20")
            			EndIsSet = true
            			SetStage(20)
            		EndIf
            	EndIf
            EndFunction

            Function Log(String asText)
            	Debug.Trace("[MYM] " + asText)
            EndFunction

            """.ReplaceLineEndings("\r\n"), sources[QuestSource]);
        Assert.Equal("""
            Scriptname QuestFile:MYM_QuestPlayerScript extends ReferenceAlias
            {Made by BuildKit from a quest file. Don't change this script: the next build writes it again.
            It tells the quest's script where the player goes and what the player picks up.}

            Form Property Stage20_Item Auto Const Mandatory

            Event OnAliasInit()
            	Debug.Trace("[MYM] watching the player")
            	; Only these items reach OnItemAdded.
            	AddInventoryEventFilter(Stage20_Item)
            	(GetOwningQuest() as QuestFile:MYM_QuestScript).CheckItems()
            	(GetOwningQuest() as QuestFile:MYM_QuestScript).CheckPlace(Game.GetPlayer().GetCurrentLocation())
            EndEvent

            Event OnLocationChange(Location akOldLoc, Location akNewLoc)
            	(GetOwningQuest() as QuestFile:MYM_QuestScript).CheckPlace(akNewLoc)
            EndEvent

            Event OnItemAdded(Form akBaseItem, int aiItemCount, ObjectReference akItemReference, ObjectReference akSourceContainer, int aiTransferReason)
            	(GetOwningQuest() as QuestFile:MYM_QuestScript).CheckItems()
            EndEvent

            """.ReplaceLineEndings("\r\n"), sources[PlayerSource]);
    }

    [Fact]
    public void TheExamplesStagesGiveBringPlaceAndEnd()
    {
        var sources = SourcesOf(QuestFileTests.Example);
        Assert.Equal([PlayerSource, QuestSource], sources.Keys.Where(k => k.StartsWith("QuestFile/", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        var source = sources[QuestSource];
        Assert.Equal([
            "Actor player = Game.GetPlayer()",
            "; Placed hidden, kept in a variable so the game keeps it, then put in the inventory and in its alias.",
            "Given_Note = player.PlaceAtMe(Record_Note, 1, true, true)",
            "player.AddItem(Given_Note, 1, false)",
            "Alias_Note.ForceRefTo(Given_Note)",
            "RegisterForRemoteEvent(Given_Note, \"OnRead\")",
            "Log(\"stage 10: item Note given (\" + Given_Note + \")\")",
            "SetObjectiveDisplayed(10)"], Body(source, "Function Stage10("));
        // the deaths are watched before the characters come, and the fights start last
        Assert.Equal([
            "Actor player = Game.GetPlayer()",
            "SetObjectiveCompleted(20)",
            "WatchDeath(Alias_Thief01)",
            "WatchDeath(Alias_Thief02)",
            "Bring(Alias_Thief01, -2.0, 12.0)",
            "Bring(Alias_Thief02, 2.0, 12.0)",
            "SetObjectiveDisplayed(30)",
            "Fight(Alias_Thief01)",
            "Fight(Alias_Thief02)"], Body(source, "Function Stage30("));
        Assert.Contains("Placed_Records.MoveTo(player, 0.0, 1.5, 0.0, true, true)", Body(source, "Function Stage40("));
        // the terminal whose entry ends the quest stays; the quest items leave their aliases before the quest stops
        var end = Body(source, "Function Stage50(");
        Assert.DoesNotContain(end, l => l.Contains("Placed_Records"));
        Assert.Equal(["CompleteQuest()", "; Out of their aliases, the quest items are normal items again.", "Alias_Note.Clear()", "Alias_Orders.Clear()", "Stop()"],
            end.SkipWhile(l => l != "CompleteQuest()").Take(5));
        Assert.Contains("	If Record_Option_Debug.GetValue() != 0.0\r\n		Debug.Notification(", source);
    }

    [Fact]
    public void EveryOtherActionAndTriggerHasItsLines()
    {
        var source = SourcesOf(Edit(QuestFileBuilderTests.Full,
            "\"count\": 2 }", "\"count\": 7 }",
            "\"start\": \"quest\", ", "",
            ", \"stage\": 50 } ]", " } ]",
            "    { \"stage\": 30,", """
                { "stage": 21, "when": { "read": "Orders" }, "do": [ { "message": "Msg_Done" }, { "startScene": "Quarrel" }, { "papyrus": "Debug.Trace(\"mine\")" } ] },
                { "stage": 22, "when": { "killed": "Manager" }, "end": "fail" },
                { "stage": 30,
            """.TrimEnd('\n')))[QuestSource];
        Assert.Equal(["Actor player = Game.GetPlayer()", "Record_Msg_Done.Show()", "Record_Quarrel.Start()", "Log(\"stage 21: scene Quarrel started\")", "Debug.Trace(\"mine\")"],
            Body(source, "Function Stage21("));
        // a failing stage has no FailQuest(), which Papyrus doesn't have, and takes the terminal away
        Assert.Equal(["Actor player = Game.GetPlayer()", "; From here nothing sets another stage.", "QuestOver = true", "EndIsSet = true",
            "If Placed_Records != None", "	Placed_Records.Disable()", "	Placed_Records.Delete()", "	Placed_Records = None", "EndIf", "FailAllObjectives()"],
            Body(source, "Function Stage22(").Take(10));
        // a character of the game is watched from the start
        Assert.Equal(["Log(\"the quest started\")", "WatchDeath(Alias_Manager)", "CheckKilled()"], Body(source, "Event OnQuestInit("));
        // rows of five
        Assert.Equal(["Bring(Alias_Thief01, -8.0, 12.0)", "Bring(Alias_Thief05, 8.0, 12.0)", "Bring(Alias_Thief06, -2.0, 15.0)", "Bring(Alias_Thief07, 2.0, 15.0)"],
            Body(source, "Function Stage30(").Where(l => l.StartsWith("Bring(", StringComparison.Ordinal)).Where((_, i) => i is 0 or > 3));
        Assert.Equal(["Log(\"OnRead from \" + akSender)", "If (akSender == Given_Note || akSender == Alias_Note.GetRef())", "	Read_Note = true", "EndIf", "CheckRead()"],
            Body(source, "Event ObjectReference.OnRead("));
    }

    // Each entry's places were counted from the start, so the characters of two entries stood in each other, and so did two terminals.
    [Fact]
    public void WhatOneStageBringsAndPlacesStandsApart()
    {
        var body = Body(SourcesOf(Edit(QuestFileTests.Example,
            "\"count\": 2 }", "\"count\": 2 },\n    { \"id\": \"Boss\", \"template\": \"EncEcliptic02\", \"name\": \"The Boss\" }",
            "\"terminals\": [\n", "\"terminals\": [\n    { \"id\": \"Safe\", \"shape\": \"LC115DoorControlsTerminal\", \"name\": \"Safe\", \"entries\": [ { \"title\": \"Look\", \"text\": \"Empty.\" } ] },\n",
            "{ \"bring\": \"Thief\", \"fight\": true }",
            "{ \"bring\": \"Boss\" }, { \"bring\": \"Thief\", \"fight\": true }, { \"place\": \"Safe\" }, { \"place\": \"Records\" }"))[QuestSource], "Function Stage30(");
        Assert.Equal(["Bring(Alias_Boss, -4.0, 12.0)", "Bring(Alias_Thief01, 0.0, 12.0)", "Bring(Alias_Thief02, 4.0, 12.0)"],
            body.Where(l => l.StartsWith("Bring(", StringComparison.Ordinal)).Select(l => l.Replace("Alias_Boss01", "Alias_Boss")));
        Assert.Equal(["Placed_Safe.MoveTo(player, -1.0, 1.5, 0.0, true, true)", "Placed_Records.MoveTo(player, 1.0, 1.5, 0.0, true, true)"], body.Where(l => l.Contains(".MoveTo(player")));
    }

    // The player can read the slate of the first thief before the second one is dead. The stage must not wait for a second read.
    [Fact]
    public void AReadBeforeItsAfterStageCounts()
    {
        var source = SourcesOf(WithCarriedRead(", \"after\": 40"))[QuestSource];
        Assert.Contains("\r\nBool Read_Orders = false\r\n", source);
        Assert.Contains("CheckRead()", Body(source, "Event OnStageSet("));
        var check = Body(source, "Function CheckRead(");
        Assert.Equal(["If !EndIsSet && GetStageDone(40) && !GetStageDone(35) && Read_Orders", "	Log(\"item Orders was read: setting stage 35\")", "	SetStage(35)", "EndIf"],
            check.SkipWhile(l => !l.Contains("Read_Orders")).Take(4));
        Assert.DoesNotContain("Read", SourcesOf(Edit(QuestFileTests.Example, "\"when\": { \"read\": \"Note\", \"after\": 10 }, ", ""))[QuestSource]);
    }

    // As in an ending stage: the notice of what the player gets would hide a message that comes at once.
    [Theory]
    [InlineData("{ \"message\": \"Msg_Done\" }, { \"pay\": 100 }")]
    [InlineData("{ \"message\": \"Msg_Done\" }, { \"give\": \"Note\" }")]
    public void AMessageComesAfterThePickupNotices(string actions)
    {
        var body = Body(SourcesOf(Edit(QuestFileTests.Example, "{ \"bring\": \"Thief\", \"fight\": true }", "{ \"bring\": \"Thief\", \"fight\": true }, " + actions))[QuestSource], "Function Stage30(");
        Assert.Equal(["Fight(Alias_Thief02)", "; The pickup notices would hide a message that comes at once.", "Utility.Wait(3.0)", "Record_Msg_Done.Show()"], body.TakeLast(4));
        Assert.Single(body, l => l.EndsWith(".Show()", StringComparison.Ordinal));
    }

    [Fact]
    public void TheSameActionTwiceIsDoneTwice()
    {
        var body = Body(SourcesOf(Edit(QuestFileTests.Example, "{ \"pay\": 100 }", "{ \"pay\": 100 }, { \"pay\": 100 }"))[QuestSource], "Function Stage50(");
        Assert.Equal(2, body.Count(l => l == "player.AddItem(Game.GetCredits(), 100)"));
    }

    /// <summary>The example, with a stage 45 that a conversation sets and that ends the quest too.</summary>
    static readonly string TwoEndings = Edit(QuestFileTests.Example,
        "\"goodbye\": true }", "\"stage\": 45 }", "    { \"stage\": 50,", "    { \"stage\": 45, \"end\": \"fail\" },\n    { \"stage\": 50,");

    // The terminal stays while the player uses it. When the quest ends in another way, nothing needs it any more.
    [Fact]
    public void ATerminalThatCanEndTheQuestGoesAwayWhenAnotherStageEndsIt()
    {
        var source = SourcesOf(TwoEndings)[QuestSource];
        Assert.Contains("	Placed_Records.Delete()", Body(source, "Function Stage45("));
        Assert.DoesNotContain(Body(source, "Function Stage50("), l => l.Contains("Placed_Records"));
    }

    // The terminal that ended the quest is still there, and its other entry may set another ending stage.
    [Fact]
    public void AStageSetAfterTheEndDoesNothing()
    {
        var set = Body(SourcesOf(TwoEndings)[QuestSource], "Event OnStageSet(");
        Assert.Equal(["Log(\"stage \" + auiStageID + \" is set\")", "If QuestOver", "	Return", "EndIf", "If auiStageID == 10"], set.Take(5));
    }

    // Both may be true at the same moment, when the stage they wait for is set. OnStageSet can come after the whole check, so
    // the check itself must know that an ending is set: the quest was completed and failed at once.
    [Theory]
    [InlineData("\"read\": \"Note\"", "\"read\": \"Orders\"", "Function CheckRead(")]
    [InlineData("\"arrives\": \"CityNewAtlantisLocation\"", "\"arrives\": \"CityNewAtlantisLocation\"", "Function CheckPlace(")]
    [InlineData("\"has\": \"Note\"", "\"has\": \"Orders\"", "Function CheckItems(")]
    [InlineData("\"killed\": \"Thief\"", "\"killed\": \"Thief\"", "Function CheckKilled(")]
    public void OnlyOneEndingIsSet(string first, string second, string check)
    {
        var source = SourcesOf(Edit(QuestFileTests.Example, "    { \"stage\": 50,",
            $"    {{ \"stage\": 45, \"when\": {{ {first}, \"after\": 30 }}, \"end\": \"fail\" }},\n" +
            $"    {{ \"stage\": 46, \"when\": {{ {second}, \"after\": 30 }}, \"end\": \"complete\" }},\n    {{ \"stage\": 50,"))[QuestSource];
        var body = Body(source, check).Select(l => l.Trim()).ToList();
        foreach (var stage in new[] { 45, 46 })
        {
            Assert.Equal("EndIsSet = true", body[body.IndexOf($"SetStage({stage})") - 1]);
            Assert.Single(body, l => l.StartsWith($"If !EndIsSet && ", StringComparison.Ordinal) && l.Contains($"GetStageDone(30) && !GetStageDone({stage})"));
        }
        // the ending stage's own work must still run
        Assert.DoesNotContain("EndIsSet", string.Join("\n", Body(source, "Event OnStageSet(")));
        // and a stage that ends nothing leaves the checks open
        Assert.DoesNotContain("EndIsSet = true", Body(SourcesOf(QuestFileTests.Example)[QuestSource], "Function CheckRead(").Select(l => l.Trim()));
    }

    [Fact]
    public void ATerminalThatTwoStagesPlaceIsThereOnce()
    {
        var once = Body(SourcesOf(QuestFileTests.Example)[QuestSource], "Function Stage40(");
        Assert.DoesNotContain("	Placed_Records.Delete()", once);
        var source = SourcesOf(Edit(QuestFileTests.Example, "{ \"show\": 20 }", "{ \"show\": 20 }, { \"place\": \"Records\" }"))[QuestSource];
        foreach (var stage in new[] { 20, 40 })
            Assert.Equal(["If Placed_Records != None", "	Placed_Records.Disable()", "	Placed_Records.Delete()", "	Placed_Records = None", "EndIf",
                "Placed_Records = player.PlaceAtMe(Record_Records, 1, true, true)"],
                Body(source, $"Function Stage{stage}(").SkipWhile(l => l != "If Placed_Records != None").Take(6));
    }

    /// <summary>The example, with a stage that waits for the slate on the first thief to be read.</summary>
    static string WithCarriedRead(string after = ", \"after\": 30") => Edit(QuestFileTests.Example, "    { \"stage\": 40,",
        $"    {{ \"stage\": 35, \"when\": {{ \"read\": \"Orders\"{after} }}, \"do\": [ {{ \"complete\": 30 }} ] }},\n    {{ \"stage\": 40,");

    // In a play test the quest's script registered for the OnRead of a slate that its alias had made in a character's inventory,
    // and never got it. The game's own quests (RI02, RI03, RI06) watch such an item with a script on its alias.
    [Fact]
    public void ACarriedItemIsWatchedByAScriptOnItsAlias()
    {
        using var mod = new Mod();
        Assert.Equal(3, mod.Build(WithCarriedRead()).Code);
        var sources = mod.Sources();
        Assert.Equal("""
            Scriptname QuestFile:MYM_QuestItemScript extends ReferenceAlias
            {Made by BuildKit from a quest file. Don't change this script: the next build writes it again.
            It tells the quest's script that the player read the item in this alias.}

            Event OnAliasInit()
            	Debug.Trace("[MYM] watching the item " + GetRef() + " in " + self)
            EndEvent

            Event OnContainerChanged(ObjectReference akNewContainer, ObjectReference akOldContainer)
            	(GetOwningQuest() as QuestFile:MYM_QuestScript).Log("item " + GetRef() + " moved from " + akOldContainer + " to " + akNewContainer)
            EndEvent

            Event OnRead()
            	(GetOwningQuest() as QuestFile:MYM_QuestScript).ItemRead(self)
            EndEvent

            """.ReplaceLineEndings("\r\n"), sources[ItemSource]);
        Assert.Equal(["Log(\"OnRead from \" + akAlias.GetRef() + \" in \" + akAlias)", "If akAlias == Alias_Orders", "	Read_Orders = true", "EndIf", "CheckRead()"],
            Body(sources[QuestSource], "Function ItemRead("));
        // the given note keeps the form that was played, and the slate is in no remote registration
        Assert.Contains("RegisterForRemoteEvent(Given_Note, \"OnRead\")", Body(sources[QuestSource], "Function Stage10("));
        Assert.DoesNotContain("Alias_Orders", string.Join("\n", Body(sources[QuestSource], "Event ObjectReference.OnRead(")));
        Assert.DoesNotContain("WatchRead", sources[QuestSource]);

        var quest = mod.Read().Quests.Single();
        short Id(string name) => (short)quest.Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == name).ID;
        var holder = quest.VirtualMachineAdapter!.Aliases.Single(a => a.Property.Alias == Id("Orders"));
        Assert.Equal((quest.FormKey, (short)6, (ushort)2), (holder.Property.Object.FormKey, holder.Version, holder.ObjectFormat));
        var script = Assert.Single(holder.Scripts);
        Assert.Equal(("QuestFile:MYM_QuestItemScript", ScriptEntry.Flag.Local, 0), (script.Name, script.Flags, script.Properties.Count));
        Assert.Equal(new[] { Id("Player"), Id("Orders") }.Order(), quest.VirtualMachineAdapter.Aliases.Select(a => a.Property.Alias).Order());
        Assert.Equal(0, mod.Build(WithCarriedRead()).Code);

        // without the stage the script is no longer needed, on the alias or in the folder
        Assert.Equal(3, mod.Build(QuestFileTests.Example).Code);
        Assert.False(File.Exists(mod.Source(ItemSource)));
    }

    // The modder's own line hands the item over, so no stage registers for its OnRead: only its alias can notice the read.
    [Fact]
    public void AnItemThatOnlyTheModdersCodeGivesIsWatchedOnItsAlias()
    {
        using var mod = new Mod();
        Assert.Equal(3, mod.Build(Edit(QuestFileTests.Example, "{ \"give\": \"Note\" }", "{ \"papyrus\": \"Alias_Note.ForceRefTo(player.PlaceAtMe(Record_Note))\" }")).Code);
        var source = mod.Sources()[QuestSource];
        Assert.Equal(["If akAlias == Alias_Note", "	Read_Note = true", "EndIf", "CheckRead()"], Body(source, "Function ItemRead(").Skip(1));
        Assert.DoesNotContain("ObjectReference.OnRead", source);
        var quest = mod.Read().Quests.Single();
        var alias = quest.Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == "Note");
        Assert.Equal("QuestFile:MYM_QuestItemScript", quest.VirtualMachineAdapter!.Aliases.Single(a => a.Property.Alias == (short)alias.ID).Scripts.Single().Name);
    }

    [Fact]
    public void OneItemScriptServesEveryCarriedItem()
    {
        using var mod = new Mod();
        mod.Build(Edit(WithCarriedRead(""), "\"items\": [\n",
            "\"items\": [\n    { \"id\": \"Label\", \"kind\": \"note\", \"shape\": \"Trait_KidStuff_Backpack_Note\", \"name\": \"A Label\", \"text\": \"Fragile.\", \"carriedBy\": \"Thief\" },\n",
            "    { \"stage\": 40,", "    { \"stage\": 36, \"when\": { \"read\": \"Label\" } },\n    { \"stage\": 40,"));
        var read = Body(mod.Sources()[QuestSource], "Function ItemRead(");
        Assert.Equal(["If akAlias == Alias_Orders", "	Read_Orders = true", "ElseIf akAlias == Alias_Label", "	Read_Label = true", "EndIf"], read.Skip(1).Take(5));
        Assert.Contains("If !EndIsSet && !GetStageDone(36) && Read_Label", Body(mod.Sources()[QuestSource], "Function CheckRead("));
        Assert.Equal(2, mod.Read().Quests.Single().VirtualMachineAdapter!.Aliases.Count(a => a.Scripts.Any(s => s.Name == "QuestFile:MYM_QuestItemScript")));
    }

    [Fact]
    public void OfTheFilesTextsOnlyPapyrusLinesAreInAScript()
    {
        var text = Edit(QuestFileTests.Example, "{ \"pay\": 100 }", "{ \"pay\": 100 }, { \"papyrus\": \"Debug.Trace(\\\"mine\\\")\" }");
        var all = string.Join("\n", SourcesOf(text).Values);
        Assert.Contains("Debug.Trace(\"mine\")", all);
        foreach (var said in new[] { "The Lost Parcel", "Parcel Thief", "Delivery", "The parcel", "Status: lost", "Case closed", "Close the case", "The clerk", "Two thieves", "A Modder" })
            Assert.DoesNotContain(said, all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheScriptsAreAttachedWithWhatTheyName()
    {
        using var mod = new Mod();
        Assert.Equal(3, mod.Build(QuestFileTests.Example).Code);
        var plugin = mod.Read();
        var quest = plugin.Quests.Single();
        var script = Assert.Single(quest.VirtualMachineAdapter!.Scripts);
        Assert.Equal("QuestFile:MYM_QuestScript", script.Name);
        string Points(ScriptProperty p)
        {
            var to = (ScriptObjectProperty)p;
            if (to.Alias >= 0) return to.Object.FormKey == quest.FormKey ? ((QuestReferenceAlias)quest.Aliases!.Single(a => a is QuestReferenceAlias r && r.ID == to.Alias)).Name! : "?";
            return plugin.EnumerateMajorRecords().SingleOrDefault(r => r.FormKey == to.Object.FormKey)?.EditorID ?? to.Object.FormKey.ToString();
        }
        Assert.Equal(new Dictionary<string, string>
        {
            ["Record_Option_Debug"] = "MYM_Option_Debug", ["Record_Note"] = "MYM_Note", ["Alias_Note"] = "Note", ["Alias_Thief01"] = "Thief01", ["Alias_Thief02"] = "Thief02",
            ["Record_Records"] = "MYM_Records", ["Alias_Orders"] = "Orders", ["Record_Msg_Done"] = "MYM_Msg_Done", ["Stage10_Location"] = mod.Game("CityNewAtlantisLocation").ToString(),
        }, script.Properties.ToDictionary(p => p.Name, Points));
        // each property the source declares is filled, and no other
        var declared = mod.Sources()[QuestSource].Split("\r\n").Where(l => l.Contains(" Property ")).Select(l => l.Split(' ')[2]);
        Assert.Equal(script.Properties.Select(p => p.Name).Order(), declared.Order());
        var player = Assert.Single(quest.VirtualMachineAdapter.Aliases);
        Assert.Equal(("QuestFile:MYM_QuestPlayerScript", (short)quest.Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == "Player").ID),
            (player.Scripts.Single().Name, player.Property.Alias));
    }

    [Fact]
    public void ATerminalEntryLogsAndSetsItsStageInTheScriptItsMenuNames()
    {
        using var mod = new Mod();
        mod.Build(QuestFileTests.Example);
        // A new item moves the menu's own FormID in a fresh build; the lock moves it back, and the script's name must follow.
        mod.Build(Edit(QuestFileTests.Example, "\"items\": [\n",
            "\"items\": [\n    { \"id\": \"Label\", \"kind\": \"note\", \"shape\": \"Trait_KidStuff_Backpack_Note\", \"name\": \"A Label\", \"text\": \"Fragile.\" },\n"));
        var menu = mod.Read().TerminalMenus.Single();
        var fragments = menu.VirtualMachineAdapter!.ScriptFragments!;
        Assert.Equal($"Fragments:Terminals:TERM_MYM_Records_Menu_{menu.FormKey.ID & 0xFFFFFF:X8}", fragments.Script.Name);
        Assert.Equal([2], fragments.Fragments.Select(f => (int)f.FragmentIndex));
        var source = Assert.Single(mod.Sources(), s => s.Key.StartsWith("Fragments/", StringComparison.Ordinal));
        Assert.Equal(fragments.Script.Name.Replace(':', '/') + ".psc", source.Key);
        // the terminal may still be there when the quest is over, and SetStage would start a stopped quest again
        Assert.Contains("If OwnerQuest.IsRunning()\r\nDebug.Trace(\"[MYM] terminal Records: entry 2 picked, setting stage 50\")\r\nOwnerQuest.SetStage(50)\r\n" +
            "Else\r\nDebug.Trace(\"[MYM] terminal Records: entry 2 picked, but the quest isn't running\")\r\nEndIf\r\n;END CODE", source.Value);
    }

    [Fact]
    public void AModdersOwnQuestScriptCanDoAllTheWork()
    {
        var own = "\"scripts\": [ { \"name\": \"MYM:MainScript\", \"on\": \"quest\" } ]";
        var bare = """
            {
              "questFile": 1,
              "plugin": { "file": "LostParcel.esm", "author": "A Modder" },
              "masters": ["Starfield.esm"],
              "prefix": "MYM_",
              "quest": { "id": "Quest", "name": "Iron" },
              "stages": [ { "stage": 10, "end": "complete" } ],
              "scripts": []
            }
            """;
        Assert.Equal([QuestSource], SourcesOf(bare).Keys);
        using var mod = new Mod();
        Assert.Equal(0, mod.Build(Edit(bare, "\"scripts\": []", own)).Code);
        Assert.Empty(mod.Sources());
        Assert.Equal("MYM:MainScript", mod.Read().Quests.Single().VirtualMachineAdapter!.Scripts.Single().Name);
    }

    [Fact]
    public void AKilledCharacterOfTheGameMayBeDeadBeforeTheQuest()
    {
        using var mod = new Mod();
        mod.Build(Edit(QuestFileTests.Example, "\"when\": { \"killed\": \"Thief\"", "\"when\": { \"killed\": \"Clerk\""));
        Assert.Equal(AQuestAlias.Flag.Optional | AQuestAlias.Flag.AllowDead, mod.Read().Quests.Single().Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == "Clerk").Flags);
    }

    [Fact]
    public void ASceneInAnEndingStageIsRefused()
    {
        var problems = QuestFileTests.Messages(Edit(QuestFileBuilderTests.Full, "{ \"pay\": 100 }", "{ \"startScene\": \"Quarrel\" }"), ok: false);
        Assert.Equal(["LostParcel.quest.json(29): stage 50, \"startScene\": the stage ends the quest, and its scenes stop with it. " +
            "Fix: start the scene in an earlier stage, and name this stage in the scene's \"stage\"."], problems);
    }

    // ---- the build command ----

    [Fact]
    public void TheFirstBuildSays3AndTheSecond0WithTheSameBytes()
    {
        using var mod = new Mod();
        var (code, output, error) = mod.Build(QuestFileTests.Example);
        Assert.Equal((3, ""), (code, error));
        Assert.StartsWith($"Building {mod.QuestPath}\n", output);
        Assert.Contains($"\nScript new: {mod.Source(QuestSource)}\n", output);
        Assert.EndsWith($"\nPlugin: {mod.PluginPath}\nBUILD AGAIN: 0 mistakes, 0 warnings, and the plugin is written, but 3 scripts changed. " +
            "Fix: compile the scripts and build again.\n", output);
        var (plugin, sources) = (File.ReadAllBytes(mod.PluginPath), mod.Sources());

        (code, output, _) = mod.Build(QuestFileTests.Example);
        Assert.Equal(0, code);
        Assert.DoesNotContain("Script ", output);
        Assert.EndsWith($"\nPlugin: {mod.PluginPath}\nOK: 0 mistakes, 0 warnings. The scripts are the same as before.\n", output);
        Assert.Equal(plugin, File.ReadAllBytes(mod.PluginPath));
        Assert.Equal(sources, mod.Sources());
    }

    [Fact]
    public void AChangedTextOrLineEndingLeavesTheScriptsAlone()
    {
        using var mod = new Mod();
        mod.Build(QuestFileTests.Example);
        var plugin = File.ReadAllBytes(mod.PluginPath);
        File.WriteAllText(mod.Source(QuestSource), File.ReadAllText(mod.Source(QuestSource)).ReplaceLineEndings("\n"));
        var sources = mod.Sources();
        Assert.Equal(0, mod.Build(Edit(QuestFileTests.Example, "Two thieves. They hang around here.", "Three thieves.")).Code);
        Assert.Equal(sources, mod.Sources());
        Assert.NotEqual(plugin, File.ReadAllBytes(mod.PluginPath));
    }

    [Fact]
    public void AChangedStageChangesOnlyItsScript()
    {
        using var mod = new Mod();
        mod.Build(QuestFileTests.Example);
        var (code, output, _) = mod.Build(Edit(QuestFileTests.Example, "{ \"pay\": 100 }", "{ \"pay\": 200 }"));
        Assert.Equal(3, code);
        Assert.Equal([$"Script changed: {mod.Source(QuestSource)}"], output.Split('\n').Where(l => l.StartsWith("Script ", StringComparison.Ordinal)));
        Assert.Contains("but 1 script changed.", output);
    }

    [Fact]
    public void APlayerScriptThatIsNoLongerNeededIsDeleted()
    {
        using var mod = new Mod();
        mod.Build(QuestFileTests.Example);
        File.WriteAllText(mod.Source("QuestFile/OtherScript.psc"), "Scriptname QuestFile:OtherScript extends Quest");
        var without = Edit(QuestFileTests.Example, "\"when\": { \"arrives\": \"CityNewAtlantisLocation\" }, ", "");
        var (code, output, _) = mod.Build(without);
        Assert.Equal(3, code);
        Assert.Contains($"\nScript deleted, the quest no longer needs it: {mod.Source(PlayerSource)}\n", output);
        Assert.DoesNotContain(PlayerSource, mod.Sources().Keys);
        Assert.Contains("QuestFile/OtherScript.psc", mod.Sources().Keys);
        Assert.Equal(0, mod.Build(without).Code);
    }

    [Fact]
    public void AScriptBuildKitDidntMakeIsNotWrittenOver()
    {
        using var mod = new Mod();
        Directory.CreateDirectory(Path.GetDirectoryName(mod.Source(QuestSource))!);
        File.WriteAllText(mod.Source(QuestSource), "Scriptname QuestFile:MYM_QuestScript extends Quest");
        var (code, _, error) = mod.Build(QuestFileTests.Example);
        Assert.Equal((2, $"BuildKit: {mod.Source(QuestSource)} is not a script BuildKit made, and the build would write over it. Fix: move or rename that script\n"), (code, error));
        Assert.Equal([QuestSource], mod.Sources().Keys);
        Assert.False(File.Exists(mod.PluginPath));
    }

    [Fact]
    public void AScriptThatCannotBeWrittenIsNamedAfterThePlugin()
    {
        using var mod = new Mod();
        Directory.CreateDirectory(mod.Source(QuestSource));   // a folder where the script should go
        var (code, _, error) = mod.Build(QuestFileTests.Example);
        Assert.Equal(2, code);
        Assert.StartsWith($"BuildKit: {mod.PluginPath} is written, but not all of its scripts: ", error);
        Assert.True(File.Exists(mod.PluginPath));
        Directory.Delete(mod.Source(QuestSource));
        Assert.Equal(3, mod.Build(QuestFileTests.Example).Code);   // and the next build says to compile
    }

    [Fact]
    public void ADeletedEntryNeedsForgetRemoved()
    {
        using var mod = new Mod();
        mod.Build(QuestFileTests.Example);
        var (plugin, sources) = (File.ReadAllBytes(mod.PluginPath), mod.Sources());
        var without = Edit(QuestFileTests.Example, ", { \"message\": \"Msg_Done\" }", "", "{ \"id\": \"Msg_Done\", \"text\": \"The Lost Parcel: done.\", \"seconds\": 4 }", "");
        var (code, output, _) = mod.Build(without);
        Assert.Equal(1, code);
        Assert.Contains("ids.lock.json has records that this file no longer makes: MYM_Msg_Done. Fix: put the entries back under their old names, " +
            "or build with --forget-removed to give up their FormIDs for good (an entry that you put back later gets a new one). If they belong to another quest file in this folder, don't: give each quest file a folder of its own.", output);
        Assert.EndsWith("\nFAILED: 1 mistake, 0 warnings, so nothing was written.\n", output);
        Assert.Equal(plugin, File.ReadAllBytes(mod.PluginPath));
        Assert.Equal(sources, mod.Sources());

        // A build that fails gives up nothing.
        var locked = File.ReadAllText(mod.At("ids.lock.json"));
        Assert.Equal(1, mod.Build(without, 1, "--forget-removed").Code);
        Assert.Equal(locked, File.ReadAllText(mod.At("ids.lock.json")));

        Assert.Equal(3, mod.Build(without, "--forget-removed").Code);   // the script that showed the message changed
        Assert.Equal(0, mod.Build(without).Code);
        Assert.Empty(mod.Read().Messages);
    }

    [Fact]
    public void AMistakeOrAFailedGapCheckGives1AndWritesNothing()
    {
        using var mod = new Mod();
        var (code, output, _) = mod.Build(Edit(QuestFileTests.Example, "\"MYM_\"", "\"MYM-\""));
        Assert.Equal(1, code);
        Assert.EndsWith("\nFAILED: 1 mistake, 0 warnings, so nothing was written. The game's records are looked up when the file has no other mistakes.\n", output);

        // A plugin name with a folder never becomes a path.
        (code, output, var error) = mod.Build(Edit(QuestFileTests.Example, "LostParcel.esm", Path.Combine(mod.Data, "Starfield.esm").Replace('\\', '/')));
        Assert.Equal((1, ""), (code, error));
        Assert.Contains("is not a plain plugin file name", output);

        (code, output, error) = mod.Build(QuestFileTests.Example, gapCheck: 1);
        Assert.Equal(1, code);
        Assert.Contains("BuildKit: sf-mod-check gap found errors", error);
        Assert.EndsWith("\nFAILED: 0 mistakes, 0 warnings, but the plugin did not pass the gap check, so it wasn't written.\n", output);
        Assert.False(File.Exists(mod.PluginPath));
        Assert.False(File.Exists(mod.At("ids.lock.json")));
        Assert.Empty(mod.Sources());
    }

    [Fact]
    public void ANewIdLockNeverReplacesAPluginThatIsThere()
    {
        using var mod = new Mod();
        mod.Build(QuestFileTests.Example);
        var plugin = File.ReadAllBytes(mod.PluginPath);
        File.Delete(mod.At("ids.lock.json"));
        var (code, _, error) = mod.Build(QuestFileTests.Example);
        Assert.Equal((2, false), (code, File.Exists(mod.At("ids.lock.json"))));
        Assert.StartsWith($"BuildKit: {mod.PluginPath} is there from an earlier build, but its ID lock wasn't found: there is no {mod.At("ids.lock.json")}.", error);
        Assert.Equal(plugin, File.ReadAllBytes(mod.PluginPath));
    }

    [Fact]
    public void ATextThatIsTooLongForAPluginIsNamedWithCode2()
    {
        using var mod = new Mod();
        var (code, _, error) = mod.Build(Edit(QuestFileTests.Example, "Two thieves. They hang around here.", new string('x', 70_000)));
        Assert.Equal(2, code);
        Assert.Matches("can't write the record [0-9A-F]{6}:LostParcel\\.esm \"MYM_AboutTheNote_Choice_Who_Reply_Info\": .* overflow", error);
        Assert.False(File.Exists(mod.At("ids.lock.json")));
    }

    [Fact]
    public void AGameRecordThatCantBeReadIsNamedWithCode2()
    {
        // The note's flags contradict themselves. Mutagen finds the record by its name, and sees that only when the note is copied from it.
        using var mod = new Mod();
        var path = Path.Combine(mod.Data, "Starfield.esm");
        var bytes = File.ReadAllBytes(path);
        bytes[bytes.AsSpan().IndexOf("DNAM"u8) + 6] = 0xFF;
        File.WriteAllBytes(path, bytes);
        File.WriteAllText(mod.QuestPath, QuestFileTests.Example);
        foreach (var (code, _, error) in new[] { mod.Build(QuestFileTests.Example), QuestFileTests.Run("check", mod.QuestPath, mod.Data) })
        {
            Assert.Equal(2, code);
            Assert.Matches("^BuildKit: Starfield\\.esm has a record that Mutagen, .* can't read: [0-9A-F]{6}:Starfield\\.esm \"Trait_KidStuff_Backpack_Note\" \\(.*\\)\\. Fix: update BuildKit and the mod that the record is from, or use another record in the quest file\n$", error);
        }
    }

    [Fact]
    public void AnOutputFolderOrIdLockThatCantBeUsedGives2()
    {
        using var mod = new Mod();
        File.WriteAllText(mod.At("dist"), "a file, not a folder");
        var (code, _, error) = mod.Build(QuestFileTests.Example);
        Assert.Equal(2, code);
        Assert.Contains(mod.At("dist"), error);
        File.Delete(mod.At("dist"));

        File.WriteAllText(mod.At("ids.lock.json"), "{ \"MYM_Quest\": \"800\", \"MYM_Note\": \"800\" }");
        (code, _, error) = mod.Build(QuestFileTests.Example);
        Assert.Equal((2, $"BuildKit: {mod.At("ids.lock.json")} gives two records the same FormID. Fix: put back your last good copy\n"), (code, error));

        // A folder where the ID lock should go: it can't be written, on Linux too.
        File.Delete(mod.At("ids.lock.json"));
        Directory.CreateDirectory(mod.At("ids.lock.json"));
        (code, _, error) = mod.Build(QuestFileTests.Example);
        Assert.Equal(2, code);
        Assert.Contains($"BuildKit: the ID lock {mod.At("ids.lock.json")} couldn't be written: ", error);
        Assert.Contains(". Fix: if the file or its folder is read-only, make it writable; ", error);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(mod.At("ids.lock.json"))!, "*.tmp"));
    }
}

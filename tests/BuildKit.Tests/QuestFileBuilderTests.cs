// The records a quest file becomes (QuestFileBuilder.cs), and the checks that need the game's records. The master is made in
// the test, with made-up records under the EditorIDs the example file names: no game files are read.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

public class QuestFileBuilderTests
{
    /// <summary>A made-up Starfield.esm with the records the example names, and a few that don't fit anywhere.</summary>
    internal static void WriteGame(string dir)
    {
        var mod = Plugin.New("Starfield.esm", PluginStyle.Full, "test", "made-up master");
        var race = mod.Races.AddNew("QB_Race");
        Npc Person(string editorId, Npc.Flag flags)
        {
            var n = mod.Npcs.AddNew(editorId);
            n.Flags = flags;
            n.ObjectBounds = new ObjectBounds();
            n.Level = new NpcLevel { Level = 1 };
            n.Race.SetTo(race);
            return n;
        }
        Person("Player", Npc.Flag.Unique);
        Person("UC_NA_AlaraKatrango", Npc.Flag.Unique);
        Person("QB_Manager", Npc.Flag.Unique);
        Person("QB_Boss", Npc.Flag.Unique | Npc.Flag.Essential);
        Person("EncEcliptic02", 0);
        Person("QB_Ghost", Npc.Flag.IsGhost);
        foreach (var shape in new[] { "Trait_KidStuff_Backpack_Note", "CF_KryxHistoryInterview_Slate001" })
        {
            var b = mod.Books.AddNew(shape);
            b.ObjectBounds = new ObjectBounds();
            b.Model = new Model { File = @"Items\Shape.nif" };
            b.Teaches = new BookTeachesNothing();
            b.DataSlateType = Book.DataSlateTypeEnum.Text;
        }
        var t = mod.Terminals.AddNew("LC115DoorControlsTerminal");
        t.ObjectBounds = new ObjectBounds();
        t.Model = new Model { File = @"Terminals\Shape.nif" };
        foreach (var keyword in new[] { "QuestTypeActivities", "LocTypeDungeon" }) mod.Keywords.AddNew(keyword);
        foreach (var type in new[] { "MapMarkerRefType", "BossRefType" }) mod.LocationReferenceTypes.AddNew(type);
        mod.Locations.AddNew("CityNewAtlantisLocation");
        mod.MiscItems.AddNew("InorgCommonIron");
        mod.LeveledItems.AddNew("QB_List");
        using var game = new GameData(dir);
        PluginWriter.Write(mod, dir, game, Fixtures.NoGapCheck);
    }

    /// <summary>The example with a second character, a scene, and scripts with every kind of property.</summary>
    internal static readonly string Full = Edit(QuestFileTests.Example,
        "{ \"id\": \"Clerk\", \"gameCharacter\": \"UC_NA_AlaraKatrango\" },",
        "{ \"id\": \"Clerk\", \"gameCharacter\": \"UC_NA_AlaraKatrango\" }, { \"id\": \"Manager\", \"gameCharacter\": \"QB_Manager\" },",
        "\"scenes\": []",
        "\"scenes\": [ { \"id\": \"Quarrel\", \"first\": \"Clerk\", \"second\": \"Manager\", \"start\": \"quest\", \"stage\": 20, " +
        "\"lines\": [ { \"by\": \"Manager\", \"text\": \"Where is it?\" }, { \"by\": \"Clerk\", \"text\": \"Lost.\" } ] } ]",
        "\"scripts\": []",
        """
        "scripts": [
            { "name": "MYM:MainScript", "on": "quest", "properties": {
              "Iron": { "record": "InorgCommonIron" }, "OwnNote": { "record": "Note" }, "Debugging": { "record": "Option_Debug" },
              "Me": { "record": "Quest" }, "Alias_Thief02": { "alias": "Thief02" }, "Amount": { "int": -5 }, "Share": { "float": 3 },
              "Loud": { "bool": true }, "Quiet": { "bool": false }, "Words": { "text": "hello" } } },
            { "name": "MYM:PlayerScript", "on": "Player" },
            { "name": "MYM:OtherPlayerScript", "on": "Player" },
            { "name": "MYM:ThiefScript", "on": "Thief" }
          ]
        """);

    internal static string Edit(string text, params string[] edits)
    {
        for (var i = 0; i < edits.Length; i += 2)
        {
            Assert.Contains(edits[i], text);
            text = text.Replace(edits[i], edits[i + 1]);
        }
        return text;
    }

    /// <summary>A mod folder with a quest file and the made-up game.</summary>
    sealed class Bench : IDisposable
    {
        readonly TempDir temp = new();
        public string Data { get; }
        public string QuestPath => Path.Combine(temp.Path, QuestFileTests.FileName);
        public string LockPath => Path.Combine(temp.Path, "ids.lock.json");

        public Bench()
        {
            Data = temp.Sub("Data");
            WriteGame(Data);
        }

        public (StarfieldMod? Mod, List<string> Problems) Make(string text, bool forgetRemoved = false)
        {
            File.WriteAllText(QuestPath, text);
            var file = QuestFile.Load(QuestPath);
            Assert.Empty(file.Problems.Select(file.Describe));
            using var game = new GameData(Data);
            var (mod, _, problems) = file.Build(game, forgetRemoved);
            Assert.Equal(mod == null, problems.Count > 0);
            return (mod, problems.Select(file.Describe).ToList());
        }

        /// <summary>Builds the plugin file and gives its bytes.</summary>
        public byte[] Write(string text, Action<StarfieldMod>? more = null)
        {
            var (mod, problems) = Make(text);
            Assert.Empty(problems);
            more?.Invoke(mod!);
            using var game = new GameData(Data);
            game.Open("Starfield.esm");
            return File.ReadAllBytes(PluginWriter.Write(mod!, temp.Sub("dist"), game, Fixtures.NoGapCheck));
        }

        /// <summary>Builds the plugin file and reads it back; the result is a copy in memory.</summary>
        public StarfieldMod Read(string text, Action<StarfieldMod>? more = null)
        {
            Write(text, more);
            using var game = new GameData(Data);
            game.Open("Starfield.esm");
            using var written = game.OpenPlugin(Path.Combine(temp.Path, "dist", "LostParcel.esm"));
            return (StarfieldMod)written.DeepCopy();
        }

        public FormKey Game(string editorId)
        {
            using var game = new GameData(Data);
            game.Open("Starfield.esm");
            return game.EditorIds[editorId].FormKey;
        }

        public Dictionary<string, string> Ids() =>
            System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(LockPath))!;

        public void Dispose() => temp.Dispose();
    }

    [Fact]
    public void TheHeaderAndTheQuestAreWhatTheFileSays()
    {
        using var bench = new Bench();
        var mod = bench.Read(Full);
        Assert.Equal((PluginStyle.Light, "A Modder", "A made-up errand."), (Plugin.StyleOf(mod), mod.ModHeader.Author, mod.ModHeader.Description));
        Assert.Equal(["Starfield.esm"], mod.ModHeader.MasterReferences.Select(m => m.Master.FileName.String));
        var quest = Assert.Single(mod.Quests);
        Assert.Equal(("MYM_Quest", "The Lost Parcel"), (quest.EditorID, quest.Name!.String));
        Assert.Equal(Quest.Flag.StartGameEnabled | Quest.Flag.StartsEnabled | Quest.Flag.RunOnce, quest.Data!.Flags);
        Assert.Equal(bench.Game("QuestTypeActivities"), quest.QuestType.FormKey);
        Assert.Equal([10, 20, 30, 40, 50], quest.Stages.Select(s => (int)s.Index));
        Assert.Equal("The clerk may know more.", quest.Stages[1].LogEntries.Single().Entry!.String);
        Assert.Equal([false, false, false, false, true], quest.Stages.Select(s => s.LogEntries.Single().Flags == QuestLogEntry.Flag.CompleteQuest));
        // every own record has the prefix, so nothing in the plugin is without a name
        Assert.All(mod.EnumerateMajorRecords(), r => Assert.StartsWith("MYM_", r.EditorID));
    }

    [Fact]
    public void AQuestThatDoesntStartWithTheGameHasNeitherStartFlag()
    {
        using var bench = new Bench();
        var quest = bench.Read(Edit(QuestFileTests.Example, "\"startsWithGame\": true", "\"startsWithGame\": false", "\"end\": \"complete\"", "\"end\": \"fail\"")).Quests.Single();
        Assert.Equal(Quest.Flag.RunOnce, quest.Data!.Flags);
        Assert.Equal(QuestLogEntry.Flag.FailQuest, quest.Stages[^1].LogEntries.Single().Flags);
    }

    [Fact]
    public void TheAliasesComeInTheOrderOfMaking()
    {
        using var bench = new Bench();
        var mod = bench.Read(Full);
        var quest = mod.Quests.Single();
        string Name(AQuestAlias a) => a is QuestLocationAlias l ? l.Name! : ((QuestReferenceAlias)a).Name!;
        Assert.Equal(["Player", "Clerk", "Manager", "Thief01", "Thief02", "Note", "Orders", "Hideout", "HideoutMarker"], quest.Aliases!.Select(Name));
        QuestReferenceAlias Ref(string name) => (QuestReferenceAlias)quest.Aliases!.Single(a => Name(a) == name);

        Assert.Equal(bench.Game("Player"), Ref("Player").UniqueActor.FormKey);
        Assert.Equal((AQuestAlias.Flag)0, Ref("Player").Flags);
        Assert.Equal((bench.Game("UC_NA_AlaraKatrango"), AQuestAlias.Flag.Optional), (Ref("Clerk").UniqueActor.FormKey, Ref("Clerk").Flags));

        var thief = mod.Npcs.Single();
        Assert.Equal(("MYM_Thief", "Parcel Thief", bench.Game("EncEcliptic02")), (thief.EditorID, thief.Name!.String, thief.DefaultTemplate.FormKey));
        foreach (var name in new[] { "Thief01", "Thief02" })
        {
            Assert.Equal((thief.FormKey, (short)Ref("Player").ID), (Ref(name).CreateReferenceToObject!.Object.FormKey, Ref(name).CreateReferenceToObject!.AliasID));
            Assert.True(Ref(name).Flags!.Value.HasFlag(AQuestAlias.Flag.InitiallyDisabled | AQuestAlias.Flag.Optional));
        }

        // an item nobody carries waits for a script; a carried one is created inside the first of the group
        Assert.Equal(AQuestAlias.Flag.Optional | AQuestAlias.Flag.QuestObject, Ref("Note").Flags);
        Assert.Null(Ref("Note").CreateReferenceToObject);
        var inside = Ref("Orders").CreateReferenceToObject!;
        Assert.Equal((mod.Books.Single(b => b.EditorID == "MYM_Orders").FormKey, (short)Ref("Thief01").ID, CreateReferenceToObject.CreateEnum.In),
            (inside.Object.FormKey, inside.AliasID, inside.Create));
        Assert.True(Ref("Orders").Flags!.Value.HasFlag(AQuestAlias.Flag.QuestObject));

        var place = (QuestLocationAlias)quest.Aliases!.Single(a => Name(a) == "Hideout");
        Assert.True(place.Flags!.Value.HasFlag(AQuestAlias.Flag.Optional));
        Assert.Equal(((int)place.ID, bench.Game("MapMarkerRefType")), (Ref("HideoutMarker").Location!.AliasID, Ref("HideoutMarker").Location!.RefType.FormKey));

        int[] Targets(int objective) => quest.Objectives.Single(o => o.Index == objective).Targets.Select(t => t.AliasID).ToArray();
        Assert.Empty(Targets(10));
        Assert.Equal([(int)Ref("Clerk").ID], Targets(20));
        Assert.Equal([(int)Ref("Thief01").ID, (int)Ref("Thief02").ID], Targets(30));
        Assert.Equal("Deal with the thieves", quest.Objectives.Single(o => o.Index == 30).DisplayText!.String);
    }

    [Theory]
    [InlineData("the marker's type is listed", "\"markerTypes\": [\"MapMarkerRefType\"]", "MapMarkerRefType")]
    [InlineData("the marker's type isn't listed", "\"markerTypes\": [\"BossRefType\"]", "BossRefType", "MapMarkerRefType")]
    [InlineData("there is no list", "\"markerTypes\": []", "MapMarkerRefType")]
    public void APlaceIsSearchedWithItsMarkersTypeOnce(string what, string types, params string[] expected)
    {
        _ = what;
        using var bench = new Bench();
        var text = Edit(QuestFileTests.Example, "\"markerTypes\": [\"MapMarkerRefType\"]", types, "{ \"objective\": 40, \"text\": \"Close the case in the records\" }",
            "{ \"objective\": 40, \"text\": \"Go to <Alias=Hideout>\", \"targets\": [\"Hideout\"] }");
        var quest = bench.Read(text).Quests.Single();
        var place = quest.Aliases!.OfType<QuestLocationAlias>().Single();
        Assert.Equal(expected.Select(bench.Game), place.Conditions.Select(c => c.Data).OfType<LocationHasRefTypeConditionData>().Select(d => d.FirstParameter.Link.FormKey));
        Assert.Equal([bench.Game("LocTypeDungeon")], place.Conditions.Select(c => c.Data).OfType<LocationHasKeywordConditionData>().Select(d => d.FirstParameter.Link.FormKey));
        // the objective points at the marker, not at the place
        var marker = quest.Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == "HideoutMarker");
        Assert.Equal((int)marker.ID, quest.Objectives.Single(o => o.Index == 40).Targets.Single().AliasID);
    }

    // In Starfield.esm the aliases that a text names have this flag (all 211 in quest names, 246 of 254 in objectives), and the
    // Creation Kit's documentation asks for it: without it the player sees the tag itself.
    [Theory]
    [InlineData("a quest's name", "\"name\": \"The Lost Parcel\"", "Clerk")]
    [InlineData("a log text", "The thieves are dead.", "Thief02")]
    [InlineData("an objective", "Read the note", "Note")]
    [InlineData("the talk menu", "About the delivery note.", "Orders")]
    [InlineData("an opening line", "You found the note? Good.", "Manager")]
    [InlineData("a choice", "Who took it?", "Thief01")]
    [InlineData("a reply", "Come back when you can.", "HideoutMarker")]
    [InlineData("a line of a scene", "Where is it?", "Clerk")]
    public void AnAliasThatATextNamesStoresItsText(string what, string said, string name)
    {
        _ = what;
        using var bench = new Bench();
        static HashSet<string> Storing(Quest quest) => quest.Aliases!.OfType<QuestReferenceAlias>().Where(a => a.Flags!.Value.HasFlag(AQuestAlias.Flag.StoresText)).Select(a => a.Name!).ToHashSet();
        Assert.Empty(Storing(bench.Read(Full).Quests.Single()));
        var tagged = said.StartsWith('"') ? $"\"name\": \"<Alias={name}> and <Alias=Player>\"" : $"<Alias.ShortName={name}> and <Alias=Player>";
        Assert.Equal([name], Storing(bench.Read(Edit(Full, said, tagged)).Quests.Single()));
    }

    // The marker's alias is another type (ReferenceAlias), so a script for one of the two can't be on the other.
    [Fact]
    public void AScriptOnAPlaceIsOnItsLocationAliasOnly()
    {
        using var bench = new Bench();
        var quest = bench.Read(Edit(QuestFileTests.Example, "\"scripts\": []", "\"scripts\": [ { \"name\": \"MYM:PlaceScript\", \"on\": \"Hideout\" } ]")).Quests.Single();
        var holder = Assert.Single(quest.VirtualMachineAdapter!.Aliases, a => a.Scripts.Any(s => s.Name == "MYM:PlaceScript"));
        Assert.Equal((short)quest.Aliases!.OfType<QuestLocationAlias>().Single().ID, holder.Property.Alias);
    }

    [Fact]
    public void ItemsTerminalsMessagesAndOptionsHaveTheirTexts()
    {
        using var bench = new Bench();
        var mod = bench.Read(Full);
        var note = mod.Books.Single(b => b.EditorID == "MYM_Note");
        Assert.Equal(("A Delivery Note", "The parcel never came.", null), (note.Name!.String, note.Text!.String, note.DataSlateHeaderLeft?.String));
        var orders = mod.Books.Single(b => b.EditorID == "MYM_Orders");
        Assert.Equal(("Orders", "Keep the parcel.", "Orders", null), (orders.Name!.String, orders.Text!.String, orders.DataSlateHeaderLeft?.String, orders.DataSlateHeaderRight?.String));

        var menu = mod.TerminalMenus.Single();
        Assert.Equal((mod.Terminals.Single(t => t.EditorID == "MYM_Records").Menu.FormKey, "MYM_Records_Menu", "Delivery Records"), (menu.FormKey, menu.EditorID, menu.Name!.String));
        Assert.Equal([("Parcel", "Status: lost."), ("Close the case", "Case closed.")],
            menu.MenuItems!.Select(i => (i.Text!.String, ((TerminalMenuItemDisplayText)i.Target!).DisplayText!.String)));

        var message = mod.Messages.Single();
        Assert.Equal(("MYM_Msg_Done", "The Lost Parcel: done.", 4u), (message.EditorID, message.Description!.String, message.DisplayTime));

        var option = mod.GameplayOptions.Single();
        Assert.Equal(("MYM_Option_Debug", GameplayOptions.DebugName), (option.EditorID, option.Name!.String));
        Assert.StartsWith("Shows The Lost Parcel's log lines on screen. ", option.Description!.String);
        var group = mod.GameplayOptionsGroups.Single();
        Assert.Equal(("MYM_Options", "The Lost Parcel"), (group.EditorID, group.Name!.String));
        Assert.Equal([option.FormKey], ((GameplayOptionsGroupLeaf)group.Options!).GameplayOptions.Select(o => o.FormKey));
    }

    // Nothing fills a tag in an option's text, so the quest's name can't be in it.
    [Fact]
    public void TheDebugOptionIsNamedAfterItsGroup()
    {
        using var bench = new Bench();
        var mod = bench.Read(Edit(QuestFileTests.Example, "\"name\": \"The Lost Parcel\", \"type\"", "\"name\": \"A Favor for <Alias=Clerk>\", \"type\""));
        Assert.StartsWith("Shows The Lost Parcel's log lines on screen. ", mod.GameplayOptions.Single().Description!.String);
    }

    [Fact]
    public void WithoutADebugOptionThereAreNoOptionRecords()
    {
        using var bench = new Bench();
        var mod = bench.Read(Edit(QuestFileTests.Example, "  \"debugOption\": { \"group\": \"The Lost Parcel\" },\n", ""));
        Assert.Empty(mod.GameplayOptions);
        Assert.Empty(mod.GameplayOptionsGroups);
    }

    [Fact]
    public void AConversationHasItsConditionsAndWhatEachChoiceDoes()
    {
        using var bench = new Bench();
        var quest = bench.Read(Full).Quests.Single();
        var scene = quest.Scenes.Single(s => s.EditorID == "MYM_AboutTheNote");
        var speaker = quest.Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == "Clerk").ID;
        Assert.Equal((int)speaker, ((GetIsAliasRefConditionData)scene.Conditions[0].Data).FirstParameter);
        Assert.Equal([(20, 1f), (30, 0f)], scene.Conditions.Skip(1).Select(c => (((GetStageDoneConditionData)c.Data).SecondParameter, ((ConditionFloat)c).ComparisonValue)));

        string Said(string line) => quest.DialogTopics.Single(t => t.EditorID == line).Responses.Single().Responses.Single().ResponseText!.String!;
        Assert.Equal(["About the delivery note.", "You found the note? Good.", "Who took it?", "Thank you."],
            new[] { "MYM_AboutTheNote_Prompt", "MYM_AboutTheNote_Line01", "MYM_AboutTheNote_Choice_Who_Player", "MYM_AboutTheNote_Choice_Accept_Reply" }.Select(Said));
        DialogResponses Reply(string choice) => quest.DialogTopics.Single(t => t.EditorID == $"MYM_AboutTheNote_Choice_{choice}_Reply").Responses.Single();
        Assert.Equal((scene.FormKey, (short?)null), (Reply("Who").StartScene.FormKey, Reply("Who").SetParentQuestStage?.OnEnd));
        Assert.Equal((true, (short?)30), (Reply("Accept").StartScene.IsNull, Reply("Accept").SetParentQuestStage?.OnEnd));
        Assert.Equal((true, (short?)null), (Reply("Bye").StartScene.IsNull, Reply("Bye").SetParentQuestStage?.OnEnd));
    }

    [Fact]
    public void ASceneHasItsLinesSpeakersStartAndStage()
    {
        using var bench = new Bench();
        var quest = bench.Read(Full).Quests.Single();
        var scene = quest.Scenes.Single(s => s.EditorID == "MYM_Quarrel");
        int Id(string name) => (int)quest.Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == name).ID;
        Assert.Equal([Id("Manager"), Id("Clerk")], scene.Actions!.Select(a => a.AliasID!.Value));
        Assert.Equal(Scene.Flag.BeginOnQuestStart, scene.Flags);   // and not 0x2, which would stop the quest when the scene ends
        Assert.Equal((short)20, scene.SetParentQuestStage!.OnEnd);
    }

    [Fact]
    public void OwnScriptsAreAttachedWithTheirProperties()
    {
        using var bench = new Bench();
        var mod = bench.Read(Full);
        var quest = mod.Quests.Single();
        Assert.Equal(["MYM:MainScript", "QuestFile:MYM_QuestScript"], quest.VirtualMachineAdapter!.Scripts.Select(s => s.Name));
        var script = quest.VirtualMachineAdapter.Scripts[0];
        ScriptObjectProperty Pointer(string name) => (ScriptObjectProperty)script.Properties.Single(p => p.Name == name);
        Assert.Equal(bench.Game("InorgCommonIron"), Pointer("Iron").Object.FormKey);
        Assert.Equal(mod.Books.Single(b => b.EditorID == "MYM_Note").FormKey, Pointer("OwnNote").Object.FormKey);
        Assert.Equal(mod.GameplayOptions.Single().FormKey, Pointer("Debugging").Object.FormKey);
        Assert.Equal((quest.FormKey, (short)-1), (Pointer("Me").Object.FormKey, Pointer("Me").Alias));
        short Id(string name) => (short)quest.Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == name).ID;
        Assert.Equal((quest.FormKey, Id("Thief02")), (Pointer("Alias_Thief02").Object.FormKey, Pointer("Alias_Thief02").Alias));
        Assert.Equal(-5, ((ScriptIntProperty)script.Properties.Single(p => p.Name == "Amount")).Data);
        Assert.Equal(3f, ((ScriptFloatProperty)script.Properties.Single(p => p.Name == "Share")).Data);
        Assert.Equal([true, false], script.Properties.OfType<ScriptBoolProperty>().Select(p => p.Data));
        Assert.Equal("hello", ((ScriptStringProperty)script.Properties.Single(p => p.Name == "Words")).Data);

        // two scripts on one alias share its entry, and a group's script is on each of them
        Assert.Equal([(Id("Player"), "MYM:PlayerScript MYM:OtherPlayerScript QuestFile:MYM_QuestPlayerScript"), (Id("Thief01"), "MYM:ThiefScript"), (Id("Thief02"), "MYM:ThiefScript")],
            quest.VirtualMachineAdapter.Aliases.Select(a => (a.Property.Alias, string.Join(" ", a.Scripts.Select(s => s.Name)))));
        Assert.All(quest.VirtualMachineAdapter.Aliases, a => Assert.Equal(quest.FormKey, a.Property.Object.FormKey));
    }

    // ---- the ID lock ----

    [Fact]
    public void ARebuildGivesTheSameBytesAndTheSameLock()
    {
        using var bench = new Bench();
        var first = bench.Write(Full);
        var locked = File.ReadAllText(bench.LockPath);
        Assert.Equal(first, bench.Write(Full));
        Assert.Equal(locked, File.ReadAllText(bench.LockPath));
    }

    [Fact]
    public void AddingEntriesInTheMiddleKeepsEveryFormId()
    {
        using var bench = new Bench();
        bench.Write(Full);
        var before = bench.Ids();
        var mod = bench.Read(Edit(Full,
            "\"opening\": [", "\"opening\": [\"Oh, it's you.\", ",
            "\"choices\": [\n", "\"choices\": [\n        { \"id\": \"Why\", \"player\": \"Why me?\", \"reply\": \"You are here.\" },\n",
            "\"items\": [\n", "\"items\": [\n    { \"id\": \"Label\", \"kind\": \"note\", \"shape\": \"Trait_KidStuff_Backpack_Note\", \"name\": \"A Label\", \"text\": \"Fragile.\" },\n"));
        var after = bench.Ids();
        Assert.All(before, kv => Assert.Equal(kv.Value, after[kv.Key]));
        Assert.Equal(["MYM_AboutTheNote_Choice_Why_Player", "MYM_AboutTheNote_Choice_Why_Player_Info", "MYM_AboutTheNote_Choice_Why_Reply",
            "MYM_AboutTheNote_Choice_Why_Reply_Info", "MYM_AboutTheNote_Line02", "MYM_AboutTheNote_Line02_Info", "MYM_Label"],
            after.Keys.Except(before.Keys).Order(StringComparer.Ordinal));
        // the plugin has the locked IDs, and links still reach the moved records
        Assert.All(mod.EnumerateMajorRecords(), r => Assert.Equal(after[r.EditorID!], r.FormKey.ID.ToString("X3")));
        var orders = mod.Quests.Single().Aliases!.OfType<QuestReferenceAlias>().Single(a => a.Name == "Orders");
        Assert.Equal(mod.Books.Single(b => b.EditorID == "MYM_Orders").FormKey, orders.CreateReferenceToObject!.Object.FormKey);
    }

    [Fact]
    public void ADeletedEntryStopsTheBuildUntilItIsForgotten()
    {
        using var bench = new Bench();
        bench.Write(QuestFileTests.Example);
        var locked = File.ReadAllText(bench.LockPath);
        var without = Edit(QuestFileTests.Example, ", { \"message\": \"Msg_Done\" }", "",
            "{ \"id\": \"Msg_Done\", \"text\": \"The Lost Parcel: done.\", \"seconds\": 4 }", "");
        var (mod, problems) = bench.Make(without);
        Assert.Null(mod);
        Assert.Equal(["LostParcel.quest.json(1): ids.lock.json has records that this file no longer makes: MYM_Msg_Done. " +
            "Fix: put the entries back under their old names, or build with --forget-removed to give up their FormIDs for good (an entry that you put back later gets a new one). " +
            "If they belong to another quest file in this folder, don't: give each quest file a folder of its own."], problems);
        Assert.Equal(locked, File.ReadAllText(bench.LockPath));

        (mod, problems) = bench.Make(without, forgetRemoved: true);
        Assert.NotNull(mod);
        Assert.Empty(problems);
        Assert.DoesNotContain("MYM_Msg_Done", bench.Ids().Keys);
        Assert.Equal(bench.Ids()["MYM_Quest"], mod.Quests.Single().FormKey.ID.ToString("X3"));

        // The message's FormID is retired: neither another message nor the same one again gets it.
        var retired = bench.Ids().Single(e => e.Value == "MYM_Msg_Done").Key;
        Assert.StartsWith(IdLock.Retired, retired);
        foreach (var id in new[] { "Msg_Other", "Msg_Done" })
        {
            (mod, problems) = bench.Make(QuestFileTests.Example.Replace("Msg_Done", id), forgetRemoved: true);
            Assert.Empty(problems);
            Assert.NotEqual(retired[IdLock.Retired.Length..], mod!.Messages.Single().FormKey.ID.ToString("X3"));
        }
    }

    // What builders made for 0.11.2 do with the plugin of QuestFile.Build.

    [Fact]
    public void ABuildersOwnSecondIdLockWins()
    {
        using var bench = new Bench();
        var all = bench.LockPath + ".all.json";
        Dictionary<string, uint> Ids(string text)
        {
            Dictionary<string, uint> ids = [];
            var written = bench.Read(text, mod =>
            {
                mod.Keywords.AddNew("MYM_MineY");
                mod.Keywords.AddNew("MYM_MineZ");
                IdLock.Apply(mod, all);
            });
            foreach (var r in written.EnumerateMajorRecords().Where(r => r.FormKey.ModKey == written.ModKey)) ids[r.EditorID!] = r.FormKey.ID;
            Assert.All(ids, id => Assert.Contains($"\"{id.Key}\": \"{id.Value:X3}\"", File.ReadAllText(all)));
            return ids;
        }
        var first = Ids(QuestFileTests.Example);
        // The quest file's own lock gives its new record the number of MYM_MineY.
        var second = Ids(Edit(QuestFileTests.Example, "{ \"id\": \"Msg_Done\",", "{ \"id\": \"Msg_New\", \"text\": \"New.\", \"seconds\": 4 }, { \"id\": \"Msg_Done\","));
        Assert.Equal(first["MYM_MineY"].ToString("X3"), bench.Ids()["MYM_Msg_New"]);
        Assert.All(first, id => Assert.Equal(id.Value, second[id.Key]));
        Assert.Equal(first.Count + 1, second.Count);
    }

    [Fact]
    public void ARecordCanBeRenamedAfterBuild()
    {
        using var bench = new Bench();
        FormKey Renamed() => bench.Read(QuestFileTests.Example, mod => mod.Messages.Single().EditorID = "BejX_Done").Messages.Single(m => m.EditorID == "BejX_Done").FormKey;
        var first = Renamed();
        var locked = File.ReadAllText(bench.LockPath);
        Assert.Equal(first, Renamed());
        Assert.Equal(first.ID.ToString("X3"), bench.Ids()["MYM_Msg_Done"]);
        Assert.Equal(locked, File.ReadAllText(bench.LockPath));
    }

    [Fact]
    public void APluginCanBeWrittenTwice()
    {
        using var bench = new Bench();
        var (mod, _) = bench.Make(QuestFileTests.Example);
        using var game = new GameData(bench.Data);
        game.Open("Starfield.esm");
        string output = bench.LockPath + ".out", other = bench.LockPath + ".other";
        var first = File.ReadAllBytes(PluginWriter.Write(mod!, output, game, Fixtures.NoGapCheck));
        Directory.CreateDirectory(Path.Combine(other, "LostParcel.esm"));   // a folder where the plugin should go
        Assert.ThrowsAny<IOException>(() => PluginWriter.Write(mod!, other, game, Fixtures.NoGapCheck));
        Directory.Delete(Path.Combine(other, "LostParcel.esm"));
        foreach (var folder in new[] { output, other }) Assert.Equal(first, File.ReadAllBytes(PluginWriter.Write(mod!, folder, game, Fixtures.NoGapCheck)));
    }

    // ---- the second pass ----

    [Theory]
    [InlineData("a name that is close to one of the right kind",
        new[] { "\"type\": \"QuestTypeActivities\"", "\"type\": \"QuestTypeActivity\"" },
        "(6): \"quest\", \"type\": there is no record \"QuestTypeActivity\" in Starfield.esm. Fix: use \"QuestTypeActivities\" if you meant that one, or add the plugin that has the record to \"masters\".")]
    [InlineData("a name like no other",
        new[] { "\"gameCharacter\": \"UC_NA_AlaraKatrango\"", "\"gameCharacter\": \"Bob\"" },
        "(10): character \"Clerk\", \"gameCharacter\": there is no record \"Bob\" in Starfield.esm. Fix: check the EditorID, or add the plugin that has it to \"masters\".")]
    [InlineData("a character there are many of",
        new[] { "\"gameCharacter\": \"UC_NA_AlaraKatrango\"", "\"gameCharacter\": \"EncEcliptic02\"" },
        "(10): character \"Clerk\", \"gameCharacter\": \"EncEcliptic02\" is not a unique character, so the game can't tell which one you mean. Fix: use a character there is only one of, or make a new one with \"template\".")]
    [InlineData("records of another kind, all in one run",
        new[] { "\"template\": \"EncEcliptic02\"", "\"template\": \"LocTypeDungeon\"", "\"shape\": \"LC115DoorControlsTerminal\"", "\"shape\": \"InorgCommonIron\"",
            "\"shape\": \"Trait_KidStuff_Backpack_Note\"", "\"shape\": \"InorgCommonIron\"", "\"keywords\": [\"LocTypeDungeon\"]", "\"keywords\": [\"BossRefType\"]",
            "\"marker\": \"MapMarkerRefType\"", "\"marker\": \"LocTypeDungeon\"", "\"arrives\": \"CityNewAtlantisLocation\"", "\"arrives\": \"InorgCommonIron\"" },
        "(11): character \"Thief\", \"template\": \"LocTypeDungeon\" is a record of the type Keyword, and this needs a character. Fix: use the EditorID of a character.",
        "(14): item \"Note\", \"shape\": \"InorgCommonIron\" is a record of the type MiscItem, and this needs a note, slate or book. Fix: use the EditorID of a note, slate or book.",
        "(18): terminal \"Records\", \"shape\": \"InorgCommonIron\" is a record of the type MiscItem, and this needs a terminal. Fix: use the EditorID of a terminal.",
        "(21): place \"Hideout\", \"keywords\": \"BossRefType\" is a record of the type LocationReferenceType, and this needs a keyword. Fix: use the EditorID of a keyword.",
        "(21): place \"Hideout\", \"marker\": \"LocTypeDungeon\" is a record of the type Keyword, and this needs a location reference type. Fix: use the EditorID of a location reference type.",
        "(25): stage 10, \"arrives\": \"InorgCommonIron\" is a record of the type MiscItem, and this needs a location. Fix: use the EditorID of a location.")]
    [InlineData("something to have that is no item",
        new[] { "\"when\": { \"read\": \"Note\", \"after\": 10 }", "\"when\": { \"has\": \"LocTypeDungeon\", \"count\": 5 }" },
        "(26): stage 20, \"has\": \"LocTypeDungeon\" is a record of the type Keyword, and this needs an item. Fix: use the EditorID of an item.")]
    [InlineData("a leveled list to have, which the player never holds",
        new[] { "\"when\": { \"read\": \"Note\", \"after\": 10 }", "\"when\": { \"has\": \"QB_List\" }" },
        "(26): stage 20, \"has\": \"QB_List\" is a record of the type LeveledItem, and this needs an item. Fix: use the EditorID of an item.")]
    [InlineData("a death the game doesn't allow",
        new[] { "\"gameCharacter\": \"UC_NA_AlaraKatrango\"", "\"gameCharacter\": \"QB_Boss\"", "\"when\": { \"killed\": \"Thief\"", "\"when\": { \"killed\": \"Clerk\"" },
        "(28): stage 40, \"killed\": the game keeps \"QB_Boss\" from dying (its Essential flag), so this stage would never be set. Fix: use another character, or make a new one with \"template\".")]
    [InlineData("a script property",
        new[] { "\"scripts\": []", "\"scripts\": [ { \"name\": \"MYM:S\", \"on\": \"quest\", \"properties\": {\n    \"Iron\": { \"record\": \"InorgCommonIrons\" } } } ]" },
        "(48): script \"MYM:S\", property \"Iron\": there is no record \"InorgCommonIrons\" in Starfield.esm. Fix: use \"InorgCommonIron\" if you meant that one, or add the plugin that has the record to \"masters\".")]
    [InlineData("a debug option the file doesn't have",
        new[] { "  \"debugOption\": { \"group\": \"The Lost Parcel\" },\n", "", "\"scripts\": []", "\"scripts\": [ { \"name\": \"MYM:S\", \"on\": \"quest\", \"properties\": { \"D\": { \"record\": \"Option_Debug\" } } } ]" },
        "(46): script \"MYM:S\", property \"D\": there is no record \"Option_Debug\" in Starfield.esm. Fix: check the EditorID, or add the plugin that has it to \"masters\".")]
    [InlineData("what a helper refuses",
        new[] { "\"template\": \"EncEcliptic02\"", "\"template\": \"QB_Ghost\"" },
        "(11): character \"Thief\": Template QB_Ghost has the IsGhost flag: pick a template that can be hurt. Fix: change this entry.")]
    [InlineData("a name that a conversation's lines need",
        new[] { "\"id\": \"Msg_Done\"", "\"id\": \"AboutTheNote_Prompt\"", "{ \"message\": \"Msg_Done\" }", "{ \"message\": \"AboutTheNote_Prompt\" }" },
        "(38): conversation \"AboutTheNote\": LostParcel.esm already has a record named MYM_AboutTheNote_Prompt (Message), a name Quests.Conversation \"MYM_AboutTheNote\" would give its scene or one of its lines (EditorIDs must differ even in case): pick another scene EditorID. Fix: change this entry.")]
    [InlineData("a master that isn't installed",
        new[] { "\"masters\": [\"Starfield.esm\"]", "\"masters\": [\"Starfield.esm\",\n \"Missing.esm\"]" },
        "(5): \"masters\": Missing.esm is not in <Data>. Fix: check the name and the Data folder, or install that plugin.")]
    public void AMistakeOnlyTheGamesRecordsShowIsReported(string what, string[] edits, params string[] expected)
    {
        _ = what;
        using var bench = new Bench();
        var (_, problems) = bench.Make(Edit(QuestFileTests.Example, edits));
        Assert.Equal(expected.Select(e => QuestFileTests.FileName + e), problems.Select(p => p.Replace(bench.Data, "<Data>")));
        Assert.False(File.Exists(bench.LockPath));
    }

    [Fact]
    public void AnItemOfTheGameOrOfTheFileCanBeWhatThePlayerMustHave()
    {
        using var bench = new Bench();
        foreach (var name in new[] { "InorgCommonIron", "Note" })
            Assert.Empty(bench.Make(Edit(QuestFileTests.Example, "\"when\": { \"read\": \"Note\", \"after\": 10 }", $"\"when\": {{ \"has\": \"{name}\" }}")).Problems);
    }
}

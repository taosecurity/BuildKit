using Xunit;

namespace BuildKit.Tests;

// The checks of a quest file (QuestFileReader.cs, QuestFileRules.cs): each test changes the example file of QuestFileTests.cs
// and expects exactly the messages listed, each with its line and its fix.
public class QuestFileReaderTests
{
    static void Expect(string[] edits, params string[] expected)
    {
        var text = QuestFileTests.Example;
        for (var i = 0; i < edits.Length; i += 2)
        {
            Assert.Contains(edits[i], text);
            text = text.Replace(edits[i], edits[i + 1]);
        }
        Assert.Equal(expected.Select(e => QuestFileTests.FileName + e), QuestFileTests.Messages(text));
    }

    [Theory]
    [InlineData("an unknown field",
        new[] { "\"questItem\": true },\n    { \"id\": \"Orders\"", "\"questitem\": true },\n    { \"id\": \"Orders\"" },
        "(14): item \"Note\": there is no field \"questitem\" here. Fix: use \"questItem\".")]
    [InlineData("an unknown field with no near name",
        new[] { "\"carriedBy\": \"Thief\"", "\"weight\": 2" },
        "(15): item \"Orders\": there is no field \"weight\" here. Fix: use one of \"id\", \"kind\", \"shape\", \"name\", \"text\", \"headerLeft\", \"headerRight\", \"carriedBy\" and \"questItem\".")]
    [InlineData("an unknown field at the top",
        new[] { "\"prefix\": \"MYM_\"", "\"prefix\": \"MYM_\", \"voices\": []" },
        "(5): there is no field \"voices\" here. Fix: use one of \"questFile\", \"plugin\", \"masters\", \"prefix\", \"quest\", \"debugOption\", \"characters\", \"items\", \"terminals\", \"places\", \"messages\", \"stages\", \"objectives\", \"conversations\", \"scenes\" and \"scripts\".")]
    [InlineData("a repeated field",
        new[] { "\"name\": \"Parcel Thief\", \"count\": 2", "\"name\": \"Parcel Thief\",\n      \"count\": 2, \"name\": \"Thug\"" },
        "(12): character \"Thief\": \"name\" is already here on line 11. Fix: keep one of them.")]
    [InlineData("a missing field",
        new[] { "\"id\": \"Msg_Done\", \"text\": \"The Lost Parcel: done.\", \"seconds\": 4", "\"id\": \"Msg_Done\", \"seconds\": 4" },
        "(22): message \"Msg_Done\": \"text\" is missing. Fix: add \"text\": \"...\".")]
    [InlineData("a missing field at the top",
        new[] { "  \"prefix\": \"MYM_\",\n", "" },
        "(1): \"prefix\" is missing. Fix: add \"prefix\": \"...\".")]
    [InlineData("an entry without its name",
        new[] { "{ \"id\": \"Clerk\", \"gameCharacter\"", "{ \"gameCharacter\"" },
        "(10): entry 1 of \"characters\": \"id\" is missing. Fix: add \"id\": \"...\".",
        "(33): objective 20, \"targets\": there is no character, item or place \"Clerk\". Fix: use one of Thief, Note, Orders, Hideout, or add it to \"characters\", \"items\" or \"places\".",
        "(38): conversation \"AboutTheNote\", \"speaker\": there is no character \"Clerk\". Fix: add it to \"characters\".")]
    [InlineData("a new character without a name",
        new[] { "\"name\": \"Parcel Thief\", ", "" },
        "(11): character \"Thief\": \"name\" is missing, and \"template\" needs it. Fix: add \"name\": \"...\".")]
    [InlineData("a text where a number goes",
        new[] { "\"count\": 2", "\"count\": \"2\"" },
        "(11): character \"Thief\", \"count\": this is a text, not a whole number. Fix: write a whole number, such as 10.")]
    [InlineData("a fraction where a whole number goes",
        new[] { "\"pay\": 100", "\"pay\": 99.5" },
        "(29): stage 50, \"pay\": this is the number 99.5, not a whole number. Fix: write a whole number, such as 10.")]
    [InlineData("a number where a text goes",
        new[] { "\"log\": \"The case is closed.\"", "\"log\": 5" },
        "(29): stage 50, \"log\": this is the number 5, not a text. Fix: write a text, such as \"...\".")]
    [InlineData("a text where true or false goes",
        new[] { "\"goodbye\": true", "\"goodbye\": \"yes\"" },
        "(43): conversation \"AboutTheNote\", choice \"Bye\", \"goodbye\": this is a text, not true or false. Fix: write true or false, such as true.")]
    [InlineData("null",
        new[] { "\"log\": \"The case is closed.\"", "\"log\": null" },
        "(29): stage 50, \"log\": this is null, not a text. Fix: write a text, such as \"...\".")]
    [InlineData("one entry where a list goes",
        new[] { "\"targets\": [\"Clerk\"]", "\"targets\": \"Clerk\"" },
        "(33): objective 20, \"targets\": this is a text, not a list in [ ]. Fix: write a list in [ ], such as [ ... ].")]
    [InlineData("a text where an entry goes",
        new[] { "\"scenes\": []", "\"scenes\": [\"Talk\"]" },
        "(46): entry 1 of \"scenes\": this is a text, not an entry in { }. Fix: write an entry in { }, such as { ... }.")]
    [InlineData("an empty text",
        new[] { "\"text\": \"Read the note\"", "\"text\": \" \"" },
        "(32): objective 10, \"text\": the text is empty. Fix: write a text.")]
    [InlineData("an empty text that may be left out",
        new[] { "\"headerLeft\": \"Orders\"", "\"headerLeft\": \"\"" },
        "(15): item \"Orders\", \"headerLeft\": the text is empty. Fix: write a text, or take the field out.")]
    [InlineData("a value that is not on the list",
        new[] { "\"kind\": \"note\"", "\"kind\": \"letter\"" },
        "(14): item \"Note\", \"kind\": \"letter\" is not one of its values. Fix: write \"note\" or \"slate\".")]
    [InlineData("a game character with a count",
        new[] { "\"gameCharacter\": \"UC_NA_AlaraKatrango\"", "\"gameCharacter\": \"UC_NA_AlaraKatrango\", \"count\": 1" },
        "(10): character \"Clerk\": \"count\" works only together with \"template\". Fix: take \"count\" out, or add \"template\".")]
    [InlineData("a note with a header",
        new[] { "\"text\": \"The parcel never came.\"", "\"text\": \"The parcel never came.\", \"headerLeft\": \"Note\"" },
        "(14): item \"Note\": \"headerLeft\" works only together with \"kind\": \"slate\". Fix: take \"headerLeft\" out, or add \"kind\": \"slate\".")]
    [InlineData("a character with neither kind",
        new[] { "\"id\": \"Clerk\", \"gameCharacter\": \"UC_NA_AlaraKatrango\"", "\"id\": \"Clerk\"" },
        "(10): character \"Clerk\": one of \"gameCharacter\" or \"template\" is missing. Fix: add the one you want.")]
    [InlineData("two actions in one entry",
        new[] { "{ \"complete\": 10 }, { \"show\": 20 }", "{ \"complete\": 10, \"show\": 20 }" },
        "(26): stage 20, \"do\": \"complete\" and \"show\" can't be together in one entry. Fix: keep one of them.")]
    [InlineData("a trigger that says nothing",
        new[] { "\"when\": { \"read\": \"Note\", \"after\": 10 }", "\"when\": { \"after\": 10 }" },
        "(26): stage 20, \"when\": one of \"arrives\", \"read\", \"has\" or \"killed\" is missing. Fix: add the one you want.")]
    public void AFieldThatIsWrongIsRefused(string what, string[] edits, params string[] expected) { _ = what; Expect(edits, expected); }

    [Theory]
    [InlineData("a count of 0",
        new[] { "\"count\": 2", "\"count\": 0" },
        "(11): character \"Thief\", \"count\": 0 is not from 1 to 99. Fix: write a number from 1 to 99.")]
    [InlineData("a count of 100",
        new[] { "\"count\": 2", "\"count\": 100" },
        "(11): character \"Thief\", \"count\": 100 is not from 1 to 99. Fix: write a number from 1 to 99.")]
    [InlineData("a stage above 65535",
        new[] { "\"stage\": 20,", "\"stage\": 65536," },
        "(26): stage 65536, \"stage\": 65536 is not from 0 to 65535. Fix: write a number from 0 to 65535.",
        "(38): conversation \"AboutTheNote\", \"done\": there is no stage \"20\". Fix: use one of 10, 65536, 30, 40, 50, or add it to \"stages\".")]
    [InlineData("ten choices",
        new[] { "\"choices\": [\n", "\"choices\": [\n        { \"player\": \"Q0\", \"reply\": \"A\" },\n        { \"player\": \"Q1\", \"reply\": \"A\" },\n        { \"player\": \"Q2\", \"reply\": \"A\" },\n        { \"player\": \"Q3\", \"reply\": \"A\" },\n        { \"player\": \"Q4\", \"reply\": \"A\" },\n        { \"player\": \"Q5\", \"reply\": \"A\" },\n        { \"player\": \"Q6\", \"reply\": \"A\" },\n" },
        "(40): conversation \"AboutTheNote\", \"choices\": the list has 10 entries, and the most is 9. Fix: take 1 out, or split it into two.")]
    [InlineData("eleven terminal entries",
        new[] { "\"entries\": [ ", "\"entries\": [ { \"title\": \"T\", \"text\": \"X\" }, { \"title\": \"T\", \"text\": \"X\" }, { \"title\": \"T\", \"text\": \"X\" }, { \"title\": \"T\", \"text\": \"X\" }, { \"title\": \"T\", \"text\": \"X\" }, { \"title\": \"T\", \"text\": \"X\" }, { \"title\": \"T\", \"text\": \"X\" }, { \"title\": \"T\", \"text\": \"X\" }, { \"title\": \"T\", \"text\": \"X\" }, " },
        "(19): terminal \"Records\", \"entries\": the list has 11 entries, and the most is 10. Fix: take 1 out, or split it into two.")]
    [InlineData("no opening line",
        new[] { "[\"You found the note? Good.\"]", "[]" },
        "(39): conversation \"AboutTheNote\", \"opening\": the list is empty. Fix: add at least 1.")]
    public void ANumberOrListPastItsLimitIsRefused(string what, string[] edits, params string[] expected) { _ = what; Expect(edits, expected); }

    [Theory]
    [InlineData("a name used twice in another case",
        new[] { "\"id\": \"Msg_Done\"", "\"id\": \"note\"" },
        "(22): message \"note\", \"id\": \"note\" is already used on line 14. Fix: give every entry a name of its own (capital letters don't make a name different).",
        "(29): stage 50, \"message\": there is no message \"Msg_Done\". Fix: add it to \"messages\".")]
    [InlineData("the name of the player",
        new[] { "\"id\": \"Hideout\"", "\"id\": \"player\"" },
        "(21): place \"player\", \"id\": \"player\" is the name BuildKit gives to the player. Fix: pick another name.")]
    [InlineData("a name with a space",
        new[] { "\"id\": \"Hideout\"", "\"id\": \"The Hideout\"" },
        "(21): place \"The Hideout\", \"id\": \"The Hideout\" can't be used as a name. Fix: use only letters, digits and _, with a letter first.")]
    [InlineData("a name BuildKit makes itself",
        new[] { "\"id\": \"Hideout\"", "\"id\": \"Thief02\"" },
        "(21): \"id\": BuildKit makes a record or alias named \"Thief02\" for the entry on line 11, so the name is taken. Fix: pick another name.")]
    [InlineData("two choices of one name",
        new[] { "\"id\": \"Bye\"", "\"id\": \"who\"" },
        "(43): conversation \"AboutTheNote\", choice \"who\", \"id\": \"who\" is already used on line 41. Fix: give every entry a name of its own (capital letters don't make a name different).")]
    [InlineData("a stage twice",
        new[] { "{ \"stage\": 40,", "{ \"stage\": 30," },
        "(28): stage 30 is already on line 27. Fix: give every stage a number of its own.")]
    [InlineData("an objective twice",
        new[] { "{ \"objective\": 40,", "{ \"objective\": 30," },
        "(28): stage 40, \"show\": there is no objective \"40\". Fix: use one of 10, 20, 30, or add it to \"objectives\".",
        "(29): stage 50, \"complete\": there is no objective \"40\". Fix: use one of 10, 20, 30, or add it to \"objectives\".",
        "(35): objective 30 is already on line 34. Fix: give every objective a number of its own.")]
    [InlineData("a prefix that starts with a digit",
        new[] { "\"MYM_\"", "\"4MM_\"" },
        "(5): \"prefix\": \"4MM_\" can't be used as a name. Fix: use only letters, digits and _, with a letter first.")]
    public void ANameThatIsTakenOrCantBeUsedIsRefused(string what, string[] edits, params string[] expected) { _ = what; Expect(edits, expected); }

    [Theory]
    [InlineData("a character that is not there",
        new[] { "\"killed\": \"Thief\"", "\"killed\": \"Thieff\"" },
        "(28): stage 40, \"killed\": there is no character \"Thieff\". Fix: use one of Clerk, Thief, or add it to \"characters\".")]
    [InlineData("a name in another case",
        new[] { "\"killed\": \"Thief\"", "\"killed\": \"thief\"" },
        "(28): stage 40, \"killed\": there is no character \"thief\". Fix: use one of Clerk, Thief, or add it to \"characters\".")]
    [InlineData("an item where a terminal goes",
        new[] { "\"place\": \"Records\"", "\"place\": \"Note\"" },
        "(28): stage 40, \"place\": \"Note\" is an item, and this needs a terminal. Fix: use one of Records.")]
    [InlineData("a character of the game brought in",
        new[] { "\"bring\": \"Thief\"", "\"bring\": \"Clerk\"" },
        "(27): stage 30, \"bring\": \"Clerk\" is a character of the game, and this needs a new character (one with a \"template\"). Fix: use one of Thief.")]
    [InlineData("a group as the speaker",
        new[] { "\"speaker\": \"Clerk\"", "\"speaker\": \"Thief\"" },
        "(38): conversation \"AboutTheNote\", \"speaker\": \"Thief\" is a group of 2 characters, and this needs one character. Fix: use one of Clerk.")]
    [InlineData("a place without a marker as a target",
        new[] { "\"targets\": [\"Clerk\"]", "\"targets\": [\"Hideout\"]", "\"markerTypes\": [\"MapMarkerRefType\"], \"marker\": \"MapMarkerRefType\"", "\"markerTypes\": [\"MapMarkerRefType\"]" },
        "(33): objective 20, \"targets\": \"Hideout\" is a place without a \"marker\", and this needs a character, an item or a place with a \"marker\". Fix: use one of Clerk, Thief, Note, Orders.")]
    [InlineData("a stage that is not there",
        new[] { "\"stage\": 30 }", "\"stage\": 35 }" },
        "(42): conversation \"AboutTheNote\", choice \"Accept\", \"stage\": there is no stage \"35\". Fix: use one of 10, 20, 30, 40, 50, or add it to \"stages\".")]
    [InlineData("an objective that is not there",
        new[] { "{ \"show\": 30 }", "{ \"show\": 31 }" },
        "(27): stage 30, \"show\": there is no objective \"31\". Fix: use one of 10, 20, 30, 40, or add it to \"objectives\".")]
    [InlineData("a scene that is not there",
        new[] { "{ \"place\": \"Records\" }", "{ \"startScene\": \"Talk\" }" },
        "(28): stage 40, \"startScene\": there is no scene \"Talk\". Fix: add it to \"scenes\".")]
    [InlineData("an alias in a text that is not there",
        new[] { "\"text\": \"Deal with the thieves\"", "\"text\": \"Kill <Alias=Thief> and <Alias.ShortName=Thief02>\"" },
        "(34): objective 30, \"text\": the text names <Alias=Thief>, and the quest has no such alias. Fix: use one of Player, Clerk, Thief01, Thief02, Note, Orders, Hideout, HideoutMarker.")]
    [InlineData("an alias in a message, an item and a terminal, where the game doesn't fill it in",
        new[] { "\"The Lost Parcel: done.\"", "\"<Alias=Clerk> thanks you.\"", "\"The parcel never came.\"", "\"Ask <Alias.ShortName=Clerk>.\"", "\"Status: lost.\"", "\"Lost by <Alias=Clerk>.\"" },
        "(14): item \"Note\", \"text\": the text has <Alias.ShortName=Clerk>, which can't be filled in here, so the player would see the tag itself. Fix: write the name instead.",
        "(19): terminal \"Records\", entry 1, \"text\": the text has <Alias=Clerk>, which can't be filled in here, so the player would see the tag itself. Fix: write the name instead.",
        "(22): message \"Msg_Done\", \"text\": the text has <Alias=Clerk>, which can't be filled in here, so the player would see the tag itself. Fix: write the name instead.")]
    public void AReferenceToNothingOrToTheWrongKindIsRefused(string what, string[] edits, params string[] expected) { _ = what; Expect(edits, expected); }

    [Theory]
    [InlineData("a newer version",
        new[] { "\"questFile\": 1", "\"questFile\": 2" },
        "(2): \"questFile\": this BuildKit reads quest files of version 1, not 2. Fix: write 1, or use the BuildKit version the file was made for.")]
    [InlineData("a folder in the plugin name",
        new[] { "\"LostParcel.esm\"", "\"dist/LostParcel.esm\"" },
        "(3): \"plugin\", \"file\": \"dist/LostParcel.esm\" is not a plain plugin file name. Fix: write a name such as MyMod.esm, without a folder.")]
    [InlineData("an esp",
        new[] { "\"LostParcel.esm\"", "\"LostParcel.esp\"" },
        "(3): \"plugin\", \"file\": BuildKit writes master plugins, and \"LostParcel.esp\" doesn't end in .esm. Fix: name it LostParcel.esm.")]
    [InlineData("a space in the plugin name",
        new[] { "\"LostParcel.esm\"", "\"Lost Parcel.esm\"" },
        "(3): \"plugin\", \"file\": the plugin name \"Lost Parcel.esm\" has a space. Fix: name it LostParcel.esm.")]
    [InlineData("the game's own plugin name",
        new[] { "\"LostParcel.esm\"", "\"sfbgs003.esm\"" },
        "(3): \"plugin\", \"file\": \"sfbgs003.esm\" is the name of one of the game's own plugins. Fix: give your plugin a name of its own.")]
    [InlineData("a name that ends in the game's",
        new[] { "\"LostParcel.esm\"", "\"LostParcel-ShatteredSpace.esm\"" },
        "(3): \"plugin\", \"file\": \"LostParcel-ShatteredSpace.esm\" ends in the name of the game's plugin ShatteredSpace, and Starfield doesn't load such plugins. Fix: name it LostParcel-ShatteredSpaceAddon.esm.")]
    [InlineData("a name that ends in a Creation's",
        new[] { "\"LostParcel.esm\"", "\"LostParcel-sfbgs003.esm\"" },
        "(3): \"plugin\", \"file\": \"LostParcel-sfbgs003.esm\" ends in the name of the game's plugin sfbgs003, and Starfield doesn't load such plugins. Fix: name it LostParcel-sfbgs003Addon.esm.")]
    [InlineData("a BlueprintShips name",
        new[] { "\"LostParcel.esm\"", "\"BlueprintShips-LostParcel.esm\"" },
        "(3): \"plugin\", \"file\": \"BlueprintShips-LostParcel.esm\" starts with BlueprintShips-, and Starfield doesn't load such plugins. Fix: pick another name.")]
    [InlineData("a master twice",
        new[] { "[\"Starfield.esm\"]", "[\"Starfield.esm\", \"starfield.esm\"]" },
        "(4): \"masters\": \"starfield.esm\" is in the list twice. Fix: take one out.")]
    [InlineData("the plugin as its own master",
        new[] { "[\"Starfield.esm\"]", "[\"Starfield.esm\", \"LostParcel.esm\"]" },
        "(4): \"masters\": \"LostParcel.esm\" is the plugin this file makes. Fix: take it out: list only the plugins it uses.")]
    [InlineData("a place with nothing to look for",
        new[] { "\"keywords\": [\"LocTypeDungeon\"], \"markerTypes\": [\"MapMarkerRefType\"], ", "" },
        "(21): place \"Hideout\": nothing says which place to pick. Fix: add \"keywords\" or \"markerTypes\".")]
    [InlineData("a percent sign in a message",
        new[] { "\"The Lost Parcel: done.\"", "\"100% done.\"" },
        "(22): message \"Msg_Done\", \"text\": the text has a \"%\", which the game reads as the place of a number. Fix: write \"percent\".")]
    [InlineData("two lines of Papyrus",
        new[] { "{ \"pay\": 100 }", "{ \"papyrus\": \"Foo()\\nBar()\" }" },
        "(29): stage 50, \"papyrus\": the Papyrus has a line break. Fix: write one line per \"papyrus\" entry.")]
    [InlineData("a stage and a goodbye",
        new[] { "\"stage\": 30 }", "\"stage\": 30, \"goodbye\": true }" },
        "(42): conversation \"AboutTheNote\": a choice with a \"stage\" already ends the conversation. Fix: take \"goodbye\" out.")]
    [InlineData("a conversation nobody can leave",
        new[] { "\"stage\": 30 }", "\"goodbye\": false }", "\"goodbye\": true }", "\"goodbye\": false }" },
        "(40): conversation \"AboutTheNote\": no choice ends the conversation, so the player can't leave it. Fix: add \"goodbye\": true or a \"stage\" to a choice.")]
    [InlineData("a stage that waits for itself",
        new[] { "\"after\": 10", "\"after\": 20" },
        "(26): stage 20, \"after\": the stage waits for itself, so it would never be set. Fix: name the stage that comes before it, or take \"after\" out.")]
    [InlineData("a terminal placed by the stage that ends the quest",
        new[] { "{ \"pay\": 100 }", "{ \"place\": \"Records\" }" },
        "(29): stage 50, \"place\": the stage ends the quest, and its terminals are taken away with it. Fix: place the terminal in an earlier stage.")]
    public void ARuleTheFileBreaksIsRefused(string what, string[] edits, params string[] expected) { _ = what; Expect(edits, expected); }

    [Theory]
    [InlineData("a scene between one character and itself",
        new[] { "\"count\": 2 }\n", "\"count\": 2 },\n    { \"id\": \"Boss\", \"template\": \"EncEcliptic02\", \"name\": \"The Boss\" }\n", "\"scenes\": []", "\"scenes\": [ { \"id\": \"Talk\", \"first\": \"Clerk\", \"second\": \"Clerk\", \"start\": \"quest\", \"stage\": 10, \"lines\": [ { \"by\": \"Clerk\", \"text\": \"Hello.\" }, { \"by\": \"Boss\", \"text\": \"Well?\" } ] } ]" },
        "(47): scene \"Talk\": \"first\" and \"second\" are the same character. Fix: name two different ones.")]
    [InlineData("a line by someone else",
        new[] { "\"count\": 2 }\n", "\"count\": 2 },\n    { \"id\": \"Boss\", \"template\": \"EncEcliptic02\", \"name\": \"The Boss\" }\n", "\"scenes\": []", "\"scenes\": [ { \"id\": \"Talk\", \"first\": \"Clerk\", \"second\": \"Guard\", \"start\": \"quest\", \"stage\": 10, \"lines\": [ { \"by\": \"Clerk\", \"text\": \"Hello.\" }, { \"by\": \"Boss\", \"text\": \"Well?\" } ] } ]", "\"id\": \"Clerk\", \"gameCharacter\": \"UC_NA_AlaraKatrango\" },", "\"id\": \"Clerk\", \"gameCharacter\": \"UC_NA_AlaraKatrango\" }, { \"id\": \"Guard\", \"gameCharacter\": \"UC_NA_Guard\" }," },
        "(47): scene \"Talk\": \"Boss\" is not in this scene. Fix: use Clerk or Guard.")]
    [InlineData("a scene that sets a high stage",
        new[] { "\"count\": 2 }\n", "\"count\": 2 },\n    { \"id\": \"Boss\", \"template\": \"EncEcliptic02\", \"name\": \"The Boss\" }\n", "\"scenes\": []", "\"scenes\": [ { \"id\": \"Talk\", \"first\": \"Clerk\", \"second\": \"Boss\", \"start\": \"quest\", \"stage\": 40000, \"lines\": [ { \"by\": \"Clerk\", \"text\": \"Hello.\" }, { \"by\": \"Boss\", \"text\": \"Well?\" } ] } ]", "{ \"stage\": 50, \"log\"", "{ \"stage\": 40000, \"log\"", "\"stage\": 50 }", "\"stage\": 40000 }" },
        "(47): scene \"Talk\", \"stage\": a choice or a scene can't set stage 40000: the highest is 32767. Fix: give the stage a number up to 32767.")]
    public void ASceneThatCantPlayIsRefused(string what, string[] edits, params string[] expected) { _ = what; Expect(edits, expected); }

    [Theory]
    [InlineData("a script name with a dot",
        new[] { "\"scripts\": []", "\"scripts\": [ { \"name\": \"QuestScript.psc\", \"on\": \"quest\", \"properties\": { \"Goods\": { \"record\": \"Note\" }, \"Iron\": { \"record\": \"InorgCommonIron\" }, \"Boss\": { \"alias\": \"Thief01\" }, \"Need\": { \"int\": 5 }, \"Wait\": { \"float\": 3 }, \"Loud\": { \"bool\": true }, \"Mark\": { \"text\": \"LP\" } } } ]" },
        "(47): script \"QuestScript.psc\", \"name\": \"QuestScript.psc\" is not a script name. Fix: write the name after Scriptname in the script, such as MyMod:MyQuestScript.")]
    [InlineData("a script on a terminal",
        new[] { "\"scripts\": []", "\"scripts\": [ { \"name\": \"MyMod:QuestScript\", \"on\": \"Records\", \"properties\": { \"Goods\": { \"record\": \"Note\" }, \"Iron\": { \"record\": \"InorgCommonIron\" }, \"Boss\": { \"alias\": \"Thief01\" }, \"Need\": { \"int\": 5 }, \"Wait\": { \"float\": 3 }, \"Loud\": { \"bool\": true }, \"Mark\": { \"text\": \"LP\" } } } ]" },
        "(47): script \"MyMod:QuestScript\", \"on\": \"Records\" is a terminal, and this needs \"quest\", \"Player\", a character, an item or a place. Fix: use one of quest, Player, Clerk, Thief, Note, Orders, Hideout.")]
    [InlineData("a property of two kinds",
        new[] { "\"scripts\": []", "\"scripts\": [ { \"name\": \"MyMod:QuestScript\", \"on\": \"quest\", \"properties\": { \"Goods\": { \"record\": \"Note\" }, \"Iron\": { \"record\": \"InorgCommonIron\" }, \"Boss\": { \"alias\": \"Thief01\" }, \"Need\": { \"int\": 5, \"float\": 5 }, \"Wait\": { \"float\": 3 }, \"Loud\": { \"bool\": true }, \"Mark\": { \"text\": \"LP\" } } } ]" },
        "(47): script \"MyMod:QuestScript\", property \"Need\": \"int\" and \"float\" can't be together in one entry. Fix: keep one of them.")]
    [InlineData("a place as a record",
        new[] { "\"scripts\": []", "\"scripts\": [ { \"name\": \"MyMod:QuestScript\", \"on\": \"quest\", \"properties\": { \"Goods\": { \"record\": \"Hideout\" }, \"Iron\": { \"record\": \"InorgCommonIron\" }, \"Boss\": { \"alias\": \"Thief01\" }, \"Need\": { \"int\": 5 }, \"Wait\": { \"float\": 3 }, \"Loud\": { \"bool\": true }, \"Mark\": { \"text\": \"LP\" } } } ]" },
        "(47): script \"MyMod:QuestScript\", property \"Goods\", \"record\": \"Hideout\" is a place, and this needs a record. Fix: use one of Quest, Clerk, Thief, Note, Orders, Records, Msg_Done, AboutTheNote.")]
    [InlineData("a group as an alias",
        new[] { "\"scripts\": []", "\"scripts\": [ { \"name\": \"MyMod:QuestScript\", \"on\": \"quest\", \"properties\": { \"Goods\": { \"record\": \"Note\" }, \"Iron\": { \"record\": \"InorgCommonIron\" }, \"Boss\": { \"alias\": \"Thief\" }, \"Need\": { \"int\": 5 }, \"Wait\": { \"float\": 3 }, \"Loud\": { \"bool\": true }, \"Mark\": { \"text\": \"LP\" } } } ]" },
        "(47): script \"MyMod:QuestScript\", property \"Boss\", \"alias\": \"Thief\" is a group of 2 characters, and this needs the alias of one character, item or place. Fix: use one of Player, Clerk, Thief01, Thief02, Note, Orders, Hideout, HideoutMarker.")]
    public void AScriptThatCantBeAttachedIsRefused(string what, string[] edits, params string[] expected) { _ = what; Expect(edits, expected); }

    [Fact]
    public void EveryMistakeIsReportedInOneRunSortedByLine() => Expect(
        ["\"killed\": \"Thief\"", "\"killed\": \"Thieff\"", "\"prefix\": \"MYM_\"", "\"prefix\": \"MYM-\"", "\"goodbye\": true", "\"godbye\": true"],
        "(5): \"prefix\": \"MYM-\" can't be used as a name. Fix: use only letters, digits and _, with a letter first.",
        "(28): stage 40, \"killed\": there is no character \"Thieff\". Fix: use one of Clerk, Thief, or add it to \"characters\".",
        "(43): conversation \"AboutTheNote\", choice \"Bye\": there is no field \"godbye\" here. Fix: use \"goodbye\".");

    [Fact]
    public void AStageAbove32767IsRefusedOnAChoiceAndTakenOnATerminalEntry() => Expect(
        ["{ \"stage\": 50, \"log\"", "{ \"stage\": 40000, \"log\"", "\"stage\": 50 }", "\"stage\": 40000 }", "\"stage\": 30 }", "\"stage\": 40000 }"],
        "(42): conversation \"AboutTheNote\", choice \"Accept\", \"stage\": a choice or a scene can't set stage 40000: the highest is 32767. " +
        "Fix: give the stage a number up to 32767.");

    [Fact]
    public void ALongListOfNamesOffersTheEightClosest()
    {
        var more = string.Concat(Enumerable.Range(1, 9).Select(i => $"    {{ \"id\": \"Guard{i}\", \"gameCharacter\": \"UC_NA_Guard\" }},\n"));
        Expect(["    { \"id\": \"Clerk\",", more + "    { \"id\": \"Clerk\",", "\"killed\": \"Thief\"", "\"killed\": \"Guard\""],
            "(37): stage 40, \"killed\": there is no character \"Guard\". " +
            "Fix: use one of Guard1, Guard2, Guard3, Guard4, Guard5, Guard6, Guard7, Guard8, or add it to \"characters\".");
    }

    [Fact]
    public void ControlCharactersInANameAreShownAsCodes() => Expect(["\"killed\": \"Thief\"", "\"killed\": \"Th\\u001b[31mief\\u202e\""],
        "(28): stage 40, \"killed\": there is no character \"Th\\x1B[31mief\\u202E\". Fix: use one of Clerk, Thief, or add it to \"characters\".");

    [Theory]
    [InlineData("a missing comma", "\"prefix\": \"MYM_\",", "\"prefix\": \"MYM_\"", 6)]
    [InlineData("a text without its end", "\"I found a delivery note.\"", "\"I found a delivery note.", 25)]
    [InlineData("half of a pair", "\"I'll get it back.\"", "\"\\ud83d\"", 42)]
    [InlineData("more after the end", "\"scripts\": []\n}", "\"scripts\": []\n}\n}", 49)]
    [InlineData("a list never closed", "\"scripts\": []\n}", "\"scripts\": [", 47)]
    public void TextThatIsntJsonIsRefusedWithItsLine(string what, string old, string changed, int line)
    {
        _ = what;
        Assert.Contains(old, QuestFileTests.Example);
        var message = Assert.Single(QuestFileTests.Messages(QuestFileTests.Example.Replace(old, changed)));
        Assert.StartsWith($"{QuestFileTests.FileName}({line}): the file can't be read any further: ", message);
        Assert.EndsWith(". Fix: look for a missing comma, quote or bracket here or on the line before.", message);
        Assert.DoesNotContain("LineNumber", message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  // nothing yet\n")]
    public void AnEmptyFileIsRefused(string text) =>
        Assert.StartsWith($"{QuestFileTests.FileName}(", Assert.Single(QuestFileTests.Messages(text)));

    [Fact]
    public void AListInsteadOfAFileIsRefused() =>
        Assert.Equal([QuestFileTests.FileName + "(1): this is a list in [ ], not an entry in { }. Fix: write an entry in { }, such as { ... }."],
            QuestFileTests.Messages("[]"));

    [Fact]
    public void AFileThatIsntUtf8IsRefused()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, QuestFileTests.FileName);
        File.WriteAllText(path, QuestFileTests.Example, System.Text.Encoding.Unicode);
        var file = QuestFile.Load(path);
        Assert.Equal("LostParcel.quest.json(1): the file isn't saved as UTF-8. Fix: save it as UTF-8 in your editor.",
            file.Describe(Assert.Single(file.Problems)));
    }

    [Fact]
    public void CommentsTrailingCommasWindowsLinesAndAByteOrderMarkAreRead()
    {
        var text = "\uFEFF// my quest\n" + QuestFileTests.Example.Replace("\"scripts\": []", "/* later */ \"scripts\": [],");
        Assert.Empty(QuestFileTests.Messages(text));
        Assert.Empty(QuestFileTests.Messages(text.Replace("\n", "\r\n")));
        Assert.StartsWith("LostParcel.quest.json(6): ", Assert.Single(QuestFileTests.Messages(text.Replace("MYM_", "MYM-").Replace("\n", "\r\n"))));
    }

    [Fact]
    public void WarningsDontStopTheFile()
    {
        var text = QuestFileTests.Example.Replace(", \"end\": \"complete\"", "").Replace("\"count\": 2 }", "\"count\": 1 }")
            .Replace("\"scenes\": []", "\"scenes\": [ { \"id\": \"Talk\", \"first\": \"Clerk\", \"second\": \"Thief\", \"lines\": [ { \"by\": \"Thief\", \"text\": \"Hm.\" } ] } ]");
        Assert.Equal(["LostParcel.quest.json(24): WARNING: \"stages\": no stage ends the quest, so it stays in the player's list. " +
                "Fix: add \"end\": \"complete\" to the last stage, unless your own script ends it.",
            "LostParcel.quest.json(46): WARNING: scene \"Talk\": nothing in this file starts the scene. " +
                "Fix: add \"start\": \"quest\", or { \"startScene\": \"Talk\" } to a stage, unless your own script starts it."],
            QuestFileTests.Messages(text, ok: true));
    }

    const string NotGiven = "(14): WARNING: item \"Note\": no stage gives this item and nobody carries it, so the player can't get it. " +
        "Fix: add { \"give\": \"Note\" } to a stage, or \"carriedBy\" to the item.";
    const string NotBrought = "(11): WARNING: character \"Thief\": no stage brings this character in, so it stays hidden. Fix: add { \"bring\": \"Thief\" } to a stage.";
    const string NotPlaced = "(18): WARNING: terminal \"Records\": no stage places this terminal, so the player can't use it. Fix: add { \"place\": \"Records\" } to a stage.";
    const string NotSet = "(26): WARNING: stage 20: nothing sets this stage, so the quest never gets to it. " +
        "Fix: add \"when\" to it, or set it with the \"stage\" of a choice, a scene or a terminal entry.";

    [Theory]
    [InlineData("an item nobody gives", NotGiven, "{ \"give\": \"Note\" }, ", "")]
    [InlineData("a character no stage brings", NotBrought, "{ \"bring\": \"Thief\", \"fight\": true }, ", "")]
    [InlineData("a terminal no stage places", NotPlaced, "{ \"place\": \"Records\" }, ", "")]
    [InlineData("a stage nothing sets", NotSet, "\"when\": { \"read\": \"Note\", \"after\": 10 }, ", "")]
    public void AQuestThatCantGoOnGetsAWarning(string what, string warning, string old, string changed)
    {
        _ = what;
        var text = QuestFileTests.Example.Replace(old, changed);
        Assert.NotEqual(QuestFileTests.Example, text);
        Assert.Equal([QuestFileTests.FileName + warning], QuestFileTests.Messages(text, ok: true));
        // The modder's own code may do it, and BuildKit can't tell.
        Assert.Empty(QuestFileTests.Messages(text.Replace("{ \"pay\": 100 }", "{ \"papyrus\": \"SetStage(20)\" }")));
        Assert.Empty(QuestFileTests.Messages(text.Replace("\"scripts\": []", "\"scripts\": [ { \"name\": \"MYM:Mine\", \"on\": \"quest\" } ]")));
        // With a mistake in the file, only the mistake is shown: it may be the reason.
        Assert.StartsWith(QuestFileTests.FileName + "(5): \"prefix\"", Assert.Single(QuestFileTests.Messages(text.Replace("MYM_", "MYM-"))));
    }

    [Theory]
    [InlineData("a scene started by a stage", "\"scenes\": []",
        "\"scenes\": [ { \"id\": \"Talk\", \"first\": \"Thief\", \"second\": \"Clerk\", \"lines\": [ { \"by\": \"Clerk\", \"text\": \"Hm.\" } ], \"stage\": 40 } ]",
        "\"count\": 2 }", "\"count\": 1 }", "{ \"place\": \"Records\" }", "{ \"place\": \"Records\" }, { \"startScene\": \"Talk\" }")]
    [InlineData("a script with every kind of property", "\"scripts\": []",
        "\"scripts\": [ { \"name\": \"MyMod:QuestScript\", \"on\": \"quest\", \"properties\": { \"Goods\": { \"record\": \"Note\" }, " +
        "\"Iron\": { \"record\": \"InorgCommonIron\" }, \"Boss\": { \"alias\": \"Thief01\" }, \"Need\": { \"int\": -5 }, \"Wait\": { \"float\": 3 }, " +
        "\"Loud\": { \"bool\": true }, \"Mark\": { \"text\": \"LP\" } } }, { \"name\": \"PlayerScript\", \"on\": \"Player\" } ]")]
    [InlineData("an item of the game to collect", "\"when\": { \"read\": \"Note\", \"after\": 10 }", "\"when\": { \"has\": \"InorgCommonIron\", \"count\": 5 }")]
    [InlineData("aliases in texts", "\"text\": \"Deal with the thieves\", \"targets\": [\"Thief\"]",
        "\"text\": \"Go to <Alias=Hideout> and find <Alias.ShortName=Thief02>, <Alias=Player>\", \"targets\": [\"Hideout\", \"Note\"]")]
    [InlineData("aliases in the other texts that can have them", "\"name\": \"The Lost Parcel\"", "\"name\": \"A Parcel for <Alias=Clerk>\"",
        "\"The thieves are dead.\"", "\"<Alias=Thief01> is dead.\"", "\"About the delivery note.\"", "\"About <Alias=Note>.\"", "\"You found the note? Good.\"", "\"<Alias=Player>? Good.\"",
        "\"Who took it?\"", "\"Was it <Alias=Thief01>?\"", "\"Two thieves. They hang around here.\"", "\"<Alias=Thief01>, at <Alias=Hideout>.\"")]
    [InlineData("choices without names", "\"id\": \"Who\", ", "", "\"id\": \"Bye\", ", "")]
    [InlineData("a whole number written with a fraction", "\"count\": 2", "\"count\": 2.0")]
    public void AFileThatUsesOtherPartsHasNoProblems(string what, params string[] edits) { _ = what; Expect(edits); }
}

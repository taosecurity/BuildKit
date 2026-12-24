using Xunit;

namespace BuildKit.Tests;

// The quest file command (QuestFile.cs) and the example file the reader's tests change. Everything in the file is made up,
// except the EditorIDs of the game's own records.
[Collection("GapCheckEnv")]   // these tests redirect the console, as the gap check's do
public class QuestFileTests
{
    internal const string FileName = "LostParcel.quest.json";

    /// <summary>A quest file that uses most parts and has no problems (the example of the design note).</summary>
    internal static readonly string Example = """
        {
          "questFile": 1,
          "plugin": { "file": "LostParcel.esm", "author": "A Modder", "description": "A made-up errand.", "style": "light" },
          "masters": ["Starfield.esm"],
          "prefix": "MYM_",
          "quest": { "id": "Quest", "name": "The Lost Parcel", "type": "QuestTypeActivities", "startsWithGame": true },
          "debugOption": { "group": "The Lost Parcel" },

          "characters": [
            { "id": "Clerk", "gameCharacter": "UC_NA_AlaraKatrango" },
            { "id": "Thief", "template": "EncEcliptic02", "name": "Parcel Thief", "count": 2 }
          ],
          "items": [
            { "id": "Note", "kind": "note", "shape": "Trait_KidStuff_Backpack_Note", "name": "A Delivery Note", "text": "The parcel never came.", "questItem": true },
            { "id": "Orders", "kind": "slate", "shape": "CF_KryxHistoryInterview_Slate001", "name": "Orders", "text": "Keep the parcel.", "headerLeft": "Orders", "carriedBy": "Thief", "questItem": true }
          ],
          "terminals": [
            { "id": "Records", "shape": "LC115DoorControlsTerminal", "name": "Delivery Records",
              "entries": [ { "title": "Parcel", "text": "Status: lost." }, { "title": "Close the case", "text": "Case closed.", "stage": 50 } ] }
          ],
          "places": [ { "id": "Hideout", "keywords": ["LocTypeDungeon"], "markerTypes": ["MapMarkerRefType"], "marker": "MapMarkerRefType" } ],
          "messages": [ { "id": "Msg_Done", "text": "The Lost Parcel: done.", "seconds": 4 } ],

          "stages": [
            { "stage": 10, "log": "I found a delivery note.", "when": { "arrives": "CityNewAtlantisLocation" }, "do": [ { "give": "Note" }, { "show": 10 } ] },
            { "stage": 20, "log": "The clerk may know more.", "when": { "read": "Note", "after": 10 }, "do": [ { "complete": 10 }, { "show": 20 } ] },
            { "stage": 30, "log": "The clerk sent me after the thieves.", "do": [ { "complete": 20 }, { "bring": "Thief", "fight": true }, { "show": 30 } ] },
            { "stage": 40, "log": "The thieves are dead.", "when": { "killed": "Thief", "after": 30 }, "do": [ { "complete": 30 }, { "place": "Records" }, { "show": 40 } ] },
            { "stage": 50, "log": "The case is closed.", "end": "complete", "do": [ { "complete": 40 }, { "pay": 100 }, { "message": "Msg_Done" } ] }
          ],
          "objectives": [
            { "objective": 10, "text": "Read the note" },
            { "objective": 20, "text": "Talk to the clerk", "targets": ["Clerk"] },
            { "objective": 30, "text": "Deal with the thieves", "targets": ["Thief"] },
            { "objective": 40, "text": "Close the case in the records" }
          ],
          "conversations": [
            { "id": "AboutTheNote", "speaker": "Clerk", "talkMenu": "About the delivery note.", "if": { "done": [20], "notDone": [30] },
              "opening": ["You found the note? Good."],
              "choices": [
                { "id": "Who", "player": "Who took it?", "reply": "Two thieves. They hang around here." },
                { "id": "Accept", "player": "I'll get it back.", "reply": "Thank you.", "stage": 30 },
                { "id": "Bye", "player": "Not now.", "reply": "Come back when you can.", "goodbye": true }
              ] }
          ],
          "scenes": [],
          "scripts": []
        }
        """.ReplaceLineEndings("\n");

    /// <summary>The problems of a file with that text, as the command prints them.</summary>
    internal static List<string> Messages(string text, bool? ok = null)
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, FileName);
        File.WriteAllText(path, text);
        var file = QuestFile.Load(path);
        Assert.Equal(ok ?? file.Problems.Count == 0, file.Ok);
        var messages = file.Problems.Select(file.Describe).ToList();
        Record(text, messages);
        return messages;
    }

    /// <summary>With BUILDKIT_PAGE_CASES set to a file, each text and its messages go there, one JSON line each. The guided page has the
    /// same checks in its own script, and has to give the same messages for every one of these texts.</summary>
    static void Record(string text, List<string> messages)
    {
        if (Environment.GetEnvironmentVariable("BUILDKIT_PAGE_CASES") is not { Length: > 0 } cases) return;
        lock (FileName) File.AppendAllText(cases, System.Text.Json.JsonSerializer.Serialize(new { text, messages }) + "\n");
    }

    internal static (int Code, string Out, string Err) Run(params string[] args)
    {
        var (output, error) = (new StringWriter { NewLine = "\n" }, new StringWriter { NewLine = "\n" });
        var (oldOut, oldErr) = (Console.Out, Console.Error);
        Console.SetOut(output);
        Console.SetError(error);
        try { return (QuestFile.Run(args), output.ToString(), error.ToString()); }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }
    }

    [Fact]
    public void TheExampleHasNoProblems() => Assert.Empty(Messages(Example, ok: true));

    [Fact]
    public void CheckingAGoodFileGives0AndAResultLine()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, FileName);
        File.WriteAllText(path, Example);
        var (code, output, error) = Run("check", path);
        Assert.Equal(0, code);
        Assert.Equal($"Checking {path}\nOK: 0 mistakes, 0 warnings. The game's records were not looked up.\n", output);
        Assert.Equal("", error);
        Assert.Equal(Example, File.ReadAllText(path));
        Assert.Single(Directory.GetFileSystemEntries(temp.Path));   // checking writes nothing
    }

    [Fact]
    public void CheckingAFileWithAMistakeGives1AndListsIt()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, FileName);
        File.WriteAllText(path, Example.Replace("\"MYM_\"", "\"MYM-\"").Replace(", \"end\": \"complete\"", ""));
        var (code, output, _) = Run("check", path);
        Assert.Equal(1, code);
        var lines = output.TrimEnd('\n').Split('\n');
        Assert.Equal(4, lines.Length);
        Assert.StartsWith("LostParcel.quest.json(5): \"prefix\"", lines[1]);
        Assert.StartsWith("LostParcel.quest.json(24): WARNING: ", lines[2]);
        Assert.Equal("FAILED: 1 mistake, 1 warning. The game's records were not looked up.", lines[3]);
    }

    [Fact]
    public void AWarningAloneGives0()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, FileName);
        File.WriteAllText(path, Example.Replace(", \"end\": \"complete\"", ""));
        var (code, output, _) = Run("check", path);
        Assert.Equal(0, code);
        Assert.EndsWith("OK: 0 mistakes, 1 warning. The game's records were not looked up.\n", output);
    }

    [Fact]
    public void ANameWithoutAFolderIsFoundAboveTheProgram()
    {
        var name = $"{Guid.NewGuid():N}.quest.json";
        var path = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!, name);
        File.WriteAllText(path, Example);
        try
        {
            var (code, output, _) = Run("check", name);
            Assert.Equal(0, code);
            Assert.StartsWith($"Checking {path}\n", output);   // the full path, so nobody wonders which file it was
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("say what to do.")]
    [InlineData("there is no command \"chek\".", "chek", "a.quest.json")]
    [InlineData("\"check\" needs a quest file.", "check")]
    [InlineData("\"check\" takes a quest file and a Data folder, not 3 names (a path with spaces needs quotes around it).", "check", "a.quest.json", "Common", "Data")]
    [InlineData("\"check\" has no option --forget-removed.", "check", "a.quest.json", "--forget-removed")]
    [InlineData("\"build\" has no option --force.", "build", "a.quest.json", "Data", "dist", "Scripts", "--force")]
    [InlineData("\"build\" takes a quest file, a Data folder, an output folder and a script source folder, not 1 name (a path with spaces needs quotes around it).", "build", "a.quest.json")]
    [InlineData("\"build\" takes a quest file, a Data folder, an output folder and a script source folder, not 5 names (a path with spaces needs quotes around it).",
        "build", "a.quest.json", "Common", "Data", "dist", "Scripts", "--forget-removed")]
    public void WrongUseGives2AndSaysHow(string why, params string[] args)
    {
        var (code, output, error) = Run(args);
        Assert.Equal(2, code);
        Assert.Equal("", output);
        Assert.StartsWith($"BuildKit: {why} Usage: build <quest file> ", error);
    }

    [Fact]
    public void WithADataFolderTheGamesRecordsAreLookedUpToo()
    {
        using var temp = new TempDir();
        var data = temp.Sub("Data");
        QuestFileBuilderTests.WriteGame(data);
        var path = Path.Combine(temp.Path, FileName);
        File.WriteAllText(path, Example);
        var (code, output, error) = Run("check", path, data);
        Assert.Equal((0, $"Checking {path}\nOK: 0 mistakes, 0 warnings. The game's records were looked up.\n", ""), (code, output, error));
        Assert.Equal([data, path], Directory.GetFileSystemEntries(temp.Path).Order());   // checking writes nothing

        // a warning of the first pass and a mistake of the second, in the order of their lines
        File.WriteAllText(path, Example.Replace("EncEcliptic02", "EncEcliptic03").Replace(", \"end\": \"complete\"", ""));
        (code, output, _) = Run("check", path, data);
        Assert.Equal(1, code);
        var lines = output.TrimEnd('\n').Split('\n');
        Assert.StartsWith("LostParcel.quest.json(11): character \"Thief\", \"template\": there is no record \"EncEcliptic03\"", lines[1]);
        Assert.StartsWith("LostParcel.quest.json(24): WARNING: ", lines[2]);
        Assert.Equal("FAILED: 1 mistake, 1 warning. The game's records were looked up.", lines[3]);

        // the first pass's mistakes come alone
        File.WriteAllText(path, Example.Replace("\"MYM_\"", "\"MYM-\"").Replace("EncEcliptic02", "EncEcliptic03"));
        (code, output, _) = Run("check", path, data);
        Assert.Equal(1, code);
        Assert.EndsWith("FAILED: 1 mistake, 0 warnings. The game's records are looked up when the file has no other mistakes.\n", output);
    }

    [Fact]
    public void ADataFolderOrIdLockThatCantBeReadGives2()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, FileName);
        File.WriteAllText(path, Example);
        var missing = Path.Combine(temp.Path, "NoData");
        var (code, _, error) = Run("check", path, missing);
        Assert.Equal((2, $"BuildKit: no Data folder {missing}. Fix: give the folder that has Starfield.esm\n"), (code, error));

        var data = temp.Sub("Data");
        QuestFileBuilderTests.WriteGame(data);
        var locked = Path.Combine(temp.Path, "ids.lock.json");
        File.WriteAllText(locked, "[]");
        (code, _, error) = Run("check", path, data);
        Assert.Equal(2, code);
        Assert.StartsWith($"BuildKit: {locked} is not a valid ID lock file", error);
    }

    [Fact]
    public void AFileThatIsntThereGives2()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "Missing.quest.json");
        var (code, _, error) = Run("check", path);
        Assert.Equal((2, $"BuildKit: there is no file {path}. Fix: check the name, or give the full path\n"), (code, error));
        (code, _, error) = Run("check", "Missing.quest.json");
        Assert.Equal(2, code);
        Assert.StartsWith("BuildKit: there is no file Missing.quest.json in ", error);
    }
}

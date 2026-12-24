using System.Text;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

public class ShipFileReaderTests
{
    static (List<ShipFileProblem> Problems, ShipModel? Model) Read(string text) => ShipFileReader.Read(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")));

    [Fact]
    public void ReadsAGoodFile()
    {
        var (problems, ship) = Read(ShipFixture.Ship);
        Assert.Empty(problems);
        Assert.Equal(("Test Runner", 9), (ship!.Name, ship.Parts.Count));
        Assert.Equal([7, null, null], ship.WeaponGroups);
        var hull = ship.Parts[8];
        Assert.Equal((40, "000908:Starfield.esm", 18, 100f), (hull.Id, hull.Part.ToString(), hull.Line, hull.Position.X));
        Assert.Equal(5, hull.Paint!.Mask);
        Assert.Equal([new P3Float(1, 0, 0), null, new P3Float(0, 0, 1)], hull.Paint.Colors);
        Assert.Equal(3, ship.Parts[0].Paint!.Mask);
        Assert.Null(ship.Parts[1].Paint);
    }

    [Fact]
    public void AnEmptyTextForPeopleIsAsGoodAsNone() =>
        Assert.Empty(Read(ShipFixture.Ship.Replace("\"designer\": null", "\"designer\": \"\"").Replace("a test", " ").Replace("\"gameVersion\": null", "\"gameVersion\": \"\"").Replace("\"name\": \"Cockpit\"", "\"name\": \"\"")).Problems);

    /// <summary>One mistake each: the line it is reported on, and words from what is wrong and from the fix.</summary>
    [Theory]
    [InlineData("\"shipFile\": 1", "\"shipFile\": 2", 2, "ship files of version 1, not 2", "use the version of this tool")]
    [InlineData("\"shipFile\": 1,", "", 1, "\"shipFile\" is missing", "add \"shipFile\": 1")]
    [InlineData("\"madeBy\"", "\"madeWith\"", 5, "no field \"madeWith\"", "\"madeBy\"")]
    [InlineData("\"name\": \"Test Runner\"", "\"name\": 12", 3, "\"name\": this is the number 12, not a text", "write a text")]
    [InlineData("Test Runner", " ", 3, "the text is empty", "write a text")]
    [InlineData("Test Runner", "A\\u0000\\nRunner", 3, "\"name\": the ship's name \"A\\x00\\x0ARunner\" has control characters, such as a line break", "take them out")]
    [InlineData("\"weaponGroups\": [7, null, null]", "\"weaponGroups\": [7, null]", 8, "the list has 2 entries, and it needs 3 entries", "write 3 entries")]
    [InlineData("\"weaponGroups\": [7,", "\"weaponGroups\": [\"7\",", 8, "this is a text, not a whole number", "such as 1")]
    [InlineData("\"id\": 40", "\"id\": 3", 18, "another part has the ID 3 too, on line 13", "an ID of its own")]
    [InlineData("\"id\": 40", "\"id\": -1", 18, "part -1, \"id\": -1 is not from 0", "from 0 to")]
    [InlineData("\"id\": 40", "\"id\": 1.5", 18, "the number 1.5, not a whole number", "such as 1")]
    [InlineData("000908:Starfield.esm", "908:Starfield.esm", 18, "part 40, \"part\": \"908:Starfield.esm\" is not a form key", "six hex digits")]
    [InlineData("000908:Starfield.esm", "000908:../Starfield.esm", 18, "is not a form key", "six hex digits")]
    [InlineData("000908:Starfield.esm", "000908:MoreParts.esm", 18, "MoreParts.esm is not in the list of \"plugins\" on line 21", "add it to that list")]
    [InlineData("\"position\": [100, 0, 0]", "\"position\": [100, 0]", 18, "part 40, \"position\": the list has 2 entries", "write 3 entries")]
    [InlineData("\"position\": [100, 0, 0]", "\"position\": [1e400, 0, 0]", 18, "1e400 is not from", "write a number")]
    [InlineData("\"rotation\": [0, 0, 1.5707964], ", "", 18, "part 40: \"rotation\" is missing", "add \"rotation\": [0, 0, 0]")]
    [InlineData("#FF0000", "red", 18, "part 40, \"paint\": \"red\" is not a color", "#50622B")]
    [InlineData("[0, 0, 1]]", "[0, 0, 255]]", 18, "\"[0, 0, 255]\" is not a color", "from 0 to 1")]
    [InlineData("[0, 0, 1]]", "[0, 1]]", 18, "\"[0, 1]\" is not a color", "from 0 to 1")]
    [InlineData("null, [0, 0, 1]]", "null]", 18, "the list has 2 entries", "write 3 entries")]
    [InlineData("[\"#FF0000\", null, [0, 0, 1]]", "{ \"colors\": [] }", 18, "this is an entry in { }, not a list in [ ]", "write a list in [ ]")]
    [InlineData("\"designer\": null", "\"name\": \"Again\"", 4, "\"name\" is already here on line 3", "keep one")]
    [InlineData("\"plugins\": [\"Starfield.esm\"]", "\"plugins\": [\"Starfield.esm\", \"C:\\\\x.esm\"]", 21, "not a plugin's file name", "only the file name")]
    [InlineData("\"decorations\": []", "\"decorations\": [{}]", 20, "entry 1 of \"decorations\": \"item\" is missing", "a form key", 5)]
    public void ReportsAMistakeWithItsPlaceAndItsFix(string from, string to, int line, string what, string fix, int count = 1)
    {
        Assert.Contains(from, ShipFixture.Ship);
        var (problems, ship) = Read(ShipFixture.Ship.Replace(from, to));
        Assert.Null(ship);
        Assert.Equal(count, problems.Count);
        Assert.Equal((line, false), (problems[0].Line, problems[0].IsWarning));
        Assert.Contains(what, problems[0].Message);
        if (count == 1) Assert.Contains(fix, problems[0].Message[problems[0].Message.IndexOf("Fix: ", StringComparison.Ordinal)..]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(400, 11)]
    public void ReportsAFileThatWasCutShort(int length, int line)
    {
        var (problems, ship) = Read(ShipFixture.Ship.ReplaceLineEndings("\n")[..length]);
        Assert.Null(ship);
        Assert.Contains("can't be read any further", Assert.Single(problems).Message);
        Assert.Equal(line, problems[0].Line);
    }

    [Fact]
    public void ReportsEveryMistakeInOneRun()
    {
        var (problems, _) = Read(ShipFixture.Ship.Replace("\"id\": 40", "\"id\": 3").Replace("#FF0000", "red").Replace("\"madeBy\"", "\"madeWith\""));
        Assert.Equal([5, 18, 18], problems.Select(p => p.Line));
    }

    [Fact]
    public void ThreeNullsAreNoPaint() => Assert.Null(Read(ShipFixture.Ship.Replace("[\"#FF0000\", null, [0, 0, 1]]", "[null, null, null]")).Model!.Parts[8].Paint);

    [Fact]
    public void BlackIsAColorThatIsSet() => Assert.Equal(7, Read(ShipFixture.Ship.Replace("\"#FF0000\", null", "\"#FF0000\", [0, 0, 0]")).Model!.Parts[8].Paint!.Mask);

    [Fact]
    public void ShowsControlCharactersAsCodes()
    {
        var (problems, _) = Read(ShipFixture.Ship.Replace("\"madeBy\"", "\"\\u001b[2Jx\\r\""));
        Assert.DoesNotContain(problems, p => p.Message.Any(char.IsControl));
    }
}

using Xunit;

namespace BuildKit.Tests;

// The ship file command (ShipFile.cs). Every ship and every record is made up.
[Collection("GapCheckEnv")]   // these tests redirect the console, as the gap check's do
public sealed class ShipFileTests(ShipFixture made) : IClassFixture<ShipFixture>
{
    [Fact]
    public void CheckPrintsWhatItFound()
    {
        var good = made.Write("check/Good");
        var (code, said) = made.Run("check", good, made.Data);
        Assert.Equal(0, code);
        Assert.Equal("OK: 1 ship, 0 mistakes, 0 warnings. The game's records were looked up.", said.Trim());

        (code, said) = made.Run("check", good, made.Write("check/Bad", "000908", "000777"), made.Data);
        Assert.Equal(1, code);
        Assert.Contains("Bad.ship.json(18): part 40: there is no ship part", said);
        Assert.Contains("FAILED: 2 ships, 2 mistakes, 0 warnings.", said);   // the part, and the name that both ships have
        Assert.Equal(["Bad.ship.json", "Good.ship.json"], Directory.GetFiles(Path.GetDirectoryName(good)!).Select(Path.GetFileName).Order());
    }

    [Theory]
    [InlineData("say what to do")]
    [InlineData("there is no command \"scene\"", "scene")]
    [InlineData("\"check\" needs one or more ship files and the Data folder, not 1 name", "check", "SHIP")]
    [InlineData("\"check\" has no option --inside", "check", "SHIP", "DATA", "--inside")]
    [InlineData("\"build\" has no option --decorations", "build", "SHIP", "DATA", "OUT", "--plugin", "A.esm", "--prefix", "A_", "--decorations", "Source")]
    [InlineData("nothere.ship.json. Fix: check the name (a path with spaces needs quotes around it)\n", "check", "nothere.ship.json", "DATA")]
    [InlineData("no Data folder", "check", "SHIP", "nofolder")]
    [InlineData("is there twice", "check", "SHIP", "SHIP", "DATA")]
    [InlineData("needs --plugin and --prefix", "build", "SHIP", "DATA", "OUT")]
    [InlineData("--prefix needs a value", "build", "SHIP", "DATA", "OUT", "--plugin", "A.esm", "--prefix")]
    [InlineData("this is not a plugin name", "build", "SHIP", "DATA", "OUT", "--plugin", "My Ship.esm", "--prefix", "A_")]
    [InlineData("Starfield.esm: this is not a plugin name", "build", "SHIP", "DATA", "OUT", "--plugin", "DATA/Starfield.esm", "--prefix", "A_")]
    [InlineData("official plugin", "build", "SHIP", "DATA", "OUT", "--plugin", "NewStarfield.esm", "--prefix", "A_")]
    [InlineData("official plugin", "build", "SHIP", "DATA", "OUT", "--plugin", "SFBGS050.esm", "--prefix", "A_")]
    [InlineData("official plugin", "build", "SHIP", "DATA", "OUT", "--plugin", "MyShips_sfbgs00d.esm", "--prefix", "A_")]
    [InlineData("official plugin", "build", "SHIP", "DATA", "OUT", "--plugin", "BlueprintShips-Mine.esm", "--prefix", "A_")]
    [InlineData("can't be used. Fix: use a letter", "build", "SHIP", "DATA", "OUT", "--plugin", "A.esm", "--prefix", "A-B")]
    [InlineData("a build writes no plugin there", "build", "SHIP", "DATA", "DATA", "--plugin", "A.esm", "--prefix", "A_")]
    [InlineData("a build writes no plugin there", "build", "SHIP", "DATA", "DATA/dist", "--plugin", "A.esm", "--prefix", "A_")]
    [InlineData("sells ships from a list named \"SVF_None\". Fix: give SVF_ShipVendorList_ and one of these endings: Location_DenThe_Unique, Location_Neon_Always\n", "build", "SHIP", "DATA", "OUT", "--plugin", "A.esm", "--prefix", "A_", "--vendor", "SVF_None")]
    [InlineData("sells ships from a list named \"SVF_VendorData_", "build", "SHIP", "DATA", "OUT", "--plugin", "A.esm", "--prefix", "A_", "--vendor", "SVF_VendorData_ShipServices_TheDen_ShipListAlways")]
    public void WrongUseIsRefusedWithCode2(string why, params string[] args)
    {
        var ship = made.Write("use/Ship");
        var (code, said) = made.Run(args.Select(a => a.Replace("SHIP", ship).Replace("DATA", made.Data).Replace("OUT", Path.Combine(made.Root, "use", "out"))).ToArray());
        Assert.Equal(2, code);
        Assert.Contains(why, said);
        Assert.False(Directory.Exists(Path.Combine(made.Root, "use", "out")));
    }

    [Fact]
    public void BuildSaysWhatItMadeAndTakesTheAuthor()
    {
        var output = Path.Combine(made.Root, "said", "out");
        var (code, said) = made.Run("build", made.Write("said/Ship"), made.Data, output, "--plugin", "TestShips.esm", "--prefix", "TST_", "--author", "A Modder", "--description", "Two words.");
        Assert.True(code == 0, said);
        var folder = Path.Combine(made.Root, "said");
        Assert.Contains("\n  BuildKit: 1 ship marked (BGSCustomShipForm), so that the game makes the walking map and ladder links\n", said);
        Assert.EndsWith($"\nPlugin: {Path.Combine(folder, "out", "TestShips.esm")}, which needs Starfield.esm, ShipVendorFramework.esm\n" +
            $"FormIDs: {Path.Combine(folder, "TestShips.ids.lock.json")}, a new file: there was none beside the ship files. Keep this file: the next build needs it.\nOK: 1 ship, 0 mistakes, 0 warnings.\n", said);
        using var game = new GameData(made.Data);
        game.Open("Starfield.esm");
        game.Open(ShipFile.VendorFramework);
        using var plugin = game.OpenPlugin(Path.Combine(output, "TestShips.esm"));
        Assert.Equal(("A Modder", "Two words."), (plugin.ModHeader.Author, plugin.ModHeader.Description));
    }

    [Fact]
    public void ARecordThatMutagenCannotReadIsNamedWithCode2()
    {
        using var other = new ShipFixture();
        var ship = other.WriteWithMore("Ship", ShipFixture.Bay, "MoreBay");
        other.Damage("MoreParts.esm", "BGSKeywordForm_Component", "BGSKeywordForm_ComponenX");
        foreach (var args in new string[][] { ["check", ship, other.Data], ["build", ship, other.Data, Path.Combine(other.Root, "out"), "--plugin", "A.esm", "--prefix", "A_"] })
        {
            var (code, said) = other.Run(args);
            Assert.Equal(2, code);
            Assert.Matches(@"^BuildKit: MoreParts\.esm has a record that Mutagen.* can't read: [0-9A-F]{6}:MoreParts\.esm ""MoreBay"" \(.*\)\. Fix: update BuildKit and the mod that the record is from, or replace", said);
        }
        using var game = new GameData(other.Data);
        Assert.Throws<InvalidDataException>(() => ShipFile.Load(ship).Scene(game, inside: false));
    }

    [Fact]
    public void ARecipeThatMutagenCannotReadStopsNoShip()
    {
        using var other = new ShipFixture();
        // The recipe's list of categories says that it is longer than the record.
        var plain = other.WriteWithMore("Plain", ShipFixture.Hull, "MoreHull");
        other.Damage("MoreParts.esm", "FNAM\x04\0", "FNAM\xF0\x0F");
        var (code, said) = other.Run("check", plain, other.Data);
        Assert.Equal((0, "OK: 1 ship, 0 mistakes, 0 warnings. The game's records were looked up."), (code, said.Trim()));

        // Without a landing bay, that recipe may be the one that would have told.
        var bare = other.Write("Bare", ShipFixture.Ship, File.ReadAllText(plain).Replace("000904:Starfield.esm", "000908:Starfield.esm"));
        (code, said) = other.Run("check", bare, other.Data);
        Assert.Equal(0, code);
        Assert.Contains("WARNING: flight check: 1 recipe can't be read, so the flight check may not know what a part does; the first is ", said);
        Assert.Contains("WARNING: flight check: the ship has no landing bay", said);
    }

    [Fact]
    public void SaysWhenTheVendorFrameworkIsMissing()
    {
        using var other = new ShipFixture();
        File.Delete(Path.Combine(other.Data, ShipFile.VendorFramework));
        var (code, said) = other.Run("build", other.Write("Ship"), other.Data, Path.Combine(other.Root, "out"), "--plugin", "A.esm", "--prefix", "A_");
        Assert.Equal(2, code);
        Assert.Contains("install Ship Vendor Framework", said);

        File.Delete(Path.Combine(other.Data, "Starfield.esm"));
        (code, said) = other.Run("check", other.Write("Ship"), other.Data);
        Assert.Equal((2, $"BuildKit: Starfield.esm is not in {other.Data}, so that is not the game's Data folder\n"), (code, said));
    }
}

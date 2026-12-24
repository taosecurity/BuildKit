using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

// The list of a ship's models (ShipScene.cs), and positions and turns in a ship (ShipMath.cs).
public sealed class ShipSceneTests(ShipFixture made) : IClassFixture<ShipFixture>
{
    (ShipScene? Scene, IReadOnlyList<ShipFileProblem> Problems) Scene(string path, bool inside)
    {
        using var game = new GameData(made.Data);
        return ShipFile.Load(path).Scene(game, inside);
    }

    [Fact]
    public void ListsEveryModelWhereItIs()
    {
        var (scene, problems) = Scene(made.Write("scene/Ship"), inside: false);
        Assert.Equal(8, problems.Count);   // only the hull has an outside
        Assert.All(problems, p => Assert.True(p.IsWarning));
        Assert.Equal([("lights", 1), ("markers", 1)], scene!.LeftOut.Select(k => (k.Key, k.Value)));
        Assert.All(scene.Models, m => Assert.Equal((@"Ships\Plate.nif", "Plate", 8, null), (m.Model, m.Record, m.Part, m.Decoration)));
        // The hull is at x 100 and turned a quarter: its (0, 1, 0) is at (101, 0, 0).
        Assert.Equal([101, 0, 0], Rounded(scene.Models[0].Place.Position));
        // The inner pack-in is at (0, 0, 2) and turned a quarter too: its (1, 0, 0) is at (0, -1, 2) in the hull and (99, 0, 2) in the ship.
        Assert.Equal([99, 0, 2], Rounded(scene.Models[1].Place.Position));
        Assert.Equal(-1, scene.Models[1].Place.Turn[0, 0], 4);
        Assert.Equal([98, 0, 2], Rounded(scene.Models[1].Place.Apply(1, 0, 0)));

        static double[] Rounded(double[] p) => p.Select(n => Math.Round(n, 4) + 0.0).ToArray();
    }

    [Fact]
    public void TheInsideHasTheDecorations()
    {
        const string item = """{ "item": "000909:Starfield.esm", "name": null, "placed": true, "position": [1, 2, 3], "rotation": [0, 0, 0], "scale": 2 }""";
        var mug = Assert.Single(Scene(made.Write("inside/Ship", "\"decorations\": []", $"\"decorations\": [{item}]"), inside: true).Scene!.Models);
        Assert.Equal((@"Items\Mug.nif", null, 0, 2.0), (mug.Model, mug.Part, mug.Decoration, mug.Place.Scale));
    }

    [Fact]
    public void ADecorationThatIsNotInstalledIsLeftOutOfTheInside()
    {
        static string Item(string key) => $$"""{ "item": "{{key}}", "placed": true, "position": [1, 2, 3], "rotation": [0, 0, 0], "scale": 1 }""";
        File.WriteAllText(Path.Combine(made.Data, "Broken.esm"), "not a plugin");
        var path = made.Write("missing/Ship", ShipFixture.Ship, ShipFixture.Ship.Replace("\"plugins\": [", "\"plugins\": [\"Gone.esm\", \"Broken.esm\", ")
            .Replace("\"decorations\": []", $"\"decorations\": [{Item("000801:Gone.esm")}, {Item("000801:Broken.esm")}, {Item("000909:Starfield.esm")}]"));
        var (scene, problems) = Scene(path, inside: true);
        Assert.Empty(problems);
        Assert.Equal(2, Assert.Single(scene!.Models).Decoration);
        Assert.Equal([("records that can't be found", 1), ("records that can't be read", 1)], scene.LeftOut.Select(k => (k.Key, k.Value)));
    }

    [Fact]
    public void AnEmptyLinkInAModsRecordStopsNothing()
    {
        // A pack-in with a reference to nothing, and a part whose outside is nothing.
        using (var game = new GameData(made.Data))
        {
            game.Open("Starfield.esm");
            var mod = Plugin.New("Holes.esm", PluginStyle.Light, "test", "made up");
            var cell = new Cell(mod) { EditorID = "HoleCell", Flags = Cell.Flag.IsInteriorCell };
            cell.Temporary.Add(new PlacedObject(mod) { EditorID = "HoleRef" });
            mod.Cells.Add(new CellBlock { BlockNumber = 1, GroupType = GroupTypeEnum.InteriorCellBlock, SubBlocks = [new CellSubBlock { BlockNumber = 4, GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = [cell] }] });
            var packIn = mod.PackIns.AddNew("HolePackIn");
            packIn.Cell.SetTo(cell);
            foreach (var (name, target) in new[] { ("HoleHull", packIn.FormKey), ("HoleBay", FormKey.Null) })
            {
                var part = mod.GenericBaseForms.AddNew(name);
                part.Template.SetTo(ShipFixture.Key(0x03058E));
                part.Components.Add(new FormLinkDataComponent { Links = [new() { Keyword = ShipFixture.Key(0x00662F).ToNullableLink<IKeywordGetter>(), LinkedForm = target.ToNullableLink<IStarfieldMajorRecordGetter>() }] });
            }
            PluginWriter.Write(mod, made.Data, game, Fixtures.NoGapCheck);
        }
        using var again = new GameData(made.Data);
        var parts = again.Open("Holes.esm").GenericBaseForms.ToDictionary(p => p.EditorID!, p => p.FormKey);
        var path = made.Write("holes/Ship", ShipFixture.Ship, ShipFixture.Ship.Replace("\"plugins\": [", "\"plugins\": [\"Holes.esm\", ")
            .Replace("000908:Starfield.esm", parts["HoleHull"].ToString()).Replace("000907:Starfield.esm", parts["HoleBay"].ToString()).Replace("[7, null", "[null, null"));
        Assert.Equal(2, Scene(path, inside: false).Scene!.LeftOut["records that can't be found"]);
        Assert.NotNull(ShipFile.Build([ShipFile.Load(path)], again, new("TestShips.esm", "TST_")).Mod);
    }

    [Fact]
    public void AMistakeGivesNoScene()
    {
        var (scene, problems) = Scene(made.Write("gone/Ship", "000908", "000777"), inside: false);
        Assert.Null(scene);
        Assert.Contains("there is no ship part 000777:Starfield.esm", Assert.Single(problems).Message);
    }
}

public class ShipPlaceTests
{
    [Fact]
    public void TurnsClockwiseAboutZThenYThenX()
    {
        // A quarter turn about z takes the bow (+y) to starboard (+x).
        Near([1, 0, 0], ShipPlace.At(default, new(0, 0, MathF.PI / 2)).Apply(0, 1, 0));
        Near([0, 0, -1], ShipPlace.At(default, new(MathF.PI / 2, 0, 0)).Apply(0, 1, 0));
        // About z first: the bow goes to starboard, and the turn about x leaves it there. About x first, it would end up down.
        Near([1, 0, 0], ShipPlace.At(default, new(MathF.PI / 2, 0, MathF.PI / 2)).Apply(0, 1, 0));
        // Then y: starboard goes up, and x takes up to the bow.
        Near([0, 1, 0], ShipPlace.At(default, new(MathF.PI / 2, MathF.PI / 2, MathF.PI / 2)).Apply(0, 1, 0));
    }

    [Fact]
    public void PutsOnePlaceInAnother()
    {
        var outer = ShipPlace.At(new(1, 2, 3), new(0.3f, -1.1f, 2.2f), 2);
        var inner = ShipPlace.At(new(4, 5, 6), new(-0.7f, 0.2f, 0.9f), 0.5);
        var q = inner.Apply(7, 8, 9);
        Near(outer.Apply(q[0], q[1], q[2]), outer.Of(inner).Apply(7, 8, 9));
    }

    static void Near(double[] want, double[] got)
    {
        for (var k = 0; k < 3; k++) Assert.Equal(want[k], got[k], 5);
    }
}

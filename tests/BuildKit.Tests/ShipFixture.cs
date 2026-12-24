// A made-up Data folder: a tiny Starfield.esm with the few records a ship needs, a tiny Ship Vendor Framework, and a mod with
// one ship part. The FormIDs of the records that the builder looks up are the game's; everything in them is made up.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace BuildKit.Tests;

public sealed class ShipFixture : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("buildkit-ship-").FullName;
    public string Data { get; }

    public static FormKey Key(uint id) => new(ModKey.FromFileName("Starfield.esm"), id);

    public const uint Cockpit = 0x900, Reactor = 0x901, Engine = 0x902, Gear = 0x903, Bay = 0x904, GravDrive = 0x905, Docker = 0x906, Weapon = 0x907, Hull = 0x908, Decoration = 0x909;

    public ShipFixture()
    {
        Data = Directory.CreateDirectory(Path.Combine(Root, "Data")).FullName;
        using (var game = new GameData(Data)) PluginWriter.Write(Starfield(), Data, game, Fixtures.NoGapCheck);
        using (var game = new GameData(Data))
        {
            game.Open("Starfield.esm");
            var framework = Plugin.New("ShipVendorFramework.esm", PluginStyle.Light, "test", "made up");
            framework.FormLists.AddNew(ShipPluginOptions.DefaultVendor);
            framework.FormLists.AddNew("SVF_ShipVendorList_Location_Neon_Always");
            framework.FormLists.AddNew("SVF_VendorData_ShipServices_TheDen_ShipListAlways");   // a setting: no vendor sells what is added to it
            PluginWriter.Write(framework, Data, game, Fixtures.NoGapCheck);
            var parts = Plugin.New("MoreParts.esm", PluginStyle.Light, "test", "made up");
            var hull = parts.GenericBaseForms.AddNew("MoreHull");
            hull.Template.SetTo(Key(0x03058E));
            // A landing bay that no recipe makes, and a recipe that says nothing about a ship part.
            var bay = parts.GenericBaseForms.AddNew("MoreBay");
            bay.Template.SetTo(Key(0x03058E));
            bay.Components.Add(new KeywordFormComponent { Keywords = [Key(0x101B43).ToLink<IKeywordGetter>()] });
            parts.ConstructibleObjects.AddNew("MoreRecipe").RecipeFilters = [Key(0x910).ToLink<IKeywordGetter>()];
            PluginWriter.Write(parts, Data, game, Fixtures.NoGapCheck);
        }
    }

    static StarfieldMod Starfield()
    {
        var mod = Plugin.New("Starfield.esm", PluginStyle.Full, "test", "made up");

        var pilot = new Npc(Key(0x2E72D1), StarfieldRelease.Starfield) { EditorID = "_BaseShipTemplate_AutopilotAI" };
        pilot.Factions.Add(new RankPlacement { Faction = Key(0x0CA539).ToLink<IFactionGetter>(), Rank = 0 });
        mod.Npcs.Add(pilot);

        var traversals = new StoredTraversalsComponent();
        traversals.Traversals.Add(new TraversalReference());
        var ship = new GenericBaseForm(Key(0x2E7450), StarfieldRelease.Starfield) { EditorID = "_BaseShipTemplate" };
        ship.Template.SetTo(Key(0x00346E));
        ship.Components.AddRange(
        [
            traversals, new AnimationGraphComponent { ANAM = "made-up.agx" }, new ExternalDataSourceComponent(), new SpaceshipAIActorComponent(),
            new SpaceshipWeaponBindingsComponent { Slot1 = 9, Slot2 = 7, Slot3 = -1 },
            new BlueprintComponent { Items = [new() { PartID = 9 }], BODSRows = { new() }, BLUF = 4, NextPartID = 10 },
            new KeywordFormComponent { Keywords = [Key(0x249FB3).ToLink<IKeywordGetter>()] }, new FullNameComponent(),
        ]);
        mod.GenericBaseForms.Add(ship);

        foreach (var (id, loot) in new[] { (0x05C0C6u, 0x01F842u), (0x05C0C8u, 0x037CCCu), (0x05C0D1u, 0x037CCDu) })
        {
            var inventory = new GenericBaseForm(Key(id), StarfieldRelease.Starfield) { EditorID = $"Inventory_{id:X}" };
            inventory.Components.Add(new AddToInventoryOnDestroyComponent { Item = Key(loot).ToNullableLink<ILeveledItemGetter>() });
            mod.GenericBaseForms.Add(inventory);
        }

        mod.Keywords.Add(new Keyword(Key(0x910), StarfieldRelease.Starfield) { EditorID = "ShipModuleManufacturerNovaGalactic" });
        mod.Keywords.Add(new Keyword(Key(0x911), StarfieldRelease.Starfield) { EditorID = "ShipManufacturerNova" });
        mod.Keywords.Add(new Keyword(Key(0x912), StarfieldRelease.Starfield) { EditorID = "ShipManufacturerTaiyo" });

        Part(mod, Cockpit, value: 0x002963, keyword: 0x910);
        Part(mod, Reactor, value: 0x001018, keyword: 0x26FE56);   // class B
        Part(mod, Engine, value: 0x00ACDC);
        Part(mod, Gear, value: 0x30B58A);
        Part(mod, Bay);
        Part(mod, GravDrive, value: 0x2BFAFD);
        Part(mod, Docker);
        Part(mod, Weapon).Components.Add(new FormLinkDataComponent { Links = [new() { Keyword = Key(0x0179DD).ToNullableLink<IKeywordGetter>(), LinkedForm = Key(0x999).ToNullableLink<IStarfieldMajorRecordGetter>() }] });
        // A bay is known by its recipe, and a docker by a recipe that makes a list of variants.
        mod.ConstructibleObjects.Add(Recipe(0x920, Key(Bay), 0x29C470));
        mod.FormLists.Add(new FormList(Key(0x921), StarfieldRelease.Starfield) { EditorID = "DockerVariants", Items = { Key(Docker).ToLink<IStarfieldMajorRecordGetter>() } });
        mod.ConstructibleObjects.Add(Recipe(0x922, Key(0x921), 0x29C472));

        // The hull: a pack-in with a model that is turned, and a pack-in in it, also turned, with a model and what a renderer skips.
        mod.Statics.Add(new Static(Key(0x930), StarfieldRelease.Starfield) { EditorID = "Plate", Model = new Model { File = @"Ships\Plate.nif" } });
        mod.Statics.Add(new Static(Key(0x931), StarfieldRelease.Starfield) { EditorID = "Pivot", Model = new Model { File = @"Markers\Pivot.nif" } });
        mod.Lights.Add(new Light(Key(0x932), StarfieldRelease.Starfield) { EditorID = "Lamp" });
        mod.Statics.Add(new Static(Key(Decoration), StarfieldRelease.Starfield) { EditorID = "Mug", Model = new Model { File = @"Items\Mug.nif" } });
        var inner = PackIn(mod, 0x940, 0x950, (0x930, new(1, 0, 0), default), (0x931, default, default), (0x932, default, default));
        var outer = PackIn(mod, 0x941, 0x951, (0x930, new(0, 1, 0), default), (inner, new(0, 0, 2), new(0, 0, MathF.PI / 2)));
        Part(mod, Hull).Components.Add(new FormLinkDataComponent { Links = [new() { Keyword = Key(0x00662F).ToNullableLink<IKeywordGetter>(), LinkedForm = Key(outer).ToNullableLink<IStarfieldMajorRecordGetter>() }] });
        return mod;
    }

    static ConstructibleObject Recipe(uint id, FormKey makes, uint category)
    {
        var recipe = new ConstructibleObject(Key(id), StarfieldRelease.Starfield) { EditorID = $"Recipe{id:X}", RecipeFilters = [Key(category).ToLink<IKeywordGetter>()] };
        recipe.CreatedObject.SetTo(makes);
        return recipe;
    }

    static GenericBaseForm Part(StarfieldMod mod, uint id, uint value = 0, uint keyword = 0)
    {
        var part = new GenericBaseForm(Key(id), StarfieldRelease.Starfield) { EditorID = $"Part{id:X}" };
        part.Template.SetTo(Key(0x03058E));
        if (value != 0) part.Components.Add(new PropertySheetComponent { Properties = [new ObjectProperty { ActorValue = Key(value).ToLink<IActorValueInformationGetter>(), Value = 1 }] });
        if (keyword != 0) part.Components.Add(new KeywordFormComponent { Keywords = [Key(keyword).ToLink<IKeywordGetter>()] });
        mod.GenericBaseForms.Add(part);
        return part;
    }

    static uint PackIn(StarfieldMod mod, uint id, uint cellId, params (uint Base, P3Float Position, P3Float Rotation)[] things)
    {
        var cell = new Cell(Key(cellId), StarfieldRelease.Starfield) { EditorID = $"Cell{cellId:X}" };
        foreach (var (thing, position, rotation) in things)
        {
            var placed = new PlacedObject(mod) { Position = position, Rotation = rotation };
            placed.Base.SetTo(Key(thing));
            cell.Temporary.Add(placed);
        }
        mod.Cells.Add(new CellBlock
        {
            BlockNumber = (int)(cellId % 10), GroupType = GroupTypeEnum.InteriorCellBlock,
            SubBlocks = [new CellSubBlock { BlockNumber = (int)(cellId / 10 % 10), GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = [cell] }],
        });
        var packIn = new PackIn(Key(id), StarfieldRelease.Starfield) { EditorID = $"PackIn{id:X}", ObjectBounds = new() { First = new(-1, -2, -3), Second = new(1, 2, 3) } };
        packIn.Cell.SetTo(cell);
        mod.PackIns.Add(packIn);
        return id;
    }

    /// <summary>A whole ship of nine parts, one on each line; the hull has the ID 40, and the ID and line of the others follow the order of the constants.</summary>
    public const string Ship = """
        {
          "shipFile": 1,
          "name": "Test Runner",
          "designer": null,
          "madeBy": "a test",
          "gameVersion": null,
          "template": null,
          "weaponGroups": [7, null, null],
          "parts": [
            { "id": 0, "part": "000900:Starfield.esm", "name": "Cockpit", "position": [0, 10, 0], "rotation": [0, 0, 0], "paint": [[0.156863, 0.156863, 0.156863], "#50622B", null] },
            { "id": 1, "part": "000901:Starfield.esm", "position": [0, 0, 0], "rotation": [0, 0, 0], "paint": null },
            { "id": 2, "part": "000902:Starfield.esm", "position": [0, -10, 0], "rotation": [0, 0, 0], "paint": null },
            { "id": 3, "part": "000903:Starfield.esm", "position": [0, 0, -4], "rotation": [0, 0, 0], "paint": null },
            { "id": 4, "part": "000904:Starfield.esm", "position": [0, 4, -4], "rotation": [0, 0, 0], "paint": null },
            { "id": 5, "part": "000905:Starfield.esm", "position": [0, 4, 0], "rotation": [0, 0, 0], "paint": null },
            { "id": 6, "part": "000906:Starfield.esm", "position": [0, 4, 4], "rotation": [0, 0, 0], "paint": null },
            { "id": 7, "part": "000907:Starfield.esm", "position": [4, 4, 0], "rotation": [0, 0, 0], "paint": null },
            { "id": 40, "part": "000908:Starfield.esm", "position": [100, 0, 0], "rotation": [0, 0, 1.5707964], "paint": ["#FF0000", null, [0, 0, 1]] }
          ],
          "decorations": [],
          "plugins": ["Starfield.esm"]
        }
        """;

    /// <summary>Writes the ship above, with one text replaced, as [folder/]name.ship.json.</summary>
    public string Write(string name, string from = "Test Runner", string to = "Test Runner")
    {
        if (!Ship.Contains(from)) throw new ArgumentException($"the ship has no {from}");
        var path = Path.Combine(Root, name + ".ship.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Ship.Replace(from, to).ReplaceLineEndings("\n"));
        return path;
    }

    /// <summary>Damages the first place in a plugin of the Data folder that has the bytes, so that Mutagen can't read the record they are in.</summary>
    public void Damage(string plugin, string from, string to)
    {
        var path = Path.Combine(Data, plugin);
        var bytes = File.ReadAllBytes(path);
        var at = bytes.AsSpan().IndexOf(System.Text.Encoding.Latin1.GetBytes(from));
        if (at < 0 || from.Length != to.Length) throw new ArgumentException($"{plugin} has no {from}, or {to} isn't as long");
        System.Text.Encoding.Latin1.GetBytes(to).CopyTo(bytes, at);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>The ship above with a part of MoreParts.esm in the place of one of its own, written as name.ship.json.</summary>
    public string WriteWithMore(string name, uint instead, string part)
    {
        using var game = new GameData(Data);
        var key = game.Open("MoreParts.esm").GenericBaseForms.Single(p => p.EditorID == part).FormKey;
        return Write(name, Ship, Ship.Replace($"{instead:X6}:Starfield.esm", key.ToString()).Replace("\"plugins\": [", "\"plugins\": [\"MoreParts.esm\", "));
    }

    /// <summary>Runs the command with a made-up sf-mod-check that finds nothing. Returns its exit code and everything it printed.</summary>
    public (int Code, string Said) Run(params string[] args) => RunWith(0, args);

    /// <summary>As Run, with a made-up sf-mod-check that ends with that exit code.</summary>
    public (int Code, string Said) RunWith(int gapCheck, params string[] args)
    {
        var before = Environment.GetEnvironmentVariable(PluginWriter.GapCheckExeVariable);
        var (o, e) = (Console.Out, Console.Error);
        var said = new StringWriter();
        try
        {
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, GapCheckTests.Stub(Path.Combine(Root, $"stub{gapCheck}"), gapCheck));
            Console.SetOut(said);
            Console.SetError(said);
            return (ShipFile.Run(args), said.ToString().ReplaceLineEndings("\n"));
        }
        finally
        {
            Console.SetOut(o);
            Console.SetError(e);
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, before);
        }
    }

    public void Dispose() { try { Directory.Delete(Root, true); } catch (IOException) { } }
}

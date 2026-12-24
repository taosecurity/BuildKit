using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;

namespace BuildKit.Tests;

[Collection("GapCheckEnv")]   // two tests run the command, which redirects the console
public sealed class ShipFileBuilderTests(ShipFixture made) : IClassFixture<ShipFixture>
{
    static readonly ShipPluginOptions Options = new("TestShips.esm", "TST_");

    ShipFileBuild Build(ShipPluginOptions? options = null, params string[] paths)
    {
        using var game = new GameData(made.Data);
        return ShipFile.Build(paths.Select(ShipFile.Load).ToList(), game, options ?? Options);
    }

    /// <summary>As Build, and writes the plugin to a folder "out" beside the first ship.</summary>
    StarfieldMod Written(ShipPluginOptions? options = null, params string[] paths)
    {
        using var game = new GameData(made.Data);
        var mod = ShipFile.Build(paths.Select(ShipFile.Load).ToList(), game, options ?? Options).Mod!;
        PluginWriter.Write(mod, Path.Combine(Path.GetDirectoryName(paths[0])!, "out"), game, Fixtures.NoGapCheck);
        return mod;
    }

    /// <summary>The messages of a build that made nothing.</summary>
    List<string> Refused(string from, string to, string folder)
    {
        var path = made.Write(Path.Combine(folder, "Ship"), from, to);
        var built = Build(null, path);
        Assert.Null(built.Mod);
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "TestShips.ids.lock.json")));
        return built.Reports.Single().Problems.Where(p => !p.IsWarning).Select(p => $"{p.Line} {p.Message}").ToList();
    }

    [Fact]
    public void MakesFourRecordsAndEditsNone()
    {
        var mod = Build(null, made.Write("four/Ship")).Mod!;
        Assert.Equal(["TST_TestRunner", "TST_TestRunner_AutopilotAI", "TST_TestRunner_FLST", "TST_TestRunner_LBF"], mod.EnumerateMajorRecords().Select(r => r.EditorID!).Order(StringComparer.Ordinal));
        Assert.All(mod.EnumerateMajorRecords(), r => Assert.Equal(mod.ModKey, r.FormKey.ModKey));

        var ship = mod.GenericBaseForms.Single();
        var pilot = mod.Npcs.Single();
        Assert.Equal(pilot.FormKey, One<SpaceshipAIActorComponent>(ship).SpaceshipAIActor.FormKey);
        Assert.Equal("Test Runner", One<FullNameComponent>(ship).Name!.String);
        Assert.Equal((7, -1, -1), (One<SpaceshipWeaponBindingsComponent>(ship).Slot1, One<SpaceshipWeaponBindingsComponent>(ship).Slot2, One<SpaceshipWeaponBindingsComponent>(ship).Slot3));
        Assert.Empty(One<StoredTraversalsComponent>(ship).Traversals);
        Assert.Equal("made-up.agx", One<AnimationGraphComponent>(ship).ANAM);                              // from the game's template
        Assert.Equal(ShipFixture.Key(0x037CCC), One<AddToInventoryOnDestroyComponent>(ship).Item.FormKey);     // the reactor is class B
        Assert.Equal([ShipFixture.Key(0x911), ShipFixture.Key(0x249FB3)], One<KeywordFormComponent>(ship).Keywords!.Select(k => k.FormKey));   // the cockpit's maker
        Assert.Empty(pilot.Factions);
        Assert.Equal(ShipFixture.Key(0x2E72D1), pilot.TemplateActors!.FactionsTemplate.FormKey);

        Assert.Equal(ship.FormKey, mod.LeveledBaseForms.Single().Entries!.Single().Reference.FormKey);
        var list = mod.FormLists.Single();
        Assert.Equal(mod.LeveledBaseForms.Single().FormKey, list.Items.Single().FormKey);
        Assert.Equal("ShipVendorFramework.esm", list.AddToList.FormKey.ModKey.FileName);
    }

    static T One<T>(GenericBaseForm ship) where T : AComponent => ship.Components.OfType<T>().Single();

    [Fact]
    public void WritesThePartsAndTheirPaint()
    {
        var blueprint = One<BlueprintComponent>(Build(null, made.Write("paint/Ship")).Mod!.GenericBaseForms.Single());
        Assert.Equal((9, 9, 41u, (byte)4), (blueprint.Items!.Count, blueprint.BODSRows.Count, blueprint.NextPartID!.Value, blueprint.BLUF!.Value));
        Assert.Equal((40u, ShipFixture.Key(ShipFixture.Hull), 100f), (blueprint.Items[8].PartID, blueprint.Items[8].BaseItem.FormKey, blueprint.Items[8].Position.X));
        Assert.Empty(blueprint.BODSRows[1].BODSItems);
        var paint = blueprint.BODSRows[8].BODSItems.Single();
        Assert.Equal(("DEFAULT", 5, 0xFF0000, 0, 0x0000FF), (paint.Name, paint.Unknown, paint.Color1.ToArgb(), paint.Color2.ToArgb(), paint.Color3.ToArgb()));
    }

    [Fact]
    public void TheSameShipsGiveTheSameBytesInAnyOrder()
    {
        byte[] Bytes(string folder, bool swap)
        {
            string[] paths = [made.Write($"{folder}/A"), made.Write($"{folder}/B", "Test Runner", "Other")];
            if (swap) Array.Reverse(paths);
            var (code, said) = made.Run(["build", .. paths, made.Data, Path.Combine(made.Root, folder, "out"), "--plugin", "TestShips.esm", "--prefix", "TST_"]);
            Assert.True(code == 0, said);
            return File.ReadAllBytes(Path.Combine(made.Root, folder, "out", "TestShips.esm"));
        }
        var first = Bytes("same1", false);
        Assert.Equal(first, Bytes("same1", false));   // again, now with the ID lock
        Assert.Equal(first, Bytes("same2", true));
    }

    [Fact]
    public void MarksEveryShipSoThatTheGameMakesItsWalkingMap()
    {
        string[] paths = [made.Write("mark/A"), made.Write("mark/B", "Test Runner", "Other")];
        using var game = new GameData(made.Data);
        var mod = ShipFile.Build(paths.Select(ShipFile.Load).ToList(), game, Options).Mod!;
        Assert.All(mod.GenericBaseForms, s => Assert.Empty(s.NavmeshGeometry!.Triangles));

        var folder = Path.Combine(made.Root, "mark");
        var plain = File.ReadAllBytes(PluginWriter.Write(mod, Path.Combine(folder, "plain"), game, new() { GapCheck = false, MarkShips = false }));
        var marked = File.ReadAllBytes(PluginWriter.Write(mod, Path.Combine(folder, "marked"), game, Fixtures.NoGapCheck));

        // The mark alone was added, once for each ship, and the sizes of the records and their group went up by it.
        byte[] mark = [.. "BFCB\x12\0BGSCustomShipForm\0BFCE\0\0"u8];
        Assert.Equal(plain.Length + 2 * mark.Length, marked.Length);
        Assert.Equal(2, Count(marked, mark));
        Assert.Equal(0, Count(plain, mark));
        Assert.Equal(["TST_Other", "TST_TestRunner"], Ships(marked).Select(s => s.EditorId).Order(StringComparer.Ordinal));
        Assert.All(Ships(marked), s => Assert.True(s.Data.AsSpan().IndexOf(mark) is var at && at > 0 && s.Data.AsSpan(at + mark.Length).IndexOf("BFCE"u8) < 0, "the mark is the last component"));
    }

    [Theory]   // a virus scanner opens the new file: one stops the read, the other (on Windows) the write
    [InlineData(FileShare.None)]
    [InlineData(FileShare.Read)]
    public async Task TheMarkWaitsForAnotherProgram(FileShare share)
    {
        using var game = new GameData(made.Data);
        var mod = ShipFile.Build([ShipFile.Load(made.Write($"held{share}/Ship"))], game, Options).Mod!;
        var path = PluginWriter.Write(mod, Path.Combine(made.Root, $"held{share}"), game, new() { GapCheck = false, MarkShips = false });
        var hold = new FileStream(path, FileMode.Open, FileAccess.Read, share);
        var release = Task.Run(async () => { await Task.Delay(300); hold.Dispose(); });
        Assert.Equal(1, ShipMark.Apply(mod, path));
        await release;
        Assert.Equal(1, Count(File.ReadAllBytes(path), [.. "BGSCustomShipForm\0"u8]));
    }

    [Fact]
    public void WritesAnEmptyNavmeshAsLongAsTheGameReads()
    {
        using var game = new GameData(made.Data);
        var mod = ShipFile.Build([ShipFile.Load(made.Write("navmesh/Ship"))], game, Options).Mod!;
        var ship = Ships(File.ReadAllBytes(PluginWriter.Write(mod, Path.Combine(made.Root, "navmesh"), game, Fixtures.NoGapCheck))).Single().Data;
        var at = ship.AsSpan().IndexOf("NVNM"u8);
        Assert.Equal(84, BitConverter.ToUInt16(ship, at + 4));   // as in the vanilla ships that have a navmesh without triangles
        var field = ship.AsSpan(at + 6, 84);
        Assert.Equal((17u, 0xA5E9A03Cu, 0u, 0x25u), (BitConverter.ToUInt32(field), BitConverter.ToUInt32(field[4..]), BitConverter.ToUInt32(field[8..]), BitConverter.ToUInt32(field[12..]) & 0xFFFFFF));
        Assert.Equal(float.MaxValue, BitConverter.ToSingle(field[56..]));   // the box is empty: its least x is above its greatest
        Assert.Equal(0u, BitConverter.ToUInt32(field[80..]));
    }

    [Fact]
    public void MarksOnlyTheShipsItMadeAlsoWhenTheCallerRenamesOne()
    {
        byte[] mark = [.. "BGSCustomShipForm\0"u8];
        using var game = new GameData(made.Data);
        var mod = ShipFile.Build([ShipFile.Load(made.Write("own/Ship"))], game, Options).Mod!;
        mod.GenericBaseForms.Single().EditorID = "TST_Renamed";
        mod.GenericBaseForms.AddNew("TST_PartOfMine").Components.Add(new FullNameComponent { Name = "A part" });
        var ships = Ships(File.ReadAllBytes(PluginWriter.Write(mod, Path.Combine(made.Root, "own"), game, Fixtures.NoGapCheck)));
        Assert.Equal([("TST_PartOfMine", 0), ("TST_Renamed", 1)], ships.Select(s => (s.EditorId, Count(s.Data, mark))).Order());

        // A ship that is gone would be a ship without the mark, and nobody would notice.
        mod = ShipFile.Build([ShipFile.Load(made.Write("own2/Ship"))], game, Options).Mod!;
        mod.GenericBaseForms.Clear();
        Assert.Contains("only 0 of the 1 ships", Assert.Throws<InvalidDataException>(() => PluginWriter.Write(mod, Path.Combine(made.Root, "own2"), game, Fixtures.NoGapCheck)).Message);
    }

    [Fact]
    public void MutagenCannotReadAMarkedShip()
    {
        // Why the mark comes last, and why README warns about sf-mod-check. When this fails, a new Mutagen can read it.
        using var game = new GameData(made.Data);
        var mod = ShipFile.Build([ShipFile.Load(made.Write("unread/Ship"))], game, Options).Mod!;
        using var written = game.OpenPlugin(PluginWriter.Write(mod, Path.Combine(made.Root, "unread"), game, Fixtures.NoGapCheck));
        Assert.ThrowsAny<Exception>(() => written.GenericBaseForms.Single().Components.Count);
    }

    static int Count(byte[] file, byte[] what)
    {
        var n = 0;
        for (var at = 0; file.AsSpan(at).IndexOf(what) is >= 0 and var next; at += next + 1) n++;
        return n;
    }

    /// <summary>The ship records, found by walking the file by its sizes alone.</summary>
    static List<(string EditorId, byte[] Data)> Ships(byte[] file)
    {
        List<(string, byte[])> ships = [];
        var at = 24 + BitConverter.ToInt32(file, 4);
        for (; at < file.Length; at += BitConverter.ToInt32(file, at + 4))
        {
            Assert.True(file.AsSpan(at, 4).SequenceEqual("GRUP"u8));
            if (!file.AsSpan(at + 8, 4).SequenceEqual("GBFM"u8)) continue;
            var end = at + BitConverter.ToInt32(file, at + 4);
            var rec = at + 24;
            for (; rec < end; rec += 24 + BitConverter.ToInt32(file, rec + 4))
            {
                var data = file.AsSpan(rec + 24, BitConverter.ToInt32(file, rec + 4)).ToArray();
                Assert.True(data.AsSpan(0, 4).SequenceEqual("EDID"u8));
                ships.Add((System.Text.Encoding.ASCII.GetString(data, 6, BitConverter.ToUInt16(data, 4) - 1), data));
            }
            Assert.Equal(end, rec);
        }
        Assert.Equal(file.Length, at);
        return ships;
    }

    [Fact]
    public void KeepsFormIdsWhenAShipIsAddedAndStopsWhenOneIsGone()
    {
        var runner = made.Write("lock/Runner");
        var before = Written(null, runner).GenericBaseForms.Single().FormKey;
        var after = Written(null, runner, made.Write("lock/Another", "Test Runner", "Another"));
        Assert.Equal(before, after.GenericBaseForms.Single(g => g.EditorID == "TST_TestRunner").FormKey);

        var lockPath = Path.Combine(Path.GetDirectoryName(runner)!, "TestShips.ids.lock.json");
        var locked = File.ReadAllText(lockPath);
        var built = Build(null, runner);
        Assert.Null(built.Mod);
        Assert.Matches(@"^the plugin was built before with records that this build doesn't make: (TST_Another\w*(, |\.)){4} Fix: ", Assert.Single(built.Reports.Single().Problems).Message);
        Assert.Equal(locked, File.ReadAllText(lockPath));
        Assert.Equal(before, Written(Options with { ForgetRemoved = true }, runner).GenericBaseForms.Single().FormKey);
        Assert.NotNull(Build(null, runner).Mod);
    }

    [Fact]
    public void ShipsKeepTheirMarkWhenTheBuilderAddsRenamesAndRenumbersRecords()
    {
        string runner = made.Write("added/Runner"), another = made.Write("added/Another", "Test Runner", "Another"), all = Path.Combine(made.Root, "added", "all.lock.json");
        byte[] mark = [.. "BGSCustomShipForm\0"u8];
        using var game = new GameData(made.Data);
        Dictionary<string, uint> Ids(params string[] paths)
        {
            var mod = ShipFile.Build(paths.Select(ShipFile.Load).ToList(), game, Options).Mod!;
            mod.Keywords.AddNew("TST_Mine");
            mod.GenericBaseForms.AddNew("TST_PartOfMine").Components.Add(new FullNameComponent { Name = "A part" });
            mod.GenericBaseForms.Single(s => s.EditorID == "TST_TestRunner").EditorID = "TST_Renamed";
            IdLock.Apply(mod, all);
            var ships = Ships(File.ReadAllBytes(PluginWriter.Write(mod, Path.Combine(made.Root, "added", "out"), game, Fixtures.NoGapCheck)));
            Assert.All(ships, s => Assert.Equal(s.EditorId == "TST_PartOfMine" ? 0 : 1, Count(s.Data, mark)));
            Assert.Equal(paths.Length + 1, ships.Count);
            return mod.EnumerateMajorRecords().ToDictionary(r => r.EditorID!, r => r.FormKey.ID);
        }
        var first = Ids(runner);
        var second = Ids(runner, another);   // Build gives the new ship the number of TST_PartOfMine, and the second lock moves the ship
        Assert.All(first, id => Assert.Equal(id.Value, second[id.Key]));
        Assert.Contains($"\"TST_Another\": \"{first["TST_PartOfMine"]:X3}\"", File.ReadAllText(Path.Combine(made.Root, "added", "TestShips.ids.lock.json")));
    }

    [Fact]
    public void ANewShipNeverGetsTheFormIdOfOneThatWasForgotten()
    {
        string runner = made.Write("retired/Runner"), another = made.Write("retired/Another", "Test Runner", "Another"), third = made.Write("retired/Third", "Test Runner", "Third");
        uint[] Ids(StarfieldMod mod, string ship) => [.. mod.EnumerateMajorRecords().Where(r => r.EditorID!.StartsWith("TST_" + ship, StringComparison.Ordinal)).Select(r => r.FormKey.ID).Order()];
        var old = Ids(Written(null, runner, another), "Another");
        Assert.Equal(4, old.Length);

        // One build that forgets a ship and adds another.
        var third1 = Ids(Written(Options with { ForgetRemoved = true }, runner, third), "Third");
        Assert.Empty(third1.Intersect(old));
        var locked = File.ReadAllText(Path.Combine(made.Root, "retired", "TestShips.ids.lock.json"));
        Assert.All(old, id => Assert.Contains($"\"retired:{id:X3}\": \"TST_Another", locked));

        // The same ship again is a new ship: a save can hold the old one.
        var again = Written(null, runner, third, another);
        Assert.Empty(Ids(again, "Another").Intersect(old));
        Assert.Equal(third1, Ids(again, "Third"));
    }

    [Fact]
    public void ABuildThatThrowsForgetsNothing()
    {
        string runner = made.Write("throws/Runner"), another = made.Write("throws/Another", "Test Runner", "Another"), lockPath = Path.Combine(made.Root, "throws", "TestShips.ids.lock.json");
        Assert.NotNull(Build(null, runner, another).Mod);
        var damaged = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(lockPath), "(\"TST_TestRunner\": \")[^\"]*", "$1FFFFFF");
        File.WriteAllText(lockPath, damaged);
        Assert.Contains("locked IDs outside", Assert.Throws<Exception>(() => Build(Options with { ForgetRemoved = true }, runner)).Message);
        Assert.Equal(damaged, File.ReadAllText(lockPath));
    }

    [Fact]
    public void TakesShipsInMemoryAndTheCallersLockAuthorAndDescription()
    {
        var ship = ShipFile.Parse("Runner.ship.json", System.Text.Encoding.UTF8.GetBytes(ShipFixture.Ship));
        Assert.Equal((true, "Test Runner", "My_TestRunner"), (ship.Ok, ship.Name, ship.EditorId("My_")));
        using var game = new GameData(made.Data);
        Assert.Empty(ShipFile.Check([ship], game).Single().Problems);
        Assert.Contains("set ShipPluginOptions.LockPath", Assert.Throws<ArgumentException>(() => ShipFile.Build([ship], game, Options)).Message);

        var lockPath = Path.Combine(made.Root, "mine.json");
        var options = Options with { Prefix = "My_", LockPath = lockPath, Author = "Me", Description = "Mine." };
        var built = ShipFile.Build([ship], game, options);
        Assert.Equal((lockPath, true), (built.LockPath, built.NewLock));
        Assert.False(ShipFile.Build([ship], game, options).NewLock);
        var mod = built.Mod!;
        Assert.Equal(("Me", "Mine."), (mod.ModHeader.Author, mod.ModHeader.Description));
        Assert.All(mod.EnumerateMajorRecords(), r => Assert.StartsWith("My_TestRunner", r.EditorID));
        Assert.Contains("\"My_TestRunner\"", File.ReadAllText(lockPath));
    }

    [Fact]
    public void ANewIdLockNeverReplacesAPluginThatIsThere()
    {
        string alpha = made.Write("newlock/a/Alpha", "Test Runner", "Alpha"), beta = made.Write("newlock/b/Beta", "Test Runner", "Beta");
        string output = Path.Combine(made.Root, "newlock", "out"), plugin = Path.Combine(output, "TestShips.esm"), wrong = Path.Combine(Path.GetDirectoryName(beta)!, "TestShips.ids.lock.json");
        (int, string) Run(params string[] ships) => made.Run(["build", .. ships, made.Data, output, "--plugin", "TestShips.esm", "--prefix", "TST_"]);
        Assert.Equal(0, Run(alpha, beta).Item1);
        var first = File.ReadAllBytes(plugin);

        // The ship whose folder has the ID lock is left out.
        var (code, said) = Run(beta);
        Assert.Equal((2, false), (code, File.Exists(wrong)));
        Assert.Contains($"{plugin} is there from an earlier build, but its ID lock wasn't found: there is no {wrong}.", said);
        Assert.Equal(first, File.ReadAllBytes(plugin));
        Assert.Equal(0, Run(beta, alpha).Item1);
    }

    [Fact]
    public void ABuildThatFailsLeavesTheIdLockAsItWas()
    {
        string runner = made.Write("failed/Runner"), another = made.Write("failed/Another", "Test Runner", "Another");
        string output = Path.Combine(made.Root, "failed", "out"), noplace = output + "2", lockPath = Path.Combine(made.Root, "failed", "TestShips.ids.lock.json");
        int Run(int gapCheck, string folder, params string[] more) => made.RunWith(gapCheck, ["build", runner, .. more, made.Data, folder, "--plugin", "TestShips.esm", "--prefix", "TST_", "--forget-removed"]).Code;
        Directory.CreateDirectory(Path.Combine(noplace, "TestShips.esm"));   // a folder where the plugin should go

        // The first build fails: there is no lock.
        Assert.Equal((1, false), (Run(1, output), File.Exists(lockPath)));
        Assert.Equal((2, false), (Run(0, noplace), File.Exists(lockPath)));

        // A later one: nothing is retired and nothing is added.
        Assert.Equal(0, Run(0, output, another));
        var locked = File.ReadAllText(lockPath);
        Assert.Equal((1, locked), (Run(1, output), File.ReadAllText(lockPath)));
        Assert.Equal((2, locked), (Run(0, noplace), File.ReadAllText(lockPath)));
        Assert.Equal(0, Run(0, output));
        Assert.Contains("\"retired:", File.ReadAllText(lockPath));
    }

    [Fact]
    public void RefusesTheNameOfAPluginThatTheShipsNeed()
    {
        var part = made.WriteWithMore("needs/Part", ShipFixture.Hull, "MoreHull");
        using var game = new GameData(made.Data);
        var more = game.Open("MoreParts.esm").GenericBaseForms.First().FormKey;
        foreach (var plugin in new[] { "moreparts.esm", "ShipVendorFramework.esm" })
            Assert.Contains("is a plugin that the ships need, and the new plugin would replace it", Assert.Throws<ArgumentException>(() => ShipFile.Build([ShipFile.Load(part)], game, new(plugin, "TST_"))).Message);

        // A master of the part's plugin.
        var addon = Plugin.New("Addon.esm", PluginStyle.Light, "test", "made up");
        var hull = addon.GenericBaseForms.AddNew("AddonHull");
        hull.Template.SetTo(ShipFixture.Key(0x03058E));
        addon.FormLists.AddNew("AddonList").Items.Add(more.ToLink<IStarfieldMajorRecordGetter>());
        PluginWriter.Write(addon, made.Data, game, Fixtures.NoGapCheck);
        var far = made.Write("needs/Far", ShipFixture.Ship, ShipFixture.Ship.Replace($"{ShipFixture.Hull:X6}:Starfield.esm", hull.FormKey.ToString()).Replace("\"plugins\": [", "\"plugins\": [\"Addon.esm\", "));
        using var fresh = new GameData(made.Data);
        Assert.Contains("MoreParts.esm is a plugin that the ships need", Assert.Throws<ArgumentException>(() => ShipFile.Build([ShipFile.Load(far)], fresh, new("MoreParts.esm", "TST_"))).Message);
    }

    [Fact]
    public void TheOrderOfTheFilesDoesNotChangeTheMasters()
    {
        using (var game = new GameData(made.Data))
        {
            game.Open("Starfield.esm");
            foreach (var name in new[] { "AMod", "ZMod" })
            {
                var mod = Plugin.New(name + ".esm", PluginStyle.Light, "test", "made up");
                mod.GenericBaseForms.AddNew(name + "Hull").Template.SetTo(ShipFixture.Key(0x03058E));
                PluginWriter.Write(mod, made.Data, game, Fixtures.NoGapCheck);
            }
        }
        string Ship(string folder, string name, string plugin) => made.Write($"masters/{folder}/{name}", ShipFixture.Ship,
            ShipFixture.Ship.Replace("Test Runner", name).Replace($"{ShipFixture.Hull:X6}:Starfield.esm", $"000800:{plugin}").Replace("\"plugins\": [", $"\"plugins\": [\"{plugin}\", "));
        byte[] Bytes(string folder, params string[] paths)
        {
            var output = Path.Combine(made.Root, "masters", folder, "out");
            Assert.Equal(0, made.Run(["build", .. paths, made.Data, output, "--plugin", "TestShips.esm", "--prefix", "TST_"]).Code);
            Assert.Equal(["Starfield.esm", "AMod.esm", "ZMod.esm", "ShipVendorFramework.esm"], GameData.HeaderMasters(Path.Combine(output, "TestShips.esm")));
            return File.ReadAllBytes(Path.Combine(output, "TestShips.esm"));
        }
        Assert.Equal(Bytes("1", Ship("1", "A", "ZMod.esm"), Ship("1", "B", "AMod.esm")), Bytes("2", Ship("2", "B", "AMod.esm"), Ship("2", "A", "ZMod.esm")));
    }

    [Fact]
    public void ANameThatAPluginCannotHoldIsAMistake()
    {
        // Mutagen would write the first as "?" and the second as "Zubr".
        Assert.Contains("\"name\": the ship's name \"\u9F8D 1\" has letters that a plugin can't hold: \u9F8D (U+9F8D). Fix: use only Western European letters", Assert.Single(Refused("Test Runner", "\u9F8D 1", "letters1")));
        Assert.Contains("can't hold: \u017B (U+017B). Fix", Assert.Single(Refused("Test Runner", "\u017Bubr", "letters2")));

        var good = made.Write("letters3/Ship", "Test Runner", "\u00C9toile d\u2019Or");
        var (code, said) = made.Run("build", good, made.Data, Path.Combine(made.Root, "letters3", "out"), "--plugin", "TestShips.esm", "--prefix", "TST_", "--author", "\u0141ukasz");
        Assert.True(code == 0, said);
        var bytes = File.ReadAllBytes(Path.Combine(made.Root, "letters3", "out", "TestShips.esm"));
        Assert.True(Count(bytes, [0xC9, .. "toile d"u8, 0x92, .. "Or\0"u8]) > 0);
        Assert.Contains("BuildKit: WARNING: a plugin can't hold \u0141 (U+0141), so another character is written there, in \"\u0141ukasz\". Fix: use only Western European letters", said);
        Assert.Single(said.Split('\n'), l => l.Contains("a plugin can't hold"));

        // A character that turns the text around in a terminal is printed as its number.
        (code, said) = made.Run("build", good, made.Data, Path.Combine(made.Root, "letters3", "out"), "--plugin", "TestShips.esm", "--prefix", "TST_", "--author", "A\u202EB");
        Assert.True(code == 0 && said.Contains("(U+202E), so another") && !said.Contains('\u202E'), said);
    }

    [Theory]
    [InlineData("My Ship.esm", "A_", "this is not a plugin name")]
    [InlineData("A.esm", "", "the prefix \"\" can't be used")]
    [InlineData("A.esm", "1A", "the prefix \"1A\" can't be used")]
    public void RefusesANameThatCannotBeUsed(string plugin, string prefix, string why)
    {
        using var game = new GameData(made.Data);
        Assert.Contains(why, Assert.Throws<ArgumentException>(() => ShipFile.Build([ShipFile.Load(made.Write("name/Ship"))], game, new(plugin, prefix))).Message);
    }

    [Fact]
    public void StopsForAPluginThatIsNotInstalledOnceForAllItsParts()
    {
        var said = Refused("Starfield.esm", "Gone.esm", "gone");
        Assert.Equal($"10 the file has 9 parts from Gone.esm, and that plugin isn't there: Gone.esm is not in {made.Data}. Fix: install the mod that has Gone.esm, or replace them in the Ship Builder and make the file again.", Assert.Single(said));
    }

    [Fact]
    public void StopsForAPartThatIsNotThere() => Assert.Contains("18 part 40: there is no ship part 000777:Starfield.esm in the installed Starfield.esm", Assert.Single(Refused("000908", "000777", "nopart")));

    [Fact]
    public void StopsForARecordThatIsNoPart()
    {
        Assert.Contains("is \"_BaseShipTemplate\", not a ship part", Assert.Single(Refused("000908", "2E7450", "notpart")));
        Assert.Contains("there is no ship part 000930:Starfield.esm", Assert.Single(Refused("000908", "000930", "notpart2")));
    }

    [Fact]
    public void APartCanHaveAnotherPartAsItsTemplate()
    {
        using (var game = new GameData(made.Data))
        {
            game.Open("Starfield.esm");
            var mod = Plugin.New("Templates.esm", PluginStyle.Light, "test", "made up");
            GenericBaseForm hab = mod.GenericBaseForms.AddNew("HabTemplate"), far = mod.GenericBaseForms.AddNew("Hab"), one = mod.GenericBaseForms.AddNew("RoundOne"), two = mod.GenericBaseForms.AddNew("RoundTwo");
            hab.Template.SetTo(ShipFixture.Key(0x03058E));
            far.Template.SetTo(hab.FormKey);
            one.Template.SetTo(two.FormKey);   // damage: these two name each other
            two.Template.SetTo(one.FormKey);
            PluginWriter.Write(mod, made.Data, game, Fixtures.NoGapCheck);
        }
        ShipFileBuild With(string part)
        {
            using var game = new GameData(made.Data);
            var key = game.Open("Templates.esm").GenericBaseForms.Single(p => p.EditorID == part).FormKey;
            return Build(null, made.Write($"templates/{part}", ShipFixture.Ship, ShipFixture.Ship.Replace("000908:Starfield.esm", key.ToString()).Replace("\"plugins\": [", "\"plugins\": [\"Templates.esm\", ")));
        }
        Assert.Empty(With("Hab").Reports.Single().Problems);
        Assert.Contains("is \"RoundOne\", not a ship part", Assert.Single(With("RoundOne").Reports.Single().Problems).Message);
    }

    [Theory]
    [InlineData("000900", "cockpit")]
    [InlineData("000901", "reactor")]
    [InlineData("000902", "engine")]
    [InlineData("000903", "landing gear")]
    [InlineData("000904", "landing bay")]
    public void StopsForAShipThatCannotFlyOrLand(string part, string what) => Assert.Contains($"the ship has no {what}", Assert.Single(Refused(part, "000908", "no" + part)));

    [Theory]
    [InlineData("000905", "grav drive")]
    [InlineData("000906", "docker")]
    public void WarnsForAShipThatCannotJumpOrDock(string part, string what)
    {
        var built = Build(null, made.Write($"warn{part}/Ship", part, "000908"));
        Assert.NotNull(built.Mod);
        Assert.Contains($"the ship has no {what}", Assert.Single(built.Reports.Single().Problems).Message);
    }

    [Fact]
    public void AWeaponGroupWhosePartIsGoneBecomesEmpty()
    {
        // As in most ships of the game's own vendors. Part 40 is there, and there is no ninth ID.
        var built = Build(null, made.Write("group/Ship", "[7, null, null]", "[7, 9, 40]"));
        var weapons = One<SpaceshipWeaponBindingsComponent>(built.Mod!.GenericBaseForms.Single());
        Assert.Equal((7, -1, 40), (weapons.Slot1, weapons.Slot2, weapons.Slot3));
        Assert.Equal((8, true, "flight check: weapon group 2 names part 9, which the ship doesn't have, so the group will be empty. Fix: write the \"id\" of a weapon part in \"weaponGroups\", or null for an empty group."),
            (built.Reports.Single().Problems[0].Line, built.Reports.Single().Problems[0].IsWarning, built.Reports.Single().Problems[0].Message));
    }

    [Fact]
    public void WarnsForAWeaponGroupThatIsNoWeapon() =>
        Assert.Contains("part 2, which is not a weapon", Assert.Single(Build(null, made.Write("noweapon/Ship", "[7,", "[2,")).Reports.Single().Problems).Message);

    [Fact]
    public void StopsForTwoShipsWithOneName()
    {
        var built = Build(null, made.Write("twice/A"), made.Write("twice/B", "Test Runner", "test-runner"));
        Assert.Null(built.Mod);
        Assert.Contains("the ship in A.ship.json would get the same record names", Assert.Single(built.Reports[1].Problems).Message);
    }

    [Fact]
    public void TwoFilesWithOneNameAreToldApartByTheirPaths()
    {
        string a = made.Write("samename/a/Ship"), b = made.Write("samename/b/Ship"), other = made.Write("samename/Other", "000908", "000777");
        var said = made.Run("check", a, b, other, made.Data).Said;
        Assert.Contains($"{Path.GetFullPath(b)}(3): \"name\": the ship in {Path.GetFullPath(a)} would get the same record names", said);
        Assert.Contains("\nOther.ship.json(18): ", "\n" + said);
    }

    [Fact]
    public void AShipWithTooManyPartsIsAMistake()
    {
        const string last = "\"paint\": [\"#FF0000\", null, [0, 0, 1]] }";
        string With(int parts) => made.Write($"many{parts}/Ship", last, last + string.Concat(Enumerable.Range(100, parts - 9).Select(i =>
            $",\n{{ \"id\": {i}, \"part\": \"000908:Starfield.esm\", \"position\": [0, 0, 0], \"rotation\": [0, 0, 0], \"paint\": [\"#FF0000\", null, null] }}")));
        string[] rest = [made.Data, Path.Combine(made.Root, "many"), "--plugin", "TestShips.esm", "--prefix", "TST_"], over = [made.Data, Path.Combine(made.Root, "over"), .. rest[2..]];
        var most = With(1820);
        var (code, said) = made.Run(["build", most, .. rest]);
        Assert.True(code == 0, said);
        foreach (var args in new string[][] { ["check", With(1821), made.Data], ["build", With(1821), .. over] })
        {
            (code, said) = made.Run(args);
            Assert.Equal(1, code);
            Assert.StartsWith("Ship.ship.json(9): the ship has 1821 parts, and a plugin can hold 1820. Fix: take parts off", said);
        }

        // The limit is the plugin's own: one more part, and Mutagen can't write the record.
        using var game = new GameData(made.Data);
        var mod = ShipFile.Build([ShipFile.Load(most)], game, Options).Mod!;
        var items = One<BlueprintComponent>(mod.GenericBaseForms.Single()).Items!;
        items.Add(items[0].DeepCopy());
        Assert.ThrowsAny<Mutagen.Bethesda.Plugins.Exceptions.RecordException>(() => PluginWriter.Write(mod, Path.Combine(made.Root, "many2"), game, Fixtures.NoGapCheck));
    }

    [Fact]
    public void ANameThatIsTooLongIsAMistake()
    {
        string With(string folder, int ship, int letters) => made.Write($"{folder}/{ship}", "Test Runner", ship + new string('x', letters - 1));
        string[] Build(string folder, int letters) => ["build", .. Enumerable.Range(1, 5).Select(i => With(folder, i, letters)), made.Data, Path.Combine(made.Root, folder, "out"), "--plugin", "TestShips.esm", "--prefix", "TST_"];
        var (code, said) = made.Run(Build("long1", 13_087));   // five ships whose names are all in the plugin's description
        Assert.True(code == 0, said);
        (code, said) = made.Run(Build("long2", 13_088));
        Assert.Equal(1, code);
        Assert.StartsWith("1.ship.json(3): \"name\": the ship's name has 13088 characters, and BuildKit takes up to 13087. Fix: write a shorter name.\n", said);
    }

    [Fact]
    public void ARecordThatMutagenCannotWriteIsNamedWithCode2()
    {
        var ship = made.Write("unwritten/Ship");
        var (code, said) = made.Run("build", ship, made.Data, Path.Combine(made.Root, "unwritten", "out"), "--plugin", "TestShips.esm", "--prefix", "TST_", "--description", new string('x', 70_000));
        Assert.Equal(2, code);
        Assert.Contains("BuildKit: Mutagen, the library BuildKit writes plugins with, can't write the plugin's header (author, description) or a record: Subrecord header export resulted in an overflow", said);
        Assert.Equal(["Ship.ship.json"], Directory.GetFiles(Path.GetDirectoryName(ship)!).Select(Path.GetFileName));
    }

    [Fact]
    public void ATemplateOfTheGameThatChangedIsNamedWithCode2()
    {
        using var other = new ShipFixture();
        StarfieldMod starfield;
        using (var game = new GameData(other.Data)) starfield = (StarfieldMod)game.Open("Starfield.esm").DeepCopy();
        starfield.GenericBaseForms.Single(g => g.EditorID == "Inventory_5C0C8").Components.Clear();
        using (var game = new GameData(other.Data)) PluginWriter.Write(starfield, other.Data, game, Fixtures.NoGapCheck);
        var (code, said) = other.Run("build", other.Write("Ship"), other.Data, Path.Combine(other.Root, "out"), "--plugin", "A.esm", "--prefix", "A_");
        Assert.Equal(2, code);
        Assert.Contains("05C0C8:Starfield.esm has no IAddToInventoryOnDestroyComponentGetter, which every ship needs. Fix: verify the game's files", said);
    }

    [Fact]
    public void APluginThatIsItsOwnMasterIsAMistakeOfTheShipThatNeedsIt()
    {
        using var other = new ShipFixture();
        var ship = other.WriteWithMore("Ship", ShipFixture.Hull, "MoreHull");
        other.Damage("MoreParts.esm", "MAST\x0e\0Starfield.esm", "MAST\x0e\0MoreParts.esm");
        var (code, said) = other.Run("check", ship, other.Data);
        Assert.Equal(1, code);
        const string fix = "Fix: install the master that is missing, or update the mod that has MoreParts.esm, or replace it in the Ship Builder and make the file again.\n";
        Assert.StartsWith($"Ship.ship.json(18): the file has 1 part from MoreParts.esm, and that plugin can't be opened: MoreParts.esm is its own master, directly or through another plugin. {fix}", said);

        // The plugin is installed, but its master isn't.
        other.Damage("MoreParts.esm", "MAST\x0e\0MoreParts.esm", "MAST\x0e\0GoneParts.esm");
        Assert.StartsWith($"Ship.ship.json(18): the file has 1 part from MoreParts.esm, and that plugin can't be opened: MoreParts.esm needs the master GoneParts.esm, which is not in {other.Data}. {fix}", other.Run("check", ship, other.Data).Said);
    }

    [Fact]
    public void NamesRecordsAfterTheFileWhenTheShipNameHasNoLetters() =>
        Assert.Equal("TST_Dragon1", Build(null, made.Write("nolatin/Dragon 1", "Test Runner", "\u00C9")).Mod!.GenericBaseForms.Single().EditorID);

    [Fact]
    public void TakesPartsOfOtherPlugins()
    {
        using var game = new GameData(made.Data);
        var hull = game.Open("MoreParts.esm").GenericBaseForms.Single(p => p.EditorID == "MoreHull").FormKey;
        var path = made.WriteWithMore("more/Ship", ShipFixture.Hull, "MoreHull");
        var mod = Build(null, path).Mod!;
        Assert.Equal(hull, One<BlueprintComponent>(mod.GenericBaseForms.Single()).Items![8].BaseItem.FormKey);
        Assert.Equal(0, made.Run("build", path, made.Data, Path.Combine(made.Root, "more", "out"), "--plugin", "TestShips.esm", "--prefix", "TST_").Code);
        Assert.Contains("MoreParts.esm", GameData.HeaderMasters(Path.Combine(made.Root, "more", "out", "TestShips.esm")));
    }

    [Theory]
    [InlineData("000909:Starfield.esm")]
    [InlineData("000801:Gone.esm")]   // nothing of it is needed
    public void SaysThatDecorationsAreNotInThePlugin(string item)
    {
        var path = made.Write($"deco{item[..6]}/Ship", ShipFixture.Ship, ShipFixture.Ship.Replace("\"plugins\": [", "\"plugins\": [\"Gone.esm\", ").Replace("\"decorations\": []",
            "\"decorations\": [" + $$"""{ "item": "{{item}}", "name": null, "placed": true, "position": [1, 2, 3], "rotation": [0, 0, 0], "scale": 1 }""" + "]"));
        foreach (var args in new string[][] { ["check", path, made.Data], ["build", path, made.Data, Path.Combine(Path.GetDirectoryName(path)!, "out"), "--plugin", "TestShips.esm", "--prefix", "TST_"] })
        {
            var (code, said) = made.Run(args);
            Assert.True(code == 0, said);
            Assert.EndsWith("Ship.ship.json(20): WARNING: 1 decoration won't be in the plugin: this version builds a ship without what is placed inside it. Fix: nothing to do.", Assert.Single(said.Split('\n'), l => l.Contains("decoration")));
        }
    }

    [Fact]
    public void ALandingBayWithoutARecipeIsKnownByItsKeyword()
    {
        var path = made.WriteWithMore("bay/Ship", ShipFixture.Bay, "MoreBay");
        Assert.Empty(Build(null, path).Reports.Single().Problems);
    }

    [Fact]
    public void TheCommandSaysWhyRecordsAreGone()
    {
        string runner = made.Write("why/Runner"), another = made.Write("why/Another", "Test Runner", "Another"), output = Path.Combine(made.Root, "why", "out");
        (int, string) Run(string prefix, params string[] ships) => made.Run(["build", .. ships, made.Data, output, "--plugin", "TestShips.esm", "--prefix", prefix]);
        Assert.Equal(0, Run("TST_", runner, another).Item1);
        var before = File.ReadAllBytes(Path.Combine(output, "TestShips.esm"));

        // A ship left out, a ship with another name, and another prefix.
        foreach (var (code, said) in new[] { Run("TST_", runner), Run("TST_", runner, made.Write("why/Another", "Test Runner", "Renamed")), Run("NEW_", runner, made.Write("why/Another", "Test Runner", "Another")) })
        {
            Assert.Equal(1, code);
            Assert.StartsWith("Runner.ship.json(1): the plugin was built before with records that this build doesn't make: ", said);
            Assert.Contains("TST_Another_FLST", said);
            Assert.Contains("if you left out a ship, add its file again; if you changed a ship's name, its file's name or --prefix, change it back; or add --forget-removed", said);
            Assert.EndsWith("FAILED: 1 mistake, 0 warnings, so nothing was written. The game's records were looked up.\n", said);
        }
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(output, "TestShips.esm")));
    }

    [Fact]
    public void FindsTheIdLockBesideAnyOfTheShipFiles()
    {
        string runner = made.Write("folders/a/Runner"), another = made.Write("folders/b/Another", "Test Runner", "Another");
        var before = Written(null, runner).GenericBaseForms.Single().FormKey;
        var after = Written(null, another, runner);
        Assert.Equal(before, after.GenericBaseForms.Single(g => g.EditorID == "TST_TestRunner").FormKey);
        var (a, b) = (Path.Combine(Path.GetDirectoryName(runner)!, "TestShips.ids.lock.json"), Path.Combine(Path.GetDirectoryName(another)!, "TestShips.ids.lock.json"));
        Assert.Equal((true, false), (File.Exists(a), File.Exists(b)));

        // Two locks: nobody but the user knows which one is right.
        File.Copy(a, b);
        var why = Assert.Throws<InvalidDataException>(() => Build(null, another, runner)).Message;
        Assert.Contains($"TestShips.esm has more than one ID lock: {b} and {a}. Fix: keep the one", why);
    }
}

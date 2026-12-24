// A plugin with ships that BuildKit marked, which Mutagen can't read, as a master (GameData.EditorIds and KeyOf). Every record is made up.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;

namespace BuildKit.Tests;

[Collection("GapCheckEnv")]   // these tests redirect the console, as the gap check's do
public sealed class MarkedMasterTests : IDisposable
{
    readonly TempDir temp = new();
    readonly string data;

    /// <summary>Ships.esm has two marked ships and, in groups before and after them, records that can be read.</summary>
    public MarkedMasterTests()
    {
        data = temp.Sub("Data");
        QuestFileBuilderTests.WriteGame(data);
        using var game = new GameData(data);
        PluginWriter.Write(Ships(game), data, game, Fixtures.NoGapCheck);
    }

    static StarfieldMod Ships(GameData game)
    {
        var player = game.Open("Starfield.esm").Npcs.First(n => n.EditorID == "Player");
        var mod = Plugin.New("Ships.esm", PluginStyle.Light, "test", "made up");
        mod.Keywords.AddNew("SHP_Word");
        foreach (var name in new[] { "SHP_Runner", "SHP_Another" }) mod.GenericBaseForms.AddNew(name).Components.Add(new FullNameComponent { Name = name });
        ShipMark.Want(mod);
        mod.GenericBaseForms.AddNew("SHP_Part").Components.Add(new FullNameComponent { Name = "A part" });
        mod.FormLists.AddNew("SHP_List").Items.Add(player.FormKey.ToLink<IStarfieldMajorRecordGetter>());
        var quest = mod.Quests.AddNew("SHP_Quest");
        quest.DialogTopics.Add(new DialogTopic(mod) { EditorID = "SHP_Topic" });
        Fixtures.AddInteriorCell(mod, new Cell(mod) { EditorID = "SHP_Cell", Temporary = { new PlacedObject(mod) { EditorID = "SHP_Placed" } } });
        return mod;
    }

    static string Said(Action act)
    {
        var (said, before) = (new StringWriter(), Console.Error);
        Console.SetError(said);
        try { act(); }
        finally { Console.SetError(before); }
        return said.ToString().ReplaceLineEndings("\n");
    }

    [Fact]
    public void ALookUpFindsEveryOtherRecordAndSaysOnceWhatItCannotRead()
    {
        using var game = new GameData(data);
        var ships = game.Open("Ships.esm");
        var said = Said(() =>
        {
            for (var i = 0; i < 2; i++)
                foreach (var name in new[] { "SHP_Word", "SHP_Part", "SHP_List", "SHP_Quest", "SHP_Topic", "SHP_Cell", "SHP_Placed", "Player" }) Assert.True(game.EditorIds.ContainsKey(name), name);
        });
        Assert.Matches(@"^BuildKit: Ships\.esm: Mutagen can't read 2 records, so a look-up by EditorID doesn't give them\. In a quest, a cell or a worldspace, it doesn't give the records that follow such a record either\. The first is [0-9A-F]{6}:Ships\.esm ""SHP_Runner"" \(.*BGSCustomShipForm.*\)\n$", said);
        Assert.Single(game.Warnings);

        Assert.Equal(ships.FormLists.Single().FormKey, game.Get<IFormListGetter>("SHP_List").FormKey);
        var runner = Assert.IsType<FormKey>(game.KeyOf("shp_runner"));
        Assert.Contains(runner, ships.GenericBaseForms.FormKeys);
        Assert.Equal((ships.FormLists.Single().FormKey, null), (game.KeyOf("SHP_List"), game.KeyOf("SHP_None")));
        Assert.Equal($"SHP_Runner is {runner}, a record that Mutagen can't read. Fix: to link to it, take its FormKey with GameData.KeyOf", Assert.Throws<Exception>(() => game.Get<IGenericBaseFormGetter>("SHP_Runner")).Message);
        Assert.Equal("no record SHP_None in Starfield.esm or Ships.esm (Mutagen can't read 2 records there)", Assert.Throws<Exception>(() => game.Get<IFormListGetter>("SHP_None")).Message);
    }

    [Fact]
    public void ALookUpThatFailsFailsEveryTime()
    {
        // The cell's EditorID says that it is longer than the record. The records before it must not look like all there are.
        var path = Path.Combine(data, "Ships.esm");
        var bytes = File.ReadAllBytes(path);
        var at = bytes.AsSpan().IndexOf("EDID\x09\0SHP_Cell"u8);
        (bytes[at + 4], bytes[at + 5]) = (0xF0, 0x0F);
        File.WriteAllBytes(path, bytes);
        using var game = new GameData(data);
        game.Open("Ships.esm");
        for (var i = 0; i < 2; i++) Said(() => Assert.ThrowsAny<Exception>(() => game.EditorIds.Count));
    }

    [Fact]
    public void AQuestFileCanNameAMarkedShip()
    {
        string path = Path.Combine(temp.Path, QuestFileTests.FileName), output = temp.Sub("dist");
        string With(string ship) => QuestFileBuilderTests.Edit(QuestFileTests.Example, "\"masters\": [\"Starfield.esm\"]", "\"masters\": [\"Starfield.esm\", \"Ships.esm\"]",
            "\"scripts\": []", $"\"scripts\": [ {{ \"name\": \"MYM:S\", \"on\": \"quest\", \"properties\": {{ \"Ship\": {{ \"record\": \"{ship}\" }} }} }} ]");

        File.WriteAllText(path, With("SHP_Runner"));
        var (code, said, error) = QuestFileTests.Run("check", path, data);
        Assert.True(code == 0, said + error);
        Assert.Single(error.Split('\n'), l => l.Contains("Mutagen can't read 2 records"));
        FormKey ship;
        using (var game = new GameData(data))
        {
            var mod = QuestFile.Load(path).Build(game).Mod!;
            ship = game.KeyOf("SHP_Runner")!.Value;
            PluginWriter.Write(mod, output, game, Fixtures.NoGapCheck);
            using var written = game.OpenPlugin(Path.Combine(output, "LostParcel.esm"));
            var scripts = written.Quests.Single().VirtualMachineAdapter!.Scripts;
            Assert.Equal(ship, scripts.Single(s => s.Name == "MYM:S").Properties.OfType<IScriptObjectPropertyGetter>().Single().Object.FormKey);
        }
        Assert.Equal(["Starfield.esm", "Ships.esm"], GameData.HeaderMasters(Path.Combine(output, "LostParcel.esm")));

        File.WriteAllText(path, With("SHP_Rummer"));
        (code, said, _) = QuestFileTests.Run("check", path, data);
        Assert.Equal(1, code);
        Assert.Contains("there is no record \"SHP_Rummer\" in Starfield.esm, Ships.esm (Mutagen can't read 2 records there). Fix: ", said);
    }

    [Fact]
    public void AMarkedShipWinsOverAnEarlierMastersRecordOfThatName()
    {
        var old = Plugin.New("Old.esm", PluginStyle.Light, "test", "made up");
        old.GenericBaseForms.AddNew("SHP_Runner").Components.Add(new FullNameComponent { Name = "An older ship" });
        using (var game = new GameData(data)) { game.Open("Starfield.esm"); PluginWriter.Write(old, data, game, Fixtures.NoGapCheck); }
        using (var game = new GameData(data))
        {
            game.Open("Old.esm");
            var ships = game.Open("Ships.esm");
            Said(() => Assert.Equal(ships.ModKey, game.KeyOf("SHP_Runner")!.Value.ModKey));
            Assert.Contains("a record that Mutagen can't read", Assert.Throws<Exception>(() => game.Get<IGenericBaseFormGetter>("SHP_Runner")).Message);
        }
    }

    /// <summary>README.md, "Ship files in C#": what doesn't work with a marked plugin, and the copy without the mark that does.</summary>
    [Fact]
    public void TheCopyWithoutTheMarkServesTheLinkCacheAndRecordCopy()
    {
        var check = temp.Sub("check");
        FormKey list, runner;
        using (var game = new GameData(data))
        {
            list = game.Open("Ships.esm").FormLists.Single().FormKey;
            runner = default;
            Said(() => runner = game.KeyOf("SHP_Runner")!.Value);
            Assert.False(game.LinkCache.TryResolve<IStarfieldMajorRecordGetter>(list, out _));
            Assert.Contains($"{runner} (SHP_Runner) can't be read from Ships.esm", Assert.Throws<InvalidOperationException>(() => Copy(game, data, list)).Message);
        }
        using (var game = new GameData(data)) { game.Open("Starfield.esm"); PluginWriter.Write(Ships(game), check, game, new WriteOptions { GapCheck = false, MarkShips = false }); }
        using (var game = new GameData(data, extraDirs: [check]))
        {
            game.Open("Ships.esm");
            Assert.True(game.LinkCache.TryResolve<IStarfieldMajorRecordGetter>(list, out _));
            Assert.True(game.LinkCache.TryResolve<IGenericBaseFormGetter>(runner, out _));
            Copy(game, check, list);
        }
        static void Copy(GameData game, string folder, FormKey list) =>
            RecordCopy.AsNew(Plugin.New("Copy.esm", PluginStyle.Light, "test", "made up"), game, Path.Combine(folder, "Ships.esm"), [(new CopyRecord(list, "FLST", "SHP_List"), "CPY_List")]);
    }

    public void Dispose() => temp.Dispose();
}

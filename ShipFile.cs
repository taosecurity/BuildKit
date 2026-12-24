// A ship file (<Ship>.ship.json): one spaceship, its parts, their paint and the objects inside it, as sf-save-reader writes it
// (README.md, "Ship files"). This class reads it, checks it, builds a plugin that sells the ship through Ship Vendor Framework,
// and lists the ship's models for a program that draws it. A mod's Builder\Program.cs is one line:
//   return BuildKit.ShipFile.Run(args);
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

/// <summary>One thing wrong with a ship file, or a warning that doesn't stop a build. Line counts from 1.</summary>
public sealed record ShipFileProblem(int Line, bool IsWarning, string Message);

/// <summary>What was found in one file, sorted by line.</summary>
public sealed record ShipFileReport(ShipFile File, IReadOnlyList<ShipFileProblem> Problems);

/// <summary>What <see cref="ShipFile.Build"/> made: the plugin with the ships, or null when there are mistakes; and every mistake
/// and warning.</summary>
public sealed record ShipFileBuild(StarfieldMod? Mod, IReadOnlyList<ShipFileReport> Reports)
{
    /// <summary>The plugin's ID lock; null when there are mistakes.</summary>
    public string? LockPath { get; init; }
    /// <summary>There was no ID lock, so Build made one, and every record has a new FormID. When the plugin was built before, delete
    /// that new file and don't write the plugin: the old ID lock is missing.</summary>
    public bool NewLock { get; init; }
}

/// <summary>What the plugin is called and where its ships are sold. Prefix = the start of every record's EditorID, such as MYS_: a
/// letter, then letters, digits and _.</summary>
public sealed record ShipPluginOptions(string Plugin, string Prefix)
{
    /// <summary>The Ship Services Technician at the Den; each ship is for sale until it is bought.</summary>
    public const string DefaultVendor = "SVF_ShipVendorList_Location_DenThe_Unique";

    /// <summary>The EditorID of the Ship Vendor Framework list that sells the ships. It starts with SVF_ShipVendorList_ (README.md, "Ship files").</summary>
    public string Vendor { get; init; } = DefaultVendor;
    public string Author { get; init; } = "BuildKit ship file";
    /// <summary>Null = the names of the ships, and that the plugin needs Ship Vendor Framework.</summary>
    public string? Description { get; init; }
    /// <summary>The file that keeps the records' FormIDs. Null = <see cref="ShipFile.LockPath"/>.</summary>
    public string? LockPath { get; init; }
    /// <summary>Give up the FormIDs of ships that the plugin no longer has; no record gets them again. Otherwise they are a mistake.</summary>
    public bool ForgetRemoved { get; init; }
}

public sealed class ShipFile
{
    /// <summary>The mod whose vendor lists sell the ships.</summary>
    public const string VendorFramework = "ShipVendorFramework.esm";

    /// <summary>The start of the names of the lists that the framework's vendors sell ships from. Its other lists are settings.</summary>
    const string SaleList = "SVF_ShipVendorList_";

    readonly bool inMemory;

    /// <summary>The file, as it was given; for a ship in memory, the name it was given.</summary>
    public string FilePath { get; }

    /// <summary>Every mistake and warning in the file, sorted by line, without a look at the game's records.</summary>
    public IReadOnlyList<ShipFileProblem> Problems { get; }

    /// <summary>The file has no mistakes (it may have warnings).</summary>
    public bool Ok => Model != null;

    /// <summary>The ship's name; null when the file has mistakes.</summary>
    public string? Name => Model?.Name;

    /// <summary>What the file says; null when it has mistakes.</summary>
    internal ShipModel? Model { get; }

    ShipFile(string path, ReadOnlySpan<byte> json, bool inMemory)
    {
        (FilePath, this.inMemory) = (path, inMemory);
        (Problems, Model) = ShipFileReader.Read(json);
    }

    /// <summary>Reads and checks a ship file. Mistakes in it don't throw: they are in <see cref="Problems"/>. A file that is missing or
    /// can't be opened throws, as <see cref="File.ReadAllBytes"/> does.</summary>
    public static ShipFile Load(string path) => new(path, File.ReadAllBytes(path), false);

    /// <summary>As <see cref="Load"/>, for a ship file in memory. name = what messages call it, such as Runner.ship.json.</summary>
    public static ShipFile Parse(string name, ReadOnlySpan<byte> json) => new(name, json, true);

    /// <summary>The EditorID that the ship's record gets with that prefix. The ship's other records add <c>_</c> and a word to it. Null when the
    /// file has mistakes, or when neither the ship's name nor the file's has a letter A to Z or a digit.</summary>
    public string? EditorId(string prefix) => Model == null ? null : ShipFileBuilder.EditorId(prefix, Model.Name, FilePath);

    /// <summary>Checks the ships against the game's records: every part is there, and the ship can fly. Decorations aren't looked up.</summary>
    /// <exception cref="InvalidDataException">A plugin or a record can't be read.</exception>
    /// <exception cref="FileNotFoundException">The Data folder has no Starfield.esm.</exception>
    public static IReadOnlyList<ShipFileReport> Check(IReadOnlyList<ShipFile> files, GameData game) => Reading(() => LookUp(files, game, "", out _, out _));

    /// <summary>Makes one plugin with every ship, in memory, and keeps its FormIDs in the ID lock file. Write the plugin with
    /// <see cref="PluginWriter.Write"/>. A mistake in a file doesn't throw and leaves the ID lock as it was. A ship that the ID lock has
    /// and the files don't is a mistake too, unless <see cref="ShipPluginOptions.ForgetRemoved"/> is set.</summary>
    /// <exception cref="ArgumentException">There is no ship, the plugin's name or the prefix can't be used, the ships need a plugin of that name, or
    /// the first ship is in memory and the options have no LockPath.</exception>
    /// <exception cref="InvalidDataException">The ID lock, a plugin or a record can't be read, there are two ID locks (see <see cref="LockPath"/>), or
    /// the framework's vendors sell no ships from the list.</exception>
    /// <exception cref="FileNotFoundException">Ship Vendor Framework isn't installed.</exception>
    public static ShipFileBuild Build(IReadOnlyList<ShipFile> files, GameData game, ShipPluginOptions options) => Reading(() => Make(files, game, options));

    static ShipFileBuild Make(IReadOnlyList<ShipFile> files, GameData game, ShipPluginOptions options)
    {
        if (files.Count == 0) throw new ArgumentException("there is no ship to build");
        CheckPluginName(options.Plugin);
        if (!QuestFileReader.IdPattern().IsMatch(options.Prefix))
            throw new ArgumentException($"the prefix \"{GameData.Printable(options.Prefix)}\" can't be used. Fix: use a letter, then letters, digits and _, such as MYS_");
        if (options.LockPath == null && files[0].inMemory) throw new ArgumentException("the first ship is in memory, so there is no folder for the ID lock. Fix: set ShipPluginOptions.LockPath");

        var reports = LookUp(files, game, options.Prefix, out var parts, out var categories);
        if (reports.Any(r => r.Problems.Any(p => !p.IsWarning))) return new(null, reports);
        var vendorList = VendorList(game, options.Vendor);
        if (Needs(files, game).Contains(options.Plugin, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException($"{GameData.Printable(options.Plugin)} is a plugin that the ships need, and the new plugin would replace it. Fix: give the new plugin a name of its own");

        // By record name, so that the order of the files on the command line changes nothing.
        var ships = files.Zip(parts, (f, p) => (Ship: f.Model!, Parts: p!, Id: f.EditorId(options.Prefix)!)).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        var what = ships.Count > 5 ? $"{ships.Count} ships" : string.Join(", ", ships.Select(s => s.Ship.Name));
        var mod = Plugin.New(options.Plugin, PluginStyle.Light, options.Author, options.Description ?? $"Sells {what}. Needs Ship Vendor Framework.");
        var builder = new ShipFileBuilder(mod, game, vendorList, categories);
        foreach (var (ship, found, id) in ships) builder.Add(ship, found, id);

        var lockPath = options.LockPath ?? LockPath(files, options.Plugin);
        var gone = IdLock.Removed(mod, lockPath);
        if (gone.Count > 0 && !options.ForgetRemoved)
            return new(null, [new(files[0], [ShipFileReader.Problem(1, "", "removed", string.Join(", ", gone)), .. reports[0].Problems]), .. reports.Skip(1)]);
        var newLock = !File.Exists(lockPath);
        IdLock.ApplyAndRetire(mod, lockPath, gone);
        ShipMark.Want(mod);
        return new(mod, reports) { LockPath = lockPath, NewLock = newLock };
    }

    /// <summary>The plugins of the parts, by name.</summary>
    static IEnumerable<string> Used(IReadOnlyList<ShipFile> files) =>
        files.Where(f => f.Model != null).SelectMany(f => f.Model!.Parts).Select(p => p.Part.ModKey.FileName.String)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every plugin that must be there for the ships: those above, the framework, and the masters of each.</summary>
    static HashSet<string> Needs(IReadOnlyList<ShipFile> files, GameData game)
    {
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string plugin)
        {
            if (all.Add(plugin)) foreach (var master in game.Open(plugin).ModHeader.MasterReferences) Add(master.Master.FileName);
        }
        foreach (var plugin in Used(files).Append(VendorFramework)) Add(plugin);
        return all;
    }

    /// <summary>Where <see cref="Build"/> keeps the plugin's FormIDs unless the options say otherwise: the plugin's ID lock that lies beside one of the
    /// ship files, or else a new one beside the first. It is named after the plugin, because one folder can hold the ships of several plugins.</summary>
    /// <exception cref="InvalidDataException">There are ID locks for the plugin beside the ship files in two folders.</exception>
    public static string LockPath(IReadOnlyList<ShipFile> files, string plugin)
    {
        var paths = files.Where(f => !f.inMemory).DefaultIfEmpty(files[0])
            .Select(f => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(f.FilePath))!, Path.GetFileNameWithoutExtension(plugin) + ".ids.lock.json")).ToList();
        var there = paths.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (there.Count > 1) throw new InvalidDataException($"{plugin} has more than one ID lock: {string.Join(" and ", there)}. Fix: keep the one that the plugin your players have was built with, and move the rest out of the ship files' folders");
        return there.FirstOrDefault(paths[0]);
    }

    /// <summary>Every model of the ship's outside, or of its inside with its decorations, for a program that draws the ship. Null when the file has a
    /// mistake or a part isn't in the installed game. The problems are those of the file and of the look at the game's records. A decoration that isn't
    /// in the installed game is no problem: <see cref="ShipScene.LeftOut"/> counts it.</summary>
    /// <exception cref="InvalidDataException">A plugin or a record can't be read.</exception>
    /// <exception cref="FileNotFoundException">The Data folder has no Starfield.esm.</exception>
    public (ShipScene? Scene, IReadOnlyList<ShipFileProblem> Problems) Scene(GameData game, bool inside) => Reading(() => Draw(game, inside));

    (ShipScene?, IReadOnlyList<ShipFileProblem>) Draw(GameData game, bool inside)
    {
        if (Model == null) return (null, Problems);
        game.Open("Starfield.esm");
        var found = Problems.ToList();
        var parts = ShipParts.Find(Model, game, found);
        var scene = found.All(p => p.IsWarning) ? ShipScene.Of(Model, parts, game, inside, found) : null;
        return (scene, found.OrderBy(p => p.Line).ToList());
    }

    /// <summary>A problem as the command prints it: <c>Runner.ship.json(41): part 12, "paint": ...</c></summary>
    public string Describe(ShipFileProblem problem) => Describe(problem, Path.GetFileName(FilePath));

    static string Describe(ShipFileProblem problem, string file) => $"{GameData.Printable(file)}({problem.Line}): {(problem.IsWarning ? "WARNING: " : "")}{problem.Message}";

    /// <summary>What messages about several files call this one: its name, or its path when another one has the same name.</summary>
    string NameAmong(IEnumerable<ShipFile> files) =>
        files.Count(f => string.Equals(Path.GetFileName(f.FilePath), Path.GetFileName(FilePath), StringComparison.OrdinalIgnoreCase)) > 1 ? FilePath : Path.GetFileName(FilePath);

    static T Reading<T>(Func<T> read) => QuestFile.Reading("replace what the ship has from it in the Ship Builder and make the file again", read);

    static List<ShipFileReport> LookUp(IReadOnlyList<ShipFile> files, GameData game, string prefix, out List<ShipParts?> parts, out ShipCategories categories)
    {
        game.Open("Starfield.esm");
        // The plugins of all ships by name, so that the order of the files doesn't change the order of the masters. One that can't be opened is
        // reported with the ship that needs it.
        foreach (var plugin in Used(files))
            try { game.TryOpen(plugin); }
            catch (InvalidDataException) { }
        var found = files.Select(f => f.Problems.ToList()).ToList();
        parts = files.Select((f, i) => f.Model == null ? null : ShipParts.Find(f.Model, game, found[i])).ToList();
        categories = new ShipCategories(game);   // reads every plugin that the parts opened
        for (var i = 0; i < files.Count; i++) parts[i]?.FlightCheck(categories);

        var ids = files.Select(f => f.EditorId(prefix)).ToList();
        for (var i = 0; i < files.Count; i++)
        {
            if (files[i].Model is not { } ship) continue;
            if (PluginText.Lost(ship.Name) is { Count: > 0 } lost) found[i].Add(ShipFileReader.Problem(ship.NameLine, "\"name\"", "nameLetters", ship.Name, string.Join(", ", lost)));
            if (ids[i] is not { } id) found[i].Add(ShipFileReader.Problem(ship.NameLine, "\"name\"", "noName", ship.Name));
            else if (ids.FindIndex(o => string.Equals(o, id, StringComparison.OrdinalIgnoreCase)) is var first && first < i)
                found[i].Add(ShipFileReader.Problem(ship.NameLine, "\"name\"", "nameTwice", files[first].NameAmong(files), id));
        }
        return files.Select((f, i) => new ShipFileReport(f, found[i].OrderBy(p => p.Line).ToList())).ToList();
    }

    static IFormListGetter VendorList(GameData game, string vendor)
    {
        IStarfieldModGetter framework;
        try { framework = game.Open(VendorFramework); }
        catch (FileNotFoundException e) { throw new FileNotFoundException($"{e.Message.TrimEnd('.')}. Fix: install Ship Vendor Framework, whose vendors sell the ship", e); }
        var lists = framework.FormLists.Where(l => l.EditorID?.StartsWith(SaleList, StringComparison.OrdinalIgnoreCase) == true).ToList();
        return lists.FirstOrDefault(l => string.Equals(l.EditorID, vendor, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"no vendor of {VendorFramework} sells ships from a list named \"{GameData.Printable(vendor)}\". Fix: give {SaleList} and one of these endings: " +
                string.Join(", ", lists.Select(l => l.EditorID![SaleList.Length..]).Order(StringComparer.Ordinal)));
    }

    /// <summary>Starfield drops a plugin from Plugins.txt when its name ends in an official plugin's name or starts like one.</summary>
    static void CheckPluginName(string name)
    {
        if (!GameData.IsPlainPluginName(name) || !name.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) || name.Contains(' '))
            throw new ArgumentException($"{GameData.Printable(name)}: this is not a plugin name. Fix: write a file name without a folder and without spaces that ends in .esm, such as MyShip.esm");
        var stem = Path.GetFileNameWithoutExtension(name);
        if (stem.StartsWith(QuestFileRules.BlueprintStart, StringComparison.OrdinalIgnoreCase) || QuestFileReader.OfficialName(stem) != null)
            throw new ArgumentException($"{GameData.Printable(name)}: the game takes this for an official plugin and won't load it. Fix: pick a name that doesn't end in an official plugin's name or start with BlueprintShips-");
    }

    // ---- the command ----

    const string Usage = "Usage: check <ship file>... <Data folder>   lists every mistake with its line and its fix; " +
        "build <ship file>... <Data folder> <output folder> --plugin <name.esm> --prefix <start of every EditorID>   makes one plugin that sells the ships. " +
        "build also takes --vendor <Ship Vendor Framework list, SVF_ShipVendorList_...>, --author <name>, --description <text> and --forget-removed";

    /// <summary>The command of a mod's Builder project; args are the program's own. Returns the exit code: 0 done (warnings don't count),
    /// 1 a ship file has mistakes or the plugin failed the gap check, 2 wrong use, or a file, a folder or a record that can't be read or written. A ship file path that isn't full is looked up
    /// from the current folder, then in the folders above the program.</summary>
    public static int Run(string[] args)
    {
        var command = args.FirstOrDefault();
        if (command is not ("check" or "build"))
            return Refuse(command == null ? $"say what to do. {Usage}" : $"there is no command \"{GameData.Printable(command)}\". {Usage}");
        string[] withValue = command == "build" ? ["--plugin", "--prefix", "--vendor", "--author", "--description"] : [];
        string[] alone = command == "build" ? ["--forget-removed"] : [];
        var names = new List<string>();
        var options = new Dictionary<string, string>();
        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal)) names.Add(arg);
            else if (!withValue.Contains(arg) && !alone.Contains(arg)) return Refuse($"\"{command}\" has no option {GameData.Printable(arg)}. {Usage}");
            else if (withValue.Contains(arg) && (i + 1 == args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))) return Refuse($"{arg} needs a value after it. {Usage}");
            else if (!options.TryAdd(arg, withValue.Contains(arg) ? args[++i] : "")) return Refuse($"{arg} is there twice. {Usage}");
        }
        var folders = command == "check" ? 1 : 2;   // what follows the ship files
        if (names.Count <= folders)
            return Refuse($"\"{command}\" needs one or more ship files{(command == "check" ? " and the Data folder" : ", the Data folder and an output folder")}, " +
                $"not {QuestFile.Count(names.Count, "name")} {QuestFile.Spaces}. {Usage}");
        if (command == "build" && !(options.ContainsKey("--plugin") && options.ContainsKey("--prefix"))) return Refuse($"\"build\" needs --plugin and --prefix. {Usage}");

        // Mutagen, the ID lock and the writer throw plain exceptions for a file that contradicts itself.
        try
        {
            var paths = new List<string>();
            foreach (var name in names[..^folders])
                if (QuestFile.Find(name) is not { } path) return Refuse($"there is no file {GameData.Printable(Path.GetFullPath(name))}. Fix: check the name {QuestFile.Spaces}");
                else if (paths.Contains(path, StringComparer.OrdinalIgnoreCase)) return Refuse($"{GameData.Printable(path)} is there twice. Fix: give each ship file once");
                else paths.Add(path);
            var files = paths.Select(Load).ToList();
            return command == "check" ? RunCheck(files, names[^1]) : RunBuild(files, names[^2], names[^1], options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException || e.GetType() == typeof(Exception))
        {
            return Refuse(GameData.Printable(e.Message));
        }
    }

    static int Refuse(string why)
    {
        Console.Error.WriteLine($"BuildKit: {why}");
        return 2;
    }

    static int RunCheck(List<ShipFile> files, string dataDir)
    {
        using var game = new GameData(dataDir);
        var mistakes = Print(Check(files, game), out var counts);
        Console.WriteLine($"{(mistakes == 0 ? "OK" : "FAILED")}: {QuestFile.Count(files.Count, "ship")}, {counts}. {LookedUp(files)}");
        return mistakes == 0 ? 0 : 1;
    }

    static string LookedUp(List<ShipFile> files) => files.All(f => f.Ok) ? "The game's records were looked up." : "The game's records are looked up when a file has no other mistakes.";

    static int RunBuild(List<ShipFile> files, string dataDir, string outDir, Dictionary<string, string> options)
    {
        static string Folder(string path) => Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        if (Folder(outDir).StartsWith(Folder(dataDir), StringComparison.OrdinalIgnoreCase))
            return Refuse("the output folder is the game's Data folder or in it, and a build writes no plugin there. Fix: give another folder, and install the plugin with your mod manager");
        using var game = new GameData(dataDir);
        var plugin = new ShipPluginOptions(options["--plugin"], options["--prefix"])
        {
            Vendor = options.GetValueOrDefault("--vendor", ShipPluginOptions.DefaultVendor),
            Description = options.GetValueOrDefault("--description"),
            ForgetRemoved = options.ContainsKey("--forget-removed"),
        };
        if (options.TryGetValue("--author", out var author)) plugin = plugin with { Author = author };
        CheckPluginName(plugin.Plugin);   // before the name becomes a path
        using var ids = new IdLockGuard(LockPath(files, plugin.Plugin), Path.Combine(outDir, plugin.Plugin));
        var built = Build(files, game, plugin);
        if (Print(built.Reports, out var counts) > 0)
        {
            Console.WriteLine($"FAILED: {counts}, so nothing was written. {LookedUp(files)}");
            return 1;
        }
        string path;
        try { path = PluginWriter.Write(built.Mod!, outDir, game); }
        catch (Exception e) when (e.GetType() == typeof(Exception))   // how Write reports a failed gap check
        {
            Console.Error.WriteLine($"BuildKit: {GameData.Printable(e.Message)}");
            Console.WriteLine($"FAILED: {counts}, but the plugin did not pass the gap check, so it wasn't written.");
            return 1;
        }
        catch (RecordException e) { return Refuse(QuestFile.CantWrite(e)); }
        ids.Written = true;
        List<string> masters = [];
        PluginWriter.WhenFree(() => masters = GameData.HeaderMasters(path));
        Console.WriteLine($"Plugin: {GameData.Printable(Path.GetFullPath(path))}, which needs {string.Join(", ", masters)}");
        Console.WriteLine($"FormIDs: {GameData.Printable(built.LockPath!)}{(built.NewLock ? ", a new file: there was none beside the ship files" : "")}. Keep this file: the next build needs it.");
        Console.WriteLine($"OK: {QuestFile.Count(files.Count, "ship")}, {counts}.");
        return 0;
    }

    /// <summary>Prints the problems; returns how many are mistakes.</summary>
    static int Print(IReadOnlyList<ShipFileReport> reports, out string counts)
    {
        foreach (var (file, problems) in reports)
            foreach (var p in problems) Console.WriteLine(Describe(p, file.NameAmong(reports.Select(r => r.File))));
        var warnings = reports.Sum(r => r.Problems.Count(p => p.IsWarning));
        var mistakes = reports.Sum(r => r.Problems.Count) - warnings;
        counts = $"{QuestFile.Count(mistakes, "mistake")}, {QuestFile.Count(warnings, "warning")}";
        return mistakes;
    }
}

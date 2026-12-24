// A quest file (<Mod>.quest.json): a plain description of a quest that BuildKit checks
// (README.md, "Quest files"). A mod's Builder\Program.cs is one line:
//   return BuildKit.QuestFile.Run(args);
using System.Diagnostics;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

/// <summary>One thing wrong with a quest file, or a warning that doesn't stop a build. Line counts from 1.</summary>
public sealed record QuestFileProblem(int Line, bool IsWarning, string Message);

/// <summary>A Papyrus source the quest needs. Path is where it goes under the script source folder.</summary>
public sealed record QuestFileSource(string Path, string Text);

/// <summary>What <see cref="QuestFile.Build"/> made: the plugin, or null when the file has mistakes; the Papyrus sources to
/// compile for it; and every mistake and warning, sorted by line.</summary>
public sealed record QuestFileBuild(StarfieldMod? Mod, IReadOnlyList<QuestFileSource> Scripts, IReadOnlyList<QuestFileProblem> Problems);

public sealed class QuestFile
{
    /// <summary>The file, as it was given.</summary>
    public string FilePath { get; }

    /// <summary>Every mistake and warning in the file, sorted by line.</summary>
    public IReadOnlyList<QuestFileProblem> Problems { get; }

    /// <summary>The file can be built: it has no mistakes (it may have warnings).</summary>
    public bool Ok => Model != null;

    /// <summary>What the file says; null when it has mistakes.</summary>
    internal QuestFileModel? Model { get; }

    QuestFile(string path, List<QuestFileProblem> problems, QuestFileModel? model) => (FilePath, Problems, Model) = (path, problems, model);

    /// <summary>Reads and checks a quest file without looking at the game's records. Mistakes in the file don't throw: they are in
    /// <see cref="Problems"/>. A file that is missing or can't be opened throws, as <see cref="File.ReadAllBytes"/> does.</summary>
    public static QuestFile Load(string path)
    {
        var (problems, model) = QuestFileReader.Read(File.ReadAllBytes(path));
        return new(path, problems, model);
    }

    /// <summary>Makes the plugin's records from the file, looking up the game's records in <paramref name="game"/> (the file's
    /// masters are opened there), and keeps their FormIDs in <c>ids.lock.json</c> beside the quest file. Write the result with
    /// <see cref="PluginWriter.Write"/>. A mistake doesn't throw and leaves the ID lock as it was. forgetRemoved = give up the
    /// FormIDs of entries that were deleted from the file, and no record gets them again; otherwise they are a mistake, because a
    /// save or another plugin may use them.</summary>
    /// <exception cref="InvalidDataException">The ID lock file, a plugin or a record can't be read.</exception>
    public QuestFileBuild Build(GameData game, bool forgetRemoved = false) => QuestFileBuilder.Build(this, game, write: true, forgetRemoved);

    /// <summary>A problem as the command prints it: <c>MyMod.quest.json(41): stage 40, "killed": ...</c></summary>
    public string Describe(QuestFileProblem problem) =>
        $"{GameData.Printable(Path.GetFileName(FilePath))}({problem.Line}): {(problem.IsWarning ? "WARNING: " : "")}{problem.Message}";

    const string Usage = "Usage: build <quest file> <Data folder> <output folder> <script source folder> [--forget-removed]   makes the plugin " +
        "and its Papyrus sources; check <quest file> [<Data folder>]   lists every mistake with its line and its fix, and with the game's Data " +
        "folder looks up the game's records too; page [<folder>]   writes a web page that helps you write a quest file, and opens it";

    /// <summary>The guided page's name: of the file the command writes, and of the resource inside BuildKit.</summary>
    internal const string PageName = "quest-file.html";

    /// <summary>In every page BuildKit wrote, so that a file of the modder's own is never written over.</summary>
    const string PageMarker = "BuildKit quest file page.";

    /// <summary>What both commands add when the names don't fit.</summary>
    internal const string Spaces = "(a path with spaces needs quotes around it)";

    /// <summary>Tests replace it, so that they open no browser.</summary>
    internal static Action<string> OpenInBrowser = path => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    /// <summary>The command of a mod's Builder project; args are the program's own. Returns the exit code: 0 done (warnings don't
    /// count), 1 the quest file has mistakes or the plugin failed the gap check, 2 wrong use, or a file, a folder or a record that can't be read or
    /// written, 3 the plugin is written and a Papyrus source is new or changed, so compile and build again. A quest file path that isn't
    /// full is looked up from the current folder, then in the folders above the program.</summary>
    public static int Run(string[] args)
    {
        const string forget = "--forget-removed";
        var command = args.FirstOrDefault();
        var names = args.Skip(1).ToList();
        var forgetRemoved = command == "build" && names.RemoveAll(a => a == forget) > 0;
        switch (command)
        {
            case null: return Refuse($"say what to do. {Usage}");
            case "build" or "check" or "page": break;
            default: return Refuse($"there is no command \"{GameData.Printable(command)}\". {Usage}");
        }
        if (names.FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal)) is { } option)
            return Refuse($"\"{command}\" has no option {GameData.Printable(option)}. {Usage}");
        if (command == "page")
            return names.Count > 1 ? Refuse($"\"page\" takes one folder, not {names.Count} names {Spaces}. {Usage}") : WritePage(names.ElementAtOrDefault(0) ?? ".");
        if (command == "check" && names.Count == 0) return Refuse($"\"check\" needs a quest file. {Usage}");
        if (command == "check" && names.Count > 2)
            return Refuse($"\"check\" takes a quest file and a Data folder, not {names.Count} names {Spaces}. {Usage}");
        if (command == "build" && names.Count != 4)
            return Refuse($"\"build\" takes a quest file, a Data folder, an output folder and a script source folder, not {Count(names.Count, "name")} {Spaces}. {Usage}");

        var path = Find(names[0]);
        var shown = GameData.Printable(path ?? names[0]);
        if (path == null)
            return Refuse($"there is no file {shown}" + (Path.IsPathFullyQualified(names[0]) ? "" : $" in {GameData.Printable(Directory.GetCurrentDirectory())} or above the program") +
                ". Fix: check the name, or give the full path");
        QuestFile file;
        try { file = Load(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Refuse($"{shown} can't be read: {GameData.Printable(e.Message)}");
        }

        if (command == "check") return CheckFile(file, shown, names.ElementAtOrDefault(1));
        Console.WriteLine($"Building {shown}");
        return BuildPlugin(file, names[1], names[2], names[3], forgetRemoved);
    }

    static int Refuse(string why)
    {
        Console.Error.WriteLine($"BuildKit: {why}");
        return 2;
    }

    static int WritePage(string folder)
    {
        var path = Path.GetFullPath(Path.Combine(folder, PageName));
        var shown = GameData.Printable(path);
        if (!Directory.Exists(folder)) return Refuse($"there is no folder {GameData.Printable(Path.GetFullPath(folder))}. Fix: check the name, or make the folder first");
        try
        {
            if (File.Exists(path) && !File.ReadAllText(path).Contains(PageMarker, StringComparison.Ordinal))
                return Refuse($"{shown} is not a page BuildKit made, and this would write over it. Fix: move or rename that file, or give another folder");
            using var page = typeof(QuestFile).Assembly.GetManifestResourceStream(PageName)!;
            using var file = File.Create(path);
            page.CopyTo(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Refuse(GameData.Printable(e.Message)); }
        Console.WriteLine($"Page: {shown}");
        try { OpenInBrowser(path); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or PlatformNotSupportedException)
        {
            Console.WriteLine($"OK: the page is written, but it could not be opened ({GameData.Printable(e.Message)}). Open it in your browser yourself.");
            return 0;
        }
        Console.WriteLine("OK: the page is written and opened in your browser.");
        return 0;
    }

    static int CheckFile(QuestFile file, string shown, string? dataDir)
    {
        Console.WriteLine($"Checking {shown}");
        var problems = file.Problems;
        var looked = "The game's records were not looked up.";
        if (dataDir != null && !file.Ok) looked = LookedUpLater;
        else if (dataDir != null)
        {
            try
            {
                using var game = new GameData(dataDir);
                problems = QuestFileBuilder.Build(file, game, write: false, forgetRemoved: false).Problems;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { return Refuse(GameData.Printable(e.Message)); }
            looked = "The game's records were looked up.";
        }
        var mistakes = file.Print(problems, out var counts);
        Console.WriteLine($"{(mistakes == 0 ? "OK" : "FAILED")}: {counts}. {looked}");
        return mistakes == 0 ? 0 : 1;
    }

    const string LookedUpLater = "The game's records are looked up when the file has no other mistakes.";

    static int BuildPlugin(QuestFile file, string dataDir, string outDir, string scriptDir, bool forgetRemoved)
    {
        try
        {
            using var game = new GameData(dataDir);
            using var ids = new IdLockGuard(QuestFileBuilder.LockPath(file), Path.Combine(outDir, file.Model?.Plugin ?? ""));
            var built = file.Build(game, forgetRemoved);
            file.Print(built.Problems, out var counts);
            if (built.Mod == null)
            {
                Console.WriteLine($"FAILED: {counts}, so nothing was written.{(file.Ok ? "" : " " + LookedUpLater)}");
                return 1;
            }
            CheckSources(built.Scripts, scriptDir);
            string plugin;
            try { plugin = PluginWriter.Write(built.Mod, outDir, game); }
            catch (Exception e) when (e.GetType() == typeof(Exception))   // how Write reports a failed gap check
            {
                Console.Error.WriteLine($"BuildKit: {GameData.Printable(e.Message)}");
                Console.WriteLine($"FAILED: {counts}, but the plugin did not pass the gap check, so it wasn't written.");
                return 1;
            }
            catch (RecordException e) { return Refuse(CantWrite(e)); }
            ids.Written = true;
            int changed;
            try { changed = file.WriteSources(built.Scripts, scriptDir); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Refuse($"{GameData.Printable(Path.GetFullPath(plugin))} is written, but not all of its scripts: {GameData.Printable(e.Message.TrimEnd('.'))}. Fix: make the script source folder writable and build again");
            }
            Console.WriteLine($"Plugin: {GameData.Printable(Path.GetFullPath(plugin))}");
            if (changed == 0)
            {
                Console.WriteLine($"OK: {counts}. The scripts are the same as before.");
                return 0;
            }
            Console.WriteLine($"BUILD AGAIN: {counts}, and the plugin is written, but {Count(changed, "script")} changed. Fix: compile the scripts and build again.");
            return 3;
        }
        // The ID lock throws a plain Exception for a lock file that contradicts itself.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException || e.GetType() == typeof(Exception))
        {
            return Refuse(GameData.Printable(e.Message));
        }
    }

    /// <summary>A record that Mutagen can't read or write, for messages.</summary>
    internal static string Named(RecordException e) => e.FormKey is { } key ? $"{key} \"{GameData.Printable(e.EditorID ?? "")}\"" : "one without a known FormID";

    /// <summary>Runs what reads the game's records, for both commands. For a record that it can't read, Mutagen throws an exception of its own.</summary>
    internal static T Reading<T>(string instead, Func<T> read)
    {
        try { return read(); }
        catch (RecordException e)
        {
            var plugin = e.FormKey?.ModKey.FileName.String ?? "one of the plugins";
            throw new InvalidDataException($"{plugin} has a record that Mutagen, the library BuildKit reads plugins with, can't read: {Named(e)} " +
                $"({GameData.Printable(e.Message.TrimEnd('.'))}). Fix: update BuildKit and the mod that the record is from, or {instead}", e);
        }
    }

    /// <summary>What both commands say for a record that Mutagen can't write.</summary>
    internal static string CantWrite(RecordException e) =>
        $"Mutagen, the library BuildKit writes plugins with, can't write {(e.FormKey != null ? $"the record {Named(e)}" : "the plugin's header (author, description) or a record")}: " +
        $"{GameData.Printable(e.Message.TrimEnd('.'))}. Fix: when this says overflow, a text or a list there is too long for a plugin; make it shorter";

    /// <summary>Prints the problems; returns how many are mistakes.</summary>
    int Print(IReadOnlyList<QuestFileProblem> problems, out string counts)
    {
        foreach (var problem in problems) Console.WriteLine(Describe(problem));
        var warnings = problems.Count(p => p.IsWarning);
        var mistakes = problems.Count - warnings;
        counts = $"{Count(mistakes, "mistake")}, {Count(warnings, "warning")}";
        return mistakes;
    }

    /// <summary>Stops before anything is written when a source would go over a file BuildKit didn't make.</summary>
    static void CheckSources(IReadOnlyList<QuestFileSource> sources, string scriptDir)
    {
        foreach (var path in sources.Select(s => Path.GetFullPath(Path.Combine(scriptDir, s.Path))).Where(File.Exists))
            if (!IsMade(path))
                throw new IOException($"{path} is not a script BuildKit made, and the build would write over it. Fix: move or rename that script");
    }

    static bool IsMade(string path) => File.ReadAllText(path).Contains(QuestFileScripts.Marker, StringComparison.Ordinal);

    /// <summary>Writes the sources that are new or changed, and deletes one of this quest that is no longer needed (it would not
    /// compile against the new quest script). Returns how many changed. Line endings alone are no change: git may turn them.</summary>
    int WriteSources(IReadOnlyList<QuestFileSource> sources, string scriptDir)
    {
        var changed = 0;
        foreach (var source in sources)
        {
            var path = Path.GetFullPath(Path.Combine(scriptDir, source.Path));
            var there = File.Exists(path);
            if (there && File.ReadAllText(path).ReplaceLineEndings("\n") == source.Text.ReplaceLineEndings("\n")) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, source.Text);
            Console.WriteLine($"Script {(there ? "changed" : "new")}: {GameData.Printable(path)}");
            changed++;
        }
        foreach (var old in QuestFileScripts.PossiblePaths(Model!).Where(p => sources.All(s => s.Path != p)))
        {
            var path = Path.GetFullPath(Path.Combine(scriptDir, old));
            if (!File.Exists(path) || !IsMade(path)) continue;
            File.Delete(path);
            Console.WriteLine($"Script deleted, the quest no longer needs it: {GameData.Printable(path)}");
            changed++;
        }
        return changed;
    }

    internal static string Count(int n, string what) => $"{n} {(n == 1 ? what : what.EndsWith('y') ? what[..^1] + "ies" : what + "s")}";

    /// <summary>The file, or null: a full path as it is, any other from the current folder and then from each folder above the
    /// program (dotnet run may start the program anywhere, and the quest file is in the mod's folder above Builder).</summary>
    internal static string? Find(string path)
    {
        if (File.Exists(path)) return Path.GetFullPath(path);
        if (Path.IsPathFullyQualified(path)) return null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Path.Combine(dir.FullName, path) is var there && File.Exists(there)) return Path.GetFullPath(there);
        return null;
    }
}

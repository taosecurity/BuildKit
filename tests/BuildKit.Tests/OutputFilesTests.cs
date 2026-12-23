// What PluginWriter.Write leaves in the output folder: a finished build's files, or, when it stops, the ones from before.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;
using Xunit.Abstractions;

namespace BuildKit.Tests;

[Collection("GapCheckEnv")]   // these tests redirect Console.Error, as the gap check's do
public class OutputFilesTests(ITestOutputHelper output)
{
    static StarfieldMod NewMod(bool localized, string text = "First")
    {
        var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "output files");
        mod.UsingLocalization = localized;
        mod.MiscItems.AddNew("OUT_Item").Name = Localized.For(mod, text);
        return mod;
    }

    static string Write(TempDir t, StarfieldMod mod, WriteOptions? options = null)
    {
        using var game = new GameData(t.Sub("Data"));
        return PluginWriter.Write(mod, Path.Combine(t.Path, "out"), game, options ?? Fixtures.NoGapCheck);
    }

    /// Every file and folder under the output folder, with each file's bytes.
    static SortedDictionary<string, string> Files(TempDir t)
    {
        var dir = Path.Combine(t.Path, "out");
        return new(Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories).ToDictionary(
            f => Path.GetRelativePath(dir, f), f => Directory.Exists(f) ? "folder" : Convert.ToHexString(File.ReadAllBytes(f))), StringComparer.Ordinal);
    }

    static (T Error, string Text) Stopped<T>(Action write) where T : Exception
    {
        var (err, old) = (new StringWriter(), Console.Error);
        Console.SetError(err);
        try { return (Assert.Throws<T>(write), err.ToString()); }
        finally { Console.SetError(old); }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void AnEmptyOutputFolderIsNamed(string folder)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var stopped = Assert.Throws<ArgumentException>(() => PluginWriter.Write(NewMod(false), folder, game, Fixtures.NoGapCheck));
        Assert.StartsWith("the output folder is empty, so Out.esm wasn't written; give PluginWriter.Write the folder to write it to", stopped.Message);
    }

    bool OnWindows(string what)
    {
        if (!OperatingSystem.IsWindows()) output.WriteLine($"{what}: skipped (Windows only: elsewhere an open file can be replaced)");
        return OperatingSystem.IsWindows();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACopyProofThatStopsTheBuildKeepsTheLastGoodPlugin(bool builtBefore)
    {
        using var t = new TempDir();
        var data = t.Sub("Data");
        Fixtures.WriteBase(data);
        Fixtures.WriteLight(data);
        void Build(float value, bool declare)
        {
            using var game = new GameData(data);
            var shared = game.Open("Base.esm").Globals.First(g => g.EditorID == "Shared").FormKey;
            var mod = Plugin.New("Out.esm", PluginStyle.Full, "test", "output files");
            var plan = RecordCopy.Override(mod, game, Path.Combine(data, "Light.esm"), [new CopyRecord(shared, "GLOB", "Shared")]);
            ((Global)mod.Globals.Single()).Data = value;
            if (declare) plan.Declare(shared, "FLTV");
            PluginWriter.Write(mod, Path.Combine(t.Path, "out"), game, Fixtures.NoGapCheck);
        }
        t.Sub("out");
        if (builtBefore) Build(5, declare: true);
        var before = Files(t);
        var (e, text) = Stopped<InvalidOperationException>(() => Build(7, declare: false));
        Assert.Contains("FLTV #1 differs", e.Message);
        Assert.Equal(before, Files(t));
        Assert.Equal(builtBefore ? 1 : 0, before.Count);
        Assert.Contains($"{Path.Combine(t.Path, "out", "Out.esm")} wasn't written", text);
        Assert.Equal(builtBefore, text.Contains("the one there is from an earlier build"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedGapCheckKeepsTheLastGoodPluginAndItsStringFiles(bool localized)
    {
        using var t = new TempDir();
        Write(t, NewMod(localized));
        var before = Files(t);
        Assert.Equal(localized ? 2 + 3 * Localized.Languages.Length : 1, before.Count);   // the plugin, Strings, 3 tables a language
        var stub = GapCheckTests.Stub(t.Sub("stub"), 1);
        var (e, _) = Stopped<Exception>(() => Write(t, NewMod(localized, "Second"), new WriteOptions { GapCheckExe = stub }));
        Assert.Contains($"{Path.Combine(t.Path, "out", "Out.esm")} wasn't written", e.Message);
        Assert.Equal(before, Files(t));
        // A good build then replaces them all, and leaves nothing else.
        Write(t, NewMod(localized, "Second"));
        Assert.Equal(before.Keys, Files(t).Keys);
        Assert.NotEqual(before, Files(t));
    }

    [Theory]
    [InlineData(false, "Out.esm")]
    [InlineData(true, "Out.esm")]
    [InlineData(true, "Strings/Out_en.STRINGS")]
    public void AFileAnotherProgramHoldsOpenIsNamedAndAllFilesStay(bool localized, string held)
    {
        if (!OnWindows(held)) return;
        using var t = new TempDir();
        Write(t, NewMod(localized));
        var before = Files(t);
        var path = Path.GetFullPath(Path.Combine(t.Path, "out", held));
        IOException e;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            (e, _) = Stopped<IOException>(() => Write(t, NewMod(localized, "Second")));
        Assert.Contains($"{path} couldn't be replaced", e.Message);
        Assert.Contains("close that program and build again", e.Message);
        Assert.Equal(before, Files(t));
    }

    // Source control can make files read-only. The build stops there, names the file and leaves nothing behind.
    [Theory]
    [InlineData("Out.esm")]
    [InlineData("Strings/Out_en.STRINGS")]
    [InlineData("Strings/Out_en.DLSTRINGS")]   // the first that is moved into place
    public void AReadOnlyFileIsNamedAndAllFilesStay(string file)
    {
        if (!OnWindows(file)) return;
        using var t = new TempDir();
        Write(t, NewMod(true));
        var before = Files(t);
        var path = Path.GetFullPath(Path.Combine(t.Path, "out", file));
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var (e, text) = Stopped<IOException>(() => Write(t, NewMod(true, "Second")));
            Assert.Contains($"{path} couldn't be replaced", e.Message);
            Assert.Contains("If it is read-only, make it writable", e.Message);
            Assert.DoesNotContain("couldn't be deleted", text);
            Assert.Equal(before, Files(t));
        }
        finally
        {
            foreach (var f in Directory.EnumerateFiles(t.Path, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        }
    }

    // The same on every system: the plugin comes last, and a folder has its name, so the string files must go back.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StringFilesGoBackWhenThePluginCantBeReplaced(bool builtBefore)
    {
        using var t = new TempDir();
        var plugin = Path.Combine(t.Sub("out"), "Out.esm");
        t.Sub(Path.Combine("out", "Strings"));
        if (builtBefore) { Write(t, NewMod(true)); File.Delete(plugin); }
        Directory.CreateDirectory(plugin);
        var before = Files(t);
        var (e, _) = Stopped<IOException>(() => Write(t, NewMod(true, "Second")));
        Assert.Contains($"{plugin} couldn't be replaced", e.Message);
        Assert.Equal(before, Files(t));
    }

    // A virus scanner or an indexer holds a file for a moment: the build waits for it.
    [Fact]
    public async Task AFileHeldForAMomentDoesntStopTheBuild()
    {
        if (!OnWindows("a held plugin")) return;
        using var t = new TempDir();
        var path = Write(t, NewMod(false));
        var before = Files(t);
        var hold = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = Task.Run(async () => { await Task.Delay(400); hold.Dispose(); });
        Write(t, NewMod(false, "Second"));
        await release;
        Assert.NotEqual(before, Files(t));
    }

    // The same for the file just written, which Write opens again. A second thread opens each new one as soon as it can,
    // so not every build meets it: 0.10.1 failed about one build in ten.
    [Fact]
    public void ANewFileOpenedByAScannerDoesntStopTheBuild()
    {
        using var t = new TempDir();
        var (stop, seen) = (false, 0);
        t.Sub("out");
        var scanner = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
                try
                {
                    foreach (var f in Directory.EnumerateFiles(Path.Combine(t.Path, "out"), "Out.esm", SearchOption.AllDirectories))
                        using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) seen++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        });
        scanner.Start();
        try { for (var i = 0; i < 60; i++) Write(t, NewMod(false, $"Build {i}")); }
        finally { Volatile.Write(ref stop, true); scanner.Join(); }
        output.WriteLine($"the scanner opened a file {seen} times");
        Assert.True(seen > 0);
    }
}

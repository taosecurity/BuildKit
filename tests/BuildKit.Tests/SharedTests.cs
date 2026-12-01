// The PMT shared test sets (bad inputs that every PMT tool is checked against), run against GameData, IdLock and the plugin writer.
// The case files are copied byte for byte into tests\shared; ADOPTION.json there says which sets and cases apply.
// A case that is a known limit or can't arise in a library is skipped and the test prints why.
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;
using Xunit.Abstractions;

namespace BuildKit.Tests;

static class Shared
{
    public static string Dir => Path.Combine(AppContext.BaseDirectory, "shared");

    public static JsonElement Load(params string[] parts) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine([Dir, .. parts]))).RootElement.Clone();

    static JsonElement Adoption => Load("ADOPTION.json");

    /// <summary>The reason a case is left out: its known limit or its not-applicable line, else null.</summary>
    public static string? SkipReason(string id)
    {
        foreach (var section in new[] { "known_limits", "not_applicable" })
            if (Adoption.TryGetProperty(section, out var s) && s.TryGetProperty(id, out var why))
                return $"{section}: {why.GetString()}";
        return null;
    }

    public static IEnumerable<object[]> Ids(string file, string array, string key = "id") =>
        Load(file).GetProperty(array).EnumerateArray().Select(c => new object[] { c.GetProperty(key).GetString()! });

    public static IEnumerable<object[]> OutPathIds() => Ids("out-paths.json", "cases");
    public static IEnumerable<object[]> InputIds() => Ids(Path.Combine("damaged-inputs", "manifest.json"), "files", "file");
    public static IEnumerable<object[]> PluginIds() => Ids(Path.Combine("damaged-plugins", "manifest.json"), "files", "file");
    public static IEnumerable<object[]> LookupIds() => Ids("paths-and-programs.json", "lookup");
    public static IEnumerable<object[]> SpellingIds() => Ids("paths-and-programs.json", "spellings");
    public static IEnumerable<object[]> OtherPathIds() =>
        Ids("paths-and-programs.json", "case_twins").Concat(Ids("paths-and-programs.json", "policy"));

    public static JsonElement Case(string file, string array, string key, string id) =>
        Load(file).GetProperty(array).EnumerateArray().First(c => c.GetProperty(key).GetString() == id);

    /// <summary>Runs work with a time limit, so a hang fails the case instead of the whole run.</summary>
    public static T Limited<T>(Func<T> work, int seconds = 10)
    {
        var task = Task.Run(work);
        if (!task.Wait(TimeSpan.FromSeconds(seconds))) throw new TimeoutException($"still running after {seconds} s");
        return task.Result;
    }

    public static bool HasRawControl(string s) => s.Any(c => (char.IsControl(c) && c != ' ')
        || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format);

    /// <summary>A small plugin to write or lock.</summary>
    public static StarfieldMod SmallMod(string name = "SharedOut.esm")
    {
        var mod = Plugin.New(name, PluginStyle.Full, "test", "shared test");
        mod.Globals.AddNew("SharedGlobal");
        return mod;
    }

    public static bool MakeHardLink(string link, string target)
    {
        var psi = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", $"/c mklink /H \"{link}\" \"{target}\"")
            : new ProcessStartInfo("ln", $"\"{target}\" \"{link}\"");
        psi.RedirectStandardOutput = psi.RedirectStandardError = true;
        psi.CreateNoWindow = true;
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        return p.ExitCode == 0 && File.Exists(link);
    }
}

/// Set 2: damaged input files. The one file BuildKit reads is the ID lock file (a JSON object of EditorID to hex ID).
public class SharedDamagedInputTests(ITestOutputHelper output)
{
    [Theory]
    [MemberData(nameof(Shared.InputIds), MemberType = typeof(Shared))]
    public void DamagedFile(string file)
    {
        if (Shared.SkipReason(file) is { } why) { output.WriteLine($"{file}: skipped ({why})"); return; }
        var c = Shared.Case(Path.Combine("damaged-inputs", "manifest.json"), "files", "file", file);
        var answer = c.GetProperty("answer").GetString()!;
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.json");
        File.Copy(Path.Combine(Shared.Dir, "damaged-inputs", file), lockPath);
        var before = File.ReadAllBytes(lockPath);
        Exception? error = null;
        try { Shared.Limited(() => IdLock.Apply(Shared.SmallMod(), lockPath)); }
        catch (Exception e) { error = e is AggregateException { InnerException: { } i } ? i : e; }
        if (answer == "refuse")
        {
            Assert.NotNull(error);
            AssertPlainRefusal(error!, lockPath);
            Assert.Equal(before, File.ReadAllBytes(lockPath));   // a refused file is left as it was
        }
        else if (error != null) AssertPlainRefusal(error, lockPath);
    }

    static void AssertPlainRefusal(Exception e, string lockPath)
    {
        Assert.IsNotType<NullReferenceException>(e);
        Assert.IsNotType<InvalidCastException>(e);
        Assert.IsNotType<TimeoutException>(e);
        Assert.IsNotType<InsufficientExecutionStackException>(e);
        Assert.Contains(Path.GetFileName(lockPath), e.Message);
        Assert.False(Shared.HasRawControl(e.Message));
    }

    [Fact]
    public void MutationsOfAValidLockFile()
    {
        if (Shared.SkipReason("mutations") is { } why) { output.WriteLine($"mutations: skipped ({why})"); return; }
        using var t = new TempDir();
        var good = Path.Combine(t.Path, "good.json");
        IdLock.Apply(Shared.SmallMod(), good);
        var sample = JsonNode.Parse(File.ReadAllText(good))!.AsObject();
        Assert.NotEmpty(sample);
        var key = sample.First().Key;
        foreach (var (id, make) in new (string, Func<JsonObject, JsonObject>)[]
        {
            ("m-null-value", o => { o[key] = null; return o; }),
            ("m-empty-object", o => { o[key] = new JsonObject(); return o; }),
            ("m-wrong-type-string", o => { o[key] = "12"; return o; }),
            ("m-drop-key", o => { o.Remove(key); return o; }),
        })
        {
            if (Shared.SkipReason(id) is { } w) { output.WriteLine($"{id}: skipped ({w})"); continue; }
            var path = Path.Combine(t.Path, id + ".json");
            File.WriteAllText(path, make(JsonNode.Parse(sample.ToJsonString())!.AsObject()).ToJsonString());
            Exception? error = null;
            try { Shared.Limited(() => IdLock.Apply(Shared.SmallMod(), path)); }
            catch (Exception e) { error = e is AggregateException { InnerException: { } i } ? i : e; }
            if (id == "m-drop-key") Assert.Null(error);   // the dropped record gets a new ID
            else AssertPlainRefusal(error ?? throw new Xunit.Sdk.XunitException($"{id} was accepted, not refused"), path);
        }
    }
}

/// Set 3: damaged plugins, given to GameData as a Data folder.
public class SharedDamagedPluginTests(ITestOutputHelper output)
{
    [Theory]
    [MemberData(nameof(Shared.PluginIds), MemberType = typeof(Shared))]
    public void DamagedPlugin(string file)
    {
        if (Shared.SkipReason(file) is { } why) { output.WriteLine($"{file}: skipped ({why})"); return; }
        var c = Shared.Case(Path.Combine("damaged-plugins", "manifest.json"), "files", "file", file);
        var answer = c.GetProperty("answer").GetString()!;
        using var t = new TempDir();
        var data = t.Sub("Data");
        foreach (var f in Directory.GetFiles(Path.Combine(Shared.Dir, "damaged-plugins"), "*.esm")) File.Copy(f, Path.Combine(data, Path.GetFileName(f)));
        var before = Directory.GetFiles(data).ToDictionary(f => f, File.ReadAllBytes);

        Exception? error = null;
        try
        {
            Shared.Limited<object?>(() => { using var game = new GameData(data); game.Open(file); return null; });
        }
        catch (Exception e) { error = e is AggregateException { InnerException: { } i } ? i : e; }

        foreach (var kv in before) Assert.Equal(kv.Value, File.ReadAllBytes(kv.Key));   // nothing changed
        if (answer == "read") Assert.Null(error);
        if (answer is "finding" or "finding_or_refuse") Assert.NotNull(error);
        if (error == null) return;
        Assert.IsNotType<NullReferenceException>(error);
        Assert.IsNotType<TimeoutException>(error);
        Assert.IsNotType<InsufficientExecutionStackException>(error);
        Assert.False(Shared.HasRawControl(error.Message), "the message holds a raw control character");
        // The message names the file, or the master that is the problem.
        var masters = c.TryGetProperty("masters", out var m) && m.ValueKind == JsonValueKind.Array
            ? m.EnumerateArray().Select(x => x.GetString()!).ToList() : [];
        Assert.True(error.Message.Contains(file) || masters.Any(x => error.Message.Contains(GameData.Printable(x))),
            $"the message names neither {file} nor a master: {error.Message}");
    }

    [Theory]
    [MemberData(nameof(Shared.PluginIds), MemberType = typeof(Shared))]
    public void HeaderMastersMatchTheManifest(string file)
    {
        if (Shared.SkipReason(file) is { } why) { output.WriteLine($"{file}: skipped ({why})"); return; }
        var c = Shared.Case(Path.Combine("damaged-plugins", "manifest.json"), "files", "file", file);
        if (c.GetProperty("masters").ValueKind != JsonValueKind.Array) return;   // a header that can't be read
        var expected = c.GetProperty("masters").EnumerateArray().Select(x => x.GetString()!).ToList();
        var path = Path.Combine(Shared.Dir, "damaged-plugins", file);
        if (expected.Any(x => !GameData.IsPlainPluginName(x)))
        {
            Assert.Throws<InvalidDataException>(() => GameData.HeaderMasters(path));
            return;
        }
        Assert.Equal(expected, GameData.HeaderMasters(path));
    }
}

/// Set 1: output paths. Write takes an output folder and names the file itself, so only the cases where the "out"
/// path is an existing file (or a link to one) can arise: such a folder must be refused with the input untouched.
public class SharedOutPathTests(ITestOutputHelper output)
{
    [Theory]
    [MemberData(nameof(Shared.OutPathIds), MemberType = typeof(Shared))]
    public void OutPath(string id)
    {
        if (Shared.SkipReason(id) is { } why) { output.WriteLine($"{id}: skipped ({why})"); return; }
        var c = Shared.Case("out-paths.json", "cases", "id", id);
        var only = c.TryGetProperty("only_if", out var o) ? o.GetString() : null;
        if (only == "windows" && !OperatingSystem.IsWindows()) { output.WriteLine($"{id}: skipped (Windows only)"); return; }
        using var t = new TempDir();
        if (only == "case_insensitive_fs" && !Directory.Exists(t.Path.ToUpperInvariant())) { output.WriteLine($"{id}: skipped (case-sensitive file system)"); return; }
        foreach (var d in Strings(c, "dirs")) Directory.CreateDirectory(Path.Combine(t.Path, d));
        foreach (var f in Strings(c, "files")) File.WriteAllText(Path.Combine(t.Path, f), "input");
        if (c.TryGetProperty("links", out var links))
            foreach (var l in links.EnumerateArray())
            {
                var from = Path.Combine(t.Path, l.GetProperty("from").GetString()!);
                var to = Path.Combine(t.Path, l.GetProperty("to").GetString()!);
                var ok = l.GetProperty("kind").GetString() == "symlink" ? TrySymlink(from, to) : Shared.MakeHardLink(from, to);
                if (!ok) { output.WriteLine($"{id}: skipped (the system refused to make the link)"); return; }
            }
        var outDir = Path.Combine(t.Path, c.GetProperty("out").GetString()!);
        var data = t.Sub("DataFolder");
        using var game = new GameData(data);
        if (c.GetProperty("expect").GetString() == "write")
        {
            var path = PluginWriter.Write(Shared.SmallMod(), outDir, game, new WriteOptions { GapCheck = false });
            Assert.True(File.Exists(path));
            return;
        }
        Assert.ThrowsAny<Exception>(() => PluginWriter.Write(Shared.SmallMod(), outDir, game, new WriteOptions { GapCheck = false }));
        if (c.TryGetProperty("input", out var input))
            Assert.Equal("input", File.ReadAllText(Path.Combine(t.Path, input.GetString()!)));
    }

    static IEnumerable<string> Strings(JsonElement c, string name) =>
        c.TryGetProperty(name, out var a) ? a.EnumerateArray().Select(x => x.GetString()!) : [];

    static bool TrySymlink(string link, string target)
    {
        try { File.CreateSymbolicLink(link, target); return true; }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or PlatformNotSupportedException) { return false; }
    }
}

/// Set 5: program lookup. BuildKit searches PATH for one program, sf-mod-check, so "$PROG" cases ask for that name.
[Collection("GapCheckEnv")]
public class SharedLookupTests(ITestOutputHelper output)
{
    [Theory]
    [MemberData(nameof(Shared.LookupIds), MemberType = typeof(Shared))]
    public void Lookup(string id)
    {
        if (Shared.SkipReason(id) is { } why) { output.WriteLine($"{id}: skipped ({why})"); return; }
        var c = Shared.Case("paths-and-programs.json", "lookup", "id", id);
        using var t = new TempDir();
        var cwd = t.Sub("cwd");
        var prog = OperatingSystem.IsWindows() ? PluginWriter.GapCheckExeName + ".exe" : PluginWriter.GapCheckExeName;
        string Name(string n) => n.Replace("$PROG", prog);
        void Make(string dir, JsonElement files)
        {
            Directory.CreateDirectory(dir);
            foreach (var f in files.EnumerateArray()) File.WriteAllText(Path.Combine(dir, Name(f.GetString()!)), "x");
        }
        if (c.TryGetProperty("cwd_files", out var cf) && cf.ValueKind == JsonValueKind.Array) Make(cwd, cf);
        var entries = new List<string>();
        var dirs = new Dictionary<string, string>();
        foreach (var e in c.GetProperty("path").EnumerateArray())
        {
            if (e.TryGetProperty("entry", out var raw)) { entries.Add(raw.GetString()!); continue; }
            if (e.TryGetProperty("relative", out var rel))
            {
                Make(Path.Combine(cwd, rel.GetString()!), e.GetProperty("files"));
                entries.Add(rel.GetString()!);
                continue;
            }
            var d = Path.Combine(t.Path, e.GetProperty("dir").GetString()!);
            Make(d, e.GetProperty("files"));
            dirs[e.GetProperty("dir").GetString()!] = d;
            entries.Add(e.TryGetProperty("quoted", out var q) && q.GetBoolean() ? $"\"{d}\"" : d);
        }
        var oldPath = Environment.GetEnvironmentVariable("PATH");
        var oldVar = Environment.GetEnvironmentVariable(PluginWriter.GapCheckExeVariable);
        var oldCwd = Directory.GetCurrentDirectory();
        try
        {
            Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator, entries));
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, null);
            Directory.SetCurrentDirectory(cwd);
            var expect = c.GetProperty("expect");
            if (expect.TryGetProperty("given", out var given))
            {
                var path = Path.Combine(dirs[given.GetString()!], prog);
                Assert.Equal(path, PluginWriter.ResolveSfModCheck(path));
                return;
            }
            var found = PluginWriter.ResolveSfModCheck(null);
            var want = expect.GetProperty("found");
            if (want.ValueKind == JsonValueKind.Null) Assert.Null(found);
            else Assert.Equal(Path.Combine(dirs[want.GetString()!], prog), found);
        }
        finally
        {
            Directory.SetCurrentDirectory(oldCwd);
            Environment.SetEnvironmentVariable("PATH", oldPath);
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, oldVar);
        }
    }
}

/// Set 5's spellings, case twins and policy cases: BuildKit only drops a repeated extra folder before the gap check
/// (a repeat it misses is harmless) and reads no paths from files, so ADOPTION.json lists them all as not applicable.
/// These fail when a case has no recorded reason, which keeps the list and the sets in step.
public class SharedAdoptionTests(ITestOutputHelper output)
{
    [Theory]
    [MemberData(nameof(Shared.SpellingIds), MemberType = typeof(Shared))]
    public void Spelling(string id) => output.WriteLine($"{id}: {Shared.SkipReason(id) ?? throw new Xunit.Sdk.XunitException($"{id} has no skip reason in ADOPTION.json")}");

    [Theory]
    [MemberData(nameof(Shared.OtherPathIds), MemberType = typeof(Shared))]
    public void CaseTwinAndPolicy(string id) => output.WriteLine($"{id}: {Shared.SkipReason(id) ?? throw new Xunit.Sdk.XunitException($"{id} has no skip reason in ADOPTION.json")}");

    [Fact]
    public void EveryRecordedSkipNamesARealCase()
    {
        var ids = new HashSet<string>();
        void Add(IEnumerable<object[]> rows) { foreach (var r in rows) ids.Add((string)r[0]); }
        Add(Shared.OutPathIds()); Add(Shared.InputIds()); Add(Shared.PluginIds()); Add(Shared.LookupIds());
        Add(Shared.SpellingIds()); Add(Shared.OtherPathIds());
        foreach (var m in new[] { "m-null-value", "m-empty-object", "m-wrong-type-string", "m-drop-key", "mutations" }) ids.Add(m);
        var adoption = Shared.Load("ADOPTION.json");
        foreach (var section in new[] { "known_limits", "not_applicable" })
            foreach (var p in adoption.GetProperty(section).EnumerateObject())
                Assert.True(ids.Contains(p.Name), $"{section} names {p.Name}, which is not a case");
    }
}

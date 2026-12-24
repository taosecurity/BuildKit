// Writes a plugin the way a Starfield builder should: EFIF/MUID filled on every effect, SNAM on every dialogue topic, ONAM filled like the Creation
// Kit (OverriddenFormsOption.Iterate; Mutagen 0.54.4 and 0.55.0 default to none, and the game then ignores edits of vanilla
// temporary references), master flags from the open masters, masters listed in load order, one-thread writing,
// light and medium plugins' own records in Bethesda's FE/FD FormID form, records copied with RecordCopy put
// back as the donor's bytes with the byte proof, and then (when sf-mod-check is found) the Mutagen gap check on the
// written file. All of that happens in a temporary folder inside the output folder (since 0.10.2): only a finished
// build's files are moved into place, so a build that stops leaves the last good plugin and its string files alone.
using System.Diagnostics;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public sealed class WriteOptions
{
    /// <summary>Master order in the header. Null = the order GameData opened them (Starfield.esm first).</summary>
    public IEnumerable<ModKey>? MasterOrder { get; init; }
    /// <summary>Null = Mutagen's default (the masters the records point to). NoCheck = write the header's
    /// MasterReferences exactly as the builder filled them, for patches that list extra masters only to force their
    /// place in the load order.</summary>
    public MastersListContentOption? MastersListContent { get; init; }
    /// <summary>An explicit master list, in this order. When set, the header's MasterReferences are replaced with
    /// exactly these masters and written as they are (MasterOrder = this list, MastersListContent = NoCheck), even
    /// if no record points into some of them.</summary>
    public IEnumerable<ModKey>? Masters { get; init; }
    /// <summary>Null = Mutagen's default (Iterate: the header's Next Object ID is set past the highest own FormID).
    /// NoCheck = write the Next Object ID the builder (or IdLock) put in the header.</summary>
    public NextFormIDOption? NextFormId { get; init; }
    /// <summary>Iterate = ONAM like the Creation Kit. Change only with a reason written next to it.</summary>
    public OverriddenFormsOption OverriddenForms { get; init; } = OverriddenFormsOption.Iterate;
    /// <summary>Write on one thread so the same build gives the same bytes (string IDs and tables included).</summary>
    public bool Deterministic { get; init; } = true;
    /// <summary>Fill EFIF/MUID on every effect entry before writing (Effects.FixAll; a copied record only when the builder added or changed an effect that has no MUID or no EFIF).</summary>
    public bool FixEffects { get; init; } = true;
    /// <summary>Fill a blank SubtypeName (SNAM) on every dialogue topic from its Subtype before writing
    /// (DialogTopics.FixSubtypeNames).</summary>
    public bool FixDialogSubtypes { get; init; } = true;
    /// <summary>Run `sf-mod-check gap` on the written plugin (the exe named by GapCheckExe, else by the
    /// BUILDKIT_SFMODCHECK variable, else the first sf-mod-check on PATH). If it can't be found, one line on stderr
    /// says so and names the fix; the build still succeeds.</summary>
    public bool GapCheck { get; init; } = true;
    /// <summary>Full path of the sf-mod-check exe, if it isn't on PATH and BUILDKIT_SFMODCHECK isn't set. Blank counts as not set.</summary>
    public string? GapCheckExe { get; init; }
    /// <summary>Extra folder the gap check looks in for masters before the Data folder (for example the build output).
    /// The gap check also gets every GameData extra folder, after this one, so it needs setting only for a folder
    /// GameData wasn't given.</summary>
    public string? GapCheckMastersDir { get; init; }
    /// <summary>Throw when the gap check exits nonzero: 1 = it found an ERROR, any other code = it could not check
    /// (a missing master, or an sf-mod-check older than 0.15.0 with no gap command).</summary>
    public bool FailOnGapErrors { get; init; } = true;
    /// <summary>Write the plugin's own new records the way Bethesda's own Starfield plugins store them: a light
    /// plugin's as FE + its index among light masters (FE000800 when it has no light masters), a medium plugin's as
    /// FD + its index among medium masters. Off = Mutagen's form for non-Bethesda plugins (the count of full
    /// masters, e.g. 01000800), which xEdit 4.1.5r reports as a HITME. Full plugins are written the same either way,
    /// and the game loads both forms, so in-game FormIDs and saves don't change.</summary>
    public bool BethesdaFormIds { get; init; } = true;
    /// <summary>Set the header's INCC (Interior Cell Count) to the plugin's interior cells, as every Bethesda plugin
    /// has it (xEdit marks it required).</summary>
    public bool InteriorCellCount { get; init; } = true;
    /// <summary>Fill empty fields Bethesda always writes on the plugin's own records (BethesdaFields.Fill: message
    /// back-out index, form list add-to-list, model light layer on Aid items and activators, keyword color/FNAM,
    /// story-manager quest node limit).</summary>
    public bool FillBethesdaFields { get; init; } = true;
    /// <summary>Raise own records still at Mutagen's default form version (576) to the Creation Kit's 582.</summary>
    public bool CkFormVersion { get; init; } = true;
    /// <summary>Compress the plugin's own NPC records, as Bethesda's are.</summary>
    public bool CompressNpcs { get; init; } = true;
    /// <summary>Zero the version-control words in every group header, as in Bethesda's own plugins
    /// (BethesdaFields.ZeroGroupStamps). Matters for rebuilds that copy another author's Creation Kit groups.</summary>
    public bool ZeroGroupStamps { get; init; } = true;
    /// <summary>Write the header's record count (HEDR) as xEdit writes it: the records plus groups after the header,
    /// counted in the written file. Off = Mutagen 0.55.0's own count, which also counts the empty child group of a
    /// quest with no dialogue (a group it doesn't write), so xEdit and `sf-mod-check clean` see a count 1 too high
    /// per such quest. The game ignores the count, so only the header's 4 bytes change.</summary>
    public bool XEditRecordCount { get; init; } = true;
    /// <summary>Put the mark BGSCustomShipForm on the ships that <see cref="ShipFile.Build"/> made (since 0.12.0), so that the game makes their
    /// walking map and ladder links. Mutagen can't read a marked ship, and neither can sf-mod-check up to 0.37.x. Off = a copy to
    /// check with such a program: in the game, the crew of its ships stand still and their ladders don't work.</summary>
    public bool MarkShips { get; init; } = true;
    /// <summary>What to do with text that may not fit on the screen: the plugin's own Aid item descriptions and message
    /// boxes (since 0.10.1; <see cref="BuildKit.TextFit"/>). Warn prints a line for each and builds; Stop throws before
    /// anything is written.</summary>
    public TextFitMode TextFit { get; init; } = TextFitMode.Warn;
    /// <summary>The most characters an Aid item's description may have. 140 fits the card shown when the player aims at
    /// the item in the world (seen at 2560x1440).</summary>
    public int AidDescriptionLimit { get; init; } = 140;
    /// <summary>The characters to a line in a message box, for the estimate (52, seen at 2560x1440).</summary>
    public int MessageBoxColumns { get; init; } = 52;
    /// <summary>The most rows a message box may have, its estimated text lines plus its buttons. At 2560x1440 a box with
    /// a title, two buttons and 27 lines of text fit, and one with 28 lines ran off the top.</summary>
    public int MessageBoxMaxRows { get; init; } = 29;
}

/// <summary>Turns on Bethesda's own-record FormID form for one plugin (see WriteOptions.BethesdaFormIds).
/// Mutagen (0.54.4 and 0.55.0) does this only for a fixed list of Bethesda's plugins (SeparatedMasterPackage._starfieldMasters,
/// marked "Hack until this is better understood"); every other plugin gets the full-master form. Adding the plugin
/// to that list makes Mutagen use the plugin's own light or medium style for its new records and for references
/// to them. It is a private field, so a Mutagen version that moves it stops here with a clear message.</summary>
public static class BethesdaFormIds
{
    const string FieldName = "_starfieldMasters";
    static readonly object Gate = new();
    static readonly HashSet<ModKey> AddedByUs = new();

    /// <summary>Use Bethesda's form for modKey in this process (writing and reading it back). Safe to call twice.</summary>
    public static void Enable(ModKey modKey)
    {
        lock (Gate) { if (Set().Add(modKey)) AddedByUs.Add(modKey); }
    }

    /// <summary>Go back to Mutagen's own form for modKey. Bethesda's own plugins, which Mutagen lists itself, stay.</summary>
    public static void Disable(ModKey modKey)
    {
        lock (Gate) { if (AddedByUs.Remove(modKey)) Set().Remove(modKey); }
    }

    /// <summary>True when modKey is written in Bethesda's form (Bethesda's own plugins always are).</summary>
    public static bool IsEnabled(ModKey modKey)
    {
        lock (Gate) return Set().Contains(modKey);
    }

    static HashSet<ModKey> Set()
    {
        var field = typeof(Mutagen.Bethesda.Plugins.Masters.SeparatedMasterPackage)
            .GetField(FieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (field?.GetValue(null) is HashSet<ModKey> set) return set;
        throw new InvalidOperationException(
            $"BuildKit: Mutagen's SeparatedMasterPackage.{FieldName} was not found, so Bethesda-form FormIDs can't be " +
            "turned on with this Mutagen version (BuildKit is built for Mutagen 0.55.0). Use the Mutagen version BuildKit " +
            "pins, or set WriteOptions.BethesdaFormIds = false.");
    }
}

public static class PluginWriter
{
    /// <summary>The gap check's program name (sf-mod-check, its "gap" command).</summary>
    public const string GapCheckExeName = "sf-mod-check";
    /// <summary>Environment variable that names the sf-mod-check exe.</summary>
    public const string GapCheckExeVariable = "BUILDKIT_SFMODCHECK";

    /// <summary>Writes mod to outDir\FileName and returns the path. A build that stops leaves the files in outDir as
    /// they were (since 0.10.2).</summary>
    /// <exception cref="IOException">A file in outDir can't be replaced, because another program has it open or it is
    /// read-only.</exception>
    public static string Write(StarfieldMod mod, string outDir, GameData game, WriteOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(outDir))
            throw new ArgumentException($"the output folder is empty, so {mod.ModKey.FileName} wasn't written; give PluginWriter.Write the folder to write it to", nameof(outDir));
        options ??= new WriteOptions();
        BuildKit.TextFit.Apply(mod, options);
        if (options.FixEffects)
        {
            var fixedCount = Effects.FixAll(mod);
            if (fixedCount > 0) Console.WriteLine($"  BuildKit: EFIF/MUID filled on {fixedCount} effect entries");
        }
        if (options.FixDialogSubtypes)
        {
            var (fixedTopics, unmatched) = DialogTopics.FixSubtypeNames(mod);
            if (fixedTopics > 0) Console.WriteLine($"  BuildKit: SNAM filled on {fixedTopics} dialogue topics");
            if (unmatched > 0) Console.WriteLine($"  BuildKit: {unmatched} dialogue topics keep a blank SNAM (no code matches their subtype)");
        }
        if (options.FillBethesdaFields)
        {
            var filled = BethesdaFields.Fill(mod);
            if (filled.Total > 0) Console.WriteLine($"  BuildKit: Bethesda fields filled: {filled}");
        }
        if (options.CkFormVersion)
        {
            var raised = BethesdaFields.RaiseFormVersions(mod);
            if (raised > 0) Console.WriteLine($"  BuildKit: form version {Plugin.CkFormVersion} set on {raised} own records left at Mutagen's {BethesdaFields.MutagenDefaultFormVersion}");
        }
        if (options.CompressNpcs)
        {
            var compressed = BethesdaFields.CompressNpcs(mod);
            if (compressed > 0) Console.WriteLine($"  BuildKit: {compressed} own NPC records marked compressed");
        }
        // Mutagen 0.55.0 writes a deleted record without data but leaves its compressed flag set, and then nothing can read
        // the plugin (Mutagen issue #771). A record copied with RecordCopy gets the donor's stored bytes back.
        var emptied = mod.EnumerateMajorRecords<IMajorRecord>().Where(r => r.IsDeleted && r.IsCompressed && RecordCopy.PlanFor(mod)?.Copies.ContainsKey(r.FormKey) != true).ToList();
        foreach (var r in emptied) r.IsCompressed = false;
        if (emptied.Count > 0) Console.WriteLine($"  BuildKit: compressed flag taken off {emptied.Count} deleted records, which are written without data");
        if (options.ZeroGroupStamps)
        {
            var zeroed = BethesdaFields.ZeroGroupStamps(mod);
            if (zeroed > 0) Console.WriteLine($"  BuildKit: version-control words zeroed on {zeroed} group headers");
        }
        if (options.InteriorCellCount)
        {
            var before = mod.ModHeader.InteriorCellCount;
            mod.ModHeader.InteriorCellCount = BethesdaFields.InteriorCells(mod);
            if (before != mod.ModHeader.InteriorCellCount)
                Console.WriteLine($"  BuildKit: header interior cell count (INCC) set to {mod.ModHeader.InteriorCellCount} (was {before?.ToString() ?? "unset"})");
        }
        var masterOrder = options.MasterOrder;
        var mastersContent = options.MastersListContent;
        if (options.Masters != null)
        {
            var masters = options.Masters.ToList();
            mod.ModHeader.MasterReferences.Clear();
            foreach (var m in masters) mod.ModHeader.MasterReferences.Add(new MasterReference { Master = m });
            masterOrder = masters;
            mastersContent = MastersListContentOption.NoCheck;
        }
        var style = Plugin.StyleOf(mod);
        if (options.BethesdaFormIds)
        {
            BethesdaFormIds.Enable(mod.ModKey);
            if (style != PluginStyle.Full)
                Console.WriteLine($"  BuildKit: own records written in Bethesda's {(style == PluginStyle.Light ? "FE" : "FD")} FormID form ({style.ToString().ToLowerInvariant()} plugin)");
        }
        else
        {
            BethesdaFormIds.Disable(mod.ModKey);
            if (style != PluginStyle.Full)
                Console.WriteLine($"  BuildKit: own records written in Mutagen's full-master FormID form (BethesdaFormIds off)");
        }
        var defaults = new BinaryWriteParameters();
        var text = new PluginText();
        var parameters = new BinaryWriteParameters
        {
            Encodings = text.Bundle,
            MasterFlagsLookup = game.MasterStyles,
            MastersListContent = mastersContent ?? defaults.MastersListContent,
            MastersListOrdering = new MastersListOrderingByLoadOrder(masterOrder ?? game.LoadOrder.Select(m => m.ModKey)),
            NextFormID = options.NextFormId ?? defaults.NextFormID,
            OverriddenFormsOption = options.OverriddenForms,
            // One thread: Mutagen writes groups in parallel and numbers localized strings as threads reach
            // them, so the same builder gave different string IDs and string-table layouts from run to run (a
            // localized plugin: 2 plugin and 4 string-table variants in 6 runs). One thread = the same bytes every time.
            Parallel = options.Deterministic ? new ParallelWriteParameters { MaxDegreeOfParallelism = 1 } : new ParallelWriteParameters(),
        };
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, mod.ModKey.FileName);
        var temp = Path.Combine(outDir, $"buildkit-tmp-{Guid.NewGuid():N}"[..21]);
        try
        {
            var written = Directory.CreateDirectory(Path.Combine(temp, "new")).FullName;
            WriteAndCheck(mod, Path.Combine(written, mod.ModKey.FileName), outPath, game, options, parameters);
            text.Warn();
            MoveIntoPlace(written, outDir, mod.ModKey.FileName);
        }
        catch
        {
            Console.Error.WriteLine($"  BuildKit: {outPath} wasn't written{(File.Exists(outPath) ? "; the one there is from an earlier build" : "")}");
            throw;
        }
        finally
        {
            try { if (Directory.Exists(temp)) WhenFree(() => Directory.Delete(temp, true)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"  BuildKit: the temporary folder {temp} couldn't be deleted ({e.Message}); delete it yourself");
            }
        }
        return outPath;
    }

    // Writes the plugin at path, a temporary one, and does all that can stop a build. Messages name outPath.
    static void WriteAndCheck(StarfieldMod mod, string path, string outPath, GameData game, WriteOptions options, BinaryWriteParameters parameters)
    {
        mod.WriteToBinary(path, parameters);
        if (options.XEditRecordCount && SetHeaderRecordCount(path) is (var countBefore, var countAfter))
        {
            mod.ModHeader.Stats.NumRecords = countAfter;
            if (countBefore != countAfter)
                Console.WriteLine($"  BuildKit: header record count set to {countAfter} (records + groups, as xEdit writes it; Mutagen wrote {countBefore})");
        }
        // Records copied with RecordCopy: the donor's stored bytes back, and the byte proof (since 0.9.0). It
        // only replaces records, so the count above stays right.
        if (RecordCopy.PlanFor(mod) is { } plan)
            try { Console.WriteLine(RecordCopy.Splice(path, plan, mod, game, parameters)); }
            catch (RecordException e) when (e.FormKey is { } key && plan.Copies.TryGetValue(key, out var copy)) { throw RecordCopy.NotReadBack(e, copy); }
        if (options.GapCheck)
        {
            var exe = ResolveSfModCheck(options.GapCheckExe, "WriteOptions.GapCheckExe");
            if (exe == null)
                Console.Error.WriteLine($"  gap check: NOT RUN ({GapCheckExeName} was not found). {InstallHint}, or set {GapCheckExeVariable} or WriteOptions.GapCheckExe to its path.");
            else
            {
                // The output folder comes first: sf-mod-check itself looks for masters only beside the temporary file.
                var mastersDirs = GapCheckMastersDirs([Path.GetDirectoryName(Path.GetFullPath(outPath)), options.GapCheckMastersDir, .. game.ExtraDirs]);
                var (exit, reported) = RunGapCheck(path, game.DataDir, mastersDirs, exe, outPath);
                var old = OldGapCheckWarning(reported) != null
                    ? $" This {GapCheckExeName} is {reported}, older than {MinGapCheckVersion}: an ONAM ERROR for a plugin with light or medium masters may be false, so update it first and build again."
                    : "";
                if (exit != 0 && options.FailOnGapErrors)
                    throw new Exception(exit == 1
                        ? $"{GapCheckExeName} gap found errors (see above), so {outPath} wasn't written. Fix: correct what it lists and build again. A builder in C# can set WriteOptions.FailOnGapErrors = false to write it anyway.{old}"
                        : $"{GapCheckExeName} gap could not check the plugin (exit {exit}, see above), so {outPath} wasn't written. Fix: install the master it names, or update {GapCheckExeName} if it is older than 0.15.0 (it has no gap check)");
            }
        }
        // Last: neither the splice nor the gap check can read a marked ship.
        if (options.MarkShips && ShipMark.Apply(mod, path) is > 0 and var marked)
            Console.WriteLine($"  BuildKit: {marked} ship{(marked == 1 ? "" : "s")} marked (BGSCustomShipForm), so that the game makes the walking map and ladder links");
    }

    // Moves a finished build's files from the temporary folder over the old ones, the plugin last. When one can't be
    // replaced, the string files already replaced go back, so the old plugin never meets new string files.
    static void MoveIntoPlace(string written, string outDir, string plugin)
    {
        var files = Directory.EnumerateFiles(written, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(written, f))
            .OrderBy(f => f == plugin).ThenBy(f => f, StringComparer.Ordinal).ToList();
        string Old(string f) => Path.Combine(written, "..", "old", f);
        string Target(string f) => Path.GetFullPath(Path.Combine(outDir, f));
        var moved = new List<string>();
        foreach (var f in files)
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Target(f))!);
                if (f != plugin && File.Exists(Target(f)))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Old(f))!);
                    WhenFree(() => File.Copy(Target(f), Old(f), true));
                    File.SetAttributes(Old(f), FileAttributes.Normal);   // a read-only copy couldn't be deleted
                }
                WhenFree(() => File.Move(Path.Combine(written, f), Target(f), true));
                moved.Add(f);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                foreach (var m in moved)
                    if (File.Exists(Old(m))) WhenFree(() => File.Move(Old(m), Target(m), true));
                    else WhenFree(() => File.Delete(Target(m)));
                throw new IOException($"{Target(f)} couldn't be replaced, so nothing was written: {e.Message} If another program has it open " +
                    "(xEdit, the Creation Kit or the game, for example), close that program and build again. If it is read-only, make it writable.", e);
            }
    }

    /// <summary>Runs an action on a file, and waits up to 2 seconds while another program has the file open: a virus scanner
    /// or an indexer often opens a new file for a moment. Windows says "denied" for some of these cases.</summary>
    internal static void WhenFree(Action action)
    {
        for (var since = Stopwatch.StartNew(); ; Thread.Sleep(50))
            try { action(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && since.ElapsedMilliseconds < 2000
                && e is not (FileNotFoundException or DirectoryNotFoundException or PathTooLongException)) { }
    }

    /// <summary>Sets the written plugin's HEDR record count to the records plus groups after its header (a compressed
    /// record counts once; a group's own records are counted inside it), in place. Returns the count before and after,
    /// or null (nothing changed) when the file doesn't start with an uncompressed TES4 header holding a 12-byte HEDR.</summary>
    static (uint Before, uint After)? SetHeaderRecordCount(string path)
    {
        FileStream? opened = null;
        WhenFree(() => opened = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None));
        using var fs = opened!;
        Span<byte> head = stackalloc byte[24];
        if (fs.Length < 24) return null;
        fs.ReadExactly(head);
        var headerSize = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
        var flags = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[8..]);
        if (!head[..4].SequenceEqual("TES4"u8) || (flags & 0x40000) != 0 || 24L + headerSize > fs.Length) return null;
        var fields = new byte[headerSize];
        fs.ReadExactly(fields);
        long countAt = -1;
        uint bigSize = 0;   // an XXXX field gives the next field's real size
        for (var i = 0; i + 6 <= fields.Length;)
        {
            var size = bigSize != 0 ? bigSize : System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(fields.AsSpan(i + 4));
            var type = fields.AsSpan(i, 4);
            bigSize = 0;
            if (type.SequenceEqual("XXXX"u8) && size == 4 && i + 10 <= fields.Length)
                bigSize = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(fields.AsSpan(i + 6));
            else if (type.SequenceEqual("HEDR"u8))
            {
                if (size == 12 && i + 18 <= fields.Length) countAt = 24 + i + 6 + 4;
                break;
            }
            if (size > fields.Length - i - 6) break;   // a field that runs past the header: leave the count alone
            i += 6 + (int)size;
        }
        if (countAt < 0) return null;
        // Walk the records and groups after the header: step into a group (its size includes its 24-byte header),
        // step over a record (24 + its data size).
        uint count = 0;
        long pos = 24L + headerSize;
        while (pos + 24 <= fs.Length)
        {
            fs.Position = pos;
            fs.ReadExactly(head);
            count++;
            pos += head[..4].SequenceEqual("GRUP"u8) ? 24 : 24L + System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
        }
        Span<byte> old = stackalloc byte[4];
        fs.Position = countAt;
        fs.ReadExactly(old);
        var before = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(old);
        if (before != count)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(old, count);
            fs.Position = countAt;
            fs.Write(old);
        }
        return (before, count);
    }

    // sf-mod-check is on nuget.org since 0.18.0; its GitHub releases page is the second way.
    const string InstallHint = "Install it with `dotnet tool install -g sf-mod-check`, or get the exe from github.com/taosecurity/sf-mod-check/releases (unzip it and put its folder on PATH)";

    /// <summary>Runs `sf-mod-check gap` on a plugin; prints its report and returns its exit code (0 ok, 1 errors,
    /// 2 could not check). Since 0.7.0 it also prints a `gap check: WARNING:` line on standard error when the
    /// sf-mod-check is older than <see cref="MinGapCheckVersion"/>. Neither this nor Write fails for an old
    /// sf-mod-check alone, but when the gap check finds errors Write's error says the sf-mod-check is too old and
    /// this returns only the exit code, so a caller that acts on exit 1 should read the warning. exe = the full path of the sf-mod-check program (null = the BUILDKIT_SFMODCHECK variable, else
    /// PATH, as <see cref="ResolveSfModCheck"/>; throws when none is found).</summary>
    public static int GapCheck(string pluginPath, string dataDir, string? mastersDir = null, string? exe = null)
        => RunGapCheck(pluginPath, dataDir, mastersDir == null ? [] : [mastersDir], exe, pluginPath).Exit;

    /// <summary>The folders Write hands the gap check, each as its own --masters-dir: the output folder first, then
    /// GapCheckMastersDir (the builder named it for the gap check), then every GameData extra folder in GameData's order,
    /// so a master GameData found in an extra folder is found by the gap check too. A folder named twice goes in once.</summary>
    static List<string> GapCheckMastersDirs(IEnumerable<string?> folders)
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var seen = new HashSet<string>(comparer);
        var dirs = new List<string>();
        foreach (var dir in folders)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
            if (seen.Add(full)) dirs.Add(full);
        }
        return dirs;
    }

    /// <summary>Runs the gap check and returns its exit code and the sf-mod-check version its credit line named
    /// (null when it printed none). Its report shows shownPath where it names the plugin's path.</summary>
    static (int Exit, Version? Reported) RunGapCheck(string pluginPath, string dataDir, IEnumerable<string> mastersDirs, string? exe, string shownPath)
    {
        exe = ResolveSfModCheck(exe, "exe") ?? throw new FileNotFoundException(
            $"{GapCheckExeName} was not found on PATH. {InstallHint}, or set {GapCheckExeVariable} to its full path");
        Console.WriteLine($"  gap check: running {exe} gap");
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "gap", Path.GetFullPath(pluginPath), "--data", dataDir }) psi.ArgumentList.Add(a);
        foreach (var dir in mastersDirs) { psi.ArgumentList.Add("--masters-dir"); psi.ArgumentList.Add(dir); }
        using var p = Process.Start(psi) ?? throw new Exception($"could not start {exe}");
        var err = p.StandardError.ReadToEndAsync();
        string? line;
        Version? reported = null;
        while ((line = p.StandardOutput.ReadLine()) != null)
        {
            Console.WriteLine($"  gap check: {Shown(line)}");
            reported ??= ReportedVersion(line);
        }
        p.WaitForExit();
        foreach (var l in err.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Console.Error.WriteLine($"  gap check: {Shown(l.TrimEnd())}");
            reported ??= ReportedVersion(l.TrimEnd());   // sf-mod-check prints its credit line on standard error
        }
        if (OldGapCheckWarning(reported) is { } warning) Console.Error.WriteLine($"  gap check: {warning}");
        return (p.ExitCode, reported);
        string Shown(string text) => text.Replace(Path.GetFullPath(pluginPath), Path.GetFullPath(shownPath));
    }

    /// <summary>The oldest sf-mod-check whose gap check BuildKit trusts: 0.30.0 fixed a false ONAM ERROR for plugins
    /// with light or medium masters (older ones number those masters' records as if they were full masters).</summary>
    public static readonly Version MinGapCheckVersion = new(0, 30, 0);

    /// <summary>The version in sf-mod-check's credit line ("sf-mod-check 0.30.0 by ..."), or null for any other line.
    /// A prerelease ("0.31.0-rc1") is read as its base version (since 0.8.0).</summary>
    internal static Version? ReportedVersion(string line)
    {
        var m = System.Text.RegularExpressions.Regex.Match(line, @"^sf-mod-check (\d{1,6})\.(\d{1,6})\.(\d{1,6})(?:-[0-9A-Za-z.-]{1,64})? by ");
        return m.Success ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)) : null;
    }

    /// <summary>The warning for an sf-mod-check older than <see cref="MinGapCheckVersion"/>, or null when it is new
    /// enough or printed no version (then nothing is known, so nothing is claimed).</summary>
    internal static string? OldGapCheckWarning(Version? reported) =>
        reported != null && reported < MinGapCheckVersion
            ? $"WARNING: {GapCheckExeName} {reported} is older than {MinGapCheckVersion}. Before {MinGapCheckVersion} its gap check " +
              "gives a false ONAM ERROR for a plugin with light or medium masters. Update it with " +
              $"`dotnet tool update -g {GapCheckExeName}`, or get {MinGapCheckVersion} or later from github.com/taosecurity/sf-mod-check/releases."
            : null;

    /// <summary>The sf-mod-check program the gap check runs: exe if given, else the BUILDKIT_SFMODCHECK variable, else
    /// <see cref="FindSfModCheck"/> (null when PATH has none). A named path must be a full path to an existing program
    /// (not a Python script, which BuildKit no longer runs), or this throws naming the fix. optionName is what the
    /// message calls exe.</summary>
    public static string? ResolveSfModCheck(string? exe, string optionName = "exe")
    {
        var source = optionName;
        static string? Clean(string? s) => s?.Trim().Trim('"').Trim() is { Length: > 0 } c ? c : null;
        exe = Clean(exe);   // a blank (or "") exe counts as not set, like a blank variable
        if (exe == null)
        {
            var env = Clean(Environment.GetEnvironmentVariable(GapCheckExeVariable));
            if (env == null) return FindSfModCheck();
            (exe, source) = (env, GapCheckExeVariable);
        }
        if (Path.GetExtension(exe).Equals(".py", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"{source} names the Python script {exe}: BuildKit runs {GapCheckExeName} instead; name its exe");
        if (!Path.IsPathFullyQualified(exe))
            throw new ArgumentException($"{source} is {exe}: give the full path of {GapCheckExeName} (a relative path would run whatever is in the current folder)");
        if (!File.Exists(exe))
            throw new FileNotFoundException($"{source} names {exe}, which does not exist");
        return exe;
    }

    /// <summary>The full path of the first sf-mod-check (sf-mod-check.exe on Windows) on PATH, or null. Searching PATH
    /// ourselves, and skipping relative entries, keeps an sf-mod-check in the current folder or the builder's folder
    /// from being run, as Windows would for a bare name.</summary>
    public static string? FindSfModCheck()
    {
        var name = OperatingSystem.IsWindows() ? GapCheckExeName + ".exe" : GapCheckExeName;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var d = dir.Trim().Trim('"');
            if (d.Length == 0 || !Path.IsPathFullyQualified(d)) continue;
            var p = Path.Combine(d, name);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>Finds a helper file: in BUILDKIT_TOOLS if set, else in the first "tools" folder holding it above the
    /// running builder or the current folder, stopping below the drive root (any user can create C:\tools, so a
    /// drive-root tools folder is never trusted). Null if it's in neither.</summary>
    public static string? TryFindTool(string name)
    {
        var env = Environment.GetEnvironmentVariable("BUILDKIT_TOOLS");
        if (!string.IsNullOrEmpty(env) && File.Exists(Path.Combine(env, name))) return Path.Combine(env, name);
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            for (var d = new DirectoryInfo(start); d?.Parent != null; d = d.Parent)
            {
                var candidate = Path.Combine(d.FullName, "tools", name);
                if (File.Exists(candidate)) return candidate;
            }
        return null;
    }

    /// <summary>As <see cref="TryFindTool"/>, but throws when the file isn't found.</summary>
    public static string FindTool(string name) =>
        TryFindTool(name) ?? throw new FileNotFoundException($"tools\\{name} not found above {AppContext.BaseDirectory}; set BUILDKIT_TOOLS");
}

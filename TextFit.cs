// Text that may be too long for the screen (since 0.10.1), checked by PluginWriter.Write before anything is written:
// the descriptions of the plugin's own Aid items, and its own message boxes. Only the plugin's own records; records
// copied with RecordCopy carry another author's text and are left alone.
//
// Where the defaults come from (all seen at 2560x1440; other screens weren't measured):
//   Aid description  140 characters. The card that pops up when the player aims at an item in the world shows about five
//                    lines.
//   Message box      52 characters to a line, and 29 rows of message lines plus buttons. A box with a title, two buttons
//                    and 27 lines of text fit; one with 28 lines ran off the top, its title with it.
// The box figure is an estimate: the game's font isn't a fixed width, and a button is counted as one row.
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

/// <summary>What <see cref="PluginWriter.Write"/> does with text that may be too long for the screen.</summary>
public enum TextFitMode
{
    /// <summary>Print a WARNING line for each and build the plugin.</summary>
    Warn,
    /// <summary>Throw, naming every one, before anything is written.</summary>
    Stop,
    /// <summary>Don't check.</summary>
    Off,
}

public static class TextFit
{
    /// <summary>How many lines <paramref name="text"/> takes at <paramref name="columns"/> characters to a line: words
    /// are not split unless one is longer than a line, and each line break starts a new line. An estimate.</summary>
    public static int Lines(string text, int columns)
    {
        if (columns < 1) throw new ArgumentOutOfRangeException(nameof(columns), "a line needs at least 1 column");
        var lines = 0;
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lines++;
            var used = 0;
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (used > 0 && used + 1 + word.Length <= columns) { used += 1 + word.Length; continue; }
                if (used > 0) lines++;
                lines += (word.Length - 1) / columns;
                used = (word.Length - 1) % columns + 1;
            }
        }
        return lines;
    }

    /// <summary>One sentence for each of the plugin's own Aid descriptions and message boxes that is over the limits in
    /// <paramref name="options"/> (null = the defaults). Empty when all fit. <see cref="WriteOptions.TextFit"/> isn't
    /// looked at here.</summary>
    public static IReadOnlyList<string> Check(StarfieldMod mod, WriteOptions? options = null)
    {
        options ??= new WriteOptions();
        var plan = RecordCopy.PlanFor(mod);
        bool Own(IStarfieldMajorRecordGetter r) => r.FormKey.ModKey == mod.ModKey && plan?.Snapshots.ContainsKey(r.FormKey) != true;
        string Name(IStarfieldMajorRecordGetter r) => GameData.Printable(r.EditorID ?? r.FormKey.ToString());

        var found = new List<string>();
        foreach (var item in mod.Ingestibles.Where(Own))
        {
            var length = item.Description?.String?.Length ?? 0;
            if (length > options.AidDescriptionLimit)
                found.Add($"Aid item {Name(item)}: its description is {length} characters; the limit is {options.AidDescriptionLimit} (WriteOptions.AidDescriptionLimit)");
        }
        foreach (var box in mod.Messages.Where(Own).Where(m => m.Flags.HasFlag(Message.Flag.MessageBox)))
        {
            var lines = Lines(box.Description?.String ?? "", options.MessageBoxColumns);
            var buttons = Math.Max(1, box.MenuButtons.Count);   // with none the game shows its own OK button
            if (lines + buttons > options.MessageBoxMaxRows)
                found.Add($"message box {Name(box)}: about {lines} lines of text and {buttons} button{(buttons == 1 ? "" : "s")} make {lines + buttons} rows; " +
                    $"the limit is {options.MessageBoxMaxRows} (WriteOptions.MessageBoxMaxRows), so it may not fit on the screen");
        }
        return found;
    }

    // Called by PluginWriter.Write before it changes or writes anything.
    internal static void Apply(StarfieldMod mod, WriteOptions options)
    {
        if (options.TextFit == TextFitMode.Off) return;
        var found = Check(mod, options);
        if (found.Count == 0) return;
        if (options.TextFit == TextFitMode.Stop)
            throw new InvalidOperationException($"{mod.ModKey.FileName} wasn't written, because text may not fit on the screen:{Environment.NewLine}  " +
                string.Join(Environment.NewLine + "  ", found) + $"{Environment.NewLine}Shorten the text, or change the limit or WriteOptions.TextFit.");
        foreach (var f in found) Console.Error.WriteLine($"  BuildKit: WARNING: {f}.");
    }
}

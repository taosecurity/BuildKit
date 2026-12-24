// The letters that a plugin can hold. Mutagen 0.55.0 writes the text of a plugin that isn't localized in Windows-1252 (Western
// European), and without a message it writes any other letter as "?" or as one that looks like it (a Polish l with a stroke as l).
// Whether the game reads UTF-8 there isn't known, so BuildKit doesn't change the encoding: it says which letters are lost.
using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Strings;

namespace BuildKit;

/// <summary>Mutagen's own encoding for Starfield, which also collects the texts that it can't write whole.</summary>
internal sealed class PluginText : IMutagenEncoding
{
    static readonly IMutagenEncoding Game = GameConstants.Get(GameRelease.Starfield).Encodings.NonLocalized;

    readonly SortedSet<string> lost = new(StringComparer.Ordinal);

    public EncodingBundle Bundle => new(this, this);

    /// <summary>The letters of a text that a plugin can't hold, each once and with its number, such as "Ā (U+0100)".</summary>
    public static List<string> Lost(string text) =>
        text.EnumerateRunes().Distinct().Where(r => !Fits(r.ToString())).Select(r => $"{r} (U+{r.Value:X4})").ToList();

    static bool Fits(ReadOnlySpan<char> text)
    {
        var bytes = new byte[Game.GetByteCount(text)];
        return Game.GetString(bytes.AsSpan(0, Game.GetBytes(text, bytes))).AsSpan().SequenceEqual(text);
    }

    public string GetString(ReadOnlySpan<byte> bytes) => Game.GetString(bytes);
    public int GetByteCount(ReadOnlySpan<char> text) => Game.GetByteCount(text);
    public int GetBytes(ReadOnlySpan<char> text, Span<byte> bytes)
    {
        if (!System.Text.Ascii.IsValid(text) && !Fits(text)) lock (lost) lost.Add(text.ToString());
        return Game.GetBytes(text, bytes);
    }

    /// <summary>Prints a warning for each text that lost letters.</summary>
    public void Warn()
    {
        foreach (var text in lost)
            Console.Error.WriteLine($"  BuildKit: WARNING: a plugin can't hold {GameData.Printable(string.Join(", ", Lost(text)))}, so another character is written there, in \"{GameData.Printable(text.Length > 80 ? text[..80] + "..." : text)}\". Fix: use only Western European letters (Windows-1252) in this text.");
    }
}

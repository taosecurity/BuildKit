using Mutagen.Bethesda;
using Mutagen.Bethesda.Starfield;
using Xunit;

namespace BuildKit.Tests;

// The text check of PluginWriter.Write. All plugins and texts are made up.
public class TextFitTests
{
    static StarfieldMod NewMod() => Plugin.New("Out.esm", PluginStyle.Full, "test", "text");

    static void Aid(StarfieldMod mod, string editorId, int length)
    {
        var item = mod.Ingestibles.AddNew(editorId);
        item.Description = new string('a', length);
    }

    // A message of that many lines: each line is one short paragraph.
    static string Text(int lines) => string.Join("\n", Enumerable.Repeat("A line.", lines));

    static string Write(StarfieldMod mod, TextFitMode mode, TempDir temp)
    {
        using var game = new GameData(temp.Path);
        return PluginWriter.Write(mod, temp.Sub("out"), game, new WriteOptions { GapCheck = false, TextFit = mode });
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("one two", 1)]
    [InlineData("abcde fghij", 2)]
    [InlineData("abcd efghi", 1)]      // exactly 10 columns
    [InlineData("a\n\nb", 3)]
    [InlineData("a\r\nb", 2)]
    [InlineData("abcdefghijklmnopqrstuvwxy", 3)]   // one word of 25 characters
    [InlineData("ab abcdefghijklm", 3)]
    public void LinesAreCountedAtTheWidth(string text, int lines) => Assert.Equal(lines, TextFit.Lines(text, 10));

    [Fact]
    public void AColumnCountBelowOneIsRefused() => Assert.Throws<ArgumentOutOfRangeException>(() => TextFit.Lines("a", 0));

    [Fact]
    public void AidDescriptionsAreLimitedTo140CharactersByDefault()
    {
        var mod = NewMod();
        Aid(mod, "BejFits", 140);
        Aid(mod, "BejLong", 141);
        var found = Assert.Single(TextFit.Check(mod));
        Assert.StartsWith("Aid item BejLong: its description is 141 characters; the limit is 140", found);
        Assert.Equal(2, TextFit.Check(mod, new WriteOptions { AidDescriptionLimit = 100 }).Count);
    }

    [Fact]
    public void MessageBoxRowsAreItsLinesAndButtons()
    {
        var mod = NewMod();
        Messages.Box(mod, "BejFits", Text(27), "Title", ["Yes", "No"]);
        Messages.Box(mod, "BejTooTall", Text(28), "Title", ["Yes", "No"]);
        Messages.Box(mod, "BejOkFits", Text(28));              // the game's own OK button is one row
        Messages.Box(mod, "BejButtons", Text(25), buttons: ["1", "2", "3", "4", "5"]);
        Messages.Hud(mod, "BejHud", Text(60));                 // a HUD line isn't a box
        var found = TextFit.Check(mod);
        Assert.Equal(2, found.Count);
        Assert.StartsWith("message box BejTooTall: about 28 lines of text and 2 buttons make 30 rows; the limit is 29", found[0]);
        Assert.StartsWith("message box BejButtons: about 25 lines of text and 5 buttons make 30 rows", found[1]);
    }

    [Fact]
    public void WarnBuildsThePlugin()
    {
        using var temp = new TempDir();
        var mod = NewMod();
        Aid(mod, "BejLong", 200);
        Assert.True(File.Exists(Write(mod, TextFitMode.Warn, temp)));
    }

    [Fact]
    public void StopNamesEveryOneAndWritesNothing()
    {
        using var temp = new TempDir();
        var mod = NewMod();
        Aid(mod, "BejLong", 200);
        Messages.Box(mod, "BejTooTall", Text(40));
        var e = Assert.Throws<InvalidOperationException>(() => Write(mod, TextFitMode.Stop, temp));
        Assert.Contains("BejLong", e.Message);
        Assert.Contains("BejTooTall", e.Message);
        Assert.False(File.Exists(Path.Combine(temp.Path, "out", "Out.esm")));
    }

    [Fact]
    public void OffBuildsWithoutAWordAndTheBytesDoNotDependOnTheMode()
    {
        byte[] Bytes(TextFitMode mode)
        {
            using var temp = new TempDir();
            var mod = NewMod();
            Aid(mod, "BejLong", 200);
            return File.ReadAllBytes(Write(mod, mode, temp));
        }
        Assert.Equal(Bytes(TextFitMode.Off), Bytes(TextFitMode.Warn));
    }

    [Fact]
    public void CopiedRecordsAreLeftAlone()
    {
        using var temp = new TempDir();
        using (var game = new GameData(temp.Path))
        {
            var donor = Plugin.New("Donor.esm", PluginStyle.Full, "test", "donor");
            Aid(donor, "DonorLong", 200);
            PluginWriter.Write(donor, temp.Path, game, new WriteOptions { GapCheck = false, TextFit = TextFitMode.Off });
        }
        using var games = new GameData(temp.Path);
        var mod = NewMod();
        var source = games.Open("Donor.esm").Ingestibles.Single();
        RecordCopy.AsNew(mod, games, Path.Combine(temp.Path, "Donor.esm"), [(new CopyRecord(source.FormKey, "ALCH", "DonorLong"), "BejCopy")]);
        Assert.Empty(TextFit.Check(mod));
    }
}

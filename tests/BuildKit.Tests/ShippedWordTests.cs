// The files that ship (the library's source, the guided page, the project file and the documents in the package) don't
// name the other plugin editor. CHANGELOG.md is history and isn't in the package; the tests keep their credit.
using System.Text.RegularExpressions;
using Xunit;

namespace BuildKit.Tests;

public class ShippedWordTests
{
    // Built from pieces, so that a word search over the repo doesn't find this test.
    static readonly Regex Word = new(string.Join("|", "x" + "edit", "sf1" + "edit", "tes5" + "edit", "fo4" + "edit", "sse" + "edit"),
        RegexOptions.IgnoreCase);

    [Fact]
    public void Shipped_files_do_not_name_the_other_editor()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "BuildKit.csproj"))) root = root.Parent;
        Assert.True(root != null, "BuildKit.csproj not found above " + AppContext.BaseDirectory);

        var files = Directory.GetFiles(root!.FullName, "*.cs")
            .Concat(Directory.GetFiles(Path.Combine(root.FullName, "quest-page"), "*.html"))
            .Concat(new[] { "BuildKit.csproj", "README.md", "AGENTS.md", "PRIVACY.md", "LICENSE" }.Select(f => Path.Combine(root.FullName, f)))
            .ToList();
        Assert.Contains(files, f => Path.GetFileName(f) == "PluginWriter.cs");

        var found = files.SelectMany(f => File.ReadAllLines(f)
            .Select((line, i) => (line, i))
            .Where(l => Word.IsMatch(l.line))
            .Select(l => $"{Path.GetFileName(f)}:{l.i + 1}")).ToList();
        Assert.True(found.Count == 0, $"{found.Count} line(s) of the shipped files name it: " + string.Join(", ", found));
    }
}

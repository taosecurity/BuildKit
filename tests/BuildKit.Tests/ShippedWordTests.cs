// The files that ship (the library's source, the guided page, the project file and the documents in the package) don't
// name the other plugin editor. The one exception is NOTICE, which gives the credit. CHANGELOG.md is history and isn't
// in the package; the tests keep their credit.
using System.Text.RegularExpressions;
using Xunit;

namespace BuildKit.Tests;

public class ShippedWordTests
{
    // Built from pieces, so that a word search over the repo doesn't find this test.
    static readonly Regex Word = new(string.Join("|", "x" + "edit", "sf1" + "edit", "tes5" + "edit", "fo4" + "edit", "sse" + "edit"),
        RegexOptions.IgnoreCase);

    static readonly string Root = FindRoot();

    static string Credit => Path.Combine(Root, "NOTICE");

    [Fact]
    public void Shipped_files_do_not_name_the_other_editor()
    {
        var found = Shipped().Where(f => f != Credit)
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, i) => (line, i))
                .Where(l => Word.IsMatch(l.line))
                .Select(l => $"{Path.GetFileName(f)}:{l.i + 1}"))
            .ToList();
        Assert.True(found.Count == 0, $"{found.Count} line(s) of the shipped files name it: " + string.Join(", ", found));
    }

    [Fact]
    public void NOTICE_is_the_only_shipped_file_that_names_it()
    {
        Assert.Equal([Credit], Shipped().Where(f => Word.IsMatch(File.ReadAllText(f))));
    }

    static List<string> Shipped()
    {
        var files = Directory.GetFiles(Root, "*.cs")
            .Concat(Directory.GetFiles(Path.Combine(Root, "quest-page"), "*.html"))
            .Concat(new[] { "BuildKit.csproj", "README.md", "AGENTS.md", "PRIVACY.md", "LICENSE", "NOTICE" }.Select(f => Path.Combine(Root, f)))
            .ToList();
        Assert.Contains(Path.Combine(Root, "PluginWriter.cs"), files);
        return files;
    }

    static string FindRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "BuildKit.csproj"))) root = root.Parent;
        return root?.FullName ?? throw new InvalidOperationException("BuildKit.csproj not found above " + AppContext.BaseDirectory);
    }
}

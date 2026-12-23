using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Xunit;

namespace BuildKit.Tests;

// The guided page (quest-page\quest-file.html) and the command that writes it. The page holds a copy of the rules of
// QuestFileRules.cs and the hashes of its own script and style. After a change to any of them, write both into the page with
//   BUILDKIT_WRITE_PAGE=1 dotnet test tests\BuildKit.Tests --filter QuestFilePageTests
[Collection("GapCheckEnv")]   // these tests redirect the console, as the gap check's do
public class QuestFilePageTests
{
    static readonly string Page = Embedded();

    static string Embedded()
    {
        if (Environment.GetEnvironmentVariable("BUILDKIT_WRITE_PAGE") == "1") return Write();
        using var reader = new StreamReader(typeof(QuestFile).Assembly.GetManifestResourceStream(QuestFile.PageName)!);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>Writes the rules and the hashes into the page's source, and returns the page.</summary>
    static string Write()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "BuildKit.csproj"))) dir = dir.Parent!;
        var path = Path.Combine(dir.FullName, "quest-page", QuestFile.PageName);
        var page = File.ReadAllText(path).ReplaceLineEndings("\n");
        page = page.Replace(RulesStart + Block(page, RulesStart), RulesStart + "\n" + Rules());
        page = Regex.Replace(page, "(Content-Security-Policy\" content=\")[^\"]*", m => m.Groups[1].Value + Policy(page));
        File.WriteAllText(path, page);
        return page;
    }

    const string RulesStart = "<script type=\"application/json\" id=\"rules\">";

    static string Block(string page, string start)
    {
        var at = page.IndexOf(start, StringComparison.Ordinal) + start.Length;
        return page[at..page.IndexOf("</script>", at, StringComparison.Ordinal)];
    }

    /// <summary>The rules as the page holds them: one line for each shape, reference, text and kind.</summary>
    static string Rules()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        string Json(object value) => JsonSerializer.Serialize(value, options).Replace("<", "\\u003C");   // no "</script>" in the page
        string Rows<T>(IEnumerable<(string Name, T Value)> rows) => "{\n" + string.Join(",\n", rows.Select(r => $"{Json(r.Name)}: {Json(r.Value!)}")) + "\n}";
        return "{\n" + string.Join(",\n",
            "\"names\": " + Json(new
            {
                QuestFileRules.Version, QuestFileRules.MaxCount, QuestFileRules.Player, QuestFileRules.DebugOption, QuestFileRules.OptionGroup,
                QuestFileRules.OfficialEndings, QuestFileRules.BlueprintStart,
            }),
            // Min, the least entries of a list and its most are numbers the page shows, so they are written when they are 0 too.
            "\"shapes\": " + Rows(QuestFileRules.Shapes.Select(s => (s.Key, new
            {
                s.Value.Title, s.Value.Key, s.Value.Defines, s.Value.OneOf,
                Fields = s.Value.Fields.Select(f => new { f.Name, Kind = f.Kind.ToString(), f.Required, f.List, f.Of, Min = (int?)f.Min, f.Max, AtLeast = (int?)f.AtLeast, f.AtMost, f.Values, f.With, f.WithValue, f.NeededWith, f.Tags }),
            }))),
            "\"refs\": " + Rows(QuestFileRules.Refs.Select(r => (r.Key, r.Value))),
            "\"texts\": " + Rows(QuestFileRules.Texts.Select(t => (t.Key, t.Value))),
            "\"warnings\": " + Json(QuestFileRules.Warnings),
            "\"kinds\": " + Rows(QuestFileRules.Kinds.Select(k => (k.Key.ToString(), new { k.Value.Name, k.Value.Example }))),
            "\"aList\": " + Json(new { QuestFileRules.AList.Name, QuestFileRules.AList.Example })) + "\n}\n";
    }

    /// <summary>Allows the page's own style and scripts, by their hashes, and nothing else: no request of any kind.</summary>
    static string Policy(string page)
    {
        string Hashes(string tag) => string.Join(" ", Regex.Matches(page, $"<{tag}>(.*?)</{tag}>", RegexOptions.Singleline)
            .Select(m => $"'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(m.Groups[1].Value)))}'"));
        return $"default-src 'none'; script-src {Hashes("script")}; style-src {Hashes("style")}; base-uri 'none'; form-action 'none'";
    }

    [Fact]
    public void ThePageHasTheSameRulesAsTheReader() =>
        Assert.Equal("\n" + Rules(), Block(Page, RulesStart));

    [Fact]
    public void ThePageAllowsOnlyItsOwnScriptAndStyle() => Assert.Contains($"<meta http-equiv=\"Content-Security-Policy\" content=\"{Policy(Page)}\">", Page);

    [Theory]
    [InlineData("innerHTML")]
    [InlineData("outerHTML")]
    [InlineData("insertAdjacentHTML")]
    [InlineData("document.write")]
    [InlineData("DOMParser")]
    [InlineData("eval(")]
    [InlineData("fetch(")]
    [InlineData("XMLHttpRequest")]
    [InlineData("http://")]
    [InlineData("https://")]
    [InlineData(" src=\"")]
    [InlineData(" style=\"")]
    public void ThePagePutsNoTextInAsHtmlAndAsksForNothing(string word) =>
        Assert.DoesNotContain(word, Page.Replace("createElementNS('http://www.w3.org/2000/svg', tag)", ""));   // the name of SVG, which nothing loads

    [Fact]
    public void EveryFieldHasItsWordsOnThePage()
    {
        using var words = JsonDocument.Parse(Block(Page, "<script type=\"application/json\" id=\"words\">"));
        var expected = QuestFileRules.Shapes.SelectMany(s => s.Value.Fields.Select(f => $"{s.Key}.{f.Name}").Concat(s.Value.OneOf == null ? [] : [$"{s.Key}.?"]));
        Assert.Equal(expected.Order(StringComparer.Ordinal), words.RootElement.EnumerateObject().Select(w => w.Name).Order(StringComparer.Ordinal));
        Assert.All(words.RootElement.EnumerateObject(), w => Assert.NotEqual("", w.Value[0].GetString()));
    }

    static (int Code, string Out, string Err, List<string> Opened) RunPage(params string[] args)
    {
        var opened = new List<string>();
        var old = QuestFile.OpenInBrowser;
        QuestFile.OpenInBrowser = opened.Add;
        try
        {
            var (code, output, error) = QuestFileTests.Run(["page", .. args]);
            return (code, output, error, opened);
        }
        finally { QuestFile.OpenInBrowser = old; }
    }

    [Fact]
    public void TheCommandWritesThePageAndOpensIt()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "quest-file.html");
        var (code, output, error, opened) = RunPage(temp.Path);
        Assert.Equal((0, $"Page: {path}\nOK: the page is written and opened in your browser.\n", ""), (code, output, error));
        Assert.Equal([path], opened);
        Assert.Equal(Page, File.ReadAllText(path).ReplaceLineEndings("\n"));

        File.WriteAllText(path, Page.Replace("Quest file for BuildKit", "An older page"));   // a page of ours is written over
        Assert.Equal(0, RunPage(temp.Path).Code);
        Assert.Equal(Page, File.ReadAllText(path).ReplaceLineEndings("\n"));
        Assert.Single(Directory.GetFileSystemEntries(temp.Path));
    }

    [Fact]
    public void AFileThatIsntOursIsLeftAlone()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "quest-file.html");
        File.WriteAllText(path, "<h1>My notes</h1>");
        var (code, output, error, opened) = RunPage(temp.Path);
        Assert.Equal((2, "", $"BuildKit: {path} is not a page BuildKit made, and this would write over it. Fix: move or rename that file, or give another folder\n"), (code, output, error));
        Assert.Empty(opened);
        Assert.Equal("<h1>My notes</h1>", File.ReadAllText(path));
    }

    [Fact]
    public void ABrowserThatDoesntStartIsSaidAndThePageStays()
    {
        using var temp = new TempDir();
        var old = QuestFile.OpenInBrowser;
        QuestFile.OpenInBrowser = _ => throw new System.ComponentModel.Win32Exception("no program for it");
        try
        {
            var (code, output, _) = QuestFileTests.Run("page", temp.Path);
            Assert.Equal(0, code);
            Assert.EndsWith("OK: the page is written, but it could not be opened (no program for it). Open it in your browser yourself.\n", output);
        }
        finally { QuestFile.OpenInBrowser = old; }
        Assert.True(File.Exists(Path.Combine(temp.Path, "quest-file.html")));
    }

    [Fact]
    public void WrongUseGives2AndWritesNothing()
    {
        using var temp = new TempDir();
        var missing = Path.Combine(temp.Path, "Mod");
        var (code, _, error, opened) = RunPage(missing);
        Assert.Equal((2, $"BuildKit: there is no folder {missing}. Fix: check the name, or make the folder first\n"), (code, error));
        (code, _, error, _) = RunPage(temp.Path, "Mod");
        Assert.Equal(2, code);
        Assert.StartsWith("BuildKit: \"page\" takes one folder, not 2 names (a path with spaces needs quotes around it). Usage: ", error);
        (code, _, error, _) = RunPage("--open");
        Assert.Equal(2, code);
        Assert.StartsWith("BuildKit: \"page\" has no option --open. Usage: ", error);
        Assert.Empty(opened);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }
}

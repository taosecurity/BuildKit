// Reads a quest file: the JSON with the line of each value, the checks of QuestFileRules.cs, and the model the builder
// works from. Every mistake is reported in one run. The game's records are not
// looked at here: that is the second pass, which needs the Data folder.
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BuildKit;

internal enum QuestNodeKind { Object, List, Text, Number, Bool, Null }

/// <summary>One value of the file and the line it starts on. Text holds a number as it is written.</summary>
internal sealed class QuestNode(QuestNodeKind kind, int line, string text = "")
{
    public QuestNodeKind Kind { get; } = kind;
    public int Line { get; } = line;
    public string Text { get; } = text;
    public List<QuestNode> Items { get; } = [];
    public List<(string Name, int Line, QuestNode Value)> Fields { get; } = [];

    /// <summary>The first field of that name, or null.</summary>
    public QuestNode? this[string name] => Fields.FirstOrDefault(f => f.Name == name).Value;

    /// <summary>The number as a whole one, or null (a text, 1.5, or too large for a whole number).</summary>
    public int? Whole => Number is { } d && Math.Floor(d) == d && d is >= int.MinValue and <= int.MaxValue ? (int)d : null;

    public double? Number => Kind == QuestNodeKind.Number && double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    public string? TextOnly => Kind == QuestNodeKind.Text ? Text : null;
    public bool IsTrue => Kind == QuestNodeKind.Bool && Text == "true";

    /// <exception cref="JsonException">The text is not JSON; LineNumber is the line, from 0.</exception>
    public static QuestNode Parse(ReadOnlySpan<byte> utf8)
    {
        var lineStarts = new List<int> { 0 };
        for (var i = 0; i < utf8.Length; i++) if (utf8[i] == '\n') lineStarts.Add(i + 1);
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        reader.Read();
        var root = Value(ref reader, lineStarts);
        reader.Read();   // throws when more follows
        return root;
    }

    /// <summary>The root of a file, or null and what is wrong with it: its line, and one of the texts "notUtf8" and "syntax", which the rules
    /// of the quest file and of the ship file both have, with its part.</summary>
    public static QuestNode? Read(ReadOnlySpan<byte> bytes, out (int Line, string Text, string Part) mistake)
    {
        mistake = default;
        if (bytes.StartsWith(Encoding.UTF8.Preamble)) bytes = bytes[Encoding.UTF8.Preamble.Length..];
        if (!System.Text.Unicode.Utf8.IsValid(bytes)) { mistake = (1, "notUtf8", ""); return null; }
        try { return Parse(bytes); }
        catch (JsonException e)
        {
            var end = e.Message.IndexOf(" LineNumber:", StringComparison.Ordinal);   // .NET counts from 0; the line is in the message already
            mistake = ((int)(e.LineNumber ?? 0) + 1, "syntax", (end < 0 ? e.Message : e.Message[..end]).TrimEnd('.'));
            return null;
        }
    }

    static int LineOf(ref Utf8JsonReader reader, List<int> lineStarts)
    {
        var at = lineStarts.BinarySearch((int)reader.TokenStartIndex);
        return at >= 0 ? at + 1 : ~at;
    }

    static string TextOf(ref Utf8JsonReader reader, int line)
    {
        try { return reader.GetString()!; }
        catch (InvalidOperationException) { throw new JsonException("a text has half of a \\u pair", null, line - 1, null); }
    }

    static QuestNode Value(ref Utf8JsonReader reader, List<int> lineStarts)
    {
        var line = LineOf(ref reader, lineStarts);
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject:
                var entry = new QuestNode(QuestNodeKind.Object, line);
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    var nameLine = LineOf(ref reader, lineStarts);
                    var name = TextOf(ref reader, nameLine);
                    reader.Read();
                    entry.Fields.Add((name, nameLine, Value(ref reader, lineStarts)));
                }
                return entry;
            case JsonTokenType.StartArray:
                var list = new QuestNode(QuestNodeKind.List, line);
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) list.Items.Add(Value(ref reader, lineStarts));
                return list;
            case JsonTokenType.String: return new(QuestNodeKind.Text, line, TextOf(ref reader, line));
            case JsonTokenType.Number: return new(QuestNodeKind.Number, line, Encoding.UTF8.GetString(reader.ValueSpan));
            case JsonTokenType.True: return new(QuestNodeKind.Bool, line, "true");
            case JsonTokenType.False: return new(QuestNodeKind.Bool, line, "false");
            default: return new(QuestNodeKind.Null, line);
        }
    }
}

/// <summary>Checks a quest file against <see cref="QuestFileRules"/>.</summary>
internal sealed partial class QuestFileReader
{
    /// <summary>An entry other entries can refer to: the kind (its shape), its name or number, and where it is.</summary>
    sealed record Defined(string Kind, string Name, QuestNode Entry, QuestNode Key);

    readonly List<QuestFileProblem> problems = [];
    readonly List<Defined> defined = [];
    readonly List<(QuestNode Value, QuestField Field, string At)> references = [];
    readonly List<(QuestNode Value, QuestField Field, string At)> texts = [];

    /// <summary>The mistakes and warnings of the file, sorted by line, and the model when there are no mistakes.</summary>
    public static (List<QuestFileProblem> Problems, QuestFileModel? Model) Read(ReadOnlySpan<byte> bytes)
    {
        var reader = new QuestFileReader();
        QuestFileModel? model = null;
        if (reader.Parse(bytes) is { } root)
        {
            reader.Walk(root, "file", "", "");
            foreach (var (value, field, at) in reader.references) reader.Resolve(value, field, at);
            foreach (var (value, field, at) in reader.texts) reader.CheckAliases(value, field, at);
            if (root.Kind == QuestNodeKind.Object) reader.CheckRules(root);
            if (reader.problems.All(p => p.IsWarning)) model = QuestFileModel.From(root);
        }
        return (reader.problems.OrderBy(p => p.Line).ToList(), model);
    }

    QuestNode? Parse(ReadOnlySpan<byte> bytes)
    {
        var root = QuestNode.Read(bytes, out var mistake);
        if (root == null) Add(mistake.Line, "", mistake.Text, mistake.Part);
        return root;
    }

    void Add(int line, string at, string text, params object[] parts) => problems.Add(Problem(line, at, text, parts));

    /// <summary>A problem with one of the texts of <see cref="QuestFileRules.Texts"/>; at = where it is in words.</summary>
    internal static QuestFileProblem Problem(int line, string at, string text, params object[] parts)
    {
        var (what, fix) = QuestFileRules.Texts[text];
        return new(line, QuestFileRules.Warnings.Contains(text),
            $"{(at == "" ? "" : at + ": ")}{Fill(what, parts)}. Fix: {Fill(fix, parts)}.");
    }

    /// <summary>A text with its parts in the places {0}, {1}... Not string.Format: some texts show braces of the file itself.</summary>
    internal static string Fill(string form, object[] parts) => PartPattern().Replace(form,
        m => GameData.Printable(Convert.ToString(parts[m.Groups[1].Value[0] - '0'], CultureInfo.InvariantCulture)!));

    internal static string Quote(string name) => $"\"{GameData.Printable(name)}\"";
    internal static string Join(string at, string name) => at == "" ? name : $"{at}, {name}";
    static string List(IEnumerable<string> names, string last)
    {
        var all = names.ToList();
        return all.Count < 2 ? string.Concat(all) : $"{string.Join(", ", all.SkipLast(1))} {last} {all[^1]}";
    }

    // ---- the shape of the file: fields, types, limits ----

    /// <summary>Checks one entry. at = where it is in words; holder = the field it is in, for an entry without a title.</summary>
    void Walk(QuestNode node, string shapeName, string at, string holder)
    {
        var shape = QuestFileRules.Shapes[shapeName];
        var self = holder == "" ? at : Join(at, Quote(holder));
        if (shape.Title == null && at == "") at = self;     // "plugin", "file"; but stage 40, "killed" without "when"
        if (node.Kind != QuestNodeKind.Object) { WrongType(node, QuestFieldKind.Object, self); return; }

        foreach (var (name, line, value) in node.Fields)
        {
            var field = shape.Fields.FirstOrDefault(f => f.Name == name);
            if (field == null)
            {
                var known = shape.Fields.Select(f => f.Name).ToList();
                Add(line, self, "unknown", name, Closest(name, known) is { } near ? Quote(near) : "one of " + List(known.Select(Quote), "and"));
            }
            else if (!ReferenceEquals(node[name], value))
                Add(line, self, "repeated", name, node.Fields.First(f => f.Name == name).Line);
            else CheckField(value, field, at);
        }
        foreach (var field in shape.Fields.Where(f => node[f.Name] == null))
            if (field.Required) Add(node.Line, self, "missing", field.Name, Example(field));
            else if (field.NeededWith is { } other && node[other] != null) Add(node.Line, self, "neededWith", field.Name, Example(field), other);
        if (shape.OneOf is { } choices)
        {
            var there = node.Fields.Select(f => f.Name).Where(choices.Contains).Distinct().Select(Quote).ToList();
            if (there.Count == 0) Add(node.Line, self, "needsOne", List(choices.Select(Quote), "or"));
            else if (there.Count > 1) Add(node.Line, self, "onlyOne", List(there, "and"));
        }
        foreach (var field in shape.Fields)
            if (field.With is { } with && node.Fields.FirstOrDefault(f => f.Name == field.Name) is { Value: not null } it
                && (field.WithValue == null ? node[with] == null : node[with]?.TextOnly is { } kind && kind != field.WithValue))
                Add(it.Line, self, "onlyWith", field.Name, field.WithValue == null ? Quote(with) : $"{Quote(with)}: {Quote(field.WithValue)}");
        if (shape.Defines && node[shape.Key!] is { } key) Define(shapeName, node, key, self);
    }

    void CheckField(QuestNode value, QuestField field, string at)
    {
        var here = Join(at, Quote(field.Name));
        if (field.Kind == QuestFieldKind.Map)
        {
            if (value.Kind != QuestNodeKind.Object) { WrongType(value, field.Kind, here); return; }
            foreach (var (name, line, property) in value.Fields)
            {
                var label = Join(at, $"{QuestFileRules.Shapes[field.Of!].Title} {Quote(name)}");
                if (!IdPattern().IsMatch(name)) Add(line, here, "id", name);
                else if (!ReferenceEquals(value[name], property)) Add(line, here, "repeated", name, value.Fields.First(f => f.Name == name).Line);
                else Walk(property, field.Of!, label, "");
            }
        }
        else if (!field.List)
        {
            if (field.Kind == QuestFieldKind.Object) Walk(value, field.Of!, at, field.Name);
            else CheckValue(value, field, here);
        }
        else if (value.Kind != QuestNodeKind.List) Add(value.Line, here, "type", KindOf(value), QuestFileRules.AList.Name, QuestFileRules.AList.Example);
        else
        {
            if (value.Items.Count < field.AtLeast) Add(value.Line, here, "few", field.AtLeast);
            if (value.Items.Count > field.AtMost) Add(value.Line, here, "many", value.Items.Count, field.AtMost, value.Items.Count - field.AtMost);
            for (var i = 0; i < value.Items.Count; i++)
                if (field.Kind != QuestFieldKind.Object) CheckValue(value.Items[i], field, here);
                else if (Label(value.Items[i], field, i) is { } label) Walk(value.Items[i], field.Of!, Join(at, label), "");
                else Walk(value.Items[i], field.Of!, at, field.Name);
        }
    }

    /// <summary>An entry of a list in words: stage 40, character "Clerk", or by its place when it has no name.</summary>
    static string? Label(QuestNode entry, QuestField field, int index)
    {
        var shape = QuestFileRules.Shapes[field.Of!];
        if (shape.Title == null) return null;
        var key = shape.Key == null ? null : entry[shape.Key];
        return key switch
        {
            { Kind: QuestNodeKind.Text } => $"{shape.Title} {Quote(key.Text)}",
            { Kind: QuestNodeKind.Number } => $"{shape.Title} {key.Text}",
            _ => shape.Key == null || shape.Title == "choice" ? $"{shape.Title} {index + 1}" : $"entry {index + 1} of {Quote(field.Name)}",
        };
    }

    void CheckValue(QuestNode value, QuestField field, string at)
    {
        var numbers = field.Kind == QuestFieldKind.Ref && QuestFileRules.Refs[field.Of!].Numbers;
        var kind = numbers ? QuestFieldKind.Whole : field.Kind;
        switch (kind)
        {
            case QuestFieldKind.Bool:
                if (value.Kind != QuestNodeKind.Bool) WrongType(value, kind, at);
                return;
            case QuestFieldKind.Number:
                if (value.Number == null) WrongType(value, kind, at);
                return;
            case QuestFieldKind.Whole:
                if (value.Number is not { } number || Math.Floor(number) != number) WrongType(value, kind, at);
                else if (numbers) references.Add((value, field, at));
                else if (field.Name != "questFile" && (value.Whole is not { } whole || whole < field.Min || whole > field.Max))
                    Add(value.Line, at, "range", value.Text, field.Min, field.Max);
                return;
        }
        if (value.Kind != QuestNodeKind.Text) { WrongType(value, kind, at); return; }
        if (string.IsNullOrWhiteSpace(value.Text)) { Add(value.Line, at, field.Required || field.List ? "empty" : "emptyOptional"); return; }
        switch (kind)
        {
            case QuestFieldKind.Text: texts.Add((value, field, at)); break;
            case QuestFieldKind.Papyrus when value.Text.AsSpan().IndexOfAny('\r', '\n') >= 0: Add(value.Line, at, "oneLine"); break;
            case QuestFieldKind.Id when !IdPattern().IsMatch(value.Text): Add(value.Line, at, "id", value.Text); break;
            case QuestFieldKind.Script when !ScriptPattern().IsMatch(value.Text): Add(value.Line, at, "scriptName", value.Text); break;
            case QuestFieldKind.Plugin when !GameData.IsPlainPluginName(value.Text): Add(value.Line, at, "pluginPlain", value.Text); break;
            case QuestFieldKind.Choice when !field.Values!.Contains(value.Text):
                Add(value.Line, at, "value", value.Text, List(field.Values!.Select(Quote), "or"));
                break;
            case QuestFieldKind.Ref: references.Add((value, field, at)); break;
        }
    }

    void WrongType(QuestNode value, QuestFieldKind kind, string at)
    {
        var (name, example) = QuestFileRules.Kinds[kind];
        Add(value.Line, at, "type", KindOf(value), name, example);
    }

    internal static string KindOf(QuestNode value) => value.Kind switch
    {
        QuestNodeKind.Object => QuestFileRules.Kinds[QuestFieldKind.Object].Name,
        QuestNodeKind.List => QuestFileRules.AList.Name,
        QuestNodeKind.Text => QuestFileRules.Kinds[QuestFieldKind.Text].Name,
        QuestNodeKind.Number => $"the number {value.Text}",
        QuestNodeKind.Bool => value.Text,
        _ => "null",
    };

    static string Example(QuestField field)
    {
        if (field.List) return QuestFileRules.AList.Example;
        if (field.Name == "questFile") return QuestFileRules.Version.ToString(CultureInfo.InvariantCulture);
        return field.Kind == QuestFieldKind.Choice ? List(field.Values!.Select(Quote), "or") : QuestFileRules.Kinds[field.Kind].Example;
    }

    // ---- names and references ----

    void Define(string kind, QuestNode entry, QuestNode key, string at)
    {
        at = Join(at, Quote(QuestFileRules.Shapes[kind].Key!));
        if (key.Kind == QuestNodeKind.Number)
        {
            if (key.Whole is not { } number) return;
            var name = number.ToString(CultureInfo.InvariantCulture);
            if (defined.FirstOrDefault(d => d.Kind == kind && d.Name == name) is { } same)
                Add(key.Line, "", "numberTwice", kind, number, same.Key.Line);
            else defined.Add(new(kind, name, entry, key));
            return;
        }
        if (key.Kind != QuestNodeKind.Text) return;
        if (SameName(key.Text, QuestFileRules.Player)) Add(key.Line, at, "reserved", key.Text);
        else if (defined.FirstOrDefault(d => d.Key.Kind == QuestNodeKind.Text && SameName(d.Name, key.Text)) is { } twin)
            Add(key.Line, at, "idTwice", key.Text, twin.Key.Line);
        else defined.Add(new(kind, key.Text, entry, key));
    }

    static bool SameName(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    static bool IsNew(QuestNode character) => character["template"] != null;
    static int GroupSize(QuestNode character) => character["count"]?.Whole ?? 1;

    static bool Fits(Defined d, QuestRef kind) => kind.Kinds.Contains(d.Kind) && kind.Only switch
    {
        "new" => IsNew(d.Entry),
        "one" => GroupSize(d.Entry) == 1,
        "marker" => d.Kind != "place" || d.Entry["marker"] != null,
        _ => true,
    };

    /// <summary>The aliases BuildKit makes for one entry: a character of the game, an item or a place has the entry's name; a
    /// new character has its number after it (as <see cref="Quests.SpawnedAliases"/> names a group); a place with a marker
    /// has a second one.</summary>
    static IEnumerable<string> AliasNames(Defined d) => d.Kind switch
    {
        "character" when IsNew(d.Entry) => Enumerable.Range(1, Math.Clamp(GroupSize(d.Entry), 1, QuestFileRules.MaxCount)).Select(i => $"{d.Name}{i:D2}"),
        "character" or "item" => [d.Name],
        "place" => d.Entry["marker"] != null ? [d.Name, d.Name + "Marker"] : [d.Name],
        _ => [],
    };

    List<string> Allowed(string refName)
    {
        var kind = QuestFileRules.Refs[refName];
        var names = refName == "alias" ? defined.SelectMany(AliasNames) : defined.Where(d => Fits(d, kind)).Select(d => d.Name);
        return [.. kind.Also ?? [], .. names];
    }

    void Resolve(QuestNode value, QuestField field, string at)
    {
        var kind = QuestFileRules.Refs[field.Of!];
        var name = kind.Numbers ? value.Whole?.ToString(CultureInfo.InvariantCulture) ?? value.Text : value.Text;
        var allowed = Allowed(field.Of!);
        if (allowed.Contains(name))
        {
            if (kind.Numbers && value.Whole > field.Max) Add(value.Line, at, "highStage", name, field.Max);
            return;
        }
        var shown = Offer(name, allowed);
        if (!kind.Numbers && defined.FirstOrDefault(d => d.Key.Kind == QuestNodeKind.Text && d.Name == name) is { } other)
            Add(value.Line, at, "wrongKind", name, Describe(other), kind.Needs, allowed.Count == 0 ? kind.Needs : "one of " + shown);
        else if (!kind.OrGame)
            Add(value.Line, at, allowed.Count == 0 ? "noneThere" : "notThere", kind.What, name, shown, kind.Lists);
    }

    /// <summary>Up to eight of the names, the ones closest to what was written.</summary>
    static string Offer(string written, List<string> names) =>
        string.Join(", ", names.Count <= 8 ? names : names.OrderBy(n => Distance(written, n)).Take(8));

    static string Describe(Defined d) => d.Kind switch
    {
        "character" when !IsNew(d.Entry) => "a character of the game",
        "character" => GroupSize(d.Entry) == 1 ? "a new character" : $"a group of {GroupSize(d.Entry)} characters",
        "place" => d.Entry["marker"] == null ? "a place without a \"marker\"" : "a place",
        "quest" => "the quest",
        "item" => "an item",
        _ => "a " + d.Kind,
    };

    void CheckAliases(QuestNode text, QuestField field, string at)
    {
        foreach (Match m in AliasPattern().Matches(text.Text))
        {
            var names = Allowed("alias");
            if (!field.Tags) Add(text.Line, at, "noTags", m.Value);
            else if (!names.Contains(m.Groups[1].Value)) Add(text.Line, at, "textAlias", m.Groups[1].Value, Offer(m.Groups[1].Value, names));
        }
    }

    // ---- what the table can't say ----

    void CheckRules(QuestNode root)
    {
        if (root["questFile"]?.Number is { } version && version != QuestFileRules.Version)
            Add(root["questFile"]!.Line, Quote("questFile"), "version", QuestFileRules.Version, root["questFile"]!.Text);
        var plugin = root["plugin"]?["file"];
        if (plugin?.TextOnly is { } file && GameData.IsPlainPluginName(file)) CheckPluginName(file, plugin.Line);
        CheckMasters(root, plugin?.TextOnly);
        CheckMadeNames(root);

        foreach (var place in Entries(root, "place"))
            if (Items(place.Entry["keywords"]).Count + Items(place.Entry["markerTypes"]).Count == 0)
                Add(place.Entry.Line, place.At, "placeAny");
        foreach (var message in Entries(root, "message"))
            if (message.Entry["text"]?.TextOnly?.Contains('%') == true)
                Add(message.Entry["text"]!.Line, Join(message.At, Quote("text")), "percent");
        foreach (var conversation in Entries(root, "conversation")) CheckConversation(conversation.Entry, conversation.At);
        foreach (var scene in Entries(root, "scene")) CheckScene(root, scene.Entry, scene.At);

        foreach (var stage in Entries(root, "stage").Where(s => s.Entry["end"] != null))
            foreach (var action in Items(stage.Entry["do"]))
                if (action["startScene"] != null) Add(action.Line, Join(stage.At, Quote("startScene")), "sceneAtEnd");
                else if (action["place"] != null) Add(action.Line, Join(stage.At, Quote("place")), "placeAtEnd");

        foreach (var stage in Entries(root, "stage").Where(s => defined.Any(d => d.Entry == s.Entry)))   // not one whose number is taken
            if (stage.Entry["when"]?["after"] is { Whole: { } after } self && after == stage.Entry["stage"]?.Whole)
                Add(self.Line, Join(stage.At, Quote("after")), "afterSelf");

        var stages = Items(root["stages"]);
        if (stages.Count > 0 && stages.All(s => s["end"] == null)) Add(root["stages"]!.Line, Quote("stages"), "noEnding");
        CheckReach(root);
    }

    /// <summary>Warns about what the quest needs and never gets. Only in a file without mistakes, because a mistake may be the reason,
    /// and without code of the modder's own, because that code may do it.</summary>
    void CheckReach(QuestNode root)
    {
        var actions = Items(root["stages"]).SelectMany(s => Items(s["do"])).ToList();
        if (problems.Any(p => !p.IsWarning) || Items(root["scripts"]).Count > 0 || actions.Any(a => a["papyrus"] != null)) return;
        void Warn(string shape, string text, Func<QuestNode, string, bool> there)
        {
            foreach (var (entry, at) in Entries(root, shape))
                if (!there(entry, entry["id"]!.Text)) Add(entry.Line, at, text, entry["id"]!.Text);
        }
        bool Done(string action, string id) => actions.Any(a => a[action]?.Text == id);
        Warn("item", "notGiven", (item, id) => item["carriedBy"] != null || Done("give", id));
        Warn("character", "notBrought", (character, id) => !IsNew(character) || Done("bring", id));
        Warn("terminal", "notPlaced", (_, id) => Done("place", id));

        var set = Items(root["conversations"]).SelectMany(c => Items(c["choices"])).Concat(Items(root["terminals"]).SelectMany(t => Items(t["entries"])))
            .Concat(Items(root["scenes"])).Select(s => s["stage"]?.Whole).ToHashSet();
        foreach (var (entry, at) in Entries(root, "stage"))
            if (entry["when"] == null && !set.Contains(entry["stage"]!.Whole)) Add(entry.Line, at, "notSet");
    }

    static List<QuestNode> Items(QuestNode? list) => list?.Kind == QuestNodeKind.List ? list.Items : [];

    /// <summary>The entries of one shape in its list at the top of the file, each with its words for a message.</summary>
    static IEnumerable<(QuestNode Entry, string At)> Entries(QuestNode root, string shape)
    {
        var field = QuestFileRules.Shapes["file"].Fields.First(f => f.Of == shape);
        return Items(root[field.Name]).Select((entry, i) => (entry, Label(entry, field, i)!)).Where(e => e.entry.Kind == QuestNodeKind.Object);
    }

    /// <summary>The official plugin that a name without .esm is, or ends in; null when there is none.</summary>
    internal static string? OfficialName(string stem) =>
        QuestFileRules.OfficialEndings.FirstOrDefault(o => stem.EndsWith(o, StringComparison.OrdinalIgnoreCase))
        ?? (OfficialCreation().Match(stem) is { Success: true, Value: var creation } ? creation : null);

    void CheckPluginName(string file, int line)
    {
        var at = Join(Quote("plugin"), Quote("file"));
        var stem = Path.GetFileNameWithoutExtension(file);
        if (!SameName(Path.GetExtension(file), ".esm")) Add(line, at, "pluginEsm", file, stem);
        else if (stem.Contains(' ')) Add(line, at, "pluginSpace", file, stem.Replace(" ", "") + ".esm");
        else if (OfficialName(stem) is { } official)
        {
            if (official.Length == stem.Length) Add(line, at, "pluginGame", file);
            else Add(line, at, "pluginEnding", file, official, stem);
        }
        else if (stem.StartsWith(QuestFileRules.BlueprintStart, StringComparison.OrdinalIgnoreCase)) Add(line, at, "pluginBlueprint", file);
    }

    void CheckMasters(QuestNode root, string? plugin)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var master in Items(root["masters"]).Where(m => m.TextOnly != null))
            if (!seen.Add(master.Text)) Add(master.Line, Quote("masters"), "masterTwice", master.Text);
            else if (plugin != null && SameName(plugin, master.Text)) Add(master.Line, Quote("masters"), "masterSelf", master.Text);
    }

    /// <summary>Names BuildKit makes itself (Thief01, HideoutMarker, Records_Menu, Options) that an entry already has.</summary>
    void CheckMadeNames(QuestNode root)
    {
        var made = defined.SelectMany(d => (d.Kind == "terminal" ? [d.Name + "_Menu"] : AliasNames(d).Where(n => n != d.Name)).Select(n => (Name: n, d.Key.Line))).ToList();
        if (root["debugOption"] is { } debug) made.AddRange([(QuestFileRules.DebugOption, debug.Line), (QuestFileRules.OptionGroup, debug.Line)]);
        foreach (var d in defined.Where(d => d.Key.Kind == QuestNodeKind.Text))
            if (made.FirstOrDefault(m => SameName(m.Name, d.Name)) is { Name: not null } taken)
                Add(d.Key.Line, Quote(QuestFileRules.Shapes[d.Kind].Key!), "idMade", d.Name, taken.Line);
    }

    void CheckConversation(QuestNode conversation, string at)
    {
        var choices = Items(conversation["choices"]);
        var ids = new List<QuestNode>();
        foreach (var choice in choices)
        {
            if (choice["id"] is { Kind: QuestNodeKind.Text } id)
            {
                if (ids.FirstOrDefault(i => SameName(i.Text, id.Text)) is { } twin)
                    Add(id.Line, Join(Join(at, $"choice {Quote(id.Text)}"), Quote("id")), "idTwice", id.Text, twin.Line);
                ids.Add(id);
            }
            if (choice["stage"] != null && choice["goodbye"]?.IsTrue == true) Add(choice["goodbye"]!.Line, at, "stageAndGoodbye");
        }
        if (choices.Count > 0 && choices.All(c => c["stage"] == null && c["goodbye"]?.IsTrue != true))
            Add(conversation["choices"]!.Line, at, "noWayOut");
    }

    void CheckScene(QuestNode root, QuestNode scene, string at)
    {
        if (scene["first"]?.TextOnly is { } first && scene["second"]?.TextOnly is { } second)
        {
            if (first == second) Add(scene["second"]!.Line, at, "sameTwo");
            else foreach (var line in Items(scene["lines"]))
                if (line["by"]?.TextOnly is { } by && by != first && by != second && Allowed("oneCharacter").Contains(by))
                    Add(line["by"]!.Line, at, "notInScene", by, first, second);
        }
        if (scene["id"]?.TextOnly is { } id && scene["start"] == null
            && !Items(root["stages"]).SelectMany(s => Items(s["do"])).Any(a => a["startScene"]?.TextOnly == id))
            Add(scene.Line, at, "sceneNotStarted", id);
    }

    // ---- close names ----

    /// <summary>The name that was probably meant: at most a third of its letters differ (at least one may).</summary>
    internal static string? Closest(string written, IEnumerable<string> names) =>
        names.Where(n => Math.Abs(n.Length - written.Length) <= Math.Max(1, n.Length / 3)).Select(n => (Name: n, Off: Distance(written, n))).Where(n => n.Off <= Math.Max(1, n.Name.Length / 3))
            .OrderBy(n => n.Off).Select(n => n.Name).FirstOrDefault();

    /// <summary>How many letters to add, take out or change to get from one name to the other, in any case.</summary>
    static int Distance(string a, string b)
    {
        (a, b) = (a.ToLowerInvariant(), b.ToLowerInvariant());
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var corner = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
                (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[^1];
    }

    [GeneratedRegex(@"\{([0-9])\}")]
    private static partial Regex PartPattern();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*\z")]
    internal static partial Regex IdPattern();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*(:[A-Za-z][A-Za-z0-9_]*)*\z")]
    private static partial Regex ScriptPattern();

    // <Alias=Clerk>, and the forms with a part of the name, such as <Alias.ShortName=Clerk>.
    [GeneratedRegex(@"<Alias(?:\.\w+)?=([^<>]*)>", RegexOptions.IgnoreCase)]
    internal static partial Regex AliasPattern();

    // The game's own Creations are named SFBGS001.esm and so on.
    [GeneratedRegex(@"SFBGS[0-9A-F]{3}\z", RegexOptions.IgnoreCase)]
    private static partial Regex OfficialCreation();
}

// ---- the model: what the builder works from. Made only from a file without mistakes. ----

internal sealed record QuestFileMaster(int Line, string File);
internal sealed record QuestFileCharacter(int Line, string Id, string? GameCharacter, string? Template, string? Name, int Count);
internal sealed record QuestFileItem(int Line, string Id, bool IsSlate, string Shape, string Name, string Text, string? HeaderLeft,
    string? HeaderRight, string? CarriedBy, bool QuestItem);
internal sealed record QuestFileTerminal(int Line, string Id, string Shape, string Name, List<QuestFileEntry> Entries);
internal sealed record QuestFileEntry(int Line, string Title, string Text, ushort? Stage);
internal sealed record QuestFilePlace(int Line, string Id, List<string> Keywords, List<string> MarkerTypes, string? Marker);
internal sealed record QuestFileMessage(int Line, string Id, string Text, uint Seconds);
internal sealed record QuestFileStage(int Line, ushort Stage, string? Log, QuestFileWhen? When, List<QuestFileAction> Do, StageEnd End);
/// <summary>What sets a stage. Kind is the field's name (arrives, read, has, killed) and Name what it holds.</summary>
internal sealed record QuestFileWhen(int Line, string Kind, string Name, int Count, ushort? After);
/// <summary>One action of a stage. Kind is the field's name (show, give, pay...); Name holds a name or the Papyrus line, Number an
/// objective or an amount.</summary>
internal sealed record QuestFileAction(int Line, string Kind, string? Name, int Number, bool Fight);
internal sealed record QuestFileObjective(int Line, ushort Objective, string Text, List<string> Targets);
internal sealed record QuestFileConversation(int Line, string Id, string Speaker, string TalkMenu, List<ushort> Done, List<ushort> NotDone,
    List<string> Opening, List<QuestFileChoice> Choices);
internal sealed record QuestFileChoice(int Line, string? Id, string Player, string Reply, ushort? Stage, bool Goodbye);
internal sealed record QuestFileScene(int Line, string Id, string First, string Second, List<(string By, string Text)> Lines,
    bool StartsWithQuest, ushort? Stage);
internal sealed record QuestFileScript(int Line, string Name, string On, List<QuestFileProperty> Properties);
/// <summary>A script property. Kind is the field's name (record, alias, int, float, bool, text); Value the text, or the number
/// or true/false as written.</summary>
internal sealed record QuestFileProperty(int Line, string Name, string Kind, string Value);

internal sealed record QuestFileModel(string Plugin, PluginStyle Style, string Author, string Description, List<QuestFileMaster> Masters, string Prefix,
    int QuestLine, string QuestId, string QuestName, string? QuestType, bool StartsWithGame, string? DebugGroup,
    List<QuestFileCharacter> Characters, List<QuestFileItem> Items, List<QuestFileTerminal> Terminals, List<QuestFilePlace> Places,
    List<QuestFileMessage> Messages, List<QuestFileStage> Stages, List<QuestFileObjective> Objectives,
    List<QuestFileConversation> Conversations, List<QuestFileScene> Scenes, List<QuestFileScript> Scripts)
{
    /// <summary>How long a message stays when the file doesn't say, in seconds (as <see cref="BuildKit.Messages.Hud"/>).</summary>
    const uint MessageSeconds = 2;

    /// <summary>The name is a record this file makes: an entry's id, or the debug option.</summary>
    public bool IsOwnRecord(string name) => name == QuestId || (DebugGroup != null && name == QuestFileRules.DebugOption)
        || Characters.Any(c => c.Id == name) || Items.Any(i => i.Id == name) || Terminals.Any(t => t.Id == name)
        || Messages.Any(m => m.Id == name) || Conversations.Any(c => c.Id == name) || Scenes.Any(s => s.Id == name);

    internal static QuestFileModel From(QuestNode root)
    {
        static string S(QuestNode n, string field) => n[field]!.Text;
        static string? T(QuestNode n, string field) => n[field]?.Text;
        static ushort? Number(QuestNode n, string field) => (ushort?)n[field]?.Whole;
        static List<T2> All<T2>(QuestNode n, string field, Func<QuestNode, T2> make) => n[field]?.Items.Select(make).ToList() ?? [];
        static List<string> Names(QuestNode n, string field) => All(n, field, i => i.Text);

        var (plugin, quest) = (root["plugin"]!, root["quest"]!);
        return new(S(plugin, "file"), Enum.Parse<PluginStyle>(T(plugin, "style") ?? "light", ignoreCase: true), S(plugin, "author"),
            T(plugin, "description") ?? "", All(root, "masters", n => new QuestFileMaster(n.Line, n.Text)), S(root, "prefix"),
            quest.Line, S(quest, "id"), S(quest, "name"), T(quest, "type"), quest["startsWithGame"]?.IsTrue ?? true,
            root["debugOption"] is { } debug ? S(debug, "group") : null,
            All(root, "characters", n => new QuestFileCharacter(n.Line, S(n, "id"), T(n, "gameCharacter"), T(n, "template"), T(n, "name"), n["count"]?.Whole ?? 1)),
            All(root, "items", n => new QuestFileItem(n.Line, S(n, "id"), S(n, "kind") == "slate", S(n, "shape"), S(n, "name"), S(n, "text"),
                T(n, "headerLeft"), T(n, "headerRight"), T(n, "carriedBy"), n["questItem"]?.IsTrue == true)),
            All(root, "terminals", n => new QuestFileTerminal(n.Line, S(n, "id"), S(n, "shape"), S(n, "name"),
                All(n, "entries", e => new QuestFileEntry(e.Line, S(e, "title"), S(e, "text"), Number(e, "stage"))))),
            All(root, "places", n => new QuestFilePlace(n.Line, S(n, "id"), Names(n, "keywords"), Names(n, "markerTypes"), T(n, "marker"))),
            All(root, "messages", n => new QuestFileMessage(n.Line, S(n, "id"), S(n, "text"), (uint?)n["seconds"]?.Whole ?? MessageSeconds)),
            All(root, "stages", n => new QuestFileStage(n.Line, Number(n, "stage")!.Value, T(n, "log"), n["when"] is { } when ? When(when) : null,
                All(n, "do", Action), T(n, "end") switch { "complete" => StageEnd.CompleteQuest, "fail" => StageEnd.FailQuest, _ => StageEnd.None })),
            All(root, "objectives", n => new QuestFileObjective(n.Line, Number(n, "objective")!.Value, S(n, "text"), Names(n, "targets"))),
            All(root, "conversations", n => new QuestFileConversation(n.Line, S(n, "id"), S(n, "speaker"), S(n, "talkMenu"),
                n["if"] is { } done ? All(done, "done", i => (ushort)i.Whole!) : [], n["if"] is { } not ? All(not, "notDone", i => (ushort)i.Whole!) : [],
                Names(n, "opening"), All(n, "choices", c => new QuestFileChoice(c.Line, T(c, "id"), S(c, "player"), S(c, "reply"),
                    Number(c, "stage"), c["goodbye"]?.IsTrue == true)))),
            All(root, "scenes", n => new QuestFileScene(n.Line, S(n, "id"), S(n, "first"), S(n, "second"),
                All(n, "lines", l => (S(l, "by"), S(l, "text"))), n["start"] != null, Number(n, "stage"))),
            All(root, "scripts", n => new QuestFileScript(n.Line, S(n, "name"), S(n, "on"),
                n["properties"]?.Fields.Select(p => new QuestFileProperty(p.Line, p.Name, p.Value.Fields[0].Name, p.Value.Fields[0].Value.Text)).ToList() ?? [])));

        static QuestFileWhen When(QuestNode n)
        {
            var it = n.Fields.First(f => QuestFileRules.Shapes["when"].OneOf!.Contains(f.Name));
            return new(n.Line, it.Name, it.Value.Text, n["count"]?.Whole ?? 1, Number(n, "after"));
        }

        static QuestFileAction Action(QuestNode n)
        {
            var it = n.Fields.First(f => QuestFileRules.Shapes["action"].OneOf!.Contains(f.Name));
            return new(n.Line, it.Name, it.Value.TextOnly, it.Value.Whole ?? 0, n["fight"]?.IsTrue == true);
        }
    }
}

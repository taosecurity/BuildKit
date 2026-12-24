// Reads a ship file: the JSON with the line of each value, the checks of ShipFileRules.cs, and what the file says. Every
// mistake is reported in one run. The game's records are not looked at here: that is the second pass (ShipParts.cs).
using System.Globalization;
using System.Text.RegularExpressions;
using Mutagen.Bethesda.Plugins;
using Noggog;

namespace BuildKit;

/// <summary>Red, green and blue from 0 to 1 for each of the three colors; null = the part's default color.</summary>
internal sealed record ShipPaint(P3Float?[] Colors)
{
    /// <summary>Which colors are set, as the game stores it: 1 for the first, 2 for the second, 4 for the third.</summary>
    public int Mask => Colors.Select((c, i) => c == null ? 0 : 1 << i).Sum();
}

internal sealed record ShipPart(int Line, int Id, FormKey Part, P3Float Position, P3Float Rotation, ShipPaint? Paint);

internal sealed record ShipDecoration(FormKey Item, P3Float Position, P3Float Rotation, float Scale);

internal sealed record ShipModel(string Name, int NameLine, int?[] WeaponGroups, int WeaponLine, int PartsLine, IReadOnlyList<ShipPart> Parts,
    int DecorationsLine, IReadOnlyList<ShipDecoration> Decorations);

/// <summary>Checks a ship file against <see cref="ShipFileRules"/>.</summary>
internal sealed partial class ShipFileReader
{
    readonly List<ShipFileProblem> problems = [];

    /// <summary>The mistakes and warnings of the file, sorted by line, and what it says when there are no mistakes.</summary>
    public static (List<ShipFileProblem> Problems, ShipModel? Model) Read(ReadOnlySpan<byte> bytes)
    {
        var reader = new ShipFileReader();
        ShipModel? model = null;
        if (reader.Parse(bytes) is { } root && reader.RightVersion(root))
        {
            reader.Walk(root, "file", "");
            if (root.Kind == QuestNodeKind.Object) reader.CheckRules(root);
            if (reader.problems.All(p => p.IsWarning)) model = Model(root);
        }
        return (reader.problems.OrderBy(p => p.Line).ToList(), model);
    }

    QuestNode? Parse(ReadOnlySpan<byte> bytes)
    {
        var root = QuestNode.Read(bytes, out var mistake);
        if (root == null) Add(mistake.Line, "", mistake.Text, mistake.Part);
        return root;
    }

    /// <summary>Another version has other fields, so nothing else is worth reporting then.</summary>
    bool RightVersion(QuestNode root)
    {
        if (root["shipFile"] is not { Number: { } version } it || version == ShipFileRules.Version) return true;
        Add(it.Line, QuestFileReader.Quote("shipFile"), "version", ShipFileRules.Version, it.Text);
        return false;
    }

    void Add(int line, string at, string text, params object[] parts) => problems.Add(Problem(line, at, text, parts));

    /// <summary>A problem with one of the texts of <see cref="ShipFileRules.Texts"/>; at = where it is in words.</summary>
    internal static ShipFileProblem Problem(int line, string at, string text, params object[] parts)
    {
        var (what, fix) = ShipFileRules.Texts[text];
        return new(line, ShipFileRules.Warnings.Contains(text), $"{(at == "" ? "" : at + ": ")}{QuestFileReader.Fill(what, parts)}. Fix: {QuestFileReader.Fill(fix, parts)}.");
    }

    void Walk(QuestNode node, string shapeName, string at)
    {
        var shape = ShipFileRules.Shapes[shapeName];
        if (node.Kind != QuestNodeKind.Object) { WrongType(node, ShipFieldKind.Object, at); return; }
        foreach (var (name, line, value) in node.Fields)
        {
            if (shape.FirstOrDefault(f => f.Name == name) is not { } field)
                Add(line, at, "unknown", name, "one of " + string.Join(", ", shape.Select(f => QuestFileReader.Quote(f.Name))));
            else if (!ReferenceEquals(node[name], value))
                Add(line, at, "repeated", name, node.Fields.First(f => f.Name == name).Line);
            else CheckField(value, field, at);
        }
        foreach (var field in shape.Where(f => f.Required && node[f.Name] == null)) Add(node.Line, at, "missing", field.Name, Example(field));
    }

    void CheckField(QuestNode value, ShipField field, string at)
    {
        var here = QuestFileReader.Join(at, QuestFileReader.Quote(field.Name));
        if (!field.List) { CheckValue(value, field, here); return; }
        if (value.Kind == QuestNodeKind.Null && field.ListOrNull) return;
        if (value.Kind != QuestNodeKind.List) { Add(value.Line, here, "type", QuestFileReader.KindOf(value), QuestFileRules.AList.Name, Example(field)); return; }
        if (value.Items.Count < field.AtLeast || value.Items.Count > field.AtMost)
            Add(value.Line, here, "count", QuestFile.Count(value.Items.Count, "entry"), field.AtLeast == field.AtMost ? QuestFile.Count(field.AtLeast, "entry") : $"at least {QuestFile.Count(field.AtLeast, "entry")}");
        else
            for (var i = 0; i < value.Items.Count; i++)
                CheckValue(value.Items[i], field, field.Kind == ShipFieldKind.Object ? Label(value.Items[i], field, i) : here);
    }

    /// <summary>An entry in words: part 40, or by its place when it has no ID.</summary>
    static string Label(QuestNode entry, ShipField field, int index) =>
        field.Of == "part" && entry["id"]?.Number is { } id ? $"part {id.ToString(CultureInfo.InvariantCulture)}" : $"entry {index + 1} of {QuestFileReader.Quote(field.Name)}";

    void CheckValue(QuestNode value, ShipField field, string at)
    {
        if (value.Kind == QuestNodeKind.Null && field.OrNull) return;
        switch (field.Kind)
        {
            case ShipFieldKind.Object:
                Walk(value, field.Of!, at);
                return;
            case ShipFieldKind.Whole or ShipFieldKind.Number:
                if (value.Number is not { } number || (field.Kind == ShipFieldKind.Whole && Math.Floor(number) != number)) WrongType(value, field.Kind, at);
                else if (number < field.Min || number > field.Max || !double.IsFinite(number)) Add(value.Line, at, "range", value.Text, field.Min, field.Max);
                return;
            case ShipFieldKind.YesNo:
                if (value.Kind != QuestNodeKind.Bool) WrongType(value, field.Kind, at);
                return;
            case ShipFieldKind.Color when value.Kind == QuestNodeKind.List:
                if (value.Items.Count != 3 || value.Items.Any(i => i.Number is not (>= 0 and <= 1)))
                    Add(value.Line, at, "color", $"[{string.Join(", ", value.Items.Select(i => i.Kind == QuestNodeKind.Number ? i.Text : QuestFileReader.KindOf(i)))}]");
                return;
        }
        if (value.Kind != QuestNodeKind.Text) { WrongType(value, field.Kind, at); return; }
        if (field is { Kind: ShipFieldKind.Text, OrNull: true }) return;   // for people, so an empty one is as good as none
        if (string.IsNullOrWhiteSpace(value.Text)) { Add(value.Line, at, "empty"); return; }
        switch (field.Kind)
        {
            case ShipFieldKind.FormKey when FormKeyOf(value.Text) == null: Add(value.Line, at, "formKey", value.Text); break;
            case ShipFieldKind.Plugin when !IsPlugin(value.Text): Add(value.Line, at, "pluginName", value.Text); break;
            case ShipFieldKind.Color when !ColorPattern().IsMatch(value.Text): Add(value.Line, at, "color", value.Text); break;
        }
    }

    void WrongType(QuestNode value, ShipFieldKind kind, string at)
    {
        var (name, example) = ShipFileRules.Kinds[kind];
        Add(value.Line, at, "type", QuestFileReader.KindOf(value), name, example);
    }

    static string Example(ShipField field)
    {
        var one = field.Name == "shipFile" ? ShipFileRules.Version.ToString(CultureInfo.InvariantCulture) : field.Name == "rotation" ? "0" : ShipFileRules.Kinds[field.Kind].Example;
        if (field.List) one = $"[{string.Join(", ", Enumerable.Repeat(one, Math.Max(1, field.AtLeast)))}]";
        return (field.List ? field.ListOrNull : field.OrNull) ? one + ", or null" : one;
    }

    // ---- what the table can't say ----

    void CheckRules(QuestNode root)
    {
        if (root["name"] is { Kind: QuestNodeKind.Text } name)
        {
            if (name.Text.Length > ShipFileRules.MaxName) Add(name.Line, "\"name\"", "nameLong", name.Text.Length, ShipFileRules.MaxName);
            if (name.Text.Trim().Any(char.IsControl)) Add(name.Line, "\"name\"", "nameControl", name.Text.Trim());
        }
        if (Items(root["parts"]).Count is > ShipFileRules.MaxParts and var count) Add(root["parts"]!.Line, "", "tooManyParts", count, ShipFileRules.MaxParts);
        var lineOf = new Dictionary<double, int>();
        foreach (var part in Items(root["parts"]))
        {
            if (part["id"] is { Number: { } id } it && !lineOf.TryAdd(id, it.Line)) Add(it.Line, "", "idTwice", it.Text, lineOf[id]);
        }
        if (root["plugins"] is not { Kind: QuestNodeKind.List } list) return;
        var listed = list.Items.Select(i => i.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var used = Items(root["parts"]).Select(p => p["part"]).Concat(Items(root["decorations"]).Select(d => d["item"]));
        foreach (var plugin in used.Where(u => u is { Kind: QuestNodeKind.Text } && FormKeyOf(u.Text) != null)
                     .GroupBy(u => FormKeyOf(u!.Text)!.Value.ModKey.FileName.String, StringComparer.OrdinalIgnoreCase))
            if (!listed.Contains(plugin.Key)) Add(plugin.First()!.Line, "", "pluginNotListed", plugin.Key, list.Line);
    }

    static List<QuestNode> Items(QuestNode? list) => list is { Kind: QuestNodeKind.List } ? list.Items : [];

    static ShipModel Model(QuestNode root)
    {
        var groups = root["weaponGroups"]!;
        return new(root["name"]!.Text.Trim(), root["name"]!.Line, groups.Items.Select(g => (int?)g.Number).ToArray(), groups.Line, root["parts"]!.Line,
            root["parts"]!.Items.Select(p => new ShipPart(p.Line, (int)p["id"]!.Number!.Value, FormKeyOf(p["part"]!.Text)!.Value,
                Point(p["position"]!), Point(p["rotation"]!), Paint(p["paint"]!))).ToList(),
            root["decorations"]!.Line,
            root["decorations"]!.Items.Select(d => new ShipDecoration(FormKeyOf(d["item"]!.Text)!.Value, Point(d["position"]!), Point(d["rotation"]!), (float)d["scale"]!.Number!.Value)).ToList());
    }

    static P3Float Point(QuestNode list) => new((float)list.Items[0].Number!.Value, (float)list.Items[1].Number!.Value, (float)list.Items[2].Number!.Value);

    /// <summary>Null when no color is set.</summary>
    static ShipPaint? Paint(QuestNode paint) => paint.Items.All(c => c.Kind == QuestNodeKind.Null) ? null : new([.. paint.Items.Select(c => c.Kind switch
    {
        QuestNodeKind.Null => (P3Float?)null,
        QuestNodeKind.Text => new P3Float(Hex(c.Text, 1) / 255f, Hex(c.Text, 3) / 255f, Hex(c.Text, 5) / 255f),
        _ => Point(c),
    })]);

    static int Hex(string color, int at) => int.Parse(color.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    static bool IsPlugin(string name) => GameData.IsPlainPluginName(name) && ModKey.TryFromFileName(name, out _);

    static FormKey? FormKeyOf(string text) => FormKeyPattern().IsMatch(text) && IsPlugin(text[7..]) && FormKey.TryFactory(text, out var key) ? key : null;

    [GeneratedRegex(@"\A[0-9A-Fa-f]{6}:")]
    private static partial Regex FormKeyPattern();
    [GeneratedRegex(@"\A#[0-9A-Fa-f]{6}\z")]
    private static partial Regex ColorPattern();
}

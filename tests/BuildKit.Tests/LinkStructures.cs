using System.Text;

namespace BuildKit.Tests;

/// <summary>Makes the data of a field that holds FormIDs among other values, from its layout in LinkFields.cs: a link in each
/// place for one, two entries in each list that has links, and zeros elsewhere. Every place gets a link to a record of its own,
/// because a link that Mutagen lists is renumbered everywhere in its record: with the same link twice, a listed one would hide
/// a missed one beside it.</summary>
internal static class LinkStructures
{
    /// <summary>One way to fill a field: which kinds of data it holds (empty when there is one way), the data, and the places of the links.</summary>
    internal sealed record Filled(string Kinds, byte[] Data, List<int> Places);

    const uint FirstTarget = 0x01001000;

    // ---- what decides a kind or a count ----

    // A byte that says which kind of data stands in a union: "TYPE SIG n" or "SIG n" for the nth union of a field, where the byte
    // is (counted from the union, or from the start of the field), and its value for each kind. Cleared: the link before it is 0.
    const int Cleared = -1;
    static readonly Dictionary<string, (int At, bool FromStart, int[] Values)> Deciding = new()
    {
        ["PLDT 0"] = (-4, false, [.. Enumerable.Range(0, 17)]),
        ["PLVD 0"] = (-4, false, [.. Enumerable.Range(0, 17)]),
        ["PTDA 0"] = (-4, false, [.. Enumerable.Range(0, 10)]),
        ["PDTO 0"] = (-4, false, [0, 1]),
        ["BOOK DNAM 0"] = (-1, false, [0, 1, 4, 16]),
        ["MGEF DATA 0"] = (80, true, [5, 12, 17, 18, 25, 26, 46, 39, 34, 45, 54, 55]),   // 5 has the two other actor values too
        ["XTV2 0"] = (-4, false, [0, 4]), ["STRD 0"] = (-4, false, [0, 4]), ["STRD 1"] = (-4, false, [0, 4]),
        ["OMOD DATA 0"] = (-12, false, [0, 1, 2, 3, 4]),
        ["OBTS 0"] = (-12, false, [0, 1, 2, 3, 4]),
        ["NVNM 0"] = (-4, false, [0, Cleared]),
        ["NVMI 0"] = (-1, false, [0, 1]),
        ["NVMI 1"] = (-4, false, [0, Cleared]),
        ["CTDA 0"] = (-4, false, [0, 4]),
        ["CTDA 1"] = (-4, false, [0, TwoRecords]),
        ["CTDA 2"] = (-8, false, [0, TwoRecords]),
        ["CTDA 3"] = (-4, false, [0, 2]),
        ["CTDA 4"] = (-8, false, [0, 1, 2, 3, 4]),
        ["ONA2 0"] = (0, true, [0, 1]), ["ONA2 1"] = (0, true, [0, 2]), ["ONA2 2"] = (0, true, [0, 4]), ["ONA2 3"] = (0, true, [0, 8]),
        ["ONA2 4"] = (0, true, [0, 16]), ["ONA2 5"] = (0, true, [0, 32]), ["ONA2 6"] = (0, true, [0, 64]), ["ONA2 7"] = (0, true, [0, 128]),
    };

    // A condition function whose two parameters are records (GetFactionRankDifference).
    const int TwoRecords = 60;

    // Where the count of a list without one of its own is stored, for the nth such list of a field.
    static readonly Dictionary<string, (int At, bool FromStart)> Counts = new()
    {
        ["OMOD DATA 0"] = (0, true), ["OMOD DATA 1"] = (4, true), ["OBTS 0"] = (0, true), ["OBTS 1"] = (4, true),
        ["PPBD 0"] = (-8, false), ["VMRT 0"] = (-8, false), ["VMRT 1"] = (-8, false), ["VMRT 2"] = (-8, false),
    };

    // The kinds to try where they depend on each other. In a condition, what it runs on decides the reference and the third parameter.
    static readonly Dictionary<string, int[][]> Together = new()
    {
        ["CTDA"] = [[1, 1, 1, 1, 0], [1, 1, 1, 0, 4]],
        ["ASAE"] = [[0], [1]],   // without and with its planets
        ["COED"] = [[0], [1]],   // the first link is the owner, whose type decides
        ["MGEF DATA"] = [.. Enumerable.Range(0, 12).Select(k => new[] { k, 0, 0 })],
    };

    // ---- the layout ----

    // One part: a link (@), a number of bytes (0), text (z, or s with Size bytes for its length), a list ([ with a count of
    // Size bytes in front, * with Size entries, ? with its count elsewhere) or a union (<), with its number among its kind.
    sealed record Part(char Kind, int Size, int Number, List<List<Part>> Inner)
    {
        public bool HasLinks => Kind == '@' || Inner.Any(i => i.Any(p => p.HasLinks));
    }

    sealed class Reader(string text)
    {
        int at, unions, lists;
        public List<int> LinkUnions { get; } = [];
        public Dictionary<int, Part> Unions { get; } = [];

        public List<Part> Parts()
        {
            var parts = new List<Part>();
            while (at < text.Length && text[at] is not (']' or '|' or '>'))
            {
                var c = text[at];
                if (c == ',') { at++; continue; }
                if (c is '@' or 'z') { at++; parts.Add(new Part(c, 0, 0, [])); continue; }
                if (c == 's') { parts.Add(new Part('s', text[at + 1] - '0', 0, [])); at += 2; continue; }
                if (c == '<')
                {
                    var (number, kinds) = (unions++, new List<List<Part>>());
                    do { at++; kinds.Add(Parts()); } while (text[at] == '|');
                    at++;
                    parts.Add(Unions[number] = new Part('<', 0, number, kinds));
                    continue;
                }
                var start = at;
                while (at < text.Length && char.IsDigit(text[at])) at++;
                var size = at > start ? int.Parse(text[start..at]) : 0;
                var kind = at < text.Length && text[at] == '*' ? '*' : at > start ? '[' : '?';
                if (at < text.Length && text[at] is '*' or '?') at++;
                if (at >= text.Length || text[at] != '[') { parts.Add(new Part('0', size, 0, [])); continue; }
                at++;
                var list = kind == '?' ? lists++ : 0;
                parts.Add(new Part(kind, size, list, [Parts()]));
                at++;
            }
            return parts;
        }
    }

    // ---- the data ----

    internal static IEnumerable<Filled> Fill(string type, string sig, string layout)
    {
        if (layout == "scripts") return Scripts(type);
        var reader = new Reader(layout);
        var parts = reader.Parts();
        var unions = reader.Unions.OrderBy(u => u.Key).Select(u => u.Value).ToList();
        // One that has no links is there when it can be left out.
        var usual = unions.Select(u => Math.Max(u.Inner.FindIndex(k => k.Any(p => p.HasLinks)), u.Inner[0].Count == 0 ? 1 : 0)).ToArray();
        List<int[]> ways = Together.TryGetValue(sig, out var together) || Together.TryGetValue($"{type} {sig}", out together) ? [.. together] : [usual];
        if (together == null)
            foreach (var (u, i) in unions.Select((u, i) => (u, i)))
                for (var k = usual[i] + 1; k < u.Inner.Count; k++)
                    if (u.Inner[k].Any(p => p.HasLinks)) ways.Add([.. usual[..i], k, .. usual[(i + 1)..]]);
        return ways.Select(w => Make(type, sig, parts, w, ways.Count == 1 ? "" : " kind " + string.Join(".", w)));
    }

    static Filled Make(string type, string sig, List<Part> parts, int[] kinds, string name)
    {
        var data = new List<byte>();
        var places = new List<int>();
        var later = new List<(int At, byte Value)>();
        T? Of<T>(Dictionary<string, T> table, int number) => table.TryGetValue($"{sig} {number}", out var v) || table.TryGetValue($"{type} {sig} {number}", out v) ? v : default;
        void Put(List<Part> list, bool links)
        {
            foreach (var p in list)
                switch (p.Kind)
                {
                    case '@':
                        if (links) places.Add(data.Count);
                        data.AddRange(links ? BitConverter.GetBytes(FirstTarget + (uint)places.Count) : new byte[4]);
                        break;
                    case '<':
                        var decides = Of(Deciding, p.Number);
                        if (decides.Values != null)
                        {
                            var at = decides.At + (decides.FromStart ? 0 : data.Count);
                            var value = decides.Values[kinds[p.Number]];
                            if (value == Cleared) { for (var i = 0; i < 4; i++) data[at + i] = 0; places.Remove(at); }
                            else if (at < data.Count) data[at] |= (byte)value;
                            else later.Add((at, (byte)value));
                        }
                        Put(p.Inner[kinds[p.Number]], links);
                        break;
                    case '[' or '*' or '?':
                        // A list of 65,536 has links in its first and last entry only.
                        var count = p.Kind == '*' ? p.Size : p.HasLinks && !(sig == "ASAE" && kinds[0] == 0 && p.Inner[0].Count > 1) ? 2 : 0;
                        if (p.Kind == '[') data.AddRange(BitConverter.GetBytes(count)[..p.Size]);
                        if (p.Kind == '?' && Of(Counts, p.Number) is var where && where != default(ValueTuple<int, bool>)) data[where.At + (where.FromStart ? 0 : data.Count)] = (byte)count;
                        for (var i = 0; i < count; i++) Put(p.Inner[0], links && (count <= 256 || i == 0 || i == count - 1));
                        break;
                    case 'z': data.Add(0); break;
                    // The text in an ambience set is stored with a zero at its end, which its length counts.
                    case 's' when sig == "ASAE": data.AddRange([1, 0, 0, 0, 0]); break;
                    default: data.AddRange(new byte[p.Size]); break;
                }
        }
        Put(parts, true);
        foreach (var (at, value) in later) { while (data.Count <= at) data.Add(0); data[at] |= value; }
        return new Filled(name, [.. data], places);
    }

    // ---- script data ----

    // Script data nests, so its layout isn't in the table: an object property (type 1), a list of them (11), a struct with one
    // (7) and a list of such structs (17), in a script; then the scripts of a type's fragments and of a quest's aliases.
    static IEnumerable<Filled> Scripts(string type)
    {
        yield return Scripted(" object", (s, _) => s.Script(1));
        yield return Scripted(" old object", (s, _) => s.Script(1), format: 1);
        yield return Scripted(" objects", (s, _) => s.Script(11));
        yield return Scripted(" struct", (s, _) => s.Script(7));
        yield return Scripted(" structs", (s, _) => s.Script(17));
        if (type is "INFO" or "PACK" or "SCEN") yield return Scripted(" fragments", (s, _) => { s.Bytes(3, 0); s.Script(1); if (type == "SCEN") s.Bytes(0, 0); }, scripts: 0);
        if (type is "PERK" or "TERM" or "TMLM") yield return Scripted(" fragments", (s, _) => { s.Bytes(3); s.Script(1); s.Bytes(0, 0); }, scripts: 0);
        if (type is "QUST")
        {
            yield return Scripted(" fragments", (s, _) => { s.Bytes(3, 0, 0); s.Script(1); s.Bytes(0, 0); }, scripts: 0);
            yield return Scripted(" alias", (s, format) => { s.Bytes(3, 0, 0, 0, 0, 1, 0); s.Object(format); s.Bytes(6, 0, (byte)format, 0, 1, 0); s.Script(1); }, scripts: 0);
        }
    }

    static Filled Scripted(string name, Action<ScriptData, int> write, int format = 2, int scripts = 1)
    {
        var s = new ScriptData(format);
        s.Bytes(6, 0, (byte)format, 0, (byte)scripts, 0);
        write(s, format);
        return new Filled(name, [.. s.Data], s.Places);
    }

    sealed class ScriptData(int format)
    {
        public List<byte> Data { get; } = [];
        public List<int> Places { get; } = [];
        public void Bytes(params byte[] bytes) => Data.AddRange(bytes);
        void Text(string text) { Bytes((byte)text.Length, 0); Bytes(Encoding.ASCII.GetBytes(text)); }
        public void Object(int form)
        {
            if (form == 2) Bytes(0, 0, 0xFF, 0xFF);   // no alias
            Places.Add(Data.Count);
            Data.AddRange(BitConverter.GetBytes(FirstTarget + (uint)Places.Count));
            if (form == 1) Bytes(0xFF, 0xFF, 0, 0);
        }
        void Struct() { Bytes(1, 0, 0, 0); Text("Member"); Bytes(1, 1); Object(format); }
        public void Script(byte property)
        {
            Text("Script"); Bytes(0, 1, 0); Text("Property"); Bytes(property, 1);
            if (property is 11 or 17) Bytes(2, 0, 0, 0);
            for (var i = property is 11 or 17 ? 2 : 1; i > 0; i--) if (property is 7 or 17) Struct(); else Object(format);
        }
    }
}

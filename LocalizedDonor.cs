// Copying straight from a localized master, such as Starfield.esm (RecordCopy.Override since 0.10.1).
// A localized plugin stores its text as 4-byte string IDs into its own string tables, so the donor's bytes can't be kept
// where a text is. RecordCopy.Splice puts the text there as Mutagen writes it (in English), but only where the donor's
// string tables give that text for the ID the donor stores: a text of three letters is 4 bytes too, and so are a count and a
// FormID. Every copy from such a donor is read back from the finished plugin, so a text that was missed stops the build
// where Mutagen reads that field (Splice refuses the texts it doesn't, UnreadText).
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Strings.DI;

namespace BuildKit;

public static partial class RecordCopy
{
    static readonly HashSet<string> QuestTypes = ["QUST", "SCEN", "DIAL", "DLBR", "INFO"];
    static readonly HashSet<string> CellTypes = ["CELL", "REFR", "ACHR", "PGRE", "PMIS", "PARW", "PBAR", "PBEA", "PCON", "PFLA", "PHZD", "NAVM"];

    // The plugin's records of the groups that hold these types, in its order (of the cells only the interior ones). The other
    // groups aren't read, because a game master is large.
    static IEnumerable<IStarfieldMajorRecordGetter> OfTypes(IStarfieldModGetter mod, IReadOnlySet<string> types)
    {
        if (types.Overlaps(QuestTypes))
            foreach (var r in mod.Quests.EnumerateMajorRecords().OfType<IStarfieldMajorRecordGetter>()) yield return r;
        if (types.Overlaps(CellTypes))
            foreach (var c in mod.Cells.SelectMany(b => b.SubBlocks).SelectMany(s => s.Cells))
            {
                yield return c;
                foreach (var p in c.Persistent.Concat(c.Temporary)) yield return p;
            }
        foreach (var type in types.Where(t => !QuestTypes.Contains(t) && !CellTypes.Contains(t)))
            if (GroupTypes.Value.TryGetValue(type, out var getter) && mod.TryGetTopLevelGroup(getter) is { } group)
                foreach (var r in group.Records.OfType<IStarfieldMajorRecordGetter>()) yield return r;
    }

    /// <summary>What reads each record of the plugin's top groups and each interior cell, without the records inside it. One that Mutagen can't
    /// read throws, and the next can still be read.</summary>
    internal static IEnumerable<Func<IStarfieldMajorRecordGetter>> OneByOne(IStarfieldModGetter mod)
    {
        foreach (var type in GroupTypes.Value.Values)
            if (mod.TryGetTopLevelGroup(type) is { } group)
                foreach (var key in group.FormKeys) yield return () => (IStarfieldMajorRecordGetter)group[key];
        foreach (var cells in mod.Cells.SelectMany(b => b.SubBlocks).Select(s => s.Cells))
            for (var i = 0; i < cells.Count; i++) { var at = i; yield return () => cells[at]; }
    }

    // The record class of each top group, by its four-letter type.
    static readonly Lazy<Dictionary<string, Type>> GroupTypes = new(() =>
    {
        var types = new Dictionary<string, Type>();
        foreach (var p in typeof(IStarfieldModGetter).GetProperties())
            if (p.PropertyType is { IsGenericType: true } g && g.GetGenericTypeDefinition() == typeof(IStarfieldGroupGetter<>)
                && Loqui.LoquiRegistration.GetRegister(g.GetGenericArguments()[0]) is { } registration)
                types[Sig(registration)] = g.GetGenericArguments()[0];
        return types;
    });

    // A record that a plugin loaded after the donor also holds: the copy would undo that plugin's change. A partial form with
    // only an EditorID changes nothing: DLCs store a master's cell or quest so when they only add records under it. An earlier
    // build of the plugin itself (building) doesn't count: this build replaces it.
    static void RefuseChangedLater(GameData game, IStarfieldModGetter donor, ModKey building, List<CopyRecord> list, IReadOnlySet<string> types, Func<CopyRecord, string> name)
    {
        foreach (var later in game.LoadOrder.SkipWhile(m => m.ModKey != donor.ModKey).Skip(1).Where(m => m.ModKey != building).Reverse())
        {
            var held = OfTypes(later, types).ToLookup(r => r.FormKey);
            var path = game.Locate(later.ModKey.FileName)!;
            var stored = new Lazy<Dictionary<uint, RawRecord>>(() => RawPlugin.ReadGroups(path, types).ByFormId());
            foreach (var e in list.Where(e => held.Contains(e.FormKey)))
            {
                var also = $"{name(e)} is also in {later.ModKey.FileName}, which you opened after {donor.ModKey.FileName}";
                if (held[e.FormKey].Any(r => (r.MajorRecordFlagsRaw & PartialForm) != 0) && stored.Value.TryGetValue(Forms(path, game)(e.FormKey)!.Value, out var partial))
                {
                    var own = partial.Subrecords().Select(s => s.Sig).Where(s => s != "EDID").Distinct().Select(GameData.Printable).ToList();
                    if (own.Count == 0) continue;
                    throw new InvalidOperationException($"{also}, as a partial form with only its {string.Join(", ", own)}. A copy of {donor.ModKey.FileName}'s record could undo that. To change only what {later.ModKey.FileName} holds, name {later.ModKey.FileName} as the donor; the copy is then a partial form, too. To change another field, leave the record out of the list: BuildKit can't combine the two");
                }
                throw new InvalidOperationException($"{also}; a copy of {donor.ModKey.FileName}'s record would undo that plugin's change. Copy the record from {later.ModKey.FileName} instead");
            }
        }
    }

    static readonly IMutagenEncoding TextEncoding = MutagenEncoding.GetEncoding(GameRelease.Starfield, Language.English);

    // The string tables of a localized plugin: loose files in its Strings folder, or in the archives beside it.
    static StringsFolderLookupOverlay StringTables(string path) => StringsFolderLookupOverlay.TypicalFactory(GameRelease.Starfield,
        ModKey.FromFileName(Path.GetFileName(path)), Path.GetDirectoryName(Path.GetFullPath(path))!, null);

    // The copies' text is the donor's English one.
    static bool HasEnglish(StringsFolderLookupOverlay tables) =>
        new[] { StringsSource.Normal, StringsSource.DL, StringsSource.IL }.Any(s => tables.AvailableLanguages(s).Contains(Language.English));

    // A localized donor's subrecords with the text in place of each string ID. before is Mutagen's write of the copy as it was
    // before the builder's changes: the text is taken from the subrecord of the same type and place there. finished is its
    // write of the copy as it is now.
    static List<(string Sig, byte[] Data)> WithText(List<(string Sig, byte[] Data)> donor, List<(string Sig, byte[] Data)> before,
        List<(string Sig, byte[] Data)> finished,
        StringsFolderLookupOverlay tables, string name, string donorName, List<string> notes)
    {
        var result = donor.ToList();
        var written = before.ToLookup(s => s.Sig, s => s.Data);
        var after = finished.ToLookup(s => s.Sig, s => s.Data);
        foreach (var places in Enumerable.Range(0, donor.Count).GroupBy(i => donor[i].Sig))
        {
            var pairs = places.Zip(written[places.Key], (at, text) => (At: at, Id: donor[at].Data, Text: text)).ToList();
            // Mutagen moved subrecords of this type (a package's inputs) when it wrote something else for one that isn't 4
            // bytes. A lone zero byte there isn't an empty text then.
            var inPlace = pairs.All(p => p.Id.Length == 4 || p.Id.AsSpan().SequenceEqual(p.Text));
            foreach (var (at, bytes, text) in pairs.Where(p => p.Id.Length == 4 && !p.Text.AsSpan().SequenceEqual(p.Id)))
            {
                var id = U32(bytes, 0);
                var read = TextEncoding.GetString(text is [.., 0] ? text.AsSpan(0, text.Length - 1) : text);
                var inTables = new[] { StringsSource.Normal, StringsSource.DL, StringsSource.IL }.Any(t => tables.TryLookup(t, Language.English, id, out var stored) && stored == read);
                if (!inTables && !(inPlace && read == "" && text.Length < 2)) continue;
                // No note when the builder's change put a text there.
                if (!inTables && id != 0 && after[places.Key].Any(d => d.AsSpan().SequenceEqual(text)))
                    notes.Add($"  BuildKit: note: {name}: {GameData.Printable(places.Key)} holds the string ID {id:X8}, which has no English text in {donorName}'s string tables, so the copy has an empty text there");
                result[at] = (places.Key, text);
            }
        }
        return result;
    }
}

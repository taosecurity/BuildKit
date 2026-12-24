// The mark of a ship that was built in the game's ship builder: the component BGSCustomShipForm, which holds no data. For a ship with
// this mark the game makes the walking map (navmesh) and the ladder links itself, as after a change in the ship builder. A ship without
// it has to bring its own, or its crew stand still and its ladders don't work. Mutagen has no class for the component, so
// PluginWriter.Write puts it into the finished file, for the ships of ShipFile.Build.
using System.Runtime.CompilerServices;
using System.Text;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

internal static class ShipMark
{
    static readonly byte[] Component = [.. "BGSCustomShipForm\0"u8];

    static readonly ConditionalWeakTable<StarfieldMod, List<FormKey>> wanted = new();

    /// <summary>The plugin's ships get the mark when it is written. Called when the ships are the plugin's only GBFM records and have their final FormIDs.</summary>
    public static void Want(StarfieldMod mod) => wanted.AddOrUpdate(mod, mod.GenericBaseForms.Select(s => s.FormKey).ToList());

    /// <summary>IdLock moved the plugin's records to other FormIDs.</summary>
    public static void Moved(StarfieldMod mod, IReadOnlyDictionary<FormKey, FormKey> remap)
    {
        if (wanted.TryGetValue(mod, out var ships)) wanted.AddOrUpdate(mod, ships.Select(s => remap.GetValueOrDefault(s, s)).ToList());
    }

    /// <summary>Marks the ships in the written file at path. Returns how many; 0 for a plugin that <see cref="ShipFile.Build"/> didn't make.</summary>
    /// <exception cref="InvalidDataException">A ship isn't in the plugin any more, or its record has no components.</exception>
    public static int Apply(StarfieldMod mod, string path)
    {
        if (!wanted.TryGetValue(mod, out var ships)) return 0;
        // By EditorID: the caller may have changed it after the build, and the file stores FormIDs in a form of its own.
        var names = mod.GenericBaseForms.Where(s => ships.Contains(s.FormKey)).Select(s => s.EditorID).ToHashSet();
        RawPlugin? read = null;
        PluginWriter.WhenFree(() => read = RawPlugin.Read(path));
        var raw = read!;
        var marked = 0;
        foreach (var group in raw.Groups.Where(g => g.LabelText == "GBFM"))
            for (var i = 0; i < group.Items.Count; i++)
            {
                var record = (RawRecord)group.Items[i];
                var fields = record.Subrecords();
                if (!names.Contains(Encoding.UTF8.GetString(fields.FirstOrDefault(f => f.Sig == "EDID").Data ?? []).TrimEnd('\0'))) continue;
                var last = fields.FindLastIndex(f => f.Sig == "BFCE");   // the end of the last component
                if (last < 0) break;
                fields.InsertRange(last + 1, [("BFCB", Component), ("BFCE", [])]);
                group.Items[i] = record.WithSubrecords(fields);
                marked++;
            }
        if (marked != ships.Count)
            throw new InvalidDataException($"{mod.ModKey.FileName}: only {marked} of the {ships.Count} ships that ShipFile.Build made could be marked, so their crew couldn't walk. Fix: don't remove or renumber them after the build");
        PluginWriter.WhenFree(() => raw.Write(path));
        return marked;
    }
}

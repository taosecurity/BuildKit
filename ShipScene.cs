// Lists every model of a ship for a renderer. A part links to a pack-in for its outside and to one for its inside; a pack-in
// names a storage cell; the cell's references are the models, and some are pack-ins again.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

/// <summary>One placed model. Model = its path under Meshes. Part and Decoration = its index in the ship file's list, from 0; one of them
/// is set. Record = the EditorID of the record that has the model.</summary>
public sealed record ShipSceneModel(string Model, ShipPlace Place, int? Part, int? Decoration, string? Record);

/// <summary>Every model of a ship's outside or inside, each in its place, for a program that draws the ship. Made by
/// <see cref="ShipFile.Scene"/>.</summary>
public sealed class ShipScene
{
    static readonly FormKey ExteriorLink = ShipCategories.Vanilla(0x00662F);   // SpaceshipLinkedExterior
    static readonly FormKey InteriorLink = ShipCategories.Vanilla(0x0055E9);   // SpaceshipLinkedInterior
    /// <summary>Pack-ins inside pack-ins; more than this is a pack-in that holds itself.</summary>
    const int Deepest = 12;

    readonly GameData game;
    readonly ShipModel ship;
    readonly bool inside;
    readonly Dictionary<FormKey, ICellGetter?> cells = [];
    readonly Dictionary<FormKey, IStarfieldMajorRecordGetter?> records = [];

    readonly List<ShipSceneModel> models = [];

    public IReadOnlyList<ShipSceneModel> Models => models;

    readonly SortedDictionary<string, int> leftOut = new(StringComparer.Ordinal);

    /// <summary>How many things of each kind aren't listed, such as lights, markers and records that can't be found or read.</summary>
    public IReadOnlyDictionary<string, int> LeftOut => leftOut;

    ShipScene(ShipModel ship, GameData game, bool inside) => (this.ship, this.game, this.inside) = (ship, game, inside);

    internal static ShipScene Of(ShipModel ship, ShipParts parts, GameData game, bool inside, List<ShipFileProblem> problems)
    {
        var scene = new ShipScene(ship, game, inside);
        for (var i = 0; i < ship.Parts.Count; i++)
        {
            var before = scene.Models.Count;
            var place = ShipPlace.At(ship.Parts[i].Position, ship.Parts[i].Rotation);
            var links = parts.Records[i]!.Components.OfType<IFormLinkDataComponentGetter>().SelectMany(c => c.Links ?? [])
                .Where(l => l.Keyword.FormKey == (inside ? InteriorLink : ExteriorLink)).ToList();
            foreach (var link in links) scene.Add(link.LinkedForm.FormKey, place, i, null, null, 0);
            // Most parts have no inside; every part has an outside.
            if (scene.Models.Count == before && (!inside || links.Count > 0))
                problems.Add(ShipFileReader.Problem(ship.Parts[i].Line, "", "noOutside", $"part {ship.Parts[i].Id}", inside ? "inside" : "outside"));
        }
        if (inside)
            for (var i = 0; i < ship.Decorations.Count; i++)
                // A decoration whose mod is gone or damaged doesn't keep the ship from being drawn.
                try { scene.Add(ship.Decorations[i].Item, ShipPlace.At(ship.Decorations[i].Position, ship.Decorations[i].Rotation, ship.Decorations[i].Scale), null, i, null, 0); }
                catch (Exception e) when (e is RecordException or InvalidDataException) { scene.Leave("records that can't be read"); }
        return scene;
    }

    void Leave(string kind) => leftOut[kind] = leftOut.GetValueOrDefault(kind) + 1;

    void Add(FormKey key, ShipPlace place, int? part, int? decoration, IPlacedObjectGetter? reference, int depth)
    {
        if (!records.TryGetValue(key, out var record)) records[key] = record = ShipRecords.Find(game, key);
        switch (record)
        {
            case null: Leave("records that can't be found"); return;
            case IPackInGetter packIn:
                if (Cell(packIn.Cell.FormKey) is not { } cell || depth == Deepest) { Leave("pack-ins without a cell"); return; }
                foreach (var placed in cell.Persistent.Concat(cell.Temporary))
                {
                    if (placed is not IPlacedObjectGetter o) { Leave("characters and hazards"); continue; }
                    if (o.IsDeleted || (o.MajorRecordFlagsRaw & 0x800) != 0) { Leave("hidden references"); continue; }   // 0x800 = starts disabled
                    Add(o.Base.FormKey, place.Of(ShipPlace.At(o.Position, o.Rotation, o.Scale ?? 1)), part, decoration, o, depth + 1);
                }
                return;
            case IProjectedDecalGetter or ITextureSetGetter: Leave("decals"); return;
            case ILightGetter: Leave("lights"); return;
            case ISoundMarkerGetter or IAcousticSpaceGetter: Leave("sounds"); return;
            case IIdleMarkerGetter: Leave("markers"); return;
        }
        var model = (record as IModeledGetter)?.Model?.File?.GivenPath
            ?? (record as IGenericBaseFormGetter)?.Components.OfType<IModelComponentGetter>().FirstOrDefault()?.Model?.File?.GivenPath;
        if (string.IsNullOrEmpty(model)) Leave(reference?.Primitive != null ? "triggers" : "things without a model");
        else if (IsMarker(model)) Leave("markers");
        else if (IsEffect(model)) Leave("effects");
        else if (Under(model, "Collision")) Leave("collision shapes");
        else models.Add(new(model, place, part, decoration, record.EditorID));
    }

    static bool IsMarker(string model) => Under(model, "Markers") || model.Split('\\', '/')[^1].StartsWith("marker", StringComparison.OrdinalIgnoreCase);

    /// <summary>Flames, glows and thruster jets: Effects\... and Ships\Modules\ModuleEffects\...</summary>
    static bool IsEffect(string model) => Under(model, "Effects");

    /// <summary>Whether one of the model's folders has a name that ends like that.</summary>
    static bool Under(string model, string folder) => model.Split('\\', '/')[..^1].Any(f => f.EndsWith(folder, StringComparison.OrdinalIgnoreCase));

    readonly Dictionary<ModKey, IStarfieldListGroupGetter<ICellBlockGetter>?> cellGroups = [];

    /// <summary>An interior cell. A plugin sorts them into blocks by the last two digits of their FormID, so that block is read first;
    /// the others only when the cell isn't there.</summary>
    ICellGetter? Cell(FormKey key)
    {
        if (key.IsNull) return null;
        if (cells.TryGetValue(key, out var known)) return known;
        // Mutagen reads the whole group again each time a plugin is asked for its cells: 242 MB for Starfield.esm.
        if (!cellGroups.TryGetValue(key.ModKey, out var group)) cellGroups[key.ModKey] = group = game.TryOpen(key.ModKey.FileName)?.Cells;
        var blocks = group?.SelectMany(b => b.SubBlocks.Select(s => (Mine: b.BlockNumber == key.ID % 10 && s.BlockNumber == key.ID / 10 % 10, s.Cells))) ?? [];
        return cells[key] = blocks.OrderByDescending(b => b.Mine).SelectMany(b => b.Cells).FirstOrDefault(c => c.FormKey == key);
    }
}

// Makes the records of one or more ships. Each ship gets four, as the ships of Ship Vendor Framework mods have: the autopilot
// (NPC_), the ship (GBFM), a sale list with the ship in it (LVLB), and a form list (FLST) whose Add To List is a vendor's list,
// so that no record of the game or of the framework is edited.
// What every ship has in common comes from the game's own empty ship, _BaseShipTemplate, in the user's Data folder at build
// time. The other values are the same in every one of the 237 ships that the game's own vendors sell, or in those of them that are made
// straight from that template.
using System.Drawing;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace BuildKit;

internal sealed class ShipFileBuilder
{
    static readonly FormKey BaseShip = ShipCategories.Vanilla(0x2E7450);       // _BaseShipTemplate
    static readonly FormKey BasePilot = ShipCategories.Vanilla(0x2E72D1);      // _BaseShipTemplate_AutopilotAI
    static readonly FormKey SpaceshipKeyword = ShipCategories.Vanilla(0x249FB3);
    static readonly FormKey ExteriorLink = ShipCategories.Vanilla(0x00662F);   // SpaceshipLinkedExterior

    /// <summary>The class keyword of a reactor, and the inventory template of a fighter of that class (Inventory_Template_Combat_A,
    /// _B and _C). There is none for class M, so it gets C's.</summary>
    static readonly (FormKey Class, FormKey Inventory)[] Inventories =
    [
        (ShipCategories.Vanilla(0x26FE54), ShipCategories.Vanilla(0x05C0D1)), (ShipCategories.Vanilla(0x26FE55), ShipCategories.Vanilla(0x05C0D1)),
        (ShipCategories.Vanilla(0x26FE56), ShipCategories.Vanilla(0x05C0C8)), (ShipCategories.Vanilla(0x26FE57), ShipCategories.Vanilla(0x05C0C6)),
    ];

    readonly GameData game;
    readonly StarfieldMod mod;
    readonly IFormListGetter vendorList;
    readonly IGenericBaseFormGetter baseShip;
    readonly INpcGetter basePilot;
    readonly ShipCategories categories;

    /// <exception cref="InvalidDataException">The game's own template is missing.</exception>
    public ShipFileBuilder(StarfieldMod mod, GameData game, IFormListGetter vendorList, ShipCategories categories)
    {
        (this.mod, this.game, this.vendorList, this.categories) = (mod, game, vendorList, categories);
        var starfield = game.Open("Starfield.esm");
        baseShip = starfield.GenericBaseForms.TryGetValue(BaseShip) ?? throw Missing(BaseShip);
        basePilot = starfield.Npcs.TryGetValue(BasePilot) ?? throw Missing(BasePilot);
    }

    static InvalidDataException Missing(FormKey key) =>
        new($"Starfield.esm has no record {key}, which every ship is made from. Fix: give the game's own Data folder, or verify the game's files");

    /// <summary>The start of a ship's EditorIDs: the prefix, and the letters and digits of its name, or of the file's name when the
    /// ship's name has none. Null when neither has one.</summary>
    public static string? EditorId(string prefix, string shipName, string filePath)
    {
        static string Plain(string s) => new(s.Where(char.IsAsciiLetterOrDigit).ToArray());
        var name = Plain(shipName) is { Length: > 0 } n ? n : Plain(ShortName(filePath));
        return name == "" ? null : prefix + name;
    }

    /// <summary>Runner for C:\ships\Runner.ship.json.</summary>
    static string ShortName(string path)
    {
        var name = Path.GetFileName(path);
        return name.EndsWith(".ship.json", StringComparison.OrdinalIgnoreCase) ? name[..^10] : Path.GetFileNameWithoutExtension(name);
    }

    public void Add(ShipModel ship, ShipParts parts, string id)
    {
        var records = parts.Records.Select(r => r!).ToList();

        // The autopilot takes its traits, factions, spells and packages from the template's own, as vanilla pilots do.
        var pilot = mod.Npcs.DuplicateInAsNewRecord(basePilot);
        (pilot.EditorID, pilot.MajorRecordFlagsRaw, pilot.VersionControl, pilot.Version2) = (id + "_AutopilotAI", NpcFlag, 0, 0);
        pilot.Factions.Clear();
        pilot.CrimeFaction.Clear();
        pilot.UseTemplateActors = Npc.TemplateActorType.Traits | Npc.TemplateActorType.Factions | Npc.TemplateActorType.SpellList | Npc.TemplateActorType.AiData
            | Npc.TemplateActorType.AiPackages | Npc.TemplateActorType.DefPackList | (Npc.TemplateActorType)0x4000;   // 0x4000 goes with Unknown2
        pilot.TemplateActors = new TemplateActors();
        foreach (var from in new[]
                 {
                     pilot.TemplateActors.TraitTemplate, pilot.TemplateActors.FactionsTemplate, pilot.TemplateActors.SpellListTemplate, pilot.TemplateActors.AiDataTemplate,
                     pilot.TemplateActors.AiPackagesTemplate, pilot.TemplateActors.DefPackListTemplate, pilot.TemplateActors.Unknown2,
                 })
            from.SetTo(BasePilot);

        var rec = mod.GenericBaseForms.DuplicateInAsNewRecord(baseShip);
        (rec.EditorID, rec.VersionControl, rec.Version2) = (id, 0, 0);
        rec.NavmeshGeometry = NoNavmesh();   // the game fills it: see ShipMark
        rec.ObjectBounds = Size(ship, records);

        var traversals = One<StoredTraversalsComponent>(rec);
        traversals.Traversals.Clear();
        traversals.ActivatorTraversals.Clear();
        var inventory = Inventory(records);
        rec.Components.Insert(rec.Components.IndexOf(traversals) + 1, One<IAddToInventoryOnDestroyComponentGetter>(inventory).DeepCopy());
        rec.Components[rec.Components.IndexOf(One<ExternalDataSourceComponent>(rec))] = new ExternalDataSourceComponent
        {
            ExternalBaseTemplate = new FormLinkNullable<IExternalBaseTemplateGetter>(BaseShip),
            Sources =
            [
                Source("BGSKeywordForm_Component", BaseShip), Source("TESContainer_Component", inventory.FormKey), Source("BGSAddToInventoryOnDestroy_Component", inventory.FormKey),
                Source("BGSSpaceshipEquipment_Component", BaseShip), Source("BGSSpaceshipHullCode_Component", BaseShip),
            ],
            EXASs = ["TESContainer_Component", "BGSKeywordForm_Component"],
            EXBS = One<ExternalDataSourceComponent>(rec).EXBS,
        };

        One<SpaceshipAIActorComponent>(rec).SpaceshipAIActor.SetTo(pilot);
        One<FullNameComponent>(rec).Name = ship.Name;
        var weapons = One<SpaceshipWeaponBindingsComponent>(rec);
        int Slot(int group) => ship.WeaponGroups[group] is { } part && ship.Parts.Any(p => p.Id == part) ? part : -1;   // a part's ID, or -1 for none
        (weapons.Slot1, weapons.Slot2, weapons.Slot3) = (Slot(0), Slot(1), Slot(2));
        One<KeywordFormComponent>(rec).Keywords = [.. Keywords(records)];

        var blueprint = One<BlueprintComponent>(rec);
        blueprint.Items = [];
        blueprint.BODSRows.Clear();
        foreach (var part in ship.Parts)
        {
            blueprint.Items.Add(new BlueprintComponentItem
            {
                BaseItem = new FormLink<IGenericBaseFormGetter>(part.Part), Position = part.Position, Rotation = part.Rotation, PartID = (uint)part.Id,
            });
            blueprint.BODSRows.Add(PaintRow(part.Paint));   // one row for each part, painted or not
        }
        blueprint.NextPartID = (uint)ship.Parts.Max(p => p.Id) + 1;

        var sale = mod.LeveledBaseForms.AddNew(id + "_LBF");
        sale.Flags = (LeveledItem.Flag)(LeveledBaseForm.Flag.CalculateForEachItemInCount | LeveledBaseForm.Flag.ContainsOnlySpaceshipBaseForms);
        sale.Entries = [new LeveledBaseFormEntry { Level = 1, Reference = new FormLink<ILeveledBaseFormTargetGetter>(rec.FormKey), Count = 1 }];

        var list = mod.FormLists.AddNew(id + "_FLST");
        list.Items.Add(sale);
        list.AddToList.SetTo(vendorList);
    }

    /// <summary>The header flag that every vanilla autopilot has, without the template's "compressed", which the writer decides.</summary>
    const int NpcFlag = 0x400000;

    static ExternalDataSource Source(string component, FormKey from) => new() { Name = component, Source = new FormLink<IExternalBaseTemplateGetter>(from) };

    /// <summary>The colors of a part; one that isn't set is black, as in every vanilla ship. The number after them says which are set.
    /// A part with only its default colors has an empty row. Mutagen holds a color as 0 to 255, so a color is rounded to that here.</summary>
    internal static BlueprintComponentBODSRow PaintRow(ShipPaint? paint)
    {
        var row = new BlueprintComponentBODSRow();
        if (paint != null)
            row.BODSItems.Add(new BlueprintComponentBODSItem { Name = "DEFAULT", Color1 = Rounded(paint.Colors[0]), Color2 = Rounded(paint.Colors[1]), Color3 = Rounded(paint.Colors[2]), Unknown = paint.Mask });
        return row;

        static Color Rounded(P3Float? c) => c is { } set ? Color.FromArgb(0, Byte(set.X), Byte(set.Y), Byte(set.Z)) : Color.FromArgb(0);
        static int Byte(float n) => (int)MathF.Round(n * 255);
    }

    /// <summary>A navmesh without triangles, in the place of the template's own. A ship with none at all gets nothing to walk on.</summary>
    static NavmeshGeometry NoNavmesh() => new()
    {
        NavmeshVersion = 17, CrcHash = 0xA5E9A03C, Parent = new CellNavmeshParent { Parent = new FormLink<ICellGetter>(ShipCategories.Vanilla(0x000025)) },   // as in every vanilla ship
        GridMin = new P3Float(float.MaxValue, float.MaxValue, float.MaxValue), GridMax = new P3Float(-float.MaxValue, -float.MaxValue, -float.MaxValue),
    };

    /// <summary>A component of one of the game's own templates, or of the ship that was copied from one.</summary>
    T One<T>(IGenericBaseFormGetter from) where T : class =>
        from.Components.OfType<T>().FirstOrDefault() ?? throw new InvalidDataException($"{(from.FormKey.ModKey == mod.ModKey ? BaseShip : from.FormKey)} has no {typeof(T).Name}, which every ship needs. Fix: verify the game's files");

    /// <summary>What a wreck of the ship holds, by the highest class of its reactors (17 of the 18 vanilla ships that are sold and made
    /// from this template go by the class).</summary>
    IGenericBaseFormGetter Inventory(List<IGenericBaseFormGetter> records)
    {
        var classes = records.Where(r => (categories.Of(r) & ShipRole.Reactor) != 0).SelectMany(KeywordsOf).ToHashSet();
        var key = Inventories.FirstOrDefault(i => classes.Contains(i.Class), Inventories[^1]).Inventory;
        return game.Open("Starfield.esm").GenericBaseForms.TryGetValue(key) ?? throw Missing(key);
    }

    static IEnumerable<FormKey> KeywordsOf(IGenericBaseFormGetter record) => record.Components.OfType<IKeywordFormComponentGetter>().SelectMany(k => k.Keywords ?? []).Select(k => k.FormKey);

    /// <summary>The ship keyword, and the maker of the cockpit when every cockpit has the same one.</summary>
    IEnumerable<IFormLinkGetter<IKeywordGetter>> Keywords(List<IGenericBaseFormGetter> records)
    {
        const string module = "ShipModuleManufacturer", ship = "ShipManufacturer";
        var makers = records.Where(r => (categories.Of(r) & ShipRole.Cockpit) != 0).SelectMany(KeywordsOf)
            .Select(k => game.LoadOrder.Select(m => m.Keywords.TryGetValue(k)?.EditorID).FirstOrDefault(e => e != null) ?? "")
            .Where(e => e.StartsWith(module, StringComparison.Ordinal)).Select(e => e[module.Length..]).Distinct().ToList();
        if (makers.Count == 1)
        {
            // ShipModuleManufacturerNovaGalactic goes with ShipManufacturerNova.
            var fits = game.LoadOrder.SelectMany(m => m.Keywords)
                .Where(k => k.EditorID?.StartsWith(ship, StringComparison.Ordinal) == true && makers[0].StartsWith(k.EditorID[ship.Length..], StringComparison.Ordinal))
                .Select(k => k.FormKey).Distinct().ToList();
            if (fits.Count == 1) yield return new FormLink<IKeywordGetter>(fits[0]);
        }
        yield return new FormLink<IKeywordGetter>(SpaceshipKeyword);
    }

    /// <summary>The box around every part's outside model. An estimate: the parts' boxes are looser than the models. The game measures
    /// the loaded models and falls back on this.</summary>
    ObjectBounds Size(ShipModel ship, List<IGenericBaseFormGetter> records)
    {
        var box = new ShipBox();
        for (var i = 0; i < records.Count; i++)
            foreach (var link in records[i].Components.OfType<IFormLinkDataComponentGetter>().SelectMany(c => c.Links ?? []).Where(l => l.Keyword.FormKey == ExteriorLink))
                if (ShipRecords.Find(game, link.LinkedForm.FormKey) is IPackInGetter { ObjectBounds: { } bounds })
                    box.Add(bounds, ShipPlace.At(ship.Parts[i].Position, ship.Parts[i].Rotation));
        return box.Bounds();
    }
}

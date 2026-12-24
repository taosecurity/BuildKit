// The second pass of a ship file's checks: every part is looked up in the game's records, and the flight check.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

/// <summary>What a part does for the ship.</summary>
[Flags]
internal enum ShipRole { None = 0, Cockpit = 1, Reactor = 2, Engine = 4, GravDrive = 8, Gear = 16, Bay = 32, Docker = 64, Weapon = 128, All = 255 }

/// <summary>The Ship Builder's category of each part: a part's recipe (COBJ) has it, and a recipe can make a list of variants.</summary>
internal sealed class ShipCategories
{
    static readonly Dictionary<FormKey, ShipRole> RoleOf = new()
    {
        [Vanilla(0x29C46E)] = ShipRole.Cockpit, [Vanilla(0x29C475)] = ShipRole.Reactor, [Vanilla(0x29C46D)] = ShipRole.Engine,
        [Vanilla(0x29C474)] = ShipRole.GravDrive, [Vanilla(0x29C46F)] = ShipRole.Gear, [Vanilla(0x29C470)] = ShipRole.Bay,
        [Vanilla(0x29C472)] = ShipRole.Docker, [Vanilla(0x2C155B)] = ShipRole.Weapon,
        [Vanilla(0x266EF6)] = ShipRole.All,   // Category_ShipMod_NonModular: a Starborn ship is one part
    };

    /// <summary>A part without a recipe still says what it does by a value it adds to the ship.</summary>
    static readonly Dictionary<FormKey, ShipRole> RoleOfValue = new()
    {
        [Vanilla(0x002963)] = ShipRole.Cockpit,     // SpaceshipTargetLockTime
        [Vanilla(0x001018)] = ShipRole.Reactor,     // SpaceshipMaxAvailablePower
        [Vanilla(0x00ACDC)] = ShipRole.Engine,      // SpaceshipEnginePartForce
        [Vanilla(0x2BFAFD)] = ShipRole.GravDrive,   // SpaceshipGravJumpThrust
        [Vanilla(0x30B58A)] = ShipRole.Gear,        // SpaceshipLanderRating
    };

    static readonly FormKey WeaponLink = Vanilla(0x0179DD);   // SpaceshipPartLinkedWeapon
    static readonly FormKey BayKeyword = Vanilla(0x101B43);   // SpaceshipModuleSnapBay: every landing bay has it, and no other part

    readonly Dictionary<FormKey, ShipRole> byRecipe = [];

    readonly List<(FormKey Recipe, string Plugin)> unread = [];

    /// <summary>The recipes that Mutagen can't read, each with the plugin it was read from. What they make isn't known.</summary>
    public IReadOnlyList<(FormKey Recipe, string Plugin)> Unread => unread;

    internal static FormKey Vanilla(uint id) => new(ModKey.FromFileName("Starfield.esm"), id);

    public ShipCategories(GameData game)
    {
        var lists = game.LoadOrder.Select(m => m.FormLists).ToList();   // once, as in ShipRecords.Find
        foreach (var plugin in game.LoadOrder)
        {
            var recipes = plugin.ConstructibleObjects;
            foreach (var key in recipes.FormKeys)
                try { Read(recipes.TryGetValue(key)!, lists); }
                catch (RecordException) { unread.Add((key, plugin.ModKey.FileName)); }
        }
    }

    void Read(IConstructibleObjectGetter recipe, List<IStarfieldGroupGetter<IFormListGetter>> lists)
    {
        var role = (recipe.RecipeFilters ?? []).Aggregate(ShipRole.None, (r, k) => r | RoleOf.GetValueOrDefault(k.FormKey));
        if (role == ShipRole.None) return;
        Mark(recipe.CreatedObject.FormKey, role);
        foreach (var variant in lists.Select(l => l.TryGetValue(recipe.CreatedObject.FormKey)).LastOrDefault(l => l != null)?.Items ?? [])
            Mark(variant.FormKey, role);
    }

    void Mark(FormKey part, ShipRole role) => byRecipe[part] = byRecipe.GetValueOrDefault(part) | role;

    public ShipRole Of(IGenericBaseFormGetter part) =>
        byRecipe.GetValueOrDefault(part.FormKey)
        | part.Components.OfType<IPropertySheetComponentGetter>().SelectMany(c => c.Properties ?? []).Aggregate(ShipRole.None, (r, p) => r | RoleOfValue.GetValueOrDefault(p.ActorValue.FormKey))
        | (part.Components.OfType<IKeywordFormComponentGetter>().SelectMany(c => c.Keywords ?? []).Any(k => k.FormKey == BayKeyword) ? ShipRole.Bay : ShipRole.None)
        | (part.Components.OfType<IFormLinkDataComponentGetter>().SelectMany(c => c.Links ?? []).Any(l => l.Keyword.FormKey == WeaponLink) ? ShipRole.Weapon : ShipRole.None);
}

/// <summary>Looks up one ship's parts, and adds what is wrong to its problems.</summary>
internal sealed class ShipParts
{
    static readonly FormKey ModuleTemplate = ShipCategories.Vanilla(0x03058E);   // SpaceshipModule, the template of every ship part

    readonly GameData game;
    readonly ShipModel ship;
    readonly List<ShipFileProblem> problems;

    /// <summary>The record of each part, in the file's order; null when it was not found.</summary>
    public IReadOnlyList<IGenericBaseFormGetter?> Records { get; }

    ShipParts(ShipModel ship, GameData game, List<ShipFileProblem> problems)
    {
        (this.ship, this.game, this.problems) = (ship, game, problems);
        var gone = OpenPlugins();
        Records = ship.Parts.Select(p => gone.Contains(p.Part.ModKey) ? null : FindPart(p)).ToList();
    }

    public static ShipParts Find(ShipModel ship, GameData game, List<ShipFileProblem> problems) => new(ship, game, problems);

    void Add(int line, string at, string text, params object[] parts) => problems.Add(ShipFileReader.Problem(line, at, text, parts));

    /// <summary>Opens the plugins of the parts, Starfield.esm first and the rest by name, so that the order of the
    /// parts changes nothing. Returns those that can't be opened; each is one problem, however many parts it has.</summary>
    HashSet<ModKey> OpenPlugins()
    {
        var gone = new HashSet<ModKey>();
        foreach (var plugin in ship.Parts.GroupBy(p => p.Part.ModKey).OrderBy(g => g.Key.FileName.String, StringComparer.OrdinalIgnoreCase))
            try { game.Open(plugin.Key.FileName); }
            catch (Exception e) when (e is FileNotFoundException or InvalidDataException)
            {
                gone.Add(plugin.Key);
                Add(plugin.First().Line, "", game.Locate(plugin.Key.FileName) == null ? "pluginGone" : "pluginUnread", QuestFile.Count(plugin.Count(), "part"), plugin.Key.FileName, e.Message.TrimEnd('.'), plugin.Count() == 1 ? "it" : "them");
            }
        return gone;
    }

    static string At(ShipPart part) => $"part {part.Id}";

    IGenericBaseFormGetter? FindPart(ShipPart part)
    {
        if (ShipRecords.Find(game, part.Part) is not IGenericBaseFormGetter { IsDeleted: false } record) Add(part.Line, At(part), "partGone", part.Part, part.Part.ModKey.FileName);
        else if (!IsPart(record)) Add(part.Line, At(part), "notPart", part.Part, record.EditorID ?? "");
        else return record;
        return null;
    }

    /// <summary>Whether the record is made from the template of every ship part, or from another part. None of the 2066 parts of the plugins we
    /// looked at on 2026-12-24 has another part as its template, but a mod's can.</summary>
    bool IsPart(IGenericBaseFormGetter record)
    {
        var seen = new HashSet<FormKey>();
        for (var at = record; at != null && seen.Add(at.FormKey); at = ShipRecords.Find(game, at.Template.FormKey) as IGenericBaseFormGetter)
            if (at.Template.FormKey == ModuleTemplate) return true;
        return false;
    }

    // ---- the flight check ----

    /// <summary>What a ship needs. Stops = without it the player can't board, fly or land the ship, so it isn't built.</summary>
    static readonly (ShipRole Role, string Name, string Why, bool Stops)[] Needed =
    [
        (ShipRole.Cockpit, "cockpit", "nobody can fly it", true),
        (ShipRole.Reactor, "reactor", "nothing has power", true),
        (ShipRole.Engine, "engine", "it can't move", true),
        (ShipRole.Gear, "landing gear", "it can't stand on a landing pad", true),
        (ShipRole.Bay, "landing bay", "nobody can board it on the ground", true),
        (ShipRole.GravDrive, "grav drive", "it can't jump to another system", false),
        (ShipRole.Docker, "docker", "it can't dock with a station or another ship", false),
    ];

    /// <summary>Checks that the ship can fly. Only when every part was found: a missing record would be reported twice.</summary>
    public void FlightCheck(ShipCategories categories)
    {
        if (ship.Decorations.Count > 0) Add(ship.DecorationsLine, "", "decorations", QuestFile.Count(ship.Decorations.Count, "decoration"));
        if (Records.Any(r => r == null)) return;
        var roles = Records.Select(r => categories.Of(r!)).ToList();
        var all = roles.Aggregate(ShipRole.None, (a, b) => a | b);
        var missing = Needed.Where(n => (all & n.Role) == 0).ToList();
        var unread = categories.Unread;
        if (missing.Count > 0 && unread.Count > 0) Add(ship.PartsLine, "flight check", "recipesUnread", QuestFile.Count(unread.Count, "recipe"), unread[0].Recipe, unread[0].Plugin);
        foreach (var (_, name, why, stops) in missing)
            Add(ship.PartsLine, "flight check", stops && unread.Count == 0 ? "noRole" : "noRole2", name, why);
        for (var group = 0; group < ship.WeaponGroups.Length; group++)
            if (ship.WeaponGroups[group] is { } id)
            {
                var index = IndexOf(id);
                if (index < 0) Add(ship.WeaponLine, "flight check", "weaponPartGone", group + 1, id);
                else if ((roles[index] & ShipRole.Weapon) == 0) Add(ship.WeaponLine, "flight check", "notWeapon", group + 1, id);
            }
    }

    int IndexOf(int id)
    {
        for (var i = 0; i < ship.Parts.Count; i++) if (ship.Parts[i].Id == id) return i;
        return -1;
    }
}

/// <summary>Finds a record by its form key among the kinds that can stand in a ship.</summary>
internal static class ShipRecords
{
    static readonly Func<IStarfieldModGetter, Func<FormKey, IStarfieldMajorRecordGetter?>>[] Groups =
    [
        m => m.MoveableStatics.TryGetValue, m => m.Statics.TryGetValue, m => m.PackIns.TryGetValue,
        m => m.ProjectedDecals.TryGetValue, m => m.Lights.TryGetValue, m => m.Activators.TryGetValue,
        m => m.Furniture.TryGetValue, m => m.Containers.TryGetValue, m => m.Doors.TryGetValue,
        m => m.Terminals.TryGetValue, m => m.StaticCollections.TryGetValue, m => m.MiscItems.TryGetValue,
        m => m.Books.TryGetValue, m => m.Weapons.TryGetValue, m => m.Armors.TryGetValue, m => m.Ammunitions.TryGetValue,
        m => m.Ingestibles.TryGetValue, m => m.Keys.TryGetValue, m => m.GenericBaseForms.TryGetValue,
        m => m.SoundMarkers.TryGetValue, m => m.IdleMarkers.TryGetValue, m => m.TextureSets.TryGetValue,
        m => m.Hazards.TryGetValue, m => m.LeveledItems.TryGetValue, m => m.FormLists.TryGetValue, m => m.AcousticSpaces.TryGetValue,
        m => m.Florae.TryGetValue,
    ];

    /// <summary>The record, from the plugin that owns it, or null.</summary>
    public static IStarfieldMajorRecordGetter? Find(GameData game, FormKey key)
    {
        if (key.IsNull || game.TryOpen(key.ModKey.FileName) is not { } plugin) return null;
        // Mutagen reads a whole group again each time a plugin is asked for it (35 MB for the ship parts of Starfield.esm), and a
        // record keeps its group in memory. So each group is asked for once.
        var known = Known.GetValue(plugin, _ => new Func<FormKey, IStarfieldMajorRecordGetter?>?[Groups.Length]);
        for (int i = 0; i < Groups.Length; i++) if ((known[i] ??= Groups[i](plugin))(key) is { } record) return record;
        return null;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IStarfieldModGetter, Func<FormKey, IStarfieldMajorRecordGetter?>?[]> Known = [];
}

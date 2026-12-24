// The one table of a ship file's rules (README.md, "Ship files"): field names, which are required, limits, and the message
// texts. ShipFileReader.cs applies it. Built like QuestFileRules.cs.
namespace BuildKit;

internal enum ShipFieldKind { Text, Whole, Number, FormKey, Plugin, Color, YesNo, Object }

/// <summary>One field. List = a list of these, with AtLeast to AtMost entries. OrNull = null is allowed (in a list: for an
/// entry). ListOrNull = null is allowed instead of the list. Min and Max limit a number. Of names the shape of an Object.</summary>
internal sealed record ShipField(string Name, ShipFieldKind Kind, bool Required = true, bool OrNull = false, bool List = false, bool ListOrNull = false,
    string? Of = null, int AtLeast = 0, int AtMost = int.MaxValue, double Min = -ShipFileRules.Far, double Max = ShipFileRules.Far);

/// <summary>A message: what is wrong and how to fix it, with {0}, {1}... for the parts that change.</summary>
internal sealed record ShipText(string What, string Fix);

internal static class ShipFileRules
{
    /// <summary>The version of the file's layout, in its "shipFile" field.</summary>
    public const int Version = 1;
    /// <summary>More than any ship measures, in meters; a larger number is damage.</summary>
    public const double Far = 100_000;
    /// <summary>The next free ID, one more than the highest, has to fit too (the weapon groups hold a signed number).</summary>
    public const int MaxId = int.MaxValue - 1;
    public const int WeaponGroups = 3;
    /// <summary>A record's field holds up to 65,535 bytes. The ship's list of parts is one field (BUO4), with 36 bytes for each part.</summary>
    public const int MaxParts = ushort.MaxValue / 36;
    /// <summary>The longest text that BuildKit makes of names is the plugin's description: up to five names, a byte for each letter, and
    /// under 100 bytes around them, in one field.</summary>
    public const int MaxName = (ushort.MaxValue - 100) / 5;

    public static readonly IReadOnlyDictionary<string, ShipField[]> Shapes = new Dictionary<string, ShipField[]>
    {
        ["file"] =
        [
            new("shipFile", ShipFieldKind.Whole),
            new("name", ShipFieldKind.Text),
            new("designer", ShipFieldKind.Text, Required: false, OrNull: true),
            new("madeBy", ShipFieldKind.Text, Required: false, OrNull: true),
            new("gameVersion", ShipFieldKind.Text, Required: false, OrNull: true),
            new("template", ShipFieldKind.FormKey, OrNull: true),
            new("weaponGroups", ShipFieldKind.Whole, OrNull: true, List: true, AtLeast: WeaponGroups, AtMost: WeaponGroups, Min: 0, Max: MaxId),
            new("parts", ShipFieldKind.Object, List: true, Of: "part", AtLeast: 1),
            new("decorations", ShipFieldKind.Object, List: true, Of: "decoration"),
            new("plugins", ShipFieldKind.Plugin, List: true),
        ],
        ["part"] =
        [
            new("id", ShipFieldKind.Whole, Min: 0, Max: MaxId),
            new("part", ShipFieldKind.FormKey),
            new("name", ShipFieldKind.Text, Required: false, OrNull: true),
            new("position", ShipFieldKind.Number, List: true, AtLeast: 3, AtMost: 3),
            new("rotation", ShipFieldKind.Number, List: true, AtLeast: 3, AtMost: 3),
            new("paint", ShipFieldKind.Color, OrNull: true, List: true, ListOrNull: true, AtLeast: 3, AtMost: 3),
        ],
        ["decoration"] =
        [
            new("item", ShipFieldKind.FormKey),
            new("name", ShipFieldKind.Text, Required: false, OrNull: true),
            new("placed", ShipFieldKind.YesNo),
            new("position", ShipFieldKind.Number, List: true, AtLeast: 3, AtMost: 3),
            new("rotation", ShipFieldKind.Number, List: true, AtLeast: 3, AtMost: 3),
            new("scale", ShipFieldKind.Number, Min: 0.001),
        ],
    };

    /// <summary>What a value is called in messages, and an example.</summary>
    public static readonly IReadOnlyDictionary<ShipFieldKind, (string Name, string Example)> Kinds = new Dictionary<ShipFieldKind, (string, string)>
    {
        [ShipFieldKind.Text] = ("a text", "\"Example Runner\""),
        [ShipFieldKind.Whole] = ("a whole number", "1"),
        [ShipFieldKind.Number] = ("a number", "19.61"),
        [ShipFieldKind.FormKey] = ("a form key", "\"27000F:Starfield.esm\""),
        [ShipFieldKind.Plugin] = ("a plugin's file name", "\"Starfield.esm\""),
        [ShipFieldKind.Color] = ("a color", "[0.313726, 0.384314, 0.168627]"),
        [ShipFieldKind.YesNo] = ("true or false", "true"),
        [ShipFieldKind.Object] = ("an entry in { }", "{ ... }"),
    };

    /// <summary>These texts don't stop a build; every other one does.</summary>
    public static readonly IReadOnlySet<string> Warnings = new HashSet<string>
    {
        "notWeapon", "weaponPartGone", "decorations", "noRole2", "recipesUnread", "noOutside",
    };

    public static readonly IReadOnlyDictionary<string, ShipText> Texts = new Dictionary<string, ShipText>
    {
        // the file
        ["notUtf8"] = new("the file isn't saved as UTF-8", "save it as UTF-8 in your editor"),
        ["syntax"] = new("the file can't be read any further: {0}", "if the file was cut short, make it again; otherwise look for a missing comma, quote or bracket here or on the line before"),
        ["version"] = new("this version reads ship files of version {0}, not {1}", "use the version of this tool that the file was made for, or make the file again"),
        ["unknown"] = new("there is no field \"{0}\" here", "use {1}, or take it out"),
        ["repeated"] = new("\"{0}\" is already here on line {1}", "keep one of them"),
        ["missing"] = new("\"{0}\" is missing", "add \"{0}\": {1}"),
        ["type"] = new("this is {0}, not {1}", "write {1}, such as {2}"),
        ["empty"] = new("the text is empty", "write a text"),
        ["range"] = new("{0} is not from {1} to {2}", "write a number from {1} to {2}"),
        ["count"] = new("the list has {0}, and it needs {1}", "write {1}"),
        ["formKey"] = new("\"{0}\" is not a form key", "write six hex digits, a colon and the plugin's file name, such as \"27000F:Starfield.esm\""),
        ["pluginName"] = new("\"{0}\" is not a plugin's file name", "write only the file name, such as \"Starfield.esm\""),
        ["color"] = new("\"{0}\" is not a color", "write red, green and blue from 0 to 1, such as [0.313726, 0.384314, 0.168627], or # and six hex digits, such as \"#50622B\", or null for the part's default"),
        ["idTwice"] = new("another part has the ID {0} too, on line {1}", "give every part an ID of its own"),
        ["pluginNotListed"] = new("{0} is not in the list of \"plugins\" on line {1}", "add it to that list, or correct the form key"),
        ["tooManyParts"] = new("the ship has {0} parts, and a plugin can hold {1}", "take parts off in the Ship Builder and make the file again"),
        // the plugin
        ["noName"] = new("the ship's name \"{0}\" and the file's name have no letter A to Z and no digit, and the records are named after them", "put one in the file's name"),
        ["nameLetters"] = new("the ship's name \"{0}\" has letters that a plugin can't hold: {1}", "use only Western European letters in \"name\", such as A to Z and \u00C9"),
        ["nameControl"] = new("the ship's name \"{0}\" has control characters, such as a line break; they are shown here as \\x and a number", "take them out"),
        ["nameLong"] = new("the ship's name has {0} characters, and BuildKit takes up to {1}", "write a shorter name"),
        ["nameTwice"] = new("the ship in {0} would get the same record names ({1})", "give one of the ships another name"),
        ["removed"] = new("the plugin was built before with records that this build doesn't make: {0}", "if you left out a ship, add its file again; if you changed a ship's name, its file's name or --prefix, change it back; or add --forget-removed to give up these FormIDs for good (a save that has a ship with one of them loses it)"),
        // the game's records
        ["pluginGone"] = new("the file has {0} from {1}, and that plugin isn't there: {2}", "install the mod that has {1}, or replace {3} in the Ship Builder and make the file again"),
        ["pluginUnread"] = new("the file has {0} from {1}, and that plugin can't be opened: {2}", "install the master that is missing, or update the mod that has {1}, or replace {3} in the Ship Builder and make the file again"),
        ["partGone"] = new("there is no ship part {0} in the installed {1}", "update the mod that has {1}, or replace the part in the Ship Builder and make the file again"),
        ["notPart"] = new("{0} is \"{1}\", not a ship part", "write the ID of a ship part, or replace the part in the Ship Builder and make the file again"),
        ["decorations"] = new("{0} won't be in the plugin: this version builds a ship without what is placed inside it", "nothing to do"),
        // the flight check
        ["noRole"] = new("the ship has no {0}, so {1}", "add one in the Ship Builder and make the file again"),
        ["noRole2"] = new("the ship has no {0}, so {1}", "add one in the Ship Builder and make the file again, or keep the ship as it is"),
        ["recipesUnread"] = new("{0} can't be read, so the flight check may not know what a part does; the first is {1} in {2}", "update that mod, or ignore the flight check's warnings if the ship flies and lands in the game"),
        ["weaponPartGone"] = new("weapon group {0} names part {1}, which the ship doesn't have, so the group will be empty", "write the \"id\" of a weapon part in \"weaponGroups\", or null for an empty group"),
        ["notWeapon"] = new("weapon group {0} names part {1}, which is not a weapon", "write the \"id\" of a weapon part in \"weaponGroups\", or null for an empty group"),
        // the scene
        ["noOutside"] = new("{0} has no {1} model that can be listed", "nothing to do: it is left out of the scene"),
    };
}

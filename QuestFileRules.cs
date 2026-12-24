// The one table of a quest file's rules: field names and their order, which are required, limits, and message texts
// QuestFileReader.cs applies it. The guided page gets the same table, so keep
// everything here plain data: names, numbers and texts, no code that the page would have to repeat.
namespace BuildKit;

/// <summary>What a field of a quest file holds.</summary>
internal enum QuestFieldKind
{
    /// <summary>A text for the player or the plugin header.</summary>
    Text,
    /// <summary>One line of the modder's own Papyrus.</summary>
    Papyrus,
    /// <summary>A name that ends up in EditorIDs and scripts: letters, digits and _, a letter first.</summary>
    Id,
    /// <summary>A script's name: names joined by ":".</summary>
    Script,
    /// <summary>The EditorID of a record of the game.</summary>
    Game,
    /// <summary>A plugin's file name.</summary>
    Plugin,
    /// <summary>One of the texts in Values.</summary>
    Choice,
    Whole, Number, Bool,
    /// <summary>The name or number of another entry of the file; Of names the row of <see cref="QuestFileRules.Refs"/>.</summary>
    Ref,
    /// <summary>An entry in { }; Of names its shape.</summary>
    Object,
    /// <summary>An entry in { } with field names of the modder's own; Of names the shape of each value.</summary>
    Map,
}

/// <summary>One field. List = the field holds a list of these, with at least AtLeast and at most AtMost entries. Min and
/// Max limit a number (for a Ref to a stage: the highest stage that can be set there). With = the field makes sense only
/// beside this other field (WithValue: only when that field has this value). NeededWith = required beside that field.
/// Tags = a text where the game fills in &lt;Alias=Name&gt;.</summary>
internal sealed record QuestField(string Name, QuestFieldKind Kind, bool Required = false, bool List = false, string? Of = null,
    int Min = 0, int Max = int.MaxValue, int AtLeast = 0, int AtMost = int.MaxValue, string[]? Values = null,
    string? With = null, string? WithValue = null, string? NeededWith = null, bool Tags = false);

/// <summary>The fields of one kind of entry, in the order the page writes them. Title and Key name an entry in messages
/// (stage 40, character "Clerk"). Defines = other entries can refer to it by its Key. OneOf = exactly one of these fields
/// must be there.</summary>
internal sealed record QuestShape(QuestField[] Fields, string? Title = null, string? Key = null, bool Defines = false, string[]? OneOf = null);

/// <summary>What a Ref can name. What and Needs say it in messages; Kinds = the titles of the shapes it can be; Lists = where
/// such entries are added; Only = "new" (a new character), "one" (not a group) or "marker" (a place needs its marker);
/// Also = names that are always there; OrGame = any other name is the EditorID of a record of the game.</summary>
internal sealed record QuestRef(string What, string Needs, string[] Kinds, string Lists, bool Numbers = false, string? Only = null,
    string[]? Also = null, bool OrGame = false);

/// <summary>A message: what is wrong and how to fix it, with {0}, {1}... for the parts that change.</summary>
internal sealed record QuestText(string What, string Fix);

internal static class QuestFileRules
{
    /// <summary>The version of the file's format, in its "questFile" field.</summary>
    public const int Version = 1;
    /// <summary>The highest stage or objective number a plugin can hold.</summary>
    public const int MaxNumber = ushort.MaxValue;
    /// <summary>The highest stage a scene can set, in a choice or at its end.</summary>
    public const int MaxSceneStage = short.MaxValue;
    public const int MaxCount = 99;
    /// <summary>The alias BuildKit always makes for the player.</summary>
    public const string Player = "Player";
    /// <summary>The names (after the prefix) of the debug option and its group.</summary>
    public const string DebugOption = "Option_Debug", OptionGroup = "Options";

    /// <summary>Starfield drops a plugin from Plugins.txt when its name ends in one of these.</summary>
    public static readonly string[] OfficialEndings = ["Starfield", "Constellation", "OldMars", "ShatteredSpace"];
    public const string BlueprintStart = "BlueprintShips-";

    static QuestField F(string name, QuestFieldKind kind, bool required = false) => new(name, kind, required);

    /// <summary>What a stage can do: one of these per entry of its "do" list.</summary>
    static readonly string[] Actions = ["show", "complete", "give", "pay", "message", "bring", "place", "startScene", "papyrus"];

    public static readonly IReadOnlyDictionary<string, QuestShape> Shapes = new Dictionary<string, QuestShape>
    {
        ["file"] = new([
            F("questFile", QuestFieldKind.Whole, true),
            F("plugin", QuestFieldKind.Object, true) with { Of = "plugin" },
            F("masters", QuestFieldKind.Plugin, true) with { List = true, AtLeast = 1 },
            F("prefix", QuestFieldKind.Id, true),
            F("quest", QuestFieldKind.Object, true) with { Of = "quest" },
            F("debugOption", QuestFieldKind.Object) with { Of = "debugOption" },
            F("characters", QuestFieldKind.Object) with { List = true, Of = "character" },
            F("items", QuestFieldKind.Object) with { List = true, Of = "item" },
            F("terminals", QuestFieldKind.Object) with { List = true, Of = "terminal" },
            F("places", QuestFieldKind.Object) with { List = true, Of = "place" },
            F("messages", QuestFieldKind.Object) with { List = true, Of = "message" },
            F("stages", QuestFieldKind.Object, true) with { List = true, Of = "stage", AtLeast = 1 },
            F("objectives", QuestFieldKind.Object) with { List = true, Of = "objective" },
            F("conversations", QuestFieldKind.Object) with { List = true, Of = "conversation" },
            F("scenes", QuestFieldKind.Object) with { List = true, Of = "scene" },
            F("scripts", QuestFieldKind.Object) with { List = true, Of = "script" },
        ]),
        ["plugin"] = new([
            F("file", QuestFieldKind.Plugin, true),
            F("author", QuestFieldKind.Text, true),
            F("description", QuestFieldKind.Text),
            F("style", QuestFieldKind.Choice) with { Values = ["light", "medium", "full"] },
        ]),
        ["quest"] = new([
            F("id", QuestFieldKind.Id, true),
            F("name", QuestFieldKind.Text, true) with { Tags = true },
            F("type", QuestFieldKind.Game),
            F("startsWithGame", QuestFieldKind.Bool),
        ], Key: "id", Defines: true),
        ["debugOption"] = new([F("group", QuestFieldKind.Text, true)]),
        ["character"] = new([
            F("id", QuestFieldKind.Id, true),
            F("gameCharacter", QuestFieldKind.Game),
            F("template", QuestFieldKind.Game),
            F("name", QuestFieldKind.Text) with { With = "template", NeededWith = "template" },
            F("count", QuestFieldKind.Whole) with { With = "template", Min = 1, Max = MaxCount },
        ], "character", "id", true, ["gameCharacter", "template"]),
        ["item"] = new([
            F("id", QuestFieldKind.Id, true),
            F("kind", QuestFieldKind.Choice, true) with { Values = ["note", "slate"] },
            F("shape", QuestFieldKind.Game, true),
            F("name", QuestFieldKind.Text, true),
            F("text", QuestFieldKind.Text, true),
            F("headerLeft", QuestFieldKind.Text) with { With = "kind", WithValue = "slate" },
            F("headerRight", QuestFieldKind.Text) with { With = "kind", WithValue = "slate" },
            F("carriedBy", QuestFieldKind.Ref) with { Of = "newCharacter" },
            F("questItem", QuestFieldKind.Bool),
        ], "item", "id", true),
        ["terminal"] = new([
            F("id", QuestFieldKind.Id, true),
            F("shape", QuestFieldKind.Game, true),
            F("name", QuestFieldKind.Text, true),
            F("entries", QuestFieldKind.Object, true) with { List = true, Of = "entry", AtLeast = 1, AtMost = Terminals.MaxEntries },
        ], "terminal", "id", true),
        ["entry"] = new([
            F("title", QuestFieldKind.Text, true),
            F("text", QuestFieldKind.Text, true),
            F("stage", QuestFieldKind.Ref) with { Of = "stage" },
        ], "entry"),
        ["place"] = new([
            F("id", QuestFieldKind.Id, true),
            F("keywords", QuestFieldKind.Game) with { List = true },
            F("markerTypes", QuestFieldKind.Game) with { List = true },
            F("marker", QuestFieldKind.Game),
        ], "place", "id", true),
        ["message"] = new([
            F("id", QuestFieldKind.Id, true),
            F("text", QuestFieldKind.Text, true),
            F("seconds", QuestFieldKind.Whole) with { Min = 1, Max = 60 },
        ], "message", "id", true),
        ["stage"] = new([
            F("stage", QuestFieldKind.Whole, true) with { Max = MaxNumber },
            F("log", QuestFieldKind.Text) with { Tags = true },
            F("when", QuestFieldKind.Object) with { Of = "when" },
            F("do", QuestFieldKind.Object) with { List = true, Of = "action" },
            F("end", QuestFieldKind.Choice) with { Values = ["complete", "fail"] },
        ], "stage", "stage", true),
        ["when"] = new([
            F("arrives", QuestFieldKind.Game),
            F("read", QuestFieldKind.Ref) with { Of = "item" },
            F("has", QuestFieldKind.Ref) with { Of = "anyItem" },
            F("count", QuestFieldKind.Whole) with { With = "has", Min = 1, Max = MaxCount },
            F("killed", QuestFieldKind.Ref) with { Of = "character" },
            F("after", QuestFieldKind.Ref) with { Of = "stage" },
        ], OneOf: ["arrives", "read", "has", "killed"]),
        ["action"] = new([
            F("show", QuestFieldKind.Ref) with { Of = "objective" },
            F("complete", QuestFieldKind.Ref) with { Of = "objective" },
            F("give", QuestFieldKind.Ref) with { Of = "item" },
            F("pay", QuestFieldKind.Whole) with { Min = 1 },
            F("message", QuestFieldKind.Ref) with { Of = "message" },
            F("bring", QuestFieldKind.Ref) with { Of = "newCharacter" },
            F("fight", QuestFieldKind.Bool) with { With = "bring" },
            F("place", QuestFieldKind.Ref) with { Of = "terminal" },
            F("startScene", QuestFieldKind.Ref) with { Of = "scene" },
            F("papyrus", QuestFieldKind.Papyrus),
        ], OneOf: Actions),
        ["objective"] = new([
            F("objective", QuestFieldKind.Whole, true) with { Max = MaxNumber },
            F("text", QuestFieldKind.Text, true) with { Tags = true },
            F("targets", QuestFieldKind.Ref) with { List = true, Of = "target" },
        ], "objective", "objective", true),
        ["conversation"] = new([
            F("id", QuestFieldKind.Id, true),
            F("speaker", QuestFieldKind.Ref, true) with { Of = "oneCharacter" },
            F("talkMenu", QuestFieldKind.Text, true) with { Tags = true },
            F("if", QuestFieldKind.Object) with { Of = "if" },
            F("opening", QuestFieldKind.Text, true) with { List = true, AtLeast = 1, Tags = true },
            F("choices", QuestFieldKind.Object, true) with { List = true, Of = "choice", AtLeast = 1, AtMost = Quests.MaxChoices },
        ], "conversation", "id", true),
        ["if"] = new([
            F("done", QuestFieldKind.Ref) with { List = true, Of = "stage" },
            F("notDone", QuestFieldKind.Ref) with { List = true, Of = "stage" },
        ]),
        ["choice"] = new([
            F("id", QuestFieldKind.Id),
            F("player", QuestFieldKind.Text, true) with { Tags = true },
            F("reply", QuestFieldKind.Text, true) with { Tags = true },
            F("stage", QuestFieldKind.Ref) with { Of = "stage", Max = MaxSceneStage },
            F("goodbye", QuestFieldKind.Bool),
        ], "choice", "id"),
        ["scene"] = new([
            F("id", QuestFieldKind.Id, true),
            F("first", QuestFieldKind.Ref, true) with { Of = "oneCharacter" },
            F("second", QuestFieldKind.Ref, true) with { Of = "oneCharacter" },
            F("lines", QuestFieldKind.Object, true) with { List = true, Of = "line", AtLeast = 1 },
            F("start", QuestFieldKind.Choice) with { Values = ["quest"] },
            F("stage", QuestFieldKind.Ref) with { Of = "stage", Max = MaxSceneStage },
        ], "scene", "id", true),
        ["line"] = new([
            F("by", QuestFieldKind.Ref, true) with { Of = "oneCharacter" },
            F("text", QuestFieldKind.Text, true) with { Tags = true },
        ], "line"),
        ["script"] = new([
            F("name", QuestFieldKind.Script, true),
            F("on", QuestFieldKind.Ref, true) with { Of = "holder" },
            F("properties", QuestFieldKind.Map) with { Of = "property" },
        ], "script", "name"),
        ["property"] = new([
            F("record", QuestFieldKind.Ref) with { Of = "record" },
            F("alias", QuestFieldKind.Ref) with { Of = "alias" },
            F("int", QuestFieldKind.Whole) with { Min = int.MinValue },
            F("float", QuestFieldKind.Number),
            F("bool", QuestFieldKind.Bool),
            F("text", QuestFieldKind.Text) with { Tags = true },     // the modder's own script knows what it is for
        ], "property", OneOf: ["record", "alias", "int", "float", "bool", "text"]),
    };

    public static readonly IReadOnlyDictionary<string, QuestRef> Refs = new Dictionary<string, QuestRef>
    {
        ["character"] = new("character", "a character", ["character"], "\"characters\""),
        ["newCharacter"] = new("new character", "a new character (one with a \"template\")", ["character"], "\"characters\"", Only: "new"),
        ["oneCharacter"] = new("character", "one character", ["character"], "\"characters\"", Only: "one"),
        ["item"] = new("item", "an item", ["item"], "\"items\""),
        ["anyItem"] = new("item", "an item", ["item"], "\"items\"", OrGame: true),
        ["terminal"] = new("terminal", "a terminal", ["terminal"], "\"terminals\""),
        ["message"] = new("message", "a message", ["message"], "\"messages\""),
        ["scene"] = new("scene", "a scene", ["scene"], "\"scenes\""),
        ["stage"] = new("stage", "a stage", ["stage"], "\"stages\"", Numbers: true),
        ["objective"] = new("objective", "an objective", ["objective"], "\"objectives\"", Numbers: true),
        ["target"] = new("character, item or place", "a character, an item or a place with a \"marker\"", ["character", "item", "place"],
            "\"characters\", \"items\" or \"places\"", Only: "marker"),
        ["holder"] = new("character, item or place", "\"quest\", \"Player\", a character, an item or a place", ["character", "item", "place"],
            "\"characters\", \"items\" or \"places\"", Also: ["quest", Player]),
        // The aliases BuildKit makes: see QuestFileReader.AliasNames.
        ["alias"] = new("alias", "the alias of one character, item or place", [], "\"characters\", \"items\" or \"places\"", Also: [Player]),
        ["record"] = new("record", "a record", ["quest", "character", "item", "terminal", "message", "conversation", "scene"], "\"items\"", OrGame: true),
    };

    public static readonly IReadOnlyDictionary<string, QuestText> Texts = new Dictionary<string, QuestText>
    {
        ["notUtf8"] = new("the file isn't saved as UTF-8", "save it as UTF-8 in your editor"),
        ["syntax"] = new("the file can't be read any further: {0}", "look for a missing comma, quote or bracket here or on the line before"),
        ["version"] = new("this BuildKit reads quest files of version {0}, not {1}", "write {0}, or use the BuildKit version the file was made for"),
        ["unknown"] = new("there is no field \"{0}\" here", "use {1}"),
        ["repeated"] = new("\"{0}\" is already here on line {1}", "keep one of them"),
        ["missing"] = new("\"{0}\" is missing", "add \"{0}\": {1}"),
        ["neededWith"] = new("\"{0}\" is missing, and \"{2}\" needs it", "add \"{0}\": {1}"),
        ["onlyWith"] = new("\"{0}\" works only together with {1}", "take \"{0}\" out, or add {1}"),
        ["needsOne"] = new("one of {0} is missing", "add the one you want"),
        ["onlyOne"] = new("{0} can't be together in one entry", "keep one of them"),
        ["type"] = new("this is {0}, not {1}", "write {1}, such as {2}"),
        ["empty"] = new("the text is empty", "write a text"),
        ["emptyOptional"] = new("the text is empty", "write a text, or take the field out"),
        ["range"] = new("{0} is not from {1} to {2}", "write a number from {1} to {2}"),
        ["value"] = new("\"{0}\" is not one of its values", "write {1}"),
        ["few"] = new("the list is empty", "add at least {0}"),
        ["many"] = new("the list has {0} entries, and the most is {1}", "take {2} out, or split it into two"),
        ["id"] = new("\"{0}\" can't be used as a name", "use only letters, digits and _, with a letter first"),
        ["scriptName"] = new("\"{0}\" is not a script name", "write the name after Scriptname in the script, such as MyMod:MyQuestScript"),
        ["reserved"] = new("\"{0}\" is the name BuildKit gives to the player", "pick another name"),
        ["idTwice"] = new("\"{0}\" is already used on line {1}", "give every entry a name of its own (capital letters don't make a name different)"),
        ["idMade"] = new("BuildKit makes a record or alias named \"{0}\" for the entry on line {1}, so the name is taken", "pick another name"),
        ["numberTwice"] = new("{0} {1} is already on line {2}", "give every {0} a number of its own"),
        ["notThere"] = new("there is no {0} \"{1}\"", "use one of {2}, or add it to {3}"),
        ["noneThere"] = new("there is no {0} \"{1}\"", "add it to {3}"),
        ["wrongKind"] = new("\"{0}\" is {1}, and this needs {2}", "use {3}"),
        ["highStage"] = new("a choice or a scene can't set stage {0}: the highest is {1}", "give the stage a number up to {1}"),
        ["textAlias"] = new("the text names <Alias={0}>, and the quest has no such alias", "use one of {1}"),
        ["noTags"] = new("the text has {0}, which can't be filled in here, so the player would see the tag itself", "write the name instead"),
        ["percent"] = new("the text has a \"%\", which the game reads as the place of a number", "write \"percent\""),
        ["oneLine"] = new("the Papyrus has a line break", "write one line per \"papyrus\" entry"),
        ["pluginPlain"] = new("\"{0}\" is not a plain plugin file name", "write a name such as MyMod.esm, without a folder"),
        ["pluginEsm"] = new("BuildKit writes master plugins, and \"{0}\" doesn't end in .esm", "name it {1}.esm"),
        ["pluginSpace"] = new("the plugin name \"{0}\" has a space", "name it {1}"),
        ["pluginGame"] = new("\"{0}\" is the name of one of the game's own plugins", "give your plugin a name of its own"),
        ["pluginEnding"] = new("\"{0}\" ends in the name of the game's plugin {1}, and Starfield doesn't load such plugins", "name it {2}Addon.esm"),
        ["pluginBlueprint"] = new("\"{0}\" starts with BlueprintShips-, and Starfield doesn't load such plugins", "pick another name"),
        ["masterTwice"] = new("\"{0}\" is in the list twice", "take one out"),
        ["masterSelf"] = new("\"{0}\" is the plugin this file makes", "take it out: list only the plugins it uses"),
        ["placeAny"] = new("nothing says which place to pick", "add \"keywords\" or \"markerTypes\""),
        ["stageAndGoodbye"] = new("a choice with a \"stage\" already ends the conversation", "take \"goodbye\" out"),
        ["noWayOut"] = new("no choice ends the conversation, so the player can't leave it", "add \"goodbye\": true or a \"stage\" to a choice"),
        ["sameTwo"] = new("\"first\" and \"second\" are the same character", "name two different ones"),
        ["notInScene"] = new("\"{0}\" is not in this scene", "use {1} or {2}"),
        ["sceneNotStarted"] = new("nothing in this file starts the scene", "add \"start\": \"quest\", or { \"startScene\": \"{0}\" } to a stage, unless your own script starts it"),
        ["sceneAtEnd"] = new("the stage ends the quest, and its scenes stop with it", "start the scene in an earlier stage, and name this stage in the scene's \"stage\""),
        ["placeAtEnd"] = new("the stage ends the quest, and its terminals are taken away with it", "place the terminal in an earlier stage"),
        ["noEnding"] = new("no stage ends the quest, so it stays in the player's list", "add \"end\": \"complete\" to the last stage, unless your own script ends it"),
        ["afterSelf"] = new("the stage waits for itself, so it would never be set", "name the stage that comes before it, or take \"after\" out"),
        ["notGiven"] = new("no stage gives this item and nobody carries it, so the player can't get it", "add { \"give\": \"{0}\" } to a stage, or \"carriedBy\" to the item"),
        ["notBrought"] = new("no stage brings this character in, so it stays hidden", "add { \"bring\": \"{0}\" } to a stage"),
        ["notPlaced"] = new("no stage places this terminal, so the player can't use it", "add { \"place\": \"{0}\" } to a stage"),
        ["notSet"] = new("nothing sets this stage, so the quest never gets to it", "add \"when\" to it, or set it with the \"stage\" of a choice, a scene or a terminal entry"),
        // The second pass, which looks up the game's records (QuestFileBuilder.cs). The page can't have these.
        ["master"] = new("{0}", "check the name and the Data folder, or install that plugin"),
        ["gameMissing"] = new("there is no record \"{0}\" in {1}", "check the EditorID, or add the plugin that has it to \"masters\""),
        ["gameNear"] = new("there is no record \"{0}\" in {1}", "use \"{2}\" if you meant that one, or add the plugin that has the record to \"masters\""),
        ["gameKind"] = new("\"{0}\" is a record of the type {1}, and this needs {2}", "use the EditorID of {2}"),
        ["notUnique"] = new("\"{0}\" is not a unique character, so the game can't tell which one you mean", "use a character there is only one of, or make a new one with \"template\""),
        ["cantDie"] = new("the game keeps \"{0}\" from dying (its Essential flag), so this stage would never be set", "use another character, or make a new one with \"template\""),
        ["refused"] = new("{0}", "change this entry"),
        ["removed"] = new("{0} has records that this file no longer makes: {1}", "put the entries back under their old names, or build with --forget-removed to give up their FormIDs for good (an entry that you put back later gets a new one). If they belong to another quest file in this folder, don't: give each quest file a folder of its own"),
    };

    /// <summary>The messages that don't stop a build.</summary>
    public static readonly string[] Warnings = ["sceneNotStarted", "noEnding", "notGiven", "notBrought", "notPlaced", "notSet"];

    /// <summary>What a kind of field is called in messages, and an example of it.</summary>
    public static readonly IReadOnlyDictionary<QuestFieldKind, (string Name, string Example)> Kinds =
        new Dictionary<QuestFieldKind, (string, string)>
    {
        [QuestFieldKind.Text] = ("a text", "\"...\""),
        [QuestFieldKind.Papyrus] = ("a text", "\"...\""),
        [QuestFieldKind.Id] = ("a text", "\"...\""),
        [QuestFieldKind.Script] = ("a text", "\"...\""),
        [QuestFieldKind.Game] = ("a text", "\"...\""),
        [QuestFieldKind.Plugin] = ("a text", "\"...\""),
        [QuestFieldKind.Choice] = ("a text", "\"...\""),
        [QuestFieldKind.Ref] = ("a text", "\"...\""),
        [QuestFieldKind.Whole] = ("a whole number", "10"),
        [QuestFieldKind.Number] = ("a number", "1.5"),
        [QuestFieldKind.Bool] = ("true or false", "true"),
        [QuestFieldKind.Object] = ("an entry in { }", "{ ... }"),
        [QuestFieldKind.Map] = ("an entry in { }", "{ ... }"),
    };
    public static readonly (string Name, string Example) AList = ("a list in [ ]", "[ ... ]");
}

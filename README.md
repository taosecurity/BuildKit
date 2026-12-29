# BuildKit

BuildKit is a small C# library for programs that build Starfield plugins (`.esm` files) with
[Mutagen](https://github.com/Mutagen-Modding/Mutagen). It does the setup work such a builder otherwise copies from
project to project, and it writes your plugin the way Bethesda's Creation Kit does, so you can spend your time on your
mod's own records.

Get it from [NuGet](https://www.nuget.org/packages/Taosecurity.Starfield.BuildKit). It targets
**Mutagen.Bethesda.Starfield 0.55.0** exactly; each BuildKit release says which Mutagen version it was tested with,
and a new Mutagen release gets a new BuildKit release.

## First command

In a .NET 10 console project:

```
dotnet add package Taosecurity.Starfield.BuildKit
```

For AI assistants: step-by-step instructions are in [AGENTS.md](AGENTS.md).

## Example

This builder opens the game's main master, makes a light plugin with a keyword, an on-screen message and a "Show
Debug Messages (PC only)" option, keeps its FormIDs fixed, and writes it:

```csharp
using BuildKit;
using Mutagen.Bethesda;            // AddNew and other group helpers
using Mutagen.Bethesda.Starfield;

var dataDir = @"C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data";
using var game = new GameData(dataDir);
game.Open("Starfield.esm");                      // plus any other master, e.g. game.Open("SFBGS003.esm")

var mod = Plugin.New("MyMod.esm", PluginStyle.Light, "Your Name", "My Mod 0.1.0");
var kw = mod.Keywords.AddNew("MM_Keyword");      // ... your records ...
var hello = Messages.Hud(mod, "MM_Msg_Hello", "My Mod is running", 3);

var dbg = GameplayOptions.Debug(mod, "MM_Option_Debug", "My Mod's log lines on screen");
GameplayOptions.Group(mod, "MM_Options", "My Mod", [dbg]);

Console.WriteLine(IdLock.Apply(mod, "ids.lock.json"));   // commit ids.lock.json with your builder
PluginWriter.Write(mod, "out", game);                    // writes out\MyMod.esm
```

`dotnet run` printed this with BuildKit 0.7.0 and sf-mod-check 0.30.0 on the PATH, and wrote an 893-byte
`out\MyMod.esm` (the first line is shown as 0.14.0 words it):

```
> dotnet run
ID lock: 4 records, 4 new, 0 moved back to their locked IDs (a new file: there was none at C:\Mods\MyMod\ids.lock.json)
  BuildKit: Bethesda fields filled: 0 message back-out index, 0 form list add-to-list, 0 model light layer, 1 keyword, 0 story-manager quest node
  BuildKit: form version 582 set on 1 own records left at Mutagen's 576
  BuildKit: header interior cell count (INCC) set to 0 (was unset)
  BuildKit: own records written in Bethesda's FE FormID form (light plugin)
  gap check: running C:\Tools\sf-mod-check\sf-mod-check.exe gap
  gap check: MyMod.esm: 4 own records, 0 overrides, 0 compared with their master's copy
  gap check:   0 error(s), 0 warning(s)
  gap check: RESULT: OK (0 errors, 0 warnings)
  gap check: sf-mod-check 0.30.0 by Richard Bejtlich - GPL-3.0 - https://github.com/taosecurity/sf-mod-check
```

Each `BuildKit:` line is one thing it changed to match Bethesda's own plugins. The first line is the ID lock's
summary, which your builder prints. It names a new file only when there was none (since 0.14.0). The `gap check:` lines are the output of `sf-mod-check gap` (see "The gap
check" below). Without sf-mod-check, the build still succeeds and prints one line instead:
`gap check: NOT RUN (sf-mod-check was not found). Install it ...`. With an sf-mod-check older than 0.30.0, it also
prints a `gap check: WARNING:` line (see "The gap check"). Use `game.Get<IKeywordGetter>("SomeEditorID")` to look
up a record in the open masters by its EditorID.

## What it does for you

- It opens masters with the right light, medium or full flags, so FormIDs resolve correctly.
- It writes the plugin the way the Creation Kit does: the ONAM list, effect data Mutagen leaves out (EFIF and MUID),
  Bethesda-style FormIDs for light and medium plugins, and the header and record fields Bethesda always fills.
- It keeps your records' FormIDs the same from build to build, so saves and patches keep working.
- It adds a "Show Debug Messages (PC only)" option to the game's Gameplay Options.
- It makes Message records for on-screen text that also works on Xbox and PlayStation.
- It writes the same bytes for the same inputs, so you can prove a change to your builder changed nothing.

## Words used here

- **Plugin:** a mod's data file (`.esm`, `.esp` or `.esl`). It adds or changes records in the game.
- **Master:** a plugin that another plugin needs loaded before it. Starfield.esm is the master of nearly every mod.
  Every plugin BuildKit makes is itself flagged as a master.
- **Light plugin (light master):** a plugin flagged to use a small slot, so it doesn't count toward the limit of
  about 250 full plugins. A light master is a light plugin that is also flagged as a master. Medium plugins are a
  newer Starfield size between light and full.
- **Record:** one thing in a plugin, such as a weapon, a quest, a location or a setting.
- **FormID:** a record's number, such as `0002B560`. The first two digits depend on the load order.
- **EditorID:** a record's readable name, such as `Ammo_556`, used by the Creation Kit.
- **Override:** a later plugin's copy of a record from an earlier one, which replaces it in the game.
- **ONAM:** a list in the plugin's header of the master records it overrides inside cells. Without it, the game
  ignores the plugin's changes to temporary references in its masters' cells.
- **EFIF and MUID:** two small fields in every effect entry on a spell, enchantment or ingestible (food, drink or
  medicine). Mutagen leaves them out of new effects, and without them the effect never applies in game.
- **HITME:** short for "Higher Index Than Master-list Entries", a warning that some third-party plugin editors report for a FormID whose first digits point past the
  plugin's master list.
- **INCC:** a header field that holds the number of interior cells in the plugin.
- **Creation Kit (CK):** Bethesda's official editor for making Starfield mods.
- **Mutagen:** a .NET library for reading and writing Bethesda plugins, which BuildKit builds on.
- **Papyrus:** Starfield's scripting language. Scripts are written as `.psc` source files and compiled into `.pex`
  files that the game runs.

## Install

```
dotnet add package Taosecurity.Starfield.BuildKit
```

BuildKit needs the .NET 10 SDK and brings Mutagen.Bethesda.Starfield 0.55.0 with it. Don't add another
Mutagen version to the same project.

## Quest files

Since 0.11.0 you can make a quest mod without writing C# or Papyrus: one JSON file, `<Mod>.quest.json`, says what the
stages, characters, items, lines and choices are, and BuildKit builds the plugin and the scripts from it. You need
the .NET 10 SDK, a Starfield install, a Papyrus compiler (the Creation Kit's) and, for a clean check of the plugin,
[sf-mod-check](https://github.com/taosecurity/sf-mod-check).

**What has been tried.** A mod built from a quest file has been checked by tests and by comparing its records with a hand-built quest. The scripts that the quest file writes have not been played in the game yet. The helpers it uses were played on 2026-12-23: conversations, characters, the slate's alias script, the terminal and the place. `Quests.Scene` (and so `scenes` and `startScene`) has no recorded play, and neither has a failing end (`"end": "fail"`). Play your quest before you release it.

In your mod's folder, make a `Builder` project once:

```
dotnet new console -o Builder
dotnet add Builder package Taosecurity.Starfield.BuildKit
```

and replace `Builder\Program.cs` with its one line:

```csharp
return BuildKit.QuestFile.Run(args);
```

`dotnet run --project Builder -- page` writes `quest-file.html` into the current folder and opens it: a page that asks
for the quest's name, stages, characters, items, lines and choices, lists what is wrong as you go, draws how the quest
moves from stage to stage, and saves the quest file. It works without a network. Or write the file by hand. This
made-up errand, saved as `LostParcel.quest.json`, uses most of what a file can say. `//` comments and trailing commas
are allowed (the page drops comments when it saves, and says so first):

```json
{
  "questFile": 1,
  "plugin": { "file": "LostParcel.esm", "author": "A Modder", "description": "A made-up errand.", "style": "light" },
  "masters": ["Starfield.esm"],
  "prefix": "MYM_",
  "quest": { "id": "Quest", "name": "The Lost Parcel", "type": "QuestTypeActivities", "startsWithGame": true },
  "debugOption": { "group": "The Lost Parcel" },

  "characters": [
    { "id": "Clerk", "gameCharacter": "UC_NA_AlaraKatrango" },
    { "id": "Thief", "template": "EncEcliptic02", "name": "Parcel Thief", "count": 2 }
  ],
  "items": [
    { "id": "Note", "kind": "note", "shape": "Trait_KidStuff_Backpack_Note", "name": "A Delivery Note", "text": "The parcel never came.", "questItem": true },
    { "id": "Orders", "kind": "slate", "shape": "CF_KryxHistoryInterview_Slate001", "name": "Orders", "text": "Keep the parcel.", "headerLeft": "Orders", "carriedBy": "Thief", "questItem": true }
  ],
  "terminals": [
    { "id": "Records", "shape": "LC115DoorControlsTerminal", "name": "Delivery Records",
      "entries": [ { "title": "Parcel", "text": "Status: lost." }, { "title": "Close the case", "text": "Case closed.", "stage": 50 } ] }
  ],
  "places": [ { "id": "Hideout", "keywords": ["LocTypeDungeon"], "markerTypes": ["MapMarkerRefType"], "marker": "MapMarkerRefType" } ],
  "messages": [ { "id": "Msg_Done", "text": "The Lost Parcel: done.", "seconds": 4 } ],

  "stages": [
    { "stage": 10, "log": "I found a delivery note.", "when": { "arrives": "CityNewAtlantisLocation" }, "do": [ { "give": "Note" }, { "show": 10 } ] },
    { "stage": 20, "log": "The clerk may know more.", "when": { "read": "Note", "after": 10 }, "do": [ { "complete": 10 }, { "show": 20 } ] },
    { "stage": 30, "log": "The clerk sent me after the thieves.", "do": [ { "complete": 20 }, { "bring": "Thief", "fight": true }, { "show": 30 } ] },
    { "stage": 40, "log": "The thieves are dead.", "when": { "killed": "Thief", "after": 30 }, "do": [ { "complete": 30 }, { "place": "Records" }, { "show": 40 } ] },
    { "stage": 50, "log": "The case is closed.", "end": "complete", "do": [ { "complete": 40 }, { "pay": 100 }, { "message": "Msg_Done" } ] }
  ],
  "objectives": [
    { "objective": 10, "text": "Read the note" },
    { "objective": 20, "text": "Talk to the clerk", "targets": ["Clerk"] },
    { "objective": 30, "text": "Deal with the thieves", "targets": ["Thief"] },
    { "objective": 40, "text": "Close the case in the records" }
  ],
  "conversations": [
    { "id": "AboutTheNote", "speaker": "Clerk", "talkMenu": "About the delivery note.", "if": { "done": [20], "notDone": [30] },
      "opening": ["You found the note? Good."],
      "choices": [
        { "id": "Who", "player": "Who took it?", "reply": "Two thieves. They hang around here." },
        { "id": "Accept", "player": "I'll get it back.", "reply": "Thank you.", "stage": 30 },
        { "id": "Bye", "player": "Not now.", "reply": "Come back when you can.", "goodbye": true }
      ] }
  ],
  "scenes": [],
  "scripts": []
}
```

- **EditorIDs of the game** (`template`, `shape`, `type`, `arrives`, `keywords`, `masters`' records) are looked up in
  your `masters`. `gameCharacter` is a character of the game; `template` makes a new one from a game character, with
  your `name`, and `count` of them.
- **Names inside the file** (`id`) are yours: letters, digits and `_`, each used once. `Player` is taken. The plugin's
  records are called `prefix` + `id`.
- **A stage** can have `log` (the quest log text), `when` (what sets it: `arrives`, `read`, `has` or `killed`, with
  `after` naming a stage that must be done first), `do` (`show`, `complete`, `give`, `pay`, `message`, `bring` with
  `fight`, `place`, `startScene` or `papyrus`) and `end` (`complete` or `fail`). A choice, a scene or a terminal
  entry can set a stage too.
- **A choice** sets a `stage`, says `goodbye`, or is a question: after a question the player comes back to the same
  choices. Give each choice an `id`, so its FormIDs stay when choices move.
- **Names in texts.** `<Alias=Clerk>` in the quest's name, a stage's `log`, an objective, a conversation or a scene shows
  the name of that character, item or place in the game (of a group, `<Alias=Thief01>`). It has not been played yet.
  Items, terminals and messages can't have it, and `check` says so.
- **A terminal** that a stage places is taken away when the quest ends. One with an entry that sets the ending stage
  stays, because the player may still be using it; its entries then set no more stages. An ending stage can't place one.
- **The order of `do`** is the order in the game, with two exceptions. Fights start after the stage's other actions. A
  message in a stage that ends the quest, gives an item or pays credits comes last, after 3 seconds, because the game's
  own notices would hide it.
- **What `when` waits for** can come early. When the `after` stage is done, an item that the player has already read counts,
  and so do a place where the player is, items the player has, and characters who are dead.
- **Your own script** goes in `scripts`: `{ "name": "MYM:MyScript", "on": "quest", "properties": { "Reward": { "int": 5 } } }`.
  `on` is `quest`, `Player`, or the `id` of a character, item or place (a script on a place extends `LocationAlias`,
  one on a character or an item `ReferenceAlias`). With a script of yours on the quest and no `when` or `do` in any stage,
  BuildKit writes no quest script, so yours must also stop the quest at its end. A `papyrus` line in a stage is one line of your
  own code. It can use `player`, and a property such as `Alias_Clerk`, `Record_Note`, `Given_Note` or
  `Placed_Records` only when the generated script already declares it: read the script after the first build. Read a
  stranger's quest file before you build it, like any source code.

Check the file, then build it:

```
dotnet run --project Builder -- check LostParcel.quest.json "C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data"
dotnet run -c Release --project Builder -- build LostParcel.quest.json "C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data" dist Scripts/Source
```

`check` lists every mistake with its line and its fix, and writes nothing; without the Data folder it doesn't look up
the game's records. When the file has no mistakes, no `scripts` and no `papyrus` line, it also warns about a stage that
nothing sets, and about an item, a new character or a terminal that no stage brings in. A warning doesn't stop a build. `build` writes `dist\LostParcel.esm` and the Papyrus sources under `Scripts\Source`. Exit codes:
0 done; 1 the file has mistakes, or the plugin fails the gap check; 2 wrong use, or a file or folder is missing or
can't be read, or a record can't be read or written; 3 the plugin is written and a script is new or changed, so compile the scripts and build again. The
first build of a quest ends with 3.

**Compiling.** [sf-mod-build](https://github.com/taosecurity/sf-mod-build) compiles and packs the mod. It refuses a
script folder that holds no `.psc`, so run the first build with `dotnet run` as above. Then write `sfmod.json` in the
mod's folder and use `sf-mod-build build`. The namespaces are `QuestFile` and, when a terminal entry sets a stage,
`Fragments/Terminals`:

```json
{
  "plugin": "LostParcel.esm",
  "version": "0.1.0",
  "scripts": { "source": "Scripts/Source", "namespaces": ["QuestFile", "Fragments/Terminals"] },
  "builder": { "project": "Builder", "args": ["build", "LostParcel.quest.json", "{data}", "{dist}", "{scripts}"] },
  "dist": "dist",
  "stage": ".build/stage"
}
```

When you change the quest file later and a script changes with it, `sf-mod-build build` stops at "the builder exited
with code 3", because it compiled the old script first. Run it again, and it compiles the new one.

Without sf-mod-build, compile the sources with the Creation Kit's compiler and ship the `.pex` files in `Scripts`
under the same folders, then run `build` again. `build` keeps your FormIDs in `ids.lock.json` beside the quest file:
commit it with the file, and give each quest file a folder of its own. Since 0.12.0 a build that stops leaves that file as it was, and `build`
stops when the file is missing but the output folder already has the plugin. When you delete an entry, `build` stops and lists its records; put it back, or add
`--forget-removed` to give up their FormIDs for good (see "FormIDs that were given up" below). It never writes over a script it didn't make.

To test a light plugin's quest from the console, use its number, not its name (see "Quests" below). Version 1 of the
file can't say: voice files, a choice that opens a second list of choices, placed objects or people of the game as
aliases, more than one quest, a quest started by another, ships, new interiors, changes to records of the game, or
more than one language.

## Ship files

Since 0.12.0 you can sell a ship you built without writing C#: a ship file, `<Ship>.ship.json`, holds the parts, the
colors and the weapon groups of one ship, and BuildKit builds a plugin that sells it.
[sf-save-reader](https://github.com/taosecurity/sf-save-reader) 0.8.0 or later writes the file from your save
(`sf-save-reader ship-files <save> <folder>`). You need the .NET 10 SDK and a Starfield install.

**The plugin needs [Ship Vendor Framework](https://www.nexusmods.com/starfield/mods/10057)** by rux616, in your game when you
build and in every player's game: its vendors sell the ship. BuildKit adds the ship to one of its vendor lists with a form
list of your plugin, so it edits no record of the framework or of the game. Say in your mod's description that the
framework is required.

**What has been tried.** A plugin made with this builder was played on 2026-12-24. Its ships were bought, boarded, flown,
landed and docked. Crew walked and ladders worked without a visit to the ship builder, also after saving, quitting and
loading, and after a color change in the ship builder. Not tested: a second copy of a ship after the first copy was
changed in the ship builder.

In your mod's folder, make a `Builder` project once:

```
dotnet new console -o Builder
dotnet add Builder package Taosecurity.Starfield.BuildKit
```

and replace `Builder\Program.cs` with its one line:

```csharp
return BuildKit.ShipFile.Run(args);
```

Check the ship file, then build it:

```
dotnet run --project Builder -- check Runner.ship.json "C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data"
dotnet run -c Release --project Builder -- build Runner.ship.json "C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data" dist --plugin MyShips.esm --prefix MYS_ --author "A Modder"
```

`check` lists every mistake with its line and its fix, and writes nothing. It looks up every part in the installed game and
your mods, and checks that the ship can fly: a ship without a cockpit, a reactor, an engine, landing gear or a landing
bay is a mistake, and one without a grav drive or a docker gets a warning. So does a weapon group that names a part the ship doesn't have, which
many ships in the game's own plugin have: the plugin gets an empty group there. `build` does the same checks, then writes
`dist\MyShips.esm`. Both take several ship files, in any order, and `build` puts all the ships in one plugin. Install the plugin with
your mod manager: `build` refuses an output folder that is the game's Data folder or lies in it. Exit codes: 0 done; 1 a file has mistakes, or the
plugin fails the gap check; 2 wrong use, or a file, a folder or a plugin's record is missing or can't be read or written.

| Option of `build` | Meaning |
|---|---|
| `--plugin <name.esm>` | The plugin's file name, without spaces. Needed. It can't be the name of a plugin that the ships need, such as the mod that a part comes from: your plugin would replace that one. |
| `--prefix <text>` | The start of every record's EditorID, such as `MYS_`: a letter, then letters, digits and `_`. Needed. Pick one that no other mod uses, and keep it. |
| `--vendor <EditorID>` | The list of Ship Vendor Framework that sells the ships (see "Who sells the ship" below). Without it: `SVF_ShipVendorList_Location_DenThe_Unique`, the Ship Services Technician at the Den, who sells each ship once. |
| `--author <name>`, `--description <text>` | What the plugin's header says. |
| `--forget-removed` | Give up the FormIDs of ships that the plugin no longer has (see "FormIDs that were given up" below). |

`build` keeps the plugin's FormIDs in `<plugin>.ids.lock.json`, such as `MyShips.ids.lock.json`, and prints its path. The first build writes it
beside the first ship file. A later build looks for it beside every ship file you give, and stops when
it finds two in different folders. Keep that file with the ship files: without it, a rebuilt plugin can give a ship
another FormID, and a save loses the ship. So `build` also stops when it finds no such file but the output folder already has the
plugin. When there is no plugin in the output folder either, it starts a new file and says so. A build that stops leaves
the file as it was. `build` also stops, and lists the records, when the plugin had records that this
build doesn't make: you left out a ship, or changed a ship's name or `--prefix`.

**Who sells the ship.** Only the framework's lists whose names start with `SVF_ShipVendorList_` sell ships; its other lists are
settings, and `build` refuses them. There were 54 when we looked on 2026-12-24: one that ends in `_Always` and one
that ends in `_Unique` for each of 21 places, such as `SVF_ShipVendorList_Location_Neon_Always`, for ships that are always for sale
and ships that are sold once; and 12 for a faction, a maker or any vendor, such as `SVF_ShipVendorList_Manufacturer_Taiyo`, from
which vendors offer a random choice. To see every name in your version, give one that doesn't exist, with ship files that have no mistakes: with `--vendor list`,
`build` stops and names them all. Only the list at the Den has been tried in the game.

**What comes along, and what doesn't**

- The parts, their places, their colors and the weapon groups are those of the file. Every plugin that a part comes from
  becomes a master, so a player needs it too. A ship can have up to 1,820 parts: a plugin has no room for more.
- A plugin can hold 512 ships. A ship whose FormIDs were given up counts too. Put the rest in a second plugin.
- Equipment modules are parts of the ship, so they come along. The buyer gets them without having their schematics, and
  doesn't get the schematics.
- The inside of the ship is made by the game from the parts, as for a ship from the ship builder. The game also makes the
  map that crew walk on and the links of the ladders. It does that only for a ship with the mark of its own ship builder
  (a component called `BGSCustomShipForm`), so BuildKit puts the mark on every ship.
- Decorations inside the ship don't come along in this version. `check` and `build` say how many the file has.
- Cargo and crew aren't in the file. Extra color sets for factions, which some of the
  game's own ships have, aren't either. A color is rounded to one of 256 steps.
- The ship's name can have only Western European letters (Windows-1252), which is what Mutagen writes into a plugin. A name with
  any other letter, such as a Chinese, Russian or Polish one, is a mistake: change `name` in the ship file. How
  the game shows letters such as É hasn't been tried.
- A part is read from the plugin that owns it. A change that another mod makes to the part isn't seen by `check`.

**sf-mod-check can't read a marked ship.** Mutagen, the library that BuildKit and sf-mod-check read plugins with, doesn't
know the mark. sf-mod-check up to 0.37.x therefore reports a problem for such a plugin when you run `release`:
`[script-missing] MyShips.esm: its attached scripts could not be checked (SubrecordException: Requested value 'BGSCustomShipForm' was not found.)`,
and the result is FAIL. `check` skips the ship with the warning `Mutagen can't read 1 record of this plugin (1 GBFM)`. The
plugin itself is fine. BuildKit's own gap check runs before the mark is added, so it checks the ships too. For a full
check, make a second plugin without the mark and check that one, never install it:
`PluginWriter.Write(mod, "check", game, new WriteOptions { MarkShips = false })`.

**A plugin with your ships can be a master**, for example of a quest about one of them. List it under `"masters"` in the quest file, or
open it with `GameData`. A script property of a quest file can name the ship by its EditorID: `"Ship": { "record": "MYS_Runner" }`.
In C#, `game.KeyOf("MYS_Runner")` gives the ship's FormKey, and `game.Get` stops, because it would have to give the record itself.
Both find all other records of the plugin as usual. The first look-up by EditorID prints one line that says how many records Mutagen
can't read. No quest about such a ship has been played yet.

Two things in C# don't work while a marked plugin is open. Mutagen's own link cache (`game.LinkCache`) doesn't find the ship,
can miss records that come after it in the plugin, and doesn't say so. `RecordCopy` can stop at the ship even when you copy another record.
For these, open the copy without the mark instead. It has the same FormIDs: `new GameData(dataDir, extraDirs: ["check"])`.

### What a ship file holds

This example is cut down to one part, so `check` says that it has no reactor, engine, landing gear and landing bay:

```json
{
  "shipFile": 1,
  "name": "Example Runner",
  "designer": null,
  "madeBy": "sf-save-reader 0.8.0",
  "gameVersion": "1.16.244.0",
  "template": null,
  "weaponGroups": [null, null, null],
  "parts": [
    { "id": 0, "part": "27000F:Starfield.esm", "name": "Daimyo Enhanced Cockpit",
      "position": [0, 19.61, 0.86], "rotation": [0, 0, 0],
      "paint": [[0.156863, 0.156863, 0.156863], [0.313726, 0.384314, 0.168627], null] }
  ],
  "decorations": [
    { "item": "17C030:Starfield.esm", "name": null, "placed": true,
      "position": [1.14, 4.92, -0.142], "rotation": [0, 0, -1.57], "scale": 1 }
  ],
  "plugins": ["Starfield.esm"]
}
```

| Field | Meaning |
|---|---|
| `shipFile` | The version of the layout, 1. |
| `name` | The ship's name, at the vendor and in the EditorIDs. When it has no letter A to Z and no digit, the EditorIDs use the file's name. |
| `designer`, `madeBy`, `gameVersion` | For people. They can be null, empty or left out. |
| `template` | The record the ship was made from, or null. BuildKit doesn't use it. |
| `weaponGroups` | For each of the three groups the `id` of a part, or null for an empty group. |
| `parts` | `part` and `item` are form keys: six hex digits, a colon and the plugin's file name. `position` is in meters: +y is the bow, +x is starboard, +z is up. `rotation` is in radians about x, y and z; a part turns about z first, then y, then x, each clockwise. |
| `paint` | Null for the part's default colors. Otherwise three colors, each red, green and blue from 0 to 1, or `"#RRGGBB"`, or null for a color that stays the default. |
| `decorations` | The objects inside the ship, which `ShipFile.Scene` lists. They don't come into the plugin. `placed` is true for what the player placed in decorating mode. Any other object can be the game's own. |
| `plugins` | Every plugin that a part or a decoration comes from. |

`//` comments and trailing commas are allowed.

### Ship files in C#

The same steps for a program of your own, which can hold its ships in memory:

```csharp
using BuildKit;

using var game = new GameData(@"C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data");
var ship = ShipFile.Parse("Runner.ship.json", File.ReadAllBytes("Runner.ship.json"));   // or ShipFile.Load(path)
var built = ShipFile.Build([ship], game, new ShipPluginOptions("MyShips.esm", "MYS_")
{
    Author = "A Modder", Description = "Sells the Runner.", LockPath = "MyShips.ids.lock.json",
});
foreach (var (file, problems) in built.Reports)
    foreach (var problem in problems) Console.WriteLine(file.Describe(problem));   // problem.Line, IsWarning and Message
if (built.Mod != null) PluginWriter.Write(built.Mod, "dist", game);

var (scene, _) = ship.Scene(game, inside: false);
Console.WriteLine($"{scene?.Models.Count} models");
```

`ShipFile.Check` gives the same reports and makes nothing. `Scene` lists every model of the ship's outside, or of its
inside with the objects of the file's `decorations`, each with its place, for a program that draws the ship. `LeftOut` counts what it doesn't list, such as
lights and decorations whose mod isn't installed. `ShipFile.EditorId(prefix)` is the name that
the ship's record gets. `PluginWriter.Write` puts the mark on the ships of `ShipFile.Build` by itself.

`Build` writes the ID lock, the file at `built.LockPath`, at once. When `built.NewLock` is true but your output folder already
has the plugin, the old ID lock is missing: delete the new one, don't write the plugin, and ask for the old one. When your program stops
after `Build` for another reason, put the file back as it was before. The command `build` does both by itself.

You can add records of your own to `built.Mod`, or to the plugin of `QuestFile.Build`, before you write it. To keep their
FormIDs, call `IdLock.Apply` after you added them, with a second lock file, such as `all.lock.json`. It holds every record of the
plugin. Don't use the file of `Build` for that: the next `Build` would take your records for ones that you deleted. What you
give up with `ForgetRemoved` is given up in the second file too.

### FormIDs that were given up

**A ship that gets a new name** can keep its FormIDs, so that players keep the ship. Its four entries in the ID lock file start with the
old name, such as `MYS_Runner`: write the new one there in all four before you build. Don't use `--forget-removed` for this.

`--forget-removed`, for a quest file or a ship file, takes entries that you deleted out of the plugin for good. Their FormIDs stay
in the ID lock file, and no record that BuildKit makes gets them again, not even one with the same name (since 0.12.0): in a save that
still has the old record, a new record with its FormID would take its place. Other programs don't read the ID lock file, so the Creation Kit, for example,
can give such a FormID to a record that you add there. The file is a JSON object. In a live entry, the
name is the record's EditorID and the value is its FormID in hex. In an entry of a FormID that was given up, the name is
`retired:` and the FormID, and the value is the EditorID it had:

```json
{
  "MYS_Runner_AutopilotAI": "800",
  "MYS_Runner": "801",
  "MYS_Runner_LBF": "802",
  "MYS_Runner_FLST": "803",
  "retired:804": "MYS_Kestrel_AutopilotAI",
  "retired:805": "MYS_Kestrel",
  "retired:806": "MYS_Kestrel_LBF",
  "retired:807": "MYS_Kestrel_FLST"
}
```

A program that reads the file tells the two kinds apart by `retired:` (`IdLock.Retired`), which no EditorID starts with. Files
from older versions work as they are. BuildKit 0.11.2 and older refuse a file with such an entry. In a builder of your own,
do the same by hand when you delete a record: change its line `"MM_Old": "801"` to `"retired:801": "MM_Old"`.

## What's in it

| Type | What it does |
|---|---|
| `GameData` | Opens masters from the Data folder (and optional extra folders searched first). Each master's own masters are opened before it, with their light, medium or full flags, so FormIDs resolve correctly. Gives EditorID lookups (`Get<T>`, where a later master wins; `KeyOf` gives only the FormKey, also of a record that Mutagen can't read), a link cache, and `OpenPlugin` to read back a plugin you just wrote. |
| `Plugin` | `Plugin.New(fileName, style, author, description, localized)` makes a master plugin with the Creation Kit's header (Master plus Light or Medium flag, form version 582). `IdRange(style)` gives the FormIDs a style may use. |
| `PluginWriter` | `Write(mod, outDir, game, options)` fills effect data, writes ONAM like the Creation Kit, takes master flags from the open masters, lists masters in load order and writes on one thread, so the same build gives the same bytes. A build that stops leaves the plugin and the string files of the last good build as they were (since 0.10.2; see "When a build stops" below). See the options below. |
| `Effects` | `New(baseEffect, magnitude, area, duration)` makes an effect entry. `area` is the area itself, such as 20 or 4.5 (a `float` since 0.11.1). `Fix(list)` and `FixAll(mod)` fill a missing EFIF (0) and MUID (position + 1, never a duplicate). Without them, effects on spells, enchantments and ingestibles never apply in game. |
| `Quests` | `New(mod, editorId)` makes a quest with empty (not missing) condition and alias lists, so it's written with NEXT and ANAM like a Creation Kit quest. A quest made with plain `AddNew` has neither. `Basic`, `Stage`, `Objective`, the alias helpers, `Conversation`, `Scene` and `Fragments` build a working quest in the Creation Kit's layout (see "Quests" below). |
| `DialogTopics` | `FixSubtypeNames(mod)` fills a blank SubtypeName (SNAM) on every dialogue topic with the code that matches its Subtype, as vanilla topics have. `PluginWriter.Write` calls it for you. |
| `IdLock` | `Apply(mod, lockPath)` keeps every own record's FormID the same from build to build, using a JSON file of EditorID to FormID. New records get the next free ID. The build stops if a locked record disappears, if two records share an EditorID, or if a record has no EditorID. `update: false` only checks. `ApplyCommitted(mod, lockPath)` is for a build server: it never writes the file, and stops when the file is missing or has no FormID for a record (since 0.14.0; see "Building on GitHub Actions" below). `QuestFile.Build` and `ShipFile.Build` lock their FormIDs as `Apply` does, so you don't call it for them. A FormID that was given up stays in the file, and `Apply` gives it to no record again (since 0.12.0; see "FormIDs that were given up" above). |
| `GameplayOptions` | `Debug(...)` makes a "Show Debug Messages (PC only)" option, off by default, for Settings > Gameplay Options. `Bool(...)` makes other on/off options (both carry the two value rows the Creation Kit writes for an on/off option), `Choice(...)` makes a multi-choice option in Bethesda's own shape (Papyrus reads the chosen index, 0 to n-1), `Number(...)` makes a numeric slider (Papyrus reads the number itself), and `Group(...)` makes the mod's own options group. Create the options first and the group last. |
| `Characters`, `Items`, `Terminals` | `Characters.Npc` makes a new named character from a game character. `Items.Slate` and `Items.Note` make readable items from the shape of a game item. `Terminals.Terminal` makes a computer with a menu of entries, and `Terminals.Fragments` the script its entries run (since 0.11.0; see "Quest helpers" below). |
| `QuestFile` | `Load`, `Build` and `Run` turn a plain quest file into a plugin and its scripts (since 0.11.0; see "Quest files" above). |
| `ShipFile` | `Load`, `Parse`, `Check`, `Build` and `Run` turn ship files into a plugin that sells the ships through Ship Vendor Framework, and `Scene` lists a ship's models (since 0.12.0; see "Ship files" above). |
| `Localized` | `Text(s)` gives the same text in all nine languages the game ships, for localized plugins. `For(mod, s, text:)` picks the right kind of text for your own records: your `text:` function if you pass one, otherwise all nine languages on a localized plugin and plain text on any other. `GameplayOptions` and `Messages` use `For`, so pass your own `text:` function to change what they write. Two things never go through your function: the DISABLE and ENABLE value rows of an on/off option, and the last line of its description ("DISABLE: Default value of this option." or ENABLE), which is added after your function, always in English (since 0.6.2). `Choice` labels and explanations do go through `text:`; the "{i}" lines, the `{0}: ` prefix, the default line's wording and `Number`'s value labels do not. `Choice`'s default line names the default label in each language (since 0.7.0). |
| `TextFit` | `Check(mod)` lists the plugin's own Aid item descriptions and message boxes that may not fit on the screen, and `PluginWriter.Write` warns about them or stops (since 0.10.1; see "Text that may not fit on the screen" below). |
| `MutagenNames` | `Describe<T>()`, `Describe(Type)` and `Describe("Scene")` return Mutagen's own field and enum names for a record layout as text, so you can print them instead of guessing (see "Mutagen's names" below). |
| `RecordCopy` | `Override(mod, game, donorPath, records)` copies records from another plugin into yours as overrides, in their groups, and `PluginWriter.Write` proves each copy is the donor's bytes except the fields you declared with `CopyPlan.Declare` (since 0.9.0; see "Copying records" below). `AsNew(mod, game, donorPath, records)` copies them as new records of your plugin instead (since 0.10.0). `Override` also changes one field of a record of the game itself (since 0.10.1). `RawPlugin` and `RawRecord` read a plugin's stored bytes and splice records back. |
| `Messages` | `Hud(mod, editorId, text, seconds)` makes a top-left HUD line, and `Box(mod, editorId, text, title, buttons, ownerQuest)` makes a message box. Both copy the shape of vanilla messages. Show them in Papyrus with `Message.Show()`, which works on Xbox and PlayStation. `Debug.Notification` and `Debug.MessageBox` do nothing on consoles (see below). |

### On-screen text that works on Xbox and PlayStation

Bethesda's `Debug.psc` marks the whole Debug script `DebugOnly`, so `Debug.Notification`, `Debug.MessageBox` and
`Debug.Trace` do nothing in the console builds of the game. Text the player must see belongs in a Message record:

```csharp
var sent = Messages.Hud(mod, "MM_Msg_Sent", "%.0f items sent to your ship", 3);
var stop = Messages.Box(mod, "MM_Msg_Stop", "The hunt is stopped.");          // no buttons: the game adds OK
var menu = Messages.Box(mod, "MM_Msg_Menu", "Where to?", "MY MOD", ["Home", "Cancel"], quest);
```

```papyrus
Message Property MM_Msg_Sent Auto Const Mandatory

Function Say(Message akMsg, float afArg1 = 0.0, float afArg2 = 0.0)
  akMsg.Show(afArg1, afArg2)                           ; shows on PC, Xbox and PlayStation
  Debug.Trace("[MM] " + akMsg + " " + afArg1)          ; the PC Papyrus log only
EndFunction

Function SendItems(int sentCount)
  ; ... send the items ...
  Say(MM_Msg_Sent, sentCount)
EndFunction
```

A Message fills in numbers (`%.0f`, up to nine), never text, so a message whose wording changes needs one Message
per case. A `%` in the text starts a number slot, so don't put a literal percent sign in it (write "percent").
`Box` with buttons returns the index of the button picked from `Show()`. Keep `Debug.Trace` and the
"Show Debug Messages (PC only)" switch for troubleshooting on PC.

On a localized plugin, `Messages` and `GameplayOptions` put their text in all nine languages unless you pass your
own `text:` function. They decide this when each record is made, so make the plugin with
`Plugin.New(..., localized: true)` rather than turning localization on later.

Your own records can follow the same rule with `Localized.For`:

```csharp
var kw = mod.Keywords.AddNew("MM_Keyword");
kw.Name = Localized.For(mod, "Shiny");                                 // nine languages if localized, else plain text
var weapon = mod.Weapons.AddNew("MM_Weapon");
weapon.Name = Localized.For(mod, "Laser", text: s => s.ToUpperInvariant());   // your own function wins
```

### Choice and Number options

`GameplayOptions.Choice` makes a slider with a few named positions, the way Bethesda's own options work. Papyrus reads
the chosen index, 0 for the first choice up to n-1 for the last. Each choice has a label (what the slider shows) and an
explanation (what the description shows for that position). `defaultIndex` picks the position the option starts on.

```csharp
var reaction = GameplayOptions.Choice(mod, "MM_Option_EnemyReaction", "Enemy Reaction",
    "How often enemies react when you get close.",
    [("OFF", "Enemies never react."), ("SOMETIMES", "Enemies react some of the time."), ("ALWAYS", "Enemies always react.")],
    defaultIndex: 1);
```

In Papyrus, `GetValue()` on a `GameplayOption` always returns a Float, so convert a choice to an Int before you
compare it:

```papyrus
GameplayOption Property MM_Option_EnemyReaction Auto Const Mandatory

Bool Function ReactsAlways()
  Int reaction = MM_Option_EnemyReaction.GetValue() as Int   ; 0 = OFF, 1 = SOMETIMES, 2 = ALWAYS
  Return reaction == 2
EndFunction
```

`GameplayOptions.Number` makes a numeric slider of whole numbers. Papyrus reads the number itself. Min, max, step and
the default must be whole numbers (0.7.0 has no fractional steps such as 0.5), the range must be a whole number of
steps (at most `GameplayOptions.MaxNumberRows`, 256 rows), and the default must sit on a step.

```csharp
var count = GameplayOptions.Number(mod, "MM_Option_Count", "Spawn Count",
    "How many spawns to allow at once.", min: 5, max: 15, step: 5, defaultValue: 10);
// This Group call takes the place of the quick start's: one group with all three options.
GameplayOptions.Group(mod, "MM_Options", "My Mod", [dbg, reaction, count]);
```

Both refuse bad input before they add anything, so a refusal leaves nothing in the plugin:

- **Both** refuse a null name or description, a null or blank EditorID, and a `text:` function that returns null.
- **`Choice`** also refuses a null choice list, one with fewer than 2 entries, two choices with the same label
  (ignoring case and surrounding spaces), a blank label and a default that is not a choice.
- **`Number`** also refuses a min, max, step or default that is not a whole number or is beyond 16,777,216 either
  way from 0 (`GameplayOptions.MaxNumberValue`; up to it a float holds every whole number exactly). It refuses a step
  of 0 or less, a max that is not above min, a range that is not a whole number of steps or makes more than 256
  rows, and a default that is not on a step. The four values are floats, so C# rounds a whole number beyond
  16,777,216 (an `int` such as 16,777,217) to the nearest float before `Number` sees it; it then checks that float.

`DefaultNote(label)` gives the end of the description, so you can compare it in a test. It starts with two line
breaks and puts the label in a font tag: `GameplayOptions.DefaultNote("SOMETIMES")` returns
`\n\n<font color="#EDEDED">SOMETIMES</font>: Default value of this option.` (with real line breaks for `\n\n`).

On a localized plugin the choice labels and explanations go through `text:` like other text. The lines BuildKit adds
(the "{i}" lines, the `{0}: ` prefix and the wording of the default line) do not, but the default line names the
default choice's label as your `text:` function gave it in each language (see the `Localized` row above).

Known limits of these two: the description uses `\n` where Bethesda's own options use `\r\n` (kept to match the on/off
option's default line and the mods tested so far). The reward value of every row (VORN) is always 0, because BuildKit
writes no difficulty reward values. The shapes match the Creation Kit's and Bethesda's byte for byte except for those
points. `Choice` has been checked in game (a three-choice option read by a Papyrus script, 2026-12-08); `Number` has
not been checked in game yet.

### Quests

Mutagen 0.55.0's `GetOrAddAsOverride` leaves a quest's dialogue conditions (its own CTDA list) out of the override, which Mutagen 0.54.4 copied. BuildKit turns them back on as soon as any BuildKit type is used (`OverrideMasks.KeepQuestDialogConditions`, since 0.8.0), so an override of a vanilla quest keeps them. The quest's scenes and dialogue branches stay out of the override, as Mutagen intends; they are separate records. For that reason `Quests.Scene` adds scenes only to quests your plugin makes and refuses a master's quest (since 0.8.0): the override can't see the master's scenes, so a new scene's number could clash with one of them.

The `Quests` helpers (since 0.6.0) make a quest with stages, objectives, aliases and a simple two-actor scene,
with the field order and fixed values the Creation Kit writes on vanilla quests. This made-up errand starts with the
game, shows an objective that points at a note created inside a box, plays three lines between a placed actor and
the nearest actor with a keyword, and completes when stage 20 is set:

```csharp
var q   = Quests.Basic(mod, "MM_Errand", "A Small Errand", priority: 60, startGameEnabled: true);
q.Data!.Flags |= Quest.Flag.StartsEnabled;                                      // as on every game quest that starts with the game
var s0  = Quests.Stage(mod, q, 0, startUp: true, note: "editor-only note");
var s10 = Quests.Stage(mod, q, 10, log: "I was asked to find a note.");
var s20 = Quests.Stage(mod, q, 20, log: "I found the note.", end: StageEnd.CompleteQuest);

var box     = Quests.ForcedAlias(q, "Box", boxRef.ToLink());                     // a placed reference
var giver   = Quests.ForcedAlias(q, "Giver", giverRef.ToLink());                 // a placed actor
var speaker = Quests.FindAlias(q, "Speaker", speakerKeyword.ToLink(), actorsOnly: true, closest: true);
var note    = Quests.CreatedAlias(q, "Note", noteItem.ToLink<IStarfieldMajorRecordGetter>(), box, inside: true);
var place   = Quests.LocationAlias(q, "Place", location.ToLink(), optional: true);

var find = Quests.Objective(mod, q, 10, "Find the note", [note]);               // the marker points at the note

Quests.Scene(mod, q, "MM_Errand_Talk", giver, speaker,
    [new SceneLine(0, "Have you seen a note?"), new SceneLine(1, "Look in the box."), new SceneLine(0, "Thanks.")],
    endStage: 10);                                                              // the scene sets stage 10 when it ends

IdLock.Apply(mod, "ids.lock.json");                                             // before Fragments (see below)
var q2 = mod.Quests.First(x => x.EditorID == "MM_Errand");                      // the quest again: IdLock may replace it
var f = Quests.Fragments(mod, q2)
    .ShowObjective(s10, find)
    .CompleteObjective(s20, find).CompleteQuest(s20).Line(s20, "Stop()");       // a completed quest runs on until Stop()
f.Apply();                                                                      // the quest's script fragment entries
var psc = Path.Combine(@"Scripts\Source", f.SourcePath);
Directory.CreateDirectory(Path.GetDirectoryName(psc)!);
File.WriteAllText(psc, f.Source());   // Scripts\Source\Fragments\Quests\QF_MM_Errand_<8 hex digits>.psc
```

#### Quest helpers

Since 0.11.0 there are helpers for what a small quest is made of. This made-up errand has a talk-menu conversation on a
named character, two new thieves who carry a slate, a place the quest picks when it starts, and a terminal that ends it
(`game` and `mod` as in the first example, with `using Mutagen.Bethesda.Plugins;` besides). The rest is left to scripts of
your own, or to `Quests.Fragments` as above: showing objective 10, bringing in the thieves when stage 20 is set,
placing the terminal, and calling `Stop()` when stage 30 is set:

```csharp
var player  = game.Get<INpcGetter>("Player");
var q       = Quests.Basic(mod, "MM_Parcel", "The Lost Parcel", priority: 60, startGameEnabled: true);
q.Data!.Flags |= Quest.Flag.StartsEnabled;                                      // as on every game quest that starts with the game
var s10     = Quests.Stage(mod, q, 10, log: "The clerk may know more.", startUp: true);   // set when the quest starts
var s20     = Quests.Stage(mod, q, 20, log: "The clerk sent me after the thieves.");
var s30     = Quests.Stage(mod, q, 30, log: "The case is closed.", end: StageEnd.CompleteQuest);

var you     = Quests.UniqueAlias(q, "Player", player.ToLink());
var clerk   = Quests.UniqueAlias(q, "Clerk", game.Get<INpcGetter>("UC_NA_AlaraKatrango").ToLink(), optional: true);
var thief   = Characters.Npc(mod, "MM_Thief", game.Get<INpcGetter>("EncEcliptic02"), "Parcel Thief");
var thieves = Quests.SpawnedAliases(q, "Thief", thief.ToLink(), you, count: 2, optional: true);   // hidden until a script enables them

var orders  = Items.Slate(mod, "MM_Orders", game.Get<IBookGetter>("CF_KryxHistoryInterview_Slate001"),
    "Orders", "Keep the parcel.", headerLeft: "Orders");
var carried = Quests.CreatedAlias(q, "Orders", orders.ToLink<IStarfieldMajorRecordGetter>(), thieves[0],
    inside: true, optional: true, questItem: true);
Quests.AliasScript(q, carried, "MYM:OrdersScript");                             // your script on the slate's alias (see below)

var hideout = Quests.FindLocationAlias(q, "Hideout",
    keywords: [game.Get<IKeywordGetter>("LocTypeDungeon").ToLink()],
    markerTypes: [game.Get<ILocationReferenceTypeGetter>("MapMarkerRefType").ToLink()], optional: true);
var marker  = Quests.MarkerAlias(q, "HideoutMarker", hideout,
    game.Get<ILocationReferenceTypeGetter>("MapMarkerRefType").ToLink(), optional: true);
Quests.Objective(mod, q, 10, "Talk to the clerk", [clerk]);

Quests.Conversation(mod, q, "MM_Parcel_Talk", clerk, ["You're here about the parcel?"],
    [
        new Choice("Who took it?", "Two thieves. They hang around here.", Id: "Who"),       // a question: the choices come back
        new Choice("I'll get it back.", "Thank you.", SetStage: 20, Id: "Accept"),
        new Choice("Not now.", "Come back when you can.", Goodbye: true, Id: "Bye"),
    ],
    talkMenu: new TalkMenu("About the parcel.", [Conditions.StageDone(q.ToLink(), 10), Conditions.StageNotDone(q.ToLink(), 20)]));

var records = Terminals.Terminal(mod, "MM_Records", game.Get<ITerminalGetter>("LC115DoorControlsTerminal"), "Delivery Records",
    [new TerminalEntry("Parcel", "Status: lost."), new TerminalEntry("Close the case", "Case closed.")]);

IdLock.Apply(mod, "ids.lock.json");                                             // before the terminal's fragments
var q2  = mod.Quests.First(x => x.EditorID == "MM_Parcel");                     // both again: IdLock may replace them
var t2  = mod.Terminals.First(x => x.EditorID == "MM_Records");
var f   = Terminals.Fragments(mod, t2, q2).Line(2, "Debug.Trace(\"[MM] the case is closed\")").SetStage(2, 30);
f.Apply();
var psc = Path.Combine(@"Scripts\Source", f.SourcePath);
Directory.CreateDirectory(Path.GetDirectoryName(psc)!);
File.WriteAllText(psc, f.Source());                                             // compile it with your other scripts
```

- `Quests.UniqueAlias` fills an alias with a character there is only one of.
- `Characters.Npc` makes a new named character that takes everything else from a template, and
  `Quests.SpawnedAliases` creates a group of them at an alias, hidden until a script enables them (`startDisabled`).
  A character with aggression 0 may stand still, even as the player's enemy; to be sure of a fight, have a script
  raise its aggression and call `StartCombat`.
- `Items.Slate` and `Items.Note` copy the model and keywords of a game item and give it your name and text.
- `Quests.Conversation` makes a scene with player choices, as an entry in the speaker's talk menu (`talkMenu`) or
  started by the quest (`beginOnQuestStart`). A choice with `SetStage` or `Goodbye` ends the talk; any other is a
  question, and the player comes back to the same choices. A conversation of only questions is refused. It has no
  voice or lip files.
- `Terminals.Terminal` makes a computer you place yourself or with `PlaceAtMe`; `Terminals.Fragments` collects the
  script lines an entry runs. Write a `Debug.Trace` line before `SetStage` if you want the entry in the Papyrus log.
- `Quests.FindLocationAlias` picks a location when the quest starts, and `Quests.MarkerAlias` the marker in it.
- `Conditions` has the conditions quests use most (stage done or not, the actor, the alias, a global).

- **Stages** keep one log entry each, as the Creation Kit writes them. `log` is the quest log text the player sees,
  `note` is an editor-only note, `startUp` runs the stage when the quest starts, and `end` completes or fails the
  quest when the stage is set. A completed or failed quest runs on until a script calls `Stop()`.
- **Stage links are Papyrus.** Showing an objective, completing it, setting the next stage and completing the quest
  are script lines in the quest's fragment script, as in the Creation Kit. `Fragments` collects them (any other line
  with `Line(stage, "...")`), `Apply()` writes the fragment entries into the quest, and `Source()` gives the script.
  Compile it with your own scripts (`Starfield_Papyrus_Flags.flg`, the game's sources as imports) and ship the
  `.pex` in `Scripts\Fragments\Quests\` (loose or in your archive).
- **`Fragments` and `Scene` work on your own quests only.** On an override of a master's quest (such as a vanilla
  quest taken with `GetOrAddAsOverride`) they refuse with a message that names the master, because the new fragment
  script would replace that quest's own stage fragments and fragment script. Write your stage code in your own quest or
  your own script. `Fragments` refuses a quest copied with `RecordCopy.AsNew` that has its donor's stage fragments, for
  the same reason, and one whose fragment script would get the donor's script name (give the copy another EditorID). `Scene` also refuses a scene name, or one of its `_LineNN` and `_LineNN_Info` names, that the plugin
  already has, in any case.
- **Run `IdLock.Apply` before `Quests.Fragments`.** The script name holds the quest's FormID (`QF_<EditorID>_<8 hex
  digits>`), and the quest record must agree with the compiled script. If `Fragments` runs first, the name holds the
  ID the quest had before the lock, and a build that moves the quest to its locked ID leaves the script name
  pointing at a file that no longer matches (the name changes between builds that shift IDs). `IdLock` also replaces a
  moved quest with a copy, so a `Fragments(mod, q)` or `Apply()` made earlier would go to the old object. So build the
  quest and its stages, run `IdLock.Apply(mod, "ids.lock.json")`, take the quest again from the plugin
  (`var q2 = mod.Quests.First(x => x.EditorID == "MM_Errand");`), then call `Quests.Fragments(mod, q2)...Apply()` and write
  the source. Delete old `QF_` files if a build did shift the ID.
- **Compiling the fragment script with sf-mod-build.** Write `f.Source()` to `Scripts\Source\<f.SourcePath>` inside
  your mod's folder, as in the example above (the path is `Scripts\Source\Fragments\Quests\QF_<EditorID>_<8 hex digits>.psc`).
  sf-mod-build compiles only the folders and files that `sfmod.json` names, so add the folder to its namespaces:
  `"scripts": { "source": "Scripts/Source", "namespaces": ["MYM", "Fragments/Quests"] }`. Then `sf-mod-build compile`
  compiles the script into `<stage>\Scripts\Fragments\Quests\` and `sf-mod-build pack` puts the `.pex` in the archive;
  no hand-run compiler is needed.

  Two things to know: sf-mod-build refuses a namespace folder that holds no `.psc`, and `sf-mod-build build`
  compiles before it runs your builder. So run `sf-mod-build plugin` once before you add `"Fragments/Quests"` (it
  runs your builder, which writes the script), and keep the `.psc` in your mod's folder. After you change the quest's
  stages or fragment lines, run `sf-mod-build plugin` and then `sf-mod-build build`, so the compiled script matches
  the plugin. Delete an old `QF_` file if the quest's FormID changed (`IdLock` keeps it from changing between builds).
- **Aliases** get the Creation Kit's numbering (one more than the highest alias ID). Pass records as
  `record.ToLink()`. `optional: true` lets the quest start when the alias can't be filled. `CreatedAlias` also takes
  `questItem: true`, the flag that nearly every slate and note made by the game's own quests has.
- **Noticing that the player takes or reads an item.** Put a script on the item's alias, as the game's own quests do, with
  `Quests.AliasScript(quest, alias, "MYM:SlateScript")` and, when the script has properties, their values after the name:

  ```papyrus
  Scriptname MYM:SlateScript extends ReferenceAlias

  Event OnRead()
      Debug.Trace("[MYM] the slate was read")
      GetOwningQuest().SetStage(20)
  EndEvent
  ```

  For an item that `CreatedAlias` made inside a character, don't use `RegisterForRemoteEvent` in the quest's script instead
  (see [Known limits](#known-limits)). `OnContainerChanged` also arrives once when the quest starts (from nothing into
  the character who carries the item), so a script must check who the new container is.
- **Testing from the game's console.** The console doesn't find the quest of a light plugin by its name
  (`setstage MM_Errand 10` answers "Item 'MM_Errand' not found for parameter Quest."). Use its number: `FE`, then the
  plugin's light index (three hex digits), then the last three digits of the quest's FormID, for example
  `setstage FE08D802 10`. The light index can change when light plugins are added, removed or moved.
- **Scenes** give each line its own phase, dialogue action and scene topic with one response. Actor 0 is the first
  alias and 1 the second; both must be filled with actors (a container or other object can't speak). The topics and responses are named `<scene>_Line01`, `<scene>_Line01_Info` and so on,
  so `IdLock` keeps their FormIDs too. BuildKit writes no voice files or lip files, and the scene uses only
  dialogue actions.
- Each helper throws on a mistake it can see, with a message that names the fix: a repeated stage, objective,
  alias or scene name, an alias from another quest, a scene end stage or a fragment stage the quest lacks, a scene
  end stage above 32767, or an EditorID that can't name a Papyrus script.

What was played (2026-12-23, on a hand-built quest): the conversation with questions and a stage choice,
`UniqueAlias`, `Characters.Npc` with `SpawnedAliases`, the slate with `CreatedAlias` and an alias script, the
terminal and its entry's stage, and the picked location. `Quests.Scene` and `Quests.Fragments` have no recorded play,
and neither has a conversation without a `talkMenu`, or one that has both questions and an `endStage`.

### Write options

| Option | Default | Meaning |
|---|---|---|
| `OverriddenForms` | `Iterate` | Fill the header's ONAM list like the Creation Kit. Mutagen's own default (0.54.4 and 0.55.0) writes none, and the game then ignores a plugin's edits of temporary references in its masters' cells. |
| `Deterministic` | `true` | Write on one thread. With parallel writing, Mutagen can number a localized plugin's strings differently on every run. |
| `FixEffects` | `true` | Run `Effects.FixAll` before writing. A record copied with `RecordCopy.Override` or `AsNew` is left alone unless you added or changed an effect that has no MUID or no EFIF; the build then asks you to declare the field it filled, too. |
| `FixDialogSubtypes` | `true` | Run `DialogTopics.FixSubtypeNames` before writing. Topics that already have an SNAM, and topics copied with `RecordCopy.Override` or `AsNew`, are left alone. |
| `BethesdaFormIds` | `true` | Store a light or medium plugin's own new records in Bethesda's `FE` / `FD` form (see below). |
| `InteriorCellCount` | `true` | Set the header's INCC to the number of interior cells in the plugin, as every Bethesda plugin has it. |
| `FillBethesdaFields` | `true` | Fill empty fields that Bethesda always writes, on the plugin's own records only (see below). |
| `CkFormVersion` | `true` | Own records still at Mutagen's default form version (576) get the Creation Kit's 582. |
| `CompressNpcs` | `true` | Own NPC records are written compressed, as all of Bethesda's are. A deleted record is written uncompressed, whatever this option says, because Mutagen 0.55.0 can't read it back otherwise; a `RecordCopy` copy keeps the donor's bytes. |
| `ZeroGroupStamps` | `true` | `BethesdaFields.ZeroGroupStamps`: the two version-control words in every group header are written as zero, as in all of Bethesda's own plugins. A Creation Kit save stamps them, and Mutagen keeps those stamps when a builder copies records or groups from such a plugin. The game doesn't use them. |
| `HeaderRecordAndGroupCount` | `true` | Set the header's record count to the number of records plus groups after the header (since 0.8.1; this name since 0.13.0). Mutagen's own count is 1 too high for each quest that has no dialogue. The game ignores the count, but other programs check it, `sf-mod-check clean` among them. |
| `MasterOrder` | open order | The order masters are listed in the header. |
| `Masters` | none | An explicit master list, written exactly as given, even masters no record points into (for patches that list a master only to load after it). |
| `MastersListContent` | Mutagen's | Lower-level form of `Masters`: `NoCheck` writes the header's `MasterReferences` as you filled them. |
| `NextFormId` | Mutagen's | `NoCheck` keeps the Next Object ID you set in the header instead of recomputing it. |
| `GapCheck` | `true` | After writing, run `sf-mod-check gap` on the plugin if sf-mod-check is found (see below). |
| `GapCheckExe` | none | Path to `sf-mod-check.exe` (or `sf-mod-check` on Linux). |
| `GapCheckMastersDir` | none | A masters folder for the gap check, searched before `GameData`'s extra folders (which it always gets) and after the output folder. Needed only for a folder `GameData` wasn't given. |
| `FailOnGapErrors` | `true` | Throw when the gap check exits nonzero (it found errors, or it could not check the plugin). |
| `MarkShips` | `true` | Put the mark `BGSCustomShipForm` on the ships that `ShipFile.Build` made (since 0.12.0; see "Ship files" above). `false` is only for a copy to check with a program that can't read the mark: in the game, the crew of its ships stand still and their ladders don't work. |
| `TextFit` | `Warn` | What to do with text that may not fit on the screen: `Warn` prints a line and builds, `Stop` throws before anything is written, `Off` doesn't check (since 0.10.1). |
| `AidDescriptionLimit` | `140` | The most characters an Aid item's description may have. |
| `MessageBoxColumns` | `52` | Characters to a line of a message box, for the estimate. |
| `MessageBoxMaxRows` | `29` | The most rows a message box may have: its estimated text lines plus its buttons. |

**`BethesdaFormIds` in detail.** Bethesda's own light plugins store their new records as `FE` plus the plugin's place
among light masters (`FE000800` with no light masters), and medium plugins as `FD` plus their place among medium
masters. Mutagen (0.54.4 and 0.55.0) does this only for Bethesda's plugins and gives every other one the full-master form
(`01000800`), which some third-party plugin editors report as a HITME.

The game loads both forms, and in-game FormIDs don't change, so saves are unaffected. Full plugins are written the
same either way.

**`FillBethesdaFields` in detail.** `BethesdaFields.Fill` gives each empty field Bethesda's usual value: message
"index chosen on back out" -1, form list "add to list" null, model light layer 1 on Aid items and activators, keyword
color FF FF FF 00 / type 0 / FNAM zeros, and story-manager quest node "max concurrent quests" 0. Overrides, records
copied with `RecordCopy.AsNew` (they stay the donor's), and fields the builder set itself, are left alone.

### Text that may not fit on the screen

Since 0.10.1, `PluginWriter.Write` checks the plugin's own Aid item descriptions and message boxes before it writes
anything. By default it prints a `BuildKit: WARNING:` line for each one that may be too long and builds as before; the
plugin's bytes don't change. Records copied with `RecordCopy` aren't checked. `TextFit.Check(mod)` returns the same
list without writing.

The limits come from screenshots at 2560x1440; other screen sizes weren't measured. The message box figure is an
estimate: the game's font isn't a fixed width, and each button is counted as one row, which hasn't been measured for
more than two buttons. Markup in the text, such as a font tag, counts as characters. On a localized plugin only one
language is measured (English for text made with `Localized`). A made-up example with both problems:

```csharp
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Starfield;

var mod = Plugin.New("MyMod.esm", PluginStyle.Light, "Your Name", "My Mod 0.1.0");
var tea = mod.Ingestibles.AddNew("MM_Tea");
tea.Name = "Tea";
tea.Description = "A very calming tea, brewed slowly from leaves picked by hand on a quiet moon, "
    + "then dried, packed and shipped to every settled system for people who need a rest.";
Messages.Box(mod, "MM_Msg_Help", string.Join("\n", Enumerable.Range(1, 30).Select(i => $"Line {i} of the help page.")), "HELP", ["Next", "Close"]);

using var game = new GameData(Directory.CreateDirectory("data").FullName);
PluginWriter.Write(mod, "out", game, new WriteOptions { GapCheck = false });
try { PluginWriter.Write(mod, "out2", game, new WriteOptions { GapCheck = false, TextFit = TextFitMode.Stop }); }
catch (InvalidOperationException e) { Console.WriteLine(e.Message); }
Console.WriteLine($"written under Stop: {File.Exists(Path.Combine("out2", "MyMod.esm"))}");
```

`dotnet run` with BuildKit 0.10.1 printed these lines (the other `BuildKit:` lines are left out):

```
  BuildKit: WARNING: Aid item MM_Tea: its description is 160 characters; the limit is 140 (WriteOptions.AidDescriptionLimit).
  BuildKit: WARNING: message box MM_Msg_Help: about 30 lines of text and 2 buttons make 32 rows; the limit is 29 (WriteOptions.MessageBoxMaxRows), so it may not fit on the screen.
MyMod.esm wasn't written, because text may not fit on the screen:
  Aid item MM_Tea: its description is 160 characters; the limit is 140 (WriteOptions.AidDescriptionLimit)
  message box MM_Msg_Help: about 30 lines of text and 2 buttons make 32 rows; the limit is 29 (WriteOptions.MessageBoxMaxRows), so it may not fit on the screen
Shorten the text, or change the limit or WriteOptions.TextFit.
written under Stop: False
```

### When a build stops

`PluginWriter.Write` writes and checks the plugin in a temporary folder (`buildkit-tmp-` and 8 characters) inside the
output folder. Only when every check has passed, the gap check included, does it move the plugin and its string files
into place and delete the temporary folder (since 0.10.2). So when a build stops, the files of the last good build are
still there, unchanged. If there was no earlier build, there is no plugin. A stop while it writes or checks the plugin
also prints a line on standard error, which says that the plugin wasn't written. A stop before that, such as
`TextFitMode.Stop`, throws its error only. A build that is killed can leave its `buildkit-tmp-` folder behind; delete it.

When another program holds one of the files open, `Write` waits up to 2 seconds for it, then throws `IOException`, which
names the file. Close that program (the Creation Kit, for example) and build again.

Each build makes new files instead of writing into the old ones. If you made a hard link to a built plugin, it keeps the
old version: copy the plugin, or make the link again. If the plugin in the output folder is itself a symbolic link, the
build replaces the link with a normal file, and the file it pointed at keeps the old version.

### The gap check

The gap check compares a written plugin with its masters. It reports data Mutagen is known to lose on write (0.55.0 still loses the same fields as 0.54.4),
plus missing ONAM entries. BuildKit doesn't contain it: it runs `sf-mod-check gap`, the gap command of the separate
tool [sf-mod-check](https://github.com/taosecurity/sf-mod-check). Use version 0.30.0 or later: older versions
give a false ONAM ERROR for a plugin with light or medium masters. When the gap check runs an older one, BuildKit
prints a `gap check: WARNING:` line on standard error naming the version and how to update it (since 0.7.0). Versions
before 0.15.0 have no gap command at all.

BuildKit looks for sf-mod-check in this order:

- `WriteOptions.GapCheckExe`;
- the path in the `BUILDKIT_SFMODCHECK` environment variable;
- the first `sf-mod-check` found on PATH (by its full path, so an `sf-mod-check.exe` in the current folder is never
  picked). On Windows only `sf-mod-check.exe` is found there.

A path named by the option or the variable must be a full path to an existing program, or the build throws.
`PluginWriter.GapCheck`, called on its own, uses the variable and PATH the same way. Install sf-mod-check with
`dotnet tool install -g sf-mod-check` (it is on nuget.org since 0.18.0), or get the stand-alone exe from its
[releases page](https://github.com/taosecurity/sf-mod-check/releases), unzip it and put its folder on PATH.

If it finds none, it prints one line on standard error naming the fix (`gap check: NOT RUN (sf-mod-check was not
found). Install it ...`) and the build still succeeds, so a missing check is never silent. When it runs, BuildKit
prints the exe it uses and relays the output, and any nonzero exit (errors found, or the plugin couldn't be checked)
throws unless `FailOnGapErrors` is off. The plugin isn't written then.

The Data folder you gave `GameData` is passed as `--data`. Each masters folder is passed as its own `--masters-dir`:
the output folder first, then `GapCheckMastersDir`, if you set it, then every `GameData` extra folder in `GameData`'s order (a folder named
twice goes in once). A master that `GameData` found in an extra folder is therefore found by the gap check too.

The gap check searches for each master in this order: the folder the plugin was
written to, then the `--masters-dir` folders in the order above, then the Data folder, and it uses the first copy it
finds. So keep old copies of masters out of the output folder, and if two of these folders hold different copies of
the same master, make sure the first one in that order is the copy the build used.

### Mutagen's names

When a builder copies a vanilla layout, it needs Mutagen's exact names for the fields and enum values. `MutagenNames.Describe`
(since 0.8.1) returns them as text, one member per line, so you print them instead of guessing from a dump. It opens no
game file and writes nothing.

```csharp
Console.Write(MutagenNames.Describe<ISceneGetter>());   // a scene's members, three levels deep
Console.Write(MutagenNames.Describe("Scene.Flag"));     // an enum's values
Console.Write(MutagenNames.Describe("Quest", 1));       // a quest's own members only
```

The first call prints lines like `Phases: IReadOnlyList<IScenePhaseGetter>`, then the members of a phase one level
in, with each enum's values below it (in hex for flag enums) and a `kinds:` line for a getter that has kinds, such as
`IASceneActionGetter`, which lists the types `OfType<...>()` finds. A name is a Starfield type as Mutagen spells it:
`Scene` (or `typeof(Scene)`) means `ISceneGetter`, a nested enum is `Scene.Flag`, and the full name
`Mutagen.Bethesda.Starfield.Scene` works too. The second argument is how many levels to open, 1 to
10 (`MutagenNames.MaxDepth`), default 3. Form links and records are never opened: describe the linked type on its own.
An enum with more than 40 values (such as `Condition.Function`) is named under a member, not listed; describe it on its
own to list every value. An unknown name throws `ArgumentException` with up to five near names, and a depth outside 1 to
10 throws `ArgumentOutOfRangeException`.

A name can mislead. Mutagen 0.55.0 has several scene flags wrong, so check each one in the Creation Kit before you set
it. For example, `StopOnQuestEnd` (0x2) is "Stop quest on end" in the Creation Kit, and stops the quest when the scene ends. Its
`Interruptable` (0x10) is the player dialogue flag, and its `DisableDialogueCamera` (0x800) is no follower idle chatter.

### Master names

A plugin lists its masters by file name. `GameData` refuses a plugin whose master list holds anything other than a
plain name such as `Starfield.esm` (a folder, a drive, a network path like `\\server\share\x.esm`, or `..`), with an
`InvalidDataException` naming the plugin. Without this check, opening a crafted mod could make Windows contact
another computer. `GameData.IsPlainPluginName` is public for builders that read master names themselves.

## Copying records

`RecordCopy.Override` copies records from another plugin (the donor) into your plugin as overrides, in their groups
(since 0.9.0). `PluginWriter.Write` then proves that every copy is the donor's bytes except the fields you said you
changed. Use it when a fix has to carry another plugin's records, such as a quest with its scenes or an interior cell
with a few placed objects: Mutagen 0.55.0 drops a quest's scenes and topics when it copies the quest as an override.

1. List each record as `new CopyRecord(formKey, "SIG", "EditorID")`. For a scene, topic, dialogue branch, line or placed object, give
   the quest, topic or cell it sits under as `Parent:`. For a quest, topic or cell copied only to hold listed
   children, add `IsParent: true`. The type, EditorID and parent are checked against the donor. A quest's scenes,
   topics and dialogue branches, a topic's lines and a cell's placed objects come along only when you list them (0.9.0
   and 0.9.1 brought all of a quest's dialogue branches).
2. Call `RecordCopy.Override(mod, game, donorPath, records)`. It opens the donor's masters in `game` and returns the
   mod's `CopyPlan`. Links in the copies may point only at the donor's masters and your plugin. Pass `masters:` to
   give your own list instead: fewer masters, or the donor too, which copying the donor's own records needs.
3. If you change a copied record on purpose, change it in `mod` and tell the plan which subrecord:
   `plan.Declare(formKey, "FLTV")`.
4. Write as usual with `PluginWriter.Write`. It takes each copy from the donor's stored bytes (FormIDs renumbered when
   your plugin lists the masters in another order) and checks every copy against the donor. A change you didn't
   declare stops the build and names the record and subrecord.

A copied topic keeps the donor's line list (`TIFL`, and its count `TIFC`), also when you add a line of
your own under it, so your line would be missing from the list. When you add a line, add it to the topic's
`TopicInfoList` too and declare both subrecords. Some plugins' topics have lines but no list. Leave such a topic
without one: a list you start there would name only your line and leave out the donor's.

```csharp
topic.Responses.Add(myLine);                                               // topic: the copied topic in your mod
if (topic.TopicInfoList is { Count: > 0 } list)                            // null or empty when the donor's topic has no list
{
    list.Add(new FormLink<IDialogResponsesGetter>(myLine.FormKey));        // after the donor's lines
    plan.Declare(topic.FormKey, "TIFL");
    plan.Declare(topic.FormKey, "TIFC");
}
```

A list you change but don't declare stops the build.

A made-up example. The first two blocks make a master and a donor that overrides its two globals; the third is the
builder:

```csharp
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;

var data = Directory.CreateDirectory("data").FullName;
var noGap = new WriteOptions { GapCheck = false };

// Set-up: a made-up master (Base.esm) and a made-up donor that overrides its two globals (Donor.esm).
using (var game = new GameData(data))
{
    var b = Plugin.New("Base.esm", PluginStyle.Full, "me", "base master");
    b.Globals.AddNew("Shared").Data = 1;
    b.Globals.AddNew("Other").Data = 2;
    PluginWriter.Write(b, data, game, noGap);
}
using (var game = new GameData(data))
{
    var bm = game.Open("Base.esm");
    var d = Plugin.New("Donor.esm", PluginStyle.Full, "someone else", "donor");
    foreach (var g in bm.Globals) { var c = (Global)g.DeepCopy(); c.Data += 10; d.Globals.Add(c); }
    PluginWriter.Write(d, data, game, noGap);
}

// The builder: copy both globals from the donor, and change one of them on purpose.
using (var game = new GameData(data))
{
    game.Open("Base.esm");
    var mod = Plugin.New("MyFix.esm", PluginStyle.Full, "Your Name", "My Fix 0.1.0");
    var shared = game.Get<IGlobalGetter>("Shared").FormKey;
    var other = game.Get<IGlobalGetter>("Other").FormKey;
    var plan = RecordCopy.Override(mod, game, Path.Combine(data, "Donor.esm"),
        [new CopyRecord(shared, "GLOB", "Shared"), new CopyRecord(other, "GLOB", "Other")]);
    ((Global)mod.Globals.First(g => g.FormKey == shared)).Data = 99;   // the change
    plan.Declare(shared, "FLTV");                                       // say so, or the build stops
    PluginWriter.Write(mod, "out", game, noGap);
}
```

`dotnet run` with BuildKit 0.9.0 printed this line for the copy (the other `BuildKit:` lines come from the set-up
plugins and are left out):

```
BuildKit: copied 2 records from Donor.esm: 1 kept as the donor's stored bytes, 1 rebuilt from its subrecords (1 with declared changes, 0 with FormIDs renumbered for MyFix.esm's master order)
```

`Override` refuses, naming the record and the fix: a record that isn't in the donor, or is one of the donor's own new
records and the donor isn't named in `masters`; another type, EditorID or parent than you listed; a navmesh; a record in a worldspace; a
worldspace that holds records (since 0.10.2 from every donor), because its copy would bring them all along unchecked; a
record listed twice; a record marked `IsParent` with no listed child; a link outside the allowed masters; and, since 0.10.2,
a donor that has your own plugin as a master (a patch or add-on for it), because it links to your records by their
released FormIDs, which this build's records may not have: make its records in your builder. It also refuses a localized plugin of
yours: a localized plugin stores its text as string IDs into its own `.strings` files, so a copy would show wrong
text. A localized donor is allowed since 0.10.1 (see "Changing a record of the game itself" below).

Scenes, topics, lines and placed objects go under their parent in the donor's order, whatever order you list them in
(the game checks a topic's lines in their order). `FixDialogSubtypes` leaves copies alone, and so does
`FixEffects` unless you add or change an effect that has no MUID or no EFIF: declare MUID with the effect's other subrecords (EFID, EFIT, EFIF). Records
and links of light and medium masters are matched in the FE and FD forms the donor and your plugin store. A light or
medium donor may also store a link to one of its own records in the other form, such as 01000900, and a full donor may
store one in the FE form (since 0.11.1 BuildKit follows both, but not a full donor's in the FD form); your plugin always gets its own form.

A few links aren't known to Mutagen. Since 0.10.0 BuildKit renumbers them itself, like every other link:

- Reflection data: REFL (for example in weapons, activators and material swaps), the RDIF of weather settings,
  atmospheres, image spaces and sun presets, and the PTCL of impacts and projectiles.
- Since 0.11.2, the links in a placed object's navmesh spline (XNSE), which are in a list and not behind their type. A
  spline laid out otherwise than the official plugins' stops the build when a number in it would have to change.
- An impact's NAM2 and NAM3, and a line's TPIC.
- A destructible object's DSDL, and the curve tables in its DAMC.
- A weather's CLDC and HNAM, and the body part data (GNAM) of an AVMD record.
- In planet content properties: UNAM, NAM5, NAM6 and NAM7 (until 0.10.1 only those of PKIN, PCBN, PCCN and LVLP records).
- Since 0.10.1, in placed objects and people: a Ship Arrival target (XSAD), snap links (XSL1), the first two fields of
  volume data (XVL2), and a placed person's GNAM, HNAM and JNAM.
- Since 0.10.1, in other records: the items and the disallowed keywords of a legendary item (FNAM, KNAM, JNAM and INAM),
  an NPC's race overrides (ONA2, such as its unarmed weapon) and five of its package lists (OCOR, GWOR, RCLR, RPLD and
  RPLI), a race's morph race (NAM8), a package's keywords (KWDA), a package or vendor location of type 16 (PLDT, PLVD),
  and the parameters of a condition that uses aliases or calls GetGamePlayOptionCurrentValue (CTDA).
- Since 0.10.2: XATR and XLMS of a placed person, DATA of a location reference type (LCRT), FCPL and CS3K of an NPC, SNMV
  of a race, NNAM and TNAM of a load screen, NAM2 and NAM3 of an object mod (OMOD), SNAM and HNAM of a star (STDT), HNAM
  of a snap template (STMP), WTFM of a terminal, INAM of a water type (WATR), and the first parameter of the conditions
  GetIsUsedItemEquipType and IsLevelGreaterThanGameplayOption (CTDA).
- Since 0.10.2 also: a line's TROI, the target of a scene's camera action (ALLA), KNAM and VNAM of an OSWP record, MDOB of
  a spell, NTRM of a terminal, INAM of a message, DMDS of a destructible object, XLRL of a placed trap or projectile, and
  snap data (SNTP, SNBH and DEFL) on the record types where Mutagen has none.
- Since 0.10.2, in the components of the record types whose components Mutagen doesn't read (84, such as PACK and
  PHZD): every link by the community's record definitions (see NOTICE), apart from the two fields below that stop the build.
- Since 0.10.2, among other values: an enchantment's base and worn restrictions (ENIT), the
  keyword of a condition that runs on a linked reference (CTDA), the traversals of a placed object or cell (XTV2), a
  reference in an NPC's RDSA, the last link in a projectile's PROD, the second filter of a display case (DCSD), the
  pattern swaps of a surface tree after the first (DAT2), and the worldspace in a location's ACEC and RCEC.
- Since 0.10.2, fields that Mutagen has on other record types but not on these: conditions of PMFT, SECH, TERM and WTHS
  records, DSTD and DAMC of AMMO, DOOR, NPC_, TERM and WEAP, PTT2 of AOPF, BMMO, HAZD, LVLI, LVLP, PROJ, SECH, STMP
  and STND, APPR of a race, KWDA of PCMT, INOA and INOM of a topic, RCUN of a location, ENAM of a surface tree, and the
  sounds ACSH and ALSH of a terminal, ECHL of SECH, WED0 of a star and WSLD of a weather.

In a condition that uses aliases or package data, a parameter can be a record or a number. BuildKit takes a number below
800 (hexadecimal) for an alias or a package data index and leaves it as it is. Eleven functions have a parameter that is
always a record, such as GetValue's actor value, and BuildKit renumbers that one whatever its size.

BuildKit can't renumber the links in a few fields that Mutagen doesn't read: the script data (VMAD) of CELL, GWED and LMSW
records, the object templates (OBTS) of CONT and TERM, the navmesh map (NVMI of NAVI), and stored traversals (STRD) and the
vehicle material table (VMRT) in the components of the 84 types. Since 0.10.2 the build stops at such a field when one of
its numbers would have to change, and names the way out. Otherwise the record copies as before. Numbers below 800
(hexadecimal) don't count there, because most are counts or alias numbers. A link to one of Starfield.esm's reserved
records, such as the player, is one of them, so keep Starfield.esm as your plugin's first master, as the game has it.
A donor's link to its own record in the other form stops the build in these fields, whatever its size.

Since 0.11.1 an unchanged `Override` also proves the links that Mutagen or BuildKit's list has: each must name the same
record as in the donor, or the build stops and names the field. The build also stops at two fields that Mutagen
misreads: at XWCN of a placed object (its count of water rows) when your plugin lists the donor's first full master at
another place than the donor does, and at ASAE of an ambience set with planets where the copy would have a wrong number.

Since 0.11.2 a copy from a light or medium donor without a full master keeps the count of water rows, if the donor
stores its own records in the `FE` or `FD` form; else the build stops there too. The build stops as well when you change
an ASAE and keep its planets, or (since 0.11.2) add planets to it.

To tell a link from another number with the same value, BuildKit looks at Mutagen's own write of the record (since 0.11.1).
In a field that Mutagen can't write, or writes in another shape or order, that doesn't work. There BuildKit takes every
number that equals a link's for that link, and the build stops when two of them overlap, or when a number is the donor's own
record in the other form. Such a field is rare: in 143 installed plugins it came up twice, and both were links.

A test puts a link in every place where the community's record definitions have a FormID, for every record type, alone or among other
values (9,633 cases), and copies it into a plugin with another master order. 680 of them can't be copied by `Override`, and
the build stops there: Mutagen has no class for the record type or can't read the field, or it is one of the fields above.
The rest come out right. From a light or medium donor whose links are stored in the full form, 682 stop.

Another run puts a link to a record with a small number beside each link (3,031 fields). A copy that you change, or make
as a new record, stops for some more, which Mutagen can't write or writes at another place, such as an item's owner
(COED). The test names them all.

A field that the community's record definitions don't have as a link isn't tested. If neither Mutagen nor this list has it either, it keeps
the donor's number, with no message, also where your plugin stores that record under another one. When your plugin's
masters start with the donor's, in the same order, an `Override` copy's links to those masters all stay right. The number
of a link to one of the donor's own records depends on where your plugin lists the donor itself.

`Override` keeps two other numbers as the donor has them, with no message: a dialogue line's voice file number (TRDA),
and the FormIDs of the planet and its biome that the Creation Kit fills into the Houdini data of a planet or star (PCCC).
What the game does with them when your plugin stores those records under other numbers isn't known.

Mutagen doesn't count these links when it lists your plugin's masters, so when only such a link needs a master, the
build stops and asks you to name it in `WriteOptions.Masters`.
In a subrecord you `Declare`, your copy's bytes are taken as they are; the build prints a note when one of these places
still holds the donor's FormID. When you declare one of these fields and the whole copy still equals the donor's record,
`Override` can't tell whether you left the field alone or set your own record there under the same number. Since 0.10.2
the build stops there if your plugin stores the donor's link under another number, and the message names both ways out.

Mutagen can't write some of these fields at all: an impact's NAM2 and NAM3, the GNAM of an AVMD record, a placed
person's GNAM, HNAM and JNAM, a legendary item's INAM, the five package lists of an NPC, a race's NAM8, a package's
KWDA, and the fields listed above for 0.10.2 (but not the ones among other values, the first conditions, a message's INAM,
DMDS and a scene's ALLA). The copy keeps the donor's, also when you change
something else in it (since 0.10.1). Don't declare such a field: the copy is then written without it, and the build
prints a note.

Mutagen writes some records differently from the donor even where you changed nothing. For example, it sorts a package's
data inputs by index and counts a quest's next alias ID again. Since 0.10.1 you still declare only your own change:
BuildKit also has Mutagen write the copy as it was before your change, and where the two writes agree, the donor's bytes
stay. If your change falls in the part Mutagen moved, such as the value of a package's input, BuildKit can't always tell
where it belongs among the donor's subrecords. It reads the finished record back, and if it isn't your copy, the build
stops and names the subrecord types to declare too. Those are then written as Mutagen writes them. This holds for
`AsNew` copies too.

### Changing a record of the game itself

Since 0.10.1, `Override` can copy a record straight from Starfield.esm (or another master), so you can change one field
and keep everything else as the game stores it:

- **Name the master in `masters`.** A donor's own records are copied only when `masters` lists the donor, because your
  plugin then needs it as a master. The list is every master the copied records may link into, so for a donor that has
  masters of its own, list those you link to as well.
- **The donor may be localized**, as Starfield.esm is. Its English string tables must be beside it (a `Strings` folder or
  its Localization `.ba2`), which they are in the game's Data folder. Your plugin must not be localized.
- **The text is English only.** A copy holds the donor's English text in its own fields, and players of every language
  see that text for the records you copied.
- **A later plugin's change.** The build stops when a plugin you opened in `game` after the donor also holds the record,
  because your copy would undo that change. A plugin that holds only the record's EditorID, as a partial form, doesn't
  count: DLCs store a master's cell or quest that way when they only add records under it. When a partial form holds more,
  such as the script data (VMAD) that SFBGS050.esm holds for some companion quests, you can change those fields: name
  that plugin as the donor instead. Your copy is then a partial form with the same fields, so the game takes the rest
  from the master. BuildKit can't combine the two records to change another field. Only plugins opened in `game`
  are checked: a DLC or mod you never open isn't. The donor must be open there too. BuildKit opens it for you when you
  list records of its own; when you list only its overrides of another master's records, open it yourself first.
- **Some texts are empty.** A string ID that is in none of the donor's tables, as on some of the game's armor, gives an
  empty text, and the build prints a note.
- **A few texts are refused**, because Mutagen can't read them: a terminal's activate text (ATTX) and, since 0.10.2, the
  name (FULL) of a CLFM, COBJ or LCRT record, and a name or a hull code (HULL) in the components of the record types whose
  components Mutagen doesn't read. The game's own files have none of these.
- Only the groups of the types you list are read. A record in a worldspace is refused, and so is a worldspace that holds
  records, as from every donor.

A made-up example, with a small localized master in place of Starfield.esm:

```csharp
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;

var data = Directory.CreateDirectory("data").FullName;
var noGap = new WriteOptions { GapCheck = false };

// Set-up: a made-up localized master (Base.esm), standing in for Starfield.esm.
using (var game = new GameData(data))
{
    var b = Plugin.New("Base.esm", PluginStyle.Full, "me", "base master", localized: true);
    var item = b.MiscItems.AddNew("BaseWidget");
    item.Name = Localized.Text("Widget");
    item.Value = 10;
    PluginWriter.Write(b, data, game, noGap);
}

// The builder: change one field of a record of the master itself.
using (var game = new GameData(data))
{
    var master = game.Open("Base.esm");
    var mod = Plugin.New("MyFix.esm", PluginStyle.Full, "Your Name", "My Fix 0.1.0");
    var key = game.Get<IMiscItemGetter>("BaseWidget").FormKey;
    var plan = RecordCopy.Override(mod, game, Path.Combine(data, "Base.esm"),
        [new CopyRecord(key, "MISC", "BaseWidget")], [master.ModKey]);       // name the donor in masters
    mod.MiscItems.First(x => x.FormKey == key).Value = 25;                  // the change
    plan.Declare(key, "DATA");                                              // say so, or the build stops
    PluginWriter.Write(mod, "out", game, noGap);
    using var back = game.OpenPlugin(Path.Combine("out", "MyFix.esm"));
    foreach (var m in back.MiscItems) Console.WriteLine($"{m.FormKey} {m.EditorID}: \"{m.Name?.String}\", value {m.Value}");
}
```

`dotnet run` with BuildKit 0.10.1 printed these last lines (the earlier `BuildKit:` lines, about form versions and the
header, are left out):

```
  BuildKit: copied 1 records from Base.esm: 0 kept as the donor's stored bytes, 1 rebuilt from its subrecords (1 with declared changes, 0 with FormIDs renumbered for MyFix.esm's master order, 1 with English text in place of string IDs)
000800:Base.esm BaseWidget: "Widget", value 25
```

For the game's own records the donor is the Data folder's Starfield.esm: open it with `game.Open("Starfield.esm")`, pass
`Path.Combine(dataDir, "Starfield.esm")` as the donor, and give `[ModKey.FromFileName("Starfield.esm")]` as `masters`.

### Copies as new records

`RecordCopy.AsNew` (since 0.10.0) copies records from the donor as new records of your plugin. Use `Override` to
change the record itself; use `AsNew` to make an independent record of your own, from the donor's own new records or
from its overrides. Have the donor author's permission first.

- **The call** takes a list of `(CopyRecord, "NewEditorId")`: `RecordCopy.AsNew(mod, game, donorPath, records)`.
  `CopyRecord` is the same as for `Override`. Every record needs a new name, also a scene, topic, dialogue
  branch or line that has none in the donor. A child still needs its parent in the list.
- **Links.** A link from one copy to another record of the same call follows the copy. All other links stay, and may
  point only at the donor's masters (or `masters:`). A link to a donor record that isn't listed is
  refused, and the message says to list it too. Two calls can copy one donor record under two names; neither set
  links into the other.
- **FormIDs.** Call `IdLock.Apply` before writing and commit `ids.lock.json`; it is the only map from your names to
  FormIDs. `IdLock` can move a copy, so take its FormKey from `plan.NewKey("Name")` after `Apply`, also for `Declare`.
- **Changing a copy** works as with `Override`: change it in `mod` and `Declare` the subrecord. A declared copy is
  compared with Mutagen's write, as described above. The record header stays the donor's, so a form version you set
  on a copy isn't written.
- **A FormID Mutagen doesn't list.** The links named above (under "Copying records") follow the copies too. At
  any other place the build stops when a subrecord holds a donor record's FormID that Mutagen doesn't list as a link there,
  and names every one in that subrecord. It looks for the form in which the donor stores its records, not the other one. If they are only numbers, `Declare` the subrecord. If one is a link, set your
  own FormID there in the copy and `Declare` it. In six
  real donors 4 of 5,631 records stopped the build, all for numbers (NVNM navmesh data and the TRDA of a dialogue line).
- **Read back.** The build also stops when a copy read back from the finished plugin isn't the copy in memory. That was
  seen only when a record below 800, such as the player, was itself copied.
- **Files aren't copied.** Scripts, meshes and sounds keep the donor's names, so the donor's files must be there
  (`sf-mod-check check` reports missing scripts). A copied line is silent until its voice files are copied under your
  plugin's name and the line's new FormID.
- **Refused:** a donor that has your own plugin as a master (a patch or add-on for it), because your records' FormIDs in
  the new build are known only after `IdLock.Apply`: make its records in your builder; a cell, worldspace, placed
  object or navmesh; a donor's override that is a partial form (it holds only some of the record's fields); a deleted record; a topic whose line list names a line that isn't in the
  list; a new name that is empty, has a space or a character outside plain ASCII, is used twice or is already in the
  plugin; a new name for a game setting that starts with another letter than the donor's (that letter is its type); a localized donor or plugin; and what `Override` refuses about the list (a record that isn't in the donor,
  another type, EditorID or parent than listed, a record listed twice, a parent without listed children). Unlike
  `Override`, a donor's own new record needs no `masters` entry.

A made-up example. The first two blocks make a master and a donor with a global and a form list of its own; the third
is the builder:

```csharp
using BuildKit;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Starfield;

var data = Directory.CreateDirectory("data").FullName;
var noGap = new WriteOptions { GapCheck = false };

// Set-up: a made-up master (Base.esm) and a made-up donor (Donor.esm) with a list and a global of its own.
using (var game = new GameData(data))
{
    var b = Plugin.New("Base.esm", PluginStyle.Full, "me", "base master");
    b.Globals.AddNew("Shared").Data = 1;
    PluginWriter.Write(b, data, game, noGap);
}
using (var game = new GameData(data))
{
    game.Open("Base.esm");
    var d = Plugin.New("Donor.esm", PluginStyle.Full, "someone else", "donor");
    var count = d.Globals.AddNew("DonorCount");
    count.Data = 5;
    var list = d.FormLists.AddNew("DonorList");
    list.Items.Add(count.ToLink<IStarfieldMajorRecordGetter>());
    list.Items.Add(game.Get<IGlobalGetter>("Shared").ToLink<IStarfieldMajorRecordGetter>());
    PluginWriter.Write(d, data, game, noGap);
}

// The builder: copy both donor records as records of your own, and change one of them on purpose.
using (var game = new GameData(data))
{
    var donorPath = Path.Combine(data, "Donor.esm");
    game.Open("Base.esm");
    using var donor = game.OpenPlugin(donorPath);   // to read the donor's FormKeys; it isn't a master
    var mod = Plugin.New("MyMod.esm", PluginStyle.Full, "Your Name", "My Mod 0.1.0");
    var count = donor.Globals.First(x => x.EditorID == "DonorCount").FormKey;
    var list = donor.FormLists.First(x => x.EditorID == "DonorList").FormKey;
    var plan = RecordCopy.AsNew(mod, game, donorPath,
        [(new CopyRecord(count, "GLOB", "DonorCount"), "MM_Count"),
         (new CopyRecord(list, "FLST", "DonorList"), "MM_List")]);
    Console.WriteLine(IdLock.Apply(mod, "ids.lock.json"));          // commit ids.lock.json with your builder
    var mine = plan.NewKey("MM_Count");                             // ask after IdLock.Apply, which can move a copy
    ((Global)mod.Globals.First(g => g.FormKey == mine)).Data = 7;   // the change
    plan.Declare(mine, "FLTV");                                     // say so, or the build stops
    PluginWriter.Write(mod, "out", game, noGap);
    using var back = game.OpenPlugin(Path.Combine("out", "MyMod.esm"));
    foreach (var g in back.Globals) Console.WriteLine($"{g.FormKey} {g.EditorID} = {((IGlobalGetter)g).Data}");
    foreach (var f in back.FormLists) Console.WriteLine($"{f.FormKey} {f.EditorID}: {string.Join(", ", f.Items.Select(i => i.FormKey))}");
}
```

`dotnet run` with BuildKit 0.10.0 printed these last lines (the earlier `BuildKit:` lines, mostly from the set-up
plugins, are left out). The list's first link now points at the copy of the global; its second still points at the
master:

```
  BuildKit: copied 2 records from Donor.esm as new records: 1 the donor's apart from EditorID, FormID and links, 1 with declared changes
000800:MyMod.esm MM_Count = 7
000801:MyMod.esm MM_List: 000800:MyMod.esm, 000800:Base.esm
```

## More examples

The three builders below were each built with BuildKit 0.6.0 and Mutagen 0.54.4. They need the same `using` lines as the
example above plus `using Mutagen.Bethesda.Plugins;`, and each starts with
`var dataDir = @"C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data";`. The names `AuthorsMod`, `AM_`, `AMA_`,
`MH_` and `MQ_` are made up.

### An add-on for another author's mod

An add-on is a plugin of your own that lists the other author's plugin as a master and points at its records. It
changes none of them, so it can't conflict with them. Put a copy of their plugin in a folder of your own (here
`C:\Mods\AuthorsMod`), tell `GameData` about that folder, open their plugin after `Starfield.esm`, and look their records up
by EditorID:

```csharp
using var game = new GameData(dataDir, extraDirs: [@"C:\Mods\AuthorsMod"]);   // folders searched before Data
game.Open("Starfield.esm");
game.Open("AuthorsMod.esm");                     // their plugin: read only, becomes a master

var mod = Plugin.New("AuthorsModAddon.esm", PluginStyle.Light, "Your Name", "Authors Mod Add-on 0.1.0");
var theirKeyword = game.Get<IKeywordGetter>("AM_WidgetKeyword");   // stops the build if it is missing
var theirWidget = game.Get<IMiscItemGetter>("AM_Widget");

// Your own records point at theirs; nothing of theirs is copied or changed.
var gadget = mod.MiscItems.AddNew("AMA_Gadget");
gadget.Name = "Gadget";
gadget.Keywords = new();
gadget.Keywords.Add(theirKeyword.ToLink());
var bundle = mod.FormLists.AddNew("AMA_Bundle");
bundle.Items.Add(theirWidget.ToLink<IStarfieldMajorRecordGetter>());
bundle.Items.Add(gadget.ToLink<IStarfieldMajorRecordGetter>());

Console.WriteLine(IdLock.Apply(mod, "ids.lock.json"));
PluginWriter.Write(mod, "out", game);           // the gap check gets C:\Mods\AuthorsMod too
```

- `extraDirs` folders are searched before the Data folder, so the build works without installing their mod.
  `GameData.Get` stops the build with a message such as `no record AM_Widget in ...` if their EditorID is missing, for example after they rename it.
- Their plugin becomes a master of yours only because your records point into it. Players need both mods loaded, and
  yours loaded after theirs.
- `IdLock` locks the FormIDs of your own records only. Commit `ids.lock.json`.
- `PluginWriter.Write` passes each `extraDirs` folder to `sf-mod-check gap` as `--masters-dir`, so the gap check finds
  their plugin too. `GapCheckMastersDir` is needed only for a folder `GameData` wasn't given.

### A magic effect and a spell

An effect on a spell is an `Effect` entry that points at a `MagicEffect` record. `Effects.New` makes the entry. Mutagen
leaves out two fields of every new entry (EFIF and MUID), and without them the effect never applies in the game.
`PluginWriter.Write` fills them while it writes when `FixEffects` is on, which is the default; the option is named
here so you can see where it lives:

```csharp
using var game = new GameData(dataDir);
game.Open("Starfield.esm");
var mod = Plugin.New("MyHeal.esm", PluginStyle.Light, "Your Name", "My Heal 0.1.0");
var health = game.Get<IActorValueInformationGetter>("Health");
var eitherHand = game.Get<IEquipTypeGetter>("EitherHand");

// The magic effect: restores Health, once cast on yourself.
var regen = mod.MagicEffects.AddNew("MH_RegenEffect");
regen.Name = "Slow Heal";
regen.Archetype = new MagicEffectArchetype { Type = MagicEffectArchetype.TypeEnum.ValueModifier };
regen.SecondActorValue.SetTo(health);            // the actor value a Value Modifier changes
regen.CastType = CastType.FireAndForget;
regen.TargetType = TargetType.Self;
regen.Flags = MagicEffect.Flag.NoArea;

// The spell that uses it: Effects.New(effect, magnitude, area, duration). The area is the area itself, such as 20.
var spell = mod.Spells.AddNew("MH_SlowHealSpell");
spell.Name = "Slow Heal";
spell.Type = Spell.SpellType.Spell;
spell.CastType = CastType.FireAndForget;
spell.TargetType = TargetType.Self;
spell.EquipmentType.SetTo(eitherHand);
spell.Effects.Add(Effects.New(regen.ToLink<IMagicEffectGetter>(), magnitude: 5, area: 0, duration: 10));

// FixEffects (on by default) fills the missing EFIF and MUID in every effect entry while writing.
PluginWriter.Write(mod, "out", game, new WriteOptions { FixEffects = true });
```

For a Value Modifier with a duration, the magnitude is the amount per second. The actor value the effect changes is
`SecondActorValue`. The build prints `BuildKit: EFIF/MUID filled on 1 effect entries`. If you build effects outside
`PluginWriter.Write`, call `Effects.Fix(spell.Effects)` or `Effects.FixAll(mod)` yourself.

Only `Effects.New` turns the area into the form the game stores. If you set `EffectData.Area` on Mutagen's object
yourself, give it the bits: `BitConverter.SingleToInt32Bits(20f)`.

### A script on the player alias of a quest

A quest alias is a named slot that points at a record. A script on an alias is stored in the quest's own script data
(`QuestAdapter.Aliases`) as an entry that points at the quest and the alias ID. The player alias uses the `Player`
NPC record as its unique actor, as the game's own quests do. `Quests.New` makes the quest shell, and the alias and its
script use plain Mutagen objects:

```csharp
using var game = new GameData(dataDir);
game.Open("Starfield.esm");
var mod = Plugin.New("MyQuest.esm", PluginStyle.Light, "Your Name", "My Quest 0.1.0");
var playerNpc = game.Get<INpcGetter>("Player");

var quest = Quests.New(mod, "MQ_Quest");
quest.Name = "My Quest";
quest.Data = new QuestData { Flags = Quest.Flag.StartGameEnabled | Quest.Flag.StartsEnabled };

// The player alias, filled by the Player NPC, as the game's own quests do it.
// Quests.NextAliasId gives the next free alias ID (0 on a quest with no aliases yet).
var playerAliasId = Quests.NextAliasId(quest);
var playerAlias = new QuestReferenceAlias { ID = playerAliasId, Name = "Player", Flags = 0, ALFG = 0 };
playerAlias.UniqueActor.SetTo(playerNpc);
quest.Aliases!.Add(playerAlias);

// The script on the alias (Papyrus: Scriptname MQ:PlayerAliasScript extends ReferenceAlias).
var aliasScript = new ScriptEntry { Name = "MQ:PlayerAliasScript", Flags = ScriptEntry.Flag.Local };
// aliasScript.Properties.Add(new ScriptObjectProperty { Name = "SomeProperty", Object = someRecord.ToLink<IStarfieldMajorRecordGetter>() });

// An alias script is stored in the quest's script data: an entry that points at the quest and the alias ID.
// ??= keeps script data the quest already has, such as the fragments from Quests.Fragments(...).Apply().
var vmad = quest.VirtualMachineAdapter ??= new QuestAdapter();
vmad.Version = 6;
vmad.ObjectFormat = 2;
vmad.ExtraBindDataVersion = 3;
vmad.Aliases.Add(new QuestFragmentAlias
{
    Property = new ScriptObjectProperty { Name = "", Object = quest.ToLink<IStarfieldMajorRecordGetter>(), Alias = (short)playerAliasId },
    Version = 6,
    ObjectFormat = 2,
    Scripts = { aliasScript },
});

PluginWriter.Write(mod, "out", game);
```

The script itself is Papyrus, compiled separately: `Scriptname MQ:PlayerAliasScript extends ReferenceAlias`. Its
properties are listed on the `ScriptEntry`, with the same names as the `Property` lines in the `.psc`. The script on
the quest itself goes in `QuestAdapter.Scripts` the same way. The example works next to the `Quests` helpers above:
an alias made by `Quests.ForcedAlias` and the others keeps its own ID, and fragments written by `Apply()` stay.

## What BuildKit prints

BuildKit writes what it changed to standard output, one line per decision, each starting `  BuildKit:` (for example
EFIF/MUID filled, Bethesda fields filled, group headers zeroed) or `  gap check:`. The Example above shows a real run. Warnings go to
standard error, such as the `BuildKit: WARNING:` lines about text that may not fit on the screen. A problem it can't fix is thrown as
an exception whose message names the file or records involved. To keep a log of a build, redirect both
outputs of your builder: `dotnet run > build.log 2>&1`.

Write one plugin at a time: the `BethesdaFormIds` switch lives in a setting Mutagen shares across the process, so
don't call `PluginWriter.Write` from several threads at once.

## Building on GitHub Actions

`IdLock.Apply` writes new FormIDs to the lock file. On GitHub Actions that file is lost when the build ends, so the next release could give
the same records other FormIDs, and saves would lose them. Use `IdLock.ApplyCommitted` there (since 0.14.0). It gives every record its
FormID from the file you committed and never writes the file. The build stops when the file is missing or has no FormID for a record.

```csharp
var lockPath = Path.Combine("builder", "ids.lock.json");   // seen from the folder you run dotnet in
var onGitHub = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
Console.WriteLine(onGitHub ? IdLock.ApplyCommitted(mod, lockPath) : IdLock.Apply(mod, lockPath));
```

- Run `dotnet run --project builder` from the same folder on your PC and on GitHub, here the top folder of the repository.
- Don't count folders up from `AppContext.BaseDirectory` to find the file. A workflow step that sets up the C++ compiler can set `Platform` to
  `x64`, and then the program is in `bin\x64\Release\net10.0`, one folder deeper than on your PC.
- After you add records, build once on your PC and commit the lock file with them.
- Did you already release a plugin that was built without your lock file? Its FormIDs can differ from the ones in the file, and players'
  saves use the released ones. To keep those, change the lock file to `{}` and build once on your PC before you change any records. Then
  commit the new file.
- `IdLock.Apply` with `update: false` is only a check. It also stops when records have to move back to their locked FormIDs, which is
  normal after you add a record between others.
- `QuestFile.Build`, `ShipFile.Build`, and their `build` commands have no such setting. They write the lock file, so commit it after
  each build on your PC.

## Same bytes every build

A builder on BuildKit gives byte-identical output for the same inputs: one-thread writing fixes string numbering, and
the ID lock fixes FormIDs. (0.8.1 changed one thing: the header's record count, now records plus groups, so a byte compare of a 0.8.0 build and a 0.8.1 build differs only there.) That makes it easy to prove a refactor changed nothing: build before and after, then compare
the files.

## Tests

```
dotnet test tests/BuildKit.Tests
```

The tests make every plugin they need in a temp folder. No game files are needed or included.

## Known limits

These are known and left as they are, because each is rare or needs a hand-made input:

- Mutagen writes the text of a plugin that isn't localized in Windows-1252 (Western European). Any other letter becomes `?` or a letter that looks like it. Since 0.12.0 `PluginWriter.Write` prints a `BuildKit: WARNING:` line for each such text; before, it said nothing. The English text of a localized plugin has the same limit, and still gets no warning. Whether the game would read another encoding there isn't known.
- Alias names are checked by exact case.
- A location alias is accepted as an objective target, and `QuestFragments.Apply()` with no lines is accepted. `QuestFragments` checks only its typed calls (`ShowObjective`, `CompleteObjective`, `SetStage`); the text of a raw `Line(...)` is not parsed.
- No `WriteOptions` option fails the build when the gap check can't run. A `.cmd` or `.bat` named by `GapCheckExe` is neither documented nor refused, and its Unix execute bit isn't checked.
- `GameplayOptions.Bool` doesn't check its EditorID (`Choice` and `Number` refuse a null or blank one); `IdLock.Apply` refuses a record with no EditorID.
- `GameplayOptions.Number` takes whole numbers only (0.7.0). A fractional step such as 0.5 or 0.1 is refused: in a float, such steps leave rounding errors in the rows and their labels (for example 1.49E-08 where 0 should be). A later release may add fractional steps once a slider with one has been checked in game.
- An sf-mod-check older than 0.30.0 only gets a warning line, not a refusal: its gap check can still report a false ONAM ERROR for a plugin with light or medium masters, and with `FailOnGapErrors` on that stops the build. Update sf-mod-check. An sf-mod-check that prints no version line gets no warning.
- `Effects.Fix` fills missing MUIDs but doesn't renumber duplicates. BuildKit's own entries are numbered uniquely; duplicates come only from entries copied from game records, some of which repeat a number.
- A lock file that repeats a key with exactly the same spelling keeps the last value without a message (keys that differ only in case are refused). `IdLock` never writes such a file.
- Error messages escape control characters and format characters such as a right-to-left override in names read from a plugin or a lock file, and in the messages BuildKit wraps. Folder and file paths that your builder passes in (the Data folder, extra folders, the lock file's path) are printed as they are. The escaping doesn't cover format characters outside the Basic Multilingual Plane (Unicode tag characters) or the line and paragraph separators U+2028 and U+2029. A backslash is printed as it is, so a name that holds the text `\u202E` looks the same in a message as a name that holds a real right-to-left override.
- If a master's header can't be read a second time while `Open` builds its "not installed" message (the file was replaced or locked mid-run), the message may say the plugin itself is missing. If that second read is refused for access (the file's read permission was removed mid-run), `Open` throws `UnauthorizedAccessException` instead of `FileNotFoundException`.
- A plugin file that can't be opened for access makes `Open` and `TryOpen` throw `UnauthorizedAccessException`. If the plugin opens but Mutagen is refused access to one of its string tables or archives, the error comes as `InvalidDataException`, with a message that names the plugin and the refused file. A builder that skips unreadable plugins should catch both.
- `GameplayOptions.Group` checks its name before it adds the group, but not its options list: a null list, or a null entry in it, throws `NullReferenceException` after the group is already in the plugin. Don't write the plugin after that error.
- `PluginWriter.GapCheck` passes an empty `mastersDir` on to sf-mod-check as an empty `--masters-dir` folder, while `WriteOptions.GapCheckMastersDir` treats an empty value as not set. Pass null to `GapCheck` when there is no folder.

- **Quest files.** A mod built from a quest file has been checked by tests and by comparing its records with a hand-built quest. The scripts that the quest file writes have not been played in the game yet. The helpers it uses were played on 2026-12-23: conversations, characters, the slate's alias script, the terminal and the place. `Quests.Scene` (and so `scenes` and `startScene`) has no recorded play, and neither has a failing end (`"end": "fail"`).
- A quest's script can miss what happens to an item that `Quests.CreatedAlias` made inside a character. In two play tests the script had called `RegisterForRemoteEvent` for the item's `OnContainerChanged` and `OnRead`. The player got the item (once from another mod that emptied the body, once by hand) and read it, but neither event came, so the next stage was not set. The cause is not known. Put the events in a script on the item's alias instead (`Quests.AliasScript`), as the game's own quests do; that form worked in a play test. `questItem: true` doesn't make the events arrive: in the second play test the item had it, and what it did was keep the item on the body when the other mod emptied it.

Two limits of [copying records](#copying-records):

- A changed or `AsNew` copy of a container, person or leveled list with an item that has an owner (COED) stops: Mutagen can't read such a copy back, so BuildKit can't check it. The message names the record. An `Override` copy that you don't change works.
- Records of the eight types that Mutagen 0.55.0 has no class for (ASTP, DUAL, INGR, LVSP, PLYR, RELA, SCRL and TACT) can't be copied. The message names the record and its type.

## Found a mistake?

Open an issue: https://github.com/taosecurity/BuildKit/issues

## Privacy

BuildKit collects nothing and makes no network calls. See [PRIVACY.md](PRIVACY.md).

## Credits

BuildKit is made by Richard Bejtlich. It is built on [Mutagen](https://github.com/Mutagen-Modding/Mutagen) by the
Mutagen team.

The plugins of ship files need [Ship Vendor Framework](https://www.nexusmods.com/starfield/mods/10057) by rux616, whose vendors sell the
ships. Similar tools for ships: Starfield Ship Transfer by MAXst191
([Nexus 18534](https://www.nexusmods.com/starfield/mods/18534)) and Transfer Spaceships Across Universes by LarannKiar
([Nexus 13449](https://www.nexusmods.com/starfield/mods/13449)).

## License

GPL-3.0 (see [LICENSE](LICENSE)), the same license as Mutagen. BuildKit doesn't include or need any Bethesda files;
it reads the plugins in your own game install.

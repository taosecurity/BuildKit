# BuildKit: instructions for AI assistants

Plain steps for a model helping someone build a Starfield plugin with BuildKit. Human readers: see [README.md](README.md).

## 1. What it is and when to use it

BuildKit is a C# library (NuGet package `Taosecurity.Starfield.BuildKit`) for programs that write Starfield plugins
(`.esm`) with Mutagen. Use it when you write or maintain a Mutagen builder for Starfield: it opens masters with the
right flags, writes the plugin the way Bethesda and the Creation Kit do (ONAM, EFIF/MUID, SNAM, Bethesda-style FE/FD
FormIDs and fields), keeps FormIDs fixed between builds, writes the header's record count (records plus groups), prints Mutagen's field and enum names on request (`MutagenNames.Describe`), copies another plugin's records into yours and proves only the declared fields changed (`RecordCopy.Override`), copies them as new records under your own EditorIDs (`RecordCopy.AsNew`), changes one field of a record of the game itself, warns about text that may not fit on the screen, adds a "Show Debug Messages (PC only)" Gameplay Option, makes Message
records for on-screen text that also works on Xbox and PlayStation, and builds quests (stages, objectives, aliases,
conversations with choices, new characters, readable items, terminals, a picked location, a simple scene and the stage
fragment script) in the Creation Kit's layout, it builds a quest mod from a plain quest file, and it builds a plugin that sells ships from ship files.

Don't use it for: editing a plugin by hand (use a plugin editor such as the Creation Kit), other games, or any Mutagen version other
than 0.55.0.

## 2. Prerequisites

1. .NET 10 SDK (`dotnet --list-sdks` shows a line starting `10.`; checked with 10.0.405).
2. Mutagen.Bethesda.Starfield 0.55.0 exactly. The package brings it in; don't add another version.
3. A Starfield install, only for builders that read the game's masters. The tests need no game files.

## 3. Install

In a new or existing .NET 10 console project:

```
dotnet new console -n MyBuilder
cd MyBuilder
dotnet add package Taosecurity.Starfield.BuildKit --version 0.14.0
```

## 4. Prove the install works

Replace `Program.cs` with:

```csharp
using BuildKit;
var mod = Plugin.New("MyMod.esm", PluginStyle.Light, "Your Name", "My Mod 0.1.0");
var dbg = GameplayOptions.Debug(mod, "MM_Option_Debug", "My Mod's log lines on screen");
GameplayOptions.Group(mod, "MM_Options", "My Mod", [dbg]);
using var game = new GameData(Directory.CreateDirectory("data").FullName);   // an empty Data folder is enough here
PluginWriter.Write(mod, "out", game);
Console.WriteLine(File.Exists(Path.Combine("out", "MyMod.esm")) ? "OK" : "FAILED");
```

Then run `dotnet run`. It prints any `BuildKit:` lines, a "gap check: NOT RUN" line and `OK`; `out\MyMod.esm`
exists. The "gap check: NOT RUN" line (on standard error) is expected when `sf-mod-check` isn't installed: the gap
check runs the separate tool `sf-mod-check gap` (found by `WriteOptions.GapCheckExe`, the `BUILDKIT_SFMODCHECK`
variable, or PATH; install it with `dotnet tool install -g sf-mod-check`, or from github.com/taosecurity/sf-mod-check/releases), and the plugin is written either way. With it
installed, the line is replaced by the check's own `gap check:` output with `RESULT: OK` and sf-mod-check's credit
line. Use sf-mod-check 0.30.0 or later: older versions give a false ONAM ERROR for plugins with light or medium
masters, and BuildKit then prints a `gap check: WARNING:` line saying to update it. No game files are needed for this; a real builder points `GameData` at the game's Data folder.

## 5. Common tasks

1. Open masters by EditorID: `using var game = new GameData(@"<Starfield>\Data"); game.Open("Starfield.esm");`
   then `game.Get<IKeywordGetter>("SomeEditorID")`. Pass `game` to `PluginWriter.Write(mod, "out", game)`.
2. Keep FormIDs the same between builds: `Console.WriteLine(IdLock.Apply(mod, "ids.lock.json"));` before writing,
   and commit `ids.lock.json` with the builder. The first run creates the file; `Apply` returns a one-line summary
   ("ID lock: 4 records, 4 new, ...") for you to print. It says "a new file: there was none at <path>" when no file was found: if the
   user has built this plugin before, the path is wrong, so stop, delete the new file, and correct the path. On GitHub Actions call `IdLock.ApplyCommitted(mod, lockPath)`
   instead: it never writes the file, and stops when the file is missing or a record isn't in it. Take the path from the folder that `dotnet` runs
   in, never by counting folders up from the program's own folder. If the user already released the plugin without its lock file, first keep the
   released FormIDs as README.md, "Building on GitHub Actions", says.
3. Turn a write option off: `PluginWriter.Write(mod, "out", game, new WriteOptions { BethesdaFormIds = false });`
   The options and their defaults are in README.md, "Write options".
4. Run the library's tests from a clone of the repo: `dotnet test tests/BuildKit.Tests`.
5. On-screen text that also works on Xbox and PlayStation: `Messages.Hud(mod, "MM_Msg_X", "Text %.0f", 3)` (3 = seconds
   on screen) or `Messages.Box(mod, "MM_Msg_Y", "Text")`, shown in Papyrus with `Message.Show()`. The number for the
   `%.0f` slot is passed to `Show()` in Papyrus, not here. Never use `Debug.Notification`
   or `Debug.MessageBox` for text the player must see: the Debug script does nothing on consoles. Don't put a
   literal `%` in message text (it starts a number slot; write "percent"). README.md, "On-screen text that works on
   Xbox and PlayStation", has the Papyrus side.
6. Localized plugin: make it with `Plugin.New(..., localized: true)`. `Messages` and `GameplayOptions` then put
   their text in all nine languages by default; pass `text:` only to change that. An on/off option's DISABLE and
   ENABLE rows and the last line of its description never go through
   your function; that line is added after it, always in English. It reads
   `<font color="#EDEDED">DISABLE</font>: Default value of this option.` for an option that is off by default and
   `<font color="#EDEDED">ENABLE</font>: Default value of this option.` for one that is on by default (the font tag
   is part of the text; a test that compares the line must include it). For the names and descriptions
   of your own records, use `Localized.For(mod, "Text")`: all nine languages on a localized plugin, plain text on
   any other, or your own function with `Localized.For(mod, "Text", text: myFunction)`.
7. A quest: `var q = Quests.Basic(mod, "MM_Quest", "Name", startGameEnabled: true);`, then
   `q.Data!.Flags |= Quest.Flag.StartsEnabled;` (every game quest that starts with the game has both flags), then
   `Quests.Stage(mod, q, 10, log: "Log text")` per stage (`startUp: true` on the first, `end: StageEnd.CompleteQuest`
   on the last), aliases with `Quests.ForcedAlias`, `FindAlias`, `CreatedAlias` or `LocationAlias` (records passed as
   `record.ToLink()`), `Quests.Objective(mod, q, 10, "Text", [alias])`, and optionally
   `Quests.Scene(mod, q, "MM_Scene", aliasA, aliasB, [new SceneLine(0, "Hi."), new SceneLine(1, "Hello.")])`
   (an `endStage:` must be a stage the quest has, at most 32767).
   Link stages after `IdLock.Apply`, because IdLock may replace the quest with a copy at its locked FormID and the
   script name holds that FormID: run `IdLock.Apply(mod, lockPath)`, take the quest again from the plugin
   (`var q2 = mod.Quests.First(x => x.EditorID == "MM_Quest");`), then
   `var f = Quests.Fragments(mod, q2).ShowObjective(10, 10).CompleteQuest(20).Line(20, "Stop()"); f.Apply();` (a completed quest runs on until `Stop()`). Write `f.Source()` to
   `Scripts\Source\` + `f.SourcePath`, and compile it with the mod's other Papyrus scripts (the `.pex` ships in
   `Scripts\Fragments\Quests\`). Without that `.pex`, `sf-mod-check check` reports the script missing and the stages
   do nothing. README.md, "Quests", has a full example. To notice that the player takes or reads an item made with
   `CreatedAlias`, put a script with `OnContainerChanged` or `OnRead` on its alias: `Quests.AliasScript(quest, alias,
   "MM:SlateScript", properties...)` (the script extends `ReferenceAlias`); don't register for the item's events in
   the quest's script. In console commands for a light plugin's quest, write its number (`setstage FE08D802 10`: FE,
   the plugin's light index, the last three digits of the FormID), never its EditorID, which the console doesn't
   find.
8. A multi-choice or number option: `GameplayOptions.Choice(mod, editorId, name, description, IReadOnlyList<(string Label, string Explain)> choices, int defaultIndex, FormKey? key = null, Func<string,TranslatedString>? text = null, ushort? formVersion = Plugin.CkFormVersion)`
   (Papyrus reads the chosen index 0..n-1) and `GameplayOptions.Number(mod, editorId, name, description, float min, float max, float step, float defaultValue, FormKey? key = null, Func<string,TranslatedString>? text = null, ushort? formVersion = ...)`
   (Papyrus reads the number itself). In Papyrus, `GetValue()` returns a Float, so read a choice with
   `MM_Option_X.GetValue() as Int`. Both throw before adding anything to the plugin, and both refuse a null or blank
   EditorID: `Choice` for a null name, null choices or description, fewer than 2 choices, two choices with the same label (ignoring
   case and surrounding spaces), a default out of range, a blank label, or a `text:` function that returns null; `Number` for a null name or description, a `text:` function that returns null, a min, max, step or default that is
   not a whole number or is beyond ±16,777,216 (`GameplayOptions.MaxNumberValue`; Number takes whole numbers only in
   0.7.0), step <= 0, max not above min, a range that is not a whole number of steps, a default not on a step, or
   more than `GameplayOptions.MaxNumberRows` (256) rows. `GameplayOptions.DefaultNote(string label)`
   gives the end of the description: two line breaks, then `<font color="#EDEDED">label</font>: Default value of this option.`
   (as a C# string, `"\n\n<font color=\"#EDEDED\">label</font>: Default value of this option."`). Put the options
   in a `Group` last. README.md, "Choice and Number options", has an example.
9. Look up Mutagen's names for a layout instead of guessing: `Console.Write(MutagenNames.Describe<ISceneGetter>());`, or by name `MutagenNames.Describe("Scene.Flag")`; the optional second argument is the depth, 1 to 10 (default 3). It returns text and reads no game file; form links and records are not opened (describe the linked type itself). A name can mislead. Mutagen 0.55.0 has several scene flags wrong, so check each one in the Creation Kit. For example, `StopOnQuestEnd` (0x2) is "Stop quest on end" in the Creation Kit, and stops the quest when the scene ends. Its `Interruptable` (0x10) is the player dialogue flag, and its `DisableDialogueCamera` (0x800) is no follower idle chatter.
10. Copy another plugin's records into yours, byte for byte, and prove only your intended changes: `var plan = RecordCopy.Override(mod, game, donorPath, [new CopyRecord(formKey, "QUST", "EditorID"), new CopyRecord(sceneKey, "SCEN", "SceneID", Parent: questKey)]);`. Mark a quest, topic or cell copied only to hold listed children with `IsParent: true` (it needs at least one listed child). A quest's scenes, topics and dialogue branches, a topic's lines and a cell's placed objects come along only when listed. To change a copied record on purpose, change it in `mod`, then `plan.Declare(formKey, "FLTV")` (the four-letter subrecord type). `PluginWriter.Write` then splices the donor's stored bytes into the written plugin, stops the build naming the record and subrecord for any undeclared change, and prints one `BuildKit: copied N records from ...` line. Declare only what you change: what Mutagen writes differently from the donor on its own (a package's data inputs, a quest's next alias ID) stays the donor's (since 0.10.1). An unchanged copy's links that Mutagen or BuildKit's list has are proven too (since 0.11.1; a placed object's navmesh spline since 0.11.2): the build stops and names the field when one would name another record than in the donor, at XWCN of a placed object when your plugin lists the donor's first full master at another place than the donor does (or when a light or medium donor without a full master stores its own records in the full form, not `FE` or `FD`), at ASAE of an ambience set with planets when it would get a wrong number, or when BuildKit can't tell which of two overlapping numbers is the link. It also stops when you change an ASAE and keep its planets, or add planets. If your change falls in a part Mutagen moved, the build may stop and name the subrecord types to declare too. A copied topic keeps the donor's line list (TIFL and its count TIFC) even when you add your own line under it: when `topic.TopicInfoList is { Count: > 0 }`, also add the line to it and call `plan.Declare(topicKey, "TIFL")` and `plan.Declare(topicKey, "TIFC")`, or the written list leaves your line out. When the list is null or empty, the donor's topic has none: don't start one, because it would name only your line. Refused: a donor's own new record unless `masters` names the donor, a record in a worldspace, a worldspace that holds records (since 0.10.2 from every donor; change it in a plugin editor such as the Creation Kit), another type, EditorID or parent than listed, a link outside the donor's masters and your plugin (`masters:` replaces that list of masters), a donor that has your own plugin as a master (a patch for it; since 0.10.2), a localized plugin of yours. A refused call adds nothing to `mod` (since 0.10.2). To change a record of the game itself (since 0.10.1), give the master as the donor and name it: `RecordCopy.Override(mod, game, Path.Combine(dataDir, "Starfield.esm"), [new CopyRecord(formKey, "MISC", "EditorID")], [ModKey.FromFileName("Starfield.esm")])`, then change and `Declare`. The copy's text is English only, and a later plugin's change to the record stops the build only when you opened that plugin in `game`. README.md, "Copying records" and "Changing a record of the game itself", have full examples.
11. Copy another plugin's records as new records of your own (have the author's permission): `var plan = RecordCopy.AsNew(mod, game, donorPath, [(new CopyRecord(formKey, "GLOB", "DonorCount"), "MM_Count")]);`. Every record needs a new EditorID, also a scene, topic, dialogue branch or line, and a child needs its parent in the list. Links between records of one call follow the copies; a link to a donor record that isn't listed is refused (list it too), and so is a donor that has your own plugin as a master (a patch for it). Call `IdLock.Apply(mod, lockPath)` before writing and commit the lock file, then take FormKeys from `plan.NewKey("MM_Count")` (for `plan.Declare` too). Refused: cells, worldspaces, placed objects, navmeshes, partial-form overrides, deleted records and localized plugins. Scripts, meshes, sounds and voice files aren't copied. README.md, "Copies as new records", has a full example.
12. Text that may not fit on the screen (since 0.10.1): `PluginWriter.Write` prints a `BuildKit: WARNING:` line for each of the plugin's own Aid descriptions over 140 characters and message boxes over 29 rows. Pass `new WriteOptions { TextFit = TextFitMode.Stop }` to fail the build instead, or `TextFitMode.Off`. The limits are estimates from 2560x1440. README.md, "Text that may not fit on the screen".

13. A quest mod without C# or Papyrus (since 0.11.0): a `Builder` project whose `Program.cs` is
   `return BuildKit.QuestFile.Run(args);`, and one `<Mod>.quest.json` (README.md, "Quest files", has a full example;
   `page` writes a page that helps a person write it). Run `dotnet run --project Builder -- check <file> <Data folder>`
   until it says OK, then `dotnet run -c Release --project Builder -- build <file> <Data folder> dist Scripts/Source`.
   Exit 3 means the plugin is written and a script is new or changed: compile the scripts (the folders under
   `Scripts\Source` are `QuestFile` and, for a terminal stage, `Fragments/Terminals`) and build again. `sf-mod-build build`
   stops there with "the builder exited with code 3"; run it once more. A `papyrus` line
   can use `player`, and `Alias_<alias>`, `Record_<id>`, `Given_<id>` or `Placed_<id>` only where the generated script
   declares them. Tell the user: A mod built from a quest file has been checked by tests and by comparing its records with a hand-built quest. The scripts that the quest file writes have not been played in the game yet. The helpers it uses were played on 2026-12-23: conversations, characters, the slate's alias script, the terminal and the place. `Quests.Scene` (and so `scenes` and `startScene`) has no recorded play, and neither has a failing end (`"end": "fail"`).
14. The new quest helpers in C# (since 0.11.0): `Quests.Conversation`, `UniqueAlias`, `SpawnedAliases`,
   `FindLocationAlias`, `MarkerAlias`, `Characters.Npc`, `Items.Slate` and `Note`, `Terminals`; README.md, "Quest
   helpers". A new character with aggression 0 may stand still until a script raises its aggression and calls
   `StartCombat`. An alias script's `OnContainerChanged` also arrives once when the quest starts, so check who the new
   container is.
15. An effect on a spell, enchantment or ingestible: `spell.Effects.Add(Effects.New(effect, magnitude: 10, area: 20, duration: 5));`. `area` is the area itself; since 0.11.1 it is a `float`, so don't pass its bits. `PluginWriter.Write` fills the EFIF and MUID the effect needs.

16. Sell a player's ship (since 0.12.0): a `Builder` project whose `Program.cs` is `return BuildKit.ShipFile.Run(args);`, and a ship
   file that `sf-save-reader ship-files <save> <folder>` wrote (README.md, "Ship files"). Run
   `dotnet run --project Builder -- check Runner.ship.json <Data folder>` until it says OK, then
   `dotnet run -c Release --project Builder -- build Runner.ship.json <Data folder> dist --plugin MyShips.esm --prefix MYS_ --author "A Modder"`.
   The plugin needs Ship Vendor Framework (https://www.nexusmods.com/starfield/mods/10057, by rux616) in the Data folder and in every player's
   game. Keep `MyShips.ids.lock.json`: `build` finds it beside any of the ship files, and stops when two folders have one, or when none has one but the output
   folder already has the plugin. Then give the ship file that was left out, or put the lock back; delete the plugin only when the user says that nobody has played with it.
   The output folder can't be in the Data folder, and `--plugin` can't name a plugin that the ships need. A ship's name can have only Western European letters. `--vendor` takes only a list whose name starts with
   `SVF_ShipVendorList_`; `--vendor list` stops and names them all (when the ship files have no mistakes). A renamed ship keeps its FormIDs when you also rename its four entries in the ID lock file. Equipment modules come along with the ship, without their schematics. The game makes the ship's inside.
   Decorations inside the ship don't come along; `check` and `build` say how many the file has. Tell the user.
   sf-mod-check up to 0.37.x can't read a marked ship: `release` reports a problem, `script-missing`, and `check` skips the ship with a warning. The plugin itself is fine; say so to the user.
   A plugin with marked ships can be a master, for example of a quest about one of them: a script property of a quest file can name the ship (`"Ship": { "record": "MYS_Runner" }`), and in C#
   `game.KeyOf("MYS_Runner")` gives its FormKey. `game.Get` stops for it. `game.LinkCache` doesn't find the ship and can miss records after it, and `RecordCopy` can stop at it even for another record: for these, open the copy made with `MarkShips = false` through `extraDirs`. No quest about such a ship has been played yet.
   In C#: `ShipFile.Load` or `Parse` (in memory), `Check`, `Build` with `ShipPluginOptions` (prefix, author, description, lock path), then
   `PluginWriter.Write`, which marks the ships; `Scene` lists the models. `Build` writes the ID lock at once: when `NewLock` is true but the output folder already has the plugin, delete the
   new file at `LockPath` and stop. Give records that you add after `Build` a second lock file (README.md, "Ship files in C#"). Not tested: a second copy of a ship after the first copy was changed in the ship builder.
17. A record that must go for good: `--forget-removed` (quest and ship files), or in the ID lock file change `"MM_Old": "801"` to
   `"retired:801": "MM_Old"`. Never delete the line: another record could get the FormID, and a save that has the old one would show it
   in its place. An entry whose name starts with `retired:` is not a live record.

## 6. Inputs, outputs, exit codes, log

- Inputs: the `mod` your builder made; masters read from the Data folder you give `GameData`.
- Output: `<out>\<ModName>.esm`, and its `Strings` files when the plugin is localized. Nothing else is left behind, apart from the ID lock, which you keep and commit: `ids.lock.json` beside a quest file, and
  `<plugin>.ids.lock.json` beside a ship file (`MyShips.ids.lock.json`), both saved by `Build`; in a builder of your own, the file that you give `IdLock.Apply`, saved by that call. The commands put the file back as it was when the build stops.
  A quest file's `build` also writes its script sources.
  A build that stops leaves the files of the last good build in `<out>` as they were (since 0.10.2), so check the exit code, not whether the file exists.
  (The proof program in step 4 also makes an empty `data` folder itself.)
- Exit codes: BuildKit is a library and never exits the process (`QuestFile.Run` and `ShipFile.Run` return one, see tasks 13 and 16). Problems are exceptions whose message names the
  file or records involved; let them reach your `Main` so the builder exits non-zero.
- Log: BuildKit writes its decisions to standard output, one line each, starting `  BuildKit:` (fields filled,
  FormIDs changed, group headers zeroed) or `  gap check:`. The `ID lock:` line is the summary your own program
  prints from `IdLock.Apply` or `IdLock.ApplyCommitted`. Warnings go to standard error: `BuildKit: WARNING:` (text that may not fit on the
  screen, or that has letters a plugin can't hold), `BuildKit:` about a problem finding a plugin or its string tables, or about records that Mutagen can't read, and `gap check:` when the check
  didn't run or sf-mod-check is old. To keep a log of both, redirect them:
  `dotnet run > build.log 2>&1`.

## 7. Limits

- Never changes or deletes game files or masters; it only reads them.
- Makes no network calls and uploads nothing (PRIVACY.md).
- Writes only what you ask for: the plugin, for a quest file its ID lock, script sources and page, and for ship files their ID lock. It doesn't pack BA2
  archives, compile Papyrus or make zips. `Quests.Fragments`
  returns the fragment script's source as text; your builder writes and compiles it.
- `Quests.Fragments` and `Quests.Scene` work on the plugin's own quests only: an override of a master's quest is
  refused with a message that names the master. Write stage code in your own quest or script.
- Quest scenes and conversations have no voice or lip files and use only dialogue actions. `Quests.Scene` and
  `Quests.Fragments` have no recorded play in the game, and neither has a conversation without a `talkMenu`, or one with both questions and an `endStage`. A mod built from a quest file has been checked by tests and by comparing its records with a hand-built quest. The scripts that the quest file writes have not been played in the game yet. The helpers it uses were played on 2026-12-23: conversations, characters, the slate's alias script, the terminal and the place. `Quests.Scene` (and so `scenes` and `startScene`) has no recorded play, and neither has a failing end (`"end": "fail"`).
- `GameplayOptions.Choice` has been checked in game (2026-12-08); `GameplayOptions.Number` matches a Creation Kit
  option byte for byte but has not been checked in game yet.
- A ship file's plugin works only with Ship Vendor Framework. sf-mod-check up to 0.37.x can't read a marked ship: `release` reports a problem, `script-missing`, and `check` skips the ship with a warning. The plugin itself is fine; say so to the user.
- Mutagen 0.55.0 only. A newer Mutagen needs a new BuildKit release.
- Call `PluginWriter.Write` from one thread at a time; don't write several plugins in parallel in one process.

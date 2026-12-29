# Changelog

## 0.14.0 (2026-12-29)

### What's new

- `IdLock.ApplyCommitted(mod, lockPath)` is for builds on GitHub Actions and other build servers, where a changed lock file is lost when the build ends. It gives every record its FormID from the lock file you committed and never writes the file. It stops when the file is missing or has no FormID for a record. The README has a new section, "Building on GitHub Actions".
- The `ID lock:` line says when there was no lock file, and where BuildKit looked: `a new file: there was none at ...`. `IdLockResult.NewFile` tells a program the same.

A real mod showed why. Its release build looked for the lock file in the wrong folder, so BuildKit started a new one, and 188 of the 201 FormIDs were not the ones in the author's committed file. `IdLock.Apply` works as before, so nothing has to change in a builder that runs only on your PC.

### Fixed

- The ID lock is first written to a temporary file beside it. That file had a name anyone could guess, `ids.lock.json.tmp`, so on Linux a link with that name in a project you downloaded made a build overwrite the file it pointed at. The temporary file now has a random name, and BuildKit never writes to one that is already there. Versions 0.12.0 to 0.13.0 have this fault.

### Example

```csharp
var onGitHub = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
Console.WriteLine(onGitHub ? IdLock.ApplyCommitted(mod, lockPath) : IdLock.Apply(mod, lockPath));
```

## 0.13.0 (2026-12-28)

### What's new

- Messages, the README, AGENTS.md and one option name no longer name a third-party plugin editor. One public option is renamed, so code that sets it must change:
- `WriteOptions.XEditRecordCount` is now `WriteOptions.HeaderRecordAndGroupCount`. The default (`true`) and what it does are the same. The old name is gone, so code that sets it no longer compiles: use the new name. Rebuild a program that sets it; an old compiled copy fails with a missing method.
- The wording changed in the line about the header's record count, the message for a plugin that can't be replaced, and the `RecordCopy` stops that say where to make a change. The plugins that BuildKit writes don't change.
- A new NOTICE file, in the repository and in the package, credits the source of part of the list of links that `RecordCopy` uses.

### Example

```csharp
// up to 0.12.1
var options = new WriteOptions { XEditRecordCount = false };
// since 0.13.0
var options = new WriteOptions { HeaderRecordAndGroupCount = false };
```

## 0.12.1 (2026-12-25)

### Fixed

- A scene no longer stops its quest when it ends. `Quests.Scene`, and `Quests.Conversation` without a `talkMenu`, set the scene flag 0x2. Mutagen names it `StopOnQuestEnd`, but the Creation Kit's name for it is "Stop quest on end": the quest stops when the scene ends. In Starfield.esm only scenes that are alone in their quest have it. BuildKit doesn't set it any more. A conversation in the talk menu never had it.

If you built a mod with one of these, or with a scene in a quest file, change the BuildKit package version to 0.12.1 and rebuild. Every version with `Quests.Scene` or `Quests.Conversation`, up to 0.12.0, has this bug. It was found in the files; no such quest was played. Found with the help of Krawphish37's notes on Mutagen.

### Example

A quest with two scenes, where the second one can still start after the first has ended:

```csharp
Quests.Scene(mod, q, "MM_Meet", guard, clerk, [new SceneLine(0, "Any news?"), new SceneLine(1, "Not yet.")]);
Quests.Scene(mod, q, "MM_Later", guard, clerk, [new SceneLine(1, "The parcel is here.")], beginOnQuestStart: false);
```

The quest now runs until a script calls `Stop()`. The README's "Quests" section has an example.

## 0.12.0 (2026-12-24)

### What's new

BuildKit can now build a plugin that sells your ships from ship files, which sf-save-reader 0.8.0 writes from a save.

- Ship files: `ShipFile.Run(args)` has the commands `check` (every mistake with its line and its fix, every part looked up in the game, and whether the ship can fly) and `build` (one plugin with all the ships). The plugin needs [Ship Vendor Framework](https://www.nexusmods.com/starfield/mods/10057) by rux616, whose vendors sell the ships, and edits none of its records. `--vendor` picks another of its 54 sale lists. README "Ship files".
- For programs: `ShipFile.Load` and `Parse` (a ship in memory), `Check`, `Build` with `ShipPluginOptions` (the start of the EditorIDs, the vendor list, author, description and the path of the ID lock), and `Scene`, which lists every model of a ship with its place.
- `PluginWriter.Write` puts the mark of the game's own ship builder, `BGSCustomShipForm`, on the ships of `ShipFile.Build`, so that crew walk and ladders work without a visit to the ship builder. `WriteOptions.MarkShips = false` leaves it off, for a copy to check.

What was played on 2026-12-24, with a plugin made by this builder: ships were bought, boarded, flown, landed and docked; crew walked and ladders worked, also after saving, quitting and loading, and after a color change in the ship builder. Not tested: a second copy of a ship after the first copy was changed in the ship builder.

Good to know:

- Equipment modules come along with the ship, without their schematics. The game makes the ship's inside from its parts.
- Decorations inside the ship don't come along in this version. `check` and `build` say how many the file has.
- A ship can have up to 1,820 parts, and a plugin up to 512 ships: there is no room for more.
- A ship's name can have only Western European letters, because Mutagen can't write others into a plugin. `check` names the letters.
- Mutagen can't read a marked ship, so sf-mod-check up to 0.37.x can't either: `release` reports a problem, `script-missing`, on such a plugin, and `check` skips the ship with a warning. The plugin itself is fine.
- A plugin with such ships can be a master of a quest or of another plugin: see `GameData.KeyOf` under **Changed**. No quest about such a ship has been played yet.

### Example

```csharp
return BuildKit.ShipFile.Run(args);   // the whole Program.cs of a ship mod
```

```
dotnet run -c Release --project Builder -- build Runner.ship.json "<Data folder>" dist --plugin MyShips.esm --prefix MYS_ --author "A Modder"
```

### Changed

- `--forget-removed`, and `forgetRemoved: true` in `QuestFile.Build`, no longer free the FormIDs of the entries you deleted. In 0.11.0 to 0.11.2 the next new record got such a FormID, also in the same build, and in a save that still had the old record the new one would take its place (not tried in the game). The ID lock file now keeps the number as `"retired:801": "<the EditorID it had>"`, and no record that BuildKit makes gets it again. Older lock files work as they are; BuildKit 0.11.2 and older refuse a file with such an entry. README "FormIDs that were given up".
- When the command `build` of a quest file stops, for example at the gap check, it leaves `ids.lock.json` as it was. It used to leave the FormIDs of the failed build there.
- The command `build` of a quest file stops when `ids.lock.json` is missing but the output folder already has the plugin: a new lock could give its records other FormIDs. Put the file back, or delete the plugin if nobody has played with it.
- When a quest file's plugin is written but one of its scripts can't be, `build` says so. It gave only the error of the script.
- When Mutagen can't read a record that a quest file needs, `check` and `build` name it and end with exit code 2, and `QuestFile.Build` throws `InvalidDataException`. It was Mutagen's own exception.
- When a text or a list is too long for a plugin, the command `build` of a quest file says which record has it and ends with exit code 2. It ended with a stack trace.
- The ID lock is written to a temporary file beside it, which then takes its place, so a full disk can't leave it cut short.
- Look-ups by EditorID (`GameData.EditorIds` and `Get`, and every name in a quest file) skip a record that Mutagen can't read, such as a ship that BuildKit marked, and print one line for each plugin with such records. In a quest, a cell or a worldspace, they skip the records after it too, and the line says so. The first look-up used to throw, and every later one missed records without a message. The new `GameData.KeyOf` gives the FormKey of any record by its EditorID, also of one that Mutagen can't read. A script property in a quest file can name such a record too.
- `GameData.Open` and `TryOpen` throw `InvalidDataException` for a plugin that is its own master, as for any other damaged plugin. It was `InvalidOperationException`.
- `PluginWriter.Write` prints a warning for each text of a plugin that isn't localized with letters that it can't hold (any that Windows-1252 doesn't have). Mutagen wrote them as `?` or as a letter that looks like them, without a message.

## 0.11.2 (2026-12-24)

### What's new

- `RecordCopy` now renumbers the links in a placed object's navmesh spline. Copies made with 0.11.1 or older can have wrong ones: see **Fixed**.
- A placed object's count of water rows stays a count in a copy from a light or medium donor without a full master that stores its own records in the `FE` or `FD` form, and when your builder adds one to a copied object.
- The build stops when you add planets to a copied ambience set.

### Example

A made-up donor, `Camp.esm`, has a cell with a placed object whose navmesh spline links to a record of `Camp.esm`. Your plugin also has `Extras.esm` as a master, before the donor:

```csharp
game.Open("Extras.esm");
var plan = RecordCopy.Override(mod, game, Path.Combine(dataDir, "Camp.esm"),
    [new CopyRecord(cellKey, "CELL", "CampCell", IsParent: true), new CopyRecord(pathKey, "REFR", null, Parent: cellKey)],
    [ModKey.FromFileName("Base.esm"), ModKey.FromFileName("Camp.esm")]);
PluginWriter.Write(mod, "out", game, new WriteOptions { Masters = [ModKey.FromFileName("Base.esm"), ModKey.FromFileName("Extras.esm"), ModKey.FromFileName("Camp.esm")] });
```

The spline in your plugin now has your plugin's number for that record. To update a builder, change the BuildKit package version to 0.11.2 and rebuild.

### Fixed

- `RecordCopy` left the FormIDs in a placed object's navmesh spline (REFR XNSE) as the donor has them, when your plugin lists the donor or its masters at other places than the donor does. The links then pointed at other records, with no message. 0.11.1's proof of links didn't work on real splines: it was made on a simpler layout than the game's. 0.9.0, 0.9.1, 0.10.0, 0.10.1, 0.10.2, 0.11.0 and 0.11.1 have this bug. If you copied interior placed objects with splines into a plugin that lists the donor or its masters at other places, rebuild with 0.11.2. A spline with a layout that no official plugin has stops the build when a number in it would have to change, and the message names the record and the way out. Reported by Krawphish37.
- `RecordCopy` wrote a placed object's count of water rows (REFR XWCN) as a FormID, with no message, in a copy from a light or medium donor that lists no full master. A copied count was wrong only in 0.11.1. A count that your builder set itself in such a copy was also wrong in 0.10.1 to 0.11.0 (0.9.x wasn't checked). From any donor, a count that your builder added to an object without one was wrong when your plugin lists the donor's first full master at another place than the donor does (0.10.1 to 0.11.1; older versions weren't checked). If you have such a copy, rebuild with 0.11.2.
- The count of a placed object's snap links (REFR XSL1) came out wrong, with no message, when your builder declared the field in a copy from a light or medium donor that lists no full master, and your plugin lists another plugin of that kind before the donor: a count of 3 became 4,099 or 65,539. 0.10.1, 0.10.2, 0.11.0 and 0.11.1 have this bug (0.10.1 also without the other plugin, and with a far larger number). If you have such a copy, rebuild with 0.11.2.
- A builder that added planets to a copied ambience set (AMBS ASAE) got them written without the length of their text, with no message (0.11.1; older versions weren't checked). The build now stops.

## 0.11.1 (2026-12-24)

### What's new

- `Effects.New` takes the area as a number with a fraction (`float`), as the game stores it. A whole number compiles as before. A compiled caller needs a rebuild.
- An unchanged `RecordCopy.Override` now proves its links: each must name the same record as in the donor, or the build stops and names the field (not a placed object's spline references; fixed in 0.11.2).
- New stops, where a copy would have had a wrong number: XWCN of a placed object (its count of water rows), ASAE of an ambience set with planets (also when you change it and keep the planets), and, in a field that Mutagen can't write or writes in another shape, two overlapping numbers or a number in the donor's other form that BuildKit can't tell from a link. Each message names the record, the field and the way out.

### Example

A made-up spell whose made-up effect `blast` has an area of 20:

```csharp
spell.Effects.Add(Effects.New(blast.ToLink<IMagicEffectGetter>(), magnitude: 10, area: 20));
```

To update a builder, change the BuildKit package version to 0.11.1 and rebuild.

### Fixed

- `Effects.New` wrote a wrong effect area: it stored the whole number, and the game reads those four bytes as a float, so `area: 20` was not 20. Every version with `Effects.New`, 0.1.0 to 0.11.0, has this bug. If you built a mod with an area above 0, rebuild it with 0.11.1. If you worked around it by passing the bits (`BitConverter.SingleToInt32Bits(20f)`), pass 20 instead: `Effects.New` now refuses an area below 0, not a number, or 1,000,000 or more. This also stops a builder that passes the area of an effect that Mutagen read (`other.Data.Area`), which came out right before: pass `BitConverter.Int32BitsToSingle(other.Data.Area)`. Reported by Krawphish37.
- `RecordCopy` follows a link that a light or medium donor stores to one of its own records in the donor's other form: a full-form number (such as 01000900) where its records have the FE or FD form, or the other way round. It also follows a link that a full donor stores in the FE form. Before, `Override` kept the donor's number, which pointed at the wrong record, with no message, also when you changed the copy. `AsNew` was wrong too in many fields (checked on 0.11.0). 0.9.0, 0.9.1, 0.10.0, 0.10.1, 0.10.2 and 0.11.0 have this bug. A program that changes a plugin's style can leave such links. If you copied records from such a donor, rebuild with 0.11.1. Where BuildKit can't renumber the field, the build stops.
- `RecordCopy` tells a link from another number with the same value. When your plugin lists one of the donor's masters, or the donor, at another place than the donor does, BuildKit renumbers the links. It looked for each link's number at every byte, so it also changed another number that was the same (an alias, a stage, a count), or the end of one link together with the bytes after it. An unchanged `Override` then had a wrong value or a wrong link, with no message. It happened mostly where the donor's first master moved. 0.9.0, 0.9.1, 0.10.0, 0.10.1, 0.10.2 and 0.11.0 have this bug. If you copied records into a plugin with another master order than the donor's, rebuild with 0.11.1. Now a number is a link where Mutagen's own write of the record has one, so a number that only equals a link's stays, and in an `Override` you no longer have to declare its field. `AsNew` still stops at such a number, because it could be a link that Mutagen misses; the message now names its place. In the rare field that Mutagen can't write, or writes in another shape or order, every number that equals a link's still counts as that link.
- The guided page of the quest file no longer says that a saved file went to your browser's downloads. The browser may have asked you where to put it, so the page now says to move the file if it isn't in your mod's folder.

## 0.11.0 (2026-12-23)

### What's new

BuildKit can now build a quest mod from a plain quest file, and has the helpers such a quest is made of.

- Quest files: one JSON file says the stages, characters, items, lines and choices. `QuestFile.Run(args)` has the commands `build`, `check` (every mistake in one run, each with its line and its fix, and a warning for a quest that can't go on, such as a stage that nothing sets) and `page`, which writes a web page that helps you write the file, with a flowchart. The page works without a network. New: `QuestFile`, `QuestFileBuild`, `QuestFileProblem` and `QuestFileSource`. README "Quest files".
- New quest helpers: conversations with choices (`Quests.Conversation`), a unique character in an alias (`Quests.UniqueAlias`), new named characters and groups of them (`Characters.Npc`, `Quests.SpawnedAliases`), readable slates and notes (`Items`), terminals (`Terminals`), and a place the quest picks when it starts (`Quests.FindLocationAlias`, `MarkerAlias`). README "Quests".
- `Quests.AliasScript` puts a script on a quest alias. `Quests.CreatedAlias` takes `questItem: true`.
- README: how to name a light plugin's quest in the console, and how to notice that the player takes or reads an item.

What was played: the helpers for conversations, characters, the slate's alias script, the terminal and the place, on a hand-built quest. A mod built from a quest file has been checked by tests and by comparing its records with that hand-built quest; the scripts a quest file writes have not been played yet.

### Example

```csharp
return BuildKit.QuestFile.Run(args);   // the whole Program.cs of a quest file mod
```

To update a builder, change the BuildKit package version to 0.11.0 and rebuild.

### Fixed

- A number in a placed object that equals the count of its snap links (XSL1), such as a keyword count (KSIZ) or an item count (XCNT), is no longer changed by `RecordCopy` when your plugin lists the donor's first master at another place than the donor does. 0.9.0, 0.9.1, 0.10.0, 0.10.1 and 0.10.2 can have this bug. If you copied placed objects with snap links into a plugin with another master order, rebuild with 0.11.0.
- A record of a type that Mutagen has no class for (such as TACT) is refused with a message that says so. Before, the message blamed the FormKey.
- A record that Mutagen can't read stops `RecordCopy.Override` and `AsNew` with an `InvalidOperationException` that names the record, the donor, Mutagen's reason and what to do. Before, Mutagen's `RecordException` came through, and its message didn't name the record.
- `RecordCopy.Override` refuses every record listed as a navmesh (NAVM) by name, also under a cell or in a worldspace.
- `RecordCopy.AsNew` of a game setting refuses a new name whose first letter isn't the donor's. Before, the message was about something else.
- `PluginWriter.Write` with an empty output folder says so and names the plugin.
- A deleted record is written without the compressed flag, whatever `CompressNpcs` says: Mutagen can't read such a plugin back ([Mutagen issue 771](https://github.com/Mutagen-Modding/Mutagen/issues/771)). Copies made by `RecordCopy` keep the donor's bytes.
- `RecordCopy` is much faster on cells with many traversals.

## 0.10.2 (2026-12-22)

### Example

A made-up donor (`Donor.esm`) puts one object in a worldspace of a made-up master (`Base.esm`), and the builder copies only the worldspace:

```csharp
var donor = game.Open("Donor.esm");
RecordCopy.Override(mod, game, donorPath, [new CopyRecord(key, "WRLD", "MM_World")], [bm.ModKey, donor.ModKey]);
```

With 0.10.1 the build wrote the placed object too, although it wasn't listed. With 0.10.2 `Override` stops:

```
000801:Base.esm (MM_World) holds other records in Donor.esm, as a worldspace holds its cells; BuildKit can't copy it without them, so change it in the Creation Kit or xEdit
```

To update a builder, change the BuildKit package version to 0.10.2 and rebuild.

### Fixed

Where a line below speaks of a master at another place or of another master order, that includes the donor itself: a link to one of the donor's own records was wrong, too, when your plugin lists another master between the donor's masters and the donor (such as `Base.esm`, `Other.esm`, `Donor.esm` for a donor whose only master is `Base.esm`).

- `RecordCopy.Override` refuses a worldspace that holds records, whatever the donor. Before, a worldspace from an unlocalized donor brought all its cells and the records in them into your plugin, although you listed only the worldspace, and BuildKit didn't check them. When your plugin lists a master at another place than the donor does, some links in them, such as a placed object's Ship Arrival target (XSAD), kept the donor's number and pointed at the wrong record. Fields that Mutagen can't write, such as a placed person's GNAM, were left out. Neither gave a message. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug. If you copied such a worldspace with one of them, treat every cell and placed object that came along as suspect: the links when your plugin's masters are in another order than the donor's, and missing fields in any case. Rebuild with 0.10.2, which stops at that worldspace, and make your change to it in the Creation Kit or xEdit instead. A worldspace without records in it still copies.
- `RecordCopy` renumbers more links that Mutagen doesn't list, when your plugin lists a master at another place than the donor does: a placed person's XATR and XLMS, LCRT DATA, NPC_ FCPL and CS3K, RACE SNMV, LSCR NNAM and TNAM, OMOD NAM2 and NAM3, STDT SNAM and HNAM, STMP HNAM, TERM WTFM, WATR INAM, and the first parameter of the conditions GetIsUsedItemEquipType and IsLevelGreaterThanGameplayOption. Before, such a link kept the donor's number and pointed at the wrong record, with no message. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug (for STMP HNAM only 0.10.1, because the others stop at such a record). If you copied such a record with one of them into a plugin with another master order, rebuild with 0.10.2.
- `RecordCopy` renumbers the rest of the links that are a field of their own, by xEdit's definitions of every record type, when your plugin lists a master at another place than the donor does. These are: a line's TROI, the target (ALLA) of a scene's camera action, OSWP KNAM and VNAM, SPEL MDOB, TERM NTRM, MESG INAM, a destructible object's DMDS, the location (XLRL) of a placed trap or projectile, the snap data (SNTP, SNBH and DEFL) of the types where Mutagen has none, the planet content properties (UNAM, NAM5, NAM6 and NAM7) of every type (0.10.0 and 0.10.1 did PKIN, PCBN, PCCN and LVLP), and the links in the components of 84 record types whose components Mutagen doesn't read, such as PACK and PHZD. Before, such a link kept the donor's number and pointed at the wrong record, with no message. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug. Most of these fields are rare: in 36 plugins that were searched, only the planet content of worldspaces, star map backgrounds (SFBK) and placed objects, TROI, ALLA, DMDS, MESG INAM and three kinds of component data (keywords, a sound tag and a worldspace overlay) occur at all. If you copied a record with one of them into a plugin with another master order, rebuild with 0.10.2.
- `RecordCopy` renumbers the links that sit among other values, too, by the same definitions. Before, these kept the donor's number and pointed at the wrong record, with no message, when your plugin lists a master at another place than the donor does. Records that the game's own files have: the keyword of a condition that runs on a linked reference (CTDA; quests and packages), the traversals of a placed object (XTV2), a reference in an NPC's RDSA, an enchantment's base (ENIT), and a surface tree's second pattern swap (DAT2). Others are rare or not used there: an enchantment's worn restrictions, a projectile's PROD, a display case's second filter (DCSD), conditions of PMFT, SECH, TERM and WTHS records, and the lists and structures that Mutagen has on other record types only (the README names them), in the components of 84 record types too. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug. If you copied such a record with one of them into a plugin with another master order, rebuild with 0.10.2.
- `RecordCopy` stops at a field whose links it can't renumber, when a number of 800 (hexadecimal) or more in it would have to change: script data (VMAD) of CELL, GWED and LMSW, object templates (OBTS) of CONT and TERM, NVMI of NAVI, and STRD and VMRT in the components of the 84 types. Before, the copy went on with wrong links and no message; 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug. Where no number has to change, these records copy as before.
- A number in a component of a type whose components Mutagen doesn't read stays as it is, where Mutagen takes it for a link of the record (for example the count in a UniqueOverlayList_Component of an AACT, DFOB, FSTP or LCTN). Before, it could become another number.
- A parameter of a condition that uses aliases or package data, or calls GetGamePlayOptionCurrentValue, is renumbered also when it is a record of the donor's first master and your plugin lists that master at another place. This is the case that 0.10.1 left; 0.9.0, 0.9.1 and 0.10.0 have it too. A quest stage or another plain number in such a condition stays as it is.
- The numbers in a placed object's snap links (XSL1), such as the count, stay as they are when the donor's first master moves to another place. Before, a count of 1 could become 01000001. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug.
- `RecordCopy.Override` stops when you declare a field with a link that Mutagen doesn't list, such as a placed object's Ship Arrival target (XSAD), its bytes are the donor's, nothing else in the record changed, and your plugin stores the donor's link under another number. Before, BuildKit took it for the donor's link and changed the number, so a record of your own that you had set there under the same number became another record, with no message. 0.10.0 and 0.10.1 have this bug (0.10.0 for the fields it renumbers, such as a destructible object's DSDL). It is rare. The message says what to do in both cases.
- `RecordCopy.Override` refuses a donor that has the plugin being built as a master (a patch or add-on for your own plugin), as `AsNew` does. Such a donor links to your records by their released FormIDs, and this build's records may get theirs only in `IdLock.Apply`. Before, a link in a copy could end up at another of your records with no message: when you called `IdLock.Apply` after the copy, it moved a record, and the field with the link was declared; or when the builder uses no lock file and makes its records in another order. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug. A builder with such a donor now stops, also where its links came out right; make those records in your builder instead.
- `RecordCopy.Override` leaves a plain number in a copied quest, topic or cell alone when it equals the FormID of a link in one of the records under it, such as a quest's line. Before, the number was changed with that link, with no message, when your plugin lists the link's master at another place than the donor does. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug. It is rare: the number has to equal the donor's FormID of the linked record.
- `Effects.FixAll` (and so `PluginWriter.Write`) also fills a missing EFIF when you add or change an effect with a MUID of its own in a copied spell, enchantment or ingestible, and the build asks you to declare EFIF. Before, the effect was written without one, with no message, and such an effect never applies in the game. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 have this bug. Effects made with `Effects.New` always had it.
- `RecordCopy.Override` and `AsNew` add nothing to your plugin when they refuse a copy. Before, the records copied before the problem was found stayed in it, so a builder that caught the error and went on wrote them without the check against the donor. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 do this (0.9.0 and 0.9.1 have only `Override`).
- When a plugin you opened after the donor holds the record as a partial form with more than its EditorID, as SFBGS050.esm does with some companion quests, the message that stops the build says how to change the fields that plugin holds: name it as the donor. Before (0.10.1), it said that BuildKit can't copy the record from either.
- `RecordCopy.Override` from a localized donor refuses a record with a name that Mutagen can't read: FULL of a CLFM, COBJ or LCRT record, and a name or a hull code (HULL) in the components of the 84 record types whose components Mutagen doesn't read. Before, the copy kept the string ID, which shows as garbled text, with no message. 0.10.1, the first version that takes localized donors, has this bug. No plugin that was searched has such a name. A terminal's ATTX was refused already.
- `GameData.HeaderMasters` refuses a plugin that is cut off inside its first 24 bytes as damaged. Before, it could read such a file as a plugin with no masters. 0.9.0, 0.9.1, 0.10.0 and 0.10.1 do this.
- A builder can now stop where 0.10.1 went on: when one of these links points into a plugin that isn't one of your plugin's masters, the build asks you to name it in `WriteOptions.Masters`.
- A build that stops leaves the plugin and the string files of the last good build as they were. Before, `PluginWriter.Write` wrote over them first, so a build stopped by the gap check or by the check of copied records left the rejected plugin in the output folder; 0.9.0, 0.9.1, 0.10.0 and 0.10.1 do this. Now the plugin is written and checked in a temporary folder inside the output folder and moved into place at the end. When the build stops while it writes or checks the plugin, a line on standard error says that it wasn't written, and the gap check's messages say so too. To get a plugin that fails the gap check anyway, set `WriteOptions.FailOnGapErrors` to false. The written bytes don't change.
- `PluginWriter.Write` waits up to 2 seconds for a file that another program, such as a virus scanner, holds open. Before, a build could stop with "being used by another process" on the file it had just written (seen with 0.10.1). When the file stays open, the message names it and says what to do.
- Each build now makes new files instead of writing into the old ones, so a hard link to a built plugin keeps the old version. Copy the plugin instead, or make the link again. A plugin in the output folder that is itself a symbolic link becomes a normal file.

## 0.10.1 (2026-12-22)

### What's new

BuildKit can now change one field of a record of the game itself, and warns about text that may not fit on the screen.

- `RecordCopy.Override` takes a localized donor such as Starfield.esm, and copies a donor's own records when you name the donor in `masters`. The copy keeps every byte you didn't change, apart from its text, which is in English. README "Changing a record of the game itself".
- `PluginWriter.Write` checks the plugin's own Aid item descriptions and message boxes, and by default prints a warning for each that may be too long. New: `TextFit`, `TextFitMode`, and `WriteOptions.TextFit`, `AidDescriptionLimit`, `MessageBoxColumns` and `MessageBoxMaxRows`. The written bytes don't change.

### Changed

- A changed copy of a record that Mutagen writes differently from the donor on its own (a package's data inputs, a quest's next alias ID) now needs only your own change declared. A change inside the part Mutagen moved may still stop the build, which names what to declare.
- A changed copy keeps a field Mutagen can't write, such as an impact's NAM2 and NAM3 or an AVMD record's GNAM. Before, the build stopped.
- When a link that Mutagen doesn't list points at one of the donor's own records, the message that stops the build now names `WriteOptions.Masters` as a way to keep the link. Before, it named only ways to replace the link or copy its target.
- A builder that uses none of this gets the same bytes as with 0.10.0, apart from the links under Fixed.

### Example

```csharp
var plan = RecordCopy.Override(mod, game, Path.Combine(dataDir, "Starfield.esm"),
    [new CopyRecord(formKey, "MISC", editorId)], [ModKey.FromFileName("Starfield.esm")]);
mod.MiscItems.First(x => x.FormKey == formKey).Value = 25;
plan.Declare(formKey, "DATA");
PluginWriter.Write(mod, "out", game, new WriteOptions { TextFit = TextFitMode.Stop });
```

To update a builder, change the BuildKit package version to 0.10.1 and rebuild.

### Fixed

- `RecordCopy` now renumbers more links that Mutagen doesn't list, when your plugin lists a master at another place than the donor does. In placed objects and people: the Ship Arrival target (XSAD), snap links (XSL1), volume data (XVL2) and a placed person's GNAM, HNAM and JNAM. In other records: a legendary item's cost lists and disallowed keywords (FNAM, KNAM, JNAM and INAM), an NPC's race overrides (ONA2, such as its unarmed weapon) and package lists (OCOR, GWOR, RCLR, RPLD and RPLI), a race's NAM8, a package's keywords (KWDA), locations of type 16 (PLDT and PLVD), and the parameters of conditions that use aliases or call GetGamePlayOptionCurrentValue. Before, such a link kept the donor's number and pointed at the wrong record, with no message. 0.9.1 and 0.10.0 have this bug (0.9.0, the first version with `Override`, wasn't tested). If you copied such a record with one of them, rebuild with 0.10.1. A parameter of such a condition that is a record of the donor's first master isn't renumbered when your plugin lists that master at another place; 0.10.2 fixes this, and more links that 0.10.1 misses.
- Copying a snap template (STMP) without a BNAM field, as nearly all of the game's are, or a weather without NAM4 no longer stops the build with "Nullable object must have a value".

## 0.10.0 (2026-12-22)

### What's new

BuildKit can now copy another plugin's records into yours as new records of your own, each under your own EditorID and FormID, with the links between the copies following them.

- `RecordCopy.AsNew(mod, game, donorPath, records)` takes a list of `(CopyRecord, "NewEditorId")`. It copies the donor's own new records or its overrides: top-level records, and quests with the scenes, topics, dialogue branches and lines you list. It returns the same `CopyPlan` as `Override`.
- New: `CopyPlan.NewKey`, `CopiedRecord.DonorFormKey` and `CopiedRecord.IsNew`.
- `IdLock.Apply` keeps the copies' FormIDs from build to build. There is no second map file.
- `Override` gives the same bytes and prints the same line as before, apart from the first five changes below.
- Scripts, meshes, sounds and voice files aren't copied. README "Copies as new records" says what else is refused.

### Changed

- `RecordCopy.Override` copies a quest without its dialogue branches (DLBR), as it does without its scenes and topics, and takes a branch you list under its quest. Before, a copied quest brought all its branches along, and a listed branch was refused.
- `RecordCopy.Override` renumbers the links Mutagen doesn't list (in reflection data and a few fields; README "Copying records" names them all) when your plugin lists a master at another place than the donor does. Before, such a link silently pointed at another plugin's record. The build stops when such a link points at a plugin that isn't one of your plugin's masters. A number in reflection data that equals a link's FormID is left alone.
- `RecordCopy.Override` and `IdLock.Apply` also handle an armor addon's bone modifiers (BNAM), which Mutagen leaves out when it lists or changes links. Before, an armor addon could point at the wrong record after `IdLock` moved one of your own bone modifiers, or when your plugin lists the modifier's master at another place than the donor does.
- `Effects.FixAll` (and so `PluginWriter.Write`) also fills a missing MUID when you add or change an effect in a copied spell, enchantment or ingestible, and the build asks you to declare MUID. Before, the added effect was written without one, and such an effect never applies in the game.
- When a changed copy would lose a subrecord, the build's message now names it and says that Mutagen may be unable to write it (an impact's NAM2 and NAM3, an AVMD record's GNAM). If you declare it, the build prints a note.
- `Quests.Fragments` refuses a quest copied with `RecordCopy.AsNew` that still has its donor's stage fragments, or whose fragment script would get the donor's script name.
- `Quests.Scene` gives a new scene the number after the quest's highest scene number. Before, it used the number of scenes, which is the same unless scenes are missing.
- `Quests.Scene` refuses an end stage above 32767 before it adds any record. Before, it threw `OverflowException` after adding some.
- On a localized plugin, the empty row description (VOVS) of an on/off or number Gameplay Option is string ID 0, as in Bethesda's own plugins. A builder of a localized plugin with such an option gets new bytes, because later string IDs move down. All other builders get the same bytes as with 0.9.1.

### Example

```csharp
var plan = RecordCopy.AsNew(mod, game, donorPath,
    [(new CopyRecord(countKey, "GLOB", "DonorCount"), "MM_Count")]);
IdLock.Apply(mod, "ids.lock.json");
var mine = plan.NewKey("MM_Count");      // the copy's FormKey in your plugin
```

To update a builder, change the BuildKit package version to 0.10.0 and rebuild.

## 0.9.1 (2026-12-21)

### What's new

This is a fix release for plugins with a very large list in their header. The docs also say what to do when you add a line under a copied dialogue topic.

- `GameData.HeaderMasters`, and what reads a plugin's masters through it, now reads a header that holds an XXXX large field (a list too long for the normal field size).
- README "Copying records" and AGENTS.md task 10: a copied topic keeps the donor's line list. A builder that adds its own line under a copied topic adds it to `TopicInfoList` and declares `TIFL` and `TIFC`, and leaves a topic that has no list without one. The library code for copies is unchanged.

### Example

0.9.0 refused some plugins whose header holds an XXXX field, depending on the bytes in the large list:

```csharp
var masters = GameData.HeaderMasters(@"D:\Plugins\BigHeader.esm");
// 0.9.0, for some plugins: InvalidDataException, "... is damaged: its header can't be read (...)"
// 0.9.1: the plugin's masters, in order
```

To update a builder, change the BuildKit package version to 0.9.1 and rebuild.

### Fixes

- XXXX header fix: a plugin with a very large header list could be wrongly called damaged, and a master listed after that list was left out.
- A header field that runs past the header is now refused as damaged, where 0.9.0 could read on into the records.

## 0.9.0 (2026-12-18)

### What's new

BuildKit can now copy records from another plugin into yours byte for byte, in their groups, and prove that only the fields you declared changed. This is for a fix that has to carry another plugin's records, such as a quest with its scenes, which Mutagen 0.55.0 can't copy as an override because it drops the quest's scenes and topics.

- `RecordCopy.Override(mod, game, donorPath, records)` copies each listed `CopyRecord` as an override in its group: a quest with only the listed scenes and topics, a topic with only its listed lines, an interior cell with only its listed placed objects, each under its parent in the donor's order. It returns the mod's `CopyPlan`; `plan.Declare(formKey, "FLTV")` names a subrecord you change on purpose.
- `PluginWriter.Write` takes each copy from the donor's stored bytes (FormIDs renumbered when your plugin lists the masters in another order, light and medium masters included), checks every copy against the donor, and stops the build naming the record and subrecord for any change you didn't declare. It prints one `BuildKit: copied N records from ...` line. A copy you didn't change comes from the donor's bytes alone, even where Mutagen would write it differently (13 of 188 real copies in a test with a large donor).
- `RawPlugin` and `RawRecord` read a plugin's stored records (compressed ones included) and splice records back with every group size recomputed. Reading and writing a plugin unchanged gives the same bytes.
- Copies work only between unlocalized plugins: `Override` refuses a localized donor or a localized plugin of yours, since the copied text would be string IDs into the other plugin's `.strings` files.
- A builder that copies no records builds the same plugin as with 0.8.2. `FixEffects` and `FixDialogSubtypes` leave copied records alone.
- `RawPlugin` and `RawRecord` are new public type names. A builder that already has types of those names and imports both `BuildKit` and its own namespace gets an ambiguity error (CS0104) on upgrading; add a line such as `using RawRecord = Your.Namespace.RawRecord;` after `using BuildKit;`.

### Example

The README's "Copying records" has a full program. Its copy prints:

```
BuildKit: copied 2 records from Donor.esm: 1 kept as the donor's stored bytes, 1 rebuilt from its subrecords (1 with declared changes, 0 with FormIDs renumbered for MyFix.esm's master order)
```

To update a builder, change the BuildKit package version to 0.9.0 and rebuild.

### Fixes

- `MutagenNames.Describe("Mutagen.Bethesda.Starfield.Scene")` now accepts a type's full name as an IDE shows it, not only `Scene`.
- `MutagenNames.Describe(typeof(Scene))` now reads a record class as its getter, as `Describe("Scene")` always did, instead of describing the class.

## 0.8.2 (2026-12-17)

### What's new

This is a fix release for the quest helpers. `Quests.Fragments` now takes your plugin, `Quests.Fragments(mod, quest)`, and refuses a quest that comes from a master. Before, it accepted an override of a vanilla quest without a word, and the vanilla quest's own stage scripts stopped running in game.

- `Quests.Fragments(mod, quest)` replaces `Quests.Fragments(quest)`. The old call no longer compiles, and the compiler's message names the new one.
- `Quests.Scene` checks the scene's EditorID, and the `<scene>_LineNN` and `<scene>_LineNN_Info` names it gives each line's topic and response, against every EditorID in the plugin, ignoring case. Before, it checked only the scene name, within one quest and by exact case.

### Example

On an override of a vanilla quest, `Fragments` now stops the build:

```csharp
var quest = mod.Quests.GetOrAddAsOverride(game.Get<IQuestGetter>("SomeVanillaQuest"));
Quests.Fragments(mod, quest);
// ArgumentException: Quests.Fragments links stages only on quests this plugin makes; SomeVanillaQuest comes from
// Starfield.esm, and its fragments would replace that quest's own stage fragments and fragment script. Write your
// stage code in your own quest or your own script. (Parameter 'quest')
```

To update a builder, change the BuildKit package version to 0.8.2, change each `Quests.Fragments(q)` to `Quests.Fragments(mod, q)`, and rebuild. A builder that only uses its own quests builds the same plugin as with 0.8.1.

### Fixes

- `Quests.Fragments` on an override of a master's quest replaced that quest's stage fragments with yours and gave its script the master's own fragment script name, so your `.pex` replaced the vanilla script and the vanilla stages did nothing in game. It is now refused with a message that names the master and the fix.
- `Quests.Scene` accepted a scene name already used by a scene of another quest, or used in another case, and never checked its topic and response names. `IdLock` caught these later; `Scene` now refuses them at once. The matching README known limit is gone.

## 0.8.1 (2026-12-17)

### What's new

The header record count of every plugin a BuildKit builder writes changes: it is now the number of records plus groups after the header, as xEdit writes it (`WriteOptions.XEditRecordCount`, on by default). Mutagen 0.55.0 wrote a count that was 1 too high for each quest with no dialogue, because it counts that quest's empty child group, which it never writes. The game ignores the count; xEdit's Check for Errors and `sf-mod-check clean` look at it. A plugin built with 0.8.0 and one built with 0.8.1 from the same builder differ only in those four bytes of the header (a plugin with no such quest is byte for byte the same). Set `XEditRecordCount = false` to keep Mutagen's count. BuildKit prints a `BuildKit: header record count set to ...` line when the count changes.

- New `MutagenNames.Describe` prints Mutagen's own field and enum names for a record layout as text, so a builder that copies a vanilla layout needs no one-off probe: `Describe<ISceneGetter>()`, `Describe(typeof(...))` or `Describe("Scene.Flag")`, with a depth from 1 to 10 (default 3). It opens no game file.
- The CI actions are pinned by commit and the test packages are updated (Microsoft.NET.Test.Sdk 18.13.0, xunit 2.9.3, xunit.runner 4.0.2). Nothing changes for a builder.
- README and AGENTS.md now name the .NET 10 SDK, with no "or later".

### Example

```csharp
Console.Write(MutagenNames.Describe<ISceneGetter>());   // Phases: IReadOnlyList<IScenePhaseGetter> and the rest
Console.Write(MutagenNames.Describe("Scene.Flag"));     // the Scene.Flag values, in hex
```

To update a builder, change the BuildKit package version to 0.8.1 and rebuild. Expect the header record count to differ in a byte compare with a 0.8.0 build.

### Fixes

- The header record count matches what xEdit writes (see above); before, a plugin with a quest that had no dialogue had a count too high by one for each such quest.
- The gap-check prerelease, `GameplayOptions.Number` parameter name and invariant-culture, README `Group` and `GapCheck` doc-comment fixes that the 0.8.0 notes list were already in 0.8.0; none of them is open.

## 0.8.0 (2026-12-14)

### What's new

BuildKit moves to Mutagen 0.55.0, which targets .NET 10 and .NET 11 only, so BuildKit now targets .NET 10 (`net10.0`); Mutagen dropped .NET 9. To update a builder, install the .NET 10 SDK, set `<TargetFramework>net10.0</TargetFramework>` in its project, and update the BuildKit package to 0.8.0, which brings Mutagen.Bethesda.Starfield 0.55.0 with it (remove any other Mutagen version the project names).

- Mutagen 0.55.0 started leaving a quest's dialogue conditions (its own CTDA list) out of `GetOrAddAsOverride`, which Mutagen 0.54.4 copied. BuildKit turns them back on as soon as any BuildKit type is used (`OverrideMasks.KeepQuestDialogConditions`), so an override of a vanilla quest keeps them, even when the builder made another quest override before its first BuildKit call. Scenes and dialogue branches stay out of quest overrides, and responses out of topic overrides, as Mutagen 0.55.0 intends.
- Because a quest override no longer holds its master's scenes, `Quests.Scene` now refuses a quest from a master and adds scenes only to quests your plugin makes. On an override, the new scene's number could clash with one of the master's scenes.
- Plugins come out the same as with 0.7.0 on Mutagen 0.54.4: Visit the Scaled Citadel rebuilt byte for byte the same. Of 136 of our plugins read and written back by both versions (10 more need other authors' masters that weren't installed), 128 came out the same and 8 differ only in the header's record count (Mutagen #724).

### Example

A builder's project file before and after the update:

```xml
<TargetFramework>net9.0</TargetFramework>                                       <!-- before -->
<PackageReference Include="Taosecurity.Starfield.BuildKit" Version="0.7.0" />

<TargetFramework>net10.0</TargetFramework>                                      <!-- after -->
<PackageReference Include="Taosecurity.Starfield.BuildKit" Version="0.8.0" />
```

An override of a vanilla quest now keeps its dialogue conditions with no extra call:

```csharp
var quest = mod.Quests.GetOrAddAsOverride(game.Get<IQuestGetter>("MyVanillaQuest"));
// quest.DialogConditions has the vanilla quest's conditions, as with Mutagen 0.54.4.
```

### Fixes

- The gap check reads a prerelease sf-mod-check version (such as `0.31.0-rc1`) as its base version, so the warning for an sf-mod-check older than 0.30.0 also covers prereleases. Before, a prerelease gave no version and no warning.
- `GameplayOptions.Number` names the parameter (`min`, `max`, `step` or `defaultValue`) when it refuses a value that is not a whole number, and the "Actual value" part of its range errors uses the invariant culture like the rest of the message.
- The README says that a `Group` call in the Number example takes the place of the quick start's, and that C# rounds a whole number beyond 16,777,216 to a float before `Number` checks it. The `PluginWriter.GapCheck` doc comment now says correctly what Write does for an old sf-mod-check.

## 0.7.0 (2026-12-08)

### What's new

BuildKit can now make multi-choice and number options for Settings > Gameplay Options, in the shapes Bethesda and the Creation Kit use. The Mutagen version is the same (0.54.4).

- `GameplayOptions.Choice` makes a multi-choice option: a slider from 0 to n-1 with one value row per choice. Papyrus reads the chosen index.
- `GameplayOptions.Number` makes a numeric slider of whole numbers with one value row per step. Papyrus reads the number itself. Fractional steps such as 0.5 are refused in this release, because in a float they leave rounding errors in the rows and labels.
- `GameplayOptions.DefaultNote(string)` gives the "Default value of this option." line for a label, `GameplayOptions.MaxNumberRows` (256) is the most rows `Number` writes, and `GameplayOptions.MaxNumberValue` (16,777,216; up to it a float holds every whole number exactly) is the largest value it takes, either way from 0.
- Both new options refuse bad input before they add anything to the plugin, including a null or blank EditorID and, for `Choice`, two choices with the same label (ignoring case and surrounding spaces).
- The gap check now warns when the sf-mod-check it runs is older than 0.30.0. Those versions give a false ONAM ERROR for a plugin with light or medium masters. The warning is a `gap check: WARNING:` line on standard error that names the version and how to update it, and `PluginWriter.MinGapCheckVersion` holds 0.30.0. The build is not stopped by the warning itself, but when that gap check finds an ERROR and stops the build, the error message also says the sf-mod-check is too old and to update it first.

### Example

```csharp
var reaction = GameplayOptions.Choice(mod, "MM_Option_EnemyReaction", "Enemy Reaction",
    "How often enemies react when you get close.",
    [("OFF", "Enemies never react."), ("SOMETIMES", "Enemies react some of the time."), ("ALWAYS", "Enemies always react.")],
    defaultIndex: 1);
```

The option shows OFF, SOMETIMES and ALWAYS on its slider, starts on SOMETIMES, and Papyrus reads 0, 1 or 2. With an sf-mod-check older than 0.30.0, the build also prints:

    gap check: WARNING: sf-mod-check 0.29.0 is older than 0.30.0. Before 0.30.0 its gap check gives a false ONAM ERROR for a plugin with light or medium masters. Update it with `dotnet tool update -g sf-mod-check`, or get 0.30.0 or later from github.com/taosecurity/sf-mod-check/releases.

### Fixes

- `GameplayOptions.Bool` refuses a null description with an `ArgumentNullException` naming `description`, as `Choice` and `Number` do. On a localized plugin, 0.6.3 wrote an option with an empty description instead, and on a plain plugin it gave an `ArgumentException` that blamed the `text:` function.

### Unchanged

On/off options are otherwise untouched, so a plugin that uses only `Bool`, `Debug` and `Group` rebuilds byte for byte the same as with 0.6.3. This was checked with light, medium, full and localized plugins built with both versions, including a localized one with its own `text:` function.

### Docs and tests

- The README has a Papyrus example for reading a choice (`GetValue() as Int`), the gap check section says to use sf-mod-check 0.30.0 or later, and the sample output at the top is from a 0.7.0 run with sf-mod-check 0.30.0. Two long paragraphs are split.
- The tests write the right-to-left override character as a `\u202E` escape instead of the invisible character itself, and three nullable warnings in the quest tests are fixed. The NuGet package's README no longer holds the stray right-to-left override character that 0.6.3's had.

### Testing

`GameplayOptions.Choice` has been checked in game: a mod's three-choice option was shown in Settings > Gameplay Options and read by its Papyrus script on 2026-12-08. `GameplayOptions.Number` has not been checked in game yet. It matches a Creation Kit number option byte for byte, and the tests cover its rows, but no plugin using it has been played.

## 0.6.3 (2026-12-01)

### What's new

This release fixes bugs found in review and makes several mistakes stop with a message that names the cause. The API names and signatures are the same, so a builder that compiled against 0.6.2 compiles against 0.6.3. Two behaviors changed. First, `new GameData(dataDir, extraDirs)` now throws `DirectoryNotFoundException` for an extra folder that doesn't exist, where 0.6.2 skipped it quietly, and an entry that is null, empty or only spaces now throws `ArgumentException`. If you pass an optional folder, pass it only when it exists (for example `extraDirs.Where(Directory.Exists)`, which also leaves out blank entries). Second, a plugin that `Open` or `TryOpen` can't read now throws `InvalidDataException` naming the file, where 0.6.2 let Mutagen's own exception through (for example its malformed-data exception, or the one for a plugin flagged both light and medium). Mutagen's exception is the `InnerException`. A builder that catches Mutagen's exceptions around `Open` or `TryOpen` to skip a damaged plugin should also catch `InvalidDataException` there. Keep catching Mutagen's exceptions where records are read: Mutagen reads a plugin's records only when they are used, so damage inside a record still raises Mutagen's own exception later (for example from `EditorIds`, `LinkCache` or a record lookup).

- `IdLock` now removes the original of a moved `WeaponModification` (and any other record that shares its group with a subtype). Before, the original stayed beside its copy, so two records shared an ID.
- The gap check now gets every extra masters folder, so a build with masters in two extra folders no longer throws after the plugin is written.
- `FixSubtypeNames` leaves a Subtype that Mutagen doesn't name blank and counts it unmatched, instead of writing a bare number.
- A missing extra folder now throws with its name. `Open` names a master whose own master is missing, and the folders it searched.
- `QuestFragments.Apply` checks that the objective and the next stage named by `ShowObjective`, `CompleteObjective` and `SetStage` exist. A `text:` function that returns null for an option or group name now throws.
- A damaged lock file or plugin now gives a message that names the file. A plugin whose header is cut short now throws `InvalidDataException` from `GameData.HeaderMasters` and `Open`, where 0.6.2 let an `EndOfStreamException` through; `InvalidDataException` is not an `IOException`, so a builder that skips unreadable plugins should catch both. A lock file whose keys differ only in case (a hand-merged file) is refused with both keys named, instead of being merged quietly, and a lock value that isn't a hex number is refused with its EditorID and value named. Names read from a plugin or a lock file are printed with control and format characters escaped.
- A `text:` function that returns null for a name no longer leaves a half-made option or group in the plugin.
- The README now says to run `IdLock.Apply` before `Quests.Fragments`, explains how `sf-mod-build` compiles a quest's fragment script and the order in which the gap check searches for masters, and has a "Known limits" section. AGENTS.md shows both forms of the default-value line with its font tag.
- The tests now include the shared test sets for out paths, damaged inputs, damaged plugins and paths and programs.

### Example

A quest `MM_Errand` whose fragment sets stage 20, which the quest doesn't have, used to write a broken quest without a message. It now stops:

      InvalidOperationException: MM_Errand has no stage 20 (set by the fragment of stage 10): add it with Quests.Stage first.

A lock file that holds `null` now stops with `ids.lock.json is not a valid ID lock file (a JSON object of EditorID to hex ID): ...`.

## 0.6.2 (2026-11-27)

### What's new

This release fixes one mismatch, rewords one sentence and has one change that matters to builders who translate their text. The last line of an on/off option's description now says DISABLE or ENABLE, the two values the game shows for the option, instead of OFF or ON. Before this, the option screen listed ENABLE and DISABLE while the description said "OFF: Default value of this option.", which did not match. The two value rows the Creation Kit writes are unchanged. The debug option's sentence "Turn it on when reporting a problem." now reads "Set it to ENABLE when reporting a problem."

The API names and signatures are the same. One behavior changed, and it matters if you pass a `text:` function to `GameplayOptions.Bool` or `GameplayOptions.Debug` (for example a translator that looks strings up by their English text). The function is now given the description alone. The fixed default-value line is added after it, in every language the function returns, so the function never sees that line. The line is always English, like the DISABLE and ENABLE value rows. BuildKit adds it to a copy, so the object your function returns is never changed (a translator that caches its results is safe), and a function that returns null for an option's description now gets a clear ArgumentException. Before 0.6.2 the function was given the description plus the OFF or ON line, so a translator keyed on that whole text must now be keyed on the description alone.

A mod rebuilt with 0.6.2 also differs from its 0.6.1 build in these description lines and, for a debug option, in the reworded sentence (and in the string tables of a localized plugin), so do not take that difference for a regression.

### Example

A debug option that is off by default, built with `GameplayOptions.Debug(mod, "OPT_Option_Debug", "Options' log lines on screen")`, now ends its description like this (the colored word is shown here in a font tag):

      Shows Options' log lines on screen. ... PC only: Xbox and PlayStation can't show debug lines.

      <font color="#EDEDED">DISABLE</font>: Default value of this option.

An option that is on by default ends with `ENABLE</font>: Default value of this option.` The unit tests check both endings.

### Changes

- `GameplayOptions.DefaultNote` writes DISABLE or ENABLE (was OFF or ON), matching the value rows `BoolRows` writes. Rebuild a mod with 0.6.2 to get the new line.
- The `text:` function of `Bool` and `Debug` is given the description without the default-value line, which is appended afterward, in English, to a copy of the text in every language it holds. A null description from the function throws an ArgumentException.
- The debug option says "Set it to ENABLE when reporting a problem." (was "Turn it on").

## 0.6.1 (2026-11-25)

### What's new

Two fixes, no change to the API. The README's "More examples" section is back: the 0.6.0 README rewrite dropped it by mistake. It holds three worked examples, "An add-on for another author's mod", "A magic effect and a spell" and "A script on the player alias of a quest", under the same headings as before, so old links to them work again. The message printed when `sf-mod-check` is not found (and the README and AGENTS.md) now says `dotnet tool install -g sf-mod-check`, with the releases page as the second way.

### Example

The three restored examples were built as they stand in the README against the Steam copy of Starfield.esm, with a made-up `AuthorsMod.esm` standing in for the other author's plugin. Each wrote its plugin without an error. The effect example printed:

      BuildKit: EFIF/MUID filled on 1 effect entries

and the add-on example printed `ID lock: 2 records, 2 new, 0 moved back to their locked IDs (ids.lock.json)`. All three plugins passed `sf-mod-check gap` with 0 errors and 0 warnings. The player-alias example changed in one way: it now takes the next free alias ID from `Quests.NextAliasId` and keeps any script data the quest already has, so it works next to the 0.6.0 `Quests` helpers (aliases and fragments made with them are kept).

### Changes

- README: "More examples" restored (three examples, checked against 0.6.0). The player-alias example uses `Quests.NextAliasId` and keeps the quest's existing script data.
- The sf-mod-check install hint (README, AGENTS.md and the `InstallHint` message) names `dotnet tool install -g sf-mod-check`.

## 0.6.0 (2026-11-25)

### What's new

Quest helpers: a builder can now make a working quest without raw record work. `Quests.Basic`, `Quests.Stage`, `Quests.Objective`, four alias helpers, `Quests.Scene` and `Quests.Fragments` write stages, objectives, aliases, a simple two-actor scene and the stage fragment script with the field order and fixed values the Creation Kit writes on vanilla quests. Existing builders keep working unchanged.

### Example

A made-up quest with three stages, one objective, all four kinds of alias, a three-line scene and its fragment script (the README's "Quests" example, with its own keyword, location, item and placed box) was written against the Steam copy of Starfield.esm. Its compiled fragment script sat beside the plugin. The build printed:

      BuildKit: Bethesda fields filled: 0 message back-out index, 0 form list add-to-list, 0 model light layer, 1 keyword, 0 story-manager quest node
      BuildKit: form version 582 set on 5 own records left at Mutagen's 576
      BuildKit: header interior cell count (INCC) set to 1 (was unset)
      BuildKit: own records written in Bethesda's FE FormID form (light plugin)
      gap check: running D:\Tools\sf-mod-check\sf-mod-check.exe gap
      gap check: BKQuestE2E.esm: 13 own records, 0 overrides, 0 compared with their master's copy
      gap check:   0 error(s), 0 warning(s)
      gap check: RESULT: OK (0 errors, 0 warnings)

and `sf-mod-check check` on the plugin then printed `RESULT: OK, 0 errors, 0 warnings (BKQuestE2E.esm: 13 records, 15 links)`.

### Changes

- `Quests.Basic(mod, editorId, name, priority, startGameEnabled, runOnce)` makes a quest with its name and its flags and priority (DNAM; RunOnce by default, as on vanilla quests).
- `Quests.Stage(mod, quest, index, log, startUp, end, note)` adds a stage with exactly one log entry, as the Creation Kit writes it: the player's log text, an editor-only note, a start-up flag and `StageEnd.CompleteQuest` or `FailQuest`. Stages stay sorted by index.
- `Quests.Objective(mod, quest, index, displayText, targets)` adds an objective with one quest marker target per alias (or alias ID).
- `Quests.ForcedAlias`, `FindAlias` (by keyword, with actors-only and closest), `CreatedAlias` (at or inside another alias) and `LocationAlias` add aliases with the Creation Kit's numbering; `optional: true` lets the quest start when the alias can't be filled. `Quests.NextAliasId` gives the next free ID.
- `Quests.Scene(mod, quest, editorId, first, second, lines, endStage, beginOnQuestStart)` with `SceneLine(Actor, Text)` makes a two-actor scene: one phase, one dialogue action and one scene topic with one response per line, and the stage to set when it ends. The topics and responses get the EditorIDs `<scene>_Line01` and `<scene>_Line01_Info` and so on, so `IdLock` can lock them.
- `Quests.Fragments(quest)` collects the stage links (`ShowObjective`, `CompleteObjective`, `SetStage`, `CompleteQuest` or any Papyrus `Line`). `Apply()` writes the fragment entries into the quest, and `Source()` returns the fragment script (`ScriptName`, `SourcePath`) for the builder to compile with its own scripts.
- The helpers throw on mistakes they can see (a repeated stage, objective, alias or scene, an alias from another quest, a missing end stage or fragment stage, an EditorID that can't name a script), with a message that names the fix.
- A blank or whitespace `WriteOptions.GapCheckExe` now counts as not set, so the gap check falls back to `BUILDKIT_SFMODCHECK` and then PATH, as a blank variable already did. Before, it threw.
- `IdLock.Apply` can now move records that live inside another record or in a cell block (a quest's scene topics, responses and scenes, cells and their placed references, our own references in an override of a vanilla cell, a worldspace's top cell) back to their locked FormIDs. Before, a later build that shifted their IDs (for example by adding a record ahead of them) stopped with "Unknown major record type".
- `Quests.NextAliasId` and the alias helpers count the IDs inside a collection alias added by hand, instead of throwing.
- 24 new tests (112 in all) compare the helpers' raw output with the vanilla layouts by bytes and check that a quest with a scene, and a cell with a reference, keep their FormIDs through `IdLock`.

### Not yet

- No quest built with the helpers has been played in game yet. Scenes have no voice or lip files, and use only dialogue actions.
- Collection aliases, quest-type and other optional quest fields, and scene package actions are not covered.

## 0.5.0 (2026-11-23)

### What's new

The gap check now runs `sf-mod-check gap`, from the public sf-mod-check tool (0.15.0 or later), instead of the private `mutagen-gap-check.py` script. It is never skipped silently: when sf-mod-check can't be found, BuildKit prints one line that names the fix. The "Show Debug Messages (PC only)" option and every other on/off option now carry the two value rows the Creation Kit writes.

Plugins with a Gameplay Options on/off option are 81 bytes larger when built again with 0.5.0 (the eight added fields). A localized plugin's string IDs after the option's text shift too.

### Example

This is the output of the README's builder, run with BuildKit 0.5.0 and sf-mod-check 0.15.0 installed as a .NET global tool (so it is on the PATH) against the Steam copy of Starfield.esm. It wrote an 883-byte `out\MyMod.esm`:

    > dotnet run
    ID lock: 4 records, 4 new, 0 moved back to their locked IDs (ids.lock.json)
      BuildKit: Bethesda fields filled: 0 message back-out index, 0 form list add-to-list, 0 model light layer, 1 keyword, 0 story-manager quest node
      BuildKit: form version 582 set on 1 own records left at Mutagen's 576
      BuildKit: header interior cell count (INCC) set to 0 (was unset)
      BuildKit: own records written in Bethesda's FE FormID form (light plugin)
      gap check: running C:\Users\Me\.dotnet\tools\sf-mod-check.exe gap
      gap check: MyMod.esm: 4 own records, 0 overrides, 0 compared with their master's copy
      gap check:   0 error(s), 0 warning(s)
      gap check: RESULT: OK (0 errors, 0 warnings)
      gap check: sf-mod-check 0.15.0 by Richard Bejtlich - GPL-3.0 - https://github.com/taosecurity/sf-mod-check

Without sf-mod-check, the same build prints this instead of the five `gap check:` lines, and still writes the plugin:

      gap check: NOT RUN (sf-mod-check was not found). Get it from github.com/taosecurity/sf-mod-check/releases (unzip the exe and put its folder on PATH, or install the .nupkg as a .NET global tool), or set BUILDKIT_SFMODCHECK or WriteOptions.GapCheckExe to its path.

### Changes

- The gap check looks for sf-mod-check in `WriteOptions.GapCheckExe`, then the `BUILDKIT_SFMODCHECK` environment variable, then PATH (on Windows, only `sf-mod-check.exe` is found on PATH). A path named by the option or the variable must be a full path to an existing program, or the build throws naming the fix. `PluginWriter.GapCheck` called directly reads the variable and PATH the same way, and `PluginWriter.ResolveSfModCheck` is the public form of that lookup. It passes the Data folder as `--data` and `GapCheckMastersDir` as `--masters-dir`, and any nonzero exit throws when `FailOnGapErrors` is on. Eight new tests cover it, most with a stub exe.
- Breaking for builders that used the old gap check: `WriteOptions.GapCheckScript`, `PluginWriter.GapCheckScriptName` and `PluginWriter.FindPython` are gone. Use `GapCheckExe` instead of `GapCheckScript`. The fourth argument of `PluginWriter.GapCheck` is now `exe`, the sf-mod-check program, instead of `script`; a `.py` path there or in `GapCheckExe` throws an error that says so. The gap check no longer looks in `BUILDKIT_TOOLS` for a Python script or for Python itself, and BuildKit no longer runs Python. `PluginWriter.TryFindTool` and `FindTool` still use `BUILDKIT_TOOLS` for a builder's own helper files.
- When the gap check exits 1 the error says it found errors; any other nonzero exit says it could not check (a missing master, or an sf-mod-check older than 0.15.0).
- `GameplayOptions.Bool` and `GameplayOptions.Debug` write the two value rows (`VOVS`, `VORV`, `RESN`, `VORN`: DISABLE at 0, ENABLE at 1) that the Creation Kit writes on every on/off option, and no `GPOD` (the Creation Kit writes that only on sliders; all of Bethesda's own options are sliders). A byte compare against a Creation Kit-made option from another author shows the same eight fields. These fixed values never go through a builder's `text:` function. Three new tests check the written fields.

### Not yet

- The new rows haven't been looked at in game on a rebuilt mod; the menu should still show the switch and its text.

### Download

`dotnet add package Taosecurity.Starfield.BuildKit --version 0.5.0`

## 0.4.2 (2026-11-20)

### What's new

`Localized.For` is now public, so a builder can give its own records the same kind of text that `Messages` and `GameplayOptions` write: all nine languages on a localized plugin and plain text on any other, or the builder's own `text:` function when it passes one.

Plugins built with 0.4.1 are unchanged when they're built again with 0.4.2.

### Example

This is the output of the README's `Localized.For` lines, run once on a plain plugin and once on a localized one, with each name's language count:

    > dotnet run
    localized=False: 1 Shiny, 1 LASER
    localized=True: 9 Shiny, 1 LASER

### Changes

- `Localized.For(mod, s, text:)` is public, and its `text:` argument is optional. It takes any `IStarfieldModGetter`, so a builder that holds a plugin through that interface can call it too. A test covers plain text on a normal plugin, nine languages on a localized one, and a builder's own function on both.
- The optional gap check (`mutagen-gap-check.py`, which `PluginWriter` runs when it can find it) now finds a master whatever its capitalization. The exact spelling is still tried first in every folder, so an exact match in the Data folder wins over a differently spelled copy in the masters folder. It has its own tests.
- String tables inside a BA2 archive were listed under "Not yet" in 0.4.1. A new test shows they were never a problem: Mutagen matches the archive's name and the table names inside it without regard to capitalization, so a localized plugin spelled differently on disk keeps its text from its archive. The test passes on Windows and on Linux. The proof for any capitalization comes from the Linux run, because Windows finds files whatever their capitalization anyway.

### Not yet

- On Linux outside Proton, Mutagen 0.54.4 can't read string tables from BA2 archives unless the `LocalAppData` environment variable is set, because it looks for the game's Plugins.txt there to order the archives. This affects any localized plugin whose text is in an archive, Starfield.esm included. Setting `LocalAppData` to any folder works around it.

### Download

`dotnet add package Taosecurity.Starfield.BuildKit --version 0.4.2`

## 0.4.1 (2026-11-20)

### What's new

This is a fix for Linux and Proton. `GameData` now finds a plugin whatever its capitalization, so a builder works on a case-sensitive file system even when a load order or a master list spells a plugin differently from the file (for example `Starfield.esm` against `starfield.ESM`).

Windows behaves exactly as before, and plugins built with 0.4.0 are unchanged.

### Example

This is a light plugin built with 0.4.1 against the Steam copy of Starfield.esm (the builder is in the README's Example):

    > dotnet run
    ID lock: 4 records, 4 new, 0 moved back to their locked IDs (ids.lock.json)
      BuildKit: Bethesda fields filled: 0 message back-out index, 0 form list add-to-list, 0 model light layer, 1 keyword, 0 story-manager quest node
      BuildKit: form version 582 set on 1 own records left at Mutagen's 576
      BuildKit: header interior cell count (INCC) set to 0 (was unset)
      BuildKit: own records written in Bethesda's FE FormID form (light plugin)
      gap check: skipped (mutagen-gap-check.py not found; set BUILDKIT_TOOLS or WriteOptions.GapCheckScript)

### Fixes

- `GameData.Locate` (and so `Open` and `TryOpen`) finds a plugin in any spelling. The exact spelling is still tried first, in every folder, so an exact match in the Data folder wins over a differently spelled copy in an extra folder.
- Each folder is listed once, sorted, and listed again when its modification time changes. A plugin written a moment ago is still found, and a long-unchanged Data folder isn't listed again for every missing optional plugin.
- A plugin found under another spelling keeps the requested name as its ModKey, so master lists in built plugins don't depend on how the disk spells the file.
- Its loose string tables (in a `Strings` folder of any spelling) are copied under the requested name into a temporary folder, deleted on `Dispose`, so a localized plugin keeps its text. The same happens for an exactly spelled plugin whose `Strings` folder is spelled differently.
- A new read-only `GameData.Warnings` list collects warnings: when the file used differs only in case from other files in its folder and none is spelled exactly as requested, the first in sorted order is used and a warning is added there (and written once to standard error).
- A damaged plugin that makes `TryOpen` throw gives the same error on a second try, not "is its own master".

### Not yet

- The optional gap check (`mutagen-gap-check.py`, run by `PluginWriter`) still looks masters up by their exact names.
- String tables inside a BA2 archive of a differently spelled plugin are looked for under the requested name.

### Download

`dotnet add package Taosecurity.Starfield.BuildKit --version 0.4.1`

## 0.4.0 (2026-11-18)

This version is built on Mutagen.Bethesda.Starfield 0.54.4.

- New `Messages.Hud` and `Messages.Box` make Message records for on-screen text that also shows on Xbox and
  PlayStation, where the Debug script does nothing. The field shapes and their order copy vanilla HUD and box messages.
  Tests cover the fields, the buttons, a fixed FormID, localized text and the subrecord order (also with an owner
  quest, in the order vanilla messages such as MissionBoardAcceptMessage use). Calling them adds only the new Message records.
- On a localized plugin, `GameplayOptions` and `Messages` now put their text in all nine languages
  (`Localized.Text`) when the builder passes no `text:` function. Before, `GameplayOptions` wrote English only in that
  case, so the other languages had missing strings. Builders that pass `text:`, and plugins that aren't localized,
  are unchanged by this.
- The debug option made by `GameplayOptions.Debug` is now named "Show Debug Messages (PC only)", and its description
  ends "PC only: Xbox and PlayStation can't show debug lines." The Debug script does nothing on consoles. So every plugin
  that has this option differs from a 0.3.1 build in that option's name and description (and, for a localized plugin
  built without `text:`, in the languages above); nothing else changes.

## 0.3.1 (2026-11-16)

This release has security fixes. Plugins built with 0.3.0 are unchanged.

- `GameData` refuses master names that aren't plain plugin file names. `HeaderMasters` (and so `Open`/`TryOpen`)
  throws `InvalidDataException` when a plugin lists a master such as `\\server\share\x.esm`, `..\x.esm` or
  `C:\x.esm`; `Locate` throws `ArgumentException` for such a name. Before this, opening a crafted plugin could make
  Windows contact another computer and send the user's login hash. The new helpers are `GameData.IsPlainPluginName` and
  `GameData.Printable`.
- The gap check's script search stops below the drive root, so a `C:\tools` or `D:\tools` folder another account
  created is never run. Python is started by its full path from PATH (`PluginWriter.FindPython`), and the script and
  Python paths are printed before it runs.

## 0.3.0 (2026-11-16)

This version is built on Mutagen.Bethesda.Starfield 0.54.4. It was tested in game with a light plugin built on it (FE FormIDs and the
Bethesda fields below).

- AGENTS.md gives step-by-step instructions for AI assistants, and it is also in the package. The README has a "What BuildKit prints" section.

- A new write option, `BethesdaFormIds`, is on by default: a light or medium plugin's own new records, and references to
  them, are stored in the form Bethesda's own Starfield plugins use (`FE...` for light, `FD...` for medium), instead
  of Mutagen's full-master form (`01...`). xEdit 4.1.5r no longer reports HITME warnings on them. Full plugins are
  unchanged. This option on its own changes only those FormID bytes. Plugins written with this form read back
  correctly in plain Mutagen 0.54.4, which accepts both forms.
- A plugin rebuilt on 0.3.0 with the default options also differs from a 0.2.0 build in the fields the options below
  fill, the form version, NPC compression, INCC and group-header stamps. Each option prints a `BuildKit:` line when it
  changes something.
- `BethesdaFormIds.Enable` / `Disable` / `IsEnabled` are there for builders that write without `PluginWriter.Write`.
- Four more write options, all on by default, make the output match Bethesda's own plugins more closely:
  `InteriorCellCount` (header INCC), `FillBethesdaFields` (fields Bethesda always writes, filled on own records
  only: MESG BNAM, FLST ANAM, model FLLD on ALCH/ACTI, KYWD CNAM/TNAM/FNAM, SMQN XNAM), `CkFormVersion` (582 for own
  records left at Mutagen's 576) and `CompressNpcs`. The helpers are public in `BethesdaFields`.
- A new write option, `ZeroGroupStamps`, is on by default: group headers are written with zero version-control words, as
  in Bethesda's own plugins, instead of the stamps a Creation Kit save leaves (which Mutagen keeps when a builder
  copies from such a plugin). Only group headers change; records are untouched.
- Tests now run one at a time (Mutagen keeps the list this option uses in one shared set).

## 0.2.0 (2026-11-09)

This version is built on Mutagen.Bethesda.Starfield 0.54.4.

- `Quests.New` writes a quest with NEXT and ANAM, as the Creation Kit writes every quest.
- `DialogTopics.FixSubtypeNames` fills a blank SNAM on dialogue topics from their Subtype. `PluginWriter.Write`
  runs it by default (new write option `FixDialogSubtypes`); topics that already have an SNAM are left alone.

## 0.1.0 (2026-11-09)

This is the first public release. It is built on Mutagen.Bethesda.Starfield 0.54.4.

- `GameData` opens masters with their light, medium or full flags, master-of-master first. It searches extra folders
  before the Data folder, and it has EditorID lookups (later master wins), a link cache and `OpenPlugin` to read back a written plugin.
- `Plugin.New` makes a plugin with the Creation Kit header (form version 582) and the FormID range for each plugin style.
- `PluginWriter.Write` fills EFIF/MUID on effects, writes ONAM like the Creation Kit and masters in load order,
  writes on one thread for the same bytes on every run, and runs an optional gap check.
- The new write options are `Masters` (explicit master list), `NextFormId` (keep the header's Next Object ID) and
  `GapCheckScript`. The gap check is now skipped, with one line, when its script isn't found.
- The package also has `Effects`, `IdLock`, `GameplayOptions` (with the "Show Debug Messages" option) and `Localized`.
- The tests run on plugins made by the test suite itself, and they use no game files.

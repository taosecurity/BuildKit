# Privacy

BuildKit is a library that runs inside your own builder program, on your own computer. It collects no data and
sends nothing anywhere.

## What it does not do

- It makes no network connections.
- It has no telemetry, analytics, crash reporting or update checks.
- It stores no settings, logs or caches of its own.

## What it reads

Only the files your builder points it at:

- master plugins (`.esm`) in the game's Data folder and any extra folders you pass to `GameData`;
- a localized plugin's string tables, in the `Strings` folder or the `.ba2` archives beside it;
- the donor plugin you pass to `RecordCopy`;
- the ID lock file you pass to `IdLock.Apply` or `IdLock.ApplyCommitted`;
- plugins you open with `GameData.OpenPlugin`, such as the one you just wrote;
- the quest file you name in a `QuestFile` command, and the scripts an earlier build made for it;
- the ship files you name in a `ShipFile` command, and the ID lock beside a quest file or ship file.

## What it writes

- the plugin (and, for a localized plugin, its `Strings` files) in the output folder you pass to `PluginWriter.Write`,
  first in a temporary folder there, which it deletes;
- the ID lock file you pass to `IdLock.Apply`, when its content changes, such as when a record is added. It is written
  first as a temporary file beside it, with a random name that ends in `.tmp`, which then takes its place;
- with a quest file, its ID lock `ids.lock.json` beside it, and the Papyrus sources in the script source folder you name. It deletes
  its scripts of the quest, the player and the items when the quest no longer needs them, but leaves the script of a
  terminal you take out. It never writes over a script it didn't make;
- with ship files, `<plugin>.ids.lock.json`: the one that lies beside any of them, or else a new one beside the first (or the ID
  lock file your program names);
- with the `page` command, `quest-file.html` in the folder you name (or the current one). The page runs in your browser,
  makes no network connections, and saves a quest file only when you tell it to. Your browser remembers whether you hid
  the page's menu, nothing else.

It prints progress lines to the console.

## Other programs it starts

When the optional `sf-mod-check` program is found (README, "The gap check"), BuildKit runs it on your computer, with the
path of the plugin just written, your output folder, your Data folder and any extra folders of masters. The `page` command
opens the page it wrote in your default browser. Nothing else is started.

## Personal data

BuildKit collects none. A personal detail ends up in a plugin only when it is in what you give BuildKit:

- the author name and description that your builder passes to `Plugin.New`, that your quest file names or that you give the ship file
  command. They go into the plugin's header, as in any plugin;
- with ship files, each ship's name, which the player may have typed. It goes into the plugin as the ship's name in the game, and its
  letters A to Z and digits go into the EditorIDs of the ship's records and into the ID lock file. Unless you give a description, the
  names of up to five ships are in the plugin's description too. When a ship's name has no letter A to Z and no digit, the EditorIDs have
  the ship file's name instead.

## Downloading the package

Downloading BuildKit from nuget.org or GitHub is covered by those sites' own privacy policies
([NuGet](https://www.nuget.org/policies/Privacy), [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement)).
BuildKit's author receives only the public download counts those sites show.

## Questions

Open an issue at https://github.com/taosecurity/BuildKit/issues.

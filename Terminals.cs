// Terminals: a computer with our own name and a menu of entries that show text, made from the shape of an existing one,
// and the script lines an entry runs. Field order and fixed values copy the vanilla layout
// (sampled from SFBGS003.esm and ShatteredSpace.esm):
//   TERM   kept from the shape: everything but EDID, FULL, DNAM (the menu), VMAD (TerminalScript, no properties) and FTYP
//   TMLM   FULL the window's title, TMVT 0 (folder), DNAM 1 (can be the desktop), SNAM 0 (windows), INAM empty, BSIZ 0, then
//          per entry ITXT, ISTX empty, ISET type 0 (show text) with flag 8 (new window), ITID from 1, UNAM the text
//          (sample: SFBGS001_DazraSecurityTerminalMenu)
//   script Fragments:Terminals:TERM_<menu EditorID>_<8 hex>, one function per entry with lines, named for the entry's ID:
//          Fragment_TerminalMenu_<NN> (samples: SFBGS001_MS04_LC18Terminal_Messages, SFBGS001LC05_TeleKey_Desktop)
using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;

namespace BuildKit;

/// <summary>One line of a terminal's menu: what the list shows, and the text that opens when the player picks it.</summary>
public record TerminalEntry(string Title, string Text);

public static class Terminals
{
    /// <summary>The most entries a terminal takes: the largest menu among the sampled vanilla ones.</summary>
    public const int MaxEntries = 10;

    /// <summary>A new terminal called <paramref name="name"/> whose screen lists <paramref name="entries"/>, numbered from 1
    /// in that order. Its menu is a second new record, <c>&lt;editorId&gt;_Menu</c>. Everything else (model, animations,
    /// keywords, how the player uses it) comes from <paramref name="shape"/>, a terminal of the game such as
    /// <c>LC115DoorControlsTerminal</c> (used standing). The shape's menu, scripts and forced location types are not taken.
    /// The new terminal is in no place yet: put it in the world yourself, or with a script (<c>PlaceAtMe</c>).
    /// background = the faction screen (null = the shape's). To make an entry do something, use
    /// <see cref="Fragments"/>. key = a fixed FormID for the terminal (otherwise the next free one); text = how to make the
    /// texts (default: <see cref="Localized.For"/>); formVersion null = leave as is.</summary>
    public static Terminal Terminal(StarfieldMod mod, string editorId, ITerminalGetter shape, string name, IEnumerable<TerminalEntry> entries,
        Terminal.BackgroundType? background = null, FormKey? key = null, Func<string, TranslatedString>? text = null,
        ushort? formVersion = Plugin.CkFormVersion)
    {
        Items.CheckNew(mod, "terminal", editorId, name, shape, shape.Model);
        var menuId = editorId + "_Menu";
        Items.CheckFree(mod, menuId);
        var list = entries.ToList();
        if (list.Count is < 1 or > MaxEntries)
            throw new ArgumentException($"Terminal \"{GameData.Printable(editorId)}\" takes from 1 to {MaxEntries} entries, not {list.Count}.", nameof(entries));
        if (list.FindIndex(e => string.IsNullOrWhiteSpace(e.Title) || string.IsNullOrWhiteSpace(e.Text)) is >= 0 and var blank)
            throw new ArgumentException($"Terminal \"{GameData.Printable(editorId)}\": entry {blank + 1} needs a title and a text.", nameof(entries));

        TranslatedString T(string s) => Localized.For(mod, s, text);
        var t = shape.Duplicate(key ?? mod.GetNextFormKey());
        t.EditorID = editorId;
        t.Name = T(name);
        t.VirtualMachineAdapter = new VirtualMachineAdapterIndexed { Scripts = { new ScriptEntry { Name = "TerminalScript" } } };
        t.ForcedLocations = null;
        if (background is { } bg) t.Background = bg;
        if (formVersion is { } fv) t.FormVersion = fv;
        mod.Terminals.Add(t);

        var menu = new TerminalMenu(mod.GetNextFormKey(), StarfieldRelease.Starfield)
        {
            EditorID = menuId,
            Name = T(name),
            ShowBodyText = TerminalMenu.ShowBodyTextOption.Folder,
            MenuButtonStyle = TerminalMenu.MenuButtonStyleOption.CanBeDesktop,
            Style = TerminalMenu.StyleOption.Windows,
            INAM = GameplayOptions.NoText(mod),
            BodyTexts = [],                       // BSIZ 0: every vanilla menu has both counts
            MenuItems = [],
        };
        foreach (var (e, i) in list.Select((e, i) => (e, i)))
            menu.MenuItems.Add(new TerminalMenuItem
            {
                Text = T(e.Title), ShortText = GameplayOptions.NoText(mod), Flags = TerminalMenuItem.Flag.CreatesNewWindow,
                ID = (ushort)(i + 1), Target = new TerminalMenuItemDisplayText { DisplayText = T(e.Text) },
            });
        if (formVersion is { } mfv) menu.FormVersion = mfv;
        mod.TerminalMenus.Add(menu);
        t.Menu.SetTo(menu.FormKey);
        return t;
    }

    /// <summary>What the entries of <paramref name="terminal"/> (made by this plugin) do when the player picks them, such as
    /// setting a stage of <paramref name="quest"/>. As with <see cref="Quests.Fragments(StarfieldMod, Quest)"/>: run
    /// <see cref="IdLock.Apply"/> first and look the terminal and the quest up again, add the lines, call
    /// <see cref="TerminalFragments.Apply"/>, and compile <see cref="TerminalFragments.Source"/> with your own Papyrus
    /// scripts (to <see cref="TerminalFragments.SourcePath"/>).</summary>
    public static TerminalFragments Fragments(StarfieldMod mod, Terminal terminal, Quest quest) =>
        new(mod.TerminalMenus.FirstOrDefault(m => m.FormKey == terminal.Menu.FormKey && m.FormKey.ModKey == mod.ModKey)
            ?? throw new ArgumentException($"Terminals.Fragments works on menus this plugin makes; {GameData.Printable(terminal.EditorID ?? "")} shows menu " +
                $"{terminal.Menu.FormKey}. Make the terminal with Terminals.Terminal, and run IdLock.Apply before this.", nameof(terminal)), quest);
}

/// <summary>A terminal menu's fragment script, built from one Papyrus line per call. Made by
/// <see cref="Terminals.Fragments"/>.</summary>
public sealed class TerminalFragments
{
    readonly TerminalMenu menu;
    readonly Quest quest;
    readonly SortedDictionary<ushort, List<string>> lines = new();
    readonly List<(ushort Entry, ushort Stage)> stageRefs = [];

    internal TerminalFragments(TerminalMenu menu, Quest quest)
    {
        if (string.IsNullOrEmpty(menu.EditorID) || !menu.EditorID.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            throw new ArgumentException($"Menu EditorID \"{GameData.Printable(menu.EditorID ?? "")}\" can't name a Papyrus script: use letters, digits and _ only.", nameof(menu));
        (this.menu, this.quest) = (menu, quest);
    }

    /// <summary>The fragment script's name, as the Creation Kit names it: the menu's FormID with a 00 high byte (the record
    /// and the script only have to agree).</summary>
    public string ScriptName => $"Fragments:Terminals:TERM_{menu.EditorID}_{menu.FormKey.ID & 0xFFFFFF:X8}";

    /// <summary>Where the source goes under your Papyrus source folder (Scripts\Source\...).</summary>
    public string SourcePath => Path.Combine(ScriptName.Split(':')) + ".psc";

    /// <summary>Sets a stage of the quest when the player picks the entry (1 = the first).</summary>
    public TerminalFragments SetStage(ushort entry, ushort stage) { stageRefs.Add((entry, stage)); return Line(entry, $"OwnerQuest.SetStage({stage})"); }

    /// <summary>Any Papyrus line, run when the player picks the entry (1 = the first). <c>OwnerQuest</c> is the quest and
    /// <c>akTerminalRef</c> the terminal the player uses.</summary>
    public TerminalFragments Line(ushort entry, string papyrusLine)
    {
        if (!lines.TryGetValue(entry, out var l)) lines[entry] = l = [];
        l.Add(papyrusLine);
        return this;
    }

    static string FunctionName(ushort entry) => $"Fragment_TerminalMenu_{entry:D2}";

    /// <summary>Writes the fragment entries into the menu's VMAD. Every entry with lines must be on the menu and every
    /// stage on the quest, otherwise this throws.</summary>
    public TerminalMenu Apply()
    {
        var missing = lines.Keys.Where(n => !menu.MenuItems!.Any(i => i.ID == n)).ToList();
        if (missing.Count > 0)
            throw new InvalidOperationException($"{menu.EditorID} has no entry {string.Join(", ", missing)}: its entries are numbered from 1 to {menu.MenuItems!.Count}.");
        var badStages = stageRefs.Where(r => !quest.Stages.Any(s => s.Index == r.Stage)).ToList();
        if (badStages.Count > 0)
            throw new InvalidOperationException($"{quest.EditorID} has no stage {string.Join(", ", badStages.Select(r => $"{r.Stage} (set by entry {r.Entry})").Distinct())}: add it with Quests.Stage first.");
        var owner = new ScriptObjectProperty { Name = "OwnerQuest" };
        owner.Object.SetTo(quest.FormKey);
        var fragments = new ScriptFragmentsIndexed { Script = new ScriptEntry { Name = ScriptName, Properties = { owner } } };
        foreach (var entry in lines.Keys)
            fragments.Fragments.Add(new ScriptFragmentIndexed { FragmentIndex = entry, Unknown2 = 1, ScriptName = ScriptName, FragmentName = FunctionName(entry) });
        menu.VirtualMachineAdapter = new VirtualMachineAdapterIndexed { ScriptFragments = fragments };
        return menu;
    }

    /// <summary>The Papyrus source of the fragment script, one function per entry with lines, to compile with your own
    /// scripts.</summary>
    public string Source()
    {
        var sb = new StringBuilder();
        sb.Append(";BEGIN FRAGMENT CODE - Made by BuildKit Terminals.Fragments\r\n");
        sb.Append($"Scriptname {ScriptName} Extends TerminalMenu Hidden Const\r\n");
        sb.Append("\r\nQuest Property OwnerQuest Auto Const Mandatory\r\n");
        foreach (var (entry, body) in lines)
        {
            var f = FunctionName(entry);
            sb.Append($"\r\n;BEGIN FRAGMENT {f}\r\nFunction {f}(ObjectReference akTerminalRef)\r\n;BEGIN CODE\r\n");
            foreach (var l in body) sb.Append(l).Append("\r\n");
            sb.Append(";END CODE\r\nEndFunction\r\n;END FRAGMENT\r\n");
        }
        sb.Append("\r\n;END FRAGMENT CODE - Made by BuildKit Terminals.Fragments\r\n");
        return sb.ToString();
    }
}

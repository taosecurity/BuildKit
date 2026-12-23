// Terminals.Terminal and Terminals.Fragments: a terminal made from the shape of an existing one, its menu of entries that
// show text, and the script lines an entry runs. The expected fields are the vanilla layout,
// typed in here: no game files are read, and the shape is made in the test.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;
using static BuildKit.Tests.QuestHelpersTests;

namespace BuildKit.Tests;

public class TerminalTests
{
    /// <summary>A made-up terminal with the fields every vanilla one has, and a script, a menu and a location type that a
    /// new terminal must not keep.</summary>
    static Terminal Shape(StarfieldMod mod)
    {
        var s = mod.Terminals.AddNew("TT_Shape");
        s.MajorRecordFlagsRaw = 0x20000000;
        s.VirtualMachineAdapter = new VirtualMachineAdapterIndexed { Scripts = { new ScriptEntry { Name = "ShapeScript" } } };
        s.ObjectBounds = new ObjectBounds { First = new P3Float(-1, -2, 0), Second = new P3Float(1, 2, 3) };
        s.Components.Add(new AnimationGraphComponent { ANAM = "graph.agx", BNAM = "skeleton.rig", CNAM = "animations" });
        s.Menu.SetTo(mod.TerminalMenus.AddNew("TT_ShapeMenu"));
        s.Background = Terminal.BackgroundType.Default;
        s.Name = "Shape name";
        s.Model = new Model { File = @"SetDressing\terminals\consolekitterminal\ConsoleKit_TerminalBase01.nif" };
        s.Keywords = [mod.Keywords.AddNew("TT_Kw").ToLink()];
        s.ForcedLocations = [mod.LocationReferenceTypes.AddNew("TT_LocRef").ToLink()];
        s.PNAM = new byte[] { 0xCC, 0x4C, 0x33, 0x00 };
        s.FNAM = new byte[2];
        s.JNAM = new byte[] { 0x68, 0x01 };
        s.MarkerFlags = (FurnitureMarkerFlags)0x40000001;
        s.GNAM = new byte[] { 0x68, 0x01 };
        s.WorkbenchData = new byte[1];
        s.FurnitureTemplate.SetTo(mod.Furniture.AddNew("TT_Furniture"));
        s.MarkerModel = @"Markers\Furn.nif";
        return s;
    }

    static readonly TerminalEntry[] TwoEntries = [new("Commission Date", "2328-05-12"), new("Memory Package", "Loaded.")];

    static StarfieldMod NewMod(bool localized = false) => Plugin.New("TermTest.esm", PluginStyle.Light, "test", "terminals", localized);

    static List<(string Sig, byte[] Data)> Fields(string path, string type, FormKey key) =>
        Records(File.ReadAllBytes(path), type).Single(r => (r.FormId & 0xFFF) == key.ID).Fields;

    static string Text(byte[] zstring) => System.Text.Encoding.UTF8.GetString(zstring).TrimEnd('\0');

    [Fact]
    public void ATerminalKeepsItsShapeAndGetsItsOwnNameMenuAndScript()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod();
        var shape = Shape(mod);
        var term = Terminals.Terminal(mod, "TT_Term", shape, "Black Site", TwoEntries);
        var menu = mod.TerminalMenus.Single(m => m.EditorID == "TT_Term_Menu");
        Assert.Equal((Plugin.CkFormVersion, Plugin.CkFormVersion), (term.FormVersion, menu.FormVersion));
        Assert.Equal(0x20000000, term.MajorRecordFlagsRaw);
        var fields = Fields(Write(mod, t, game), "TERM", term.FormKey);
        // no FTYP: the location types belong to the shape's own use
        Assert.Equal("EDID,VMAD,OBND,ODTY,BFCB,ANAM,BNAM,CNAM,BFCE,DNAM,NAM1,FULL,MODL,KSIZ,KWDA,PNAM,FNAM,JNAM,MNAM,GNAM,WBDT,FTMP,XMRK,STOP",
            string.Join(",", fields.Select(f => f.Sig).Where(s => s != "FLLD")));
        byte[] Get(string sig) => fields.Single(f => f.Sig == sig).Data;
        // version 6, format 2, one script: TerminalScript, no properties (the same 25 bytes on all 78 DLC terminals)
        Assert.Equal(Convert.FromHexString("0600020001000E005465726D696E616C536372697074000000"), Get("VMAD"));
        Assert.Equal(Id(menu.FormKey), Low(Get("DNAM")));
        Assert.Equal("Black Site", Text(Get("FULL")));
        Assert.Equal(new byte[] { 2 }, Get("NAM1"));
        // the shape is left alone
        Assert.Equal(("Shape name", "TT_ShapeMenu"), (shape.Name!.String, mod.TerminalMenus.Single(m => m.FormKey == shape.Menu.FormKey).EditorID));
        Assert.Equal("ShapeScript", shape.VirtualMachineAdapter!.Scripts.Single().Name);

        Assert.Equal(Terminal.BackgroundType.UnitedColonies,
            Terminals.Terminal(mod, "TT_Term2", shape, "UC", TwoEntries, Terminal.BackgroundType.UnitedColonies).Background);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMenuListsItsEntriesAsVanillaDoes(bool localized)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod(localized);
        Terminals.Terminal(mod, "TT_Term", Shape(mod), "Black Site", TwoEntries);
        var menu = mod.TerminalMenus.Single(m => m.EditorID == "TT_Term_Menu");
        var path = Write(mod, t, game);
        var fields = Fields(path, "TMLM", menu.FormKey);
        Assert.Equal("EDID,FULL,TMVT,DNAM,SNAM,INAM,BSIZ,ISIZ,ITXT,ISTX,ISET,ITID,UNAM,ITXT,ISTX,ISET,ITID,UNAM", string.Join(",", fields.Select(f => f.Sig)));
        byte[][] All(string sig) => fields.Where(f => f.Sig == sig).Select(f => f.Data).ToArray();
        Assert.Equal(new byte[4], All("TMVT").Single());            // folder
        Assert.Equal(new byte[] { 1 }, All("DNAM").Single());       // can be the desktop
        Assert.Equal(new byte[4], All("SNAM").Single());            // windows
        Assert.Equal(new byte[4], All("BSIZ").Single());
        Assert.Equal(new byte[] { 2, 0, 0, 0 }, All("ISIZ").Single());
        Assert.All(All("ISET"), i => Assert.Equal(new byte[] { 0, 0, 0, 0, 8, 0, 0, 0 }, i));   // shows text, in a new window
        Assert.Equal([new byte[] { 1, 0 }, [2, 0]], All("ITID"));
        // empty texts: string ID 0 on a localized plugin, an empty string on a plain one
        Assert.All(All("INAM").Concat(All("ISTX")), e => Assert.Equal(new byte[localized ? 4 : 1], e));

        using var back = game.OpenPlugin(path);
        var read = back.TerminalMenus.Single(m => m.EditorID == "TT_Term_Menu");
        Assert.Equal("Black Site", read.Name!.String);
        Assert.Equal(TwoEntries, read.MenuItems!.Select(i => new TerminalEntry(i.Text.String!, ((ITerminalMenuItemDisplayTextGetter)i.Target).DisplayText!.String!)));
    }

    [Fact]
    public void AnEntrysFragmentSetsAStageOfTheQuest()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod();
        var term = Terminals.Terminal(mod, "TT_Term", Shape(mod), "Black Site", TwoEntries);
        var menu = mod.TerminalMenus.Single(m => m.EditorID == "TT_Term_Menu");
        var q = Quests.Basic(mod, "TT_Quest", "Quest");
        Quests.Stage(mod, q, 20);
        var f = Terminals.Fragments(mod, term, q).SetStage(2, 20).Line(2, "Debug.Trace(\"TT: read\")");
        Assert.Null(menu.VirtualMachineAdapter);
        Assert.Same(menu, f.Apply());
        f.Apply();                                                   // a second Apply replaces, it doesn't add

        var script = $"Fragments:Terminals:TERM_TT_Term_Menu_{menu.FormKey.ID:X8}";
        Assert.Equal(script, f.ScriptName);
        Assert.Equal(Path.Combine("Fragments", "Terminals", script.Split(':')[2] + ".psc"), f.SourcePath);
        static byte[] S(string s) => [.. BitConverter.GetBytes((ushort)s.Length), .. System.Text.Encoding.ASCII.GetBytes(s)];
        var path = Write(mod, t, game);
        var fields = Fields(path, "TMLM", menu.FormKey);
        Assert.Equal(["EDID", "VMAD", "FULL"], fields.Take(3).Select(x => x.Sig));
        var vmad = fields[1].Data;
        // version 6, format 2, no plain scripts, bind data 3, the script with one object property, then one fragment:
        // the entry's ID as 32 bits, 1, the script and the function
        byte[] head = [6, 0, 2, 0, 0, 0, 3, .. S(script), 0, 1, 0, .. S("OwnerQuest"), 1, 1, 0, 0, 0xFF, 0xFF];
        Assert.Equal(head, vmad[..head.Length]);
        Assert.Equal(Id(q.FormKey), vmad[head.Length..(head.Length + 3)]);
        Assert.Equal([1, 0, 2, 0, 0, 0, 1, .. S(script), .. S("Fragment_TerminalMenu_02")], vmad[(head.Length + 4)..]);

        Assert.Equal(string.Join("\r\n",
            ";BEGIN FRAGMENT CODE - Made by BuildKit Terminals.Fragments",
            $"Scriptname {script} Extends TerminalMenu Hidden Const",
            "",
            "Quest Property OwnerQuest Auto Const Mandatory",
            "",
            ";BEGIN FRAGMENT Fragment_TerminalMenu_02",
            "Function Fragment_TerminalMenu_02(ObjectReference akTerminalRef)",
            ";BEGIN CODE",
            "OwnerQuest.SetStage(20)",
            "Debug.Trace(\"TT: read\")",
            ";END CODE",
            "EndFunction",
            ";END FRAGMENT",
            "",
            ";END FRAGMENT CODE - Made by BuildKit Terminals.Fragments",
            ""), f.Source());
    }

    [Fact]
    public void FragmentsRefuseWhatTheMenuOrQuestLacks()
    {
        var mod = NewMod();
        var term = Terminals.Terminal(mod, "TT_Term", Shape(mod), "Black Site", TwoEntries);
        var menu = mod.TerminalMenus.Single(m => m.EditorID == "TT_Term_Menu");
        var q = Quests.Basic(mod, "TT_Quest", "Quest");
        Quests.Stage(mod, q, 20);
        Assert.Contains("TT_Term_Menu has no entry 3", Assert.Throws<InvalidOperationException>(() =>
            Terminals.Fragments(mod, term, q).SetStage(3, 20).Apply()).Message);
        Assert.Contains("TT_Quest has no stage 30 (set by entry 1)", Assert.Throws<InvalidOperationException>(() =>
            Terminals.Fragments(mod, term, q).SetStage(1, 30).Apply()).Message);
        Assert.Null(menu.VirtualMachineAdapter);
        // a terminal that shows a master's menu: the fragments would replace that menu's own
        term.Menu.SetTo(FormKey.Factory("0B0667:Starfield.esm"));
        Assert.Contains("0B0667:Starfield.esm", Assert.Throws<ArgumentException>(() => Terminals.Fragments(mod, term, q)).Message);
        var bad = Terminals.Terminal(mod, "TT Bad", Shape(Plugin.New("Other.esm", PluginStyle.Light, "t", "t")), "Bad", TwoEntries);
        Assert.Contains("can't name a Papyrus script", Assert.Throws<ArgumentException>(() => Terminals.Fragments(mod, bad, q)).Message);
    }

    [Fact]
    public void BadInputIsRefusedAndNothingIsAdded()
    {
        var mod = NewMod();
        var shape = Shape(mod);
        mod.Keywords.AddNew("TT_Taken_Menu");
        var before = mod.EnumerateMajorRecords().Count();
        void Refused(string expected, Action a)
        {
            Assert.Contains(expected, Assert.Throws<ArgumentException>(a).Message);
            Assert.Equal(before, mod.EnumerateMajorRecords().Count());
        }
        Refused("needs an EditorID", () => Terminals.Terminal(mod, " ", shape, "Name", TwoEntries));
        Refused("needs a name", () => Terminals.Terminal(mod, "TT_Term", shape, "", TwoEntries));
        Refused("already has a record named TT_Shape", () => Terminals.Terminal(mod, "tt_shape", shape, "Name", TwoEntries));
        Refused("already has a record named TT_Taken_Menu", () => Terminals.Terminal(mod, "TT_Taken", shape, "Name", TwoEntries));
        Refused("from 1 to 10 entries, not 0", () => Terminals.Terminal(mod, "TT_Term", shape, "Name", []));
        Refused("from 1 to 10 entries, not 11", () => Terminals.Terminal(mod, "TT_Term", shape, "Name", Enumerable.Repeat(TwoEntries[0], 11)));
        Refused("entry 2 needs a title and a text", () => Terminals.Terminal(mod, "TT_Term", shape, "Name", [TwoEntries[0], new(" ", "Text")]));
        Refused("entry 1 needs a title and a text", () => Terminals.Terminal(mod, "TT_Term", shape, "Name", [new("Title", "")]));
        shape.Model = null;
        Refused("TT_Shape has no model", () => Terminals.Terminal(mod, "TT_Term", shape, "Name", TwoEntries));
    }

    [Fact]
    public void IdLockKeepsBothFormIdsAndTheFragmentScriptsName()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        (int Moved, FormKey Term, FormKey Menu, string Script) Build(bool extraFirst)
        {
            var mod = NewMod();
            if (extraFirst) mod.Keywords.AddNew("TT_AddedLater");
            Terminals.Terminal(mod, "TT_Term", Shape(mod), "Black Site", TwoEntries);
            Quests.Stage(mod, Quests.Basic(mod, "TT_Quest", "Quest"), 20);
            var moved = IdLock.Apply(mod, lockPath).Moved;
            var term = mod.Terminals.Single(x => x.EditorID == "TT_Term");
            var f = Terminals.Fragments(mod, term, mod.Quests.Single()).SetStage(1, 20);
            return (moved, term.FormKey, f.Apply().FormKey, f.ScriptName);
        }
        var first = Build(false);
        Assert.Equal(0, first.Moved);
        var again = Build(true);
        Assert.True(again.Moved > 0);
        Assert.Equal((first.Term, first.Menu, first.Script), (again.Term, again.Menu, again.Script));
    }
}

// Items.Slate and Items.Note: readable items made from the shape of an existing one. The expected fields are the vanilla
// layout, typed in here: no game files are read, and the shapes are
// made in the test.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;
using static BuildKit.Tests.QuestHelpersTests;

namespace BuildKit.Tests;

public class ItemTests
{
    /// <summary>A made-up slate with a value in every field a new item keeps, and in every one it must not keep.</summary>
    static Book Shape(StarfieldMod mod, string editorId = "IT_Shape")
    {
        var b = mod.Books.AddNew(editorId);
        b.ObjectBounds = new ObjectBounds { First = new P3Float(-1, -2, 0), Second = new P3Float(1, 2, 3) };
        b.Transforms = new Transforms();
        b.XALG = 8;
        b.Name = "Shape name";
        b.Model = new Model { File = @"Items\DataSlate\DataSlate01.nif" };
        b.Text = "Shape text";
        b.PickupSound = new SoundReference { Start = new Guid("3ab34823-87d6-d2c0-6fc0-21a73d163797") };
        b.DropdownSound = new SoundReference { Start = new Guid("6c474054-5b00-4ba2-302a-3ac846a9f190") };
        b.Keywords = [mod.Keywords.AddNew(editorId + "_Kw").ToLink()];
        b.Value = 5;
        b.Weight = 0.5f;
        b.InventoryArt.SetTo(mod.Statics.AddNew(editorId + "_Art"));
        // not kept: what the shape says, does, plays and teaches
        b.VirtualMachineAdapter = new VirtualMachineAdapter { Scripts = { new ScriptEntry { Name = "ShapeScript" } } };
        b.FeaturedItemMessage.SetTo(Messages.Hud(mod, editorId + "_Msg", "Shape message"));
        b.Teaches = new BookPerk { Perk = mod.Perks.AddNew(editorId + "_Perk").ToLink() };
        b.DataSlateType = Book.DataSlateTypeEnum.Audio;
        b.Description = "Shape description";
        b.DataSlateHeaderLeft = "Shape left";
        b.DataSlateHeaderRight = "Shape right";
        b.Scene.SetTo(FormKey.Factory("000ABC:ItemTest.esm"));
        return b;
    }

    static StarfieldMod NewMod(bool localized = false) => Plugin.New("ItemTest.esm", PluginStyle.Light, "test", "items", localized);

    static List<(string Sig, byte[] Data)> Fields(string path, string type, FormKey key) =>
        Records(File.ReadAllBytes(path), type).Single(r => (r.FormId & 0xFFF) == key.ID).Fields;

    static string Text(byte[] zstring) => System.Text.Encoding.UTF8.GetString(zstring).TrimEnd('\0');

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASlateHasTheVanillaFieldsInOrderAndItsOwnTexts(bool headers)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod();
        var slate = Items.Slate(mod, "IT_Slate", Shape(mod), "Recovery Order", "Bring her back.",
            headers ? "From: Dispatch" : null, headers ? "To: Field team" : null);
        Assert.Equal(Plugin.CkFormVersion, slate.FormVersion);
        var fields = Fields(Write(mod, t, game), "BOOK", slate.FormKey);
        // No VMAD (scripts), FIMD (message) or GNAM (scene): they belong to the shape's own use.
        Assert.Equal("EDID,OBND,ODTY,PTT2,XALG,FULL,MODL,DESC,PUSH,PDSH,KSIZ,KWDA,DATA,DNAM,CNAM," + (headers ? "ENAM,FNAM," : "") + "INAM",
            string.Join(",", fields.Select(f => f.Sig).Where(s => s != "FLLD")));
        byte[] Get(string sig) => fields.Single(f => f.Sig == sig).Data;
        Assert.Equal(("IT_Slate", "Recovery Order", "Bring her back.", ""), (Text(Get("EDID")), Text(Get("FULL")), Text(Get("DESC")), Text(Get("CNAM"))));
        if (headers) Assert.Equal(("From: Dispatch", "To: Field team"), (Text(Get("ENAM")), Text(Get("FNAM"))));
        // flags 0, teaches nothing, text at 0,0, type 1 = text
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0 }, Get("DNAM"));
        Assert.Equal(@"Items\DataSlate\DataSlate01.nif", Text(Get("MODL")));
        Assert.Equal(5u, BitConverter.ToUInt32(Get("DATA")));
        Assert.Equal(0.5f, BitConverter.ToSingle(Get("DATA"), 4));
    }

    [Theory]
    [InlineData(Book.DataSlateTypeEnum.None, 0)]     // a printed page
    [InlineData(Book.DataSlateTypeEnum.Text, 1)]
    [InlineData(Book.DataSlateTypeEnum.Image, 1)]
    [InlineData(Book.DataSlateTypeEnum.Audio, 1)]
    public void ANoteKeepsItsShapeAndIsPlainText(Book.DataSlateTypeEnum type, byte expected)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod();
        var shape = Shape(mod);
        shape.DataSlateType = type;
        shape.Model!.File = @"SetDressing\ucintdossier\UCIntDossier01.nif";
        shape.InventoryArt.Clear();
        var note = Items.Note(mod, "IT_Note", shape, "A Short Request", "To whoever finds this,\n\nThank you.");
        var fields = Fields(Write(mod, t, game), "BOOK", note.FormKey);
        // the field order of a hand-made note that was read in game
        Assert.Equal("EDID,OBND,ODTY,PTT2,XALG,FULL,MODL,DESC,PUSH,PDSH,KSIZ,KWDA,DATA,DNAM,CNAM",
            string.Join(",", fields.Select(f => f.Sig).Where(s => s != "FLLD")));
        Assert.Equal(expected, fields.Single(f => f.Sig == "DNAM").Data[13]);
        Assert.Equal("To whoever finds this,\n\nThank you.", Text(fields.Single(f => f.Sig == "DESC").Data));
        // the shape is left alone, and the note holds its own copies
        Assert.Equal(("Shape name", "Shape text", type), (shape.Name!.String, shape.Text.String, shape.DataSlateType));
        note.Model!.File = @"other.nif";
        Assert.Equal(@"SetDressing\ucintdossier\UCIntDossier01.nif", shape.Model.File.GivenPath);
    }

    [Fact]
    public void ALocalizedSlateHasItsTextInEveryLanguageAndNoEmptyString()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod(localized: true);
        var slate = Items.Slate(mod, "IT_Slate", Shape(mod), "Recovery Order", "Bring her back.", "From: Dispatch");
        var path = Write(mod, t, game);
        Assert.Equal(new byte[4], Fields(path, "BOOK", slate.FormKey).Single(f => f.Sig == "CNAM").Data);   // string ID 0, as vanilla
        using var back = game.OpenPlugin(path);
        var b = back.Books.Single(x => x.EditorID == "IT_Slate");
        foreach (var l in Localized.Languages)
        {
            Assert.True(b.Name!.TryLookup(l, out var name) && name == "Recovery Order", l.ToString());
            Assert.True(b.Text.TryLookup(l, out var text) && text == "Bring her back.", l.ToString());
            Assert.True(b.DataSlateHeaderLeft!.TryLookup(l, out var left) && left == "From: Dispatch", l.ToString());
        }
    }

    [Fact]
    public void BadInputIsRefusedAndNothingIsAdded()
    {
        var mod = NewMod();
        var shape = Shape(mod);
        var before = mod.EnumerateMajorRecords().Count();
        void Refused(string expected, Action a)
        {
            Assert.Contains(expected, Assert.Throws<ArgumentException>(a).Message);
            Assert.Equal(before, mod.EnumerateMajorRecords().Count());
        }
        Refused("needs an EditorID", () => Items.Slate(mod, " ", shape, "Name", "Text"));
        Refused("needs a name", () => Items.Slate(mod, "IT_Slate", shape, "", "Text"));
        Refused("needs a text", () => Items.Slate(mod, "IT_Slate", shape, "Name", " "));
        Refused("needs a text", () => Items.Note(mod, "IT_Note", shape, "Name", " "));
        Refused("already has a record named IT_Shape", () => Items.Note(mod, "it_shape", shape, "Name", "Text"));
        shape.Model = new Model { LightLayer = 1 };   // as on the 3 DLC items without a model: a light layer, no file
        Refused("IT_Shape has no model", () => Items.Note(mod, "IT_Note", shape, "Name", "Text"));
        shape.Model = null;
        Refused("IT_Shape has no model", () => Items.Slate(mod, "IT_Slate", shape, "Name", "Text"));
    }

    [Fact]
    public void IdLockKeepsTheItemsFormId()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        (StarfieldMod Mod, Book Slate) Build(bool extraFirst)
        {
            var mod = NewMod();
            if (extraFirst) mod.Keywords.AddNew("IT_AddedLater");
            return (mod, Items.Slate(mod, "IT_Slate", Shape(mod), "Recovery Order", "Bring her back."));
        }
        var first = Build(false);
        Assert.Equal(0, IdLock.Apply(first.Mod, lockPath).Moved);
        var again = Build(true);
        Assert.NotEqual(first.Slate.FormKey, again.Slate.FormKey);
        Assert.True(IdLock.Apply(again.Mod, lockPath).Moved > 0);
        Assert.Equal(first.Slate.FormKey, again.Mod.Books.Single(b => b.EditorID == "IT_Slate").FormKey);
    }
}

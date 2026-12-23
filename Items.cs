// Readable items: a data slate or a note with our own name and text, made from the shape of an existing one.
// Field order and fixed values copy the vanilla layout
// (sampled from SFBGS003.esm and ShatteredSpace.esm):
//   BOOK   kept from the shape: OBND, ODTY, PTT2, XALG, components, MODL, PUSH, PDSH, KWDA, DATA, INAM and the DNAM flags;
//          our own: FULL, DESC, CNAM empty, ENAM and FNAM (a slate's two headers); the DNAM type is 1 (text), or 0 as on
//          the shape; left out: VMAD, FIMD and GNAM (the shape's scripts, message and voice scene)
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;

namespace BuildKit;

public static class Items
{
    /// <summary>A new data slate called <paramref name="name"/> that shows <paramref name="text"/>. Everything you see and
    /// hear of the item (model, icon, sounds, keywords, value, weight) comes from <paramref name="shape"/>, a slate of the
    /// game such as <c>CF_KryxHistoryInterview_Slate001</c>. The shape's own text, scripts, message, voice scene and perk are not
    /// taken, so a voiced slate gives a silent one. headerLeft and headerRight = the two small lines above the text
    /// (null = none). key = a fixed FormID (otherwise the next free one); localize = how to make the texts (default:
    /// <see cref="Localized.For"/>); formVersion null = leave as is.</summary>
    public static Book Slate(StarfieldMod mod, string editorId, IBookGetter shape, string name, string text,
        string? headerLeft = null, string? headerRight = null, FormKey? key = null, Func<string, TranslatedString>? localize = null,
        ushort? formVersion = Plugin.CkFormVersion)
    {
        var b = Readable(mod, "slate", editorId, shape, name, text, key, localize, formVersion);
        if (headerLeft != null) b.DataSlateHeaderLeft = Localized.For(mod, headerLeft, localize);
        if (headerRight != null) b.DataSlateHeaderRight = Localized.For(mod, headerRight, localize);
        return b;
    }

    /// <summary>A new note called <paramref name="name"/> that shows <paramref name="text"/>, as <see cref="Slate"/> but
    /// without headers. <paramref name="shape"/> is a paper note, folder or book of the game, such as
    /// <c>Trait_KidStuff_Backpack_Note</c>.</summary>
    public static Book Note(StarfieldMod mod, string editorId, IBookGetter shape, string name, string text,
        FormKey? key = null, Func<string, TranslatedString>? localize = null, ushort? formVersion = Plugin.CkFormVersion) =>
        Readable(mod, "note", editorId, shape, name, text, key, localize, formVersion);

    static Book Readable(StarfieldMod mod, string what, string editorId, IBookGetter shape, string name, string text,
        FormKey? key, Func<string, TranslatedString>? localize, ushort? formVersion)
    {
        CheckNew(mod, what, editorId, name, shape, shape.Model);
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException($"The {what} \"{GameData.Printable(editorId)}\" needs a text.", nameof(text));

        var b = shape.Duplicate(key ?? mod.GetNextFormKey());
        b.EditorID = editorId;
        b.Name = Localized.For(mod, name, localize);
        b.Text = Localized.For(mod, text, localize);
        b.Description = GameplayOptions.NoText(mod);     // empty on every sampled vanilla item
        b.DataSlateHeaderLeft = null;
        b.DataSlateHeaderRight = null;
        b.VirtualMachineAdapter = null;
        b.FeaturedItemMessage.Clear();
        b.Scene.Clear();
        b.Teaches = new BookTeachesNothing { RawContent = 0 };
        if (b.DataSlateType != Book.DataSlateTypeEnum.None) b.DataSlateType = Book.DataSlateTypeEnum.Text;
        if (formVersion is { } fv) b.FormVersion = fv;
        mod.Books.Add(b);
        return b;
    }

    /// <summary>The checks a new item or terminal shares: its names, no record of that EditorID yet, and a shape with a
    /// model.</summary>
    internal static void CheckNew(StarfieldMod mod, string what, string editorId, string name, IMajorRecordGetter shape, IModelGetter? model)
    {
        if (string.IsNullOrWhiteSpace(editorId)) throw new ArgumentException($"A {what} needs an EditorID.", nameof(editorId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException($"The {what} \"{GameData.Printable(editorId)}\" needs a name.", nameof(name));
        CheckFree(mod, editorId);
        if (string.IsNullOrEmpty(model?.File?.GivenPath))   // an item without a model can still have a light layer
            throw new ArgumentException($"{GameData.Printable(shape.EditorID ?? shape.FormKey.ToString())} has no model, so a {what} made " +
                "from it couldn't be seen: pick another shape.", nameof(shape));
    }

    internal static void CheckFree(StarfieldMod mod, string editorId)
    {
        if (mod.EnumerateMajorRecords().FirstOrDefault(r => string.Equals(r.EditorID, editorId, StringComparison.OrdinalIgnoreCase)) is { } taken)
            throw new ArgumentException($"{mod.ModKey.FileName} already has a record named {GameData.Printable(taken.EditorID!)} " +
                $"({taken.GetType().Name}; EditorIDs must differ even in case): pick another EditorID.", nameof(editorId));
    }
}

// Settings > Gameplay Options records: the mod's own group (GPOG) holding its options (GMOP), with the debug switch
// "Show Debug Messages (PC only)", off by default. The record shape was checked in game (2026-11-02); no vanilla
// record is edited. The console can't reach a light plugin's records by name, so this is the debug switch.
// Since 0.5.0 an on/off option also carries the two value rows (VOVS, VORV, RESN, VORN) the Creation Kit writes.
// Since 0.7.0 Choice (Bethesda's multi-choice slider) and Number (a numeric slider) write GPOD and one row per value.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public static class GameplayOptions
{
    // "(PC only)" since 2026-11-18: the whole Debug script is DebugOnly, so debug lines never show on Xbox or
    // PlayStation. The two leading spaces indent the option under its group in the menu.
    public const string DebugName = "  Show Debug Messages (PC only)";

    /// <summary>The line the option description ends with: "DISABLE: Default value of this option." (or ENABLE). It names the value row the game shows, the "DISABLE" and "ENABLE" rows BoolRows writes (before 0.6.2 it said OFF or ON, which the game never shows for these options).</summary>
    public static string DefaultNote(bool on) =>
        $"\n\n<font color=\"#EDEDED\">{(on ? "ENABLE" : "DISABLE")}</font>: Default value of this option.";

    /// <summary>The text of a name, refusing a text: function that returns null (a translator with a missing key),
    /// which would write a nameless option or group. A null name is refused as such.</summary>
    static TranslatedString NameText(StarfieldMod mod, string s, Func<string, TranslatedString>? text, string what)
    {
        if (s == null) throw new ArgumentNullException("name", $"{what} is null.");
        return Localized.For(mod, s, text)
            ?? throw new ArgumentException($"The text: function returned null for {what} \"{s}\"; it must return a TranslatedString.");
    }

    /// <summary>An on/off option. The description gets the default-value line appended after the text function, always
    /// in English (the function never sees it). key = a fixed FormID
    /// (otherwise the next free one); text = how to make the text (default: Localized.Text on a localized plugin,
    /// plain text otherwise); formVersion null = leave as is.</summary>
    public static GameplayOption Bool(StarfieldMod mod, string editorId, string name, string description, bool defaultOn,
        FormKey? key = null, Func<string, TranslatedString>? text = null, ushort? formVersion = Plugin.CkFormVersion)
    {
        // The texts come first, so a refused one leaves no half-made option in the plugin. A null description is refused
        // as such (since 0.7.0): on a localized plugin it used to write an option with an empty description.
        if (description == null) throw new ArgumentNullException(nameof(description), "The option description is null.");
        var nameText = NameText(mod, name, text, "the option name");
        var note = DefaultNote(defaultOn);
        var descriptionText = Map(Localized.For(mod, description, text), (_, v) => v + note, "an option description");
        var o = key is { } k ? new GameplayOption(k, StarfieldRelease.Starfield) : mod.GameplayOptions.AddNew(editorId);
        o.EditorID = editorId;
        if (formVersion is { } fv) o.FormVersion = fv;
        o.Name = nameText;
        o.Description = descriptionText;
        o.Data = new BoolGameplayOptionData { Value1 = defaultOn, Value2 = defaultOn };
        o.Rewards.Clear();
        o.Rewards.AddRange(BoolRows(mod));
        if (key != null) mod.GameplayOptions.Add(o);
        return o;
    }

    /// <summary>The two value rows the Creation Kit writes on every on/off option (checked 2026-11-23 against the
    /// CK-made on/off options in six other authors' plugins): VOVS empty, VORV 0 then 1, RESN "DISABLE" then
    /// "ENABLE", VORN 0. No GPOD: the CK writes GPOD (min, max, step) only on slider options, and every official
    /// GPOF is a slider. These are fixed values, not player text, so a builder's text: function is never called for
    /// them (a translator that only knows the mod's own strings would fail on "DISABLE"); on a localized plugin they
    /// get Localized.Text.</summary>
    public static GameplayOptionReward[] BoolRows(StarfieldMod mod) =>
    [
        new() { Description = NoText(mod), SettingValue = 0f, Name = Localized.For(mod, "DISABLE"), RewardValue = 0f },
        new() { Description = NoText(mod), SettingValue = 1f, Name = Localized.For(mod, "ENABLE"), RewardValue = 0f },
    ];

    /// <summary>An empty row description (VOVS). On a localized plugin it is a text with no language, which Mutagen writes
    /// as string ID 0, as Bethesda's own localized options store it (SFBGS00D); before 0.10.0 it was the ID of an empty
    /// string.</summary>
    internal static TranslatedString NoText(StarfieldMod mod) => mod.UsingLocalization ? new TranslatedString(Language.English) : "";

    /// <summary>The line a multi-choice or number option's description ends with:
    /// "&lt;label&gt;: Default value of this option.", with the label in the same font tag as <see cref="DefaultNote(bool)"/>.</summary>
    public static string DefaultNote(string label) =>
        $"\n\n<font color=\"#EDEDED\">{label}</font>: Default value of this option.";

    /// <summary>The most value rows <see cref="Number"/> writes (the largest official or Creation Kit option seen has
    /// 33); a bigger range is almost always a typo in min, max or step.</summary>
    public const int MaxNumberRows = 256;

    /// <summary>The largest whole number <see cref="Number"/> takes for min, max, step or the default, either way from 0
    /// (since 0.7.0): 16,777,216, up to which a float holds every whole number exactly, so every row is exact.</summary>
    public const int MaxNumberValue = 16_777_216;

    static string Invariant(float v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A copy of <paramref name="t"/> with <paramref name="f"/>(language, value) in every language it has,
    /// refusing a null text (a text: function with a missing key) with a message naming <paramref name="what"/>.
    /// The options use it to add the lines BuildKit writes (the default-value line, the "{i}" lines, the "{0}: "
    /// prefix) after the builder's text function, so that function only ever sees the builder's own text and a
    /// translator keyed on it works (since 0.6.2). It makes a new TranslatedString and leaves the one it is given
    /// untouched, so a translator that caches its results or hands one object to several records never gets a line
    /// added twice. Every language the text holds gets the change, not only the nine in Localized.Languages.</summary>
    static TranslatedString Map(TranslatedString? t, Func<Language, string, string> f, string what)
    {
        if (t == null)
            throw new ArgumentException($"The text: function returned null for {what}; it must return a TranslatedString.");
        var copy = new TranslatedString(t.TargetLanguage);
        foreach (var (l, v) in t)
            if (v != null) copy.Set(l, f(l, v));
        return copy;
    }

    /// <summary>The text of <paramref name="t"/> in language <paramref name="l"/>, or its main text when it has none in
    /// that language (a text: function that fills fewer languages for a label than for the description).</summary>
    static string In(TranslatedString t, Language l) => t.TryLookup(l, out var v) && v != null ? v : t.String ?? "";

    /// <summary>A multi-choice option, the shape of Bethesda's own options (PEO_GPO_Diff_PlayerDamage in SFBGS007):
    /// a slider (TNAM 1) with GPOD min 0, max = choices - 1, step 1, the default index as its value, and one value row per
    /// choice: VOVS "{0}: Explain" (the game puts the label in {0}; an empty or blank Explain writes "{0}" alone), VORV = the
    /// index, RESN = the label, VORN = 0. The option's value is the chosen index (0, 1, 2 ...). The description gets one
    /// "{i}" line per choice (where the game shows each row's text) and the default line
    /// (<see cref="DefaultNote(string)"/>), both added after the text function, so it sees the description alone.
    /// Labels and explanations are the mod's own words and go through text:. An EditorID, at least 2 choices,
    /// a default in range and labels that are not blank and not the same as another (ignoring case and surrounding spaces) are required; a refusal leaves nothing in the plugin. key, text and formVersion
    /// work as in <see cref="Bool"/>.</summary>
    public static GameplayOption Choice(StarfieldMod mod, string editorId, string name, string description,
        IReadOnlyList<(string Label, string Explain)> choices, int defaultIndex,
        FormKey? key = null, Func<string, TranslatedString>? text = null, ushort? formVersion = Plugin.CkFormVersion)
    {
        RequireEditorId(editorId);
        ArgumentNullException.ThrowIfNull(choices);
        if (description == null) throw new ArgumentNullException(nameof(description), "The option description is null.");
        if (choices.Count < 2)
            throw new ArgumentException($"Option {editorId} has {choices.Count} choice(s); a choice option needs at least 2 (use Bool for on/off).", nameof(choices));
        if (defaultIndex < 0 || defaultIndex >= choices.Count)
            throw new ArgumentOutOfRangeException(nameof(defaultIndex), defaultIndex, $"Option {editorId}: the default must be a choice index from 0 to {choices.Count - 1}.");
        for (var i = 0; i < choices.Count; i++)
            if (string.IsNullOrWhiteSpace(choices[i].Label))
                throw new ArgumentException($"Option {editorId}: choice {i} has a blank label.", nameof(choices));
        // Two choices with the same label look the same on the slider, so the player can't tell them apart.
        for (var i = 1; i < choices.Count; i++)
            for (var j = 0; j < i; j++)
                if (string.Equals(choices[i].Label.Trim(), choices[j].Label.Trim(), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"Option {editorId}: choices {j} and {i} have the same label \"{choices[j].Label.Trim()}\" (ignoring case and surrounding spaces); each choice needs its own label.", nameof(choices));

        // The texts come first, so a refused one leaves no half-made option in the plugin.
        var nameText = NameText(mod, name, text, "the option name");
        var labels = choices.Select((c, i) => NameText(mod, c.Label, text, $"choice {i}'s label")).ToArray();
        var rows = choices.Select((c, i) => string.IsNullOrWhiteSpace(c.Explain)
            ? Localized.For(mod, "{0}")   // a fixed value, like the DISABLE/ENABLE rows: never sent to text:
            : Map(Localized.For(mod, c.Explain, text), (_, v) => "{0}: " + v, $"choice {i}'s explanation \"{c.Explain}\"")).ToArray();
        var placeholders = string.Concat(Enumerable.Range(0, choices.Count).Select(i => "\n\n{" + i + "}"));
        var descriptionText = Map(Localized.For(mod, description, text),
            (l, v) => v + placeholders + DefaultNote(In(labels[defaultIndex], l)), "the option description");

        var o = NewOption(mod, editorId, key, formVersion, nameText, descriptionText);
        o.Data = new FloatGameplayOptionData { Value1 = defaultIndex, Value2 = defaultIndex, Min = 0, Max = choices.Count - 1, Step = 1 };
        o.Rewards.Clear();
        for (var i = 0; i < choices.Count; i++)
            o.Rewards.Add(new GameplayOptionReward { Description = rows[i], SettingValue = i, Name = labels[i], RewardValue = 0f });
        if (key != null) mod.GameplayOptions.Add(o);
        return o;
    }

    /// <summary>A number option, the shape the Creation Kit writes for Ship Vendor Framework's counts: a slider (TNAM 1)
    /// with GPOD min, max, step, the default as its value, and one value row per step from min to max: VOVS empty,
    /// VORV = the value, RESN = the value as text ("5"; a fixed value that never goes through text:),
    /// VORN = 0. The option's value is the number itself. The description gets the default line
    /// (<see cref="DefaultNote(string)"/>) after the text function. An EditorID is required; min, max, step and the
    /// default must be whole numbers within <see cref="MaxNumberValue"/> (0.7.0 has no fractional steps); max - min
    /// must be a whole number of steps (2 to <see cref="MaxNumberRows"/> rows) and the default must sit on a step; a
    /// refusal leaves nothing in the plugin.
    /// key, text and formVersion work as in <see cref="Bool"/>.</summary>
    public static GameplayOption Number(StarfieldMod mod, string editorId, string name, string description,
        float min, float max, float step, float defaultValue,
        FormKey? key = null, Func<string, TranslatedString>? text = null, ushort? formVersion = Plugin.CkFormVersion)
    {
        RequireEditorId(editorId);
        if (description == null) throw new ArgumentNullException(nameof(description), "The option description is null.");
        // Whole numbers only (0.7.0): every row min + i * step is then exact as a float, as the game's slider positions
        // are, and its label is the plain number. Fractional steps gave float rounding in rows and labels.
        foreach (var (what, param, v) in new[] { ("min", nameof(min), min), ("max", nameof(max), max), ("step", nameof(step), step),
                     ("the default", nameof(defaultValue), defaultValue) })
            if (!float.IsFinite(v) || v != MathF.Round(v) || Math.Abs(v) > MaxNumberValue)
                throw new ArgumentException(FormattableString.Invariant(
                    $"Option {editorId}: {what} is {v}; a number option takes whole numbers from -{MaxNumberValue} to {MaxNumberValue}."), param);
        var (lo, hi, by, start) = ((long)min, (long)max, (long)step, (long)defaultValue);
        // The "Actual value" text gets the invariant number too (a float boxed as itself prints in the current culture).
        if (by <= 0) throw new ArgumentOutOfRangeException(nameof(step), Invariant(step), $"Option {editorId}: the step must be more than 0.");
        if (hi <= lo) throw new ArgumentException(FormattableString.Invariant($"Option {editorId}: max ({hi}) must be more than min ({lo})."), nameof(max));
        if ((hi - lo) % by != 0)
            throw new ArgumentException(FormattableString.Invariant($"Option {editorId}: max - min ({hi - lo}) is not a whole number of steps of {by}."), nameof(step));
        var rows = (hi - lo) / by + 1;
        if (rows > MaxNumberRows)
            throw new ArgumentException(FormattableString.Invariant($"Option {editorId}: min {lo} to max {hi} by {by} makes {rows} rows; the most is {MaxNumberRows}."), nameof(step));
        if (start < lo || start > hi || (start - lo) % by != 0)
            throw new ArgumentOutOfRangeException(nameof(defaultValue), Invariant(defaultValue), FormattableString.Invariant($"Option {editorId}: the default must be one of the steps from {lo} to {hi} by {by}."));

        var defaultRow = (int)((start - lo) / by);
        var values = Enumerable.Range(0, (int)rows).Select(i => (float)(lo + i * by)).ToArray();
        var labels = Enumerable.Range(0, (int)rows).Select(i => (lo + i * by).ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var nameText = NameText(mod, name, text, "the option name");
        var descriptionText = Map(Localized.For(mod, description, text), (_, v) => v + DefaultNote(labels[defaultRow]), "the option description");

        var o = NewOption(mod, editorId, key, formVersion, nameText, descriptionText);
        o.Data = new FloatGameplayOptionData { Value1 = values[defaultRow], Value2 = values[defaultRow], Min = lo, Max = hi, Step = by };
        o.Rewards.Clear();
        for (var i = 0; i < values.Length; i++)
            o.Rewards.Add(new GameplayOptionReward { Description = NoText(mod), SettingValue = values[i], Name = Localized.For(mod, labels[i]), RewardValue = 0f });
        if (key != null) mod.GameplayOptions.Add(o);
        return o;
    }

    /// <summary>Refuses a null or blank EditorID for Choice and Number (since 0.7.0): the option would be written
    /// without a name the Creation Kit, Papyrus properties and IdLock can find. Bool keeps its 0.6.x behavior.</summary>
    static void RequireEditorId(string editorId)
    {
        if (string.IsNullOrWhiteSpace(editorId))
            throw new ArgumentException("The option's EditorID is null or blank; give it a name such as \"MM_Option_Count\".", nameof(editorId));
    }

    /// <summary>The new option record with its EditorID, form version, name and description; the caller adds it to the
    /// plugin when key is set (AddNew already did otherwise), the same order as Bool.</summary>
    static GameplayOption NewOption(StarfieldMod mod, string editorId, FormKey? key, ushort? formVersion,
        TranslatedString nameText, TranslatedString descriptionText)
    {
        var o = key is { } k ? new GameplayOption(k, StarfieldRelease.Starfield) : mod.GameplayOptions.AddNew(editorId);
        o.EditorID = editorId;
        if (formVersion is { } fv) o.FormVersion = fv;
        o.Name = nameText;
        o.Description = descriptionText;
        return o;
    }

    /// <summary>The debug switch, off by default. shows = what the player sees, e.g. "My Mod's log lines on screen:
    /// the scan count and each change it makes"; the standard sentences about reporting problems follow it.</summary>
    public static GameplayOption Debug(StarfieldMod mod, string editorId, string shows,
        FormKey? key = null, Func<string, TranslatedString>? text = null, ushort? formVersion = Plugin.CkFormVersion) =>
        Bool(mod, editorId, DebugName,
            $"Shows {shows}. Set it to ENABLE when reporting a problem. The lines always go to the Papyrus log when Papyrus logging is on. " +
            "PC only: Xbox and PlayStation can't show debug lines.",
            false, key, text, formVersion);

    /// <summary>The mod's own options group, listing the options in this order. Create it after its options
    /// (the order every builder so far uses, which keeps their FormIDs).</summary>
    public static GameplayOptionsGroup Group(StarfieldMod mod, string editorId, string name, IEnumerable<IGameplayOptionGetter> options,
        FormKey? key = null, Func<string, TranslatedString>? text = null, ushort? formVersion = Plugin.CkFormVersion)
    {
        var nameText = NameText(mod, name, text, "the group name");   // first, so a refusal leaves no half-made group
        var g = key is { } k ? new GameplayOptionsGroup(k, StarfieldRelease.Starfield) : mod.GameplayOptionsGroups.AddNew(editorId);
        g.EditorID = editorId;
        if (formVersion is { } fv) g.FormVersion = fv;
        g.Name = nameText;
        var leaf = new GameplayOptionsGroupLeaf();
        foreach (var o in options) leaf.GameplayOptions.Add(o.ToLink<IGameplayOptionGetter>());
        g.Options = leaf;
        if (key != null) mod.GameplayOptionsGroups.Add(g);
        return g;
    }
}

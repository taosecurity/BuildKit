using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;
using Xunit;

namespace BuildKit.Tests;

public class EffectsTests
{
    static readonly FormLink<IMagicEffectGetter> Mgef = new(new FormKey(ModKey.FromFileName("Base.esm"), 0x123));

    [Fact]
    public void FixFillsEfifAndUniqueMuids()
    {
        var list = new List<Effect> { Effects.New(Mgef, 1), Effects.New(Mgef, 2), Effects.New(Mgef, 3) };
        list[2].MUID = 1;  // an entry copied from a master that already has MUID 1
        Effects.Fix(list);
        Assert.All(list, e => Assert.Equal(0, e.EFIF));
        Assert.Equal(3, list.Select(e => e.MUID).Distinct().Count());
    }

    [Fact]
    public void BareEntriesGetPositionPlusOne()
    {
        var bare = new List<Effect> { new() { BaseEffect = new FormLinkNullable<IMagicEffectGetter>(Mgef.FormKey) }, new() };
        Assert.Equal(2, Effects.Fix(bare));
        Assert.Equal((0, 1), (bare[0].EFIF, bare[0].MUID));
        Assert.Equal(2, bare[1].MUID);
        Assert.Equal(0, Effects.Fix(bare));
    }

    /// <summary>The EFIT bytes of a spell's one effect, as written to the plugin.</summary>
    static byte[] WrittenEfit(Effect effect)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = Plugin.New("Area.esm", PluginStyle.Full, "test", "test");
        effect.BaseEffect.SetTo(mod.MagicEffects.AddNew("AreaEffect").FormKey);
        mod.Spells.AddNew("AreaSpell").Effects.Add(effect);
        var path = PluginWriter.Write(mod, t.Path, game, Fixtures.NoGapCheck);
        return RawPlugin.Read(path).Records().Single(r => r.Type == "SPEL").Subrecords().Single(s => s.Sig == "EFIT").Data.ToArray();
    }

    // The game stores the area as a float (20 is 00 00 A0 41), between the magnitude and the duration.
    [Fact]
    public void AWholeNumberAreaIsWrittenAsAFloat() =>
        Assert.Equal("000020410000A04105000000", Convert.ToHexString(WrittenEfit(Effects.New(Mgef, magnitude: 10, area: 20, duration: 5))));

    [Theory]
    [InlineData(20f, "0000A041")]
    [InlineData(4.5f, "00009040")]
    [InlineData(0f, "00000000")]
    [InlineData(999_999f, "F0237449")]
    public void AnAreaIsWrittenAsAFloat(float area, string bytes) =>
        Assert.Equal(bytes, Convert.ToHexString(WrittenEfit(Effects.New(Mgef, 10, area, 5)))[8..16]);

    [Fact]
    public void AnEffectWithoutAnAreaHasAreaZero() =>
        Assert.Equal("000020410000000000000000", Convert.ToHexString(WrittenEfit(Effects.New(Mgef, 10))));

    // The bits were the way around the wrong area before 0.11.1, and they are what Mutagen gives for an effect it read.
    [Fact]
    public void TheBitsOfAnAreaAreRefused()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => Effects.New(Mgef, 10, area: BitConverter.SingleToInt32Bits(20f)));
        Assert.Equal("area", error.ParamName);
        Assert.Contains("Pass the area itself, such as 20", error.Message);
        var read = Effects.New(Mgef, 10, area: 20).Data!.Area;
        Assert.Throws<ArgumentOutOfRangeException>(() => Effects.New(Mgef, 10, read));
        Assert.Equal(read, Effects.New(Mgef, 10, BitConverter.Int32BitsToSingle(read)).Data!.Area);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(1_000_000f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void AnImpossibleAreaIsRefused(float area) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Effects.New(Mgef, 10, area));
}

public class GameplayOptionsTests
{
    [Fact]
    public void DebugOptionIsOffAndGroupedAfterItsOption()
    {
        var mod = Plugin.New("Options.esm", PluginStyle.Light, "test", "test");
        var dbg = GameplayOptions.Debug(mod, "OPT_Option_Debug", "Options' log lines on screen");
        var grp = GameplayOptions.Group(mod, "OPT_Options", "Options", [dbg]);
        Assert.True(dbg.Data is BoolGameplayOptionData { Value1: false, Value2: false });
        Assert.Equal(GameplayOptions.DebugName, dbg.Name?.String);
        Assert.EndsWith(GameplayOptions.DefaultNote(false), dbg.Description?.String);
        Assert.EndsWith("DISABLE</font>: Default value of this option.", dbg.Description?.String);
        Assert.EndsWith("ENABLE</font>: Default value of this option.", GameplayOptions.Bool(mod, "OPT_Option_On", "On", "Does it.", true).Description?.String);
        Assert.True(dbg.FormKey.ID < grp.FormKey.ID);
        var leaf = Assert.IsType<GameplayOptionsGroupLeaf>(grp.Options);
        Assert.Equal(dbg.FormKey, leaf.GameplayOptions.Single().FormKey);
        Assert.Equal(Plugin.CkFormVersion, dbg.FormVersion);
        Assert.Equal(Plugin.CkFormVersion, grp.FormVersion);
    }

    [Fact]
    public void FixedKeyIsUsed()
    {
        var mod = Plugin.New("Options.esm", PluginStyle.Light, "test", "test");
        var key = new FormKey(mod.ModKey, 0x9AB);
        var o = GameplayOptions.Bool(mod, "OPT_Option_X", "X", "Does X.", true, key);
        Assert.Equal(key, o.FormKey);
        Assert.Same(o, mod.GameplayOptions.Single());
        Assert.True(o.Data is BoolGameplayOptionData { Value1: true });
    }

    [Fact]
    public void OnOffOptionHasTheCreationKitValueRows()
    {
        // The field order and values the Creation Kit writes on an on/off option (no GPOD: that is for sliders).
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = Plugin.New("Rows.esm", PluginStyle.Light, "test", "test");
        GameplayOptions.Debug(mod, "OPT_Option_Debug", "lines");
        var path = PluginWriter.Write(mod, t.Path, game, Fixtures.NoGapCheck);
        var subs = BethesdaFieldsTests.Records(path).Single(r => r.Sig == "GPOF").Subs;
        Assert.Equal("EDID NNAM DNAM TNAM VNAM WNAM VOVS VORV RESN VORN VOVS VORV RESN VORN",
            string.Join(" ", subs.Select(s => s.Item1)));
        string Str(int i) => System.Text.Encoding.ASCII.GetString(subs[i].Item2).TrimEnd('\0');
        float F(int i) => BitConverter.ToSingle(subs[i].Item2);
        Assert.Equal(new byte[] { 0 }, subs[3].Item2);                      // TNAM: on/off
        Assert.Equal(("", 0f, "DISABLE", 0f), (Str(6), F(7), Str(8), F(9)));
        Assert.Equal(("", 1f, "ENABLE", 0f), (Str(10), F(11), Str(12), F(13)));
    }

    [Fact]
    public void AnEmptyRowDescriptionOnALocalizedPluginIsStringIdZero()
    {
        // As Bethesda's own localized options store it (SFBGS00D); before 0.10.0 each was an ID of an empty string.
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = Plugin.New("LocRows.esm", PluginStyle.Light, "test", "test", localized: true);
        GameplayOptions.Debug(mod, "OPT_Option_Debug", "lines");
        GameplayOptions.Number(mod, "OPT_Option_Count", "Count", "How many.", 1, 3, 1, 1);
        var path = PluginWriter.Write(mod, t.Path, game, Fixtures.NoGapCheck);
        var options = BethesdaFieldsTests.Records(path).Where(r => r.Sig == "GPOF").ToList();
        Assert.Equal([2, 3], options.Select(o => o.Subs.Count(s => s.Item1 == "VOVS")));
        foreach (var s in options.SelectMany(o => o.Subs))
        {
            if (s.Item1 == "VOVS") Assert.Equal(new byte[4], s.Item2);
            if (s.Item1 == "RESN") Assert.NotEqual(0u, BitConverter.ToUInt32(s.Item2));
        }
        using var back = game.OpenPlugin(path);
        Assert.Equal(["DISABLE", "ENABLE", "1", "2", "3"], back.GameplayOptions.SelectMany(o => o.Rewards).Select(r => r.Name!.String));
    }

    [Fact]
    public void BoolOptionHasOffThenOnRows()
    {
        var mod = Plugin.New("Options.esm", PluginStyle.Light, "test", "test");
        var o = GameplayOptions.Bool(mod, "OPT_Option_X", "X", "Does X.", false);
        Assert.Equal(2, o.Rewards.Count);
        Assert.Equal([0f, 1f], o.Rewards.Select(r => r.SettingValue));
    }

    [Fact]
    public void TheValueRowsNeverGoThroughTheBuildersTextFunction()
    {
        // A translator that knows only the mod's own strings must not be asked for DISABLE, ENABLE or "".
        var known = new Dictionary<string, string> { ["  Show Debug Messages (PC only)"] = "Debug" };
        TranslatedString Translate(string s) =>
            known.TryGetValue(s, out var v) ? Localized.Text(v) : s.StartsWith("Shows ") && !s.Contains("Default value of this option") ? Localized.Text(s) : throw new KeyNotFoundException(s);
        var mod = Plugin.New("LocRows.esm", PluginStyle.Light, "test", "test", localized: true);
        var o = GameplayOptions.Debug(mod, "OPT_Option_Debug", "lines", text: Translate);
        Assert.Equal("Debug", o.Name!.String);
        Assert.Equal(["DISABLE", "ENABLE"], o.Rewards.Select(r => r.Name!.String));
        Assert.All(o.Rewards, r => Assert.Equal(Localized.Languages.Length, r.Name!.NumLanguages));
    }

    [Fact]
    public void TheDefaultLineIsAppendedAfterTheTextFunctionInEveryLanguage()
    {
        var asked = new List<string>();
        TranslatedString Translate(string s) { asked.Add(s); return Localized.Text(s); }
        var mod = Plugin.New("LocNote.esm", PluginStyle.Light, "test", "test", localized: true);
        var o = GameplayOptions.Debug(mod, "OPT_Option_Debug", "lines", text: Translate);
        Assert.DoesNotContain(asked, a => a.Contains("Default value of this option"));
        Assert.Equal(Localized.Languages.Length, o.Description!.NumLanguages);
        foreach (var l in Localized.Languages)
        {
            Assert.True(o.Description.TryLookup(l, out var d));
            Assert.EndsWith("DISABLE</font>: Default value of this option.", d);
            Assert.Contains("Set it to ENABLE when reporting a problem.", d);
        }
    }

    [Fact]
    public void ACachingTranslatorGetsTheLineOnceAndKeepsItsOwnText()
    {
        // A translator that hands back the same object for the same text (a cache) must not have it changed.
        var cache = new Dictionary<string, TranslatedString>();
        TranslatedString Translate(string s) => cache.TryGetValue(s, out var t) ? t : cache[s] = Localized.Text(s);
        var mod = Plugin.New("LocCache.esm", PluginStyle.Light, "test", "test", localized: true);
        var a = GameplayOptions.Bool(mod, "OPT_A", "A", "Same text.", false, text: Translate);
        var b = GameplayOptions.Bool(mod, "OPT_B", "B", "Same text.", false, text: Translate);
        Assert.True(cache["Same text."].TryLookup(Mutagen.Bethesda.Strings.Language.German, out var cachedGerman));
        Assert.Equal("Same text.", cachedGerman);
        foreach (var o in new[] { a, b })
            foreach (var l in Localized.Languages)
            {
                Assert.True(o.Description!.TryLookup(l, out var d));
                Assert.EndsWith("DISABLE</font>: Default value of this option.", d);
                Assert.Single(System.Text.RegularExpressions.Regex.Matches(d!, "Default value of this option"));
            }
    }

    [Fact]
    public void ATextFunctionThatReturnsNullGetsAClearError()
    {
        var mod = Plugin.New("LocNull.esm", PluginStyle.Light, "test", "test", localized: true);
        var e = Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Bool(mod, "OPT_N", "N", "Unknown.", false, text: s => s == "N" ? Localized.Text("N") : null!));
        Assert.Contains("text: function returned null", e.Message);
    }

    [Fact]
    public void ATextFunctionThatReturnsNullForANameGetsAClearError()
    {
        var mod = Plugin.New("LocNullName.esm", PluginStyle.Light, "test", "test", localized: true);
        var e = Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Bool(mod, "OPT_N", "Name N", "Text.", false, text: s => s == "Name N" ? null! : Localized.Text(s)));
        Assert.Contains("option name \"Name N\"", e.Message);
        var o = GameplayOptions.Bool(mod, "OPT_M", "M", "Text.", false, text: Localized.Text);
        var g = Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Group(mod, "OPT_G", "Group G", [o], text: s => s == "Group G" ? null! : Localized.Text(s)));
        Assert.Contains("group name \"Group G\"", g.Message);
        // A refused name leaves no half-made option or group in the plugin.
        Assert.DoesNotContain(mod.GameplayOptions, x => x.EditorID == "OPT_N");
        Assert.DoesNotContain(mod.GameplayOptionsGroups, x => x.EditorID == "OPT_G");
    }

    [Fact]
    public void ANullNameIsRefusedAsNullNotBlamedOnTheTextFunction()
    {
        var mod = Plugin.New("PlainNullName.esm", PluginStyle.Light, "test", "test");
        var o = GameplayOptions.Bool(mod, "OPT_M", "M", "Text.", false);
        var e = Assert.Throws<ArgumentNullException>(() => GameplayOptions.Bool(mod, "OPT_N", null!, "Text.", false));
        Assert.Equal("name", e.ParamName);
        Assert.DoesNotContain("text: function", e.Message);
        var g = Assert.Throws<ArgumentNullException>(() => GameplayOptions.Group(mod, "OPT_G", null!, [o]));
        Assert.Contains("group name is null", g.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANullBoolDescriptionIsRefusedOnPlainAndLocalizedPlugins(bool localized)
    {
        // On a localized plugin, 0.6.3 wrote an option with an empty description instead of refusing it.
        var mod = Plugin.New("NullDescription.esm", PluginStyle.Light, "test", "test", localized);
        var e = Assert.Throws<ArgumentNullException>(() => GameplayOptions.Bool(mod, "OPT_N", "N", null!, false));
        Assert.Equal("description", e.ParamName);
        Assert.Empty(mod.GameplayOptions);
    }

    // ---- Choice and Number (0.7.0): Bethesda's slider shape, PEO_GPO_Diff_PlayerDamage and the CK's number rows ----

    static readonly (string Label, string Explain)[] Reaction =
        [("OFF", "Enemies ignore you."), ("SOMETIMES", "Enemies react now and then."), ("ALWAYS", "Enemies always react.")];

    const string Note = "<font color=\"#EDEDED\">{0}</font>: Default value of this option.";

    [Fact]
    public void ChoiceHasBethesdasSliderFieldsRowsAndPlaceholders()
    {
        var mod = Plugin.New("Choice.esm", PluginStyle.Light, "test", "test");
        var o = GameplayOptions.Choice(mod, "OPT_Option_Reaction", "Enemy Reaction", "How enemies react.", Reaction, 1);
        Assert.Same(o, mod.GameplayOptions.Single());
        Assert.Equal("OPT_Option_Reaction", o.EditorID);
        Assert.Equal(Plugin.CkFormVersion, o.FormVersion);
        Assert.Equal("Enemy Reaction", o.Name!.String);
        var d = Assert.IsType<FloatGameplayOptionData>(o.Data);
        Assert.Equal((1f, 1f, 0f, 2f, 1f), (d.Value1, d.Value2, d.Min, d.Max, d.Step));
        Assert.Equal("How enemies react.\n\n{0}\n\n{1}\n\n{2}\n\n" + string.Format(Note, "SOMETIMES"), o.Description!.String);
        Assert.Equal([0f, 1f, 2f], o.Rewards.Select(r => r.SettingValue));
        Assert.Equal(["OFF", "SOMETIMES", "ALWAYS"], o.Rewards.Select(r => r.Name!.String));
        Assert.Equal(["{0}: Enemies ignore you.", "{0}: Enemies react now and then.", "{0}: Enemies always react."],
            o.Rewards.Select(r => r.Description!.String));
        Assert.All(o.Rewards, r => Assert.Equal(0f, r.RewardValue));
        Assert.Equal(GameplayOptions.DefaultNote("SOMETIMES"), "\n\n" + string.Format(Note, "SOMETIMES"));
    }

    [Fact]
    public void ChoiceWithoutAnExplanationWritesThePlaceholderAlone()
    {
        var mod = Plugin.New("Choice.esm", PluginStyle.Light, "test", "test");
        var o = GameplayOptions.Choice(mod, "OPT_Option_Size", "Size", "Pick one.", [("SMALL", ""), ("LARGE", "Bigger.")], 0);
        Assert.Equal(["{0}", "{0}: Bigger."], o.Rewards.Select(r => r.Description!.String));
        Assert.EndsWith(string.Format(Note, "SMALL"), o.Description!.String);
        // An explanation of only spaces counts as none (it would show "SMALL:  " with a dangling colon).
        var blank = GameplayOptions.Choice(mod, "OPT_Option_Blank", "Size", "Pick one.", [("SMALL", "  "), ("LARGE", "Bigger.")], 0);
        Assert.Equal(["{0}", "{0}: Bigger."], blank.Rewards.Select(r => r.Description!.String));
    }

    [Fact]
    public void ChoiceWritesTheVanillaSubrecordOrder()
    {
        // PEO_GPO_Diff_PlayerDamage (SFBGS007 FE000041): EDID NNAM DNAM TNAM VNAM WNAM GPOD, then VOVS VORV RESN VORN per row.
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = Plugin.New("ChoiceRows.esm", PluginStyle.Light, "test", "test");
        GameplayOptions.Choice(mod, "OPT_Option_Reaction", "Enemy Reaction", "How enemies react.", Reaction, 2);
        var path = PluginWriter.Write(mod, t.Path, game, Fixtures.NoGapCheck);
        var rec = BethesdaFieldsTests.Records(path).Single(r => r.Sig == "GPOF");
        var subs = rec.Subs;
        Assert.Equal("EDID NNAM DNAM TNAM VNAM WNAM GPOD" + string.Concat(Enumerable.Repeat(" VOVS VORV RESN VORN", 3)),
            string.Join(" ", subs.Select(s => s.Item1)));
        string Str(int i) => System.Text.Encoding.ASCII.GetString(subs[i].Item2).TrimEnd('\0');
        float F(int i, int at = 0) => BitConverter.ToSingle(subs[i].Item2, at);
        Assert.Equal(new byte[] { 1 }, subs[3].Item2);                       // TNAM: slider
        Assert.Equal((4, 4, 12), (subs[4].Item2.Length, subs[5].Item2.Length, subs[6].Item2.Length));
        Assert.Equal((2f, 2f), (F(4), F(5)));                                // VNAM, WNAM: the default index
        Assert.Equal((0f, 2f, 1f), (F(6), F(6, 4), F(6, 8)));                // GPOD: min, max, step
        for (var i = 0; i < 3; i++)
        {
            var at = 7 + 4 * i;
            Assert.Equal(("{0}: " + Reaction[i].Explain, (float)i, Reaction[i].Label, 0f), (Str(at), F(at + 1), Str(at + 2), F(at + 3)));
            Assert.Equal((4, 4), (subs[at + 1].Item2.Length, subs[at + 3].Item2.Length));
        }
        Assert.Equal(Plugin.CkFormVersion, rec.FormVersion);
    }

    [Fact]
    public void ChoiceTextGoesThroughTheTextFunctionInEveryLanguageAndTheAddedLinesDoNot()
    {
        var asked = new List<string>();
        TranslatedString Translate(string s)
        {
            asked.Add(s);
            var t = new TranslatedString(Language.English, s);
            foreach (var l in Localized.Languages) t.Set(l, l == Language.English ? s : $"[{l}] {s}");
            return t;
        }
        using var tmp = new TempDir();
        using var game = new GameData(tmp.Path);
        var mod = Plugin.New("LocChoice.esm", PluginStyle.Light, "test", "test", localized: true);
        var o = GameplayOptions.Choice(mod, "OPT_Option_Reaction", "Enemy Reaction", "How enemies react.", Reaction, 0, text: Translate);
        Assert.Equal(["Enemy Reaction", "OFF", "SOMETIMES", "ALWAYS",
            "Enemies ignore you.", "Enemies react now and then.", "Enemies always react.", "How enemies react."], asked);
        foreach (var x in new[] { o.Name!, o.Description! }.Concat(o.Rewards.SelectMany(r => new[] { r.Name!, r.Description! })))
            Assert.Equal(Localized.Languages.Length, x.NumLanguages);
        Assert.True(o.Description!.TryLookup(Language.German, out var de));
        Assert.Equal("[German] How enemies react.\n\n{0}\n\n{1}\n\n{2}\n\n" + string.Format(Note, "[German] OFF"), de);
        Assert.True(o.Rewards[1].Description!.TryLookup(Language.French, out var fr));
        Assert.Equal("{0}: [French] Enemies react now and then.", fr);

        // Written and read back through the string tables, every language keeps its text.
        var path = PluginWriter.Write(mod, tmp.Path, game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(path);
        var r = back.GameplayOptions.Single();
        foreach (var l in Localized.Languages)
        {
            var p = l == Language.English ? "" : $"[{l}] ";
            Assert.True(r.Rewards[2].Name!.TryLookup(l, out var label));
            Assert.Equal(p + "ALWAYS", label);
            Assert.True(r.Description!.TryLookup(l, out var d));
            Assert.EndsWith(string.Format(Note, p + "OFF"), d);
        }
    }

    [Fact]
    public void ChoiceRefusesBadInputAndLeavesNothingBehind()
    {
        var mod = Plugin.New("BadChoice.esm", PluginStyle.Light, "test", "test");
        Assert.Contains("at least 2", Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Choice(mod, "OPT_A", "A", "Text.", [("ONLY", "x")], 0)).Message);
        Assert.Throws<ArgumentException>(() => GameplayOptions.Choice(mod, "OPT_A", "A", "Text.", [], 0));
        Assert.Equal("defaultIndex", Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameplayOptions.Choice(mod, "OPT_A", "A", "Text.", Reaction, 3)).ParamName);
        Assert.Throws<ArgumentOutOfRangeException>(() => GameplayOptions.Choice(mod, "OPT_A", "A", "Text.", Reaction, -1));
        Assert.Contains("choice 1 has a blank label", Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Choice(mod, "OPT_A", "A", "Text.", [("ON", "x"), (" ", "y")], 0)).Message);
        Assert.Throws<ArgumentException>(() => GameplayOptions.Choice(mod, "OPT_A", "A", "Text.", [("ON", "x"), (null!, "y")], 0));
        Assert.Throws<ArgumentNullException>(() => GameplayOptions.Choice(mod, "OPT_A", "A", "Text.", null!, 0));
        Assert.Equal("description", Assert.Throws<ArgumentNullException>(() =>
            GameplayOptions.Choice(mod, "OPT_A", "A", null!, Reaction, 0)).ParamName);
        Assert.Contains("choices 0 and 2 have the same label \"ON\"", Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Choice(mod, "OPT_A", "A", "Text.", [("ON", "x"), ("OFF", "y"), (" on ", "z")], 0)).Message);
        Assert.Equal("editorId", Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Choice(mod, null!, "A", "Text.", Reaction, 0)).ParamName);
        Assert.Equal("editorId", Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Choice(mod, " ", "A", "Text.", Reaction, 0)).ParamName);
        var loc = Plugin.New("BadChoiceLoc.esm", PluginStyle.Light, "test", "test", localized: true);
        Assert.Contains("choice 2's label \"ALWAYS\"", Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Choice(loc, "OPT_A", "A", "Text.", Reaction, 0, text: s => s == "ALWAYS" ? null! : Localized.Text(s))).Message);
        Assert.Contains("explanation \"Enemies ignore you.\"", Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Choice(loc, "OPT_A", "A", "Text.", Reaction, 0, text: s => s.StartsWith("Enemies ignore") ? null! : Localized.Text(s))).Message);
        Assert.Contains("option description", Assert.Throws<ArgumentException>(() =>
            GameplayOptions.Choice(loc, "OPT_A", "A", "Text.", Reaction, 0, text: s => s == "Text." ? null! : Localized.Text(s))).Message);
        Assert.Empty(mod.GameplayOptions);
        Assert.Empty(loc.GameplayOptions);
    }

    [Fact]
    public void ChoiceAndNumberUseAFixedKeyAndOtherwiseTheNextFreeOne()
    {
        var mod = Plugin.New("Keys.esm", PluginStyle.Light, "test", "test");
        var key = new FormKey(mod.ModKey, 0x9AB);
        var c = GameplayOptions.Choice(mod, "OPT_C", "C", "Text.", Reaction, 0, key);
        var n = GameplayOptions.Number(mod, "OPT_N", "N", "Text.", 0, 4, 1, 2, new FormKey(mod.ModKey, 0x9AC));
        var free = GameplayOptions.Choice(mod, "OPT_Free", "F", "Text.", Reaction, 0);
        Assert.Equal(key, c.FormKey);
        Assert.Equal(0x9ACu, n.FormKey.ID);
        Assert.Equal(3, mod.GameplayOptions.Count);
        Assert.DoesNotContain(free.FormKey.ID, new[] { 0x9ABu, 0x9ACu });
        Assert.Same(c, mod.GameplayOptions.Single(o => o.EditorID == "OPT_C"));
    }

    [Fact]
    public void NumberHasTheCreationKitNumberRows()
    {
        var mod = Plugin.New("Number.esm", PluginStyle.Light, "test", "test");
        var o = GameplayOptions.Number(mod, "OPT_Option_Wait", "Wait Time", "Seconds to wait.", 5, 15, 5, 10);
        var d = Assert.IsType<FloatGameplayOptionData>(o.Data);
        Assert.Equal((10f, 10f, 5f, 15f, 5f), (d.Value1, d.Value2, d.Min, d.Max, d.Step));
        Assert.Equal("Seconds to wait.\n\n" + string.Format(Note, "10"), o.Description!.String);
        Assert.Equal([5f, 10f, 15f], o.Rewards.Select(r => r.SettingValue));
        Assert.Equal(["5", "10", "15"], o.Rewards.Select(r => r.Name!.String));
        Assert.All(o.Rewards, r => Assert.Equal(("", 0f), (r.Description!.String, r.RewardValue)));

        // A range that crosses zero: every row and label is exact (whole numbers only since 0.7.0).
        var signed = GameplayOptions.Number(mod, "OPT_Option_Signed", "Signed", "Balance.", -10, 10, 2, 0);
        Assert.Equal(11, signed.Rewards.Count);
        Assert.Equal((0f, "0"), (signed.Rewards[5].SettingValue, signed.Rewards[5].Name!.String));
        Assert.Equal(0f, ((FloatGameplayOptionData)signed.Data!).Value1);
        Assert.EndsWith(string.Format(Note, "0"), signed.Description!.String);
        Assert.Equal(["-10", "-8", "-2", "2", "10"], new[] { 0, 1, 4, 6, 10 }.Select(i => signed.Rewards[i].Name!.String));

        // Up to 16,777,216 a float holds every whole number exactly: every row distinct and on the slider, labels plain.
        var big = GameplayOptions.Number(mod, "OPT_Option_Big", "Big", "Large.", 16777210, 16777216, 1, 16777213);
        Assert.Equal([16777210f, 16777211f, 16777212f, 16777213f, 16777214f, 16777215f, 16777216f], big.Rewards.Select(r => r.SettingValue));
        Assert.Equal("16777216", big.Rewards[^1].Name!.String);
        Assert.Equal(16777213f, ((FloatGameplayOptionData)big.Data!).Value1);
    }

    [Fact]
    public void NumberWritesTheCreationKitSubrecordOrder()
    {
        // Ship Vendor Framework's CK-made counts: GPOD, then VOVS (empty) VORV (the value) RESN (the value as text) VORN 0.
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = Plugin.New("NumberRows.esm", PluginStyle.Light, "test", "test");
        GameplayOptions.Number(mod, "OPT_Option_Count", "Count", "How many.", 0, 3, 1, 2);
        var path = PluginWriter.Write(mod, t.Path, game, Fixtures.NoGapCheck);
        var subs = BethesdaFieldsTests.Records(path).Single(r => r.Sig == "GPOF").Subs;
        Assert.Equal("EDID NNAM DNAM TNAM VNAM WNAM GPOD" + string.Concat(Enumerable.Repeat(" VOVS VORV RESN VORN", 4)),
            string.Join(" ", subs.Select(s => s.Item1)));
        float F(int i, int at = 0) => BitConverter.ToSingle(subs[i].Item2, at);
        Assert.Equal(new byte[] { 1 }, subs[3].Item2);
        Assert.Equal((2f, 2f, 0f, 3f, 1f), (F(4), F(5), F(6), F(6, 4), F(6, 8)));
        for (var i = 0; i < 4; i++)
        {
            var at = 7 + 4 * i;
            Assert.Equal(new byte[] { 0 }, subs[at].Item2);                  // VOVS: empty text, as the CK writes it
            Assert.Equal(((float)i, $"{i}\0", 0f), (F(at + 1), System.Text.Encoding.ASCII.GetString(subs[at + 2].Item2), F(at + 3)));
        }
    }

    [Fact]
    public void NumberTextGoesThroughTheTextFunctionButItsLabelsDoNot()
    {
        var asked = new List<string>();
        TranslatedString Translate(string s) { asked.Add(s); return Localized.Text(s); }
        var mod = Plugin.New("LocNumber.esm", PluginStyle.Light, "test", "test", localized: true);
        var o = GameplayOptions.Number(mod, "OPT_Option_Count", "Count", "How many.", 1, 3, 1, 1, text: Translate);
        Assert.Equal(["Count", "How many."], asked);
        Assert.All(o.Rewards, r => Assert.Equal(Localized.Languages.Length, r.Name!.NumLanguages));
        foreach (var l in Localized.Languages)
        {
            Assert.True(o.Description!.TryLookup(l, out var d));
            Assert.Equal("How many.\n\n" + string.Format(Note, "1"), d);
        }
    }

    [Fact]
    public void NumberRefusesBadRangesAndLeavesNothingBehind()
    {
        var mod = Plugin.New("BadNumber.esm", PluginStyle.Light, "test", "test");
        Assert.Equal("step", Assert.Throws<ArgumentOutOfRangeException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 10, 0, 5)).ParamName);
        Assert.Throws<ArgumentOutOfRangeException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 10, -1, 5));
        Assert.Contains("must be more than min", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 5, 5, 1, 5)).Message);
        Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 10, 0, 1, 5));
        Assert.Contains("whole number of steps", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 10, 3, 3)).Message);
        Assert.Equal("defaultValue", Assert.Throws<ArgumentOutOfRangeException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 10, 2, 5)).ParamName);
        Assert.Throws<ArgumentOutOfRangeException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 10, 2, 12));
        Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, float.NaN, 1, 0));
        Assert.Contains("the most is 256", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 1000, 1, 0)).Message);
        Assert.Throws<ArgumentNullException>(() => GameplayOptions.Number(mod, "OPT_A", "A", null!, 0, 10, 1, 0));
        Assert.Throws<ArgumentNullException>(() => GameplayOptions.Number(mod, "OPT_A", null!, "T.", 0, 10, 1, 0));
        Assert.Equal("editorId", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, null!, "A", "T.", 0, 10, 1, 0)).ParamName);
        Assert.Equal("editorId", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "", "A", "T.", 0, 10, 1, 0)).ParamName);
        // Whole numbers only, within the float's exact range (fractional steps gave float rounding in rows and labels).
        Assert.Contains("step is 0.1; a number option takes whole numbers", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", -1, 1, 0.1f, 0)).Message);
        Assert.Contains("min is 0.5", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0.5f, 5, 1, 1)).Message);
        Assert.Contains("the default is 2.5", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 5, 1, 2.5f)).Message);
        Assert.Contains("from -16777216 to 16777216", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 99999990, 100000000, 1, 99999990)).Message);
        Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 1e30f, 1e29f, 0));
        Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 10, float.PositiveInfinity, 0));
        // Numbers in messages use the invariant culture, even on a German Windows.
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try
        {
            Assert.Contains("step is 0.5;", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 5, 0.5f, 0)).Message);
            // Swedish writes a minus sign (U+2212), not "-": the "Actual value" text is invariant too (0.8.0).
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("sv-SE");
            Assert.Contains("Actual value was -1.", Assert.Throws<ArgumentOutOfRangeException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 10, -1, 5)).Message);
            Assert.Contains("Actual value was -2.", Assert.Throws<ArgumentOutOfRangeException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 10, 2, -2)).Message);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
        // The whole-number refusal names the parameter (0.8.0).
        Assert.Equal("min", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0.5f, 5, 1, 1)).ParamName);
        Assert.Equal("max", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, float.NaN, 1, 0)).ParamName);
        Assert.Equal("step", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", -1, 1, 0.1f, 0)).ParamName);
        Assert.Equal("defaultValue", Assert.Throws<ArgumentException>(() => GameplayOptions.Number(mod, "OPT_A", "A", "T.", 0, 5, 1, 2.5f)).ParamName);
        Assert.Empty(mod.GameplayOptions);
        // 256 rows is the most allowed.
        Assert.Equal(GameplayOptions.MaxNumberRows, GameplayOptions.Number(mod, "OPT_Max", "M", "T.", 0, 255, 1, 0).Rewards.Count);
    }

    [Fact]
    public void BoolIsUnchangedByTheNewOptions()
    {
        // The on/off shape every released builder depends on: still no GPOD, the bool data and the DISABLE/ENABLE rows.
        var mod = Plugin.New("Same.esm", PluginStyle.Light, "test", "test");
        var o = GameplayOptions.Bool(mod, "OPT_B", "B", "Does B.", false);
        Assert.IsType<BoolGameplayOptionData>(o.Data);
        Assert.Equal("Does B." + GameplayOptions.DefaultNote(false), o.Description!.String);
    }
}

public class PluginTests
{
    [Theory]
    [InlineData(PluginStyle.Light, 0x800u, 0xFFFu)]
    [InlineData(PluginStyle.Medium, 0x800u, 0xFFFFu)]
    [InlineData(PluginStyle.Full, 0x800u, 0xFFFFFFu)]
    public void IdRanges(PluginStyle style, uint first, uint last) => Assert.Equal((first, last), Plugin.IdRange(style));

    [Theory]
    [InlineData(PluginStyle.Light)]
    [InlineData(PluginStyle.Medium)]
    [InlineData(PluginStyle.Full)]
    public void NewSetsMasterFlagAndStyle(PluginStyle style)
    {
        var mod = Plugin.New("P.esm", style, "me", "desc");
        Assert.True(mod.ModHeader.Flags.HasFlag(StarfieldModHeader.HeaderFlag.Master));
        Assert.Equal(style, Plugin.StyleOf(mod));
        Assert.Equal(Plugin.CkFormVersion, mod.ModHeader.FormVersion);
        Assert.Equal(("me", "desc"), (mod.ModHeader.Author, mod.ModHeader.Description));
    }

    [Fact]
    public void LocalizedTextHasEveryLanguage()
    {
        var t = Localized.Text("hello");
        Assert.All(Localized.Languages, l => Assert.True(t.TryLookup(l, out var s) && s == "hello"));
    }

    [Fact]
    public void LocalizedForFollowsThePluginAndTheTextFunction()
    {
        var plain = Plugin.New("Plain.esm", PluginStyle.Light, "test", "plain");
        var p = Localized.For(plain, "hello");
        Assert.Equal(1, p.NumLanguages);
        Assert.Equal("hello", p.String);

        var loc = Plugin.New("Loc.esm", PluginStyle.Light, "test", "localized", localized: true);
        var l = Localized.For(loc, "hello");
        Assert.Equal(Localized.Languages.Length, l.NumLanguages);
        Assert.All(Localized.Languages, lang => Assert.True(l.TryLookup(lang, out var s) && s == "hello"));

        // The builder's own text: function wins on both kinds of plugin.
        TranslatedString Shout(string s) => s.ToUpperInvariant();
        Assert.Equal("HELLO", Localized.For(plain, "hello", Shout).String);
        Assert.Equal("HELLO", Localized.For(loc, "hello", text: Shout).String);
        Assert.Equal(1, Localized.For(loc, "hello", Shout).NumLanguages);

        // A builder that holds its mod as the interface type compiles and gets the same answer.
        IStarfieldModGetter asInterface = loc;
        Assert.Equal(Localized.Languages.Length, Localized.For(asInterface, "hello").NumLanguages);
    }
}

public class IdLockTests
{
    [Fact]
    public void ARetiredFormIdStaysInTheLockAndIsNeverGivenAgain()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        IdLock.Apply(Synthetic(PluginStyle.Light, "A", "B", "C"), lockPath);   // 800, 801, 802
        void Retire(params string[] left)
        {
            var mod = Synthetic(PluginStyle.Light, left);
            IdLock.ApplyAndRetire(mod, lockPath, IdLock.Removed(mod, lockPath));
        }
        Retire("A", "C");
        Assert.Equal("{\n  \"A\": \"800\",\n  \"C\": \"802\",\n  \"retired:801\": \"B\"\n}\n", File.ReadAllText(lockPath).ReplaceLineEndings("\n"));

        // Mutagen gives the second record 801, a retired number.
        var next = Synthetic(PluginStyle.Light, "A", "D", "C");
        Assert.Equal((3, 1), IdLock.Apply(next, lockPath) is var r ? (r.Locked, r.Added) : default);
        Assert.Equal([0x800u, 0x802u, 0x803u], next.EnumerateMajorRecords().Select(r => r.FormKey.ID).Order());

        // A record with the old name is a new record too, and its number can be retired in its turn.
        var back = Synthetic(PluginStyle.Light, "A", "B", "C", "D");
        IdLock.Apply(back, lockPath);
        Assert.Equal(0x804u, back.EnumerateMajorRecords().Single(r => r.EditorID == "B").FormKey.ID);
        Retire("A", "C", "D");
        var locked = File.ReadAllText(lockPath);
        Assert.Contains("\"retired:801\": \"B\"", locked);
        Assert.Contains("\"retired:804\": \"B\"", locked);
        Assert.Empty(IdLock.Removed(Synthetic(PluginStyle.Light, "A", "C", "D"), lockPath));   // a retired one isn't missing
        Assert.Equal(0, IdLock.Apply(Synthetic(PluginStyle.Light, "A", "C", "D"), lockPath) is var same ? same.Added : -1);
    }

    /// <summary>README.md: a builder adds records of its own after a Build that has a lock file, and keeps them in a second file.</summary>
    [Fact]
    public void WhatBuildGivesUpIsGivenUpInASecondLockFileToo()
    {
        using var t = new TempDir();
        string ids = Path.Combine(t.Path, "ids.lock.json"), early = Path.Combine(t.Path, "early.lock.json"), late = Path.Combine(t.Path, "late.lock.json");
        StarfieldMod Build(string? second, params string[] names)
        {
            var mod = Synthetic(PluginStyle.Light, names);
            IdLock.ApplyAndRetire(mod, ids, IdLock.Removed(mod, ids));
            if (second == null) return mod;
            mod.Globals.AddNew("Z_Mine");
            IdLock.Apply(mod, second);
            return mod;
        }
        string[] Retired(string file) => File.ReadAllLines(file).Where(l => l.Contains(IdLock.Retired)).Select(l => l.Trim(' ', ',')).ToArray();

        Assert.Equal(0x801u, Id(Build(early, "A"), "Z_Mine"));
        Assert.Equal((0x801u, 0x802u), Build(early, "A", "B") is var two ? (Id(two, "Z_Mine"), Id(two, "B")) : default);   // ids.lock.json has 801 for B

        // B is given up. Each file retires the number that it had for B, and a file made later takes over what is retired.
        Build(early, "A");
        Assert.Equal(["\"retired:801\": \"B\"", "\"retired:802\": \"B\""], Retired(ids).Concat(Retired(early)));
        Assert.Equal(0x802u, Id(Build(late, "A"), "Z_Mine"));
        Assert.Equal(["\"retired:801\": \"B\""], Retired(late));

        // ids.lock.json gives C the number 802, which Z_Mine has in one file and B had in the other.
        Assert.Equal((0x803u, 0x801u), Build(early, "A", "C") is var a ? (Id(a, "C"), Id(a, "Z_Mine")) : default);
        Assert.Equal((0x803u, 0x802u), Build(late, "A", "C") is var b ? (Id(b, "C"), Id(b, "Z_Mine")) : default);
        Assert.Equal(["\"retired:801\": \"B\""], Retired(late));
    }

    [Fact]
    public void SaysHowManyRecordsFitAndWritesNothing()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        File.WriteAllText(lockPath, "{ \"retired:801\": \"Old\" }");
        var names = Enumerable.Range(0, 2048).Select(n => $"R{n}").ToArray();
        Assert.Equal("this plugin has room for 2048 records, and the build has 2048 (FormIDs given up: 1). Fix: put some of them in a second plugin; each ship of a ship file is 4 records",
            Assert.Throws<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, names), lockPath)).Message);
        Assert.Equal("{ \"retired:801\": \"Old\" }", File.ReadAllText(lockPath));
        Assert.Equal(2047, IdLock.Apply(Synthetic(PluginStyle.Light, names[1..]), lockPath).Locked);
    }

    [Theory]
    [InlineData("{ \"A\": \"800\", \"retired:800\": \"Old\" }", "also lists as retired: A=800")]
    [InlineData("{ \"A\": \"800\", \"retired:xyz\": \"Old\" }", "\"retired:xyz\" has the ID \"xyz\", which is not a hex number")]
    [InlineData("{ \"A\": \"800\", \"retired:FE000801\": \"Old\" }", "retired IDs outside 800-FFF in")]
    [InlineData("{ \"A\": \"800\", \"retired:FE000801\": \"Old\" }", "retired:FE000801 (Old). Fix: write the number as the lock file had it for the live record, such as retired:801")]
    public void ALockWithAWrongRetiredFormIdIsRefused(string text, string why)
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        File.WriteAllText(lockPath, text);
        Assert.Contains(why, Assert.ThrowsAny<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "A"), lockPath)).Message);
        Assert.Equal(text, File.ReadAllText(lockPath));
    }

    [Fact]
    public void AnIdLockThatCannotBeWrittenKeepsTheOldFile()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        IdLock.Apply(Synthetic(PluginStyle.Light, "A"), lockPath);
        Assert.Equal([lockPath], Directory.GetFileSystemEntries(t.Path));   // no temporary file stays
        if (OperatingSystem.IsWindows())   // Linux replaces a file that another program has open
        {
            var old = File.ReadAllText(lockPath);
            using (new FileStream(lockPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Throws<IOException>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "A", "B"), lockPath));
            Assert.Equal(old, File.ReadAllText(lockPath));
        }
        var folder = t.Sub("folder");   // no file can take a folder's place, on either system
        Assert.Contains($"the ID lock {folder} couldn't be written", Assert.Throws<IOException>(() => IdLock.Replace(folder, [1])).Message);
        Assert.True(Directory.Exists(folder));
        Assert.Equal(new[] { folder, lockPath }.Order(), Directory.GetFileSystemEntries(t.Path).Order());   // no temporary file stays
    }

    [Fact]
    public void WritingTheIdLockChangesNoFileBesideIt()
    {
        // In a stranger's project a link named ids.lock.json.tmp made a Linux build write over the file it pointed at (up to 0.13.0).
        using var t = new TempDir();
        string lockPath = Path.Combine(t.Path, "ids.lock.json"), mine = Path.Combine(t.Path, "mine.txt"), beside = lockPath + ".tmp";
        File.WriteAllText(mine, "mine");
        if (OperatingSystem.IsWindows()) File.WriteAllText(beside, "mine");   // a link needs more rights there
        else File.CreateSymbolicLink(beside, mine);
        IdLock.Apply(Synthetic(PluginStyle.Light, "A"), lockPath);
        Assert.Contains("\"A\"", File.ReadAllText(lockPath));
        Assert.Equal("mine", File.ReadAllText(mine));
        Assert.Equal("mine", File.ReadAllText(beside));
        Assert.Equal(3, Directory.GetFiles(t.Path).Length);
    }

    [Fact]
    public void AnIdLockThatCannotBePutBackHidesNoError()
    {
        using var t = new TempDir();
        string lockPath = Path.Combine(t.Path, "ids.lock.json"), plugin = Path.Combine(t.Path, "Lock.esm");
        IdLock.Apply(Synthetic(PluginStyle.Light, "A"), lockPath);
        var (said, before) = (new StringWriter(), Console.Error);
        Console.SetError(said);
        try
        {
            using var ids = new IdLockGuard(lockPath, plugin);
            File.Delete(lockPath);
            Directory.CreateDirectory(lockPath);
        }
        finally { Console.SetError(before); }
        Assert.Contains($"the ID lock {lockPath} couldn't be put back as it was", said.ToString());
    }

    static StarfieldMod Synthetic(PluginStyle style, params string[] edids)
    {
        var m = Plugin.New("Lock.esm", style, "test", "test");
        foreach (var e in edids) m.Globals.AddNew(e);
        return m;
    }

    static uint Id(StarfieldMod m, string e) => m.Globals.Single(g => g.EditorID == e).FormKey.ID;

    [Fact]
    public void LockKeepsIdsAcrossReorderAndAddsNewRecords()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        var first = Synthetic(PluginStyle.Light, "A", "B", "C");
        var r1 = IdLock.Apply(first, lockPath);
        Assert.Equal((3, 3, 0), (r1.Locked, r1.Added, r1.Moved));

        var reordered = Synthetic(PluginStyle.Light, "C", "NEW", "A", "B");
        var r2 = IdLock.Apply(reordered, lockPath);
        foreach (var e in new[] { "A", "B", "C" }) Assert.Equal(Id(first, e), Id(reordered, e));
        Assert.Equal(0x803u, Id(reordered, "NEW"));
        Assert.Equal(1, r2.Added);
        Assert.True(reordered.ModHeader.Stats.NextFormID > 0x803);
    }

    static StarfieldMod WithCell(bool extraFirst)
    {
        var m = Plugin.New("Lock.esm", PluginStyle.Light, "test", "test");
        if (extraFirst) m.Globals.AddNew("AddedLater");
        var misc = m.MiscItems.AddNew("Misc");
        var cell = new Cell(m) { EditorID = "Cell", Flags = Cell.Flag.IsInteriorCell };
        cell.Temporary.Add(new PlacedObject(m) { EditorID = "Ref", Base = new FormLinkNullable<IPlaceableObjectGetter>(misc.FormKey) });
        m.Cells.Add(new CellBlock
        {
            GroupType = GroupTypeEnum.InteriorCellBlock,
            SubBlocks = [new CellSubBlock { GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = [cell] }],
        });
        return m;
    }

    [Fact]
    public void LockMovesCellsAndTheirReferences()
    {
        // 0.5.0 threw "Unknown major record type" when a cell or a record inside another had to move back.
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        var first = WithCell(false);
        IdLock.Apply(first, lockPath);
        var ids = first.EnumerateMajorRecords().ToDictionary(r => r.EditorID!, r => r.FormKey.ID);
        var later = WithCell(true);
        Assert.True(IdLock.Apply(later, lockPath).Moved > 0);
        var cell = later.Cells.Single().SubBlocks.Single().Cells.Single();
        Assert.Equal(ids["Cell"], cell.FormKey.ID);
        var placed = (IPlacedObjectGetter)cell.Temporary.Single();
        Assert.Equal(ids["Ref"], placed.FormKey.ID);
        Assert.Equal(ids["Misc"], placed.Base.FormKey.ID);
    }

    static StarfieldMod WithOverrideCell(bool extraFirst)
    {
        var m = Plugin.New("Lock.esm", PluginStyle.Light, "test", "test");
        if (extraFirst) m.Globals.AddNew("AddedLater");
        var misc = m.MiscItems.AddNew("Misc");
        // An override of a vanilla interior cell, holding our own reference, and our own worldspace with its top cell.
        var vanilla = new Cell(FormKey.Factory("0ABCDE:Starfield.esm"), StarfieldRelease.Starfield) { Flags = Cell.Flag.IsInteriorCell };
        vanilla.Temporary.Add(new PlacedObject(m) { EditorID = "Ref", Base = new FormLinkNullable<IPlaceableObjectGetter>(misc.FormKey) });
        m.Cells.Add(new CellBlock
        {
            GroupType = GroupTypeEnum.InteriorCellBlock,
            SubBlocks = [new CellSubBlock { GroupType = GroupTypeEnum.InteriorCellSubBlock, Cells = [vanilla] }],
        });
        var world = m.Worldspaces.AddNew("World");
        world.TopCell = new Cell(m) { EditorID = "TopCell" };
        return m;
    }

    [Fact]
    public void LockMovesOwnRecordsInOverridesAndSingleRecordFields()
    {
        // Round 1 review: an own reference in an override cell, and a worldspace's top cell, still threw.
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        var first = WithOverrideCell(false);
        IdLock.Apply(first, lockPath);
        var ids = first.EnumerateMajorRecords().Where(r => r.FormKey.ModKey == first.ModKey).ToDictionary(r => r.EditorID!, r => r.FormKey.ID);
        var later = WithOverrideCell(true);
        Assert.True(IdLock.Apply(later, lockPath).Moved > 0);
        var cell = later.Cells.Single().SubBlocks.Single().Cells.Single();
        Assert.Equal(ids["Ref"], cell.Temporary.Single().FormKey.ID);
        var world = later.Worldspaces.Single();
        Assert.Equal(ids["World"], world.FormKey.ID);
        Assert.Equal(ids["TopCell"], world.TopCell!.FormKey.ID);
    }

    static StarfieldMod WithWeaponMod(bool extraFirst)
    {
        var m = Plugin.New("Lock.esm", PluginStyle.Light, "test", "test");
        if (extraFirst) m.Globals.AddNew("AddedLater");
        m.ObjectModifications.Add(new WeaponModification(m) { EditorID = "ExampleScopeMod" });
        return m;
    }

    [Fact]
    public void LockMovesAWeaponModificationWithoutLeavingTheOriginal()
    {
        // Fixed in 0.6.3: a WeaponModification (a subtype in the shared OMOD group) moved to its locked ID was said
        // to stay in place too, so two records shared an ID.
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        var first = WithWeaponMod(false);
        IdLock.Apply(first, lockPath);
        var lockedId = first.ObjectModifications.Single().FormKey.ID;

        var later = WithWeaponMod(true);   // the global takes the OMOD's old ID, so the OMOD must move back
        Assert.NotEqual(lockedId, later.ObjectModifications.Single().FormKey.ID);
        Assert.True(IdLock.Apply(later, lockPath).Moved > 0);

        var omod = Assert.Single(later.ObjectModifications);
        Assert.IsType<WeaponModification>(omod);
        Assert.Equal(lockedId, omod.FormKey.ID);
        var own = later.EnumerateMajorRecords().Where(r => r.FormKey.ModKey == later.ModKey).ToList();
        Assert.Equal(own.Count, own.Select(r => r.FormKey.ID).Distinct().Count());
        Assert.Single(own, r => r.EditorID == "ExampleScopeMod");

        // The written plugin reads back with one record per ID too.
        using var game = new GameData(t.Path);
        var path = PluginWriter.Write(later, t.Sub("out"), game, Fixtures.NoGapCheck);
        using var back = StarfieldMod.CreateFromBinaryOverlay(path, StarfieldRelease.Starfield);
        var read = back.EnumerateMajorRecords().ToList();
        Assert.Equal(read.Count, read.Select(r => r.FormKey).Distinct().Count());
        Assert.Equal(lockedId, Assert.Single(back.ObjectModifications).FormKey.ID);
    }

    [Fact]
    public void MissingLockedRecordStopsTheBuild()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        IdLock.Apply(Synthetic(PluginStyle.Light, "A", "B", "C"), lockPath);
        Assert.Throws<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "A", "B"), lockPath));
    }

    [Fact]
    public void CheckOnlyRefusesChangesAndWritesNothing()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        IdLock.Apply(Synthetic(PluginStyle.Light, "A", "B"), lockPath);
        var before = File.ReadAllText(lockPath);
        Assert.Throws<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "A", "B", "NEW"), lockPath, update: false));
        var same = IdLock.Apply(Synthetic(PluginStyle.Light, "A", "B"), lockPath, update: false);
        Assert.Equal(2, same.Locked);
        Assert.Equal(before, File.ReadAllText(lockPath));
    }

    [Fact]
    public void TheCommittedLockMovesRecordsToTheirLockedIdsAndIsNotWritten()
    {
        // A real mod's release build (2026-12-29): records added in the middle move the later ones, so update: false stops there.
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        File.WriteAllText(lockPath, "{\"First\":\"800\",\"Second\":\"801\",\"New\":\"802\"}");   // not as BuildKit formats it, so a write would show
        var before = File.ReadAllText(lockPath);
        Assert.Throws<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "First", "New", "Second"), lockPath, update: false));

        var mod = Synthetic(PluginStyle.Light, "First", "New", "Second");
        var ids = IdLock.ApplyCommitted(mod, lockPath);
        Assert.Equal((3, 0, 2, false), (ids.Locked, ids.Added, ids.Moved, ids.NewFile));
        Assert.Equal([("First", 0x800u), ("New", 0x802u), ("Second", 0x801u)], mod.Globals.Select(g => (g.EditorID!, g.FormKey.ID)).Order());
        Assert.Equal(before, File.ReadAllText(lockPath));
    }

    [Fact]
    public void TheCommittedLockStopsWithoutAFileOrWithARecordThatItDoesNotHave()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        var missing = Assert.Throws<FileNotFoundException>(() => IdLock.ApplyCommitted(Synthetic(PluginStyle.Light, "A"), lockPath));
        Assert.Contains($"there is no ID lock at {lockPath}. Fix: ", missing.Message);
        Assert.False(File.Exists(lockPath));

        IdLock.Apply(Synthetic(PluginStyle.Light, "A", "B"), lockPath);
        var before = File.ReadAllText(lockPath);
        var mod = Synthetic(PluginStyle.Light, "NEW", "A", "B");
        var e = Assert.Throws<Exception>(() => IdLock.ApplyCommitted(mod, lockPath));
        Assert.Contains($"{lockPath} has no FormID for 1 of the build's 3 records (NEW). Fix: ", e.Message);
        Assert.Equal([0x800u, 0x801u, 0x802u], mod.Globals.Select(g => g.FormKey.ID).Order());   // nothing was moved
        Assert.Equal("NEW", mod.Globals.Single(g => g.FormKey.ID == 0x800).EditorID);
        Assert.Equal(before, File.ReadAllText(lockPath));
    }

    [Fact]
    public void TheSummarySaysWhenTheLockFileIsNewAndWhereItWasLookedFor()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        var first = IdLock.Apply(Synthetic(PluginStyle.Light, "A"), lockPath);
        Assert.True(first.NewFile);
        Assert.Equal($"ID lock: 1 records, 1 new, 0 moved back to their locked IDs (a new file: there was none at {lockPath})", first.ToString());
        var second = IdLock.Apply(Synthetic(PluginStyle.Light, "A"), lockPath);
        Assert.False(second.NewFile);
        Assert.Equal($"ID lock: 1 records, 0 new, 0 moved back to their locked IDs ({lockPath})", second.ToString());
    }

    [Fact]
    public void DuplicateOrMissingEditorIdsAreRefused()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        Assert.Throws<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "A", "a"), lockPath));
        var noEdid = Synthetic(PluginStyle.Light, "A");
        noEdid.Globals.AddNew();
        Assert.Throws<Exception>(() => IdLock.Apply(noEdid, lockPath));
        Assert.False(File.Exists(lockPath));
    }

    [Fact]
    public void ALockFileWithKeysThatDifferOnlyInCaseIsRefused()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        File.WriteAllText(lockPath, "{ \"MM_Item\": \"800\", \"mm_item\": \"801\" }");
        var e = Assert.Throws<InvalidDataException>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "MM_Item"), lockPath));
        Assert.Contains("ids.lock.json", e.Message);
        Assert.Contains("\"MM_Item\" and \"mm_item\"", e.Message);
    }

    [Theory]
    [InlineData("8G0")]
    [InlineData("1FFFFFFFF")]
    [InlineData("")]
    public void ALockValueThatIsNotHexNamesItsKey(string value)
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        File.WriteAllText(lockPath, $"{{ \"MM_Item\": \"800\", \"MM_Other\": \"{value}\" }}");
        var e = Assert.Throws<InvalidDataException>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "MM_Item"), lockPath));
        Assert.Contains("ids.lock.json", e.Message);
        Assert.Contains($"\"MM_Other\" has the ID \"{value}\"", e.Message);
    }

    [Fact]
    public void LockFileNamesInErrorsHaveFormatCharactersEscaped()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        File.WriteAllText(lockPath, "{ \"MM_Gone\\u202Exyz\": \"800\" }");
        var gone = Assert.Throws<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "MM_Item"), lockPath));
        Assert.Contains("MM_Gone\\u202Exyz", gone.Message);
        Assert.DoesNotContain('\u202E', gone.Message);
        File.WriteAllText(lockPath, "{ \"MM_Item\\u202Exyz\": \"1000\" }");
        var outside = Assert.Throws<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "MM_Item\u202Exyz"), lockPath));
        Assert.DoesNotContain('\u202E', outside.Message);
        File.WriteAllText(lockPath, "{ \"MM_Item\\u202Exyz\": 5 }");   // a number, not a string: the JSON reader's message names the key
        var number = Assert.Throws<InvalidDataException>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "MM_Item"), lockPath));
        Assert.Contains("ids.lock.json", number.Message);
        Assert.DoesNotContain('\u202E', number.Message);
    }

    [Fact]
    public void ADamagedMasterWithAFormatCharacterInItsNameIsEscaped()
    {
        using var t = new TempDir();
        const string name = "Evil\u202EMSE.esm";
        File.WriteAllBytes(Path.Combine(t.Path, name), "TES4\0"u8.ToArray());   // cut short inside the header
        using var game = new GameData(t.Path);
        var e = Assert.Throws<InvalidDataException>(() => game.TryOpen(name));
        Assert.Contains("Evil\\u202EMSE.esm", e.Message);
        Assert.DoesNotContain('\u202E', e.Message);
    }

    [Fact]
    public void LockedIdOutsideTheRangeIsRefused()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        File.WriteAllText(lockPath, "{ \"A\": \"1000\" }");
        Assert.Throws<Exception>(() => IdLock.Apply(Synthetic(PluginStyle.Light, "A"), lockPath));
        var medium = Synthetic(PluginStyle.Medium, "A");   // 0x1000 is inside the medium range
        IdLock.Apply(medium, lockPath);
        Assert.Equal(0x1000u, Id(medium, "A"));
    }
}

public class GameDataTests
{
    [Fact]
    public void OpeningAPluginOpensItsMastersFirst()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        Fixtures.WriteLight(t.Path);
        using var game = new GameData(t.Path);
        var light = game.Open("Light.esm");
        Assert.Equal(["Base.esm", "Light.esm"], game.LoadOrder.Select(m => m.ModKey.FileName.String));
        Assert.Same(light, game.Open("Light.esm"));
        Assert.Equal(["Base.esm"], GameData.HeaderMasters(Path.Combine(t.Path, "Light.esm")));
    }

    [Fact]
    public void LaterMasterWinsEditorIdLookups()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        Fixtures.WriteLight(t.Path);
        using var game = new GameData(t.Path);
        game.Open("Light.esm");
        Assert.Equal(2f, game.Get<IGlobalGetter>("Shared").Data);   // Light.esm's override, not Base.esm's 1
        Assert.Equal(ModKey.FromFileName("Base.esm"), game.Get<IGlobalGetter>("BaseOnly").FormKey.ModKey);
        Assert.Equal(ModKey.FromFileName("Light.esm"), game.Get<IGlobalGetter>("LightOnly").FormKey.ModKey);
        Assert.Throws<Exception>(() => game.Get<ICellGetter>("Shared"));
        Assert.Throws<Exception>(() => game.Get<IGlobalGetter>("Nothing"));
    }

    [Fact]
    public void LightMasterFormIdsResolveThroughTheLinkCache()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        Fixtures.WriteLight(t.Path);
        using var game = new GameData(t.Path);
        var light = game.Open("Light.esm");
        Assert.True(Plugin.StyleOf(light) == PluginStyle.Light);
        var own = light.Globals.Single(g => g.EditorID == "LightOnly");
        Assert.Equal(0x800u, own.FormKey.ID);
        Assert.True(game.LinkCache.TryResolve<IGlobalGetter>(own.FormKey, out var resolved) && resolved.EditorID == "LightOnly");
    }

    [Fact]
    public void ExtraFoldersAreSearchedFirstAndMissingPluginsGiveNull()
    {
        using var t = new TempDir();
        var data = t.Sub("Data");
        var stage = t.Sub("Stage");
        Fixtures.WriteBase(data);
        Fixtures.WriteLight(stage, data);
        var gone = Path.Combine(t.Path, "no-such-folder");
        var ex = Assert.Throws<DirectoryNotFoundException>(() => new GameData(data, [stage, gone]));
        Assert.Contains(gone, ex.Message);
        using var game = new GameData(data, [stage]);
        Assert.Equal([stage], game.ExtraDirs);
        Assert.Equal(Path.Combine(stage, "Light.esm"), game.Locate("Light.esm"));
        Assert.Equal(Path.Combine(data, "Base.esm"), game.Locate("Base.esm"));
        Assert.NotNull(game.TryOpen("Light.esm"));
        Assert.Null(game.TryOpen("Missing.esm"));
        var nf = Assert.Throws<FileNotFoundException>(() => game.Open("Missing.esm"));
        Assert.Contains(stage, nf.Message);
        Assert.Contains(data, nf.Message);
        Assert.Throws<DirectoryNotFoundException>(() => new GameData(Path.Combine(t.Path, "nowhere")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ABlankExtraFolderIsRefusedAsBlank(string? blank)
    {
        using var t = new TempDir();
        var data = t.Sub("Data");
        var stage = t.Sub("Stage");
        var ex = Assert.Throws<ArgumentException>(() => new GameData(data, [stage, blank!]));
        Assert.Contains("blank", ex.Message);
    }

    [Fact]
    public void OpenNamesTheMissingMasterNotThePluginItself()
    {
        using var t = new TempDir();
        var data = t.Sub("Data");
        Fixtures.WriteBase(data);
        Fixtures.WriteLight(data, data);
        File.Delete(Path.Combine(data, "Base.esm"));
        using var game = new GameData(data);
        var e = Assert.Throws<FileNotFoundException>(() => game.Open("Light.esm"));
        Assert.Contains("Base.esm", e.Message);
        Assert.Contains("Light.esm needs the master", e.Message);
    }

    // These two run on any system. On Windows the file system ignores case anyway; on Linux they exercise the
    // folder listing that matches names in any spelling.
    [Fact]
    public void PluginsAreFoundInAnySpelling()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        File.Move(Path.Combine(t.Path, "Base.esm"), Path.Combine(t.Path, "tmp.bin"));
        File.Move(Path.Combine(t.Path, "tmp.bin"), Path.Combine(t.Path, "base.ESM"));
        Assert.Contains("base.ESM", Directory.GetFiles(t.Path).Select(Path.GetFileName));
        using var game = new GameData(t.Path);
        var found = game.Locate("Base.esm");
        Assert.NotNull(found);
        Assert.Equal("base.esm", Path.GetFileName(found)!.ToLowerInvariant());
        Assert.NotNull(game.TryOpen("BASE.esm"));
        Assert.Same(game.Open("Base.esm"), game.Open("base.ESM"));
        Assert.Single(game.LoadOrder);
        Assert.Equal(1f, game.Get<IGlobalGetter>("Shared").Data);
    }

    [Fact]
    public void HeaderMasterSpelledDifferentlyFromItsFileIsOpened()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        Fixtures.WriteLight(t.Path);                       // Light.esm's header lists "Base.esm"
        File.Move(Path.Combine(t.Path, "Base.esm"), Path.Combine(t.Path, "tmp.bin"));
        File.Move(Path.Combine(t.Path, "tmp.bin"), Path.Combine(t.Path, "BASE.ESM"));
        Assert.Equal(["Base.esm"], GameData.HeaderMasters(Path.Combine(t.Path, "Light.esm")));
        using var game = new GameData(t.Path);
        Assert.NotNull(game.TryOpen("Light.esm"));
        Assert.Equal(2, game.LoadOrder.Count);
        Assert.Equal(2f, game.Get<IGlobalGetter>("Shared").Data);   // Light.esm's override still wins
        Assert.Empty(game.Warnings);
        // The master keeps the spelling it was asked for, whatever the disk calls it.
        Assert.Equal("Base.esm", game.LoadOrder[0].ModKey.FileName.String);
    }

    [Fact]
    public void ALocalizedPluginSpelledDifferentlyOnDiskKeepsItsStrings()
    {
        using var t = new TempDir();
        var data = t.Sub("Data");
        Fixtures.WriteBase(data);
        using (var writer = new GameData(data))
        {
            writer.Open("Base.esm");
            var mod = Plugin.New("Loc.esm", PluginStyle.Full, "test", "localized", localized: true);
            mod.Keywords.AddNew("L_Kw").Name = Localized.Text("Keyword text");
            PluginWriter.Write(mod, data, writer, Fixtures.NoGapCheck);
        }
        // The names GameData rebuilds under the requested spelling: Name_lang.EXT, language lower case, extension upper.
        var written = Directory.GetFiles(Path.Combine(data, "Strings")).Select(Path.GetFileName).ToList();
        Assert.NotEmpty(written);
        Assert.All(written, n => Assert.Matches(@"^Loc_[a-z]+\.[A-Z]+$", n));
        // Lower-case the plugin and its string tables, as a case-sensitive disk might hold them.
        foreach (var f in Directory.GetFiles(data, "*", SearchOption.AllDirectories))
            if (Path.GetFileName(f).StartsWith("Loc", StringComparison.Ordinal))
            {
                var lower = Path.Combine(Path.GetDirectoryName(f)!, Path.GetFileName(f).ToLowerInvariant());
                File.Move(f, f + ".tmp");
                File.Move(f + ".tmp", lower);
            }
        using var game = new GameData(data);
        var loc = game.TryOpen("Loc.esm");
        Assert.NotNull(loc);
        Assert.Equal("Loc.esm", loc!.ModKey.FileName.String);
        Assert.Equal("Keyword text", loc.Keywords.Single().Name?.String);
    }

    [Theory]
    [InlineData("loc.esm", "loc - Main.ba2")]    // plugin and archive both spelled differently from the request
    [InlineData("Loc.esm", "LOC - Main.ba2")]    // plugin exact, archive spelled differently
    public void ALocalizedPluginWithItsStringsInABa2KeepsThemInAnySpelling(string diskPlugin, string archive)
    {
        using var t = new TempDir();
        var data = t.Sub("Data");
        Fixtures.WriteBase(data);
        using (var writer = new GameData(data))
        {
            writer.Open("Base.esm");
            var mod = Plugin.New("Loc.esm", PluginStyle.Full, "test", "localized", localized: true);
            mod.Keywords.AddNew("L_Kw").Name = Localized.Text("Keyword text");
            PluginWriter.Write(mod, data, writer, Fixtures.NoGapCheck);
        }
        // Pack the loose string tables into a BA2, as a released mod ships them, under lower-case names, and remove
        // the loose copies so only the archive can supply the text.
        var strings = Path.Combine(data, "Strings");
        var tables = Directory.GetFiles(strings).ToDictionary(
            f => @"strings\" + Path.GetFileName(f).ToLowerInvariant(), File.ReadAllBytes);
        Assert.NotEmpty(tables);
        Directory.Delete(strings, true);
        Fixtures.WriteBa2(Path.Combine(data, archive), tables);
        if (diskPlugin != "Loc.esm")
        {
            File.Move(Path.Combine(data, "Loc.esm"), Path.Combine(data, "tmp.esm"));
            File.Move(Path.Combine(data, "tmp.esm"), Path.Combine(data, diskPlugin));
        }
        // Mutagen 0.54.4 reads Plugins.txt from %LocalAppData% to order archives, and throws when that variable is
        // unset or empty (Linux outside Proton). Always point it at an empty folder of the test's own, so the result
        // never depends on the account's real Plugins.txt, and put the original value back afterwards. The assembly
        // turns off test parallelization (BethesdaFormIdTests.cs), so no other test sees the change.
        var localAppData = Environment.GetEnvironmentVariable("LocalAppData");
        Environment.SetEnvironmentVariable("LocalAppData", t.Sub("LocalAppData"));
        try
        {
            using var game = new GameData(data);
            var loc = game.TryOpen("Loc.esm");
            Assert.NotNull(loc);
            Assert.Equal("Loc.esm", loc!.ModKey.FileName.String);
            Assert.Equal("Keyword text", loc.Keywords.Single().Name?.String);
        }
        finally
        {
            Environment.SetEnvironmentVariable("LocalAppData", localAppData);   // an empty value comes back unset, which Mutagen treats the same
        }
    }

    [Fact]
    public void ALocalizedPluginWithALowerCaseStringsFolderKeepsItsStrings()
    {
        using var t = new TempDir();
        var data = t.Sub("Data");
        Fixtures.WriteBase(data);
        using (var writer = new GameData(data))
        {
            writer.Open("Base.esm");
            var mod = Plugin.New("Loc.esm", PluginStyle.Full, "test", "localized", localized: true);
            mod.Keywords.AddNew("L_Kw").Name = Localized.Text("Keyword text");
            PluginWriter.Write(mod, data, writer, Fixtures.NoGapCheck);
        }
        Directory.Move(Path.Combine(data, "Strings"), Path.Combine(data, "tmp"));
        Directory.Move(Path.Combine(data, "tmp"), Path.Combine(data, "strings"));
        File.WriteAllBytes(Path.Combine(data, "strings", "Loc_extra_en.STRINGS"), [1, 2, 3]);   // another plugin's table
        using var game = new GameData(data);
        var loc = game.TryOpen("Loc.esm");
        Assert.Equal("Keyword text", loc!.Keywords.Single().Name?.String);
    }

    [Fact]
    public void ADamagedPluginGivesTheSameErrorEveryTime()
    {
        using var t = new TempDir();
        File.WriteAllBytes(Path.Combine(t.Path, "Bad.esm"), "XXXX\0\0\0\0"u8.ToArray());
        using var game = new GameData(t.Path);
        Assert.Throws<InvalidDataException>(() => game.TryOpen("Bad.esm"));
        Assert.Throws<InvalidDataException>(() => game.TryOpen("Bad.esm"));   // not "is its own master"
    }

    [Fact]
    public void APluginCutShortAfterItsHeaderGivesAnErrorThatNamesIt()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        var path = Path.Combine(t.Path, "Base.esm");
        var bytes = File.ReadAllBytes(path);
        var headerEnd = 24 + BitConverter.ToInt32(bytes, 4);   // the TES4 record, header and data
        Assert.True(bytes.Length > headerEnd + 30, "the fixture has no records after its header");
        File.WriteAllBytes(path, bytes[..(headerEnd + 30)]);   // cut inside the first group
        using var game = new GameData(t.Path);
        var e = Assert.Throws<InvalidDataException>(() => game.TryOpen("Base.esm"));
        Assert.Contains("Base.esm", e.Message);
    }

    [Fact]
    public void AReaderMessageAboutAPluginWithAFormatCharacterInItsNameIsEscaped()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        const string name = "Evil\u202EBase.esm";
        var bytes = File.ReadAllBytes(Path.Combine(t.Path, "Base.esm"));
        var headerEnd = 24 + BitConverter.ToInt32(bytes, 4);
        File.WriteAllBytes(Path.Combine(t.Path, name), bytes[..(headerEnd + 30)]);   // cut inside the first group
        using var game = new GameData(t.Path);
        var e = Assert.Throws<InvalidDataException>(() => game.TryOpen(name));
        Assert.DoesNotContain('\u202E', e.Message);
    }

    [Fact]
    public void PrintableEscapesFormatCharacters()
    {
        Assert.Equal("Evil\\u202EMSE.esm", GameData.Printable("Evil\u202EMSE.esm"));
        Assert.Equal("A\\x0AB", GameData.Printable("A\nB"));
    }

    [Fact]
    public void AnExactSpellingInDataWinsOverADifferentlySpelledExtraCopy()
    {
        using var t = new TempDir();
        var data = t.Sub("Data");
        var stage = t.Sub("Stage");
        Fixtures.WriteBase(data);
        Fixtures.WriteBase(stage);
        File.Move(Path.Combine(stage, "Base.esm"), Path.Combine(stage, "tmp.bin"));
        File.Move(Path.Combine(stage, "tmp.bin"), Path.Combine(stage, "base.esm"));
        using var game = new GameData(data, [stage]);
        var found = game.Locate("Base.esm")!;
        if (File.Exists(Path.Combine(stage, "Base.esm")))   // case-insensitive file system: the extra folder wins as before
            Assert.Equal(stage, Path.GetDirectoryName(found));
        else
            Assert.Equal(Path.Combine(data, "Base.esm"), found);
    }

    [Fact]
    public void AMissInAListingWithAnUnchangedStampListsTheFolderAgain()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        using var game = new GameData(t.Path);
        var stamp = Directory.GetLastWriteTimeUtc(t.Path);
        Assert.Null(game.Locate("Light.esm"));
        Fixtures.WriteLight(t.Path);
        File.Move(Path.Combine(t.Path, "Light.esm"), Path.Combine(t.Path, "tmp.bin"));
        File.Move(Path.Combine(t.Path, "tmp.bin"), Path.Combine(t.Path, "light.esm"));
        Directory.SetLastWriteTimeUtc(t.Path, stamp);      // as on a file system with a coarse folder time
        Assert.NotNull(game.Locate("Light.esm"));
    }

    [Fact]
    public void APluginWrittenAfterTheFirstLookupIsFound()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        using var game = new GameData(t.Path);
        Assert.Null(game.Locate("Light.esm"));             // the folder is listed here, before Light.esm exists
        Fixtures.WriteLight(t.Path);
        File.Move(Path.Combine(t.Path, "Light.esm"), Path.Combine(t.Path, "tmp.bin"));
        File.Move(Path.Combine(t.Path, "tmp.bin"), Path.Combine(t.Path, "light.esm"));
        Assert.NotNull(game.Locate("Light.esm"));
    }

    [Fact]
    public void PlainPluginNameRuleIsUnchanged()
    {
        Assert.True(GameData.IsPlainPluginName("Starfield.esm"));
        Assert.True(GameData.IsPlainPluginName("starfield.ESM"));
        Assert.False(GameData.IsPlainPluginName(@"\\server\share\x.esm"));
        Assert.False(GameData.IsPlainPluginName("../x.esm"));
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        Assert.Throws<ArgumentException>(() => game.Locate("Data/Starfield.esm"));
    }
}

public class PluginWriterTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OverrideOfATemporaryReferenceIsListedInOnam(bool onam)
    {
        using var t = new TempDir();
        var (cellKey, placedKey) = Fixtures.WriteBase(t.Path);
        using var game = new GameData(t.Path);
        game.Open("Base.esm");
        var mod = Plugin.New("Patch.esm", PluginStyle.Light, "test", "patch");
        var cell = new Cell(cellKey, StarfieldRelease.Starfield) { EditorID = "BaseCell" };
        cell.Temporary.Add(new PlacedObject(placedKey, StarfieldRelease.Starfield) { EditorID = "BasePlaced" });
        Fixtures.AddInteriorCell(mod, cell);
        var options = onam ? Fixtures.NoGapCheck
            : new WriteOptions { GapCheck = false, OverriddenForms = OverriddenFormsOption.NoCheck };
        var path = PluginWriter.Write(mod, t.Sub("out"), game, options);
        using var back = game.OpenPlugin(path);
        var listed = back.ModHeader.OverriddenForms?.Select(f => f.FormKey).ToList() ?? [];
        Assert.Equal(onam, listed.Contains(placedKey));   // the default writes ONAM; switched off, nothing is listed
    }

    [Fact]
    public void SameBuildGivesTheSameBytesIncludingStrings()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        using var game = new GameData(t.Path);
        game.Open("Base.esm");
        byte[][] Build(string outDir)
        {
            var mod = Plugin.New("Strings.esm", PluginStyle.Light, "test", "localized", localized: true);
            for (var i = 0; i < 40; i++)
            {
                var o = GameplayOptions.Bool(mod, $"S_Option_{i}", $"Option {i}", $"Text {i}", i % 2 == 0, text: Localized.Text);
                Assert.NotNull(o);
            }
            for (var i = 0; i < 40; i++) mod.Keywords.AddNew($"S_Kw_{i}").Name = Localized.Text($"Keyword {i}");
            PluginWriter.Write(mod, outDir, game, Fixtures.NoGapCheck);
            return Directory.GetFiles(outDir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .Select(File.ReadAllBytes).ToArray();
        }
        var a = Build(t.Sub("a"));
        var b = Build(t.Sub("b"));
        Assert.True(a.Length > 1);  // the plugin plus its string tables
        Assert.Equal(a.Length, b.Length);
        for (var i = 0; i < a.Length; i++) Assert.Equal(a[i], b[i]);
    }

    [Fact]
    public void EffectsAreFixedOnWrite()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        using var game = new GameData(t.Path);
        game.Open("Base.esm");
        var mod = Plugin.New("Spells.esm", PluginStyle.Light, "test", "spells");
        var spell = mod.Spells.AddNew("SP_Test");
        spell.Effects.Add(new Effect());
        spell.Effects.Add(new Effect());
        var path = PluginWriter.Write(mod, t.Sub("out"), game, Fixtures.NoGapCheck);
        using var back = game.OpenPlugin(path);
        var effects = back.Spells.Single().Effects;
        Assert.Equal([1, 2], effects.Select(e => e.MUID ?? -1));
        Assert.All(effects, e => Assert.Equal(0, e.EFIF));
    }

    [Fact]
    public void ExplicitMastersAreWrittenExactlyInOrder()
    {
        using var t = new TempDir();
        Fixtures.WriteBase(t.Path);
        Fixtures.WriteLight(t.Path);
        using var game = new GameData(t.Path);
        var b = game.Open("Base.esm");
        game.Open("Light.esm");
        var mod = Plugin.New("Order.esm", PluginStyle.Light, "test", "order patch");
        mod.Globals.GetOrAddAsOverride(b.Globals.First(g => g.EditorID == "BaseOnly"));
        var masters = new[] { ModKey.FromFileName("Base.esm"), ModKey.FromFileName("Light.esm") };

        var plain = PluginWriter.Write(mod, t.Sub("plain"), game, Fixtures.NoGapCheck);
        Assert.Equal(["Base.esm"], GameData.HeaderMasters(plain));   // Mutagen's default: only masters records use

        var path = PluginWriter.Write(mod, t.Sub("explicit"), game, new WriteOptions { GapCheck = false, Masters = masters });
        Assert.Equal(["Base.esm", "Light.esm"], GameData.HeaderMasters(path));
    }

    [Fact]
    public void NextFormIdNoCheckKeepsTheHeaderValue()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        StarfieldMod Make()
        {
            var mod = Plugin.New("Next.esm", PluginStyle.Light, "test", "next id");
            mod.Globals.AddNew("G");
            mod.ModHeader.Stats.NextFormID = 0x900;
            return mod;
        }
        using (var kept = game.OpenPlugin(PluginWriter.Write(Make(), t.Sub("kept"), game,
                   new WriteOptions { GapCheck = false, NextFormId = NextFormIDOption.NoCheck })))
            Assert.Equal(0x900u, kept.ModHeader.Stats.NextFormID);
        using (var iterated = game.OpenPlugin(PluginWriter.Write(Make(), t.Sub("iter"), game, Fixtures.NoGapCheck)))
            Assert.Equal(0x801u, iterated.ModHeader.Stats.NextFormID);
    }

    [Fact]
    public void TryFindToolGivesNullForAMissingFile() =>
        Assert.Null(PluginWriter.TryFindTool("no-such-buildkit-helper-7f3a.py"));
}

/// The gap check runs `sf-mod-check gap`. A stub script stands in for the exe. These tests change the process's
/// PATH and BUILDKIT_SFMODCHECK, so they share one collection and run one at a time.
[Collection("GapCheckEnv")]
public class GapCheckTests
{
    /// A stub "sf-mod-check" that records its arguments next to itself, prints one line (and, when version is given,
    /// the credit line "sf-mod-check {version} by ..." on standard error, where sf-mod-check prints it) and exits
    /// with exitCode.
    internal static string Stub(string dir, int exitCode, string? version = null)
    {
        Directory.CreateDirectory(dir);
        var credit = version == null ? "" : $"sf-mod-check {version} by Test - GPL-3.0";
        if (OperatingSystem.IsWindows())
        {
            var cmd = Path.Combine(dir, "sf-mod-check.cmd");
            File.WriteAllText(cmd, $"@echo off\r\necho %* > \"%~dp0args.txt\"\r\necho stub report\r\n" +
                (version == null ? "" : $"echo {credit} 1>&2\r\n") + $"exit /b {exitCode}\r\n");
            return cmd;
        }
        var sh = Path.Combine(dir, "sf-mod-check");
        File.WriteAllText(sh, $"#!/bin/sh\necho \"$@\" > \"$(dirname \"$0\")/args.txt\"\necho stub report\n" +
            (version == null ? "" : $"echo \"{credit}\" 1>&2\n") + $"exit {exitCode}\n");
        File.SetUnixFileMode(sh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return sh;
    }

    static string WriteWith(TempDir t, WriteOptions opts)
    {
        using var game = new GameData(t.Path);
        var mod = Plugin.New("Gap.esm", PluginStyle.Light, "test", "gap");
        return PluginWriter.Write(mod, t.Sub("out"), game, opts);
    }

    [Fact]
    public void RunsSfModCheckGapAndPassesThePluginAndDataFolder()
    {
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 0);
        var path = WriteWith(t, new WriteOptions { GapCheckExe = stub });
        var args = File.ReadAllText(Path.Combine(t.Path, "stub", "args.txt"));
        Assert.StartsWith("gap ", args);
        Assert.Contains("Gap.esm", args);
        Assert.Contains("--data", args);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void TheOutputFolderAndEveryExtraFolderGoToTheGapCheck()
    {
        // 0.6.2 passed only GapCheckMastersDir, so a build whose masters sat in two GameData extra folders was written
        // and then failed its gap check with a missing master.
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 0);
        var (a, b, m) = (t.Sub("ExtraA"), t.Sub("ExtraB"), t.Sub("Named"));
        string Run(string? named)
        {
            using var game = new GameData(t.Path, [a, b]);
            PluginWriter.Write(Plugin.New("Gap.esm", PluginStyle.Light, "test", "gap"), t.Sub("out"), game,
                new WriteOptions { GapCheckExe = stub, GapCheckMastersDir = named });
            return File.ReadAllText(Path.Combine(t.Path, "stub", "args.txt"));
        }
        static int Count(string s, string part) => s.Split(part).Length - 1;

        var args = Run(m);
        Assert.Equal(4, Count(args, "--masters-dir"));
        var io = args.IndexOf($"--masters-dir {Path.Combine(t.Path, "out")} ", StringComparison.Ordinal);   // since 0.10.2 the plugin is checked in a temporary folder
        var (im, ia, ib) = (args.IndexOf(m, StringComparison.Ordinal), args.IndexOf(a, StringComparison.Ordinal), args.IndexOf(b, StringComparison.Ordinal));
        Assert.True(io >= 0 && im > io && ia > im && ib > ia, args);

        args = Run(null);   // the extra folders alone
        Assert.Equal(3, Count(args, "--masters-dir"));

        args = Run(a + Path.DirectorySeparatorChar);   // a folder named twice goes in once
        Assert.Equal(3, Count(args, "--masters-dir"));
    }

    [Theory]
    [InlineData("0.29.0", true)]
    [InlineData("0.15.2", true)]
    [InlineData("0.29.1-beta.2", true)]   // a prerelease is read as its base version (0.8.0)
    [InlineData("0.30.0", false)]
    [InlineData("0.31.0-rc1", false)]
    [InlineData("1.0.0", false)]
    [InlineData(null, false)]   // no credit line: nothing is known, so nothing is claimed
    public void AnSfModCheckOlderThan030GetsAWarningAboutTheFalseOnamError(string? version, bool warned)
    {
        // sf-mod-check before 0.30.0 gives a false ONAM ERROR for plugins with light or medium masters.
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 0, version);
        var err = new StringWriter();
        var old = Console.Error;
        Console.SetError(err);
        try { WriteWith(t, new WriteOptions { GapCheckExe = stub }); }
        finally { Console.SetError(old); }
        var text = err.ToString();
        if (warned)
        {
            Assert.Contains($"WARNING: sf-mod-check {version!.Split('-')[0]} is older than 0.30.0", text);
            Assert.Contains("false ONAM ERROR", text);
        }
        else Assert.DoesNotContain("WARNING", text);
    }

    [Fact]
    public void AFailingGapCheckThrowsAndNamesTheExitCode()
    {
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 1);
        var ex = Assert.Throws<Exception>(() => WriteWith(t, new WriteOptions { GapCheckExe = stub }));
        Assert.Contains("found errors", ex.Message);
        Assert.DoesNotContain("older than", ex.Message);   // no credit line: nothing is claimed
    }

    [Theory]
    [InlineData("0.29.0", true)]
    [InlineData("0.30.0", false)]
    public void AFailingOldGapCheckSaysToUpdateItInTheError(string version, bool old)
    {
        // The ERROR may be the false ONAM one, so the error itself says to update sf-mod-check, not only the warning.
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 1, version);
        var ex = Assert.Throws<Exception>(() => WriteWith(t, new WriteOptions { GapCheckExe = stub }));
        Assert.Contains("found errors", ex.Message);
        if (old) Assert.Contains($"This sf-mod-check is {version}, older than 0.30.0", ex.Message);
        else Assert.DoesNotContain("older than", ex.Message);
    }

    [Fact]
    public void AGapCheckThatCouldNotCheckSaysSo()
    {
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 2);
        var ex = Assert.Throws<Exception>(() => WriteWith(t, new WriteOptions { GapCheckExe = stub }));
        Assert.Contains("could not check", ex.Message);
        Assert.Contains("exit 2", ex.Message);
    }

    [Fact]
    public void AFailingGapCheckIsOnlyReportedWhenFailOnGapErrorsIsOff()
    {
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 1);
        Assert.True(File.Exists(WriteWith(t, new WriteOptions { GapCheckExe = stub, FailOnGapErrors = false })));
    }

    [Fact]
    public void AMissingExplicitExeFailsClearly()
    {
        using var t = new TempDir();
        var opts = new WriteOptions { GapCheckExe = Path.Combine(t.Path, "nope.exe") };
        Assert.Throws<FileNotFoundException>(() => WriteWith(t, opts));
    }

    [Fact]
    public void TheVariableAndPathFindTheExe()
    {
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 0);
        var oldVar = Environment.GetEnvironmentVariable(PluginWriter.GapCheckExeVariable);
        var oldPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, stub);
            WriteWith(t, new WriteOptions());
            Assert.True(File.Exists(Path.Combine(t.Path, "stub", "args.txt")));

            // GapCheck called directly (no exe) reads the variable too, as the not-found message says.
            File.Delete(Path.Combine(t.Path, "stub", "args.txt"));
            Assert.Equal(0, PluginWriter.GapCheck(Path.Combine(t.Path, "out", "Gap.esm"), t.Path));
            Assert.True(File.Exists(Path.Combine(t.Path, "stub", "args.txt")));

            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, null);
            Environment.SetEnvironmentVariable("PATH", Path.Combine(t.Path, "stub"));
            if (OperatingSystem.IsWindows())
            {
                // The PATH search on Windows looks for sf-mod-check.exe; any file of that name is enough for the search.
                var exe = Path.Combine(t.Path, "stub", "sf-mod-check.exe");
                File.WriteAllText(exe, "");
                Environment.SetEnvironmentVariable("PATH", "\"" + Path.Combine(t.Path, "stub") + "\"");
                Assert.Equal(exe, PluginWriter.FindSfModCheck());
            }
            else Assert.Equal(stub, PluginWriter.FindSfModCheck());
        }
        finally
        {
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, oldVar);
            Environment.SetEnvironmentVariable("PATH", oldPath);
        }
    }

    [Fact]
    public void ABlankGapCheckExeFallsBackToTheVariable()
    {
        using var t = new TempDir();
        var stub = Stub(t.Sub("stub"), 0);
        var oldVar = Environment.GetEnvironmentVariable(PluginWriter.GapCheckExeVariable);
        try
        {
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, stub);
            foreach (var blank in new[] { "", "   ", "\"\"", " \" \" " })
                Assert.Equal(stub, PluginWriter.ResolveSfModCheck(blank, "WriteOptions.GapCheckExe"));
            WriteWith(t, new WriteOptions { GapCheckExe = "  " });
            Assert.True(File.Exists(Path.Combine(t.Path, "stub", "args.txt")));
        }
        finally { Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, oldVar); }
    }

    [Fact]
    public void ARelativeOrPythonPathIsRefused()
    {
        using var t = new TempDir();
        var oldVar = Environment.GetEnvironmentVariable(PluginWriter.GapCheckExeVariable);
        try
        {
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, "sf-mod-check.exe");
            var ex = Assert.Throws<ArgumentException>(() => WriteWith(t, new WriteOptions()));
            Assert.Contains("full path", ex.Message);
            Assert.Contains(PluginWriter.GapCheckExeVariable, ex.Message);
        }
        finally { Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, oldVar); }
        var py = Path.Combine(t.Sub("old"), "mutagen-gap-check.py");
        File.WriteAllText(py, "");
        var pyEx = Assert.Throws<ArgumentException>(() => WriteWith(t, new WriteOptions { GapCheckExe = py }));
        Assert.Contains("Python script", pyEx.Message);
        // A moved or deleted old script still gets the 0.5.0 hint, not a plain "does not exist".
        var gone = Path.Combine(t.Sub("old"), "gone", "mutagen-gap-check.py");
        Assert.Contains("Python script", Assert.Throws<ArgumentException>(() => PluginWriter.ResolveSfModCheck(gone)).Message);
        // A path pasted with quotes (Explorer's "Copy as path") in the option is read like the variable.
        var exe = Path.Combine(t.Sub("q x"), "sf-mod-check.exe");
        File.WriteAllText(exe, "");
        Assert.Equal(exe, PluginWriter.ResolveSfModCheck($" \"{exe}\" "));
    }

    [Fact]
    public void NotFoundSaysSoOnStderrAndTheBuildStillSucceeds()
    {
        using var t = new TempDir();
        var oldVar = Environment.GetEnvironmentVariable(PluginWriter.GapCheckExeVariable);
        var oldPath = Environment.GetEnvironmentVariable("PATH");
        var oldErr = Console.Error;
        var err = new StringWriter();
        try
        {
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, null);
            Environment.SetEnvironmentVariable("PATH", t.Sub("empty"));
            Console.SetError(err);
            Assert.True(File.Exists(WriteWith(t, new WriteOptions())));
        }
        finally
        {
            Console.SetError(oldErr);
            Environment.SetEnvironmentVariable(PluginWriter.GapCheckExeVariable, oldVar);
            Environment.SetEnvironmentVariable("PATH", oldPath);
        }
        var text = err.ToString();
        Assert.Contains("NOT RUN", text);
        Assert.Contains(PluginWriter.GapCheckExeVariable, text);
        Assert.Contains("sf-mod-check/releases", text);
        Assert.Contains("dotnet tool install -g sf-mod-check", text);
    }
}

public class MasterNameTests
{
    /// A minimal TES4 header with the given MAST names (enough for HeaderMasters).
    internal static void WriteHeader(string path, params string[] masters)
    {
        var body = new MemoryStream();
        var bw = new BinaryWriter(body);
        foreach (var m in masters)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(m + "\0");
            bw.Write("MAST"u8.ToArray()); bw.Write((ushort)bytes.Length); bw.Write(bytes);
        }
        using var f = new BinaryWriter(File.Create(path));
        f.Write("TES4"u8.ToArray()); f.Write((uint)body.Length); f.Write(new byte[16]); f.Write(body.ToArray());
    }

    [Theory]
    [InlineData("Starfield.esm", true)]
    [InlineData("My Mod-Patch.ESP", true)]
    [InlineData("Light.esl", true)]
    [InlineData(@"\\attacker.example\s\x.esm", false)]
    [InlineData("//attacker.example/s/x.esm", false)]
    [InlineData(@"..\..\x.esm", false)]
    [InlineData(@"C:\Games\x.esm", false)]
    [InlineData("C:x.esm", false)]
    [InlineData("x.txt", false)]
    [InlineData("", false)]
    [InlineData("bad\u001b[2Jname.esm", false)]
    public void PlainNames(string name, bool ok) => Assert.Equal(ok, GameData.IsPlainPluginName(name));

    [Fact]
    public void HeaderMastersRefusesANetworkPath()
    {
        using var t = new TempDir();
        var p = Path.Combine(t.Path, "Evil.esm");
        WriteHeader(p, "Starfield.esm", @"\\attacker.example\s\x.esm");
        var e = Assert.Throws<InvalidDataException>(() => GameData.HeaderMasters(p));
        Assert.Contains("not a plain plugin file name", e.Message);
    }

    [Fact]
    public void HeaderMastersReportsABadPathArgumentAsSuchNotAsDamage()
    {
        var e = Assert.ThrowsAny<ArgumentException>(() => GameData.HeaderMasters(""));
        Assert.DoesNotContain("damaged", e.Message);
    }

    [Fact]
    public void HeaderMastersKeepsPlainNames()
    {
        using var t = new TempDir();
        var p = Path.Combine(t.Path, "Ok.esm");
        WriteHeader(p, "Starfield.esm", "Base.esm");
        Assert.Equal(["Starfield.esm", "Base.esm"], GameData.HeaderMasters(p));
    }

    /// A header size of 0 made such a file look like a plugin with no masters. 24 bytes are a whole, empty header.
    [Theory]
    [InlineData(8, false)]
    [InlineData(23, false)]
    [InlineData(24, true)]
    public void HeaderMastersRefusesAPluginCutOffInsideItsHeader(int length, bool whole)
    {
        using var t = new TempDir();
        var p = Path.Combine(t.Path, "Short.esm");
        File.WriteAllBytes(p, [.. "TES4"u8, .. new byte[length - 4]]);
        if (whole) Assert.Empty(GameData.HeaderMasters(p));
        else Assert.Contains("Short.esm is damaged: its header can't be read", Assert.Throws<InvalidDataException>(() => GameData.HeaderMasters(p)).Message);
    }

    static byte[] Field(string type, byte[] data) =>
        [.. System.Text.Encoding.ASCII.GetBytes(type), .. BitConverter.GetBytes((ushort)data.Length), .. data];

    static byte[] Mast(string name) => Field("MAST", System.Text.Encoding.UTF8.GetBytes(name + "\0"));

    /// A field over 65535 bytes as the Creation Kit stores it: XXXX holds the real size, the field itself says 0.
    static byte[] BigField(string type, byte[] data) =>
        [.. Field("XXXX", BitConverter.GetBytes((uint)data.Length)), .. System.Text.Encoding.ASCII.GetBytes(type), 0, 0, .. data];

    static string WriteHeaderFields(TempDir t, params byte[][] fields)
    {
        var p = Path.Combine(t.Path, "Header.esm");
        var body = fields.SelectMany(f => f).ToArray();
        File.WriteAllBytes(p, [.. "TES4"u8, .. BitConverter.GetBytes((uint)body.Length), .. new byte[16], .. body]);
        return p;
    }

    [Fact]
    public void HeaderMastersReadsPastABigField()
    {
        using var t = new TempDir();
        var onam = Enumerable.Range(0, 70000).Select(i => (byte)(i * 7)).ToArray();   // FormIDs: any byte value, not text
        var p = WriteHeaderFields(t, Mast("Starfield.esm"), BigField("ONAM", onam), Mast("Base.esm"));
        Assert.Equal(["Starfield.esm", "Base.esm"], GameData.HeaderMasters(p));
    }

    public static TheoryData<string, byte[]> BadHeaderEnds() => new()
    {
        { "a big size past the header", [.. Field("XXXX", BitConverter.GetBytes(1000000u)), .. "ONAM"u8, 0, 0, 1, 2, 3, 4] },
        { "a size marker that isn't 4 bytes", [.. Field("XXXX", [1, 0]), .. "ONAM"u8, 0, 0, 1] },
        { "a size marker with no field after it", Field("XXXX", BitConverter.GetBytes(70000u)) },
        { "a plain field past the header", [.. "ONAM"u8, 200, 0, 1, 2, 3, 4] },
        { "a field cut inside its name", [.. "ONA"u8] },
    };

    [Theory]
    [MemberData(nameof(BadHeaderEnds))]
    public void HeaderMastersCallsABadFieldSizeDamage(string what, byte[] end)
    {
        using var t = new TempDir();
        var p = WriteHeaderFields(t, Mast("Starfield.esm"), end);
        File.AppendAllText(p, new string('G', 500));   // records follow, so reading on wouldn't hit the end of the file
        var e = Assert.Throws<InvalidDataException>(() => GameData.HeaderMasters(p));
        Assert.True(e.Message.Contains("Header.esm") && e.Message.Contains("is damaged"), $"{what}: {e.Message}");
    }

    [Fact]
    public void HeaderMastersCallsAHeaderPastTheFileDamage()
    {
        using var t = new TempDir();
        var p = Path.Combine(t.Path, "Header.esm");   // the header and its one field claim gigabytes the file doesn't have
        File.WriteAllBytes(p, [.. "TES4"u8, .. BitConverter.GetBytes(uint.MaxValue), .. new byte[16],
            .. Field("XXXX", BitConverter.GetBytes((uint)int.MaxValue)), .. "ONAM"u8, 0, 0, 1, 2, 3, 4]);
        var e = Assert.Throws<InvalidDataException>(() => GameData.HeaderMasters(p));
        Assert.Contains("Header.esm is damaged", e.Message);
    }

    [Fact]
    public void LocateRefusesAPath()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        Assert.Throws<ArgumentException>(() => game.Locate(@"..\x.esm"));
        Assert.Null(game.Locate("Missing.esm"));
    }

    [Fact]
    public void OpenRefusesAPluginWithANetworkMaster()
    {
        using var t = new TempDir();
        WriteHeader(Path.Combine(t.Path, "Evil.esm"), @"\\attacker.example\s\x.esm");
        using var game = new GameData(t.Path);
        Assert.Throws<InvalidDataException>(() => game.TryOpen("Evil.esm"));
    }
}

public class RecordsTests
{
    static byte[] WriteAndRead(StarfieldMod mod, TempDir tmp)
    {
        using var game = new GameData(tmp.Path);
        return File.ReadAllBytes(PluginWriter.Write(mod, tmp.Sub("out"), game, Fixtures.NoGapCheck));
    }

    // Starfield keeps dialogue topics inside their quest.
    static DialogTopic Topic(StarfieldMod mod, string editorId, DialogTopic.SubtypeEnum subtype = DialogTopic.SubtypeEnum.Custom)
    {
        var q = mod.Quests.FirstOrDefault() ?? Quests.New(mod, "DT_Quest");
        var t = new DialogTopic(mod.GetNextFormKey(), StarfieldRelease.Starfield) { EditorID = editorId, Subtype = subtype };
        q.DialogTopics.Add(t);
        return t;
    }

    static bool Has(byte[] bytes, string tag) => bytes.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(tag)) >= 0;

    [Fact]
    public void NewQuestIsWrittenWithNextAndAnam()
    {
        using var tmp = new TempDir();
        var mod = Plugin.New("Quests.esm", PluginStyle.Light, "test", "test");
        var q = Quests.New(mod, "QT_Quest");
        Assert.Equal(Plugin.CkFormVersion, q.FormVersion);
        var bytes = WriteAndRead(mod, tmp);
        Assert.True(Has(bytes, "NEXT"));
        Assert.True(Has(bytes, "ANAM"));
    }

    // Mutagen 0.55.0's quest override mask leaves out DialogConditions; OverrideMasks turns them back on when BuildKit loads.
    [Fact]
    public void QuestOverrideKeepsDialogueConditions()
    {
        Assert.True(OverrideMasks.QuestDialogConditionsKept);
        var master = Plugin.New("Master.esm", PluginStyle.Full, "test", "test");
        var q = Quests.New(master, "QT_Quest");
        q.Name = "Quest";
        q.DialogConditions.Add(new ConditionFloat { CompareOperator = CompareOperator.EqualTo, Flags = Condition.Flag.OR, Data = new GetValueConditionData(), ComparisonValue = 1 });
        q.DialogConditions.Add(new ConditionFloat { CompareOperator = CompareOperator.EqualTo, Data = new GetValueConditionData(), ComparisonValue = 2 });
        q.Scenes.Add(new Scene(master) { EditorID = "QT_Scene" });
        var mod = Plugin.New("Mod.esm", PluginStyle.Light, "test", "test");
        var o = mod.Quests.GetOrAddAsOverride((IQuestGetter)q);
        Assert.Equal(new[] { 1f, 2f }, o.DialogConditions.Cast<IConditionFloatGetter>().Select(c => c.ComparisonValue));
        Assert.Equal("Quest", o.Name?.String);
        Assert.Empty(o.Scenes);   // child-group records stay out of the override, as Mutagen intends
        OverrideMasks.KeepQuestDialogConditions();   // a second call is harmless
    }

    // A builder can make a quest override before it touches any BuildKit type. Mutagen's mask then caches its
    // translation crystal with DialogConditions off, and turning them on later must still reach that cache
    // (0.8.0 code-review round 1).
    [Fact]
    public void QuestOverrideKeepsDialogueConditionsWhenMutagenCachedTheMaskFirst()
    {
        var mask = (Quest.TranslationMask)typeof(Quest).Assembly.GetType("Mutagen.Bethesda.Starfield.ModContextExt")!
            .GetField("QuestCopyMask", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var kept = typeof(OverrideMasks).GetProperty(nameof(OverrideMasks.QuestDialogConditionsKept))!;
        try
        {
            mask.DialogConditions = new Condition.TranslationMask(false, false);   // the mask as Mutagen 0.55.0 ships it
            kept.SetValue(null, false);
            mask.GetCrystal();                       // what a quest override made before BuildKit loads does
            OverrideMasks.KeepQuestDialogConditions();
            var master = Plugin.New("Master.esm", PluginStyle.Full, "test", "test");
            var q = Quests.New(master, "QT_Quest");
            q.DialogConditions.Add(new ConditionFloat { CompareOperator = CompareOperator.EqualTo, Data = new GetValueConditionData(), ComparisonValue = 3 });
            var mod = Plugin.New("Mod.esm", PluginStyle.Light, "test", "test");
            var o = mod.Quests.GetOrAddAsOverride((IQuestGetter)q);
            Assert.Equal(new[] { 3f }, o.DialogConditions.Cast<IConditionFloatGetter>().Select(c => c.ComparisonValue));
        }
        finally
        {
            kept.SetValue(null, false);
            OverrideMasks.KeepQuestDialogConditions();   // leave the process as BuildKit sets it up
        }
    }

    [Fact]
    public void PlainAddNewQuestLacksNextAndAnam()  // the Mutagen behaviour (0.54.4 and 0.55.0) Quests.New works around
    {
        using var tmp = new TempDir();
        var mod = Plugin.New("Quests.esm", PluginStyle.Light, "test", "test");
        mod.Quests.AddNew("QT_Quest");
        var bytes = WriteAndRead(mod, tmp);
        Assert.False(Has(bytes, "NEXT"));
        Assert.False(Has(bytes, "ANAM"));
    }

    [Fact]
    public void FixedKeyQuestUsesTheKey()
    {
        var mod = Plugin.New("Quests.esm", PluginStyle.Light, "test", "test");
        var key = new FormKey(mod.ModKey, 0x9AB);
        var q = Quests.New(mod, "QT_Quest", key);
        Assert.Equal(key, q.FormKey);
        Assert.Same(q, mod.Quests.Single());
        Assert.Equal("QT_Quest", q.EditorID);
    }

    [Fact]
    public void BlankSnamIsFilledAndASetOneIsKept()
    {
        var mod = Plugin.New("Topics.esm", PluginStyle.Light, "test", "test");
        var blank = Topic(mod, "DT_Blank", DialogTopic.SubtypeEnum.Greeting);
        var set = Topic(mod, "DT_Set", DialogTopic.SubtypeEnum.Greeting);
        set.SubtypeName = DialogTopic.SubtypeNameEnum.Hello;   // deliberately different: must stay as the builder set it
        var odd = Topic(mod, "DT_Odd", DialogTopic.SubtypeEnum.ShootBow);
        Assert.Equal((1, 1), DialogTopics.FixSubtypeNames(mod));
        Assert.Equal(DialogTopic.SubtypeNameEnum.Greeting, blank.SubtypeName);
        Assert.Equal(DialogTopic.SubtypeNameEnum.Hello, set.SubtypeName);
        Assert.Equal((DialogTopic.SubtypeNameEnum)0, odd.SubtypeName);
        Assert.Equal((0, 1), DialogTopics.FixSubtypeNames(mod));
    }

    [Fact]
    public void ASubtypeMutagenDoesNotNameStaysBlankAndCountsUnmatched()
    {
        // A Subtype number Mutagen has no name for prints as "12345", and Enum.TryParse accepts a bare number, so
        // 0.6.2 wrote 12345 as the SNAM code and counted it fixed.
        var mod = Plugin.New("Topics.esm", PluginStyle.Light, "test", "test");
        var unnamed = Topic(mod, "DT_Unnamed", (DialogTopic.SubtypeEnum)12345);
        Assert.Equal((0, 1), DialogTopics.FixSubtypeNames(mod));
        Assert.Equal((DialogTopic.SubtypeNameEnum)0, unnamed.SubtypeName);
    }

    [Fact]
    public void WriterFillsSnamUnlessTurnedOff()
    {
        using var tmp = new TempDir();
        using var game = new GameData(tmp.Path);
        var mod = Plugin.New("Topics.esm", PluginStyle.Light, "test", "test");
        var t = Topic(mod, "DT_Custom");   // Subtype Custom = 0, SNAM code CUST
        PluginWriter.Write(mod, tmp.Sub("off"), game, new WriteOptions { GapCheck = false, FixDialogSubtypes = false });
        Assert.Equal((DialogTopic.SubtypeNameEnum)0, t.SubtypeName);
        var path = PluginWriter.Write(mod, tmp.Sub("on"), game, Fixtures.NoGapCheck);
        Assert.Equal(DialogTopic.SubtypeNameEnum.Custom, t.SubtypeName);
        using var back = game.OpenPlugin(path);
        Assert.Equal(DialogTopic.SubtypeNameEnum.Custom, back.Quests.Single().DialogTopics.Single().SubtypeName);
    }
}

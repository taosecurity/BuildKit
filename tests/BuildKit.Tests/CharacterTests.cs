// Characters.Npc and Quests.SpawnedAliases: a named character made from a template, and the aliases that create a group
// of them. The expected fields are the vanilla layout, typed in
// here: no game files are read, and the template is made in the test.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Noggog;
using Xunit;
using static BuildKit.Tests.QuestHelpersTests;

namespace BuildKit.Tests;

public class CharacterTests
{
    /// <summary>A made-up fighter with a value in every field the helper copies, and in several it must not copy.</summary>
    static Npc Fighter(StarfieldMod mod)
    {
        var n = mod.Npcs.AddNew("CT_Fighter");
        n.Flags = Npc.Flag.Female | Npc.Flag.Unique | Npc.Flag.Essential | Npc.Flag.Protected | Npc.Flag.AutoCalcStats;
        n.Name = "Fighter";
        n.ObjectBounds = new ObjectBounds { First = new P3Float(-1, -2, 0), Second = new P3Float(1, 2, 3) };
        n.XpValueOffset = 7;
        n.Level = new PcLevelMult { LevelMult = 1.5f };
        n.CalcMinLevel = 5;
        n.CalcMaxLevel = 40;
        n.DispositionBase = 12;
        n.Race.SetTo(mod.Races.AddNew("CT_Race"));
        n.Voice.SetTo(mod.VoiceTypes.AddNew("CT_Voice"));
        n.Class.SetTo(mod.Classes.AddNew("CT_Class"));
        n.CombatStyle.SetTo(mod.CombatStyles.AddNew("CT_Style"));
        n.Properties = [new ObjectProperty { ActorValue = mod.ActorValueInformation.AddNew("CT_Value").ToLink(), Value = 25f }];
        n.Aggression = Npc.AggressionType.VeryAggressive;
        n.Confidence = Npc.ConfidenceType.Foolhardy;
        n.EnergyLevel = 50;
        n.Responsibility = Npc.ResponsibilityType.NoCrime;
        n.Mood = Npc.MoodType.Angry;
        n.Assistance = Npc.AssistanceType.HelpsAllies;
        n.CalculatedHealth = 300;
        n.CalculatedActionPoints = 90;
        n.FarAwayModelDistance = 4;
        n.GearedUpWeapons = 1;
        n.HeightMin = 1.02f;
        n.HeightMax = 1.04f;
        n.Weight = new NpcWeight { Thin = 0.25f, Muscular = 0.5f, Fat = 0.125f };
        n.SkinToneIndex = 3;
        n.Pronoun = Pronoun.SheHer;
        n.Items = [new ContainerEntry { Item = new ContainerItem { Item = mod.MiscItems.AddNew("CT_Loot").ToLink<IItemGetter>(), Count = 2 } }];
        n.Keywords = [mod.Keywords.AddNew("CT_Kw").ToLink()];
        return n;
    }

    static StarfieldMod NewMod(bool localized = false) => Plugin.New("CharTest.esm", PluginStyle.Light, "test", "characters", localized);

    static List<(string Sig, byte[] Data)> NpcFields(string path, string editorId, out RawRecord record)
    {
        record = RawPlugin.Read(path).Groups.Single(g => g.LabelText == "NPC_").Items.OfType<RawRecord>()
            .Single(r => r.Subrecords()[0].Data.SequenceEqual(System.Text.Encoding.ASCII.GetBytes(editorId + "\0")));
        return record.Subrecords();
    }

    [Fact]
    public void NpcHasTheVanillaFieldsInOrder()
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod();
        var template = Fighter(mod);
        var npc = Characters.Npc(mod, "CT_Hitter", template, "Hired Gun");
        Assert.Equal(Plugin.CkFormVersion, npc.FormVersion);

        var fields = NpcFields(Write(mod, t, game), "CT_Hitter", out var record);
        Assert.True(record.IsCompressed);
        // STOP (the empty end mark of the object templates) comes from Mutagen; 77 templated DLC characters have it alone.
        // No TPTA (template slots), no CNTO (items), no KWDA (keywords): the template gives them.
        Assert.Equal("EDID,OBND,ODTY,ACBS,VTCK,TPLT,RNAM,PRPS,AIDT,STOP,CNAM,FULL,DATA,DNAM,ZNAM,NAM5,NAM6,NAM4,MWGT,EDCT,STON,PRON",
            string.Join(",", fields.Select(f => f.Sig)));
        byte[] Get(string sig) => fields.Single(f => f.Sig == sig).Data;
        Assert.Equal(new byte[4], Get("ODTY"));
        Assert.Equal(Id(template.FormKey), Low(Get("TPLT")));
        Assert.Equal(Id(template.Race.FormKey), Low(Get("RNAM")));
        var acbs = Get("ACBS");
        Assert.Equal(16, acbs.Length);
        Assert.Equal(0x81u, BitConverter.ToUInt32(acbs, 0));          // Female, and the level is a share of the player's
        Assert.Equal(7, BitConverter.ToInt16(acbs, 4));               // XP offset
        Assert.Equal(1500, BitConverter.ToInt16(acbs, 6));            // level: 1.5 times the player's
        Assert.Equal(5, BitConverter.ToInt16(acbs, 8));
        Assert.Equal(40, BitConverter.ToInt16(acbs, 10));
        Assert.Equal(35, BitConverter.ToInt16(acbs, 12));             // disposition, not the template's 12
        Assert.Equal(0x7F7F, BitConverter.ToUInt16(acbs, 14));        // everything but base data (the name)
        Assert.Empty(Get("DATA"));
        Assert.Equal(new byte[] { 0xFF, 0x00 }, Get("NAM5"));
        Assert.Equal(new byte[1], Get("EDCT"));                       // no tints of its own
        Assert.Equal(1.02f, BitConverter.ToSingle(Get("NAM6")));
        Assert.Equal(1.04f, BitConverter.ToSingle(Get("NAM4")));
    }

    [Fact]
    public void NpcCopiesTheTemplatesValuesButNotItsUniqueEssentialOrProtectedFlag()
    {
        var mod = NewMod();
        var template = Fighter(mod);
        var n = Characters.Npc(mod, "CT_Hitter", template, "Hired Gun");
        Assert.Equal(Npc.Flag.Female, n.Flags);
        Assert.Equal(template.ObjectBounds, n.ObjectBounds);
        Assert.Equal(template.Level, n.Level);
        Assert.Equal(template.Voice.FormKey, n.Voice.FormKey);
        Assert.Equal(template.Class.FormKey, n.Class.FormKey);
        Assert.Equal(template.CombatStyle.FormKey, n.CombatStyle.FormKey);
        Assert.Equal(template.Properties, n.Properties);
        Assert.Equal((template.Aggression, template.Confidence, template.EnergyLevel, template.Responsibility, template.Mood, template.Assistance),
            (n.Aggression, n.Confidence, n.EnergyLevel, n.Responsibility, n.Mood, n.Assistance));
        Assert.Equal((template.CalculatedHealth, template.CalculatedActionPoints, template.FarAwayModelDistance, template.GearedUpWeapons),
            (n.CalculatedHealth, n.CalculatedActionPoints, n.FarAwayModelDistance, n.GearedUpWeapons));
        Assert.Equal(template.Weight, n.Weight);
        Assert.Equal((template.SkinToneIndex, template.Pronoun), (n.SkinToneIndex, n.Pronoun));
        // The new record holds its own copies: changing it leaves the template alone.
        n.Weight!.Thin = 1f;
        n.Properties![0].Value = 99f;
        Assert.Equal(0.25f, template.Weight!.Thin);
        Assert.Equal(25f, template.Properties![0].Value);

        template.Flags = 0;   // a male template
        Assert.Equal((Npc.Flag)0, Characters.Npc(mod, "CT_Hitter2", template, "Hired Gun").Flags);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NpcReadsBackWithItsNameAndTemplate(bool localized)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod(localized);
        var template = Fighter(mod);
        Characters.Npc(mod, "CT_Hitter", template, "Hired Gun");
        using var back = game.OpenPlugin(Write(mod, t, game));
        var npc = back.Npcs.Single(n => n.EditorID == "CT_Hitter");
        Assert.Equal(template.FormKey, npc.DefaultTemplate.FormKey);
        Assert.Null(npc.TemplateActors);
        Assert.Equal("Hired Gun", npc.Name!.String);
        if (localized)
            foreach (var l in Localized.Languages)
                Assert.True(npc.Name.TryLookup(l, out var s) && s == "Hired Gun", l.ToString());
    }

    [Theory]
    [InlineData(true, false, 0x88090u)]
    [InlineData(true, true, 0x88092u)]
    [InlineData(false, false, 0x80010u)]
    public void SpawnedAliasesMakeOneAliasPerCharacterAndASlateGoesInTheFirst(bool startDisabled, bool optional, uint flags)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = NewMod();
        var npc = Characters.Npc(mod, "CT_Hitter", Fighter(mod), "Hired Gun");
        var slate = mod.Books.AddNew("CT_Slate");
        var q = Quests.Basic(mod, "CT_Ambush", "Ambush");
        Quests.FindAlias(q, "Other", mod.Keywords.AddNew("CT_Other").ToLink());
        var at = Quests.FindAlias(q, "Where", mod.Keywords.AddNew("CT_Where").ToLink());
        var squad = Quests.SpawnedAliases(q, "Hitter", npc.ToLink(), at, count: 3, startDisabled: startDisabled, optional: optional);
        Assert.Equal(["Hitter01", "Hitter02", "Hitter03"], squad.Select(a => a.Name));
        Assert.Equal([2u, 3u, 4u], squad.Select(a => a.ID));
        Assert.Equal(squad, q.Aliases!.Skip(2).Cast<QuestReferenceAlias>());
        Quests.CreatedAlias(q, "Slate", slate.ToLink(), squad[1], inside: true);

        var fields = Records(File.ReadAllBytes(Write(mod, t, game)), "QUST").Single().Fields;
        var starts = Enumerable.Range(0, fields.Count).Where(i => fields[i].Sig == "ALST").ToList();
        Assert.Equal(6, starts.Count);
        for (var i = 2; i < 6; i++)
        {
            var alias = fields.Skip(starts[i]).TakeWhile((f, k) => k == 0 || f.Sig != "ALST").ToList();
            Assert.Equal("ALST,ALID,FNAM,ALFG,ALCO,ALCA,ALCL,VTCK,ALED", string.Join(",", alias.Select(f => f.Sig)));
            var made = i < 5;
            Assert.Equal(made ? flags : 0x80000u, BitConverter.ToUInt32(alias[2].Data));
            Assert.Equal(Id(made ? npc.FormKey : slate.FormKey), Low(alias[4].Data));
            Assert.Equal(made ? new byte[] { 1, 0, 0, 0 } : [3, 0, 0, 0x80], alias[5].Data);   // at alias 1; in alias 3
        }
    }

    [Fact]
    public void NpcRefusesBadInputAndAddsNothing()
    {
        var mod = NewMod();
        var template = Fighter(mod);
        var before = mod.EnumerateMajorRecords().Count();
        void Refused(string expected, Action a)
        {
            Assert.Contains(expected, Assert.Throws<ArgumentException>(a).Message);
            Assert.Equal(before, mod.EnumerateMajorRecords().Count());
        }
        Refused("needs an EditorID", () => Characters.Npc(mod, " ", template, "Hired Gun"));
        Refused("needs a name", () => Characters.Npc(mod, "CT_Hitter", template, " "));
        Refused("already has a record named CT_Fighter", () => Characters.Npc(mod, "ct_fighter", template, "Hired Gun"));
        foreach (var flag in new[] { Npc.Flag.IsGhost, Npc.Flag.Invulnerable })
        {
            template.Flags = flag;
            Refused($"CT_Fighter has the {flag} flag", () => Characters.Npc(mod, "CT_Hitter", template, "Hired Gun"));
        }
        template.Flags = 0;
        template.Race.SetTo(FormKey.Null);
        Refused("CT_Fighter has no race", () => Characters.Npc(mod, "CT_Hitter", template, "Hired Gun"));
    }

    [Fact]
    public void SpawnedAliasesRefuseBadInputAndAddNothing()
    {
        var mod = NewMod();
        var npc = Characters.Npc(mod, "CT_Hitter", Fighter(mod), "Hired Gun").ToLink();
        var kw = mod.Keywords.AddNew("CT_Where").ToLink();
        var q = Quests.Basic(mod, "CT_Ambush");
        var at = Quests.FindAlias(q, "Where", kw);
        Quests.FindAlias(q, "Hitter02", kw);
        var elsewhere = Quests.FindAlias(Quests.Basic(mod, "CT_Other"), "Where", kw);
        void Refused(string expected, Action a)
        {
            Assert.Contains(expected, Assert.ThrowsAny<ArgumentException>(a).Message);
            Assert.Equal(2, q.Aliases!.Count);
        }
        Refused("already has an alias named \"Hitter02\"", () => Quests.SpawnedAliases(q, "Hitter", npc, at, count: 3));
        Refused("needs a name", () => Quests.SpawnedAliases(q, " ", npc, at));
        Refused("from 1 to 99", () => Quests.SpawnedAliases(q, "Gun", npc, at, count: 0));
        Refused("from 1 to 99", () => Quests.SpawnedAliases(q, "Gun", npc, at, count: 100));
        Refused("is not on CT_Ambush", () => Quests.SpawnedAliases(q, "Gun", npc, elsewhere));
        Assert.Equal(99, Quests.SpawnedAliases(q, "Gun", npc, at, count: 99).Count);
    }

    [Fact]
    public void IdLockKeepsTheCharactersFormId()
    {
        using var t = new TempDir();
        var lockPath = Path.Combine(t.Path, "ids.lock.json");
        (StarfieldMod Mod, Npc Npc, Quest Quest) Build(bool extraFirst)
        {
            var mod = NewMod();
            if (extraFirst) mod.Keywords.AddNew("CT_AddedLater");
            var npc = Characters.Npc(mod, "CT_Hitter", Fighter(mod), "Hired Gun");
            var q = Quests.Basic(mod, "CT_Ambush");
            var at = Quests.FindAlias(q, "Where", mod.Keywords.AddNew("CT_Where").ToLink());
            Quests.SpawnedAliases(q, "Hitter", npc.ToLink(), at, count: 2);
            return (mod, npc, q);
        }
        var first = Build(false);
        Assert.Equal(0, IdLock.Apply(first.Mod, lockPath).Moved);
        var again = Build(true);
        Assert.NotEqual(first.Npc.FormKey, again.Npc.FormKey);
        Assert.True(IdLock.Apply(again.Mod, lockPath).Moved > 0);
        Assert.Equal(first.Npc.FormKey, again.Mod.Npcs.Single(n => n.EditorID == "CT_Hitter").FormKey);
        Assert.All(again.Mod.Quests.Single().Aliases!.Skip(1).Cast<QuestReferenceAlias>(),
            a => Assert.Equal(first.Npc.FormKey, a.CreateReferenceToObject!.Object.FormKey));
    }
}

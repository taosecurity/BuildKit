// Quests.UniqueAlias: a reference alias filled with a unique character (ALUA). The expected fields are the vanilla
// layout, typed in here: no game files are read.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;
using Xunit;
using static BuildKit.Tests.QuestHelpersTests;

namespace BuildKit.Tests;

public class UniqueAliasTests
{
    [Theory]
    [InlineData(false, 0u)]
    [InlineData(true, 0x2u)]
    public void UniqueAliasHasTheVanillaFieldsAndReadsBack(bool optional, uint flags)
    {
        using var t = new TempDir();
        using var game = new GameData(t.Path);
        var mod = Plugin.New("QuestTest.esm", PluginStyle.Light, "test", "quests");
        var kw = mod.Keywords.AddNew("UT_Kw").ToLink();
        var npc = mod.Npcs.AddNew("UT_Clerk");
        var q = Quests.Basic(mod, "UT_Quest", "Quest");
        Quests.FindAlias(q, "Box", kw);
        var a = Quests.UniqueAlias(q, "Clerk", npc.ToLink(), optional);
        Assert.Equal(1u, a.ID);
        Assert.Same(a, q.Aliases![1]);

        var path = Write(mod, t, game);
        var fields = Records(File.ReadAllBytes(path), "QUST").Single().Fields;
        var alias = fields.Skip(fields.FindLastIndex(f => f.Sig == "ALST")).ToList();
        Assert.Equal("ALST,ALID,FNAM,ALFG,ALUA,VTCK,ALED", string.Join(",", alias.Select(f => f.Sig)));
        Assert.Equal(BitConverter.GetBytes(1u), alias[0].Data);
        Assert.Equal("Clerk\0"u8.ToArray(), alias[1].Data);
        Assert.Equal(BitConverter.GetBytes(flags), alias[2].Data);
        Assert.Equal(new byte[4], alias[3].Data);
        Assert.Equal(Id(npc.FormKey), Low(alias[4].Data));
        Assert.Equal(new byte[4], alias[5].Data);
        Assert.Empty(alias[6].Data);

        using var back = game.OpenPlugin(path);
        var read = Assert.IsAssignableFrom<IQuestReferenceAliasGetter>(back.Quests.Single().Aliases![1]);
        Assert.Equal(npc.FormKey, read.UniqueActor.FormKey);
        Assert.True(read.ForcedReference.IsNull);
    }

    [Fact]
    public void UniqueAliasRefusesATakenOrBlankName()
    {
        var mod = Plugin.New("QuestTest.esm", PluginStyle.Light, "test", "quests");
        var npc = mod.Npcs.AddNew("UT_Clerk").ToLink();
        var q = Quests.Basic(mod, "UT_Quest");
        Quests.UniqueAlias(q, "Clerk", npc);
        Assert.Contains("already has an alias named \"Clerk\"", Assert.Throws<ArgumentException>(() => Quests.UniqueAlias(q, "Clerk", npc)).Message);
        Assert.Throws<ArgumentException>(() => Quests.UniqueAlias(q, " ", npc));
        Assert.Single(q.Aliases!);
    }
}

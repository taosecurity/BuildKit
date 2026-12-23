// A quest alias filled with a unique character (for talk-menu entries on named characters). Field
// order and fixed values copy the vanilla layout:
//   ALST ID, ALID, FNAM flags, ALFG 0, ALUA the character (NPC_), VTCK 0, ALED
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Starfield;

namespace BuildKit;

public static partial class Quests
{
    /// <summary>A reference alias filled with the one reference of a unique character (ALUA), as the game's own quests
    /// reach their named characters. <paramref name="npc"/> = the character's NPC record, which must have the Unique
    /// flag (every character the sampled vanilla quests fill this way has it). optional = the quest still starts if the
    /// character can't be found.</summary>
    public static QuestReferenceAlias UniqueAlias(Quest quest, string name, IFormLinkGetter<INpcGetter> npc, bool optional = false)
    {
        var a = RefAlias(quest, name, 0, optional);
        a.UniqueActor.SetTo(npc.FormKey);
        return Add(quest, a);
    }
}

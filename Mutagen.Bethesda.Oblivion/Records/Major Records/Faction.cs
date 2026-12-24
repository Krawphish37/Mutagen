using Mutagen.Bethesda.Plugins.Binary.Streams;

namespace Mutagen.Bethesda.Oblivion;

public partial class Faction
{
    [Flags]
    public enum FactionFlag
    {
        HiddenFromPlayer = 0x01,
        Evil = 0x02,
        SpecialCombat = 0x04
    }
}

partial class FactionBinaryWriteTranslation
{
    internal static partial bool CustomBinaryWrite(MutagenWriter writer, IFactionGetter item)
    {
        if (item.Ranks.All(rank => rank.RankNumber != null)) return false;
        // A rank without a number gets its place in the list
        var numbered = (Faction)item.DeepCopy();
        for (int i = 0; i < numbered.Ranks.Count; i++)
        {
            numbered.Ranks[i].RankNumber ??= i;
        }
        Instance.Write(writer: writer, item: numbered, translationParams: default);
        return true;
    }
}

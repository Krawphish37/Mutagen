using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class ResourceGenerationDataValues
{
    /// <summary>The bytes of one tier: ten floats</summary>
    public const int TierLength = 40;

    /// <summary>
    /// How many tiers each of the two groups has in DNAM at a form version, as the loader reads it (+9EED50)
    /// </summary>
    public static int TierCount(int formVersion) => formVersion < 248 ? 4 : formVersion < 272 ? 5 : formVersion < 275 ? 6 : 7;
}

// The generated overlay places the groups and tiers where the current form has them. An older form has fewer tiers a
// group, so its second group starts earlier: those are read out here, a tier the file lacks staying zero.
partial class ResourceGenerationDataValuesBinaryOverlay
{
    private int Tiers => ResourceGenerationDataValues.TierCount(_package.FormVersion?.FormVersion ?? int.MaxValue);

    private bool Tier(int group, int tier, out ReadOnlyMemorySlice<byte> bytes)
    {
        var at = (group * Tiers + tier) * ResourceGenerationDataValues.TierLength;
        var has = tier < Tiers && _structData.Length >= at + ResourceGenerationDataValues.TierLength;
        bytes = has ? _structData.Slice(at, ResourceGenerationDataValues.TierLength) : default;
        return has;
    }

    public partial IResourceGenerationBiomeDataGetter GetBiomeCustom(int location)
    {
        if (Tiers == 7) return ResourceGenerationBiomeDataBinaryOverlay.ResourceGenerationBiomeDataFactory(_structData, _package, default(TypedParseParams));
        var ret = new ResourceGenerationBiomeData();
        if (Tier(0, 0, out var common))
        {
            ret.Common = ResourceGenerationBiomeCommonTierBinaryOverlay.ResourceGenerationBiomeCommonTierFactory(common, _package, default(TypedParseParams)).DeepCopy();
        }
        ResourceGenerationBiomeTier Read(int tier, ResourceGenerationBiomeTier absent) => Tier(0, tier, out var bytes)
            ? ResourceGenerationBiomeTierBinaryOverlay.ResourceGenerationBiomeTierFactory(bytes, _package, default(TypedParseParams)).DeepCopy()
            : absent;
        ret.Uncommon = Read(1, ret.Uncommon);
        ret.Rare = Read(2, ret.Rare);
        ret.Exotic = Read(3, ret.Exotic);
        ret.Unique = Read(4, ret.Unique);
        ret.Special = Read(5, ret.Special);
        ret.Everywhere = Read(6, ret.Everywhere);
        return ret;
    }

    public partial IResourceGenerationCellDataGetter GetCellCustom(int location)
    {
        if (Tiers == 7) return ResourceGenerationCellDataBinaryOverlay.ResourceGenerationCellDataFactory(_structData.Slice(7 * ResourceGenerationDataValues.TierLength), _package, default(TypedParseParams));
        var ret = new ResourceGenerationCellData();
        ResourceGenerationCellTier Read(int tier, ResourceGenerationCellTier absent) => Tier(1, tier, out var bytes)
            ? ResourceGenerationCellTierBinaryOverlay.ResourceGenerationCellTierFactory(bytes, _package, default(TypedParseParams)).DeepCopy()
            : absent;
        ret.Common = Read(0, ret.Common);
        ret.Uncommon = Read(1, ret.Uncommon);
        ret.Rare = Read(2, ret.Rare);
        ret.Exotic = Read(3, ret.Exotic);
        ret.Unique = Read(4, ret.Unique);
        ret.Special = Read(5, ret.Special);
        ret.Everywhere = Read(6, ret.Everywhere);
        return ret;
    }
}

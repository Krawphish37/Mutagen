namespace Mutagen.Bethesda.Starfield;

public partial class Resource
{
    public enum RarityEnum
    {
        Common,
        Uncommon,
        Rare,
        Exotic,
        Unique,
        UniqueToHe3,
        // 6 is on Water and on four manufactured primers in Starfield.esm, so official's UniqueToH20 is not proven
        // (left: not settled)
        Everywhere,
    }
}
namespace Mutagen.Bethesda.Starfield;

public partial class Biome
{
    public enum TypeEnum
    {
        Default,
        Ocean,
        Polar,
        Mountain,
        Swamp,
        Archipelago,
        GasGiant
    }

    public enum TerrainMask
    {
        Base,
        // FlowNoiseDataTexture (UX00) stands only with 1, SolidNoiseDataTexture (YX00) only with 5 (M101)
        Flow,
        FlatOuter,
        FlatInner,
        Talus,
        Solid,
        Path
    }
}
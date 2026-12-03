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

    // The game's own table of mask names (0x144A57018, indexed by the mask byte in the density-map code): Base, Flow,
    // FlatOuter, FlatInner, Talus, Solid, Path. The noise textures fill the same slots: UX00 (Flow) slot 1, YX00 (Solid) slot 5.
    public enum TerrainMask
    {
        Base,
        Flow,
        FlatOuter,
        FlatInner,
        Talus,
        Solid,
        Path
    }
}
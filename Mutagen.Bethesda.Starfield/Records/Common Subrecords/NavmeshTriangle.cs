namespace Mutagen.Bethesda.Starfield;

public partial class NavmeshTriangle
{
    [Flags]
    public enum Flag
    {
        EdgeLink_0_1 = 0x0001,
        EdgeLink_1_2 = 0x0002,
        EdgeLink_2_0 = 0x0004,
        NoLargeCreatures = 0x0010,
        Overlapping = 0x0020,
        Preferred = 0x0040,
        Water = 0x0200,
        Door = 0x0400,
        Found = 0x0800,
        // Set by navmesh generation on every triangle the flood fill from the seed markers did not reach (+6B8BA0);
        // pathfinding reads it for the platform traversal costs (+1925D30). The Creation Kit: "Show Platform triangles"
        Platform = 0x1000,
    }

    /// <summary>
    /// The byte before Flags. Water, HeightCheck and ShoreWater are confirmed in the game's code;
    /// the others are the names of the Creation Kit's Navmesh window for the same bits.
    /// </summary>
    [Flags]
    public enum PathingFlag
    {
        NoLargeCreature = 0x01,
        Preferred = 0x02,
        Water = 0x04,
        /// <summary>
        /// Set by the game, cleared on load: never stored
        /// </summary>
        Door = 0x08,
        Layer = 0x10,
        HighCostPath = 0x20,
        HeightCheck = 0x40,
        /// <summary>
        /// Set by the game's navmesh builder on a water triangle that the waterline crosses
        /// </summary>
        ShoreWater = 0x80,
    }
}
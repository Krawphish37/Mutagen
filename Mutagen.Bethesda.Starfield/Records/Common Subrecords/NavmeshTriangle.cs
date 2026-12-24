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
        // On 4,708,213 of 20,993,444 triangles. Not Skyrim's Preferred: that is bit 0x2 of Unknown, whose share of a navmesh's triangles the map
        // entry (NVMI) of that navmesh holds
        Unknown6 = 0x0040,
        Water = 0x0200,
        Door = 0x0400,
        Found = 0x0800,
    }
}
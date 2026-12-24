namespace Mutagen.Bethesda.Fallout4;

public partial class StaticCollection
{
    [Flags]
    public enum MajorFlag
    {
        // Bit 4, as on statics and doors: 88 collections have it, 043AB6:DLCNukaWorld.esm for one, and none has 0x4
        NonOccluder = 0x00000010,
        HiddenFromLocalMap = 0x00000200,
        Loadscreen = 0x00000400,
        UsedAsPlatform = 0x00000800,
        HasDistantLod = 0x00008000,
        Obstacle = 0x02000000,
        NavMeshGenerationFilter = 0x04000000,
        NavMeshGenerationBoundingBox = 0x08000000,
        NavMeshGenerationGround = 0x40000000
    }
}
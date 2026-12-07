using Mutagen.Bethesda.Starfield.Internals;

namespace Mutagen.Bethesda.Starfield;

public partial class Container
{
    [Flags]
    public enum MajorFlag
    {
        HasDistantLod = 0x0000_8000,
        RandomAnimStart = 0x0001_0000,
        Obstacle = 0x0200_0000,
        NavMeshFilter = 0x0400_0000,
        NavMeshBoundingBox = 0x0800_0000,
        NavMeshOnlyCut = 0x1000_0000,
        // C56: was 0x1000_0000, the same bit as NavMeshOnlyCut; xEdit bit 29
        NavMeshIgnoreErosion = 0x2000_0000,
        NavMeshGround = 0x4000_0000
    }

    [Flags]
    public enum Flag
    {
        AllowSoundsWhenAnimation = 0x01,
        Respawns = 0x02,
        ShowOwner = 0x04,
        // Neither program sets or reads it. In the official plugins it is on exactly the 205 containers with APPR
        // (outpost harvesters and builders), but three mod containers have APPR without it, so it is not derived
        // from APPR. Purpose not determined (roundtrip/overnight/uk-g, uk-k)
        Unknown3 = 0x08,
    }

    public enum Property
    {
        Keyword = RecordTypeInts.CKEY,
    }

    public const string ObjectModificationName = "Container_InstanceData";
}
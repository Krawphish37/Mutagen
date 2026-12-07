namespace Mutagen.Bethesda.Starfield;

partial class PackIn
{
    // Record header flags (xEdit calls 0x200 Instanced)
    [Flags]
    public enum MajorFlag
    {
        Prefab = 0x0000_0200,
        CalcLPIs = 0x0000_0400,
        InstancedStatic = 0x0000_0800,
        PackInUseOnly = 0x0000_2000,
        Obstacle = 0x0200_0000,
    }

    // FNAM (xEdit)
    [Flags]
    public enum Flag
    {
        // No name in either program; the Creation Kit has no control for it and only clears it when Fixed is toggled.
        // The game's instance builder (+A1D4C0) places the children one by one from their own placement rules when
        // this is set or Fixed is clear, and keeps their positions relative to the pack-in otherwise. On 622 landscape
        // pack-ins, 101 of them Fixed (roundtrip/overnight/uk-f)
        IndividualPlacement = 0x01,
        GroupedWorkshopObject = 0x02,
        Fixed = 0x04,
        Grouped = 0x08,
        OneMotion = 0x10,
        UserDefinedPrimitives = 0x20,
        OverrideDirtiness = 0x40,
        // Bits 7 to 30 are no flags: thirteen of them are set on one record only, OPMinePod18MHexA01PackIn
        // (PKIN 0071E9:Starfield.esm, 0x582F35E0), and neither program tests a bit above 6
    }
}

namespace Mutagen.Bethesda.Starfield;

public partial class ObjectPaletteDefaults
{
    [Flags]
    public enum Flag
    {
        ConformToSlope = 0x00001,
        RotateZToSlope = 0x00004,
        SlopLimitIsMinSlope = 0x00008,
        PlaceAsMarker = 0x00010,
        OutsideWaterHeight = 0x00020,
        // Only PIRocksVolcanicRoughXLarge02 (01ED4E:Starfield.esm) sets 0x1000 and 0x2000
        Unknown12 = 0x01000,
        Unknown13 = 0x02000,
        Unknown16 = 0x10000,
    }

    public enum FootprintSizes
    {
        XLarge,
        Large,
        Medium,
        Small,
        None
    } 
}
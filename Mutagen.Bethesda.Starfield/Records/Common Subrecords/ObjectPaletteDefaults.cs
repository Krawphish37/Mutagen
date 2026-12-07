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
        // xEdit reads OPDS flags as one byte and these bits as unused bytes; only PIRocksVolcanicRoughXLarge02 (PKIN
        // 01ED4E:Starfield.esm) sets them. The game copies the block into biome placement entries and reads bits 0, 2,
        // 3 and 5 only; the Creation Kit's save keeps byte 1 as loaded and changes bits 0, 2, 3, 4, 5. Purpose not
        // determined (roundtrip/overnight/uk-g, uk-l). One mod also sets bits 8 and 14 (0x4100) on two NPC_.
        Unknown12 = 0x01000,
        Unknown13 = 0x02000,
        // On 160 biome GNAM entries in Starfield.esm only; the game replaces an entry's flags with the pack-in's own
        // (+7A0CC0), so it has no effect there (roundtrip/overnight/uk-l)
        Unknown16 = 0x10000,
    }

    // Starfield stores X-Large 0, Large 1, Medium 2, Small 3 and None 5; there is no 4
    public enum FootprintSizes
    {
        XLarge = 0,
        Large = 1,
        Medium = 2,
        Small = 3,
        None = 5
    }
}
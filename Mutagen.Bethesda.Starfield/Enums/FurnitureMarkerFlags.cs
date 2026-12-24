namespace Mutagen.Bethesda.Starfield;

[Flags]
public enum FurnitureMarkerFlags : uint
{
    InteractionPoint0 = 0x0000_0001,
    InteractionPoint1 = 0x0000_0002,
    InteractionPoint2 = 0x0000_0004,
    InteractionPoint3 = 0x0000_0008,
    InteractionPoint4 = 0x0000_0010,
    InteractionPoint5 = 0x0000_0020,
    InteractionPoint6 = 0x0000_0040,
    InteractionPoint7 = 0x0000_0080,
    InteractionPoint8 = 0x0000_0100,
    InteractionPoint9 = 0x0000_0200,
    InteractionPoint10 = 0x0000_0400,
    InteractionPoint11 = 0x0000_0800,
    InteractionPoint12 = 0x0000_1000,
    InteractionPoint13 = 0x0000_2000,
    InteractionPoint14 = 0x0000_4000,
    InteractionPoint15 = 0x0000_8000,
    InteractionPoint16 = 0x0001_0000,
    InteractionPoint17 = 0x0002_0000,
    InteractionPoint18 = 0x0004_0000,
    InteractionPoint19 = 0x0008_0000,
    // 0x0010_0000 and 0x0020_0000 are no interaction points: the first is on 285 furniture, whose markers the points below
    // it already count, and none has points 5 to 19 (M101)
    AllowAwakeSound = 0x0040_0000,
    EnterWithWeaponDrawn = 0x0080_0000,
    PlayAnimWhenFull = 0x0100_0000,
    DisablesActivation = 0x0200_0000,
    IsPerch = 0x0400_0000,
    MustExitToTalk = 0x0800_0000,
    UseStaticAvoidNode = 0x1000_0000,
    IsSitFurniture = 0x4000_0000,
    IsSleepFurniture = 0x8000_0000,
}
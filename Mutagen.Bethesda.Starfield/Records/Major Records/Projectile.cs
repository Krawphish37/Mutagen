namespace Mutagen.Bethesda.Starfield;

partial class Projectile
{
    [Flags]
    public enum Flag
    {
        Hitscan = 0x0001,
        Explosion = 0x0002,
        AltTrigger = 0x0004,
        MuzzleFlash = 0x0008,
        CanBeDisabled = 0x0020,
        CanBePickedUp = 0x0040,
        Supersonic = 0x0080,
        PinsLimbs = 0x0100,
        PassThroughSmallTransparent = 0x0200,
        DisableCombatAimCorrection = 0x0400,
        PenetratesGeometry = 0x0800,
        ContinuousUpdate = 0x1000,
        SeeksTarget = 0x2000
    }

    /// <summary>
    /// The projectile's type: the byte after UnknownPROD3 in PROD (official read Fallout 4's flag values from bytes 2-3,
    /// which belong to Flags). Over every installed plugin: 1 on grenades, mines and spit, 4 on gas clouds and
    /// flamethrowers. Not named: 0, on missiles and rockets but mostly on plain ship-weapon shots; 2, on beams and on
    /// plain bullets; 7 and 8 (M48, M76)
    /// </summary>
    public enum TypeEnum
    {
        Lobber = 1,
        Cone = 4,
    }
}
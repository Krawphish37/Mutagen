namespace Mutagen.Bethesda.Fallout3;

public partial class Explosion
{
    /// <summary>
    /// 0x01 is on in every explosion of the installed plugins (182 in Fallout 3, 225 in New Vegas) and has no name here.
    /// By the games' code it says that Radius, ISRadius and RadiationRadius are in game units; without it they are taken
    /// as feet and multiplied. A new explosion starts with it: add flags to it (|=) rather than setting them alone.
    /// </summary>
    [Flags]
    public enum Flag
    {
        AlwaysUsesWorldOrientation = 0x002,
        KnockDownAlways = 0x004,
        KnockDownByFormula = 0x008,
        IgnoreLosCheck = 0x010,
        PushExplosionSourceRefOnly = 0x020,
        IgnoreImageSpaceSwap = 0x040,
    }
}

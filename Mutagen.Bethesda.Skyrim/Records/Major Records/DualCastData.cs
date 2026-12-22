namespace Mutagen.Bethesda.Skyrim;

public partial class DualCastData
{
    [Flags]
    public enum InheritScaleType
    {
        HitEffectArt = 0x1,
        Projectile = 0x2,
        Explosion = 0x4,
    }
}
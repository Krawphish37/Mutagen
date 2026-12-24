namespace Mutagen.Bethesda.Fallout3;

public partial class PlacedPrimitive
{
    public enum TypeEnum
    {
        None,
        Box,
        Sphere,
        /// <summary>
        /// A flat rectangle, X by Z, and not only of portals: of those in FalloutNV.esm 2,189 stand on the collision marker, 851 on the
        /// portal marker (000020) and 71 on the plane marker (000017), in Fallout3.esm 540, 577 and 197. Y says nothing: as stored it is
        /// 0 or 1 in all 6,797 installed ones of the two games
        /// </summary>
        Plane,
    }
}

namespace Mutagen.Bethesda.Fallout3;

public partial class PlacedPrimitive
{
    public enum TypeEnum
    {
        None,
        Box,
        Sphere,
        /// <summary>
        /// A flat rectangle, X by Z. Y says nothing: as stored it is 0 or 1 in all 10,880 of Skyrim, Fallout 3 and New Vegas
        /// </summary>
        Plane,
    }
}

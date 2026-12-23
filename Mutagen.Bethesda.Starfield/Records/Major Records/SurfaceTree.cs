namespace Mutagen.Bethesda.Starfield;

partial class SurfaceTreeBinaryWriteTranslation
{
    /// <summary>
    /// The files hold FNAM, GNAM, FNAM, GNAM, and which field one fills goes by what stands in front of it: without a
    /// first GNAM, a second FNAM or GNAM that follows none, or the other type's first one, was read back as the first.
    /// An empty first GNAM keeps both in their places. With both FNAMs there they are told apart, and nothing is added
    /// </summary>
    private static bool HoldsPlaceOfGNAM(ISurfaceTreeGetter item) => item.SurfacePatterns2 != null
        ? item.SurfacePatterns == null
        : item.GNAM2 != null;
}

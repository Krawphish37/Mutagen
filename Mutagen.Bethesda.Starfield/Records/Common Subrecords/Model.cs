namespace Mutagen.Bethesda.Starfield;

public partial class Model
{
    [Flags]
    public enum Flag
    {
        HasFaceBonesModel = 0x01,
        HasFirstPersonModel = 0x02
    }
}

partial class ModelBinaryWriteTranslation
{
    /// <summary>
    /// The second MOLM is known by the first in front of it: set alone, it was read back as
    /// <see cref="IModelGetter.MaterialSwaps"/>. An empty first one (a count of 0) keeps it in its place
    /// </summary>
    private static bool HoldsPlaceOfMaterialSwaps(IModelGetter item) => item.MaterialSwaps2 != null;
}

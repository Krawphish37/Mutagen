namespace Mutagen.Bethesda.Fallout4;

public static class CombinedMeshExt
{
    /// <summary>
    /// Makes the game show a changed object that is part of a combined mesh (precombined mesh) of its cell. The place and shape of such an
    /// object are baked into the mesh, and the game shows that, until a plugin holds the object with a later date than the cell's
    /// <see cref="ICellGetter.PreCombinedFilesTimestamp"/>, or without one. An override has the old date of what it was copied from; this
    /// takes it off (the low 2 bytes of VersionControl). <br/>
    /// The price: the game then draws all objects of the cell one by one, which is slower. So call it only for an object that was changed
    /// in a way that can be seen. <br/>
    /// Nothing changes for an object that isn't among the cell's <see cref="ICellGetter.CombinedMeshReferences"/>, nor for one that
    /// comes from another plugin than the cell itself.
    /// </summary>
    /// <param name="placed">The overridden object, in the mod that is to be written</param>
    public static void InvalidateCombinedMeshes(this IPlaced placed)
    {
        placed.VersionControl &= 0xFFFF_0000;
    }

    /// <summary>
    /// Makes the game show a changed landscape in a cell that has combined meshes, as
    /// <see cref="InvalidateCombinedMeshes(IPlaced)"/> does for an object, and at the same price
    /// </summary>
    /// <param name="landscape">The overridden landscape, in the mod that is to be written</param>
    public static void InvalidateCombinedMeshes(this ILandscape landscape)
    {
        landscape.VersionControl &= 0xFFFF_0000;
    }
}

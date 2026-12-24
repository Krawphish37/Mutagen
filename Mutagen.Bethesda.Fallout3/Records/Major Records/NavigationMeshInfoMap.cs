namespace Mutagen.Bethesda.Fallout3;

public partial class NavigationMeshInfoMap
{
    partial void CustomCtor()
    {
        // As in a navmesh: without NVER the game takes the map for version 1, and below 5 it doesn't read the connections (NVCI).
        // Only for a new one: while one is being read it has no FormKey yet
        if (!FormKey.IsNull) Version = NavigationMesh.CurrentVersion;
    }
}

partial class NavigationMeshInfoMapSetterCommon
{
    private static void VersionCustomClear(INavigationMeshInfoMap item) => item.Version = NavigationMesh.CurrentVersion;
}

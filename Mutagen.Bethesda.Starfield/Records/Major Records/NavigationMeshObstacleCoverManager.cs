namespace Mutagen.Bethesda.Starfield;

partial class NavigationMeshObstacleManagerSubObject
{
    // Which of the obstacle's four sides have cover; the number of bits set equals the number of runs of cover segments
    [Flags]
    public enum CoverSide
    {
        Side1 = 0x01,
        Side2 = 0x02,
        Side3 = 0x04,
        Side4 = 0x08,
    }
}

namespace Mutagen.Bethesda.Starfield;

public partial class CellGrid
{
    [Flags]
    public enum Flag
    {
        Quad1 = 0x01,
        Quad2 = 0x02,
        Quad3 = 0x04,
        Quad4 = 0x08,
    }
}
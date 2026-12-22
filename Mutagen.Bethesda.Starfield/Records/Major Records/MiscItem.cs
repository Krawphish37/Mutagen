namespace Mutagen.Bethesda.Starfield;

public partial class MiscItem
{
    [Flags]
    public enum MajorFlag
    {
        CalcFromComponents = 0x0000_0800,
        PackInUseOnly = 0x0000_2000
    }
}
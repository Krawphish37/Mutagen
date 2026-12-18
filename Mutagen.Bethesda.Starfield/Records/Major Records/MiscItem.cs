namespace Mutagen.Bethesda.Starfield;

public partial class MiscItem
{
    // Record header flags (bits 11 and 13; these used to be written as the plain numbers 11 and 13)
    [Flags]
    public enum MajorFlag
    {
        CalcFromComponents = 0x0000_0800,
        PackInUseOnly = 0x0000_2000,
    }
}

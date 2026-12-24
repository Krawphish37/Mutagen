namespace Mutagen.Bethesda.Starfield;

public partial class Transform
{
    // ToDo
    // Copy Paste Risk
    [Flags]
    public enum MajorFlag
    {
        // Bit 16: on 59 transforms; 0x8000 is on none
        AroundOrigin = 0x0001_0000
    }
}
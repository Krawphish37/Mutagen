namespace Mutagen.Bethesda.Fallout4;

public partial class Transform
{

    [Flags]
    public enum MajorFlag
    {
        // Bit 16: on 116 transforms; 0x8000 is on none
        AroundOrigin = 0x0001_0000
    }
}
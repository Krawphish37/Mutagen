namespace Mutagen.Bethesda.Starfield;

public partial class IdleAnimation
{
    [Flags]
    public enum Flag
    {
        Loose = 0x0001,
        Preview = 0x0002,
        // On 5 early test idles; the game reads only bits 0 and 1 and the Creation Kit has no code for it
        Unused4 = 0x0010,
    }
}
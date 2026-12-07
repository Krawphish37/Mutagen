namespace Mutagen.Bethesda.Starfield;

partial class CameraPath
{
    [Flags]
    public enum Flags
    {
        Disable = 0x0001,
        ShotList = 0x0002,
        DynamicCameraTimes = 0x0004,
        // The Creation Kit's checkbox "Ignore Order", enabled only with Randomize Paths; no game read was found
        IgnoreOrder = 0x0008,
        RandomizePaths = 0x0040,
        NotMustHaveCameraShots = 0x0080,
    }
}
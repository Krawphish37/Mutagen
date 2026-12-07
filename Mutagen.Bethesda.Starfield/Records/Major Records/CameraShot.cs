namespace Mutagen.Bethesda.Starfield;

partial class CameraShot
{
    public enum ActionType
    {
        Shoot,
        Fly,
        Hit,
        Zoom,
    }

    public enum LocationType
    {
        Attacker,
        Projectile,
        Target,
        LeadActor,
    }
    
    [Flags]
    public enum Flag
    {
        PositionFollowsLocation = 0x01,
        RotationFollowsTarget = 0x02,
        DoNotFollowBone = 0x04,
        FirstPersonCamera = 0x08,
        NoTracer = 0x10,
        StartAtTimeZero = 0x20,
        DoNotResetLocationSpring = 0x40,
        DoNotResetTargetSpring = 0x80,
        SelectableSceneCamera = 0x100,
        FreeCamera = 0x200,
        // On one shot only (Starfield.esm PlayerShipDeathCam, the only shot of the player ship's death camera path),
        // and a mod's copy of it. The game does not test it; the Creation Kit has controls and properties for bits
        // 0 to 9 only. Purpose not determined (roundtrip/overnight/uk-g, uk-k)
        Unknown10 = 0x400,
    }
}
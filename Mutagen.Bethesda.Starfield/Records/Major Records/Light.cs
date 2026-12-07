namespace Mutagen.Bethesda.Starfield;

partial class Light
{
    [Flags]
    public enum MajorFlag
    {
        NonPlayable = 0x0000_0004,
        HiddenFromLocalMap = 0x0000_0200,
        AdaptiveLighting = 0x0000_8000,
        RandomAnimStart = 0x0001_0000,
        HasCurrents = 0x0008_0000,
        Obstacle = 0x0200_0000,
        PortalStrict = 0x1000_0000
    }

    // Starfield's light flags (DAT2), as in xEdit's Starfield definitions; bit 0 has no name
    [Flags]
    public enum Flag
    {
        // Fallout 4's "Dynamic" (Fallout4.exe sets it on a light under a transform controller and treats the light as
        // dynamic). Neither Starfield program sets or reads it; the editor keeps it through copies and saves, which is
        // how 1,918 of 1,938 lights carry it (roundtrip/overnight/uk-g, uk-j)
        UnusedDynamic = 0x0000_0001,
        CanBeCarried = 0x0000_0002,
        Negative = 0x0000_0004,
        OffByDefault = 0x0000_0010,
        DisableSpecular = 0x0000_0020,
        DisableDistanceAttenuation = 0x0000_0040,
        IsDirectSpotlight = 0x0000_0080,
        UsePbrValue = 0x0000_0100,
        FocusSpotlightBeam = 0x0000_0200,
        // On 18 abandoned test lights of Starfield.esm only; neither program sets or reads it, and the old-format
        // conversion never produces it. Purpose not determined (roundtrip/overnight/uk-g, uk-j)
        Unknown10 = 0x0000_0400,
        // The base light's default for static shadow maps: the Creation Kit's property StaticShadowMap (CK 2785E40
        // sets, CK 2789EE0 reads); the game copies it into the light's creation parameters (+A67C20), and a reference
        // overrides it with XLSM (LightStaticShadowMap). The Light window lacks the checkbox, so its save clears the
        // bit; no base light in Data has it (roundtrip/overnight/uk-j)
        StaticShadowMap = 0x0000_0800,
        ExternallyControlled = 0x0000_1000,
    }

    public enum LightType
    {
        Omnidirectional,
        ShadowSpotlight,
        NonShadowSpotlight
    }

    public enum FlickerEffectOption
    {
        None,
        Flicker,
        Pulse
    }

    [Flags]
    public enum LightLayer
    {
        Default = 0x1,
        Helmet = 0x2,
        ShipInterior = 0x4,
        ShipExterior = 0x8,
        All = 0xF,
    }
}
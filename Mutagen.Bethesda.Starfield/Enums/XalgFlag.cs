namespace Mutagen.Bethesda.Starfield;

/// <summary>
/// XALG flags, on base objects and placed references.  Names are xEdit's (its list is from Fallout 76, marked
/// "probably wrong", and Fallout 76's layout differs: its decal flag is bit 2, Starfield's is bit 0, which the Creation
/// Kit's reference window sets when "Allow Permanent Projected Decals" is unchecked, CK +25A7596); in Starfield.esm
/// the checkable ones fit: Disable Physics Sim on 933 books and 233 keys,
/// References Are Moveable on projectiles and explosions, Disable Audio Occlusion/Obstruction on sound markers,
/// Non-Interactive on references and actors.  Only bits 0 to 11 occur in Starfield.esm (50,046 XALG).
/// </summary>
[Flags]
public enum XalgFlag : ulong
{
    /// <summary>18,405 in Starfield.esm, all references</summary>
    DisallowPermanentProjectedDecals = 0x1,
    /// <summary>In no plugin. Neither program sets or tests it on a form; the Creation Kit's form properties name
    /// bits 3, 6 and 10 only (roundtrip/overnight/uk-g, uk-l)</summary>
    Unused1 = 0x2,
    /// <summary>Likely: references with it skip the 3D fade-in. 1,602 in Starfield.esm (REFR, STAT); unnamed in xEdit</summary>
    NoFadeIn = 0x4,
    DisablePhysicsSim = 0x8,
    /// <summary>A temporary form: the Creation Kit sets it on a game setting or default object "not recognized by
    /// the current EXE", the game on a reference whose load failed. 30 in Data (GMST, DFOB); unnamed in xEdit</summary>
    Temporary = 0x10,
    DisableAudioOcclusionObstruction = 0x20,
    IgnoreAudioObstructionHits = 0x40,
    /// <summary>Editor data: the Creation Kit's ship builder sets it on the cockpit interior pack-in reference it
    /// creates (36 in Starfield.esm, all REFR); the game does not read it</summary>
    ShipBuilderCockpitInterior = 0x80,
    HighCostPath = 0x100,
    NonInteractive = 0x200,
    ReferencesAreMoveable = 0x400,
    DisableLoopSound = 0x800,
    /// <summary>In no plugin. The game keeps it at run time: set on a reference that has the SpaceshipCanLODAnim
    /// keyword (+B40430) and read for ship animation culling (+21239C0)</summary>
    Unknown12 = 0x1000,
    /// <summary>In no plugin. Neither program sets or tests it on a form (roundtrip/overnight/uk-g, uk-l)</summary>
    Unused13 = 0x2000,
}

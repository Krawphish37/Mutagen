namespace Mutagen.Bethesda.Plugins.Binary.Parameters;

/// <summary>
/// Flag to specify what logic to use to ensure the list of scenes and named topics in the mod header (TNAM, the transient types) is
/// accurate. Fallout 4 and Starfield take from it what kind of record a script's link means while that record isn't loaded
/// </summary>
public enum TransientTypesOption
{
    /// <summary>
    /// Do no check: the list is written as the mod's header holds it
    /// </summary>
    NoCheck,

    /// <summary>
    /// Iterate source mod, and add the scenes and the topics with an EditorID that the mod's header doesn't list, as the games' own
    /// plugins do. Nothing is taken off
    /// </summary>
    AddMissing,
}

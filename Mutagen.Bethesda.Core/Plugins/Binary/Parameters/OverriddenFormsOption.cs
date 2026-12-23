namespace Mutagen.Bethesda.Plugins.Binary.Parameters;

/// <summary>
/// Flag to specify what logic to use to ensure a mod's overridden form list in the mod header is accurate
/// </summary>
public enum OverriddenFormsOption
{
    /// <summary>
    /// Do no check: the list is written as the mod's header holds it. Entries of a master that isn't listed any more are left out
    /// </summary>
    NoCheck,

    /// <summary>
    /// Iterate source mod, and list the temporary placed objects and other child records it overrides, as the game's own plugins do.
    /// In Skyrim, Fallout 3 and New Vegas a mod that isn't a master gets no list
    /// </summary>
    Iterate,
}
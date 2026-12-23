namespace Mutagen.Bethesda.Plugins.Binary.Parameters;

/// <summary>
/// What reading does with a plugin whose records share a FormKey (two records whose stored FormIDs read as the same
/// FormKey in one top-level group, e.g. MissionsGalore.esm's GLOB 02000867 and GLOB 03000867; records of different
/// types, such as its GLOB 03000869 and TMLM 02000869, are read, as official reads them)
/// </summary>
public enum DuplicateFormKeyOption
{
    /// <summary>
    /// DuplicateFormKeyException names the plugin and the records that clash. A full read refuses the plugin, and a load
    /// order of fully read plugins drops it (BinaryReadParameters.LoadOrderReadFailures) and loads the rest. An overlay
    /// opens it, and so does a load order of overlays: only reading the group with the clash (or all records) throws.
    /// </summary>
    Refuse,

    /// <summary>
    /// For tools that look inside a broken plugin: it is read as the game reads it, the later record of each pair in its
    /// group and the earlier one dropped (DuplicateRecords.Found is told about each)
    /// </summary>
    KeepLater,
}

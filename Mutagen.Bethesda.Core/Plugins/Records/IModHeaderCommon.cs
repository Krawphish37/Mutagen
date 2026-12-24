using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Records;

public interface IModHeaderCommon : IBinaryItem
{
    IExtendedList<MasterReference> MasterReferences { get; }
    int RawFlags { get; set; }
    uint NumRecords { get; set; }
    uint NextFormID { get; set; }
    string? Author { get; set; }
    string? Description { get; set; }

    /// <summary>
    /// The version recorded in the mod header's stats
    /// </summary>
    float HeaderVersion { get; set; }

    /// <summary>
    /// Sets the listed overridden forms contained in the Mod Header
    /// </summary>
    /// <param name="formKeys">FormKeys to list</param>
    void SetOverriddenForms(IEnumerable<FormKey>? formKeys);
}

/// <summary>
/// Implemented by mod headers that store a count of the mod's interior cells (INCC)
/// </summary>
internal interface IModHeaderInteriorCellCount
{
    /// <summary>
    /// Sets the header's interior cell count to the number of interior cells the mod contains
    /// </summary>
    /// <param name="mod">Mod whose interior cells to count</param>
    void SyncInteriorCellCount(IModGetter mod);
}

/// <summary>
/// Implemented by mod headers that list records by their type (TNAM, the transient types)
/// </summary>
internal interface IModHeaderTransientTypes
{
    /// <summary>
    /// The links to the listed records
    /// </summary>
    IEnumerable<IFormLinkGetter> TransientTypeLinks { get; }

    /// <summary>
    /// The game's number for a type of record that the header lists; null for one that it doesn't
    /// </summary>
    uint? TransientTypeNumber(RecordType type);

    /// <summary>
    /// Adds records to the list of their type
    /// </summary>
    /// <param name="formType">The game's number for the type</param>
    /// <param name="formKeys">Records to add</param>
    void AddTransientTypeLinks(uint formType, IReadOnlyCollection<FormKey> formKeys);
}
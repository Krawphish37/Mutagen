using Loqui.Generation;
using Noggog;

namespace Mutagen.Bethesda.Generation.Modules.Binary;

/// <summary>
/// emptyIf="Method" on a field whose subrecord type stands twice in its object (Starfield Model, MOLM): the two are told
/// apart by their place alone, so a second one without the first is read back as the first. The method, written by hand in
/// the object's write translation class, takes the item and says when the first is written empty, although it is null,
/// to hold its place.
/// </summary>
public static class EmptyPlaceGenerationHelper
{
    /// <summary>What to write: the field, or an empty one in its place</summary>
    /// <param name="typeGen">The field</param>
    /// <param name="itemAccessor">How the field is read</param>
    /// <param name="empty">An empty one, as code</param>
    /// <param name="none">None, as code</param>
    public static string GetWriteAccessor(TypeGeneration typeGen, string itemAccessor, string empty, string none)
    {
        var method = typeGen.Node?.GetAttribute("emptyIf", null);
        return method == null ? itemAccessor : $"{itemAccessor} ?? ({method}(item) ? {empty} : {none})";
    }
}

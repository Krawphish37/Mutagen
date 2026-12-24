using Loqui.Generation;

namespace Mutagen.Bethesda.Generation;

/// <summary>
/// A copy takes the entries of a list or a dictionary as they are, whatever their translation mask says. The generated masks
/// mark it for that, so that a sub-object whose mask has nothing off but fields of such entries counts as copied in full
/// </summary>
public static class EntriesMask
{
    /// <param name="field">The list or dictionary</param>
    /// <param name="crystal">What is written for it into the mask's GetCrystal: whether the entries are wanted, and their mask</param>
    public static string Mark(TypeGeneration field, string crystal)
    {
        return field is Fields.MutagenArrayType { IsCopiedByPlace: true } or Fields.DictType { IsCopiedByPlace: true }
            ? crystal
            : crystal.Replace("?.GetCrystal())", $"?.GetCrystal().{nameof(PartialCopy.OfEntries)}())");
    }
}

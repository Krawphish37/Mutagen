using System.Diagnostics.CodeAnalysis;
using Loqui;
using Loqui.Internal;
using Noggog;

// Seen from every generated class, those of the script files (Mutagen.Bethesda.Pex) included
namespace Mutagen.Bethesda;

/// <summary>
/// For the generated DeepCopyIn: a translation mask that names only some fields of a sub-object leaves the sub-object's other
/// fields on the target as they are.  So the sub-object isn't replaced by a copy then, but copied into
/// (with only BodyTemplate.FirstPersonFlags on, 10FCE4:Skyrim.esm keeps its armor type).
/// </summary>
internal static class PartialCopy
{
    /// <summary>Whether a mask takes a field that has a mask of its own, and leaves off something in it</summary>
    /// <param name="copyMask">The mask of the object; null for all</param>
    /// <param name="index">Index of the field</param>
    /// <param name="part">The mask of the field</param>
    public static bool TakesPart(this TranslationCrystal? copyMask, int index, [NotNullWhen(true)] out TranslationCrystal? part)
    {
        part = copyMask?.GetSubCrystal((ushort)index);
        return part != null && copyMask!.GetShouldTranslate((ushort)index) && !TakesAll(part);
    }

    private static bool TakesAll(TranslationCrystal mask)
    {
        foreach (var (on, sub) in mask.Crystal)
        {
            if (!on || sub is not (null or EntriesCrystal) && !TakesAll(sub)) return false;
        }
        return true;
    }

    /// <summary>
    /// The mask of a list's entries: it only says whether the list is copied, since the entries are taken as they are.
    /// So a field that it has off isn't one that the copy leaves off
    /// </summary>
    public static TranslationCrystal OfEntries(this TranslationCrystal mask) => new EntriesCrystal(mask);

    private sealed class EntriesCrystal(TranslationCrystal mask) : TranslationCrystal(mask.Crystal);

    /// <summary>
    /// Whether two objects are of the same class; one read from a file is of the class it stands for.
    /// Only then can the one be copied into the other
    /// </summary>
    public static bool IsSameClass(ILoquiObject lhs, ILoquiObject rhs) => lhs.Registration.ClassType == rhs.Registration.ClassType;

    /// <summary>The object with its fields emptied: what a source that has no such sub-object gives</summary>
    public static T Emptied<T>(T item)
        where T : class, IClearable
    {
        item.Clear();
        return item;
    }
}

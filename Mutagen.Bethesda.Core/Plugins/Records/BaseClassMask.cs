using System.Reflection;
using Loqui;
using Loqui.Internal;

// Seen from every generated class, those of the script files (Mutagen.Bethesda.Pex) included
namespace Mutagen.Bethesda;

/// <summary>Marks the translation mask of a class that other classes derive from</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class BaseClassMaskAttribute : Attribute;

/// <summary>
/// For the generated translation masks: the mask of a base class has no word for the fields of the classes that derive from it,
/// and Loqui takes every number past a mask's end as on.  So with everything off but EditorID, the mask of SkyrimMajorRecord
/// copied a whole NPC.  What such a mask doesn't name goes by its DefaultOn.
/// </summary>
internal static class BaseClassMask
{
    /// <summary>More than any class has: a mask of a base class with DefaultOn off is filled up to it</summary>
    internal const int FieldLimit = 256;

    /// <param name="mask">The mask</param>
    /// <param name="defaultOn">Its DefaultOn</param>
    /// <param name="fields">The fields that it names, in their order</param>
    public static TranslationCrystal GetCrystal(ITranslationMask mask, bool defaultOn, List<(bool On, TranslationCrystal? SubCrystal)> fields)
    {
        if (!defaultOn && mask.GetType().IsDefined(typeof(BaseClassMaskAttribute), inherit: false))
        {
            while (fields.Count < FieldLimit)
            {
                fields.Add((false, null));
            }
        }
        return new TranslationCrystal(fields.ToArray());
    }
}

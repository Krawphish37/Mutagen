using Loqui.Generation;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation;

/// <summary>
/// Loqui's masks of lists, with two mends: Any looks at each entry (GitHub issue #786), and a list whose entries have
/// no fields of their own can be switched on. The mask of the entries is marked as one
/// </summary>
public class ListMaskGeneration : ContainerMaskFieldGeneration
{
    public override void GenerateForAny(StructuredStringBuilder sb, TypeGeneration field, Accessor accessor, bool nullCheck, bool indexed)
    {
        var listType = (ContainerType)field;
        if (nullCheck)
        {
            sb.AppendLine($"if ({accessor} != null)");
        }
        using (sb.CurlyBrace(doIt: nullCheck))
        {
            sb.AppendLine($"if (eval({accessor}.Overall)) return true;");
            sb.AppendLine($"if ({accessor}.Specific != null)");
            using (sb.CurlyBrace())
            {
                sb.AppendLine($"foreach (var item in {accessor}.Specific)");
                using (sb.CurlyBrace())
                {
                    // Loqui asks the entries with All here, which answers false at the first one that doesn't fit
                    Module.GetMaskModule(listType.SubTypeGeneration.GetType())
                        .GenerateForAny(sb, listType.SubTypeGeneration, new Accessor("item"), nullCheck: false, indexed: true);
                }
            }
        }
    }

    public override string GenerateForTranslationMaskCrystalization(TypeGeneration field)
    {
        var listType = (ContainerType)field;
        if (listType.SubTypeGeneration is not LoquiType loqui || !loqui.SupportsMask(MaskType.Translation))
        {
            return base.GenerateForTranslationMaskCrystalization(field);
        }
        return EntriesMask.Mark(field, GetEntriesCrystal(field.Name, loqui));
    }

    /// <summary>
    /// Whether the entries are wanted, and which of their fields. A mask whose fields are all off takes no entries. The mask
    /// of a class without fields has none that could be on, so there its default counts.
    /// </summary>
    public static string GetEntriesCrystal(string name, LoquiType entry)
    {
        var fieldless = entry.TargetObjectGeneration != null
            && !entry.TargetObjectGeneration.IterateFields(includeBaseClass: true).Any();
        var on = $"!{name}.GetCrystal().CopyNothing";
        if (fieldless)
        {
            on = $"{name}.GetCrystal().Crystal.Length == 0 ? {name}.DefaultOn : {on}";
        }
        return $"({name} == null ? DefaultOn : {on}, {name}?.GetCrystal())";
    }
}

public class Array2dMaskGeneration : ListMaskGeneration
{
    public override string IndexStr => "P2Int";
}

/// <summary>
/// Loqui's masks of dictionaries, whose translation mask takes the entries as soon as it is given, even as false
/// </summary>
public class DictMaskGeneration : DictMaskFieldGeneration
{
    public override string GenerateForTranslationMaskCrystalization(TypeGeneration field)
    {
        if (((DictType)field).ValueTypeGen is not LoquiType loqui)
        {
            return base.GenerateForTranslationMaskCrystalization(field);
        }
        return EntriesMask.Mark(field, ListMaskGeneration.GetEntriesCrystal(field.Name, loqui));
    }
}

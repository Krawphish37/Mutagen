using System.Xml.Linq;
using Loqui.Generation;
using Noggog;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation.Fields;

public class DictType : Loqui.Generation.DictType
{
    /// <summary>
    /// This parameter is necessessary if the enums are not accessible at generation time by the generation program.
    /// If they are, this parameter can be removed in favor of reflection
    /// </summary>
    public byte? NumEnumKeys;

    public override async Task Load(XElement node, bool requireName = true)
    {
        await base.Load(node, requireName);
        if (node.TryGetAttribute("numEnumKeys", out byte num))
        {
            NumEnumKeys = num;
        }
    }

    /// <summary>
    /// Whether there is an item for each member of an enum. Those have their place, unlike a list's: a copy with a mask that leaves off
    /// some of the items' fields leaves those as they are
    /// </summary>
    public bool IsCopiedByPlace => Mode == DictMode.KeyValue && KeyTypeGen is Loqui.Generation.EnumType && ValueTypeGen is LoquiType;

    public override void GenerateForCopy(StructuredStringBuilder sb, Accessor accessor, Accessor rhs, Accessor copyMaskAccessor, bool protectedMembers, bool deepCopy)
    {
        if (deepCopy
            && this.IsCopiedByPlace
            && ValueTypeGen is LoquiType value)
        {
            var mask = $"{this.Name}Mask";
            sb.AppendLine($"if (!deepCopy && {copyMaskAccessor}.{nameof(PartialCopy.TakesPart)}({this.IndexEnumInt}, out var {mask}))");
            using (sb.CurlyBrace())
            {
                sb.AppendLine($"foreach (var key in {accessor}.Keys.Union({rhs}.Keys).ToArray())");
                using (sb.CurlyBrace())
                {
                    sb.AppendLine($"if (!{accessor}.TryGetValue(key, out var value)) {accessor}[key] = value = new {value.TypeName(getter: false)}();");
                    sb.AppendLine($"value.DeepCopyIn({rhs}.TryGetValue(key, out var rhsValue) ? rhsValue : new {value.TypeName(getter: false)}(), errorMask, {mask});");
                }
            }
            sb.AppendLine("else");
            using (sb.CurlyBrace())
            {
                base.GenerateForCopy(sb, accessor, rhs, copyMaskAccessor, protectedMembers, deepCopy);
            }
            return;
        }
        base.GenerateForCopy(sb, accessor, rhs, copyMaskAccessor, protectedMembers, deepCopy);
    }

    public override string GenerateEqualsSnippet(Accessor accessor, Accessor rhsAccessor, bool negate = false)
    {
        // Keyed value dictionaries (record caches) keep the record order they are written in, so leave them order sensitive
        if (Mode != DictMode.KeyValue) return base.GenerateEqualsSnippet(accessor, rhsAccessor, negate);
        // Compare entries by key, so the same content added in a different order is still equal, as GetEqualsMask does
        return $"{(negate ? "!" : null)}{accessor.Access}.{nameof(ReadOnlyDictionaryExt.DictEqualsNullable)}({rhsAccessor.Access})";
    }

    public override void GenerateForEquals(StructuredStringBuilder sb, Accessor accessor, Accessor rhsAccessor, Accessor maskAccessor)
    {
        if (Mode != DictMode.KeyValue)
        {
            base.GenerateForEquals(sb, accessor, rhsAccessor, maskAccessor);
            return;
        }
        sb.AppendLine($"if ({GetTranslationIfAccessor(maskAccessor)})");
        using (sb.CurlyBrace())
        {
            sb.AppendLine($"if ({GenerateEqualsSnippet(accessor, rhsAccessor, negate: true)}) return false;");
        }
    }

    public override void GenerateForEqualsMask(StructuredStringBuilder sb, Accessor accessor, Accessor rhsAccessor, string retAccessor)
    {
        if (this.Nullable
            || this.ValueTypeGen is not MutagenLoquiType { IsHeldAsBase: true } loqui)
        {
            base.GenerateForEqualsMask(sb, accessor, rhsAccessor, retAccessor);
            return;
        }
        using (var args = sb.Call(
                   $"{retAccessor} = {loqui.EqualsMaskHelperName}.{(Mode == DictMode.KeyValue ? "Dict" : "Cache")}EqualsHelper"))
        {
            args.Add($"lhs: {accessor}");
            args.Add($"rhs: {rhsAccessor}");
            args.Add("maskGetter: (k, l, r) => l.GetEqualsMask(r, include)");
            args.AddPassArg("include");
        }
    }

    public override void GenerateForHash(StructuredStringBuilder sb, Accessor accessor, string hashResultAccessor)
    {
        // Equals compares the entries, so hash the entries rather than the dictionary object itself.
        // Entries are summed so the hash does not depend on enumeration order, as key/value dictionaries
        // can be equal with their entries added in a different order
        if (this.Nullable)
        {
            sb.AppendLine($"if ({accessor} is {{}} {this.Name}item)");
            accessor = $"{this.Name}item";
        }
        using (sb.CurlyBrace(doIt: this.Nullable))
        {
            sb.AppendLine($"var {this.Name}Hash = 0;");
            sb.AppendLine($"foreach (var subItem in {accessor})");
            using (sb.CurlyBrace())
            {
                sb.AppendLine($"{this.Name}Hash += HashCode.Combine(subItem.Key, subItem.Value);");
            }
            sb.AppendLine($"{hashResultAccessor}.Add({this.Name}Hash);");
        }
    }
}

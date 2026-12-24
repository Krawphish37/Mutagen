using System.Xml.Linq;
using Loqui.Generation;
using Mutagen.Bethesda.Generation.Modules.Plugin;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation.Fields;

public class GenderedType : WrapperType
{
    public override bool HasDefault => false;
    public override bool CopyNeedsTryCatch => true;
    public override bool IsEnumerable => true;
    public override bool IsClass => true;
    public bool ItemNullable
    {
        get
        {
            if (MaleMarker.HasValue) return true;
            if (this.SubTypeGeneration is LoquiType loqui)
            {
                return loqui.GetFieldData().HasTrigger;
            }
            return false;
        }
    }
    public override bool CanBeNullable(bool getter) => true;
    public RecordTypeConverter? FemaleConversions;
    public RecordTypeConverter? MaleConversions;

    public RecordType? MaleMarker;
    public RecordType? FemaleMarker;
    public RecordType? GenderEnumRecord;
    public bool MarkerPerGender;
    public bool ShortCircuit;
    public bool ParseNonConvertedItems;
    
    public override void GenerateClear(StructuredStringBuilder sb, Accessor accessorPrefix)
    {
        if (this.Nullable)
        {
            sb.AppendLine($"{accessorPrefix} = null;");
        }
        else if (SubTypeGeneration is FormLinkType linkType)
        {
            sb.AppendLine($"{accessorPrefix}.Male = {linkType.DirectTypeName(getter: false)}.Null;");
            sb.AppendLine($"{accessorPrefix}.Female = {linkType.DirectTypeName(getter: false)}.Null;");
        }
        else
        {
            SubTypeGeneration.GenerateClear(sb, $"{accessorPrefix}.Male");
            SubTypeGeneration.GenerateClear(sb, $"{accessorPrefix}.Female");
        }
    }

    public override async Task GenerateForClass(StructuredStringBuilder sb)
    {
        sb.AppendLine($"public IGenderedItem<{SubTypeGeneration.TypeName(getter: false, needsCovariance: true)}{SubTypeGeneration.NullChar}>{(this.Nullable ? "?" : null)} {this.Name} {{ get; set; }}{(this.Nullable ? null : $" = new GenderedItem<{SubTypeGeneration.TypeName(getter: false, needsCovariance: true)}{SubTypeGeneration.NullChar}>({this.SubTypeGeneration.GetDefault(getter: false)}, {this.SubTypeGeneration.GetDefault(getter: false)});")}");
        sb.AppendLine($"IGenderedItemGetter<{SubTypeGeneration.TypeName(getter: true, needsCovariance: true)}{SubTypeGeneration.NullChar}>{(this.Nullable ? "?" : null)} {this.ObjectGen.Interface(getter: true, internalInterface: true)}.{this.Name} => this.{this.Name};");
    }

    public override string GenerateACopy(string rhsAccessor)
    {
        throw new NotImplementedException();
    }

    public override void GenerateForCopy(StructuredStringBuilder sb, Accessor accessor, Accessor rhs, Accessor copyMaskAccessor, bool protectedMembers, bool deepCopy)
    {
        if (!deepCopy)
        {
            throw new NotImplementedException();
        }
        sb.AppendLine($"if ({this.GetTranslationIfAccessor(copyMaskAccessor)})");
        using (sb.CurlyBrace())
        {
            // Sub crystal holds the male entry at index 0 and the female entry at index 1
            var crystal = $"{this.Name}Crystal";
            sb.AppendLine($"var {crystal} = {copyMaskAccessor}?.GetSubCrystal({this.IndexEnumInt});");
            var existing = $"{accessor}";
            if (this.Nullable)
            {
                sb.AppendLine($"if ({rhs} is not {{}} rhs{this.Name}item)");
                using (sb.CurlyBrace())
                {
                    // Only the genders that are on are emptied
                    using (var args = sb.Call(
                               $"{accessor} = {nameof(GenderedItem)}.{nameof(GenderedItem.CopyAbsent)}"))
                    {
                        args.Add($"{accessor}");
                        args.Add(crystal);
                        if (EmptyItemArgument(getter: false) is { } empty) args.Add(empty);
                        if (this.SubTypeGeneration is LoquiType loqui)
                        {
                            args.AddPassArg("errorMask");
                            args.Add($"copyPart: static (l, e, m) => l{(string.IsNullOrEmpty(this.SubTypeGeneration.NullChar) ? null : "!")}.DeepCopyIn(new {loqui.TypeName(getter: false)}(), e, m)");
                        }
                    }
                }
                sb.AppendLine("else");
                rhs = $"rhs{this.Name}item";
                existing = $"{accessor}?";
            }
            using (sb.CurlyBrace(doIt: this.Nullable))
            {
                using (var args = sb.Call(
                           $"{accessor} = new GenderedItem<{this.SubTypeGeneration.TypeName(getter: false, needsCovariance: true)}{this.SubTypeGeneration.NullChar}>"))
                {
                    args.Add(subFg => GenerateGenderCopy(subFg, rhs, existing, crystal, MaleFemaleGender.Male));
                    args.Add(subFg => GenerateGenderCopy(subFg, rhs, existing, crystal, MaleFemaleGender.Female));
                }
            }
        }
    }

    /// <summary>
    /// The item a gender of an absent field has, for an item type that is never null; null when it is just null.
    /// </summary>
    private string? EmptyItemArgument(bool getter)
    {
        if (!this.Nullable || !string.IsNullOrEmpty(this.SubTypeGeneration.NullChar)) return null;
        return $"empty: {this.SubTypeGeneration.GetDefault(getter: getter)}";
    }

    private void GenerateGenderCopy(
        StructuredStringBuilder sb,
        Accessor rhs,
        string existing,
        string crystal,
        MaleFemaleGender gender)
    {
        var index = gender == MaleFemaleGender.Male ? 0 : 1;
        var existingItem = $"{existing}.{gender}";
        if (this.Nullable && string.IsNullOrEmpty(this.SubTypeGeneration.NullChar))
        {
            existingItem = $"({existingItem} ?? {this.SubTypeGeneration.GetDefault(getter: false)})";
        }
        sb.AppendLine($"{gender.ToString().ToLower()}: ({crystal}?.GetShouldTranslate({index}) ?? true)");
        using (sb.IncreaseDepth())
        {
            if (this.SubTypeGeneration is LoquiType loqui)
            {
                if (loqui.RefType != LoquiType.LoquiRefType.Direct)
                {
                    throw new NotImplementedException();
                }
                // An item of which only a part is on is copied into, so that the rest of it stays
                using (var args = sb.Call(
                           $"? {nameof(GenderedItem)}.{nameof(GenderedItem.CopyPart)}",
                           semiColon: false))
                {
                    args.Add($"{existing}.{gender}");
                    args.Add($"{rhs}.{gender}");
                    args.Add(crystal);
                    args.Add($"{nameof(MaleFemaleGender)}.{gender}");
                    args.Add("errorMask");
                    args.Add($"static (l, r, e, m) => l.DeepCopyIn(r ?? new {loqui.TypeName(getter: false)}(), e, m)");
                }
                using (sb.IncreaseDepth())
                {
                    using (var args = sb.Call(
                               $"?? {rhs}.{gender}{this.SubTypeGeneration.NullChar}.DeepCopy{loqui.GetGenericTypes(getter: true, MaskType.Normal, MaskType.NormalGetter)}",
                               semiColon: false))
                    {
                        args.AddPassArg("errorMask");
                        args.Add($"{crystal}?.GetSubCrystal({index})");
                    }
                }
            }
            else
            {
                sb.AppendLine($"? {this.SubTypeGeneration.GetDuplicate($"{rhs}.{gender}") ?? $"{rhs}.{gender}"}");
            }
            sb.AppendLine($": {existingItem}");
        }
    }

    public override void GenerateForEquals(StructuredStringBuilder sb, Accessor accessor, Accessor rhsAccessor, Accessor maskAccessor)
    {
        sb.AppendLine($"if ({this.GetTranslationIfAccessor(maskAccessor)})");
        using (sb.CurlyBrace())
        {
            // Gendered items have no equality of their own, so compare their items the way the item type compares.
            // Loqui types compare by their fields, those that the translation mask of their gender has on.
            var (helper, itemEquals) = this.SubTypeGeneration is LoquiType loqui
                ? (nameof(GenderedItem.EqualsHelperMask), $"(l, r, c) => {loqui.TargetObjectGeneration.CommonClassInstance("l", LoquiInterfaceType.IGetter, CommonGenerics.Class)}.Equals(l, r, c)")
                : (nameof(GenderedItem.EqualsHelper), $"(l, r) => {this.SubTypeGeneration.GenerateEqualsSnippet("l", "r")}");
            var empty = EmptyItemArgument(getter: true) is { } emptyItem ? $", {emptyItem}" : null;
            sb.AppendLine($"if (!{nameof(GenderedItem)}.{helper}({accessor}, {rhsAccessor}, {itemEquals}, {maskAccessor}?.GetSubCrystal({this.IndexEnumInt}){empty})) return false;");
        }
    }

    public override void GenerateForEqualsMask(StructuredStringBuilder sb, Accessor accessor, Accessor rhsAccessor, string retAccessor)
    {
        LoquiType loqui = this.SubTypeGeneration as LoquiType;

        if (this.Nullable || loqui != null)
        {
            using (var args = sb.Call(
                       $"ret.{this.Name} = {nameof(GenderedItem)}.{nameof(GenderedItem.EqualityMaskHelper)}"))
            {
                args.Add($"lhs: {accessor}");
                args.Add($"rhs: {rhsAccessor}");
                if (loqui == null)
                {
                    args.Add($"maskGetter: (l, r, i) => EqualityComparer<{this.SubTypeGeneration.TypeName(getter: true, needsCovariance: true)}{this.SubTypeGeneration.NullChar}>.Default.Equals(l, r)");
                }
                else
                {
                    if (this.ItemNullable)
                    {
                        args.Add($"maskGetter: (l, r, i) => {(loqui as MutagenLoquiType)?.EqualsMaskHelperName ?? "EqualsMaskHelper"}.EqualsHelper(l, r, (loqLhs, loqRhs, incl) => loqLhs.GetEqualsMask(loqRhs, incl), i)");
                    }
                    else
                    {
                        args.Add("maskGetter: (l, r, i) => l.GetEqualsMask(r, i)");
                    }
                }
                args.AddPassArg("include");
            }
        }
        else
        {
            using (var args = sb.Call(
                       $"ret.{this.Name} = new GenderedItem<bool>"))
            {
                args.Add($"male: {this.SubTypeGeneration.GenerateEqualsSnippet($"{accessor}.Male", $"{rhsAccessor}.Male")}");
                args.Add($"female: {this.SubTypeGeneration.GenerateEqualsSnippet($"{accessor}.Female", $"{rhsAccessor}.Female")}");
            }
        }
    }

    public override void GenerateForNullableCheck(StructuredStringBuilder sb, Accessor accessor, string checkMaskAccessor)
    {
        if (this.Nullable)
        {
            sb.AppendLine($"if ({checkMaskAccessor}?.Overall ?? false) return false;");
        }
        else if (this.ItemNullable)
        {
            sb.AppendLine($"throw new NotImplementedException();");
        }
    }

    public override void GenerateForHash(StructuredStringBuilder sb, Accessor accessor, string hashResultAccessor)
    {
        if (this.Nullable)
        {
            sb.AppendLine($"if ({accessor} is {{}} {this.Name}item)");
            using (sb.CurlyBrace())
            {
                sb.AppendLine($"{hashResultAccessor}.Add(HashCode.Combine({this.Name}item.Male, {this.Name}item.Female));");
            }
        }
        else
        {
            sb.AppendLine($"{hashResultAccessor}.Add(HashCode.Combine({accessor}.Male, {accessor}.Female));");
        }
    }

    public override void GenerateForInterface(StructuredStringBuilder sb, bool getter, bool internalInterface)
    {
        if (getter)
        {
            sb.AppendLine($"IGenderedItemGetter<{SubTypeGeneration.TypeName(getter: true, needsCovariance: true)}{SubTypeGeneration.NullChar}>{(this.Nullable ? "?" : null)} {this.Name} {{ get; }}");
        }
        else
        {
            sb.AppendLine($"new IGenderedItem<{SubTypeGeneration.TypeName(getter: false, needsCovariance: true)}{SubTypeGeneration.NullChar}>{(this.Nullable ? "?" : null)} {this.Name} {{ get; set; }}");
        }
    }

    public override void GenerateGetNth(StructuredStringBuilder sb, Accessor identifier)
    {
        throw new NotImplementedException();
    }

    public override void GenerateSetNth(StructuredStringBuilder sb, Accessor accessor, Accessor rhs, bool internalUse)
    {
        throw new NotImplementedException();
    }

    public override void GenerateToString(StructuredStringBuilder sb, string name, Accessor accessor, string sbAccessor)
    {
        sb.AppendLine($"{accessor}{(this.Nullable ? "?" : null)}.Print({sbAccessor}, \"{name}\");");
    }

    public override void GenerateUnsetNth(StructuredStringBuilder sb, Accessor identifier)
    {
        throw new NotImplementedException();
    }

    public override string SkipCheck(Accessor copyMaskAccessor, bool deepCopy)
    {
        throw new NotImplementedException();
    }

    public override string TypeName(bool getter, bool needsCovariance = false)
    {
        return $"{(getter ? "IGenderedItemGetter" : "IGenderedItem")}<{SubTypeGeneration.TypeName(getter, needsCovariance: true)}{this.SubTypeGeneration.NullChar}>";
    }

    public override string GetDuplicate(Accessor accessor)
    {
        throw new NotImplementedException();
    }

    public override async Task Load(XElement node, bool requireName = true)
    {
        await base.Load(node, requireName);

        if (node.TryGetAttribute<string>("maleMarker", out var maleMarker))
        {
            MaleMarker = new RecordType(maleMarker);
        }

        if (node.TryGetAttribute<string>("femaleMarker", out var femaleMarker))
        {
            FemaleMarker = new RecordType(femaleMarker);
        }

        if (node.TryGetAttribute<string>("genderEnumRecord", out var genderEnumRecord))
        {
            GenderEnumRecord = new RecordType(genderEnumRecord);
        }

        if (MaleMarker.HasValue != FemaleMarker.HasValue)
        {
            throw new ArgumentException("Both submarkers must be set at once.");
        }

        this.MarkerPerGender = node.GetAttribute<bool>("markerPerGender");

        if (MaleMarker.HasValue)
        {
            this.SubTypeGeneration.NullableProperty.OnNext((true, true));
        }

        ShortCircuit = node.GetAttribute<bool>("shortCircuit", true);
        ParseNonConvertedItems = node.GetAttribute<bool>("parseNonConvertedItems", false);

        FemaleConversions = RecordTypeConverterModule.GetConverter(node.Element(XName.Get("FemaleTypeOverrides", LoquiGenerator.Namespace)));
        MaleConversions = RecordTypeConverterModule.GetConverter(node.Element(XName.Get("MaleTypeOverrides", LoquiGenerator.Namespace)));
    }

    public override void GenerateInRegistration(StructuredStringBuilder sb)
    {
        base.GenerateInRegistration(sb);
        RecordTypeConverterModule.GenerateConverterMember(sb, this.ObjectGen, this.FemaleConversions, $"{this.Name}Female");
        RecordTypeConverterModule.GenerateConverterMember(sb, this.ObjectGen, this.MaleConversions, $"{this.Name}Male");
    }
}
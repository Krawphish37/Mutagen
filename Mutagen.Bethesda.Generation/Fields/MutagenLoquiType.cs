using System.Xml.Linq;
using Loqui;
using Loqui.Generation;
using Noggog;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;
using ObjectType = Mutagen.Bethesda.Plugins.Meta.ObjectType;

namespace Mutagen.Bethesda.Generation.Fields;

public class MutagenLoquiType : LoquiType
{
    private ObjectType _interfObjectType;
    public bool RequireInterfaceObject = true;
    /// <summary>
    /// The object a new one of the class that holds this field starts with, and what both readers give when the file's data
    /// ends in front of it, where that isn't a blank one: an expression that makes one, from the xml attribute default
    /// </summary>
    public string? DefaultObject { get; private set; }

    public override async Task Load(XElement node, bool requireName = true)
    {
        await base.Load(node, requireName);
        DefaultObject = node.GetAttribute("default");
        if (this.RefType == LoquiRefType.Interface)
        {
            if (!node.TryGetAttribute<ObjectType>(Mutagen.Bethesda.Generation.Constants.ObjectType, out _interfObjectType)
                && RequireInterfaceObject)
            {
                throw new ArgumentException("Interface Ref Type was specified without supplying object type");
            }
        }
    }

    public ObjectType? GetObjectType()
    {
        if (this.RefType == LoquiRefType.Interface) return _interfObjectType;
        return this.TargetObjectGeneration?.GetObjectType();
    }

    /// <summary>
    /// As Loqui writes it, but a mask that leaves off some of the sub-object's fields copies into the target's sub-object,
    /// so that those stay as they are, instead of replacing it by a copy that doesn't have them
    /// </summary>
    public override void GenerateForCopy(StructuredStringBuilder sb, Accessor accessor, Accessor rhs, Accessor copyMaskAccessor, bool protectedMembers, bool deepCopy)
    {
        // A singleton is copied into already
        if (!deepCopy
            || this.Singleton
            || this.RefType != LoquiRefType.Direct
            || this.TargetObjectGeneration is StructGeneration)
        {
            base.GenerateForCopy(sb, accessor, rhs, copyMaskAccessor, protectedMembers, deepCopy);
            return;
        }

        if (!this.AlwaysCopy)
        {
            sb.AppendLine($"if ({this.GetTranslationIfAccessor(copyMaskAccessor)})");
        }
        using (sb.CurlyBrace(doIt: !this.AlwaysCopy))
        {
            MaskGenerationUtility.WrapErrorFieldIndexPush(
                sb,
                () =>
                {
                    GenerateCopyOfPart(sb, accessor, rhs, copyMaskAccessor);
                    if (this.Nullable)
                    {
                        sb.AppendLine($"else if({rhs} is {{}} rhs{this.Name})");
                        using (sb.CurlyBrace())
                        {
                            GenerateTypicalMakeCopy(sb, $"{accessor} = ", $"rhs{this.Name}", copyMaskAccessor, deepCopy, doTranslationMask: true);
                        }
                        sb.AppendLine("else");
                        using (sb.CurlyBrace())
                        {
                            sb.AppendLine($"{accessor} = default;");
                        }
                    }
                    else
                    {
                        sb.AppendLine("else");
                        using (sb.CurlyBrace())
                        {
                            using (var args = sb.Call($"{accessor} = {rhs}.DeepCopy"))
                            {
                                args.Add($"copyMask: {copyMaskAccessor}?.GetSubCrystal({this.IndexEnumInt})");
                                args.AddPassArg("errorMask");
                            }
                        }
                    }
                },
                "errorMask",
                this.HasIndex ? this.IndexEnumInt : null!,
                this.CopyNeedsTryCatch);
        }
    }

    private void GenerateCopyOfPart(StructuredStringBuilder sb, Accessor accessor, Accessor rhs, Accessor copyMaskAccessor)
    {
        var mask = $"{this.Name}Mask";
        var target = this.TargetObjectGeneration;
        var hasOtherClasses = target.Abstract || target.InheritingObjects().GetAwaiter().GetResult().Any();
        // One that can be of several classes is null on a new object, also where it isn't nullable, until a program picks
        // the class (Data of a new Skyrim Condition)
        var canBeNull = this.Nullable || hasOtherClasses;
        var existing = canBeNull ? $"item{this.Name}" : accessor.ToString();
        // A new object (DeepCopy) has nothing to keep
        sb.AppendLine($"if (!deepCopy && {copyMaskAccessor}.{nameof(PartialCopy.TakesPart)}({this.IndexEnumInt}, out var {mask}){(canBeNull ? $" && {accessor} is {{}} {existing}" : null)})");
        using (sb.CurlyBrace())
        {
            var source = rhs.ToString();
            if (this.Nullable)
            {
                // A source without one has nothing in the fields that are on
                source = hasOtherClasses || this.GetObjectType() == ObjectType.Record
                    ? $"{rhs} ?? {nameof(PartialCopy)}.{nameof(PartialCopy.Emptied)}(({this.TypeName(getter: false)}){existing}.DeepCopy())"
                    : $"{rhs} ?? new {this.TypeName(getter: false)}()";
            }
            if (!hasOtherClasses)
            {
                sb.AppendLine($"{existing}.DeepCopyIn({source}, errorMask, {mask});");
                return;
            }
            if (this.Nullable)
            {
                sb.AppendLine($"var from{this.Name} = {source};");
                source = $"from{this.Name}";
            }
            sb.AppendLine($"if (!{nameof(PartialCopy)}.{nameof(PartialCopy.IsSameClass)}({existing}, {source}))");
            using (sb.CurlyBrace())
            {
                sb.AppendLine("// It becomes one of the source's class; the fields that both classes have stay");
                sb.AppendLine($"{accessor} = {source}.DeepCopy(errorMask, {mask});");
                sb.AppendLine($"{target.CommonClassName(LoquiInterfaceType.ISetter, MaskType.Translation)}.Instance.DeepCopyIn({accessor}, {existing}, errorMask, copyMask: null, deepCopy: deepCopy);");
            }
            sb.AppendLine($"{accessor}.DeepCopyIn({source}, errorMask, {mask});");
        }
    }

    public override void GenerateTypicalMakeCopy(StructuredStringBuilder sb, Accessor retAccessor, Accessor rhsAccessor, Accessor copyMaskAccessor, bool deepCopy, bool doTranslationMask)
    {
        if (this.GetObjectType() != ObjectType.Record)
        {
            base.GenerateTypicalMakeCopy(sb, retAccessor, rhsAccessor, copyMaskAccessor, deepCopy, doTranslationMask: doTranslationMask);
            return;
        }
        switch (this.RefType)
        {
            case LoquiRefType.Direct:
                using (var args = sb.Call(
                           $"{retAccessor}({this.TargetObjectGeneration.ObjectName}){rhsAccessor}.{(deepCopy ? "Deep" : null)}Copy"))
                {
                    if (this.RefType == LoquiRefType.Direct)
                    {
                        if (!doTranslationMask)
                        {
                            args.Add($"copyMask: default(TranslationCrystal)");
                        }
                        else if (deepCopy)
                        {
                            args.Add($"copyMask: {copyMaskAccessor}?.GetSubCrystal({this.IndexEnumInt})");
                        }
                        else
                        {
                            args.Add($"copyMask: {copyMaskAccessor}.Specific");
                        }
                    }
                    args.AddPassArg($"errorMask");
                }
                break;
            case LoquiRefType.Generic:
                if (deepCopy)
                {
                    sb.AppendLine($"{retAccessor}(r.DeepCopy() as {_generic})!;");
                }
                else
                {
                    sb.AppendLine($"{retAccessor}{nameof(LoquiRegistration)}.GetCopyFunc<{_generic}, {_generic}Getter>()({rhsAccessor}, null);");
                }
                break;
            case LoquiRefType.Interface:
                if (deepCopy)
                {
                    sb.AppendLine($"{retAccessor}(r.DeepCopy() as {this.TypeNameInternal(getter: false, internalInterface: true)})!;");
                }
                else
                {
                    sb.AppendLine($"{retAccessor}{nameof(LoquiRegistration)}.GetCopyFunc<{this.TypeName()}, {this.TypeName(getter: true)}>(r.GetType(), typeof({this.TypeName(getter: true)}))({rhsAccessor}, null);");
                }
                break;
            default:
                throw new NotImplementedException();
        }
    }
 
    public override async Task GenerateForClass(StructuredStringBuilder sb)
    {
        if (DefaultObject == null)
        {
            await base.GenerateForClass(sb);
            return;
        }
        if (this.Nullable || this.Singleton || this.RefType != LoquiRefType.Direct)
        {
            throw new ArgumentException($"{this.ObjectGen.Name}.{this.Name}: only an object that is always there can have a default");
        }
        // Loqui always starts the property with a blank object
        var property = new StructuredStringBuilder();
        await base.GenerateForClass(property);
        var blank = $"= new {this.DirectTypeName}();";
        var lines = property.ToString().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Count(l => l.EndsWith(blank)) != 1) throw new NotImplementedException($"{this.ObjectGen.Name}.{this.Name}: no place for its default");
        foreach (var line in lines)
        {
            sb.AppendLine(line.EndsWith(blank) ? $"{line.Substring(0, line.Length - blank.Length)}= {DefaultObject};" : line);
        }
    }

    public override void GenerateClear(StructuredStringBuilder sb, Accessor accessorPrefix)
    {
        if (DefaultObject != null)
        {
            sb.AppendLine($"{accessorPrefix} = {DefaultObject};");
        }
        else if (!this.Nullable && this.TargetObjectGeneration is { Abstract: true })
        {
            // Some of these are null on a new object, until a program picks the class (Data of a new Skyrim Condition), and a part
            // that isn't there needs no clearing
            sb.AppendLine($"{accessorPrefix}?.Clear();");
        }
        else
        {
            base.GenerateClear(sb, accessorPrefix);
        }
    }

    /// <summary>
    /// Whether the object can be of a class that the field's type doesn't name
    /// </summary>
    public bool IsHeldAsBase => this.RefType != LoquiRefType.Direct
        || this.TargetObjectGeneration is ClassGeneration { HasDerivativeClasses: true };

    /// <summary>
    /// The class to call for the equality masks of this object, or of a list of it
    /// </summary>
    public string EqualsMaskHelperName => IsHeldAsBase ? "MutagenEqualsMaskHelper" : nameof(EqualsMaskHelper);

    public override void GenerateForEqualsMask(StructuredStringBuilder sb, Accessor accessor, Accessor rhsAccessor, string retAccessor)
    {
        if (!IsHeldAsBase || this.TargetObjectGeneration == null)
        {
            base.GenerateForEqualsMask(sb, accessor, rhsAccessor, retAccessor);
            return;
        }
        using (var args = sb.Call($"{retAccessor} = {EqualsMaskHelperName}.EqualsHelper"))
        {
            args.Add($"{accessor}");
            args.Add($"{rhsAccessor}");
            args.Add("(loqLhs, loqRhs, incl) => loqLhs.GetEqualsMask(loqRhs, incl)");
            args.AddPassArg("include");
        }
    }

    public override string GetDefault(bool getter) 
    { 
        if (this.Nullable) 
        { 
            return "default"; 
        } 
        else 
        { 
            return $"new {this.TargetObjectGeneration.Name}()"; 
        } 
    } 
}
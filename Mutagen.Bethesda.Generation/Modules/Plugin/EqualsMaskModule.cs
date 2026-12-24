using Loqui.Generation;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation.Modules.Plugin;

/// <summary>
/// Loqui's GetEqualsMask goes by the class that the caller holds: of an NPC's level held as ANpcLevel it compares nothing,
/// since that class has no fields. This writes a virtual one beside it, as Equals has it, that goes by the object's own class.
/// </summary>
public class EqualsMaskModule : GenerationModule
{
    public const string ByClass = "GetEqualsMaskByClass";

    public override async Task GenerateInCommon(ObjectGeneration obj, StructuredStringBuilder sb, MaskTypeSet maskTypes)
    {
        await base.GenerateInCommon(obj, sb, maskTypes);
        if (!maskTypes.Applicable(LoquiInterfaceType.IGetter, CommonGenerics.Class)) return;
        if (obj is not ClassGeneration cls) return;

        if (cls.HasDerivativeClasses)
        {
            GenerateHeader(sb, "virtual", cls);
            using (sb.CurlyBrace())
            {
                sb.AppendLine("return GetEqualsMask(item, rhs, include);");
            }
            sb.AppendLine();
        }

        var own = obj.Interface(getter: true, internalInterface: true);
        foreach (var baseClass in obj.BaseClassTrail())
        {
            GenerateHeader(sb, "override", baseClass);
            using (sb.CurlyBrace())
            {
                sb.AppendLine($"if (rhs is {own} ownRhs) return GetEqualsMask(({own})item, ownRhs, include);");
                sb.AppendLine("// Of another class: the fields that only this one has are never equal");
                sb.AppendLine($"var ret = new {obj.GetMaskString("bool")}(false);");
                sb.AppendLine("base.FillEqualsMask(item, rhs, ret, include);");
                sb.AppendLine("return ret;");
            }
            sb.AppendLine();
        }
    }

    private static void GenerateHeader(StructuredStringBuilder sb, string kind, ClassGeneration cls)
    {
        var getter = cls.Interface(getter: true, internalInterface: true);
        using (var args = sb.Function($"public {kind} {cls.GetMaskString("bool")} {ByClass}"))
        {
            args.Add($"{getter} item");
            args.Add($"{getter} rhs");
            args.Add("EqualsMaskHelper.Include include");
        }
    }
}

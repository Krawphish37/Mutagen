using Loqui;
using Loqui.Generation;
using Noggog;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation.Generator;

public class MutagenProtocolGeneration : ProtocolGeneration
{
    public MutagenProtocolGeneration(LoquiGenerator gen, ProtocolKey protocol, DirectoryInfo defFolder)
        : base(gen, protocol, defFolder)
    {
    }

    public override ObjectGeneration GetGeneration(LoquiGenerator gen, ProtocolGeneration protoGen, FilePath sourceFile, bool classGen)
    {
        return classGen
            ? new MutagenClassGeneration(gen, protoGen, sourceFile)
            : base.GetGeneration(gen, protoGen, sourceFile, classGen);
    }
}

public class MutagenClassGeneration : ClassGeneration
{
    public MutagenClassGeneration(LoquiGenerator gen, ProtocolGeneration protoGen, FilePath sourceFile)
        : base(gen, protoGen, sourceFile)
    {
    }

    /// <summary>
    /// Loqui calls [Name]CustomClear for a field with customClear, and declares it without a body, which doesn't compile. The
    /// method is written by hand, so the declaration is left out.
    /// </summary>
    protected override async Task GenerateClearCommon(StructuredStringBuilder sb, MaskTypeSet maskTypes)
    {
        var declarations = Fields.Where(f => f.CustomClear).Select(f => $"void {f.Name}CustomClear(").ToArray();
        if (declarations.Length == 0)
        {
            await base.GenerateClearCommon(sb, maskTypes);
            return;
        }
        var generated = new StructuredStringBuilder();
        await base.GenerateClearCommon(generated, maskTypes);
        sb.AppendLines(generated.Where(line => !declarations.Any(line.TrimStart().StartsWith)));
    }

    /// <summary>
    /// An object that is held as its base class is asked by its own class, so that the mask covers all of its fields.
    /// The method that is called is written by EqualsMaskModule.
    /// </summary>
    protected override async Task GenerateGetEqualsMaskMixIn(StructuredStringBuilder sb)
    {
        if (!HasDerivativeClasses)
        {
            await base.GenerateGetEqualsMaskMixIn(sb);
            return;
        }

        var getter = Interface(getter: true, internalInterface: true);
        using (var args = sb.Function($"public static {GetMaskString("bool")} GetEqualsMask{GetGenericTypes(MaskType.Normal)}"))
        {
            args.Wheres.AddRange(GenerateWhereClauses(LoquiInterfaceType.IGetter));
            args.Add($"this {getter} item");
            args.Add($"{getter} rhs");
            args.Add("EqualsMaskHelper.Include include = EqualsMaskHelper.Include.All");
        }
        using (sb.CurlyBrace())
        {
            using (var args = sb.Call(
                       $"return {CommonClassInstance("item", LoquiInterfaceType.IGetter, CommonGenerics.Class)}.{Modules.Plugin.EqualsMaskModule.ByClass}"))
            {
                args.AddPassArg("item");
                args.AddPassArg("rhs");
                args.AddPassArg("include");
            }
        }
        sb.AppendLine();
    }
}

using Loqui.Generation;
using Noggog.StructuredStrings;
using Noggog.StructuredStrings.CSharp;

namespace Mutagen.Bethesda.Generation.Fields;

public class MutagenArray2dType : Array2dType
{
    public override void GenerateForEqualsMask(StructuredStringBuilder sb, Accessor accessor, Accessor rhsAccessor, string retAccessor)
    {
        using (var args = sb.Call($"{retAccessor} = MutagenEqualsMaskHelper.Array2dEqualsHelper"))
        {
            args.Add($"{accessor}");
            args.Add($"{rhsAccessor}");
            args.Add(SubTypeGeneration is LoquiType
                ? "(loqLhs, loqRhs) => loqLhs.GetEqualsMask(loqRhs, include)"
                : $"(l, r) => {SubTypeGeneration.GenerateEqualsSnippet(new Accessor("l"), new Accessor("r"))}");
            args.AddPassArg("include");
        }
    }

    public override void GenerateForHash(StructuredStringBuilder sb, Accessor accessor, string hashResultAccessor)
    {
        // Enumerates as point/value pairs
        MutagenListType.GenerateForContainerHash(this, sb, accessor, hashResultAccessor, subItemSuffix: ".Value");
    }
}

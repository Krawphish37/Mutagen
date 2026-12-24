using Loqui.Generation;
using Noggog;

namespace Mutagen.Bethesda.Generation.Fields;

/// <summary>
/// Three signed bytes, as Loqui's P3UInt8Type is for unsigned ones
/// </summary>
public class P3Int8Type : PrimitiveType
{
    public override Type Type(bool getter) => typeof(P3Int8);

    protected override string GenerateDefaultValue()
    {
        return $"new {TypeName(getter: false)}({DefaultValue})";
    }

    public override string GenerateEqualsSnippet(Accessor accessor, Accessor rhsAccessor, bool negate = false)
    {
        return $"{(negate ? "!" : null)}{accessor.Access}.Equals({rhsAccessor.Access})";
    }
}

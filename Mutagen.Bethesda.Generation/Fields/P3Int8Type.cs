using Loqui.Generation;
using Noggog;

namespace Mutagen.Bethesda.Generation.Fields;

/// <summary>
/// Three signed bytes in the file, as Loqui's P3UInt8Type is for unsigned ones. In the code they are a P3Int16: there is no
/// such type of signed bytes, and a serializer (Mutagen.Bethesda.Serialization) writes no code at all for a game that has
/// a type it doesn't know.
/// </summary>
public class P3Int8Type : PrimitiveType
{
    public override Type Type(bool getter) => typeof(P3Int16);

    protected override string GenerateDefaultValue()
    {
        return $"new {TypeName(getter: false)}({DefaultValue})";
    }

    public override string GenerateEqualsSnippet(Accessor accessor, Accessor rhsAccessor, bool negate = false)
    {
        return $"{(negate ? "!" : null)}{accessor.Access}.Equals({rhsAccessor.Access})";
    }
}

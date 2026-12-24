using Loqui.Generation;
using Noggog.StructuredStrings;

namespace Mutagen.Bethesda.Generation.Modules.Plugin;

/// <summary>
/// A copy of an object onto itself has nothing to do. Without the check, the lists are filled while they are read, which throws
/// </summary>
public class SelfCopyModule : GenerationModule
{
    public override IDisposable? WrapDeepCopyIn(ObjectGeneration obj, StructuredStringBuilder sb, string sourceAccessor)
    {
        sb.AppendLine($"if (ReferenceEquals(item, {sourceAccessor})) return;");
        return base.WrapDeepCopyIn(obj, sb, sourceAccessor);
    }
}

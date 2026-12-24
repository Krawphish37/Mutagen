using Loqui.Generation;
using Noggog.StructuredStrings;

namespace Mutagen.Bethesda.Generation;

/// <summary>
/// The masks as Loqui writes them, but for one thing: what the translation mask of a base class doesn't name goes by its
/// DefaultOn (<see cref="BaseClassMask"/>). A class that nothing derives from, and that derives from nothing, keeps Loqui's text.
/// </summary>
public class MutagenMaskModule : MaskModule
{
    private const string NewCrystal = "_crystal = new TranslationCrystal(ret.ToArray());";

    public override async Task GenerateInNonGenericClass(ObjectGeneration obj, StructuredStringBuilder sb)
    {
        if (obj is not ClassGeneration { HasDerivativeClasses: true })
        {
            await base.GenerateInNonGenericClass(obj, sb);
            return;
        }

        var generated = new StructuredStringBuilder();
        await base.GenerateInNonGenericClass(obj, generated);
        var mask = obj.Mask(MaskType.Translation, addClassName: false);
        foreach (var line in generated)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                sb.AppendLine();
                continue;
            }

            var text = line.TrimStart();
            var indent = line[..^text.Length];
            if (text.StartsWith($"public class {mask}") || text.StartsWith($"public new class {mask}"))
            {
                sb.AppendLine($"{indent}[{nameof(BaseClassMaskAttribute)[..^nameof(Attribute).Length]}]");
            }
            sb.AppendLine(text == NewCrystal
                ? $"{indent}_crystal = {nameof(BaseClassMask)}.{nameof(BaseClassMask.GetCrystal)}(this, DefaultOn, ret);"
                : line);
        }
    }
}

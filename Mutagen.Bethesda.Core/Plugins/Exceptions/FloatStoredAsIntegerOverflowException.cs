using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Plugins.Exceptions;

public class FloatStoredAsIntegerOverflowException : Exception
{
    public float? Multiplier { get; }
    public float? Divisor { get; }
    public FloatIntegerType IntegerType { get; }
    
    public FloatStoredAsIntegerOverflowException(
        string? name,
        float? multiplier,
        float? divisor, 
        FloatIntegerType integerType)
        : base(GetMessage(name, multiplier, divisor, integerType))
    {
        Multiplier = multiplier;
        Divisor = divisor;
        IntegerType = integerType;
    }

    /// <summary>For a value that a hand-written writer counts in a way of its own, so the limits are given</summary>
    internal FloatStoredAsIntegerOverflowException(
        string name,
        float value,
        double smallest,
        double largest,
        FloatIntegerType integerType)
        : base(FormattableString.Invariant($"{name} does not support values smaller than {smallest:0.####}, or greater than {largest:0.####}: {value}"))
    {
        IntegerType = integerType;
    }

    private static string GetMessage(
        string? name,
        float? multiplier,
        float? divisor, 
        FloatIntegerType integerType)
    {
        uint max;
        switch (integerType)
        {
            case FloatIntegerType.UInt:
                max = uint.MaxValue;
                break;
            case FloatIntegerType.UShort:
                max = ushort.MaxValue;
                break;
            case FloatIntegerType.Byte:
                max = byte.MaxValue;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(integerType), integerType, null);
        }

        // Not rounded: a weather's TransDelta goes to 0.25
        var largest = max * (double)(multiplier ?? 1f) / (divisor ?? 1f);

        return FormattableString.Invariant($"{name ?? "This float"} does not support values smaller than 0, or greater than {largest:0.####}");
    }
}
namespace Mutagen.Bethesda.Skyrim;

public partial class GetWithinDistanceConditionData : IConditionParameters
{
    string? IConditionParametersGetter.StringParameter1 => FirstUnusedStringParameter;

    string? IConditionParametersGetter.StringParameter2 => SecondUnusedStringParameter;

    string? IConditionParameters.StringParameter1
    {
        get => FirstUnusedStringParameter;
        set => FirstUnusedStringParameter = value;
    }

    string? IConditionParameters.StringParameter2
    {
        get => SecondUnusedStringParameter;
        set => SecondUnusedStringParameter = value;
    }

    Condition.Function IConditionDataGetter.Function => Condition.Function.GetWithinDistance;

    /// <summary>
    /// With <see cref="UsePackageData"/> the condition's second parameter is no distance but the number of one of the package's
    /// inputs: this one; else null. The parameter's four bytes are one value, <see cref="Distance"/>, which shows such a number
    /// as a decimal next to 0; setting this sets that.
    /// </summary>
    public uint? DistanceIndex
    {
        get => UsePackageData ? BitConverter.SingleToUInt32Bits(Distance) : null;
        set
        {
            if (value is { } index) Distance = BitConverter.UInt32BitsToSingle(index);
        }
    }
}

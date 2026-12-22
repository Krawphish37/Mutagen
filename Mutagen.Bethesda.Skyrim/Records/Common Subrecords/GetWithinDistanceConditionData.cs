using Mutagen.Bethesda.Plugins.Binary.Streams;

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
    /// With UsePackageData the parameter is the number of one of the package's inputs, no distance. The flags are read after the
    /// parameters, so what was read as a distance is moved then.
    /// </summary>
    internal void TakeIndex()
    {
        if (!UsePackageData) return;
        DistanceIndex = BitConverter.SingleToUInt32Bits(Distance);
        Distance = default;
    }
}

partial class GetWithinDistanceConditionDataBinaryCreateTranslation
{
    public static partial void FillBinaryDistanceCustom(MutagenFrame frame, IGetWithinDistanceConditionData item)
    {
        item.Distance = frame.ReadFloat();
    }
}

partial class GetWithinDistanceConditionDataBinaryWriteTranslation
{
    public static partial void WriteBinaryDistanceCustom(MutagenWriter writer, IGetWithinDistanceConditionDataGetter item)
    {
        if (item.UsePackageData && item.DistanceIndex is { } index)
        {
            writer.Write(index);
        }
        else
        {
            writer.Write(item.Distance);
        }
    }
}

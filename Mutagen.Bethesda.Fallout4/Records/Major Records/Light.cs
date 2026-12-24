using Mutagen.Bethesda.Binary;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;
using System.Buffers.Binary;

namespace Mutagen.Bethesda.Fallout4;

public partial class Light
{
    [Flags]
    public enum MajorFlag
    {
        RandomAnimStart = 0x0001_0000,
        Obstacle = 0x0200_0000,
        PortalStrict = 0x1000_0000
    }

    [Flags]
    public enum Flag
    {
        CanBeCarried = 0x0000_0002,
        Flicker = 0x0000_0008,
        OffByDefault = 0x0000_0020,
        Pulse = 0x0000_0080,
        ShadowSpotlight = 0x0000_0400,
        ShadowHemisphere = 0x0000_0800,
        ShadowOmnidirectional = 0x0000_1000,
        NonShadowSpotlight = 0x0000_4000,
        NonSpecular = 0x0000_8000,
        AttenuationOnly = 0x0001_0000,
        NonShadowBox = 0x0002_0000,
        IgnoreRoughness = 0x0004_0000,
        NoRimLighting = 0x0008_0000,
        AmbientOnly = 0x0010_0000
    }

    // A value and a weight that were read from the end of the old form (see below) leave it as it is. Once another field has
    // opened the light, the weight has to go along, past the second break
    partial void DATADataTypeStatePassedByHand(ref DATADataType passed)
    {
        if (Weight != 0 && !(_DATADataTypeState & ~passed).HasFlag(DATADataType.Break0)) passed |= DATADataType.Break1;
    }
}

// The DATA of a light made up to form version 98 may be Skyrim's, 48 bytes: value and weight stand in its last 8, where today's
// has Constant and Scalar. The game takes nothing from there and has 0, 1 and 2 for Constant, Scalar and Exponent
// (Fallout4.esm, 001002 and 106 more, all with 0 and 0 at the end). A value set in one of them, or in a field behind
// them, gives the light today's form
partial class LightBinaryCreateTranslation
{
    internal const int OldEndLength = 8;

    public static partial void FillBinaryConstantCustom(MutagenFrame frame, ILightInternal item)
    {
        if (frame.Remaining < 4) return;
        var at = ValuePositionRecorder.Here(frame);
        if (frame.Remaining > OldEndLength)
        {
            item.Constant = frame.ReadFloat();
            ValuePositionRecorder.Value(frame, nameof(item.Constant), at);
            return;
        }
        item.Value = frame.ReadUInt32();
        ValuePositionRecorder.Value(frame, nameof(item.Value), at);
        if (frame.Remaining < 4) return;
        at = ValuePositionRecorder.Here(frame);
        item.Weight = frame.ReadFloat();
        ValuePositionRecorder.Value(frame, nameof(item.Weight), at);
    }

    public static partial void FillBinaryScalarCustom(MutagenFrame frame, ILightInternal item)
    {
        if (frame.Remaining < 4) return;
        var at = ValuePositionRecorder.Here(frame);
        item.Scalar = frame.ReadFloat();
        ValuePositionRecorder.Value(frame, nameof(item.Scalar), at);
    }
}

partial class LightBinaryWriteTranslation
{
    public static partial void WriteBinaryConstantCustom(MutagenWriter writer, ILightGetter item)
    {
        if (item.DATADataTypeState.HasFlag(Light.DATADataType.Break0))
        {
            writer.Write(item.Value);
        }
        else
        {
            writer.Write(item.Constant);
        }
    }

    public static partial void WriteBinaryScalarCustom(MutagenWriter writer, ILightGetter item)
    {
        writer.Write(item.DATADataTypeState.HasFlag(Light.DATADataType.Break0) ? item.Weight : item.Scalar);
    }
}

partial class LightBinaryOverlay
{
    private const int ConstantPosition = 0x28, ScalarPosition = 0x2C, ValuePosition = 0x38, WeightPosition = 0x3C;

    // The place in DATA, or null where DATA has none for it
    private ReadOnlyMemorySlice<byte>? Data(int position) =>
        _DATALocation is { } data && data.Min + position + 4 <= data.Max + 1
            ? _recordData.Slice(data.Min + position, 4)
            : default(ReadOnlyMemorySlice<byte>?);

    private bool HasOldEnd => DATADataTypeState.HasFlag(Light.DATADataType.Break0);

    public partial Single GetConstantCustom() => HasOldEnd ? default : Data(ConstantPosition)?.Float() ?? default;

    public partial Single GetScalarCustom() => HasOldEnd ? Light.ScalarDefault : Data(ScalarPosition)?.Float() ?? Light.ScalarDefault;

    public partial UInt32 GetValueCustom() => Data(HasOldEnd ? ConstantPosition : ValuePosition) is { } value ? BinaryPrimitives.ReadUInt32LittleEndian(value) : default;

    public partial Single GetWeightCustom() => Data(HasOldEnd ? ScalarPosition : WeightPosition)?.Float() ?? default;
}

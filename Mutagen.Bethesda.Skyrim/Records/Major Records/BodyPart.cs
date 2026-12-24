using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Skyrim;

public partial class BodyPart
{
    [Flags]
    public enum Flag
    {
        Severable = 0x01,
        IkData = 0x02,
        IkDataBipedData = 0x04,
        Explodable = 0x08,
        IkDataIsHead = 0x10,
        IkDataHeadTracking = 0x20,
        ToHitChanceAbsolute = 0x40,
    }

    public enum PartType
    {
        Torso,
        Head,
        Eye,
        LookAt,
        FlyGrab,
        Saddle,
    }
}

// BPND's actor value is one byte, and FF is "none": ActorValue.None is -1, which an unsigned byte never is.
partial class BodyPartBinaryCreateTranslation
{
    public static ActorValue ReadActorValue(byte b) => b == 0xFF ? ActorValue.None : (ActorValue)b;

    public static byte WriteActorValue(ActorValue value) => value == ActorValue.None ? (byte)0xFF : (byte)(int)value;

    public static partial void FillBinaryActorValueCustom(MutagenFrame frame, IBodyPart item)
    {
        var at = ValuePositionRecorder.Here(frame);
        item.ActorValue = ReadActorValue(frame.ReadUInt8());
        ValuePositionRecorder.Value(frame, nameof(item.ActorValue), at, converted: true);
    }
}

partial class BodyPartBinaryWriteTranslation
{
    public static partial void WriteBinaryActorValueCustom(MutagenWriter writer, IBodyPartGetter item)
    {
        writer.Write(BodyPartBinaryCreateTranslation.WriteActorValue(item.ActorValue));
    }
}

partial class BodyPartBinaryOverlay
{
    public partial ActorValue GetActorValueCustom()
        => _BPNDLocation.HasValue && _BPNDLocation.Value.Max - _ActorValueLocation + 1 >= 1
            ? BodyPartBinaryCreateTranslation.ReadActorValue(_recordData.Span[_ActorValueLocation])
            : default(ActorValue);
}

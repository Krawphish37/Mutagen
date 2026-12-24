using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Skyrim;

// DATA stores the skill a class teaches as its place among the eighteen skills (0 One-Handed ... 17 Enchanting).
// The Skill list numbers them as actor values (6 ... 23), so the stored byte is six lower. FF is no skill.
partial class ClassBinaryCreateTranslation
{
    public const int TeachesOffset = 6;

    public static Skill? ReadTeaches(byte b) => b == 0xFF ? null : (Skill)(b + TeachesOffset);

    public static partial void FillBinaryTeachesCustom(MutagenFrame frame, IClassInternal item)
    {
        var at = ValuePositionRecorder.Here(frame);
        item.Teaches = ReadTeaches(frame.ReadUInt8());
        ValuePositionRecorder.Value(frame, nameof(item.Teaches), at, converted: true);
    }
}

partial class ClassBinaryWriteTranslation
{
    public static partial void WriteBinaryTeachesCustom(MutagenWriter writer, IClassGetter item)
    {
        writer.Write(item.Teaches is { } skill ? (byte)((int)skill - ClassBinaryCreateTranslation.TeachesOffset) : (byte)0xFF);
    }
}

partial class ClassBinaryOverlay
{
    public partial Skill? GetTeachesCustom()
        => _DATALocation.HasValue && _DATALocation.Value.Max - _TeachesLocation + 1 >= 1
            ? ClassBinaryCreateTranslation.ReadTeaches(_recordData.Span[_TeachesLocation])
            : null;
}

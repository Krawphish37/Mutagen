using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

public partial class MiscItem
{
    [Flags]
    public enum MajorFlag
    {
        CalcFromComponents = 0x0000_0800,
        PackInUseOnly = 0x0000_2000
    }
}

partial class MiscItemBinaryCreateTranslation
{
    public static partial void FillBinaryComponentDisplayIndicesCustom(MutagenFrame frame, IMiscItemInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.ComponentDisplayIndices));
        var length = frame.ReadSubrecordHeader(RecordTypes.CDIX).ContentLength;
        item.ComponentDisplayIndices =
            ListBinaryTranslation<byte>.Instance.Parse(
                    reader: frame.SpawnWithLength(length),
                    transl: ByteBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse)
                .CastExtendedList<byte>();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class MiscItemBinaryWriteTranslation
{
    public static partial void WriteBinaryComponentDisplayIndicesCustom(MutagenWriter writer, IMiscItemGetter item)
    {
        if (item.ComponentDisplayIndices is not { } indices) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.CDIX))
        {
            foreach (var index in indices)
            {
                writer.Write(index);
            }

            // The game takes as many numbers as there are components, whatever the length of CDIX: one that a program
            // added a component to without its number would get what stands in memory. 0 is what the game has for a
            // component of an item without CDIX. All 91 items of the installed files have one number for each
            for (var i = indices.Count; i < (item.Components?.Count ?? 0); i++)
            {
                writer.Write((byte)0);
            }
        }
    }
}

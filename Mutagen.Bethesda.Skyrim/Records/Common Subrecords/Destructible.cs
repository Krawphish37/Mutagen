using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Skyrim;

partial class DestructibleBinaryCreateTranslation
{
    public static partial void FillBinaryDataCustom(MutagenFrame frame, IDestructible item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Data));
        item.Data = DestructibleData.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class DestructibleBinaryWriteTranslation
{
    public static partial void WriteBinaryDataCustom(MutagenWriter writer, IDestructibleGetter item)
    {
        if (item.Data is not { } data) return;
        // DESTCount is a plain number beside the list, which a program that adds or removes stages leaves behind.
        // Written on a copy, so that the property keeps what was read or set
        var written = data.DeepCopy();
        written.DESTCount = DestructionStageCount.Get(item.Stages, x => x.Data?.Index);
        written.WriteToBinary(writer);
    }
}

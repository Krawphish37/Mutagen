using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Fallout3;

partial class RagdollBinaryCreateTranslation
{
    public static partial void FillBinaryDynamicBoneCountCustom(MutagenFrame frame, IRagdollInternal item)
    {
        // The generator checks no length for a field that is read by hand
        if (frame.Remaining < 4) return;
        // Kept to be read; what is written comes from the list, see below
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "DynamicBoneCount");
        item.DynamicBoneCount = frame.ReadUInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class RagdollBinaryWriteTranslation
{
    public static partial void WriteBinaryDynamicBoneCountCustom(MutagenWriter writer, IRagdollGetter item)
    {
        // The game makes room for as many bones as this says and reads that many of FeedbackDynamicBones. So it is the
        // list's own count, as on all 33 ragdolls of Fallout 3 and 44 of New Vegas. That count is the lower half of the
        // number; the upper half is 0 on all of them, and stays as it is
        writer.Write(item.DynamicBoneCount & 0xFFFF_0000 | checked((ushort)(item.FeedbackDynamicBones?.Count ?? 0)));
    }
}

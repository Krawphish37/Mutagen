using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class QuestLogEntry
{
    [Flags]
    public enum Flag
    {
        CompleteQuest = 0x01,
        FailQuest = 0x02,
    }
}

// StageCompleteDatas is read by hand. A complete data is its count QSRD, the rewards, the empty QSRD that ends them and
// the NAM1 after it. Both of its QSRD share one type, so the generated list could not tell where a second complete
// data of one entry starts: the full read threw on a made entry with two (M25). In the files every entry holds one
// (Starfield.esm: QSRD always comes as one pair to a QSDT), and those are read as before.
partial class QuestLogEntryBinaryCreateTranslation
{
    private static readonly HashSet<RecordType> RewardTypes =
    [
        RecordTypes.QRXP, RecordTypes.QRCR, RecordTypes.QRRD, RecordTypes.CTDA, RecordTypes.CITC, RecordTypes.CIS1, RecordTypes.CIS2,
    ];

    /// <summary>
    /// The length of the complete data that starts at the stream's position; 0 when none starts there
    /// </summary>
    internal static int CompleteDataLength<TStream>(TStream stream)
        where TStream : IMutagenReadStream
    {
        // The record may end right after any of them; a look past its end throws
        var headerLength = stream.MetaData.Constants.SubConstants.HeaderLength;
        if (stream.Remaining < headerLength || !stream.TryGetSubrecordHeader(out var first)) return 0;
        if (first.RecordType == RecordTypes.NAM1) return first.TotalLength;
        if (first.RecordType != RecordTypes.QSRD) return 0;
        var len = first.TotalLength;
        if (first.ContentLength != 0)
        {
            // The rewards, up to the empty QSRD that ends them. A QSRD with content is the next one's count.
            while (stream.Remaining >= len + headerLength && stream.TryGetSubrecordHeader(out var next, offset: len))
            {
                if (next.RecordType == RecordTypes.QSRD)
                {
                    if (next.ContentLength == 0) len += next.TotalLength;
                    break;
                }
                if (!RewardTypes.Contains(next.RecordType)) break;
                len += next.TotalLength;
            }
        }
        if (stream.Remaining >= len + headerLength
            && stream.TryGetSubrecordHeader(RecordTypes.NAM1, out var affinity, offset: len)) len += affinity.TotalLength;
        return len;
    }

    /// <summary>A complete data whose QSRD counts fewer rewards than come before the empty QSRD: no file holds one, and
    /// the rewards past the count would be lost without a word</summary>
    internal static MalformedDataException RewardsPastTheCount() =>
        new("A quest stage's complete data holds more rewards than its QSRD counts");

    public static partial void FillBinaryStageCompleteDatasCustom(MutagenFrame frame, IQuestLogEntry item, PreviousParse lastParsed)
    {
        // A subrecord parse goes on past its frame, up to the end of its stream, so each one gets a stream of its own
        var reader = new MutagenFrame(frame.Reader);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(reader, nameof(item.StageCompleteDatas));
        int len;
        while ((len = CompleteDataLength(reader)) > 0)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(reader, item.StageCompleteDatas.Count);
            var data = reader.ReadAndReframe(len);
            item.StageCompleteDatas.Add(QuestStageCompleteData.CreateFromBinary(data));
            if (!data.Complete) throw RewardsPastTheCount();
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
    }
}

partial class QuestLogEntryBinaryWriteTranslation
{
    public static partial void WriteBinaryStageCompleteDatasCustom(MutagenWriter writer, IQuestLogEntryGetter item)
    {
        foreach (var data in item.StageCompleteDatas)
        {
            ((QuestStageCompleteDataBinaryWriteTranslation)((IBinaryItem)data).BinaryWriteTranslator).Write(
                item: data,
                writer: writer,
                translationParams: default);
        }
    }
}

partial class QuestLogEntryBinaryOverlay
{
    public IReadOnlyList<IQuestStageCompleteDataGetter> StageCompleteDatas { get; private set; } = [];

    partial void StageCompleteDatasCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        var list = new List<IQuestStageCompleteDataGetter>();
        int len;
        while ((len = QuestLogEntryBinaryCreateTranslation.CompleteDataLength(stream)) > 0)
        {
            list.Add(QuestStageCompleteDataBinaryOverlay.QuestStageCompleteDataFactory(stream.RemainingMemory.Slice(0, len), _package));
            if (PluginBinaryOverlay.LastTypelessEnd < len) throw QuestLogEntryBinaryCreateTranslation.RewardsPastTheCount();
            stream.Position += len;
        }
        StageCompleteDatas = list;
    }
}

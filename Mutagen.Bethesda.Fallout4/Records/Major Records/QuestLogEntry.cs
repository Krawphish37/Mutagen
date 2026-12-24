using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Fallout4;

public partial class QuestLogEntry
{
    [Flags]
    public enum Flag
    {
        CompleteQuest = 0x01,
        FailQuest = 0x02,
    }
}

partial class QuestLogEntryBinaryCreateTranslation
{
    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IQuestLogEntry item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Flags));
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
        item.Flags = EnumBinaryTranslation<QuestLogEntry.Flag, MutagenFrame, MutagenWriter>.Instance.Parse(
            reader: frame,
            length: checked((int)frame.Remaining));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    /// <summary>
    /// The next quest stands right behind the flags, or behind the text in a plugin that an earlier Mutagen wrote. Its place says
    /// nothing about where the entry ends, so what was read before it still counts as the last part. A second one begins another entry
    /// </summary>
    public static partial ParseResult FillBinaryNextQuestParseCustom(MutagenFrame frame, IQuestLogEntry item, PreviousParse lastParsed)
    {
        if (item.NextQuest.FormKeyNullable != null) return ParseResult.Stop;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.NextQuest));
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
        item.NextQuest.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        return lastParsed.ParsedIndex;
    }
}

partial class QuestLogEntryBinaryWriteTranslation
{
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IQuestLogEntryGetter item)
    {
        // Also without flags: it begins the entry
        EnumBinaryTranslation<QuestLogEntry.Flag, MutagenFrame, MutagenWriter>.Instance.Write(
            writer,
            item.Flags ?? default,
            length: 1,
            header: RecordTypes.QSDT);
        // Fallout 4's code takes the next quest from the subrecord right behind QSDT alone
        FormLinkBinaryTranslation.Instance.WriteNullable(
            writer: writer,
            item: item.NextQuest,
            header: RecordTypes.NAM0);
    }

    public static partial void WriteBinaryNextQuestParseCustom(MutagenWriter writer, IQuestLogEntryGetter item)
    {
        // Written with the flags
    }
}

partial class QuestLogEntryBinaryOverlay
{
    private int? _nextQuestLocation;
    public IFormLinkNullableGetter<IQuestGetter> NextQuest => FormLinkBinaryTranslation.Instance.NullableRecordOverlayFactory<IQuestGetter>(_package, _recordData, _nextQuestLocation);

    public partial ParseResult NextQuestParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        if (_nextQuestLocation.HasValue) return ParseResult.Stop;
        _nextQuestLocation = stream.Position - offset;
        return lastParsed.ParsedIndex;
    }
}

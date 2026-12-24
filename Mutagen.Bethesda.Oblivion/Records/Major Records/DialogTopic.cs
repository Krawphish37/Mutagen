using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Meta;
using Noggog;
using RecordTypes = Mutagen.Bethesda.Plugins.Records.Internals.RecordTypes;

namespace Mutagen.Bethesda.Oblivion;

partial class DialogTopicBinaryCreateTranslation
{
    // The QSTI run may come in two parts with a QSTR between them (Weapon Expansion Pack for Oblivion Nthusiasts.esp,
    // GREETING: 33 QSTI, a QSTR, 261 QSTI). Each run adds to the list; the generated list read would replace it.
    public static partial void FillBinaryQuestsCustom(MutagenFrame frame, IDialogTopicInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.ListRun(frame, nameof(item.Quests), item.Quests.Count);
        item.Quests.AddRange(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IFormLinkGetter<IQuestGetter>>.Instance.Parse(
                reader: frame,
                triggeringRecord: Mutagen.Bethesda.Oblivion.Internals.RecordTypes.QSTI,
                transl: FormLinkBinaryTranslation.Instance.Parse));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void CustomBinaryEndImport(MutagenFrame frame, IDialogTopicInternal obj)
    {
        try
        {
            if (frame.Reader.Complete) return;
            if (!frame.TryGetGroupHeader(out var groupMeta)) return;
            if (groupMeta.GroupType == (int)GroupTypeEnum.TopicChildren)
            {
                obj.Timestamp = BinaryPrimitives.ReadInt32LittleEndian(groupMeta.LastModifiedData);
                if (FormKey.Factory(
                        frame.MetaData.MasterReferences, 
                        new FormID(BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData)),
                        reference: true) != obj.FormKey)
                {
                    throw RecordException.Enrich(
                        new ArgumentException("Dialog children group did not match the FormID of the parent."),
                        obj);
                }
            }
            else
            {
                return;
            }
            frame.Reader.Position += groupMeta.HeaderLength;
            obj.Items.SetTo(ListBinaryTranslation<DialogItem>.Instance.Parse(
                reader: frame.SpawnWithLength(groupMeta.ContentLength),
                transl: (MutagenFrame r, RecordType header, [MaybeNullWhen(false)] out DialogItem listItem) =>
                {
                    return LoquiBinaryTranslation<DialogItem>.Instance.Parse(
                        frame: r,
                        item: out listItem);
                }));
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, obj);
            throw;
        }
    }
}

partial class DialogTopicBinaryWriteTranslation
{
    public static partial void WriteBinaryQuestsCustom(MutagenWriter writer, IDialogTopicGetter item)
    {
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IFormLinkGetter<IQuestGetter>>.Instance.Write(
            writer: writer,
            items: item.Quests,
            transl: (MutagenWriter subWriter, IFormLinkGetter<IQuestGetter> subItem, TypedWriteParams conv) =>
            {
                FormLinkBinaryTranslation.Instance.Write(
                    writer: subWriter,
                    item: subItem,
                    header: Mutagen.Bethesda.Oblivion.Internals.RecordTypes.QSTI);
            });
    }

    public static partial void CustomBinaryEndExport(MutagenWriter writer, IDialogTopicGetter obj)
    {
        try
        {
            if (obj.Items is not { } items
                || items.Count == 0) return;
            using (HeaderExport.Header(writer, RecordTypes.GRUP, ObjectType.Group))
            {
                FormKeyBinaryTranslation.Instance.Write(
                    writer,
                    obj);
                writer.Write((int)GroupTypeEnum.TopicChildren);
                writer.Write(obj.Timestamp);
                ListBinaryTranslation<IDialogItemGetter>.Instance.Write(
                    writer: writer,
                    items: items,
                    transl: (MutagenWriter subWriter, IDialogItemGetter subItem) =>
                    {
                        subItem.WriteToBinary(subWriter);
                    });
            }
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, obj);
            throw;
        }
    }
}

partial class DialogTopicBinaryOverlay
{
    private ReadOnlyMemorySlice<byte>? _grupData;

    public int Timestamp => _grupData != null ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.GroupHeader(_grupData.Value).LastModifiedData) : 0;

    public IReadOnlyList<IDialogItemGetter> Items { get; private set; } = [];

    public IReadOnlyList<IFormLinkGetter<IQuestGetter>> Quests { get; private set; } = [];

    // Each QSTI run adds to the list (see FillBinaryQuestsCustom)
    partial void QuestsCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        var run = BinaryOverlayList.FactoryByArray<IFormLinkGetter<IQuestGetter>>(
            mem: stream.RemainingMemory,
            package: _package,
            getter: (s, p) => FormLinkBinaryTranslation.Instance.OverlayFactory<IQuestGetter>(p, s),
            locs: ParseRecordLocations(
                stream: stream,
                constants: _package.MetaData.Constants.SubConstants,
                trigger: Mutagen.Bethesda.Oblivion.Internals.RecordTypes.QSTI,
                skipHeader: true));
        Quests = Quests.Count == 0 ? run : Quests.Concat(run).ToArray();
    }

    partial void CustomEnd(OverlayStream stream, int finalPos, int offset)
    {
        try
        {
            if (stream.Complete) return;
            if (!stream.TryGetGroupHeader(out var groupMeta)) return;
            if (groupMeta.GroupType != (int)GroupTypeEnum.TopicChildren) return;
            this._grupData = stream.ReadMemory(checked((int)groupMeta.TotalLength));
            var formKey = FormKey.Factory(
                _package.MetaData.MasterReferences, 
                new FormID(BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData)),
                reference: true);
            if (formKey != this.FormKey)
            {
                throw RecordException.Enrich(
                    new ArgumentException("Dialog children group did not match the FormID of the parent."),
                    this);
            }
            var contentSpan = this._grupData.Value.Slice(_package.MetaData.Constants.GroupConstants.HeaderLength);
            this.Items = BinaryOverlayList.FactoryByArray<IDialogItemGetter>(
                contentSpan,
                _package,
                getter: (s, p) => DialogItemBinaryOverlay.DialogItemFactory(new OverlayStream(s, p), p, default),
                locs: ParseRecordLocations(
                    stream: new OverlayStream(contentSpan, _package),
                    trigger: DialogItem_Registration.TriggeringRecordType,
                    constants: GameConstants.Oblivion.MajorConstants,
                    skipHeader: false,
                    translationParams: default));
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, this);
            throw;
        }
    }
}
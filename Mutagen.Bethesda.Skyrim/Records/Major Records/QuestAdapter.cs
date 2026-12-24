using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;
using System.Diagnostics.CodeAnalysis;

namespace Mutagen.Bethesda.Skyrim;

partial class QuestAdapterBinaryCreateTranslation
{
    public static partial void FillBinaryFragmentCountCustom(MutagenFrame frame, IQuestAdapter item)
    {
        var countAt = ValuePositionRecorder.Here(frame);
        var count = frame.ReadUInt16();
        var fileNameAt = ValuePositionRecorder.Here(frame);
        item.FileName = StringBinaryTranslation.Instance.Parse(
            frame, 
            parseWhole: true, 
            stringBinaryType: StringBinaryType.PrependLengthUShort);
        ValuePositionRecorder.Value(frame, nameof(item.FileName), fileNameAt);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Fragments));
        if (countAt >= 0) ValuePositionRecorder.CountAt(countAt, 2);
        item.Fragments.SetTo(
            ListBinaryTranslation<QuestScriptFragment>.Instance.Parse(
                frame,
                amount: count,
                transl: (MutagenFrame r, [MaybeNullWhen(false)] out QuestScriptFragment listSubItem) =>
                {
                    listSubItem = QuestScriptFragment.CreateFromBinary(frame);
                    return true;
                }));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Aliases));
        var aliasCountAt = ValuePositionRecorder.Here(frame);
        var aliasCount = frame.ReadUInt16();
        if (aliasCountAt >= 0) ValuePositionRecorder.Count(frame, aliasCountAt);
        item.Aliases.SetTo(
            ListBinaryTranslation<QuestFragmentAlias>.Instance.Parse(
                frame,
                amount: aliasCount,
                transl: (MutagenFrame r, [MaybeNullWhen(false)] out QuestFragmentAlias listSubItem) =>
                {
                    listSubItem = QuestFragmentAlias.CreateFromBinary(frame);
                    return true;
                }));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryAliasesCustom(MutagenFrame frame, IQuestAdapter item)
    {
    }

    public static partial void FillBinaryFileNameCustom(MutagenFrame frame, IQuestAdapter item)
    {
    }

    public static partial void FillBinaryFragmentsCustom(MutagenFrame frame, IQuestAdapter item)
    {
    }
}

partial class QuestAdapterBinaryWriteTranslation
{
    public static partial void WriteBinaryFragmentCountCustom(MutagenWriter writer, IQuestAdapterGetter item)
    {
        var frags = item.Fragments;
        writer.Write(checked((ushort)frags.Count));
        writer.Write(item.FileName, StringBinaryType.PrependLengthUShort, writer.MetaData.Encodings.NonTranslated);
        ListBinaryTranslation<IQuestScriptFragmentGetter>.Instance.Write(
            writer,
            frags,
            transl: (MutagenWriter subWriter, IQuestScriptFragmentGetter subItem) =>
            {
                subItem.WriteToBinary(subWriter);
            });
        var alias = item.Aliases;
        writer.Write((ushort)alias.Count);
        ListBinaryTranslation<IQuestFragmentAliasGetter>.Instance.Write(
            writer,
            alias,
            transl: (MutagenWriter subWriter, IQuestFragmentAliasGetter subItem) =>
            {
                subItem.WriteToBinary(subWriter);
            });
    }

    public static partial void WriteBinaryAliasesCustom(MutagenWriter writer, IQuestAdapterGetter item)
    {
    }

    public static partial void WriteBinaryFileNameCustom(MutagenWriter writer, IQuestAdapterGetter item)
    {
    }

    public static partial void WriteBinaryFragmentsCustom(MutagenWriter writer, IQuestAdapterGetter item)
    {
    }
}

partial class QuestAdapterBinaryOverlay
{
    private string _filename = string.Empty;
    public partial String GetFileNameCustom(int location) => _filename;

    public IReadOnlyList<IQuestScriptFragmentGetter> Fragments { get; private set; } = [];

    public IReadOnlyList<IQuestFragmentAliasGetter> Aliases { get; private set; } = [];

    partial void CustomFileNameEndPos()
    {
        if (_structData.Length <= this.ScriptsEndingPos) return;
        var frame = new MutagenFrame(
            new MutagenInterfaceReadStream(
                BinaryMemoryReadStream.LittleEndian(_structData.Slice(ScriptsEndingPos)),
                _package.MetaData));
        // Skip unknown
        frame.Position += 1;
        var count = frame.ReadUInt16();
        _filename = StringBinaryTranslation.Instance.Parse(
            frame, stringBinaryType: StringBinaryType.PrependLengthUShort,
            encoding: _package.MetaData.Encodings.NonTranslated,
            parseWhole: true);
        Fragments = 
            ListBinaryTranslation<QuestScriptFragment>.Instance.Parse(
                    frame,
                    amount: count,
                    transl: (MutagenFrame r, [MaybeNullWhen(false)] out QuestScriptFragment listSubItem) =>
                    {
                        listSubItem = QuestScriptFragment.CreateFromBinary(frame);
                        return true;
                    })
                .ToList();
        var aliasCount = frame.ReadUInt16();
        Aliases = 
            ListBinaryTranslation<QuestFragmentAlias>.Instance.Parse(
                    frame,
                    amount: aliasCount,
                    transl: (MutagenFrame r, [MaybeNullWhen(false)] out QuestFragmentAlias listSubItem) =>
                    {
                        listSubItem = QuestFragmentAlias.CreateFromBinary(frame);
                        return true;
                    })
                .ToList();
    }
}

using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

// An NVMI may end right after LinkedDoors (official read it; no file in Data does): the Break before Unknown2 marks it
// (Versioning), and the rest is then absent and written so (M8). Else: Unknown2 (UInt32-counted entries of 60 bytes, read
// here so the overlay can tell), then a byte that says whether Unknown3 follows, then
// Unknown3 when that byte is not 0, then Unknown4: a UInt32, a link, and after it a second link when the first is null,
// else Grid (two Int16, stored Y then X); then one byte, Unknown5. What is left is official's Unknown (in the files, a
// UInt32 count of 0).
partial class NavigationMapInfoBinaryCreateTranslation
{
    public static partial void FillBinaryTailParseCustom(MutagenFrame frame, INavigationMapInfo item)
    {
        item.Unknown2.SetTo(ReadUnknown2(frame));
        ReadTail(frame, out var unknown3, out var unknown4, out var unknown5);
        item.Unknown3 = unknown3;
        item.Unknown4 = unknown4;
        item.Unknown5 = unknown5;
    }

    internal static IEnumerable<NavigationMapInfoUnknown2> ReadUnknown2(MutagenFrame frame) =>
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<NavigationMapInfoUnknown2>.Instance.Parse(
            amount: checked((int)frame.ReadUInt32()),
            reader: frame,
            transl: NavigationMapInfoUnknown2.TryCreateFromBinary);

    internal static void ReadTail(MutagenFrame frame, out NavigationMapInfoUnknown3? unknown3, out NavigationMapInfoUnknown4 unknown4, out byte unknown5)
    {
        // Value positions: Unknown3 and Unknown4 are noted as objects, so what they hold is named under them
        if (frame.ReadUInt8() != 0)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(NavigationMapInfo.Unknown3));
            unknown3 = NavigationMapInfoUnknown3.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        else
        {
            unknown3 = null;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(NavigationMapInfo.Unknown4));
        var at = ValuePositionRecorder.Here(frame);
        unknown4 = new NavigationMapInfoUnknown4 { Unknown1 = frame.ReadUInt32() };
        ValuePositionRecorder.Value(frame, nameof(unknown4.Unknown1), at);
        at = ValuePositionRecorder.Here(frame);
        unknown4.Unknown2.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
        ValuePositionRecorder.Value(frame, nameof(unknown4.Unknown2), at);
        at = ValuePositionRecorder.Here(frame);
        if (unknown4.Unknown2.IsNull)
        {
            unknown4.Unknown3.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
            ValuePositionRecorder.Value(frame, nameof(unknown4.Unknown3), at);
        }
        else
        {
            // Stored Y then X
            unknown4.Grid = P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(frame, swapCoords: true);
            ValuePositionRecorder.Value(frame, nameof(unknown4.Grid), at);
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        at = ValuePositionRecorder.Here(frame);
        unknown5 = frame.ReadUInt8();
        ValuePositionRecorder.Value(frame, nameof(NavigationMapInfo.Unknown5), at);
    }
}

partial class NavigationMapInfoBinaryWriteTranslation
{
    public static partial void WriteBinaryTailParseCustom(MutagenWriter writer, INavigationMapInfoGetter item)
    {
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<INavigationMapInfoUnknown2Getter>.Instance.Write(
            writer: writer,
            items: item.Unknown2,
            countLengthLength: 4,
            transl: (MutagenWriter subWriter, INavigationMapInfoUnknown2Getter subItem, TypedWriteParams conv) =>
                subItem.WriteToBinary(subWriter, conv));
        if (item.Unknown3 is { } unknown3)
        {
            writer.Write((byte)1);
            unknown3.WriteToBinary(writer);
        }
        else
        {
            writer.Write((byte)0);
        }
        var unknown4 = item.Unknown4;
        writer.Write(unknown4.Unknown1);
        FormLinkBinaryTranslation.Instance.Write(writer, unknown4.Unknown2);
        if (unknown4.Unknown2.IsNull)
        {
            FormLinkBinaryTranslation.Instance.Write(writer, unknown4.Unknown3);
        }
        else
        {
            P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, unknown4.Grid, swapCoords: true);
        }
        writer.Write(item.Unknown5);
    }
}

partial class NavigationMapInfoBinaryOverlay
{
    public IReadOnlyList<INavigationMapInfoUnknown2Getter> Unknown2 { get; private set; } = [];
    public INavigationMapInfoUnknown3Getter? Unknown3 { get; private set; }
    public INavigationMapInfoUnknown4Getter Unknown4 { get; private set; } = new NavigationMapInfoUnknown4();
    public byte Unknown5 { get; private set; }

    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        if (Versioning.HasFlag(NavigationMapInfo.VersioningBreaks.Break0))
        {
            TailParseEndingPos = _structData.Length;
            return;
        }
        var frame = new MutagenFrame(new MutagenMemoryReadStream(_structData.Slice(LinkedDoorsEndingPos), _package.MetaData));
        Unknown2 = NavigationMapInfoBinaryCreateTranslation.ReadUnknown2(frame).ToArray();
        NavigationMapInfoBinaryCreateTranslation.ReadTail(frame, out var unknown3, out var unknown4, out var unknown5);
        Unknown3 = unknown3;
        Unknown4 = unknown4;
        Unknown5 = unknown5;
        TailParseEndingPos = LinkedDoorsEndingPos + checked((int)frame.Position);
    }
}

partial class NavigationMapInfoUnknown4BinaryOverlay
{
    // Read only through NavigationMapInfo (above), which builds the object fully; on its own the overlay can't tell
    // which of the two follows Unknown2.
    public IFormLinkGetter<ICellGetter> Unknown3 => FormLink<ICellGetter>.Null;
    public P2Int16 Grid => default;
}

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
// Unknown3 when that byte is not 0, then PathingCell: a UInt32, a world, and after it a cell when the world is null,
// else Grid (two Int16, stored Y then X); then one byte, Unknown5. What is left is official's Unknown (in the files, a
// UInt32 count of 0).
partial class NavigationMapInfoBinaryCreateTranslation
{
    public static partial void FillBinaryTailParseCustom(MutagenFrame frame, INavigationMapInfo item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Unknown2));
        item.Unknown2.SetTo(ReadUnknown2(frame));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        ReadTail(frame, out var unknown3, out var pathingCell, out var unknown5);
        item.Unknown3 = unknown3;
        item.PathingCell = pathingCell;
        item.Unknown5 = unknown5;
    }

    internal static IEnumerable<NavigationMapInfoUnknown2> ReadUnknown2(MutagenFrame frame) =>
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<NavigationMapInfoUnknown2>.Instance.Parse(
            amount: ValuePositionRecorder.Counted(frame, checked((int)frame.ReadUInt32()), 4),
            reader: frame,
            transl: NavigationMapInfoUnknown2.TryCreateFromBinary);

    internal static void ReadTail(MutagenFrame frame, out NavigationMapInfoUnknown3? unknown3, out NavmeshPathingCell pathingCell, out byte unknown5)
    {
        // Value positions: Unknown3 and PathingCell are noted as objects, so what they hold is named under them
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
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(NavigationMapInfo.PathingCell));
        var at = ValuePositionRecorder.Here(frame);
        pathingCell = new NavmeshPathingCell { Unknown1 = frame.ReadUInt32() };
        ValuePositionRecorder.Value(frame, nameof(pathingCell.Unknown1), at);
        at = ValuePositionRecorder.Here(frame);
        pathingCell.ParentWorld.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
        ValuePositionRecorder.Value(frame, nameof(pathingCell.ParentWorld), at);
        at = ValuePositionRecorder.Here(frame);
        if (pathingCell.ParentWorld.IsNull)
        {
            pathingCell.ParentCell.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
            ValuePositionRecorder.Value(frame, nameof(pathingCell.ParentCell), at);
        }
        else
        {
            // Stored Y then X
            pathingCell.Grid = P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(frame, swapCoords: true);
            ValuePositionRecorder.Value(frame, nameof(pathingCell.Grid), at, converted: true);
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
        var pathingCell = item.PathingCell;
        writer.Write(pathingCell.Unknown1);
        FormLinkBinaryTranslation.Instance.Write(writer, pathingCell.ParentWorld);
        if (pathingCell.ParentWorld.IsNull)
        {
            FormLinkBinaryTranslation.Instance.Write(writer, pathingCell.ParentCell);
        }
        else
        {
            P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, pathingCell.Grid, swapCoords: true);
        }
        writer.Write(item.Unknown5);
        // The count of one more list, empty on all 122,614 entries of the installed plugins and never left out
        if (item.Unknown.Length == 0) writer.Write(0);
    }
}

partial class NavigationMapInfoBinaryOverlay
{
    public IReadOnlyList<INavigationMapInfoUnknown2Getter> Unknown2 { get; private set; } = [];
    public INavigationMapInfoUnknown3Getter? Unknown3 { get; private set; }
    public INavmeshPathingCellGetter PathingCell { get; private set; } = new NavmeshPathingCell();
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
        NavigationMapInfoBinaryCreateTranslation.ReadTail(frame, out var unknown3, out var pathingCell, out var unknown5);
        Unknown3 = unknown3;
        PathingCell = pathingCell;
        Unknown5 = unknown5;
        TailParseEndingPos = LinkedDoorsEndingPos + checked((int)frame.Position);
    }
}

partial class NavmeshPathingCellBinaryOverlay
{
    // Read only through NavigationMapInfo (above), which builds the object fully; on its own the overlay can't tell
    // which of the two follows ParentWorld.
    public IFormLinkGetter<ICellGetter> ParentCell => FormLink<ICellGetter>.Null;
    public P2Int16 Grid => default;
}

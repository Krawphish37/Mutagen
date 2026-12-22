using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

partial class Worldspace
{
    [Flags]
    public enum MajorFlag
    {
        PartialForm = 0x0000_4000,
        CanNotWait = 0x0008_0000,
    }

    [Flags]
    public enum Flag
    {
        SmallWorld = 0x01,
        CannotFastTravel = 0x02,
        NoLodWater = 0x08,
        NoLandscape = 0x10,
        NoSky = 0x20,
        FixedDimensions = 0x40,
        NoGrass = 0x80,
    }
}

internal static class WorldspaceStoredBounds
{
    // The lengths every file holds (739 plugins of the Fallout 4 data folder, 424 WRLD each: NAM0 and NAM9 8 bytes,
    // ONAM 16). Any other length is refused, as official refused a short one (it read past the end).
    internal static ReadOnlyMemorySlice<byte> Exact(ReadOnlyMemorySlice<byte> content, string type, int length)
    {
        if (content.Length != length)
        {
            throw new MalformedDataException($"WRLD {type} of {content.Length} bytes: files hold {length}");
        }
        return content;
    }

    internal static ReadOnlySpan<byte> Exact(ReadOnlySpan<byte> content, string type, int length)
    {
        if (content.Length != length)
        {
            throw new MalformedDataException($"WRLD {type} of {content.Length} bytes: files hold {length}");
        }
        return content;
    }
}

partial class WorldspaceBinaryCreateTranslation
{
    // ONAM holds both world map offset fields. It is read and written by hand so that it can be absent: a partial form
    // (record flag 0x4000) holds only what it changes (AmericaRising2.esm, WRLD 00003C and 000F94 have no ONAM).
    public static partial void FillBinaryWorldMapOffsetScaleCustom(MutagenFrame frame, IWorldspaceInternal item, PreviousParse lastParsed)
    {
        var content = WorldspaceStoredBounds.Exact(frame.ReadSubrecord().Content, "ONAM", 16);
        item.WorldMapOffsetScale = BinaryPrimitives.ReadSingleLittleEndian(content);
        item.WorldMapCellOffset = new P3Float(
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(4)),
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(8)),
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(12)));
    }

    public static partial void FillBinaryObjectBoundsMinCustom(MutagenFrame frame, IWorldspaceInternal item, PreviousParse lastParsed)
    {
        var content = WorldspaceStoredBounds.Exact(frame.ReadSubrecord().Content, "NAM0", 8);
        item.ObjectBoundsMin = new P2Float(
            BinaryPrimitives.ReadSingleLittleEndian(content) / 4096f,
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(4)) / 4096f);
    }

    public static partial void FillBinaryObjectBoundsMaxCustom(MutagenFrame frame, IWorldspaceInternal item, PreviousParse lastParsed)
    {
        var content = WorldspaceStoredBounds.Exact(frame.ReadSubrecord().Content, "NAM9", 8);
        item.ObjectBoundsMax = new P2Float(
            BinaryPrimitives.ReadSingleLittleEndian(content) / 4096f,
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(4)) / 4096f);
    }

    public static partial void CustomBinaryEndImport(MutagenFrame frame, IWorldspaceInternal obj)
    {
        try
        {
            if (!frame.Reader.TryReadGroupHeader(out var groupHeader)) return;
            if (groupHeader.GroupType == (int)GroupTypeEnum.WorldChildren)
            {
                obj.SubCellsTimestamp = BinaryPrimitives.ReadInt32LittleEndian(groupHeader.LastModifiedData);
                obj.SubCellsUnknown = BinaryPrimitives.ReadInt32LittleEndian(groupHeader.HeaderData.Slice(groupHeader.HeaderLength - 4));
                var formKey = FormKeyBinaryTranslation.Instance.Parse(groupHeader.ContainedRecordTypeData, frame.MetaData.MasterReferences);
                if (formKey != obj.FormKey)
                {
                    throw new ArgumentException("Worldspace children group did not match the FormID of the parent worldspace.");
                }
            }
            else
            {
                frame.Reader.Position -= groupHeader.HeaderLength;
                return;
            }
            frame.MetaData.InWorldspace = true;
            try
            {
                var subFrame = MutagenFrame.ByLength(frame.Reader, groupHeader.ContentLength);
                var blocks = new List<WorldspaceBlock>();
                try
                {
                    while (!subFrame.Complete)
                    {
                        var subType = HeaderTranslation.GetNextSubrecordType(frame.Reader, out var subLen);
                        switch (subType.TypeInt)
                        {
                            case RecordTypeInts.CELL:
                                if (LoquiBinaryTranslation<Cell>.Instance.Parse(subFrame, out var topCell))
                                {
                                    obj.TopCell = topCell;
                                }
                                else
                                {
                                    obj.TopCell = default;
                                }
                                break;
                            case RecordTypeInts.GRUP:
                                // The top cell's children group can come after the blocks instead of right after the
                                // cell (LootableCars-Exiguous.esp, WRLD 00003C): it is read into the top cell, not as a block
                                var group = frame.GetGroupHeader();
                                if (group.GroupType == (int)GroupTypeEnum.CellChildren
                                    && obj.TopCell is { } top
                                    && FormKey.Factory(frame.MetaData.MasterReferences, new FormID(BinaryPrimitives.ReadUInt32LittleEndian(group.ContainedRecordTypeData)), reference: true) == top.FormKey)
                                {
                                    CellBinaryCreateTranslation.CustomBinaryEndImport(frame, top);
                                }
                                else if (LoquiBinaryTranslation<WorldspaceBlock>.Instance.Parse(frame, out var block))
                                {
                                    blocks.Add(block);
                                }
                                break;
                            default:
                                return;
                        }
                    }
                }
                finally
                {
                    obj.SubCells.SetTo(blocks);
                }
            }
            finally
            {
                frame.MetaData.InWorldspace = false;
            }
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, obj);
            throw;
        }
    }
}

partial class WorldspaceBinaryWriteTranslation
{
    public static partial void WriteBinaryWorldMapOffsetScaleCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        var scale = item.WorldMapOffsetScale;
        var cellOffset = item.WorldMapCellOffset;
        if (scale == null && cellOffset == null) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.ONAM))
        {
            writer.Write(scale ?? 0f);
            var o = cellOffset ?? default(P3Float);
            writer.Write(o.X);
            writer.Write(o.Y);
            writer.Write(o.Z);
        }
    }

    public static partial void WriteBinaryObjectBoundsMinCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        if (item.ObjectBoundsMin is not { } min) return;
        using (HeaderExport.Subrecord(writer, new RecordType("NAM0")))
        {
            writer.Write(min.X * 4096f);
            writer.Write(min.Y * 4096f);
        }
    }

    public static partial void WriteBinaryObjectBoundsMaxCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        if (item.ObjectBoundsMax is not { } max) return;
        using (HeaderExport.Subrecord(writer, new RecordType("NAM9")))
        {
            writer.Write(max.X * 4096f);
            writer.Write(max.Y * 4096f);
        }
    }

    public static partial void CustomBinaryEndExport(MutagenWriter writer, IWorldspaceGetter obj)
    {
        try
        {
            var topCell = obj.TopCell;
            var subCells = obj.SubCells;
            if (subCells?.Count == 0
                && topCell == null) return;
            using (HeaderExport.Header(writer, RecordTypes.GRUP, ObjectType.Group))
            {
                FormKeyBinaryTranslation.Instance.Write(
                    writer,
                    obj);
                writer.Write((int)GroupTypeEnum.WorldChildren);
                writer.Write(obj.SubCellsTimestamp);
                writer.Write(obj.SubCellsUnknown);

                topCell?.WriteToBinary(writer);
                ListBinaryTranslation<IWorldspaceBlockGetter>.Instance.Write(
                    writer: writer,
                    items: subCells,
                    transl: (MutagenWriter subWriter, IWorldspaceBlockGetter subItem) =>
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

partial class WorldspaceBinaryOverlay
{
    private int? _onamLocation;

    private ReadOnlyMemorySlice<byte>? OnamContent => _onamLocation is { } loc
        ? WorldspaceStoredBounds.Exact(HeaderTranslation.ExtractSubrecordMemory(_recordData, loc, _package.MetaData.Constants), "ONAM", 16)
        : default(ReadOnlyMemorySlice<byte>?);

    public partial Single? GetWorldMapOffsetScaleCustom() => OnamContent is { } c
        ? BinaryPrimitives.ReadSingleLittleEndian(c)
        : null;

    public P3Float? WorldMapCellOffset => OnamContent is { } c
        ? new P3Float(
            BinaryPrimitives.ReadSingleLittleEndian(c.Slice(4)),
            BinaryPrimitives.ReadSingleLittleEndian(c.Slice(8)),
            BinaryPrimitives.ReadSingleLittleEndian(c.Slice(12)))
        : null;

    partial void WorldMapOffsetScaleCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _onamLocation = stream.Position - offset;
    }

    private int? _boundsMinLocation;

    public partial P2Float? GetObjectBoundsMinCustom() => _boundsMinLocation is { } loc
        && WorldspaceStoredBounds.Exact(HeaderTranslation.ExtractSubrecordMemory(_recordData, loc, _package.MetaData.Constants), "NAM0", 8) is var c
        ? new P2Float(
            BinaryPrimitives.ReadSingleLittleEndian(c) / 4096f,
            BinaryPrimitives.ReadSingleLittleEndian(c.Slice(4)) / 4096f)
        : default(P2Float?);

    partial void ObjectBoundsMinCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _boundsMinLocation = stream.Position - offset;
    }

    private int? _boundsMaxLocation;

    public partial P2Float? GetObjectBoundsMaxCustom() => _boundsMaxLocation is { } loc
        && WorldspaceStoredBounds.Exact(HeaderTranslation.ExtractSubrecordMemory(_recordData, loc, _package.MetaData.Constants), "NAM9", 8) is var c
        ? new P2Float(
            BinaryPrimitives.ReadSingleLittleEndian(c) / 4096f,
            BinaryPrimitives.ReadSingleLittleEndian(c.Slice(4)) / 4096f)
        : default(P2Float?);

    partial void ObjectBoundsMaxCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _boundsMaxLocation = stream.Position - offset;
    }
    
    private ReadOnlyMemorySlice<byte>? _grupData;

    private int? _topCellLocation;
    // Where the top cell's children group is when it comes after the blocks instead of right after the cell
    private int? _topCellChildrenLocation;
    public ICellGetter? TopCell => _topCellLocation.HasValue ? CellBinaryOverlay.CellFactory(new OverlayStream(TopCellData(), _package), _package, insideWorldspace: true) : default;

    private ReadOnlyMemorySlice<byte> TopCellData()
    {
        var from = _grupData!.Value.Slice(_topCellLocation!.Value);
        if (_topCellChildrenLocation is not { } childrenAt) return from;
        // The cell, then its children group, as the cell's reader expects them
        var cellLength = checked((int)_package.MetaData.Constants.MajorRecordHeader(from).TotalLength);
        var children = _grupData.Value.Slice(childrenAt);
        var childrenLength = checked((int)_package.MetaData.Constants.GroupHeader(children).TotalLength);
        var bytes = new byte[cellLength + childrenLength];
        from.Span.Slice(0, cellLength).CopyTo(bytes);
        children.Span.Slice(0, childrenLength).CopyTo(bytes.AsSpan(cellLength));
        return bytes;
    }

    public int SubCellsTimestamp => _grupData != null ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.GroupHeader(_grupData.Value).LastModifiedData) : 0;

    public IReadOnlyList<IWorldspaceBlockGetter> SubCells { get; private set; } = [];

    public int SubCellsUnknown => _grupData != null ? BinaryPrimitives.ReadInt32LittleEndian(_grupData.Value.Slice(20)) : 0;

    partial void CustomEnd(OverlayStream stream, int finalPos, int offset)
    {
        try
        {
            if (stream.Complete) return;
            if (!stream.TryGetGroupHeader(out var groupMeta) || groupMeta.GroupType != (int)GroupTypeEnum.WorldChildren) return;

            if (this.FormKey != FormKey.Factory(
                    _package.MetaData.MasterReferences,
                    new FormID(BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData)),
                    reference: true))
            {
                throw new ArgumentException("Worldspace children group did not match the FormID of the parent cell.");
            }

            this._grupData = stream.ReadMemory(checked((int)groupMeta.TotalLength));
            stream = new OverlayStream(this._grupData.Value, stream.MetaData);
            stream.Position += groupMeta.HeaderLength;

            for (int i = 0; i < 2; i++)
            {
                if (stream.Complete) return;
                var varMeta = stream.GetVariableHeader(subRecords: false);
                switch (varMeta.RecordTypeInt)
                {
                    case RecordTypeInts.CELL:
                        this._topCellLocation = checked((int)stream.Position);
                        stream.Position += checked((int)varMeta.TotalLength);
                        if (!stream.Complete)
                        {
                            var subCellGroup = stream.GetGroupHeader();
                            if (subCellGroup.IsGroup && subCellGroup.GroupType == (int)GroupTypeEnum.CellChildren)
                            {
                                stream.Position += checked((int)subCellGroup.TotalLength);
                            }
                        }
                        break;
                    case RecordTypeInts.GRUP:
                    {
                        // The blocks. The top cell's children group can come after them instead of right after the
                        // cell (LootableCars-Exiguous.esp, WRLD 00003C): it is noted for the top cell, not read as a block
                        var rest = stream.RemainingMemory;
                        uint? topCellId = _topCellLocation is { } cellAt && _topCellChildrenLocation == null
                            ? _package.MetaData.Constants.MajorRecordHeader(_grupData!.Value.Slice(cellAt)).FormID.Raw
                            : null;
                        var locs = new List<int>();
                        var at = 0;
                        while (at < rest.Length)
                        {
                            var group = _package.MetaData.Constants.GroupHeader(rest.Slice(at));
                            if (!group.IsGroup) break;
                            if (topCellId != null
                                && group.GroupType == (int)GroupTypeEnum.CellChildren
                                && BinaryPrimitives.ReadUInt32LittleEndian(group.ContainedRecordTypeData) == topCellId)
                            {
                                _topCellChildrenLocation = checked((int)stream.Position + at);
                                topCellId = null;
                            }
                            else
                            {
                                locs.Add(at);
                            }
                            at += checked((int)group.TotalLength);
                        }
                        this.SubCells = BinaryOverlayList.FactoryByArray<IWorldspaceBlockGetter>(
                            rest,
                            _package,
                            getter: (s, p) => WorldspaceBlockBinaryOverlay.WorldspaceBlockFactory(new OverlayStream(s, p), p),
                            locs: locs.ToArray());
                        stream.Position += at;
                        break;
                    }
                    default:
                        i = 2; // Break out
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, this);
            throw;
        }
    }
}

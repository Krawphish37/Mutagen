using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

partial class Worldspace : IPartialFormTaker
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

partial class Worldspace
{
    // By the game's code a partial form's NAM0 and NAM9 can only make the area larger, and nothing else of it is read
    IReadOnlyCollection<int> IPartialFormTaker.TakePartialForm(IMajorRecordGetter partialForm, IReadOnlyCollection<int> held)
    {
        var from = (IWorldspaceGetter)partialForm;
        var taken = new[] { (int)Worldspace_FieldIndex.ObjectBoundsMin, (int)Worldspace_FieldIndex.ObjectBoundsMax }.Where(held.Contains).ToArray();
        foreach (var field in taken)
        {
            if (field == (int)Worldspace_FieldIndex.ObjectBoundsMin && from.ObjectBoundsMin is { } min)
            {
                ObjectBoundsMin = ObjectBoundsMin is { } own ? new P2Float(Math.Min(own.X, min.X), Math.Min(own.Y, min.Y)) : min;
            }
            if (field == (int)Worldspace_FieldIndex.ObjectBoundsMax && from.ObjectBoundsMax is { } max)
            {
                ObjectBoundsMax = ObjectBoundsMax is { } own ? new P2Float(Math.Max(own.X, max.X), Math.Max(own.Y, max.Y)) : max;
            }
        }
        return taken;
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
        var at = ValuePositionRecorder.Here(frame);
        var sub = frame.ReadSubrecord();
        var content = WorldspaceStoredBounds.Exact(sub.Content, "ONAM", 16);
        if (at >= 0)
        {
            ValuePositionRecorder.At(nameof(item.WorldMapOffsetScale), at + sub.HeaderLength, 4);
            ValuePositionRecorder.At(nameof(item.WorldMapCellOffset), at + sub.HeaderLength + 4, 12);
        }
        item.WorldMapOffsetScale = BinaryPrimitives.ReadSingleLittleEndian(content);
        item.WorldMapCellOffset = new P3Float(
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(4)),
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(8)),
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(12)));
    }

    public static partial void FillBinaryObjectBoundsMinCustom(MutagenFrame frame, IWorldspaceInternal item, PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var sub = frame.ReadSubrecord();
        var content = WorldspaceStoredBounds.Exact(sub.Content, "NAM0", 8);
        if (at >= 0) ValuePositionRecorder.At(nameof(item.ObjectBoundsMin), at + sub.HeaderLength, 8, converted: true);
        item.ObjectBoundsMin = new P2Float(
            BinaryPrimitives.ReadSingleLittleEndian(content) / 4096f,
            BinaryPrimitives.ReadSingleLittleEndian(content.Slice(4)) / 4096f);
    }

    public static partial void FillBinaryObjectBoundsMaxCustom(MutagenFrame frame, IWorldspaceInternal item, PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var sub = frame.ReadSubrecord();
        var content = WorldspaceStoredBounds.Exact(sub.Content, "NAM9", 8);
        if (at >= 0) ValuePositionRecorder.At(nameof(item.ObjectBoundsMax), at + sub.HeaderLength, 8, converted: true);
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
    // ONAM, NAM0 and NAM9 are written without a value too, as zeros: every worldspace has them but a partial form, or a deleted one
    public static partial void WriteBinaryWorldMapOffsetScaleCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        if (item.WorldMapOffsetScale == null && item.WorldMapCellOffset == null && PresentFields.IsSparse(item)) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.ONAM))
        {
            writer.Write(item.WorldMapOffsetScale ?? 0f);
            var o = item.WorldMapCellOffset ?? default(P3Float);
            writer.Write(o.X);
            writer.Write(o.Y);
            writer.Write(o.Z);
        }
    }

    public static partial void WriteBinaryObjectBoundsMinCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        if ((item.ObjectBoundsMin ?? PresentFields.ZeroOrNone<P2Float>(item)) is not { } min) return;
        using (HeaderExport.Subrecord(writer, new RecordType("NAM0")))
        {
            writer.Write(min.X * 4096f);
            writer.Write(min.Y * 4096f);
        }
    }

    public static partial void WriteBinaryObjectBoundsMaxCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        if ((item.ObjectBoundsMax ?? PresentFields.ZeroOrNone<P2Float>(item)) is not { } max) return;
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

                PluginUtilityTranslation.WriteTopCell(writer, topCell, static (cell, w) => cell.WriteToBinary(w));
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

    // OFST and CLSZ describe the cells in the file they are written to: see CellPlaceTables
    private static bool HoldsCellPlaces(IWorldspaceGetter item) => item.OffsetData != null || item.CellSizeData != null;

    internal static partial bool CustomBinaryWrite(MutagenWriter writer, IWorldspaceGetter item)
    {
        if (!HoldsCellPlaces(item)) return false;
        CellPlaceTables.WriteWhole(writer, item, parallel => Fallout4ModCommon.WriteWorldspace(item, writer.MetaData, parallel));
        return true;
    }

    internal static Stream FillCellPlaces(IWorldspaceGetter item, Stream world, Stream[] children, GameConstants constants)
    {
        if (!HoldsCellPlaces(item)) return world;
        return CellPlaceTables.Fill(
            world,
            children,
            constants,
            unitsPerCell: 4096);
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

    // Where the top cell, its children and the blocks are; the full read takes them in any order too
    private WorldspaceChildrenScan? _children;
    public ICellGetter? TopCell => _children is { HasTopCell: true } ? CellBinaryOverlay.CellFactory(new OverlayStream(_children.TopCellData(), _package), _package, insideWorldspace: true) : default;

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
            _children = new WorldspaceChildrenScan(this._grupData.Value, _package.MetaData, (int)GroupTypeEnum.CellChildren);
            this.SubCells = BinaryOverlayList.FactoryByArray<IWorldspaceBlockGetter>(
                this._grupData.Value,
                _package,
                getter: (s, p) => WorldspaceBlockBinaryOverlay.WorldspaceBlockFactory(new OverlayStream(s, p), p),
                locs: _children.BlockLocations);
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, this);
            throw;
        }
    }
}

partial class WorldDefaultLevelDataBinaryCreateTranslation
{
    public static partial void FillBinaryNorthwestCellCoordsCustom(MutagenFrame frame, IWorldDefaultLevelData item)
    {
        var at = ValuePositionRecorder.Here(frame);
        item.NorthwestCellCoords = new P2Int16(frame.ReadInt8(), frame.ReadInt8());
        ValuePositionRecorder.Value(frame, nameof(item.NorthwestCellCoords), at);
    }
}

partial class WorldDefaultLevelDataBinaryWriteTranslation
{
    public static partial void WriteBinaryNorthwestCellCoordsCustom(MutagenWriter writer, IWorldDefaultLevelDataGetter item)
    {
        writer.Write(checked((sbyte)item.NorthwestCellCoords.X));
        writer.Write(checked((sbyte)item.NorthwestCellCoords.Y));
    }
}

partial class WorldDefaultLevelDataBinaryOverlay
{
    public partial P2Int16 GetNorthwestCellCoordsCustom() => _WLEVLocation is { } loc
        ? new P2Int16((sbyte)_recordData[loc.Min], (sbyte)_recordData[loc.Min + 1])
        : default;
}

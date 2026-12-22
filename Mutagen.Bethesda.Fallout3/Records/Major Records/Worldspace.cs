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

namespace Mutagen.Bethesda.Fallout3;

public partial class Worldspace
{
    [Flags]
    public enum MajorFlag
    {
        CanNotWait = 0x0008_0000,
    }

    [Flags]
    public enum WorldspaceFlag
    {
        SmallWorld = 0x01,
        CannotFastTravel = 0x02,
        NoLodWater = 0x10,
        NoLodNoise = 0x20,
        DontAllowNpcFallDamage = 0x40,
        NeedsWaterAdjustment = 0x80,
    }

    public enum WorldImpactMaterialType
    {
        ConcSolid = 0,
        ConcBroken = 1,
        MetalSolid = 2,
        MetalHollow = 3,
        MetalSheet = 4,
        Wood = 5,
        Sand = 6,
        Dirt = 7,
        Grass = 8,
        Water = 9,
    }
}

partial class WorldspaceBinaryCreateTranslation
{
    public static partial void CustomBinaryEndImport(MutagenFrame frame, IWorldspaceInternal obj)
    {
        try
        {
            if (!frame.Reader.TryReadGroupHeader(out var groupHeader)) return;
            if (groupHeader.GroupType == (int)GroupTypeEnum.WorldChildren)
            {
                obj.SubCellsTimestamp = BinaryPrimitives.ReadInt32LittleEndian(groupHeader.LastModifiedData);
                obj.SubCellsUnknownGroupData = BinaryPrimitives.ReadInt32LittleEndian(groupHeader.HeaderData.Slice(groupHeader.HeaderLength - 4));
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
                            obj.TopCell = Cell.CreateFromBinary(subFrame);
                            break;
                        case RecordTypeInts.GRUP:
                            // The top cell's children group can come after the blocks instead of right after the cell
                            // (as in Fallout 4's LootableCars-Exiguous.esp, WRLD 00003C): it is read into the top cell,
                            // not as a block
                            var group = subFrame.GetGroupHeader();
                            if (group.GroupType == (int)GroupTypeEnum.CellChildren
                                && obj.TopCell is { } top
                                && FormKey.Factory(subFrame.MetaData.MasterReferences, new FormID(BinaryPrimitives.ReadUInt32LittleEndian(group.ContainedRecordTypeData)), reference: true) == top.FormKey)
                            {
                                CellBinaryCreateTranslation.CustomBinaryEndImport(subFrame, top);
                            }
                            else if (LoquiBinaryTranslation<WorldspaceBlock>.Instance.Parse(subFrame, out var block))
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
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, obj);
            throw;
        }
    }
}

partial class WorldspaceBinaryWriteTranslation
{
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
                writer.Write(obj.SubCellsUnknownGroupData);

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
    private ReadOnlyMemorySlice<byte>? _grupData;

    private int? _topCellLocation;
    // Where the top cell's children group is when it comes after the blocks instead of right after the cell
    private int? _topCellChildrenLocation;
    public ICellGetter? TopCell => _topCellLocation.HasValue ? CellBinaryOverlay.CellFactory(new OverlayStream(TopCellData(), _package), _package) : default;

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

    public int SubCellsUnknownGroupData => _grupData != null ? BinaryPrimitives.ReadInt32LittleEndian(_grupData.Value.Slice(20)) : 0;

    public IReadOnlyList<IWorldspaceBlockGetter> SubCells { get; private set; } = [];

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
                throw new ArgumentException("Worldspace children group did not match the FormID of the parent worldspace.");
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
                        // cell: it is noted for the top cell, not read as a block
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

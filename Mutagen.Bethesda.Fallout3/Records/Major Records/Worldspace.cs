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

    // OFST describes the cells in the file they are written to: see CellPlaceTables
    private static bool HoldsCellPlaces(IWorldspaceGetter item) => item.OffsetData != null;

    internal static partial bool CustomBinaryWrite(MutagenWriter writer, IWorldspaceGetter item)
    {
        if (!HoldsCellPlaces(item)) return false;
        CellPlaceTables.WriteWhole(writer, item, parallel => Fallout3ModCommon.WriteWorldspace(item, writer.MetaData, parallel));
        return true;
    }

    internal static Stream FillCellPlaces(IWorldspaceGetter item, Stream world, Stream[] children, GameConstants constants)
    {
        if (!HoldsCellPlaces(item)) return world;
        return CellPlaceTables.Fill(
            world,
            children,
            item.SubCells
                .SelectMany(block => block.Items)
                .SelectMany(subBlock => subBlock.Items)
                .Select(cell => cell.Grid is { } grid ? new P2Int(grid.GridX, grid.GridY) : default(P2Int?)),
            constants,
            unitsPerCell: 4096);
    }
}

partial class WorldspaceBinaryOverlay
{
    private ReadOnlyMemorySlice<byte>? _grupData;

    // Where the top cell, its children and the blocks are; the full read takes them in any order too
    private WorldspaceChildrenScan? _children;
    public ICellGetter? TopCell => _children is { HasTopCell: true } ? CellBinaryOverlay.CellFactory(new OverlayStream(_children.TopCellData(), _package), _package) : default;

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

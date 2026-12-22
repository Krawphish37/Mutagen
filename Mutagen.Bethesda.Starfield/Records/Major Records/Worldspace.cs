using System.Buffers.Binary;
using Loqui.Internal;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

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

partial class Worldspace
{
    // NAM0 and NAM9 as stored (units), kept by the full read so that a record whose bounds are not changed is written
    // back exactly: dividing by 100 is not exact for every float, and two stored values can give the same cells
    internal P2Float? StoredBoundsMin;
    internal P2Float? StoredBoundsMax;
}

partial class WorldspaceSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        IWorldspace item,
        IWorldspaceGetter rhs,
        ErrorMaskBuilder? errorMask,
        TranslationCrystal? copyMask,
        bool deepCopy)
    {
        // The stored units go with a copy: they are written only while the bounds still have their value
        if (item is not Worldspace w) return;
        (w.StoredBoundsMin, w.StoredBoundsMax) = rhs switch
        {
            Worldspace r => (r.StoredBoundsMin, r.StoredBoundsMax),
            WorldspaceBinaryOverlay o => (o.StoredBoundsMin, o.StoredBoundsMax),
            _ => (null, null),
        };
    }
}

internal static class WorldspaceStoredBounds
{
    // The units to write for a bounds value in cells: the stored units when they still give that value, else the value
    // times 100 (a value changed or made in code)
    internal static P2Float Units(P2Float cells, P2Float? stored)
    {
        if (stored is { } s
            && BitConverter.SingleToInt32Bits(s.X / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell) == BitConverter.SingleToInt32Bits(cells.X)
            && BitConverter.SingleToInt32Bits(s.Y / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell) == BitConverter.SingleToInt32Bits(cells.Y))
        {
            return s;
        }
        return new P2Float(
            cells.X * WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell,
            cells.Y * WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
    }
}

partial class WorldspaceBinaryCreateTranslation
{
    // NAM0/NAM9 are stored in units and read in cells; a Starfield cell is 100 units (4096 is Skyrim's and Fallout 4's)
    public const float BoundsUnitsPerCell = 100f;

    public static partial void FillBinaryObjectBoundsMinCustom(MutagenFrame frame, IWorldspaceInternal item)
    {
        var at = ValuePositionRecorder.Here(frame);
        var units = new P2Float(frame.ReadFloat(), frame.ReadFloat());
        if (item is Worldspace w) w.StoredBoundsMin = units;
        item.ObjectBoundsMin = new P2Float(
            units.X / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell,
            units.Y / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
        ValuePositionRecorder.Value(frame, nameof(item.ObjectBoundsMin), at, converted: true);
    }

    public static partial void FillBinaryObjectBoundsMaxCustom(MutagenFrame frame, IWorldspaceInternal item)
    {
        var at = ValuePositionRecorder.Here(frame);
        var units = new P2Float(frame.ReadFloat(), frame.ReadFloat());
        if (item is Worldspace w) w.StoredBoundsMax = units;
        item.ObjectBoundsMax = new P2Float(
            units.X / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell,
            units.Y / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
        ValuePositionRecorder.Value(frame, nameof(item.ObjectBoundsMax), at, converted: true);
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
                                // cell (as in Fallout 4's LootableCars-Exiguous.esp, WRLD 00003C): it is read into the top cell, not as a block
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
    public static partial void WriteBinaryObjectBoundsMinCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        var units = WorldspaceStoredBounds.Units(item.ObjectBoundsMin, item switch
        {
            Worldspace w => w.StoredBoundsMin,
            WorldspaceBinaryOverlay o => o.StoredBoundsMin,
            _ => null,
        });
        writer.Write(units.X);
        writer.Write(units.Y);
    }

    public static partial void WriteBinaryObjectBoundsMaxCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        var units = WorldspaceStoredBounds.Units(item.ObjectBoundsMax, item switch
        {
            Worldspace w => w.StoredBoundsMax,
            WorldspaceBinaryOverlay o => o.StoredBoundsMax,
            _ => null,
        });
        writer.Write(units.X);
        writer.Write(units.Y);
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
    // NAM0 and NAM9 as stored (units), written back as they are
    internal P2Float? StoredBoundsMin => _NAM0Location.HasValue
        ? new P2Float(_recordData.Slice(_NAM0Location.Value.Min).Float(), _recordData.Slice(_NAM0Location.Value.Min + 4).Float())
        : null;

    internal P2Float? StoredBoundsMax => _NAM9Location.HasValue
        ? new P2Float(_recordData.Slice(_NAM9Location.Value.Min).Float(), _recordData.Slice(_NAM9Location.Value.Min + 4).Float())
        : null;

    public partial P2Float GetObjectBoundsMinCustom() => _NAM0Location.HasValue
        ? new P2Float(
            _recordData.Slice(_NAM0Location.Value.Min).Float() / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell,
            _recordData.Slice(_NAM0Location.Value.Min + 4).Float() / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell)
        : default;

    public partial P2Float GetObjectBoundsMaxCustom() => _NAM9Location.HasValue
        ? new P2Float(
            _recordData.Slice(_NAM9Location.Value.Min).Float() / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell,
            _recordData.Slice(_NAM9Location.Value.Min + 4).Float() / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell)
        : default;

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
                        // cell (as in Fallout 4's LootableCars-Exiguous.esp, WRLD 00003C): it is noted for the top cell, not read as a block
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

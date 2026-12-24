using System.Buffers.Binary;
using Loqui.Internal;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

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
    // By the game's code a partial form's NAM0 and NAM9 can only make the area larger, and nothing else of it is read:
    // 0316B4:SFBGS00D.esm goes from -2, -2 to 3, 3 in SFBGS00D.esm to -5, -3 to 4, 5 in SFBGS050.esm
    IReadOnlyCollection<int> IPartialFormTaker.TakePartialForm(IMajorRecordGetter partialForm, IReadOnlyCollection<int> held)
    {
        var from = (IWorldspaceGetter)partialForm;
        var taken = new[] { (int)Worldspace_FieldIndex.ObjectBoundsMin, (int)Worldspace_FieldIndex.ObjectBoundsMax }.Where(held.Contains).ToArray();
        foreach (var field in taken)
        {
            if (field == (int)Worldspace_FieldIndex.ObjectBoundsMin)
            {
                ObjectBoundsMin = new P2Float(Math.Min(ObjectBoundsMin.X, from.ObjectBoundsMin.X), Math.Min(ObjectBoundsMin.Y, from.ObjectBoundsMin.Y));
            }
            else
            {
                ObjectBoundsMax = new P2Float(Math.Max(ObjectBoundsMax.X, from.ObjectBoundsMax.X), Math.Max(ObjectBoundsMax.Y, from.ObjectBoundsMax.Y));
            }
        }
        return taken;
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
        var (min, max) = rhs switch
        {
            Worldspace r => (r.StoredBoundsMin, r.StoredBoundsMax),
            WorldspaceBinaryOverlay o => (o.StoredBoundsMin, o.StoredBoundsMax),
            _ => (null, null),
        };
        if (copyMask?.GetShouldTranslate((int)Worldspace_FieldIndex.ObjectBoundsMin) ?? true) w.StoredBoundsMin = min;
        if (copyMask?.GetShouldTranslate((int)Worldspace_FieldIndex.ObjectBoundsMax) ?? true) w.StoredBoundsMax = max;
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
        CellPlaceTables.WriteWhole(writer, item, parallel => StarfieldModCommon.WriteWorldspace(item, writer.MetaData, parallel));
        return true;
    }

    internal static Stream FillCellPlaces(IWorldspaceGetter item, Stream world, Stream[] children, GameConstants constants)
    {
        if (!HoldsCellPlaces(item)) return world;
        return CellPlaceTables.Fill(
            world,
            children,
            constants,
            unitsPerCell: WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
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

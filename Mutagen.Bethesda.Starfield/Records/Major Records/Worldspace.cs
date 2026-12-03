using System.Buffers.Binary;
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
        // C55: xEdit bit 14, as Cell/Quest/DialogTopic.PartialForm (20 WRLD in the official add-ons)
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

    // FNAM, xEdit's second "Flags" (bits 0-4)
    [Flags]
    public enum Flag2
    {
        PlayerFollowersCannotWarpHere = 0x01,
        ShowSpace = 0x02,
        PreventMergeCellContent = 0x04,
        AllowProcGen = 0x08,
        AllowCellContent = 0x10,
    }

    // HNAM: the editor's navmesh tool tick boxes for the worldspace; a bit is set when its box is NOT ticked
    [Flags]
    public enum NavmeshToolFlag
    {
        NoLargeCreature = 0x01,
        Preferred = 0x02,
        Water = 0x04,
        Door = 0x08,
        Layer = 0x10,
        HighCostPath = 0x20,
    }
}

partial class WorldspaceBinaryCreateTranslation
{
    // Worldspace bounds (NAM0/NAM9) are stored in units and shown in cells. A Starfield cell is 100 units (xEdit's
    // wbWorldObjectBounds: IsSF1(1/100, 1/4096)); 4096 is Skyrim's and Fallout 4's cell size.
    public const float BoundsUnitsPerCell = 100f;
}

partial class WorldspaceBinaryCreateTranslation
{
    public static partial void FillBinaryObjectBoundsMinCustom(MutagenFrame frame, IWorldspaceInternal item)
    {
        // Stored in units, read in cells
        var at = ValuePositionRecorder.Here(frame);
        item.ObjectBoundsMin = new P2Float(
            frame.ReadFloat() / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell,
            frame.ReadFloat() / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
        ValuePositionRecorder.Value(frame, nameof(item.ObjectBoundsMin), at, converted: true);
    }

    public static partial void FillBinaryObjectBoundsMaxCustom(MutagenFrame frame, IWorldspaceInternal item)
    {
        // Stored in units, read in cells
        var at = ValuePositionRecorder.Here(frame);
        item.ObjectBoundsMax = new P2Float(
            frame.ReadFloat() / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell,
            frame.ReadFloat() / WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
        ValuePositionRecorder.Value(frame, nameof(item.ObjectBoundsMax), at, converted: true);
    }

    public static partial void CustomBinaryEndImport(MutagenFrame frame, IWorldspaceInternal obj)
    {
        try
        {
            if (!frame.Reader.TryReadGroupHeader(out var groupHeader)) return;
            if (groupHeader.GroupType == (int)GroupTypeEnum.WorldChildren)
            {
                // A label stored in another form than its parent's header is written back as stored (GroupLabelForms, C188)
                Mutagen.Bethesda.Plugins.Records.GroupLabelForms.Remember(obj, groupHeader.GroupType, BinaryPrimitives.ReadUInt32LittleEndian(groupHeader.ContainedRecordTypeData), frame.MetaData.MasterReferences);
                obj.SubCellsTimestamp = BinaryPrimitives.ReadInt32LittleEndian(groupHeader.LastModifiedData);
                obj.SubCellsUnusedGroupData = BinaryPrimitives.ReadInt32LittleEndian(groupHeader.HeaderData.Slice(groupHeader.HeaderLength - 4));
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
                for (int i = 0; i < 2; i++)
                {
                    if (subFrame.Complete) return;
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
                            obj.SubCells.SetTo(
                                ListBinaryTranslation<WorldspaceBlock>.Instance.Parse(
                                    reader: frame,
                                    triggeringRecord: RecordTypes.GRUP,
                                    transl: LoquiBinaryTranslation<WorldspaceBlock>.Instance.Parse));
                            break;
                        default:
                            return;
                    }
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
        var min = item.ObjectBoundsMin;
        writer.Write(min.X * WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
        writer.Write(min.Y * WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
    }

    public static partial void WriteBinaryObjectBoundsMaxCustom(MutagenWriter writer, IWorldspaceGetter item)
    {
        var max = item.ObjectBoundsMax;
        writer.Write(max.X * WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
        writer.Write(max.Y * WorldspaceBinaryCreateTranslation.BoundsUnitsPerCell);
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
                Mutagen.Bethesda.Plugins.Records.RawHeaderFormIds.WriteGroupLabel(writer, obj, (int)GroupTypeEnum.WorldChildren);
                writer.Write((int)GroupTypeEnum.WorldChildren);
                writer.Write(obj.SubCellsTimestamp);
                writer.Write(obj.SubCellsUnusedGroupData);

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
    public ICellGetter? TopCell => _topCellLocation.HasValue ? CellBinaryOverlay.CellFactory(new OverlayStream(_grupData!.Value.Slice(_topCellLocation!.Value), _package), _package, insideWorldspace: true) : default;

    public int SubCellsTimestamp => _grupData != null ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.GroupHeader(_grupData.Value).LastModifiedData) : 0;

    public IReadOnlyList<IWorldspaceBlockGetter> SubCells { get; private set; } = [];

    public int SubCellsUnusedGroupData => _grupData != null ? BinaryPrimitives.ReadInt32LittleEndian(_grupData.Value.Slice(20)) : 0;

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
            // A label stored in another form than its parent's header is written back as stored (GroupLabelForms, C188)
            Mutagen.Bethesda.Plugins.Records.GroupLabelForms.Remember(this, groupMeta.GroupType, BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData), _package.MetaData.MasterReferences);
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
                        this.SubCells = BinaryOverlayList.FactoryByArray<IWorldspaceBlockGetter>(
                            stream.RemainingMemory,
                            _package,
                            getter: (s, p) => WorldspaceBlockBinaryOverlay.WorldspaceBlockFactory(new OverlayStream(s, p), p),
                            locs: ParseRecordLocations(
                                stream: new OverlayStream(stream.RemainingMemory, _package),
                                trigger: RecordTypes.GRUP,
                                constants: GameConstants.Oblivion.GroupConstants,
                                skipHeader: false));
                        break;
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

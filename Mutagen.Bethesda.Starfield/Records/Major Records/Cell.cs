using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class WaterCurrent
{
    // The zone of one action of a water current, by what the game's evaluator does with it (+2489A10). The Creation
    // Kit has no printed names; its markers are a sphere or square box (Circle), an oblong box (Capsule) and a plane
    public enum ZoneType
    {
        WholeWater = 0,
        Circle = 1,
        Capsule = 2,
        Plane = 3,
    }
}

public partial class CellLighting
{
    /// <summary>
    /// A set bit takes the value from the cell's lighting template. The eleven names are the Creation Kit's own: its
    /// cell lighting window has eleven inherit checkboxes in this bit order (table at CK +BC5F810) and its code sets
    /// and tests bits 0 to 10 only; the game tests AmbientColor, DirectionalColor, FogColor and DirectionalRotation.
    /// Bits 11 to 23 occur on 1,175 cells and are no flags: they are bytes of an older layout, where this place held
    /// a colour, and nothing reads them (roundtrip/overnight/uk-e).
    /// </summary>
    [Flags]
    public enum InheritFlag : uint
    {
        AmbientColor = 0x0001,
        DirectionalColor = 0x0002,
        FogColor = 0x0004,
        FogNear = 0x0008,
        FogFar = 0x0010,
        DirectionalRotation = 0x0020,
        DirectionalFade = 0x0040,
        ClipDistance = 0x0080,
        FogPower = 0x0100,
        FogMax = 0x0200,
        LightFadeDistances = 0x0400,
    }
}

public partial class Cell
{
    [Flags]
    public enum MajorFlag
    {
        IsUnique = 0x0000_0004,
        NoPreVis = 0x0000_0080,
        Persistent = 0x0000_0400,
        PartialForm = 0x0000_4000,
        OffLimits = 0x0002_0000,
        CantWait = 0x0008_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
    }

    [Flags]
    public enum Flag
    {
        IsInteriorCell = 0x0001,
        HasWater = 0x0002,
        CantTravelFromHere = 0x0004,
        NoLodWater = 0x0008,
        PublicArea = 0x0020,
        HandChanged = 0x0040,
        ShowSky = 0x0080,
        UseSkyLighting = 0x0100,
        HiddenFromInteriorCellList = 0x0400,
        SunlightShadows = 0x0800,
        DistantLodOnly = 0x1000,
        PlayerFollowersCannotTravelHere = 0x2000,
        // GetShowSpace returns this bit for an interior cell
        ShowSpace = 0x00_4000,
        // The game's ship-interior test needs this bit and interior type ShipCell
        ShipInterior = 0x00_8000,
        UseLocationAsName = 0x1_0000,
        UsePlanetGravity = 0x2_0000,
        UseImageSpaceVolumesInteriorCriteria = 0x8_0000,
        DoNotApplyBiomeLayeredMaterialSwaps = 0x10_0000,
    }

    public enum InteriorType
    {
        Interior,
        ShipCell,
        SpaceCell,
        PackIn,
        InstancableInterior,
    }
}

partial class CellBinaryCreateTranslation
{
    public static partial void FillBinaryTraversalsCustom(
        MutagenFrame frame,
        ICellInternal item,
        PreviousParse lastParsed)
    {
        var sub = frame.ReadSubrecordHeader();
        int len;
        if (lastParsed.LengthOverride.HasValue)
        {
            len = lastParsed.LengthOverride.Value;
        }
        else
        {
            len = sub.ContentLength;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Traversals));
        item.Traversals = TraversalReferenceBinaryCreateTranslation.Parse(frame.SpawnWithLength(len), out var fluffBytes);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        item.NumTraversalFluffBytes = fluffBytes;
        if (ValuePositionRecorder.On) TraversalReferenceBinaryCreateTranslation.NoteFluffBytes(frame, nameof(item.NumTraversalFluffBytes), fluffBytes);
    }
    
    public static partial void CustomBinaryEndImport(MutagenFrame frame, ICellInternal obj)
    {
        CustomBinaryEnd(frame, obj);
    }

    private static void CustomBinaryEnd(MutagenFrame frame, ICellInternal obj)
    {
        try
        {
            if (frame.Reader.Complete) return;
            if (!frame.TryGetGroupHeader(out var groupMeta)) return;
            var formKey = FormKey.Factory(
                frame.MetaData.MasterReferences, 
                new FormID(BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData)),
                reference: true);
            if (groupMeta.GroupType == (int)GroupTypeEnum.CellChildren)
            {
                // A label stored in another form than its parent's header is written back as stored (GroupLabelForms, C188)
                Mutagen.Bethesda.Plugins.Records.GroupLabelForms.Remember(obj, groupMeta.GroupType, BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData), frame.MetaData.MasterReferences);
                obj.Timestamp = BinaryPrimitives.ReadInt32LittleEndian(groupMeta.LastModifiedData);
                obj.UnknownGroupData = BinaryPrimitives.ReadInt32LittleEndian(groupMeta.HeaderData.Slice(groupMeta.HeaderData.Length - 4));
                frame.Position += groupMeta.HeaderLength;
                if (formKey != obj.FormKey)
                {
                    throw new ArgumentException("Cell children group did not match the FormID of the parent cell.");
                }
            }
            else
            {
                return;
            }
            // An empty children group (no persistent or temporary group in it) is kept too (N10)
            var emptyGroup = groupMeta.ContentLength == 0;
            var subFrame = frame.SpawnWithLength(groupMeta.ContentLength);
            // Child-group layout as read (C137/C138): which group came first, and where the navmeshes sat among the temporaries
            bool sawTemporary = false, temporaryFirst = false;
            var temporaryPattern = new List<bool>();
            while (!subFrame.Complete)
            {
                var persistGroupMeta = frame.GetGroupHeader();
                if (!persistGroupMeta.IsGroup)
                {
                    throw new ArgumentException();
                }
                GroupTypeEnum type = (GroupTypeEnum)persistGroupMeta.GroupType;
                var itemFrame = frame.SpawnWithLength(persistGroupMeta.TotalLength);
                switch (type)
                {
                    case GroupTypeEnum.CellTemporaryChildren:
                        ParseTemporary(
                            itemFrame,
                            obj, temporaryPattern);
                        sawTemporary = true;
                        break;
                    case GroupTypeEnum.CellPersistentChildren:
                        if (sawTemporary) temporaryFirst = true;
                        ParseTypical(
                            itemFrame,
                            obj);
                        break;
                    default:
                        throw new NotImplementedException();
                }
            }
            CellChildLayout.Remember(obj, temporaryFirst, temporaryPattern, emptyGroup);
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, obj);
            throw;
        }
    }

    static void ParseTypical(
        MutagenFrame frame,
        ICellInternal obj)
    {
        var groupMeta = frame.ReadGroupHeader();
        // A label stored in another form than its parent's header is written back as stored (GroupLabelForms, C188)
        Mutagen.Bethesda.Plugins.Records.GroupLabelForms.Remember(obj, groupMeta.GroupType, BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData), frame.MetaData.MasterReferences);
        var formKey = FormKey.Factory(
            frame.MetaData.MasterReferences, 
            new FormID(BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData)),
            reference: true);
        if (formKey != obj.FormKey)
        {
            throw new ArgumentException("Cell children group did not match the FormID of the parent cell.");
        }
        obj.PersistentTimestamp = BinaryPrimitives.ReadInt32LittleEndian(groupMeta.LastModifiedData);
        obj.PersistentUnknownGroupData = BinaryPrimitives.ReadInt32LittleEndian(groupMeta.HeaderData.Slice(groupMeta.HeaderData.Length - 4));
        obj.Persistent.AddRange(
            ListBinaryTranslation<IPlaced>.Instance.Parse(
                reader: frame,
                transl: (MutagenFrame r, RecordType header, [MaybeNullWhen(false)] out IPlaced placed) =>
                {
                    switch (header.TypeInt)
                    {
                        case RecordTypeInts.ACHR:
                            placed = PlacedNpc.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.REFR:
                            placed = PlacedObject.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.PARW:
                            placed = PlacedArrow.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.PBAR:
                            placed = PlacedBarrier.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.PBEA:
                            placed = PlacedBeam.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.PCON:
                            placed = PlacedCone.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.PFLA:
                            placed = PlacedFlame.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.PHZD:
                            placed = PlacedHazard.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.PMIS:
                            placed = PlacedMissile.CreateFromBinary(r);
                            return true;
                        case RecordTypeInts.PGRE:
                            placed = PlacedTrap.CreateFromBinary(r);
                            return true;
                        default:
                            throw new NotImplementedException();
                    }
                }));
    }

    static void ParseTemporary(MutagenFrame frame, ICellInternal obj, List<bool> pattern)
    {
        var groupMeta = frame.ReadGroupHeader();
        // A label stored in another form than its parent's header is written back as stored (GroupLabelForms, C188)
        Mutagen.Bethesda.Plugins.Records.GroupLabelForms.Remember(obj, groupMeta.GroupType, BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData), frame.MetaData.MasterReferences);
        var formKey = FormKey.Factory(
            frame.MetaData.MasterReferences, 
            new FormID(BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData)),
            reference: true);
        if (formKey != obj.FormKey)
        {
            throw new ArgumentException("Cell children group did not match the FormID of the parent cell.");
        }
        obj.TemporaryTimestamp = BinaryPrimitives.ReadInt32LittleEndian(groupMeta.LastModifiedData);
        obj.TemporaryUnknownGroupData = BinaryPrimitives.ReadInt32LittleEndian(groupMeta.HeaderData.Slice(groupMeta.HeaderData.Length - 4));
        var items = ListBinaryTranslation<IPlaced>.Instance.Parse(
            reader: frame,
            transl: (MutagenFrame r, RecordType header, [MaybeNullWhen(false)] out IPlaced placed) =>
            {
                if (header.TypeInt != RecordTypeInts.NAVM) pattern.Add(false);
                switch (header.TypeInt)
                {
                    case RecordTypeInts.ACHR:
                        placed = PlacedNpc.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.REFR:
                        placed = PlacedObject.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.PARW:
                        placed = PlacedArrow.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.PBAR:
                        placed = PlacedBarrier.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.PBEA:
                        placed = PlacedBeam.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.PCON:
                        placed = PlacedCone.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.PFLA:
                        placed = PlacedFlame.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.PHZD:
                        placed = PlacedHazard.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.PMIS:
                        placed = PlacedMissile.CreateFromBinary(r);
                        return true;
                    case RecordTypeInts.PGRE:
                        placed = PlacedTrap.CreateFromBinary(r);
                        return true;
                    default:
                        if (ParseTemporaryOutliers(frame, obj, pattern))
                        {
                            placed = null!;
                            return false;
                        }
                        throw new NotImplementedException();
                }
            });
        obj.Temporary.SetTo(new ExtendedList<IPlaced>(items));
    }

    static bool ParseTemporaryOutliers(MutagenFrame frame, ICellInternal obj, List<bool> pattern)
    {
        var majorMeta = frame.GetMajorRecordHeader();
        var nextHeader = majorMeta.RecordType;
        if (nextHeader.Equals(RecordTypes.NAVM))
        {
            pattern.Add(true);
            obj.NavigationMeshes.Add(
                NavigationMesh.CreateFromBinary(
                    frame.SpawnWithLength(majorMeta.TotalLength),
                    translationParams: null));
            return true;
        }
        return false;
    }
}

partial class CellBinaryWriteTranslation
{
    public static partial void WriteBinaryTraversalsCustom(
        MutagenWriter writer,
        ICellGetter cell)
    {
        TraversalReferenceBinaryWriteTranslation.TraversalsListWriterHelper(writer, cell.Traversals, cell.NumTraversalFluffBytes);
    }
    
    public static partial void CustomBinaryEndExport(MutagenWriter writer, ICellGetter obj)
    {
        try
        {
            var navMeshes = obj.NavigationMeshes;
            // The layout read from the file (C137/C138, N10), while the cell still holds as many navmeshes and temporaries
            var layout = CellChildLayout.TryGet(obj, out var l) && l.Fits(navMeshes.Count, obj.Temporary?.Count ?? 0) ? l : null;
            if ((obj.Persistent?.Count ?? 0) == 0
                && (obj.Temporary?.Count ?? 0) == 0
                && navMeshes.Count == 0
                // A cell read with an empty children group gets it back (N10)
                && layout?.EmptyGroup != true
                ) return;
            using (HeaderExport.Header(writer, RecordTypes.GRUP, ObjectType.Group))
            {
                Mutagen.Bethesda.Plugins.Records.RawHeaderFormIds.WriteGroupLabel(writer, obj, (int)GroupTypeEnum.CellChildren);
                writer.Write((int)GroupTypeEnum.CellChildren);
                writer.Write(obj.Timestamp);
                writer.Write(obj.UnknownGroupData);
                var temporary = obj.Temporary ?? Array.Empty<IPlacedGetter>();
                var hasPersistent = obj.Persistent?.Count > 0;
                var hasTemporary = temporary.Count > 0 || navMeshes.Count > 0;

                void WritePersistent()
                {
                    using (HeaderExport.Header(writer, RecordTypes.GRUP, ObjectType.Group))
                    {
                        Mutagen.Bethesda.Plugins.Records.RawHeaderFormIds.WriteGroupLabel(writer, obj, (int)GroupTypeEnum.CellPersistentChildren);
                        writer.Write((int)GroupTypeEnum.CellPersistentChildren);
                        writer.Write(obj.PersistentTimestamp);
                        writer.Write(obj.PersistentUnknownGroupData);
                        ListBinaryTranslation<IPlacedGetter>.Instance.Write(
                            writer: writer,
                            items: obj.Persistent,
                            transl: WritePlaced);
                    }
                }

                void WriteTemporary()
                {
                    using (HeaderExport.Header(writer, RecordTypes.GRUP, ObjectType.Group))
                    {
                        Mutagen.Bethesda.Plugins.Records.RawHeaderFormIds.WriteGroupLabel(writer, obj, (int)GroupTypeEnum.CellTemporaryChildren);
                        writer.Write((int)GroupTypeEnum.CellTemporaryChildren);
                        writer.Write(obj.TemporaryTimestamp);
                        writer.Write(obj.TemporaryUnknownGroupData);
                        if (layout == null)
                        {
                            // Mutagen's layout: navmeshes first
                            foreach (var navMesh in navMeshes)
                            {
                                navMesh.WriteToBinary(writer);
                            }
                            ListBinaryTranslation<IPlacedGetter>.Instance.Write(
                                writer: writer,
                                items: temporary,
                                transl: WritePlaced);
                        }
                        else
                        {
                            // As read: runs of navmeshes and temporaries, navmeshes first
                            int nav = 0, placed = 0;
                            for (int i = 0; i < layout.Runs.Length; i++)
                            {
                                for (int k = 0; k < layout.Runs[i]; k++)
                                {
                                    if (i % 2 == 0) navMeshes[nav++].WriteToBinary(writer);
                                    else WritePlaced(writer, temporary[placed++]);
                                }
                            }
                        }
                    }
                }

                if (layout?.TemporaryFirst == true)
                {
                    if (hasTemporary) WriteTemporary();
                    if (hasPersistent) WritePersistent();
                }
                else
                {
                    if (hasPersistent) WritePersistent();
                    if (hasTemporary) WriteTemporary();
                }
            }
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, obj);
            throw;
        }
    }

    static void WritePlaced(MutagenWriter writer, IPlacedGetter placed)
    {
        placed.WriteToBinary(writer);
    }
}

partial class CellBinaryOverlay
{
    static readonly RecordTriggerSpecs TypicalPlacedTypes = new(
        RecordCollection.Factory(
            RecordTypes.ACHR,
            RecordTypes.REFR,
            RecordTypes.PARW,
            RecordTypes.PBAR,
            RecordTypes.PBEA,
            RecordTypes.PCON,
            RecordTypes.PFLA,
            RecordTypes.PHZD,
            RecordTypes.PMIS,
            RecordTypes.PGRE));

    internal bool InsideWorldspace;

    private ReadOnlyMemorySlice<byte>? _grupData;

    public IReadOnlyList<ITraversalReferenceGetter>? Traversals { get; private set; }
    public IReadOnlyList<INavigationMeshGetter> NavigationMeshes { get; private set; } = [];

    public int UnknownGroupData => _grupData.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_grupData.Value.Slice(20)) : default;

    public int Timestamp => _grupData != null ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.Group(_grupData.Value).LastModifiedData) : 0;

    private int? _persistentLocation;
    public int PersistentTimestamp => _persistentLocation.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.Group(_grupData!.Value.Slice(_persistentLocation.Value)).LastModifiedData) : 0;
    public IReadOnlyList<IPlacedGetter> Persistent { get; private set; } = [];

    private int? _temporaryLocation;
    public int TemporaryTimestamp => _temporaryLocation.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.Group(_grupData!.Value.Slice(_temporaryLocation.Value)).LastModifiedData) : 0;
    public IReadOnlyList<IPlacedGetter> Temporary { get; private set; } = [];

    public int PersistentUnknownGroupData => _persistentLocation.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_grupData!.Value.Slice(_persistentLocation.Value + 20)) : 0;

    public int TemporaryUnknownGroupData => _temporaryLocation.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_grupData!.Value.Slice(_temporaryLocation.Value + 20)) : 0;
    public uint NumTraversalFluffBytes { get; private set; }

    public static int[] ParseRecordLocations(OverlayStream stream, BinaryOverlayFactoryPackage package)
    {
        List<int> ret = new List<int>();
        var startingPos = stream.Position;
        while (!stream.Complete)
        {
            var cellMeta = stream.GetMajorRecordHeader();
            if (cellMeta.RecordType != RecordTypes.CELL) break;
            ret.Add(stream.Position - startingPos);
            stream.Position += (int)cellMeta.TotalLength;
            if (stream.Complete) break;
            while (stream.TryGetGroupHeader(out var groupMeta)
                   && groupMeta.GroupType == (int)GroupTypeEnum.CellChildren)
            {
                stream.Position += (int)groupMeta.TotalLength;
            }
        }
        return ret.ToArray();
    }

    public static CellBinaryOverlay CellFactory(
        OverlayStream stream,
        BinaryOverlayFactoryPackage package,
        bool insideWorldspace)
    {
        var origStream = stream;
        stream = Decompression.DecompressStream(stream);
        stream = ExtractRecordMemory(
            stream,
            package.MetaData.Constants,
            out var memoryPair,
            out var offset,
            out var finalPos);
        var ret = new CellBinaryOverlay(
            memoryPair: memoryPair,
            package: package)
        {
            InsideWorldspace = insideWorldspace
        };
        ret.CustomFactoryEnd(
            stream: stream,
            finalPos: finalPos,
            offset: offset);
        ret.FillSubrecordTypes(
            majorReference: ret,
            stream: stream,
            finalPos: finalPos,
            offset: offset,
            translationParams: null,
            fill: ret.FillRecordType);
        try
        {
            ret.CustomEnd(
                stream: origStream,
                finalPos: stream.Length,
                offset: offset);
        }
        catch (Exception ex)
        {
            RecordException.EnrichAndThrow(ex, ret);
            throw;
        }
        return ret;
    }

    partial void CustomEnd(
        OverlayStream stream,
        int finalPos,
        int offset)
    {
        if (stream.Complete) return;
        var startPos = stream.Position;
        if (!stream.TryGetGroupHeader(out var groupMeta)) return;
        var formKey = FormKey.Factory(
            _package.MetaData.MasterReferences, 
            new FormID(BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData)),
            reference: true);
        if (groupMeta.GroupType == (int)GroupTypeEnum.CellChildren)
        {
            if (formKey != this.FormKey)
            {
                throw new ArgumentException("Cell children group did not match the FormID of the parent cell.");
            }
        }
        else
        {
            return;
        }
        this._grupData = stream.ReadMemory(checked((int)groupMeta.TotalLength));
        // A label stored in another form than its parent's header is written back as stored (GroupLabelForms, C188)
        Mutagen.Bethesda.Plugins.Records.GroupLabelForms.Remember(this, groupMeta.GroupType, BinaryPrimitives.ReadUInt32LittleEndian(groupMeta.ContainedRecordTypeData), _package.MetaData.MasterReferences);
        stream = new OverlayStream(this._grupData.Value, stream.MetaData);
        finalPos = stream.Length;
        var emptyGroup = groupMeta.ContentLength == 0;
        stream.Position += groupMeta.HeaderLength;
        bool sawTemporary = false, temporaryFirst = false;
        var temporaryPattern = new List<bool>();
        while (!stream.Complete)
        {
            var subGroupLocation = stream.Position;
            var subGroupMeta = stream.ReadGroupHeader();
            if (!subGroupMeta.IsGroup)
            {
                throw new ArgumentException();
            }
            // A label stored in another form than its parent's header is written back as stored (GroupLabelForms, C188)
            Mutagen.Bethesda.Plugins.Records.GroupLabelForms.Remember(this, subGroupMeta.GroupType, BinaryPrimitives.ReadUInt32LittleEndian(subGroupMeta.ContainedRecordTypeData), _package.MetaData.MasterReferences);

            IPlacedGetter TypicalGetter(
                ReadOnlyMemorySlice<byte> span,
                BinaryOverlayFactoryPackage package)
            {
                var majorMeta = package.MetaData.Constants.MajorRecord(span);
                switch (majorMeta.RecordType.TypeInt)
                {
                    case RecordTypeInts.ACHR:
                        return PlacedNpcBinaryOverlay.PlacedNpcFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.REFR:
                        return PlacedObjectBinaryOverlay.PlacedObjectFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.PARW:
                        return PlacedArrowBinaryOverlay.PlacedArrowFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.PBAR:
                        return PlacedBarrierBinaryOverlay.PlacedBarrierFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.PBEA:
                        return PlacedBeamBinaryOverlay.PlacedBeamFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.PCON:
                        return PlacedConeBinaryOverlay.PlacedConeFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.PFLA:
                        return PlacedFlameBinaryOverlay.PlacedFlameFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.PHZD:
                        return PlacedHazardBinaryOverlay.PlacedHazardFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.PMIS:
                        return PlacedMissileBinaryOverlay.PlacedMissileFactory(new OverlayStream(span, package), package);
                    case RecordTypeInts.PGRE:
                        return PlacedTrapBinaryOverlay.PlacedTrapFactory(new OverlayStream(span, package), package);
                    default:
                        throw new NotImplementedException();
                }
            }

            Type TypicalType(
                ReadOnlyMemorySlice<byte> span,
                BinaryOverlayFactoryPackage package)
            {
                var majorMeta = package.MetaData.Constants.MajorRecord(span);
                switch (majorMeta.RecordType.TypeInt)
                {
                    case RecordTypeInts.ACHR:
                        return typeof(PlacedNpcBinaryOverlay);
                    case RecordTypeInts.REFR:
                        return typeof(PlacedObjectBinaryOverlay);
                    case RecordTypeInts.PARW:
                        return typeof(PlacedArrowBinaryOverlay);
                    case RecordTypeInts.PBAR:
                        return typeof(PlacedBarrierBinaryOverlay);
                    case RecordTypeInts.PBEA:
                        return typeof(PlacedBeamBinaryOverlay);
                    case RecordTypeInts.PCON:
                        return typeof(PlacedConeBinaryOverlay);
                    case RecordTypeInts.PFLA:
                        return typeof(PlacedFlameBinaryOverlay);
                    case RecordTypeInts.PHZD:
                        return typeof(PlacedHazardBinaryOverlay);
                    case RecordTypeInts.PMIS:
                        return typeof(PlacedMissileBinaryOverlay);
                    case RecordTypeInts.PGRE:
                        return typeof(PlacedTrapBinaryOverlay);
                    default:
                        throw new NotImplementedException();
                }
            }

            GroupTypeEnum type = (GroupTypeEnum)subGroupMeta.GroupType;
            switch (type)
            {
                case GroupTypeEnum.CellPersistentChildren:
                    {
                        if (sawTemporary) temporaryFirst = true;
                        this._persistentLocation = checked((int)subGroupLocation);
                        var contentSpan = stream.ReadMemory(checked((int)subGroupMeta.ContentLength));
                        this.Persistent = BinaryOverlayList.FactoryByArray<IPlacedGetter>(
                            contentSpan,
                            _package,
                            getter: TypicalGetter,
                            typeGetter: TypicalType,
                            locs: ParseLocationsRecordPerTrigger(
                                stream: new OverlayStream(contentSpan, _package),
                                triggers: TypicalPlacedTypes,
                                constants: stream.MetaData.Constants.MajorConstants,
                                skipHeader: false));
                        break;
                    }
                case GroupTypeEnum.CellTemporaryChildren:
                    {
                        sawTemporary = true;
                        this._temporaryLocation = checked((int)subGroupLocation);
                        List<int> ret = new List<int>();
                        var subStartPos = stream.Position;
                        var endPos = stream.Position + subGroupMeta.ContentLength;
                        var contentSpan = stream.GetMemory(checked((int)subGroupMeta.ContentLength));
                        // Navmeshes can sit anywhere among the temporaries; their places are kept (C138)
                        var navLocs = new List<int>();
                        while (stream.Position < endPos)
                        {
                            var majorMeta = stream.GetMajorRecordHeader();
                            var recType = majorMeta.RecordType;
                            if (TypicalPlacedTypes.TriggeringRecordTypes.Contains(recType))
                            {
                                ret.Add(checked((int)(stream.Position - subStartPos)));
                                temporaryPattern.Add(false);
                                stream.Position += (int)majorMeta.TotalLength;
                            }
                            else
                            {
                                switch (recType.TypeInt)
                                {
                                    case RecordTypeInts.NAVM:
                                        navLocs.Add(checked((int)(stream.Position - subStartPos)));
                                        temporaryPattern.Add(true);
                                        stream.Position += (int)majorMeta.TotalLength;
                                        break;
                                    default:
                                        throw new NotImplementedException();
                                }
                            }
                        }
                        if (navLocs.Count > 0)
                        {
                            this.NavigationMeshes = BinaryOverlayList.FactoryByArray<INavigationMeshGetter>(
                                mem: contentSpan,
                                package: _package,
                                getter: (s, p) => NavigationMeshBinaryOverlay.NavigationMeshFactory(s, p),
                                locs: navLocs.ToArray());
                        }
                        this.Temporary = BinaryOverlayList.FactoryByArray<IPlacedGetter>(
                            contentSpan,
                            _package,
                            getter: TypicalGetter,
                            typeGetter: TypicalType,
                            locs: ret.ToArray());
                        break;
                    }
                default:
                    throw new NotImplementedException();
            }
        }
        CellChildLayout.Remember(this, temporaryFirst, temporaryPattern, emptyGroup);
    }

    partial void TraversalsCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        Traversals = TraversalReferenceBinaryOverlay.Factory(stream, _package, finalPos, offset, lastParsed, out var fluffBytes);
        NumTraversalFluffBytes = fluffBytes;
    }
}

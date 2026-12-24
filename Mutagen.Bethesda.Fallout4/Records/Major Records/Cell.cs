using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Mutagen.Bethesda.Plugins.Binary.Headers;

namespace Mutagen.Bethesda.Fallout4;

public partial class Cell : IPartialFormTarget
{
    [Flags]
    public enum MajorFlag
    {
        NoPreVis = 0x0000_0080,
        Persistent = 0x0000_0400,
        PartialForm = 0x0000_4000,
        OffLimits = 0x0002_0000,
        CantWait = 0x0008_0000,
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
    }
}

partial class CellBinaryCreateTranslation
{
    /// <summary>
    /// RVIS holds the number of a cell of the plugin that made this one. Its highest byte says nothing: 000BE6:DLCCoast.esm in Wasteland Illumination.esp
    /// holds 01000BF4 as in DLCCoast.esm, where 01 is another plugin (DLCRobot.esm), and means 000BF4:DLCCoast.esm
    /// </summary>
    internal static FormKey InPreVisFileOf(ReadOnlySpan<byte> content, FormKey cell)
    {
        var id = BinaryPrimitives.ReadUInt32LittleEndian(content) & 0xFFFFFF;
        return id == 0 ? FormKey.Null : new FormKey(cell.ModKey, id);
    }

    public static partial void FillBinaryInPreVisFileOfCustom(MutagenFrame frame, ICellInternal item, PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var rvis = frame.ReadSubrecord(RecordTypes.RVIS);
        if (at >= 0) ValuePositionRecorder.At(nameof(item.InPreVisFileOf), at + rvis.HeaderLength, 4, converted: true);
        item.InPreVisFileOf.SetTo(InPreVisFileOf(rvis.Content, item.FormKey));
    }

    public static partial ParseResult FillBinaryCombinedMeshLogicCustom(MutagenFrame frame, ICellInternal item, PreviousParse lastParsed)
    {
        frame.ReadSubrecordHeader(RecordTypes.XCRI);
        var countsAt = ValuePositionRecorder.Here(frame);
        var meshCount = frame.ReadUInt32();
        var referencesCount = frame.ReadUInt32();
        if (referencesCount % 2 != 0)
        {
            throw new MalformedDataException($"{RecordTypes.XCRI} reference count must be even");
        }
        referencesCount /= 2;
        item.CombinedMeshes = new ExtendedList<uint>();
        if (countsAt >= 0)
        {
            ValuePositionRecorder.List(frame, nameof(item.CombinedMeshes));
            ValuePositionRecorder.CountAt(countsAt, 4);
        }
        for (int i = 0; i < meshCount; i++)
        {
            item.CombinedMeshes.Add(frame.ReadUInt32());
        }
        if (countsAt >= 0)
        {
            ValuePositionRecorder.ItemsBefore(frame, item.CombinedMeshes.Count, 4);
            ValuePositionRecorder.End(frame);
            ValuePositionRecorder.List(frame, nameof(item.CombinedMeshReferences));
        }
        item.CombinedMeshReferences = new ExtendedList<CellCombinedMeshReference>();
        for (int i = 0; i < referencesCount; i++)
        {
            if (countsAt >= 0) ValuePositionRecorder.Item(frame, i);
            item.CombinedMeshReferences.Add(CellCombinedMeshReference.CreateFromBinary(frame));
            if (countsAt >= 0) ValuePositionRecorder.End(frame);
        }
        if (countsAt >= 0) ValuePositionRecorder.End(frame);
        return (int)Cell_FieldIndex.CombinedMeshReferences;
    }

    public static partial void CustomBinaryEndImport(MutagenFrame frame, ICellInternal obj)
    {
        do
        {
            // The landscape of an earlier group stays. Two inside one group are refused
            var landscape = obj.Landscape;
            obj.Landscape = null;
            CustomBinaryEnd(frame, obj);
            obj.Landscape = landscape ?? obj.Landscape;
        }
        while (CellChildrenGroups.AnotherFollows(frame, (int)GroupTypeEnum.CellChildren, obj.FormKey));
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
            var subFrame = frame.SpawnWithLength(groupMeta.ContentLength);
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
                            obj);
                        break;
                    case GroupTypeEnum.CellPersistentChildren:
                        ParseTypical(
                            itemFrame,
                            obj);
                        break;
                    default:
                        throw new NotImplementedException();
                }
            }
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

    static void ParseTemporary(MutagenFrame frame, ICellInternal obj)
    {
        var groupMeta = frame.ReadGroupHeader();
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
                        if (ParseTemporaryOutliers(frame, obj))
                        {
                            placed = null!;
                            return false;
                        }
                        throw new NotImplementedException();
                }
            });
        // Added, as the persistent ones are: a top cell can have a second children group (Worldspace.cs)
        obj.Temporary.AddRange(items);
    }

    static bool ParseTemporaryOutliers(MutagenFrame frame, ICellInternal obj)
    {
        var majorMeta = frame.GetMajorRecordHeader();
        var nextHeader = majorMeta.RecordType;
        if (nextHeader.Equals(RecordTypes.NAVM))
        {
            obj.NavigationMeshes.Add(
                NavigationMesh.CreateFromBinary(
                    frame.SpawnWithLength(majorMeta.TotalLength),
                    translationParams: null));
            return true;
        }
        else if (nextHeader.Equals(RecordTypes.LAND))
        {
            if (obj.Landscape != null)
            {
                throw new ArgumentException("Had more than one landscape");
            }
            obj.Landscape = Landscape.CreateFromBinary(
                frame.SpawnWithLength(majorMeta.TotalLength),
                translationParams: null);
            return true;
        }
        return false;
    }
}

partial class CellBinaryWriteTranslation
{
    public static partial void WriteBinaryInPreVisFileOfCustom(MutagenWriter writer, ICellGetter item)
    {
        FormKeyBinaryTranslation.Instance.Write(writer, item.InPreVisFileOf, RecordTypes.RVIS);
    }

    public static partial void WriteBinaryCombinedMeshLogicCustom(MutagenWriter writer, ICellGetter item)
    {
        var meshes = item.CombinedMeshes;
        var references = item.CombinedMeshReferences;
        if (meshes == null && references == null) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.XCRI, overflowRecord: RecordTypes.XXXX, writerToUse: out var writerToUse))
        {
            writerToUse.Write(meshes?.Count ?? 0);
            writerToUse.Write((references?.Count ?? 0) * 2);
            foreach (var mesh in meshes.EmptyIfNull())
            {
                writerToUse.Write(mesh);
            }
            foreach (var mesh in references.EmptyIfNull())
            {
                mesh.WriteToBinary(writerToUse);
            }
        }
    }

    public static partial void CustomBinaryEndExport(MutagenWriter writer, ICellGetter obj)
    {
        try
        {
            var navMeshes = obj.NavigationMeshes;
            var landscape = obj.Landscape;
            if ((obj.Persistent?.Count ?? 0) == 0
                && (obj.Temporary?.Count ?? 0) == 0
                && navMeshes.Count == 0
                && landscape == null) return;
            using (HeaderExport.Header(writer, RecordTypes.GRUP, ObjectType.Group))
            {
                FormKeyBinaryTranslation.Instance.Write(
                    writer,
                    obj);
                writer.Write((int)GroupTypeEnum.CellChildren);
                writer.Write(obj.Timestamp);
                writer.Write(obj.UnknownGroupData);
                if (obj.Persistent?.Count > 0)
                {
                    using (HeaderExport.Header(writer, RecordTypes.GRUP, ObjectType.Group))
                    {
                        FormKeyBinaryTranslation.Instance.Write(
                            writer,
                            obj);
                        writer.Write((int)GroupTypeEnum.CellPersistentChildren);
                        writer.Write(obj.PersistentTimestamp);
                        writer.Write(obj.PersistentUnknownGroupData);
                        ListBinaryTranslation<IPlacedGetter>.Instance.Write(
                            writer: writer,
                            items: obj.Persistent,
                            transl: WritePlaced);
                    }
                }
                if (obj.Temporary?.Count > 0
                    || navMeshes.Count > 0
                    || landscape != null)
                {
                    using (HeaderExport.Header(writer, RecordTypes.GRUP, ObjectType.Group))
                    {
                        FormKeyBinaryTranslation.Instance.Write(
                            writer,
                            obj);
                        writer.Write((int)GroupTypeEnum.CellTemporaryChildren);
                        writer.Write(obj.TemporaryTimestamp);
                        writer.Write(obj.TemporaryUnknownGroupData);
                        landscape?.WriteToBinary(writer);
                        foreach (var navMesh in navMeshes)
                        {
                            navMesh.WriteToBinary(writer);
                        }
                        ListBinaryTranslation<IPlacedGetter>.Instance.Write(
                            writer: writer,
                            items: obj.Temporary,
                            transl: WritePlaced);
                    }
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
    private FormKey? _inPreVisFileOf;

    public partial IFormLinkNullableGetter<ICellGetter> GetInPreVisFileOfCustom() => new FormLinkNullable<ICellGetter>(_inPreVisFileOf);

    private bool GetInPreVisFileOfIsSetCustom() => _inPreVisFileOf != null;

    partial void InPreVisFileOfCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _inPreVisFileOf = CellBinaryCreateTranslation.InPreVisFileOf(stream.ReadSubrecord(RecordTypes.RVIS).Content, FormKey);
    }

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

    public IReadOnlyList<INavigationMeshGetter> NavigationMeshes { get; private set; } = [];

    public int UnknownGroupData => _grupData.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_grupData.Value.Slice(20)) : default;

    private int? _landscapeLocation;
    public ILandscapeGetter? Landscape => _landscapeLocation.HasValue ? LandscapeBinaryOverlay.LandscapeFactory(new OverlayStream(_grupData!.Value.Slice(_landscapeLocation!.Value), _package), _package) : default;

    public int Timestamp => _grupData != null ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.Group(_grupData.Value).LastModifiedData) : 0;

    private int? _persistentLocation;
    public int PersistentTimestamp => _persistentLocation.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.Group(_grupData!.Value.Slice(_persistentLocation.Value)).LastModifiedData) : 0;
    public IReadOnlyList<IPlacedGetter> Persistent { get; private set; } = [];

    private int? _temporaryLocation;
    public int TemporaryTimestamp => _temporaryLocation.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_package.MetaData.Constants.Group(_grupData!.Value.Slice(_temporaryLocation.Value)).LastModifiedData) : 0;
    public IReadOnlyList<IPlacedGetter> Temporary { get; private set; } = [];

    public int PersistentUnknownGroupData => _persistentLocation.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_grupData!.Value.Slice(_persistentLocation.Value + 20)) : 0;

    public int TemporaryUnknownGroupData => _temporaryLocation.HasValue ? BinaryPrimitives.ReadInt32LittleEndian(_grupData!.Value.Slice(_temporaryLocation.Value + 20)) : 0;

    public IReadOnlyList<uint>? CombinedMeshes { get; private set; }

    public IReadOnlyList<ICellCombinedMeshReferenceGetter>? CombinedMeshReferences { get; private set; }

    public partial ParseResult CombinedMeshLogicCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        stream.ReadSubrecordHeader(RecordTypes.XCRI);
        var meshCount = stream.ReadUInt32();
        var referencesCount = stream.ReadUInt32();
        if (referencesCount % 2 != 0)
        {
            throw new MalformedDataException($"{RecordTypes.XCRI} reference count must be even");
        }
        referencesCount /= 2;
        CombinedMeshes = BinaryOverlayList.FactoryByCount(
            stream.ReadMemory(checked((int)(4 * meshCount))),
            _package,
            itemLength: 4,
            count: meshCount,
            (s, p) => BinaryPrimitives.ReadUInt32LittleEndian(s));
        CombinedMeshReferences = BinaryOverlayList.FactoryByCount(
            stream.ReadMemory(checked((int)(8 * referencesCount))),
            _package,
            itemLength: 8,
            count: referencesCount,
            (s, p) => CellCombinedMeshReferenceBinaryOverlay.CellCombinedMeshReferenceFactory(s, p));
        return (int)Cell_FieldIndex.CombinedMeshReferences;
    }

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
        this._grupData = CellChildrenGroups.Read(stream, (int)GroupTypeEnum.CellChildren);
        stream = new OverlayStream(this._grupData.Value, stream.MetaData);
        finalPos = stream.Length;
        stream.Position += groupMeta.HeaderLength;
        while (!stream.Complete)
        {
            var subGroupLocation = stream.Position;
            var subGroupMeta = stream.ReadGroupHeader();
            if (!subGroupMeta.IsGroup)
            {
                throw new ArgumentException();
            }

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
                        this._temporaryLocation = checked((int)subGroupLocation);
                        List<int> ret = new List<int>();
                        var subStartPos = stream.Position;
                        var endPos = stream.Position + subGroupMeta.ContentLength;
                        var contentSpan = stream.GetMemory(checked((int)subGroupMeta.ContentLength));
                        // Navmeshes can sit anywhere among the temporaries: each one is read, as the full read does
                        var navLocs = new List<int>();
                        while (stream.Position < endPos)
                        {
                            var majorMeta = stream.GetMajorRecordHeader();
                            var recType = majorMeta.RecordType;
                            if (TypicalPlacedTypes.TriggeringRecordTypes.Contains(recType))
                            {
                                ret.Add(checked((int)(stream.Position - subStartPos)));
                                stream.Position += (int)majorMeta.TotalLength;
                            }
                            else
                            {
                                switch (recType.TypeInt)
                                {
                                    case RecordTypeInts.NAVM:
                                        navLocs.Add(checked((int)(stream.Position - subStartPos)));
                                        stream.Position += (int)majorMeta.TotalLength;
                                        break;
                                    case RecordTypeInts.LAND:
                                        _landscapeLocation = checked((int)stream.Position);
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
    }
}

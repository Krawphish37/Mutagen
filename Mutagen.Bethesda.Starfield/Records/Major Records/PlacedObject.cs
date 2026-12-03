using Mutagen.Bethesda.Translations.Binary;
using Noggog;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;

namespace Mutagen.Bethesda.Starfield;

public partial class PlacedObject
{
    /// <summary>
    /// XACT. A set of flags, as xEdit reads it: every reference in Starfield.esm and the official plugins that has XACT
    /// stores 0xD (Use Default, Open, Open by Default). It was an ordinal enum (0-3), which left 0xD without a name.
    /// </summary>
    [Flags]
    public enum ActionFlag
    {
        UseDefault = 0x01,
        Activate = 0x02,
        Open = 0x04,
        OpenByDefault = 0x08,
    }

    /// <summary>
    /// XFLG Extra Flags. Bit 6 is the only bit set in the data: the game sets or clears it from the workshop power
    /// keywords (xEdit: Unknown 6).
    /// </summary>
    [Flags]
    public enum ExtraFlag : uint
    {
        Powered = 0x40,
    }

    [Flags]
    public enum DefaultMajorFlag : uint
    {
        GroundPiece = 0x0000_0010,
        LodRespectsEnableState = 0x0000_0100,
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        IsFullLod = 0x0001_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        FilterCollisionGeometry = 0x0400_0000,
        BoundingBoxCollisionGeometry = 0x0800_0000,
        ReflectedByAutoWater = 0x1000_0000,
        Ground = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }

    /// <summary>
    /// Used when Placed Object refers to:
    /// [Activator, Static, StaticCollection, Tree]
    /// </summary>
    [Flags]
    public enum StaticMajorFlag : uint
    {
        GroundPiece = 0x0000_0010,
        LodRespectsEnableState = 0x0000_0100,
        HiddenFromLocalMap = 0x0000_0200,
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        VisibleWhenDistant = 0x0000_8000,
        IsFullLod = 0x0001_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        FilterCollisionGeometry = 0x0400_0000,
        BoundingBoxCollisionGeometry = 0x0800_0000,
        ReflectedByAutoWater = 0x1000_0000,
        DontHavokSettle = 0x2000_0000,
        NoRespawn = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }

    /// <summary>
    /// Used when Placed Object refers to:
    /// [Container, Terminal]
    /// </summary>
    [Flags]
    public enum ContainerMajorFlag : uint
    {
        GroundPiece = 0x0000_0010,
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        IsFullLod = 0x0001_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        NoAiAcquire = 0x0200_0000,
        FilterCollisionGeometry = 0x0400_0000,
        BoundingBoxCollisionGeometry = 0x0800_0000,
        DontHavokSettle = 0x2000_0000,
        Ground = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }

    /// <summary>
    /// Used when Placed Object refers to: [Door]
    /// </summary>
    [Flags]
    public enum DoorMajorFlag : uint
    {
        MinimalUseDoor = 0x0000_0004,
        HiddenFromLocalMap = 0x0000_0040,
        Inaccessible = 0x0000_0100,
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        IsFullLod = 0x0001_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        FilterCollisionGeometry = 0x0400_0000,
        BoundingBoxCollisionGeometry = 0x0800_0000,
        DontHavokSettle = 0x2000_0000,
        NoRespawn = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }

    /// <summary>
    /// Used when Placed Object refers to: [Light]
    /// </summary>
    [Flags]
    public enum LightMajorFlag : uint
    {
        DoesNotLightWater = 0x0000_0100,
        CastsShadows = 0x0000_0200,
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        NeverFades = 0x0001_0000,
        DoesNotLightLandscape = 0x0002_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        NoAiAcquire = 0x0200_0000,
        ReflectedByAutoWater = 0x1000_0000,
        DontHavokSettle = 0x2000_0000,
        NoRespawn = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }

    /// <summary>
    /// Used when Placed Object refers to: [MoveableStatic]
    /// </summary>
    [Flags]
    public enum MoveableStaticMajorFlag : uint
    {
        GroundPiece = 0x0000_0010,
        MotionBlur = 0x0000_0200,
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        IsFullLod = 0x0001_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        FilterCollisionGeometry = 0x0400_0000,
        BoundingBoxCollisionGeometry = 0x0800_0000,
        ReflectedByAutoWater = 0x1000_0000,
        DontHavokSettle = 0x2000_0000,
        NoRespawn = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }

    /// <summary>
    /// Used when Placed Object refers to: [AddonNode]
    /// </summary>
    [Flags]
    public enum AddonNodeMajorFlag : uint
    {
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        IsFullLod = 0x0001_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        ReflectedByAutoWater = 0x1000_0000,
        DontHavokSettle = 0x2000_0000,
        NoRespawn = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }

    /// <summary>
    /// Used when Placed Object refers to:
    /// [Ingestible, Book, Scroll, Ammunition, Armor, Ingredient, Key, MiscItem, Furniture, Weapon]
    /// </summary>
    [Flags]
    public enum ItemMajorFlag : uint
    {
        GroundPiece = 0x0000_0010,
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        IsFullLod = 0x0001_0000,
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        NoAiAcquire = 0x0200_0000,
        ReflectedByAutoWater = 0x1000_0000,
        DontHavokSettle = 0x2000_0000,
        NoRespawn = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }
}

partial class PlacedObjectBinaryWriteTranslation
{
    public static partial void WriteBinaryTraversalsCustom(
        MutagenWriter writer,
        IPlacedObjectGetter item)
    {
        TraversalReferenceBinaryWriteTranslation.TraversalsListWriterHelper(writer, item.Traversals, item.NumTraversalFluffBytes);
    }
}

partial class PlacedObjectBinaryCreateTranslation
{
    public static partial void FillBinaryTraversalsCustom(
        MutagenFrame frame,
        IPlacedObjectInternal item,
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
}

partial class PlacedObjectBinaryOverlay
{
    public IReadOnlyList<ITraversalReferenceGetter>? Traversals { get; private set; }
    public uint NumTraversalFluffBytes { get; private set; }

    partial void TraversalsCustomParse(
        OverlayStream stream,
        int finalPos,
        int offset,
        RecordType type,
        PreviousParse lastParsed)
    {
        Traversals = TraversalReferenceBinaryOverlay.Factory(stream, _package, finalPos, offset, lastParsed, out var fluffBytes);
        NumTraversalFluffBytes = fluffBytes;
    }
}

partial class PlacedObjectBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryPlacementParseCustom(
        MutagenFrame frame,
        IPlacedObjectInternal item,
        PreviousParse lastParsed)
    {
        var dataAt = ValuePositionRecorder.Here(frame);
        frame.ReadSubrecordHeader();
        var at = ValuePositionRecorder.Here(frame);
        item.Position = P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(frame);
        ValuePositionRecorder.Value(frame, nameof(item.Position), at);
        at = ValuePositionRecorder.Here(frame);
        item.Rotation = P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(frame);
        ValuePositionRecorder.Value(frame, nameof(item.Rotation), at);
        item.HasPlacementData = true;
        // Given by the DATA subrecord being there
        if (dataAt >= 0) ValuePositionRecorder.At(nameof(item.HasPlacementData), dataAt, 0);
        return (int)PlacedObject_FieldIndex.HasPlacementData;
    }
}

partial class PlacedObjectBinaryWriteTranslation
{
    public static partial void WriteBinaryPlacementParseCustom(
        MutagenWriter writer,
        IPlacedObjectGetter item)
    {
        if (item.IsDeleted
            && !item.HasPlacementData
            && item.Position == default
            && item.Rotation == default)
        {
            return;
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.DATA))
        {
            P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, item.Position);
            P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, item.Rotation);
        }
    }
}

partial class PlacedObjectBinaryOverlay
{
    private int? _placementLocation;

    public bool HasPlacementData => _placementLocation.HasValue;

    private ReadOnlyMemorySlice<byte> PlacementContent => HeaderTranslation.ExtractSubrecordMemory(
        _recordData,
        _placementLocation!.Value,
        _package.MetaData.Constants);

    public P3Float Position => _placementLocation.HasValue
        ? P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Read(PlacementContent)
        : default;

    public P3Float Rotation => _placementLocation.HasValue
        ? P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Read(PlacementContent.Slice(12))
        : default;

    public partial ParseResult PlacementParseCustomParse(
        OverlayStream stream,
        int offset,
        PreviousParse lastParsed)
    {
        _placementLocation = stream.Position - offset;
        return (int)PlacedObject_FieldIndex.HasPlacementData;
    }
}

public partial class PlacedObjectVolumeData
{
    // The Creation Kit's check boxes
    [Flags]
    public enum Flag : uint
    {
        ReflectionProbe = 0x01,
        Visibility = 0x02,
        DiffuseProbeGrid = 0x04,
        VisibilityBlending = 0x08,
        DisableAtmosphereAtNearDepths = 0x10,
        Exterior = 0x20,
        EnableCascades = 0x40,
        ExteriorReflectionProbeGridAdjustment = 0x80,
    }
}

public partial class PlacedObjectShipArrival
{
    public enum LocationType
    {
        EditorLocation = 0,
        TargetAbove = 1,
        TargetBelow = 2,
        TargetBehind = 3,
        TargetFront = 4,
        TargetLeft = 5,
        TargetRight = 6,
    }
}

using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;

namespace Mutagen.Bethesda.Starfield;

public partial class PlacedObject
{
    [Flags]
    public enum ActionFlag
    {
        UseDefault = 0x01,
        Activate = 0x02,
        Open = 0x04,
        OpenByDefault = 0x08,
    }

    [Flags]
    public enum DefaultMajorFlag : uint
    {
        GroundPiece = 0x0000_0010,
        LodRespectsEnableState = 0x0000_0100,
        Persistent = 0x0000_0400,
        InitiallyDisabled = 0x0000_0800,
        IsFullLod = 0x0001_0000,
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
        NoAiAcquire = 0x0200_0000,
        ReflectedByAutoWater = 0x1000_0000,
        DontHavokSettle = 0x2000_0000,
        NoRespawn = 0x4000_0000,
        MultiBound = 0x8000_0000,
    }
}

partial class PlacedObjectBinaryWriteTranslation
{
    /// <summary>
    /// A lock with a level is locked: without the bit the game takes it for one that is open, whatever its level. All 3,197 installed
    /// ones have it (02C868:Starfield.esm); of the 654 without a level 18 do. Those of a terminal's menu have a level and never the bit
    /// </summary>
    internal static ILockDataGetter? LockToWrite(IPlacedObjectGetter item)
    {
        if (item.Lock is not { } locked
            || locked.Level == LockLevel.None
            || locked.Flags.HasFlag(LockData.Flag.Locked))
        {
            return item.Lock;
        }
        var ret = locked.DeepCopy();
        ret.Flags |= LockData.Flag.Locked;
        return ret;
    }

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

partial class PlacedObjectXCZRXCZABinaryCreateTranslation
{
    public static partial void FillBinaryXCZACustom(MutagenFrame frame, IPlacedObjectXCZRXCZA item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.XCZA));
        item.XCZA = frame.ReadSubrecord().Content.ToArray();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class PlacedObjectXCZRXCZABinaryWriteTranslation
{
    /// <summary>
    /// The 4 bytes behind the reference and the cell of a water current: all installed ones have them, all 0. Fallout 4's code
    /// steps over whatever stands there, so without them the object would lose its DATA
    /// </summary>
    public static partial void WriteBinaryXCZACustom(MutagenWriter writer, IPlacedObjectXCZRXCZAGetter item)
    {
        var bytes = item.XCZA;
        using (HeaderExport.Subrecord(writer, RecordTypes.XCZA))
        {
            if (bytes == null)
            {
                writer.WriteZeros(4);
            }
            else
            {
                writer.Write(bytes.Value);
            }
        }
    }
}

partial class PlacedObjectCurrentZoneCellBinaryCreateTranslation
{
    public static partial void FillBinaryXCZACustom(MutagenFrame frame, IPlacedObjectCurrentZoneCell item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.XCZA));
        item.XCZA = frame.ReadSubrecord().Content.ToArray();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class PlacedObjectCurrentZoneCellBinaryWriteTranslation
{
    /// <summary>
    /// The 4 bytes behind the reference and the cell of a water current: all installed ones have them, all 0. Fallout 4's code
    /// steps over whatever stands there, so without them the object would lose its DATA
    /// </summary>
    public static partial void WriteBinaryXCZACustom(MutagenWriter writer, IPlacedObjectCurrentZoneCellGetter item)
    {
        var bytes = item.XCZA;
        if (bytes == null && item.CurrentZoneCell.FormKeyNullable == null) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.XCZA))
        {
            if (bytes == null)
            {
                writer.WriteZeros(4);
            }
            else
            {
                writer.Write(bytes.Value);
            }
        }
    }
}

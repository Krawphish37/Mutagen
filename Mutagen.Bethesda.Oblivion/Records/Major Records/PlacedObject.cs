using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Noggog;
using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Oblivion;

public partial class PlacedObject
{
    [Flags]
    public enum ActionFlag
    {
        UseDefault = 0x001,
        Activate = 0x002,
        Open = 0x004,
        OpenByDefault = 0x008
    }
}

partial class PlacedObjectBinaryCreateTranslation
{
    internal static MemorySlice<byte> ParseFullFluff(MutagenFrame frame)
    {
        frame.ReadSubrecordHeader(RecordTypes.FULL);
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "FULLFluff");
        var ret = frame.ReadRemainingBytes();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        return ret;
    }

    public static partial void FillBinaryFULLFluffCustom(MutagenFrame frame, IPlacedObjectInternal item, PreviousParse lastParsed) =>
        item.FULLFluff = ParseFullFluff(frame);

    public static partial void FillBinaryOpenByDefaultCustom(MutagenFrame frame, IPlacedObjectInternal item, PreviousParse lastParsed)
    {
        item.OpenByDefault = true;
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
    }

    public static partial void FillBinarySpeedTreeSeedCustom(MutagenFrame frame, IPlacedObjectInternal item, PreviousParse lastParsed)
    {
        var length = frame.ReadSubrecordHeader(RecordTypes.XSED).ContentLength;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "SpeedTreeSeed");
        item.SpeedTreeSeed = ParseSpeedTreeSeed(frame.ReadMemory(length));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    // 573 of the 129,582 XSED are the older form, one number of 4 bytes: 532 of them are a seed of the object's own tree. As a byte 022F1E:Oblivion.esm
    // showed 131 for 984707
    public static uint ParseSpeedTreeSeed(ReadOnlyMemorySlice<byte> content)
    {
        return content.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(content) : content[0];
    }
}

partial class PlacedObjectBinaryWriteTranslation
{
    // Behind XPCI stands a FULL of its own, on all 24 objects that have one (00092C:Oblivion.esm)
    internal static void WriteFullFluff(MutagenWriter writer, ReadOnlyMemorySlice<byte>? full, bool hasCell)
    {
        if (full == null && !hasCell) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.FULL))
        {
            if (full is { } name) writer.Write(name);
            else writer.Write((byte)0);
        }
    }

    public static partial void WriteBinaryFULLFluffCustom(MutagenWriter writer, IPlacedObjectGetter item) =>
        WriteFullFluff(writer, item.FULLFluff, item.XPCIFluff.FormKeyNullable != null);

    public static partial void WriteBinarySpeedTreeSeedCustom(MutagenWriter writer, IPlacedObjectGetter item)
    {
        if (item.SpeedTreeSeed is not { } seed) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.XSED))
        {
            // What fits into a byte is a place in the tree's list, anything above it a seed itself
            if (seed <= byte.MaxValue) writer.Write((byte)seed);
            else writer.Write(seed);
        }
    }

    public static partial void WriteBinaryOpenByDefaultCustom(MutagenWriter writer, IPlacedObjectGetter item)
    {
        if (item.OpenByDefault)
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.ONAM))
            {
            }
        }
    }
}

partial class PlacedObjectBinaryOverlay
{
    private int? _SpeedTreeSeedLocation;
    partial void SpeedTreeSeedCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _SpeedTreeSeedLocation = stream.Position - offset;
    }
    public partial uint? GetSpeedTreeSeedCustom() => _SpeedTreeSeedLocation is { } loc
        ? PlacedObjectBinaryCreateTranslation.ParseSpeedTreeSeed(_package.MetaData.Constants.Subrecord(_recordData.Slice(loc)).Content)
        : null;

    private int? _OpenByDefaultLocation;
    public partial bool GetOpenByDefaultCustom() => _OpenByDefaultLocation.HasValue;
    partial void OpenByDefaultCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _OpenByDefaultLocation = (ushort)(stream.Position - offset);
    }
}
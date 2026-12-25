using System.Buffers.Binary;
using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Fallout3;

public partial class Furniture
{
    [Flags]
    public enum MajorFlag
    {
        QuestItem = 0x0000_0400,
        RandomAnimStart = 0x0001_0000,
        ChildCanUse = 0x2000_0000,
    }

    /// <summary>
    /// The bits from 0x01 up are the numbered markers of the furniture's model, the places to use it from
    /// </summary>
    [Flags]
    public enum MarkerFlag : uint
    {
        /// <summary>There to sit on: chairs, benches, stools</summary>
        IsSitFurniture = 0x4000_0000,
        /// <summary>There to lie on: beds, cots, mattresses</summary>
        IsSleepFurniture = 0x8000_0000,
    }
}

/// <summary>
/// MNAM is 4 bytes in every installed plugin. One of another length gives its first 4 as the value, and stays an unread subrecord
/// besides: it goes back into its plugin as it is, unless a program changes the value
/// </summary>
internal static class FurnitureMarkerFlags
{
    internal const int Length = 4;

    internal static Furniture.MarkerFlag Read(ReadOnlySpan<byte> content)
    {
        Span<byte> bytes = stackalloc byte[Length];
        bytes.Clear();
        content.Slice(0, Math.Min(Length, content.Length)).CopyTo(bytes);
        return (Furniture.MarkerFlag)BinaryPrimitives.ReadUInt32LittleEndian(bytes);
    }

    internal static bool ArePutBack(MutagenWriter writer, Furniture.MarkerFlag flags) =>
        writer.MetaData.UnknownSubrecordsPutBack is { } putBack
        && RecordSpanExtensions.TryFindSubrecord(putBack, writer.MetaData.Constants, RecordTypes.MNAM) is { } kept
        && kept.ContentLength != Length
        && Read(kept.Content) == flags;
}

partial class FurnitureBinaryCreateTranslation
{
    public static partial void FillBinaryMarkerFlagsCustom(MutagenFrame frame, IFurnitureInternal item, PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var data = frame.GetSubrecord();
        item.MarkerFlags = FurnitureMarkerFlags.Read(data.Content);
        if (data.ContentLength != FurnitureMarkerFlags.Length && MajorRecordUnknownSubrecords.KeepRepeat(item, frame)) return;
        if (at >= 0 && data.ContentLength == FurnitureMarkerFlags.Length)
        {
            ValuePositionRecorder.At(nameof(item.MarkerFlags), at + data.HeaderLength, FurnitureMarkerFlags.Length);
        }
        frame.Position += data.TotalLength;
    }
}

partial class FurnitureBinaryWriteTranslation
{
    public static partial void WriteBinaryMarkerFlagsCustom(MutagenWriter writer, IFurnitureGetter item)
    {
        var flags = item.MarkerFlags;
        if (FurnitureMarkerFlags.ArePutBack(writer, flags)) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.MNAM))
        {
            writer.Write((uint)flags);
        }
    }
}

partial class FurnitureBinaryOverlay
{
    private int? _markerFlagsLocation;

    partial void MarkerFlagsCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _markerFlagsLocation = stream.Position - offset;
        if (stream.GetSubrecordHeader().ContentLength != FurnitureMarkerFlags.Length)
        {
            KeepUnknownSubrecord(stream, offset);
        }
    }

    public partial Furniture.MarkerFlag GetMarkerFlagsCustom() => _markerFlagsLocation is { } location
        ? FurnitureMarkerFlags.Read(HeaderTranslation.ExtractSubrecordMemory(_recordData, location, _package.MetaData.Constants))
        : default;
}

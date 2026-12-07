using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class WaterCurrent
{
    /// <summary>XWCU is rows of 16 bytes, and XWCN counts them</summary>
    public const int RowLength = 16;

    /// <summary>Where an entry's type sits: the last four bytes of its third row</summary>
    public const int TypeOffset = 44;

    /// <summary>The highest type the game's loader has a size for</summary>
    public const uint MaxType = 3;

    /// <summary>
    /// The rows an entry of a type takes, as the cell loader steps (its table: three rows for types 0 and 1, four for 2
    /// and 3)
    /// </summary>
    public static int Rows(uint type) => type >= 2 ? 4 : 3;
}

partial class WaterCurrentBinaryCreateTranslation
{
    /// <summary>
    /// Reads XWCN (the number of rows) and XWCU (the entries), from whichever of the two the reader is at; the reader
    /// is left after them
    /// </summary>
    internal static ExtendedList<WaterCurrent> ReadList(MutagenFrame frame, string name)
    {
        // The step's frame ends with the subrecord it was entered at; the other one follows it
        var reader = new MutagenFrame(frame.Reader);
        var ret = new ExtendedList<WaterCurrent>();
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(reader, name);
        if (reader.TryGetSubrecordHeader(RecordTypes.XWCN, out var count))
        {
            reader.Position += count.TotalLength;
            if (ValuePositionRecorder.On) ValuePositionRecorder.Count(reader, reader.PositionWithOffset - count.TotalLength);
        }
        if (!reader.Complete && reader.TryGetSubrecordHeader(RecordTypes.XWCU, out var entries))
        {
            reader.Position += entries.HeaderLength;
            var end = reader.Position + entries.ContentLength;
            const int shortest = 3 * WaterCurrent.RowLength;
            while (end - reader.Position >= shortest)
            {
                var type = BinaryPrimitives.ReadUInt32LittleEndian(reader.GetSpan(shortest).Slice(WaterCurrent.TypeOffset));
                var length = Math.Min(WaterCurrent.Rows(type) * WaterCurrent.RowLength, checked((int)(end - reader.Position)));
                if (ValuePositionRecorder.On) ValuePositionRecorder.Item(reader, ret.Count);
                ret.Add(WaterCurrent.CreateFromBinary(reader.SpawnWithLength(length)));
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
            }
            reader.Position = end;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
        return ret;
    }
}

partial class WaterCurrentBinaryWriteTranslation
{
    /// <summary>Writes XWCN and XWCU; nothing for an empty list</summary>
    internal static void WriteList(MutagenWriter writer, IReadOnlyList<IWaterCurrentGetter> list)
    {
        if (list.Count == 0) return;
        var rows = 0;
        foreach (var entry in list)
        {
            if ((uint)entry.Type > WaterCurrent.MaxType)
            {
                throw new ArgumentException($"A water current's Type is {(uint)entry.Type}: the game's loader knows 0 to {WaterCurrent.MaxType}, and reads on past the subrecord at any other");
            }
            rows += WaterCurrent.Rows((uint)entry.Type);
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.XWCN))
        {
            writer.Write(rows);
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.XWCU))
        {
            foreach (var entry in list)
            {
                P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, entry.LinearVelocity);
                WriteFour(writer, entry.Unknown1);
                P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, entry.RotationalVelocity);
                WriteFour(writer, entry.Unknown2);
                P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, entry.Shape1);
                writer.Write((uint)entry.Type);
                // The fourth row by the type, as the game steps: not by whether the entry was read with one
                if (WaterCurrent.Rows((uint)entry.Type) < 4) continue;
                P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, entry.Shape2);
                writer.Write(entry.Shape2W);
            }
        }
    }

    private static void WriteFour(MutagenWriter writer, ReadOnlyMemorySlice<byte> bytes)
    {
        Span<byte> four = stackalloc byte[4];
        bytes.Span.Slice(0, Math.Min(4, bytes.Length)).CopyTo(four);
        writer.Write(four);
    }
}

partial class WaterCurrentBinaryOverlay
{
    /// <summary>The entries of XWCN and XWCU, from whichever of the two the stream is at; the stream is left after them</summary>
    internal static IReadOnlyList<IWaterCurrentGetter> ReadList(OverlayStream stream, BinaryOverlayFactoryPackage package)
    {
        var constants = package.MetaData.Constants;
        var ret = new List<IWaterCurrentGetter>();
        if (stream.Remaining >= constants.SubConstants.HeaderLength)
        {
            var count = constants.Subrecord(stream.RemainingMemory);
            if (count.RecordType == RecordTypes.XWCN) stream.Position += count.TotalLength;
        }
        if (stream.Remaining < constants.SubConstants.HeaderLength) return ret;
        var entries = constants.Subrecord(stream.RemainingMemory);
        if (entries.RecordType != RecordTypes.XWCU) return ret;
        var mem = stream.RemainingMemory.Slice(entries.HeaderLength, entries.ContentLength);
        const int shortest = 3 * WaterCurrent.RowLength;
        var at = 0;
        while (mem.Length - at >= shortest)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(mem.Span.Slice(at + WaterCurrent.TypeOffset));
            var length = Math.Min(WaterCurrent.Rows(type) * WaterCurrent.RowLength, mem.Length - at);
            ret.Add(WaterCurrentFactory(mem.Slice(at, length), package));
            at += length;
        }
        stream.Position += entries.TotalLength;
        return ret;
    }
}

partial class CellBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryWaterCurrentsParseCustom(MutagenFrame frame, ICellInternal item, PreviousParse lastParsed)
    {
        item.WaterCurrents.SetTo(WaterCurrentBinaryCreateTranslation.ReadList(frame, nameof(item.WaterCurrents)));
        return (int)Cell_FieldIndex.WaterCurrents;
    }
}

partial class CellBinaryWriteTranslation
{
    public static partial void WriteBinaryWaterCurrentsParseCustom(MutagenWriter writer, ICellGetter item)
    {
        WaterCurrentBinaryWriteTranslation.WriteList(writer, item.WaterCurrents);
    }
}

partial class CellBinaryOverlay
{
    public IReadOnlyList<IWaterCurrentGetter> WaterCurrents { get; private set; } = [];

    public partial ParseResult WaterCurrentsParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        WaterCurrents = WaterCurrentBinaryOverlay.ReadList(stream, _package);
        return (int)Cell_FieldIndex.WaterCurrents;
    }
}

partial class PlacedObjectBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryWaterCurrentsParseCustom(MutagenFrame frame, IPlacedObjectInternal item, PreviousParse lastParsed)
    {
        item.WaterCurrents.SetTo(WaterCurrentBinaryCreateTranslation.ReadList(frame, nameof(item.WaterCurrents)));
        return (int)PlacedObject_FieldIndex.WaterCurrents;
    }
}

partial class PlacedObjectBinaryWriteTranslation
{
    public static partial void WriteBinaryWaterCurrentsParseCustom(MutagenWriter writer, IPlacedObjectGetter item)
    {
        WaterCurrentBinaryWriteTranslation.WriteList(writer, item.WaterCurrents);
    }
}

partial class PlacedObjectBinaryOverlay
{
    public IReadOnlyList<IWaterCurrentGetter> WaterCurrents { get; private set; } = [];

    public partial ParseResult WaterCurrentsParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        WaterCurrents = WaterCurrentBinaryOverlay.ReadList(stream, _package);
        return (int)PlacedObject_FieldIndex.WaterCurrents;
    }
}

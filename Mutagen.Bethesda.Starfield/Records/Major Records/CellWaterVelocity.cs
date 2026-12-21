using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class CellWaterVelocity
{
    /// <summary>XWCU is rows of 16 bytes, and XWCN counts them</summary>
    public const int RowLength = 16;

    /// <summary>Where an entry's Unknown4 sits: the last four bytes of its third row</summary>
    public const int Unknown4Offset = 44;

    /// <summary>
    /// The rows an entry takes by its Unknown4. In the files, 1 comes with three rows (48 bytes, XWCN 3) and 3 with four
    /// (64 bytes, XWCN 4); that 0 takes three and 2 four is a lead (field-leads.md)
    /// </summary>
    public static int Rows(uint unknown4) => unknown4 >= 2 ? 4 : 3;

    /// <summary>
    /// The length of each entry of an XWCU, whose XWCN gave <paramref name="rows"/>. Throws, as official does for a
    /// subrecord it can't read, on any layout no file holds: an entry cut short, bytes left over, or rows that don't
    /// add up to XWCN.
    /// </summary>
    internal static List<int> EntryLengths(ReadOnlySpan<byte> content, uint rows)
    {
        var ret = new List<int>();
        long seen = 0;
        var at = 0;
        while (at < content.Length)
        {
            if (content.Length - at < 3 * RowLength)
            {
                throw new MalformedDataException($"XWCU: {content.Length - at} bytes left at {at}, less than an entry's three rows");
            }
            var entryRows = Rows(BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(at + Unknown4Offset)));
            var length = entryRows * RowLength;
            if (content.Length - at < length)
            {
                throw new MalformedDataException($"XWCU: an entry of {entryRows} rows at {at}, but only {content.Length - at} bytes left");
            }
            ret.Add(length);
            seen += entryRows;
            at += length;
        }
        if (seen != rows)
        {
            throw new MalformedDataException($"XWCN says {rows} rows, XWCU holds {seen}");
        }
        return ret;
    }

    /// <summary>The row count an XWCN holds; it is 4 bytes, else a throw</summary>
    internal static uint RowCount(ReadOnlySpan<byte> content)
    {
        if (content.Length != 4) throw new MalformedDataException($"XWCN of {content.Length} bytes; it is 4");
        return BinaryPrimitives.ReadUInt32LittleEndian(content);
    }
}

partial class CellWaterVelocityBinaryCreateTranslation
{
    /// <summary>
    /// Reads XWCN (the number of rows) and XWCU (the entries), from whichever of the two the reader is at; the reader
    /// is left after them. In every file XWCU follows XWCN directly.
    /// </summary>
    internal static ExtendedList<CellWaterVelocity> ReadList(MutagenFrame frame, string name)
    {
        frame = frame.SpawnAll();
        var ret = new ExtendedList<CellWaterVelocity>();
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, name);
        if (!frame.TryGetSubrecordHeader(RecordTypes.XWCN, out var count))
        {
            throw new MalformedDataException("XWCU without an XWCN before it");
        }
        var rows = CellWaterVelocity.RowCount(frame.GetSpan(count.TotalLength).Slice(count.HeaderLength));
        frame.Position += count.TotalLength;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Count(frame, frame.PositionWithOffset - count.TotalLength);
        if (frame.Complete || !frame.TryGetSubrecordHeader(RecordTypes.XWCU, out var entries))
        {
            throw new MalformedDataException("XWCN without an XWCU after it");
        }
        frame.Position += entries.HeaderLength;
        foreach (var length in CellWaterVelocity.EntryLengths(frame.GetSpan(entries.ContentLength), rows))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, ret.Count);
            ret.Add(CellWaterVelocity.CreateFromBinary(frame.SpawnWithLength(length)));
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        return ret;
    }
}

partial class CellWaterVelocityBinaryWriteTranslation
{
    /// <summary>Writes XWCN (the rows of all entries) and XWCU; nothing for an empty list</summary>
    internal static void WriteList(MutagenWriter writer, IReadOnlyList<ICellWaterVelocityGetter> list)
    {
        if (list.Count == 0) return;
        var rows = 0;
        foreach (var entry in list)
        {
            rows += CellWaterVelocity.Rows(entry.Unknown4);
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.XWCN))
        {
            writer.Write(rows);
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.XWCU))
        {
            foreach (var entry in list)
            {
                P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, entry.Offset);
                writer.Write(entry.Unknown);
                P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, entry.Angle);
                writer.Write(entry.Unknown2);
                P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, entry.Unknown3);
                writer.Write(entry.Unknown4);
                // The fourth row goes by Unknown4, so XWCN stays the count of the rows written
                if (CellWaterVelocity.Rows(entry.Unknown4) < 4) continue;
                P3FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, entry.Unknown5);
                writer.Write(entry.Unknown6);
            }
        }
    }
}

partial class CellWaterVelocityBinaryOverlay
{
    /// <summary>The entries of XWCN and XWCU, from whichever of the two the stream is at; the stream is left after them</summary>
    internal static IReadOnlyList<ICellWaterVelocityGetter> ReadList(OverlayStream stream, BinaryOverlayFactoryPackage package)
    {
        var constants = package.MetaData.Constants;
        var ret = new List<ICellWaterVelocityGetter>();
        if (stream.Remaining < constants.SubConstants.HeaderLength) throw new MalformedDataException("XWCU without an XWCN before it");
        var count = constants.Subrecord(stream.RemainingMemory);
        if (count.RecordType != RecordTypes.XWCN) throw new MalformedDataException("XWCU without an XWCN before it");
        var rows = CellWaterVelocity.RowCount(count.Content.Span);
        stream.Position += count.TotalLength;
        if (stream.Remaining < constants.SubConstants.HeaderLength) throw new MalformedDataException("XWCN without an XWCU after it");
        var entries = constants.Subrecord(stream.RemainingMemory);
        if (entries.RecordType != RecordTypes.XWCU) throw new MalformedDataException("XWCN without an XWCU after it");
        var mem = stream.RemainingMemory.Slice(entries.HeaderLength, entries.ContentLength);
        var at = 0;
        foreach (var length in CellWaterVelocity.EntryLengths(mem.Span, rows))
        {
            ret.Add(CellWaterVelocityFactory(mem.Slice(at, length), package));
            at += length;
        }
        stream.Position += entries.TotalLength;
        return ret;
    }
}

partial class CellBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryWaterVelocitiesParseCustom(MutagenFrame frame, ICellInternal item, PreviousParse lastParsed)
    {
        item.WaterVelocities.SetTo(CellWaterVelocityBinaryCreateTranslation.ReadList(frame, nameof(item.WaterVelocities)));
        return (int)Cell_FieldIndex.WaterVelocities;
    }
}

partial class CellBinaryWriteTranslation
{
    public static partial void WriteBinaryWaterVelocitiesParseCustom(MutagenWriter writer, ICellGetter item)
    {
        CellWaterVelocityBinaryWriteTranslation.WriteList(writer, item.WaterVelocities);
    }
}

partial class CellBinaryOverlay
{
    public IReadOnlyList<ICellWaterVelocityGetter> WaterVelocities { get; private set; } = [];

    public partial ParseResult WaterVelocitiesParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        WaterVelocities = CellWaterVelocityBinaryOverlay.ReadList(stream, _package);
        return (int)Cell_FieldIndex.WaterVelocities;
    }
}

partial class PlacedObjectBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryWaterVelocitiesParseCustom(MutagenFrame frame, IPlacedObjectInternal item, PreviousParse lastParsed)
    {
        item.WaterVelocities.SetTo(CellWaterVelocityBinaryCreateTranslation.ReadList(frame, nameof(item.WaterVelocities)));
        return (int)PlacedObject_FieldIndex.WaterVelocities;
    }
}

partial class PlacedObjectBinaryWriteTranslation
{
    public static partial void WriteBinaryWaterVelocitiesParseCustom(MutagenWriter writer, IPlacedObjectGetter item)
    {
        CellWaterVelocityBinaryWriteTranslation.WriteList(writer, item.WaterVelocities);
    }
}

partial class PlacedObjectBinaryOverlay
{
    public IReadOnlyList<ICellWaterVelocityGetter> WaterVelocities { get; private set; } = [];

    public partial ParseResult WaterVelocitiesParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        WaterVelocities = CellWaterVelocityBinaryOverlay.ReadList(stream, _package);
        return (int)PlacedObject_FieldIndex.WaterVelocities;
    }
}

using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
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

    /// <summary>Where an entry's Unknown4 (which sets its size) sits: the last four bytes of its third row</summary>
    public const int Unknown4Offset = 44;

    /// <summary>The highest Unknown4 the game's loader has a size for</summary>
    public const uint MaxUnknown4 = 3;

    /// <summary>
    /// The rows an entry takes by its Unknown4, as the cell loader steps (its table: three rows for types 0 and 1, four for 2
    /// and 3)
    /// </summary>
    public static int Rows(uint type) => type >= 2 ? 4 : 3;
}

partial class CellWaterVelocityBinaryCreateTranslation
{
    /// <summary>
    /// Reads XWCN (the number of rows) and XWCU (the entries), from whichever of the two the reader is at; the reader
    /// is left after them
    /// </summary>
    internal static ExtendedList<CellWaterVelocity> ReadList(MutagenFrame frame, string name)
    {
        // The step's frame ends with the subrecord it was entered at; the other one follows it
        var reader = new MutagenFrame(frame.Reader);
        var ret = new ExtendedList<CellWaterVelocity>();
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
            const int shortest = 3 * CellWaterVelocity.RowLength;
            while (end - reader.Position >= shortest)
            {
                var type = BinaryPrimitives.ReadUInt32LittleEndian(reader.GetSpan(shortest).Slice(CellWaterVelocity.Unknown4Offset));
                var length = Math.Min(CellWaterVelocity.Rows(type) * CellWaterVelocity.RowLength, checked((int)(end - reader.Position)));
                if (ValuePositionRecorder.On) ValuePositionRecorder.Item(reader, ret.Count);
                ret.Add(CellWaterVelocity.CreateFromBinary(reader.SpawnWithLength(length)));
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
            }
            reader.Position = end;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
        return ret;
    }
}

partial class CellWaterVelocityBinaryWriteTranslation
{
    /// <summary>Writes XWCN and XWCU; nothing for an empty list</summary>
    internal static void WriteList(MutagenWriter writer, IReadOnlyList<ICellWaterVelocityGetter> list)
    {
        if (list.Count == 0) return;
        var rows = 0;
        foreach (var entry in list)
        {
            if (entry.Unknown4 > CellWaterVelocity.MaxUnknown4)
            {
                throw new ArgumentException($"A water velocity's Unknown4 is {entry.Unknown4}: the game's loader knows 0 to {CellWaterVelocity.MaxUnknown4}, and reads on past the subrecord at any other");
            }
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
                // The fourth row by the type, as the game steps: not by whether the entry was read with one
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
        if (stream.Remaining >= constants.SubConstants.HeaderLength)
        {
            var count = constants.Subrecord(stream.RemainingMemory);
            if (count.RecordType == RecordTypes.XWCN) stream.Position += count.TotalLength;
        }
        if (stream.Remaining < constants.SubConstants.HeaderLength) return ret;
        var entries = constants.Subrecord(stream.RemainingMemory);
        if (entries.RecordType != RecordTypes.XWCU) return ret;
        var mem = stream.RemainingMemory.Slice(entries.HeaderLength, entries.ContentLength);
        const int shortest = 3 * CellWaterVelocity.RowLength;
        var at = 0;
        while (mem.Length - at >= shortest)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(mem.Span.Slice(at + CellWaterVelocity.Unknown4Offset));
            var length = Math.Min(CellWaterVelocity.Rows(type) * CellWaterVelocity.RowLength, mem.Length - at);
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

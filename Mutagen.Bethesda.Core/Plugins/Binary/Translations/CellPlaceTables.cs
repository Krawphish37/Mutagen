using System.Buffers.Binary;
using System.IO.Compression;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

/// <summary>
/// The tables a worldspace can hold about its exterior cells: OFST, the place of each in the file, counted from the
/// worldspace's record, and CLSZ, its size. Each is one UInt32 for every place of the grid from NAM0 to NAM9, row by row
/// from the lowest X and Y; 0 is a place without a cell. They describe the file they stand in, so they are filled anew
/// when a worldspace is written: New Vegas goes to the place that a master's table names without a look, and takes 0 for
/// a cell that the file doesn't have.
/// </summary>
internal static class CellPlaceTables
{
    private static readonly RecordType _places = new("OFST");
    private static readonly RecordType _sizes = new("CLSZ");
    private static readonly RecordType _min = new("NAM0");
    private static readonly RecordType _max = new("NAM9");

    /// <summary>
    /// What a cell of a block is written to, with the cell's place in the grid: an overlay makes the cell anew each time it is asked for
    /// </summary>
    public sealed class CellStream(P2Int? grid) : MemoryTributary
    {
        public P2Int? Grid { get; } = grid;
    }

    /// <summary>
    /// Fills the tables that a finished worldspace record holds. Without exterior cells they are all zeros, as long as
    /// they were. If there are some and the tables can't tell their places, the record is given without them (the game
    /// then looks through the groups): when a table's length isn't that of the grid, two cells have one place in it, or a
    /// cell has none or one outside it, or the record is compressed.
    /// </summary>
    /// <param name="world">The record alone</param>
    /// <param name="children">
    /// Its children group in the pieces it was written in: the group's header with all that stands before the blocks,
    /// then the blocks, each made of a header and its sub-blocks, each of these made of a header and its cells
    /// (<see cref="CellStream"/>)
    /// </param>
    /// <param name="constants">Constants of the game</param>
    /// <param name="unitsPerCell">What a cell measures in NAM0 and NAM9</param>
    /// <returns>The record to write in front of the children</returns>
    public static Stream Fill(
        Stream world,
        IReadOnlyList<Stream?> children,
        GameConstants constants,
        float unitsPerCell)
    {
        var record = new byte[checked((int)world.Length)];
        world.Position = 0;
        world.ReadExactly(record);
        var frame = constants.MajorRecord(record);
        var isCompressed = frame.IsCompressed;
        if (isCompressed)
        {
            record = frame.Decompress(out _).HeaderAndContentData.ToArray();
            frame = constants.MajorRecord(record);
        }

        var tables = new List<SubrecordPinFrame>();
        P2Double? min = null;
        P2Double? max = null;
        foreach (var subrecord in frame.EnumerateSubrecords())
        {
            if (subrecord.RecordType == _min)
            {
                min = Bound(subrecord, unitsPerCell);
            }
            else if (subrecord.RecordType == _max)
            {
                max = Bound(subrecord, unitsPerCell);
            }
            else if (subrecord.RecordType == _places || subrecord.RecordType == _sizes)
            {
                tables.Add(subrecord);
                record.AsSpan(subrecord.ContentLocation, subrecord.ContentLength).Clear();
            }
        }

        if (tables.Count == 0) return world;

        var cells = Cells(record.Length, children, constants).ToArray();
        // A compressed record's length changes with every number put in, and the places with it, so with cells it is given without
        // the tables. No installed plugin has a compressed worldspace (1,473 of them)
        var ret = cells.Length == 0 || (!isCompressed && TryFill(record, tables, cells, min, max))
            ? new MemoryStream(record)
            : Without(record, tables);
        return isCompressed ? Compress(ret, constants) : ret;
    }

    // The header as it is, but for the length; then the length of the content and the content compressed
    private static Stream Compress(MemoryStream record, GameConstants constants)
    {
        var headerLength = constants.MajorConstants.HeaderLength;
        var bytes = record.ToArray();
        var ret = new MemoryStream();
        ret.Write(bytes, 0, headerLength);
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(number, (uint)(bytes.Length - headerLength));
        ret.Write(number);
        using (var zlib = new ZLibStream(ret, CompressionMode.Compress, leaveOpen: true))
        {
            zlib.Write(bytes, headerLength, bytes.Length - headerLength);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(ret.GetBuffer().AsSpan(4), (uint)(ret.Length - headerLength));
        return ret;
    }

    /// <summary>
    /// Writes a worldspace with its children whole, for a writer that writes one record after the other. It can't go back
    /// to fill the tables, as a file is opened for writing only, so the worldspace is put together in memory first.
    /// </summary>
    /// <param name="writer">Writer to write to</param>
    /// <param name="world">The worldspace, for the message when something can't be written</param>
    /// <param name="write">Puts the worldspace together</param>
    public static void WriteWhole(MutagenWriter writer, IMajorRecordGetter world, Func<ParallelWriteParameters, Stream> write)
    {
        try
        {
            using var stream = write(new ParallelWriteParameters() { MaxDegreeOfParallelism = 1 });
            stream.Position = 0;
            stream.CopyTo(writer.BaseStream);
        }
        catch (Exception ex)
        {
            // The loops over the cells wrap what a record's write throws, also when only one thread runs them
            if (ex is AggregateException aggregate) ex = aggregate.Flatten().InnerExceptions.FirstOrDefault() ?? ex;
            RecordException.EnrichAndThrow(ex, world);
            throw;
        }
    }

    private static P2Double? Bound(SubrecordPinFrame subrecord, float unitsPerCell)
    {
        if (subrecord.ContentLength < 8) return null;
        return new P2Double(
            Bound(subrecord.Content.Float(), unitsPerCell),
            Bound(subrecord.Content.Slice(4).Float(), unitsPerCell));
    }

    // A bound that was never set is the largest or the smallest float, and counts as 0
    private static double Bound(float units, float unitsPerCell) => Math.Abs(units) == float.MaxValue ? 0 : Math.Round(units / unitsPerCell);

    // Each cell of the blocks: how far behind the start of the worldspace it begins, and its size as CLSZ counts it
    private static IEnumerable<(long Place, long Size, P2Int? Grid)> Cells(long worldLength, IReadOnlyList<Stream?> children, GameConstants constants)
    {
        var place = worldLength + (children.FirstOrDefault()?.Length ?? 0);
        foreach (var block in children.Skip(1).OfType<CompositeReadStream>())
        {
            place += block.Parts[0].Length;
            foreach (var subBlock in block.Parts.Skip(1).Cast<CompositeReadStream>())
            {
                place += subBlock.Parts[0].Length;
                foreach (var cell in subBlock.Parts.Skip(1))
                {
                    yield return (place, Size(cell, constants), ((CellStream)cell).Grid);
                    place += cell.Length;
                }
            }
        }
    }

    // The record with its header and the children group behind it. A cell that has such a group counts 24 bytes more, in
    // every installed table (DLCRobot.esm, 30 of 111 cells of 00003C:Fallout4.esm)
    private static long Size(Stream cell, GameConstants constants)
    {
        var headerLength = constants.MajorConstants.HeaderLength;
        var header = new byte[headerLength];
        cell.Position = 0;
        cell.ReadExactly(header);
        cell.Position = 0;
        var hasChildren = cell.Length > constants.MajorRecordHeader(header).TotalLength;
        return cell.Length + (hasChildren ? headerLength : 0);
    }

    private static bool TryFill(
        byte[] record,
        List<SubrecordPinFrame> tables,
        (long Place, long Size, P2Int? Grid)[] cells,
        P2Double? min,
        P2Double? max)
    {
        if (min is not { } from || max is not { } to) return false;
        var columns = to.X - from.X + 1;
        var rows = to.Y - from.Y + 1;
        foreach (var table in tables)
        {
            if (columns * rows * sizeof(uint) != table.ContentLength) return false;
            var entries = record.AsSpan(table.ContentLocation, table.ContentLength);
            foreach (var cell in cells)
            {
                if (cell.Grid is not { } grid) return false;
                var x = grid.X - from.X;
                var y = grid.Y - from.Y;
                if (x < 0 || x >= columns || y < 0 || y >= rows) return false;
                var entry = entries.Slice((int)(y * columns + x) * sizeof(uint), sizeof(uint));
                var value = table.RecordType == _places ? cell.Place : cell.Size;
                if (value > uint.MaxValue || BinaryPrimitives.ReadUInt32LittleEndian(entry) != 0) return false;
                BinaryPrimitives.WriteUInt32LittleEndian(entry, (uint)value);
            }
        }
        return true;
    }

    private static MemoryStream Without(byte[] record, List<SubrecordPinFrame> tables)
    {
        var ret = new MemoryStream(record.Length);
        var from = 0;
        foreach (var table in tables)
        {
            // With the XXXX that gives its length
            ret.Write(record, from, (table.LengthOverrideRecordLocation ?? table.Location) - from);
            from = table.EndLocation;
        }
        ret.Write(record, from, record.Length - from);
        var cut = record.Length - checked((int)ret.Length);
        var length = ret.GetBuffer().AsSpan(4);
        BinaryPrimitives.WriteUInt32LittleEndian(length, BinaryPrimitives.ReadUInt32LittleEndian(length) - (uint)cut);
        return ret;
    }
}

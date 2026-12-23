using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Meta;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Binary.Overlay;

/// <summary>
/// A cell mostly has one children group. Official's issue #223 names a plugin with several for one cell: what they hold
/// is all the cell's, in both readers of every game. The stamps are those of the last group, and the cell keeps the
/// landscape (and, in Oblivion, the path grid) of the first group that has one.
/// </summary>
internal static class CellChildrenGroups
{
    private static readonly int Land = new RecordType("LAND").TypeInt;
    private static readonly int PathGrid = new RecordType("PGRD").TypeInt;

    /// <summary>Whether another children group of the cell comes next (full read)</summary>
    /// <param name="frame">Where the last one ended</param>
    /// <param name="cellChildren">The game's group type for a cell's children</param>
    /// <param name="cell">The cell's FormKey</param>
    public static bool AnotherFollows(MutagenFrame frame, int cellChildren, FormKey cell)
    {
        return !frame.Reader.Complete
            && frame.TryGetGroupHeader(out var group)
            && group.GroupType == cellChildren
            && FormKey.Factory(
                frame.MetaData.MasterReferences,
                new FormID(BinaryPrimitives.ReadUInt32LittleEndian(group.ContainedRecordTypeData)),
                reference: true) == cell;
    }

    /// <summary>The cell's children group the stream is at, joined with the further ones of the same cell behind it (overlay)</summary>
    /// <param name="stream">Where the first group starts</param>
    /// <param name="cellChildren">The game's group type for a cell's children</param>
    public static ReadOnlyMemorySlice<byte> Read(OverlayStream stream, int cellChildren)
    {
        var header = stream.GetGroupHeader();
        var first = stream.ReadMemory(checked((int)header.TotalLength));
        List<ReadOnlyMemorySlice<byte>>? groups = null;
        while (stream.TryGetGroupHeader(out var next)
               && next.GroupType == cellChildren
               && next.ContainedRecordTypeData.Span.SequenceEqual(header.ContainedRecordTypeData.Span))
        {
            groups ??= new() { first };
            groups.Add(stream.ReadMemory(checked((int)next.TotalLength)));
        }
        return groups == null ? first : Join(groups, stream.MetaData.Constants);
    }

    /// <summary>
    /// One group of several of one cell. The sub-groups of one type are joined, with the last one's header, as the full
    /// read adds their records and keeps the last stamp
    /// </summary>
    public static byte[] Join(IReadOnlyList<ReadOnlyMemorySlice<byte>> groups, GameConstants constants)
    {
        var headerLength = (int)constants.GroupConstants.HeaderLength;
        var types = new List<int>();
        var parts = new Dictionary<int, (byte[] Header, MemoryStream Content)>();
        var singles = new HashSet<int>();
        foreach (var group in groups)
        {
            var earlier = singles.ToArray();
            var pos = headerLength;
            while (pos + headerLength <= group.Length)
            {
                var sub = constants.GroupHeader(group.Slice(pos));
                if (!sub.IsGroup) break;
                var length = checked((int)sub.TotalLength);
                if (!parts.TryGetValue(sub.GroupType, out var part))
                {
                    types.Add(sub.GroupType);
                    part.Content = new MemoryStream();
                }
                part.Header = group.Span.Slice(pos, headerLength).ToArray();
                Add(part.Content, group.Slice(pos + headerLength, length - headerLength), constants, earlier, singles);
                parts[sub.GroupType] = part;
                pos += length;
            }
        }
        var ret = new MemoryStream();
        ret.Write(WithLength(groups[^1].Span.Slice(0, headerLength).ToArray(),
            headerLength + parts.Values.Sum(p => headerLength + p.Content.Length)));
        foreach (var type in types)
        {
            var (header, content) = parts[type];
            ret.Write(WithLength(header, headerLength + content.Length));
            content.WriteTo(ret);
        }
        return ret.ToArray();
    }

    // Adds a sub-group's records. A record that a cell has once is left out if an earlier group held one (earlier)
    private static void Add(MemoryStream to, ReadOnlyMemorySlice<byte> records, GameConstants constants, int[] earlier, HashSet<int> singles)
    {
        var pos = 0;
        while (pos + constants.MajorConstants.HeaderLength <= records.Length)
        {
            var record = constants.MajorRecordHeader(records.Slice(pos));
            var length = checked((int)record.TotalLength);
            if (length > records.Length - pos) break;
            var type = record.RecordType.TypeInt;
            if (type == Land || type == PathGrid) singles.Add(type);
            if (!earlier.Contains(type)) to.Write(records.Span.Slice(pos, length));
            pos += length;
        }
        // Not a whole record: left for the cell's reader to refuse
        to.Write(records.Span.Slice(pos));
    }

    private static byte[] WithLength(byte[] header, long length)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), checked((uint)length));
        return header;
    }
}

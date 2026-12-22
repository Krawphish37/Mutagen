using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Meta;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Binary.Overlay;

/// <summary>
/// What a worldspace's children group holds, and where, for the overlays of every game: its road (Oblivion), its top cell,
/// the top cell's children groups, and its block groups, in whatever order they come. The full read takes them in any
/// order too. A top cell's children group mostly follows the cell; Fallout 4's LootableCars-Exiguous.esp (WRLD 00003C)
/// has it after the blocks.
/// </summary>
internal sealed class WorldspaceChildrenScan
{
    private static readonly int Cell = new RecordType("CELL").TypeInt;
    private static readonly int Road = new RecordType("ROAD").TypeInt;
    private static readonly int Group = new RecordType("GRUP").TypeInt;

    private readonly ReadOnlyMemorySlice<byte> _data;
    private readonly GameConstants _constants;
    private readonly List<int> _topCellChildren = new();
    private int? _topCell;

    public int? RoadLocation { get; }
    public bool HasTopCell => _topCell.HasValue;
    public int[] BlockLocations { get; }

    /// <param name="data">The worldspace children group, its header included</param>
    /// <param name="meta">The plugin's meta</param>
    /// <param name="cellChildren">The game's group type for a cell's children</param>
    public WorldspaceChildrenScan(ReadOnlyMemorySlice<byte> data, ParsingMeta meta, int cellChildren)
    {
        _data = data;
        _constants = meta.Constants;
        var blocks = new List<int>();
        var topKey = FormKey.Null;
        var headerLength = _constants.GroupConstants.HeaderLength;
        var pos = (int)headerLength;
        while (pos + headerLength <= data.Length)
        {
            var type = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos));
            if (type == Group)
            {
                var group = _constants.GroupHeader(data.Slice(pos));
                if (group.TotalLength < headerLength)
                {
                    throw new ModGroupsMalformedException(meta.ModKey, $"Group length {group.TotalLength} is shorter than its header");
                }
                if (_topCell.HasValue
                    && group.GroupType == cellChildren
                    && Key(group.ContainedRecordTypeData, meta) == topKey)
                {
                    _topCellChildren.Add(pos);
                }
                else
                {
                    blocks.Add(pos);
                }
                pos += checked((int)group.TotalLength);
                continue;
            }
            if (type != Cell && type != Road) break;
            var record = _constants.MajorRecordHeader(data.Slice(pos));
            if (type == Road)
            {
                RoadLocation = pos;
                pos += checked((int)record.TotalLength);
                continue;
            }
            // A second top cell replaces the first, as in the full read
            _topCell = pos;
            _topCellChildren.Clear();
            topKey = FormKey.Factory(meta.MasterReferences, record.FormID, reference: true);
            pos += checked((int)record.TotalLength);
            // The group right after the cell is the cell's own (its reader checks the ID)
            if (pos + headerLength <= data.Length
                && _constants.GroupHeader(data.Slice(pos)) is { IsGroup: true } next
                && next.GroupType == cellChildren)
            {
                _topCellChildren.Add(pos);
                pos += checked((int)next.TotalLength);
            }
        }
        BlockLocations = blocks.ToArray();
    }

    private static FormKey Key(ReadOnlyMemorySlice<byte> formId, ParsingMeta meta) =>
        FormKey.Factory(meta.MasterReferences, new FormID(BinaryPrimitives.ReadUInt32LittleEndian(formId)), reference: true);

    /// <summary>The top cell and its children group, as the cell's reader expects them: one after the other</summary>
    public ReadOnlyMemorySlice<byte> TopCellData()
    {
        var from = _data.Slice(_topCell!.Value);
        var cellLength = checked((int)_constants.MajorRecordHeader(from).TotalLength);
        if (_topCellChildren.Count == 0) return from.Slice(0, cellLength);
        if (_topCellChildren.Count == 1 && _topCellChildren[0] == _topCell.Value + cellLength) return from;

        // The group is elsewhere, or there are more than one: put together. The sub-groups of one type are joined, with the
        // last one's header, as the full read adds their records and keeps the last stamp
        var headerLength = (int)_constants.GroupConstants.HeaderLength;
        var types = new List<int>();
        var parts = new Dictionary<int, (byte[] Header, MemoryStream Content)>();
        foreach (var at in _topCellChildren)
        {
            var group = _data.Slice(at, checked((int)_constants.GroupHeader(_data.Slice(at)).TotalLength));
            var pos = headerLength;
            while (pos + headerLength <= group.Length)
            {
                var sub = _constants.GroupHeader(group.Slice(pos));
                if (!sub.IsGroup) break;
                var length = checked((int)sub.TotalLength);
                if (!parts.TryGetValue(sub.GroupType, out var part))
                {
                    types.Add(sub.GroupType);
                    part.Content = new MemoryStream();
                }
                part.Header = group.Span.Slice(pos, headerLength).ToArray();
                part.Content.Write(group.Span.Slice(pos + headerLength, length - headerLength));
                parts[sub.GroupType] = part;
                pos += length;
            }
        }
        var ret = new MemoryStream();
        ret.Write(from.Span.Slice(0, cellLength));
        ret.Write(WithLength(_data.Span.Slice(_topCellChildren[^1], headerLength).ToArray(),
            headerLength + parts.Values.Sum(p => headerLength + p.Content.Length)));
        foreach (var type in types)
        {
            var (header, content) = parts[type];
            ret.Write(WithLength(header, headerLength + content.Length));
            content.WriteTo(ret);
        }
        return ret.ToArray();
    }

    private static byte[] WithLength(byte[] header, long length)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), checked((uint)length));
        return header;
    }
}

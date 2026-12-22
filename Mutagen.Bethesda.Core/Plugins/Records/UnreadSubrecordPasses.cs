using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Mutagen.Bethesda.Plugins.Meta;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// The subrecords one pass over a record left unread, and whether they broke something apart (M93): one between the
/// entries of a list ends the list, and the entries after it replace those before; one inside an object of several
/// subrecords ends the object, whose other subrecords are then unread too. See <see cref="UnreadSubrecordPasses"/>.
/// </summary>
internal sealed class UnreadSubrecordLog
{
    /// <summary>The log of the record being read on this thread</summary>
    [ThreadStatic] internal static UnreadSubrecordLog? Current;

    internal readonly record struct Unit(int Start, int End, bool ByHand);

    /// <summary>The units kept (with an XXXX before them), from the start of the record's content</summary>
    public readonly List<Unit> Units = new();

    /// <summary>A field was read both before and after an unread subrecord</summary>
    public bool Split { get; private set; }

    private int? _lastIndex;
    private bool _unreadSince;

    public void Note(int start, int end) => Units.Add(new Unit(start, end, ByHand: true));

    /// <summary>After each step of the record's loop: which field it read</summary>
    public void Stepped(ParseResult parsed, int unitsBefore)
    {
        if (parsed.ParsedIndex is { } index)
        {
            if (_unreadSince && index == _lastIndex) Split = true;
            _lastIndex = index;
            _unreadSince = false;
        }
        else if (Units.Count > unitsBefore)
        {
            // No field claimed it. One that a field's own code keeps (a second name of a package input) comes with the
            // field's index, and stays as that code has it
            for (int i = unitsBefore; i < Units.Count; i++) Units[i] = Units[i] with { ByHand = false };
            _unreadSince = true;
        }
    }

    /// <summary>Whether another pass may read more: a split field, or unread subrecords in a row</summary>
    public bool Broken
    {
        get
        {
            if (Split) return true;
            for (int i = 1; i < Units.Count; i++)
            {
                if (!Units[i - 1].ByHand && !Units[i].ByHand && Units[i - 1].End == Units[i].Start) return true;
            }
            return false;
        }
    }
}

/// <summary>
/// Reads a record again without the unread subrecords that broke a list or an object apart, so that nothing around them
/// is lost or doubled; they are kept all the same, each in its place (M93). Only for a record whose first pass shows
/// such a break: any other is read once.
/// </summary>
internal static class UnreadSubrecordPasses
{
    /// <param name="content">The record's content as the file holds it (decompressed)</param>
    /// <param name="first">What the first pass left unread</param>
    /// <param name="read">Reads the record afresh from the content given, and returns what it left unread</param>
    /// <returns>The units to keep, in order; null when the first reading stands (the record is as the first pass left it)</returns>
    internal static IReadOnlyList<UnreadSubrecordLog.Unit>? Resolve(
        ReadOnlyMemorySlice<byte> content,
        UnreadSubrecordLog first,
        Func<ReadOnlyMemorySlice<byte>, UnreadSubrecordLog> read)
    {
        var taken = new List<UnreadSubrecordLog.Unit>();
        var unread = first.Units.ToList();
        var split = first.Split;
        var broken = true;
        // How many of each row of unread subrecords to take out: what follows them may be the rest of the object they broke
        var depth = 1;
        while (broken)
        {
            var trial = taken.ToList();
            int inRow = 0, longest = 0;
            for (int i = 0; i < unread.Count; i++)
            {
                if (unread[i].ByHand)
                {
                    inRow = 0;
                    continue;
                }
                inRow = i > 0 && unread[i - 1].End == unread[i].Start ? inRow + 1 : 1;
                longest = Math.Max(longest, inRow);
                if (inRow <= depth) trial.Add(unread[i]);
            }
            if (trial.Count == taken.Count) break;
            trial.Sort((a, b) => a.Start.CompareTo(b.Start));
            UnreadSubrecordLog? log = null;
            try
            {
                log = read(Without(content, trial));
            }
            catch (Exception)
            {
                // Not to be read without them: as before
            }
            if (log == null || (!split && log.Units.Count + trial.Count >= unread.Count + taken.Count))
            {
                if (++depth < longest) continue;
                read(taken.Count == 0 ? content : Without(content, taken));
                break;
            }
            depth = 1;
            taken = trial;
            unread = log.Units.Select(u => u with { Start = Original(u.Start, taken), End = Original(u.End - 1, taken) + 1 }).ToList();
            split = log.Split;
            broken = log.Broken;
        }
        if (taken.Count == 0) return null;
        return taken.Concat(unread).OrderBy(u => u.Start).ToArray();
    }

    private static ReadOnlyMemorySlice<byte> Without(ReadOnlyMemorySlice<byte> content, List<UnreadSubrecordLog.Unit> units)
    {
        var ret = new byte[content.Length - units.Sum(u => u.End - u.Start)];
        int from = 0, to = 0;
        foreach (var unit in units)
        {
            content.Span.Slice(from, unit.Start - from).CopyTo(ret.AsSpan(to));
            to += unit.Start - from;
            from = unit.End;
        }
        content.Span.Slice(from).CopyTo(ret.AsSpan(to));
        return ret;
    }

    // Where a byte of the content without the units is in the whole content
    private static int Original(int pos, List<UnreadSubrecordLog.Unit> units)
    {
        foreach (var unit in units)
        {
            if (unit.Start > pos) break;
            pos += unit.End - unit.Start;
        }
        return pos;
    }

    /// <summary>The bytes and place note of the units to keep</summary>
    internal static (byte[] Bytes, string? Place) Keep(object item, ReadOnlySpan<byte> content,
        IReadOnlyList<UnreadSubrecordLog.Unit> units, GameConstants constants)
    {
        UnknownSubrecordsWriting.ForgetPlaces();
        byte[] bytes = [];
        string? place = null;
        foreach (var unit in units)
        {
            bytes = MajorRecordUnknownSubrecords.Append(bytes, content.Slice(unit.Start, unit.End - unit.Start));
            place = UnknownSubrecordsWriting.NotePlace(item, content, unit.Start, unit.End, constants, place);
        }
        return (bytes, place);
    }

    /// <summary>
    /// A field that took more than its own subrecord must end where a subrecord ends. If not, it was shorter than what
    /// was read from it, and the rest came out of the next one: refused, as such a record is damaged or not understood.
    /// </summary>
    /// <param name="stream">The stream, where the field's reader left it; it is put back there</param>
    /// <param name="start">Where the field's first subrecord starts</param>
    /// <param name="end">Where that subrecord ends</param>
    /// <param name="recordEnd">Where the record ends</param>
    internal static void CheckEnd<TStream>(TStream stream, long start, long end, long recordEnd)
        where TStream : IMutagenReadStream
    {
        var at = stream.Position;
        if (at <= end) return;
        var headerLength = stream.MetaData.Constants.SubConstants.HeaderLength;
        var pos = end;
        try
        {
            // A field that starts at an XXXX takes the subrecord it is for along (BlueprintShips-SFBGS050.esm)
            stream.Position = start;
            if (stream.GetSubrecordHeader().RecordType == RecordTypes.XXXX) pos = start;
            while (pos < at && pos + headerLength <= recordEnd)
            {
                stream.Position = pos;
                var header = stream.GetSubrecordHeader();
                if (header.RecordType == RecordTypes.XXXX && header.ContentLength == 4 && pos + 2 * headerLength + 4 <= recordEnd)
                {
                    stream.Position = pos + headerLength;
                    var length = stream.ReadUInt32();
                    pos += headerLength + 4;
                    // A reader can stop between the XXXX and the subrecord it is for
                    if (pos == at) return;
                    pos += headerLength + length;
                }
                else
                {
                    pos += header.TotalLength;
                }
            }
            if (pos == at) return;
            stream.Position = start;
            var first = stream.GetSubrecordHeader();
            throw new MalformedDataException(
                $"{first.RecordType} of {end - start - headerLength} bytes is shorter than what it has to hold: reading it ran into what follows");
        }
        finally
        {
            stream.Position = at;
        }
    }
}

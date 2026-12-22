using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Subrecords of a type the game's definitions don't know at all (M93). No field reads one, but where it stands it breaks
/// what is around it apart: between a list's entries it ends the list, and the entries after it replaced those before;
/// inside an object of several subrecords it ends the object, whose other subrecords were then unread too. So they are
/// lifted out before a record is read, and kept as unread subrecords in their places with any others
/// (<see cref="MajorRecordUnknownSubrecords"/>). A type the definitions know, in a record where nothing reads it, is left
/// where it is: it may be a field that the hand-written readers look for.
/// </summary>
internal static class ForeignSubrecords
{
    /// <summary>A subrecord (with an XXXX before it), from the start of the record's content</summary>
    internal readonly record struct Unit(int Start, int End);

    /// <summary>While a record is read without its foreign subrecords: the units kept as unread, in that content</summary>
    [ThreadStatic] internal static List<Unit>? Kept;

    private static readonly ConcurrentDictionary<Assembly, TypeTable?> KnownTypes = new();

    /// <summary>
    /// A set of subrecord types that is quick to ask, as it is asked of every subrecord of every record: one array, mostly
    /// empty, where a type is at the place its bits give or, when that is taken, at the next free one.
    /// </summary>
    internal sealed class TypeTable
    {
        private readonly int[] _slots;
        private readonly int _shift;

        public TypeTable(IEnumerable<int> types)
        {
            // 0 marks a free place; no type is four zero bytes
            var distinct = types.Where(t => t != 0).Distinct().ToArray();
            var bits = Math.Max(4, 32 - BitOperations.LeadingZeroCount((uint)distinct.Length * 4));
            _slots = new int[1 << bits];
            _shift = 32 - bits;
            foreach (var type in distinct)
            {
                var at = Place(type);
                while (_slots[at] != 0) at = (at + 1) & (_slots.Length - 1);
                _slots[at] = type;
            }
        }

        private int Place(int type) => (int)(((uint)type * 2654435769u) >> _shift);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Contains(int type)
        {
            var slots = _slots;
            var at = Place(type);
            while ((uint)at < (uint)slots.Length)
            {
                var there = slots[at];
                // The type 0 finds a free place, and is not known
                if (there == 0) return false;
                if (there == type) return true;
                at = (at + 1) & (slots.Length - 1);
            }
            return false;
        }
    }

    /// <summary>Every record and subrecord type the game's definitions and readers name (its RecordTypes class), and Core's</summary>
    private static TypeTable? Known(ParsingMeta meta, object record)
    {
        return meta.KnownSubrecordTypes ??= KnownTypes.GetOrAdd(record.GetType().Assembly, static assembly =>
        {
            var name = assembly.GetName().Name;
            var types = assembly.GetType($"{name}.Internals.RecordTypes");
            if (types == null) return null;
            var byHand = types.GetProperty("ReadByHand", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as IEnumerable<RecordType>;
            return new TypeTable(Named(types).Concat(Named(typeof(RecordTypes))).Concat((byHand ?? []).Select(t => t.TypeInt)));
        });
    }

    private static IEnumerable<int> Named(Type types) => types
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(RecordType))
        .Select(f => ((RecordType)f.GetValue(null)!).TypeInt);

    /// <summary>The record's foreign subrecords; null when it has none. The stream is at the start of its content, and stays.</summary>
    internal static List<Unit>? Find<TStream>(TStream stream, long end, object record)
        where TStream : IMutagenReadStream
    {
        if (stream.MetaData.ThrowOnUnknown || Known(stream.MetaData, record) is not { } known) return null;
        var length = checked((int)(end - stream.Position));
        if (length <= 0) return null;
        // Looked at where it is, before the stream moves again
        return Find(stream.GetSpan(length, readSafe: false), known, stream.MetaData.Constants);
    }

    // Every record comes through here: a walk over the headers and nothing else
    private static List<Unit>? Find(ReadOnlySpan<byte> content, TypeTable known, GameConstants constants)
    {
        List<Unit>? ret = null;
        var headerLength = constants.SubConstants.HeaderLength;
        var pos = 0;
        while (pos + headerLength <= content.Length)
        {
            var header = content.Slice(pos, 6);
            var type = BinaryPrimitives.ReadInt32LittleEndian(header);
            var unitStart = pos;
            long next = pos + headerLength + BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(4));
            if (type == RecordTypeInts.XXXX && next == pos + headerLength + 4 && next + headerLength <= content.Length)
            {
                type = BinaryPrimitives.ReadInt32LittleEndian(content.Slice((int)next));
                next += headerLength + (long)BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(pos + headerLength));
            }
            // A length past the record's end: no whole subrecord, so nothing is sure from here on
            if (next > content.Length) break;
            if (!known.Contains(type)) (ret ??= new()).Add(new Unit(unitStart, (int)next));
            pos = (int)next;
        }
        return ret;
    }

    internal static byte[] Without(ReadOnlySpan<byte> content, List<Unit> units)
    {
        var ret = new byte[content.Length - units.Sum(u => u.End - u.Start)];
        int from = 0, to = 0;
        foreach (var unit in units)
        {
            content.Slice(from, unit.Start - from).CopyTo(ret.AsSpan(to));
            to += unit.Start - from;
            from = unit.End;
        }
        content.Slice(from).CopyTo(ret.AsSpan(to));
        return ret;
    }

    /// <summary>Where a byte of the content without the foreign subrecords is in the whole content</summary>
    internal static int InWhole(int pos, List<Unit> foreign)
    {
        foreach (var unit in foreign)
        {
            if (unit.Start > pos) break;
            pos += unit.End - unit.Start;
        }
        return pos;
    }

    /// <summary>The bytes and place note of the record's unread subrecords: the foreign ones, and those kept in its reading</summary>
    internal static (byte[] Bytes, string? Place) Keep(object item, ReadOnlySpan<byte> content, List<Unit> foreign,
        List<Unit> kept, GameConstants constants)
    {
        var units = foreign.ToList();
        units.AddRange(kept.Select(unit => new Unit(InWhole(unit.Start, foreign), InWhole(unit.End - 1, foreign) + 1)));
        units.Sort((a, b) => a.Start.CompareTo(b.Start));
        MajorRecordUnknownSubrecords.Forget();
        var bytes = new MemoryStream();
        string? place = null;
        foreach (var unit in units)
        {
            bytes.Write(content.Slice(unit.Start, unit.End - unit.Start));
            place = UnknownSubrecordsWriting.NotePlace(item, content, unit.Start, unit.End, constants, place);
        }
        MajorRecordUnknownSubrecords.Forget();
        return (bytes.ToArray(), place);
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
                $"What starts with {first.RecordType}, of {end - start - headerLength} bytes, ends inside another subrecord: one of its subrecords hasn't the length that its fields need");
        }
        finally
        {
            stream.Position = at;
        }
    }
}

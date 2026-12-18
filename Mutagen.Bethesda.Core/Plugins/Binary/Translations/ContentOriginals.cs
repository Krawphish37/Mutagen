using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

/// <summary>
/// Switch for writing unchanged records with the bytes they were read with
/// (<see cref="Mutagen.Bethesda.Plugins.Meta.GameConstants.KeepUnchangedRecordBytes"/>). On by default; a tool that
/// wants to see what Mutagen's own writers give for every record turns it off.
/// </summary>
public static class UnchangedRecordBytes
{
    public static bool Enabled { get; set; } = false;
}

/// <summary>
/// Keeps a record's subrecords as they were read (uncompressed), for games whose files should come back as they were
/// (<see cref="Mutagen.Bethesda.Plugins.Meta.GameConstants.KeepUnchangedRecordBytes"/>; Skyrim).<br/>
/// Mutagen's fields don't hold every byte a record has: a color stored as three floats is held as three bytes, the
/// bytes after a text's end in a fixed-length field are not held, a number Mutagen works out from another field is
/// written as worked out. Written from its fields, such a record holds the same values in other bytes.<br/>
/// Writing a record serializes it as usual. Then, when the result is not what was read:<br/>
/// - A read-only record (an overlay) can't have been changed: the bytes it was read from are written.<br/>
/// - Another record: the kept bytes are read again and serialized the same way. Where the record gives the same
/// subrecord as that does, the subrecord is taken as unchanged and its kept bytes are put in; a subrecord that
/// differs is put in from the record. That mix is then read and serialized as well, and is written only if it gives
/// exactly what the record gives; otherwise the record is written from its fields alone. (The kept and the written
/// subrecords are matched by place. Where Mutagen writes repeated subrecords in another order than the file had
/// them, a furniture's markers by number, the places don't match and the mix would put a change on the wrong
/// entry: reading the mix back finds that.) So what is written always reads back as the record.<br/>
/// Only when FormIDs mean the same in the file read and the file written (the read file's masters and itself are the
/// first names of the written file's masters and itself).<br/>
/// An overlay keeps nothing extra (it holds its bytes). A full import keeps a copy of each record's subrecords unless
/// told not to (BinaryReadParameters.KeepCompressedRecords). A copy (DeepCopy, DeepCopyIn) takes over what the record
/// it copies kept.
/// </summary>
internal static class ContentOriginals
{
    internal sealed class Holder
    {
        /// <summary>The record header after its type and length (flags, FormID, version control, versions)</summary>
        public readonly ReadOnlyMemorySlice<byte> HeaderRest;
        /// <summary>The record's subrecords, uncompressed</summary>
        public readonly ReadOnlyMemorySlice<byte> Content;
        public readonly ParsingMeta Meta;

        public Holder(ReadOnlyMemorySlice<byte> headerRest, ReadOnlyMemorySlice<byte> content, ParsingMeta meta)
        {
            HeaderRest = headerRest;
            Content = content;
            Meta = meta;
        }

        /// <summary>The record as a file would hold it, uncompressed: to read it again</summary>
        public byte[] RecordBytes(RecordType type) => RecordBytes(type, Content);

        /// <summary>A record with this record's header and other subrecords, as a file would hold it: to read it</summary>
        public byte[] RecordBytes(RecordType type, ReadOnlyMemorySlice<byte> Content)
        {
            var major = Meta.Constants.MajorConstants;
            var bytes = new byte[major.TypeAndLengthLength + HeaderRest.Length + Content.Length];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, type.TypeInt);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), checked((uint)Content.Length));
            HeaderRest.Span.CopyTo(bytes.AsSpan(major.TypeAndLengthLength));
            var flagsAt = bytes.AsSpan(major.FlagLocationOffset);
            BinaryPrimitives.WriteInt32LittleEndian(flagsAt,
                BinaryPrimitives.ReadInt32LittleEndian(flagsAt) & ~Mutagen.Bethesda.Plugins.Internals.Constants.CompressedFlag);
            Content.Span.CopyTo(bytes.AsSpan(major.TypeAndLengthLength + HeaderRest.Length));
            return bytes;
        }
    }

    private static readonly ConditionalWeakTable<object, Holder> Originals = new();

    internal static void Remember(object record, ReadOnlyMemorySlice<byte> headerRest, ReadOnlyMemorySlice<byte> content, ParsingMeta meta)
    {
        Originals.AddOrUpdate(record, new Holder(headerRest, content, meta));
    }

    internal static bool TryGet(object record, out Holder holder)
    {
        if (Originals.TryGetValue(record, out holder!)) return true;
        if (record is PluginBinaryOverlay overlay
            && record is IMajorRecordGetter
            && overlay._package.MetaData is { } meta)
        {
            // An overlay holds its bytes: nothing was kept for it
            holder = new Holder(overlay._structData, overlay._recordData, meta);
            return true;
        }
        holder = null!;
        return false;
    }

    internal static void Copy(object from, object to)
    {
        if (ReferenceEquals(from, to)) return;
        if (TryGet(from, out var holder)) Originals.AddOrUpdate(to, holder);
        else Originals.Remove(to);
    }

    [ThreadStatic] private static ParsingMeta? _lastSource;
    [ThreadStatic] private static WritingBundle? _lastTarget;
    [ThreadStatic] private static bool _lastSame;

    /// <summary>
    /// Whether a FormID read from the source file means the same record when written to the target file as it is:
    /// the source's masters and the source itself are the first names of the target's masters and the target itself.
    /// </summary>
    internal static bool SameFormIds(ParsingMeta source, WritingBundle target)
    {
        if (ReferenceEquals(source, _lastSource) && ReferenceEquals(target, _lastTarget)) return _lastSame;
        var same = Compute(source, target);
        _lastSource = source;
        _lastTarget = target;
        _lastSame = same;
        return same;

        static bool Compute(ParsingMeta source, WritingBundle target)
        {
            var targetMasters = target.MasterReferences;
            var sourceMasters = source.MasterReferences?.Raw;
            if (targetMasters == null || sourceMasters == null) return false;
            var from = sourceMasters.Masters;
            var to = targetMasters.Masters;
            if (from.Count > to.Count) return false;
            for (int i = 0; i < from.Count; i++)
            {
                if (from[i].Master != to[i].Master) return false;
            }
            var targetAtOwn = from.Count < to.Count ? to[from.Count].Master : targetMasters.CurrentMod;
            return targetAtOwn == source.ModKey;
        }
    }

    private const int Xxxx = 0x58585858;

    /// <summary>
    /// Where each subrecord of a record's content starts and ends, a length-overflow subrecord (XXXX) taken together
    /// with the subrecord it gives the length of. False when the bytes don't split into subrecords.
    /// </summary>
    private static bool TrySplit(ReadOnlySpan<byte> content, int headerLength, List<(int Type, int Start, int End)> into)
    {
        into.Clear();
        int pos = 0;
        while (pos < content.Length)
        {
            if (pos + headerLength > content.Length) return false;
            var start = pos;
            var type = BinaryPrimitives.ReadInt32LittleEndian(content.Slice(pos));
            int length = BinaryPrimitives.ReadUInt16LittleEndian(content.Slice(pos + 4));
            pos += headerLength;
            if (type == Xxxx)
            {
                if (length != 4 || pos + 4 + headerLength > content.Length) return false;
                var big = BinaryPrimitives.ReadUInt32LittleEndian(content.Slice(pos));
                pos += 4;
                type = BinaryPrimitives.ReadInt32LittleEndian(content.Slice(pos));
                pos += headerLength;
                if (big > (uint)(content.Length - pos)) return false;
                pos += (int)big;
            }
            else
            {
                if (length > content.Length - pos) return false;
                pos += length;
            }
            into.Add((type, start, pos));
        }
        return true;
    }

    [ThreadStatic] private static List<(int Type, int Start, int End)>? _splitWritten;
    [ThreadStatic] private static List<(int Type, int Start, int End)>? _splitAgain;
    [ThreadStatic] private static List<(int Type, int Start, int End)>? _splitKept;

    /// <summary>
    /// Writes a record's content: the kept bytes where the record still gives what the kept bytes give.
    /// </summary>
    /// <param name="written">The record's subrecords as Mutagen writes them now</param>
    /// <param name="kept">The subrecords it was read with</param>
    /// <param name="unchangeable">The record is read-only (an overlay)</param>
    /// <param name="again">Gives the subrecords Mutagen writes for subrecords read as this record's (null: the kept
    /// ones); null if that can't be done</param>
    internal static void Write(
        ReadOnlySpan<byte> written,
        Holder kept,
        bool unchangeable,
        Func<byte[]?, byte[]?> again,
        MutagenWriter writer)
    {
        var original = kept.Content.Span;
        if (written.SequenceEqual(original) || unchangeable)
        {
            writer.Write(original);
            return;
        }
        var fromKept = again(null);
        if (fromKept == null)
        {
            writer.Write(written);
            return;
        }
        if (written.SequenceEqual(fromKept))
        {
            writer.Write(original);
            return;
        }
        // Subrecord by subrecord, when the three hold the same subrecords in the same order
        var headerLength = kept.Meta.Constants.SubConstants.HeaderLength;
        var w = _splitWritten ??= new();
        var a = _splitAgain ??= new();
        var k = _splitKept ??= new();
        if (!TrySplit(written, headerLength, w)
            || !TrySplit(fromKept, headerLength, a)
            || !TrySplit(original, headerLength, k)
            || w.Count != a.Count
            || w.Count != k.Count)
        {
            writer.Write(written);
            return;
        }
        for (int i = 0; i < w.Count; i++)
        {
            if (w[i].Type != a[i].Type || w[i].Type != k[i].Type)
            {
                writer.Write(written);
                return;
            }
        }
        var mix = new byte[Math.Max(written.Length, original.Length) + written.Length];
        int length = 0, taken = 0;
        for (int i = 0; i < w.Count; i++)
        {
            var now = written.Slice(w[i].Start, w[i].End - w[i].Start);
            var then = fromKept.AsSpan(a[i].Start, a[i].End - a[i].Start);
            var keptOne = original.Slice(k[i].Start, k[i].End - k[i].Start);
            bool same = now.SequenceEqual(then);
            var put = same ? keptOne : now;
            if (same && !keptOne.SequenceEqual(now)) taken++;
            if (length + put.Length > mix.Length) Array.Resize(ref mix, (length + put.Length) * 2);
            put.CopyTo(mix.AsSpan(length));
            length += put.Length;
        }
        if (taken == 0)
        {
            writer.Write(written);
            return;
        }
        // The mix must read back as the record: Mutagen's reader and writer give for it what the record gives
        var mixed = mix.AsSpan(0, length).ToArray();
        var fromMix = again(mixed);
        writer.Write(fromMix != null && written.SequenceEqual(fromMix) ? mixed : written);
    }
}

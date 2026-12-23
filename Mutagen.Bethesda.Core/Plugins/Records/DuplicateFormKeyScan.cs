using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Security.Cryptography;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records.Internals;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Finds records of one plugin that official Mutagen would refuse to read because they share a FormKey, from the
/// record headers only, when a plugin is opened for a full read (C204; DuplicateFormKeyOption.Refuse). Official refuses
/// two records of one type, both directly in a top-level group of that type (its group cache; two top-level groups of
/// one type are merged), with a RecordCollisionException where the group is read. This finds the same clashes, every one
/// of them, up front, and names both records. An overlay isn't scanned: official opens such a plugin and refuses only
/// the group, which the overlay does too. Records of different types, and records in nested groups (a cell's references, a
/// topic's responses, a world's cells), are read by official and are not refused here either (e.g. MissionsGalore.esm:
/// GLOB 03000869 and TMLM 02000869 are both read). Two stored FormIDs read as one FormKey when they are equal, or when
/// both read as the plugin itself in different forms (a full index and its FE/FD form, or a master index past the list).
/// Cost: only the headers of the top-level groups' own records are read; nested groups are skipped by their size.
/// A file checked once in a process isn't read again while its path, size, write time and the bytes at its start
/// and end stay the same.
/// </summary>
internal static class DuplicateFormKeyScan
{
    private const int BlockSize = 1 << 20;
    private const int FingerprintLength = 1 << 16;
    // A group header's type (0 for a top-level group) follows its signature, size and label, in every game
    private const int GroupTypeOffset = 12;

    // Plugins already checked in this process, by file (full path, size, last write time, a hash of its first and last
    // 64 KB) and the master counts the check depends on: null when clean, else the pairs
    private static readonly ConcurrentDictionary<string, IReadOnlyList<DuplicateFormKeyPair>?> Checked = new();

    /// <summary>
    /// Throws DuplicateFormKeyException naming every clashing pair, if the plugin file has any. A file checked before in
    /// this process (same path, size, write time and end bytes, same master counts) isn't read again.
    /// </summary>
    /// <param name="open">Opens the file</param>
    public static void ThrowIfAny(string path, IFileSystem fileSystem, Func<Stream> open, GameConstants constants,
        IReadOnlySeparatedMasterPackage package, ModKey modKey)
    {
        string? key = null;
        try
        {
            var info = fileSystem.FileInfo.New(path);
            using var stream = open();
            key = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Fingerprint(stream)}|{constants.Release}|{Signature(package)}";
        }
        catch (Exception)
        {
            // Not cached
        }
        if (key == null || !Checked.TryGetValue(key, out var pairs))
        {
            using var stream = open();
            pairs = Find(stream, constants, package);
            if (key != null) Checked[key] = pairs;
        }
        if (pairs != null) throw new DuplicateFormKeyException(modKey, pairs);
    }

    /// <summary>
    /// Throws DuplicateFormKeyException naming every clashing pair, if the plugin has any
    /// </summary>
    /// <param name="stream">The plugin, positioned anywhere; its position is restored</param>
    public static void ThrowIfAny(Stream stream, GameConstants constants, IReadOnlySeparatedMasterPackage package, ModKey modKey)
    {
        var start = stream.Position;
        try
        {
            if (Find(stream, constants, package) is { } pairs)
            {
                throw new DuplicateFormKeyException(modKey, pairs);
            }
        }
        finally
        {
            stream.Position = start;
        }
    }

    private static string Signature(IReadOnlySeparatedMasterPackage package) =>
        package is SeparatedMasterPackage separated ? separated.DuplicateKeySignature : $"N{package.Raw.Masters.Count}";

    // A file replaced with one of the same size and write time (a copy that keeps the time) is told apart by its bytes
    private static string Fingerprint(Stream stream)
    {
        var length = stream.Length;
        var head = (int)Math.Min(FingerprintLength, length);
        var tail = (int)Math.Min(FingerprintLength, length - head);
        var buffer = new byte[head + tail];
        stream.Position = 0;
        stream.ReadExactly(buffer, 0, head);
        stream.Position = length - tail;
        stream.ReadExactly(buffer, head, tail);
        return Convert.ToHexString(SHA256.HashData(buffer));
    }

    // The FormKey a stored FormID reads as, as a number: a master's FormID as stored, the plugin's own as 1 << 32 + its ID
    private static ulong Key(IReadOnlySeparatedMasterPackage package, uint raw)
    {
        if (package is SeparatedMasterPackage separated) return separated.DuplicateKey(raw);
        var masters = (uint)package.Raw.Masters.Count;
        return (raw >> 24) < masters ? raw : (1UL << 32) | (raw & FormID.FullIdMask);
    }

    /// <summary>
    /// The clashing pairs, or null
    /// </summary>
    private static IReadOnlyList<DuplicateFormKeyPair>? Find(Stream stream, GameConstants constants,
        IReadOnlySeparatedMasterPackage package)
    {
        var seen = new Dictionary<int, HashSet<ulong>>();
        HashSet<(int Type, ulong Key)>? clashing = null;
        TopLevelRecords(stream, constants, (type, raw, _) =>
        {
            var key = Key(package, raw);
            if (!seen.TryGetValue(type, out var set)) seen[type] = set = new HashSet<ulong>();
            if (!set.Add(key)) (clashing ??= new()).Add((type, key));
        });
        if (clashing == null) return null;

        var found = new List<(int Type, ulong Key, long Position, uint Raw)>();
        TopLevelRecords(stream, constants, (type, raw, position) =>
        {
            var key = Key(package, raw);
            if (clashing.Contains((type, key))) found.Add((type, key, position, raw));
        });
        var pairs = new List<DuplicateFormKeyPair>();
        foreach (var group in found.GroupBy(f => (f.Type, f.Key)))
        {
            var items = group.ToList();
            for (int i = 1; i < items.Count; i++)
            {
                var a = items[i - 1];
                var b = items[i];
                pairs.Add(new DuplicateFormKeyPair(
                    package.GetFormKey(new FormID(b.Raw), reference: false),
                    new RecordType(a.Type), EditorId(stream, constants, a.Position), a.Raw,
                    new RecordType(b.Type), EditorId(stream, constants, b.Position), b.Raw));
            }
        }
        return pairs;
    }

    /// <summary>
    /// Calls <paramref name="onRecord"/> (type, stored FormID, position) for each record that sits directly in a
    /// top-level group; nested groups are skipped by their size, unread
    /// </summary>
    private static void TopLevelRecords(Stream stream, GameConstants constants, Action<int, uint, long> onRecord)
    {
        var headerLength = constants.MajorConstants.HeaderLength;
        var groupHeaderLength = constants.GroupConstants.HeaderLength;
        var formIdOffset = constants.MajorConstants.FormIDLocationOffset;
        var length = stream.Length;
        var block = ArrayPool<byte>.Shared.Rent(BlockSize);
        long blockStart = 0;
        int blockLength = 0;
        // The header at pos, from the block (read again from pos when pos is outside it)
        Span<byte> Header(long pos, int count)
        {
            if (pos < blockStart || pos + count > blockStart + blockLength)
            {
                stream.Position = pos;
                blockStart = pos;
                var want = (int)Math.Min(BlockSize, length - pos);
                blockLength = stream.ReadAtLeast(block.AsSpan(0, want), Math.Min(want, count), throwOnEndOfStream: false);
                if (blockLength < count) return Span<byte>.Empty;
            }
            return block.AsSpan(checked((int)(pos - blockStart)), count);
        }
        try
        {
            var first = Header(0, headerLength);
            if (first.IsEmpty) return;
            var pos = headerLength + (long)BinaryPrimitives.ReadUInt32LittleEndian(first.Slice(4));
            while (pos + groupHeaderLength <= length)
            {
                var group = Header(pos, groupHeaderLength);
                if (group.IsEmpty) return;
                var size = BinaryPrimitives.ReadUInt32LittleEndian(group.Slice(4));
                if (BinaryPrimitives.ReadInt32LittleEndian(group) != RecordTypes.GRUP.TypeInt)
                {
                    // A record outside any group: not in a group cache
                    pos += headerLength + size;
                    continue;
                }
                var groupEnd = Math.Min(pos + size, length);
                if (groupEnd <= pos) return;
                var topLevel = BinaryPrimitives.ReadInt32LittleEndian(group.Slice(GroupTypeOffset)) == 0;
                var at = pos + groupHeaderLength;
                while (topLevel && at + headerLength <= groupEnd)
                {
                    var h = Header(at, headerLength);
                    if (h.IsEmpty) return;
                    var type = BinaryPrimitives.ReadInt32LittleEndian(h);
                    var recordSize = BinaryPrimitives.ReadUInt32LittleEndian(h.Slice(4));
                    if (type == RecordTypes.GRUP.TypeInt)
                    {
                        if (recordSize == 0) break;
                        at += recordSize;
                        continue;
                    }
                    onRecord(type, BinaryPrimitives.ReadUInt32LittleEndian(h.Slice(formIdOffset)), at);
                    at += headerLength + recordSize;
                }
                pos = groupEnd;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }
    }

    private static string? EditorId(Stream stream, GameConstants constants, long recordStart)
    {
        try
        {
            var headerLength = constants.MajorConstants.HeaderLength;
            stream.Position = recordStart;
            var header = new byte[headerLength];
            stream.ReadExactly(header);
            var size = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)));
            var flags = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
            var content = new byte[size];
            stream.ReadExactly(content);
            if ((flags & Constants.CompressedFlag) != 0 && content.Length >= 4)
            {
                using var z = new ZLibStream(new MemoryStream(content, 4, content.Length - 4), CompressionMode.Decompress);
                using var ms = new MemoryStream();
                z.CopyTo(ms);
                content = ms.ToArray();
            }
            var sub = constants.SubConstants.HeaderLength;
            if (content.Length >= sub && BinaryPrimitives.ReadInt32LittleEndian(content) == RecordTypes.EDID.TypeInt)
            {
                int len = BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(4));
                return System.Text.Encoding.ASCII.GetString(content, sub, Math.Max(0, Math.Min(len, content.Length - sub))).TrimEnd('\0');
            }
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

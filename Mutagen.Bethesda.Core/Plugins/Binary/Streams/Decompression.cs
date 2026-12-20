using System.Buffers.Binary;
using System.IO.Compression;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Meta;
using Noggog;
using Mutagen.Bethesda.Plugins.Internals;

namespace Mutagen.Bethesda.Plugins.Binary.Streams;

public static class Decompression
{
    public static byte[] Decompress(ReadOnlyMemorySlice<byte> bytes, uint uncompressedLength)
    {
        byte[] buf = new byte[checked((int)uncompressedLength)];
        Decompress(bytes, buf.AsSpan());
        return buf;
    }
    
    /// <summary>
    /// Unpacks a record's compressed content. Content that unpacks whole but ends in a wrong checksum is taken as it
    /// unpacks: FalloutNV.esm holds one such record (LAND 00150FC0, all 4,385 bytes of its three subrecords there, the 4
    /// checksum bytes after them wrong), and the game loads it. Only the checksum is passed over: the 2-byte header must
    /// name deflate with no preset dictionary, and the content must end exactly at the length the record states.
    /// Anything else still throws.
    /// </summary>
    public static void Decompress(ReadOnlyMemorySlice<byte> bytes, Span<byte> destination)
    {
        try
        {
            using var stream = new ZLibStream(new ByteMemorySliceStream(bytes), CompressionMode.Decompress);
            stream.ReadExactly(destination);
        }
        catch (InvalidDataException) when (bytes.Length > 2 && IsDeflateHeader(bytes.Span[0], bytes.Span[1]))
        {
            // The same bytes without the 2-byte header and the checksum's say
            using var stream = new DeflateStream(new ByteMemorySliceStream(bytes.Slice(2)), CompressionMode.Decompress);
            stream.ReadExactly(destination);
            var more = new byte[1];
            if (stream.Read(more) != 0)
            {
                throw new InvalidDataException("Compressed content unpacks past the length the record states, and its checksum is wrong");
            }
        }
    }

    // A zlib header: compression method 8 (deflate), no preset dictionary, the two bytes a multiple of 31
    private static bool IsDeflateHeader(byte cmf, byte flg)
    {
        return (cmf & 0x0F) == 8
            && (flg & 0x20) == 0
            && ((cmf << 8) | flg) % 31 == 0;
    }

    internal static ReadOnlyMemorySlice<byte> DecompressMajorRecordSpan(ReadOnlyMemorySlice<byte> slice, GameConstants meta)
    {
        var majorMeta = meta.MajorRecordHeader(slice);
        if (majorMeta.IsCompressed)
        {
            uint uncompressedLength = BinaryPrimitives.ReadUInt32LittleEndian(slice.Slice(majorMeta.HeaderLength));
            byte[] buf = new byte[majorMeta.HeaderLength + checked((int)uncompressedLength)];
            // Copy major meta bytes over
            slice.Span.Slice(0, majorMeta.HeaderLength).CopyTo(buf.AsSpan());
            // Set length bytes
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan().Slice(Constants.HeaderLength),
                uncompressedLength);
            // Copy uncompressed data over
            Decompress(slice.Slice(majorMeta.HeaderLength + 4),
                buf.AsSpan(majorMeta.HeaderLength, checked((int)uncompressedLength)));

            slice = new MemorySlice<byte>(buf);
        }

        return slice;
    }

    internal static OverlayStream DecompressStream(OverlayStream stream)
    {
        var majorMeta = stream.GetMajorRecordHeader();
        if (majorMeta.IsCompressed)
        {
            uint uncompressedLength =
                BinaryPrimitives.ReadUInt32LittleEndian(stream.RemainingSpan.Slice(majorMeta.HeaderLength));
            byte[] buf = new byte[majorMeta.HeaderLength + checked((int)uncompressedLength)];
            // Copy major meta bytes over
            stream.RemainingSpan.Slice(0, majorMeta.HeaderLength).CopyTo(buf.AsSpan());
            // Set length bytes
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan().Slice(Constants.HeaderLength),
                uncompressedLength);
            // Copy uncompressed data over
            Decompress(stream.RemainingMemory.Slice(majorMeta.HeaderLength + 4),
                buf.AsSpan(majorMeta.HeaderLength, checked((int)uncompressedLength)));

            stream.Position += checked((int)majorMeta.TotalLength);
            stream = new OverlayStream(buf, stream.MetaData);
        }

        return stream;
    }
}

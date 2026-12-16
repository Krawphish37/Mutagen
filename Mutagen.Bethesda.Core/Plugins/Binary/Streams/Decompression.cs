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
    /// checksum bytes after them wrong), and the game loads it. Content that doesn't unpack to the length the record
    /// states still throws.
    /// </summary>
    public static void Decompress(ReadOnlyMemorySlice<byte> bytes, Span<byte> destination)
    {
        try
        {
            using var stream = new ZLibStream(new ByteMemorySliceStream(bytes), CompressionMode.Decompress);
            stream.ReadExactly(destination);
        }
        catch (InvalidDataException) when (bytes.Length > 2)
        {
            // The same bytes without the 2-byte header and the checksum's say
            using var stream = new DeflateStream(new ByteMemorySliceStream(bytes.Slice(2)), CompressionMode.Decompress);
            stream.ReadExactly(destination);
        }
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

            var compressedContent = stream.RemainingMemory.Slice(majorMeta.HeaderLength, checked((int)majorMeta.ContentLength));
            stream.Position += checked((int)majorMeta.TotalLength);
            stream = new OverlayStream(buf, stream.MetaData)
            {
                // Kept to write back while the record is unchanged (Starfield)
                CompressedOriginal = stream.MetaData.Constants.KeepSubrecordOrder ? (ReadOnlyMemorySlice<byte>?)compressedContent : null
            };
        }

        return stream;
    }
}

using System.IO.Compression;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Binary;

// FalloutNV.esm's LAND 00150FC0: its compressed content unpacks whole, and the 4 checksum bytes after it are wrong.
public class DecompressionWrongChecksumTests
{
    private static byte[] Compress(byte[] content)
    {
        using var mem = new MemoryStream();
        using (var z = new ZLibStream(mem, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            z.Write(content);
        }
        return mem.ToArray();
    }

    private static byte[] Content() => Enumerable.Range(0, 4385).Select(i => (byte)(i * 7 % 251)).ToArray();

    [Fact]
    public void RightChecksum_ContentComesBack()
    {
        var content = Content();
        Decompression.Decompress(Compress(content), (uint)content.Length).ShouldBe(content);
    }

    [Fact]
    public void WrongChecksum_ContentComesBackAsItUnpacks()
    {
        var content = Content();
        var compressed = Compress(content);
        compressed[^1] ^= 0x08;
        compressed[^3] ^= 0x30;
        Decompression.Decompress(compressed, (uint)content.Length).ShouldBe(content);
    }

    [Fact]
    public void ContentCutShort_StillThrows()
    {
        var content = Content();
        var compressed = Compress(content);
        var cut = compressed.AsSpan(0, compressed.Length / 2).ToArray();
        Should.Throw<Exception>(() => Decompression.Decompress(cut, (uint)content.Length));
    }

    [Fact]
    public void ContentDamaged_StillThrows()
    {
        var content = Content();
        var compressed = Compress(content);
        for (int i = 10; i < 40; i++) compressed[i] ^= 0xFF;
        Should.Throw<Exception>(() => Decompression.Decompress(compressed, (uint)content.Length));
    }

    [Fact]
    public void WrongChecksum_NoZlibHeader_Throws()
    {
        var content = Content();
        var compressed = Compress(content);
        compressed[^1] ^= 0x08;
        compressed[0] = 0x79;
        Should.Throw<InvalidDataException>(() => Decompression.Decompress(compressed, (uint)content.Length));
    }
}

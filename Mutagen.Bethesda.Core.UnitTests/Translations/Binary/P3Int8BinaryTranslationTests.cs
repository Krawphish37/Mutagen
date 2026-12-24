using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Translations.Binary;

public class P3Int8BinaryTranslationTests
{
    private static byte[] Written(P3Int16 item)
    {
        var stream = new MemoryStream();
        using (var writer = new MutagenWriter(stream, GameConstants.SkyrimSE, dispose: false))
        {
            P3Int8BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, item);
        }
        return stream.ToArray();
    }

    private static P3Int16 Parsed(byte[] bytes)
    {
        using var stream = new MutagenBinaryReadStream(new MemoryStream(bytes), new ParsingMeta(GameConstants.SkyrimSE, ModKey.Null, null!));
        return P3Int8BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(new MutagenFrame(stream));
    }

    [Theory]
    [InlineData(86, -73, 56, new byte[] { 0x56, 0xB7, 0x38 })]
    [InlineData(-128, 0, 127, new byte[] { 0x80, 0x00, 0x7F })]
    public void ThreeSignedBytes(short x, short y, short z, byte[] bytes)
    {
        var item = new P3Int16(x, y, z);
        Written(item).ShouldBe(bytes);
        Parsed(bytes).ShouldBe(item);
        P3Int8BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Read(bytes).ShouldBe(item);
    }

    [Theory]
    [InlineData(128, 0, 0)]
    [InlineData(0, -129, 0)]
    [InlineData(0, 0, 256)]
    public void NumberThatNoSignedByteHolds_IsRefused(short x, short y, short z)
    {
        Should.Throw<OverflowException>(() => Written(new P3Int16(x, y, z))).Message.ShouldContain($"{x}, {y}, {z}");
    }

    [Fact]
    public void ExpectedLength_IsWhatIsWritten()
    {
        P3Int8BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.ExpectedLength.ShouldBe(3);
        P3Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.ExpectedLength.ShouldBe(6);
    }
}

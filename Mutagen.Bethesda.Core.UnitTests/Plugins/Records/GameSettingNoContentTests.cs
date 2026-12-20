using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records;

// A game setting takes its type from the first letter of its name. One flagged deleted is written with no content,
// so it has no name; the games pass over such a record. Found by the edit sweep on Fallout 3 / New Vegas.
public class GameSettingNoContentTests
{
    private static byte[] Record(GameRelease release, byte[] content, uint flags = 0)
    {
        var meta = GameConstants.Get(release);
        var bytes = new byte[meta.MajorConstants.HeaderLength + content.Length];
        Encoding.ASCII.GetBytes("GMST").CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)content.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 0x123456);
        content.CopyTo(bytes, meta.MajorConstants.HeaderLength);
        return bytes;
    }

    private static byte[] Subrecord(string type, byte[] content)
    {
        var bytes = new byte[6 + content.Length];
        Encoding.ASCII.GetBytes(type).CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)content.Length);
        content.CopyTo(bytes, 6);
        return bytes;
    }

    private static byte[] Name(string name) => Subrecord("EDID", Encoding.ASCII.GetBytes(name + "\0"));

    [Theory]
    [InlineData(GameRelease.Oblivion)]
    [InlineData(GameRelease.Fallout3)]
    [InlineData(GameRelease.FalloutNV)]
    [InlineData(GameRelease.SkyrimSE)]
    [InlineData(GameRelease.Fallout4)]
    [InlineData(GameRelease.Starfield)]
    public void NoContent_IsReadAsAWholeNumberSetting(GameRelease release)
    {
        var got = GameSettingUtility.GetGameSettingType(Record(release, [], flags: 0x20), GameConstants.Get(release));
        got.Succeeded.ShouldBeTrue();
        got.Value.ShouldBe(GameSettingType.Int);
    }

    [Theory]
    [InlineData("fJumpHeight", GameSettingType.Float)]
    [InlineData("iMaxLevel", GameSettingType.Int)]
    [InlineData("sOk", GameSettingType.String)]
    public void WithAName_TheTypeIsItsFirstLetter(string name, GameSettingType type)
    {
        var got = GameSettingUtility.GetGameSettingType(Record(GameRelease.Fallout3, Name(name)), GameConstants.Get(GameRelease.Fallout3));
        got.Value.ShouldBe(type);
    }

    [Fact]
    public void Compressed_TheNameIsFoundInTheUnpackedContent()
    {
        var content = Name("fJumpHeight");
        using var mem = new MemoryStream();
        mem.Write(BitConverter.GetBytes((uint)content.Length));
        using (var z = new ZLibStream(mem, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            z.Write(content);
        }
        var got = GameSettingUtility.GetGameSettingType(Record(GameRelease.Fallout3, mem.ToArray(), flags: 0x00040000), GameConstants.Get(GameRelease.Fallout3));
        got.Value.ShouldBe(GameSettingType.Float);
    }

    [Fact]
    public void ContentWithoutAName_IsStillRefused()
    {
        var record = Record(GameRelease.Fallout3, Subrecord("DATA", new byte[4]));
        Should.Throw<Exception>(() => GameSettingUtility.GetGameSettingType(record, GameConstants.Get(GameRelease.Fallout3)));
    }
}

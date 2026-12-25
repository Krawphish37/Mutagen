using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Starfield;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Starfield;

public class LocationTargetRadiusTests
{
    private static readonly ModKey TestModKey = new("Test", ModType.Plugin);

    private static ParsingMeta Meta() =>
        new(GameConstants.Starfield, TestModKey, SeparatedMasterPackage.NotSeparate(new MasterReferenceCollection(TestModKey)));

    private static byte[] Location(uint radius)
    {
        var bytes = new byte[16];
        bytes[0] = (byte)LocationTargetRadius.LocationType.NearSelf;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), radius);
        return bytes;
    }

    private static ILocationTargetRadiusGetter[] Both(byte[] bytes) =>
    [
        LocationTargetRadius.CreateFromBinary(new MutagenFrame(new MutagenMemoryReadStream(bytes, Meta()))),
        LocationTargetRadiusBinaryOverlay.LocationTargetRadiusFactory(bytes, new BinaryOverlayFactoryPackage(Meta())),
    ];

    private static byte[] Write(ILocationTargetRadiusGetter item)
    {
        var masters = new MasterReferenceCollection(TestModKey);
        var bundle = new WritingBundle(GameConstants.Starfield)
        {
            MasterReferences = masters,
            SeparatedMasterPackage = SeparatedMasterPackage.NotSeparate(masters),
        };
        var stream = new MemoryStream();
        using (var writer = new MutagenWriter(stream, bundle, dispose: false))
        {
            item.WriteToBinary(writer);
        }
        return stream.ToArray();
    }

    [Theory]
    // 021E76:Starfield.esm
    [InlineData(1000u, 1000f, true)]
    [InlineData(1u, 1f, true)]
    [InlineData(0x800000u, 8388608f, true)]
    [InlineData(0u, 0f, false)]
    [InlineData(0x447A0000u, 1000f, false)]
    public void Radius_ReadsAndKeepsHowItIsStored(uint stored, float radius, bool asInteger)
    {
        var bytes = Location(stored);

        foreach (var item in Both(bytes))
        {
            item.Radius.ShouldBe(radius);
            item.RadiusStoredAsInteger.ShouldBe(asInteger);
            Write(item).ShouldBe(bytes);
            Write(item.DeepCopy()).ShouldBe(bytes);
        }
    }

    // Too large for a decimal to hold every one: left as the tiny decimal it is
    [Fact]
    public void Radius_PastTheLargestInteger_KeepsItsBytes()
    {
        var bytes = Location(0x800001u);

        foreach (var item in Both(bytes))
        {
            item.RadiusStoredAsInteger.ShouldBeFalse();
            Write(item).ShouldBe(bytes);
        }
    }

    [Theory]
    [InlineData(500f, false, 0x43FA0000u)]
    [InlineData(500f, true, 500u)]
    [InlineData(0.5f, true, 0x3F000000u)]
    [InlineData(-1f, true, 0xBF800000u)]
    [InlineData(16777216f, true, 0x4B800000u)]
    public void Radius_SetByAProgram(float radius, bool asInteger, uint stored)
    {
        var item = LocationTargetRadius.CreateFromBinary(new MutagenFrame(new MutagenMemoryReadStream(Location(1000), Meta())));

        item.Radius = radius;
        item.RadiusStoredAsInteger.ShouldBeFalse();
        item.RadiusStoredAsInteger = asInteger;

        Write(item).ShouldBe(Location(stored));
    }
}

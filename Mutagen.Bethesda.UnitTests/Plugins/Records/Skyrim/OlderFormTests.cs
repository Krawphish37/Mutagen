using System.Buffers.Binary;
using System.Drawing;
using System.Text;
using Shouldly;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;
using Xunit;
using SkyrimConstants = Mutagen.Bethesda.Skyrim.Constants;

namespace Mutagen.Bethesda.UnitTests.Plugins.Records.Skyrim;

/// <summary>
/// The older forms of Skyrim.esm's records: both readers give them in the fields of today, and an untouched record is
/// written back as it was. The bytes are those of the real records named in each test
/// </summary>
public class OlderFormTests
{
    private static readonly MasterReferenceCollection Masters = new(SkyrimConstants.Skyrim);

    private static ParsingMeta Meta() => new(GameConstants.SkyrimSE, SkyrimConstants.Skyrim, SeparatedMasterPackage.NotSeparate(Masters));

    private static byte[] Hex(string hex) => Convert.FromHexString(hex.Replace(" ", null));

    private static byte[] Text(string text) => Encoding.ASCII.GetBytes(text + "\0");

    private static byte[] Record(string type, ushort formVersion, params (string Type, byte[] Content)[] subrecords)
    {
        var content = new MemoryStream();
        foreach (var (subrecord, data) in subrecords)
        {
            content.Write(Encoding.ASCII.GetBytes(subrecord));
            content.Write(BitConverter.GetBytes(checked((ushort)data.Length)));
            content.Write(data);
        }
        var header = new byte[GameConstants.SkyrimSE.MajorConstants.HeaderLength];
        Encoding.ASCII.GetBytes(type).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), checked((uint)content.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(20), formVersion);
        return [.. header, .. content.ToArray()];
    }

    private static T Deep<T>(byte[] bytes, Func<MutagenFrame, T> create)
    {
        using var reader = new MutagenBinaryReadStream(new MemoryStream(bytes), Meta());
        return create(new MutagenFrame(reader));
    }

    private static BinaryOverlayFactoryPackage Package() => new(Meta());

    private static byte[] Write(IMajorRecordGetter item)
    {
        var stream = new MemoryStream();
        using (var writer = new MutagenWriter(
                   stream,
                   new WritingBundle(GameConstants.SkyrimSE)
                   {
                       MasterReferences = Masters,
                       SeparatedMasterPackage = SeparatedMasterPackage.NotSeparate(Masters),
                   }))
        {
            item.WriteToBinary(writer);
        }
        return stream.ToArray();
    }

    private static readonly byte[] UstengravLargeTest = Hex(
        "06025300 02119300 3C5B4D00 00803B44 00A00C46 00000000 5A000000 0000803F 00000000 3333333F"
        + "33291D00 2A291A00 2F2A1C00 2F271C00 16130C00 5C513800 67BFE000 6666663F");

    // 0007545E
    [Fact]
    public void LightingTemplateOf72Bytes()
    {
        var bytes = Record("LGTM", 31, ("DATA", UstengravLargeTest));
        foreach (var item in new[]
                 {
                     Deep<ILightingTemplateGetter>(bytes, f => LightingTemplate.CreateFromBinary(f)),
                     LightingTemplateBinaryOverlay.LightingTemplateFactory(bytes, Package()),
                 })
        {
            item.FogFarColor.ToArgb().ShouldBe(Color.FromArgb(0, 0x67, 0xBF, 0xE0).ToArgb());
            item.FogMax.ShouldBe(0.9f);
            item.AmbientColors.Specular.ToArgb().ShouldBe(0);
            Write(item).ShouldBe(bytes);
            Write(item.DeepCopy()).ShouldBe(bytes);
        }
    }

    [Fact]
    public void LightingTemplateOf72Bytes_WhatItHasNoPlaceFor()
    {
        var item = Deep(Record("LGTM", 31, ("DATA", UstengravLargeTest)), f => LightingTemplate.CreateFromBinary(f));
        item.FogMax = 0.5f;
        Write(item).ShouldBe(Record("LGTM", 31, ("DATA", [.. UstengravLargeTest[..68], .. BitConverter.GetBytes(0.5f)])));
        item.LightFadeEndDistance = 100;
        var written = Write(item);
        written.Length.ShouldBe(GameConstants.SkyrimSE.MajorConstants.HeaderLength + 6 + 92);
        var again = Deep(written, f => LightingTemplate.CreateFromBinary(f));
        again.FogFarColor.ToArgb().ShouldBe(Color.FromArgb(0, 0x67, 0xBF, 0xE0).ToArgb());
        again.FogMax.ShouldBe(0.5f);
        again.LightFadeEndDistance.ShouldBe(100);
    }

    // 00067E8F
    [Fact]
    public void DialogFlagsInData()
    {
        var bytes = Record("INFO", 26, ("DATA", Hex("0700 0200 ABAAAA3C")), ("CNAM", [0]));
        foreach (var item in new[]
                 {
                     Deep<IDialogResponsesGetter>(bytes, f => DialogResponses.CreateFromBinary(f)),
                     DialogResponsesBinaryOverlay.DialogResponsesFactory(bytes, Package()),
                 })
        {
            var flags = item.Flags.ShouldNotBeNull();
            flags.Flags.ShouldBe(DialogResponses.Flag.Random);
            flags.ResetHours.ShouldBe(0.5f);
            flags.Unknown.ShouldBe((ushort)7);
            Write(item).ShouldBe(bytes);
            Write(item.DeepCopy()).ShouldBe(bytes);
        }
    }

    [Fact]
    public void DialogFlagsInEnam()
    {
        var bytes = Record("INFO", 31, ("ENAM", Hex("0100 5505")), ("CNAM", [0]));
        foreach (var item in new[]
                 {
                     Deep<IDialogResponsesGetter>(bytes, f => DialogResponses.CreateFromBinary(f)),
                     DialogResponsesBinaryOverlay.DialogResponsesFactory(bytes, Package()),
                 })
        {
            item.Flags.ShouldNotBeNull().Unknown.ShouldBeNull();
            Write(item).ShouldBe(bytes);
        }
    }

    // 0004D2A4
    [Fact]
    public void SoundLoopInFnam()
    {
        var bytes = Record("SNDR", 34, ("FNAM", Hex("11000000")), ("BNAM", new byte[6]));
        foreach (var item in new[]
                 {
                     Deep<ISoundDescriptorGetter>(bytes, f => SoundDescriptor.CreateFromBinary(f)),
                     SoundDescriptorBinaryOverlay.SoundDescriptorFactory(bytes, Package()),
                 })
        {
            var loop = item.LoopAndRumble.ShouldNotBeNull();
            loop.Unknown.ShouldBe((byte)1);
            loop.Loop.ShouldBe(SoundDescriptor.LoopType.Loop);
            Write(item).ShouldBe(bytes);
            var copy = item.DeepCopy();
            Write(copy).ShouldBe(bytes);
            copy.LoopAndRumble!.RumbleValues = 0x20;
            Write(copy).ShouldBe(Record("SNDR", 34, ("LNAM", Hex("01080020")), ("BNAM", new byte[6])));
        }
    }

    // 000B4247
    [Fact]
    public void SoundOutputInFnamAndSnam()
    {
        var bytes = Record("SOPM", 30,
            ("FNAM", Hex("01000000")), ("MNAM", Hex("01000000")), ("CNAM", Hex("02000000")),
            ("SNAM", Hex("6400002864006400 0064002800640064")));
        foreach (var item in new[]
                 {
                     Deep<ISoundOutputModelGetter>(bytes, f => SoundOutputModel.CreateFromBinary(f)),
                     SoundOutputModelBinaryOverlay.SoundOutputModelFactory(bytes, Package()),
                 })
        {
            item.Data.ShouldNotBeNull().Flags.ShouldBe(SoundOutputModel.Flag.AttenuatesWithDistance);
            var channels = item.OutputChannels.ShouldNotBeNull();
            channels.Channel1.L.ShouldBe((byte)100);
            channels.Channel2.R.ShouldBe((byte)100);
            channels.Channel2.LFE.ShouldBe((byte)40);
            Write(item).ShouldBe(bytes);
            Write(item.DeepCopy()).ShouldBe(bytes);
        }
    }

    // 0002E7AB
    [Fact]
    public void WeatherCloudsBeforeFormVersion35()
    {
        var bytes = Record("WTHR", 31,
            ("DNAM", Text("Sky\\A.dds")), ("CNAM", Text("Sky\\B.dds")), ("ANAM", Text("Sky\\C.dds")), ("BNAM", Text("Sky\\D.dds")),
            ("ONAM", Hex("2600004C")));
        foreach (var item in new[]
                 {
                     Deep<IWeatherGetter>(bytes, f => Weather.CreateFromBinary(f)),
                     WeatherBinaryOverlay.WeatherFactory(bytes, Package()),
                 })
        {
            item.CloudTextures.Take(5).Select(t => t?.GivenPath).ShouldBe(["Sky\\A.dds", "Sky\\B.dds", "Sky\\C.dds", "Sky\\D.dds", null]);
            // What Update.esm holds for the same weather: 92 and A5
            item.Clouds[0].YSpeed.ShouldBe(WeatherBinaryCreateTranslation.ConvertToSpeed(0x92));
            item.Clouds[3].YSpeed.ShouldBe(WeatherBinaryCreateTranslation.ConvertToSpeed(0xA5));
            item.Clouds[4].YSpeed.ShouldBeNull();
        }
    }

    // 00000160
    [Fact]
    public void ImageSpaceInOnePiece()
    {
        var bytes = Record("IMGS", 15, ("ENAM", Hex(
            "00004040 0000E040 9A99193F 0000003F 9A99193E 6666E63F 0000C03F"
            + "6666663F 0000C03F CDCC8C3F 00000000 00000000 00000000 00000000")));
        foreach (var item in new[]
                 {
                     Deep<IImageSpaceGetter>(bytes, f => ImageSpace.CreateFromBinary(f)),
                     ImageSpaceBinaryOverlay.ImageSpaceFactory(bytes, Package()),
                 })
        {
            item.Hdr.ShouldNotBeNull().SunlightScale.ShouldBe(1.8f);
            item.Cinematic.ShouldNotBeNull().Contrast.ShouldBe(1.1f);
            item.Tint.ShouldNotBeNull().Amount.ShouldBe(0);
            Write(item).ShouldBe(bytes);
            Write(item.DeepCopy()).ShouldBe(bytes);
        }
    }

    // 0004C6CE: 308 to 344 bytes end before Flags
    [Fact]
    public void EffectShaderThatEndsBeforeItsFlags()
    {
        var data = new byte[344];
        data[0] = 8;
        var bytes = Record("EFSH", 24, ("DATA", data));
        foreach (var item in new[]
                 {
                     Deep<IEffectShaderGetter>(bytes, f => EffectShader.CreateFromBinary(f)),
                     EffectShaderBinaryOverlay.EffectShaderFactory(bytes, Package()),
                 })
        {
            item.Flags.ShouldBe(EffectShader.Flag.NoParticleShader);
            item.Unknown.ShouldBe((byte)8);
            Write(item).ShouldBe(bytes);
            var copy = item.DeepCopy();
            Write(copy).ShouldBe(bytes);
            copy.ColorScale = 2;
            Deep(Write(copy), f => EffectShader.CreateFromBinary(f)).Flags.ShouldBe(EffectShader.Flag.NoParticleShader);
        }
    }
}

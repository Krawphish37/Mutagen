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

    // As an override in a plugin that has Skyrim.esm as its master: unread subrecords stay behind
    private static byte[] WriteToAnother(IMajorRecordGetter item)
    {
        var stream = new MemoryStream();
        var masters = new MasterReferenceCollection("Patch.esp", [new MasterReference { Master = SkyrimConstants.Skyrim }]);
        using (var writer = new MutagenWriter(
                   stream,
                   new WritingBundle(GameConstants.SkyrimSE)
                   {
                       MasterReferences = masters,
                       SeparatedMasterPackage = SeparatedMasterPackage.NotSeparate(masters),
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
            var copy = item.DeepCopy();
            Write(copy).ShouldBe(bytes);
            // Every line above form version 31 holds ENAM
            copy.FormVersion = 44;
            Write(copy).ShouldBe(Record("INFO", 44, ("ENAM", Hex("0200 5505")), ("CNAM", [0])));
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
        var kind = ("CNAM", Hex("0A54EF1E")); // The standard kind; all installed sounds have one
        var bytes = Record("SNDR", 34, kind, ("FNAM", Hex("11000000")), ("BNAM", new byte[6]));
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
            Write(copy).ShouldBe(Record("SNDR", 34, kind, ("LNAM", Hex("01080020")), ("BNAM", new byte[6])));
            // Every sound above form version 34 holds LNAM
            copy.LoopAndRumble.RumbleValues = 0;
            copy.FormVersion = 44;
            Write(copy).ShouldBe(Record("SNDR", 44, kind, ("LNAM", Hex("01080000")), ("BNAM", new byte[6])));
        }
    }

    // No installed record: the older subrecord in a later form version. Its values are there, and the subrecord goes back into its plugin
    // until a program changes them. Another plugin gets today's
    [Fact]
    public void OlderSubrecordsInLaterFormVersions()
    {
        var kind = ("CNAM", Hex("0A54EF1E"));
        var line = Record("INFO", 44, ("DATA", Hex("0700 0200 ABAAAA3C")), ("CNAM", [0]));
        foreach (var item in new[]
                 {
                     Deep<IDialogResponsesGetter>(line, f => DialogResponses.CreateFromBinary(f)),
                     DialogResponsesBinaryOverlay.DialogResponsesFactory(line, Package()),
                 })
        {
            item.Flags.ShouldNotBeNull().Flags.ShouldBe(DialogResponses.Flag.Random);
            item.Flags.ResetHours.ShouldBe(0.5f);
            Write(item).ShouldBe(line);
            var copy = item.DeepCopy();
            Write(copy).ShouldBe(line);
            WriteToAnother(copy).ShouldBe(Record("INFO", 44, ("ENAM", Hex("0200 5505")), ("CNAM", [0])));
            copy.Flags!.Flags = DialogResponses.Flag.Goodbye;
            var again = Write(copy);
            Deep(again, f => DialogResponses.CreateFromBinary(f)).Flags!.Flags.ShouldBe(DialogResponses.Flag.Goodbye);
            DialogResponsesBinaryOverlay.DialogResponsesFactory(again, Package()).Flags!.Flags.ShouldBe(DialogResponses.Flag.Goodbye);
        }

        var sound = Record("SNDR", 44, kind, ("FNAM", Hex("11000000")), ("BNAM", new byte[6]));
        foreach (var item in new[]
                 {
                     Deep<ISoundDescriptorGetter>(sound, f => SoundDescriptor.CreateFromBinary(f)),
                     SoundDescriptorBinaryOverlay.SoundDescriptorFactory(sound, Package()),
                 })
        {
            item.LoopAndRumble.ShouldNotBeNull().Loop.ShouldBe(SoundDescriptor.LoopType.Loop);
            Write(item).ShouldBe(sound);
            var copy = item.DeepCopy();
            Write(copy).ShouldBe(sound);
            WriteToAnother(copy).ShouldBe(Record("SNDR", 44, kind, ("LNAM", Hex("01080000")), ("BNAM", new byte[6])));
            copy.LoopAndRumble!.Loop = SoundDescriptor.LoopType.EnvelopeSlow;
            var again = Write(copy);
            Deep(again, f => SoundDescriptor.CreateFromBinary(f)).LoopAndRumble!.Loop.ShouldBe(SoundDescriptor.LoopType.EnvelopeSlow);
            SoundDescriptorBinaryOverlay.SoundDescriptorFactory(again, Package()).LoopAndRumble!.Loop.ShouldBe(SoundDescriptor.LoopType.EnvelopeSlow);
        }
    }

    // Both subrecords in one record: in a later form version today's counts, wherever it stands
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BothSubrecordsInLaterFormVersions(bool olderFirst)
    {
        var older = ("DATA", Hex("0700 0200 ABAAAA3C"));
        var today = ("ENAM", Hex("0100 5505"));
        var bytes = Record("INFO", 44, olderFirst ? older : today, olderFirst ? today : older, ("CNAM", [0]));
        foreach (var item in new[]
                 {
                     Deep<IDialogResponsesGetter>(bytes, f => DialogResponses.CreateFromBinary(f)),
                     DialogResponsesBinaryOverlay.DialogResponsesFactory(bytes, Package()),
                 })
        {
            item.Flags.ShouldNotBeNull().Flags.ShouldBe(DialogResponses.Flag.Goodbye);
            item.Flags.Unknown.ShouldBeNull();
            Write(item).ShouldBe(bytes);
        }
    }

    private const string EnamOf160 = "00004040 0000E040 9A99193F 0000003F 9A99193E 6666E63F 0000C03F 6666663F 0000C03F CDCC8C3F 00000000 00000000 00000000 00000000";
    private const string TodaysHdrOf160 = "00004040 0000E040 9A99193F 0000003F 9A99193E 9A99193E 6666E63F 0000C03F 00000000";

    // The same for an output model's FNAM and SNAM (0008F3E3) and an image space's ENAM (00000160)
    [Fact]
    public void OlderSubrecordsInLaterFormVersions_OutputModelAndImageSpace()
    {
        var kind = ("MNAM", Hex("01000000"));
        var rows = "6400000064006400 0064000000640064";
        var model = Record("SOPM", 31, ("FNAM", Hex("01000000")), kind, ("SNAM", Hex(rows)));
        foreach (var item in new[]
                 {
                     Deep<ISoundOutputModelGetter>(model, f => SoundOutputModel.CreateFromBinary(f)),
                     SoundOutputModelBinaryOverlay.SoundOutputModelFactory(model, Package()),
                 })
        {
            item.Data.ShouldNotBeNull().Flags.ShouldBe(SoundOutputModel.Flag.AttenuatesWithDistance);
            item.OutputChannels.ShouldNotBeNull().Channel2.R.ShouldBe((byte)100);
            Write(item).ShouldBe(model);
            var copy = item.DeepCopy();
            Write(copy).ShouldBe(model);
            WriteToAnother(copy).ShouldBe(Record("SOPM", 31, ("NAM1", Hex("01000000")), kind, ("ONAM", Hex("0000000000000000" + rows))));
            copy.OutputChannels!.Channel0.L = 5;
            var again = Write(copy);
            Deep(again, f => SoundOutputModel.CreateFromBinary(f)).OutputChannels!.Channel0.L.ShouldBe((byte)5);
            SoundOutputModelBinaryOverlay.SoundOutputModelFactory(again, Package()).OutputChannels!.Channel0.L.ShouldBe((byte)5);
        }

        var space = Record("IMGS", 16, ("ENAM", Hex(EnamOf160)));
        foreach (var item in new[]
                 {
                     Deep<IImageSpaceGetter>(space, f => ImageSpace.CreateFromBinary(f)),
                     ImageSpaceBinaryOverlay.ImageSpaceFactory(space, Package()),
                 })
        {
            item.Hdr.ShouldNotBeNull().SunlightScale.ShouldBe(1.8f);
            item.Cinematic.ShouldNotBeNull().Contrast.ShouldBe(1.1f);
            item.Tint.ShouldNotBeNull();
            Write(item).ShouldBe(space);
            var copy = item.DeepCopy();
            Write(copy).ShouldBe(space);
            WriteToAnother(copy).ShouldBe(Record("IMGS", 16,
                ("HNAM", Hex(TodaysHdrOf160)), ("CNAM", Hex("6666663F 0000C03F CDCC8C3F")), ("TNAM", new byte[16])));
            copy.Hdr!.SunlightScale = MathF.BitIncrement(1.8f);
            var again = Write(copy);
            Deep(again, f => ImageSpace.CreateFromBinary(f)).Hdr!.SunlightScale.ShouldBe(MathF.BitIncrement(1.8f));
            ImageSpaceBinaryOverlay.ImageSpaceFactory(again, Package()).Hdr!.SunlightScale.ShouldBe(MathF.BitIncrement(1.8f));
        }
    }

    // Both forms with the same values: neither is dropped, in any form version
    [Theory]
    [InlineData(15, true)]
    [InlineData(15, false)]
    [InlineData(44, true)]
    [InlineData(44, false)]
    public void BothFormsWithTheSameValues(ushort formVersion, bool olderFirst)
    {
        (string, byte[])[] Pair((string, byte[]) older, params (string, byte[])[] today) => olderFirst ? [older, .. today] : [.. today, older];
        var model = Record("SOPM", formVersion, Pair(("FNAM", Hex("01000000")), ("NAM1", Hex("01000000"))));
        var space = Record("IMGS", formVersion, Pair(("ENAM", Hex(EnamOf160)),
            ("HNAM", Hex(TodaysHdrOf160)), ("CNAM", Hex("6666663F 0000C03F CDCC8C3F")), ("TNAM", new byte[16])));
        foreach (var (bytes, item) in new (byte[], IMajorRecordGetter)[]
                 {
                     (model, Deep(model, f => SoundOutputModel.CreateFromBinary(f))),
                     (model, SoundOutputModelBinaryOverlay.SoundOutputModelFactory(model, Package())),
                     (space, Deep(space, f => ImageSpace.CreateFromBinary(f))),
                     (space, ImageSpaceBinaryOverlay.ImageSpaceFactory(space, Package())),
                 })
        {
            Write(item).ShouldBe(bytes);
            Write(item.DeepCopy()).ShouldBe(bytes);
        }
    }

    // What is read by hand is named under its field, in both forms
    [Theory]
    [InlineData("INFO", 31, "ENAM", "01005505", "Flags.Flags+0:2 Flags.ResetHours+2:2")]
    [InlineData("INFO", 26, "DATA", "07000200ABAAAA3C", "Flags.Unknown+0:2 Flags.Flags+2:2 Flags.ResetHours+4:4")]
    [InlineData("SNDR", 44, "LNAM", "01080020", "LoopAndRumble.Unknown+0:1 LoopAndRumble.Loop+1:1 LoopAndRumble.Unknown2+2:1 LoopAndRumble.RumbleValues+3:1")]
    [InlineData("SNDR", 34, "FNAM", "11000000", "LoopAndRumble.Unknown+0:4 LoopAndRumble.Loop+0:4 Unknown+0:4")]
    public void ValuePositions(string type, ushort formVersion, string subrecord, string hex, string expected)
    {
        var bytes = Record(type, formVersion, (subrecord, Hex(hex)));
        IMajorRecordGetter item = type == "INFO"
            ? DialogResponsesBinaryOverlay.DialogResponsesFactory(bytes, Package())
            : SoundDescriptorBinaryOverlay.SoundDescriptorFactory(bytes, Package());
        string.Join(" ", item.GetValuePositions().Positions
                .Where(p => p.Kind == ValuePositionKind.Value && p.Subrecord?.Type == subrecord)
                .Select(p => $"{p.Path}+{p.Offset}:{p.Length}"))
            .ShouldBe(expected);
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

    // No installed shader: official reads a DATA that ends anywhere, and both its halves of the last number are 0 then
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(397)]
    [InlineData(398)]
    [InlineData(399)]
    public void EffectShaderThatEndsInsideItsData(int length)
    {
        var data = new byte[length];
        if (length > 396) data[396] = 5;
        var bytes = Record("EFSH", 44, ("DATA", data), ("NAM8", Text("A.dds")));
        var read = new[]
        {
            Deep<IEffectShaderGetter>(bytes, f => EffectShader.CreateFromBinary(f)),
            EffectShaderBinaryOverlay.EffectShaderFactory(bytes, Package()),
        };
        foreach (var item in read)
        {
            item.SceneGraphEmitDepthLimit.ShouldBe((ushort)(length >= 398 ? 5 : 0));
            item.Unknown2.ToArray().ShouldBe(new byte[3]);
            item.Unknown3.ToArray().ShouldBe(new byte[2]);
            item.MembranePaletteTexture.ShouldNotBeNull();
        }
        foreach (var item in read)
        {
            Deep(Write(item), f => EffectShader.CreateFromBinary(f)).SceneGraphEmitDepthLimit.ShouldBe(item.SceneGraphEmitDepthLimit);
        }
    }

    // 0002E1CD: form version 25, 396 bytes, nothing in Flags' place
    [Fact]
    public void EffectShaderWithItsFlagsInTheFirstByte()
    {
        var data = new byte[396];
        data[0] = 0x0C;
        var bytes = Record("EFSH", 25, ("DATA", data));
        foreach (var item in new[]
                 {
                     Deep<IEffectShaderGetter>(bytes, f => EffectShader.CreateFromBinary(f)),
                     EffectShaderBinaryOverlay.EffectShaderFactory(bytes, Package()),
                 })
        {
            item.Flags.ShouldBe(EffectShader.Flag.NoParticleShader | EffectShader.Flag.MembraneGrayscaleAlpha);
            item.Unknown.ShouldBe((byte)0x0C);
            Write(item).ShouldBe(bytes);
            var copy = item.DeepCopy();
            Write(copy).ShouldBe(bytes);
            copy.Flags = EffectShader.Flag.EdgeEffectInverse;
            Deep(Write(copy), f => EffectShader.CreateFromBinary(f)).Flags.ShouldBe(EffectShader.Flag.EdgeEffectInverse);
            copy.Flags = 0;
            Deep(Write(copy), f => EffectShader.CreateFromBinary(f)).Flags.ShouldBe((EffectShader.Flag)0);
        }
    }

    // From form version 26 on the first byte doesn't count: Dragonborn.esm has 3 shaders with 08 there and 0 in Flags
    [Fact]
    public void EffectShaderFirstByteOfLaterFormVersions()
    {
        var data = new byte[400];
        data[0] = 8;
        var bytes = Record("EFSH", 43, ("DATA", data));
        foreach (var item in new[]
                 {
                     Deep<IEffectShaderGetter>(bytes, f => EffectShader.CreateFromBinary(f)),
                     EffectShaderBinaryOverlay.EffectShaderFactory(bytes, Package()),
                 })
        {
            item.Flags.ShouldBe((EffectShader.Flag)0);
            item.Unknown.ShouldBe((byte)8);
            Write(item).ShouldBe(bytes);
        }
    }
}

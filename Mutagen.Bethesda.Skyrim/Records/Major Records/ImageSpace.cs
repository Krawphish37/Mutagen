using Mutagen.Bethesda.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim.Internals;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

/// <summary>
/// The older form of an image space: ENAM, 14 decimals, on 2 records of Skyrim.esm (00000160 and 00000161, form version
/// 15), which hold none of HNAM, CNAM and TNAM; the other 514 of the installed plugins hold all three and no ENAM. In
/// order: Hdr without its last value, and with one number for ReceiveBloomThreshold and White; Cinematic; Tint. It is the
/// order in which Fallout 4's ImageSpace reads its ENAM. Fallout4.esm holds 00000160 saved again in today's form, with blur
/// radius 7, sunlight scale 1.8, sky scale 1.5, cinematic 0.9, 1.5, 1.1 and tint 0, 0, 0, 0, each in the place this gives.
///
/// Both readers give it as Hdr, Cinematic and Tint. A record of form version 15 is written in the older form when that
/// holds everything that is set. The third record of that version (00012FD8) has HNAM with 0.2 and 0.9 as
/// ReceiveBloomThreshold and White, so it stays in today's form.
/// </summary>
internal static class OlderImageSpace
{
    internal const int Length = 14 * 4;

    internal static bool Writes(IImageSpaceGetter item)
    {
        return item.FormVersion <= 15
            && item.Hdr is { } hdr
            && item.Cinematic != null
            && item.Tint != null
            && item.DepthOfField == null
            && BitConverter.SingleToInt32Bits(hdr.ReceiveBloomThreshold) == BitConverter.SingleToInt32Bits(hdr.White)
            && BitConverter.SingleToInt32Bits(hdr.EyeAdaptStrength) == 0;
    }

    internal static ImageSpaceHdr ReadHdr(ReadOnlyMemorySlice<byte> data) => new()
    {
        EyeAdaptSpeed = data.Slice(0x0, 4).Float(),
        BloomBlurRadius = data.Slice(0x4, 4).Float(),
        BloomThreshold = data.Slice(0x8, 4).Float(),
        BloomScale = data.Slice(0xC, 4).Float(),
        ReceiveBloomThreshold = data.Slice(0x10, 4).Float(),
        White = data.Slice(0x10, 4).Float(),
        SunlightScale = data.Slice(0x14, 4).Float(),
        SkyScale = data.Slice(0x18, 4).Float(),
    };

    internal static ImageSpaceCinematic ReadCinematic(ReadOnlyMemorySlice<byte> data) => new()
    {
        Saturation = data.Slice(0x1C, 4).Float(),
        Brightness = data.Slice(0x20, 4).Float(),
        Contrast = data.Slice(0x24, 4).Float(),
    };

    internal static ImageSpaceTint ReadTint(ReadOnlyMemorySlice<byte> data) => new()
    {
        Amount = data.Slice(0x28, 4).Float(),
        Color = data.Slice(0x2C, 12).ReadColor(ColorBinaryType.NoAlphaFloat),
    };

    /// <summary>For a recording of value positions: where the values stand, the fifth number being two of them</summary>
    internal static void NotePositions(long at)
    {
        void Note(string part, string value, int offset, int length = 4) => ValuePositionRecorder.At($"{part}.{value}", at + offset, length);
        const string hdr = nameof(IImageSpaceGetter.Hdr), cinematic = nameof(IImageSpaceGetter.Cinematic), tint = nameof(IImageSpaceGetter.Tint);
        Note(hdr, nameof(ImageSpaceHdr.EyeAdaptSpeed), 0x0);
        Note(hdr, nameof(ImageSpaceHdr.BloomBlurRadius), 0x4);
        Note(hdr, nameof(ImageSpaceHdr.BloomThreshold), 0x8);
        Note(hdr, nameof(ImageSpaceHdr.BloomScale), 0xC);
        Note(hdr, nameof(ImageSpaceHdr.ReceiveBloomThreshold), 0x10);
        Note(hdr, nameof(ImageSpaceHdr.White), 0x10);
        Note(hdr, nameof(ImageSpaceHdr.SunlightScale), 0x14);
        Note(hdr, nameof(ImageSpaceHdr.SkyScale), 0x18);
        Note(cinematic, nameof(ImageSpaceCinematic.Saturation), 0x1C);
        Note(cinematic, nameof(ImageSpaceCinematic.Brightness), 0x20);
        Note(cinematic, nameof(ImageSpaceCinematic.Contrast), 0x24);
        Note(tint, nameof(ImageSpaceTint.Amount), 0x28);
        Note(tint, nameof(ImageSpaceTint.Color), 0x2C, 12);
    }
}

partial class ImageSpaceBinaryCreateTranslation
{
    // No installed record holds an ENAM of another length, or ENAM beside today's parts: what isn't read is kept as it is
    public static partial ParseResult FillBinaryOlderFormCustom(MutagenFrame frame, IImageSpaceInternal item, PreviousParse lastParsed)
    {
        if ((item.Hdr != null || item.Cinematic != null || item.Tint != null || item.FormVersion > 15
                || frame.GetSubrecordHeader().ContentLength != OlderImageSpace.Length)
            && MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            return null;
        }
        var at = ValuePositionRecorder.Here(frame);
        var subrecord = frame.ReadSubrecord();
        if (at >= 0) OlderImageSpace.NotePositions(at + subrecord.HeaderLength);
        var data = subrecord.Content;
        item.Hdr = OlderImageSpace.ReadHdr(data);
        item.Cinematic = OlderImageSpace.ReadCinematic(data);
        item.Tint = OlderImageSpace.ReadTint(data);
        return (int)ImageSpace_FieldIndex.Hdr;
    }

    public static partial void FillBinaryHdrCustom(MutagenFrame frame, IImageSpaceInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Hdr));
        item.Hdr = ImageSpaceHdr.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryCinematicCustom(MutagenFrame frame, IImageSpaceInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Cinematic));
        item.Cinematic = ImageSpaceCinematic.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryTintCustom(MutagenFrame frame, IImageSpaceInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Tint));
        item.Tint = ImageSpaceTint.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class ImageSpaceBinaryWriteTranslation
{
    public static partial void WriteBinaryOlderFormCustom(MutagenWriter writer, IImageSpaceGetter item)
    {
        if (!OlderImageSpace.Writes(item)) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.ENAM))
        {
            var hdr = item.Hdr!;
            writer.Write(hdr.EyeAdaptSpeed);
            writer.Write(hdr.BloomBlurRadius);
            writer.Write(hdr.BloomThreshold);
            writer.Write(hdr.BloomScale);
            writer.Write(hdr.ReceiveBloomThreshold);
            writer.Write(hdr.SunlightScale);
            writer.Write(hdr.SkyScale);
            var cinematic = item.Cinematic!;
            writer.Write(cinematic.Saturation);
            writer.Write(cinematic.Brightness);
            writer.Write(cinematic.Contrast);
            writer.Write(item.Tint!.Amount);
            ColorBinaryTranslation.Instance.Write(writer, item.Tint.Color, ColorBinaryType.NoAlphaFloat);
        }
    }

    public static partial void WriteBinaryHdrCustom(MutagenWriter writer, IImageSpaceGetter item)
    {
        if (!OlderImageSpace.Writes(item)) item.Hdr?.WriteToBinary(writer);
    }

    public static partial void WriteBinaryCinematicCustom(MutagenWriter writer, IImageSpaceGetter item)
    {
        if (!OlderImageSpace.Writes(item)) item.Cinematic?.WriteToBinary(writer);
    }

    public static partial void WriteBinaryTintCustom(MutagenWriter writer, IImageSpaceGetter item)
    {
        if (!OlderImageSpace.Writes(item)) item.Tint?.WriteToBinary(writer);
    }
}

partial class ImageSpaceBinaryOverlay
{
    private int? _olderFormLocation;
    private int? _hdrLocation;
    private int? _cinematicLocation;
    private int? _tintLocation;

    public partial ParseResult OlderFormCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        if (_hdrLocation != null || _cinematicLocation != null || _tintLocation != null || _olderFormLocation != null
            || FormVersion > 15 || stream.GetSubrecordHeader().ContentLength != OlderImageSpace.Length)
        {
            KeepUnknownSubrecord(stream, offset);
            return null;
        }
        _olderFormLocation = stream.Position - offset;
        return (int)ImageSpace_FieldIndex.Hdr;
    }

    partial void HdrCustomParse(OverlayStream stream, int finalPos, int offset) => _hdrLocation = stream.Position - offset;

    partial void CinematicCustomParse(OverlayStream stream, int finalPos, int offset) => _cinematicLocation = stream.Position - offset;

    partial void TintCustomParse(OverlayStream stream, int finalPos, int offset) => _tintLocation = stream.Position - offset;

    private ReadOnlyMemorySlice<byte> OlderForm => HeaderTranslation.ExtractSubrecordMemory(_recordData, _olderFormLocation!.Value, _package.MetaData.Constants);

    public partial IImageSpaceHdrGetter? GetHdrCustom()
    {
        if (_hdrLocation is { } location) return ImageSpaceHdrBinaryOverlay.ImageSpaceHdrFactory(_recordData.Slice(location), _package);
        return _olderFormLocation == null ? null : OlderImageSpace.ReadHdr(OlderForm);
    }

    public partial IImageSpaceCinematicGetter? GetCinematicCustom()
    {
        if (_cinematicLocation is { } location) return ImageSpaceCinematicBinaryOverlay.ImageSpaceCinematicFactory(_recordData.Slice(location), _package);
        return _olderFormLocation == null ? null : OlderImageSpace.ReadCinematic(OlderForm);
    }

    public partial IImageSpaceTintGetter? GetTintCustom()
    {
        if (_tintLocation is { } location) return ImageSpaceTintBinaryOverlay.ImageSpaceTintFactory(_recordData.Slice(location), _package);
        return _olderFormLocation == null ? null : OlderImageSpace.ReadTint(OlderForm);
    }
}

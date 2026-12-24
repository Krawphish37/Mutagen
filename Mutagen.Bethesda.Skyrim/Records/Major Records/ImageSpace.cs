using Loqui.Internal;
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
///
/// A later record with ENAM isn't in any installed plugin. It has the same values, so that a patch writes them, with HNAM, CNAM and TNAM. The
/// ENAM itself stays an unread subrecord besides: its own plugin gets it back, and one of today's three only when a program changed its
/// values. Where a record holds both forms, today's counts, up to form version 15 the first.
/// </summary>
internal static class OlderImageSpace
{
    internal const int Length = 14 * 4;

    internal static bool IsOlder(ushort formVersion) => formVersion <= 15;

    /// <summary>Which of today's three subrecords its file holds</summary>
    internal static ImageSpace.TodaysParts TodaysParts(IImageSpaceGetter item) => item switch
    {
        ImageSpace imageSpace => imageSpace.PartsInFile,
        ImageSpaceBinaryOverlay overlay => overlay.PartsInFile,
        _ => default,
    };

    internal static bool Has(IImageSpaceGetter item, ImageSpace.TodaysParts part) => (TodaysParts(item) & part) != 0;

    internal static bool Writes(IImageSpaceGetter item)
    {
        return IsOlder(item.FormVersion)
            && TodaysParts(item) == default
            && item.Hdr is { } hdr
            && item.Cinematic != null
            && item.Tint != null
            && item.DepthOfField == null
            && BitConverter.SingleToInt32Bits(hdr.ReceiveBloomThreshold) == BitConverter.SingleToInt32Bits(hdr.White)
            && BitConverter.SingleToInt32Bits(hdr.EyeAdaptStrength) == 0;
    }

    /// <summary>Whether Hdr is what a later record's ENAM says, which goes back into its plugin as an unread subrecord</summary>
    internal static bool IsHdrPutBack(MutagenWriter writer, IImageSpaceGetter item) =>
        item.Hdr is { } hdr
        && !Has(item, ImageSpace.TodaysParts.Hdr)
        && PutBack(writer, item) is { } data
        && Bits(hdr).SequenceEqual(Bits(ReadHdr(data)));

    /// <summary>The same for Cinematic</summary>
    internal static bool IsCinematicPutBack(MutagenWriter writer, IImageSpaceGetter item) =>
        item.Cinematic is { } cinematic
        && !Has(item, ImageSpace.TodaysParts.Cinematic)
        && PutBack(writer, item) is { } data
        && Bits(cinematic).SequenceEqual(Bits(ReadCinematic(data)));

    /// <summary>The same for Tint</summary>
    internal static bool IsTintPutBack(MutagenWriter writer, IImageSpaceGetter item) =>
        item.Tint is { } tint
        && !Has(item, ImageSpace.TodaysParts.Tint)
        && PutBack(writer, item) is { } data
        && Bits(tint).SequenceEqual(Bits(ReadTint(data)));

    private static ReadOnlyMemorySlice<byte>? PutBack(MutagenWriter writer, IImageSpaceGetter item)
    {
        if (IsOlder(item.FormVersion) || writer.MetaData.UnknownSubrecordsPutBack is not { } putBack) return null;
        foreach (var older in RecordSpanExtensions.FindAllOfSubrecord(putBack, writer.MetaData.Constants, RecordTypes.ENAM))
        {
            if (older.ContentLength == Length) return older.Content;
        }
        return null;
    }

    private static int[] Bits(IImageSpaceHdrGetter hdr) => Bits(
        hdr.EyeAdaptSpeed, hdr.BloomBlurRadius, hdr.BloomThreshold, hdr.BloomScale, hdr.ReceiveBloomThreshold, hdr.White, hdr.SunlightScale,
        hdr.SkyScale, hdr.EyeAdaptStrength);

    private static int[] Bits(IImageSpaceCinematicGetter cinematic) => Bits(cinematic.Saturation, cinematic.Brightness, cinematic.Contrast);

    private static int[] Bits(IImageSpaceTintGetter tint) => [.. Bits(tint.Amount), tint.Color.ToArgb()];

    private static int[] Bits(params float[] values) => Array.ConvertAll(values, BitConverter.SingleToInt32Bits);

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

    /// <summary>For a recording of value positions: where the values stand that ENAM gives, the fifth number being two of them</summary>
    internal static void NotePositions(long at, IImageSpaceGetter item)
    {
        void Note(string part, string value, int offset, int length = 4) => ValuePositionRecorder.At($"{part}.{value}", at + offset, length);
        const string hdr = nameof(IImageSpaceGetter.Hdr), cinematic = nameof(IImageSpaceGetter.Cinematic), tint = nameof(IImageSpaceGetter.Tint);
        if (item.Hdr == null)
        {
            Note(hdr, nameof(ImageSpaceHdr.EyeAdaptSpeed), 0x0);
            Note(hdr, nameof(ImageSpaceHdr.BloomBlurRadius), 0x4);
            Note(hdr, nameof(ImageSpaceHdr.BloomThreshold), 0x8);
            Note(hdr, nameof(ImageSpaceHdr.BloomScale), 0xC);
            Note(hdr, nameof(ImageSpaceHdr.ReceiveBloomThreshold), 0x10);
            Note(hdr, nameof(ImageSpaceHdr.White), 0x10);
            Note(hdr, nameof(ImageSpaceHdr.SunlightScale), 0x14);
            Note(hdr, nameof(ImageSpaceHdr.SkyScale), 0x18);
        }
        if (item.Cinematic == null)
        {
            Note(cinematic, nameof(ImageSpaceCinematic.Saturation), 0x1C);
            Note(cinematic, nameof(ImageSpaceCinematic.Brightness), 0x20);
            Note(cinematic, nameof(ImageSpaceCinematic.Contrast), 0x24);
        }
        if (item.Tint == null)
        {
            Note(tint, nameof(ImageSpaceTint.Amount), 0x28);
            Note(tint, nameof(ImageSpaceTint.Color), 0x2C, 12);
        }
    }
}

public partial class ImageSpace
{
    [Flags]
    internal enum TodaysParts : byte
    {
        Hdr = 0x1,
        Cinematic = 0x2,
        Tint = 0x4,
    }

    // Those that its file holds: they are then written also where the ENAM, put back beside them, says the same
    internal TodaysParts PartsInFile;
}

partial class ImageSpaceSetterTranslationCommon
{
    partial void DeepCopyInCustom(
        IImageSpace item,
        IImageSpaceGetter rhs,
        ErrorMaskBuilder? errorMask,
        TranslationCrystal? copyMask,
        bool deepCopy)
    {
        if (item is not ImageSpace imageSpace || copyMask?.GetShouldTranslate((int)ImageSpace_FieldIndex.UnknownSubrecords) == false) return;
        imageSpace.PartsInFile = OlderImageSpace.TodaysParts(rhs);
    }
}

partial class ImageSpaceBinaryCreateTranslation
{
    // No installed record holds an ENAM of another length, or ENAM beside today's parts: what isn't read is kept as it is, and in a later
    // form version what is read, too
    public static partial ParseResult FillBinaryOlderFormCustom(MutagenFrame frame, IImageSpaceInternal item, PreviousParse lastParsed)
    {
        var isOlder = OlderImageSpace.IsOlder(item.FormVersion);
        if ((isOlder && (item.Hdr != null || item.Cinematic != null || item.Tint != null)
                || item.Hdr != null && item.Cinematic != null && item.Tint != null
                || frame.GetSubrecordHeader().ContentLength != OlderImageSpace.Length)
            && MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            return null;
        }
        var at = ValuePositionRecorder.Here(frame);
        var subrecord = frame.GetSubrecord();
        if (at >= 0) OlderImageSpace.NotePositions(at + subrecord.HeaderLength, item);
        var data = subrecord.Content;
        item.Hdr ??= OlderImageSpace.ReadHdr(data);
        item.Cinematic ??= OlderImageSpace.ReadCinematic(data);
        item.Tint ??= OlderImageSpace.ReadTint(data);
        if (isOlder || !MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            frame.Position += subrecord.TotalLength;
        }
        return (int)ImageSpace_FieldIndex.Hdr;
    }

    // Up to form version 15 a part of today's behind an ENAM stays unread. Else it counts, and is noted
    private static bool IsBesideOlderForm(IImageSpaceInternal item, ImageSpace.TodaysParts part)
    {
        var inFile = OlderImageSpace.TodaysParts(item);
        if (inFile == default && OlderImageSpace.IsOlder(item.FormVersion) && item.Hdr != null) return true;
        if (item is ImageSpace imageSpace) imageSpace.PartsInFile = inFile | part;
        return false;
    }

    public static partial void FillBinaryHdrCustom(MutagenFrame frame, IImageSpaceInternal item, PreviousParse lastParsed)
    {
        if (IsBesideOlderForm(item, ImageSpace.TodaysParts.Hdr) && MajorRecordUnknownSubrecords.KeepRepeat(item, frame)) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Hdr));
        item.Hdr = ImageSpaceHdr.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryCinematicCustom(MutagenFrame frame, IImageSpaceInternal item, PreviousParse lastParsed)
    {
        if (IsBesideOlderForm(item, ImageSpace.TodaysParts.Cinematic) && MajorRecordUnknownSubrecords.KeepRepeat(item, frame)) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Cinematic));
        item.Cinematic = ImageSpaceCinematic.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryTintCustom(MutagenFrame frame, IImageSpaceInternal item, PreviousParse lastParsed)
    {
        if (IsBesideOlderForm(item, ImageSpace.TodaysParts.Tint) && MajorRecordUnknownSubrecords.KeepRepeat(item, frame)) return;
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
        if (!OlderImageSpace.Writes(item) && !OlderImageSpace.IsHdrPutBack(writer, item)) item.Hdr?.WriteToBinary(writer);
    }

    public static partial void WriteBinaryCinematicCustom(MutagenWriter writer, IImageSpaceGetter item)
    {
        if (!OlderImageSpace.Writes(item) && !OlderImageSpace.IsCinematicPutBack(writer, item)) item.Cinematic?.WriteToBinary(writer);
    }

    public static partial void WriteBinaryTintCustom(MutagenWriter writer, IImageSpaceGetter item)
    {
        if (!OlderImageSpace.Writes(item) && !OlderImageSpace.IsTintPutBack(writer, item)) item.Tint?.WriteToBinary(writer);
    }
}

partial class ImageSpaceBinaryOverlay
{
    private int? _olderFormLocation;
    private int? _hdrLocation;
    private int? _cinematicLocation;
    private int? _tintLocation;

    internal ImageSpace.TodaysParts PartsInFile => (_hdrLocation == null ? default : ImageSpace.TodaysParts.Hdr)
        | (_cinematicLocation == null ? default : ImageSpace.TodaysParts.Cinematic)
        | (_tintLocation == null ? default : ImageSpace.TodaysParts.Tint);

    // Up to form version 15 a part of today's behind an ENAM stays unread
    private bool IsOlderFormAlone => _olderFormLocation != null && OlderImageSpace.IsOlder(FormVersion);

    public partial ParseResult OlderFormCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var isOlder = OlderImageSpace.IsOlder(FormVersion);
        var isRead = _olderFormLocation == null
            && (PartsInFile == default || !isOlder)
            && stream.GetSubrecordHeader().ContentLength == OlderImageSpace.Length;
        if (isRead) _olderFormLocation = stream.Position - offset;
        if (!isRead || !isOlder) KeepUnknownSubrecord(stream, offset);
        return isRead ? (int)ImageSpace_FieldIndex.Hdr : null;
    }

    partial void HdrCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (IsOlderFormAlone) KeepUnknownSubrecord(stream, offset);
        else _hdrLocation = stream.Position - offset;
    }

    partial void CinematicCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (IsOlderFormAlone) KeepUnknownSubrecord(stream, offset);
        else _cinematicLocation = stream.Position - offset;
    }

    partial void TintCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (IsOlderFormAlone) KeepUnknownSubrecord(stream, offset);
        else _tintLocation = stream.Position - offset;
    }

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

using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using System.Buffers.Binary;

namespace Mutagen.Bethesda.Fallout4;

public partial class TintTemplateOption
{
    [Flags]
    public enum Flag
    {
        OnOffOnly = 0x01,
        ChargenDetail = 0x02,
        TakesSkinTone = 0x04,
    }

    public enum TintSlot
    {
        ForeheadMask,
        EyesMask,
        NoseMask,
        EarsMask,
        CheeksMask,
        MouthMask,
        NeckMask,
        LipColor,
        CheekColor,
        Eyeliner,
        EyeSocketUpper,
        EyeSocketLower,
        SkinTone,
        Paint,
        LaughLines,
        CheekColorLower,
        Nose,
        Chin,
        Neck,
        Forehead,
        Dirt,
        Scars,
        FaceDetail,
        Brows,
        Wrinkles,
        Beards
    }
}

partial class TintTemplateOptionBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryTTEDParsingCustom(
        MutagenFrame frame,
        ITintTemplateOption item,
        PreviousParse lastParsed)
    {
        var subRec = frame.ReadSubrecord(RecordTypes.TTED);
        if (item.TemplateColors is { Count: > 0 })
        {
            item.DefaultIndex = subRec.AsUInt32();
        }
        else
        {
            item.Default = subRec.AsFloat();
        }
        return (int)TintTemplateOption_FieldIndex.DefaultIndex;
    }
}

partial class TintTemplateOptionBinaryWriteTranslation
{
    public static partial void WriteBinaryTTEDParsingCustom(
        MutagenWriter writer,
        ITintTemplateOptionGetter item)
    {
        var index = item.TemplateColors is { Count: > 0 } ? item.DefaultIndex : null;
        if (index == null && item.Default == null) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.TTED))
        {
            if (index is { } i)
            {
                writer.Write(i);
            }
            else
            {
                writer.Write(item.Default!.Value);
            }
        }
    }
}

partial class TintTemplateOptionBinaryOverlay
{
    private int? _TTEDLocation;

    private ReadOnlySpan<byte> TTEDContent => _TTEDLocation is { } loc
        ? HeaderTranslation.ExtractSubrecordMemory(_recordData, loc, _package.MetaData.Constants).Span
        : default;

    public float? Default => _TTEDLocation.HasValue && TemplateColors is not { Count: > 0 }
        ? BinaryPrimitives.ReadSingleLittleEndian(TTEDContent)
        : null;

    public uint? DefaultIndex => _TTEDLocation.HasValue && TemplateColors is { Count: > 0 }
        ? BinaryPrimitives.ReadUInt32LittleEndian(TTEDContent)
        : null;

    public partial ParseResult TTEDParsingCustomParse(
        OverlayStream stream,
        int offset,
        PreviousParse lastParsed)
    {
        _TTEDLocation = stream.Position - offset;
        return (int)TintTemplateOption_FieldIndex.DefaultIndex;
    }
}

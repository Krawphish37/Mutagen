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

    private float? _default;
    private uint? _defaultIndex;

    /// <summary>
    /// The option's default where it has no colors. The file has one place for this and <see cref="DefaultIndex"/>: setting
    /// the one takes the other away.
    /// </summary>
    public float? Default
    {
        get => _default;
        set
        {
            _default = value;
            if (value != null) _defaultIndex = null;
        }
    }

    /// <summary>
    /// The default color where the option has colors (<see cref="TemplateColors"/>), counted from 0. The file has one place
    /// for this and <see cref="Default"/>: setting the one takes the other away.
    /// </summary>
    public uint? DefaultIndex
    {
        get => _defaultIndex;
        set
        {
            _defaultIndex = value;
            if (value != null) _default = null;
        }
    }
}

partial class TintTemplateOptionBinaryCreateTranslation
{
    public static partial ParseResult FillBinaryTTEDParsingCustom(
        MutagenFrame frame,
        ITintTemplateOption item,
        PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var subRec = frame.ReadSubrecord(RecordTypes.TTED);
        if (item.TemplateColors is { Count: > 0 })
        {
            item.DefaultIndex = subRec.AsUInt32();
            if (at >= 0) ValuePositionRecorder.At(nameof(item.DefaultIndex), at + subRec.HeaderLength, 4);
        }
        else
        {
            item.Default = subRec.AsFloat();
            if (at >= 0) ValuePositionRecorder.At(nameof(item.Default), at + subRec.HeaderLength, 4);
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
        if (item.DefaultIndex == null && item.Default == null) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.TTED))
        {
            if (item.DefaultIndex is { } i)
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

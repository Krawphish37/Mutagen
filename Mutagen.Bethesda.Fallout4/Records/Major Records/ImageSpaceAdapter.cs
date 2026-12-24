using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using System.Buffers.Binary;

namespace Mutagen.Bethesda.Fallout4;

public partial class ImageSpaceAdapter
{
    [Flags]
    public enum DepthOfFieldFlag
    {
        ModeFront = 0x01,
        ModeBack = 0x02,
        NoSky = 0x04,
        // The radius from 0 to 7: the records named DoFCapture_1_... hold 0x08, DoFCapture_3_... 0x18, DoFCapture_5_...
        // 0x28 and DoFCapture_7_... 0x38, 30 of each
        BlurRadiusBit0 = 0x08,
        BlurRadiusBit1 = 0x10,
        BlurRadiusBit2 = 0x20,
    }

    // The counts of the two vignette lists stand behind the break: a list that is set needs its count (DNAM, VignetteRadiusCount and VignetteStrengthCount)
    partial void DNAMDataTypeStatePassedByHand(ref DNAMDataType passed)
    {
        if (DepthOfFieldVignetteRadius is { Count: > 0 } || DepthOfFieldVignetteStrength is { Count: > 0 }) passed = DNAMDataType.Break0;
    }
}

partial class ImageSpaceAdapterBinaryCreateTranslation
{
    public static partial void FillBinaryCounts1Custom(MutagenFrame frame, IImageSpaceAdapterInternal item)
    {
        // Don't care about counts, currently
        frame.Position += 192;
    }

    public static partial void FillBinaryCounts2Custom(MutagenFrame frame, IImageSpaceAdapterInternal item)
    {
        // Don't care about counts, currently
        frame.Position += 12;
    }

    public static partial void FillBinaryCounts3Custom(MutagenFrame frame, IImageSpaceAdapterInternal item)
    {
        // Don't care about counts, currently
        frame.Position += 16;
    }

    public static partial void FillBinaryVignetteRadiusCountCustom(MutagenFrame frame, IImageSpaceAdapterInternal item)
    {
        var start = ValuePositionRecorder.Here(frame);
        item.Unknown = frame.ReadUInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.Value(frame, nameof(item.Unknown), start);
    }

    public static partial void FillBinaryVignetteStrengthCountCustom(MutagenFrame frame, IImageSpaceAdapterInternal item)
    {
        var start = ValuePositionRecorder.Here(frame);
        item.Unknown2 = frame.ReadUInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.Value(frame, nameof(item.Unknown2), start);
    }
}

partial class ImageSpaceAdapterBinaryWriteTranslation
{
    public static partial void WriteBinaryCounts1Custom(MutagenWriter writer, IImageSpaceAdapterGetter item)
    {
        writer.Write(item.HdrEyeAdaptSpeedMult?.Count ?? 0);
        writer.Write(item.HdrEyeAdaptSpeedAdd?.Count ?? 0);
        writer.Write(item.HdrBloomBlurRadiusMult?.Count ?? 0);
        writer.Write(item.HdrBloomBlurRadiusAdd?.Count ?? 0);
        writer.Write(item.HdrBloomThresholdMult?.Count ?? 0);
        writer.Write(item.HdrBloomThresholdAdd?.Count ?? 0);
        writer.Write(item.HdrBloomScaleMult?.Count ?? 0);
        writer.Write(item.HdrBloomScaleAdd?.Count ?? 0);
        writer.Write(item.HdrTargetLumMinMult?.Count ?? 0);
        writer.Write(item.HdrTargetLumMinAdd?.Count ?? 0);
        writer.Write(item.HdrTargetLumMaxMult?.Count ?? 0);
        writer.Write(item.HdrTargetLumMaxAdd?.Count ?? 0);
        writer.Write(item.HdrSunlightScaleMult?.Count ?? 0);
        writer.Write(item.HdrSunlightScaleAdd?.Count ?? 0);
        writer.Write(item.HdrSkyScaleMult?.Count ?? 0);
        writer.Write(item.HdrSkyScaleAdd?.Count ?? 0);
        writer.Write(item.Unknown08?.Count ?? 0);
        writer.Write(item.Unknown48?.Count ?? 0);
        writer.Write(item.Unknown09?.Count ?? 0);
        writer.Write(item.Unknown49?.Count ?? 0);
        writer.Write(item.Unknown0A?.Count ?? 0);
        writer.Write(item.Unknown4A?.Count ?? 0);
        writer.Write(item.Unknown0B?.Count ?? 0);
        writer.Write(item.Unknown4B?.Count ?? 0);
        writer.Write(item.Unknown0C?.Count ?? 0);
        writer.Write(item.Unknown4C?.Count ?? 0);
        writer.Write(item.Unknown0D?.Count ?? 0);
        writer.Write(item.Unknown4D?.Count ?? 0);
        writer.Write(item.Unknown0E?.Count ?? 0);
        writer.Write(item.Unknown4E?.Count ?? 0);
        writer.Write(item.Unknown0F?.Count ?? 0);
        writer.Write(item.Unknown4F?.Count ?? 0);
        writer.Write(item.Unknown10?.Count ?? 0);
        writer.Write(item.Unknown50?.Count ?? 0);
        writer.Write(item.CinematicSaturationMult?.Count ?? 0);
        writer.Write(item.CinematicSaturationAdd?.Count ?? 0);
        writer.Write(item.CinematicBrightnessMult?.Count ?? 0);
        writer.Write(item.CinematicBrightnessAdd?.Count ?? 0);
        writer.Write(item.CinematicContrastMult?.Count ?? 0);
        writer.Write(item.CinematicContrastAdd?.Count ?? 0);
        writer.Write(item.Unknown14?.Count ?? 0);
        writer.Write(item.Unknown54?.Count ?? 0);
        writer.Write(item.TintColor?.Count ?? 0);
        writer.Write(item.BlurRadius?.Count ?? 0);
        writer.Write(item.DoubleVisionStrength?.Count ?? 0);
        writer.Write(item.RadialBlurStrength?.Count ?? 0);
        writer.Write(item.RadialBlurRampUp?.Count ?? 0);
        writer.Write(item.RadialBlurStart?.Count ?? 0);
    }

    public static partial void WriteBinaryCounts2Custom(MutagenWriter writer, IImageSpaceAdapterGetter item)
    {
        writer.Write(item.DepthOfFieldStrength?.Count ?? 0);
        writer.Write(item.DepthOfFieldDistance?.Count ?? 0);
        writer.Write(item.DepthOfFieldRange?.Count ?? 0);
    }

    public static partial void WriteBinaryCounts3Custom(MutagenWriter writer, IImageSpaceAdapterGetter item)
    {
        writer.Write(item.RadialBlurRampDown?.Count ?? 0);
        writer.Write(item.RadialBlurDownStart?.Count ?? 0);
        writer.Write(item.FadeColor?.Count ?? 0);
        writer.Write(item.MotionBlurStrength?.Count ?? 0);
    }

    // The game reads as many keys of NAM5 and NAM6 as these two say, whatever the lists hold. Without a list the number stays as it
    // was read: 0449D1:Fallout4.esm and two others say 2 and 2 and have neither
    public static partial void WriteBinaryVignetteRadiusCountCustom(MutagenWriter writer, IImageSpaceAdapterGetter item)
    {
        writer.Write((uint?)item.DepthOfFieldVignetteRadius?.Count ?? item.Unknown);
    }

    public static partial void WriteBinaryVignetteStrengthCountCustom(MutagenWriter writer, IImageSpaceAdapterGetter item)
    {
        writer.Write((uint?)item.DepthOfFieldVignetteStrength?.Count ?? item.Unknown2);
    }
}

partial class ImageSpaceAdapterBinaryOverlay
{
    partial void Counts1CustomParse(OverlayStream stream, int offset)
    {
        // Don't care about counts, currently
        stream.Position += 192;
    }

    partial void Counts2CustomParse(OverlayStream stream, int offset)
    {
        // Don't care about counts, currently
        stream.Position += 12;
    }

    partial void Counts3CustomParse(OverlayStream stream, int offset)
    {
        // Don't care about counts, currently
        stream.Position += 16;
    }

    partial void VignetteRadiusCountCustomParse(OverlayStream stream, int offset)
    {
        stream.Position += 4;
    }

    partial void VignetteStrengthCountCustomParse(OverlayStream stream, int offset)
    {
        stream.Position += 4;
    }

    // As the full read: a DNAM that ends in front of a count, or inside it, leaves it at 0
    public uint Unknown => _VignetteRadiusCount_IsSet && _DNAMLocation!.Value.Max - _VignetteRadiusCountLocation + 1 >= 4
        ? BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Slice(_VignetteRadiusCountLocation))
        : default;

    public uint Unknown2 => _VignetteStrengthCount_IsSet && _DNAMLocation!.Value.Max - _VignetteStrengthCountLocation + 1 >= 4
        ? BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Slice(_VignetteStrengthCountLocation))
        : default;
}

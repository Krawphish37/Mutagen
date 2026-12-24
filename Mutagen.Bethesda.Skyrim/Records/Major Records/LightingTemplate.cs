using System.Buffers.Binary;
using System.Drawing;
using Mutagen.Bethesda.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

/// <summary>
/// The older form of a lighting template's DATA in Skyrim.esm.
///
/// 4 records of form version 30 and 31 (0007545E, 000660A3, 000A0F40, 000B9F59) have 72 bytes. Their ambient colors are
/// 6 colors, 24 bytes, as their DALC are, and the far fog color and the largest fog strength stand right behind. Read
/// in today's order those two became the specular color and its scale. 0007545E holds 67BFE0 and 0.9 there, and its
/// sister 000361EC (form version 34, 92 bytes, the same near fog color) holds them as FogFarColor and FogMax.
///
/// The oldest record (0007BA87, 64 bytes) ends after the 6 colors. All 129 of form version 34 and later have 92 bytes.
/// </summary>
internal static class LightingTemplateStoredData
{
    internal const int OlderAmbientLength = 24;
    private const int LengthBeforeAmbient = 40;

    /// <summary>Whether DATA has no place for a specular color: this goes by the length and the form version</summary>
    internal static bool IsOlderForm(ushort formVersion, long lengthFromAmbientOn) => formVersion < 34 && lengthFromAmbientOn == OlderAmbientLength + 8;

    /// <summary>What a template that ends before FogMax shows for it, and a new one starts with</summary>
    internal static readonly float StartFogMax = new LightingTemplate(FormKey.Null, SkyrimRelease.SkyrimSE).FogMax;

    internal static bool IsOlderData(ushort formVersion, int dataLength) => IsOlderForm(formVersion, dataLength - LengthBeforeAmbient);

    internal enum Form
    {
        /// <summary>DATA ends where the ambient colors end, after 24 or 32 bytes</summary>
        EndsAfterAmbient,
        /// <summary>24 bytes of ambient colors, then the far fog color and the largest fog strength</summary>
        Older,
        Today,
    }

    /// <summary>
    /// The form DATA is written in. A record before form version 34 keeps the older form while nothing is set that it
    /// has no place for (the specular color and its scale, the light fade distances, Unknown), also when a program has
    /// changed its fog. It doesn't end after 32 bytes of ambient colors: that would be read back as the older form.
    /// </summary>
    internal static Form FormToWrite(ILightingTemplateGetter item)
    {
        var ends = item.DATADataTypeState.HasFlag(LightingTemplate.DATADataType.Break0);
        var fog = item.FogFarColor.ToArgb() != 0 || item.FogMax != StartFogMax;
        var behindFog = BitConverter.SingleToInt32Bits(item.LightFadeStartDistance) != 0
            || BitConverter.SingleToInt32Bits(item.LightFadeEndDistance) != 0
            || item.Unknown != 0;
        var olderVersion = item.FormVersion < 34;
        var sixColors = item.AmbientColors.Versioning.HasFlag(AmbientColors.VersioningBreaks.Break0);
        if (behindFog) return Form.Today;
        if (olderVersion && sixColors && (fog || !ends)) return Form.Older;
        if (!ends || fog || (olderVersion && !sixColors)) return Form.Today;
        return Form.EndsAfterAmbient;
    }
}

partial class LightingTemplateBinaryCreateTranslation
{
    public static partial void FillBinaryAmbientColorsCustom(MutagenFrame frame, ILightingTemplateInternal item)
    {
        if (frame.Complete) return;
        var older = LightingTemplateStoredData.IsOlderForm(item.FormVersion, frame.Remaining);
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.AmbientColors));
        item.AmbientColors = AmbientColors.CreateFromBinary(older ? frame.SpawnWithLength(LightingTemplateStoredData.OlderAmbientLength) : frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (!older) return;
        // The fog is read here too, so DATA ends for the generated code where it ends for the overlay: at Break0
        FillBinaryFogFarColorCustom(frame, item);
        FillBinaryFogMaxCustom(frame, item);
    }

    public static partial void FillBinaryFogFarColorCustom(MutagenFrame frame, ILightingTemplateInternal item)
    {
        if (frame.Remaining < 4) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.FogFarColor));
        item.FogFarColor = frame.ReadColor(ColorBinaryType.Alpha);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryFogMaxCustom(MutagenFrame frame, ILightingTemplateInternal item)
    {
        if (frame.Remaining < 4) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.FogMax));
        item.FogMax = frame.ReadFloat();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryLightFadeStartDistanceCustom(MutagenFrame frame, ILightingTemplateInternal item)
    {
        if (frame.Remaining < 4) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.LightFadeStartDistance));
        item.LightFadeStartDistance = frame.ReadFloat();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryLightFadeEndDistanceCustom(MutagenFrame frame, ILightingTemplateInternal item)
    {
        if (frame.Remaining < 4) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.LightFadeEndDistance));
        item.LightFadeEndDistance = frame.ReadFloat();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryUnknownCustom(MutagenFrame frame, ILightingTemplateInternal item)
    {
        if (frame.Remaining < 4) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Unknown));
        item.Unknown = frame.ReadInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class LightingTemplateBinaryWriteTranslation
{
    // Everything from the ambient colors on, in one piece: the generated code stops at Break0, which a record in the
    // older form has set although it holds fog. The writers of the fields behind write nothing.
    public static partial void WriteBinaryAmbientColorsCustom(MutagenWriter writer, ILightingTemplateGetter item)
    {
        var form = LightingTemplateStoredData.FormToWrite(item);
        AmbientColorsBinaryWriteTranslation.WriteEmbedded(
            item: item.AmbientColors,
            writer: writer,
            whole: form == LightingTemplateStoredData.Form.Today);
        if (form == LightingTemplateStoredData.Form.EndsAfterAmbient) return;
        ColorBinaryTranslation.Instance.Write(writer, item.FogFarColor);
        writer.Write(item.FogMax);
        if (form == LightingTemplateStoredData.Form.Older) return;
        writer.Write(item.LightFadeStartDistance);
        writer.Write(item.LightFadeEndDistance);
        writer.Write(item.Unknown);
    }

    public static partial void WriteBinaryFogFarColorCustom(MutagenWriter writer, ILightingTemplateGetter item)
    {
    }

    public static partial void WriteBinaryFogMaxCustom(MutagenWriter writer, ILightingTemplateGetter item)
    {
    }

    public static partial void WriteBinaryLightFadeStartDistanceCustom(MutagenWriter writer, ILightingTemplateGetter item)
    {
    }

    public static partial void WriteBinaryLightFadeEndDistanceCustom(MutagenWriter writer, ILightingTemplateGetter item)
    {
    }

    public static partial void WriteBinaryUnknownCustom(MutagenWriter writer, ILightingTemplateGetter item)
    {
    }
}

partial class LightingTemplateBinaryOverlay
{
    private int DataLength => _DATALocation!.Value.Width;

    private bool IsOlderData => LightingTemplateStoredData.IsOlderData(FormVersion, DataLength);

    public partial IAmbientColorsGetter GetAmbientColorsCustom()
    {
        if (!_DATALocation.HasValue || DataLength <= 0x28) return new AmbientColors();
        var length = IsOlderData ? LightingTemplateStoredData.OlderAmbientLength : DataLength - 0x28;
        return AmbientColorsBinaryOverlay.AmbientColorsFactory(_recordData.Slice(_AmbientColorsLocation, length), _package);
    }

    // A field behind the ambient colors: null where DATA ends before it. In the older form the fog stands 8 bytes
    // before its place of today.
    private ReadOnlyMemorySlice<byte>? BehindAmbient(int offset)
    {
        if (!_DATALocation.HasValue) return null;
        if (IsOlderData) offset -= 8;
        else if (DATADataTypeState.HasFlag(LightingTemplate.DATADataType.Break0)) return null;
        if (offset + 4 > DataLength) return null;
        return _recordData.Slice(_DATALocation.Value.Min + offset, 4);
    }

    public partial Color GetFogFarColorCustom() => BehindAmbient(0x48)?.ReadColor(ColorBinaryType.Alpha) ?? default;
    public partial float GetFogMaxCustom() => BehindAmbient(0x4C)?.Float() ?? LightingTemplateStoredData.StartFogMax;
    public partial float GetLightFadeStartDistanceCustom() => BehindAmbient(0x50)?.Float() ?? default;
    public partial float GetLightFadeEndDistanceCustom() => BehindAmbient(0x54)?.Float() ?? default;
    public partial int GetUnknownCustom() => BehindAmbient(0x58) is { } data ? BinaryPrimitives.ReadInt32LittleEndian(data) : default;
}

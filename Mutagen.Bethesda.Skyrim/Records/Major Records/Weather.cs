using Mutagen.Bethesda.Binary;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Translations.Binary;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;
using System.Buffers.Binary;
using Mutagen.Bethesda.Assets;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Skyrim.Assets;
using Mutagen.Bethesda.Skyrim.Internals;

namespace Mutagen.Bethesda.Skyrim;

public partial class Weather
{
    public enum ColorType
    {
        SkyUpper,
        FogNear,
        Unknown,
        Ambient,
        Sunlight,
        Sun,
        Stars,
        SkyLower,
        Horizon,
        EffectLighting,
        CloudLodDiffuse,
        CloudLodAmbient,
        FogFar,
        SkyStatics,
        WaterMultiplier,
        SunGlare,
        MoonGlare
    }

    [Flags]
    public enum Flag
    {
        Pleasant = 0x001,
        Cloudy = 0x002,
        Rainy = 0x004,
        Snow = 0x008,
        /// <summary>
        /// The Aurora model shows at every hour, not only at night. All 19 weathers with this flag have such a model; one
        /// of them, 105941:Skyrim.esm, which Update.esm holds too, has no sky statics
        /// </summary>
        AuroraAlwaysVisible = 0x010,
        /// <summary>
        /// Set on one weather only, 02006AEC:Dawnguard.esm (the eclipse), which has an Aurora model as well as sky statics,
        /// so no file says which of the two follows the sun
        /// </summary>
        SkyStaticsFollowsSunPosition = 0x020,
    }
}

/// <summary>
/// The older form of the cloud textures and speeds: 0002E7AB:Skyrim.esm (form version 31) names the textures of layers 0
/// to 3 in DNAM, CNAM, ANAM and BNAM and holds their speeds in ONAM, a byte each. Update.esm holds the same weather saved
/// again (form version 44): the four paths stand in 00TX, 10TX, 20TX and 30TX, and ONAM's 26 00 00 4C became 92 7F 7F A5
/// in RNAM, half the byte above 7F, which is standing still. The other 178 weathers of the installed plugins, all of form
/// version 35 or later, hold today's form.
/// </summary>
internal static class OlderWeatherClouds
{
    internal const int NumLayers = 4;

    /// <summary>The subrecords of the four textures, by layer</summary>
    internal static readonly RecordType[] Textures = [RecordTypes.DNAM, RecordTypes.CNAM, RecordTypes.ANAM, RecordTypes.BNAM];

    internal static bool IsOlder(ushort formVersion) => formVersion < 35;

    internal static float ToSpeed(byte b) => b / 2f / 127f / 10f;

    /// <summary>
    /// ONAM's bytes, or null when the weather isn't of an older form version, has no speeds, or has some that ONAM has no
    /// place for: a sideways or downward one, or one above layer 3
    /// </summary>
    internal static byte[]? SpeedsToWrite(ushort formVersion, ReadOnlySpan<float?> xSpeeds, ReadOnlySpan<float?> ySpeeds)
    {
        if (!IsOlder(formVersion)) return null;
        var ret = new byte[NumLayers];
        var any = false;
        for (int i = 0; i < ySpeeds.Length; i++)
        {
            if (xSpeeds[i] != null) return null;
            if (ySpeeds[i] is not { } speed) continue;
            if (i >= NumLayers) return null;
            var stored = MathF.Round(speed * 10 * 127 * 2);
            if (!(stored >= byte.MinValue && stored <= byte.MaxValue)) return null;
            ret[i] = (byte)stored;
            any = true;
        }
        return any ? ret : null;
    }
}

partial class WeatherBinaryCreateTranslation
{
    public const int NumLayers = 32;
    public const int TextureIntBase = 0x58543030;

    public static float ConvertToSpeed(byte b)
    {
        return (b - 127) / 127f / 10f;
    }

    public static void FillCloudTexture(MutagenFrame stream, RecordType nextRecordType, IAssetLink<SkyrimTextureAssetType>?[] textures)
    {
        int layer = Array.IndexOf(OlderWeatherClouds.Textures, nextRecordType);
        if (layer < 0) layer = nextRecordType.TypeInt - TextureIntBase;
        if (layer > 29 || layer < 0)
        {
            throw new ArgumentException();
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(stream, $"{nameof(Weather.CloudTextures)}[{layer}]");
        var subRec = stream.ReadSubrecord();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(stream);
        textures[layer] = new AssetLink<SkyrimTextureAssetType>(
            BinaryStringUtility.ProcessWholeToZString(subRec.Content, stream.MetaData.Encodings.NonTranslated));
    }

    public static partial ParseResult FillBinaryCloudAlphasCustom(MutagenFrame frame, IWeatherInternal item, PreviousParse lastParsed)
    {
        FillBinaryCloudAlphas(frame, item.Clouds);
        return null;
    }

    public static void FillBinaryCloudAlphas(MutagenFrame frame, CloudLayer[] clouds)
    {
        frame.ReadSubrecordHeader();
        for (int i = 0; i < NumLayers; i++)
        {
            clouds[i].Alphas = new WeatherAlpha()
            {
                Sunrise = frame.ReadFloat(),
                Day = frame.ReadFloat(),
                Sunset = frame.ReadFloat(),
                Night = frame.ReadFloat(),
            };
        }
    }

    public static partial ParseResult FillBinaryCloudColorsCustom(MutagenFrame frame, IWeatherInternal item, PreviousParse lastParsed)
    {
        FillBinaryCloudColors(frame, item.Clouds);
        return null;
    }

    public static void FillBinaryCloudColors(MutagenFrame frame, CloudLayer[] clouds)
    {
        var rec = frame.ReadSubrecordHeader();
        frame = frame.SpawnWithLength(rec.ContentLength);
        for (int i = 0; i < NumLayers; i++)
        {
            if (frame.Complete) return;
            clouds[i].Colors = new WeatherColor()
            {
                Sunrise = frame.ReadColor(ColorBinaryType.Alpha),
                Day = frame.ReadColor(ColorBinaryType.Alpha),
                Sunset = frame.ReadColor(ColorBinaryType.Alpha),
                Night = frame.ReadColor(ColorBinaryType.Alpha),
            };
        }
    }

    public static partial void FillBinaryCloudsCustom(MutagenFrame frame, IWeatherInternal item, PreviousParse lastParsed)
    {
        FillBinaryCloudYSpeeds(frame, item.Clouds);
    }

    public static void FillBinaryCloudYSpeeds(MutagenFrame frame, CloudLayer[] clouds)
    {
        frame.ReadSubrecordHeader();
        for (int i = 0; i < NumLayers; i++)
        {
            clouds[i].YSpeed = ConvertToSpeed(frame.ReadUInt8());
        }
    }

    /// <summary>ONAM, the speeds of layers 0 to 3 in the older form</summary>
    public static void FillOlderCloudYSpeeds(MutagenFrame frame, CloudLayer[] clouds)
    {
        var at = ValuePositionRecorder.Here(frame);
        var subRec = frame.ReadSubrecord();
        var speeds = subRec.Content;
        for (int i = 0; i < speeds.Length && i < OlderWeatherClouds.NumLayers; i++)
        {
            clouds[i].YSpeed = OlderWeatherClouds.ToSpeed(speeds[i]);
            if (at >= 0) ValuePositionRecorder.At($"{nameof(Weather.Clouds)}[{i}].{nameof(CloudLayer.YSpeed)}", at + subRec.HeaderLength + i, 1, converted: true);
        }
    }

    public static partial ParseResult FillBinaryCloudXSpeedsCustom(MutagenFrame frame, IWeatherInternal item, PreviousParse lastParsed)
    {
        FillBinaryCloudXSpeeds(frame, item.Clouds);
        return null;
    }

    public static void FillBinaryCloudXSpeeds(MutagenFrame frame, CloudLayer[] clouds)
    {
        frame.ReadSubrecordHeader();
        for (int i = 0; i < NumLayers; i++)
        {
            clouds[i].XSpeed = ConvertToSpeed(frame.ReadUInt8());
        }
    }

    public static partial ParseResult FillBinaryDisabledCloudLayersCustom(MutagenFrame frame, IWeatherInternal item, PreviousParse lastParsed)
    {
        FillBinaryDisabledCloudLayers(frame, item.Clouds);
        return null;
    }

    public static void FillBinaryDisabledCloudLayers(MutagenFrame frame, CloudLayer[] clouds)
    {
        var subRec = frame.ReadSubrecord();
        var raw = BinaryPrimitives.ReadUInt32LittleEndian(subRec.Content);
        uint index = 1;
        for (int i = 0; i < NumLayers; i++)
        {
            // Inverse because we're exposing as enabled
            clouds[i].Enabled = !Enums.HasFlag(raw, index);
            index <<= 1;
        }
    }

    public static partial void FillBinaryDirectionalAmbientLightingColorsCustom(MutagenFrame frame, IWeatherInternal item, PreviousParse lastParsed)
    {
        item.DirectionalAmbientLightingColors = GetBinaryDirectionalAmbientLightingColors(frame);
    }

    public static partial void FillBinaryCloudTexturesParseCustom(MutagenFrame frame, IWeatherInternal item)
    {
    }

    public static WeatherAmbientColorSet GetBinaryDirectionalAmbientLightingColors(MutagenFrame frame)
    {
        AmbientColors Parse(string name)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, $"{nameof(Weather.DirectionalAmbientLightingColors)}.{name}");
            var subMeta = frame.ReadSubrecordHeader();
            if (subMeta.RecordType != RecordTypes.DALC)
            {
                throw new ArgumentException();
            }
            var ret = AmbientColors.CreateFromBinary(frame.SpawnWithLength(subMeta.ContentLength, checkFraming: false));
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
            return ret;
        }

        return new WeatherAmbientColorSet()
        {
            Sunrise = Parse(nameof(WeatherAmbientColorSet.Sunrise)),
            Day = Parse(nameof(WeatherAmbientColorSet.Day)),
            Sunset = Parse(nameof(WeatherAmbientColorSet.Sunset)),
            Night = Parse(nameof(WeatherAmbientColorSet.Night)),
        };
    }

    public static ParseResult CustomRecordFallback(
        IWeatherInternal item,
        MutagenFrame frame,
        PreviousParse lastParsed,
        Dictionary<RecordType, int>? recordParseCount,
        RecordType nextRecordType,
        int contentLength,
        TypedParseParams translationParams = default)
    {
        if (nextRecordType == RecordTypes.EDID)
        {
            return SkyrimMajorRecordBinaryCreateTranslation.FillBinaryRecordTypes(
                item: item,
                frame: frame,
                lastParsed: lastParsed,
                recordParseCount: recordParseCount,
                nextRecordType: nextRecordType,
                contentLength: contentLength,
                translationParams: translationParams);
        }
        if (nextRecordType == RecordTypes.ONAM)
        {
            WeatherBinaryCreateTranslation.FillOlderCloudYSpeeds(frame, item.Clouds);
            return default(int?);
        }
        WeatherBinaryCreateTranslation.FillCloudTexture(frame, nextRecordType, item.CloudTextures);
        return default(int?);
    }
}

partial class WeatherBinaryWriteTranslation
{
    public static byte ConvertFromSpeed(float f) => ConvertFromSpeed(f, "Cloud speed");

    /// <summary>One byte holds -0.1 to 0.1008; a speed that doesn't round into it is refused</summary>
    private static byte ConvertFromSpeed(float f, string name) => (byte)FloatBinaryTranslation.RoundToStored(
        (f * 10 * 127) + 127, f, x => (x - 127d) / 10 / 127, FloatIntegerType.Byte, name);

    public static partial void WriteBinaryCloudTexturesParseCustom(MutagenWriter writer, IWeatherGetter item)
    {
        var cloudTex = item.CloudTextures;
        for (int i = 0; i < cloudTex.Count; i++)
        {
            if (cloudTex[i] is not {} tex) continue;
            var type = i < OlderWeatherClouds.NumLayers && OlderWeatherClouds.IsOlder(item.FormVersion)
                ? OlderWeatherClouds.Textures[i]
                : new RecordType(WeatherBinaryCreateTranslation.TextureIntBase + i);
            using (HeaderExport.Subrecord(writer, type))
            {
                writer.Write(tex.GivenPath, StringBinaryType.NullTerminate, writer.MetaData.Encodings.NonTranslated);
            }
        }

        // The number of cloud layers with values of their own. Without it Fallout 4, which has the same subrecord, takes 3 and gives layer 3
        // and up the speed, color and alpha of layer 0. All 179 weathers of the installed plugins hold it. 29, as in 00015E:Skyrim.esm: every
        // layer that can have a texture
        if (!item.LNAM.HasValue && !PresentFields.IsSparse(item))
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.LNAM))
            {
                writer.Write((uint)cloudTex.Count);
            }
        }
    }

    public static partial void WriteBinaryCloudsCustom(MutagenWriter writer, IWeatherGetter item)
    {
        bool HasAny(Span<float?> span)
        {
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i].HasValue) return true;
            }
            return false;
        }
        var version = item.FormVersion;

        Span<float?> xSpeeds = stackalloc float?[WeatherBinaryCreateTranslation.NumLayers];
        Span<float?> ySpeeds = stackalloc float?[WeatherBinaryCreateTranslation.NumLayers];
        var alphas = new IWeatherAlphaGetter?[WeatherBinaryCreateTranslation.NumLayers];
        var colors = new IWeatherColorGetter?[WeatherBinaryCreateTranslation.NumLayers];

        foreach (var cloud in item.Clouds.WithIndex())
        {
            xSpeeds[cloud.Index] = cloud.Item.XSpeed;
            ySpeeds[cloud.Index] = cloud.Item.YSpeed;
            alphas[cloud.Index] = cloud.Item.Alphas;
            colors[cloud.Index] = cloud.Item.Colors;
        }

        if (OlderWeatherClouds.SpeedsToWrite(version, xSpeeds, ySpeeds) is { } olderSpeeds)
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.ONAM))
            {
                writer.Write(olderSpeeds);
            }
        }
        else if (HasAny(ySpeeds)
            || HasAny(xSpeeds))
        {
            // Write YSpeeds
            using (HeaderExport.Subrecord(writer, RecordTypes.RNAM))
            {
                for (int i = 0; i < ySpeeds.Length; i++)
                {
                    writer.Write(ConvertFromSpeed(ySpeeds[i] ?? default(byte), $"{nameof(IWeatherGetter.Clouds)}[{i}].{nameof(ICloudLayerGetter.YSpeed)}"));
                }
            }

            // Write XSpeeds
            using (HeaderExport.Subrecord(writer, RecordTypes.QNAM))
            {
                for (int i = 0; i < xSpeeds.Length; i++)
                {
                    writer.Write(ConvertFromSpeed(xSpeeds[i] ?? default(byte), $"{nameof(IWeatherGetter.Clouds)}[{i}].{nameof(ICloudLayerGetter.XSpeed)}"));
                }
            }
        }

        // Write colors
        if (colors.Any(a => a != null))
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.PNAM))
            {
                for (int i = 0; i < colors.Length; i++)
                {
                    var color = colors[i];
                    if (color == null)
                    {
                        writer.WriteZeros(16);
                    }
                    else
                    {
                        ColorBinaryTranslation.Instance.Write(writer, color.Sunrise);
                        ColorBinaryTranslation.Instance.Write(writer, color.Day);
                        ColorBinaryTranslation.Instance.Write(writer, color.Sunset);
                        ColorBinaryTranslation.Instance.Write(writer, color.Night);
                    }

                    // Special case for older version
                    if (version == 31 && i == 3)
                    {
                        break;
                    }
                }
            }
        }

        // Write alphas
        if (alphas.Any(a => a != null))
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.JNAM))
            {
                for (int i = 0; i < alphas.Length; i++)
                {
                    var alpha = alphas[i];
                    if (alpha == null)
                    {
                        // As in a new WeatherAlpha, and as Fallout 4 starts one: with 0 the layer can't be seen
                        for (int time = 0; time < 4; time++) writer.Write(1f);
                    }
                    else
                    {
                        writer.Write(alpha.Sunrise);
                        writer.Write(alpha.Day);
                        writer.Write(alpha.Sunset);
                        writer.Write(alpha.Night);
                    }
                }
            }
        }

    }

    // Other partials handled in clouds custom ^
    #region Unused
    public static partial void WriteBinaryCloudAlphasCustom(MutagenWriter writer, IWeatherGetter item)
    {
    }

    public static partial void WriteBinaryCloudColorsCustom(MutagenWriter writer, IWeatherGetter item)
    {
    }

    public static partial void WriteBinaryCloudXSpeedsCustom(MutagenWriter writer, IWeatherGetter item)
    {
    }
    #endregion

    public static partial void WriteBinaryDisabledCloudLayersCustom(MutagenWriter writer, IWeatherGetter item)
    {
        var clouds = item.Clouds;
        Span<bool?> enabled = stackalloc bool?[WeatherBinaryCreateTranslation.NumLayers];
        bool any = false;
        for (int i = 0; i < WeatherBinaryCreateTranslation.NumLayers; i++)
        {
            enabled[i] = clouds[i].Enabled;
            any |= enabled[i].HasValue;
        }
        if (!any) return;

        using (HeaderExport.Subrecord(writer, RecordTypes.NAM1))
        {
            uint raw = 0;
            uint index = 1;
            for (int i = 0; i < WeatherBinaryCreateTranslation.NumLayers; i++)
            {
                var enable = enabled[i] ?? true;
                // Inverse because we're exposing as enabled
                raw = Enums.SetFlag(raw, index, !enable);
                index <<= 1;
            }
            writer.Write(raw);
        }
    }

    public static partial void WriteBinaryDirectionalAmbientLightingColorsCustom(MutagenWriter writer, IWeatherGetter item)
    {
        if (item.DirectionalAmbientLightingColors is not {} colors) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.DALC))
        {
            colors.Sunrise.WriteToBinary(writer);
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.DALC))
        {
            colors.Day.WriteToBinary(writer);
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.DALC))
        {
            colors.Sunset.WriteToBinary(writer);
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.DALC))
        {
            colors.Night.WriteToBinary(writer);
        }
    }
}

partial class WeatherBinaryOverlay
{
    private readonly IAssetLink<SkyrimTextureAssetType>?[] _cloudTextures = new IAssetLink<SkyrimTextureAssetType>?[29];
    public IReadOnlyList<IAssetLinkGetter<SkyrimTextureAssetType>?> CloudTextures => _cloudTextures;

    private readonly CloudLayer[] _clouds = ArrayExt.Create(WeatherBinaryCreateTranslation.NumLayers, (i) => new CloudLayer());
    public IReadOnlyList<ICloudLayerGetter> Clouds => _clouds;

    int? _directionalLoc;

    partial void CloudsCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        WeatherBinaryCreateTranslation.FillBinaryCloudYSpeeds(
            new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)),
            _clouds);
    }

    public partial ParseResult CloudXSpeedsCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        WeatherBinaryCreateTranslation.FillBinaryCloudXSpeeds(
            new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)),
            _clouds);
        return null;
    }

    public partial ParseResult CloudAlphasCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        WeatherBinaryCreateTranslation.FillBinaryCloudAlphas(
            new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)),
            _clouds);
        return null;
    }

    public partial ParseResult CloudColorsCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        WeatherBinaryCreateTranslation.FillBinaryCloudColors(
            new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)),
            _clouds);
        return null;
    }

    public partial ParseResult DisabledCloudLayersCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        WeatherBinaryCreateTranslation.FillBinaryDisabledCloudLayers(
            new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)),
            _clouds);
        return null;
    }

    partial void DirectionalAmbientLightingColorsCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (_directionalLoc.HasValue) return;
        _directionalLoc = (ushort)(stream.Position - offset);
    }

    public partial IWeatherAmbientColorSetGetter? GetDirectionalAmbientLightingColorsCustom()
    {
        if (!_directionalLoc.HasValue) return null;
        var frame = new MutagenFrame(new MutagenMemoryReadStream(_recordData.Slice(_directionalLoc.Value), _package.MetaData));
        try
        {
            return WeatherBinaryCreateTranslation.GetBinaryDirectionalAmbientLightingColors(frame);
        }
        catch (Exception ex)
            when (MalformedDataException.RecordEnded(ex, frame.Position, frame.Reader.Length, RecordTypes.DALC, _package.MetaData.Constants) is { } ended)
        {
            // Read when asked for, outside the record's own read: a weather that ends inside its 4 DALC is refused here
            throw ended;
        }
    }

    private ParseResult CustomRecordFallback(
        OverlayStream stream,
        int finalPos,
        int offset,
        RecordType type,
        PreviousParse lastParsed,
        TypedParseParams translationParams = default)
    {
        if (type == RecordTypes.EDID)
        {
            return base.FillRecordType(
                stream: stream,
                finalPos: finalPos,
                offset: offset,
                type: type,
                recordParseCount: null,
                lastParsed: lastParsed,
                translationParams: translationParams);
        }
        if (type == RecordTypes.ONAM)
        {
            WeatherBinaryCreateTranslation.FillOlderCloudYSpeeds(
                new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)),
                _clouds);
            return default(int?);
        }
        WeatherBinaryCreateTranslation.FillCloudTexture(
            new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)),
            type,
            _cloudTextures);
        return default(int?);
    }
}
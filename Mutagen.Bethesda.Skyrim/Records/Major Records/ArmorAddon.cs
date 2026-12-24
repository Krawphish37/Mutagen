using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Skyrim.Assets;

namespace Mutagen.Bethesda.Skyrim;

public partial class ArmorAddon
{
    public IGenderedItem<Boolean> WeightSliderEnabled { get; set; } = new GenderedItem<Boolean>(default, default);
    IGenderedItemGetter<Boolean> IArmorAddonGetter.WeightSliderEnabled => this.WeightSliderEnabled;
}

partial class ArmorAddonCommon
{
    public static partial IEnumerable<IAssetLinkGetter> GetInferredAssetLinks(IArmorAddonGetter obj, Type? assetType)
    {
        if (assetType != null && assetType != typeof(SkyrimModelAssetType)) yield break;
        
        IEnumerable<IAssetLink> TryToAddWeightModel(string path) {
            var otherWeight = GetOtherWeight(path);
            if (otherWeight != null)
            {
                yield return otherWeight;
            }
        }

        if (obj.WorldModel?.Female != null)
        {
            foreach (var assetLink in TryToAddWeightModel(obj.WorldModel.Female.File.GivenPath)) yield return assetLink;
        }

        if (obj.WorldModel?.Male != null)
        {
            foreach (var assetLink in TryToAddWeightModel(obj.WorldModel.Male.File.GivenPath)) yield return assetLink;
        }

        if (obj.FirstPersonModel?.Female != null)
        {
            foreach (var assetLink in TryToAddWeightModel(obj.FirstPersonModel.Female.File.GivenPath))
                yield return assetLink;
        }

        if (obj.FirstPersonModel?.Male != null)
        {
            foreach (var assetLink in TryToAddWeightModel(obj.FirstPersonModel.Male.File.GivenPath))
                yield return assetLink;
        }
    }

    internal static IAssetLink? GetOtherWeight(string path) {
        const string zeroSuffix = "_0";
        const string oneSuffix = "_1";

        var name = Path.GetFileNameWithoutExtension(path);
        if (name.Length < 3) return null;

        if (name.EndsWith(oneSuffix, StringComparison.Ordinal))
        {
            return ReplaceWeightSuffix(zeroSuffix, path, name);
        }

        if (name.EndsWith(zeroSuffix, StringComparison.Ordinal))
        {
            return ReplaceWeightSuffix(oneSuffix, path, name);
        }

        return null;
    }

    internal static IAssetLink ReplaceWeightSuffix(string newFileSuffix, string path, string name)
    {
        var dir = Path.GetDirectoryName(path);
        var newFile = name[..^2] + newFileSuffix + Path.GetExtension(path);
        return dir == null ? new AssetLink<SkyrimModelAssetType>(newFile) : new AssetLink<SkyrimModelAssetType>(Path.Combine(dir, newFile));
    }
}

partial class ArmorAddonSetterCommon
{
    private static partial void RemapInferredAssetLinks(
        IArmorAddon obj,
        IReadOnlyDictionary<IAssetLinkGetter, string> mapping,
        AssetLinkQuery queryCategories)
    {
        // Let the linked asset remap function handle this
    }
}

partial class ArmorAddonBinaryCreateTranslation
{
    public static bool IsEnabled(byte b) => Enums.HasFlag(b, (byte)2);

    internal static byte OtherBits(byte b) => (byte)(b & ~2);

    internal static byte Stored(bool enabled, byte other) => (byte)(OtherBits(other) | (enabled ? 2 : 0));

    public static partial void FillBinaryWeightSliderEnabledCustom(MutagenFrame frame, IArmorAddonInternal item)
    {
        // Bit 0x02 is WeightSliderEnabled; the other bits are kept in WeightSliderUnknown, as in Fallout 4 (M113)
        var male = frame.ReadUInt8();
        var female = frame.ReadUInt8();
        item.WeightSliderEnabled = new GenderedItem<bool>(IsEnabled(male), IsEnabled(female));
        item.WeightSliderUnknown = new GenderedItem<byte>(OtherBits(male), OtherBits(female));
    }

    public static partial void FillBinaryBodyTemplateCustom(MutagenFrame frame, IArmorAddonInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.BodyTemplate));
        item.BodyTemplate = BodyTemplateBinaryCreateTranslation.Parse(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class ArmorAddonBinaryWriteTranslation
{
    public static partial void WriteBinaryWeightSliderEnabledCustom(MutagenWriter writer, IArmorAddonGetter item)
    {
        var weightSlider = item.WeightSliderEnabled;
        var other = item.WeightSliderUnknown;
        writer.Write(ArmorAddonBinaryCreateTranslation.Stored(weightSlider.Male, other.Male));
        writer.Write(ArmorAddonBinaryCreateTranslation.Stored(weightSlider.Female, other.Female));
    }

    public static partial void WriteBinaryBodyTemplateCustom(MutagenWriter writer, IArmorAddonGetter item)
    {
        if (item.BodyTemplate is {} templ)
        {
            BodyTemplateBinaryWriteTranslation.Write(writer, templ);
        }
    }
}

partial class ArmorAddonBinaryOverlay
{
    public IGenderedItemGetter<Boolean> WeightSliderEnabled => GetWeightSliderEnabledCustom();
    
    public IGenderedItemGetter<Boolean> GetWeightSliderEnabledCustom() => _DNAMLocation.HasValue
        ? new GenderedItem<bool>(
            ArmorAddonBinaryCreateTranslation.IsEnabled(_recordData[_DNAMLocation.Value.Min + 2]),
            ArmorAddonBinaryCreateTranslation.IsEnabled(_recordData[_DNAMLocation.Value.Min + 3]))
        : new GenderedItem<bool>(default, default);

    public IGenderedItemGetter<Byte> WeightSliderUnknown => _DNAMLocation.HasValue
        ? new GenderedItem<byte>(
            ArmorAddonBinaryCreateTranslation.OtherBits(_recordData[_DNAMLocation.Value.Min + 2]),
            ArmorAddonBinaryCreateTranslation.OtherBits(_recordData[_DNAMLocation.Value.Min + 3]))
        : new GenderedItem<byte>(default, default);

    private int? _BodyTemplateLocation;
    public partial IBodyTemplateGetter? GetBodyTemplateCustom() => _BodyTemplateLocation.HasValue ? BodyTemplateBinaryOverlay.CustomFactory(new OverlayStream(_recordData.Slice(_BodyTemplateLocation!.Value), _package), _package) : default;
    public bool BodyTemplate_IsSet => _BodyTemplateLocation.HasValue;

    partial void BodyTemplateCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _BodyTemplateLocation = (stream.Position - offset);
    }
}
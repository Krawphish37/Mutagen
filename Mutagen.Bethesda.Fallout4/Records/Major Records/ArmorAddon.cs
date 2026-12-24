using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Noggog;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using RecordTypes = Mutagen.Bethesda.Fallout4.Internals.RecordTypes;

namespace Mutagen.Bethesda.Fallout4;

public partial class ArmorAddon
{
    [Flags]
    public enum MajorFlag
    {
        NoUnderarmorScaling = 0x0000_0040,
        HiResFirstPersonOnly = 0x4000_0000
    }

    public IGenderedItem<Boolean> WeightSliderEnabled { get; set; } = new GenderedItem<Boolean>(default, default);
    IGenderedItemGetter<Boolean> IArmorAddonGetter.WeightSliderEnabled => this.WeightSliderEnabled;
}


partial class ArmorAddonBinaryCreateTranslation
{
    public static bool IsEnabled(byte b) => Enums.HasFlag(b, (byte)2);

    internal static byte OtherBits(byte b) => (byte)(b & ~2);

    internal static byte Stored(bool enabled, byte other) => (byte)(OtherBits(other) | (enabled ? 2 : 0));

    public static partial void FillBinaryWeightSliderEnabledCustom(MutagenFrame frame, IArmorAddonInternal item)
    {
        // Bit 0x02 is WeightSliderEnabled; the other bits are kept in WeightSliderUnknown (Fallout4.esm: 03 in 20 ARMA, M10)
        var at = ValuePositionRecorder.Here(frame);
        var male = frame.ReadUInt8();
        var female = frame.ReadUInt8();
        if (at >= 0)
        {
            ValuePositionRecorder.At("WeightSliderEnabled.Male", at, 1, 2);
            ValuePositionRecorder.At("WeightSliderUnknown.Male", at, 1, 0xFD);
            ValuePositionRecorder.At("WeightSliderEnabled.Female", at + 1, 1, 2);
            ValuePositionRecorder.At("WeightSliderUnknown.Female", at + 1, 1, 0xFD);
        }
        item.WeightSliderEnabled = new GenderedItem<bool>(IsEnabled(male), IsEnabled(female));
        item.WeightSliderUnknown = new GenderedItem<byte>(OtherBits(male), OtherBits(female));
    }

    public static partial ParseResult FillBinaryBoneDataParseCustom(MutagenFrame frame, IArmorAddonInternal item, PreviousParse lastParsed)
    {
        var genderFrame = frame.ReadSubrecord(RecordTypes.BSMP);

        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, $"{nameof(item.BoneData)}.{(genderFrame.AsInt32() == 0 ? nameof(item.BoneData.Male) : nameof(item.BoneData.Female))}");
        ExtendedList<Bone> list = Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<Bone>.Instance.Parse(
            reader: frame.SpawnAll(),
            triggeringRecord: Bone_Registration.TriggerSpecs,
            transl: Bone.TryCreateFromBinary);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (genderFrame.AsInt32() == 0)
        {
            item.BoneData.Male = list;
        }
        else
        {
            item.BoneData.Female = list;
        }
        return null;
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

    public static partial void WriteBinaryBoneDataParseCustom(MutagenWriter writer, IArmorAddonGetter item)
    {
        var bones = item.BoneData;
        WriteBinaryBoneDataParseCustom(writer, bones.Male, 0);
        WriteBinaryBoneDataParseCustom(writer, bones.Female, 1);
    }

    private static void WriteBinaryBoneDataParseCustom(MutagenWriter writer, IReadOnlyList<IBoneGetter>? bones, int genderInt)
    {
        if (bones == null) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.BSMP))
        {
            writer.Write(genderInt);
        }
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IBoneGetter>.Instance.Write(writer, bones,
            transl: (MutagenWriter subWriter, IBoneGetter subItem, TypedWriteParams conv) =>
            {
                var Item = subItem;
                ((BoneBinaryWriteTranslation)((IBinaryItem)Item).BinaryWriteTranslator).Write(
                    item: Item,
                    writer: subWriter,
                    translationParams: conv);
            });
    }
}

internal partial class ArmorAddonBinaryOverlay
{
    #region WeightSliderEnabled
    public partial IGenderedItemGetter<Boolean> GetWeightSliderEnabledCustom();
    public IGenderedItemGetter<Boolean> WeightSliderEnabled => GetWeightSliderEnabledCustom();
    #endregion
    
    public partial IGenderedItemGetter<Boolean> GetWeightSliderEnabledCustom() => _DNAMLocation.HasValue
        ? new GenderedItem<bool>(
            ArmorAddonBinaryCreateTranslation.IsEnabled(_recordData.Slice(_DNAMLocation.Value.Min + 2)[0]),
            ArmorAddonBinaryCreateTranslation.IsEnabled(_recordData.Slice(_DNAMLocation.Value.Min + 3)[0]))
        : new GenderedItem<bool>(default, default);

    public IGenderedItemGetter<Byte> WeightSliderUnknown => _DNAMLocation.HasValue
        ? new GenderedItem<byte>(
            ArmorAddonBinaryCreateTranslation.OtherBits(_recordData.Slice(_DNAMLocation.Value.Min + 2)[0]),
            ArmorAddonBinaryCreateTranslation.OtherBits(_recordData.Slice(_DNAMLocation.Value.Min + 3)[0]))
        : new GenderedItem<byte>(default, default);

    private GenderedItem<IReadOnlyList<IBoneGetter>?>? _boneData;
    public IGenderedItemGetter<IReadOnlyList<IBoneGetter>?> BoneData => _boneData ?? new GenderedItem<IReadOnlyList<IBoneGetter>?>(null, null);

    public partial ParseResult BoneDataParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var genderFrame = stream.ReadSubrecord(RecordTypes.BSMP);
        _boneData ??= new GenderedItem<IReadOnlyList<IBoneGetter>?>(null, null);
        IReadOnlyList<IBoneGetter> list = this.ParseRepeatedTypelessSubrecord(
            stream: stream,
            translationParams: null,
            trigger: Bone_Registration.TriggerSpecs,
            factory: BoneBinaryOverlay.BoneFactory);
        if (genderFrame.AsInt32() == 0)
        {
            _boneData.Male = list;
        }
        else
        {
            _boneData.Female = list;
        }
        return null;
    }
}
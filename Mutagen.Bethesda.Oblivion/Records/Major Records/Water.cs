using Loqui.Internal;
using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Oblivion;

public partial class Water
{
    [Flags]
    public enum Flag
    {
        CausesDamage = 0x01,
        Reflective = 0x02
    }
}

// The data ends early in older records (2, 42, 62 or 86 bytes), and its last 2 bytes are the damage in every length
partial class WaterDataBinaryCreateTranslation
{
    private static void Last(MutagenFrame frame, IWaterData item)
    {
        if (frame.Remaining == 2) item.Damage = frame.ReadUInt16();
    }

    public static partial void FillBinaryOddExtraBytesCustom(MutagenFrame frame, IWaterData item) => Last(frame, item);

    public static partial void FillBinaryBloodCustomLogicCustom(MutagenFrame frame, IWaterData item) => Last(frame, item);

    public static partial void FillBinaryOilCustomLogicCustom(MutagenFrame frame, IWaterData item) => Last(frame, item);
}

partial class WaterDataBinaryWriteTranslation
{
    private static void Last(MutagenWriter writer, IWaterDataGetter item, WaterData.VersioningBreaks end)
    {
        if (item.Versioning.HasFlag(end)) writer.Write(item.Damage);
    }

    public static partial void WriteBinaryBloodCustomLogicCustom(MutagenWriter writer, IWaterDataGetter item) => Last(writer, item, WaterData.VersioningBreaks.Break1);

    public static partial void WriteBinaryOilCustomLogicCustom(MutagenWriter writer, IWaterDataGetter item) => Last(writer, item, WaterData.VersioningBreaks.Break2);

    public static partial void WriteBinaryOddExtraBytesCustom(MutagenWriter writer, IWaterDataGetter item) => Last(writer, item, WaterData.VersioningBreaks.Break3);
}

partial class WaterBinaryCreateTranslation
{
    public static WaterData CreateCustom(MutagenFrame frame)
    {
        var subHeader = frame.GetSubrecordHeader();

        if (subHeader.ContentLength == 2)
        {
            return new WaterData()
            {
                Versioning = WaterData.VersioningBreaks.Break0,
                Damage = frame.ReadSubrecord().AsUInt16()
            };
        }
        else
        {
            return WaterData.CreateFromBinary(frame);
        }
    }

    public static partial void FillBinaryDataCustom(MutagenFrame frame, IWaterInternal item, PreviousParse lastParsed)
    {
        item.Data = CreateCustom(frame);
    }
}

partial class WaterBinaryWriteTranslation
{
    public static partial void WriteBinaryDataCustom(MutagenWriter writer, IWaterGetter item)
    {
        if (item.Data is not { } data) return;
        if (data.Versioning.HasFlag(WaterData.VersioningBreaks.Break0))
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.DATA)) writer.Write(data.Damage);
            return;
        }
        data.WriteToBinary(writer);
    }
}

partial class WaterSetterTranslationCommon
{
    // Copying the data stops at the break where an older record's data ends, and the damage behind it is read in every length
    partial void DeepCopyInCustom(IWater item, IWaterGetter rhs, ErrorMaskBuilder? errorMask, TranslationCrystal? copyMask, bool deepCopy)
    {
        if (item.Data is not { } data || rhs.Data is not { } from || ReferenceEquals(data, from)) return;
        if (!(copyMask?.GetShouldTranslate((int)Water_FieldIndex.Data) ?? true)) return;
        if (!(copyMask?.GetSubCrystal((int)Water_FieldIndex.Data)?.GetShouldTranslate((int)WaterData_FieldIndex.Damage) ?? true)) return;
        data.Damage = from.Damage;
    }
}

partial class WaterBinaryOverlay
{
    private WaterData? _waterData;

    partial void DataCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        this._waterData = WaterBinaryCreateTranslation.CreateCustom(new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)));
    }

    public partial IWaterDataGetter? GetDataCustom() => _waterData;
}

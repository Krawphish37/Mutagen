using Mutagen.Bethesda.Binary;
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

public partial class WaterData
{
    // The displacement's first three values are in the form of 86 bytes too, which ends in front of Break3
    partial void VersioningPassedByHand(ref VersioningBreaks passed)
    {
        if (DisplacementSimulatorForce != 0 || DisplacementSimulatorVelocity != 0 || DisplacementSimulatorFalloff != 0)
        {
            passed |= VersioningBreaks.Break0 | VersioningBreaks.Break1 | VersioningBreaks.Break2;
        }
    }
}

// The data ends early in older records (2, 42, 62 or 86 bytes), and its last 2 bytes are the damage in every length
partial class WaterDataBinaryCreateTranslation
{
    private static void Last(MutagenFrame frame, IWaterData item)
    {
        if (frame.Remaining != 2) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Damage");
        item.Damage = frame.ReadUInt16();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    // What the form of 86 bytes and the one of 42 have in the place of the later forms' values: 12 bytes, and the damage. Without the
    // damage too (made: official reads 84 and 40 bytes)
    private const int OldFormLength = 14;

    private static bool IsOldForm(MutagenFrame frame) => frame.Remaining is OldFormLength or OldFormLength - 2;

    // 86 bytes: behind the rain's force, velocity and falloff those of the displacement, 0.4, 0.6 and 0.985 on both there are (0BE52F and
    // 06DEC7:Oblivion.esm), as in most of the 102 bytes. There is no dampener and no starting size
    public static partial void FillBinaryOddExtraBytesCustom(MutagenFrame frame, IWaterData item)
    {
        if (!IsOldForm(frame)) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "DisplacementSimulatorForce");
        item.DisplacementSimulatorForce = frame.ReadFloat();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "DisplacementSimulatorVelocity");
        item.DisplacementSimulatorVelocity = frame.ReadFloat();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "DisplacementSimulatorFalloff");
        item.DisplacementSimulatorFalloff = frame.ReadFloat();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        Last(frame, item);
    }

    // 42 bytes: two whole numbers and a color (090DDC and 03AFD4:Oblivion.esm)
    public static partial void FillBinaryBloodCustomLogicCustom(MutagenFrame frame, IWaterData item)
    {
        if (!IsOldForm(frame)) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Unknown2");
        item.Unknown2 = frame.ReadInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Unknown3");
        item.Unknown3 = frame.ReadInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "UnknownColor");
        item.UnknownColor = frame.ReadColor(ColorBinaryType.Alpha);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        Last(frame, item);
    }

    public static partial void FillBinaryOilCustomLogicCustom(MutagenFrame frame, IWaterData item) => Last(frame, item);
}

partial class WaterDataBinaryWriteTranslation
{
    public static partial void WriteBinaryBloodCustomLogicCustom(MutagenWriter writer, IWaterDataGetter item)
    {
        if (!item.Versioning.HasFlag(WaterData.VersioningBreaks.Break1)) return;
        writer.Write(item.Unknown2);
        writer.Write(item.Unknown3);
        writer.Write(item.UnknownColor, ColorBinaryType.Alpha);
        writer.Write(item.Damage);
    }

    public static partial void WriteBinaryOilCustomLogicCustom(MutagenWriter writer, IWaterDataGetter item)
    {
        if (item.Versioning.HasFlag(WaterData.VersioningBreaks.Break2)) writer.Write(item.Damage);
    }

    public static partial void WriteBinaryOddExtraBytesCustom(MutagenWriter writer, IWaterDataGetter item)
    {
        if (!item.Versioning.HasFlag(WaterData.VersioningBreaks.Break3)) return;
        writer.Write(item.DisplacementSimulatorForce);
        writer.Write(item.DisplacementSimulatorVelocity);
        writer.Write(item.DisplacementSimulatorFalloff);
        writer.Write(item.Damage);
    }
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
                Versioning = WaterData.VersioningBreaks.Break0
                    | WaterData.VersioningBreaks.Break1
                    | WaterData.VersioningBreaks.Break2
                    | WaterData.VersioningBreaks.Break3,
                Damage = ReadDamage(frame)
            };
        }
        else
        {
            return WaterData.CreateFromBinary(frame);
        }
    }

    private static ushort ReadDamage(MutagenFrame frame)
    {
        frame.ReadSubrecordHeader();
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Damage");
        var ret = frame.ReadUInt16();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        return ret;
    }

    public static partial void FillBinaryDataCustom(MutagenFrame frame, IWaterInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Data");
        item.Data = CreateCustom(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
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

partial class WaterBinaryOverlay
{
    private WaterData? _waterData;

    partial void DataCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        this._waterData = WaterBinaryCreateTranslation.CreateCustom(new MutagenFrame(new MutagenInterfaceReadStream(stream, _package.MetaData)));
    }

    public partial IWaterDataGetter? GetDataCustom() => _waterData;
}

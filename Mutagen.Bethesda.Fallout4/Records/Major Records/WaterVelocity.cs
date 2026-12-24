using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Fallout4;

partial class CellWaterVelocity
{
    partial void CustomCtor()
    {
        // Three whole rows of 16 bytes, as every cell's current has them
        Unknown2 = RestOfThreeRows;
    }

    internal static byte[] RestOfThreeRows =>
        new byte[CellWaterVelocityBinaryWriteTranslation.ThreeRows - CellWaterVelocityBinaryWriteTranslation.Unknown2Offset];
}

partial class CellWaterVelocitySetterCommon
{
    private static void Unknown2CustomClear(ICellWaterVelocity item) => item.Unknown2 = CellWaterVelocity.RestOfThreeRows;
}

// XWCN is the number of 16-byte rows of the XWCU behind it: the game reads it and takes the subrecord that comes next for
// that many rows, whatever its name is. All 359 records that hold one of them hold both, and the number fits (024B05:DLCCoast.esm
// has 4, the others 3). So it is written from the current, and not at all without one; the property keeps what the file held
partial class CellWaterVelocityBinaryWriteTranslation
{
    internal const int RowLength = 16;
    internal const int ThreeRows = 3 * RowLength;

    /// <summary>Where Unknown2 begins in XWCU; it goes on to the end</summary>
    internal const int Unknown2Offset = 28;

    internal static void WriteRowCount(MutagenWriter writer, int length)
    {
        using (HeaderExport.Subrecord(writer, RecordTypes.XWCN))
        {
            writer.Write(length / RowLength);
        }
    }

    /// <summary>
    /// The length that XWCU is written with: whole rows, and three at least. The third row says what shape the current has, by
    /// which the game finds the next one, so a current that is cut off before its end is read out of what lies behind it
    /// </summary>
    internal static int WrittenLength(ICellWaterVelocityGetter current)
    {
        var rows = (Unknown2Offset + current.Unknown2.Length + RowLength - 1) / RowLength;
        return Math.Max(ThreeRows, rows * RowLength);
    }

    public static partial void WriteBinaryUnknown2Custom(MutagenWriter writer, ICellWaterVelocityGetter item)
    {
        writer.Write(item.Unknown2);
        writer.WriteZeros((uint)(WrittenLength(item) - Unknown2Offset - item.Unknown2.Length));
    }
}

partial class CellWaterVelocityBinaryCreateTranslation
{
    public static partial void FillBinaryUnknown2Custom(MutagenFrame frame, ICellWaterVelocity item)
    {
        var at = ValuePositionRecorder.Here(frame);
        item.Unknown2 = frame.ReadRemainingBytes();
        ValuePositionRecorder.Value(frame, nameof(item.Unknown2), at);
    }
}

partial class CellBinaryCreateTranslation
{
    public static partial void FillBinaryXWCNCustom(MutagenFrame frame, ICellInternal item, PreviousParse lastParsed)
    {
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
        item.XWCN = frame.ReadRemainingBytes();
    }
}

partial class CellBinaryWriteTranslation
{
    public static partial void WriteBinaryXWCNCustom(MutagenWriter writer, ICellGetter item)
    {
        if (item.WaterVelocity is not { } current) return;
        CellWaterVelocityBinaryWriteTranslation.WriteRowCount(writer, CellWaterVelocityBinaryWriteTranslation.WrittenLength(current));
    }
}

partial class PlacedObjectBinaryCreateTranslation
{
    public static partial void FillBinaryXWCNCustom(MutagenFrame frame, IPlacedObjectInternal item, PreviousParse lastParsed)
    {
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
        item.XWCN = frame.ReadRemainingBytes();
    }
}

partial class PlacedObjectBinaryWriteTranslation
{
    public static partial void WriteBinaryXWCNCustom(MutagenWriter writer, IPlacedObjectGetter item)
    {
        if (item.WaterVelocity is not { } current) return;
        CellWaterVelocityBinaryWriteTranslation.WriteRowCount(
            writer,
            current.Versioning.HasFlag(WaterVelocity.VersioningBreaks.Break0)
                ? CellWaterVelocityBinaryWriteTranslation.ThreeRows
                : CellWaterVelocityBinaryWriteTranslation.ThreeRows + CellWaterVelocityBinaryWriteTranslation.RowLength);
    }
}

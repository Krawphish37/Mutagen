using Mutagen.Bethesda.Skyrim.Internals;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Skyrim;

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

// XWCN is the number of 16-byte rows of the XWCU behind it. All 205 records that hold XWCN hold both, and the number fits
// (009BE0:Skyrim.esm has 4, the placed objects 3). Fallout 4 takes the subrecord behind XWCN for its rows, whatever its name is.
// So it is written from the current, and not at all without one; the property keeps what the file held. 20 old cells have XWCS
// in its place, always with the number of rows too (3 before 48 bytes, 015517:Skyrim.esm): on them XWCS is written so
partial class CellWaterVelocityBinaryWriteTranslation
{
    internal const int RowLength = 16;
    internal const int ThreeRows = 3 * RowLength;

    /// <summary>Where Unknown2 begins in XWCU; it goes on to the end</summary>
    internal const int Unknown2Offset = 28;

    internal static void WriteRowCount(MutagenWriter writer, RecordType count, int length)
    {
        using (HeaderExport.Subrecord(writer, count))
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

    public static partial void FillBinaryXWCSCustom(MutagenFrame frame, ICellInternal item, PreviousParse lastParsed)
    {
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
        item.XWCS = frame.ReadRemainingBytes();
    }
}

partial class CellBinaryWriteTranslation
{
    public static partial void WriteBinaryXWCNCustom(MutagenWriter writer, ICellGetter item)
    {
        if (item.WaterVelocity is not { } current) return;
        if (item.XWCN == null && item.XWCS != null) return;
        CellWaterVelocityBinaryWriteTranslation.WriteRowCount(writer, RecordTypes.XWCN, CellWaterVelocityBinaryWriteTranslation.WrittenLength(current));
    }

    public static partial void WriteBinaryXWCSCustom(MutagenWriter writer, ICellGetter item)
    {
        // Behind XWCN it would stand in the place of the rows
        if (item.XWCS == null || item.XWCN != null) return;
        if (item.WaterVelocity is not { } current) return;
        CellWaterVelocityBinaryWriteTranslation.WriteRowCount(writer, RecordTypes.XWCS, CellWaterVelocityBinaryWriteTranslation.WrittenLength(current));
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
        if (item.WaterVelocity == null) return;
        if (item.XWCN == null && item.XWCS != null) return;
        CellWaterVelocityBinaryWriteTranslation.WriteRowCount(writer, RecordTypes.XWCN, CellWaterVelocityBinaryWriteTranslation.ThreeRows);
    }
}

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
        Unknown2 = new byte[CellWaterVelocityBinaryWriteTranslation.ThreeRows - CellWaterVelocityBinaryWriteTranslation.Unknown2Offset];
    }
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
        CellWaterVelocityBinaryWriteTranslation.WriteRowCount(
            writer,
            CellWaterVelocityBinaryWriteTranslation.Unknown2Offset + current.Unknown2.Length);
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

using Mutagen.Bethesda.Skyrim.Internals;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Skyrim;

partial class CellWaterVelocity
{
    partial void CustomCtor()
    {
        // Three whole rows of 16 bytes, as every cell's current has them
        Unknown2 = new byte[CellWaterVelocityBinaryWriteTranslation.ThreeRows - CellWaterVelocityBinaryWriteTranslation.Unknown2Offset];
    }
}

// XWCN is the number of 16-byte rows of the XWCU behind it. All 205 records that hold XWCN hold both, and the number fits
// (009BE0:Skyrim.esm has 4, the placed objects 3). Fallout 4 takes the subrecord behind XWCN for its rows, whatever its name is.
// So it is written from the current, and not at all without one; the property keeps what the file held. 20 old cells have XWCS
// in its place, with the same number (015517:Skyrim.esm): they stay so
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
        if (item.XWCN == null && item.XWCS != null) return;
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
        if (item.WaterVelocity == null) return;
        if (item.XWCN == null && item.XWCS != null) return;
        CellWaterVelocityBinaryWriteTranslation.WriteRowCount(writer, CellWaterVelocityBinaryWriteTranslation.ThreeRows);
    }
}

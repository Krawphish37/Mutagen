using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Noggog;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Fallout3;

partial class CellSubBlockBinaryOverlay
{
    public IReadOnlyList<ICellGetter> Cells { get; private set; } = Array.Empty<ICellGetter>();

    partial void CellsCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        this.Cells = BinaryOverlayList.FactoryByArray<ICellGetter>(
            mem: stream.RemainingMemory,
            package: _package,
            translationParams: null,
            getter: (s, p, recConv) => CellBinaryOverlay.CellFactory(new OverlayStream(s, p), p, recConv),
            locs: CellBinaryOverlay.ParseRecordLocations(
                stream: stream,
                package: _package));
    }
}

partial class CellSubBlockBinaryWriteTranslation
{
    /// <summary>
    /// The cells as they are written, each with the flag of an indoor cell: only indoor cells stand in a sub-block of this class. The writer
    /// that uses several threads doesn't come through here and calls <see cref="CellGroupExt.WithInteriorFlag"/> itself
    /// </summary>
    internal static IEnumerable<ICellGetter> CellsToWrite(ICellSubBlockGetter item) => item.Cells.Select(cell => cell.WithInteriorFlag());
}

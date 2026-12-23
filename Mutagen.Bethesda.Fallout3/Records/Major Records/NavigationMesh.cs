using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Internals;
using Noggog;
using System.Buffers.Binary;

namespace Mutagen.Bethesda.Fallout3;

public partial class NavigationMesh
{
    [Flags]
    public enum MajorFlag : uint
    {
        AutoGen = 0x0400_0000,
    }
}

partial class NavigationMeshBinaryCreateTranslation
{
    public static partial void FillBinaryDataCustom(MutagenFrame frame, INavigationMeshInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Data");
        item.Data = NavigationMeshData.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class NavigationMeshBinaryWriteTranslation
{
    // The game takes a triangle count from here up for that of a bad navmesh, and takes this off it. No installed one has it
    private const uint BadNavmesh = 0x1000_0000;

    /// <summary>
    /// The game makes room for as many entries as DATA says and reads that many of each list. So the five counts are those of
    /// the lists that follow (as on all 14,872 installed navmeshes with a DATA), whatever the properties say.
    /// </summary>
    public static partial void WriteBinaryDataCustom(MutagenWriter writer, INavigationMeshGetter item)
    {
        if (item.Data is not { } data) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.DATA))
        {
            FormLinkBinaryTranslation.Instance.Write(writer, data.Cell);
            writer.Write((uint)(item.Vertices?.Count ?? 0));
            writer.Write((uint)(item.Triangles?.Count ?? 0) | (data.TriangleCount & ~(BadNavmesh - 1)));
            writer.Write((uint)(item.EdgeLinks?.Count ?? 0));
            writer.Write((uint)(item.CoverTriangles?.Count ?? 0));
            writer.Write((uint)(item.DoorLinks?.Count ?? 0));
        }
    }
}

partial class NavmeshGridBinaryCreateTranslation
{
    public static partial void FillBinaryCellsCustom(MutagenFrame frame, INavmeshGrid item)
    {
        while (frame.Remaining >= 2)
        {
            var count = frame.ReadUInt16();
            var cell = new NavmeshGridCell();
            for (int i = 0; i < count; i++)
            {
                cell.Triangles.Add(frame.ReadUInt16());
            }
            item.Cells.Add(cell);
        }
    }
}

partial class NavmeshGridBinaryWriteTranslation
{
    public static partial void WriteBinaryCellsCustom(MutagenWriter writer, INavmeshGridGetter item)
    {
        foreach (var cell in item.Cells)
        {
            writer.Write(checked((ushort)cell.Triangles.Count));
            foreach (var triangle in cell.Triangles)
            {
                writer.Write(triangle);
            }
        }
    }
}

partial class NavmeshGridBinaryOverlay
{
    private IReadOnlyList<INavmeshGridCellGetter>? _cells;

    public IReadOnlyList<INavmeshGridCellGetter> Cells => _cells ??= ConstructCells();

    private IReadOnlyList<INavmeshGridCellGetter> ConstructCells()
    {
        var mem = _structData.Slice(0x24);
        var span = mem.Span;
        var locs = new List<int>();
        int pos = 0;
        while (pos + 2 <= span.Length)
        {
            locs.Add(pos);
            pos += 2 + BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos)) * 2;
        }
        return BinaryOverlayList.FactoryByArray<INavmeshGridCellGetter>(
            mem,
            _package,
            static (s, p) => NavmeshGridCellBinaryOverlay.NavmeshGridCellFactory(s, p),
            locs);
    }
}

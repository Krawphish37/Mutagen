using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Plugins;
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

    /// <summary>The layout this library reads and writes: NVER on all 14,872 installed navmeshes with a geometry, and on all maps</summary>
    internal const uint CurrentVersion = 11;

    partial void CustomCtor()
    {
        // Without NVER the game takes a navmesh for version 1: 20 bytes of DATA and links of 46 bytes, where 24 and 10 are written.
        // Only for a new one: while one is being read it has no FormKey yet, and the deleted ones of BrokenSteel.esm and ThePitt.esm
        // hold nothing at all. A copy takes what its source holds
        if (!FormKey.IsNull) Version = CurrentVersion;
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
        // A navmesh without lists may lack DATA. With them it is needed: without the counts the game has no room for the lists.
        // Without a cell it takes the one whose group the navmesh stands in
        var data = item.Data;
        if (data == null && item.Vertices == null && item.Triangles == null && item.CoverTriangles == null && item.DoorLinks == null && item.EdgeLinks == null) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.DATA))
        {
            FormLinkBinaryTranslation.Instance.Write(writer, data?.Cell ?? FormLink<ICellGetter>.Null);
            writer.Write((uint)(item.Vertices?.Count ?? 0));
            writer.Write((uint)(item.Triangles?.Count ?? 0) | ((data?.TriangleCount ?? 0) & ~(BadNavmesh - 1)));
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

partial class NavigationMeshSetterCommon
{
    private static void VersionCustomClear(INavigationMesh item) => item.Version = NavigationMesh.CurrentVersion;
}

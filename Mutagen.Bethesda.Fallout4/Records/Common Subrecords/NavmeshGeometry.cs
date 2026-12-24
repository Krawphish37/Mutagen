using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;
using System.Buffers.Binary;
using System.Collections;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Fallout4;

public partial class NavmeshGeometry
{
    partial void CustomCtor()
    {
        Parent = new CellNavmeshParent();
    }
}
    
partial class NavmeshGeometryBinaryCreateTranslation
{
    /// <summary>
    /// GridSize x GridSize arrays, each a 4-byte count and that many Int16, on all 27,734 installed navmeshes. If one didn't fit, it
    /// and what follows would be in Unknown, as is what one of them has behind its arrays.
    /// </summary>
    public static partial void FillBinaryGridArraysCustom(MutagenFrame frame, INavmeshGeometry item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.GridArrays));
        var data = frame.GetMemory(checked((int)frame.Remaining));
        ulong arrays = (ulong)item.GridSize * item.GridSize;
        int pos = 0;
        for (ulong i = 0; i < arrays && HoldsGridArray(data, pos, out var length); i++)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, item.GridArrays.Count);
            item.GridArrays.Add(NavmeshGridArray.CreateFromBinary(frame.SpawnWithLength(length)));
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
            pos += length;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    /// <summary>Whether a whole grid array (its 4-byte count and that many Int16) lies at <paramref name="pos"/></summary>
    internal static bool HoldsGridArray(ReadOnlyMemorySlice<byte> data, int pos, out int length)
    {
        length = 0;
        if (data.Length - pos < 4) return false;
        var count = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos));
        if (count > (data.Length - pos - 4) / 2) return false;
        length = 4 + (int)count * 2;
        return true;
    }

    public static partial void FillBinaryParentCustom(MutagenFrame frame, INavmeshGeometry item)
    {
        item.Parent = GetBinaryParent(frame);
    }

    public static ANavmeshParent GetBinaryParent<TReader>(TReader frame)
        where TReader : IMutagenReadStream
    {
        // Value positions: noted as Parent's values (the caller reads Parent); a null worldspace picks the cell class
        var at = ValuePositionRecorder.Here(frame);
        var formKey = FormKeyBinaryTranslation.Instance.Parse(frame);
        if (formKey.IsNull)
        {
            var cell = new CellNavmeshParent();
            cell.UnusedWorldspaceParent.SetTo(formKey);
            cell.Parent.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
            if (at >= 0)
            {
                ValuePositionRecorder.At("Parent.UnusedWorldspaceParent", at, 4);
                ValuePositionRecorder.At("Parent.Parent", at + 4, 4);
            }
            return cell;
        }
        else
        {
            var wrld = new WorldspaceNavmeshParent();
            wrld.Parent.SetTo(formKey);
            wrld.Coordinates = P2Int16BinaryTranslation<TReader, MutagenWriter>.Instance.Parse(reader: frame, swapCoords: true);
            if (at >= 0)
            {
                ValuePositionRecorder.At("Parent.Parent", at, 4);
                // Stored Y then X
                ValuePositionRecorder.At("Parent.Coordinates", at + 4, 4, converted: true);
            }
            return wrld;
        }
    }
}

partial class NavmeshGeometryBinaryWriteTranslation
{
    public static partial void WriteBinaryGridArraysCustom(MutagenWriter writer, INavmeshGeometryGetter item)
    {
        // The file holds no count of the arrays: a reader takes GridSize x GridSize of them, and any more as what follows. So more
        // never come from a file, and are refused. Fewer do, from a subrecord that ends early, and are saved as they were read
        var arrays = (ulong)item.GridSize * item.GridSize;
        if ((ulong)item.GridArrays.Count > arrays)
        {
            throw new ArgumentException(
                $"{nameof(item.GridArrays)} has {item.GridArrays.Count} arrays, but {nameof(item.GridSize)} {item.GridSize} takes {arrays} ({item.GridSize} x {item.GridSize})");
        }
        foreach (var array in item.GridArrays)
        {
            array.WriteToBinary(writer);
        }
    }

    public static partial void WriteBinaryParentCustom(MutagenWriter writer, INavmeshGeometryGetter item)
    {
        item.Parent.WriteToBinary(writer);
    }
}

partial class NavmeshGeometryBinaryOverlay
{
    public IReadOnlyList<INavmeshTriangleGetter> Triangles =>
        new TrianglesOverlay(
            _structData,
            _package,
            trianglesStartPos: VerticesEndingPos);

    // Only made when asked for: a navmesh has up to 144 of them, and most callers want something else of it
    private IReadOnlyList<INavmeshGridArrayGetter>? _gridArrays;
    public IReadOnlyList<INavmeshGridArrayGetter> GridArrays => _gridArrays ??= ReadGridArrays();

    private IReadOnlyList<INavmeshGridArrayGetter> ReadGridArrays()
    {
        var ret = new List<INavmeshGridArrayGetter>();
        for (int pos = WaypointsEndingPos + 0x24; pos < GridArraysEndingPos;)
        {
            NavmeshGeometryBinaryCreateTranslation.HoldsGridArray(_structData, pos, out var length);
            ret.Add(NavmeshGridArrayBinaryOverlay.NavmeshGridArrayFactory(_structData.Slice(pos, length), _package));
            pos += length;
        }
        return ret;
    }

    partial void CustomGridArraysEndPos()
    {
        int pos = WaypointsEndingPos + 0x24;
        ulong arrays = (ulong)GridSize * GridSize;
        for (ulong i = 0; i < arrays && NavmeshGeometryBinaryCreateTranslation.HoldsGridArray(_structData, pos, out var length); i++)
        {
            pos += length;
        }
        GridArraysEndingPos = pos;
    }

    public partial IANavmeshParentGetter GetParentCustom(int location)
    {
        return NavmeshGeometryBinaryCreateTranslation.GetBinaryParent(new OverlayStream(_structData.Slice(8), _package));
    }

    partial void CustomTrianglesEndPos()
    {
        var count = BinaryPrimitives.ReadUInt32LittleEndian(_structData.Slice(VerticesEndingPos));
        TrianglesEndingPos = VerticesEndingPos + checked((int)((count * 0x15) + 4));
    }

    class TrianglesOverlay : IReadOnlyList<INavmeshTriangleGetter>
    {
        private ReadOnlyMemorySlice<byte> _data;
        private BinaryOverlayFactoryPackage _package;
        private int _trianglesStartPos;
        private int _trianglesCount;

        public TrianglesOverlay(
            ReadOnlyMemorySlice<byte> data,
            BinaryOverlayFactoryPackage package,
            int trianglesStartPos)
        {
            this._data = data;
            this._package = package;
            this._trianglesStartPos = trianglesStartPos;
            this._trianglesCount = BinaryPrimitives.ReadInt32LittleEndian(this._data.Slice(this._trianglesStartPos));
            this._trianglesStartPos += 4;
        }

        public INavmeshTriangleGetter this[int index]
        {
            get
            {
                var triangleLoc = _trianglesStartPos + (index * 0x15);
                var triangle = NavmeshTriangleBinaryOverlay.NavmeshTriangleFactory(
                    _data.Slice(triangleLoc),
                    _package);
                return triangle;
            }
        }

        public int Count => _trianglesCount;

        public IEnumerator<INavmeshTriangleGetter> GetEnumerator()
        {
            for (int i = 0; i < _trianglesCount; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
    }
}
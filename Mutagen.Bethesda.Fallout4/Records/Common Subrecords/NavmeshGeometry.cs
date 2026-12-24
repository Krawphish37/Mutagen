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
        foreach (var length in GridArrayLengths(item.GridSize, frame.GetMemory(checked((int)frame.Remaining))))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, item.GridArrays.Count);
            item.GridArrays.Add(NavmeshGridArray.CreateFromBinary(frame.SpawnWithLength(length)));
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    internal static List<int> GridArrayLengths(uint gridSize, ReadOnlyMemorySlice<byte> data)
    {
        var ret = new List<int>();
        int pos = 0;
        for (ulong i = 0; i < (ulong)gridSize * gridSize && data.Length - pos >= 4; i++)
        {
            var count = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos));
            if (count > (data.Length - pos - 4) / 2) break;
            ret.Add(4 + (int)count * 2);
            pos += ret[^1];
        }
        return ret;
    }

    public static partial void FillBinaryParentCustom(MutagenFrame frame, INavmeshGeometry item)
    {
        item.Parent = GetBinaryParent(frame);
    }

    public static ANavmeshParent GetBinaryParent<TReader>(TReader frame)
        where TReader : IMutagenReadStream
    {
        var formKey = FormKeyBinaryTranslation.Instance.Parse(frame);
        if (formKey.IsNull)
        {
            var cell = new CellNavmeshParent();
            cell.UnusedWorldspaceParent.SetTo(formKey);
            cell.Parent.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
            return cell;
        }
        else
        {
            var wrld = new WorldspaceNavmeshParent();
            wrld.Parent.SetTo(formKey);
            wrld.Coordinates = P2Int16BinaryTranslation<TReader, MutagenWriter>.Instance.Parse(reader: frame, swapCoords: true);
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

    public IReadOnlyList<INavmeshGridArrayGetter> GridArrays { get; private set; } = [];

    partial void CustomGridArraysEndPos()
    {
        int pos = WaypointsEndingPos + 0x24;
        var arrays = new List<INavmeshGridArrayGetter>();
        foreach (var length in NavmeshGeometryBinaryCreateTranslation.GridArrayLengths(GridSize, _structData.Slice(pos)))
        {
            arrays.Add(NavmeshGridArrayBinaryOverlay.NavmeshGridArrayFactory(_structData.Slice(pos, length), _package));
            pos += length;
        }
        GridArrays = arrays;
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
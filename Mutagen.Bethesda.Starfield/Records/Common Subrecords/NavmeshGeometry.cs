using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Noggog;
using System.Buffers.Binary;
using System.Collections;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Starfield;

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
    /// GridSize x GridSize arrays, each a 4-byte count and that many Int16. Unknown3 follows them, so the arrays
    /// can't be read to the end of the subrecord.
    /// </summary>
    public static partial void FillBinaryGridArraysCustom(MutagenFrame frame, INavmeshGeometry item)
    {
        long arrays = (long)item.GridSize * item.GridSize;
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.GridArrays));
        for (long i = 0; i < arrays; i++)
        {
            // A whole array must be left (as the overlay checks): its count, then that many Int16; else it throws
            if (frame.Remaining < 4) throw NavmeshGeometryBinaryOverlay.GridArrayPast(i, arrays, null);
            int count = frame.GetInt32();
            if (count < 0 || count > (frame.Remaining - 4) / 2) throw NavmeshGeometryBinaryOverlay.GridArrayPast(i, arrays, count);
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, (int)i);
            item.GridArrays.Add(NavmeshGridArray.CreateFromBinary(frame));
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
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
        // The file holds no count of the arrays: a reader takes GridSize x GridSize of them, and what follows is misread
        // or the whole plugin refused when there are more or fewer
        long arrays = (long)item.GridSize * item.GridSize;
        if (item.GridArrays.Count != arrays)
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

    private IReadOnlyList<INavmeshGridArrayGetter>? _gridArrays;
    public IReadOnlyList<INavmeshGridArrayGetter> GridArrays => _gridArrays ??= ReadGridArrays();

    /// <summary>Whether a whole grid array (its 4-byte count and that many Int16) lies at <paramref name="pos"/></summary>
    /// <summary>A grid array that runs past the subrecord: a layout no file holds, refused as official refuses one</summary>
    internal static MalformedDataException GridArrayPast(long index, long arrays, int? count) =>
        new($"NVNM grid array {index} of {arrays}: " + (count is { } c ? $"a count of {c} runs past the subrecord" : "no room for its count"));

    internal static bool HoldsGridArray(ReadOnlyMemorySlice<byte> data, int pos, out int length)
    {
        length = 0;
        if (data.Length - pos < 4) return false;
        int count = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(pos));
        if (count < 0 || count > (data.Length - pos - 4) / 2) return false;
        length = 4 + count * 2;
        return true;
    }

    private IReadOnlyList<INavmeshGridArrayGetter> ReadGridArrays()
    {
        var ret = new List<INavmeshGridArrayGetter>();
        int pos = WaypointsEndingPos + 0x24;
        long arrays = (long)GridSize * GridSize;
        for (long i = 0; i < arrays; i++)
        {
            if (!HoldsGridArray(_structData, pos, out var length))
            {
                throw GridArrayPast(i, arrays,
                    _structData.Length - pos >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(_structData.Slice(pos)) : null);
            }
            ret.Add(NavmeshGridArrayBinaryOverlay.NavmeshGridArrayFactory(_structData.Slice(pos, length), _package));
            pos += length;
        }
        return ret;
    }

    partial void CustomGridArraysEndPos()
    {
        int pos = WaypointsEndingPos + 0x24;
        long arrays = (long)GridSize * GridSize;
        for (long i = 0; i < arrays; i++)
        {
            if (!HoldsGridArray(_structData, pos, out var length))
            {
                throw GridArrayPast(i, arrays,
                    _structData.Length - pos >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(_structData.Slice(pos)) : null);
            }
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
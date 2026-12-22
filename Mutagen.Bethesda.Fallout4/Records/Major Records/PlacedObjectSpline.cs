using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

// XBSD after its first 20 bytes, by its length (M50). In Fallout4.esm it is 20, 24 or 32 bytes; the 32-byte ones are at
// form versions 128 to 130. A 32-byte one has two floats at 20 to 27 (0.1 and 1.0 on REFR 019671) and no yes/no; every
// other length past 20 has the yes/no at 20. What is left is Unknown.
partial class PlacedObjectSplineBinaryCreateTranslation
{
    internal const int HeadLength = 20;
    internal const int FloatsLength = 32;

    public static partial void FillBinaryTailParseCustom(MutagenFrame frame, IPlacedObjectSpline item)
    {
        if (frame.Remaining == FloatsLength - HeadLength)
        {
            item.UnknownFloat1 = frame.ReadFloat();
            item.UnknownFloat2 = frame.ReadFloat();
        }
        else
        {
            item.IsWindDetachedEnd = frame.ReadUInt8() >= 1;
        }
        item.Unknown = frame.ReadBytes(checked((int)frame.Remaining));
    }
}

partial class PlacedObjectSplineBinaryWriteTranslation
{
    public static partial void WriteBinaryTailParseCustom(MutagenWriter writer, IPlacedObjectSplineGetter item)
    {
        var floats = item.UnknownFloat1.HasValue || item.UnknownFloat2.HasValue;
        // The length alone tells the two layouts apart, so it has to fit the one the fields say
        const int left = PlacedObjectSplineBinaryCreateTranslation.FloatsLength - PlacedObjectSplineBinaryCreateTranslation.HeadLength;
        if (floats)
        {
            if (item.IsWindDetachedEnd)
            {
                throw new ArgumentException("A placed object's spline (XBSD) has either the two unknown floats or IsWindDetachedEnd, not both.");
            }
            if (item.Unknown.Length > left - 8)
            {
                throw new ArgumentException($"A placed object's spline (XBSD) with the two unknown floats holds {left - 8} bytes in Unknown, not {item.Unknown.Length}.");
            }
            writer.Write(item.UnknownFloat1 ?? 0f);
            writer.Write(item.UnknownFloat2 ?? 0f);
            writer.Write(item.Unknown);
            writer.WriteZeros((uint)(left - 8 - item.Unknown.Length));
        }
        else
        {
            if (item.Unknown.Length == left - 1)
            {
                throw new ArgumentException($"A placed object's spline (XBSD) of {PlacedObjectSplineBinaryCreateTranslation.FloatsLength} bytes would be read as the layout with the two unknown floats: Unknown can't be {left - 1} bytes.");
            }
            writer.Write((byte)(item.IsWindDetachedEnd ? 1 : 0));
            writer.Write(item.Unknown);
        }
    }
}

partial class PlacedObjectSplineBinaryOverlay
{
    private bool HasFloats => _structData.Length == PlacedObjectSplineBinaryCreateTranslation.FloatsLength;

    public bool IsWindDetachedEnd => !HasFloats && _structData.Length > 0x14 && _structData[0x14] >= 1;
    public float? UnknownFloat1 => HasFloats ? _structData.Slice(0x14, 4).Float() : null;
    public float? UnknownFloat2 => HasFloats ? _structData.Slice(0x18, 4).Float() : null;
    public ReadOnlyMemorySlice<byte> Unknown => HasFloats
        ? _structData.Slice(0x1C)
        : _structData.Length <= 0x15 ? [] : _structData.Slice(0x15);

    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        TailParseEndingPos = _structData.Length;
    }
}

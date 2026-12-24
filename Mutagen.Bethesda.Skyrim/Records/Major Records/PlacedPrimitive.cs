using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

public partial class PlacedPrimitive
{
    public enum TypeEnum
    {
        None,
        Box,
        Sphere,
        /// <summary>
        /// A flat rectangle, X by Z, and not only of portals: of those in Skyrim.esm 2,611 stand on the portal marker, 354 on the plane
        /// marker and 169 on the collision marker. Y says nothing: as stored it is 0 or 1 in all 4,083 installed ones
        /// </summary>
        Plane,
        /// <summary>
        /// A line along X, for the sound of a shore or a fall: all 422 of Skyrim stand on sound markers, with X from 256 to 48,275
        /// and with 16 and 16 (303 of them) or 0 and 2 for Y and Z (0B61C7:Skyrim.esm). The 897 that Fallout 4 calls so are the same
        /// </summary>
        Line,
    }
}

partial class PlacedPrimitiveBinaryCreateTranslation
{
    public static partial void FillBinaryBoundsCustom(MutagenFrame frame, IPlacedPrimitive item)
    {
        var at = ValuePositionRecorder.Here(frame);
        item.Bounds = new P3Float(
            frame.ReadFloat() * 2,
            frame.ReadFloat() * 2,
            frame.ReadFloat() * 2);
        ValuePositionRecorder.Value(frame, nameof(item.Bounds), at, converted: true);
    }
}

partial class PlacedPrimitiveBinaryWriteTranslation
{
    public static partial void WriteBinaryBoundsCustom(MutagenWriter writer, IPlacedPrimitiveGetter item)
    {
        var bounds = item.Bounds;
        writer.Write(bounds.X / 2);
        writer.Write(bounds.Y / 2);
        writer.Write(bounds.Z / 2);
    }
}

partial class PlacedPrimitiveBinaryOverlay
{
    public partial P3Float GetBoundsCustom(int location)
    {
        return new P3Float(
            _structData.Slice(location).Float() * 2,
            _structData.Slice(location + 4).Float() * 2,
            _structData.Slice(location + 8).Float() * 2);
    }
}

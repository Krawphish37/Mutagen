using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Fallout3;

public partial class Impact
{
    public enum OrientationType
    {
        SurfaceNormal,
        ProjectileVector,
        ProjectileReflection,
    }
}

partial class ImpactBinaryCreateTranslation
{
    public static partial void FillBinaryNoDecalDataCustom(MutagenFrame frame, IImpactInternal item)
    {
        // A DATA that ends in front of the flag is read all the same. The generator checks no length for a field that is read by hand
        if (frame.Remaining < 4) return;
        var start = ValuePositionRecorder.Here(frame);
        item.NoDecalData = frame.ReadUInt32() != 0;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Value(frame, nameof(item.NoDecalData), start);
    }
}

partial class ImpactBinaryWriteTranslation
{
    // The flag says whether there is a DODT, and is written from it: on without one and off with one, as in all 257 impacts of Fallout 3 and New Vegas
    // of the installed plugins. With it on, New Vegas takes the
    // decal of the texture set and not the one of the impact
    public static partial void WriteBinaryNoDecalDataCustom(MutagenWriter writer, IImpactGetter item)
    {
        writer.Write(item.Decal == null, length: 4);
    }
}

partial class ImpactBinaryOverlay
{
    public partial Boolean GetNoDecalDataCustom() => _DATALocation is { } loc && loc.Max - _NoDecalDataLocation + 1 >= 4
        && BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Slice(_NoDecalDataLocation)) != 0;
}

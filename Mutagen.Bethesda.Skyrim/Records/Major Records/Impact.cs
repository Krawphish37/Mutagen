using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Skyrim;

public partial class Impact
{
    public enum ResultType
    {
        Default,
        Destroy,
        Bounce,
        Impale,
        Stick
    }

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
        if (frame.Remaining < 1) return;
        var start = ValuePositionRecorder.Here(frame);
        item.NoDecalData = frame.ReadBoolean();
        if (ValuePositionRecorder.On) ValuePositionRecorder.Value(frame, nameof(item.NoDecalData), start);
    }
}

partial class ImpactBinaryWriteTranslation
{
    // The flag says whether there is a DODT, and is written from it: on without one and off with one, as in all 711 impacts
    // of the installed plugins. With it on, Fallout 4 takes the
    // decal of the texture set and not the one of the impact
    public static partial void WriteBinaryNoDecalDataCustom(MutagenWriter writer, IImpactGetter item)
    {
        writer.Write(item.Decal == null);
    }
}

partial class ImpactBinaryOverlay
{
    public partial Boolean GetNoDecalDataCustom() => _DATALocation is { } loc && loc.Max - _NoDecalDataLocation + 1 >= 1
        && _recordData[_NoDecalDataLocation] != 0;
}

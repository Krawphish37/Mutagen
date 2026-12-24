using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Noggog;

namespace Mutagen.Bethesda.Oblivion;

public partial class Light
{
    [Flags]
    public enum LightFlag
    {
        Dynamic = 0x001,
        CanBeCarried = 0x002,
        Negative = 0x004,
        Flicker = 0x008,
        OffByDefault = 0x020,
        FlickerSlow = 0x040,
        Pulse = 0x080,
        PulseSlow = 0x100,
        SpotLight = 0x200,
        SpotShadow = 0x400,
    }
}

// A DATA of 24 bytes ends behind the falloff and the field of view, and all 561 of Oblivion.esm hold 0 for both there
// (06561B), which none of the 1,150 longer ones does. It stands for "not set": Fallout 3 and New Vegas put 1 and 90 in its
// place while they read a light
partial class LightDataBinaryCreateTranslation
{
    private static float ZeroIsNotSet(float value, float start, bool old) => old && value == 0 ? start : value;

    public static partial void FillBinaryFalloffExponentCustom(MutagenFrame frame, ILightData item)
    {
        var value = frame.ReadFloat();
        item.FalloffExponent = ZeroIsNotSet(value, LightData.FalloffExponentDefault, old: frame.Remaining == 4);
    }

    public static partial void FillBinaryFOVCustom(MutagenFrame frame, ILightData item)
    {
        var value = frame.ReadFloat();
        item.FOV = ZeroIsNotSet(value, LightData.FOVDefault, old: frame.Complete);
    }
}

partial class LightDataBinaryWriteTranslation
{
    private static float NotSetIsZero(float value, float start, ILightDataGetter item) =>
        value == start && item.Versioning.HasFlag(LightData.VersioningBreaks.Break0) ? 0 : value;

    public static partial void WriteBinaryFalloffExponentCustom(MutagenWriter writer, ILightDataGetter item)
    {
        writer.Write(NotSetIsZero(item.FalloffExponent, LightData.FalloffExponentDefault, item));
    }

    public static partial void WriteBinaryFOVCustom(MutagenWriter writer, ILightDataGetter item)
    {
        writer.Write(NotSetIsZero(item.FOV, LightData.FOVDefault, item));
    }
}

partial class LightDataBinaryOverlay
{
    private float ZeroIsNotSet(int location, float start)
    {
        var value = _structData.Slice(location, 4).Float();
        return value == 0 && Versioning.HasFlag(LightData.VersioningBreaks.Break0) ? start : value;
    }

    public partial Single GetFalloffExponentCustom(int location) => ZeroIsNotSet(location, LightData.FalloffExponentDefault);

    public partial Single GetFOVCustom(int location) => ZeroIsNotSet(location, LightData.FOVDefault);
}

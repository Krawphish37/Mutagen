using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class PlanetContentManagerTree
{
    // What all five trees of Starfield.esm hold (018BB1 and the others)
    internal static byte[] DefaultNAM2 => new byte[] { 1, 0, 0, 0 };

    partial void CustomCtor()
    {
        NAM2 = DefaultNAM2;
    }
}

partial class PlanetContentManagerTreeSetterCommon
{
    private static void NAM2CustomClear(IPlanetContentManagerTree item) => item.NAM2 = PlanetContentManagerTree.DefaultNAM2;
}

partial class PlanetContentManagerTreeBinaryOverlay
{
    private int? _NAM2Location;

    partial void NAM2CustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _NAM2Location = (stream.Position - offset);
    }

    // A tree without the subrecord has the start value of a new one, as in the full read
    public partial ReadOnlyMemorySlice<byte> GetNAM2Custom() => _NAM2Location.HasValue
        ? HeaderTranslation.ExtractSubrecordMemory(_recordData, _NAM2Location.Value, _package.MetaData.Constants)
        : PlanetContentManagerTree.DefaultNAM2;
}

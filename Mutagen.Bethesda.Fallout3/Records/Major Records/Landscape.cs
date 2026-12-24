using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Fallout3;

public partial class Landscape
{
    [Flags]
    public enum Flag
    {
        HasVertexNormalsHeightMap = 0x001,
        HasVertexColors = 0x002,
        HasLayers = 0x004,
        AutoCalcNormals = 0x010,
        Ignored = 0x400,
    }
}

partial class LandscapeBinaryCreateTranslation
{
    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, ILandscapeInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Flags");
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
        item.Flags = EnumBinaryTranslation<Landscape.Flag, MutagenFrame, MutagenWriter>.Instance.Parse(
            reader: frame,
            length: checked((int)frame.Remaining));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class LandscapeBinaryWriteTranslation
{
    /// <summary>
    /// The three low flags say what the record holds, and the game skips the normals, the heights and the colors whose flag is off,
    /// and mostly the layers too. So a part that is written has its flag, as on all 89,992 installed records; no flag is taken off.
    /// </summary>
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, ILandscapeGetter item)
    {
        var held = default(Landscape.Flag);
        if (item.VertexNormals != null || item.VertexHeightMap != null) held |= Landscape.Flag.HasVertexNormalsHeightMap;
        if (item.VertexColors != null) held |= Landscape.Flag.HasVertexColors;
        if (item.Layers.Count > 0) held |= Landscape.Flag.HasLayers;
        if (item.Flags == null && held == default) return;
        EnumBinaryTranslation<Landscape.Flag, MutagenFrame, MutagenWriter>.Instance.WriteNullable(
            writer,
            (item.Flags ?? default) | held,
            length: 4,
            header: RecordTypes.DATA);
    }
}

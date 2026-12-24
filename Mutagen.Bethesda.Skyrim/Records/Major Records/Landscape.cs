using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Skyrim.Internals;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Skyrim;

public partial class Landscape
{
    [Flags]
    public enum Flag
    {
        VertexNormalsHeightMap = 0x0001,
        VertexColors = 0x0002,
        Layers = 0x0004,
        // On the land of worlds that take their ground from the parent world (050C5F:Skyrim.esm, Solitude) and on 139 of MarkarthWorld,
        // which once did. None of the 182 has an MPCD, and no other land of Skyrim either
        FromParentWorld = 0x0400,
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
    /// The three low flags say what the record holds, and the neighboring games skip the parts whose flag is off. So a part that is
    /// written has its flag, as on all 54,298 installed records; no flag is taken off.
    /// </summary>
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, ILandscapeGetter item)
    {
        var held = default(Landscape.Flag);
        if (item.VertexNormals != null || item.VertexHeightMap != null) held |= Landscape.Flag.VertexNormalsHeightMap;
        if (item.VertexColors != null) held |= Landscape.Flag.VertexColors;
        if (item.Layers.Count > 0) held |= Landscape.Flag.Layers;
        if (item.Flags == null && held == default) return;
        EnumBinaryTranslation<Landscape.Flag, MutagenFrame, MutagenWriter>.Instance.WriteNullable(
            writer,
            (item.Flags ?? default) | held,
            length: 4,
            header: RecordTypes.DATA);
    }
}

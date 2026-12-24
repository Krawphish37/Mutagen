using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

partial class LandscapeBinaryCreateTranslation
{
    public static partial void FillBinaryDATACustom(MutagenFrame frame, ILandscapeInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "DATA");
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
        item.DATA = frame.ReadRemainingBytes();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class LandscapeBinaryWriteTranslation
{
    private const byte NormalsAndHeights = 0x1;
    private const byte Colors = 0x2;
    private const byte Layers = 0x4;

    /// <summary>
    /// DATA's three low bits say what the record holds, and the game skips the normals, the heights and the colors whose bit is off,
    /// and mostly the layers too. So a part that is written has its bit, as on all 50,184 installed records: 36,819 of them hold
    /// 0x19, no colors and no layers. No bit is taken off.
    /// </summary>
    public static partial void WriteBinaryDATACustom(MutagenWriter writer, ILandscapeGetter item)
    {
        byte held = 0;
        if (item.VertexNormals != null || item.VertexHeightMap != null) held |= NormalsAndHeights;
        if (item.VertexColors != null) held |= Colors;
        if (item.Layers.Count > 0) held |= Layers;
        if (item.DATA is not { } data)
        {
            if (held == 0) return;
            data = new byte[4];
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.DATA))
        {
            if (data.Length > 0)
            {
                writer.Write((byte)(data[0] | held));
                writer.Write(data.Slice(1));
            }
        }
    }
}

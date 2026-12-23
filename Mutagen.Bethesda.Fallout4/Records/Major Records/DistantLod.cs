using Mutagen.Bethesda.Fallout4.Assets;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

internal partial class DistantLodBinaryCreateTranslation
{
    public static partial void FillBinaryMeshCustom(MutagenFrame frame, IDistantLod item)
    {
        item.Mesh.GivenPath = StringBinaryTranslation.Instance.Parse(
            reader: frame,
            stringBinaryType: StringBinaryType.NullTerminate,
            parseWhole: false);
        if (frame.Complete) return;
        ByteArrayBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(reader: frame);
    }
}

public partial class DistantLodBinaryWriteTranslation
{
    private const uint DataLength = 260;
    
    public static partial void WriteBinaryMeshCustom(MutagenWriter writer, IDistantLodGetter item)
    {
        var end = writer.Position + DataLength;
        var mesh = item.Mesh.GivenPath;
        StringBinaryTranslation.Instance.Write(
            writer: writer,
            item: mesh,
            binaryType: StringBinaryType.NullTerminate);
        // By the bytes it took: an encoding may have more than one for a letter
        if (writer.Position > end) throw new ArgumentException($"A distant LOD's path has room for {DataLength - 1} bytes: {mesh}");
        writer.WriteZeros((uint)(end - writer.Position));
    }
}

internal partial class DistantLodBinaryOverlay
{
    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        Mesh = new AssetLinkGetter<Fallout4ModelAssetType>(BinaryStringUtility.ParseUnknownLengthString(_structData, _package.MetaData.Encodings.NonTranslated));
    }
}
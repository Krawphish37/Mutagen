using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using System.Buffers.Binary;
using Mutagen.Bethesda.Starfield.Internals;

namespace Mutagen.Bethesda.Starfield;

public partial class FindMatchingRefNearAlias
{
    public enum TypeEnum
    {
        LinkedFrom = 0,
        LinkedRef = 1,
        LinkedInteriorCell = 2,
        LinkedExteriorCell = 3,
        SameModule = 4,
    }
}

partial class FindMatchingRefNearAliasBinaryCreateTranslation
{
    public static partial void FillBinaryAliasIDCustom(MutagenFrame frame, IFindMatchingRefNearAlias item, PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var subrecord = frame.ReadSubrecord();
        item.AliasID = checked((short)BinaryPrimitives.ReadInt32LittleEndian(subrecord.Content));
        if (at >= 0) ValuePositionRecorder.At(nameof(item.AliasID), at + subrecord.HeaderLength, 4);
    }
}

partial class FindMatchingRefNearAliasBinaryWriteTranslation
{
    public static partial void WriteBinaryAliasIDCustom(MutagenWriter writer, IFindMatchingRefNearAliasGetter item)
    {
        if (item.AliasID is not { } ID) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.ALNA))
        {
            writer.Write((int)ID);
        }
    }
}

partial class FindMatchingRefNearAliasBinaryOverlay
{
    int? _aliasIDLoc;
    public partial Int16? GetAliasIDCustom() => _aliasIDLoc == null ? default(short?) : checked((short)BinaryPrimitives.ReadInt32LittleEndian(HeaderTranslation.ExtractSubrecordMemory(_recordData, _aliasIDLoc.Value, _package.MetaData.Constants)));

    partial void AliasIDCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _aliasIDLoc = stream.Position - offset;
    }
}
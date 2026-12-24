using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Oblivion;

partial class PlacedNpcBinaryCreateTranslation
{
    public static partial void FillBinaryFULLFluffCustom(MutagenFrame frame, IPlacedNpcInternal item, PreviousParse lastParsed) =>
        item.FULLFluff = PlacedObjectBinaryCreateTranslation.ParseFullFluff(frame);
}

partial class PlacedNpcBinaryWriteTranslation
{
    public static partial void WriteBinaryFULLFluffCustom(MutagenWriter writer, IPlacedNpcGetter item) =>
        PlacedObjectBinaryWriteTranslation.WriteFullFluff(writer, item.FULLFluff, item.XPCIFluff.FormKeyNullable != null);
}

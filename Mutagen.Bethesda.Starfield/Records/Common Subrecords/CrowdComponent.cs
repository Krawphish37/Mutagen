using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;

namespace Mutagen.Bethesda.Starfield;

partial class CrowdComponentBinaryCreateTranslation
{
    public static partial void FillBinaryCDNSCustom(MutagenFrame frame, ICrowdComponent item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.CDNS));
        frame.Position += frame.MetaData.Constants.SubConstants.HeaderLength;
        item.CDNS = frame.ReadRemainingBytes();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class CrowdComponentBinaryWriteTranslation
{
    public static partial void WriteBinaryCDNSCustom(MutagenWriter writer, ICrowdComponentGetter item)
    {
        // The game reads as many populations as CDNS says, and just one without it. No crowd in any file lacks it, those
        // with one population included. A population that a program left wholly blank has no subrecord, so it isn't counted
        using (HeaderExport.Subrecord(writer, RecordTypes.CDNS))
        {
            writer.Write(item.Items.Count(x => x.Properties != null || x.Conditions != null || x.STRV != null || x.FLTV != null));
        }
    }
}

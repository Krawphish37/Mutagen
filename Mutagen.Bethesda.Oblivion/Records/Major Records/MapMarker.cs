using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Oblivion;

public partial class MapMarker
{
    [Flags]
    public enum Flag
    {
        Visible = 0x01,
        CanTravelTo = 0x02
    }

    public enum Type
    {
        None = 0,
        Camp = 1,
        Cave = 2,
        City = 3,
        ElvenRuin = 4,
        FortRuin = 5,
        Mine = 6,
        Landmark = 7,
        Tavern = 8,
        Settlement = 9,
        DaedricShrine = 10,
        OblivionGate = 11,
        UnknownDoorIcon = 12,
    }
}

partial class MapMarkerBinaryCreateTranslation
{
    public static partial void FillBinaryTypesCustom(MutagenFrame frame, IMapMarker item, PreviousParse lastParsed)
    {
        frame.ReadSubrecordHeader(RecordTypes.TNAM);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, "Types");
        item.Types = ListBinaryTranslation<MapMarker.Type>.Instance.Parse(
                reader: frame,
                transl: (MutagenFrame r, out MapMarker.Type type) =>
                {
                    type = (MapMarker.Type)r.ReadUInt16();
                    return true;
                })
            .CastExtendedList<MapMarker.Type>();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class MapMarkerBinaryWriteTranslation
{
    // One type of 2 bytes on every marker there is; without any it is written as None, so that the marker is whole
    public static partial void WriteBinaryTypesCustom(MutagenWriter writer, IMapMarkerGetter item)
    {
        using (HeaderExport.Subrecord(writer, RecordTypes.TNAM))
        {
            if (item.Types is not { Count: > 0 } types)
            {
                writer.Write((ushort)MapMarker.Type.None);
                return;
            }
            foreach (var type in types)
            {
                writer.Write(checked((ushort)type));
            }
        }
    }
}

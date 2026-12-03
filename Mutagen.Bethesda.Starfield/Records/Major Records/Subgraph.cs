using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;
using static Mutagen.Bethesda.Starfield.Subgraph;

namespace Mutagen.Bethesda.Starfield;

public partial class Subgraph
{
    public enum SubgraphRole
    {
        MT = 0,
        Weapon = 1,
        Furniture = 2,
        // xEdit's name (was Idle); no race in the data uses 3
        LinkingOnly = 3,
        Pipboy = 4,
        MTGeneration = 5,
        WeaponGeneration = 6,
        FurnitureGeneration = 7,
    }
}
    
partial class SubgraphBinaryCreateTranslation
{
    public static partial void FillBinaryRoleCustom(MutagenFrame frame, ISubgraph item, PreviousParse lastParsed)
    {
        frame.ReadSubrecordHeader(RecordTypes.SRAF);
        var at = ValuePositionRecorder.Here(frame);
        item.Role = (SubgraphRole)frame.ReadUInt16();
        ValuePositionRecorder.Value(frame, nameof(item.Role), at);
        at = ValuePositionRecorder.Here(frame);
        item.Perspective = (Perspective)frame.ReadUInt16();
        ValuePositionRecorder.Value(frame, nameof(item.Perspective), at);
    }
}

partial class SubgraphBinaryOverlay
{
    partial void RoleCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        stream.ReadSubrecordHeader(RecordTypes.SRAF);
        _role = (SubgraphRole)stream.ReadUInt16();
        Perspective = (Perspective)stream.ReadUInt16();
    }

    private Subgraph.SubgraphRole _role;
    public partial Subgraph.SubgraphRole GetRoleCustom() => _role;
    public Perspective Perspective { get; private set; }
}

partial class SubgraphBinaryWriteTranslation
{
    public static partial void WriteBinaryRoleCustom(MutagenWriter writer, ISubgraphGetter item)
    {
        using var header = HeaderExport.Subrecord(writer, RecordTypes.SRAF);
        writer.Write((ushort)item.Role);
        writer.Write((ushort)item.Perspective);
    }
}
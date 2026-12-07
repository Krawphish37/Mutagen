using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class NavigationMapInfo
{
    // NVMI Flags (xEdit)
    [Flags]
    public enum Flag : uint
    {
        IsIsland = 0x20,
        NotEdited = 0x40,
    }

    /// <summary>
    /// A side of the navmesh's cell. The game numbers them 0 to 3: the low-Y border, the high-X border,
    /// the high-Y border and the low-X border. The compass names take +Y as north.
    /// </summary>
    [Flags]
    public enum CellBorderSide : byte
    {
        South = 0x01,
        East = 0x02,
        North = 0x04,
        West = 0x08,
    }
}

// The end of NVMI, after the traversals, per xEdit:
// - Has Island Data (1 byte), then the island data when it is not 0;
// - the pathing cell: CRC, Parent World, then the Parent Cell when Parent World is null, else the grid (Y then X);
// - the cell border sides (one byte) and a UInt32-counted second list of linked doors (empty everywhere in Starfield.esm):
//   each a Type and, when the Type is not 0, the door.
// Starfield.esm: all 56,631 NVMI end exactly there; the has-byte is 0 or 1.
partial class NavigationMapInfoBinaryCreateTranslation
{
    public static partial void FillBinaryIslandAndPathingLogicCustom(MutagenFrame frame, INavigationMapInfo item)
    {
        ReadTail(frame, out var island, out var cell, out var borderSides, out var dynamicDoors);
        item.IslandData = island;
        item.PathingCell = cell;
        item.CellBorderSides = borderSides;
        item.DynamicLinkedDoors.SetTo(dynamicDoors);
    }

    internal static void ReadTail(MutagenFrame frame, out NavmeshIslandData? island, out NavmeshPathingCell cell, out NavigationMapInfo.CellBorderSide borderSides, out List<LinkedDoor> dynamicDoors)
    {
        // C60: noted with the names the caller gives them (IslandData, PathingCell, CellBorderSides, DynamicLinkedDoors)
        if (frame.ReadUInt8() != 0)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "IslandData");
            island = NavmeshIslandData.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        else
        {
            island = null;
        }
        var at = ValuePositionRecorder.Here(frame);
        cell = new NavmeshPathingCell { Crc = frame.ReadUInt32() };
        ValuePositionRecorder.Value(frame, "PathingCell.Crc", at);
        at = ValuePositionRecorder.Here(frame);
        cell.ParentWorld.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
        ValuePositionRecorder.Value(frame, "PathingCell.ParentWorld", at);
        at = ValuePositionRecorder.Here(frame);
        if (cell.ParentWorld.IsNull)
        {
            cell.ParentCell.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
            ValuePositionRecorder.Value(frame, "PathingCell.ParentCell", at);
        }
        else
        {
            cell.Grid = P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(frame, swapCoords: true);
            // Stored Y then X
            ValuePositionRecorder.Value(frame, "PathingCell.Grid", at, converted: true);
        }
        at = ValuePositionRecorder.Here(frame);
        borderSides = (NavigationMapInfo.CellBorderSide)frame.ReadUInt8();
        ValuePositionRecorder.Value(frame, "CellBorderSides", at);
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, "DynamicLinkedDoors");
        at = ValuePositionRecorder.Here(frame);
        var count = checked((int)frame.ReadUInt32());
        if (at >= 0) ValuePositionRecorder.Count(frame, at);
        dynamicDoors = new List<LinkedDoor>();
        for (int i = 0; i < count; i++)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, i);
            at = ValuePositionRecorder.Here(frame);
            var door = new LinkedDoor { Type = frame.ReadUInt32() };
            ValuePositionRecorder.Value(frame, nameof(LinkedDoor.Type), at);
            // An item of type 0 is empty: nothing follows it
            if (door.Type != 0)
            {
                at = ValuePositionRecorder.Here(frame);
                door.Door.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
                ValuePositionRecorder.Value(frame, nameof(LinkedDoor.Door), at);
            }
            dynamicDoors.Add(door);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class NavigationMapInfoBinaryWriteTranslation
{
    public static partial void WriteBinaryIslandAndPathingLogicCustom(MutagenWriter writer, INavigationMapInfoGetter item)
    {
        if (item.IslandData is { } island)
        {
            writer.Write((byte)1);
            island.WriteToBinary(writer);
        }
        else
        {
            writer.Write((byte)0);
        }
        var cell = item.PathingCell;
        writer.Write(cell.Crc);
        FormLinkBinaryTranslation.Instance.Write(writer, cell.ParentWorld);
        if (cell.ParentWorld.IsNull)
        {
            FormLinkBinaryTranslation.Instance.Write(writer, cell.ParentCell);
        }
        else
        {
            P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, cell.Grid, swapCoords: true);
        }
        writer.Write((byte)item.CellBorderSides);
        writer.Write(item.DynamicLinkedDoors.Count);
        foreach (var door in item.DynamicLinkedDoors)
        {
            writer.Write(door.Type);
            if (door.Type != 0)
            {
                FormLinkBinaryTranslation.Instance.Write(writer, door.Door);
            }
        }
    }
}

partial class NavigationMapInfoBinaryOverlay
{
    public INavmeshIslandDataGetter? IslandData { get; private set; }
    public INavmeshPathingCellGetter PathingCell { get; private set; } = null!;
    public NavigationMapInfo.CellBorderSide CellBorderSides { get; private set; }
    public IReadOnlyList<ILinkedDoorGetter> DynamicLinkedDoors { get; private set; } = Array.Empty<ILinkedDoorGetter>();

    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        var frame = new MutagenFrame(new MutagenMemoryReadStream(_structData.Slice(TraversalsEndingPos), _package.MetaData));
        NavigationMapInfoBinaryCreateTranslation.ReadTail(frame, out var island, out var cell, out var borderSides, out var dynamicDoors);
        IslandData = island;
        PathingCell = cell;
        CellBorderSides = borderSides;
        DynamicLinkedDoors = dynamicDoors;
        IslandAndPathingLogicEndingPos = TraversalsEndingPos + checked((int)frame.Position);
    }
}

partial class NavmeshPathingCellBinaryOverlay
{
    // Pathing cells are only read through NavigationMapInfo (above), which builds them fully;
    // on its own the overlay can't tell which member of the union follows.
    public IFormLinkGetter<ICellGetter> ParentCell => FormLink<ICellGetter>.Null;
    public P2Int16 Grid => default;
}

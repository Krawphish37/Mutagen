using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Fallout4;

partial class NavigationMapInfoBinaryCreateTranslation
{
    public static partial void FillBinaryUnknownCustom(MutagenFrame frame, INavigationMapInfo item)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Unknown");
        item.Unknown = frame.ReadInt32();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryIslandCustom(MutagenFrame frame, INavigationMapInfo item)
    {
        if (frame.ReadUInt8() > 0)
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Island));
            item.Island = IslandData.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
    }

    public static partial void FillBinaryParentCustom(MutagenFrame frame, INavigationMapInfo item)
    {
        var at = ValuePositionRecorder.Here(frame);
        var worldspace = FormLinkBinaryTranslation.Instance.Parse(reader: frame);
        if (worldspace.IsNull)
        {
            item.Parent = new NavigationMapInfoCellParent()
            {
                Cell = FormKeyBinaryTranslation.Instance.Parse(frame).ToLink<ICellGetter>()
            };
            if (at >= 0) ValuePositionRecorder.At("Parent.Cell", at + 4, 4);
        }
        else
        {
            item.Parent = new NavigationMapInfoWorldspaceParent()
            {
                Worldspace = worldspace.ToLink<IWorldspaceGetter>(),
                // Stored Y then X: 19,888 entries fit their own location so, none the other way (M102)
                Coord = P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(frame, swapCoords: true),
            };
            if (at >= 0)
            {
                ValuePositionRecorder.At("Parent.Worldspace", at, 4);
                ValuePositionRecorder.At("Parent.Coord", at + 4, 4, converted: true);
            }
        }
    }
}

partial class NavigationMapInfoBinaryWriteTranslation
{
    private const int HasIsland = 0x20;

    /// <summary>
    /// Bit 0x20 stands on exactly those of the 23,244 installed entries that hold an outline (Island), so it is written as the
    /// outline is.
    /// </summary>
    public static partial void WriteBinaryUnknownCustom(MutagenWriter writer, INavigationMapInfoGetter item)
    {
        writer.Write(item.Island != null ? item.Unknown | HasIsland : item.Unknown & ~HasIsland);
    }

    public static partial void WriteBinaryIslandCustom(MutagenWriter writer, INavigationMapInfoGetter item)
    {
        if (item.Island is {} island)
        {
            writer.Write((byte)1);
            island.WriteToBinary(writer);
        }
        else
        {
            writer.Write(default(byte));
        }
    }

    public static partial void WriteBinaryParentCustom(MutagenWriter writer, INavigationMapInfoGetter item)
    {
        switch (item.Parent)
        {
            case INavigationMapInfoWorldspaceParentGetter wrldSpace:
                FormKeyBinaryTranslation.Instance.Write(writer, wrldSpace.Worldspace);
                P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer, wrldSpace.Coord, swapCoords: true);
                break;
            case INavigationMapInfoCellParentGetter cellParent:
                FormKeyBinaryTranslation.Instance.Write(writer, FormLinkInformation.Null);
                FormKeyBinaryTranslation.Instance.Write(writer, cellParent.Cell);
                break;
            case null:
                throw new ArgumentException(
                    $"{nameof(NavigationMapInfo)}.{nameof(NavigationMapInfo.Parent)} isn't set. A map entry has to name the cell or the worldspace of its navmesh ({item.NavigationMesh.FormKey})");
            default:
                throw new ArgumentException($"{nameof(NavigationMapInfo)}.{nameof(NavigationMapInfo.Parent)} is of an unknown kind: {item.Parent.GetType()}");
        }
    }
}

partial class NavigationMapInfoBinaryOverlay
{
    IIslandDataGetter? _island;
    public partial IIslandDataGetter? GetIslandCustom(int location) => _island;

    public partial IANavigationMapInfoParentGetter GetParentCustom(int location)
    {
        var worldspace = FormKey.Factory(
            _package.MetaData.MasterReferences, 
            new FormID(BinaryPrimitives.ReadUInt32LittleEndian(_structData.Span.Slice(IslandEndingPos + 0x4, 0x4))),
            reference: true);
        if (worldspace.IsNull)
        {
            return new NavigationMapInfoCellParent()
            {
                Cell = FormKey.Factory(
                    _package.MetaData.MasterReferences, 
                    new FormID(BinaryPrimitives.ReadUInt32LittleEndian(_structData.Span.Slice(IslandEndingPos + 0x8, 0x4))),
                    reference: true).ToLink<ICellGetter>()
            };
        }
        else
        {
            return new NavigationMapInfoWorldspaceParent()
            {
                Worldspace = worldspace.ToLink<IWorldspaceGetter>(),
                Coord = P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Read(_structData.Span.Slice(IslandEndingPos + 0x8, 4), swapCoords: true)
            };
        }
    }

    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        if (_structData[LinkedDoorsEndingPos] > 0)
        {
            using var islandStream = new OverlayStream(_structData.Slice(LinkedDoorsEndingPos + 1), stream.MetaData);
            this._island =  IslandDataBinaryOverlay.IslandDataFactory(
                islandStream,
                _package);
            this.IslandEndingPos = LinkedDoorsEndingPos + 1 + islandStream.Position;
        }
        else
        {
            this._island = null;
            this.IslandEndingPos = LinkedDoorsEndingPos + 1;
        }
    }
}

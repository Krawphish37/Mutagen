using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;
using System.Buffers.Binary;

namespace Mutagen.Bethesda.Skyrim;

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
     
    public static partial void FillBinaryParentParseLogicCustom(MutagenFrame frame, INavigationMapInfo item)
    {
        var at = ValuePositionRecorder.Here(frame);
        item.Parent = GetParent(frame);
        if (at < 0) return;
        if (item.Parent is NavigationMapInfoWorldParent)
        {
            ValuePositionRecorder.At("Parent.ParentWorldspace", at, 4);
            ValuePositionRecorder.At("Parent.ParentWorldspaceCoord", at + 4, 4, converted: true);
        }
        else
        {
            ValuePositionRecorder.At("Parent.Unused", at, 4);
            ValuePositionRecorder.At("Parent.ParentCell", at + 4, 4);
        }
    }

    public static ANavigationMapInfoParent GetParent<TStream>(TStream frame)
        where TStream : IMutagenReadStream
    {
        var workspaceFk = FormKeyBinaryTranslation.Instance.Parse(frame.GetSpan(4), frame.MetaData.MasterReferences);
        if (workspaceFk.IsNull)
        {
            return new NavigationMapInfoCellParent()
            {
                Unused = frame.ReadInt32(),
                ParentCell = FormKeyBinaryTranslation.Instance.Parse(frame.ReadSpan(4), frame.MetaData.MasterReferences).ToLink<ICellGetter>()
            };
        }
        else
        {
            return new NavigationMapInfoWorldParent()
            {
                ParentWorldspace = FormKeyBinaryTranslation.Instance.Parse(frame.ReadSpan(4), frame.MetaData.MasterReferences).ToLink<IWorldspaceGetter>(),
                // Stored Y then X: 18,004 entries fit their own location so, none the other way (M102)
                ParentWorldspaceCoord = P2Int16BinaryTranslation<TStream, MutagenWriter>.Instance.Parse(frame, swapCoords: true)
            };
        }
    }
}

partial class NavigationMapInfoBinaryWriteTranslation
{
    private const int HasIsland = 0x20;

    /// <summary>
    /// Bit 0x20 stands on exactly those of the 19,990 installed entries that hold an outline (Island), so it is written as the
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

    public static partial void WriteBinaryParentParseLogicCustom(MutagenWriter writer, INavigationMapInfoGetter item)
    {
        if (item.Parent == null)
        {
            throw new ArgumentException(
                $"{nameof(NavigationMapInfo)}.{nameof(NavigationMapInfo.Parent)} isn't set. A map entry has to name the cell or the worldspace of its navmesh ({item.NavigationMesh.FormKey})");
        }
        item.Parent.WriteToBinary(writer);
    }
}

partial class NavigationMapInfoBinaryOverlay
{
    IIslandDataGetter? _island;
    public partial IIslandDataGetter? GetIslandCustom(int location) => _island;

    public P2Int16 ParentWorldspaceCoord
    {
        get
        {
            return P2Int16BinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Read(_structData.Span.Slice(IslandEndingPos + 0x8, 4), swapCoords: true);
        }
    }

    public IFormLinkGetter<ICellGetter> ParentCell =>
        FormLinkBinaryTranslation.Instance.OverlayFactory<ICellGetter>(_package,
            _structData.Span.Slice(IslandEndingPos + 0x8, 0x4));

    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        if (_structData[LinkedDoorsEndingPos] > 0)
        {
            using var islandStream = new OverlayStream(_structData.Slice(LinkedDoorsEndingPos + 1), stream.MetaData);
            this._island = IslandDataBinaryOverlay.IslandDataFactory(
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

    public IANavigationMapInfoParentGetter Parent
    {
        get
        {
            using var islandStream = new OverlayStream(_structData.Slice(IslandEndingPos + 4), _package.MetaData);
            return NavigationMapInfoBinaryCreateTranslation.GetParent(islandStream);
        }
    }
}

using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Fallout4;

internal static class ModContextExt
{
    public static readonly Cell.TranslationMask CellCopyMask = new(true)
    {
        Persistent = false,
        Temporary = false,
        Landscape = false,
        NavigationMeshes = false,
        Timestamp = false,
        PersistentTimestamp = false,
        TemporaryTimestamp = false,
        UnknownGroupData = false,
        PersistentUnknownGroupData = false,
        TemporaryUnknownGroupData = false,
    };

    public static readonly Worldspace.TranslationMask WorldspaceCopyMask = new(true)
    {
        SubCells = false,
        TopCell = false,
        // The plugin's own list, made by the editor for its own objects, as in Skyrim
        LargeReferences = false,
        OffsetData = false,
        // A size for each cell of the file it is in, as OffsetData is a place: another file's would be wrong
        CellSizeData = false,
        SubCellsUnknown = false,
        SubCellsTimestamp = false,
    };

    // Of what WorldspaceCopyMask leaves out, the plugin's own data: kept when the plugin is split over several files
    public static readonly Worldspace.TranslationMask WorldspaceOwnPluginMask = new(false)
    {
        LargeReferences = true,
    };

    public static readonly Quest.TranslationMask QuestCopyMask = new(true)
    {
        Timestamp = false,
        Unknown = false,
        DialogBranches = false,
        DialogTopics = false,
        Scenes = false,
    };

    public static readonly DialogTopic.TranslationMask DialogTopicCopyMask = new(true)
    {
        Timestamp = false,
        Unknown = false,
        Responses = false
    };

    public static readonly Landscape.TranslationMask? LandscapeCopyMask = null;

    private const string CellObjectKey = Cell_Registration.FullName;

    public static IEnumerable<IModContext<IFallout4Mod, IFallout4ModGetter, IMajorRecord, IMajorRecordGetter>> EnumerateMajorRecordContexts(
        this IFallout4ListGroupGetter<ICellBlockGetter> cellBlocks,
        ILinkCache linkCache,
        ModKey modKey,
        IModContext? parent)
    {
        return EnumerateMajorRecordContexts(
            cellBlocks: cellBlocks,
            linkCache: linkCache,
            type: typeof(IMajorRecordGetter),
            modKey: modKey,
            parent: parent,
            throwIfUnknown: true);
    }

    public static IEnumerable<IModContext<IFallout4Mod, IFallout4ModGetter, IMajorRecord, IMajorRecordGetter>> EnumerateMajorRecordContexts(
        this IFallout4ListGroupGetter<ICellBlockGetter> cellBlocks,
        ILinkCache linkCache,
        Type type,
        ModKey modKey,
        IModContext? parent,
        bool throwIfUnknown)
    {
        foreach (var readOnlyBlock in cellBlocks.Records)
        {
            var blockNum = readOnlyBlock.BlockNumber;
            var blockContext = new ModContext<ICellBlockGetter>(
                modKey: modKey,
                parent: parent,
                record: readOnlyBlock);
            foreach (var readOnlySubBlock in readOnlyBlock.SubBlocks)
            {
                var subBlockNum = readOnlySubBlock.BlockNumber;
                var subBlockContext = new ModContext<ICellSubBlockGetter>(
                    modKey: modKey,
                    parent: blockContext,
                    record: readOnlySubBlock);
                foreach (var readOnlyCell in readOnlySubBlock.Cells)
                {
                    Func<IFallout4Mod, ICellGetter, bool, string?, FormKey?, ICell> cellGetter = (mod, copyCell, dup, edid, newForm) =>
                    {
                        if (dup)
                        {
                            // A duplicate is a cell of its own, though the mod may override the one it is made from, and goes where its own FormKey belongs
                            var duplicate = copyCell.Duplicate(newForm ?? mod.GetNextFormKey(edid), CellCopyMask);
                            if (duplicate.FormKey != copyCell.FormKey) duplicate.LeavePreCombinedFiles();
                            mod.Cells.GetOrAddInteriorSubBlock(duplicate.FormKey).Cells.Add(duplicate);
                            return duplicate;
                        }
                        var formKey = copyCell.FormKey;
                        var retrievedBlock = mod.Cells.Records.FirstOrDefault(x => x.BlockNumber == blockNum);
                        if (retrievedBlock == null)
                        {
                            retrievedBlock = new CellBlock()
                            {
                                BlockNumber = blockNum,
                                GroupType = GroupTypeEnum.InteriorCellBlock,
                            };
                            mod.Cells.Records.Add(retrievedBlock);
                        }
                        var subBlock = retrievedBlock.SubBlocks.FirstOrDefault(x => x.BlockNumber == subBlockNum);
                        if (subBlock == null)
                        {
                            subBlock = new CellSubBlock()
                            {
                                BlockNumber = subBlockNum,
                                GroupType = GroupTypeEnum.InteriorCellSubBlock,
                            };
                            retrievedBlock.SubBlocks.Add(subBlock);
                        }
                        var cell = subBlock.Cells.FirstOrDefault(cell => cell.FormKey == formKey);
                        if (cell == null)
                        {
                            cell = copyCell.DeepCopy(CellCopyMask);
                            subBlock.Cells.Add(cell);
                        }
                        return cell;
                    };

                    var match = MajorRecordContextEnumerableUtility.GetMatch(type, CellObjectKey);
                    if (match != MajorRecordContextEnumerableUtility.TypeMatch.NotMatch)
                    {
                        yield return new ModContext<IFallout4Mod, IFallout4ModGetter, IMajorRecord, IMajorRecordGetter>(
                            modKey: modKey,
                            record: readOnlyCell,
                            getOrAddAsOverride: (m, r) => cellGetter(m, (ICellGetter)r, false, default(string?), default(FormKey?)),
                            duplicateInto: (m, r, e, f) => cellGetter(m, (ICellGetter)r, true, e, f),
                            parent: subBlockContext);
                    }

                    if (match != MajorRecordContextEnumerableUtility.TypeMatch.Match)
                    {
                        foreach (var con in CellCommon.Instance.EnumerateMajorRecordContexts(
                                     readOnlyCell, 
                                     linkCache,
                                     type,
                                     modKey, 
                                     subBlockContext, 
                                     throwIfUnknown, 
                                     (m, c) => cellGetter(m, c, false, default(string?), default(FormKey?)),
                                     (m, c, e, f) => cellGetter(m, c, true, e, f)))
                        {
                            yield return con;
                        }
                    }
                }
            }
        }
    }
    
    public static IEnumerable<IModContext<IFallout4Mod, IFallout4ModGetter, IMajorRecord, IMajorRecordGetter>> EnumerateMajorRecordContexts(
        this IReadOnlyList<IWorldspaceBlockGetter> worldspaceBlocks,
        IWorldspaceGetter worldspace,
        ILinkCache linkCache,
        Type type,
        ModKey modKey,
        IModContext? parent,
        bool throwIfUnknown,
        Func<IFallout4Mod, IWorldspaceGetter, IWorldspace> getOrAddAsOverride)
    {
        foreach (var readOnlyBlock in worldspaceBlocks)
        {
            var blockNumX = readOnlyBlock.BlockNumberX;
            var blockNumY = readOnlyBlock.BlockNumberY;
            var blockContext = new ModContext<IWorldspaceBlockGetter>(
                modKey: modKey,
                parent: parent,
                record: readOnlyBlock);
            foreach (var readOnlySubBlock in readOnlyBlock.Items)
            {
                var subBlockNumY = readOnlySubBlock.BlockNumberY;
                var subBlockNumX = readOnlySubBlock.BlockNumberX;
                var subBlockContext = new ModContext<IWorldspaceSubBlockGetter>(
                    modKey: modKey,
                    parent: blockContext,
                    record: readOnlySubBlock);
                foreach (var readOnlyCell in readOnlySubBlock.Items)
                {
                    Func<IFallout4Mod, ICellGetter, bool, string?, FormKey?, ICell> cellGetter = (mod, copyCell, dup, edid, newForm) =>
                    {
                        var worldspaceCopy = getOrAddAsOverride(mod, worldspace);
                        var formKey = copyCell.FormKey;
                        // A duplicate goes by its own place, whatever block the one it is made from stands in: 32 cells each way to a block, 8 to a sub-block
                        var (blockX, blockY, subBlockX, subBlockY) = dup && copyCell.Grid is { } grid
                            ? ((short)(grid.Point.X >> 5), (short)(grid.Point.Y >> 5), (short)(grid.Point.X >> 3), (short)(grid.Point.Y >> 3))
                            : (blockNumX, blockNumY, subBlockNumX, subBlockNumY);
                        var retrievedBlock = worldspaceCopy.SubCells.FirstOrDefault(x => x.BlockNumberX == blockX && x.BlockNumberY == blockY);
                        if (retrievedBlock == null)
                        {
                            retrievedBlock = new WorldspaceBlock()
                            {
                                BlockNumberX = blockX,
                                BlockNumberY = blockY,
                                GroupType = GroupTypeEnum.ExteriorCellBlock,
                            };
                            worldspaceCopy.SubCells.Add(retrievedBlock);
                        }
                        var subBlock = retrievedBlock.Items.FirstOrDefault(x => x.BlockNumberX == subBlockX && x.BlockNumberY == subBlockY);
                        if (subBlock == null)
                        {
                            subBlock = new WorldspaceSubBlock()
                            {
                                BlockNumberX = subBlockX,
                                BlockNumberY = subBlockY,
                                GroupType = GroupTypeEnum.ExteriorCellSubBlock,
                            };
                            retrievedBlock.Items.Add(subBlock);
                        }
                        // A duplicate is a cell of its own, though the mod may override the one it is made from
                        var cell = dup ? null : subBlock.Items.FirstOrDefault(cell => cell.FormKey == formKey);
                        if (cell == null)
                        {
                            if (dup)
                            {
                                cell = copyCell.Duplicate(newForm ?? mod.GetNextFormKey(edid), CellCopyMask);
                                if (cell.FormKey != formKey) cell.LeavePreCombinedFiles();
                            }
                            else
                            {
                                cell = copyCell.DeepCopy(CellCopyMask);
                            }
                            subBlock.Items.Add(cell);
                        }
                        return cell;
                    };
                    
                    var match = MajorRecordContextEnumerableUtility.GetMatch(type, CellObjectKey);
                    if (match != MajorRecordContextEnumerableUtility.TypeMatch.NotMatch)
                    {
                        yield return new ModContext<IFallout4Mod, IFallout4ModGetter, IMajorRecord, IMajorRecordGetter>(
                            modKey: modKey,
                            record: readOnlyCell,
                            getOrAddAsOverride: (m, r) => cellGetter(m, (ICellGetter)r, false, default(string?), default(FormKey?)),
                            duplicateInto: (m, r, e, f) => cellGetter(m, (ICellGetter)r, true, e, f),
                            parent: subBlockContext);
                    }

                    if (match != MajorRecordContextEnumerableUtility.TypeMatch.Match)
                    {
                        foreach (var con in CellCommon.Instance.EnumerateMajorRecordContexts(
                                     readOnlyCell, 
                                     linkCache,
                                     type,
                                     modKey, 
                                     subBlockContext, 
                                     throwIfUnknown, 
                                     (m, c) => cellGetter(m, c, false, default(string?), default(FormKey?)),
                                     (m, c, e, f) => cellGetter(m, c, true, e, f)))
                        {
                            yield return con;
                        }
                    }
                }
            }
        }
    }
}
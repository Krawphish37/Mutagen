using System.IO.Abstractions;
using Mutagen.Bethesda.Plugins.Analysis;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Mutagen.Bethesda.Strings;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Analysis.DI;

/// <summary>
/// Component that handles writing mods with automatic splitting when master limits are exceeded.
/// Detects TooManyMastersException and automatically splits the mod into multiple files.
/// </summary>
public class AutoSplitModWriter : IAutoSplitModWriter
{
    private readonly IMultiModFileSplitter _splitter;

    public AutoSplitModWriter(IMultiModFileSplitter splitter)
    {
        _splitter = splitter;
    }

    /// <summary>
    /// Writes a mod to the specified path, automatically splitting if master limit is exceeded.
    /// If it fits into one file, the Name_2, Name_3, ... files of an earlier split of it are deleted: those whose header's description says so.
    /// </summary>
    /// <typeparam name="TMod">Mutable mod type</typeparam>
    /// <typeparam name="TModGetter">Getter mod type</typeparam>
    /// <param name="mod">The mod to write</param>
    /// <param name="path">Target file path</param>
    /// <param name="param">Binary write parameters</param>
    public void Write<TMod, TModGetter>(
        TModGetter mod,
        FilePath path,
        BinaryWriteParameters param)
        where TMod : class, IMod, TModGetter, IMajorRecordContextEnumerable<TMod, TModGetter>
        where TModGetter : class, IModGetter
    {
        var fileSystem = param.FileSystem.GetOrDefault();

        try
        {
            // Try normal write first
            mod.WriteToBinary(path, param);
        }
        catch (TooManyMastersException)
        {
            // Split and write multiple files
            WriteWithSplit<TMod, TModGetter>(mod, path, param, fileSystem);
            return;
        }

        // Only now that the new file is in place
        DeletePartsOfEarlierSplit(path, mod.GameRelease, param, fileSystem);
    }

    private void WriteWithSplit<TMod, TModGetter>(
        TModGetter mod,
        FilePath path,
        BinaryWriteParameters param,
        IFileSystem fileSystem)
        where TMod : class, IMod, TModGetter, IMajorRecordContextEnumerable<TMod, TModGetter>
        where TModGetter : class, IModGetter
    {
        // Cast to mutable type for splitting
        if (mod is not TMod mutableMod)
        {
            throw new ArgumentException(
                $"Mod must be of mutable type {typeof(TMod).Name} to support auto-splitting, but was {mod.GetType().Name}");
        }

        // Split the mod using the MultiModFileSplitter
        // The master styles let it also keep Full masters within the Full FormID indices on separated master games
        var splitMods = _splitter.Split<TMod, TModGetter>(mutableMod, Constants.PluginMasterLimit, param.MasterFlagsLookup);

        MarkParts(splitMods, param);

        // Clean up old split files that are no longer needed
        CleanupOldSplitFiles(path, splitMods.Count, fileSystem);

        // Collect all split ModKeys so they can be added to the load order for master sorting.
        var splitParam = AugmentParamsWithSplitModKeys(param, splitMods);

        // Write each split mod
        foreach (var splitMod in splitMods)
        {
            var splitPath = Path.Combine(Path.GetDirectoryName(path)!, splitMod.ModKey.FileName);

            // Write the split mod using WriteToBinary (TMod implements IMod which has WriteToBinary)
            // Each file needs strings files of its own name, so a StringsWriter of the caller's serves for one of them only
            splitMod.WriteToBinary(splitPath, splitParam with
            {
                StringsWriter = splitParam.StringsWriter?.ForMod(splitMod.ModKey)
            });
        }
    }

    // The game's limit of a header's description, its closing zero included
    private const int MaxDescriptionLength = 512;

    private static IMutagenEncoding DescriptionEncoding(GameRelease release, BinaryWriteParameters param) =>
        (param.Encodings ?? GameConstants.Get(release).Encodings).NonTranslated;

    /// <summary>
    /// Every file but the first says in its header which part of which mod it is, so that a later write knows it for its own
    /// </summary>
    private static void MarkParts<TMod>(IReadOnlyList<TMod> splitMods, BinaryWriteParameters param)
        where TMod : IMod
    {
        for (int i = 1; i < splitMods.Count; i++)
        {
            var header = splitMods[i].ModHeader;
            var line = MultiModFileAnalysis.PartLine(i + 1, splitMods[0].ModKey.FileName);

            // A name that the file's encoding doesn't hold couldn't be known again, and the write would refuse the text
            var encoding = DescriptionEncoding(splitMods[i].GameRelease, param);
            var bytes = new byte[encoding.GetByteCount(line)];
            encoding.GetBytes(line, bytes);
            if (encoding.GetString(bytes) != line) continue;

            if (string.IsNullOrEmpty(header.Description))
            {
                header.Description = line;
                continue;
            }

            // The first file has the mod's description in full
            line = "\r\n" + line;
            var room = Math.Max(0, MaxDescriptionLength - 1 - line.Length);
            var own = header.Description;
            header.Description = (own.Length > room ? own.Substring(0, room) : own) + line;
        }
    }

    private static void DeletePartsOfEarlierSplit(
        FilePath path,
        GameRelease release,
        BinaryWriteParameters param,
        IFileSystem fileSystem)
    {
        foreach (var (filePath, splitNumber) in FindSplitFiles(path, fileSystem))
        {
            try
            {
                if (IsPart(filePath, MultiModFileAnalysis.PartLine(splitNumber, Path.GetFileName(path.Path)), release, param, fileSystem)
                    && !HasMaster(path, ModKey.FromFileName(Path.GetFileName(filePath)), release, param, fileSystem))
                {
                    fileSystem.File.Delete(filePath);
                }
            }
            catch
            {
                // A file that can't be read isn't known to be ours, and one that can't be deleted doesn't fail the write
            }
        }
    }

    // A mod made with the old parts in its load order can refer to records of theirs
    private static bool HasMaster(
        FilePath path,
        ModKey master,
        GameRelease release,
        BinaryWriteParameters param,
        IFileSystem fileSystem)
    {
        var modPath = ModPath.FromPath(path);
        return ModHeaderFrame.FromPath(modPath, release, fileSystem)
            .Masters(modPath.ModKey, DescriptionEncoding(release, param))
            .Any(x => x.Master == master);
    }

    private static bool IsPart(
        FilePath filePath,
        string partLine,
        GameRelease release,
        BinaryWriteParameters param,
        IFileSystem fileSystem)
    {
        var header = ModHeaderFrame.FromPath(ModPath.FromPath(filePath), release, fileSystem);
        foreach (var subrecord in header.EnumerateSubrecords())
        {
            if (subrecord.RecordType != RecordTypes.SNAM) continue;
            return subrecord.Frame.AsString(DescriptionEncoding(release, param))
                .Split('\n')
                .Any(x => string.Equals(x.TrimEnd('\r'), partLine, StringComparison.OrdinalIgnoreCase));
        }
        return false;
    }

    private BinaryWriteParameters AugmentParamsWithSplitModKeys<TMod>(
        BinaryWriteParameters param,
        IReadOnlyCollection<TMod> splitMods)
        where TMod : IModGetter
    {
        param = AugmentMastersListOrdering(param, splitMods);
        param = AugmentMasterFlagsLookup(param, splitMods);
        return param;
    }

    private static BinaryWriteParameters AugmentMasterFlagsLookup<TMod>(
        BinaryWriteParameters param,
        IReadOnlyCollection<TMod> splitMods)
        where TMod : IModGetter
    {
        // Games with separated master load orders need the master style of every master,
        // and a split file can list an earlier split file as a master.  Those files are
        // created here, so the caller's lookup cannot be expected to contain them.
        if (param.MasterFlagsLookup == null)
            return param;

        var masterFlagsLookup = new Cache<IModMasterStyledGetter, ModKey>(x => x.ModKey);
        masterFlagsLookup.SetTo(param.MasterFlagsLookup.Items);
        foreach (var splitMod in splitMods)
        {
            // The split file being written is the source of truth for its own style
            masterFlagsLookup.Set(KeyedMasterStyle.FromMod(splitMod));
        }

        return param with
        {
            MasterFlagsLookup = masterFlagsLookup
        };
    }

    private static BinaryWriteParameters AugmentMastersListOrdering<TMod>(
        BinaryWriteParameters param,
        IReadOnlyCollection<TMod> splitMods)
        where TMod : IModGetter
    {
        if (param.MastersListOrdering is not MastersListOrderingByLoadOrder loadOrderOrdering)
            return param;

        var splitModKeys = splitMods.Select(m => m.ModKey).ToList();

        ValidateSplitKeyOrder(loadOrderOrdering.LoadOrder, splitModKeys);

        // Only augment if there are split keys not already in the load order
        var existingKeys = loadOrderOrdering.LoadOrder.ToHashSet();
        var missingKeys = splitModKeys.Where(k => !existingKeys.Contains(k)).ToList();
        if (missingKeys.Count == 0)
            return param;

        // Append split file ModKeys to the end of the existing load order
        var augmentedOrder = loadOrderOrdering.LoadOrder.Concat(missingKeys);
        return param with
        {
            MastersListOrdering = new MastersListOrderingByLoadOrder(augmentedOrder)
        };
    }

    private static void ValidateSplitKeyOrder(
        IReadOnlyList<ModKey> loadOrderKeys,
        List<ModKey> splitModKeys)
    {
        var loadOrder = new LoadOrder<LoadOrderListing>(
            loadOrderKeys.Select(k => new LoadOrderListing(k, enabled: true)));

        // Find the indices of split keys that are present in the load order
        var presentSplitKeys = new List<(int splitIndex, int loadOrderIndex, ModKey key)>();
        for (int i = 0; i < splitModKeys.Count; i++)
        {
            var loIndex = loadOrder.IndexOf(splitModKeys[i]);
            if (loIndex >= 0)
            {
                presentSplitKeys.Add((i, loIndex, splitModKeys[i]));
            }
        }

        // If fewer than 2 split keys are present, there's nothing to validate
        if (presentSplitKeys.Count < 2)
            return;

        // Verify that the load order positions increase monotonically with the split index
        for (int i = 1; i < presentSplitKeys.Count; i++)
        {
            var prev = presentSplitKeys[i - 1];
            var curr = presentSplitKeys[i];
            if (curr.loadOrderIndex <= prev.loadOrderIndex)
            {
                throw new SplitModException(
                    $"Split mod files are out of order in the load order: " +
                    $"'{prev.key.FileName}' (index {prev.loadOrderIndex}) " +
                    $"appears before '{curr.key.FileName}' (index {curr.loadOrderIndex}), " +
                    $"but '{curr.key.FileName}' should come after '{prev.key.FileName}'. " +
                    $"Please ensure split files are ordered: base, _2, _3, etc.");
            }
        }
    }

    private FilePath GetSplitFilePath(FilePath originalPath, int index)
    {
        if (index == 0)
        {
            return originalPath;  // First file keeps original name
        }

        var directory = Path.GetDirectoryName(originalPath.Path) ?? string.Empty;
        var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(originalPath.Path);
        var extension = Path.GetExtension(originalPath.Path);

        // index 1 → _2, index 2 → _3, etc.
        var splitFileName = $"{fileNameWithoutExtension}_{index + 1}{extension}";
        return Path.Combine(directory, splitFileName);
    }

    private static List<(string Path, int SplitNumber)> FindSplitFiles(FilePath originalPath, IFileSystem fileSystem)
    {
        var found = new List<(string Path, int SplitNumber)>();
        var directory = Path.GetDirectoryName(originalPath.Path);
        if (string.IsNullOrEmpty(directory))
        {
            directory = Directory.GetCurrentDirectory();
        }

        var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(originalPath.Path);
        var extension = Path.GetExtension(originalPath.Path);

        // Use wildcard pattern to find all split files: {basename}_*{extension}
        var searchPattern = $"{fileNameWithoutExtension}_*{extension}";

        foreach (var filePath in fileSystem.Directory.EnumerateFiles(directory, searchPattern))
        {
            if (MultiModFileAnalysis.IsSplitFileName(Path.GetFileNameWithoutExtension(filePath), fileNameWithoutExtension, out var splitNumber))
            {
                found.Add((filePath, splitNumber));
            }
        }

        return found;
    }

    private static void CleanupOldSplitFiles(FilePath originalPath, int currentSplitCount, IFileSystem fileSystem)
    {
        foreach (var (filePath, splitNumber) in FindSplitFiles(originalPath, fileSystem))
        {
            // With new naming: currentSplitCount=2 means files are Name.esp + Name_2.esp
            // Delete files where suffix number > currentSplitCount (so _3, _4, etc.)
            if (splitNumber > currentSplitCount)
            {
                try
                {
                    fileSystem.File.Delete(filePath);
                }
                catch
                {
                    // Ignore deletion failures - file might be in use or locked
                    // We don't want to fail the entire write operation because of cleanup
                }
            }
        }
    }
}

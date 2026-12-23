using System.IO.Abstractions;
using Mutagen.Bethesda.Environments.DI;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Masters.DI;

public interface ITransitiveMasterLocator
{
    IReadOnlyCollection<ModKey> GetAllMasters(
        IReadOnlyCollection<ModKey> mods);
    IReadOnlyCollection<ModKey> GetAllMasters(
        ModKey self,
        IEnumerable<ModKey> mods);
    IReadOnlyCollection<ModKey> GetAllMasters(
        ModKey self,
        IEnumerable<ModKey> mods,
        IReadOnlyCache<IModListingGetter<IModGetter>, ModKey>? alreadyLocatedMods);
}

/// <param name="ModKey">The master</param>
/// <param name="ListedBy">The master whose list it was found in first; null for one of those to start from</param>
internal sealed record LocatedMaster(ModKey ModKey, ModKey? ListedBy)
{
    /// <summary>
    /// The size its file says it has; null if its file wasn't opened
    /// </summary>
    public MasterStyle? Style { get; set; }
}

public class TransitiveMasterLocator : ITransitiveMasterLocator
{
    private readonly IFileSystem _fileSystem;
    private readonly IDataDirectoryProvider _dataDirectoryProvider;
    private readonly IGameReleaseContext _gameReleaseContext;
    
    public TransitiveMasterLocator(
        IFileSystem fileSystem,
        IDataDirectoryProvider dataDirectoryProvider,
        IGameReleaseContext gameReleaseContext)
    {
        _fileSystem = fileSystem;
        _dataDirectoryProvider = dataDirectoryProvider;
        _gameReleaseContext = gameReleaseContext;
    }
    
    public IReadOnlyCollection<ModKey> GetAllMasters(
        IReadOnlyCollection<ModKey> mods)
    {
        return mods
            .SelectMany(x => GetAllMasters(x, mods, alreadyLocatedMods: null))
            .ToHashSet();
    }
    
    public IReadOnlyCollection<ModKey> GetAllMasters(
        ModKey self,
        IEnumerable<ModKey> mods)
    {
        return GetAllMasters(self, mods, alreadyLocatedMods: null);
    }
    
    public IReadOnlyCollection<ModKey> GetAllMasters(
        ModKey self,
        IEnumerable<ModKey> mods,
        IReadOnlyCache<IModListingGetter<IModGetter>, ModKey>? alreadyLocatedMods)
    {
        return Locate(self, mods, alreadyLocatedMods).Select(x => x.ModKey).ToHashSet();
    }

    /// <summary>
    /// The given masters, the ones they list, and those these list in turn. A master that is only listed by another can be
    /// without a file: its name is kept, and what it lists itself isn't known.
    /// </summary>
    /// <param name="self">The mod the masters are for</param>
    /// <param name="mods">The masters to start from</param>
    /// <param name="alreadyLocatedMods">Mods whose files needn't be opened</param>
    /// <param name="needsFile">Which of the masters to start from must have a file; null for all of them</param>
    internal IReadOnlyList<LocatedMaster> Locate(
        ModKey self,
        IEnumerable<ModKey> mods,
        IReadOnlyCache<IModListingGetter<IModGetter>, ModKey>? alreadyLocatedMods,
        Func<ModKey, bool>? needsFile = null)
    {
        var given = mods.ToHashSet();
        var masters = new List<LocatedMaster>();
        var known = new Dictionary<ModKey, LocatedMaster>();
        var visited = new HashSet<ModKey>();
        var remainingMasters = new Queue<ModKey>(given);

        LocatedMaster Add(ModKey master, ModKey? listedBy)
        {
            if (known.TryGetValue(master, out var located)) return located;
            located = new LocatedMaster(master, listedBy);
            known[master] = located;
            masters.Add(located);
            return located;
        }

        while (remainingMasters.Count > 0)
        {
            var master = remainingMasters.Dequeue();
            if (!visited.Add(master)) continue;
            var located = Add(master, listedBy: null);

            ModKey[] mastersOfMod;
            if (alreadyLocatedMods != null 
                && alreadyLocatedMods.TryGetValue(master, out var locatedMod)
                && locatedMod.Mod != null)
            {
                mastersOfMod = locatedMod.Mod.MasterReferences
                    .Select(x => x.Master)
                    .ToArray();
            }
            else
            {
                var modPath = new ModPath(Path.Combine(_dataDirectoryProvider.Path, master.FileName));
                var needed = given.Contains(master) && (needsFile == null || needsFile(master));
                if (!needed && !_fileSystem.File.Exists(modPath)) continue;
                var header = ModHeaderFrame.FromPath(modPath, _gameReleaseContext.Release, fileSystem: _fileSystem);
                located.Style = header.MasterStyle;
                mastersOfMod = header.Masters(master).Select(x => x.Master).ToArray();
            }

            foreach (var parent in mastersOfMod)
            {
                if (parent == self) continue;
                Add(parent, listedBy: given.Contains(parent) ? default(ModKey?) : master);
                remainingMasters.Enqueue(parent);
            }
        }

        return masters;
    }
}
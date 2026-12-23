using Mutagen.Bethesda.Plugins.Order;

namespace Mutagen.Bethesda.Plugins.Binary.Parameters;

/// <summary>
/// A class that instructs the export to make masters listings match a given load order.
/// </summary>
public class MastersListOrderingByLoadOrder : AMastersListOrderingOption
{
    private readonly List<ModKey> _modKeys;

    public IReadOnlyList<ModKey> LoadOrder => _modKeys;

    /// <summary>
    /// Whether to throw an exception if an unknown mod during export that is not on the given load order
    /// </summary>
    public bool Strict { get; set; }

    public MastersListOrderingByLoadOrder(IEnumerable<ModKey> modKeys)
    {
        _modKeys = modKeys.ToList();
    }

    public MastersListOrderingByLoadOrder(ILoadOrderGetter lo)
        : this(lo.ListedOrder)
    {
    }

    // Gives a master that the load order doesn't name a place: in front of the plugin that lists it, else at the end
    internal void AddMissing(ModKey master, ModKey? listedBy)
    {
        if (_modKeys.Contains(master)) return;
        var index = listedBy is { } lister ? _modKeys.IndexOf(lister) : -1;
        _modKeys.Insert(index == -1 ? _modKeys.Count : index, master);
    }

    public static MastersListOrderingByLoadOrder Factory(IEnumerable<ModKey> modKeys) => new MastersListOrderingByLoadOrder(modKeys);
            
    public static MastersListOrderingByLoadOrder Factory<T>(LoadOrder<T> loadOrder)
        where T : IModKeyed
    {
        return Factory(loadOrder.Select(listing => listing.Key));
    }
}
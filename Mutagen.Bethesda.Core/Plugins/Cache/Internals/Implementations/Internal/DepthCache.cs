using System.Diagnostics.CodeAnalysis;

namespace Mutagen.Bethesda.Plugins.Cache.Internals.Implementations.Internal;

internal sealed class DepthCache<K, T>
    where K : notnull
{
    private readonly Dictionary<K, T> _dictionary;
    public HashSet<ModKey> PassedMods = new();
    public int Depth;
    // Read without locking once set, so it is published after the dictionary contents
    private volatile bool _done;
    public bool Done => _done;

    // Records made up to hold a child group (OrphanedSubgroupStandIns): an answer only where no mod holds the record itself
    private Dictionary<K, T>? _standIns;

    public IReadOnlyCollection<T> Values => _dictionary.Values;

    public DepthCache(IEqualityComparer<K>? equalityComparer)
    {
        _dictionary = new Dictionary<K, T>(equalityComparer);
    }

    public bool TryGetValue(K key, [MaybeNullWhen(false)] out T value)
    {
        return _dictionary.TryGetValue(key, out value);
    }

    public void AddIfMissing(K key, T item)
    {
        if (!_dictionary.ContainsKey(key))
        {
            _dictionary[key] = item;
        }
    }

    public void AddIfMissing(K key, T item, bool isStandIn)
    {
        if (isStandIn) (_standIns ??= new(_dictionary.Comparer)).TryAdd(key, item);
        else AddIfMissing(key, item);
    }

    /// <summary>For a key that none of the mods it can be in holds</summary>
    public bool TryGetStandIn(K key, [MaybeNullWhen(false)] out T value)
    {
        return (_standIns ?? _dictionary).TryGetValue(key, out value);
    }

    /// <summary>Every mod was read, so nothing changes any more: the stand-ins that are still needed count as found</summary>
    public void SetDone()
    {
        if (_done) return;
        foreach (var (key, item) in _standIns ?? [])
        {
            AddIfMissing(key, item);
        }
        _standIns = null;
        _done = true;
    }

    public void Add(K key, T item)
    {
        _dictionary.Add(key, item);
    }

    public void Set(K key, T item)
    {
        _dictionary[key] = item;
    }
}
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Loqui;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Records.Mapping;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Cache.Internals.Implementations.Internal;

internal sealed class ImmutableLoadOrderLinkCacheCategory<TKey>
    where TKey : notnull
{
    private readonly GameCategory _gameCategory;
    private readonly bool _hasAny;
    private readonly bool _simple;
    private readonly IReadOnlyList<IModGetter> _listedOrder;
    private readonly IMetaInterfaceMapGetter _metaInterfaceMapGetter;
    private readonly Func<IMajorRecordGetter, TryGet<TKey>> _keyGetter;
    private readonly Func<TKey, bool> _shortCircuit;
    private readonly IEqualityComparer<TKey>? _equalityComparer;
    private readonly ConcurrentDictionary<Type, (DepthCache<TKey, LinkCacheItem> Cache, Type EnumerationType)> _winningRecords = new();
    private readonly Dictionary<Type, DepthCache<TKey, ImmutableList<LinkCacheItem>>> _allRecords = new();

    static ImmutableLoadOrderLinkCacheCategory()
    {
        Plugins.Warmup.Init();
    }

    public ImmutableLoadOrderLinkCacheCategory(
        GameCategory gameCategory,
        bool hasAny,
        bool simple,
        IReadOnlyList<IModGetter> listedOrder,
        IMetaInterfaceMapGetter metaInterfaceMapGetter,
        Func<IMajorRecordGetter, TryGet<TKey>> keyGetter,
        Func<TKey, bool> shortCircuit,
        IEqualityComparer<TKey>? equalityComparer)
    {
        _gameCategory = gameCategory;
        _hasAny = hasAny;
        _simple = simple;
        _listedOrder = listedOrder;
        _metaInterfaceMapGetter = metaInterfaceMapGetter;
        _keyGetter = keyGetter;
        _shortCircuit = shortCircuit;
        _equalityComparer = equalityComparer;
    }

    private DepthCache<TKey, LinkCacheItem> GetTypeCache(Type type, out Type enumerationType)
    {
        // Types queried before can be looked up without locking
        if (_winningRecords.TryGetValue(type, out var entry))
        {
            enumerationType = entry.EnumerationType;
            return entry.Cache;
        }

        lock (_winningRecords)
        {
            // Get cache object by type
            if (!_winningRecords.TryGetValue(type, out entry))
            {
                var cache = new DepthCache<TKey, LinkCacheItem>(_equalityComparer);
                if (type == typeof(IMajorRecord)
                    || type == typeof(IMajorRecordGetter))
                {
                    // Shared by both forms, so fill with the getter form, which read-only records also implement
                    entry = (cache, typeof(IMajorRecordGetter));
                    _winningRecords[typeof(IMajorRecord)] = entry;
                    _winningRecords[typeof(IMajorRecordGetter)] = entry;
                }
                else if (LoquiRegistration.TryGetRegister(type, out var registration))
                {
                    // Shared by all forms, so fill with the getter form, which read-only records also implement
                    entry = (cache, registration.GetterType);
                    _winningRecords[registration.ClassType] = entry;
                    _winningRecords[registration.GetterType] = entry;
                    _winningRecords[registration.SetterType] = entry;
                    if (registration.InternalGetterType != null)
                    {
                        _winningRecords[registration.InternalGetterType] = entry;
                    }
                    if (registration.InternalSetterType != null)
                    {
                        _winningRecords[registration.InternalSetterType] = entry;
                    }
                }
                else
                {
                    if (!_metaInterfaceMapGetter.TryGetRegistrationsForInterface(_gameCategory, type, out _))
                    {
                        throw new ArgumentException($"A lookup was queried for an unregistered type: {type.Name}");
                    }
                    entry = (cache, type);
                    _winningRecords[type] = entry;
                }
            }
            enumerationType = entry.EnumerationType;
            return entry.Cache;
        }
    }

    private void FillNextCacheDepth(DepthCache<TKey, LinkCacheItem> cache, Type type)
    {
        // Get next unprocessed mod 
        var targetIndex = _listedOrder.Count - cache.Depth - 1;
        var targetMod = _listedOrder[targetIndex];
        cache.Depth++;
        cache.PassedMods.Add(targetMod.ModKey);

        void AddRecords(IModGetter mod, Type type, bool throwIfUnknown, Type? filter = null)
        {
            foreach (var record in mod.EnumerateMajorRecords(type, throwIfUnknown: throwIfUnknown)
                         // ToDo
                         // Capture and expose errors optionally via TryResolve /w out param
                         .Catch((Exception ex) => { }))
            {
                if (filter != null && !filter.IsInstanceOfType(record)) continue;
                var key = _keyGetter(record);
                if (key.Failed) continue;
                cache.AddIfMissing(key.Value, LinkCacheItem.Factory(record, _simple), OrphanedSubgroupStandIns.IsBlank(record));
            }
        }

        // Add records from that mod that aren't already cached 
        if (_metaInterfaceMapGetter.TryGetRegistrationsForInterface(_gameCategory, type, out var objs))
        {
            foreach (var regis in objs.Registrations)
            {
                AddRecords(targetMod, regis.GetterType, throwIfUnknown: false,
                    filter: InterfaceEnumerationHelper.GetGetterTypeFilter(objs, regis));
            }
        }
        else
        {
            AddRecords(targetMod, type, throwIfUnknown: true);
        }

        // Every mod is processed, so later queries can skip the lock, even if this one ends with a hit
        if (cache.Depth >= _listedOrder.Count)
        {
            cache.SetDone();
        }
    }

    public bool TryResolve(
        TKey key,
        ModKey? modKey,
        Type type,
        [MaybeNullWhen(false)] out LinkCacheItem majorRec)
    {
        if (!_hasAny || _shortCircuit(key))
        {
            majorRec = default;
            return false;
        }

        // An untyped FormKey lookup: when every plugin is an overlay, find the record's type from the record headers
        // of the plugins and look up only that type, instead of caching every record of every plugin (C177)
        if (key is FormKey formKey
            && type == typeof(IMajorRecordGetter))
        {
            var found = TryResolveThroughRecordTypes(formKey, modKey, out var answered, out majorRec);
            if (answered) return found;
        }

        DepthCache<TKey, LinkCacheItem> cache = GetTypeCache(type, out var enumerationType);

        // If we're done, we can just query without locking
        if (cache.Done)
        {
            return cache.TryGetValue(key, out majorRec);
        }

        // Potentially more to query, need to lock
        lock (cache)
        {
            // Check for record 
            if (cache.TryGetValue(key, out majorRec))
            {
                return true;
            }
            if (InternalImmutableLoadOrderLinkCache.ShouldStopQuery(modKey, _listedOrder.Count, cache))
            {
                return cache.TryGetStandIn(key, out majorRec);
            }

            while (!InternalImmutableLoadOrderLinkCache.ShouldStopQuery(modKey, _listedOrder.Count, cache))
            {
                FillNextCacheDepth(cache, enumerationType);

                // Check again 
                if (cache.TryGetValue(key, out majorRec))
                {
                    return true;
                }
            }
            // Record doesn't exist, but there may be one made up for its child group
            return cache.TryGetStandIn(key, out majorRec);
        }
    }

    /// <summary>
    /// Untyped lookup through the plugins' record types: the record's type in the highest-priority plugin that holds
    /// the FormKey, then the winning record of that type
    /// </summary>
    /// <param name="answered">False when a plugin has no record header index (not an overlay) or the type isn't
    /// known; the caller then uses its cache of every record</param>
    private bool TryResolveThroughRecordTypes(
        FormKey formKey,
        ModKey? modKey,
        out bool answered,
        [MaybeNullWhen(false)] out LinkCacheItem majorRec)
    {
        majorRec = default;
        answered = false;
        for (int i = _listedOrder.Count - 1; i >= 0; i--)
        {
            if (!ModRecordIndex.TryGet(_listedOrder[i], out var index)) return false;
            if (!index.TryGetRecordType(formKey, out var recordType)) continue;
            foreach (var getterType in ModRecordIndex.GetterTypesFor(_gameCategory, recordType))
            {
                if (TryResolve((TKey)(object)formKey, modKey, getterType, out majorRec))
                {
                    answered = true;
                    return true;
                }
            }
            return false;
        }
        // No plugin holds it
        answered = true;
        return false;
    }

    public IEnumerable<LinkCacheItem> ResolveAll(
        TKey key,
        ModKey? modKey,
        Type type)
    {
        return OrphanedSubgroupStandIns.LastResort(ResolveAllHeld(key, modKey, type), x => x.Record);
    }

    private IEnumerable<LinkCacheItem> ResolveAllHeld(
        TKey key,
        ModKey? modKey,
        Type type)
    {
        if (!_hasAny || _shortCircuit(key))
        {
            yield break;
        }

        // Grab the type cache
        DepthCache<TKey, ImmutableList<LinkCacheItem>> cache;
        lock (_allRecords)
        {
            cache = _allRecords.GetOrAdd(type, () => new DepthCache<TKey, ImmutableList<LinkCacheItem>>(_equalityComparer));
        }

        // If we're done, we can just query without locking
        if (cache.Done)
        {
            if (cache.TryGetValue(key, out var doneList))
            {
                foreach (var val in doneList)
                {
                    yield return val;
                }
            }
            yield break;
        }

        // Grab the formkey's list
        ImmutableList<LinkCacheItem>? list;
        int consideredDepth;
        int iteratedCount;
        bool more;
        lock (cache)
        {
            // Don't add a placeholder for a missing key.  Another thread may have marked
            // the cache Done while we waited on the lock, and Done caches are read without locking
            if (!cache.TryGetValue(key, out list))
            {
                list = ImmutableList<LinkCacheItem>.Empty;
            }
            consideredDepth = cache.Depth;
            iteratedCount = list.Count;
            more = !InternalImmutableLoadOrderLinkCache.ShouldStopQuery(modKey, _listedOrder.Count, cache);
        }

        // Return everything we have already
        foreach (var item in list)
        {
            yield return item;
        }

        // While there's more depth to consider
        while (more)
        {
            // Process one more mod
            lock (cache)
            {
                // Only process if no one else has done some work
                if (consideredDepth == cache.Depth)
                {
                    // Get next unprocessed mod
                    var targetIndex = _listedOrder.Count - cache.Depth - 1;
                    var targetMod = _listedOrder[targetIndex];
                    cache.Depth++;
                    cache.PassedMods.Add(targetMod.ModKey);

                    void AddRecords(IModGetter mod, Type type, bool throwIfUnknown, Type? filter = null)
                    {
                        foreach (var item in mod.EnumerateMajorRecords(type, throwIfUnknown: throwIfUnknown)
                                     // ToDo
                                     // Capture and expose errors optionally via TryResolve /w out param
                                     .Catch((Exception ex) => { }))
                        {
                            if (filter != null && !filter.IsInstanceOfType(item)) continue;
                            var iterKey = _keyGetter(item);
                            if (iterKey.Failed) continue;
                            if (!cache.TryGetValue(iterKey.Value, out var targetList))
                            {
                                targetList = ImmutableList<LinkCacheItem>.Empty;
                            }
                            cache.Set(iterKey.Value, targetList.Add(LinkCacheItem.Factory(item, _simple)));
                        }
                        if (cache.TryGetValue(key, out var requeriedList))
                        {
                            list = requeriedList;
                        }
                    }

                    // Add records from that mod that aren't already cached
                    if (_metaInterfaceMapGetter.TryGetRegistrationsForInterface(_gameCategory, type, out var objs))
                    {
                        foreach (var regis in objs.Registrations)
                        {
                            AddRecords(targetMod, regis.GetterType, throwIfUnknown: false,
                                filter: InterfaceEnumerationHelper.GetGetterTypeFilter(objs, regis));
                        }
                    }
                    else
                    {
                        AddRecords(targetMod, type, throwIfUnknown: true);
                    }
                }
                else
                {
                    if (cache.TryGetValue(key, out var requeriedList))
                    {
                        list = requeriedList;
                    }
                }
                consideredDepth = cache.Depth;
                more = !InternalImmutableLoadOrderLinkCache.ShouldStopQuery(modKey, _listedOrder.Count, cache);
            }

            // Return any new data
            for (int i = iteratedCount; i < list.Count; i++)
            {
                yield return list[i];
            }
            iteratedCount = list.Count;
        }
    }

    public IEnumerable<LinkCacheItem> AllIdentifiers(Type type, CancellationToken? cancel)
    {
        if (!_hasAny || (cancel?.IsCancellationRequested ?? false))
        {
            return [];
        }

        DepthCache<TKey, LinkCacheItem> cache = GetTypeCache(type, out var enumerationType);
        if (cancel?.IsCancellationRequested ?? false)
        {
            return [];
        }

        // If we're done, we can just query without locking
        if (cache.Done)
        {
            return cache.Values;
        }

        // Potentially more to query, need to lock
        lock (cache)
        {
            // Fill all
            while (!InternalImmutableLoadOrderLinkCache.ShouldStopQuery(modKey: null, _listedOrder.Count, cache))
            {
                if (cancel?.IsCancellationRequested ?? false) return [];
                FillNextCacheDepth(cache, enumerationType);
            }
        }

        // Safe to return not-locked, because this particular cache will never be modified anymore, as it's fully queried
        if (cancel?.IsCancellationRequested ?? false) return [];
        return cache.Values;
    }

    public void Warmup(Type type)
    {
        DepthCache<TKey, LinkCacheItem> cache = GetTypeCache(type, out var enumerationType);

        lock (cache)
        {
            // Fill all
            while (!InternalImmutableLoadOrderLinkCache.ShouldStopQuery(modKey: null, _listedOrder.Count, cache))
            {
                FillNextCacheDepth(cache, enumerationType);
            }
        }
    }
}
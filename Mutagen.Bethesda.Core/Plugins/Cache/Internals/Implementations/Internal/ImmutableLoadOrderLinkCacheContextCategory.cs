using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Loqui;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Records.Mapping;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Cache.Internals.Implementations.Internal;

internal interface IImmutableLoadOrderLinkCacheContextCategory<TMod, TModGetter, TKey> : IImmutableLoadOrderLinkCacheSimpleContextCategory<TKey>
    where TMod : class, IContextMod<TMod, TModGetter>, TModGetter 
    where TModGetter : class, IContextGetterMod<TMod, TModGetter>
    where TKey : notnull
{
    bool TryResolveContext(
        TKey key,
        ModKey? modKey,
        Type type,
        [MaybeNullWhen(false)] out IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter> majorRec);

    IEnumerable<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>> ResolveAllContexts(
        TKey key,
        ModKey? modKey,
        Type type);
}

internal sealed class ImmutableLoadOrderLinkCacheContextCategory<TMod, TModGetter, TKey> : IImmutableLoadOrderLinkCacheContextCategory<TMod, TModGetter, TKey>
    where TKey : notnull
    where TMod : class, IContextMod<TMod, TModGetter>, TModGetter
    where TModGetter : class, IContextGetterMod<TMod, TModGetter>
{
    private readonly GameCategory _category;
    private readonly IMetaInterfaceMapGetter _metaInterfaceMapGetter;
    private readonly bool _simple;
    private readonly bool _hasAny;
    private readonly ILinkCache _linkCache;
    private readonly IReadOnlyList<TModGetter> _listedOrder;
    private readonly Func<IMajorRecordGetter, TryGet<TKey>> _keyGetter;
    private readonly Func<TKey, bool> _shortCircuit;
    private readonly IEqualityComparer<TKey>? _equalityComparer;
    private readonly ConcurrentDictionary<Type, (DepthCache<TKey, IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>> Cache, Type EnumerationType)> _winningContexts = new();
    private readonly Dictionary<Type, DepthCache<TKey, ImmutableList<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>>>> _allContexts = new();

    static ImmutableLoadOrderLinkCacheContextCategory()
    {
        Plugins.Warmup.Init();
    }
    
    public ImmutableLoadOrderLinkCacheContextCategory(
        GameCategory category,
        IMetaInterfaceMapGetter metaInterfaceMapGetter,
        bool simple,
        bool hasAny,
        ILinkCache linkCache,
        IReadOnlyList<TModGetter> listedOrder,
        Func<IMajorRecordGetter, TryGet<TKey>> keyGetter,
        Func<TKey, bool> shortCircuit,
        IEqualityComparer<TKey>? equalityComparer)
    {
        _category = category;
        _metaInterfaceMapGetter = metaInterfaceMapGetter;
        _simple = simple;
        _hasAny = hasAny;
        _linkCache = linkCache;
        _listedOrder = listedOrder;
        _keyGetter = keyGetter;
        _shortCircuit = shortCircuit;
        _equalityComparer = equalityComparer;
    }

    public bool TryResolveContext(
        TKey key,
        ModKey? modKey,
        Type type,
        [MaybeNullWhen(false)] out IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter> majorRec)
    {
        if (_simple)
        {
            throw new ArgumentException("Queried for record on a simple cache");
        }
            
        if (!_hasAny || _shortCircuit(key))
        {
            majorRec = default;
            return false;
        }

        DepthCache<TKey, IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>> cache;
        Type enumerationType;
        // Types queried before can be looked up without locking
        if (!_winningContexts.TryGetValue(type, out var entry))
        {
            lock (_winningContexts)
            {
                // Get cache object by type
                if (!_winningContexts.TryGetValue(type, out entry))
                {
                    cache = new DepthCache<TKey, IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>>(_equalityComparer);
                    if (type.Equals(typeof(IMajorRecord))
                        || type.Equals(typeof(IMajorRecordGetter)))
                    {
                        // Shared by both forms, so fill with the getter form, which read-only records also implement
                        entry = (cache, typeof(IMajorRecordGetter));
                        _winningContexts[typeof(IMajorRecord)] = entry;
                        _winningContexts[typeof(IMajorRecordGetter)] = entry;
                    }
                    else if (LoquiRegistration.TryGetRegister(type, out var registration))
                    {
                        // Shared by all forms, so fill with the getter form, which read-only records also implement
                        entry = (cache, registration.GetterType);
                        _winningContexts[registration.ClassType] = entry;
                        _winningContexts[registration.GetterType] = entry;
                        _winningContexts[registration.SetterType] = entry;
                        if (registration.InternalGetterType != null)
                        {
                            _winningContexts[registration.InternalGetterType] = entry;
                        }
                        if (registration.InternalSetterType != null)
                        {
                            _winningContexts[registration.InternalSetterType] = entry;
                        }
                    }
                    else
                    {
                        if (!_metaInterfaceMapGetter.TryGetRegistrationsForInterface(_category, type, out var objs))
                        {
                            throw new ArgumentException($"A lookup was queried for an unregistered type: {type.Name}");
                        }
                        entry = (cache, type);
                        _winningContexts[type] = entry;
                    }
                }
            }
        }
        (cache, enumerationType) = entry;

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
                // Get next unprocessed mod
                var targetIndex = _listedOrder.Count - cache.Depth - 1;
                var targetMod = _listedOrder[targetIndex];
                cache.Depth++;
                cache.PassedMods.Add(targetMod.ModKey);

                void AddRecords(TModGetter mod, Type type, bool throwIfUnknown, Type? filter = null)
                {
                    try
                    {
                        foreach (var record in mod.EnumerateMajorRecordContexts(_linkCache, type, throwIfUnknown: throwIfUnknown))
                        {
                            if (filter != null && !filter.IsInstanceOfType(record.Record)) continue;
                            var key = _keyGetter(record.Record);
                            if (key.Failed) continue;
                            cache.AddIfMissing(key.Value, record, OrphanedSubgroupStandIns.IsBlank(record.Record));
                        }
                    }
                    catch (Exception e)
                    {
                        RecordException.EnrichAndThrow(e, mod.ModKey);
                        throw;
                    }
                }

                // Add records from that mod that aren't already cached
                if (_metaInterfaceMapGetter.TryGetRegistrationsForInterface(_category, enumerationType, out var objs))
                {
                    foreach (var regis in objs.Registrations)
                    {
                        AddRecords(targetMod, regis.GetterType, throwIfUnknown: false,
                            filter: InterfaceEnumerationHelper.GetGetterTypeFilter(objs, regis));
                    }
                }
                else
                {
                    AddRecords(targetMod, enumerationType, throwIfUnknown: true);
                }
                // Every mod is processed, so later queries can skip the lock, even if this one ends with a hit
                if (cache.Depth >= _listedOrder.Count)
                {
                    cache.SetDone();
                }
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

    public IEnumerable<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>> ResolveAllContexts(
        TKey key,
        ModKey? modKey,
        Type type)
    {
        return OrphanedSubgroupStandIns.LastResort(ResolveAllHeldContexts(key, modKey, type), x => x.Record);
    }

    private IEnumerable<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>> ResolveAllHeldContexts(
        TKey key,
        ModKey? modKey,
        Type type)
    {
        if (!_hasAny || _shortCircuit(key))
        {
            yield break;
        }

        // Grab the type cache
        DepthCache<TKey, ImmutableList<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>>> cache;
        lock (_allContexts)
        {
            cache = _allContexts.GetOrAdd(type, () => new DepthCache<TKey, ImmutableList<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>>>(_equalityComparer));
        }

        // Grab the formkey's list
        ImmutableList<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>>? list;
        int consideredDepth;
        int iteratedCount;
        bool more;
        lock (cache)
        {
            if (!cache.TryGetValue(key, out list))
            {
                list = ImmutableList<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>>.Empty;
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

                    void AddRecords(TModGetter mod, Type type, bool throwIfUnknown, Type? filter = null)
                    {
                        try
                        {
                            foreach (var item in mod.EnumerateMajorRecordContexts(_linkCache, type, throwIfUnknown: throwIfUnknown))
                            {
                                if (filter != null && !filter.IsInstanceOfType(item.Record)) continue;
                                var iterKey = _keyGetter(item.Record);
                                if (iterKey.Failed) continue;
                                if (!cache.TryGetValue(iterKey.Value, out var targetList))
                                {
                                    targetList = ImmutableList<IModContext<TMod, TModGetter, IMajorRecord, IMajorRecordGetter>>.Empty;
                                }
                                cache.Set(iterKey.Value, targetList.Add(item));
                            }
                            if (cache.TryGetValue(key, out var requeriedList))
                            {
                                list = requeriedList;
                            }
                        }
                        catch (Exception e)
                        {
                            RecordException.EnrichAndThrow(e, mod.ModKey);
                            throw;
                        }
                    }

                    // Add records from that mod that aren't already cached
                    if (_metaInterfaceMapGetter.TryGetRegistrationsForInterface(_category, type, out var objs))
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

    public bool TryResolveSimpleContext(TKey key, ModKey? modKey, Type type, [MaybeNullWhen(false)] out IModContext<IMajorRecordGetter> majorRec)
    {
        if (TryResolveContext(key, modKey, type, out var simple))
        {
            majorRec = simple;
            return true;
        }

        majorRec = default;
        return false;
    }

    public IEnumerable<IModContext<IMajorRecordGetter>> ResolveAllSimpleContexts(TKey key, ModKey? modKey, Type type)
    {
        return ResolveAllContexts(key, modKey, type);
    }
}
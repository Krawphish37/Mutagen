using Loqui;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Noggog;
using System.Collections;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Plugins.Binary.Streams;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// An abstract base class for Groups to inherit from for some common functionality
/// </summary>
public abstract class AGroup<TMajor> : IEnumerable<TMajor>, IGroup<TMajor>
    where TMajor : class, IMajorRecordInternal
{
    private static readonly ILoquiRegistration _registration = RegistrationCapability.Get<ILoquiRegistration, TMajor>();
        
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    protected abstract ICache<TMajor, FormKey> ProtectedCache { get; }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    internal ICache<TMajor, FormKey> InternalCache => ProtectedCache;

    /// <summary>
    /// An enumerable of all the records contained by the group.
    /// </summary>
    public IEnumerable<TMajor> Records => ProtectedCache.Items;

    IEnumerable<IMajorRecordGetter> IGroupGetter.Records => Records;
    IEnumerable<ILoquiObject> IGroupCommonGetter.Records => Records;
    IEnumerable<IMajorRecord> IGroup.Records => Records;
    IEnumerable<IMajorRecord> IGroup<TMajor>.Records => Records;

    /// <summary>
    /// Number of records contained in the group.
    /// </summary>
    public int Count => ProtectedCache.Count;

    /// <summary>
    /// The parent Mod object associated with the group.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public IMod SourceMod { get; private set; }

    IReadOnlyCache<TMajor, FormKey> IGroupGetter<TMajor>.RecordCache => InternalCache;

    /// <inheritdoc />
    public ICache<TMajor, FormKey> RecordCache => InternalCache;

    IReadOnlyCache<IMajorRecordGetter, FormKey> IGroupGetter.RecordCache => RecordCache;

    /// <inheritdoc />
    public IEnumerable<FormKey> FormKeys => InternalCache.Keys;

    /// <inheritdoc />
    public TMajor this[FormKey key] => InternalCache[key];

    IMajorRecordGetter IGroupGetter.this[FormKey key] => this[key];

    public Type ContainedRecordType => typeof(TMajor);

    protected AGroup()
    {
        SourceMod = null!;
    }

    protected AGroup(IModGetter getter)
    {
        SourceMod = null!;
    }

    /// <summary>
    /// Constructor with parent Mod to be associated with
    /// </summary>
    public AGroup(IMod mod)
    {
        SourceMod = mod;
    }

    /// <summary>
    /// Constructor with parent Mod to be associated with
    /// </summary>
    /// <returns>String in format: "Group(_record_count_)"</returns>
    public override string ToString()
    {
        return $"Group<{typeof(TMajor).Name}>({InternalCache.Count})";
    }

    /// <inheritdoc />
    public IEnumerator<TMajor> GetEnumerator()
    {
        return InternalCache.Items.GetEnumerator();
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <inheritdoc />
    public void Add(TMajor record)
    {
        InternalCache.Add(record);
        NoteOwn(record);
    }

    // Tells the mod's FormKey allocator about an own record, so it never hands out an ID one already uses
    private void NoteOwn(TMajor record)
    {
        if (SourceMod is AMod mod && record.FormKey.ModKey == mod.ModKey) mod.Ids.NoteOwn(record.FormKey.ID);
    }

    /// <summary>
    /// What a mod's group gives its cache to ask a record's FormKey with. The cache asks it for each record that is put in, so
    /// the mod's FormKey allocator also learns of those that go past the group's own Add and Set: RecordCache is public, and
    /// AddRecords uses it. A later AddNew would replace such a record without a word
    /// </summary>
    internal FormKey KeyOf(TMajor record)
    {
        if (SourceMod is AMod mod && record.FormKey.ModKey == mod.ModKey) mod.Ids.NoteComingIn(record.FormKey.ID);
        return record.FormKey;
    }

    /// <inheritdoc />
    public TMajor AddReturn(TMajor record)
    {
        InternalCache.Add(record);
        NoteOwn(record);
        return record;
    }

    private TMajor ConfirmCorrectType(IMajorRecord record, string paramName)
    {
        if (record == null) throw new ArgumentNullException(paramName);
        if (record is not TMajor cast)
        {
            throw new ArgumentException(
                $"A record was added of the wrong type.  Expected {typeof(TMajor)}, but was given {record.GetType()}",
                paramName);
        }

        return cast;
    }

    public void AddUntyped(IMajorRecord record)
    {
        Add(ConfirmCorrectType(record, nameof(record)));
    }

    /// <inheritdoc />
    public void Set(TMajor record)
    {
        InternalCache.Set(record);
        NoteOwn(record);
    }

    /// <inheritdoc />
    public void SetUntyped(IMajorRecord record) => Set(ConfirmCorrectType(record, nameof(record)));

    /// <inheritdoc />
    public void Set(IEnumerable<TMajor> records)
    {
        foreach (var record in records)
        {
            Set(record);
        }
    }

    /// <inheritdoc />
    public void SetUntyped(IEnumerable<IMajorRecord> records) => Set(records.Select(r => ConfirmCorrectType(r, nameof(records))));

    /// <inheritdoc />
    public bool Remove(FormKey key) => InternalCache.Remove(key);

    /// <inheritdoc />
    public void Remove(IEnumerable<FormKey> keys) => InternalCache.Remove(keys);

    /// <inheritdoc />
    public void Clear() => InternalCache.Clear();

    /// <inheritdoc />
    public bool ContainsKey(FormKey key) => InternalCache.ContainsKey(key);

    public ILoquiRegistration ContainedRecordRegistration => _registration;

    /// <inheritdoc />
    public abstract IEnumerable<IFormLinkGetter> EnumerateFormLinks(bool iterateNestedRecords = true);

    /// <inheritdoc />
    public abstract IEnumerable<IAssetLink> EnumerateListedAssetLinks(bool iterateNestedRecords = true);

    /// <inheritdoc />
    public abstract void RemapListedAssetLinks(IReadOnlyDictionary<IAssetLinkGetter, string> mapping);

    /// <inheritdoc />
    public abstract void RemapAssetLinks(IReadOnlyDictionary<IAssetLinkGetter, string> mapping, AssetLinkQuery query, IAssetLinkCache? linkCache);

    public abstract IEnumerable<IAssetLinkGetter> EnumerateAssetLinks(
        AssetLinkQuery queryCategories = AssetLinkQuery.Listed,
        IAssetLinkCache? linkCache = null,
        Type? assetType = null,
        bool iterateNestedRecords = true);
}

internal static class GroupRecordTypeGetter<T>
{
    public static readonly RecordType GRUP_RECORD_TYPE = RegistrationCapability.Get<IGrupRecordRegistration, T>().GrupRecordType;
}

internal sealed class GroupMajorRecordCacheWrapper<T> : IReadOnlyCache<T, FormKey>
    where T : IMajorRecordGetter
{
    private readonly IReadOnlyDictionary<FormKey, int> _locs;
    private readonly ReadOnlyMemorySlice<byte> _data;
    private readonly BinaryOverlayFactoryPackage _package;

    public GroupMajorRecordCacheWrapper(
        IReadOnlyDictionary<FormKey, int> locs,
        ReadOnlyMemorySlice<byte> data,
        BinaryOverlayFactoryPackage package)
    {
        _locs = locs;
        _data = data;
        _package = package;
    }

    public T? TryGetValue(FormKey key)
    {
        if (_locs.TryGetValue(key, out var loc))
        {
            return ConstructWrapper(loc);
        }
        return default;
    }

    public T this[FormKey key]
    {
        get
        {
            try
            {
                return ConstructWrapper(_locs[key]);
            }
            catch (Exception ex)
            {
                RecordException.EnrichAndThrow<T>(ex, key, edid: null);
                throw;
            }
        }
    }

    public bool TryGetValue(FormKey key, [MaybeNullWhen(false)] out T value)
    {
        if (_locs.TryGetValue(key, out var loc))
        {
            value = ConstructWrapper(loc);
            return true;
        }
        value = default;
        return false;
    }

    public int Count => _locs.Count;

    public IEnumerable<FormKey> Keys => _locs.Keys;

    public IEnumerable<T> Items => this.Select(kv => kv.Value);

    public bool ContainsKey(FormKey key) => _locs.ContainsKey(key);

    public IEnumerator<IKeyValue<FormKey, T>> GetEnumerator()
    {
        foreach (var kv in _locs)
        {
            KeyValue<FormKey, T> item;
            try
            {
                item = new KeyValue<FormKey, T>(kv.Key, ConstructWrapper(kv.Value));
            }
            catch (Exception ex)
            {
                RecordException.EnrichAndThrow<T>(ex, kv.Key, edid: null);
                throw;
            }
            yield return item;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private T ConstructWrapper(int pos)
    {
        var data = _data.Slice(pos);
        if (SubgroupsBinaryTranslation<T>.TryReadOrphanedSubgroupWrappers(data, _package, out var rec))
        {
            return rec;
        }
        var stream = new OverlayStream(data, _package);
        return LoquiBinaryOverlayTranslation<T>.Create(
            stream: stream,
            package: _package,
            recordTypeConverter: null);
    }

    public static GroupMajorRecordCacheWrapper<T> Factory<TStream>(
        TStream stream,
        ReadOnlyMemorySlice<byte> data,
        BinaryOverlayFactoryPackage package,
        int offset)
        where TStream : IMutagenReadStream
    {
        Dictionary<FormKey, int> locationDict = new Dictionary<FormKey, int>();
        // The records' file order, kept only once two records of the group read as the same FormKey (DuplicateRecords)
        List<FormKey>? order = null;

        stream.Position -= package.MetaData.Constants.GroupConstants.HeaderLength;
        var groupMeta = stream.GetGroupHeader(package.MetaData);
        var finalPos = stream.Position + groupMeta.TotalLength;
        stream.Position += package.MetaData.Constants.GroupConstants.HeaderLength;
        // Parse MajorRecord locations
        FormKey? lastParsed = default;
        while (stream.Position < finalPos)
        {
            VariableHeader varMeta = package.MetaData.Constants.VariableHeader(stream.RemainingMemory);
            if (varMeta.TryGetAsGroup(out var groupHeader))
            {
                var formId = FormID.Factory(groupHeader.ContainedRecordTypeData.UInt32());
                var formKey = FormKey.Factory(package.MetaData.MasterReferences, formId, reference: false);
                if (formKey != lastParsed)
                {
                    // Orphaned subgroup
                    try
                    {
                        locationDict.Add(formKey, checked((int)(stream.Position - offset)));
                        order?.Add(formKey);
                    }
                    catch (ArgumentException)
                    {
                        throw new RecordCollisionException(
                            stream.MetaData.ModKey,
                            formKey, 
                            typeof(T));
                    }
                }
                stream.Position += checked((int)varMeta.TotalLength);
                lastParsed = null;
            }
            else
            {
                MajorRecordHeader majorMeta = package.MetaData.Constants.MajorRecordHeader(stream.RemainingMemory);
                var formKey = FormKey.Factory(package.MetaData.MasterReferences, majorMeta.FormID, reference: false);
                if (majorMeta.RecordType != GroupRecordTypeGetter<T>.GRUP_RECORD_TYPE)
                {
                    throw new RecordException(formKey: formKey, recordType: null, modKey: package.MetaData.ModKey, edid: null, message: "Unexpected type encountered when parsing MajorRecord locations: " + majorMeta.RecordType);
                }
                var pos = checked((int)(stream.Position - offset));
                if (locationDict.TryGetValue(formKey, out var earlierPos))
                {
                    if (package.MetaData.DuplicateFormKeys == Mutagen.Bethesda.Plugins.Binary.Parameters.DuplicateFormKeyOption.Refuse)
                    {
                        // Refused here (C204), where the group is read; a full read of a Starfield plugin is refused when it
                        // is opened
                        var first = LoquiBinaryOverlayTranslation<T>.Create(
                            stream: new OverlayStream(data.Slice(earlierPos), package), package: package, recordTypeConverter: null);
                        var second = LoquiBinaryOverlayTranslation<T>.Create(
                            stream: new OverlayStream(data.Slice(pos), package), package: package, recordTypeConverter: null);
                        var firstMeta = package.MetaData.Constants.MajorRecordHeader(data.Slice(earlierPos));
                        throw new DuplicateFormKeyException(package.MetaData.ModKey, new[]
                        {
                            new DuplicateFormKeyPair(formKey,
                                firstMeta.RecordType, first.EditorID, firstMeta.FormID.Raw,
                                majorMeta.RecordType, second.EditorID, majorMeta.FormID.Raw),
                        });
                    }
                    // The group keeps the later record, in its own place, as the game does; the earlier one is dropped
                    order ??= locationDict.Keys.ToList();
                    var index = order.IndexOf(formKey);
                    order.RemoveAt(index);
                    order.Add(formKey);
                    locationDict[formKey] = pos;
                    var earlier = LoquiBinaryOverlayTranslation<T>.Create(
                        stream: new OverlayStream(data.Slice(earlierPos), package),
                        package: package,
                        recordTypeConverter: null);
                    (package.MetaData.Duplicates ??= new DuplicateRecords.Set()).Add(
                        earlier, package.MetaData.ModKey, typeof(T));
                }
                else
                {
                    locationDict.Add(formKey, pos);
                    order?.Add(formKey);
                }
                stream.Position += checked((int)majorMeta.TotalLength);
                lastParsed = formKey;
            }
        }

        if (order != null)
        {
            // In file order (a dictionary keeps the order keys are added in)
            locationDict = order.ToDictionary(k => k, k => locationDict[k]);
        }
        return new GroupMajorRecordCacheWrapper<T>(
            locationDict,
            data,
            package);
    }
}

internal abstract class AGroupBinaryOverlay<TMajor> : PluginBinaryOverlay, IGroupGetter<TMajor>
    where TMajor : class, IMajorRecordGetter
{
    protected IReadOnlyCache<TMajor, FormKey> _recordCache = null!;
    private static readonly ILoquiRegistration _registration = RegistrationCapability.Get<ILoquiRegistration, TMajor>();

    public TMajor this[FormKey key] => _recordCache[key];
    IMajorRecordGetter IGroupGetter.this[FormKey key] => _recordCache[key];
    public IReadOnlyCache<TMajor, FormKey> RecordCache => _recordCache;
    public IMod SourceMod => throw new NotImplementedException();
    public IEnumerable<TMajor> Records => RecordCache.Items;
    public int Count => RecordCache.Count;
    public IEnumerable<FormKey> FormKeys => _recordCache.Keys;
    public IEnumerable<TMajor> Items => _recordCache.Items;
    IReadOnlyCache<IMajorRecordGetter, FormKey> IGroupGetter.RecordCache => _recordCache;
    IEnumerable<IMajorRecordGetter> IGroupGetter.Records => Records;
    IEnumerable<ILoquiObject> IGroupCommonGetter.Records => Records;
    public ILoquiRegistration ContainedRecordRegistration => _registration;
    public Type ContainedRecordType => typeof(TMajor);

    public abstract IEnumerable<IFormLinkGetter> EnumerateFormLinks(bool iterateNestedRecords = true);

    public abstract IEnumerable<IAssetLinkGetter> EnumerateAssetLinks(
        AssetLinkQuery queryCategories = AssetLinkQuery.Listed,
        IAssetLinkCache? linkCache = null,
        Type? assetType = null,
        bool iterateNestedRecords = true);

    public bool ContainsKey(FormKey key)
    {
        return _recordCache.ContainsKey(key);
    }

    public IEnumerator<TMajor> GetEnumerator()
    {
        return _recordCache.Items.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    protected AGroupBinaryOverlay(
        PluginBinaryOverlay.MemoryPair memoryPair,
        BinaryOverlayFactoryPackage package)
        : base(memoryPair, package)
    {
    }
}
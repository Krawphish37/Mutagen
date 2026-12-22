using Noggog;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// The records of a top-level group. As Noggog's Cache, except that Set refuses to replace a record whose ID an allocator
/// gave out with another record that came in later under the same ID: the first one would be lost without a word.
/// Set still replaces when the new record is the same one or a copy of it (whatever was changed in it since), when both
/// have the same EditorID, and whenever the ID wasn't given out by an allocator (read from a file, chosen by the caller,
/// an override).
/// Every change is counted, so a lookup from another thread can tell that the records changed while it looked.
/// </summary>
internal sealed class GroupRecordCache<T> : Cache<T, FormKey>, ICache<T, FormKey>, IChangeCounted
    where T : class, IMajorRecordGetter
{
    private readonly AMod? _mod;

    // Whether a record with an ID from an allocator ever came in: reading a plugin never gets past this check
    private bool _anyAllocated;

    public GroupRecordCache(IMod mod)
        : base(x => x.FormKey)
    {
        _mod = mod as AMod;
    }

    // Odd while a change is being made. Changes come from one thread at a time, as the dictionary needs
    private long _changes;

    public long Changes => Volatile.Read(ref _changes);

    // Made odd before anything of the change can be seen
    private void Begin() => Interlocked.Increment(ref _changes);

    // Made even after all of it can be seen
    private void End() => Volatile.Write(ref _changes, _changes + 1);

    // Cache's methods aren't virtual, but a group's cache is only ever reached as ICache

    void ICache<T, FormKey>.Set(T item)
    {
        if (_anyAllocated) ThrowIfOther(item);
        Begin();
        try
        {
            base.Set(item);
        }
        finally
        {
            End();
        }
        Note(item);
    }

    void ICache<T, FormKey>.Set(IEnumerable<T> items)
    {
        foreach (var item in items)
        {
            ((ICache<T, FormKey>)this).Set(item);
        }
    }

    void ICache<T, FormKey>.Add(T item)
    {
        Begin();
        try
        {
            base.Add(item);
        }
        finally
        {
            End();
        }
        Note(item);
    }

    T ICache<T, FormKey>.GetOrAdd(FormKey key, Func<FormKey, T> createFunc)
    {
        T item;
        Begin();
        try
        {
            item = base.GetOrAdd(key, k =>
            {
                var made = createFunc(k);
                // Kept under its own FormKey, which may be another one's
                if (_anyAllocated && made.FormKey != k) ThrowIfOther(made);
                return made;
            });
        }
        finally
        {
            End();
        }
        Note(item);
        return item;
    }

    bool ICache<T, FormKey>.Remove(FormKey key)
    {
        Begin();
        try
        {
            return base.Remove(key);
        }
        finally
        {
            End();
        }
    }

    bool ICache<T, FormKey>.Remove(T value)
    {
        Begin();
        try
        {
            return base.Remove(value);
        }
        finally
        {
            End();
        }
    }

    void ICache<T, FormKey>.Remove(IEnumerable<FormKey> keys)
    {
        Begin();
        try
        {
            base.Remove(keys);
        }
        finally
        {
            End();
        }
    }

    void ICache<T, FormKey>.Clear()
    {
        Begin();
        try
        {
            base.Clear();
        }
        finally
        {
            End();
        }
    }

    private void Note(T item)
    {
        if (item is not MajorRecord record) return;
        if (record.FormKey.ModKey.Name.Length == 0) record.MarkListedWithoutFormKey();
        if (!record.HasAllocatedId)
        {
            if (_mod == null || !_mod.WasAllocated(record.FormKey)) return;
            record.MarkAllocatedId();
        }
        _anyAllocated = true;
    }

    private void ThrowIfOther(T item)
    {
        var formKey = item.FormKey;
        if (!TryGetValue(formKey, out var there)
            || ReferenceEquals(there, item)
            || there is not MajorRecord { HasAllocatedId: true } first
            || _mod == null
            || formKey.ModKey != _mod.ModKey
            || (item is MajorRecord second && second.IsCopyOf(first))
            || (item.EditorID is { } editorID && string.Equals(first.EditorID, editorID, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var stayed = Describe(first);
        var refused = Describe(item);
        throw new ArgumentException(
            $"{formKey} was given out by {_mod.ModKey}'s FormKey allocator, and {stayed} is already in the group under it. " +
            $"{refused} is another record with the same FormKey: it was not put in, and {stayed} stayed. " +
            $"One of the two took the ID by hand (made with that FormKey) after the allocator had given it out to the other. " +
            $"If both are wanted, give the one made by hand a new FormKey from the mod (GetNextFormKey). " +
            $"If {refused} is meant to replace {stayed}, remove {stayed} from the group, then add it.",
            nameof(item));
    }

    private static string Describe(IMajorRecordGetter record)
    {
        return $"{record.Registration.ClassType.Name} {(string.IsNullOrEmpty(record.EditorID) ? "(no EditorID)" : record.EditorID)}";
    }
}

/// <summary>
/// Counts its changes: odd while one is being made
/// </summary>
internal interface IChangeCounted
{
    long Changes { get; }
}

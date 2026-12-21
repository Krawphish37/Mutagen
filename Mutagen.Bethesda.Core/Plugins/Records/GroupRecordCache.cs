using Noggog;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// The records of a top-level group. As Noggog's Cache, except that Set refuses to replace a record whose ID an allocator
/// gave out with another record that came in later under the same ID: the first one would be lost without a word.
/// Set still replaces when the new record is the same one or a copy of it (whatever was changed in it since), when both
/// have the same EditorID, and whenever the ID wasn't given out by an allocator (read from a file, chosen by the caller,
/// an override).
/// </summary>
internal sealed class GroupRecordCache<T> : Cache<T, FormKey>, ICache<T, FormKey>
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

    // Cache's methods aren't virtual, but a group's cache is only ever reached as ICache

    void ICache<T, FormKey>.Set(T item)
    {
        if (_anyAllocated) ThrowIfOther(item);
        base.Set(item);
        Note(item);
    }

    void ICache<T, FormKey>.Set(IEnumerable<T> items)
    {
        foreach (var item in items)
        {
            if (_anyAllocated) ThrowIfOther(item);
            base.Set(item);
            Note(item);
        }
    }

    void ICache<T, FormKey>.Add(T item)
    {
        base.Add(item);
        Note(item);
    }

    T ICache<T, FormKey>.GetOrAdd(FormKey key, Func<FormKey, T> createFunc)
    {
        var item = base.GetOrAdd(key, createFunc);
        Note(item);
        return item;
    }

    private void Note(T item)
    {
        if (item is not MajorRecord record) return;
        if (record.FormKey.ModKey.Name.Length == 0) AssignedFormKeys.NoteListedAsNull();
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
            $"{formKey} was given out by {_mod.ModKey}'s FormKey allocator to {stayed}, and {refused} is another record with the same FormKey. " +
            $"{stayed} stayed in the group and {refused} was not put in. " +
            $"If it is meant to replace the first one, remove {stayed} from the group, then add it. " +
            $"If both are wanted, give it a new FormKey from the mod (GetNextFormKey).",
            nameof(item));
    }

    private static string Describe(IMajorRecordGetter record)
    {
        return $"{record.Registration.ClassType.Name} {(string.IsNullOrEmpty(record.EditorID) ? "(no EditorID)" : record.EditorID)}";
    }
}

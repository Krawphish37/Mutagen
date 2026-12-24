using System.Reactive.Disposables;
using Mutagen.Bethesda.Plugins.Cache;

namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// The records nested in a duplicated one: the lines of a topic, the topics, branches and scenes of a quest, the cells of a
/// worldspace with all they hold. The splitter of mods with too many masters and the compactor keep their FormKeys.
/// </summary>
public static class NestedRecordDuplication
{
    [ThreadStatic]
    private static bool _keepFormKeys;

    /// <summary>
    /// Gives each record nested in a new duplicate a new FormKey. With the ones they came with, two records of the mod would share
    /// one, or a duplicate of another mod's record would override what is nested in the original. The links among the nested
    /// records, and theirs to the original, go to the copies.
    /// </summary>
    /// <param name="mod">The mod that the duplicate is for</param>
    /// <param name="duplicate">The duplicate, with its new FormKey</param>
    /// <param name="original">FormKey of the record it is one of</param>
    public static void RenewFormKeys(IMod mod, IMajorRecord duplicate, FormKey original)
    {
        if (_keepFormKeys) return;
        var nested = duplicate.EnumerateMajorRecords()
            .Where(x => !ReferenceEquals(x, duplicate))
            .OfType<IMajorRecordInternal>()
            .ToArray();
        if (nested.Length == 0) return;

        var mapping = new Dictionary<FormKey, FormKey> { [original] = duplicate.FormKey };
        foreach (var record in nested)
        {
            // Not by its EditorID, which the original has too: an allocator that keeps IDs by name would give out the same one
            var formKey = mod.GetNextFormKey();
            mapping.TryAdd(record.FormKey, formKey);
            record.FormKey = formKey;
        }

        duplicate.RemapLinks(mapping);
        (mod as AMod)?.FollowNewFormKeysOfNested(nested);
    }

    /// <summary>
    /// Until it is disposed, duplicates made on this thread keep the FormKeys of what is nested in them
    /// </summary>
    internal static IDisposable KeepFormKeys()
    {
        var before = _keepFormKeys;
        _keepFormKeys = true;
        return Disposable.Create(() => _keepFormKeys = before);
    }
}

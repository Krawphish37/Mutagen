using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary> 
/// A simple FormKey allocator that simply leverages a Mod's NextObjectID tracker to allocate. 
/// No safety checks or syncronization is provided. 
/// 
/// This class is thread safe. 
/// </summary> 
/// <remarks>
/// It never hands out an object ID that a record in the mod holds, nested ones included, whatever way the record came in.
/// The first allocation walks the mod and starts above its highest own ID. After that an ID is handed out at once when no
/// record in this process was ever given it (AssignedFormKeys); if one was, the mod is asked first (HeldFormKeyLookup).
/// When the end of the mod's size is reached, the IDs below that no record of the plugin ever had in this program are
/// used (FreeIdSearch). A removed record's ID is not used again while the record exists, so another thread sorting a list
/// can't hide a record from the search.
/// Other threads may add records to the mod meanwhile. An ID that can't be told free because they keep changing the mod is
/// left out. Changing the mod's lists in other ways from another thread while it allocates (taking records out, Sort,
/// Reverse, RemoveAll) isn't supported: a record can then be missed and its ID handed out again, as an allocator that
/// never looks would, though never below the highest ID, where such an allocator refuses.
/// A record that isn't in the mod yet when its ID is handed out, and goes in later:
/// In a top-level group, Add, Set, RecordCache.Set, GetOrAdd and AddRecords refuse the one that comes second, and the
/// record already in the group stays, whether it got the ID from the allocator or took it by hand after the allocator
/// gave it out (GroupRecordCache says what Set still replaces).
/// GetOrAddAsOverride returns the record already in the group. A record from another mod object is refused only when the
/// allocator gave it its ID; two mod objects of the same name each hand out their IDs from 0x800 on.
/// Nested in another record, both stay in the mod. Writing the mod refuses the duplicate with "Two records with the same
/// FormKey were encountered", naming the FormKey and both records, as long as the write's uniqueness check is on, which is
/// the default. With it turned off (NoFormIDUniquenessCheck, or FormIDUniqueness = NoCheck), both records are written
/// under one FormKey, without a word.
/// To avoid it, take the ID from the mod (GetNextFormKey), or put a record with an ID of your own in as soon as it is made.
/// </remarks>
public sealed class SimpleFormKeyAllocator : IFormKeyAllocator
{
    /// <summary> 
    /// Attached Mod that will be used as reference when allocating new keys 
    /// </summary> 
    public IMod Mod { get; }

    /// <summary> 
    /// Constructs a new SimpleNextIDAllocator that looks to a given Mod for the next key 
    /// </summary> 
    public SimpleFormKeyAllocator(IMod mod)
    {
        Mod = mod;
        _freeIds = new FreeIdSearch(mod);
    }

    private readonly FreeIdSearch _freeIds;

    // The highest object ID among the mod's own records: walked once at the first allocation (every record, nested ones
    // included), then raised by each allocation and by own records added to a top-level group (AGroup tells the mod).
    // Null until the first allocation (and again after compaction renumbers the records); -1 when the mod has no own
    // records.
    private long? _maxOwn;

    /// <summary>
    /// Notes an own record added to the mod, so an ID it uses is never handed out
    /// </summary>
    internal void NoteOwnId(uint id)
    {
        lock (Mod)
        {
            if (_maxOwn is { } known && id > known) _maxOwn = id;
        }
    }

    /// <summary>
    /// Forgets the measured highest own object ID, so the next allocation walks the mod again (after its records were
    /// renumbered, as compaction does)
    /// </summary>
    internal void ResetOwnIds()
    {
        lock (Mod)
        {
            _maxOwn = null;
            _freeIds.Reset();
        }
    }

    private long WalkMaxOwn()
    {
        // The quick walk, which bears records being added meanwhile; a mod of another kind is enumerated
        if (Mod is AMod && HeldFormKeyLookup.OwnMax(Mod) is { } own) return own;
        long max = -1;
        foreach (var rec in Mod.EnumerateMajorRecords())
        {
            if (rec.FormKey.ModKey == Mod.ModKey && rec.FormKey.ID > max) max = rec.FormKey.ID;
        }
        return max;
    }

    /// <summary> 
    /// Returns a FormKey with the next listed ID in the Mod's header, moved up past any object ID the mod's own records
    /// already use, and kept within the mod's size (a Small master's object IDs end at 0xFFF, a Medium master's at
    /// 0xFFFF). Once that end is reached, the IDs below that no record holds and that weren't given out are used.
    /// 
    /// The Mod's header will be incremented to mark the allocated key as "used". 
    /// </summary> 
    /// <returns>The next FormKey from the Mod</returns> 
    /// <exception cref="InvalidOperationException">A Small or Medium master whose object-ID range is used up</exception>
    public FormKey GetNextFormKey()
    {
        lock (Mod)
        {
            // A plugin's stored next object ID can be at or below its own records' highest one: the Creation Kit's export
            // of a small .esm stores 03000800 (full-index form) next to its own record 03000809, its plugins store
            // FF001000 whatever their highest own ID, and records can be added with explicit FormKeys. Counting up from
            // the stored value would hand out the ID of a record the mod already has, and adding a record under that
            // FormKey replaces it. The stored high byte is kept; a mod with nothing added is written back as read.
            _maxOwn ??= WalkMaxOwn();
            var next = Mod.NextFormID;
            var stored = next & FormID.FullIdMask;
            var limit = Mod.GetMasterStyle() switch
            {
                MasterStyle.Small => FormID.SmallIdMask,
                MasterStyle.Medium => FormID.MediumIdMask,
                _ => FormID.FullIdMask,
            };
            long id = stored;
            if (!_freeIds.StartedOver(limit))
            {
                if (id <= _maxOwn.Value) id = _maxOwn.Value + 1;
                // A stored value past the size's range (a Small plugin storing the CK's FF001000): start after the
                // highest own ID, or at 0x800 when there is none
                if (id > limit) id = _maxOwn.Value >= 0 ? _maxOwn.Value + 1 : 0x800;
            }
            // A record nested in another one can have been given this ID after the walk; nothing tells the mod about it. An
            // ID no record was ever given is free; otherwise the mod is asked
            id = _freeIds.Next(id, limit, stored);
            if (id > limit)
            {
                throw new InvalidOperationException(
                    $"{Mod.ModKey} is a {Mod.GetMasterStyle()} master and its object IDs are used up to 0x{limit:X}: " +
                    $"no new FormKey fits its range. Write it as a larger master to add more records.");
            }
            var formId = (next & ~FormID.FullIdMask) | (uint)id;
            Mod.NextFormID = checked(formId + 1);
            _maxOwn = Math.Max(_maxOwn.Value, id);
            var given = new FormKey(Mod.ModKey, formId);
            (Mod as AMod)?.NoteAllocated(given);
            return given;
        }
    }

    public FormKey GetNextFormKey(string? editorID)
    {
        return GetNextFormKey();
    }
}
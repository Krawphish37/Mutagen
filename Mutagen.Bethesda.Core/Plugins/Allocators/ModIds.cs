using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// The IDs are official Mutagen's, except where official would repeat one: they are given out from the mod's stored next ID
/// on, and one is left out when
/// - it was given out before for this mod object (unless the program sets the next ID back itself), or
/// - a record in the mod holds it, wherever it is nested.
/// The other exception: a stored next ID past the size's range (Small, Medium), or 0 under a load-order byte, starts after the
/// mod's highest ID, or at 0x800.
/// This is what one mod object knows of its own object IDs, shared by all allocators set on it.
/// The mod is gone through once, at the first allocation. After that it is asked again only when an allocation comes to an ID
/// that some record was given since the mod object was made (AssignedFormKeys). It is gone through again then or, once that
/// adds up, only its lists that changed are (NestedRecords). Other threads may change the mod meanwhile. While they change a
/// list of nested records, or a group whose records hold others, an ID some record was given is left out although nobody in
/// the mod may hold it, and a record in the very list they change may be missed.
/// A record that isn't in the mod doesn't count, so a copy or a template that is thrown away changes no ID. If one is put in
/// after its ID was given out, two records have the same FormKey, as in official Mutagen: Set replaces the first one in a
/// top-level group, and writing the mod refuses the duplicate otherwise. The same goes for a record that got its ID before
/// the mod object was made and is put into a list of nested records, by itself or in a record that holds it, after the first
/// allocation: both are in the mod then, and the write refuses them.
/// </summary>
internal sealed class ModIds
{
    // How often the mod is gone through while other threads keep changing it
    private const int Tries = 3;

    private readonly IMod _mod;
    private readonly ModKey _modKey;
    private readonly AssignedFormKeys.Name _name;

    // The moment the mod object was made, and the one it was last gone through at
    private readonly int _made;
    private int _lookedAt;

    // The IDs of the mod's own records then, and of nested ones that were found since. Null before
    private IdSet? _held;
    private uint _highestHeld;
    private bool _looked;

    // Whether the count started over since: records may have been taken out, and their IDs are free again then
    private bool _heldIsOld;

    // The IDs of own records that were added to a top-level group since the last look
    private IdSet? _added;

    // While other threads keep a look from ending: how many times it is asked for until it is tried again, and the last wait
    private int _lookAgainIn;
    private int _waited;

    // Which lists of nested records changed since, and how many records were gone through before that was asked. Both ways
    // give the same answer. The lists need the places of the game's records found out first, which takes longer than to go
    // through this many
    private NestedRecords? _nested;
    private int _goneThrough;
    private static int _goThroughUpTo = 200_000;

    // All IDs given out in turn, and saved ones given out again for the EditorID they are saved for
    private IdSet? _given;
    private IdSet? _givenSaved;

    // Saved ones that were given out after the program set the next ID back, until the next new ID starts the count over
    private IdSet? _givenSavedSince;

    // What was stored in the mod as its next ID, and the ID it stands for: 0x1000000 after the last one, 0 before the first
    private uint _stored;
    private long _next;

    public ModIds(IMod mod, ModKey modKey)
    {
        _mod = mod;
        _modKey = modKey;
        _name = AssignedFormKeys.For(modKey);
        _made = _name.NextMoment();
    }

    /// <summary>
    /// The notes of a mod: its own ones, or for a class of another kind those the allocator keeps
    /// </summary>
    public static ModIds Of(IMod mod, ref ModIds? kept)
    {
        return mod is AMod aMod ? aMod.Ids : kept ??= new ModIds(mod, mod.ModKey);
    }

    /// <summary>
    /// Gives out the next free ID from the mod's header on, and moves the header past it. Called with the mod locked
    /// </summary>
    /// <param name="isSaved">Whether an ID is saved outside of the mod</param>
    /// <exception cref="OverflowException">All 0xFFFFFF object IDs are used up</exception>
    public FormKey Next(Func<uint, bool>? isSaved = null)
    {
        if (!_looked) Look();
        var stored = _mod.NextFormID;
        long id = stored & FormID.FullIdMask;
        var limit = _mod.IsSmallMaster ? FormID.SmallIdMask : _mod.IsMediumMaster ? FormID.MediumIdMask : FormID.FullIdMask;
        if (_next == 0)
        {
            // The first one. The stored ID can be past the size's range: a Small plugin stores the Creation Kit's FF001000. Or
            // 0 under a load-order byte. It starts after the mod's highest ID then, or at 0x800 if that doesn't fit
            if (id > limit || (id == 0 && stored != 0))
            {
                if (_heldIsOld) Look();
                id = _highestHeld >= 0x800 && _highestHeld < limit ? _highestHeld + 1 : 0x800;
            }
        }
        else if (stored == _stored)
        {
            // Past the size's range too: the write refuses such IDs, if the mod still has that size then
            id = _next;
        }
        else if (IsSetBack(stored))
        {
            var since = _givenSavedSince;
            StartOver();
            _givenSaved = since;
        }
        var from = id;
        id = FirstFree(from, isSaved);
        // Before it leaves the range, or there is none left: IDs of records that were removed since are free again
        if (((from <= limit && id > limit) || id > FormID.FullIdMask) && Look()) id = FirstFree(from, isSaved);
        if (id > FormID.FullIdMask)
        {
            throw new OverflowException($"{_modKey} has no free object ID left: they are used up to 0x{FormID.FullIdMask:X}.");
        }
        IdSet.Add(ref _given, (uint)id);
        // The Creation Kit stores the load-order byte with the next ID (03000800): it is kept
        _next = id + 1;
        _stored = unchecked(((stored & ~FormID.FullIdMask) | (uint)id) + 1);
        _mod.NextFormID = _stored;
        return new FormKey(_modKey, (uint)id);
    }

    private long FirstFree(long id, Func<uint, bool>? isSaved)
    {
        while (id <= FormID.FullIdMask && (IsKnownTaken((uint)id) || (isSaved != null && isSaved((uint)id)) || IsTaken((uint)id))) id++;
        return id;
    }

    // Without asking the mod, or a database for a saved ID
    private bool IsKnownTaken(uint id) =>
        _given?.Contains(id) == true || _givenSaved?.Contains(id) == true || _givenSavedSince?.Contains(id) == true
        || (!_heldIsOld && _held?.Contains(id) == true);

    /// <summary>
    /// A saved ID is given out again for its EditorID. It is trusted, as in official Mutagen, whoever has it now. Needs no lock
    /// </summary>
    public void GiveSaved(FormKey saved)
    {
        if (saved.ModKey != _modKey || saved.ID > FormID.FullIdMask) return;
        IdSet.Add(ref IsSetBack(_mod.NextFormID) ? ref _givenSavedSince : ref _givenSaved, saved.ID);
    }

    // Whether the program has set the next ID back since the last new one
    private bool IsSetBack(uint stored) => stored != _stored && (stored & FormID.FullIdMask) < Volatile.Read(ref _next);

    /// <summary>
    /// An own record is about to be put into a top-level group: it may have got its ID before this mod object was made. Told
    /// before the first look too, as another thread may be at it and be past the group already. Needs no lock
    /// </summary>
    public void NoteComingIn(uint id)
    {
        if (Volatile.Read(ref _looked)) NoteOwn(id);
        else _name.Note(id, renumbered: false);
    }

    /// <summary>
    /// An own record was added to a top-level group: it may have got its ID before this mod object was made. Needs no lock
    /// </summary>
    public void NoteOwn(uint id)
    {
        IdSet.Add(ref _added, id);
        _name.Note(id, renumbered: false);
    }

    /// <summary>
    /// The mod's records were renumbered, or the last saved state is back. Called with the mod locked
    /// </summary>
    public void Reset()
    {
        StartOver();
        _next = 0;
    }

    // As in official Mutagen, IDs that were given out come again then, except those a record in the mod holds
    private void StartOver()
    {
        _given = _givenSaved = _givenSavedSince = null;
        _heldIsOld = true;
    }

    private bool IsTaken(uint id)
    {
        if (IsKnownTaken(id) || (_name.WasLeft(id) && IsKey(id))) return true;
        if (_held?.Contains(id) == true) return !Look() || _held!.Contains(id);
        var when = _name.When(id, out var renumberedAt);
        if (when < _made)
        {
            // Not given to a record since the mod object was made: it wasn't in the mod at the first look. If there was none
            // yet, as other threads kept changing the mod, it is asked for each ID. Only a record in the very list or group
            // they change may be missed then
            return !_looked && _mod is AMod && CameIn(id) == true;
        }
        // One that was renumbered since the last look may have been in the mod before, and no list shows that
        var inPlace = renumberedAt >= Math.Max(_made, _lookedAt);
        if (inPlace || _goneThrough <= _goThroughUpTo || _mod is not AMod)
        {
            if (Look()) return _held!.Contains(id);
            if (inPlace || _mod is not AMod) return true;
        }
        if (CameIn(id) is not { } cameIn || cameIn) return true;
        // It was taken out of its group again, or the group is being filled at this moment: it may not find a record then
        return _added?.Contains(id) == true && (!Look() || _held!.Contains(id));
    }

    // Whether a record that was renumbered in its top-level group is still listed there under the ID. A new record of the ID
    // would take its place
    private bool IsKey(uint id) => _mod is AMod && NestedRecords.IsKey(_mod, new FormKey(_modKey, id));

    // Whether a record with the ID was put in since the last look; null if other threads kept changing the lists. Groups whose
    // records hold no others are only asked for the ID, so they may be filled meanwhile
    private bool? CameIn(uint id)
    {
        _held ??= new IdSet();
        _nested ??= new NestedRecords(_mod, _modKey, x => _held!.Add(x));
        for (var i = 0; i < Tries; i++)
        {
            try
            {
                var found = _nested.Find(new FormKey(_modKey, id));
                if (found == true || _held.Contains(id)) return true;
                if (found == false) return false;
            }
            catch (Exception)
            {
                // A list or a group changed under the loop
            }
        }
        return null;
    }

    // Goes through the mod for its own IDs. False if other threads kept changing it, or did so lately
    private bool Look()
    {
        if (_lookAgainIn > 0)
        {
            _lookAgainIn--;
            return false;
        }
        var added = Interlocked.Exchange(ref _added, null);
        for (var i = 0; i < Tries; i++)
        {
            var moment = _name.NextMoment();
            var held = new IdSet();
            uint highest = 0;
            try
            {
                foreach (var rec in _mod.EnumerateMajorRecords())
                {
                    if (_goneThrough <= _goThroughUpTo) _goneThrough++;
                    if (rec.FormKey.ModKey != _modKey) continue;
                    held.Add(rec.FormKey.ID);
                    highest = Math.Max(highest, rec.FormKey.ID);
                }
            }
            catch (Exception)
            {
                // A list or a group changed under the loop
                continue;
            }
            _held = held;
            // A cell that was out of the mod at this look can come back with lists that never changed
            _nested = null;
            _highestHeld = highest;
            _lookedAt = moment;
            _looked = true;
            _heldIsOld = false;
            _waited = 0;
            return true;
        }
        if (added != null) IdSet.AddAll(ref _added, added);
        _lookAgainIn = _waited = Math.Clamp(_waited * 2, 1, 1024);
        return false;
    }

    // The 24 bits of an object ID, split 6/6/12: 64 x 64 pages of 4,096 bits
    private sealed class IdSet
    {
        private readonly ulong[]?[]?[] _pages = new ulong[]?[]?[64];

        public static void Add(ref IdSet? set, uint id)
        {
            if (Volatile.Read(ref set) == null) Interlocked.CompareExchange(ref set, new IdSet(), null);
            Volatile.Read(ref set)?.Add(id);
        }

        public static void AddAll(ref IdSet? set, IdSet others)
        {
            for (uint i = 0; i < 64; i++)
            {
                if (others._pages[i] is not { } row) continue;
                for (uint j = 0; j < 64; j++)
                {
                    if (row[j] is not { } page) continue;
                    for (uint k = 0; k < 4096; k++)
                    {
                        if ((page[k >> 6] & 1UL << (int)(k & 63)) != 0) Add(ref set, i << 18 | j << 12 | k);
                    }
                }
            }
        }

        public void Add(uint id)
        {
            var row = _pages[id >> 18 & 63] ?? Make(ref _pages[id >> 18 & 63]);
            var page = row[id >> 12 & 63] ?? Make(ref row[id >> 12 & 63]);
            ref var word = ref page[id >> 6 & 63];
            var bit = 1UL << (int)(id & 63);
            if ((Volatile.Read(ref word) & bit) == 0) Interlocked.Or(ref word, bit);
        }

        public bool Contains(uint id)
        {
            var page = Volatile.Read(ref _pages[id >> 18 & 63]) is { } row ? Volatile.Read(ref row[id >> 12 & 63]) : null;
            return page != null && (Volatile.Read(ref page[id >> 6 & 63]) & 1UL << (int)(id & 63)) != 0;
        }

        private static T[] Make<T>(ref T[]? slot)
        {
            var made = new T[64];
            return Interlocked.CompareExchange(ref slot, made, null) ?? made;
        }
    }
}

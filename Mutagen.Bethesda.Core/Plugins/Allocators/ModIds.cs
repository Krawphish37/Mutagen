using System.Data;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// What one mod object knows of its own object IDs, shared by all allocators set on it. It never gives out an ID twice, nor
/// one that is taken:
/// - by a record that is in the mod at the first allocation, nested ones included (the mod is gone through once);
/// - by a record that was made, read, copied or renumbered with the ID since then, wherever it is: the ID is left out. One
///   made with its ID since the mod object was made counts too, also when it is put in the mod later;
/// - by an own record that is added to a top-level group.
/// The mod isn't gone through again and its lists aren't looked at, so an allocation takes the same time in a mod of any size
/// and other threads may change the mod meanwhile.
/// Not known, as in official Mutagen: a record that got its ID before the mod object was made (or by reading or copying,
/// before its first allocation) and is put into another record after it. Writing the mod refuses two records with one
/// FormKey.
/// When several mod objects of one name are in use at once, an ID that was given to some record since could be the other
/// object's. Only then the mod is gone through again, once for all IDs given up to that moment.
/// </summary>
internal sealed class ModIds
{
    // How often the mod is gone through while other threads keep changing it
    private const int Tries = 5;

    private readonly IMod _mod;
    private readonly ModKey _modKey;
    private readonly AssignedFormKeys.Name _name;

    // The moment the mod object was made
    private readonly int _made;

    // Records made with an ID from this moment on count, and all others from _lookedAt on
    private int _since;
    private int _lookedAt;

    // The IDs of the mod's own records when it was gone through, and of those added to a top-level group since. Null before
    private IdSet? _held;
    private uint _highestHeld;
    private bool _looked;

    // The highest ID given out in turn; -1 before the first
    private long _highestGiven = -1;

    // IDs given out for no EditorID, and saved ones given out again for theirs
    private IdSet? _givenBlind;
    private IdSet? _givenSaved;

    public ModIds(IMod mod, ModKey modKey)
    {
        _mod = mod;
        _modKey = modKey;
        _name = AssignedFormKeys.For(modKey);
        _made = _since = _name.NoteMod();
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
    /// <param name="blind">Whether it is given for no EditorID</param>
    /// <param name="isSaved">Whether an ID is reserved outside of the mod</param>
    /// <exception cref="OverflowException">All 0xFFFFFF object IDs are used up</exception>
    public FormKey Next(bool blind, Func<uint, bool>? isSaved = null)
    {
        if (!_looked)
        {
            // If other threads keep adding records: all that were given an ID since the mod object was made are known
            if (!Look()) _lookedAt = _since;
            _looked = true;
        }
        var alone = _name.NoteAllocating(_made);
        var next = _mod.NextFormID;
        long id = next & FormID.FullIdMask;
        var limit = _mod.GetMasterStyle() switch
        {
            MasterStyle.Small => FormID.SmallIdMask,
            MasterStyle.Medium => FormID.MediumIdMask,
            _ => FormID.FullIdMask,
        };
        // A next ID past the size's range: a Small plugin storing the Creation Kit's FF001000, or one that outgrew its size.
        // 0: none is stored, or the last ID was given out (counting past 0xFFFFFF leaves 0 under the next load-order byte).
        // It starts after the mod's highest one then, or at 0x800 if that doesn't fit, and goes on after the last one given
        // out. That may be past the range too: the write says so, if the mod still has that size then
        if (id == 0 || id > limit) id = _highestHeld >= 0x800 && _highestHeld < limit ? _highestHeld + 1 : 0x800;
        id = Math.Max(id, _highestGiven + 1);
        while (id <= FormID.FullIdMask && (IsTaken((uint)id, alone) || (isSaved != null && isSaved((uint)id)))) id++;
        if (id > FormID.FullIdMask)
        {
            throw new OverflowException($"{_modKey} has no free object ID left: they are used up to 0x{FormID.FullIdMask:X}.");
        }
        // The Creation Kit stores the load-order byte with the next ID (03000800): it is kept
        _mod.NextFormID = unchecked(((next & ~FormID.FullIdMask) | (uint)id) + 1);
        _highestGiven = id;
        if (blind) IdSet.Add(ref _givenBlind, (uint)id);
        AssignedFormKeys.NoteGiven(_name, (uint)id);
        return new FormKey(_modKey, (uint)id);
    }

    /// <summary>
    /// A saved ID is given out again for its EditorID. A record of the mod may have it: it is the one of an earlier run,
    /// whatever its EditorID is now. Needs no lock
    /// </summary>
    /// <exception cref="ConstraintException">The same ID was already given out for something else</exception>
    public void GiveSaved(string editorID, FormKey saved, string saveLocation)
    {
        if (saved.ModKey != _modKey) return;
        if (Volatile.Read(ref _givenBlind)?.Contains(saved.ID) == true)
        {
            throw new ConstraintException(
                $"{saved} is saved for {editorID} in {saveLocation}, but it was already given out without an EditorID for {_modKey}. " +
                "Set the allocator on the mod before the first FormKey is asked for.");
        }
        IdSet.Add(ref _givenSaved, saved.ID);
    }

    /// <summary>
    /// An own record was added to a top-level group. Needs no lock
    /// </summary>
    public void NoteOwn(uint id)
    {
        if (id <= FormID.FullIdMask) Volatile.Read(ref _held)?.Add(id);
    }

    /// <summary>
    /// The mod's records were renumbered, or the last saved state is back: the mod is gone through again at the next
    /// allocation, and only what it holds then is taken. Called with the mod locked
    /// </summary>
    public void Reset()
    {
        _since = _name.NextMoment();
        _looked = false;
        _held = null;
        _highestGiven = -1;
        _givenBlind = _givenSaved = null;
    }

    private bool IsTaken(uint id, bool alone)
    {
        if (_held?.Contains(id) == true || _givenSaved?.Contains(id) == true) return true;
        var when = _name.When(id, out var made);
        if (when >= _lookedAt)
        {
            // Given to a record since the mod was gone through. With one mod object of the name in use it is this mod's,
            // or will be
            return alone || !Look() || _held!.Contains(id);
        }
        return made && alone && when >= _since;
    }

    // Goes through the mod for its own IDs. False if other threads kept changing it
    private bool Look()
    {
        var moment = _name.NextMoment();
        for (var i = 0; i < Tries; i++)
        {
            try
            {
                var held = new IdSet();
                uint highest = 0;
                foreach (var rec in _mod.EnumerateMajorRecords())
                {
                    if (rec.FormKey.ModKey != _modKey) continue;
                    held.Add(rec.FormKey.ID);
                    highest = Math.Max(highest, rec.FormKey.ID);
                }
                Volatile.Write(ref _held, held);
                _highestHeld = highest;
                _lookedAt = moment;
                return true;
            }
            catch (Exception)
            {
                // A list changed under the loop
            }
        }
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

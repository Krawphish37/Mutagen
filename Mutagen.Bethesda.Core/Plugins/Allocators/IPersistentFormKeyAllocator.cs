using System.Data;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// The base of the allocators that keep their IDs outside of the mod (text files, SQLite).
/// </summary>
/// <remarks>
/// IDs are found free as by SimpleFormKeyAllocator, which says what isn't covered: changing the mod's lists from another
/// thread while it allocates, other than adding records, isn't supported.
/// </remarks>
public abstract class BasePersistentFormKeyAllocator : BaseFormKeyAllocator, IPersistentFormKeyAllocator
{
    protected string _saveLocation;

    public bool CommitOnDispose = true;

    private bool _disposed = false;

    protected BasePersistentFormKeyAllocator(IMod mod, string saveLocation) : base(mod)
    {
        _saveLocation = Path.GetFullPath(saveLocation);
        _freeIds = new FreeIdSearch(mod);
    }

    // The saved list knows only IDs given for an EditorID, not those of records the mod was read with or that were given
    // an ID of their own
    private readonly FreeIdSearch _freeIds;

    // The highest object ID given without a restart from the save; -1 before the first
    private long _highestGiven = -1;

    /// <summary>
    /// The next FormKey from the mod's header on that is neither saved nor held by a record in the mod, within the mod's
    /// size (a Small master's object IDs end at 0xFFF, a Medium master's at 0xFFFF). The header is moved past it. Once that
    /// end is reached, the IDs below that are free and weren't given out are used.
    /// The Creation Kit stores the next ID with the load-order byte (03000800): the byte is kept in the header and left
    /// out of the ID, as SimpleFormKeyAllocator does.
    /// Called with the mod locked.
    /// </summary>
    /// <exception cref="OverflowException">All 0xFFFFFF object IDs are used up</exception>
    /// <exception cref="InvalidOperationException">A Small or Medium master whose object-ID range is used up</exception>
    private protected FormKey NextFormKey(Func<uint, bool> isSaved)
    {
        var next = Mod.NextFormID;
        var stored = next & FormID.FullIdMask;
        long id = stored;
        var limit = Mod.GetMasterStyle() switch
        {
            MasterStyle.Small => FormID.SmallIdMask,
            MasterStyle.Medium => FormID.MediumIdMask,
            _ => FormID.FullIdMask,
        };
        // Counting past 0xFFFFFF leaves object ID 0 under the next load-order byte
        if (id == 0 && next != 0) id = FormID.FullIdMask + 1L;
        if (id > limit && limit != FormID.FullIdMask)
        {
            // A stored value past the size's range (a Small plugin storing the CK's FF001000): start after the highest
            // ID in use, or at 0x800 when there is none
            long highest = _highestGiven;
            if (Mod is AMod && HeldFormKeyLookup.OwnMax(Mod) is { } own)
            {
                highest = Math.Max(highest, own);
            }
            else
            {
                foreach (var rec in Mod.EnumerateMajorRecords())
                {
                    if (rec.FormKey.ModKey == Mod.ModKey) highest = Math.Max(highest, rec.FormKey.ID);
                }
            }
            id = highest >= 0 ? highest + 1 : 0x800;
        }
        id = _freeIds.Next(id, limit, stored, isSaved);
        if (id > limit)
        {
            var message = $"{Mod.ModKey} is a {Mod.GetMasterStyle()} master and its object IDs are used up to 0x{limit:X}: " +
                "no new FormKey fits its range.";
            if (limit == FormID.FullIdMask) throw new OverflowException(message);
            throw new InvalidOperationException($"{message} Write it as a larger master to add more records.");
        }
        // The last ID of a Full master moves the header to the next byte's 0, which the check above knows as used up
        Mod.NextFormID = checked(((next & ~FormID.FullIdMask) | (uint)id) + 1);
        _highestGiven = Math.Max(_highestGiven, id);
        var given = new FormKey(Mod.ModKey, (uint)id);
        (Mod as AMod)?.NoteAllocated(given);
        return given;
    }

    /// <summary>
    /// The last committed state is back: IDs given since then may be given again
    /// </summary>
    private protected void ForgetGiven()
    {
        _highestGiven = -1;
        _freeIds.Reset();
    }

    /// <summary>
    /// Returns the FormKey saved for an EditorID, unless another record in the mod already holds it: two records would
    /// share it, or one would replace the other. It is refused, as a saved ID must stay the same between runs. A record
    /// with this EditorID is taken to be the same one, from an earlier run
    /// </summary>
    /// <exception cref="ConstraintException">A record with another EditorID, or none, holds the FormKey</exception>
    private protected FormKey ConfirmSaved(string editorID, FormKey saved)
    {
        lock (Mod)
        {
            if (HeldFormKeyLookup.TryFind(Mod, saved, out var holder)
                && holder != null
                && !string.Equals(holder.EditorID, editorID, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConstraintException(
                    $"{saved} is saved for {editorID} in {_saveLocation}, but another record in {Mod.ModKey} already has it: " +
                    $"{holder.Registration.ClassType.Name} {holder.EditorID ?? "(no EditorID)"}. " +
                    $"Give that record another FormKey or remove it. If it is {editorID} from an earlier run, remove it or give it that EditorID first.");
            }
            (Mod as AMod)?.NoteAllocated(saved);
            return saved;
        }
    }

    /// <summary>
    /// Writes state to disk.
    /// </summary>
    public abstract void Commit();

    /// <summary>
    /// Reloads last committed state from disk.
    /// </summary>
    public abstract void Rollback();

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed) return;
        if (disposing)
        {
            if (CommitOnDispose) Commit();
        }
        _disposed = true;
    }

    public void Dispose() => Dispose(true);
}

/// <summary>
/// An interface for something that can allocate new FormKeys when requested shared between multiple programs
/// </summary>
public interface IPersistentFormKeyAllocator : IFormKeyAllocator, IDisposable
{
    public void Commit();

    public void Rollback();
}
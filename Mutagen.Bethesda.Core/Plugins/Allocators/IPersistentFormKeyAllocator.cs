using System.Data;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

public abstract class BasePersistentFormKeyAllocator : BaseFormKeyAllocator, IPersistentFormKeyAllocator
{
    protected string _saveLocation;

    public bool CommitOnDispose = true;

    private bool _disposed = false;

    protected BasePersistentFormKeyAllocator(IMod mod, string saveLocation) : base(mod)
    {
        _saveLocation = Path.GetFullPath(saveLocation);
    }

    // The IDs the mod's own records held when one was last found in the way, so a run of them costs one walk
    private HashSet<uint>? _heldIds;

    /// <summary>
    /// Whether a record in the mod, nested ones included, holds this ID. The saved list knows only IDs given for an
    /// EditorID, not those of records the mod was read with or that were given an ID of their own.
    /// Called with the mod locked.
    /// </summary>
    private protected bool IsHeld(uint id)
    {
        if (_heldIds != null && _heldIds.Contains(id)) return true;
        if (HeldFormKeyLookup.Holder(Mod, new FormKey(Mod.ModKey, id)) == null) return false;
        _heldIds = Mod.EnumerateMajorRecords()
            .Where(x => x.FormKey.ModKey == Mod.ModKey)
            .Select(x => x.FormKey.ID)
            .ToHashSet();
        return true;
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
            if (HeldFormKeyLookup.Holder(Mod, saved) is { } holder
                && !string.Equals(holder.EditorID, editorID, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConstraintException(
                    $"{saved} is saved for {editorID} in {_saveLocation}, but another record in {Mod.ModKey} already has it: " +
                    $"{holder.Registration.ClassType.Name} {holder.EditorID ?? "(no EditorID)"}. " +
                    $"Give that record another FormKey or remove it. If it is {editorID} from an earlier run, remove it or give it that EditorID first.");
            }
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
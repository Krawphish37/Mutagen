using System.Data;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// The base of the allocators that keep their IDs outside of the mod (text files, SQLite).
/// </summary>
/// <remarks>
/// Which IDs are left out, and what isn't seen, is the same as in SimpleFormKeyAllocator. IDs saved for an EditorID are left
/// out too.
/// The same EditorID gets the same ID in every run. A saved ID is trusted, as in official Mutagen: a record in the mod that
/// has it is taken to be the one from an earlier run, whatever its EditorID is now. If it is another record, Set and AddNew
/// replace it in a top-level group.
/// </remarks>
public abstract class BasePersistentFormKeyAllocator : BaseFormKeyAllocator, IPersistentFormKeyAllocator
{
    protected string _saveLocation;

    public bool CommitOnDispose = true;

    private bool _disposed = false;

    protected BasePersistentFormKeyAllocator(IMod mod, string saveLocation) : base(mod)
    {
        _saveLocation = Path.GetFullPath(saveLocation);
    }

    private ModIds? _ids;

    private ModIds Ids => ModIds.Of(Mod, ref _ids);

    /// <summary>
    /// The next free FormKey from the mod's header on. Called with the mod locked
    /// </summary>
    /// <exception cref="OverflowException">All 0xFFFFFF object IDs are used up</exception>
    private protected FormKey NextFormKey(bool blind, Func<uint, bool> isSaved) => Ids.Next(blind, saves: !blind, isSaved);

    /// <summary>
    /// The last saved state is back: IDs that aren't saved may be given again, unless a record in the mod has them.
    /// Called with the mod locked
    /// </summary>
    private protected void ForgetGiven() => Ids.Reset(keepSaved: false);

    /// <summary>
    /// Returns the FormKey saved for an EditorID
    /// </summary>
    /// <exception cref="ConstraintException">It was already given out without an EditorID, and a record in the mod has it</exception>
    private protected FormKey GiveSaved(string editorID, FormKey saved)
    {
        Ids.GiveSaved(editorID, saved, _saveLocation);
        return saved;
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
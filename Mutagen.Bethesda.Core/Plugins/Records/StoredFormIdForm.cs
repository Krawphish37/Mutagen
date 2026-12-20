namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// The form a FormID is stored in (games with separated master lists: Starfield)
/// </summary>
public enum StoredFormIdForm
{
    /// <summary>A full index: a full master's place, or the plugin's own place after the full masters</summary>
    Full,

    /// <summary>FE + a small index: a Small master, or a Small plugin's own FE form</summary>
    Small,

    /// <summary>FD + a medium index: a Medium master, or a Medium plugin's own FD form</summary>
    Medium,

    /// <summary>
    /// An index past the plugin's masters of that size and past its own place in that form (or the own place of a form
    /// the plugin's size doesn't have). The game, and Mutagen, read it as the plugin itself.
    /// </summary>
    PastTheList,
}

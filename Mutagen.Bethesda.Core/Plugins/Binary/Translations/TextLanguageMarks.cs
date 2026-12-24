using System.Collections.Concurrent;
using Mutagen.Bethesda.Strings;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

/// <summary>
/// The language that each text of a mod is marked with. A plugin has no place for it, so a mod written to a file and read back
/// gives all its texts one language. IModExt.Duplicate, whose file is its own, keeps them here: a text in the strings files by
/// its ID, one stored in the plugin by a character in front of it.
/// </summary>
internal sealed class TextLanguageMarks
{
    // Of the private use area, which UTF-8 holds
    private const char First = '\uE000';

    private readonly ConcurrentDictionary<(StringsSource Source, uint Id), Language> _byId = new();

    /// <summary>Whether the texts stored in the plugin are written and read with a mark</summary>
    public bool InPlugin { get; init; }

    public string Put(string text, Language language) => InPlugin ? (char)(First + (int)language) + text : text;

    public string? Take(string? text, ref Language language)
    {
        if (!InPlugin || string.IsNullOrEmpty(text) || text[0] < First || !Enum.IsDefined((Language)(text[0] - First))) return text;
        language = (Language)(text[0] - First);
        return text[1..];
    }

    public void Note(StringsSource source, uint id, Language language) => _byId[(source, id)] = language;

    public Language Get(StringsSource source, uint id, Language ifNone) => _byId.TryGetValue((source, id), out var language) ? language : ifNone;
}

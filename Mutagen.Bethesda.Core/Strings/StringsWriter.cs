using System.Collections.Concurrent;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;
using System.IO.Abstractions;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Strings.DI;

namespace Mutagen.Bethesda.Strings;

/// <summary>
/// Class for compiling strings of various languages, and exporting them to a .strings file.<br/>
/// When the save of a mod that uses it fails, its texts are taken back. Disposing it then writes those of earlier saves that ended
/// well, and nothing when there was none: the strings files on disk still belong to the plugin on disk.
/// </summary>
public sealed class StringsWriter : IDisposable
{
    public DirectoryPath WriteDir { get; }
    private readonly GameRelease _release;
    public ModKey ModKey { get; }
    public IMutagenEncodingProvider EncodingProvider { get; }
    public IFileSystem FileSystem { get; }
    public StringsLanguageFormat LanguageFormat { get; }
    private readonly List<ValueTuple<Language, string, uint>[]> _strings = new();
    private readonly List<ValueTuple<Language, string, uint>[]> _ilStrings = new();
    private readonly List<ValueTuple<Language, string, uint>[]> _dlStrings = new();
    private uint _index = 0;

    // IDs that stay in the plugin, of texts no strings file had (RegisterOrKeep). No new text gets one of them
    private readonly HashSet<uint> _kept = new();
    // Those met after a new text had been given the number. Which text is met first isn't known, as records are written in parallel
    private readonly HashSet<uint> _keptTooLate = new();
    private readonly object _idLock = new();

    /// <summary>
    /// Whether a text that no strings file had keeps its ID (<see cref="RegisterOrKeep"/>). Off for IModExt.Duplicate, whose plugin gets
    /// another name: no strings file of that name has the ID
    /// </summary>
    internal bool KeepsStringsKeys { get; init; } = true;

    /// <summary>Whether it stands for files. Off for UnencodableTexts.List, which writes none</summary>
    internal bool WritesFiles { get; init; } = true;

    // The languages this game has a strings file name for
    private readonly ConcurrentDictionary<Language, byte> _namedLanguages = new();
    private bool _saved;
    private bool _saveFailed;

    public StringsWriter(
        GameRelease release,
        ModKey modKey, 
        DirectoryPath writeDirectory,
        IMutagenEncodingProvider encodingProvider,
        IFileSystem? fileSystem = null)
    {
        _release = release;
        ModKey = modKey;
        EncodingProvider = encodingProvider;
        FileSystem = fileSystem.GetOrDefault();
        LanguageFormat = GameConstants.Get(release).StringsLanguageFormat ?? throw new ArgumentException($"Tried to get language format for an unsupported game: {release}", nameof(release));
        WriteDir = writeDirectory;
    }

    /// <summary>
    /// The writer for another plugin's strings files, made as this one was; this one when they are its own
    /// </summary>
    internal StringsWriter ForMod(ModKey modKey) => modKey == ModKey
        ? this
        : new StringsWriter(_release, modKey, WriteDir, EncodingProvider, FileSystem);

    public uint Register(ITranslatedStringGetter str, StringsSource source)
    {
        // ToDo
        // Add Count member to TranslatedString, or something similar to short circuit array creation if unnecessary
        return Register(source, str);
    }

    public uint Register(string str, Language language, StringsSource source)
    {
        return Register(source, new KeyValuePair<Language, string>(language, str));
    }

    public uint Register(StringsSource source, params KeyValuePair<Language, string>[] strs)
    {
        return Register(source, (IEnumerable<KeyValuePair<Language, string>>)strs);
    }

    public uint Register(StringsSource source, IEnumerable<KeyValuePair<Language, string>> strs)
    {
        if (!strs.Any()) return 0;
        foreach (var str in strs) CheckFileName(str.Key);
        List<ValueTuple<Language, string, uint>[]> strsList = source switch
        {
            StringsSource.Normal => _strings,
            StringsSource.IL => _ilStrings,
            StringsSource.DL => _dlStrings,
            _ => throw new NotImplementedException(),
        };
        try
        {
            var nextIndex = NextIndex();
            lock (strsList)
            {
                strsList.Add(strs.Select(x => new ValueTuple<Language, string, uint>(x.Key, x.Value, nextIndex)).ToArray());
                return nextIndex;
            }
        }
        catch (OverflowException)
        {
            throw new OverflowException("Too many translated strings for current system to handle.");
        }
    }

    // Asked for here, as disposing writes the files, when the plugin is on disk already
    private void CheckFileName(Language language)
    {
        if (!WritesFiles || _namedLanguages.ContainsKey(language)) return;
        if (!StringsUtility.TryGetLanguageString(LanguageFormat, language, out _))
        {
            throw new NotSupportedException(
                $"{_release} has no strings file for {language}, so a localized plugin can't hold a text in it. Take the text out, " +
                $"or write the plugin without the Localized flag, in that language ({nameof(BinaryWriteParameters.TargetLanguageOverride)}).");
        }
        _namedLanguages.TryAdd(language, 0);
    }

    private uint NextIndex()
    {
        lock (_idLock)
        {
            do
            {
                _index = checked(_index + 1);
            } while (_kept.Contains(_index));
            return _index;
        }
    }

    /// <summary>
    /// <see cref="Register(ITranslatedStringGetter, StringsSource)"/> for the write of a plugin. A text that no strings file had, read from
    /// the plugin these files are for, keeps the ID it has there: with 0 its name would be gone for good, also when the plugin is put back
    /// beside its strings files (0A4E4B:blueprintships-sfta06.esm; any localized plugin read without them). In another plugin the ID means
    /// nothing, and the text is written as none (0).
    /// </summary>
    /// <param name="found">Whether the text has a string in any language</param>
    internal uint RegisterOrKeep(ITranslatedStringGetter str, StringsSource source, out bool found)
    {
        var id = Register(str, source);
        found = id != 0;
        if (found
            || !KeepsStringsKeys
            || str is not TranslatedString { StringsKey: > 0 and { } key } text
            || text.StringsKeyPlugin != ModKey)
        {
            return id;
        }
        lock (_idLock)
        {
            // Two fields with one such ID had it together in the plugin read, too
            if (_kept.Contains(key)) return key;
            if (key > _index)
            {
                _kept.Add(key);
                return key;
            }
            _keptTooLate.Add(key);
            return 0;
        }
    }

    /// <summary>What the writer holds, to go back to</summary>
    internal readonly record struct Mark(uint Index, int Strings, int IlStrings, int DlStrings);

    internal Mark BeginSave() => new(_index, _strings.Count, _ilStrings.Count, _dlStrings.Count);

    /// <summary>
    /// After a save's records are written: whether an ID to keep was met too late, its number given to a new text. The writer then goes back
    /// to where the save began, and the IDs are kept free when the records are written again
    /// </summary>
    internal bool NeedsAnotherPass(Mark mark)
    {
        // A number the caller had given out before the save stays his: such a text is written as none
        _keptTooLate.RemoveWhere(k => k <= mark.Index);
        if (_keptTooLate.Count == 0) return false;
        _kept.UnionWith(_keptTooLate);
        _keptTooLate.Clear();
        GoBackTo(mark);
        return true;
    }

    /// <summary>The save ended well: disposing writes the files, also after another save that failed</summary>
    internal void SaveDone()
    {
        _saved = true;
        _saveFailed = false;
    }

    /// <summary>
    /// The save failed: what it registered is taken back, and disposing writes no file. After one that ended well it does: a plugin
    /// written to a stream has no strings files until then
    /// </summary>
    internal void SaveFailed(Mark mark)
    {
        _keptTooLate.Clear();
        GoBackTo(mark);
        _saveFailed = !_saved;
    }

    private void GoBackTo(Mark mark)
    {
        _index = mark.Index;
        _strings.RemoveRange(mark.Strings, _strings.Count - mark.Strings);
        _ilStrings.RemoveRange(mark.IlStrings, _ilStrings.Count - mark.IlStrings);
        _dlStrings.RemoveRange(mark.DlStrings, _dlStrings.Count - mark.DlStrings);
    }

    public void Dispose()
    {
        if (_saveFailed) return;
        var languages = 
            _strings
                .Concat(_ilStrings)
                .Concat(_dlStrings)
                .SelectMany(x => x)
                .Select(x => x.Item1)
                .ToHashSet();
        WriteStrings(_strings, StringsSource.Normal, languages);
        WriteStrings(_ilStrings, StringsSource.IL, languages);
        WriteStrings(_dlStrings, StringsSource.DL, languages);
    }

    private void WriteStrings(List<ValueTuple<Language, string, uint>[]> strs, StringsSource source, IReadOnlyCollection<Language> requiredLanguages)
    {
        FileSystem.Directory.CreateDirectory(WriteDir);

        var subLists = new Dictionary<Language, List<(string String, uint Index)>>();
        foreach (var req in requiredLanguages)
        {
            subLists.GetOrAdd(req);
        }
        foreach (var item in strs)
        {
            foreach (var lang in item)
            {
                var list = subLists[lang.Item1];
                list.Add((lang.Item2, lang.Item3));
            }
        }

        foreach (var language in subLists)
        {
            // The game finds a text by halving the list of IDs again and again, so they have to stand in rising order. They are given
            // out in that order, but the records are written in parallel, and a text with a higher one can come in first: each of ten
            // saves of DLCRobot.esm lost 3 to 120 of its 680 descriptions that way ("LOOKUP FAILED!")
            var texts = language.Value.OrderBy(x => x.Index).ToArray();
            var encoding = EncodingProvider.GetEncoding(_release, language.Key);
            using var writer = new MutagenWriter(
                FileSystem.FileStream.New(
                    Path.Combine(WriteDir.Path, StringsUtility.GetFileName(LanguageFormat, ModKey, language.Key, source)), 
                    FileMode.Create, FileAccess.Write),
                meta: null!);
            // Write count
            writer.Write(texts.Length);
            // Write filler for length later
            writer.WriteZeros(4);
            // Write Directory
            int size = 0;
            foreach (var item in texts)
            {
                writer.Write(item.Index);
                var strLen = encoding.GetByteCount(item.String);
                switch (source)
                {
                    case StringsSource.Normal:
                        writer.Write(size);
                        size += strLen + 1;
                        break;
                    case StringsSource.IL:
                    case StringsSource.DL:
                        writer.Write(size);
                        size += strLen + 5;
                        break;
                    default:
                        throw new NotImplementedException();
                }
            }
            // Go back and write content length;
            var pos = writer.Position;
            writer.Position = 4;
            writer.Write(size);
            writer.Position = pos;
            // Write strings
            foreach (var item in texts)
            {
                switch (source)
                {
                    case StringsSource.Normal:
                        writer.Write(item.String, StringBinaryType.NullTerminate, encoding);
                        break;
                    case StringsSource.IL:
                    case StringsSource.DL:
                        writer.Write(encoding.GetByteCount(item.String) + 1);
                        writer.Write(item.String, StringBinaryType.NullTerminate, encoding);
                        break;
                    default:
                        throw new NotImplementedException();
                }
            }
        }
    }
}
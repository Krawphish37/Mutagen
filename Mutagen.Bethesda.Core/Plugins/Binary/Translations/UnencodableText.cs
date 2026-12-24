using System.Collections.Concurrent;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Strings.DI;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

/// <summary>
/// What a write does with a text that holds a character its encoding has no place for (M20): the plugin's own text, and
/// the texts it writes to strings files, each in its language's encoding (M85)
/// </summary>
public enum UnencodableTextOption
{
    /// <summary>Write it as the encoding does ('?', or a letter near it), and list it in the report if one is given</summary>
    List,
    /// <summary>Refuse the write (<see cref="UnencodableTextException"/>)</summary>
    Refuse,
}

/// <summary>A text that was not written as it is, and what the file holds instead (M20)</summary>
/// <param name="FormKey">The record it is in; null for the plugin's header</param>
/// <param name="RecordType">The record's type</param>
/// <param name="EditorID">The record's EditorID</param>
/// <param name="Text">The text</param>
/// <param name="Written">What the written bytes read as</param>
public sealed record UnencodableText(FormKey? FormKey, Type? RecordType, string? EditorID, string Text, string Written)
{
    /// <summary>
    /// Set where the text itself wasn't found: the record's string ID, for which no strings file that was read has a text. The
    /// plugin it was read from keeps the ID when it is written localized; anywhere else it is written as no text (ID 0, or an
    /// empty text), as another plugin's ID means nothing there. <see cref="Text"/> and <see cref="Written"/> are empty (M106). A
    /// copy of the record has it too; a text taken out in code hasn't
    /// </summary>
    public uint? MissingStringsKey { get; init; }

    /// <summary>
    /// Set where a localized mod is written to a stream without a StringsWriter: the plugin then holds each text in one language,
    /// <see cref="Written"/>, and <see cref="Text"/> is the text in this language, which is left out
    /// </summary>
    public Language? LeftOutLanguage { get; init; }

    /// <summary>
    /// Set where the text has no string in this language, and the strings files of the language get one of its others
    /// (<see cref="BinaryWriteParameters.StringsFilesForAllLanguages"/>), <see cref="Text"/>, that their encoding has no place for
    /// </summary>
    public Language? LackedLanguage { get; init; }

    public override string ToString()
    {
        if (MissingStringsKey is { } key) return $"{RecordType?.Name} {EditorID} {FormKey}: no text found for string ID {key:X}";
        var where = FormKey == null ? "the plugin's header" : $"{RecordType?.Name} {EditorID} {FormKey}";
        if (LackedLanguage is { } lacked) return $"{where}: \"{Text}\" as \"{Written}\" in the {lacked} strings file, as the text has none in {lacked}";
        return LeftOutLanguage is { } language
            ? $"{where}: \"{Text}\" ({language}) left out, written \"{Written}\""
            : $"{where}: \"{Text}\" as \"{Written}\"";
    }
}

/// <summary>Filled by a write: the texts that were not written as they are (M20). Safe for parallel writes.</summary>
public sealed class UnencodableTextReport
{
    private readonly ConcurrentQueue<UnencodableText> _texts = new();

    /// <summary>The texts, by their record's FormKey</summary>
    public IReadOnlyList<UnencodableText> Texts =>
        _texts.OrderBy(x => x.FormKey?.ModKey.FileName.String, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.FormKey?.ID)
            .ToArray();

    internal void Add(UnencodableText text) => _texts.Enqueue(text);
}

/// <summary>A write refused because its encoding can't hold one of the texts (M20)</summary>
public sealed class UnencodableTextException : Exception
{
    public UnencodableText Text { get; }

    public UnencodableTextException(UnencodableText text)
        : base(text.MissingStringsKey != null
            ? $"{text}. Read the plugin with its strings files, or give a report that lists such texts ({nameof(BinaryWriteParameters.UnencodableTextReport)})."
            : text.LeftOutLanguage != null
            ? $"{text}. A stream has no strings files: give a writer for them ({nameof(BinaryWriteParameters.StringsWriter)}), or a report that lists " +
              $"such texts ({nameof(BinaryWriteParameters.UnencodableTextReport)})."
            : text.LackedLanguage != null
            ? $"The strings files of a language have no place for a character of {text}. Give the text a string in that language, or give a " +
              $"report that lists such texts ({nameof(BinaryWriteParameters.UnencodableTextReport)})."
            : $"The encoding of this write has no place for a character of {text}. Name an encoding " +
               $"({nameof(BinaryWriteParameters.Encodings)}) or, for a text that has a language (a translated name, from Skyrim on), " +
               $"the plugin's language ({nameof(BinaryWriteParameters.TargetLanguageOverride)}). " +
               $"To write it all the same, give a report that lists such texts ({nameof(BinaryWriteParameters.UnencodableTextReport)}).")
    {
        Text = text;
    }
}

/// <summary>Texts a write would not write as they are (M20)</summary>
public static class UnencodableTexts
{
    /// <summary>
    /// The texts of a mod that a write with these parameters would not write as they are. It runs the write to nowhere (a
    /// whole write's time), so the answer is the write's own.
    /// </summary>
    public static IReadOnlyList<UnencodableText> List(IModGetter mod, BinaryWriteParameters? param = null)
    {
        var report = new UnencodableTextReport();
        param ??= BinaryWriteParameters.Default;
        mod.WriteToBinary(Stream.Null, param with
        {
            UnencodableTextReport = report,
            UnencodableText = UnencodableTextOption.List,
            StringsWriter = null,
            // A localized mod's texts go to strings files, each language in its own encoding. This writer is never disposed, so
            // it writes none
            ListingStringsWriter = mod.UsingLocalization
                ? new StringsWriter(mod.GameRelease, mod.ModKey, "Strings", param.StringsWriter?.EncodingProvider ?? MutagenEncoding.Default) { WritesFiles = false }
                : null,
        });
        return report.Texts;
    }
}

/// <summary>What a mod's write does about texts its encoding can't hold (M20). Shared by the writers of a parallel write.</summary>
internal sealed class TextWriteContext
{
    /// <summary>The record being written on this thread</summary>
    [ThreadStatic] internal static IMajorRecordGetter? Record;

    private readonly bool _refuse;
    private readonly bool _refuseMissing;
    private readonly UnencodableTextReport? _report;
    private readonly ConcurrentDictionary<Language, byte>? _languages;

    public TextWriteContext(BinaryWriteParameters param)
    {
        _report = param.UnencodableTextReport;
        // Never lost without a word: with no report to list it in, the write is refused, unless the caller said List
        _refuse = param.UnencodableText is { } option ? option == UnencodableTextOption.Refuse : _report == null;
        // A text that was never found was lost before the write: it goes on, as in official, unless the caller said Refuse
        _refuseMissing = param.UnencodableText == UnencodableTextOption.Refuse;
        _languages = param.TextLanguages;
        LanguageMarks = param.TextLanguageMarks;
    }

    /// <summary>Where the language of each text is kept for the read of the file (IModExt.Duplicate)</summary>
    public TextLanguageMarks? LanguageMarks { get; }

    /// <summary>The language of a text that is written, for a caller that asked for them (IModExt.Duplicate)</summary>
    public void Note(Language language) => _languages?.TryAdd(language, 0);

    /// <summary>
    /// Whether a save of the duplicate can hold a text too, where the file written is IModExt.Duplicate's own (true for any other file).
    /// That one is in UTF-8 and holds every letter, but a Russian text taken for the English one would have the duplicate's save refused
    /// </summary>
    public bool DuplicateCanHold(GameRelease release, Language language, string text)
    {
        if (_languages == null) return true;
        return CanHold(MutagenEncoding.Default.GetEncoding(release, language), text);
    }

    /// <summary>
    /// A text that isn't there in the language written: listed when it has one in another language only, or when the record has a
    /// string ID, and so should have had one (M106)
    /// </summary>
    /// <param name="written">The text written for it: the one in another language where the encoding holds it, else none</param>
    public void CheckMissing(ITranslatedStringGetter item, string written = "")
    {
        if (!_refuseMissing && _report == null) return;
        var other = written.Length > 0 ? written : item.Select(x => x.Value).FirstOrDefault(x => x.Length > 0);
        uint? key = null;
        if (other == null)
        {
            if (item.Any() || item is not IOptionalStringsKeyGetter { StringsKey: > 0 and { } id }) return;
            key = id;
        }
        var lost = new UnencodableText(Record?.FormKey, Record?.Registration.GetterType, Record?.EditorID, other ?? string.Empty, written)
        {
            MissingStringsKey = key
        };
        if (_refuseMissing) throw new UnencodableTextException(lost);
        _report?.Add(lost);
    }

    /// <summary>Whether a localized mod is written without strings files, so that each text is written in one language only</summary>
    public bool LeavesLanguagesOut { get; set; }

    /// <summary>
    /// The other languages of a text of which one is written, <paramref name="written"/>. As in official the write goes on, unless the
    /// caller said Refuse: Bethesda's own plugins all have several
    /// </summary>
    public void CheckLeftOut(ITranslatedStringGetter item, string written)
    {
        if (!LeavesLanguagesOut || (!_refuseMissing && _report == null)) return;
        foreach (var (language, text) in item)
        {
            if (text.Length == 0 || text == written) continue;
            var lost = new UnencodableText(Record?.FormKey, Record?.Registration.GetterType, Record?.EditorID, text, written)
            {
                LeftOutLanguage = language
            };
            if (_refuseMissing) throw new UnencodableTextException(lost);
            _report?.Add(lost);
        }
    }

    public static bool CanHold(IMutagenEncoding encoding, string text)
    {
        // Every encoding used has ASCII as it is
        if (text.AsSpan().IndexOfAnyExceptInRange('\0', '\x7f') < 0) return true;
        var bytes = new byte[encoding.GetByteCount(text)];
        encoding.GetBytes(text, bytes);
        return encoding.GetString(bytes) == text;
    }

    /// <summary>A text that goes to the strings files: each language is written in its own encoding (M85)</summary>
    public void CheckAll(ITranslatedStringGetter item, StringsWriter strings, GameRelease release)
    {
        if (!_refuse && _report == null) return;
        foreach (var (language, text) in strings.StringsOf(item))
        {
            if (text.AsSpan().IndexOfAnyExceptInRange('\0', '\x7f') < 0) continue;
            var encoding = strings.EncodingProvider.GetEncoding(release, language);
            var bytes = new byte[encoding.GetByteCount(text)];
            encoding.GetBytes(text, bytes);
            Check(text, bytes, encoding, lacked: strings.AllLanguages && !item.TryLookup(language, out _) ? language : null);
        }
    }

    public void Check(ReadOnlySpan<char> text, ReadOnlySpan<byte> written, IMutagenEncoding encoding, Language? lacked = null)
    {
        // Every encoding used has ASCII as it is
        if (!_refuse && _report == null) return;
        if (text.IndexOfAnyExceptInRange('\0', '\x7f') < 0) return;
        var back = encoding.GetString(written);
        if (text.SequenceEqual(back)) return;
        var lost = new UnencodableText(Record?.FormKey, Record?.Registration.GetterType, Record?.EditorID, text.ToString(), back)
        {
            LackedLanguage = lacked
        };
        if (_refuse) throw new UnencodableTextException(lost);
        _report?.Add(lost);
    }
}

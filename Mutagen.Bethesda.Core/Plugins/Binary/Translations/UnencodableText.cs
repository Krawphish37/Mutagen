using System.Collections.Concurrent;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Strings;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

/// <summary>What a write does with a text that holds a character its encoding has no place for (M20)</summary>
public enum UnencodableTextOption
{
    /// <summary>Write it as the encoding does ('?', or a letter near it), and list it in the report</summary>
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
    public override string ToString() =>
        $"{(FormKey == null ? "the plugin's header" : $"{RecordType?.Name} {EditorID} {FormKey}")}: \"{Text}\" as \"{Written}\"";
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
        : base($"The encoding of this write has no place for a character of {text}. Name the plugin's language " +
               $"({nameof(BinaryWriteParameters.TargetLanguageOverride)}) or an encoding ({nameof(BinaryWriteParameters.Encodings)}), or give an " +
               $"{nameof(UnencodableTextReport)} to have such texts written all the same and listed.")
    {
        Text = text;
    }
}

/// <summary>What a mod's write does about texts its encoding can't hold (M20). Shared by the writers of a parallel write.</summary>
internal sealed class TextWriteContext
{
    /// <summary>The record being written on this thread</summary>
    [ThreadStatic] internal static IMajorRecordGetter? Record;

    private readonly bool _refuse;
    private readonly UnencodableTextReport? _report;

    public TextWriteContext(BinaryWriteParameters param)
    {
        _report = param.UnencodableTextReport;
        // Never lost in silence: with nothing to list it in, the write is refused
        _refuse = param.UnencodableText is { } option ? option == UnencodableTextOption.Refuse : _report == null;
    }

    public void Check(ReadOnlySpan<char> text, ReadOnlySpan<byte> written, IMutagenEncoding encoding)
    {
        // Every encoding used has ASCII as it is
        if (text.IndexOfAnyExceptInRange('\0', '\x7f') < 0) return;
        var back = encoding.GetString(written);
        if (text.SequenceEqual(back)) return;
        var lost = new UnencodableText(Record?.FormKey, Record?.Registration.GetterType, Record?.EditorID, text.ToString(), back);
        if (_refuse) throw new UnencodableTextException(lost);
        _report?.Add(lost);
    }
}

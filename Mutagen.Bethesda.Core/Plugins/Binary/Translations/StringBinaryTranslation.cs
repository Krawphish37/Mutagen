using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Mutagen.Bethesda.Strings;
using Noggog;
using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Meta;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

public sealed class StringBinaryTranslation
{
    public static readonly StringBinaryTranslation Instance = new();

    public bool Parse<TReader>(
        TReader reader,
        out string item)
        where TReader : IMutagenReadStream
    {
        return Parse(
            reader: reader,
            parseWhole: true,
            item: out item,
            binaryType: StringBinaryType.NullTerminate);
    }

    public bool Parse<TReader>(
        TReader reader,
        bool parseWhole,
        out string item,
        StringBinaryType binaryType)
        where TReader : IMutagenReadStream
    {
        item = Parse(reader, parseWhole: parseWhole, stringBinaryType: binaryType, encoding: reader.MetaData.Encodings.NonTranslated);
        return true;
    }

    public string Parse<TReader>(
        TReader reader,
        StringBinaryType stringBinaryType,
        bool parseWhole)
        where TReader : IMutagenReadStream
    {
        return Parse(reader, reader.MetaData.Encodings.NonTranslated, stringBinaryType, parseWhole: parseWhole);
    }

    public string Parse<TReader>(
        TReader reader,
        IMutagenEncoding encoding,
        StringBinaryType stringBinaryType,
        bool parseWhole)
        where TReader : IMutagenReadStream
    {
        switch (stringBinaryType)
        {
            case StringBinaryType.Plain:
                if (parseWhole)
                {
                    return BinaryStringUtility.ToZString(reader.ReadMemory(checked((int)reader.Remaining)), encoding);
                }
                else
                {
                    return BinaryStringUtility.ParseUnknownLengthString(reader, encoding);
                }
            case StringBinaryType.NullTerminate:
                if (parseWhole)
                {
                    return BinaryStringUtility.ProcessWholeToZString(reader.ReadMemory(checked((int)reader.Remaining)), encoding);
                }
                else
                {
                    return BinaryStringUtility.ParseUnknownLengthString(reader, encoding);
                }
            case StringBinaryType.NullTerminateIfNotEmpty:
                if (reader.Complete)
                {
                    return string.Empty;
                }
                if (parseWhole)
                {
                    return BinaryStringUtility.ProcessWholeToZString(reader.ReadMemory(checked((int)reader.Remaining)), encoding);
                }
                else
                {
                    return BinaryStringUtility.ParseUnknownLengthString(reader, encoding);
                }
            case StringBinaryType.PrependLength:
            {
                var len = reader.ReadUInt32();
                return BinaryStringUtility.ToZString(reader.ReadMemory(checked((int)len)), encoding);
            }
            case StringBinaryType.PrependLengthWithNullIfContent:
            {
                var len = reader.ReadUInt32();
                return BinaryStringUtility.ProcessWholeToZString(reader.ReadMemory(checked((int)len)), encoding);
            }
            case StringBinaryType.PrependLengthUShort:
            {
                var len = reader.ReadUInt16();
                return BinaryStringUtility.ToZString(reader.ReadMemory(len), encoding);
            }
            case StringBinaryType.PrependLengthUInt8:
            {
                var len = reader.ReadUInt8();
                return BinaryStringUtility.ToZString(reader.ReadMemory(len), encoding);
            }
            default:
                throw new NotImplementedException();
        }
    }

    public TranslatedString Parse<TReader>(
        TReader reader,
        StringsSource source,
        StringBinaryType stringBinaryType,
        bool eager,
        bool parseWhole)
        where TReader : IMutagenReadStream
    {
        if (reader.MetaData.StringsLookup != null)
        {
            if (reader.Remaining != 4)
            {
                throw new ArgumentException($"String in Strings File format had unexpected length: {reader.Remaining} != 4");
            }
            uint key = reader.ReadUInt32();
            if (key == 0) return new TranslatedString(reader.MetaData.TranslatedTargetLanguage, directString: null);
            if (eager)
            {
                // Default lookup is eager
                var language = reader.MetaData.TranslatedTargetLanguage;
                return reader.MetaData.StringsLookup.CreateString(source, key, reader.MetaData.TextLanguageMarks?.Get(source, key, language) ?? language);
            }
            else
            {
                // This is lazy, as it's missing the followup Resolve call
                return new TranslatedString(reader.MetaData.TranslatedTargetLanguage)
                {
                    StringsLookup = reader.MetaData.StringsLookup,
                    _stringsKey = key,
                    StringsSource = source,
                };
            }
        }
        else
        {
            // In the language it was read in, so a write can use that language's encoding (M20)
            return Marked(reader.MetaData, Parse(reader,
                reader.MetaData.Encodings.NonLocalized,
                stringBinaryType: stringBinaryType,
                parseWhole: parseWhole));
        }
    }

    public bool Parse(
        MutagenFrame reader,
        StringsSource source,
        StringBinaryType binaryType,
        out TranslatedString item,
        bool eager,
        bool parseWhole)
    {
        item = Parse(reader, source, binaryType, eager: eager, parseWhole: parseWhole);
        return true;
    }

    public TranslatedString Parse(
        ReadOnlyMemorySlice<byte> data,
        StringsSource source,
        ParsingMeta parsingBundle,
        bool eager)
    {
        if (parsingBundle.StringsLookup != null)
        {
            if (data.Length != 4)
            {
                throw new ArgumentException($"String in Strings File format had unexpected length: {data.Length} != 4");
            }
            uint key = BinaryPrimitives.ReadUInt32LittleEndian(data);
            if (key == 0) return new TranslatedString(parsingBundle.TranslatedTargetLanguage, directString: null);
            if (eager)
            {
                // Default lookup is eager
                var language = parsingBundle.TranslatedTargetLanguage;
                return parsingBundle.StringsLookup.CreateString(source, key, parsingBundle.TextLanguageMarks?.Get(source, key, language) ?? language);
            }
            else
            {
                // This is lazy, as it's missing the followup Resolve call
                return new TranslatedString(parsingBundle.TranslatedTargetLanguage)
                {
                    StringsLookup = parsingBundle.StringsLookup,
                    _stringsKey = key,
                    StringsSource = source,
                };
            }
        }
        else
        {
            return Marked(parsingBundle,
                BinaryStringUtility.ProcessWholeToZString(data, parsingBundle.Encodings.NonLocalized));
        }
    }

    private static TranslatedString Marked(ParsingMeta meta, string? text)
    {
        var language = meta.TranslatedTargetLanguage;
        if (meta.TextLanguageMarks is { } marks)
        {
            text = marks.Take(text, ref language);
        }
        return new TranslatedString(language, text);
    }

    public string Parse(
        ReadOnlyMemorySlice<byte> data,
        IMutagenEncoding encoding,
        bool parseWhole)
    {
        if (parseWhole)
        {
            return BinaryStringUtility.ProcessWholeToZString(data, encoding);
        }
        else
        {
            return BinaryStringUtility.ParseUnknownLengthString(data, encoding);
        }
    }

    public void Write(
        MutagenWriter writer,
        string item)
    {
        BinaryStringUtility.Write(writer, item, binaryType: StringBinaryType.NullTerminate, encoding: writer.MetaData.Encodings.NonTranslated);
    }

    public void Write(
        MutagenWriter writer,
        ReadOnlySpan<char> item)
    {
        BinaryStringUtility.Write(writer, item, binaryType: StringBinaryType.NullTerminate, encoding: writer.MetaData.Encodings.NonTranslated);
    }

    public void WriteNullable(
        MutagenWriter writer,
        string? item)
    {
        if (item == null) return;
        writer.Write(item, binaryType: StringBinaryType.NullTerminate, writer.MetaData.Encodings.NonTranslated);
    }

    public void Write(
        MutagenWriter writer,
        string item,
        StringBinaryType binaryType)
    {
        writer.Write(item, binaryType, writer.MetaData.Encodings.NonTranslated);
    }

    public void Write(
        MutagenWriter writer,
        string item,
        RecordType header,
        StringBinaryType binaryType)
    {
        try
        {
            using (HeaderExport.Header(writer, header, ObjectType.Subrecord))
            {
                writer.Write(
                    item,
                    encoding: writer.MetaData.Encodings.NonTranslated,
                    binaryType: binaryType);
            }
        }
        catch (Exception ex)
        {
            SubrecordException.EnrichAndThrow(ex, header);
            throw;
        }
    }

    /// <summary>Writes a text in its own subrecord; when it is longer than a subrecord's length can say (64 KB), the
    /// overflow subrecord (XXXX) goes in front with the real length, as the game's files have it.</summary>
    public void Write(
        MutagenWriter writer,
        string item,
        RecordType header,
        StringBinaryType binaryType,
        RecordType overflowRecord)
    {
        try
        {
            using (HeaderExport.Subrecord(writer, header, overflowRecord, out var writerToUse))
            {
                writerToUse.Write(
                    item,
                    encoding: writer.MetaData.Encodings.NonTranslated,
                    binaryType: binaryType);
            }
        }
        catch (Exception ex)
        {
            SubrecordException.EnrichAndThrow(ex, header);
            throw;
        }
    }

    public void WriteNullable(
        MutagenWriter writer,
        string? item,
        RecordType header,
        StringBinaryType binaryType,
        RecordType overflowRecord)
    {
        if (item == null) return;
        Write(writer, item, header, binaryType, overflowRecord);
    }

    public void WriteNullable(
        MutagenWriter writer,
        string? item,
        RecordType header,
        StringBinaryType binaryType)
    {
        if (item == null) return;
        try
        {
            using (HeaderExport.Header(writer, header, ObjectType.Subrecord))
            {
                writer.Write(
                    item,
                    encoding: writer.MetaData.Encodings.NonTranslated,
                    binaryType: binaryType);
            }
        }
        catch (Exception ex)
        {
            SubrecordException.EnrichAndThrow(ex, header);
            throw;
        }
    }

    /// <summary>Writes a text in its own subrecord. Stored in the plugin it can be longer than a subrecord's length can say (64 KB): the
    /// overflow subrecord (XXXX) then goes in front with the real length, as xEdit writes it. In a strings file any length fits.</summary>
    public void Write(
        MutagenWriter writer,
        ITranslatedStringGetter item,
        RecordType header,
        StringBinaryType binaryType,
        StringsSource source)
    {
        Write(writer, item, header, binaryType, source, allowOverflow: true);
    }

    /// <param name="allowOverflow">Off for a text in a part of a record, such as a quest's log entry. The readers look for an overflow
    /// subrecord among the record's own subrecords only, so such a text would not be read back. It is refused instead.</param>
    internal void Write(
        MutagenWriter writer,
        ITranslatedStringGetter item,
        RecordType header,
        StringBinaryType binaryType,
        StringsSource source,
        bool allowOverflow)
    {
        try
        {
            var overflow = allowOverflow && writer.MetaData.StringsWriter == null ? RecordTypes.XXXX : default(RecordType?);
            using (HeaderExport.Subrecord(writer, header, overflow, out var writerToUse))
            {
                Write(
                    writerToUse,
                    item,
                    binaryType,
                    source);
            }
        }
        catch (Exception ex)
        {
            SubrecordException.EnrichAndThrow(ex, header);
            throw;
        }
    }

    public void Write(
        MutagenWriter writer,
        ITranslatedStringGetter item,
        StringBinaryType binaryType,
        StringsSource source)
    {
        if (writer.MetaData.ComparesContent)
        {
            // Only whether there is a text, in any language, or the ID of one that wasn't found: a blank text would get a
            // string ID of its own at each write
            var hasText = item.Any()
                ? item.Any(x => !string.IsNullOrEmpty(x.Value))
                : item is IOptionalStringsKeyGetter { StringsKey: > 0 };
            writer.Write(hasText);
            return;
        }
        writer.MetaData.TextWriting?.Note(item.TargetLanguage);
        if (writer.MetaData.StringsWriter == null)
        {
            string? str;
            var encoding = writer.MetaData.NonLocalizedEncoding(writer.MetaData.TargetLanguageOverride ?? item.TargetLanguage);
            // A text without the language asked for is written as it is: an empty one would lose it without a word
            if (writer.MetaData.TargetLanguageOverride is not { } language || !item.TryLookup(language, out str))
            {
                str = item.String;
            }
            if (str == null)
            {
                str = InAnotherLanguage(item, encoding, writer.MetaData) ?? string.Empty;
                writer.MetaData.TextWriting?.CheckMissing(item, str);
            }
            writer.MetaData.TextWriting?.CheckLeftOut(item, str);
            writer.Write(
                writer.MetaData.TextWriting?.LanguageMarks?.Put(str, item.TargetLanguage) ?? str,
                encoding: encoding,
                binaryType: binaryType);
        }
        else
        {
            writer.MetaData.TextWriting?.CheckAll(item, writer.MetaData.StringsWriter, writer.MetaData.Constants.Release);
            var id = writer.MetaData.StringsWriter.RegisterOrKeep(item, source, out var found);
            if (!found) writer.MetaData.TextWriting?.CheckMissing(item);
            writer.MetaData.TextWriting?.LanguageMarks?.Note(source, id, item.TargetLanguage);
            writer.Write(id);
        }
    }

    // For a text that has none in its own language: 000892:CWPointLookoutFO4.esm read as Spanish_Mexico, for which the plugin has no strings
    // file, is "Axe" in English. English first, then the others in their order. One that the encoding can't hold whole is no help: it would
    // refuse a write that goes on without it. A text that code took out of its own language is to be none
    private static string? InAnotherLanguage(ITranslatedStringGetter item, IMutagenEncoding encoding, WritingBundle bundle)
    {
        if (item is TranslatedString text && text.IsTakenOut(text.TargetLanguage)) return null;
        return item
            .OrderBy(x => x.Key)
            .Select(x => x.Value)
            .FirstOrDefault(x => x.Length > 0
                && TextWriteContext.CanHold(encoding, x)
                && (bundle.TextWriting?.DuplicateCanHold(bundle.Constants.Release, item.TargetLanguage, x) ?? true));
    }

    public void WriteNullable(
        MutagenWriter writer,
        ITranslatedStringGetter? item,
        RecordType header,
        StringBinaryType binaryType,
        StringsSource source)
    {
        if (item == null) return;
        Write(writer, item, header, binaryType, source, allowOverflow: true);
    }

    internal void WriteNullable(
        MutagenWriter writer,
        ITranslatedStringGetter? item,
        RecordType header,
        StringBinaryType binaryType,
        StringsSource source,
        bool allowOverflow)
    {
        if (item == null) return;
        Write(writer, item, header, binaryType, source, allowOverflow);
    }

    /// <summary>
    /// For a text whose subrecord is always there (writeIfNull in the XML). One that is null is written as the games' files have an
    /// empty one: a closing zero alone, or the string ID 0 in a localized plugin
    /// </summary>
    internal void WriteOrBlank(
        MutagenWriter writer,
        ITranslatedStringGetter? item,
        RecordType header,
        StringBinaryType binaryType,
        StringsSource source,
        bool allowOverflow = true)
    {
        if (item != null)
        {
            Write(writer, item, header, binaryType, source, allowOverflow);
            return;
        }
        using (HeaderExport.Subrecord(writer, header))
        {
            if (writer.MetaData.StringsWriter == null)
            {
                writer.Write(string.Empty, binaryType, writer.MetaData.Encodings.NonTranslated);
            }
            else
            {
                writer.Write(0);
            }
        }
    }

    public void WriteNullable(
        MutagenWriter writer,
        ITranslatedStringGetter? item,
        StringBinaryType binaryType,
        StringsSource source)
    {
        if (item == null) return;
        Write(writer, item, binaryType, source);
    }

    public void WriteNullable(
        MutagenWriter writer,
        string? item,
        StringBinaryType binaryType)
    {
        if (item == null) return;
        writer.Write(
            item,
            encoding: writer.MetaData.Encodings.NonTranslated,
            binaryType: binaryType);
    }

    public void Write(MutagenWriter writer, string item, long length)
    {
        if (length != item.Length)
        {
            throw new ArgumentException($"Expected length was {item.Length}, but was passed {length}.");
        }
        writer.Write(item, binaryType: StringBinaryType.NullTerminate, encoding: writer.MetaData.Encodings.NonTranslated);
    }

    /// <summary>
    /// Parses a fixed-width, zero-padded string from the current position, advancing the reader
    /// by exactly <paramref name="byteLength"/> bytes.
    /// </summary>
    public string ParseNullPaddedFixedLength<TReader>(TReader reader, int byteLength)
        where TReader : IMutagenReadStream
    {
        var bytes = reader.ReadMemory(byteLength);
        return BinaryStringUtility.ProcessWholeToZString(bytes, reader.MetaData.Encodings.NonTranslated);
    }

    /// <summary>
    /// Writes a string into a fixed-width zero-padded slot of <paramref name="byteLength"/> bytes.
    /// </summary>
    public void WriteNullPaddedFixedLength(MutagenWriter writer, string? item, int byteLength)
    {
        BinaryStringUtility.WriteNullPaddedFixedLength(
            writer,
            (item ?? string.Empty).AsSpan(),
            byteLength,
            writer.MetaData.Encodings.NonTranslated);
    }

    public int ExtractManyUInt16PrependedStringsLength(int countLength, ReadOnlySpan<byte> data)
    {
        uint amount;
        switch (countLength)
        {
            case 1:
                amount = data[0];
                data = data.Slice(1);
                break;
            case 2:
                amount = BinaryPrimitives.ReadUInt16LittleEndian(data);
                data = data.Slice(2);
                break;
            case 4:
                amount = BinaryPrimitives.ReadUInt32LittleEndian(data);
                data = data.Slice(4);
                break;
            default:
                throw new ArgumentException();
        }

        int ret = 0;
        for (uint i = 0; i < amount; i++)
        {
            var len = ExtractUInt16PrependedStringsLength(data);
            ret += len;
            data = data.Slice(len);
        }

        return ret;
    }

    public int ExtractUInt16PrependedStringsLength(ReadOnlySpan<byte> data)
    {
        return 2 + BinaryPrimitives.ReadUInt16LittleEndian(data);
    }
}
using System.Data;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Noggog;
using static Mutagen.Bethesda.Plugins.Binary.Translations.PluginUtilityTranslation; 
using static Mutagen.Bethesda.Translations.Binary.UtilityTranslation;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

internal sealed class Array2dBinaryTranslation<T>
{
    public static readonly Array2dBinaryTranslation<T> Instance = new();

    /// <summary>
    /// The place of an array's item by its turn in the file, which has them row by row (X runs first) or column by column (Y runs first)
    /// </summary>
    private static P2Int Place(int turn, int width, int height, bool columnsFirst)
    {
        return columnsFirst ? new P2Int(turn / height, turn % height) : new P2Int(turn % width, turn / width);
    }

    public IArray2d<T> Parse<TReader>(
        TReader reader,
        P2Int size,
        BinarySubParseDelegate<TReader, T> transl,
        bool columnsFirst = false)
        where TReader : IMutagenReadStream
    {
        var ret = new Array2d<T>(size, default!);
        for (int i = 0; i < size.X * size.Y; i++)
        {
            var place = Place(i, size.X, size.Y, columnsFirst);
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(reader, $"{place.X},{place.Y}");
            if (!transl(reader, out var item))
            {
                throw new DataException("Expected to parse item");
            }
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);

            ret[place] = item;
        }

        return ret;
    }

    public IArray2d<T> Parse(
        MutagenFrame reader,
        P2Int size,
        BinaryMasterParseDelegate<T> transl,
        TypedParseParams translationParams = default,
        bool columnsFirst = false)
    {
        var ret = new Array2d<T>(size, default!);
        for (int i = 0; i < size.X * size.Y; i++)
        {
            var place = Place(i, size.X, size.Y, columnsFirst);
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(reader, $"{place.X},{place.Y}");
            if (!transl(reader, out var item, translationParams))
            {
                throw new DataException("Expected to parse item");
            }
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);

            ret[place] = item;
        }

        return ret;
    }

    public void Write(
        MutagenWriter writer,
        IReadOnlyArray2d<T>? items,
        RecordType recordType,
        BinarySubWriteDelegate<MutagenWriter, T> transl,
        bool columnsFirst = false)
    {
        if (items == null) return;
        try
        {
            using (HeaderExport.Subrecord(writer, recordType))
            {
                for (int i = 0; i < items.Width * items.Height; i++)
                {
                    transl(writer, items[Place(i, items.Width, items.Height, columnsFirst)]);
                }
            }
        }
        catch (Exception ex)
        {
            SubrecordException.EnrichAndThrow(ex, recordType);
            throw;
        }
    }

    public void Write(
        MutagenWriter writer,
        IReadOnlyArray2d<T>? items,
        RecordType recordType,
        BinaryMasterWriteDelegate<T> transl, 
        TypedWriteParams translationParams = default,
        bool columnsFirst = false)
    {
        if (items == null) return;
        try
        {
            using (HeaderExport.Subrecord(writer, recordType))
            {
                for (int i = 0; i < items.Width * items.Height; i++)
                {
                    transl(writer, items[Place(i, items.Width, items.Height, columnsFirst)], translationParams);
                }
            }
        }
        catch (Exception ex)
        {
            SubrecordException.EnrichAndThrow(ex, recordType);
            throw;
        }
    }

    public void Write(
        MutagenWriter writer,
        IReadOnlyArray2d<T> items,
        BinarySubWriteDelegate<MutagenWriter, T> transl,
        bool columnsFirst = false)
    {
        for (int i = 0; i < items.Width * items.Height; i++)
        {
            transl(writer, items[Place(i, items.Width, items.Height, columnsFirst)]);
        }
    }
}
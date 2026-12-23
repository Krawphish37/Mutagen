using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Noggog;

namespace Mutagen.Bethesda.Translations.Binary;

public sealed class EnumBinaryTranslation<TEnum, TReader, TWriter>
    where TEnum : struct, Enum, IConvertible
    where TReader : IBinaryReadStream
    where TWriter : IBinaryWriteStream
{
    public static readonly EnumBinaryTranslation<TEnum, TReader, TWriter> Instance = new();
    public static readonly UnderlyingType Underlying;
    public static readonly int EnumSize = Enums<TEnum>.Values.Count;
    public static readonly IReadOnlyList<TEnum> Values = Enums<TEnum>.Values;

    public enum UnderlyingType
    {
        UShort,
        Int,
        UInt,
        Long,
        ULong,
        Byte,
    }

    static EnumBinaryTranslation()
    {
        var underlying = Enum.GetUnderlyingType(typeof(TEnum));
        if (underlying == typeof(int))
        {
            Underlying = UnderlyingType.Int;
        }
        else if (underlying == typeof(uint))
        {
            Underlying = UnderlyingType.UInt;
        }
        else if (underlying == typeof(long))
        {
            Underlying = UnderlyingType.Long;
        }
        else if (underlying == typeof(ulong))
        {
            Underlying = UnderlyingType.ULong;
        }
        else if (underlying == typeof(byte))
        {
            Underlying = UnderlyingType.Byte;
        }
        else if (underlying == typeof(ushort))
        {
            Underlying = UnderlyingType.UShort;
        }
        else
        {
            throw new NotImplementedException();
        }
    }

    public bool Parse(
        TReader reader,
        int length,
        out TEnum item)
    {
        item = Parse(reader, length);
        return true;
    }

    public TEnum Parse(TReader reader, long length)
    {
        return ParseValue(reader, length);
    }

    public bool Parse(
        TReader reader,
        out TEnum? item)
    {
        item = ParseValue(reader, reader.Remaining);
        return true;
    }

    private TEnum ParseValue(IBinaryReadStream reader, long length)
    {
        long i = length switch
        {
            1 => reader.ReadUInt8(),
            2 => reader.ReadUInt16(),
            4 => reader.ReadInt32(),
            8 => reader.ReadInt64(),
            _ => throw WrongLength(length),
        };
        return Enums<TEnum>.Convert(NoneOfNarrow(i, length));
    }

    private static MalformedDataException WrongLength(long length) => new(
        $"A value of type {typeof(TEnum).FullName?.Split('.')[^1].Replace('+', '.')} is {length} bytes in the file; it has to be 1, 2, 4 or 8. The record is damaged.");

    private static readonly long[] Named = Enum.GetValuesAsUnderlyingType(typeof(TEnum)).Cast<object>()
        .Select(v => v is ulong u ? unchecked((long)u) : Convert.ToInt64(v)).ToArray();
    private static readonly bool NamesMinusOne = Enum.GetUnderlyingType(typeof(TEnum)) is var t
        && (t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(sbyte)) && Named.Contains(-1L);
    private static readonly bool Names255 = Named.Contains(0xFFL);
    private static readonly bool Names65535 = Named.Contains(0xFFFFL);

    /// <summary>
    /// A one- or two-byte value of all ones is -1 stored in fewer bytes: for an enum that names -1 ("none") and not 255
    /// (or 65535), it reads as -1, and is written back as all ones (Fallout 3 BPND actor value, RACE skill boosts)
    /// </summary>
    public static TEnum ConvertNarrow(long i, int length) => Enums<TEnum>.Convert(NoneOfNarrow(i, length));

    private static long NoneOfNarrow(long i, long length)
    {
        if (!NamesMinusOne) return i;
        if (length == 1 && i == 0xFF && !Names255) return -1;
        if (length == 2 && i == 0xFFFF && !Names65535) return -1;
        return i;
    }

    public TEnum ParseValue(TReader reader)
    {
        return ParseValue(reader, reader.Remaining);
    }

    public void Write(TWriter writer, TEnum item, long length)
    {
        WriteValue(writer, item, length);
    }

    public void Write(TWriter writer, int item, long length)
    {
        switch (length)
        {
            case 1:
                writer.Write((byte)item);
                break;
            case 2:
                writer.Write((ushort)item);
                break;
            case 4:
                writer.Write(item);
                break;
            case 8:
                writer.Write((long)item);
                break;
            default:
                throw new NotImplementedException();
        }
    }

    public void Write(
        TWriter writer,
        TEnum? item,
        long length)
    {
        if (!item.HasValue)
        {
            throw new NotImplementedException();
        }
        WriteValue(writer, item.Value, length);
    }

    public void WriteValue(TWriter writer, TEnum item, long length)
    {
        long i;
        switch (Underlying)
        {
            case UnderlyingType.Int:
                i = item.ToInt32(null);
                break;
            case UnderlyingType.UInt:
                i = item.ToUInt32(null);
                break;
            case UnderlyingType.Long:
                i = item.ToInt64(null);
                break;
            case UnderlyingType.ULong:
                i = (long)item.ToUInt64(null);
                break;
            case UnderlyingType.Byte:
                i = (byte)item.ToByte(null);
                break;
            case UnderlyingType.UShort:
                i = (ushort)item.ToUInt16(null);
                break;
            default:
                throw new NotImplementedException();
        }
        switch (length)
        {
            case 1:
                writer.Write((byte)i);
                break;
            case 2:
                writer.Write((ushort)i);
                break;
            case 4:
                writer.Write((uint)i);
                break;
            case 8:
                writer.Write((ulong)i);
                break;
            default:
                throw new NotImplementedException();
        }
    }

    internal TEnum ParseRecord(int? location, ReadOnlyMemorySlice<byte> data, BinaryOverlayFactoryPackage package, byte enumLength)
    {
        if (!location.HasValue) return default(TEnum);
        var slice = HeaderTranslation.ExtractSubrecordMemory(data, location.Value, package.MetaData.Constants);
        return Parse(location, slice, package, enumLength);
    }

    internal TEnum? ParseRecordNullable(int? location, ReadOnlyMemorySlice<byte> data, BinaryOverlayFactoryPackage package, byte enumLength)
    {
        if (!location.HasValue) return default(TEnum?);
        return ParseRecord(location, data, package, enumLength);
    }

    internal TEnum Parse(int? location, ReadOnlyMemorySlice<byte> data, BinaryOverlayFactoryPackage package, int enumLength)
    {
        if (!location.HasValue) return default(TEnum);
        long val;
        if (data.Length < enumLength)
        {
            enumLength = data.Length;
        }
        switch (enumLength)
        {
            case 1:
                val = data[0];
                break;
            case 2:
                val = BinaryPrimitives.ReadUInt16LittleEndian(data);
                break;
            case 4:
                val = BinaryPrimitives.ReadInt32LittleEndian(data);
                break;
            case 8:
                val = BinaryPrimitives.ReadInt64LittleEndian(data);
                break;
            default:
                throw WrongLength(enumLength);
        }
        return Enums<TEnum>.Convert(NoneOfNarrow(val, enumLength));
    }
}
using Noggog;

namespace Mutagen.Bethesda.Translations.Binary;

/// <summary>
/// Three signed bytes in the file, held as a P3Int16: there is no such type of signed bytes, and the ones that there are
/// are known to the programs that write records as text. The normals of the ground (LAND VNML) are such.
/// </summary>
public sealed class P3Int8BinaryTranslation<TReader, TWriter> : PrimitiveBinaryTranslation<P3Int16, TReader, TWriter>
    where TReader : IBinaryReadStream
    where TWriter : IBinaryWriteStream
{
    public static readonly P3Int8BinaryTranslation<TReader, TWriter> Instance = new();
    public override int ExpectedLength => 3;

    public override P3Int16 Parse(TReader reader)
    {
        return new P3Int16(
            reader.ReadInt8(),
            reader.ReadInt8(),
            reader.ReadInt8());
    }

    /// <exception cref="OverflowException">A number that one signed byte can't hold: cut to its low bits it would be another</exception>
    public override void Write(TWriter writer, P3Int16 item)
    {
        if (!Fits(item.X) || !Fits(item.Y) || !Fits(item.Z))
        {
            throw new OverflowException($"The numbers of {item} are stored in one signed byte each, which holds {sbyte.MinValue} to {sbyte.MaxValue}.");
        }
        writer.Write((sbyte)item.X);
        writer.Write((sbyte)item.Y);
        writer.Write((sbyte)item.Z);
    }

    private static bool Fits(short number) => number is >= sbyte.MinValue and <= sbyte.MaxValue;

    public P3Int16 Read(ReadOnlySpan<byte> span)
    {
        return new P3Int16(
            unchecked((sbyte)span[0]),
            unchecked((sbyte)span[1]),
            unchecked((sbyte)span[2]));
    }
}

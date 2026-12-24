using Noggog;

namespace Mutagen.Bethesda.Translations.Binary;

public sealed class P3Int8BinaryTranslation<TReader, TWriter> : PrimitiveBinaryTranslation<P3Int8, TReader, TWriter>
    where TReader : IBinaryReadStream
    where TWriter : IBinaryWriteStream
{
    public static readonly P3Int8BinaryTranslation<TReader, TWriter> Instance = new();
    public override int ExpectedLength => 3;

    public override P3Int8 Parse(TReader reader)
    {
        return new P3Int8(
            reader.ReadInt8(),
            reader.ReadInt8(),
            reader.ReadInt8());
    }

    public override void Write(TWriter writer, P3Int8 item)
    {
        writer.Write(item.X);
        writer.Write(item.Y);
        writer.Write(item.Z);
    }

    public P3Int8 Read(ReadOnlySpan<byte> span)
    {
        return new P3Int8(
            unchecked((sbyte)span[0]),
            unchecked((sbyte)span[1]),
            unchecked((sbyte)span[2]));
    }
}

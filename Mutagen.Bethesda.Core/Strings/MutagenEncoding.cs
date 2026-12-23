using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace Mutagen.Bethesda.Strings;

public interface IMutagenEncoding
{
    string GetString(ReadOnlySpan<byte> bytes);
    int GetByteCount(ReadOnlySpan<char> str);
    int GetBytes(ReadOnlySpan<char> chars, Span<byte> bytes);
}

public sealed class MutagenEncodingWrapper : IMutagenEncoding
{
    private readonly Encoding _encoding;

    public MutagenEncodingWrapper(Encoding encoding)
    {
        _encoding = encoding;
    }

    public string GetString(ReadOnlySpan<byte> bytes)
    {
        return _encoding.GetString(bytes);
    }

    public int GetByteCount(ReadOnlySpan<char> str)
    {
        return _encoding.GetByteCount(str);
    }

    public int GetBytes(ReadOnlySpan<char> chars, Span<byte> bytes)
    {
        return _encoding.GetBytes(chars, bytes);
    }
}

public sealed class MutagenEncodingFallbackWrapper : IMutagenEncoding
{
    private readonly IMutagenEncoding _primaryEncoding;
    private readonly IMutagenEncoding _secondaryEncoding;

    public MutagenEncodingFallbackWrapper(
        IMutagenEncoding primaryEncoding,
        IMutagenEncoding secondaryEncoding)
    {
        _primaryEncoding = primaryEncoding;
        _secondaryEncoding = secondaryEncoding;
    }

    public string GetString(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return _primaryEncoding.GetString(bytes);
        }
        catch (Exception)
        {
            return _secondaryEncoding.GetString(bytes);
        }
    }

    public int GetByteCount(ReadOnlySpan<char> str)
    {
        try
        {
            return _primaryEncoding.GetByteCount(str);
        }
        catch (Exception)
        {
            return _secondaryEncoding.GetByteCount(str);
        }
    }

    public int GetBytes(ReadOnlySpan<char> chars, Span<byte> bytes)
    {
        try
        {
            return _primaryEncoding.GetBytes(chars, bytes);
        }
        catch (Exception)
        {
            return _secondaryEncoding.GetBytes(chars, bytes);
        }
    }
}

/// <summary>
/// UTF-8, but each byte that isn't is a letter of another encoding. A fallback for the whole text would turn every letter of a
/// Chinese text into others for one byte that is wrong, such as at the end of a text that was cut
/// </summary>
internal sealed class Utf8WithLettersOfAnother : IMutagenEncoding
{
    private readonly IMutagenEncoding _other;

    public Utf8WithLettersOfAnother(IMutagenEncoding other)
    {
        _other = other;
    }

    public string GetString(ReadOnlySpan<byte> bytes)
    {
        if (Utf8.IsValid(bytes)) return Encoding.UTF8.GetString(bytes);
        var ret = new StringBuilder(bytes.Length);
        while (bytes.Length > 0)
        {
            var isUtf8 = Rune.DecodeFromUtf8(bytes, out var rune, out var used) == OperationStatus.Done;
            ret.Append(isUtf8 ? rune.ToString() : _other.GetString(bytes.Slice(0, used)));
            bytes = bytes.Slice(used);
        }
        return ret.ToString();
    }

    public int GetByteCount(ReadOnlySpan<char> str) => Encoding.UTF8.GetByteCount(str);

    public int GetBytes(ReadOnlySpan<char> chars, Span<byte> bytes) => Encoding.UTF8.GetBytes(chars, bytes);
}

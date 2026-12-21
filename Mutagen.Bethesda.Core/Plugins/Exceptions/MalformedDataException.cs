using Mutagen.Bethesda.Plugins.Meta;

namespace Mutagen.Bethesda.Plugins.Exceptions;

public class MalformedDataException : Exception
{
    public MalformedDataException()
        : base()
    {
    }

    public MalformedDataException(string? message)
        : base(message)
    {
    }

    public MalformedDataException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Judges an error thrown while a record was read. When a read ran out of data where the record ends (the reader
    /// stood with less than a subrecord header left, or had already been moved past the end by a count the record
    /// holds, so the record stops where more of it was needed), the record is damaged: it is
    /// refused with a MalformedDataException that says so, holding the first error. Any other error, an out-of-range
    /// one from inside the record included, is not damage the bytes show, and null is returned so it stays as it is.
    /// Called only where an error was already caught: nothing is checked on the normal path
    /// </summary>
    /// <param name="ex">The error caught</param>
    /// <param name="position">Where the reader stood in the record's data when the read failed (past the end if a
    /// count moved it there)</param>
    /// <param name="end">Where the record's data ends, in the same terms</param>
    /// <param name="subrecord">The subrecord whose reading led to the read</param>
    /// <param name="constants">The game's constants, for the subrecord header's length</param>
    public static MalformedDataException? RecordEnded(
        Exception ex,
        long position,
        long end,
        RecordType subrecord,
        GameConstants constants)
    {
        if (ex is not (ArgumentOutOfRangeException or IndexOutOfRangeException or EndOfStreamException)) return null;
        if (position < 0 || end - position >= constants.SubConstants.HeaderLength) return null;
        return new MalformedDataException(
            $"The record ends where more of it was needed: reading on from {subrecord} found {Math.Max(0, end - position)} byte(s) left. The record was cut short or written wrong",
            ex);
    }
}

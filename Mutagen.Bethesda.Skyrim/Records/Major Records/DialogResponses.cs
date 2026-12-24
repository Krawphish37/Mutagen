using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim.Internals;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

public partial class DialogResponses
{
    [Flags]
    public enum MajorFlag
    {
        ActorChanged = 0x0000_2000
    }

    [Flags]
    public enum Flag
    {
        Goodbye = 0x0001,
        Random = 0x0002,
        SayOnce = 0x0004,
        RandomEnd = 0x0020,
        InvisibleContinue = 0x0040,
        WalkAway = 0x0080,
        WalkAwayInvisibleInMenu = 0x0100,
        ForceSubtitle = 0x0200,
        CanMoveWhileGreeting = 0x0400,
        NoLipFile = 0x0800,
        RequiresPostProcessing = 0x1000,
        AudioOutputOverride = 0x2000,
        SpendsFavorPoints = 0x4000,
    }
}

/// <summary>
/// The older form of a line's flags: DATA, 8 bytes, on 924 lines of Skyrim.esm (form version 19 to 31), which hold no
/// ENAM; the 41,256 others of the installed plugins hold ENAM and no DATA. After 2 bytes without a proven meaning (0, 2,
/// 3, 5 or 7) stand the flags, the same bits as ENAM's (00016F8C: 0000 0100 00000000 is a goodbye), then the reset time
/// as a decimal in days (6, 15, 18, 30 and 60 minutes, or 0).
///
/// Both readers give it as Flags. Form version 31 has lines of both forms (160 and 91), so up to there the version can't
/// say which one a line is written in: the first 2 bytes do, DialogResponseFlags.Unknown, which only the older form has.
/// All later lines hold ENAM: one that is given an older line's flags is written with ENAM, without Unknown.
/// </summary>
internal static class OlderDialogFlags
{
    internal const int Length = 8;
    private const double HoursPerDay = 24;

    /// <summary>The last form version whose lines hold DATA</summary>
    internal static bool IsOlder(ushort formVersion) => formVersion <= 31;

    /// <summary>The first 2 bytes of the DATA that a line is written with, or null when it is written with ENAM</summary>
    internal static ushort? UnknownToWrite(IDialogResponsesGetter item) => IsOlder(item.FormVersion) ? item.Flags?.Unknown : null;

    internal static DialogResponseFlags Read(ReadOnlySpan<byte> data) => new()
    {
        Unknown = BinaryPrimitives.ReadUInt16LittleEndian(data),
        Flags = (DialogResponses.Flag)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2)),
        ResetHours = (float)(BinaryPrimitives.ReadSingleLittleEndian(data.Slice(4)) * HoursPerDay),
    };

    internal static void Write(MutagenWriter writer, IDialogResponseFlagsGetter flags, ushort unknown)
    {
        using (HeaderExport.Subrecord(writer, RecordTypes.DATA))
        {
            writer.Write(unknown);
            EnumBinaryTranslation<DialogResponses.Flag, MutagenFrame, MutagenWriter>.Instance.Write(writer, flags.Flags, length: 2);
            writer.Write((float)(flags.ResetHours / HoursPerDay));
        }
    }
}

partial class DialogResponsesBinaryCreateTranslation
{
    // No installed line holds a DATA of another length or in a later form version, or DATA and ENAM together: what isn't
    // read is kept as it is
    public static partial ParseResult FillBinaryOlderFlagsCustom(MutagenFrame frame, IDialogResponsesInternal item, PreviousParse lastParsed)
    {
        if ((item.Flags != null || !OlderDialogFlags.IsOlder(item.FormVersion)
                || frame.GetSubrecordHeader().ContentLength != OlderDialogFlags.Length)
            && MajorRecordUnknownSubrecords.KeepRepeat(item, frame))
        {
            return (int)DialogResponses_FieldIndex.Flags;
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Flags));
        var at = ValuePositionRecorder.Here(frame);
        var data = frame.ReadSubrecord();
        item.Flags = OlderDialogFlags.Read(data.Content);
        if (at >= 0)
        {
            at += data.HeaderLength;
            ValuePositionRecorder.At(nameof(DialogResponseFlags.Unknown), at, 2);
            ValuePositionRecorder.At(nameof(DialogResponseFlags.Flags), at + 2, 2);
            ValuePositionRecorder.At(nameof(DialogResponseFlags.ResetHours), at + 4, 4, converted: true);
            ValuePositionRecorder.End(frame);
        }
        return (int)DialogResponses_FieldIndex.Flags;
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IDialogResponsesInternal item, PreviousParse lastParsed)
    {
        if (item.Flags?.Unknown != null && MajorRecordUnknownSubrecords.KeepRepeat(item, frame)) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Flags));
        item.Flags = DialogResponseFlags.CreateFromBinary(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class DialogResponsesBinaryWriteTranslation
{
    public static partial void WriteBinaryOlderFlagsCustom(MutagenWriter writer, IDialogResponsesGetter item)
    {
        if (OlderDialogFlags.UnknownToWrite(item) is { } unknown) OlderDialogFlags.Write(writer, item.Flags!, unknown);
    }

    /// <summary>
    /// By Fallout 4's code a line's output model counts only while the flag 0x2000 says that there is one. The two stand together on
    /// all 1,967 installed lines with either. So the flag is written with a model that a program set; it is never taken off. A line
    /// with the older DATA has no ENAM and gets none
    /// </summary>
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IDialogResponsesGetter item)
    {
        var flags = item.Flags;
        if (OlderDialogFlags.UnknownToWrite(item) != null) return;
        if (!item.AudioOutputOverride.IsNull && flags?.Flags.HasFlag(DialogResponses.Flag.AudioOutputOverride) != true)
        {
            // On a copy, so that the property keeps what was read or set
            var written = flags?.DeepCopy() ?? new DialogResponseFlags();
            written.Flags |= DialogResponses.Flag.AudioOutputOverride;
            flags = written;
        }
        flags?.WriteToBinary(writer);
    }
}

partial class DialogResponsesBinaryOverlay
{
    private int? _flagsLocation;
    private int? _olderFlagsLocation;

    public partial ParseResult OlderFlagsCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        if (_flagsLocation == null && _olderFlagsLocation == null && OlderDialogFlags.IsOlder(FormVersion)
            && stream.GetSubrecordHeader().ContentLength == OlderDialogFlags.Length)
        {
            _olderFlagsLocation = stream.Position - offset;
        }
        else
        {
            KeepUnknownSubrecord(stream, offset);
        }
        return (int)DialogResponses_FieldIndex.Flags;
    }

    partial void FlagsCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (_olderFlagsLocation != null)
        {
            KeepUnknownSubrecord(stream, offset);
            return;
        }
        _flagsLocation = stream.Position - offset;
    }

    public partial IDialogResponseFlagsGetter? GetFlagsCustom()
    {
        if (_olderFlagsLocation is { } older)
        {
            return OlderDialogFlags.Read(HeaderTranslation.ExtractSubrecordMemory(_recordData, older, _package.MetaData.Constants));
        }
        return _flagsLocation is { } location
            ? DialogResponseFlagsBinaryOverlay.DialogResponseFlagsFactory(_recordData.Slice(location), _package)
            : null;
    }
}

partial class DialogResponseFlagsBinaryOverlay
{
    // ENAM has no such bytes
    public ushort? Unknown => null;
}

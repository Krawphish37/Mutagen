using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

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

partial class DialogResponsesBinaryCreateTranslation
{
    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IDialogResponsesInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Flags));
        item.Flags = DialogResponseFlags.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class DialogResponsesBinaryWriteTranslation
{
    /// <summary>
    /// By Fallout 4's code a line's output model counts only while the flag 0x2000 says that there is one. The two stand together on
    /// all 1,967 installed lines with either. So the flag is written with a model that a program set; it is never taken off. A line
    /// with the older DATA has no ENAM and gets none
    /// </summary>
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IDialogResponsesGetter item)
    {
        var flags = item.Flags;
        if (!item.AudioOutputOverride.IsNull && (flags != null || item.DATA == null)
            && flags?.Flags.HasFlag(DialogResponses.Flag.AudioOutputOverride) != true)
        {
            // On a copy, so that the property keeps what was read or set
            var written = flags?.DeepCopy() ?? new DialogResponseFlags();
            written.Flags |= DialogResponses.Flag.AudioOutputOverride;
            flags = written;
        }
        flags?.WriteToBinary(writer);
    }
}

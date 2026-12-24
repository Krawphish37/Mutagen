using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Fallout4;

partial class DialogResponses
{
    [Flags]
    public enum MajorFlag
    {
        InfoGroup = 0x0000_0040,
        ExcludeFromExport = 0x0000_0080,
        ActorChanged = 0x0000_2000
    }

    [Flags]
    public enum Flag
    {
        Random = 0x2,
        ForceAllChildrenPlayerActivateOnly = 0x8,
        RandomEnd = 0x20,
        ChildInfosDontInheritResetData = 0x100,
        ForceAllChildrenRandom = 0x200,
        DoNotDoAllBeforeRepeating = 0x800,
        /// <summary>On the 12,611 installed lines with an <see cref="IDialogResponsesGetter.AudioOutputOverride"/>, and on no other</summary>
        AudioOutputOverride = 0x2000,
    }

    public enum ChallengeType
    {
        None = 0,
        Easy = 1,
        Medium = 2,
        Hard = 3,
        AlwaysSucceeds = 4,
        EasyRepeatable = 5,
        MediumRepeatable = 6,
        HardRepeatable = 7,
    }

    /// <summary>
    /// Counted from 0: the installed lines hold 1 on 213,181, 0 on 26,268 (000B99:DLCRobot.esm) and 3 on 3,843, never 2 or 4
    /// </summary>
    public enum SubtitlePriorityLevel
    {
        Low = 0,
        Normal = 1,
        Force = 3,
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
    /// By the game's code a line's output model counts only while the flag 0x2000 says that there is one. The two stand together on
    /// all 12,611 installed lines with either. So the flag is written with a model that a program set; it is never taken off
    /// </summary>
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IDialogResponsesGetter item)
    {
        var flags = item.Flags;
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

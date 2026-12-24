using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Fallout3;

public partial class DialogResponses
{
    [Flags]
    public enum MajorFlag
    {
        /// <summary>
        /// On all 14,269 installed lines whose begin or end script has compiled code (0012D5:DeadMoney.esm), and on no other. By the
        /// games' code the scripts of a line without it never run, so a save sets it
        /// </summary>
        HasResultScript = 0x0000_2000,
    }

    public enum InfoType
    {
        Topic = 0,
        Conversation = 1,
        Combat = 2,
        Persuasion = 3,
        Detection = 4,
        Service = 5,
        Miscellaneous = 6,
        Radio = 7,
    }

    public enum NextSpeakerType
    {
        Target = 0,
        Self = 1,
        Either = 2,
    }

    [Flags]
    public enum InfoFlag
    {
        // Byte 0 (xEdit "Flags 1")
        Goodbye = 0x0001,
        Random = 0x0002,
        SayOnce = 0x0004,
        RunImmediately = 0x0008,
        InfoRefusal = 0x0010,
        RandomEnd = 0x0020,
        RunForRumors = 0x0040,
        SpeechChallenge = 0x0080,
        // Byte 1 (xEdit "Flags 2"); FO3 defines only the first two, the rest are FNV-only
        SayOnceADay = 0x0100,
        AlwaysDarken = 0x0200,
        LowIntelligence = 0x1000,
        HighIntelligence = 0x2000,
    }

    public enum EmotionType
    {
        Neutral = 0,
        Anger = 1,
        Disgust = 2,
        Fear = 3,
        Sad = 4,
        Happy = 5,
        Surprise = 6,
        Pained = 7,
    }

    public enum SpeechChallengeEnum
    {
        None = 0,
        VeryEasy = 1,
        Easy = 2,
        Average = 3,
        Hard = 4,
        VeryHard = 5,
    }
}

partial class DialogResponsesBinaryWriteTranslation
{
    private static bool HasCode(IScriptFieldsGetter? script) => script?.CompiledScript is { Length: > 0 };

    // The flag is set with a script that has compiled code, and never taken off: left on without one it does no harm
    internal static partial bool CustomBinaryWrite(MutagenWriter writer, IDialogResponsesGetter item)
    {
        if (item.MajorFlags.HasFlag(DialogResponses.MajorFlag.HasResultScript)
            || !HasCode(item.BeginScript) && !HasCode(item.EndScript)) return false;
        PluginUtilityTranslation.WriteMajorRecord(
            writer: writer,
            item: item,
            translationParams: default,
            type: RecordTypes.INFO,
            writeEmbedded: static (item, writer) =>
            {
                // The header's flags come first
                var flagsAt = writer.Position;
                Fallout3MajorRecordBinaryWriteTranslation.WriteEmbedded(item, writer);
                var end = writer.Position;
                writer.Position = flagsAt;
                writer.Write(item.MajorRecordFlagsRaw | (int)DialogResponses.MajorFlag.HasResultScript);
                writer.Position = end;
            },
            writeRecordTypes: WriteRecordTypes);
        return true;
    }
}

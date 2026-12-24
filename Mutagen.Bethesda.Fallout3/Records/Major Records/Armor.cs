using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Fallout3;

public partial class Armor
{
    [Flags]
    public enum MajorFlag
    {
        QuestItem = 0x0000_0400,
        HasPlatformSpecificTextures = 0x0008_0000,
    }
}

public partial class ArmorAnimationSound
{
    public enum SoundType : uint
    {
        Walk = 17,
        Sneak = 18,
        Run = 19,
        SneakArmor = 20,
        RunArmor = 21,
        WalkArmor = 22,
    }
}

partial class ArmorBinaryCreateTranslation
{
    public static partial void FillBinaryOverridesAnimationSoundsCustom(MutagenFrame frame, IArmorInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "OverridesAnimationSounds");
        var header = frame.ReadSubrecordHeader(RecordTypes.BNAM);
        item.OverridesAnimationSounds = BooleanBinaryTranslation<MutagenFrame>.Instance.Parse(
            reader: frame.SpawnWithLength(header.ContentLength),
            byteLength: 4);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class ArmorBinaryWriteTranslation
{
    public static partial void WriteBinaryOverridesAnimationSoundsCustom(MutagenWriter writer, IArmorGetter item)
    {
        // New Vegas reads the sounds only behind a switch that is on: all 5 installed armors with sounds have it. Never
        // turned off here
        BooleanBinaryTranslation<MutagenFrame>.Instance.WriteNullable(
            writer: writer,
            item: item.AnimationSounds.Count > 0 ? true : item.OverridesAnimationSounds,
            header: RecordTypes.BNAM,
            byteLength: 4);
    }
}

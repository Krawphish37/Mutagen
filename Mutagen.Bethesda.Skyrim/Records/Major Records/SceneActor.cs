using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Skyrim.Internals;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Skyrim;

public partial class SceneActor
{
    [Flags]
    public enum BehaviorFlag
    {
        DeathPause = 0x001,
        DeathEnd = 0x002,
        CombatPause = 0x004,
        CombatEnd = 0x008,
        DialoguePause = 0x010,
        DialogueEnd = 0x020,
        ObsComPause = 0x040,
        ObsComEnd = 0x080,
    }

    [Flags]
    public enum Flag
    {
        NoPlayerActivation = 0x01,
        Optional = 0x02,
    }
}

partial class SceneActorBinaryCreateTranslation
{
    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, ISceneActor item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Flags));
        var header = frame.ReadSubrecordHeader(RecordTypes.LNAM);
        item.Flags = EnumBinaryTranslation<SceneActor.Flag, MutagenFrame, MutagenWriter>.Instance.Parse(
            reader: frame,
            length: header.ContentLength);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial void FillBinaryBehaviorFlagsCustom(MutagenFrame frame, ISceneActor item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.BehaviorFlags));
        var header = frame.ReadSubrecordHeader(RecordTypes.DNAM);
        item.BehaviorFlags = EnumBinaryTranslation<SceneActor.BehaviorFlag, MutagenFrame, MutagenWriter>.Instance.Parse(
            reader: frame,
            length: header.ContentLength);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

/// <summary>
/// Fallout 4's code gives an actor's behavior flags to the next actor in line at each DNAM, so an actor without one shifts those of
/// all behind it. Of the 4,928 installed actors all 4,322 in records of form version 31 on have both LNAM and DNAM. The scenes
/// without are older than the subrecords, and lack them on every actor (WIDeadBody01SceneB, 038777:Skyrim.esm): they stay as they
/// are.
/// </summary>
partial class SceneActorBinaryWriteTranslation
{
    private const ushort FlagsSince = 31;
    private const ushort BehaviorFlagsSince = 23;

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, ISceneActorGetter item)
    {
        if (item.Flags == null && writer.MetaData.FormVersion < FlagsSince) return;
        EnumBinaryTranslation<SceneActor.Flag, MutagenFrame, MutagenWriter>.Instance.Write(
            writer,
            item.Flags ?? default,
            length: 4,
            header: RecordTypes.LNAM);
    }

    public static partial void WriteBinaryBehaviorFlagsCustom(MutagenWriter writer, ISceneActorGetter item)
    {
        if (item.BehaviorFlags == null && writer.MetaData.FormVersion < BehaviorFlagsSince) return;
        EnumBinaryTranslation<SceneActor.BehaviorFlag, MutagenFrame, MutagenWriter>.Instance.Write(
            writer,
            item.BehaviorFlags ?? default,
            length: 4,
            header: RecordTypes.DNAM);
    }
}

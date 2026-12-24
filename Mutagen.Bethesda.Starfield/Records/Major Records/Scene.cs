using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class Scene
{
    /// <summary>
    /// Not Fallout 4's list: "repeat conditions while true" is gone, and what stood behind it stands one place lower. The
    /// installed scenes (11,149) show it: 0x80 is on the 221 with a Radio action and no other, which is 0x100 in Fallout 4;
    /// 0x100 on the 1,375 with a speech challenge and no other; 0x10 on 3,258 of the 3,284 with a player dialogue action.
    /// 1CF19C:Starfield.esm, Vasco's greeting, holds 0x1814. 0x40 and 0x200 are on none.
    /// </summary>
    [Flags]
    public enum Flag
    {
        BeginOnQuestStart = 0x0001,
        /// <summary>
        /// The quest stops with the scene, as in Skyrim's list: on 853 scenes, 848 of them the only one of their quest
        /// </summary>
        StopQuestOnEnd = 0x0002,
        /// <summary>
        /// In Fallout 4 it is ShowAllText, on 11,475 of 11,534 scenes. Here it is on 2,915, all but 2 of them with player dialogue.
        /// The name is xEdit's, and the files fit it but don't prove it. 2,481 of the scenes are <see cref="TopLevel"/> themselves;
        /// of the other 434, 413 are in a quest with such a scene (95%), against 2,344 of the 3,838 player dialogue scenes with
        /// neither bit (61%).
        /// </summary>
        TopLevelTopicsOnEnd = 0x0004,
        Interruptable = 0x0008,
        PlayerDialogue = 0x0010,
        PreventPlayerExitDialogue = 0x0020,
        BroadcastScene = 0x0080,
        SpeechChallenge = 0x0100,
        DisableDialogueCamera = 0x0400,
        NoFollowerIdleChatter = 0x0800,
        Greeting = 0x1000,
        TopLevel = 0x2000,
        /// <summary>On 126 scenes, 111 of them named so</summary>
        Hailing = 0x8000,
        /// <summary>
        /// The name is xEdit's, and the files fit it but don't prove it: 426 of the 496 scenes with it are named after ships, space or
        /// hailing, and 528 of the 10,653 others
        /// </summary>
        ShipDialogueOnly = 0x1_0000,
    }
}

partial class SceneBinaryCreateTranslation
{
    public enum ActionType
    {
        Dialogue,
        Package,
        Timer,
        PlayerDialogue,
        StartScene,
        Radio,
        Move,
        Camera,
        FX,
        Animation,
        Timeline
    }

    private static ASceneAction ReadSceneAction(
        SubrecordFrame subRec,
        MutagenFrame frame)
    {
        frame = frame.SpawnAll();
        switch ((ActionType)subRec.AsInt16())
        {
            case ActionType.Dialogue:
                return DialogueSceneAction.CreateFromBinary(frame);
            case ActionType.Package:
                return PackageSceneAction.CreateFromBinary(frame);
            case ActionType.Timer:
                return TimerSceneAction.CreateFromBinary(frame);
            case ActionType.PlayerDialogue:
                return PlayerDialogueSceneAction.CreateFromBinary(frame);
            case ActionType.StartScene:
                return StartSceneAction.CreateFromBinary(frame);
            case ActionType.Radio:
                return RadioSceneAction.CreateFromBinary(frame);
            case ActionType.Move:
                return MoveSceneAction.CreateFromBinary(frame);
            case ActionType.Camera:
                return CameraSceneAction.CreateFromBinary(frame);
            case ActionType.FX:
                return FxSceneAction.CreateFromBinary(frame);
            case ActionType.Animation:
                return AnimationSceneAction.CreateFromBinary(frame);
            case ActionType.Timeline:
                return TimelineSceneAction.CreateFromBinary(frame);
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private static ExtendedList<ASceneAction> ReadSceneActions(
        MutagenFrame frame)
    {
        frame = frame.SpawnAll();
        var ret = new ExtendedList<ASceneAction>();
        while (frame.TryReadSubrecord(RecordTypes.ANAM, out var subRec))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Item(frame, ret.Count);
            ret.Add(ReadSceneAction(subRec, frame));

            try
            {
                // Footer
                frame.ReadSubrecord(RecordTypes.ANAM);
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }

        return ret;
    }
    
    public static partial void FillBinaryActionsCustom(
        MutagenFrame frame,
        ISceneInternal item,
        PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.Actions));
        item.Actions = ReadSceneActions(frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class SceneBinaryWriteTranslation
{
    public static partial void WriteBinaryActionsCustom(
        MutagenWriter writer,
        ISceneGetter item)
    {
        foreach (var action in item.Actions.EmptyIfNull())
        {
            WriteSceneAction(writer, action);

            using (HeaderExport.Subrecord(writer, RecordTypes.ANAM)) { }
        }
    }

    public static void WriteSceneAction(
        MutagenWriter writer,
        IASceneActionGetter sceneAction)
    {
        using (HeaderExport.Subrecord(writer, RecordTypes.ANAM))
        {
            SceneBinaryCreateTranslation.ActionType aType = sceneAction switch
            {
                IAnimationSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.Animation,
                ITimerSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.Timer,
                ICameraSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.Camera,
                IDialogueSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.Dialogue,
                IFxSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.FX,
                IMoveSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.Move,
                IPackageSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.Package,
                IPlayerDialogueSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.PlayerDialogue,
                IRadioSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.Radio,
                IStartSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.StartScene,
                ITimelineSceneActionGetter _ => SceneBinaryCreateTranslation.ActionType.Timeline,
                _ => throw new NotImplementedException()
            };
            writer.Write((ushort)aType);
        }
        sceneAction.WriteToBinary(writer);
    }
}

partial class SceneBinaryOverlay
{
    public IReadOnlyList<IASceneActionGetter>? Actions { get; private set; }

    private IASceneActionGetter ReadSceneAction(
        SubrecordFrame subRec,
        OverlayStream frame)
    {
        switch ((SceneBinaryCreateTranslation.ActionType)subRec.AsInt16())
        {
            case SceneBinaryCreateTranslation.ActionType.Dialogue:
                return DialogueSceneActionBinaryOverlay.DialogueSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.Package:
                return PackageSceneActionBinaryOverlay.PackageSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.Timer:
                return TimerSceneActionBinaryOverlay.TimerSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.PlayerDialogue:
                return PlayerDialogueSceneActionBinaryOverlay.PlayerDialogueSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.StartScene:
                return StartSceneActionBinaryOverlay.StartSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.Radio:
                return RadioSceneActionBinaryOverlay.RadioSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.Move:
                return MoveSceneActionBinaryOverlay.MoveSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.Camera:
                return CameraSceneActionBinaryOverlay.CameraSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.FX:
                return FxSceneActionBinaryOverlay.FxSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.Animation:
                return AnimationSceneActionBinaryOverlay.AnimationSceneActionFactory(frame, _package);
            case SceneBinaryCreateTranslation.ActionType.Timeline:
                return TimelineSceneActionBinaryOverlay.TimelineSceneActionFactory(frame, _package);
            default:
                throw new ArgumentOutOfRangeException();
        }
    }
    
    partial void ActionsCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        var ret = new ExtendedList<IASceneActionGetter>();
        while (stream.TryReadSubrecord(RecordTypes.ANAM, out var subRec))
        {
            ret.Add(ReadSceneAction(subRec, stream));

            try
            {
                // Footer
                stream.ReadSubrecord(RecordTypes.ANAM);
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }

        Actions = ret;
    }
}
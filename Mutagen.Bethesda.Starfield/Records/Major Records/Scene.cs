using System.Buffers.Binary;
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
    /// A "Set all" actor-behaviour override of the scene (VNAM; Creation Kit 1.16.244.0, Scene > Edit Actor Behavior).
    /// NotSet = the check box is off. Pause and End follow from the CK's options (Death offers only End and Normal, and
    /// Death stores 2 in the data). Other values are kept as stored.
    /// </summary>
    public enum ActorBehaviorSetting
    {
        Normal = 0,
        Pause = 1,
        End = 2,
        NotSet = 3,
    }

    // Starfield's scene flags (FNAM), as in xEdit's Starfield definitions; the list was Fallout 4's from bit 2 up
    [Flags]
    public enum Flag
    {
        BeginOnQuestStart = 0x0001,
        StopOnQuestEnd = 0x0002,
        TopLevelTopicsOnEnd = 0x0004,
        Interruptable = 0x0008,
        PlayerDialogue = 0x0010,
        PreventPlayerExitDialogue = 0x0020,
        // Not stored by the Creation Kit
        Unused7 = 0x0_0080,
        SpeechChallenge = 0x0100,
        AllowDisableDialogueCamera = 0x0400,
        NoFollowerIdleChatter = 0x0800,
        Greeting = 0x1000,
        TopLevel = 0x2000,
        ForcePrimaryActorAlias = 0x4000,
        Hailing = 0x8000,
        ShipDialogueOnly = 0x1_0000,
        // On one scene (Starfield.esm 070369). The game never tests it; the Creation Kit's scene window handles bits
        // 0 to 5, 8 and 10 to 16 and keeps the rest. Purpose not determined (roundtrip/overnight/uk-g, uk-l)
        Unknown21 = 0x20_0000,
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
            // The ANAM before an action gives its type, which picks the class; another ANAM ends it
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
partial class ASceneActionBinaryCreateTranslation
{
    private static ushort ReadPhase(MutagenFrame frame, string name)
    {
        var at = ValuePositionRecorder.Here(frame);
        var subrecord = frame.ReadSubrecord();
        // The game keeps the low 16 bits (+CBD600)
        var value = unchecked((ushort)BinaryPrimitives.ReadUInt32LittleEndian(subrecord.Content));
        if (at >= 0) ValuePositionRecorder.At(name, at + subrecord.HeaderLength, 4);
        return value;
    }

    public static partial void FillBinaryStartPhaseCustom(MutagenFrame frame, IASceneAction item, PreviousParse lastParsed)
    {
        item.StartPhase = ReadPhase(frame, nameof(item.StartPhase));
    }

    public static partial void FillBinaryEndPhaseCustom(MutagenFrame frame, IASceneAction item, PreviousParse lastParsed)
    {
        item.EndPhase = ReadPhase(frame, nameof(item.EndPhase));
    }
}

partial class ASceneActionBinaryWriteTranslation
{
    public static partial void WriteBinaryStartPhaseCustom(MutagenWriter writer, IASceneActionGetter item)
    {
        using (HeaderExport.Subrecord(writer, RecordTypes.SNAM))
        {
            writer.Write((uint)item.StartPhase);
        }
    }

    public static partial void WriteBinaryEndPhaseCustom(MutagenWriter writer, IASceneActionGetter item)
    {
        using (HeaderExport.Subrecord(writer, RecordTypes.ENAM))
        {
            writer.Write((uint)item.EndPhase);
        }
    }
}

partial class ASceneActionBinaryOverlay
{
    int? _startPhaseLoc;
    int? _endPhaseLoc;

    private ushort Phase(int? loc) => loc == null
        ? default
        : unchecked((ushort)BinaryPrimitives.ReadUInt32LittleEndian(HeaderTranslation.ExtractSubrecordMemory(_recordData, loc.Value, _package.MetaData.Constants)));

    public partial UInt16 GetStartPhaseCustom() => Phase(_startPhaseLoc);

    public partial UInt16 GetEndPhaseCustom() => Phase(_endPhaseLoc);

    partial void StartPhaseCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _startPhaseLoc = stream.Position - offset;
    }

    partial void EndPhaseCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _endPhaseLoc = stream.Position - offset;
    }
}

public partial class FxSceneAction
{
    // FLMV (xEdit)
    [Flags]
    public enum Flag
    {
        FadeOut = 0x0001,
        FadeIn = 0x0002,
        FaderWhite = 0x0004,
        FaderBlack = 0x0008,
        UseFaderOpts = 0x0010,
        UseImageSpaceMod = 0x0020,
        HoldFadeOut = 0x0040,
        UseSoundFile = 0x0080,
        UseReference = 0x0100,
        UseAlias = 0x0200,
        UseDisableEnableReference = 0x0400,
        EnableReference = 0x0800,
        DisableReference = 0x1000,
    }
}

public partial class MoveSceneAction
{
    // FLMV (xEdit)
    [Flags]
    public enum Flag
    {
        Front = 0x01,
        Back = 0x02,
        Right = 0x04,
        Left = 0x08,
        TargetAlias = 0x10,
        TargetReference = 0x20,
        Up = 0x40,
        Down = 0x80,
    }
}

public partial class TimelineSceneAction
{
    // TNAM (xEdit)
    public enum TimelineType
    {
        Headtrack = 0,
        HeadtrackStop = 1,
        Camera = 2,
        PhaseTime = 3,
        HeadtrackAngles = 4,
        EyetrackAngles = 5,
        HeadtrackDisable = 6,
        HeadtrackEnable = 7,
    }
}

public partial class Scene
{
    // SPRK, Speech Challenge Data (xEdit's Starfield definitions; Starfield.esm stores 0-3)
    public enum SpeechChallengeRisk
    {
        Easy = 0,
        Medium = 1,
        Hard = 2,
        Always = 3,
    }
}

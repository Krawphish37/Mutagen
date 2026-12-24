using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Assets;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Skyrim.Assets;
using Mutagen.Bethesda.Skyrim.Internals;

namespace Mutagen.Bethesda.Skyrim;

public partial class Quest
{
    [Flags]
    public enum Flag
    {
        StartGameEnabled = 0x0001,
        AllowRepeatedStages = 0x0008,
        RunOnce = 0x0100,
        ExcludeFromDialogExport = 0x0200,
        WarnOnAliasFillFailure = 0x0400
    }

    public enum TypeEnum
    { 
        None = 0,
        MainQuest = 1,
        MageGuild = 2,
        ThievesGuild = 3,
        DarkBrotherhood = 4,
        CompanionQuests = 5,
        Misc = 6,
        Daedric = 7,
        SideQuest = 8,
        CivilWar = 9,
        Vampire = 10,
        Dragonborn = 11,
    }

    [Flags]
    public enum TargetFlag
    {
        CompassMarkerIgnoresLocks = 0x1,
    }
}

partial class QuestSetterCommon
{
    private static partial void RemapInferredAssetLinks(
        IQuest obj,
        IReadOnlyDictionary<IAssetLinkGetter, string> mapping,
        AssetLinkQuery queryCategories)
    {
        // Nothing to do here, we can't change the name of the mod
    }
}

partial class QuestCommon
{
    public static partial IEnumerable<IAssetLinkGetter> GetInferredAssetLinks(IQuestGetter obj, Type? assetType)
    {
        if (obj.Flags.HasFlag(Quest.Flag.StartGameEnabled))
        {
            yield return new AssetLink<SkyrimSeqAssetType>(
                Path.Combine($"{obj.FormKey.ModKey.Name}.seq"));
        }
    }
}

partial class QuestBinaryCreateTranslation
{
    public static partial void FillBinaryDialogConditionsCustom(MutagenFrame frame, IQuestInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.DialogConditions));
        ConditionBinaryCreateTranslation.FillConditionsList(item.DialogConditions, frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial ParseResult FillBinaryUnusedConditionsLogicCustom(MutagenFrame frame, IQuestInternal item, PreviousParse lastParsed)
    {
        var nextHeader = frame.ReadSubrecord();
        if (nextHeader.RecordType != RecordTypes.NEXT
            || nextHeader.Content.Length != 0)
        {
            throw new ArgumentException("Unexpected NEXT header");
        }
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.EventConditions));
        ConditionBinaryCreateTranslation.FillConditionsList(item.EventConditions, frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        return null;
    }

    public static partial void FillBinaryNextAliasIDCustom(MutagenFrame frame, IQuestInternal item, PreviousParse lastParsed)
    {
        var nextAliasAt = ValuePositionRecorder.Here(frame);
        var nextAliasId = frame.ReadSubrecord(RecordTypes.ANAM);
        item.NextAliasID = nextAliasId.AsUInt32();
        if (nextAliasAt >= 0) ValuePositionRecorder.At(nameof(item.NextAliasID), nextAliasAt + nextAliasId.HeaderLength, nextAliasId.ContentLength);
    }
}

partial class QuestBinaryWriteTranslation
{
    public static partial void WriteBinaryDialogConditionsCustom(MutagenWriter writer, IQuestGetter item)
    {
        ConditionBinaryWriteTranslation.WriteConditionsList(item.DialogConditions, writer);
    }

    public static partial void WriteBinaryUnusedConditionsLogicCustom(MutagenWriter writer, IQuestGetter item)
    {
        using (HeaderExport.Subrecord(writer, RecordTypes.NEXT)) { }
        ConditionBinaryWriteTranslation.WriteConditionsList(item.EventConditions, writer);
    }

    public static partial void WriteBinaryNextAliasIDCustom(MutagenWriter writer, IQuestGetter item)
    {
        var next = item.NextAliasID;
        var aliases = item.Aliases;
        if (aliases.Count > 0)
        {
            // A counter that can sit above the aliases there are (IDs of deleted ones are not reused), so it is kept unless it would give
            // out one that is in use: it is above them in every quest of the 80 plugins installed
            next = Math.Max(next ?? 0, aliases.Max(x => x.ID) + 1);
        }
        if (next is not { } value) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.ANAM))
        {
            writer.Write(value);
        }
    }
}

partial class QuestBinaryOverlay
{
    public IReadOnlyList<IConditionGetter> DialogConditions { get; private set; } = [];
    public IReadOnlyList<IConditionGetter> EventConditions { get; private set; } = [];

    partial void DialogConditionsCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        DialogConditions = ConditionBinaryOverlay.ConstructBinaryOverlayList(stream, _package);
    }

    public partial ParseResult UnusedConditionsLogicCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var nextHeader = stream.ReadSubrecord();
        if (nextHeader.RecordType != RecordTypes.NEXT
            || nextHeader.Content.Length != 0)
        {
            throw new ArgumentException("Unexpected NEXT header");
        }
        EventConditions = ConditionBinaryOverlay.ConstructBinaryOverlayList(stream, _package);

        return null;
    }
}
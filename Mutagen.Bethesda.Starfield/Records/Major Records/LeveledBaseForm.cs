using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Starfield;

public partial class LeveledBaseForm
{
    [Flags]
    public enum MajorFlag
    {
        CalculateAll = 0x8000
    }
    
    [Flags]
    public enum Flag
    {
        CalculateFromAllLevelsLessThanOrEqualPlayer = 0x01,
        CalculateForEachItemInCount = 0x02,
        CalculateAll = 0x04,
        DisableIfDoesNotResolve1 = 0x08,
        DisableIfDoesNotResolve2 = 0x10,
        AllowShiftUp = 0x40,
        DoAllBeforeRepeating = 0x100,
        ContainsOnlySpaceshipBaseForms = 0x200,
    }
}

partial class LeveledBaseFormBinaryCreateTranslation
{
    public static partial void FillBinaryChanceNoneCustom(MutagenFrame frame, ILeveledBaseFormInternal item, PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var sub = frame.ReadSubrecord();
        item.ChanceNone = LeveledNpcBinaryCreateTranslation.GetChance(sub, frame.MetaData.FormVersion!.Value);
        // A byte (the percentage, 0 to 100) before form version FloatChanceNoneVersion, a float from it on
        if (at >= 0) ValuePositionRecorder.At(nameof(item.ChanceNone), at + sub.HeaderLength, sub.ContentLength, converted: sub.ContentLength == 1);
    }
}

partial class LeveledBaseFormBinaryWriteTranslation
{
    public static partial void WriteBinaryChanceNoneCustom(MutagenWriter writer, ILeveledBaseFormGetter item)
    {
        LeveledNpcBinaryWriteTranslation.WriteBinaryChanceNoneCustom(writer, item.ChanceNone, item.FormVersion);
    }
}

partial class LeveledBaseFormBinaryOverlay
{
    private float _chanceNone;

    partial void ChanceNoneCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _chanceNone = LeveledNpcBinaryCreateTranslation.GetChance(stream.ReadSubrecord(), this.FormVersion);
    }

    public partial float GetChanceNoneCustom()
    {
        return _chanceNone;
    }
}
using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Oblivion;

// A leveled list's LVLD holds its chance of nothing in the low 7 bits. The top bit is the older place of the flag
// "calculate from all levels <= the player's" (LVLF, which such a list often lacks): 11 lists of Oblivion.esm hold 80.
// It is read into Flags and written there.
internal static class LeveledListChance
{
    private const byte AllLevels = 0x80;

    public static byte Read(MutagenFrame frame) => frame.ReadSubrecord().AsUInt8();

    public static byte Peek(OverlayStream stream) => stream.GetSubrecord().AsUInt8();

    public static Percent Chance(byte raw) => Percent.FactoryPutInRange((raw & 0x7F) / 100d);

    public static LeveledFlag? Flags(byte? chance, byte? flags)
    {
        var ret = (LeveledFlag?)flags;
        if (chance is { } c && (c & AllLevels) != 0) ret = (ret ?? 0) | LeveledFlag.CalculateFromAllLevelsLessThanPlayers;
        return ret;
    }
}

partial class LeveledItemBinaryCreateTranslation
{
    public static partial void FillBinaryChanceNoneCustom(MutagenFrame frame, ILeveledItemInternal item, PreviousParse lastParsed)
    {
        var raw = LeveledListChance.Read(frame);
        item.ChanceNone = LeveledListChance.Chance(raw);
        item.Flags = LeveledListChance.Flags(raw, (byte?)item.Flags);
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, ILeveledItemInternal item, PreviousParse lastParsed) =>
        item.Flags = (item.Flags ?? 0) | (LeveledFlag)LeveledListChance.Read(frame);
}

partial class LeveledItemBinaryWriteTranslation
{
    public static partial void WriteBinaryChanceNoneCustom(MutagenWriter writer, ILeveledItemGetter item) =>
        PercentBinaryTranslation.Write(writer, item.ChanceNone, FloatIntegerType.ByteHundred, RecordTypes.LVLD);

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, ILeveledItemGetter item) =>
        EnumBinaryTranslation<LeveledFlag, MutagenFrame, MutagenWriter>.Instance.WriteNullable(writer, item.Flags, length: 1, header: RecordTypes.LVLF);
}

partial class LeveledItemBinaryOverlay
{
    private byte? _chance, _flags;

    partial void ChanceNoneCustomParse(OverlayStream stream, int finalPos, int offset) => _chance = LeveledListChance.Peek(stream);

    partial void FlagsCustomParse(OverlayStream stream, int finalPos, int offset) => _flags = LeveledListChance.Peek(stream);

    public partial Percent? GetChanceNoneCustom() => _chance is { } c ? LeveledListChance.Chance(c) : default(Percent?);
}

partial class LeveledCreatureBinaryCreateTranslation
{
    public static partial void FillBinaryChanceNoneCustom(MutagenFrame frame, ILeveledCreatureInternal item, PreviousParse lastParsed)
    {
        var raw = LeveledListChance.Read(frame);
        item.ChanceNone = LeveledListChance.Chance(raw);
        item.Flags = LeveledListChance.Flags(raw, (byte?)item.Flags);
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, ILeveledCreatureInternal item, PreviousParse lastParsed) =>
        item.Flags = (item.Flags ?? 0) | (LeveledFlag)LeveledListChance.Read(frame);
}

partial class LeveledCreatureBinaryWriteTranslation
{
    public static partial void WriteBinaryChanceNoneCustom(MutagenWriter writer, ILeveledCreatureGetter item) =>
        PercentBinaryTranslation.Write(writer, item.ChanceNone, FloatIntegerType.ByteHundred, RecordTypes.LVLD);

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, ILeveledCreatureGetter item) =>
        EnumBinaryTranslation<LeveledFlag, MutagenFrame, MutagenWriter>.Instance.WriteNullable(writer, item.Flags, length: 1, header: RecordTypes.LVLF);
}

partial class LeveledCreatureBinaryOverlay
{
    private byte? _chance, _flags;

    partial void ChanceNoneCustomParse(OverlayStream stream, int finalPos, int offset) => _chance = LeveledListChance.Peek(stream);

    partial void FlagsCustomParse(OverlayStream stream, int finalPos, int offset) => _flags = LeveledListChance.Peek(stream);

    public partial Percent? GetChanceNoneCustom() => _chance is { } c ? LeveledListChance.Chance(c) : default(Percent?);

    public partial LeveledFlag? GetFlagsCustom() => LeveledListChance.Flags(_chance, _flags);
}

partial class LeveledSpellBinaryCreateTranslation
{
    public static partial void FillBinaryChanceNoneCustom(MutagenFrame frame, ILeveledSpellInternal item, PreviousParse lastParsed)
    {
        var raw = LeveledListChance.Read(frame);
        item.ChanceNone = LeveledListChance.Chance(raw);
        item.Flags = LeveledListChance.Flags(raw, (byte?)item.Flags);
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, ILeveledSpellInternal item, PreviousParse lastParsed) =>
        item.Flags = (item.Flags ?? 0) | (LeveledFlag)LeveledListChance.Read(frame);
}

partial class LeveledSpellBinaryWriteTranslation
{
    public static partial void WriteBinaryChanceNoneCustom(MutagenWriter writer, ILeveledSpellGetter item) =>
        PercentBinaryTranslation.Write(writer, item.ChanceNone, FloatIntegerType.ByteHundred, RecordTypes.LVLD);

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, ILeveledSpellGetter item) =>
        EnumBinaryTranslation<LeveledFlag, MutagenFrame, MutagenWriter>.Instance.WriteNullable(writer, item.Flags, length: 1, header: RecordTypes.LVLF);
}

partial class LeveledSpellBinaryOverlay
{
    private byte? _chance, _flags;

    partial void ChanceNoneCustomParse(OverlayStream stream, int finalPos, int offset) => _chance = LeveledListChance.Peek(stream);

    partial void FlagsCustomParse(OverlayStream stream, int finalPos, int offset) => _flags = LeveledListChance.Peek(stream);

    public partial Percent? GetChanceNoneCustom() => _chance is { } c ? LeveledListChance.Chance(c) : default(Percent?);

    public partial LeveledFlag? GetFlagsCustom() => LeveledListChance.Flags(_chance, _flags);
}

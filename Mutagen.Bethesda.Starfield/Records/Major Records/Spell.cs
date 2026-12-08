using System.Diagnostics;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class Spell
{
    [Flags]
    public enum Flag
    {
        ManualCostCalc = 0x0000_0001,
        InstantCast = 0x0004_0000,
        AreaEffectIgnoresLOS = 0x0008_0000,
        IgnoreResistance = 0x0010_0000,
        NoAbsorbOrReflect = 0x0020_0000,
    }
    
    /// <summary>
    /// One type per spell (not flags), named as xEdit names them
    /// </summary>
    public enum SpellType
    {
        Spell = 0,
        Disease = 1,
        Power = 2,
        LesserPower = 3,
        Ability = 4,
        Poison = 5,
        Enchantment = 6,
        Potion = 7,
        WortCraft = 8,
        LeveledSpell = 9,
        Addiction = 10,
        VoicePower = 11,
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IReadOnlyList<IEffectGetter> IHasEffectsGetter.Effects => Effects;

    /// <summary>The size of SPIT every plugin has, and the one written: Type, CastType and TargetType as one byte each</summary>
    public const int DataLength = 27;

    /// <summary>
    /// How many bytes Type, CastType and TargetType each take in a SPIT of a size, as the game decides it (+4FCFF0):
    /// one at 27 bytes; at any other size four, of which it keeps the low byte
    /// </summary>
    public static int EnumWidth(int length) => length == DataLength ? 1 : 4;
}

partial class SpellBinaryCreateTranslation
{
    // Where the tail starts in SPIT: after BaseCost and Flags
    private const int TailOffset = 8;

    private static bool ReadEnum(MutagenFrame frame, int width, string name, out byte value)
    {
        value = 0;
        if (frame.Remaining < width) return false;
        var at = ValuePositionRecorder.Here(frame);
        value = frame.ReadUInt8();
        if (at >= 0) ValuePositionRecorder.At(name, at, 1);
        frame.Position += width - 1;
        return true;
    }

    private static bool ReadFloat(MutagenFrame frame, string name, out float value)
    {
        value = 0;
        if (frame.Remaining < 4) return false;
        var at = ValuePositionRecorder.Here(frame);
        value = frame.ReadFloat();
        ValuePositionRecorder.Value(frame, name, at);
        return true;
    }

    public static partial void FillBinaryTailParseCustom(MutagenFrame frame, ISpellInternal item)
    {
        var width = Spell.EnumWidth(checked((int)frame.Remaining) + TailOffset);
        if (!ReadEnum(frame, width, nameof(item.Type), out var type)) return;
        item.Type = (Spell.SpellType)type;
        if (!ReadFloat(frame, nameof(item.ChargeTime), out var chargeTime)) return;
        item.ChargeTime = chargeTime;
        if (!ReadEnum(frame, width, nameof(item.CastType), out var castType)) return;
        item.CastType = (CastType)castType;
        if (!ReadEnum(frame, width, nameof(item.TargetType), out var targetType)) return;
        item.TargetType = (TargetType)targetType;
        if (!ReadFloat(frame, nameof(item.CastDuration), out var castDuration)) return;
        item.CastDuration = castDuration;
        if (!ReadFloat(frame, nameof(item.Range), out var range)) return;
        item.Range = range;
        if (frame.Remaining < 4) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.CastingPerk));
        item.CastingPerk.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class SpellBinaryWriteTranslation
{
    public static partial void WriteBinaryTailParseCustom(MutagenWriter writer, ISpellGetter item)
    {
        // Always the 27-byte form: one byte for each of the three
        writer.Write((byte)item.Type);
        writer.Write(item.ChargeTime);
        writer.Write((byte)item.CastType);
        writer.Write((byte)item.TargetType);
        writer.Write(item.CastDuration);
        writer.Write(item.Range);
        FormLinkBinaryTranslation.Instance.Write(writer: writer, item: item.CastingPerk);
    }
}

partial class SpellBinaryOverlay
{
    private ReadOnlyMemorySlice<byte> Spit => _SPITLocation is { } at ? _recordData.Slice(at.Min, at.Max - at.Min + 1) : default;

    // The three widths in a row shift what follows: 9 further bytes in the 36-byte form
    private int Width => Spell.EnumWidth(Spit.Length);
    private int ChargeTimeAt => 8 + Width;
    private int CastTypeAt => 12 + Width;
    private int TargetTypeAt => 12 + 2 * Width;
    private int CastDurationAt => 12 + 3 * Width;
    private int RangeAt => 16 + 3 * Width;
    private int CastingPerkAt => 20 + 3 * Width;

    private byte ByteAt(int at) => Spit.Length >= at + Width ? Spit.Span[at] : default;
    private float FloatAt(int at) => Spit.Length >= at + 4 ? Spit.Slice(at, 4).Float() : default;

    public Spell.SpellType Type => (Spell.SpellType)ByteAt(8);
    public Single ChargeTime => FloatAt(ChargeTimeAt);
    public CastType CastType => (CastType)ByteAt(CastTypeAt);
    public TargetType TargetType => (TargetType)ByteAt(TargetTypeAt);
    public Single CastDuration => FloatAt(CastDurationAt);
    public Single Range => FloatAt(RangeAt);
    public IFormLinkGetter<IPerkGetter> CastingPerk => Spit.Length >= CastingPerkAt + 4
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IPerkGetter>(_package, Spit.Span.Slice(CastingPerkAt, 4), isSet: true)
        : FormLink<IPerkGetter>.Null;
}

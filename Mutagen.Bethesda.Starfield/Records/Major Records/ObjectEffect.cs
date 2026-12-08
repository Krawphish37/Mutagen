using System.Diagnostics;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class ObjectEffect
{
    // ENIT flags and enchant type (xEdit)
    [Flags]
    public enum Flag
    {
        NoAutoCalc = 0x01,
        ExtendDurationOnRecast = 0x04,
    }

    public enum EnchantTypeEnum
    {
        Enchantment = 0x06,
        StaffEnchantment = 0x0C,
    }

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IReadOnlyList<IEffectGetter> IHasEffectsGetter.Effects => Effects;

    /// <summary>The size of ENIT every plugin has, and the one written: CastType, TargetType and EnchantType as one byte each</summary>
    public const int DataLength = 27;

    /// <summary>
    /// How many bytes CastType, TargetType and EnchantType each take in an ENIT of a size, as the game decides it
    /// (+4F7EC0): one at 27 bytes; at any other size four, of which it keeps the low byte
    /// </summary>
    public static int EnumWidth(int length) => length == DataLength ? 1 : 4;
}

partial class ObjectEffectBinaryCreateTranslation
{
    // Where the tail starts in ENIT: after EnchantmentCost and Flags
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

    public static partial void FillBinaryTailParseCustom(MutagenFrame frame, IObjectEffectInternal item)
    {
        var width = ObjectEffect.EnumWidth(checked((int)frame.Remaining) + TailOffset);
        if (!ReadEnum(frame, width, nameof(item.CastType), out var castType)) return;
        item.CastType = (CastType)castType;
        if (frame.Remaining < 4) return;
        var at = ValuePositionRecorder.Here(frame);
        item.EnchantmentAmount = frame.ReadInt32();
        ValuePositionRecorder.Value(frame, nameof(item.EnchantmentAmount), at);
        if (!ReadEnum(frame, width, nameof(item.TargetType), out var targetType)) return;
        item.TargetType = (TargetType)targetType;
        if (!ReadEnum(frame, width, nameof(item.EnchantType), out var enchantType)) return;
        item.EnchantType = (ObjectEffect.EnchantTypeEnum)enchantType;
        if (frame.Remaining < 4) return;
        at = ValuePositionRecorder.Here(frame);
        item.ChargeTime = frame.ReadFloat();
        ValuePositionRecorder.Value(frame, nameof(item.ChargeTime), at);
        if (frame.Remaining < 4) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.BaseEnchantment));
        item.BaseEnchantment.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (frame.Remaining < 4) return;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.WornRestrictions));
        item.WornRestrictions.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class ObjectEffectBinaryWriteTranslation
{
    public static partial void WriteBinaryTailParseCustom(MutagenWriter writer, IObjectEffectGetter item)
    {
        // Always the 27-byte form: one byte for each of the three
        writer.Write((byte)item.CastType);
        writer.Write(item.EnchantmentAmount);
        writer.Write((byte)item.TargetType);
        writer.Write((byte)item.EnchantType);
        writer.Write(item.ChargeTime);
        FormLinkBinaryTranslation.Instance.Write(writer: writer, item: item.BaseEnchantment);
        FormLinkBinaryTranslation.Instance.Write(writer: writer, item: item.WornRestrictions);
    }
}

partial class ObjectEffectBinaryOverlay
{
    private ReadOnlyMemorySlice<byte> Enit => _ENITLocation is { } at ? _recordData.Slice(at.Min, at.Max - at.Min + 1) : default;

    // The three widths in a row shift what follows: 9 further bytes in the 36-byte form
    private int Width => ObjectEffect.EnumWidth(Enit.Length);
    private int EnchantmentAmountAt => 8 + Width;
    private int TargetTypeAt => 12 + Width;
    private int EnchantTypeAt => 12 + 2 * Width;
    private int ChargeTimeAt => 12 + 3 * Width;
    private int BaseEnchantmentAt => 16 + 3 * Width;
    private int WornRestrictionsAt => 20 + 3 * Width;

    private byte ByteAt(int at) => Enit.Length >= at + Width ? Enit.Span[at] : default;
    private bool Has4(int at) => Enit.Length >= at + 4;

    public CastType CastType => (CastType)ByteAt(8);
    public Int32 EnchantmentAmount => Has4(EnchantmentAmountAt) ? Enit.Slice(EnchantmentAmountAt, 4).Int32() : default;
    public TargetType TargetType => (TargetType)ByteAt(TargetTypeAt);
    public ObjectEffect.EnchantTypeEnum EnchantType => (ObjectEffect.EnchantTypeEnum)ByteAt(EnchantTypeAt);
    public Single ChargeTime => Has4(ChargeTimeAt) ? Enit.Slice(ChargeTimeAt, 4).Float() : default;
    public IFormLinkGetter<IObjectEffectGetter> BaseEnchantment => Has4(BaseEnchantmentAt)
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IObjectEffectGetter>(_package, Enit.Span.Slice(BaseEnchantmentAt, 4), isSet: true)
        : FormLink<IObjectEffectGetter>.Null;
    public IFormLinkGetter<IFormListGetter> WornRestrictions => Has4(WornRestrictionsAt)
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IFormListGetter>(_package, Enit.Span.Slice(WornRestrictionsAt, 4), isSet: true)
        : FormLink<IFormListGetter>.Null;
}
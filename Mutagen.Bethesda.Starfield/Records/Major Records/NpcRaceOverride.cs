using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

partial class NpcRaceOverride
{
    /// <summary>
    /// The ONA2 flags (first 4 bytes): which override sections follow, in this order.
    /// </summary>
    [Flags]
    public enum OverrideFlags : uint
    {
        Size = 0x01,
        Unknown1 = 0x02,
        Unknown2 = 0x04,
        UnarmedWeapon = 0x08,
        Flag = 0x10,
        Unknown5 = 0x20,
        General = 0x40,
        Unknown7 = 0x80,
    }
}

partial class NpcRaceOverrideBinaryCreateTranslation
{
    public static partial void FillBinaryFlagParseCustom(
        MutagenFrame frame,
        INpcRaceOverride item)
    {
        // The section flags say which sections follow (no value of their own)
        var sections = (NpcRaceOverride.OverrideFlags)frame.ReadUInt32();
        if (sections.HasFlag(NpcRaceOverride.OverrideFlags.Size))
        {
            // Stored as a signed byte; -1 is Size.None (no item selected in the editor)
            var at = ValuePositionRecorder.Here(frame);
            item.Size = (Size)(sbyte)frame.ReadUInt8();
            ValuePositionRecorder.Value(frame, nameof(item.Size), at);
        }
        if (sections.HasFlag(NpcRaceOverride.OverrideFlags.Unknown1))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Unknown1));
            item.Unknown1 = NpcRaceOverrideUnknown1.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (sections.HasFlag(NpcRaceOverride.OverrideFlags.Unknown2))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Unknown2));
            item.Unknown2 = NpcRaceOverrideUnknown2.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (sections.HasFlag(NpcRaceOverride.OverrideFlags.UnarmedWeapon))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.UnarmedWeapon));
            item.UnarmedWeapon = NpcRaceOverrideUnarmedWeapon.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (sections.HasFlag(NpcRaceOverride.OverrideFlags.Flag))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Flag));
            item.Flag = NpcRaceOverrideFlag.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (sections.HasFlag(NpcRaceOverride.OverrideFlags.Unknown5))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Unknown5));
            item.Unknown5 = NpcRaceOverrideUnknown5.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (sections.HasFlag(NpcRaceOverride.OverrideFlags.General))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.General));
            item.General = NpcRaceOverrideGeneral.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (sections.HasFlag(NpcRaceOverride.OverrideFlags.Unknown7))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Unknown7));
            item.Unknown7 = NpcRaceOverrideUnknown7.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
    }

    public static NpcRaceOverride ParseContent(ReadOnlyMemorySlice<byte> content, BinaryOverlayFactoryPackage package)
    {
        var ret = new NpcRaceOverride();
        var frame = new MutagenFrame(new MutagenMemoryReadStream(content, package.MetaData));
        FillBinaryFlagParseCustom(frame, ret);
        return ret;
    }
}

partial class NpcRaceOverrideBinaryWriteTranslation
{
    public static partial void WriteBinaryFlagParseCustom(
        MutagenWriter writer,
        INpcRaceOverrideGetter item)
    {
        NpcRaceOverride.OverrideFlags sections = default;
        sections = sections.SetFlag(NpcRaceOverride.OverrideFlags.Size, item.Size != null);
        sections = sections.SetFlag(NpcRaceOverride.OverrideFlags.Unknown1, item.Unknown1 != null);
        sections = sections.SetFlag(NpcRaceOverride.OverrideFlags.Unknown2, item.Unknown2 != null);
        sections = sections.SetFlag(NpcRaceOverride.OverrideFlags.UnarmedWeapon, item.UnarmedWeapon != null);
        sections = sections.SetFlag(NpcRaceOverride.OverrideFlags.Flag, item.Flag != null);
        sections = sections.SetFlag(NpcRaceOverride.OverrideFlags.Unknown5, item.Unknown5 != null);
        sections = sections.SetFlag(NpcRaceOverride.OverrideFlags.General, item.General != null);
        sections = sections.SetFlag(NpcRaceOverride.OverrideFlags.Unknown7, item.Unknown7 != null);
        writer.Write((uint)sections);
        if (item.Size is { } size)
        {
            writer.Write(unchecked((byte)(sbyte)(int)size));
        }
        item.Unknown1?.WriteToBinary(writer);
        item.Unknown2?.WriteToBinary(writer);
        item.UnarmedWeapon?.WriteToBinary(writer);
        item.Flag?.WriteToBinary(writer);
        item.Unknown5?.WriteToBinary(writer);
        item.General?.WriteToBinary(writer);
        item.Unknown7?.WriteToBinary(writer);
    }
}

partial class NpcRaceOverrideBinaryOverlay
{
    private NpcRaceOverride? _parsed;
    private NpcRaceOverride Parsed => _parsed ??= NpcRaceOverrideBinaryCreateTranslation.ParseContent(_structData, _package);

    public Size? Size => Parsed.Size;
    public INpcRaceOverrideUnknown1Getter? Unknown1 => Parsed.Unknown1;
    public INpcRaceOverrideUnknown2Getter? Unknown2 => Parsed.Unknown2;
    public INpcRaceOverrideUnarmedWeaponGetter? UnarmedWeapon => Parsed.UnarmedWeapon;
    public INpcRaceOverrideFlagGetter? Flag => Parsed.Flag;
    public INpcRaceOverrideUnknown5Getter? Unknown5 => Parsed.Unknown5;
    public INpcRaceOverrideGeneralGetter? General => Parsed.General;
    public INpcRaceOverrideUnknown7Getter? Unknown7 => Parsed.Unknown7;
}

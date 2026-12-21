using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

partial class NpcRaceOverride
{
}

partial class NpcRaceOverrideBinaryCreateTranslation
{
    public enum OverrideFlags
    {
        Size = 0x0001,
        Unknown1 = 0x0002,
        Unknown2 = 0x0004,
        UnarmedWeapon = 0x0008,
        Flag = 0x0010,
        Unknown5 = 0x0020,
        General = 0x0040,
        Unknown7 = 0x0080,
    }
    
    public static partial void FillBinaryFlagParseCustom(
        MutagenFrame frame,
        INpcRaceOverride item)
    {
        var flags = (OverrideFlags)frame.ReadInt32();
        if (flags.HasFlag(OverrideFlags.Size))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Size));
            item.Size = NpcRaceOverrideSize.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (flags.HasFlag(OverrideFlags.Unknown1))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Unknown1));
            item.Unknown1 = NpcRaceOverrideUnknown1.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (flags.HasFlag(OverrideFlags.Unknown2))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Unknown2));
            item.Unknown2 = NpcRaceOverrideUnknown2.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (flags.HasFlag(OverrideFlags.UnarmedWeapon))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.UnarmedWeapon));
            item.UnarmedWeapon = NpcRaceOverrideUnarmedWeapon.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (flags.HasFlag(OverrideFlags.Flag))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Flag));
            item.Flag = NpcRaceOverrideFlag.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (flags.HasFlag(OverrideFlags.Unknown5))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.Unknown5));
            item.Unknown5 = NpcRaceOverrideUnknown5.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (flags.HasFlag(OverrideFlags.General))
        {
            if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.General));
            item.General = NpcRaceOverrideGeneral.CreateFromBinary(frame);
            if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        }
        if (flags.HasFlag(OverrideFlags.Unknown7))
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
        NpcRaceOverrideBinaryCreateTranslation.OverrideFlags flags = default;
        flags = flags.SetFlag(NpcRaceOverrideBinaryCreateTranslation.OverrideFlags.Size, item.Size != null);
        flags = flags.SetFlag(NpcRaceOverrideBinaryCreateTranslation.OverrideFlags.Unknown1, item.Unknown1 != null);
        flags = flags.SetFlag(NpcRaceOverrideBinaryCreateTranslation.OverrideFlags.Unknown2, item.Unknown2 != null);
        flags = flags.SetFlag(NpcRaceOverrideBinaryCreateTranslation.OverrideFlags.UnarmedWeapon, item.UnarmedWeapon != null);
        flags = flags.SetFlag(NpcRaceOverrideBinaryCreateTranslation.OverrideFlags.Flag, item.Flag != null);
        flags = flags.SetFlag(NpcRaceOverrideBinaryCreateTranslation.OverrideFlags.Unknown5, item.Unknown5 != null);
        flags = flags.SetFlag(NpcRaceOverrideBinaryCreateTranslation.OverrideFlags.General, item.General != null);
        flags = flags.SetFlag(NpcRaceOverrideBinaryCreateTranslation.OverrideFlags.Unknown7, item.Unknown7 != null);
        writer.Write((int)flags);
        item.Size?.WriteToBinary(writer);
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
    // The sections follow the flags one after another, so they are read together, once
    private NpcRaceOverride? _parsed;
    private NpcRaceOverride Parsed => _parsed ??= NpcRaceOverrideBinaryCreateTranslation.ParseContent(_structData, _package);

    public INpcRaceOverrideSizeGetter? Size => Parsed.Size;
    public INpcRaceOverrideUnknown1Getter? Unknown1 => Parsed.Unknown1;
    public INpcRaceOverrideUnknown2Getter? Unknown2 => Parsed.Unknown2;
    public INpcRaceOverrideUnarmedWeaponGetter? UnarmedWeapon => Parsed.UnarmedWeapon;
    public INpcRaceOverrideFlagGetter? Flag => Parsed.Flag;
    public INpcRaceOverrideUnknown5Getter? Unknown5 => Parsed.Unknown5;
    public INpcRaceOverrideGeneralGetter? General => Parsed.General;
    public INpcRaceOverrideUnknown7Getter? Unknown7 => Parsed.Unknown7;
}

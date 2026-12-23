using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Oblivion;

public partial class MagicEffect
{
    [Flags]
    public enum MagicFlag
    {
        Hostile = 0x00000001,
        Recover = 0x00000002,
        Detrimental = 0x00000004,
        MagnitudePercent = 0x00000008,
        Self = 0x00000010,
        Touch = 0x00000020,
        Target = 0x00000040,
        NoDuration = 0x00000080,
        NoMagnitude = 0x00000100,
        NoArea = 0x00000200,
        FXPersist = 0x00000400,
        Spellmaking = 0x00000800,
        Enchanting = 0x00001000,
        NoIngredient = 0x00002000,
        UseWeapon = 0x00010000,
        UseArmor = 0x00020000,
        UseCreature = 0x00040000,
        UseSkill = 0x00080000,
        UseAttribute = 0x00100000,
        UseActorValue = 0x01000000,
        // Spray if specified alone.  Fog if specified along with Bolt flag
        SprayProjectileOrFog = 0x02000000,
        BoltProjectile = 0x04000000,
        NoHitEffect = 0x08000000,
    }
}

partial class MagicEffectBinaryCreateTranslation
{
    public static partial void FillBinaryDataCustom(MutagenFrame frame, IMagicEffectInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, "Data");
        item.Data = MagicEffectData.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class MagicEffectBinaryWriteTranslation
{
    public static partial void WriteBinaryDataCustom(MutagenWriter writer, IMagicEffectGetter item)
    {
        if (item.Data is not { } data) return;
        // The number of counter effects is that of the list, which stands behind DATA in a subrecord of its own (they agree on
        // all 145 effects of Oblivion.esm), also 0 when it was emptied
        var count = checked((ushort)(item.CounterEffects?.Count ?? 0));
        if (data.CounterEffectCount != count)
        {
            var counted = data.DeepCopy();
            counted.CounterEffectCount = count;
            data = counted;
        }
        data.WriteToBinary(writer);
    }
}

public partial class MagicEffectData
{
    // DATA's third value holds a FormID when Use Weapon, Use Armor or Use Creature is set (every such effect of the
    // game); it is then read as UnknownLink, so it is renumbered with the masters, and Unused stays 0
    public static bool HoldsLink(MagicEffect.MagicFlag flags) =>
        (flags & (MagicEffect.MagicFlag.UseWeapon | MagicEffect.MagicFlag.UseArmor | MagicEffect.MagicFlag.UseCreature)) != 0;

    private Int32 _Unused;

    /// <summary>
    /// 0 where the value is a record (<see cref="HoldsLink"/>) and <see cref="UnknownLink"/> holds one. Setting it clears that
    /// link. Set where the value is a record, as official has it for every effect, it is written as that record's FormID, as
    /// this plugin's own master list numbers it (as a condition's parameter, see Condition)
    /// </summary>
    public Int32 Unused
    {
        get => _UnknownLink.IsNull || !HoldsLink(Flags) ? _Unused : 0;
        set
        {
            _Unused = value;
            _UnknownLink.Clear();
        }
    }
}

partial class MagicEffectDataBinaryCreateTranslation
{
    public static partial void FillBinaryUnusedCustom(MutagenFrame frame, IMagicEffectData item)
    {
        if (MagicEffectData.HoldsLink(item.Flags))
        {
            item.UnknownLink.FormKey = FormKey.Factory(frame.MetaData.MasterReferences, new FormID(frame.ReadUInt32()), reference: true);
        }
        else
        {
            item.Unused = frame.ReadInt32();
        }
    }
}

partial class MagicEffectDataBinaryWriteTranslation
{
    public static partial void WriteBinaryUnusedCustom(MutagenWriter writer, IMagicEffectDataGetter item)
    {
        // A number is there only when the link isn't used
        if (MagicEffectData.HoldsLink(item.Flags) && item.Unused == 0) FormLinkBinaryTranslation.Instance.Write(writer, item.UnknownLink);
        else writer.Write(item.Unused);
    }
}

partial class MagicEffectDataBinaryOverlay
{
    private const int UnusedAt = 0x8;

    public Int32 Unused =>
        MagicEffectData.HoldsLink(Flags) ? 0 : BinaryPrimitives.ReadInt32LittleEndian(_structData.Span.Slice(UnusedAt, 4));

    public IFormLinkGetter<IOblivionMajorRecordGetter> UnknownLink => MagicEffectData.HoldsLink(Flags)
        ? FormLinkBinaryTranslation.Instance.OverlayFactory<IOblivionMajorRecordGetter>(_package, _structData.Span.Slice(UnusedAt, 4))
        : FormLinkGetter<IOblivionMajorRecordGetter>.Null;
}

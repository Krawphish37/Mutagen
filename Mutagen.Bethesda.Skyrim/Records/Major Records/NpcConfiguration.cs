using System.Diagnostics;
using Noggog;
using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Skyrim;

public partial class NpcConfiguration
{
    /// <summary>
    /// Flags for NpcConfiguration
    /// - PcLevelMult is disabled/hidden, as that functionality is exposed via a customizedNpcConfiguration's Level field.
    ///   Instantiate either a NpcLevel or PcLevelMult object to specify what type you want.
    /// </summary>
    [Flags]
    public enum Flag : uint
    {
        Female = 0x0000_0001,
        Essential = 0x0000_0002,
        IsCharGenFacePreset = 0x0000_0004,
        Respawn = 0x0000_0008,
        AutoCalcStats = 0x0000_0010,
        Unique = 0x0000_0020,
        DoesntAffectStealthMeter = 0x0000_0040,
        //PcLevelMult = 0x0000_0080,
        /// <summary>
        /// The NPC has creature sounds of its own (<see cref="NpcSoundTypes"/>): on all 72 installed NPCs with such sounds and on
        /// three more, which are sound templates by name (AudioTemplateWolf, 0A85C7:Skyrim.esm). It says nothing about a
        /// template; what is taken from one is in <see cref="INpcConfigurationGetter.TemplateFlags"/>
        /// </summary>
        HasOwnSounds = 0x0000_0100,
        Protected = 0x0000_0800,
        Summonable = 0x0000_4000,
        DoesNotBleed = 0x0001_0000,
        BleedoutOverride = 0x0004_0000,
        OppositeGenderAnims = 0x0008_0000,
        SimpleActor = 0x0010_0000,
        LoopedScript = 0x0020_0000,
        LoopedAudio = 0x1000_0000,
        IsGhost = 0x2000_0000,
        Invulnerable = 0x8000_0000
    }

    [Flags]
    public enum TemplateFlag
    {
        Traits = 0x0001,
        Stats = 0x0002,
        Factions = 0x0004,
        SpellList = 0x0008,
        AIData = 0x0010,
        AIPackages = 0x0020,
        ModelAnimation = 0x0040,
        BaseData = 0x0080,
        Inventory = 0x0100,
        Script = 0x0200,
        DefPackList = 0x0400,
        AttackData = 0x0800,
        Keywords = 0x1000,
    }

    public ANpcLevel Level { get; set; } = new NpcLevel();
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IANpcLevelGetter INpcConfigurationGetter.Level => Level;
}

partial class NpcConfigurationBinaryCreateTranslation
{
    public const uint PcLevelMultFlag = 0x0000_0080;

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, INpcConfiguration item)
    {
        // Read normally
        var at = ValuePositionRecorder.Here(frame);
        item.Flags = (NpcConfiguration.Flag)frame.ReadUInt32();
        if (at >= 0) ValuePositionRecorder.At(nameof(item.Flags), at, 4, ~(ulong)PcLevelMultFlag & 0xFFFF_FFFF);
    }

    public static partial void FillBinaryLevelCustom(MutagenFrame frame, INpcConfiguration item)
    {
        var at = ValuePositionRecorder.Here(frame);
        if (Enums.HasFlag((uint)item.Flags, PcLevelMultFlag))
        {
            var raw = frame.ReadUInt16();
            float f = (float)raw;
            f /= 1000;
            item.Level = new PcLevelMult()
            {
                LevelMult = f
            };
            if (at >= 0) ValuePositionRecorder.At("Level.LevelMult", at, 2, converted: true);
        }
        else
        {
            item.Level = new NpcLevel()
            {
                Level = frame.ReadInt16()
            };
            if (at >= 0) ValuePositionRecorder.At("Level.Level", at, 2);
        }

        // Clear out PcLevelMult flag, as that information is kept in the field type above
        uint rawFlags = (uint)item.Flags;
        rawFlags &= ~PcLevelMultFlag;
        item.Flags = (NpcConfiguration.Flag)rawFlags;
    }
}

partial class NpcConfigurationBinaryWriteTranslation
{
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, INpcConfigurationGetter item)
    {
        // Add back PcLevelMult flag
        uint raw = (uint)item.Flags;
        switch (item.Level)
        {
            case IPcLevelMultGetter:
                raw |= NpcConfigurationBinaryCreateTranslation.PcLevelMultFlag;
                break;
            case INpcLevelGetter:
                raw &= ~NpcConfigurationBinaryCreateTranslation.PcLevelMultFlag;
                break;
            default:
                throw new NotImplementedException();
        }
        writer.Write(raw);
    }

    public static partial void WriteBinaryLevelCustom(MutagenWriter writer, INpcConfigurationGetter item)
    {
        switch (item.Level)
        {
            case IPcLevelMultGetter levelMult:
                var f = levelMult.LevelMult;
                f *= 1000;
                writer.Write((ushort)FloatBinaryTranslation.RoundToStored(
                    f, levelMult.LevelMult, x => x / 1000d, FloatIntegerType.UShort, nameof(IPcLevelMultGetter.LevelMult)));
                break;
            case INpcLevelGetter level:
                writer.Write(level.Level);
                break;
            default:
                throw new NotImplementedException();
        }
    }
}

partial class NpcConfigurationBinaryOverlay
{
    public IANpcLevelGetter Level => GetLevelCustom(location: 0x8);
    
    public IANpcLevelGetter GetLevelCustom(int location)
    {
        uint rawFlags = BinaryPrimitives.ReadUInt32LittleEndian(_structData);
        if (Enums.HasFlag(rawFlags, NpcConfigurationBinaryCreateTranslation.PcLevelMultFlag))
        {
            var raw = BinaryPrimitives.ReadUInt16LittleEndian(_structData.Slice(location));
            float f = (float)raw;
            f /= 1000;
            return new PcLevelMult()
            {
                LevelMult = f
            };
        }
        else
        {
            return new NpcLevel()
            {
                Level = BinaryPrimitives.ReadInt16LittleEndian(_structData.Slice(location))
            };
        }
    }

    public partial NpcConfiguration.Flag GetFlagsCustom(int location)
    {
        uint rawFlags = BinaryPrimitives.ReadUInt32LittleEndian(_structData);
        // Clear out PcLevelMult flag, as that information is kept in the field type above
        rawFlags &= ~NpcConfigurationBinaryCreateTranslation.PcLevelMultFlag;
        return (NpcConfiguration.Flag)rawFlags;
    }
}
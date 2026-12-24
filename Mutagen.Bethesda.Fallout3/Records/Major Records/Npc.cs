using System.Buffers.Binary;
using System.Drawing;
using Mutagen.Bethesda.Fallout3.Internals;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Fallout3;

public partial class Npc
{
    partial void CustomCtor()
    {
        // Brown, as the game starts a new person and as 2,252 of the 6,958 installed ones have it
        HairColor = StartHairColor;
    }

    internal static Color StartHairColor => Color.FromArgb(0, 0x4B, 0x32, 0x19);

    [Flags]
    public enum MajorFlag
    {
        QuestItem = 0x0000_0400,
        /// <summary>
        /// Dead from the start. The bit is CantWait on cells only: of the 653 people and creatures of both games with it 496 have a
        /// base health of 0, of the 9,449 without it 6
        /// </summary>
        StartsDead = 0x0008_0000,
    }

    [Flags]
    public enum NpcFlag : uint
    {
        Female = 0x0000_0001,
        Essential = 0x0000_0002,
        IsCharGenFacePreset = 0x0000_0004,
        Respawn = 0x0000_0008,
        AutoCalcStats = 0x0000_0010,
        PCLevelMult = 0x0000_0080,
        UseTemplate = 0x0000_0100,
        NoLowLevelProcessing = 0x0000_0200,
        NoBloodSpray = 0x0000_0800,
        NoBloodDecal = 0x0000_1000,
        NoVATSMelee = 0x0010_0000,
        CanBeAllRaces = 0x0040_0000,
        AutocalcService = 0x0080_0000,
        NoKnockdowns = 0x0400_0000,
        NotPushable = 0x0800_0000,
        NoRotatingToHeadTrack = 0x4000_0000,
    }

    [Flags]
    public enum TemplateFlag : ushort
    {
        Traits = 0x0001,
        Stats = 0x0002,
        Factions = 0x0004,
        ActorEffectList = 0x0008,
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

    public enum ImpactMaterial : uint
    {
        Stone = 0,
        Dirt = 1,
        Grass = 2,
        Glass = 3,
        Metal = 4,
        Wood = 5,
        Organic = 6,
        Cloth = 7,
        Water = 8,
        HollowMetal = 9,
        OrganicBug = 10,
        OrganicGlow = 11,
    }
}

// DATA holds health and the seven attributes, 11 bytes. An older form has the skill block in front of them, 14
// bytes (the skill values) or 28 (values, then offsets), and then has no DNAM. The game tells the two apart by
// size alone (TESNPC::Load, case DATA: extra = size - 11; extra bytes are read into the skill block, then health
// and the attributes), so the same is done here. Fallout3.esm has two such NPCs, FFER63Hunter and FFER07DeadGuy.
// A record that is written afresh gets today's form: an 11-byte DATA and a DNAM.
partial class NpcBinaryCreateTranslation
{
    internal const int StatsLength = 11;
    internal const int SkillCount = 14;

    /// <summary>The bytes of DATA that follow the old skill block: health, then the attributes</summary>
    internal static ReadOnlySpan<byte> Stats(ReadOnlySpan<byte> data)
    {
        return data.Slice(Math.Max(0, data.Length - StatsLength));
    }

    /// <summary>The skill block in front of health in an old DATA; null when there is none</summary>
    internal static PlayerSkills? OldSkills(ReadOnlySpan<byte> data)
    {
        var count = Math.Min(data.Length - StatsLength, SkillCount * 2);
        if (count <= 0) return null;
        var ret = new PlayerSkills();
        for (int i = 0; i < count; i++)
        {
            if (i < SkillCount)
            {
                ret.SkillValues[(Skill)i] = data[i];
            }
            else
            {
                ret.SkillOffsets[(Skill)(i - SkillCount)] = data[i];
            }
        }
        return ret;
    }

    internal static int Health(ReadOnlySpan<byte> stats) => stats.Length >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(stats) : default;

    internal static byte Attribute(ReadOnlySpan<byte> stats, int index) => stats.Length > 4 + index ? stats[4 + index] : default;

    public static partial ParseResult FillBinaryDataParseCustom(MutagenFrame frame, INpcInternal item, PreviousParse lastParsed)
    {
        var sub = frame.ReadSubrecordHeader(RecordTypes.DATA);
        var data = frame.ReadSpan(sub.ContentLength);
        if (OldSkills(data) is { } skills)
        {
            item.PlayerSkills = skills;
        }
        var stats = Stats(data);
        item.BaseHealth = Health(stats);
        item.Strength = Attribute(stats, 0);
        item.Perception = Attribute(stats, 1);
        item.Endurance = Attribute(stats, 2);
        item.Charisma = Attribute(stats, 3);
        item.Intelligence = Attribute(stats, 4);
        item.Agility = Attribute(stats, 5);
        item.Luck = Attribute(stats, 6);
        var at = ValuePositionRecorder.Here(frame);
        if (at >= 0) NotePositions(item, at - data.Length, data.Length, stats.Length);
        return (int)Npc_FieldIndex.Luck;
    }

    private static void NotePositions(INpcInternal item, long at, int length, int stats)
    {
        for (int i = 0; i < Math.Min(length - StatsLength, SkillCount * 2); i++)
        {
            ValuePositionRecorder.At(i < SkillCount ? $"PlayerSkills.SkillValues[{(Skill)i}]" : $"PlayerSkills.SkillOffsets[{(Skill)(i - SkillCount)}]", at + i, 1);
        }
        at += length - stats;
        if (stats >= 4) ValuePositionRecorder.At(nameof(item.BaseHealth), at, 4);
        string[] attributes =
        [
            nameof(item.Strength), nameof(item.Perception), nameof(item.Endurance), nameof(item.Charisma),
            nameof(item.Intelligence), nameof(item.Agility), nameof(item.Luck),
        ];
        for (int i = 0; 4 + i < stats && i < attributes.Length; i++)
        {
            ValuePositionRecorder.At(attributes[i], at + 4 + i, 1);
        }
    }

    public static partial void FillBinaryPlayerSkillsCustom(MutagenFrame frame, INpcInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.PlayerSkills));
        item.PlayerSkills = PlayerSkills.CreateFromBinary(frame: frame);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }
}

partial class NpcBinaryWriteTranslation
{
    public static partial void WriteBinaryDataParseCustom(MutagenWriter writer, INpcGetter item)
    {
        using var header = HeaderExport.Subrecord(writer, RecordTypes.DATA);
        writer.Write(item.BaseHealth);
        writer.Write(item.Strength);
        writer.Write(item.Perception);
        writer.Write(item.Endurance);
        writer.Write(item.Charisma);
        writer.Write(item.Intelligence);
        writer.Write(item.Agility);
        writer.Write(item.Luck);
    }

    public static partial void WriteBinaryPlayerSkillsCustom(MutagenWriter writer, INpcGetter item)
    {
        if (item.PlayerSkills is not { } skills) return;
        ((PlayerSkillsBinaryWriteTranslation)((IBinaryItem)skills).BinaryWriteTranslator).Write(
            item: skills,
            writer: writer);
    }
}

partial class NpcBinaryOverlay
{
    private int? _dataLocation;
    private int? _playerSkillsLocation;
    private IPlayerSkillsGetter? _oldSkills;

    private ReadOnlySpan<byte> DataContent => _dataLocation.HasValue
        ? HeaderTranslation.ExtractSubrecordMemory(_recordData, _dataLocation.Value, _package.MetaData.Constants).Span
        : default;

    private ReadOnlySpan<byte> StatsContent => NpcBinaryCreateTranslation.Stats(DataContent);

    // Without a DATA (a bare deleted record) the values a new one starts with, as in the full read
    public Int32 BaseHealth => _dataLocation.HasValue ? NpcBinaryCreateTranslation.Health(StatsContent) : Npc.BaseHealthDefault;
    public Byte Strength => _dataLocation.HasValue ? NpcBinaryCreateTranslation.Attribute(StatsContent, 0) : Npc.StrengthDefault;
    public Byte Perception => _dataLocation.HasValue ? NpcBinaryCreateTranslation.Attribute(StatsContent, 1) : Npc.PerceptionDefault;
    public Byte Endurance => _dataLocation.HasValue ? NpcBinaryCreateTranslation.Attribute(StatsContent, 2) : Npc.EnduranceDefault;
    public Byte Charisma => _dataLocation.HasValue ? NpcBinaryCreateTranslation.Attribute(StatsContent, 3) : Npc.CharismaDefault;
    public Byte Intelligence => _dataLocation.HasValue ? NpcBinaryCreateTranslation.Attribute(StatsContent, 4) : Npc.IntelligenceDefault;
    public Byte Agility => _dataLocation.HasValue ? NpcBinaryCreateTranslation.Attribute(StatsContent, 5) : Npc.AgilityDefault;
    public Byte Luck => _dataLocation.HasValue ? NpcBinaryCreateTranslation.Attribute(StatsContent, 6) : Npc.LuckDefault;

    public partial ParseResult DataParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        _dataLocation = stream.Position - offset;
        return (int)Npc_FieldIndex.Luck;
    }

    partial void PlayerSkillsCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _playerSkillsLocation = stream.Position - offset;
    }

    public partial IPlayerSkillsGetter? GetPlayerSkillsCustom()
    {
        // Where a record has both, the later one counts, as in the full read (and in the game, which reads both into one block)
        if (_playerSkillsLocation.HasValue
            && !(_dataLocation > _playerSkillsLocation && NpcBinaryCreateTranslation.OldSkills(DataContent) != null))
        {
            return PlayerSkillsBinaryOverlay.PlayerSkillsFactory(_recordData.Slice(_playerSkillsLocation.Value), _package);
        }
        if (!_dataLocation.HasValue) return null;
        return _oldSkills ??= NpcBinaryCreateTranslation.OldSkills(DataContent);
    }
}

partial class NpcSetterCommon
{
    private static void HairColorCustomClear(INpc item) => item.HairColor = Npc.StartHairColor;
}

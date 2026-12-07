using System.Buffers.Binary;
using System.Diagnostics;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class Npc
{
    public const string ObjectModificationName = "TESNPC_InstanceData";
    
    [Flags]
    public enum MajorFlag
    {
        // Editor data: set by the Creation Kit on forms it makes itself; the game clears it on load
        EditorGenerated = 0x0040_0000,
        BleedoutOverride = 0x2000_0000
    }
    
    public enum Property
    {
        ActorValue = RecordTypeInts.NACV,
        NpcRaceOverride = RecordTypeInts.NARO,
        AIData = RecordTypeInts.NAID,
        CombatStyle = RecordTypeInts.NCST,
        Enchantment = RecordTypeInts.NENC,
        Faction = RecordTypeInts.NFAC,
        GroupFaction = RecordTypeInts.NGFA,
        Inventory = RecordTypeInts.NINV,
        DisplayName = RecordTypeInts.NNAM,
        Package = RecordTypeInts.NPAC,
        RaceOverride = RecordTypeInts.NRCO,
        VoiceType = RecordTypeInts.NVTP,
        ColorRemappingIndex = RecordTypeInts.NCOL,
        Keyword = RecordTypeInts.NKEY,
        LayeredMaterialSwap = RecordTypeInts.NMSL,
        // The game's name: fHeightMinMax (was MinMaxSize) (C217)
        HeightMinMax = RecordTypeInts.NMMX,
        Perk = RecordTypeInts.NPRK,
        RaceChange = RecordTypeInts.NRCE,
        ReactionRadius = RecordTypeInts.NREA,
        Skin = RecordTypeInts.NSKN,
        Spell = RecordTypeInts.NSPL,
        // The game's name: iXPOffset (was XPOverride) (C217)
        XPOffset = RecordTypeInts.NXPO,
        // Object templates (OBTS) on the record itself store these small ids, not the 4-letter OMOD codes above (xEdit wbObjectModPropertiesNPCEnum).
        TemplateLayeredMaterialSwap = 6,
        // A slot the game keeps with no value, by the game's name (pwDEPRECATED) (C216)
        Deprecated = RecordTypeInts.NMSW,
    }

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
        // Set by the game when the NPC has sound data of its own (CS3H, +CE2490) and cleared when its sounds come
        // from a template (CSCR, +CE23C0)
        HasBaseSoundData = 0x0000_0100,
        CalcForEachTemplate = 0x0000_0200,
        Protected = 0x0000_0800,
        Summonable = 0x0000_4000,
        DoesNotBleed = 0x0001_0000,
        BleedoutOverride = 0x0004_0000,
        OppositeGenderAnims = 0x0008_0000,
        SimpleActor = 0x0010_0000,
        NoActivationOrHellos = 0x0080_0000,
        DiffuseAlphaTest = 0x0100_0000,
        ForcedStartsDead = 0x0200_0000,
        IsGhost = 0x2000_0000,
        IgnoreFriendlyHits = 0x4000_0000,
        Invulnerable = 0x8000_0000
    }

    public enum AggressionType
    {
        Unaggressive,
        Aggressive,
        VeryAggressive,
        Frenzied,
    }

    public enum ConfidenceType
    {
        Cowardly,
        Cautious,
        Average,
        Brave,
        Foolhardy,
    }

    public enum ResponsibilityType
    {
        AnyCrime,
        ViolenceAgainstEnemies,
        PropertyCrimeOnly,
        NoCrime,
    }

    public enum MoodType
    {
        Neutral,
        Angry,
        Fear,
        Happy,
        Sad,
        Surprised,
        Puzzled,
        Disgusted,
    }

    public enum AssistanceType
    {
        HelpsNobody,
        HelpsAllies,
        HelpsFriendsAndAllies,
    }

    [Flags]
    public enum TemplateActorType
    {
        Traits = 0x1,
        Stats = 0x2,
        Factions = 0x4,
        SpellList = 0x8,
        AiData = 0x10,
        AiPackages = 0x20,
        ModelOrAnimation = 0x40,
        BaseData = 0x80,
        Inventory = 0x100,
        Script = 0x200,
        DefPackList = 0x400,
        AttackData = 0x800,
        Keywords = 0x1000,
        ReactionRadius = 0x2000,
        CombatStyle = 0x4000,
    }

    // RDSA Reaction Radius Behavior (xEdit)
    public enum ReactionTypeOption
    {
        Warn = 0,
        WarnAndAttack = 1,
        Attack = 2,
        Curious = 3,
        Flee = 4,
        WarnAndAlarm = 5,
    }

    public enum ReactionTargetOption
    {
        Player = 0,
        Enemies = 1,
        Neutral = 2,
        PlayerNeutralEnemies = 3,
        PlayerNeutral = 4,
        PlayerEnemies = 5,
        EnemiesNeutral = 6,
    }

    [Flags]
    public enum ReactionRadiusFlag : uint
    {
        UseGlobalReactionRadius = 0x0001,
        UseGlobalExitRadius = 0x0002,
        UseGlobalMaxNumberOfTimesToReact = 0x0004,
        UseGlobalMaxHerdMembersToAnimate = 0x0008,
        UseGlobalNumberOfWarningsBeforeAttack = 0x0010,
        ReactionCenterOverride = 0x0020,
        UseLinkedReference = 0x0040,
        UseSpecificReference = 0x0080,
        NumberOfWarningsBeforeAttack = 0x0100,
        WarnTimerOnWarnAttack = 0x0200,
        UseGlobalWarnTimerOnWarnAttack = 0x0400,
        AllReactionBehavior = 0x0800,
        AvoidTarget = 0x1000,
        UseGlobalCoolDownTimer = 0x2000,
        FightBack = 0x4000,
        DisallowThreatBackdown = 0x8000,
    }

    public ANpcLevel Level { get; set; } = new NpcLevel();
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IANpcLevelGetter INpcGetter.Level => Level;

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IFormLinkNullableGetter<IVoiceTypeGetter> IHasVoiceTypeGetter.Voice => Voice;
}

partial class NpcBinaryCreateTranslation
{
    public const uint PcLevelMultFlag = 0x0000_0080;

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, INpcInternal item)
    {
        // Read normally; the PC-level-multiplier bit goes into Level's class (FillBinaryLevelCustom)
        var at = ValuePositionRecorder.Here(frame);
        item.Flags = (Npc.Flag)frame.ReadUInt32();
        if (at >= 0) ValuePositionRecorder.At(nameof(item.Flags), at, 4, ~(ulong)PcLevelMultFlag & 0xFFFF_FFFF);
    }

    public static partial void FillBinaryLevelCustom(MutagenFrame frame, INpcInternal item)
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
            // Stored as thousandths in a uint16, so not as the float it reads as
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
        item.Flags = (Npc.Flag)rawFlags;
    }
}

partial class NpcBinaryWriteTranslation
{
    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, INpcGetter item)
    {
        // Add back PcLevelMult flag
        uint raw = (uint)item.Flags;
        switch (item.Level)
        {
            case IPcLevelMultGetter levelMult:
                raw |= NpcBinaryCreateTranslation.PcLevelMultFlag;
                break;
            case INpcLevelGetter level:
                raw &= ~NpcBinaryCreateTranslation.PcLevelMultFlag;
                break;
            default:
                throw new NotImplementedException();
        }
        writer.Write(raw);
    }

    public static partial void WriteBinaryLevelCustom(MutagenWriter writer, INpcGetter item)
    {
        switch (item.Level)
        {
            case IPcLevelMultGetter levelMult:
                var f = levelMult.LevelMult;
                f *= 1000;
                writer.Write((ushort)Math.Round(f));
                break;
            case INpcLevelGetter level:
                writer.Write(level.Level);
                break;
            default:
                throw new NotImplementedException();
        }
    }
}

partial class NpcBinaryOverlay
{
    private int? _templateLinksLocation;
    private int? _MSDKLocation;
    private int? _MSDVLocation;
    
    #region Level
    private int _LevelLocation => _ACBSLocation!.Value.Min + 0x6;
    public partial IANpcLevelGetter GetLevelCustom();
    public IANpcLevelGetter Level => GetLevelCustom();
    #endregion

    public partial Npc.Flag GetFlagsCustom()
    {
        if (!_ACBSLocation.HasValue) return default;
        uint rawFlags = BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Slice(_FlagsLocation));
        // Clear out PcLevelMult flag, as that information is kept in the field type above
        rawFlags &= ~NpcBinaryCreateTranslation.PcLevelMultFlag;
        return (Npc.Flag)rawFlags;
    }

    public partial IANpcLevelGetter GetLevelCustom()
    {
        if (!_ACBSLocation.HasValue) return new NpcLevel();
        uint rawFlags = BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Slice(_FlagsLocation));
        if (Enums.HasFlag(rawFlags, NpcBinaryCreateTranslation.PcLevelMultFlag))
        {
            var raw = BinaryPrimitives.ReadUInt16LittleEndian(_recordData.Slice(_LevelLocation));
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
                Level = BinaryPrimitives.ReadInt16LittleEndian(_recordData.Slice(_LevelLocation))
            };
        }
    }
}

partial class NpcBinaryCreateTranslation
{
    public static partial ParseResult FillBinarySoundsParseCustom(MutagenFrame frame, INpcInternal item, PreviousParse lastParsed)
    {
        // Entered at the set's first subrecord; the others follow it. The game's loader (+CC51B0) takes them in any
        // order: CS3H the number of sounds, CS3K opens a sound with its keyword, CS3S fills and closes it, CS3F is a
        // flag of the whole set, CS3E ends it.
        var reader = new MutagenFrame(frame.Reader);
        var sounds = item.Sounds ??= new ExtendedList<NpcSound>();
        var itemParams = default(TypedParseParams).ShortCircuit();
        var header = reader.MetaData.Constants.SubConstants.HeaderLength;
        var inList = false;
        void CloseList()
        {
            if (inList && ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
            inList = false;
        }
        void OpenList()
        {
            if (!inList && ValuePositionRecorder.On) ValuePositionRecorder.List(reader, nameof(item.Sounds));
            inList = true;
        }
        while (!reader.Complete && reader.Remaining >= header)
        {
            var type = HeaderTranslation.GetNextRecordType(reader.Reader);
            if (type == RecordTypes.CS3H)
            {
                OpenList();
                var count = reader.ReadSubrecord();
                if (ValuePositionRecorder.On) ValuePositionRecorder.Count(reader, reader.PositionWithOffset - count.TotalLength);
            }
            else if (type == RecordTypes.CS3K || type == RecordTypes.CS3S)
            {
                OpenList();
                var startingPos = reader.Position;
                if (ValuePositionRecorder.On) ValuePositionRecorder.Item(reader, sounds.Count);
                if (NpcSound.TryCreateFromBinary(reader, out var sound, itemParams))
                {
                    sounds.Add(sound);
                    if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
                }
                else if (ValuePositionRecorder.On) ValuePositionRecorder.Drop();
                if (reader.Position == startingPos) break;
            }
            else if (type == RecordTypes.CS3F)
            {
                CloseList();
                if (ValuePositionRecorder.On) ValuePositionRecorder.Field(reader, nameof(item.StopConsciousLoopWhenUnconscious));
                var flag = reader.ReadSubrecord();
                item.StopConsciousLoopWhenUnconscious = flag.Content.Length > 0 && flag.Content[0] != 0;
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
            }
            else if (type == RecordTypes.CS3E)
            {
                CloseList();
                reader.ReadSubrecord();
                break;
            }
            else
            {
                break;
            }
        }
        CloseList();
        return (int)Npc_FieldIndex.StopConsciousLoopWhenUnconscious;
    }
}

partial class NpcBinaryWriteTranslation
{
    public static partial void WriteBinarySoundsParseCustom(MutagenWriter writer, INpcGetter item)
    {
        var sounds = item.Sounds;
        if (sounds == null && !item.StopConsciousLoopWhenUnconscious) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.CS3H))
        {
            writer.Write(sounds?.Count ?? 0);
        }
        if (sounds != null)
        {
            foreach (var sound in sounds)
            {
                // Its keyword (CS3K) when it has one, then the sound (CS3S)
                sound.WriteToBinary(writer);
            }
        }
        // One flag of the whole set, after the sounds
        using (HeaderExport.Subrecord(writer, RecordTypes.CS3F))
        {
            writer.Write(item.StopConsciousLoopWhenUnconscious);
        }
        using (HeaderExport.Subrecord(writer, RecordTypes.CS3E))
        {
        }
    }
}

partial class NpcBinaryOverlay
{
    public IReadOnlyList<INpcSoundGetter>? Sounds { get; private set; }

    public bool StopConsciousLoopWhenUnconscious { get; private set; }

    public partial ParseResult SoundsParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var constants = _package.MetaData.Constants;
        var sounds = Sounds as List<INpcSoundGetter> ?? new List<INpcSoundGetter>();
        Sounds = sounds;
        while (!stream.Complete && stream.Remaining >= constants.SubConstants.HeaderLength)
        {
            var mem = stream.RemainingMemory;
            var sub = constants.Subrecord(mem);
            var type = sub.RecordType;
            if (type == RecordTypes.CS3H)
            {
                stream.Position += sub.TotalLength;
            }
            else if (type == RecordTypes.CS3K || type == RecordTypes.CS3S)
            {
                // A sound: its keyword when it has one, then the sound
                var length = sub.TotalLength;
                if (type == RecordTypes.CS3K && mem.Length >= length + constants.SubConstants.HeaderLength)
                {
                    var next = constants.Subrecord(mem.Slice(length));
                    if (next.RecordType == RecordTypes.CS3S) length += next.TotalLength;
                }
                sounds.Add(NpcSoundBinaryOverlay.NpcSoundFactory(mem.Slice(0, length), _package));
                stream.Position += length;
            }
            else if (type == RecordTypes.CS3F)
            {
                StopConsciousLoopWhenUnconscious = sub.Content.Length > 0 && sub.Content[0] != 0;
                stream.Position += sub.TotalLength;
            }
            else if (type == RecordTypes.CS3E)
            {
                stream.Position += sub.TotalLength;
                break;
            }
            else
            {
                break;
            }
        }
        return (int)Npc_FieldIndex.StopConsciousLoopWhenUnconscious;
    }
}

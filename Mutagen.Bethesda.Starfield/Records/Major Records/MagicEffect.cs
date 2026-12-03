using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Starfield.Internals;

namespace Mutagen.Bethesda.Starfield;

public partial class MagicEffect
{
    [Flags]
    public enum MajorFlag
    {
        NonPlayable = 0x0000_0004,
        GroundPiece = 0x0000_0010,
        HiddenFromLocalMap = 0x0000_0200,
        UsedAsPlatform = 0x0000_0800,
        HasCurrents = 0x0008_0000,
        NavmeshFilter = 0x0400_0000,
        NavmeshBoundingBox = 0x0800_0000,
        NavmeshOnlyCut = 0x1000_0000,
        NavmeshIgnoreErosion = 0x2000_0000,
        NavmeshGround = 0x4000_0000,
    }

    [Flags]
    public enum Flag
    {
        Hostile = 0x0000_0001,
        Recover = 0x0000_0002,
        Detrimental = 0x0000_0004,
        SnapToNavmesh = 0x0000_0008,
        NoHitEvent = 0x0000_0010,
        DynamicRestart = 0x0000_0020,
        AnimateStartStopReaction = 0x0000_0040,
        DispelWithKeywords = 0x0000_0100,
        NoDuration = 0x0000_0200,
        NoMagnitude = 0x0000_0400,
        NoArea = 0x0000_0800,
        FXPersist = 0x0000_1000,
        GoryVisuals = 0x0000_4000,
        HideInUI = 0x0000_8000,
        NoRecast = 0x0002_0000,
        DifficultyAffectsMagnitude = 0x0008_0000,
        DifficultyAffectsDuration = 0x0010_0000,
        PowerAffectsMagnitude = 0x0020_0000,
        PowerAffectsDuration = 0x0040_0000,
        Painless = 0x0400_0000,
        NoHitEffect = 0x0800_0000,
        NoDeathDispel = 0x1000_0000,
    }

    public enum SoundType
    {
        DrawSheathe = 0,
        Charge = 1,
        Ready = 2,
        Release = 3,
        CastLoopConc = 4,
        OnHit = 5,
    }

    /// <summary>
    /// The size of DATA in every file, and the size written: Cast Type and Target Type are one byte each. The game and
    /// the Creation Kit read a DATA of any other size as the alternate form (142 bytes), where the two are four bytes
    /// each and only the low byte is kept.
    /// </summary>
    internal const int DataLength = 136;

    /// <summary>Where Target Type's byte sits in DATA: 101, or 104 in the alternate form</summary>
    internal static int TargetTypeOffset(long dataLength) => dataLength == DataLength ? 101 : 104;

    /// <summary>Where the values after Target Type start in DATA: 102, or 108 in the alternate form</summary>
    internal static int AfterTargetTypeOffset(long dataLength) => dataLength == DataLength ? 102 : 108;
}

partial class MagicEffectBinaryCreateTranslation
{
    public static partial void FillBinaryAssociatedItemCustom(MutagenFrame frame, IMagicEffectInternal item)
    {
        // Skip for now.  Will be parsed by Archetype.
        frame.Position += 4;
    }

    public static AMagicEffectArchetype ReadArchetype(MutagenFrame frame)
    {
        // Jump back and read in association FormKey
        var curPos = frame.Position;
        frame.Position -= 80;
        var associationAt = ValuePositionRecorder.Here(frame);
        FormKey associatedItemKey = FormKeyBinaryTranslation.Instance.Parse(frame);
        frame.Position = curPos;

        // Finish reading archetype
        var typeAt = ValuePositionRecorder.Here(frame);
        MagicEffectArchetype.TypeEnum archetypeEnum = (MagicEffectArchetype.TypeEnum)frame.ReadInt32();
        if (typeAt >= 0)
        {
            // The type picks the class; it is also the archetype's Type. The association sits 80 bytes before it.
            ValuePositionRecorder.At("Archetype.Type", typeAt, 4);
            ValuePositionRecorder.At("Archetype.Association", associationAt, 4);
        }
        AMagicEffectArchetype archetype;
        switch (archetypeEnum)
        {
            case MagicEffectArchetype.TypeEnum.Light:
                archetype = new MagicEffectLightArchetype()
                {
                    Association = associatedItemKey.ToLink<ILightGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Bound:
                archetype = new MagicEffectBoundArchetype()
                {
                    Association = associatedItemKey.ToLink<IBindableEquipmentGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.SummonCreature:
                archetype = new MagicEffectSummonCreatureArchetype()
                {
                    Association = associatedItemKey.ToLink<INpcGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Guide:
                archetype = new MagicEffectGuideArchetype()
                {
                    Association = associatedItemKey.ToLink<IHazardGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.SpawnHazard:
                archetype = new MagicEffectSpawnHazardArchetype()
                {
                    Association = associatedItemKey.ToLink<IHazardGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.PeakValueModifier:
                archetype = new MagicEffectPeakValueModArchetype()
                {
                    Association = associatedItemKey.ToLink<IKeywordGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Cloak:
                archetype = new MagicEffectCloakArchetype()
                {
                    Association = associatedItemKey.ToLink<ISpellGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.EnhanceWeapon:
                archetype = new MagicEffectEnhanceWeaponArchetype()
                {
                    Association = associatedItemKey.ToLink<IObjectEffectGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Immunity:
                archetype = new MagicEffectImmunityModArchetype()
                {
                    Association = associatedItemKey.ToLink<IDamageTypeGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Damage:
                archetype = new MagicEffectDamageTypeModArchetype()
                {
                    Association = associatedItemKey.ToLink<IDamageTypeGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.SummonDuplicate:
                archetype = new MagicEffectSummonDuplicateArchetype()
                {
                    Association = associatedItemKey.ToLink<ISpellGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.GravityWielder:
                archetype = new MagicEffectGravityWielderArchetype()
                {
                    Association = associatedItemKey.ToLink<IGravityWielderEffectDataGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.TrackDamage:
                archetype = new MagicEffectTrackDamageArchetype()
                {
                    Association = associatedItemKey.ToLink<ITrackDamageEffectDataGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Calm:
            case MagicEffectArchetype.TypeEnum.Frenzy:
                archetype = new MagicEffectArchetype(archetypeEnum)
                {
                    Association = associatedItemKey.ToLink<IStarfieldMajorRecordGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Invisibility:
                archetype = new MagicEffectArchetype(archetypeEnum)
                {
                    Association = associatedItemKey.ToLink<IStarfieldMajorRecordGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Paralysis:
                archetype = new MagicEffectArchetype(archetypeEnum)
                {
                    Association = associatedItemKey.ToLink<IStarfieldMajorRecordGetter>()
                };
                break;
            case MagicEffectArchetype.TypeEnum.Demoralize:
            case MagicEffectArchetype.TypeEnum.TurnUndead:
            case MagicEffectArchetype.TypeEnum.Rally:
            case MagicEffectArchetype.TypeEnum.Banish:
                archetype = new MagicEffectArchetype(archetypeEnum)
                {
                    Association = associatedItemKey.ToLink<IStarfieldMajorRecordGetter>()
                };
                break;
            default:
                archetype = new MagicEffectArchetype(archetypeEnum)
                {
                    Association = associatedItemKey.ToLink<IStarfieldMajorRecordGetter>()
                };
                break;
        }
        return archetype;
    }

    public static partial void FillBinaryArchetypeCustom(MutagenFrame frame, IMagicEffectInternal item)
    {
        item.Archetype = ReadArchetype(frame);
    }

    public static partial void FillBinaryTargetTypeParseCustom(MutagenFrame frame, IMagicEffectInternal item)
    {
        // The frame is DATA's content, and the generated reader has just read Cast Type's (low) byte at 100
        var dataLength = frame.TotalLength;
        var start = frame.FinalLocation - dataLength;
        var targetTypeAt = start + MagicEffect.TargetTypeOffset(dataLength);
        var after = start + MagicEffect.AfterTargetTypeOffset(dataLength);
        if (after > frame.FinalLocation)
        {
            frame.Position = frame.FinalLocation;
            return;
        }
        frame.Position = targetTypeAt;
        if (ValuePositionRecorder.On) ValuePositionRecorder.Field(frame, nameof(item.TargetType));
        item.TargetType = (TargetType)frame.ReadUInt8();
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        frame.Position = after;
    }
}

partial class MagicEffectBinaryWriteTranslation
{
    public static partial void WriteBinaryArchetypeCustom(MutagenWriter writer, IMagicEffectGetter item)
    {
        writer.Write((int)item.Archetype.Type);
    }

    public static partial void WriteBinaryAssociatedItemCustom(MutagenWriter writer, IMagicEffectGetter item)
    {
        FormKeyBinaryTranslation.Instance.Write(writer, item.Archetype.AssociationKey);
    }

    public static partial void WriteBinaryTargetTypeParseCustom(MutagenWriter writer, IMagicEffectGetter item)
    {
        // Always the 136-byte form: one byte
        writer.Write((byte)item.TargetType);
    }
}

partial class MagicEffectBinaryOverlay
{
    private int _dataLength = MagicEffect.DataLength;

    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        // The values after Target Type sit six bytes later in the alternate form of DATA, so its size is needed before
        // the first of them is read
        var data = RecordSpanExtensions.TryFindSubrecord(
            stream.RemainingMemory.Slice(0, finalPos - stream.Position),
            _package.MetaData.Constants,
            RecordTypes.DATA);
        if (data is not { } pin) return;
        _dataLength = pin.ContentLength;
        TargetTypeParseEndingPos = (stream.Position - offset) + pin.Location + pin.HeaderLength + MagicEffect.AfterTargetTypeOffset(_dataLength);
    }

    public TargetType TargetType
    {
        get
        {
            if (!_DATALocation.HasValue) return default;
            var loc = _DATALocation.Value.Min + MagicEffect.TargetTypeOffset(_dataLength);
            // As the generated values: unset when DATA is too short to hold it
            return _DATALocation.Value.Min + _dataLength > loc ? (TargetType)_recordData.Span[loc] : default;
        }
    }

    public partial IAMagicEffectArchetypeGetter GetArchetypeCustom()
    {
        if (!_DATALocation.HasValue) return new MagicEffectArchetype();
        var frame = new MutagenFrame(new MutagenMemoryReadStream(_recordData, _package.MetaData))
        {
            Position = _ArchetypeLocation
        };
        return MagicEffectBinaryCreateTranslation.ReadArchetype(frame);
    }
}
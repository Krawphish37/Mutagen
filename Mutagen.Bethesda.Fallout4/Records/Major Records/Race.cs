using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using System.Buffers.Binary;
using Noggog;
using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Fallout4;

public partial class Race
{
    public bool ExportingExtraNam2 { get; set; }

    [Flags]
    public enum Flag : ulong
    {
        Playable = 0x0000_0001,
        FaceGenHead = 0x0000_0002,
        Child = 0x0000_0004,
        TiltFrontBack = 0x0000_0008,
        TiltLeftRight = 0x0000_0010,
        NoShadow = 0x0000_0020,
        Swims = 0x0000_0040,
        Flies = 0x0000_0080,
        Walks = 0x0000_0100,
        Immobile = 0x0000_0200,
        NotPunishable = 0x0000_0400,
        NoCombatInWater = 0x0000_0800,
        NoRotatingToHeadTrack = 0x0000_1000,
        DontShowBloodSpray = 0x0000_2000,
        DontShowBloodDecal = 0x0000_4000,
        UsesHeadTrackAnims = 0x0000_8000,
        SpellsAlignWithMagicNode = 0x0001_0000,
        UseWorldRaycastsForFootIK = 0x0002_0000,
        AllowRagdollCollision = 0x0004_0000,
        RegenHpInCombat = 0x0008_0000,
        CantOpenDoors = 0x0010_0000,
        AllowPcDialog = 0x0020_0000,
        NoKnockdowns = 0x0040_0000,
        AllowPickpocket = 0x0080_0000,
        AlwaysUseProxyController = 0x0100_0000,
        DontShowWeaponBlood = 0x0200_0000,
        OverlayHeadPartList = 0x0400_0000,
        OverrideHeadPartList = 0x0800_0000,
        CanPickupItems = 0x1000_0000,
        AllowMultipleMembraneShaders = 0x2000_0000,
        CanDualWield = 0x4000_0000,
        AvoidsRoads = 0x8000_0000,
        UseAdvancedAvoidance = 0x0000_0001_0000_0000,
        NonHostile = 0x0000_0002_0000_0000,
        Floats = 0x0000_0004_0000_0000,
        HeadAxisBit0 = 0x0000_0020_0000_0000,
        HeadAxisBit1 = 0x0000_0040_0000_0000,
        CanMeleeWhenKnockedDown = 0x0000_0080_0000_0000,
        UseIdleChatterDuringCombat = 0x0000_0100_0000_0000,
        Ungendered = 0x0000_0200_0000_0000,
        CanMoveWhenKnockedDown = 0x0000_0400_0000_0000,
        UseLargeActorPathing = 0x0000_0800_0000_0000,
        UseSubsegmentedDamage = 0x0000_1000_0000_0000,
        FlightDeferKill = 0x0000_2000_0000_0000,
        FlightAllowProceduralCrashLand = 0x0000_8000_0000_0000,
        DisableWeaponCulling = 0x0001_0000_0000_0000,
        UseOptimalSpeeds = 0x0002_0000_0000_0000,
        HasFacialRig = 0x0004_0000_0000_0000,
        CanUseCrippledLimbs = 0x0008_0000_0000_0000,
        UseQuadrupedController = 0x0010_0000_0000_0000,
        LowPriorityPushable = 0x0020_0000_0000_0000,
        CannotUsePlayableItems = 0x0040_0000_0000_0000
    }

    partial void CustomCtor()
    {      
        FillBipedObjects(this.BipedObjects);

        // As the game starts a new race. No installed one has a height of 0, or slot 0 for both head and hair, which Unknown
        // holds: what is worn on slot 0, the hat, would hide the whole face
        Height = StartHeight;
        DefaultWeight = StartWeight;
        Unknown = NoHeadAndHairSlots;
    }

    internal static void FillBipedObjects(IDictionary<BipedObject, BipedObjectData> bipedObjects)
    {
        for (int key = 0; key < 32; ++key)
        {
            bipedObjects[(BipedObject)key] = new BipedObjectData();
        }
    }

    internal static GenderedItem<float> StartHeight => new(1, 1);

    internal static GenderedItem<RaceWeight> StartWeight
    {
        get
        {
            return new GenderedItem<RaceWeight>(EvenWeight(), EvenWeight());
            static RaceWeight EvenWeight() => new() { Thin = 1 / 3f, Muscular = 1 / 3f, Fat = 1 / 3f };
        }
    }

    internal static byte[] NoHeadAndHairSlots => [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
}

partial class RaceSetterCommon
{
    private static void BipedObjectsCustomClear(IRace item) => Race.FillBipedObjects(item.BipedObjects);

    private static void HeightCustomClear(IRace item) => item.Height = Race.StartHeight;

    private static void DefaultWeightCustomClear(IRace item) => item.DefaultWeight = Race.StartWeight;

    private static void UnknownCustomClear(IRace item) => item.Unknown = Race.NoHeadAndHairSlots;
}

public partial interface IRace
{
    new bool ExportingExtraNam2 { get; set; }
}

public partial interface IRaceGetter
{
    bool ExportingExtraNam2 { get; }
}

partial class RaceBinaryCreateTranslation
{
    public const int NumBipedObjectNames = 32;

    public static partial void FillBinaryExtraNAM2Custom(MutagenFrame frame, IRaceInternal item)
    {
        if (frame.Complete) return;
        if (frame.TryGetSubrecordHeader(RecordTypes.NAM2, out var subHeader))
        {
            item.ExportingExtraNam2 = true;
            frame.Position += subHeader.TotalLength;
        }
    }

    public static partial void FillBinaryBipedObjectsCustom(MutagenFrame frame, IRaceInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.BipedObjects));
        FillBinaryBipedObjectsDictionary(frame, item.FormVersion, item.BipedObjects);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static void FillBinaryBipedObjectsDictionary(IMutagenReadStream frame,
        int formVersion,
        IDictionary<BipedObject, BipedObjectData> dict)
    {
        for (int i = 0; i < NumBipedObjectNames; i++)
        {
            var data = new BipedObjectData();
            dict[(BipedObject)i] = data;
            var at = ValuePositionRecorder.Here(frame);
            var subFrame = frame.ReadSubrecord();
            if (subFrame.RecordType != RecordTypes.NAME)
            {
                throw new ArgumentException($"Unexpected record type: {subFrame.RecordType} != {RecordTypes.NAME}.  Race.NAME is expected to come in a set of {NumBipedObjectNames}, exactly.");
            }

            data.Name = subFrame.AsString(frame.MetaData.Encodings.NonTranslated);
            if (at >= 0) ValuePositionRecorder.At($"[{(BipedObject)i}].Name", at + subFrame.HeaderLength, subFrame.ContentLength);
        }

        var content = frame.ReadSubrecord(RecordTypes.RBPC).Content;
        var rbpcAt = ValuePositionRecorder.Here(frame);
        if (rbpcAt >= 0) rbpcAt -= content.Length;
        for (int i = 0; i < NumBipedObjectNames; i++)
        {
            if (rbpcAt >= 0) ValuePositionRecorder.At($"[{(BipedObject)i}].Conditions", rbpcAt + 4 * i, 4, converted: formVersion < 78);
            FormLink<IActorValueInformationGetter> link;
            if (formVersion < 78)
            {
                link = frame.MetaData.RecordInfoCache!.GetNthFormKey<IActorValueInformationGetter>(BinaryPrimitives.ReadInt32LittleEndian(content));
            }
            else
            {
                link = FormKeyBinaryTranslation.Instance.Parse(content, frame.MetaData.MasterReferences);
            }

            dict[(BipedObject)i].Conditions = link;
            content = content.Slice(4);
        }
    }

    public static partial ParseResult FillBinaryFaceFxPhonemesListingParsingCustom(MutagenFrame frame, IRaceInternal item, PreviousParse lastParsed) => FaceFxPhonemesBinaryCreateTranslation.ParseFaceFxPhonemes(frame, item.FaceFxPhonemes);

    public static partial ParseResult FillBinaryFaceFxPhonemesRawParsingCustom(MutagenFrame frame, IRaceInternal item, PreviousParse lastParsed) => FaceFxPhonemesBinaryCreateTranslation.ParseFaceFxPhonemes(frame, item.FaceFxPhonemes);

    public static partial void FillBinaryMorphValuesCustom(MutagenFrame frame, IRaceInternal item, PreviousParse lastParsed)
    {
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.MorphValues));
        item.MorphValues.SetTo(
            Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<MorphValue>.Instance.Parse(
                reader: frame.SpawnAll(),
                triggeringRecord: MorphValue_Registration.TriggerSpecs,
                transl: MorphValue.TryCreateFromBinary));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
    }

    public static partial ParseResult FillBinaryBoneDataParseCustom(MutagenFrame frame, IRaceInternal item, PreviousParse lastParsed)
    {
        var genderFrame = frame.ReadSubrecord(RecordTypes.BSMP);
                
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, $"{nameof(item.BoneData)}.{(genderFrame.AsInt32() == 0 ? nameof(item.BoneData.Male) : nameof(item.BoneData.Female))}");
        ExtendedList<Bone> list = Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<Bone>.Instance.Parse(
            reader: frame.SpawnAll(),
            triggeringRecord: Bone_Registration.TriggerSpecs,
            transl: Bone.TryCreateFromBinary);
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        if (genderFrame.AsInt32() == 0)
        {
            item.BoneData.Male = list;
        }
        else
        {
            item.BoneData.Female = list;
        }
        return null;
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IRaceInternal item)
    {
        var at = ValuePositionRecorder.Here(frame);
        item.Flags = EnumBinaryTranslation<Race.Flag, MutagenFrame, MutagenWriter>.Instance.Parse(
            reader: frame,
            length: 4);
        ValuePositionRecorder.Value(frame, nameof(item.Flags), at);
    }

    public static partial void FillBinaryFlags2Custom(MutagenFrame frame, IRaceInternal item)
    {
        // Clear out upper flags
        item.Flags &= ((Race.Flag)0x00000000FFFFFFFF);

        // Set upper flags
        var at = ValuePositionRecorder.Here(frame);
        ulong flags2 = frame.ReadUInt32();
        flags2 <<= 32;
        item.Flags |= ((Race.Flag)flags2);
        // The upper half of the flags alone
        ValuePositionRecorder.Value(frame, nameof(item.Flags), at, converted: true);
    }
}

partial class RaceBinaryOverlay
{
    public bool ExportingExtraNam2 { get; private set; }

    private int? _faceFxPhonemesLoc;
    public IFaceFxPhonemesGetter FaceFxPhonemes => GetFaceFx();

    private IReadOnlyDictionary<BipedObject, IBipedObjectDataGetter>? _bipedObjects;
    public IReadOnlyDictionary<BipedObject, IBipedObjectDataGetter> BipedObjects => _bipedObjects ??= GetDefaultBipedObjects();

    private static IReadOnlyDictionary<BipedObject, IBipedObjectDataGetter> GetDefaultBipedObjects()
    {
        // Mirror the mutable class, which fills every biped object slot on construction
        var dict = new Dictionary<BipedObject, BipedObjectData>();
        for (int i = 0; i < RaceBinaryCreateTranslation.NumBipedObjectNames; i++)
        {
            dict[(BipedObject)i] = new BipedObjectData();
        }
        return dict.Covariant<BipedObject, BipedObjectData, IBipedObjectDataGetter>();
    }

    private GenderedItem<IReadOnlyList<IBoneGetter>?>? _boneData;
    public IGenderedItemGetter<IReadOnlyList<IBoneGetter>?> BoneData => _boneData ?? new GenderedItem<IReadOnlyList<IBoneGetter>?>(null, null);

    public IReadOnlyList<IMorphValueGetter> MorphValues { get; private set; } = [];

    partial void ExtraNAM2CustomParse(OverlayStream stream, int offset)
    {
    }

    public partial ParseResult BoneDataParseCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        var genderFrame = stream.ReadSubrecord(RecordTypes.BSMP);
        _boneData ??= new GenderedItem<IReadOnlyList<IBoneGetter>?>(null, null);
        IReadOnlyList<IBoneGetter> list = this.ParseRepeatedTypelessSubrecord(
            stream: stream,
            translationParams: null,
            trigger: Bone_Registration.TriggerSpecs,
            factory: BoneBinaryOverlay.BoneFactory);
        if (genderFrame.AsInt32() == 0)
        {
            _boneData.Male = list;
        }
        else
        {
            _boneData.Female = list;
        }
        return null;
    }

    public partial Race.Flag GetFlagsCustom()
    {
        if (!_DATALocation.HasValue) return default;
        var flag = (Race.Flag)BinaryPrimitives.ReadInt32LittleEndian(_recordData.Span.Slice(_FlagsLocation, 4));

        // Clear out upper flags
        flag &= ((Race.Flag)0x00000000FFFFFFFF);

        // Set upper flags
        ulong flags2 = BinaryPrimitives.ReadUInt32LittleEndian(_recordData.Span.Slice(_Flags2Location, 4));
        flags2 <<= 32;
        flag |= ((Race.Flag)flags2);
        return flag;
    }

    private void BipedObjectsCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        var dict = new Dictionary<BipedObject, BipedObjectData>();
        RaceBinaryCreateTranslation.FillBinaryBipedObjectsDictionary(stream, FormVersion, dict);
        _bipedObjects = dict.Covariant<BipedObject, BipedObjectData, IBipedObjectDataGetter>();
    }

    public partial ParseResult FaceFxPhonemesListingParsingCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        FaceFxPhonemesRawParsingCustomParse(stream, offset, lastParsed);
        return null;
    }

    public partial ParseResult FaceFxPhonemesRawParsingCustomParse(OverlayStream stream, int offset, PreviousParse lastParsed)
    {
        if (_faceFxPhonemesLoc == null)
        {
            _faceFxPhonemesLoc = (ushort)(stream.Position - offset);
        }
        PluginUtilityTranslation.SkipPastAll(stream, _package.MetaData.Constants, RecordTypes.PHTN);
        PluginUtilityTranslation.SkipPastAll(stream, _package.MetaData.Constants, RecordTypes.PHWT);
        return null;
    }

    private FaceFxPhonemes GetFaceFx()
    {
        var ret = new FaceFxPhonemes();
        if (_faceFxPhonemesLoc == null) return ret;
        var frame = new MutagenFrame(new MutagenMemoryReadStream(_recordData.Slice(_faceFxPhonemesLoc.Value), _package.MetaData));
        try
        {
            FaceFxPhonemesBinaryCreateTranslation.ParseFaceFxPhonemes(frame, ret);
        }
        catch (Exception ex)
            when (MalformedDataException.RecordEnded(ex, frame.Position, frame.Reader.Length, RecordTypes.PHTN, _package.MetaData.Constants) is { } ended)
        {
            // Read when asked for, outside the record's own read: a record that ends inside the phonemes is refused here
            throw ended;
        }
        return ret;
    }

    partial void MorphValuesCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        this.MorphValues = this.ParseRepeatedTypelessSubrecord<IMorphValueGetter>(
            stream: stream,
            translationParams: null,
            trigger: MorphValue_Registration.TriggerSpecs,
            factory: MorphValueBinaryOverlay.MorphValueFactory);
    }
}

partial class RaceBinaryWriteTranslation
{
    public static partial void WriteBinaryExtraNAM2Custom(MutagenWriter writer, IRaceGetter item)
    {
        if (item.ExportingExtraNam2)
        {
            using var header = HeaderExport.Subrecord(writer, RecordTypes.NAM2);
        }
    }

    public static partial void WriteBinaryBipedObjectsCustom(MutagenWriter writer, IRaceGetter item)
    {
        var bipedObjs = item.BipedObjects;
        for (int i = 0; i < RaceBinaryCreateTranslation.NumBipedObjectNames; i++)
        {
            using var name = HeaderExport.Subrecord(writer, RecordTypes.NAME);
            StringBinaryTranslation.Instance.Write(writer, bipedObjs.GetValueOrDefault((BipedObject)i)?.Name ?? string.Empty, StringBinaryType.NullTerminate);
        }
                
        using var rbpc = HeaderExport.Subrecord(writer, RecordTypes.RBPC);
        // Not for the comparison with a blank record: a deleted one that holds nothing needs no numbers
        if (item.FormVersion < 78 && !writer.MetaData.ComparesContent)
        {
            var dict = new Dictionary<FormKey, int>();
            for (int i = 0; i < RaceBinaryCreateTranslation.NumBipedObjectNames; i++)
            {
                dict[writer.MetaData.RecordInfoCache!.GetNthFormKey<IActorValueInformationGetter>(i)] = i;
            }

            for (int i = 0; i < RaceBinaryCreateTranslation.NumBipedObjectNames; i++)
            {
                var cond = bipedObjs.GetValueOrDefault((BipedObject)i)?.Conditions ?? FormLinkGetter<IActorValueInformationGetter>.Null;
                writer.Write(dict[cond.FormKey]);
            }
        }
        else
        {
            for (int i = 0; i < RaceBinaryCreateTranslation.NumBipedObjectNames; i++)
            {
                FormLinkBinaryTranslation.Instance.Write(writer, bipedObjs.GetValueOrDefault((BipedObject)i)?.Conditions ?? FormLinkGetter<IActorValueInformationGetter>.Null);
            }
        }
    }

    public static partial void WriteBinaryBoneDataParseCustom(MutagenWriter writer, IRaceGetter item)
    {
        var bones = item.BoneData;
        WriteBinaryBoneDataParseCustom(writer, bones.Male, 0);
        WriteBinaryBoneDataParseCustom(writer, bones.Female, 1);
    }

    private static void WriteBinaryBoneDataParseCustom(MutagenWriter writer, IReadOnlyList<IBoneGetter>? bones, int genderInt)
    {
        if (bones == null) return;
        using (HeaderExport.Subrecord(writer, RecordTypes.BSMP))
        {
            writer.Write(genderInt);
        }
        // The game reads two kinds from the one list: the bones' scales (9 numbers), and behind BMMP their ranges (4 numbers). So
        // the marker is written from the list, whichever bone was read with it: behind the last scale, when there are ranges, with
        // the sex as its number. So it is in all 54 lists with ranges (HumanRace, 013746:Fallout4.esm); the other 25 have no marker
        WriteBones(range: false);
        if (bones.Any(IsRange) || bones.Any(x => x.BMMP.HasValue))
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.BMMP))
            {
                writer.Write(genderInt);
            }
        }
        WriteBones(range: true);

        static bool IsRange(IBoneGetter bone) => bone.Values?.Count == 4;

        void WriteBones(bool range)
        {
            foreach (var bone in bones)
            {
                if (IsRange(bone) != range) continue;
                var item = bone;
                if (item.BMMP.HasValue)
                {
                    var unmarked = item.DeepCopy();
                    unmarked.BMMP = null;
                    item = unmarked;
                }
                ((BoneBinaryWriteTranslation)((IBinaryItem)item).BinaryWriteTranslator).Write(
                    item: item,
                    writer: writer,
                    translationParams: default);
            }
        }
    }

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IRaceGetter item)
    {
        EnumBinaryTranslation<Race.Flag, MutagenFrame, MutagenWriter>.Instance.Write(
            writer,
            item.Flags,
            length: 4);
    }

    public static partial void WriteBinaryFlags2Custom(MutagenWriter writer, IRaceGetter item)
    {
        ulong flags = (ulong)item.Flags;
        flags >>= 32;
        writer.Write((uint)flags);
    }

    public static partial void WriteBinaryFaceFxPhonemesListingParsingCustom(MutagenWriter writer, IRaceGetter item) => FaceFxPhonemesBinaryWriteTranslation.WriteFaceFxPhonemes(writer, item.FaceFxPhonemes);

    public static partial void WriteBinaryFaceFxPhonemesRawParsingCustom(MutagenWriter writer, IRaceGetter item)
    {
        // Handled by Listing section
    }

    public static partial void WriteBinaryMorphValuesCustom(MutagenWriter writer, IRaceGetter item)
    {
        var morphs = item.MorphValues;
        if (morphs.Count == 0) return;
                
        Mutagen.Bethesda.Plugins.Binary.Translations.ListBinaryTranslation<IMorphValueGetter>.Instance.Write(
            writer: writer,
            items: morphs,
            transl: (MutagenWriter subWriter, IMorphValueGetter subItem, TypedWriteParams conv) =>
            {
                var Item = subItem;
                ((MorphValueBinaryWriteTranslation)((IBinaryItem)Item).BinaryWriteTranslator).Write(
                    item: Item,
                    writer: subWriter,
                    translationParams: conv);
            });
    }
}
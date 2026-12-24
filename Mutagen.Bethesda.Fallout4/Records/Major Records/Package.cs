using Mutagen.Bethesda.Fallout4.Internals;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace Mutagen.Bethesda.Fallout4;

partial class Package
{
    public enum Types
    {
        Package = 18,
        PackageTemplate = 19
    }

    [Flags]
    public enum Flag : uint
    {
        OffersServices = 0x0000_0001,
        MustComplete = 0x0000_0004,
        MaintainSpeedAtGoal = 0x0000_0008,
        TreatAsPlayerFollower = 0x0000_0010,
        UnlockDoorsAtPackageStart = 0x0000_0040,
        UnlockDoorsAtPackageEnd = 0x0000_0080,
        RequestBlockIdles = 0x0000_0100,
        ContinueIfPcNear = 0x0000_0200,
        OncePerDay = 0x0000_0400,
        SkipLoadIntoFurniture = 0x0000_1000,
        PreferredSpeed = 0x0000_2000,
        AlwaysSneak = 0x0002_0000,
        AllowSwimming = 0x0004_0000,
        IgnoreCombat = 0x0010_0000,
        WeaponsUnequipped = 0x0020_0000,
        WeaponDrawn = 0x0080_0000,
        NoCombatAlert = 0x0800_0000,
        WearSleepOutfit = 0x2000_0000
    }

    public enum Interrupt
    {
        None,
        Spectator,
        ObserveDead,
        GuardWarn,
        Combat,
        CommandTravel,
        CommandActivate,
        LeaveWorkstation,
    }

    public enum Speed
    {
        Walk,
        Jog,
        Run,
        FastWalk,
    }

    [Flags]
    public enum InterruptFlag
    {
        HellosToPlayer = 0x0001,
        RandomConversations = 0x0002,
        ObserveCombatBehavior = 0x0004,
        GreetCorpseBehavior = 0x0008,
        ReactionToPlayerActions = 0x0010,
        FriendlyFireComments = 0x0020,
        AggroRadiusBehavior = 0x0040,
        AllowIdleChatter = 0x0080,
        WorldInteractions = 0x0200,
        OffForImportantScene = 0x0400,
    }

    public enum DayOfWeek
    {
        Sunday = 0,
        Monday = 1,
        Tuesday = 2,
        Wednesday = 3,
        Thursday = 4,
        Friday = 5,
        Saturday = 6,
        Weekdays = 7,
        Weekends = 8,
        MondayWednesdayFriday = 9,
        TuesdayThursday = 10,
        Any = 255,
    }
}

partial class PackageBinaryCreateTranslation
{
    public const string BoolKey = "Bool";
    public const string FloatKey = "Float";
    public const string IntKey = "Int";
    public const string LocationKey = "Location";
    public const string SingleRefKey = "SingleRef";
    public const string TargetSelectorKey = "TargetSelector";
    public const string TopicKey = "Topic";
    public const string ObjectListKey = "ObjectList";

    public static partial void FillBinaryPackageTemplateCustom(MutagenFrame frame, IPackageInternal item, PreviousParse lastParsed)
    {
        var at = ValuePositionRecorder.Here(frame);
        var pkcuRecord = frame.ReadSubrecord();
        if (pkcuRecord.Content.Length != 12)
        {
            throw new ArgumentException();
        }
        var dataCount = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(pkcuRecord.Content));
        item.PackageTemplate.FormKey = FormKeyBinaryTranslation.Instance.Parse(pkcuRecord.Content.Slice(4, 4), frame.MetaData.MasterReferences);
        item.DataInputVersion = BinaryPrimitives.ReadInt32LittleEndian(pkcuRecord.Content.Slice(8));
        if (at >= 0)
        {
            at += pkcuRecord.HeaderLength;
            ValuePositionRecorder.At(nameof(item.PackageTemplate), at + 4, 4);
            ValuePositionRecorder.At(nameof(item.DataInputVersion), at + 8, 4);
            ValuePositionRecorder.List(frame, nameof(item.Data));
        }

        FillPackageData(frame.Reader, dataCount, item.Data);
        if (at >= 0) ValuePositionRecorder.End(frame);
    }

    public static void FillPackageData(IMutagenReadStream stream, int expectedCount, IDictionary<byte, APackageData> data)
    {
        // Retrieve the expected types, then skip rest of data
        var valuesPosition = stream.Position;
        var types = new List<string>(expectedCount);
        List<(long Start, int Length)>? typeAts = ValuePositionRecorder.On ? new(expectedCount) : null;
        while (stream.TryReadSubrecord(out var subRecord))
        {
            switch (subRecord.RecordTypeInt)
            {
                case RecordTypeInts.ANAM:
                    types.Add(BinaryStringUtility.ProcessWholeToZString(subRecord.Content, stream.MetaData.Encodings.NonTranslated));
                    typeAts?.Add((ValuePositionRecorder.Pos(stream) - subRecord.TotalLength + subRecord.HeaderLength, subRecord.ContentLength));
                    break;
                case RecordTypeInts.CNAM:
                case RecordTypeInts.BNAM:
                case RecordTypeInts.TPIC:
                case RecordTypeInts.PTDA:
                case RecordTypeInts.PDTO:
                case RecordTypeInts.PLDT:
                    // Skip
                    break;
                default:
                    stream.Position -= subRecord.TotalLength;
                    goto done_types;
            }
        }
    done_types:

        // Parse package data
        APackageData? lastPackage = null;
        int itemIndex = 0;
        var packages = new List<APackageData>(expectedCount);
        var keys = new List<byte>(expectedCount);
        while (stream.TryGetSubrecord(out var subRecord))
        {
            var subAt = ValuePositionRecorder.Here(stream);
            switch (subRecord.RecordTypeInt)
            {
                case RecordTypeInts.UNAM:
                    var index = subRecord.Content[0];
                    keys.Add(index);
                    var typeIndex = -1;
                    lastPackage = data.GetOrAdd<byte, APackageData>(
                        index,
                        () =>
                        {
                            typeIndex = itemIndex;
                            return (types[itemIndex++]) switch
                            {
                                IntKey => new PackageDataInt(),
                                FloatKey => new PackageDataFloat(),
                                BoolKey => new PackageDataBool(),
                                LocationKey => new PackageDataLocation(),
                                SingleRefKey => new
                                    PackageDataTarget()
                                {
                                    Type = PackageDataTarget.Types.SingleRef
                                },
                                TargetSelectorKey => new PackageDataTarget()
                                {
                                    Type = PackageDataTarget.Types.Target
                                },
                                TopicKey => new PackageDataTopic(),
                                ObjectListKey => new PackageDataObjectList(),
                                _ => throw new NotImplementedException(),
                            };
                        });
                    packages.Add(lastPackage);
                    if (subAt >= 0 && typeIndex >= 0)
                    {
                        ValuePositionRecorder.KeyAt($"[{index}]", subAt + subRecord.HeaderLength, 1);
                        if (lastPackage is PackageDataTarget && typeAts != null && typeIndex < typeAts.Count)
                        {
                            var (typeStart, typeLength) = typeAts[typeIndex];
                            ValuePositionRecorder.At($"[{index}].{nameof(PackageDataTarget.Type)}", typeStart, typeLength, converted: true);
                        }
                    }
                    break;
                case RecordTypeInts.BNAM:
                    if (lastPackage == null)
                    {
                        throw new ArgumentException("Package name came before index");
                    }
                    lastPackage.Name = BinaryStringUtility.ProcessWholeToZString(subRecord.Content, stream.MetaData.Encodings.NonTranslated);
                    if (subAt >= 0) ValuePositionRecorder.At($"[{keys[^1]}].Name", subAt + subRecord.HeaderLength, subRecord.ContentLength);
                    break;
                case RecordTypeInts.PNAM:
                    if (lastPackage == null)
                    {
                        throw new ArgumentException("Package flags came before index");
                    }
                    lastPackage.Flags = (APackageData.Flag)BinaryPrimitives.ReadInt32LittleEndian(subRecord.Content);
                    if (subAt >= 0) ValuePositionRecorder.At($"[{keys[^1]}].Flags", subAt + subRecord.HeaderLength, subRecord.ContentLength);
                    break;
                default:
                    goto done_indexes;
            }
            stream.Position += subRecord.TotalLength;
        }
    done_indexes:
        var actualCount = packages.Count;

        // Mark end for later
        var end = stream.Position;

        // parse package data input values
        stream.Position = valuesPosition;
        itemIndex = -1;
        lastPackage = null;
        string key = "";
        while (itemIndex < actualCount)
        {
            if (!stream.TryGetSubrecord(out var subRecord)) break;
            var subAt = ValuePositionRecorder.Here(stream);
            var contentAt = subAt >= 0 ? subAt + subRecord.HeaderLength : -1;
            switch (subRecord.RecordTypeInt)
            {
                case RecordTypeInts.ANAM:
                    if (itemIndex + 1 >= packages.Count)
                    {
                        // The values hold more inputs than the indexes (UNAM) that follow them name
                        throw new MalformedDataException(
                            $"Package data: input {itemIndex + 2} has no index (UNAM): {packages.Count} index(es) for more inputs. The record was cut short or written wrong");
                    }
                    lastPackage = packages[++itemIndex];
                    if (subAt >= 0) key = $"[{keys[itemIndex]}]";
                    stream.Position += subRecord.TotalLength;
                    break;
                case RecordTypeInts.CNAM:
                    switch (lastPackage)
                    {
                        case PackageDataBool b:
                            b.Data = subRecord.Content[0] > 0;
                            if (contentAt >= 0) ValuePositionRecorder.At($"{key}.Data", contentAt, 1);
                            break;
                        case PackageDataFloat f:
                            f.Data = subRecord.Content.Float();
                            if (contentAt >= 0) ValuePositionRecorder.At($"{key}.Data", contentAt, 4);
                            break;
                        case PackageDataObjectList f:
                            f.Data = subRecord.Content.Float();
                            if (contentAt >= 0) ValuePositionRecorder.At($"{key}.Data", contentAt, 4);
                            break;
                        case PackageDataInt i:
                            i.Data = BinaryPrimitives.ReadInt32LittleEndian(subRecord.Content);
                            if (contentAt >= 0) ValuePositionRecorder.At($"{key}.Data", contentAt, 4);
                            break;
                        default:
                            throw new NotImplementedException();
                    }
                    stream.Position += subRecord.TotalLength;
                    break;
                case RecordTypeInts.TPIC:
                    if (lastPackage == null)
                    {
                        throw new ArgumentException("Package data came before index");
                    }
                    if (lastPackage is PackageDataTopic tpic)
                    {
                        tpic.TPIC = subRecord.Content.ToArray();
                        if (contentAt >= 0) ValuePositionRecorder.At($"{key}.TPIC", contentAt, subRecord.ContentLength);
                    }
                    else
                    {
                        throw new ArgumentException("Encountered TPIC for a non-target data package");
                    }
                    stream.Position += subRecord.TotalLength;
                    break;
                case RecordTypeInts.PTDA:
                    if (lastPackage == null)
                    {
                        throw new ArgumentException("Package data came before index");
                    }
                    if (lastPackage is PackageDataTarget target)
                    {
                        if (contentAt >= 0) ValuePositionRecorder.Field(stream, $"{key}.Target");
                        stream.Position += subRecord.HeaderLength;
                        target.Target = APackageTarget.CreateFromBinary(new MutagenFrame(stream));
                        if (contentAt >= 0) ValuePositionRecorder.End(stream);
                    }
                    else
                    {
                        throw new ArgumentException("Encountered target for a non-target data package");
                    }
                    break;
                case RecordTypeInts.PDTO:
                    if (lastPackage == null)
                    {
                        throw new ArgumentException("Package data came before index");
                    }
                    if (lastPackage is PackageDataTopic topic)
                    {
                        if (contentAt >= 0) ValuePositionRecorder.List(stream, $"{key}.Topics");
                        topic.Topics.SetTo(ATopicReferenceBinaryCreateTranslation.Factory(new MutagenFrame(stream)));
                        if (contentAt >= 0) ValuePositionRecorder.End(stream);
                    }
                    else
                    {
                        throw new ArgumentException("Encountered target for a non-target data package");
                    }
                    break;
                case RecordTypeInts.PLDT:
                    if (lastPackage == null)
                    {
                        throw new ArgumentException("Package data came before index");
                    }
                    if (lastPackage is PackageDataLocation loc)
                    {
                        if (contentAt >= 0) ValuePositionRecorder.Field(stream, $"{key}.Location");
                        stream.Position += subRecord.HeaderLength;
                        loc.Location = Mutagen.Bethesda.Fallout4.LocationTargetRadius.CreateFromBinary(new MutagenFrame(stream).SpawnWithLength(subRecord.ContentLength));
                        if (contentAt >= 0) ValuePositionRecorder.End(stream);
                    }
                    else
                    {
                        throw new ArgumentException("Encountered location for a non-location data package");
                    }
                    break;
                default:
                    goto done;
            }
        }

    done:
        // Go back to end to continue
        stream.Position = end;
    }

    public static partial void FillBinaryXnamMarkerCustom(MutagenFrame frame, IPackageInternal item, PreviousParse lastParsed)
    {
        // Skip marker
        item.XnamMarker = frame.ReadSubrecord().Content.ToArray();
        if (ValuePositionRecorder.On) ValuePositionRecorder.List(frame, nameof(item.ProcedureTree));
        item.ProcedureTree.SetTo(
            ListBinaryTranslation<PackageBranch>.Instance.Parse(
                reader: frame.SpawnAll(),
                triggeringRecord: RecordTypes.ANAM,
                transl: (MutagenFrame r, [MaybeNullWhen(false)] out PackageBranch listSubItem, TypedParseParams translationParams) =>
                {
                    listSubItem = PackageBranch.CreateFromBinary(r);
                    return true;
                }));
        if (ValuePositionRecorder.On) ValuePositionRecorder.End(frame);
        // This frame holds the XNAM alone; the names after it are read from the record's frame (same reader)
        AbsorbPackageData(frame.Reader, item.Data,
            keep: Mutagen.Bethesda.Plugins.Records.MajorRecordUnknownSubrecords.RecordFrame is { } recordFrame
                ? contentLength => Mutagen.Bethesda.Plugins.Records.MajorRecordUnknownSubrecords.Keep(item, recordFrame, contentLength)
                : null);
    }

    /// <summary>
    /// Reads the input names (UNAM, then its BNAM and PNAM). An index named a second time (Skyrim's DragonWar.esp 04960986
    /// does) would overwrite the first: given keep, its UNAM, BNAM and PNAM are kept as unread subrecords in their place
    /// instead (M37); without it, the later values win. keep is given the subrecord's content length, with the stream at its
    /// header.
    /// </summary>
    public static void AbsorbPackageData(IMutagenReadStream stream, IDictionary<byte, APackageData> dict, Action<int>? keep = null)
    {
        byte lastIndex = 0;
        var named = new HashSet<byte>();
        var repeat = false;
        APackageData? lastPackage = null;
        while (stream.TryGetSubrecord(out var subRecord))
        {
            var contentAt = ValuePositionRecorder.Here(stream);
            if (contentAt >= 0) contentAt += subRecord.HeaderLength;
            switch (subRecord.RecordTypeInt)
            {
                case RecordTypeInts.UNAM:
                    repeat = keep != null && !named.Add(subRecord.Content[0]);
                    if (repeat)
                    {
                        keep!(subRecord.ContentLength);
                        break;
                    }
                    lastIndex = subRecord.Content[0];
                    var created = contentAt >= 0 && !dict.ContainsKey(lastIndex);
                    lastPackage = dict.GetOrAdd(subRecord.Content[0], () => new APackageData());
                    if (created) ValuePositionRecorder.KeyAt($"Data[{lastIndex}]", contentAt, 1);
                    break;
                case RecordTypeInts.BNAM:
                    if (repeat)
                    {
                        keep!(subRecord.ContentLength);
                        break;
                    }
                    lastPackage!.Name = BinaryStringUtility.ProcessWholeToZString(subRecord.Content, stream.MetaData.Encodings.NonTranslated);
                    if (contentAt >= 0) ValuePositionRecorder.At($"Data[{lastIndex}].Name", contentAt, subRecord.ContentLength);
                    break;
                case RecordTypeInts.PNAM:
                    if (repeat)
                    {
                        keep!(subRecord.ContentLength);
                        break;
                    }
                    lastPackage!.Flags = (APackageData.Flag)BinaryPrimitives.ReadInt32LittleEndian(subRecord.Content);
                    if (contentAt >= 0) ValuePositionRecorder.At($"Data[{lastIndex}].Flags", contentAt, subRecord.ContentLength);
                    break;
                default:
                    return;
            }
            stream.Position += subRecord.TotalLength;
        }
    }
}

partial class PackageBinaryWriteTranslation
{
    public static readonly RecordType PLDT = new("PLDT");

    public static partial void WriteBinaryPackageTemplateCustom(MutagenWriter writer, IPackageGetter item)
    {
        var data = item.Data;
        long jumpbackPos;
        using (HeaderExport.Subrecord(writer, RecordTypes.PKCU))
        {
            jumpbackPos = writer.Position;
            writer.Write(data.Count);
            FormKeyBinaryTranslation.Instance.Write(writer, item.PackageTemplate);
            writer.Write(item.DataInputVersion);
        }

        HashSet<byte> addedKeys = new HashSet<byte>();
        foreach (var kv in data.OrderBy(k => k.Key))
        {
            var val = kv.Value;
            var typeStr = val switch
            {
                PackageDataBool => PackageBinaryCreateTranslation.BoolKey,
                PackageDataInt => PackageBinaryCreateTranslation.IntKey,
                PackageDataTarget { Type: PackageDataTarget.Types.Target } => PackageBinaryCreateTranslation.TargetSelectorKey,
                PackageDataTarget { Type: PackageDataTarget.Types.SingleRef } => PackageBinaryCreateTranslation.SingleRefKey,
                PackageDataFloat => PackageBinaryCreateTranslation.FloatKey,
                PackageDataObjectList => PackageBinaryCreateTranslation.ObjectListKey,
                PackageDataTopic => PackageBinaryCreateTranslation.TopicKey,
                PackageDataLocation => PackageBinaryCreateTranslation.LocationKey,
                _ => null,
            };
            if (typeStr == null) continue;
            addedKeys.Add(kv.Key);
            using (HeaderExport.Subrecord(writer, RecordTypes.ANAM))
            {
                writer.Write(typeStr, StringBinaryType.NullTerminate, writer.MetaData.Encodings.NonTranslated);
            }
            switch (val)
            {
                case PackageDataBool b:
                    using (HeaderExport.Subrecord(writer, RecordTypes.CNAM))
                    {
                        writer.Write((byte)(b.Data ? 1 : 0));
                    }
                    break;
                case PackageDataInt i:
                    using (HeaderExport.Subrecord(writer, RecordTypes.CNAM))
                    {
                        writer.Write(i.Data);
                    }
                    break;
                case PackageDataFloat f:
                    using (HeaderExport.Subrecord(writer, RecordTypes.CNAM))
                    {
                        writer.Write(f.Data);
                    }
                    break;
                case PackageDataObjectList list:
                    if (list.Data != null)
                    {
                        using (HeaderExport.Subrecord(writer, RecordTypes.CNAM))
                        {
                            writer.Write(list.Data);
                        }
                    }
                    break;
                case PackageDataTopic topic:
                    ATopicReferenceBinaryWriteTranslation.Write(writer, topic.Topics);
                    if (topic.TPIC is { } tpic)
                    {
                        using (HeaderExport.Subrecord(writer, RecordTypes.TPIC))
                        {
                            writer.Write(tpic);
                        }
                    }
                    break;
                case PackageDataTarget target:
                    using (HeaderExport.Subrecord(writer, RecordTypes.PTDA))
                    {
                        APackageTargetBinaryWriteTranslation.WriteCustom(writer, target.Target);
                    }
                    break;
                case PackageDataLocation loc:
                    using (HeaderExport.Subrecord(writer, PLDT))
                    {
                        loc.Location.WriteToBinary(writer);
                    }
                    break;
                default:
                    throw new NotImplementedException();
            }
        }

        var jumpForwardPos = writer.Position;
        writer.Position = jumpbackPos;
        writer.Write(addedKeys.Count);
        writer.Position = jumpForwardPos;

        foreach (var k in addedKeys.OrderBy(k => k))
        {
            using (HeaderExport.Subrecord(writer, RecordTypes.UNAM))
            {
                writer.Write(k);
            }
        }
    }

    /// <summary>
    /// The XNAM of a package made in code: one byte, as in every file (#748). It is the number for the next input
    /// (Starfield's definition calls it NextDataInputIndex): the highest one + 1, which is what the games' own packages
    /// without a template hold
    /// </summary>
    private static byte NextDataInputIndex(IPackageGetter item)
    {
        var next = 0;
        foreach (var index in item.Data.Keys)
        {
            next = Math.Max(next, index + 1);
        }
        return (byte)Math.Min(next, byte.MaxValue);
    }

    public static partial void WriteBinaryXnamMarkerCustom(MutagenWriter writer, IPackageGetter item)
    {
        using (HeaderExport.Subrecord(writer, RecordTypes.XNAM))
        {
            if (item.XnamMarker.Length > 0)
            {
                writer.Write(item.XnamMarker);
            }
            else
            {
                writer.Write(NextDataInputIndex(item));
            }
        }

        foreach (var branch in item.ProcedureTree)
        {
            branch.WriteToBinary(writer);
        }

        var data = item.Data;
        foreach (var val in data.OrderBy(k => k.Key))
        {
            var name = val.Value.Name;
            var flags = val.Value.Flags;
            if (name == null && flags == null) continue;
            using (HeaderExport.Subrecord(writer, RecordTypes.UNAM))
            {
                writer.Write(val.Key);
            }
            if (name != null)
            {
                using (HeaderExport.Subrecord(writer, RecordTypes.BNAM))
                {
                    writer.Write(name, StringBinaryType.NullTerminate, writer.MetaData.Encodings.NonTranslated);
                }
            }
            if (flags != null)
            {
                using (HeaderExport.Subrecord(writer, RecordTypes.PNAM))
                {
                    writer.Write((int)flags);
                }
            }
        }
    }
}

partial class PackageBinaryOverlay
{
    public IReadOnlyList<IPackageBranchGetter> ProcedureTree { get; private set; } = [];

    private readonly Dictionary<byte, APackageData> _packageData = new Dictionary<byte, APackageData>();
    public IReadOnlyDictionary<byte, IAPackageDataGetter> Data => _packageData.Covariant<byte, APackageData, IAPackageDataGetter>();

    public int DataInputVersion { get; private set; }

    ReadOnlyMemorySlice<Byte> _xnam;
    public partial ReadOnlyMemorySlice<Byte> GetXnamMarkerCustom() => _xnam;

    IFormLinkGetter<IPackageGetter> _packageTemplate = FormLink<IPackageGetter>.Null;
    public partial IFormLinkGetter<IPackageGetter> GetPackageTemplateCustom() => _packageTemplate;

    partial void PackageTemplateCustomParse(
        OverlayStream stream,
        int finalPos,
        int offset)
    {
        var pkcu = stream.ReadSubrecord();
        var count = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(pkcu.Content));
        _packageTemplate = new FormLink<IPackageGetter>(FormKeyBinaryTranslation.Instance.Parse(pkcu.Content.Slice(4), _package.MetaData.MasterReferences));
        DataInputVersion = BinaryPrimitives.ReadInt32LittleEndian(pkcu.Content.Slice(8));

        PackageBinaryCreateTranslation.FillPackageData(
            new MutagenInterfaceReadStream(stream, _package.MetaData), count, _packageData);
    }

    partial void XnamMarkerCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        var xnam = stream.ReadSubrecord();
        _xnam = xnam.Content;
        this.ProcedureTree = this.ParseRepeatedTypelessSubrecord<IPackageBranchGetter>(
            stream: stream,
            translationParams: null,
            trigger: RecordTypes.ANAM,
            factory: PackageBranchBinaryOverlay.PackageBranchFactory);
        PackageBinaryCreateTranslation.AbsorbPackageData(
            new MutagenInterfaceReadStream(stream, _package.MetaData), _packageData,
            keep: _ => KeepUnknownSubrecord(stream, offset));
    }
}

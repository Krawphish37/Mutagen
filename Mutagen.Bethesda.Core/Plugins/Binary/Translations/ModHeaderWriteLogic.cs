using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Analysis.DI;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Noggog;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Strings;

namespace Mutagen.Bethesda.Plugins.Binary.Translations;

internal sealed class ModHeaderWriteLogic
{
    private readonly List<Action<IMajorRecordGetter>> _recordIterationActions = new();
    private readonly List<Action<IModContext<IMajorRecordGetter>>> _recordContextIterationActions = new();
    private readonly List<Action<FormKey, IFormLinkGetter>> _formLinkIterationActions = new();
    private readonly BinaryWriteParameters _params;
    private static readonly RecordCompactionCompatibilityDetector _recordCompactionDetector = new();

    private readonly ModKey _modKey;
    private readonly Dictionary<ModKey, FormKey?> _modKeys = new();
    // M1: the source notes of records with unread subrecords
    private readonly HashSet<string> _unknownSources = new();
    private bool _usesOwnFormKeys;
    private uint _numRecords;
    private uint _blankStandIns;
    private uint? _nextFormID;
    private readonly HashSet<FormKey> _formKeyUniqueness = new();
    private readonly GameCategory _category;
    private FormKey? _disallowedLowerFormKey;
    private uint _higherFormIDRange;
    private GameConstants _constants;
    private readonly IModGetter _mod;
    private readonly HashSet<FormKey> _overriddenForms = new();
    private RangeUInt32? _recordRange;
    // The size the mod is written with (HeaderSizeFlags); its own FormIDs are encoded for it
    private MasterStyle _masterStyle;
    // Whether HeaderSizeFlags picks the size, so the FormID compaction check waits until the size is known
    private bool _sizeFromParams;
    // The game's own master, where the write may have to put it first (PutGameMasterFirst)
    private readonly ModKey? _gameMaster;
    // The plugins, but for the game's own master, with an object ID below 0x800 in use, in a record's header or a link
    private readonly HashSet<ModKey> _lowIdsOf = new();
    // Whether the game's own master, which the mod's header lists and nothing uses, is needed for the mod's own low IDs
    private bool _gameMasterStandsIn;

    private ModHeaderWriteLogic(
        BinaryWriteParameters param,
        IModGetter mod)
    {
        _mod = mod;
        _params = param;
        _modKey = mod.ModKey;
        _category = mod.GameRelease.ToCategory();
        _constants = GameConstants.Get(mod.GameRelease);
        _higherFormIDRange = _constants.DefaultHighRangeFormID;
        _masterStyle = mod.GetMasterStyle();
        _sizeFromParams = HeaderSizeFlagsLogic.Decides(param.HeaderSizeFlags, mod);
        var gameMaster = Implicits.Get(mod.GameRelease).BaseMasters[0];
        // Not where the caller gave the master list, or asked for low IDs to be left alone
        if (_constants.ReservesLowFormIDs
            && gameMaster != _modKey
            && param.MastersListContent == MastersListContentOption.Iterate
            && param.LowerRangeDisallowedHandler is not NoCheckIfLowerRangeDisallowed)
        {
            _gameMaster = gameMaster;
        }
    }

    public static void WriteHeader(
        BinaryWriteParameters? param,
        MutagenWriter writer,
        IModGetter mod,
        IModHeaderCommon modHeader,
        ModKey modKey)
    {
        param ??= BinaryWriteParameters.Default;
        var modHeaderWriter = new ModHeaderWriteLogic(
            param: param,
            mod: mod);
        // M1: what the records' writes need to put unread subrecords back, or list them
        writer.MetaData.UnknownSubrecords = new UnknownSubrecordsWriteContext(mod, param);
        // M20: the language and encodings also of a write to a stream, which takes them from nowhere else
        writer.MetaData.TextWriting = new TextWriteContext(param);
        writer.MetaData.TargetLanguageOverride ??= param.TargetLanguageOverride;
        if (param.Encodings != null) writer.MetaData.Encodings = param.Encodings;
        if (mod.UsingLocalization)
        {
            writer.MetaData.StringsWriter ??= param.StringsWriter ?? param.ListingStringsWriter;
            if (writer.MetaData.StringsWriter == null)
            {
                // A write to a stream has no place for strings files, unless the caller gives a writer: each text goes into the plugin
                // itself, in one language, so this copy of the header must not say that a number stands there
                modHeader.RawFlags &= ~Constants.Localized;
                writer.MetaData.TextWriting.LeavesLanguagesOut = true;
            }
            else if (param.StringsFilesForAllLanguages)
            {
                writer.MetaData.StringsWriter.AllLanguages = true;
            }
        }
        else
        {
            // The header's flag decides, not the writer: string IDs would be read as the texts themselves
            writer.MetaData.StringsWriter = null;
        }
        modHeaderWriter.AddProcessors(mod, modHeader);
        modHeaderWriter.RunProcessors(mod, modHeader);
        modHeaderWriter.PostProcessAdjustments(writer, mod, modHeader, 
            modHeaderWriter._constants.SeparateMasterLoadOrders
                ? param.MasterFlagsLookup 
                : null);
        modHeader.WriteToBinary(writer);
    }

    private void AddProcessors(
        IModGetter mod, 
        IModHeaderCommon modHeader)
    {
        AddMasterCollectionActions(mod);
        AddRecordCount();
        AddNextFormIDActions();
        AddFormIDUniqueness();
        AddFormIDCompactionLogic();
        AddCompactionTracking(modHeader);
        AddDisallowedLowerFormIDs();
        AddLowIdTracking();
        RegisterOverriddenFormsFishing();
        RegisterTransientTypes(modHeader);
        AddOwnIdTracking();
    }

    // The highest own object ID in a record header or a link (separated master games)
    private uint? _highestOwnId;

    private void AddOwnIdTracking()
    {
        if (!_constants.SeparateMasterLoadOrders) return;
        _recordIterationActions.Add(maj =>
        {
            var fk = maj.FormKey;
            if (fk.ModKey == _modKey && (_highestOwnId is not { } h || fk.ID > h)) _highestOwnId = fk.ID;
        });
        _formLinkIterationActions.Add((_, link) =>
        {
            var fk = link.FormKey;
            if (fk.ModKey == _modKey && (_highestOwnId is not { } h || fk.ID > h)) _highestOwnId = fk.ID;
        });
    }


    private void RunProcessors(IModGetter mod, IModHeaderCommon modHeader)
    {
        // The header's transient types (TNAM) are links too, so their masters are in use. Its overridden forms aren't asked: an
        // entry of a master that nothing else uses is out of date (SetOverriddenForms)
        if (modHeader is IModHeaderTransientTypes transientTypes)
        {
            foreach (var link in transientTypes.TransientTypeLinks)
            {
                foreach (var formLinkAction in _formLinkIterationActions)
                {
                    formLinkAction(FormKey.Null, link);
                }
            }
        }

        // Do any major record iteration work
        if (_recordIterationActions.Count > 0
            || _formLinkIterationActions.Count > 0
            || _recordContextIterationActions.Count > 0)
        {
            if (_recordContextIterationActions.Count > 0)
            {
                foreach (var context in mod.EnumerateMajorRecordSimpleContexts())
                {
                    RunProcessorsOnModContexts(context);
                }
            }
            else
            {
                foreach (var maj in mod.EnumerateMajorRecords())
                {
                    RunProcessorsOnMajorRecord(maj);
                }
            }
        }
    }

    private void RunProcessorsOnMajorRecord(IMajorRecordGetter maj)
    {
        foreach (var majAction in _recordIterationActions)
        {
            majAction(maj);
        }

        if (_formLinkIterationActions.Count > 0)
        {
            foreach (var linkInfo in maj.EnumerateFormLinks())
            {
                foreach (var formLinkAction in _formLinkIterationActions)
                {
                    formLinkAction(maj.FormKey, linkInfo);
                }
            }
        }
    }

    private void RunProcessorsOnModContexts(IModContext<IMajorRecordGetter> context)
    {
        RunProcessorsOnMajorRecord(context.Record);
        foreach (var majAction in _recordContextIterationActions)
        {
            majAction(context);
        }
    }

    private IReadOnlyMasterReferenceCollection ConstructWriteMasters(IModGetter mod)
    {
        MasterReferenceCollection ret = new MasterReferenceCollection(mod.ModKey);
        _modKeys.Remove(mod.ModKey);
        _modKeys.Remove(ModKey.Null);
        var modKeysList = BuildMasterList(mod, _modKeys.Keys);
        // M1: a record with unread subrecords counts the masters they were read under as used, where those bytes would
        // be written: its source note is this plugin's, and its old list is where the new one starts. Counting some
        // can push another's old list out of place, so the notes are tried until those counted all hold.
        var counted = _unknownSources
            .Select(s => UnknownSubrecordsWriting.MastersToCount(s, mod.ModKey))
            .WhereNotNull()
            .Where(m => m.Count > 0)
            .ToList();
        while (counted.Count > 0)
        {
            List<ModKey> withOld;
            try
            {
                withOld = BuildMasterList(mod, UsedOr(counted),
                    counted.MaxBy(m => m.Count));
            }
            catch (Exception)
            {
                // The old masters can't be put in order (one missing from the load order given): none is counted,
                // and the bytes go as the write decides without them
                break;
            }
            var holding = counted.Where(old => old.Count <= withOld.Count && old.Select((m, i) => m == withOld[i]).All(x => x)).ToList();
            if (holding.Count == counted.Count)
            {
                modKeysList = withOld;
                break;
            }
            counted = holding;
        }
        // A master the mod's own header still lists keeps the file size stored there (DATA after MAST; files saved by
        // older tools hold it: HeartOfTheReach.esp); a new master gets 0
        var withData = mod.GameRelease.ToCategory().IncludesMasterReferenceDataSubrecords();
        var storedSizes = new Dictionary<ModKey, ulong>();
        if (withData)
        {
            foreach (var stored in mod.MasterReferences)
            {
                if (stored.FileSize is { } size) storedSizes.TryAdd(stored.Master, size);
            }
        }
        ret.SetTo(modKeysList.Select(m => new MasterReference()
        {
            Master = m,
            FileSize = withData ? storedSizes.GetValueOrDefault(m) : null
        }));
        return ret;
    }

    // The masters in use, and those of unread subrecords; a write that takes the header's list as it is adds none
    private IEnumerable<ModKey> UsedOr(IEnumerable<IReadOnlyList<ModKey>> counted) =>
        _params.MastersListContent == MastersListContentOption.NoCheck
            ? _modKeys.Keys
            : _modKeys.Keys.Concat(counted.SelectMany(m => m)).Distinct();

    /// <param name="readUnder">
    /// The master list unread subrecords were read under. When the write names no order, these masters stay in front in
    /// that order, as the bytes only hold under it: by name, a plugin whose masters aren't in name order would lose them
    /// </param>
    private List<ModKey> BuildMasterList(IModGetter mod, IEnumerable<ModKey> keys, IReadOnlyList<ModKey>? readUnder = null)
    {
        var modKeysList = keys.Where(k => k != mod.ModKey && !k.IsNull).ToList();
        SortMasters(modKeysList);
        if (_params.MastersContentCustomOverride != null)
        {
            modKeysList = _params.MastersContentCustomOverride(modKeysList).ToList();
            SortMasters(modKeysList);
        }
        if (_params.LeadingMasters is { } leading)
        {
            var led = leading.Concat(modKeysList.Where(m => !leading.Contains(m))).ToList();
            if (led.Count <= Constants.PluginMasterLimit) modKeysList = led;
        }
        if (readUnder != null && _params.MastersListOrdering == null)
        {
            modKeysList = readUnder.Where(modKeysList.Contains).Concat(modKeysList.Where(m => !readUnder.Contains(m))).ToList();
        }
        PutGameMasterFirst(modKeysList);
        if (modKeysList.Count == 0)
        {
            modKeysList = MastersWhenNoneIsUsed(mod).ToList();
            if (modKeysList.Count > 1) SortMasters(modKeysList);
        }
        return SpellMasters(mod, modKeysList);
    }

    /// <summary>
    /// File names are compared without case, so the collected masters carry the spelling of whichever FormKey met
    /// them first, which depends on the order records are visited in. Each master is written as the mod's own master
    /// list spells it, else as the load order given for sorting does, else as collected.
    /// </summary>
    private List<ModKey> SpellMasters(IModGetter mod, List<ModKey> modKeysList)
    {
        var spelling = new Dictionary<ModKey, ModKey>();
        if (_params.MastersListOrdering is MastersListOrderingByLoadOrder byLoadOrder)
        {
            foreach (var m in byLoadOrder.LoadOrder)
            {
                spelling[m] = m;
            }
        }
        foreach (var m in mod.MasterReferences)
        {
            spelling[m.Master] = m.Master;
        }
        return modKeysList.Select(m => spelling.TryGetValue(m, out var spelled) ? spelled : m).ToList();
    }

    private void PostProcessAdjustments(
        MutagenWriter writer,
        IModGetter mod,
        IModHeaderCommon modHeader,
        IReadOnlyCache<IModMasterStyledGetter, ModKey>? masterFlagLookup)
    {
        HandleDisallowedLowerFormIDs(); 
        SetSizeFlags(mod, modHeader);
        SetOutgoingMasters(writer, mod, modHeader, masterFlagLookup);
        SetNumRecords(mod, modHeader);
        SetInteriorCellCount(mod, modHeader);
        SetNextFormID(mod, modHeader);
        SetOverriddenForms(modHeader, writer.MetaData.SeparatedMasterPackage!);
        SetTransientTypes(modHeader);
    }
    
    private void SetOutgoingMasters(MutagenWriter writer, IModGetter mod, IModHeaderCommon modHeader,
        IReadOnlyCache<IModMasterStyledGetter, ModKey>? masterFlagLookup)
    {
        writer.MetaData.MasterReferences = ConstructWriteMasters(mod);
        writer.MetaData.SeparatedMasterPackage = SeparatedMasterPackage.Factory(
            mod.GameRelease,
            mod.ModKey,
            _masterStyle,
            writer.MetaData.MasterReferences,
            masterFlagLookup);

        if (_usesOwnFormKeys
            && writer.MetaData.SeparatedMasterPackage is SeparatedMasterPackage separated)
        {
            // Refuse up front if the mod's own FormIDs will not fit, rather than partway through the records
            separated.CheckOwnIndexFits();
            // An own object ID above what the size's form holds is written with the full index (never masked), which
            // must fit too
            if (_masterStyle != MasterStyle.Full && _highestOwnId > FormID.IdMask(_masterStyle))
            {
                separated.CheckOwnFullIndexFits();
            }
        }

        modHeader.MasterReferences.SetTo(writer.MetaData.MasterReferences!.Masters.Select(m => m.DeepCopy()));
    }

    private void SetNextFormID(IModGetter mod, IModHeaderCommon modHeader)
    {
        if (_params.NextFormID == NextFormIDOption.NoCheck) return;
        // The number the header holds says how far IDs were given out: PD_LowerWeapon.esp (Fallout 4) holds 0128CA, and its
        // highest record left is 00632F. It isn't lowered, or the ID of a record that was removed is given to a new one. It
        // counts without the load-order byte the Creation Kit stores with it, and is used up at the size's last ID
        var held = modHeader.NextFormID & FormID.FullIdMask;
        if (held >= FormID.IdMask(_masterStyle)) held = 0;
        if (_nextFormID is { } highest)
        {
            modHeader.NextFormID = Math.Max(highest + 1, held);
            return;
        }
        // No records of its own. Never 0, which is no record in a link
        var forced = (_params.MinimumFormID as ForceLowerFormIdRangeOption)?.ForceLowerRangeSetting;
        if (forced is { } useLowerRange)
        {
            var lowest = Math.Max(1, mod.GetDefaultInitialNextFormID(useLowerRange));
            modHeader.NextFormID = useLowerRange ? lowest : Math.Max(lowest, held);
            return;
        }
        // The held number counts where the mod's header version allows that ID: FOLIP - New LODs.esp (Fallout 4) is of version
        // 0.95, which has none below 0x800, and holds 0E
        var isAllowed = held != 0 && held >= mod.GetDefaultInitialNextFormID(forceUseLowerFormIDRanges: null);
        modHeader.NextFormID = isAllowed ? held : _higherFormIDRange;
    }

    private void SetNumRecords(IModGetter mod, IModHeaderCommon modHeader)
    {
        if (_params.RecordCount != RecordCountOption.NoCheck)
        {
            // Can't use raw count, as the groups count too. A blank stand-in counts as a record of the mod, but isn't written
            // (Fallout 4's DLCRobot.esm has two). The records have been counted on the way here, and an overlay would make each of
            // them anew to count them once more
            var count = mod is IModGroupCount groups ? _numRecords + groups.GetGroupCount() : mod.GetRecordCount();
            modHeader.NumRecords = count - _blankStandIns;
        }
    }

    private static readonly RecordType _nextStringsId = new("INTV");

    /// <summary>
    /// The header's INTV is the first strings ID the plugin has not given out: all 80 plugins installed for Skyrim and the Creation Kit's
    /// for Fallout 4 hold the one behind the highest of their own. A save gives the texts new IDs from 1 on, in the order the records
    /// are written, so how far they reach is known only behind them. One that is higher stays, and none is added.
    /// </summary>
    /// <param name="mod">The finished plugin</param>
    /// <param name="constants">Constants of the game</param>
    /// <param name="strings">Where its texts went</param>
    public static void RaiseNextStringsId(Stream mod, GameConstants constants, StringsWriter strings)
    {
        var header = ModHeaderFrame.FromStream(mod, strings.ModKey, constants.Release);
        foreach (var subrecord in header)
        {
            if (subrecord.RecordType != _nextStringsId || subrecord.ContentLength != sizeof(uint)) continue;
            var next = strings.NextFreeId;
            if (subrecord.AsUInt32() >= next) break;
            Span<byte> bytes = stackalloc byte[sizeof(uint)];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, next);
            mod.Position = subrecord.ContentLocation;
            mod.Write(bytes);
            break;
        }
        mod.Position = 0;
    }

    private void SetInteriorCellCount(IModGetter mod, IModHeaderCommon modHeader)
    {
        if (_params.RecordCount == RecordCountOption.NoCheck) return;
        if (modHeader is not IModHeaderInteriorCellCount interiorCellCount) return;
        interiorCellCount.SyncInteriorCellCount(mod);
    }

    #region Master Content Sync Logic
    private void AddMasterCollectionActions(IModGetter mod)
    {
        // M1: the plugins and masters records' unread subrecords were read under
        _recordIterationActions.Add(maj =>
        {
            if (maj.UnknownSubrecords != null && maj.UnknownSubrecordsSource is { } source)
            {
                _unknownSources.Add(source);
            }
        });
        switch (_params.MastersListContent)
        {
            case MastersListContentOption.NoCheck:
                _modKeys.Set(mod.MasterReferences.Select(m => new KeyValuePair<ModKey, FormKey?>(m.Master, FormKey.Null)));
                break;
            case MastersListContentOption.Iterate:
                _recordIterationActions.Add(maj =>
                {
                    var formKey = maj.FormKey;
                    if (mod.ModKey == formKey.ModKey)
                    {
                        _usesOwnFormKeys = true;
                        return;
                    }
                    if (_params.CleanNulls && formKey.IsNull) return;
                    _modKeys[formKey.ModKey] = formKey;
                });
                _formLinkIterationActions.Add((maj, formLink) =>
                {
                    if (mod.ModKey == formLink.FormKey.ModKey)
                    {
                        _usesOwnFormKeys = true;
                        return;
                    }
                    if (_params.CleanNulls && formLink.FormKey.IsNull) return;
                    _modKeys[formLink.FormKey.ModKey] = maj;
                });
                break;
            default:
                throw new NotImplementedException();
        }
    }

    #endregion

    #region Record Count Logic
    private void AddRecordCount()
    {
        switch (_params.RecordCount)
        {
            case RecordCountOption.NoCheck:
                break;
            case RecordCountOption.Iterate:
                _recordIterationActions.Add(maj =>
                {
                    _numRecords++;
                    if (OrphanedSubgroupStandIns.IsBlank(maj)) _blankStandIns++;
                });
                break;
            default:
                throw new NotImplementedException();
        }
    }
    #endregion

    #region FormID Uniqueness Logic
    private void AddFormIDUniqueness()
    {
        switch (_params.FormIDUniqueness)
        {
            case FormIDUniquenessOption.NoCheck:
                break;
            case FormIDUniquenessOption.Iterate:
                _recordIterationActions.Add(maj =>
                {
                    if (!_formKeyUniqueness.Add(maj.FormKey))
                    {
                        throw new ArgumentException(
                            $"Two records with the same FormKey were encountered: {maj.FormKey}: {DescribeHolders(maj.FormKey)}");
                    }
                });
                break;
            default:
                throw new NotImplementedException();
        }
    }

    // The records that hold a FormKey, each with the record it sits in (a placed object's cell), so the caller can see
    // what clashed. Looked up only when a clash is found: the uniqueness check itself keeps FormKeys only.
    private string DescribeHolders(FormKey formKey)
    {
        var holders = new List<string>();
        foreach (var context in _mod.EnumerateMajorRecordSimpleContexts())
        {
            if (context.Record.FormKey != formKey) continue;
            var text = Describe(context.Record);
            if (context.Parent?.Record is IMajorRecordGetter parent) text += $" in {Describe(parent)} {parent.FormKey}";
            holders.Add(text);
        }
        return string.Join(" and ", holders);
    }

    private static string Describe(IMajorRecordGetter record)
    {
        return $"{record.Registration.ClassType.Name} {record.EditorID ?? "(no EditorID)"}";
    }
    #endregion

    #region FormID Compaction Logic
    private void AddFormIDCompactionLogic()
    {
        switch (_params.FormIDCompaction)
        {
            case FormIDCompactionOption.NoCheck:
                break;
            case FormIDCompactionOption.Iterate:
            {
                // The size is picked after the records are walked (SetSizeFlags), which checks them then
                if (_sizeFromParams) break;
                var formIdRange = _recordCompactionDetector.GetAllowedRange(_mod, potential: true);
                if (formIdRange != null)
                {
                    // Only the top of the range is a matter of size: an ID has to fit the digits a Small or Medium
                    // FormID has. IDs below the default first ID (0x800) are the lower range, which
                    // LowerRangeDisallowedHandler looks after, as for a Full plugin. Files hold Small plugins with
                    // such IDs (Fallout 4, LooksMirror.esp: 000735 to 000F9B, with masters).
                    var fitRange = new RangeUInt32(0, formIdRange.Value.Max);
                    _recordIterationActions.Add(maj =>
                    {
                        _recordCompactionDetector.ThrowIfIncompatible(_mod, fitRange, maj);
                    });
                }
                break;
            }
            default:
                throw new NotImplementedException();
        }
    }
    #endregion

    #region Size flags
    /// <summary>
    /// HeaderSizeFlags: picks the size the mod is written with from its own records' object IDs (walked by
    /// AddCompactionTracking), sets the header's size and Master flags, and then runs the FormID compaction check for
    /// that size
    /// </summary>
    private void SetSizeFlags(IModGetter mod, IModHeaderCommon modHeader)
    {
        if (!_sizeFromParams) return;
        var maxOwnId = _recordRange?.Max;
        _masterStyle = HeaderSizeFlagsLogic.Pick(_params.HeaderSizeFlags, mod, maxOwnId, out var setMaster);
        modHeader.RawFlags = HeaderSizeFlagsLogic.Apply(modHeader.RawFlags, _constants, _masterStyle, setMaster);

        if (_params.FormIDCompaction != FormIDCompactionOption.Iterate || _recordRange == null) return;
        // The top of the range only: the lower range is LowerRangeDisallowedHandler's (see AddFormIDCompactionLogic)
        var range = new RangeUInt32(0, HeaderSizeFlagsLogic.AllowedRange(mod, _masterStyle).Max);
        if (range.IsInRange(_recordRange.Value.Min) && range.IsInRange(_recordRange.Value.Max)) return;
        foreach (var maj in mod.EnumerateMajorRecords())
        {
            if (maj.FormKey.ModKey != _modKey || range.IsInRange(maj.FormKey.ID)) continue;
            throw new FormIDCompactionOutOfBoundsException(
                small: _masterStyle == MasterStyle.Small,
                medium: _masterStyle == MasterStyle.Medium,
                range: range,
                outOfBounds: maj);
        }
    }
    #endregion

    #region Next Form ID
    private void AddNextFormIDActions()
    {
        switch (_params.NextFormID)
        {
            case NextFormIDOption.NoCheck:
                break;
            case NextFormIDOption.Iterate:
                _recordIterationActions.Add(maj =>
                {
                    var fk = maj.FormKey;
                    if (fk.ModKey != _modKey) return;
                    if (!_nextFormID.HasValue || fk.ID > _nextFormID)
                    {
                        _nextFormID = fk.ID;
                    }
                });
                break;
            default:
                throw new NotImplementedException();
        }
    }
    #endregion

    #region Master Order Sync Logic
    private static Comparer<ModKey> OwnMasterFirst(ModKey own) => Comparer<ModKey>.Create((x, y) =>
    {
        var xFirst = x == own;
        var yFirst = y == own;
        if (xFirst != yFirst) return xFirst ? -1 : 1;
        return ModKey.AlphabeticalAndMastersFirst.Compare(x, y);
    });

    private static readonly Comparer<ModKey> StarfieldMasterFirst = OwnMasterFirst(ModKey.FromFileName("Starfield.esm"));

    private static readonly Comparer<ModKey> NewVegasMasterFirst = OwnMasterFirst(ModKey.FromFileName("FalloutNV.esm"));

    private void SortMasters(List<ModKey> modKeys)
    {
        switch (_params.MastersListOrdering)
        {
            case null:
                // Starfield: the game's own master first (by name it would come after its DLC, "SFBGS..." and
                // "ShatteredSpace.esm"); the rest by name as before.
                // New Vegas: the same (its DLCs up to F come before it). The game looks up the sounds of an armor (TNAM, SNAM) by
                // the number in the file, as a place in the load order: FalloutNV.esm has to be 00, as in every installed plugin
                modKeys.Sort(_constants.Release switch
                {
                    GameRelease.Starfield => StarfieldMasterFirst,
                    GameRelease.FalloutNV => NewVegasMasterFirst,
                    _ => ModKey.AlphabeticalAndMastersFirst,
                });
                return;
            case MastersListOrderingEnumOption e:
                switch (e.Option)
                {
                    case MastersListOrderingOption.NoCheck:
                        return;
                    case MastersListOrderingOption.MastersFirst:
                        modKeys.Sort(ModKey.AlphabeticalAndMastersFirst);
                        return;
                    default:
                        throw new NotImplementedException();
                }
            case MastersListOrderingByLoadOrder lo:
                try
                {
                    modKeys.Sort(ModKey.LoadOrderComparer(lo.LoadOrder));
                }
                catch (Exception ex)
                {
                    if (ex is not ArgumentOutOfRangeException && ex is not InvalidOperationException) throw;
                    var keys = modKeys.ToHashSet();
                    keys.Remove(lo.LoadOrder);
                    var modToComplainAbout = keys.First();
                    // A master that only the caller names (WithExtraIncludedMasters) is referenced by no record
                    var referencedBy = _modKeys.TryGetValue(modToComplainAbout, out var record)
                        ? $"This mod was referenced by MajorRecord: {record}"
                        : "No record references it: it is one of the masters that were asked for besides";
                    throw new MissingModException(modToComplainAbout, $"A referenced mod was not present on the load order being sorted against: {modToComplainAbout}.  {referencedBy}");
                }
                return;
            default:
                throw new NotImplementedException();
        }
    }
    #endregion

    #region Compaction
    private void AddCompactionTracking(IModHeaderCommon header)
    {
        _recordIterationActions.Add(maj =>
        {
            if (maj.FormKey.ModKey == _modKey)
            {
                if (_recordRange == null)
                {
                    _recordRange = new RangeUInt32(maj.FormKey.ID);
                }
                else if (maj.FormKey.ID > _recordRange.Value.Max)
                {
                    _recordRange = new RangeUInt32(_recordRange.Value.Min, maj.FormKey.ID);
                }
                else if (maj.FormKey.ID < _recordRange.Value.Min)
                {
                    _recordRange = new RangeUInt32(maj.FormKey.ID, _recordRange.Value.Max);
                }
            }
        });
    }
    #endregion

    #region DisallowedLowerFormIDs

    private void AddDisallowedLowerFormIDs()
    {
        // Base masters are allowed to own the lower range without any masters, all but 0: FormID 00000000 means no record, so
        // a record of ID 0 would be gone when the plugin is read (M104)
        var lowestAllowed = Implicits.Get(_mod.GameRelease).BaseMasters.Contains(_modKey) ? 1u : _higherFormIDRange;
        switch (_params.LowerRangeDisallowedHandler)
        {
            case NoCheckIfLowerRangeDisallowed:
                break;
            default:
                _recordIterationActions.Add(maj =>
                {
                    if (maj.FormKey.ModKey != _modKey) return;
                    if (lowestAllowed > maj.FormKey.ID)
                    {
                        _disallowedLowerFormKey = maj.FormKey;
                    }
                });
                break;
        }
    }

    private void HandleDisallowedLowerFormIDs()
    {
        if (_disallowedLowerFormKey == null) return;
        // Lower range is only disallowed when there are no masters
        if (HasOutgoingMasters()) return;

        switch (_params.LowerRangeDisallowedHandler)
        {
            case NoCheckIfLowerRangeDisallowed:
                return;
            case ThrowIfLowerRangeDisallowed:
                if (MastersWhenNoneIsUsed(_mod).Count > 0) return;
                throw new LowerFormKeyRangeDisallowedException(_disallowedLowerFormKey.Value);
            case AddPlaceholderMasterIfLowerRangeDisallowed placeholder:
                if (placeholder.ModKey == null)
                {
                    // The plugin the mod was read from can be right as it is, with the game's own master listed for this alone
                    if (_gameMaster is { } gameMaster
                        && HasFullIndex(gameMaster)
                        && _mod.MasterReferences.Any(m => m.Master == gameMaster))
                    {
                        _gameMasterStandsIn = true;
                        return;
                    }
                    throw new LowerFormKeyRangeDisallowedException(_disallowedLowerFormKey.Value);
                }
                _modKeys[placeholder.ModKey.Value] = null;
                break;
        }
    }

    private bool HasOutgoingMasters()
    {
        // Mirrors ConstructWriteMasters, which drops the mod itself and the null ModKey
        foreach (var modKey in _modKeys.Keys)
        {
            if (modKey == _modKey || modKey.IsNull) continue;
            return true;
        }
        // Of the masters that only the caller names (WithExtraIncludedMasters), the game's own counts. Another one doesn't
        // always keep index 0 from the mod itself: in Starfield a Small or Medium one leaves it there
        return _gameMaster is { } gameMaster
            && HasFullIndex(gameMaster)
            && _params.MastersContentCustomOverride is { } masters
            && masters([]).Contains(gameMaster);
    }

    #endregion

    #region The game's own master

    private void AddLowIdTracking()
    {
        if (_gameMaster == null) return;
        _recordIterationActions.Add(maj => NoteLowId(maj.FormKey));
        _formLinkIterationActions.Add((_, link) => NoteLowId(link.FormKey));
    }

    private void NoteLowId(FormKey formKey)
    {
        if (formKey.ID < _higherFormIDRange && !formKey.IsNull && formKey.ModKey != _gameMaster) _lowIdsOf.Add(formKey.ModKey);
    }

    /// <summary>
    /// The game takes a stored FormID from 0 to 7FF for a form of its own (0 for none), whichever plugin has index 0. Light
    /// 000020 of Tactical Flashlights.esp became Fallout4.esm's PortalMarker when a patch of it was written with that plugin
    /// as its only master. So the game's own master is put first, added or moved, when the plugin with index 0 has such an ID
    /// in use: in Starfield also the mod itself, when none of its masters is a Full one. It doesn't matter then whether the
    /// order asked for names it.
    /// </summary>
    private void PutGameMasterFirst(List<ModKey> masters)
    {
        if (_gameMaster is not { } gameMaster || !HasFullIndex(gameMaster)) return;
        // Without any master, HandleDisallowedLowerFormIDs has decided
        var firstHasLowId = masters.Count > 0 && _lowIdsOf.Contains(masters.FirstOrDefault(HasFullIndex, _modKey));
        // For the mod's own low IDs it is enough that the list has it
        var missing = _gameMasterStandsIn && !masters.Contains(gameMaster);
        if (!firstHasLowId && !missing) return;
        if (!masters.Remove(gameMaster) && IsFullList(masters)) return;
        masters.Insert(0, gameMaster);
    }

    /// <summary>
    /// Fallout 3 and New Vegas load a plugin's archives ("Name*.bsa") only when it has a master. One that only brings an archive,
    /// or records that use nothing of the game, lists the game's own master for this alone: the last one on the list isn't taken off.
    /// </summary>
    private ModKey? KeptGameMaster(IModGetter mod)
    {
        // Not where the header's list is taken as it is
        if (_category != GameCategory.Fallout3 || _params.MastersListContent != MastersListContentOption.Iterate) return null;
        // Not _gameMaster, which NoCheckIfLowerRangeDisallowed turns off: this has nothing to do with low FormIDs
        var gameMaster = Implicits.Get(mod.GameRelease).BaseMasters[0];
        if (gameMaster == _modKey || mod.MasterReferences.All(m => m.Master != gameMaster)) return null;
        return gameMaster;
    }

    // The caller's own say about the masters (WithExplicitOverridingMasterList and others) holds for the kept one too
    private IReadOnlyCollection<ModKey> MastersWhenNoneIsUsed(IModGetter mod)
    {
        if (KeptGameMaster(mod) is not { } kept) return [];
        return _params.MastersContentCustomOverride?.Invoke([kept]) ?? [kept];
    }

    // Whether a master has a place among the Full ones, as all have but in Starfield. There not if its size isn't known
    private bool HasFullIndex(ModKey master) =>
        !_constants.SeparateMasterLoadOrders
        || (_params.MasterFlagsLookup is { } sizes && sizes.TryGetValue(master, out var known) && known.MasterStyle == MasterStyle.Full);

    // Whether one more Full master would leave no index for the mod's own FormIDs
    private bool IsFullList(List<ModKey> masters) =>
        masters.Count >= Constants.PluginMasterLimit
        || (_constants.SeparateMasterLoadOrders && masters.Count(HasFullIndex) + 1 >= FormID.MediumMasterMarker);

    #endregion

    #region OverriddenForms

    private void RegisterOverriddenFormsFishing()
    {
        if (!_mod.ListsOverriddenForms) return;
        switch (_params.OverriddenFormsOption)
        {
            case OverriddenFormsOption.NoCheck:
                break;
            case OverriddenFormsOption.Iterate:
            case OverriddenFormsOption.AddMissing:
                if (!_constants.AlwaysListsOverriddenForms && !IsMaster()) break;
                CollectOverriddenForms();
                break;
            default:
                throw new NotImplementedException();
        }
    }

    // The game's rule (GameConstants)
    private void CollectOverriddenForms()
    {
        _recordContextIterationActions.Add(context =>
        {
            if (context.Record.FormKey.ModKey == _modKey) return;
            if (Enums.HasFlag(context.Record.MajorRecordFlagsRaw, Constants.Persistent)) return;
            if (context.Parent?.Record is IMajorRecordGetter parent
                    ? IsOfType(parent, _constants.OverriddenFormsExcludedParentTypes)
                    : !IsOfType(context.Record, _constants.TopLevelOverriddenFormTypes))
            {
                return;
            }
            // FormID 0 is no record (a navmesh of Homemaker.esm, Fallout 4, has it)
            if (_params.OverriddenFormsOption == OverriddenFormsOption.AddMissing
                && (context.Record.FormKey.ID == 0 || IsOfType(context.Record, _constants.OverriddenFormTypesNotAdded)))
            {
                return;
            }
            _overriddenForms.Add(context.Record.FormKey);
        });
    }

    private static bool IsOfType(IMajorRecordGetter record, IReadOnlyCollection<RecordType> types)
    {
        return record.Registration is ITriggeringRecordRegistration registration
            && types.Contains(registration.TriggeringRecordType);
    }

    private bool IsMaster()
    {
        return _mod.IsMaster
            || (_constants.ExtensionMarksMaster && _modKey.Type != ModType.Plugin)
            || (_sizeFromParams && HeaderSizeFlagsLogic.SetsMaster(_params.HeaderSizeFlags, _mod));
    }

    private void SetOverriddenForms(
        IModHeaderCommon modHeader,
        IReadOnlySeparatedMasterPackage masters)
    {
        if (!_mod.ListsOverriddenForms) return;
        switch (_params.OverriddenFormsOption)
        {
            case OverriddenFormsOption.NoCheck:
            case OverriddenFormsOption.AddMissing:
                // An entry says that the mod overrides a record. It overrides none of a master that isn't listed any more, and
                // the entry could not be written
                bool IsListed(FormKey form) => form.IsNull || masters.TryLookupModKey(form.ModKey, reference: true, out _, out _);
                var held = _mod.OverriddenForms?.Select(x => x.FormKey).ToArray() ?? [];
                var kept = held.Where(IsListed).ToArray();
                // Without its entry, a master's change to an object, land or navmesh in a cell is lost: the game keeps the first plugin's
                // version. NewAtlantisPerimeterGate.esm (Starfield) lists none of its 217 navmeshes
                _overriddenForms.ExceptWith(kept);
                if (kept.Length == held.Length && _overriddenForms.Count == 0) break;
                kept = [..kept, ..InListOrder(_overriddenForms)];
                modHeader.SetOverriddenForms(kept.Length == 0 ? null : kept);
                break;
            case OverriddenFormsOption.Iterate:
                if (_overriddenForms.Count == 0)
                {
                    modHeader.SetOverriddenForms(null);
                }
                else
                {
                    modHeader.SetOverriddenForms(InListOrder(_overriddenForms));
                }
                break;
        }
    }

    private static IEnumerable<FormKey> InListOrder(IEnumerable<FormKey> forms) =>
        forms.OrderBy(x => x.ModKey.FileName.String)
            .ThenBy(x => x.ID);

    #endregion

    #region Transient types

    // By the game's number of their type
    private readonly SortedDictionary<uint, List<FormKey>> _transientTypes = new();

    // The game's own plugins list every scene and every topic with an EditorID, their own and overridden ones
    private void RegisterTransientTypes(IModHeaderCommon modHeader)
    {
        if (modHeader is not IModHeaderTransientTypes transientTypes) return;
        switch (_params.TransientTypesOption)
        {
            case TransientTypesOption.NoCheck:
                break;
            case TransientTypesOption.AddMissing:
                var held = transientTypes.TransientTypeLinks.Select(x => x.FormKey).ToHashSet();
                _recordIterationActions.Add(maj =>
                {
                    if (maj.Registration is not ITriggeringRecordRegistration registration
                        || transientTypes.TransientTypeNumber(registration.TriggeringRecordType) is not { } formType
                        || registration.TriggeringRecordType == RecordTypes.DIAL && string.IsNullOrEmpty(maj.EditorID)
                        || !held.Add(maj.FormKey))
                    {
                        return;
                    }
                    _transientTypes.GetOrAdd(formType).Add(maj.FormKey);
                });
                break;
            default:
                throw new NotImplementedException();
        }
    }

    private void SetTransientTypes(IModHeaderCommon modHeader)
    {
        if (modHeader is not IModHeaderTransientTypes transientTypes) return;
        foreach (var (formType, formKeys) in _transientTypes)
        {
            transientTypes.AddTransientTypeLinks(formType, formKeys);
        }
    }

    #endregion
}
using System.IO.Abstractions;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Cache.Internals;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records.Internals;
using Mutagen.Bethesda.Plugins.Utility;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Strings.DI;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Binary.Streams;

/// <summary>
/// Class containing all the extra meta bits for parsing
/// </summary>
public sealed class ParsingMeta
{
    /// <summary>
    /// Game constants meta object to reference for header length measurements
    /// </summary>
    public GameConstants Constants { get; }

    /// <summary>
    /// Masters to reference while reading
    /// </summary>
    public IReadOnlySeparatedMasterPackage MasterReferences { get; set; }

    /// <summary>
    /// Optional RecordInfoCache to reference while reading
    /// </summary>
    public RecordTypeInfoCacheReader? RecordInfoCache { get; set; }

    /// <summary>
    /// Optional LinkCache for cross-mod record type resolution
    /// </summary>
    public ILinkCache? LinkCache { get; set; }

    /// <summary>
    /// Masters to open on demand for cross-mod record type resolution, when no LinkCache was given
    /// </summary>
    internal LazyMasterLinkCaches? MasterLinkCaches { get; set; }

    /// <summary>
    /// Optional strings lookup to reference while reading
    /// </summary>
    public IStringsFolderLookup? StringsLookup { get; set; }

    /// <summary>
    /// Whether to do parallel work when possible
    /// </summary>
    public bool Parallel { get; set; }

    /// <summary>
    /// Tracker of whether within worldspace data section
    /// </summary>
    public bool InWorldspace { get; set; }

    /// <summary>
    /// Tracker of current major record version
    /// </summary>
    public ushort? FormVersion { get; set; }

    /// <summary>
    /// MajorRecordReader's ChildRecordRead.Headers (C58/W9): every major record after the first one read is read from
    /// its header alone
    /// </summary>
    internal bool ChildRecordsHeadersOnly { get; set; }

    /// <summary>
    /// With <see cref="ChildRecordsHeadersOnly"/>: whether the first record (the parent) has been started
    /// </summary>
    internal bool HeadersOnlyParentRead { get; set; }

    /// <summary>
    /// Mod header HEDR version
    /// </summary>
    public float? ModHeaderVersion { get; set; }

    /// <summary>
    /// ModKey of the mod being parsed
    /// </summary>
    public ModKey ModKey { get; }

    public EncodingBundle Encodings { get; set; } = new(MutagenEncoding._1252, MutagenEncoding._1252);

    public Language TranslatedTargetLanguage { get; set; } = TranslatedString.DefaultLanguage;

    /// <summary>The languages of the single texts, where the file read is IModExt.Duplicate's own</summary>
    internal TextLanguageMarks? TextLanguageMarks { get; set; }

    public bool ThrowOnUnknown { get; set; }

    /// <summary>The subrecord types the game's definitions name (<see cref="Mutagen.Bethesda.Plugins.Records.ForeignSubrecords"/>)</summary>
    internal Mutagen.Bethesda.Plugins.Records.ForeignSubrecords.TypeTable? KnownSubrecordTypes { get; set; }

    public IFileSystem FileSystem { get; set; } = IFileSystemExt.DefaultFilesystem;

    /// <summary>
    /// How plugin files opened for this read are shared (BinaryReadParameters.FileShare)
    /// </summary>
    public FileShare FileShare { get; set; } = PluginFileAccess.DefaultShare;

    /// <summary>
    /// Records sharing a FormKey already reported (DuplicateRecords.Found; shared by the parallel copies)
    /// </summary>
    internal Mutagen.Bethesda.Plugins.Records.DuplicateRecords.Set? Duplicates { get; set; }

    public ParsingMeta(
        GameConstants constants,
        ModKey modKey,
        IReadOnlySeparatedMasterPackage masterReferences)
    {
        Constants = constants;
        ModKey = modKey;
        MasterReferences = masterReferences;
    }

    public static implicit operator GameConstants(ParsingMeta bundle)
    {
        return bundle.Constants;
    }

    /// <summary>
    /// Creates a copy to hand to a parse that runs on another thread.<br/>
    /// Shared services (masters, caches, strings lookup, link cache) are carried over by reference,
    /// while per-record trackers such as <see cref="FormVersion"/> and <see cref="InWorldspace"/>
    /// become independent, so one thread setting or clearing them cannot affect another.
    /// </summary>
    internal ParsingMeta CloneForParallelParse()
    {
        return (ParsingMeta)MemberwiseClone();
    }

    public void ReportIssue(RecordType? recordType, string note)
    {
        // Nothing for now.  Need to implement
    }

    private void Absorb(StringsReadParameters? stringsReadParameters)
    {
        if (stringsReadParameters == null) return;
        TextLanguageMarks = stringsReadParameters.TextLanguageMarks;
        if (stringsReadParameters.TargetLanguage != null)
        {
            TranslatedTargetLanguage = stringsReadParameters.TargetLanguage.Value;
        }

        if (stringsReadParameters.NonLocalizedEncodingOverride == null)
        {
            var encodingProv = stringsReadParameters.EncodingProvider ?? MutagenEncoding.Default;
            Encodings = Encodings with
            {
                NonLocalized = encodingProv.GetEncoding(Constants.Release, TranslatedTargetLanguage)
            };
        }
        else
        {
            Encodings = Encodings with
            {
                NonLocalized = stringsReadParameters.NonLocalizedEncodingOverride
            };
        }

        if (stringsReadParameters.NonTranslatedEncodingOverride != null)
        {
            Encodings = Encodings with
            {
                NonTranslated = stringsReadParameters.NonTranslatedEncodingOverride
            };
        }
    }

    private void Absorb(BinaryReadParameters? readParameters)
    {
        if (readParameters == null) return;
        if (Constants.UsesStrings)
        {
            // With none given, the default language's encoding, as the write goes by it: read as 1252 and written as French, a
            // text changed with each pass
            Absorb(readParameters.StringsParam ?? new StringsReadParameters());
            if (readParameters.StringsParam == null && TranslatedTargetLanguage == Language.Japanese)
            {
                // Which language the plugin has isn't said, and code page 932 takes an English text's curly apostrophe and the letter
                // after it for one kanji. It is used where the caller names Japanese
                Encodings = Encodings with { NonLocalized = MutagenEncoding._utf8_Or1252Letters };
            }
        }
        else if (readParameters.StringsParam is { } texts)
        {
            // Oblivion, Fallout 3 and New Vegas have no strings files and no language of their own; an encoding named for
            // their text is used all the same (M86). An EncodingProvider goes by language, and isn't asked, as in official: it
            // would reach only the few texts that have a language, and leave them marked with another
            Encodings = new EncodingBundle(
                NonTranslated: texts.NonTranslatedEncodingOverride ?? Encodings.NonTranslated,
                NonLocalized: texts.NonLocalizedEncodingOverride ?? Encodings.NonLocalized);
        }
        ThrowOnUnknown = readParameters.ThrowOnUnknownSubrecord;
        Parallel = readParameters.Parallel;
        FileSystem = readParameters.FileSystem.GetOrDefault();
        FileShare = readParameters.FileShare;
        LinkCache = readParameters.LinkCache;
        MasterLinkCaches = readParameters.MasterLinkCaches;
        DuplicateFormKeys = readParameters.DuplicateFormKeys;
    }

    /// <summary>
    /// What reading does with records that share a FormKey (BinaryReadParameters.DuplicateFormKeys, C204)
    /// </summary>
    internal Mutagen.Bethesda.Plugins.Binary.Parameters.DuplicateFormKeyOption DuplicateFormKeys { get; set; }

    /// <summary>
    /// Starfield, DuplicateFormKeyOption.Refuse: a full read refuses the plugin when it is opened if its records share a
    /// FormKey. An overlay opens it, as in official, and refuses the group with the clash when it is read (AGroup.cs), so
    /// the rest of MissionsGalore.esm can be read and it stays in a load order.
    /// </summary>
    private static void CheckDuplicates(BinaryReadParameters param, GameRelease release, ModKey modKey,
        IReadOnlySeparatedMasterPackage masters, Func<Stream> openFile, bool disposeStream)
    {
        var constants = GameConstants.Get(release);
        if (param.DuplicateFormKeys != Mutagen.Bethesda.Plugins.Binary.Parameters.DuplicateFormKeyOption.Refuse
            || !constants.SeparateMasterLoadOrders)
        {
            return;
        }
        var stream = openFile();
        try
        {
            Mutagen.Bethesda.Plugins.Records.DuplicateFormKeyScan.ThrowIfAny(stream, constants, masters, modKey);
        }
        finally
        {
            if (disposeStream) stream.Dispose();
        }
    }

    private void ReadModHeaderVersion(ModHeaderFrame header)
    {
        foreach (var sub in header)
        {
            if (sub.RecordType == RecordTypes.HEDR)
            {
                ModHeaderVersion = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(sub.Content.Slice(0, 4));
                return;
            }
        }
    }

    public static ParsingMeta Factory(
        BinaryReadParameters param,
        GameRelease release,
        ModPath modPath)
    {
        return Factory(param, release, modPath, overlay: false);
    }

    /// <param name="overlay">Whether it is for an overlay, which isn't checked for duplicate FormKeys when opened</param>
    internal static ParsingMeta Factory(
        BinaryReadParameters param,
        GameRelease release,
        ModPath modPath,
        bool overlay)
    {
        var header = ModHeaderFrame.FromPath(modPath, release, fileSystem: param.FileSystem, share: param.FileShare);
        var rawMasters = param.MasterOverrides
            ?? MasterReferenceCollection.FromModHeader(modPath.ModKey, header);
        var masters = SeparatedMasterPackage.Factory(release, modPath.ModKey, header.MasterStyle, rawMasters, param.MasterFlagsLookup);
        if (!overlay
            && param.DuplicateFormKeys == Mutagen.Bethesda.Plugins.Binary.Parameters.DuplicateFormKeyOption.Refuse
            && GameConstants.Get(release).SeparateMasterLoadOrders)
        {
            Mutagen.Bethesda.Plugins.Records.DuplicateFormKeyScan.ThrowIfAny(modPath.Path, param.FileSystem.GetOrDefault(),
                () => PluginFileAccess.OpenRead(param.FileSystem, modPath.Path, param.FileShare),
                GameConstants.Get(release), masters, modPath.ModKey);
        }
        var meta = new ParsingMeta(GameConstants.Get(release), modPath.ModKey, masters);
        meta.ReadModHeaderVersion(header);
        meta.Absorb(param);
        return meta;
    }

    public static ParsingMeta Factory(
        BinaryReadParameters param,
        GameRelease release,
        ModKey modKey,
        Stream stream)
    {
        return Factory(param, release, modKey, stream, overlay: false);
    }

    /// <param name="overlay">Whether it is for an overlay, which isn't checked for duplicate FormKeys when opened</param>
    internal static ParsingMeta Factory(
        BinaryReadParameters param,
        GameRelease release,
        ModKey modKey,
        Stream stream,
        bool overlay)
    {
        var header = ModHeaderFrame.FromStream(stream, modKey, release);
        var rawMasters = param.MasterOverrides
            ?? MasterReferenceCollection.FromModHeader(modKey, header);
        stream.Position = 0;
        var masters = SeparatedMasterPackage.Factory(release, modKey, header.MasterStyle, rawMasters, param.MasterFlagsLookup);
        if (!overlay) CheckDuplicates(param, release, modKey, masters, () => stream, disposeStream: false);
        var meta = new ParsingMeta(GameConstants.Get(release), modKey, masters);
        meta.ReadModHeaderVersion(header);
        meta.Absorb(param);
        if (meta.Constants.UsesStrings && Enums.HasFlag(header.Flags, Mutagen.Bethesda.Plugins.Internals.Constants.Localized))
        {
            meta.StringsLookup = StringsLookupForStream(param, release, modKey);
        }
        return meta;
    }

    // A localized plugin's texts are string IDs, also in a stream (000892:CWPointLookoutFO4.esm read "!\r" for 21 0D 00 00, and a save
    // made that its name). A stream has no folder of its own, so the strings files are looked for where the caller says. Without that the
    // texts have their IDs and no string
    private static IStringsFolderLookup StringsLookupForStream(BinaryReadParameters param, GameRelease release, ModKey modKey)
    {
        var strings = param.StringsParam;
        if ((strings?.BsaFolderOverride ?? strings?.StringsFolderOverride) is not { } folder) return new StringsKeysOnlyLookup(modKey);
        return StringsFolderLookupOverlay.TypicalFactory(release, modKey, folder, strings, param.FileSystem);
    }

    /// <summary>
    /// The reading state for a plugin's header (TES4) alone (C58/W17): its masters as <see cref="Factory(BinaryReadParameters, GameRelease, ModPath)"/>
    /// takes them, without the checks that walk the rest of the file (how the mod stores its own FormIDs, duplicate
    /// FormKeys), which the header doesn't need. A master whose size isn't known is an error, as when the plugin is
    /// opened (C180).
    /// </summary>
    internal static ParsingMeta FactoryForModHeader(
        BinaryReadParameters param,
        GameRelease release,
        ModKey modKey,
        ModHeaderFrame header)
    {
        var rawMasters = param.MasterOverrides
            ?? MasterReferenceCollection.FromModHeader(modKey, header);
        var masters = SeparatedMasterPackage.Factory(release, modKey, header.MasterStyle, rawMasters, param.MasterFlagsLookup);
        var meta = new ParsingMeta(GameConstants.Get(release), modKey, masters);
        meta.ReadModHeaderVersion(header);
        meta.Absorb(param);
        return meta;
    }

    public static ParsingMeta FactoryNoMasters(
        BinaryReadParameters param,
        GameRelease release,
        ModKey modKey)
    {
        var meta = new ParsingMeta(GameConstants.Get(release), modKey, null!);
        meta.Absorb(param);
        return meta;
    }
}
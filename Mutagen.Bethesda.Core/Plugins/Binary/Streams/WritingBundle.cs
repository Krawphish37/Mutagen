using Noggog;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Utility;
using Mutagen.Bethesda.Strings;

namespace Mutagen.Bethesda.Plugins.Binary.Streams;

/// <summary>
/// Class containing all the extra meta bits for writing
/// </summary>
public sealed record WritingBundle(GameConstants Constants)
{
    /// <summary>
    /// Game constants meta object to reference for header length measurements
    /// </summary>
    public GameConstants Constants { get; } = Constants;

    /// <summary>
    /// Optional master references for easy access during write operations
    /// </summary>
    public IReadOnlyMasterReferenceCollection? MasterReferences { get; set; }

    internal IReadOnlySeparatedMasterPackage? SeparatedMasterPackage { get; set; }

    /// <summary>
    /// Optional strings writer for easy access during write operations
    /// </summary>
    public StringsWriter? StringsWriter { get; set; }

    /// <summary>
    /// Optional RecordInfoCache to reference while reading
    /// </summary>
    public RecordTypeInfoCacheReader? RecordInfoCache { get; set; }

    /// <summary>
    /// Tracker of current major record version
    /// </summary>
    public ushort? FormVersion { get; set; }

    /// <summary>
    /// Mod header HEDR version
    /// </summary>
    public float? ModHeaderVersion { get; set; }

    /// <summary>
    /// If a FormID has all zeros for the ID, but a non-zero mod index, then set mod index to zero as well.
    /// </summary>
    public bool CleanNulls { get; set; } = true;
    
    public Language? TargetLanguageOverride { get; set; }

    private EncodingBundle? _encodings;

    /// <summary>The encodings to write with: the ones set, else the game's</summary>
    public EncodingBundle Encodings
    {
        get => _encodings ?? Constants.Encodings;
        set => _encodings = value;
    }

    /// <summary>The encoding of a text stored in the plugin: the one set, else the game's for the language (M20)</summary>
    internal IMutagenEncoding NonLocalizedEncoding(Language language) =>
        _encodings?.NonLocalized ?? Mutagen.Bethesda.Strings.DI.MutagenEncoding.Default.GetEncoding(Constants.Release, language);

    /// <summary>
    /// The content is written only to be compared with a blank record's (PluginUtilityTranslation.IsBlank), and goes to no file
    /// </summary>
    internal bool ComparesContent { get; init; }

    /// <summary>What the mod's write does about texts its encoding can't hold (M20)</summary>
    internal TextWriteContext? TextWriting { get; set; }
    
    public IModFlagsGetter? Header { get; set; }

    /// <summary>What the mod's write knows about records' unread subrecords (M1)</summary>
    internal UnknownSubrecordsWriteContext? UnknownSubrecords { get; set; }

    /// <summary>The unread subrecords that go back into the record being written, null when it has none or they are left out</summary>
    internal ReadOnlyMemorySlice<byte>? UnknownSubrecordsPutBack { get; set; }
}
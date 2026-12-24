using System.IO.Abstractions;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Plugins.Records;
using Noggog;

namespace Mutagen.Bethesda.Plugins.Binary.Parameters;

/// <summary>
/// A transformer function to take in the typical given masters, and transform them to provide the masters for actual use
/// </summary>
public delegate IReadOnlyCollection<ModKey> MastersContentCustomOverride(IReadOnlyCollection<ModKey> inputMasters);

/// <summary>
/// Parameter object for customizing binary export job instructions
/// </summary>
public sealed record BinaryWriteParameters
{
    public static BinaryWriteParameters Default => new();

    /// <summary>
    /// Flag to specify what logic to use to keep a mod's ModKey in sync with its path
    /// </summary>
    public ModKeyOption ModKey { get; init; } = ModKeyOption.ThrowIfMisaligned;

    /// <summary>
    /// Logic to use to keep a mod's master list content in sync<br/>
    /// This setting is just used to sync the contents of the list, not the order
    /// </summary>
    public MastersListContentOption MastersListContent { get; init; } = MastersListContentOption.Iterate;
    
    /// <summary>
    /// A transformer function to take in the typical given masters, and transform them to provide the masters for actual use <br />
    /// The masters given as input will be the results of the <see cref="MastersListContent" /> parameter <br />
    /// The results given by the override will be sorted by the sorting rules specified elsewhere
    /// </summary>
    public MastersContentCustomOverride? MastersContentCustomOverride { get; init; }

    /// <summary>
    /// Logic to use to keep a mod's record count in sync
    /// </summary>
    public RecordCountOption RecordCount { get; init; } = RecordCountOption.Iterate;

    /// <summary>
    /// Logic to use to keep a mod's master list ordering in sync<br/>
    /// This setting is just used to sync the order of the list, not the content
    /// </summary>
    public AMastersListOrderingOption? MastersListOrdering { get; init; }

    /// <summary>
    /// Logic to use to locate a mod header's next formID to use based on the record content
    /// </summary>
    public NextFormIDOption NextFormID { get; init; } = NextFormIDOption.Iterate;

    /// <summary>
    /// Logic to use to determine minimum allowed FormID.  Null is default behavior, which checks header version
    /// </summary>
    public AMinimumFormIdOption MinimumFormID { get; init; } = new AutomaticLowerFormIdRangeOption();

    /// <summary>
    /// Logic to use to ensure a mod's formIDs are unique.<br/>
    /// If there is a collision, an ArgumentException will be thrown.
    /// </summary>
    public FormIDUniquenessOption FormIDUniqueness { get; init; } = FormIDUniquenessOption.Iterate;

    /// <summary>
    /// Logic to use to ensure a mod's formIDs are compacted according to a mod's header flags.<br/>
    /// If there is a record outside the allowed setting, an ArgumentException will be thrown.
    /// </summary>
    public FormIDCompactionOption FormIDCompaction { get; init; } = FormIDCompactionOption.Iterate;

    /// <summary>
    /// Logic to use to set a mod's size flags (Small/Light, Medium, Full) and Master flag in its header (default
    /// NoCheck: written as the mod holds them)
    /// </summary>
    public HeaderSizeFlagsOption HeaderSizeFlags { get; init; } = HeaderSizeFlagsOption.NoCheck;

    /// <summary>
    /// Optional StringsWriter override, for mods that are able to localize. It is used when the mod's Localized flag is set
    /// (<see cref="IModGetter.UsingLocalization"/>), and ignored otherwise.<br/>
    /// A write to a path makes its own when none is given. A write to a stream has no folder for strings files: it uses the one
    /// given, which the caller disposes, or without one it writes a localized mod as one that isn't, each text in one language
    /// (<see cref="TargetLanguageOverride"/>, or the text's own). The languages left out are listed in
    /// <see cref="UnencodableTextReport"/>.
    /// </summary>
    public StringsWriter? StringsWriter { get; init; }

    /// <summary>Takes the texts of a localized mod that is written to nowhere (UnencodableTexts.List)</summary>
    internal StringsWriter? ListingStringsWriter { get; init; }

    /// <summary>Filled by the write with the languages its texts are marked with (IModExt.Duplicate)</summary>
    internal System.Collections.Concurrent.ConcurrentDictionary<Language, byte>? TextLanguages { get; init; }

    /// <summary>Keeps the language of each text for the read of the written file (IModExt.Duplicate)</summary>
    internal TextLanguageMarks? TextLanguageMarks { get; init; }

    /// <summary>
    /// Masters that the list starts with, used or not, in this order; the others in use stand behind them (IModExt.Duplicate).
    /// Left aside when the list would be too long for a file
    /// </summary>
    internal IReadOnlyList<ModKey>? LeadingMasters { get; init; }
        
    /// <summary>
    /// If writing a localizable mod that has localization off, which language to output as the embedded strings.
    /// If left null, each individual TranslatedString will use its current TargetLanguage
    /// </summary>
    public Language? TargetLanguageOverride { get; init; }

    /// <summary>
    /// Whether a localized mod gets its three strings files for every language of the game, also for those its texts don't have. A text
    /// that lacks one is written there in its own language, else in English, else in any, the first that the language's encoding holds. If it
    /// holds none, the write does as <see cref="UnencodableText"/> says: English files are in Windows-1252, and hold no Russian letters.
    /// Without this, files are written for the languages that occur in the mod.
    /// By the game's code, Fallout 4 stops while loading a localized plugin that has no strings files in the player's language
    /// </summary>
    public bool StringsFilesForAllLanguages { get; init; }

    /// <summary>
    /// If a FormID has all zeros for the ID, but a non-zero mod index, then set mod index to zero as well.
    /// </summary>
    public bool CleanNulls { get; init; } = true;

    /// <summary>
    /// Encoding overrides to use for embedded strings
    /// </summary>
    public EncodingBundle? Encodings { get; init; }

    /// <summary>
    /// A class representing how to handle when lower formID ranges are used in a non-allowed way. <br />
    /// Typically this occurs when the lower ranges are used without any masters present.
    /// By default a master is added as a placeholder, see <see cref="AddPlaceholderMasterIfLowerRangeDisallowed"/>
    /// </summary>
    public ALowerRangeDisallowedHandlerOption LowerRangeDisallowedHandler { get; init; } = new AddPlaceholderMasterIfLowerRangeDisallowed();

    /// <summary>
    /// Required for games with Separated Load Order lists per master type
    /// </summary>
    public IReadOnlyCache<IModMasterStyledGetter, ModKey>? MasterFlagsLookup { get; init; }

    /// <summary>
    /// Whether to use multithreading when possible
    /// </summary>
    public ParallelWriteParameters Parallel { get; init; } = new();
    
    /// <summary>
    /// FileSystem to write to
    /// </summary>
    public IFileSystem? FileSystem { get; init; }

    /// <summary>
    /// Logic to use to ensure a mod overridden forms list is accurate
    /// </summary>
    public OverriddenFormsOption OverriddenFormsOption { get; init; } = OverriddenFormsOption.AddMissing;

    /// <summary>
    /// Logic to use to ensure the header's list of scenes and named topics is accurate (Fallout 4 and Starfield)
    /// </summary>
    public TransientTypesOption TransientTypesOption { get; init; } = TransientTypesOption.AddMissing;

    /// <summary>
    /// What to do with a record's unread subrecords (UnknownSubrecords) that can't be written back: leave them out (the
    /// default; the record is listed in <see cref="UnknownSubrecordsReport"/>), or refuse the write
    /// </summary>
    public UnknownSubrecordsDropOption UnknownSubrecordsDrop { get; init; } = UnknownSubrecordsDropOption.Drop;

    /// <summary>
    /// Filled by the write with the records whose unread subrecords were left out, and why
    /// (<see cref="UnknownSubrecordsWriting.ListDropped"/> runs a write to nowhere for it)
    /// </summary>
    public UnknownSubrecordsReport? UnknownSubrecordsReport { get; init; }

    /// <summary>
    /// What to do with a text that holds a character the write's encoding has no place for: write it as the encoding does
    /// (a "?", often) and list it in <see cref="UnencodableTextReport"/>, or refuse the write. When this is not set, a write
    /// with a report lists it, and one without refuses.<br/>
    /// A text stored in the plugin is written in the encoding of its language (<see cref="TargetLanguageOverride"/>, else
    /// the text's own: the one it was read in) for the game, unless <see cref="Encodings"/> names one. So name the
    /// plugin's language when it is read, as when it is written.
    /// </summary>
    public UnencodableTextOption? UnencodableText { get; init; }

    /// <summary>
    /// Filled by the write with the texts that were not written as they are, and those whose string ID no strings file had a text
    /// for (<see cref="Mutagen.Bethesda.Plugins.Binary.Translations.UnencodableText.MissingStringsKey"/>) or that have none in the
    /// language a plugin that isn't localized is written in, each with its record. A localized mod written to a stream without a
    /// <see cref="StringsWriter"/> adds the languages it leaves out
    /// (<see cref="Mutagen.Bethesda.Plugins.Binary.Translations.UnencodableText.LeftOutLanguage"/>), and one written with
    /// <see cref="StringsFilesForAllLanguages"/> the languages whose files hold none of a text's strings
    /// (<see cref="Mutagen.Bethesda.Plugins.Binary.Translations.UnencodableText.LackedLanguage"/>)
    /// (<see cref="UnencodableTexts.List"/> runs a write to nowhere for it)
    /// </summary>
    public UnencodableTextReport? UnencodableTextReport { get; init; }

    /// <summary>
    /// Aligns a mod's ModKey to a path's implied ModKey.
    /// Will adjust its logic based on the MasterFlagSync option:
    ///  - ThrowIfMisaligned:  If the path and mod do not match, throw.
    ///  - CorrectToPath:  If the path and mod do not match, use path's key.
    /// </summary>
    /// <param name="mod">Mod to check and adjust</param>
    /// <param name="path">Path to compare to</param>
    /// <returns>ModKey to use</returns>
    /// <exception cref="ArgumentException">If misaligned and set to ThrowIfMisaligned</exception>
    public ModKey RunMasterMatch(IModGetter mod, FilePath path)
    {
        if (ModKey == ModKeyOption.NoCheck) return mod.ModKey;
        if (!Plugins.ModKey.TryFromNameAndExtension(path.Name, out var pathModKey))
        {
            throw new ArgumentException($"Could not convert path to a ModKey to compare against: {Path.GetFileName(path)}");
        }
        switch (ModKey)
        {
            case ModKeyOption.ThrowIfMisaligned:
                if (mod.ModKey != pathModKey)
                {
                    throw new ArgumentException($"ModKeys were misaligned: {mod.ModKey} != {pathModKey}.  " +
                                                $"Export to a file that matches the mod object's ModKey, or " +
                                                $"modify your {nameof(BinaryWriteParameters)}.{nameof(ModKey)} parameters " +
                                                $"to override this behavior.");
                }
                return mod.ModKey;
            case ModKeyOption.CorrectToPath:
                return pathModKey;
            default:
                throw new NotImplementedException();
        }
    }
}
using System.Collections.Concurrent;
using System.IO.Abstractions;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Meta;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Strings.DI;
using Noggog;
using Noggog.IO;

namespace Mutagen.Bethesda;

public static class IModExt
{

    /// <summary>
    /// Returns the top-level Group getter object associated with the given Major Record Type.
    /// </summary>
    /// <returns>Group getter object associated with the given Major Record Type</returns>
    /// <typeparam name="TMajor">The type of Major Record to get the Group for</typeparam>
    /// <exception cref="ArgumentException">
    /// An unexpected TMajor type will throw an exception.<br />
    /// Unexpected types include: <br />
    ///   - Major Record Types that are not part of this game type.  (Querying for Oblivion records on a Skyrim mod) <br />
    ///   - Nested types, where there is not just one top level group that contains given type (Placed Objects) <br />
    ///   - A setter type is requested from a getter only object. <br />
    /// </exception>
    public static IGroupGetter<TMajor> GetTopLevelGroup<TMajor>(this IModGetter mod) 
        where TMajor : IMajorRecordGetter
    {
        return mod.TryGetTopLevelGroup<TMajor>() ?? throw new ArgumentException($"Unknown major record type: {typeof(TMajor)}");
    }

    /// <summary>
    /// Returns the top-level Group getter object associated with the given Major Record Type.
    /// </summary>
    /// <returns>Group getter object associated with the given Major Record Type</returns>
    /// <param name="mod">Mod containing the Group</param>
    /// <param name="type">The type of Major Record to get the Group for</param>
    /// <exception cref="ArgumentException">
    /// An unexpected TMajor type will throw an exception.<br />
    /// Unexpected types include: <br />
    ///   - Major Record Types that are not part of this game type.  (Querying for Oblivion records on a Skyrim mod) <br />
    ///   - Nested types, where there is not just one top level group that contains given type (Placed Objects) <br />
    ///   - A setter type is requested from a getter only object. <br />
    /// </exception>
    public static IGroupGetter GetTopLevelGroup(this IModGetter mod, Type type)
    {
        return mod.TryGetTopLevelGroup(type) ?? throw new ArgumentException($"Unknown major record type: {type}");
    }

    /// <summary>
    /// Returns the Group object associated with the given Major Record Type.
    /// </summary>
    /// <returns>Group object associated with the given Major Record Type</returns>
    /// <typeparam name="TMajor">The type of Major Record to get the Group for</typeparam>
    /// <exception cref="ArgumentException">
    /// An unexpected TMajor type will throw an exception.
    /// Unexpected types include:
    ///   - Major Record Types that are not part of this game type.  (Querying for Oblivion records on a Skyrim mod)
    ///   - A setter type is requested from a getter only object.
    /// </exception>
    public static IGroup<TMajor> GetTopLevelGroup<TMajor>(this IMod mod)
        where TMajor : IMajorRecord
    {
        return mod.TryGetTopLevelGroup<TMajor>() ?? throw new ArgumentException($"Unknown major record type: {typeof(TMajor)}");
    }

    /// <summary>
    /// Returns the top-level Group getter object associated with the given Major Record Type.
    /// </summary>
    /// <returns>Group getter object associated with the given Major Record Type</returns>
    /// <param name="mod">Mod containing the Group</param>
    /// <param name="type">The type of Major Record to get the Group for</param>
    /// <exception cref="ArgumentException">
    /// An unexpected TMajor type will throw an exception.<br />
    /// Unexpected types include: <br />
    ///   - Major Record Types that are not part of this game type.  (Querying for Oblivion records on a Skyrim mod) <br />
    ///   - Nested types, where there is not just one top level group that contains given type (Placed Objects) <br />
    ///   - A setter type is requested from a getter only object. <br />
    /// </exception>
    public static IGroup GetTopLevelGroup(this IMod mod, Type type)
    {
        return mod.TryGetTopLevelGroup(type) ?? throw new ArgumentException($"Unknown major record type: {type}");
    }

    public static MasterStyle GetMasterStyle(this IModFlagsGetter mod)
    {
        bool small = mod.CanBeSmallMaster && mod.IsSmallMaster;
        bool medium = mod.CanBeMediumMaster && mod.IsMediumMaster;
        
        if (small && medium)
        {
            throw new ModHeaderMalformedException(mod.ModKey, "Mod was both a light and medium master");
        }

        if (small) return MasterStyle.Small;
        if (medium) return MasterStyle.Medium;
        return MasterStyle.Full;
    }

    /// <summary>
    /// Duplicates a mod with a new ModKey.
    /// </summary>
    /// <param name="mod">Mod to duplicate</param>
    /// <param name="newModKey">ModKey for the duplicated mod</param>
    /// <returns>The duplicated mod with ModKey newModKey</returns>
    /// <exception cref="ArgumentException">If  ModKey types of mod.ModKey and newModKey do not match</exception>
    public static IMod Duplicate(this IModGetter mod, ModKey newModKey)
    {
        return mod.Duplicate(newModKey, masterFlagsLookup: null);
    }

    /// <summary>
    /// Duplicates a mod with a new ModKey.
    /// </summary>
    /// <param name="mod">Mod to duplicate</param>
    /// <param name="newModKey">ModKey for the duplicated mod</param>
    /// <param name="masterFlagsLookup">
    /// Lookup providing master style information for each master.
    /// Required for games with separated master load orders (e.g. Starfield), when the mod uses any master.
    /// </param>
    /// <returns>The duplicated mod with ModKey newModKey</returns>
    /// <exception cref="ArgumentException">If  ModKey types of mod.ModKey and newModKey do not match</exception>
    public static IMod Duplicate(
        this IModGetter mod,
        ModKey newModKey,
        IReadOnlyCache<IModMasterStyledGetter, ModKey>? masterFlagsLookup)
    {
        if (mod.ModKey.Type != newModKey.Type) throw new ArgumentException("ModKey types must match");

        var oldModKey = mod.ModKey;
        var fileSystem = new FileSystem();
        using var tmp = TempFolder.Factory();
        var fileSystemRoot = tmp.Dir;
        var oldModPath = new ModPath(oldModKey, fileSystem.Path.Combine(fileSystemRoot, oldModKey.FileName.String));

        // Write mod to file system. The translated texts in UTF-8, the strings files too, and read so below: the files are this
        // method's own, and no letter of any language is lost in them. The other texts in the game's 1252, as a path in a slot of
        // fixed length has room for more letters in it, and in UTF-8 only if one has a letter outside 1252, which code or another
        // encoding put there
        var utf8 = new MutagenEncodingProvider(MutagenEncoding._utf8);
        var languages = new ConcurrentDictionary<Language, byte>();
        var report = new UnencodableTextReport();
        var encodings = new EncodingBundle(NonTranslated: MutagenEncoding._1252, NonLocalized: MutagenEncoding._utf8);
        // The copy gets the mod's own master list, and behind it what is in use besides. The file has that list too: a number set
        // on a condition (Oblivion, Fallout 3, New Vegas) counts by the mod's list, is written as it is, and is read back as a link.
        // Not in Starfield, which has no such numbers and would ask for the size of a master that nothing uses
        var listed = mod.MasterReferences.Where(x => x.Master != oldModKey && x.Master != newModKey).ToArray();
        var writesListed = listed.Length > 0 && !GameConstants.Get(mod.GameRelease).SeparateMasterLoadOrders;
        Write();
        // A text written in another language than its own is listed too, whole
        var letterLost = report.Texts.Any(x => x.Written.Length > 0 && x.Written != x.Text);
        if (letterLost) encodings = encodings with { NonTranslated = MutagenEncoding._utf8 };
        // Whether the texts have several languages, which decides about one written in another (DuplicateCanHold), is known only now
        if (letterLost || (languages.Count > 1 && report.Texts.Any(x => x.Written.Length > 0))) Write();

        void Write() => mod.WriteToBinary(oldModPath, BinaryWriteParameters.Default with
        {
            FileSystem = fileSystem,
            MasterFlagsLookup = masterFlagsLookup,
            MastersContentCustomOverride = writesListed ? WithListed : null,
            MastersListOrdering = writesListed ? new MastersListOrderingEnumOption { Option = MastersListOrderingOption.NoCheck } : null,
            UnencodableText = UnencodableTextOption.List,
            UnencodableTextReport = report,
            Encodings = encodings,
            StringsWriter = mod.UsingLocalization
                // A text that wasn't found has no ID in the duplicate, whose name no strings file has
                ? new StringsWriter(mod.GameRelease, oldModKey, fileSystem.Path.Combine(fileSystemRoot, "Strings"), utf8, fileSystem) { KeepsStringsKeys = false }
                : null,
            TextLanguages = languages
        });

        IReadOnlyCollection<ModKey> WithListed(IReadOnlyCollection<ModKey> used)
        {
            var added = used.Where(x => listed.All(l => l.Master != x)).Order(ModKey.AlphabeticalAndMastersFirst);
            var all = listed.Select(x => x.Master).Concat(added).ToArray();
            // More than a file can list, but those in use may fit
            return all.Length <= Constants.PluginMasterLimit ? all : used.Order(ModKey.AlphabeticalAndMastersFirst).ToArray();
        }

        // Rename mod file
        var newModPath = new ModPath(newModKey, fileSystem.Path.Combine(fileSystemRoot, newModKey.FileName.String));
        fileSystem.File.Move(oldModPath, newModPath);

        // Rename strings files
        var stringsDir = fileSystem.Path.Combine(fileSystemRoot, "Strings");
        if (fileSystem.Directory.Exists(stringsDir))
        {
            foreach (var file in fileSystem.Directory.EnumerateFiles(stringsDir))
            {
                var fileName = fileSystem.Path.GetFileName(file);
                if (fileName.StartsWith(oldModKey.Name))
                {
                    fileSystem.File.Move(file, fileSystem.Path.Combine(stringsDir, newModKey.Name + fileName[oldModKey.Name.Length..]));
                }
            }
        }

        // Read renamed mod as new mod
        var duplicateInto = ModFactory.ImportSetter(newModPath, mod.GameRelease, BinaryReadParameters.Default with
        {
            FileSystem = fileSystem,
            MasterFlagsLookup = masterFlagsLookup,
            // A read takes the masters' names for 1252
            MasterOverrides = MasterReferenceCollection.FromModHeader(newModKey,
                ModHeaderFrame.FromPath(newModPath, mod.GameRelease, fileSystem: fileSystem), encodings.NonTranslated),
            StringsParam = new StringsReadParameters()
            {
                EncodingProvider = utf8,
                NonTranslatedEncodingOverride = encodings.NonTranslated,
                NonLocalizedEncodingOverride = encodings.NonLocalized,
                // The language the mod's texts are marked with, where it is one
                TargetLanguage = languages.Count == 1 ? languages.Keys.Single() : null
            }
        });

        // Where the file has the masters in use alone, sorted by name, the copy gets its list here
        var masters = duplicateInto.ModHeader.MasterReferences;
        var added = masters.Where(x => listed.All(l => l.Master != x.Master));
        masters.SetTo(listed.Select(x => x.DeepCopy()).Concat(added).ToArray());
        return duplicateInto;
    }

    /// <summary>
    /// Converts a FormKey to a FormID representation, with its mod index calibrated
    /// against the mod's master references.
    /// <br/>
    /// Note: This rebuilds a SeparatedMasterPackage on each call. If you need to convert
    /// many FormKeys, it is more efficient to create a SeparatedMasterPackage once and call
    /// <see cref="IReadOnlySeparatedMasterPackage.GetFormID"/> directly.
    /// </summary>
    /// <param name="mod">Mod to use as context for the conversion</param>
    /// <param name="formKey">FormKey to convert</param>
    /// <param name="masterFlagLookup">
    /// Lookup providing master style information for each master.
    /// Required for games with separated master load orders (e.g. Starfield).
    /// Can be null for legacy games (e.g. Skyrim, Oblivion, Fallout 4).
    /// </param>
    /// <returns>FormID calibrated to the mod's master list</returns>
    /// <exception cref="UnmappableFormIDException">If the FormKey's ModKey is not present in the mod's masters</exception>
    public static FormID GetFormID(
        this IModGetter mod,
        FormKey formKey,
        IReadOnlyCache<IModMasterStyledGetter, ModKey>? masterFlagLookup = null)
    {
        var masters = new MasterReferenceCollection(mod.ModKey, mod.MasterReferences);
        var package = SeparatedMasterPackage.Factory(
            mod.GameRelease,
            mod.ModKey,
            mod.GetMasterStyle(),
            masters,
            masterFlagLookup);

        return package.GetFormID(formKey);
    }
}
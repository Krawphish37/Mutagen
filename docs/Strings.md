# Strings Files
Newer Bethesda titles come with the ability for a single string record to have multiple different translations in different languages.  

If a strings flag in the mod is turned on, then seprate `.strings` files are included as part of the mod "package".  This file contains an index to string mapping to alternate translations for a language.  On the mod file binary side, string record contents are replaced with an index that can be used to lookup a value in the strings files for the language desired.  

This section deals with how Mutagen itself interacts with Strings file concepts. You can read more about strings file structures on more generic modding documentation websites.

## Within Generated Classes
Within its generated classes, Mutagen exposes members of type `TranslatedString`.  This class provides the embedded language as a direct string, but also acts like a dictionary when localization is enabled and there are multiple potential languages.

`TranslatedString` queries and loads data in a lazy fashion.  Strings files for any given language will not be loaded until they are asked for.   Loose strings file located for per language will be used if present, otherwise BSAs will be searched for the applicable strings language file. 

All operations are threadsafe for `TranslatedString`.

### Strings That Aren't Found
A localized plugin holds an ID for each string. If no strings file that was read has the ID, the `TranslatedString` has no string in any language, but it still has the ID (`StringsKey`). This is what you get when a plugin is read in a folder without its strings files and archives. `StringsReadParameters.StringsFolderOverride` and `BsaFolderOverride` name the folders to look in for a plugin that is read outside the `Data` folder.

What an export does with such a string:

- **Into the plugin it was read from, localized:** the ID stays as it is, so the string is there again once the plugin is back beside its strings files. This only helps as long as no string is new or changed: the export then writes loose strings files that hold the new strings only, and loose files are used in place of the ones in an archive. Read the plugin with its strings files if you mean to change its strings.
- **Into any other plugin:** the ID means nothing there, so the string is lost. A record overridden into a patch has no name, for example.

By default nothing is said about it. Give the export a report (`BinaryWriteParameters.UnencodableTextReport`) to have each such record listed with its ID, or set `UnencodableText` to `Refuse` to have the export refused.

### Simple String Access
If a mod is not localized, then strings are embedded.  You can easily get access to this string.

``` { .cs hl_lines=3-4}
Npc npc = ...;

System.Console.WriteLine($"Name: {npc.Name}");
npc.Name = "New Name";
```

### Default Language

When localization is turned on, then the simple string accesses the "default language", which is English, normally.   You can set the default language via a static field:
``` { .cs hl_lines=3 }
Npc npc = ...;

TranslatedString.DefaultLanguage = Language.French;

System.Console.WriteLine($"French name: {npc.Name}");
npc.Name = "Lutin";
```

!!! danger "Future Expansion"
    The route for setting the default language may change in the future to be less static, so use with caution.

### Multi-Language Support
`TranslatedString` also acts as a language dictionary when localization is turned on, allowing access to all the alternate strings for each language.
``` { .cs hl_lines="3 8" }
Npc npc = ...;

if (npc.Name.TryLookup(Language.French, out var frenchString))
{
    System.Console.WriteLine($"French name: {frenchString}");
}

npc.Name.Set(Language.French, "Lutin");
```

## Direct Strings File Access
Mutagen has API for interacting with strings files and folders directly.

### Reading Single Strings File
This class lightly wraps the data from a single strings file, indexing the available string keys but doing no parsing on the strings themselves.  The raw string byte data is cached internally for easy random access.  Strings are parsed from the raw data on lookup, and the results not cached.  
All operations on `StringsLookupOverlay` are threadsafe.

``` { .cs hl_lines=3-4 }
uint key = 1234;

var stringsOverlay = new StringsLookupOverlay(pathToStringsFile);
if (stringsOverlay.TryLookup(key, out var containedString))
{
    System.Console.WriteLine($"{pathToStringsFile} contained {key}: {containedString}");
}
```  

### Reading Strings Folder
This class overlays on top an entire data folder, allowing lazy access to all strings files within, both loose and inside BSA files.  Internal StringLookupOverlays will be created and cached when required to serve a query.  Loose strings files for a query will have priority, followed by the first applicable strings files found in the BSAs.  All operations on `StringsFolderLookupOverlay` are threadsafe.

``` { .cs hl_lines=6-7 }
ModKey modKey = ...;
uint key = 1234;
Language language = Language.English;
StringsSource source = StringsSource.DL;

var stringsFolderOverlay = StringsFolderLookupOverlay.TypicalFactory(pathToDataFolder);
if (stringsFolderOverlay.TryLookup(source, language, modKey, key, out var containedString))
{
    System.Console.WriteLine($"{source} {language} contained {key}: {containedString}");
}
```

### Writing a Strings File
A class for exporting strings of various languages into the appropriate strings files.  This currently only supports export into Loose Files, not into a packed BSA.  A `StringsWriter` can be loaded with strings, and then exports to disk when disposed.
```csharp
ModKey modKey = ...;
StringsSource source = StringsSource.DL;
TranslatedString myStr = new TranslatedString();
myStr.String = "Goblin";
myStr.Set(Language.French, "Lutin");

using (var stringsWriter = new StringsWriter(modKey, pathToStringsFolder))
{
    uint key = stringsWriter.Register(myStr, source);
    System.Console.WriteLine($"{myStr} was registered into the strings files for {source} under key: {key}.");
}
```

## Exporting Mods with Localization
When exporting a mod, you can control whether strings are localized (written to separate `.strings` files) or embedded directly in the mod file.

### Localization Flag
The localization behavior is controlled by the `Localization` flag in the mod header:
```csharp
SkyrimMod mod = ...;

// Enable localization - strings will be written to separate .strings files
mod.ModHeader.Flags = mod.ModHeader.Flags.SetTo(SkyrimModHeader.HeaderFlag.Localized, true);

// Disable localization - strings will be embedded in the mod file
mod.ModHeader.Flags = mod.ModHeader.Flags.SetTo(SkyrimModHeader.HeaderFlag.Localized, false);
```

### Localized Export (Localization On)
When the `Localized` flag is set, Mutagen will:
- Write each language to separate `.strings` files (e.g., `MyMod_English.STRINGS`, `MyMod_French.STRINGS`)
- Replace string content in the mod file with numeric indices that reference the strings files
- Export all languages that have been set on `TranslatedString` objects

Fallout 4 and Starfield have strings files for some of the languages only. An export with a string in another language, such as Korean, is refused before anything is written.

```csharp
SkyrimMod mod = ...;
mod.ModHeader.Flags = mod.ModHeader.Flags.SetTo(SkyrimModHeader.HeaderFlag.Localized, true);

Npc npc = mod.Npcs.AddNew();
npc.Name = new TranslatedString("Goblin");
npc.Name.Set(Language.French, "Lutin");
npc.Name.Set(Language.Spanish, "Duende");

await mod.BeginWrite
    .ToPath(modPath)
    .WithDefaultLoadOrder()
    .WriteAsync();

// This will create separate strings files:
// - MyMod_English.STRINGS (contains "Goblin")
// - MyMod_French.STRINGS (contains "Lutin")
// - MyMod_Spanish.STRINGS (contains "Duende")
```

#### Strings That Lack a Language
The game looks for a string in the files of its own language only, and shows "LOOKUP FAILED!" if the ID isn't there. So a string that lacks one of the mod's languages is written into that language's files too: in its own default language, else in English, else in any language it has, the first of these that the file's encoding can hold. If it can hold none of them, the string stays without that language: a name that has only Russian isn't written into the English files, which are in Windows-1252.

```csharp
// In a mod whose other strings have English, French and German
npc.Name = "Goblin";
// All three languages' files get "Goblin". The TranslatedString itself isn't changed: it still has one language
```

Two kinds of strings are left without it: a string of a plugin whose own files lack it in that language stays as those files have it until you change it, and a string whose default language you set to null is written only in the languages it still has. The strings you register with a `StringsWriter` yourself, by language, are written as you give them.

#### All Three Files of a Language
A localized plugin needs its `.STRINGS`, `.DLSTRINGS` and `.ILSTRINGS` files, also the empty ones, in the language the game runs in. By the code of Fallout 4 the game doesn't check whether they are there, and a missing one can end it while it loads. Mutagen writes all three for every language that occurs in the mod, but none for a language that doesn't, unless you ask for them ([Files for All Languages](#files-for-all-languages)). So a mod with English strings alone is safe in an English game only. Unless you ship translations, leave the `Localized` flag off.

Every export numbers the strings anew, and writes files for the languages the mod's strings have. A strings file from an earlier export stays where it is if its language is no longer in the mod, and its old IDs then stand for other strings. Delete such files yourself.

#### Files for All Languages
The plugins of Skyrim, Fallout 4 and Starfield come with strings files in every language of the game.  A game looks in the files of its own language only.  By its code, Fallout 4 stops while it loads a localized plugin that has no files in the player's language.

`WithStringsFilesForAllLanguages` writes all three files for every language of the game, also for those that the mod's strings don't have:
```csharp
await mod.BeginWrite
    .ToPath(modPath)
    .WithDefaultLoadOrder()
    .WithStringsFilesForAllLanguages()
    .WriteAsync();
```

A string that lacks a language is written there in its own default language, else in English, else in any it has: the first of these that the encoding of that language's files can hold.  The two kinds of strings that are left without a language ([Strings That Lack a Language](#strings-that-lack-a-language)) are left without it here too.

Mutagen writes the English files in Windows-1252, which has no Russian or Japanese letters and only some of the Polish ones.  A name that has only Russian would be question marks there, so the export is refused, as it is for any text that its encoding can't hold.  Give such a mod English strings too.  To export it all the same, give a report (`BinaryWriteParameters.UnencodableTextReport`): it lists each such string, with the language in `LackedLanguage`.  In Skyrim LE each language's files have an encoding of their own: French accents don't fit into the Russian files, for example.

The option is off by default, as it adds up to 33 files beside a mod.  A mod that isn't localized needs no strings files at all.

### Embedded Export (Localization Off)
When the `Localized` flag is not set, Mutagen will:
- Embed the default language's string values directly in the mod file
- Not generate any `.strings` files
- Ignore all non-default language translations, unless a string has none in the default language: then the English one is embedded, else the first other one, if the plugin's encoding can hold it


```csharp
SkyrimMod mod = ...;
mod.ModHeader.Flags = mod.ModHeader.Flags.SetTo(SkyrimModHeader.HeaderFlag.Localized, false);

Npc npc = mod.Npcs.AddNew();
npc.Name = new TranslatedString("Goblin");
npc.Name.Set(Language.French, "Lutin");  // This will be ignored during export

await mod.BeginWrite
    .ToPath(modPath)
    .WithDefaultLoadOrder()
    .WriteAsync();

// The mod file will contain "Goblin" embedded directly
// French translation will not be exported
```

### Setting Target Language for Embedded Export
When exporting with localization disabled, you can specify which language should be used as the embedded value:
```csharp
await mod.BeginWrite
    .ToPath(modPath)
    .WithDefaultLoadOrder()
    .WithTargetLanguage(Language.French)
    .WriteAsync();

// This will embed the French translation values instead of the default language
```

### Export to a Stream
A stream has no folder to put strings files in. When a mod with the `Localized` flag is written with `WriteToBinary(stream, param)`:

- With a `StringsWriter` in the parameters, the plugin is localized, and its strings go to that writer. Dispose the writer yourself: that is what writes the strings files.
- Without one, the plugin is written as one that isn't localized. The flag is off in the stream (the mod object keeps it), and each string is embedded in one language: its target language, or `TargetLanguageOverride`. The other languages are left out. `UnencodableTextReport` lists them, and the export is refused only if `UnencodableText` is set to `Refuse`.

```csharp
using (var stringsWriter = new StringsWriter(mod.GameRelease, mod.ModKey, stringsOutputFolder, MutagenEncoding.Default))
{
    mod.WriteToBinary(stream, new BinaryWriteParameters() { StringsWriter = stringsWriter });
}
```

### Custom StringsWriter
For advanced scenarios, you can provide a custom `StringsWriter` to control the strings export process. The mod's `Localized` flag still decides: for a mod without it the strings are embedded, and the writer is ignored.
```csharp
mod.UsingLocalization = true;

using var stringsWriter = new StringsWriter(mod.GameRelease, mod.ModKey, stringsOutputFolder, MutagenEncoding.Default);


await mod.BeginWrite
    .ToPath(modPath)
    .WithDefaultLoadOrder()
    .WithStringsWriter(stringsWriter)
    .WriteAsync();
```

If the export fails, the writer writes no strings files when it is disposed. The ones on disk still belong to the plugin on disk, which a failed export leaves alone too. If an earlier export with the same writer succeeded, the writer still writes the strings of that one.

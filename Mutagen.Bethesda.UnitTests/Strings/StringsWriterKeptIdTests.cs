using System.IO.Abstractions;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Strings.DI;
using Mutagen.Bethesda.Testing.AutoData;
using Noggog;
using Noggog.IO;
using Shouldly;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Strings;

// StringsWriter, for every game with string tables:
// - a text keeps the ID it was read with also when another of the plugin's three tables uses that ID
//   (Skyrim.esm has 0x12 in both STRINGS and ILSTRINGS);
// - a new text is given no ID that the plugin's own tables hold (it took 1, 2, ... and each text that had that ID in
//   the file, written later, was renumbered);
// - OnlyAsk: asking for a text's ID changes nothing.
public class StringsWriterKeptIdTests
{
    private static StringsLookupOverlay Table(IFileSystem fileSystem, StringsWriter writer, StringsSource source)
    {
        var path = Path.Combine(writer.WriteDir, StringsUtility.GetFileName(writer.LanguageFormat, writer.ModKey, Language.English, source));
        return new StringsLookupOverlay(
            fileSystem.File.ReadAllBytes(path),
            source,
            MutagenEncoding.Default.GetEncoding(GameRelease.SkyrimSE, Language.English));
    }

    private static TranslatedString Read(uint key, StringsSource source, ModKey plugin, string text)
    {
        var ret = TranslatedString.FromStringsKey(key, source, Language.English, plugin: plugin);
        ret.String = text;
        return ret;
    }

    [Theory, MutagenAutoData]
    public void SameIdInTwoTables_BothKept(IFileSystem fileSystem, DirectoryPath existingTempDir)
    {
        var modKey = new ModKey("TwoTables", ModType.Master);
        var writer = new StringsWriter(GameRelease.SkyrimSE, modKey, existingTempDir, MutagenEncoding.Default, fileSystem);

        writer.Register(Read(0x12, StringsSource.Normal, modKey, "A name"), StringsSource.Normal).ShouldBe(0x12u);
        writer.Register(Read(0x12, StringsSource.IL, modKey, "A response"), StringsSource.IL).ShouldBe(0x12u);
        // A new text takes neither
        var fresh = writer.Register(StringsSource.Normal, new KeyValuePair<Language, string>(Language.English, "New"));
        fresh.ShouldNotBe(0x12u);
        writer.Dispose();

        var names = Table(fileSystem, writer, StringsSource.Normal).ToDictionary(x => x.Key, x => x.Value);
        names.ShouldBe(new Dictionary<uint, string> { [0x12] = "A name", [fresh] = "New" }, ignoreOrder: true);
        Table(fileSystem, writer, StringsSource.IL).ToDictionary(x => x.Key, x => x.Value)
            .ShouldBe(new Dictionary<uint, string> { [0x12] = "A response" });
    }

    [Theory, MutagenAutoData]
    public void OnlyAsk_ChangesNothing(IFileSystem fileSystem, DirectoryPath existingTempDir)
    {
        var modKey = new ModKey("OnlyAsk", ModType.Master);
        var writer = new StringsWriter(GameRelease.SkyrimSE, modKey, existingTempDir, MutagenEncoding.Default, fileSystem);
        writer.Register(Read(0x20, StringsSource.Normal, modKey, "Kept"), StringsSource.Normal).ShouldBe(0x20u);
        var fresh = writer.Register(StringsSource.Normal, new KeyValuePair<Language, string>(Language.English, "New"));

        StringsWriter.OnlyAsk = true;
        try
        {
            // The text as kept: its ID. The ID with another text, or an ID not kept: 0. An ID given to a new text: itself
            writer.Register(Read(0x20, StringsSource.Normal, modKey, "Kept"), StringsSource.Normal).ShouldBe(0x20u);
            writer.Register(Read(0x20, StringsSource.Normal, modKey, "Edited"), StringsSource.Normal).ShouldBe(0u);
            writer.Register(Read(0x77, StringsSource.Normal, modKey, "Other"), StringsSource.Normal).ShouldBe(0u);
            writer.Register(Read(fresh, StringsSource.Normal, modKey, ""), StringsSource.Normal).ShouldBe(fresh);
        }
        finally
        {
            StringsWriter.OnlyAsk = false;
        }
        writer.Dispose();

        Table(fileSystem, writer, StringsSource.Normal).ToDictionary(x => x.Key, x => x.Value)
            .ShouldBe(new Dictionary<uint, string> { [0x20] = "Kept", [fresh] = "New" }, ignoreOrder: true);
    }

    // On the real file system: the full import opens a plugin's string tables there (it isn't given the file system)
    [Fact]
    public async Task Starfield_NewText_TakesNoIdOfTheTextsRead()
    {
        using var temp = TempFolder.Factory();
        DirectoryPath existingTempDir = temp.Dir;
        IFileSystem fileSystem = new FileSystem();
        var mod = new StarfieldMod(new ModKey("KeptIdsStarfield", ModType.Master), StarfieldRelease.Starfield) { UsingLocalization = true };
        foreach (var name in new[] { "One", "Two", "Three" }) mod.Weapons.AddNew("Weapon" + name).Name = name;
        var path = new ModPath(mod.ModKey, Path.Combine(existingTempDir, mod.ModKey.FileName));
        await mod.BeginWrite.ToPath(path).WithNoLoadOrder().NoModKeySync().WithFileSystem(fileSystem).WriteAsync();

        var read = StarfieldMod.Create(StarfieldRelease.Starfield).FromPath(path)
            .WithLoadOrderFromHeaderMasters().WithNoDataFolder().WithFileSystem(fileSystem).Mutable().Construct();
        var ids = read.Weapons.ToDictionary(w => w.EditorID!, w => w.Name!.StringsKey!.Value);
        ids.Values.Distinct().Count().ShouldBe(3);
        read.Weapons.Select(w => w.Name!.String).ShouldBe(new[] { "One", "Two", "Three" }, ignoreOrder: true);
        // Activators are written before weapons: the new text is given its ID first
        read.Activators.AddNew("NewActivator").Name = "New";
        var secondFolder = Path.Combine(existingTempDir, "second");
        fileSystem.Directory.CreateDirectory(secondFolder);
        var second = new ModPath(mod.ModKey, Path.Combine(secondFolder, mod.ModKey.FileName));
        await read.BeginWrite.ToPath(second).WithNoLoadOrder().NoModKeySync().WithFileSystem(fileSystem).WriteAsync();

        var back = StarfieldMod.Create(StarfieldRelease.Starfield).FromPath(second)
            .WithLoadOrderFromHeaderMasters().WithNoDataFolder().WithFileSystem(fileSystem).Mutable().Construct();
        back.Weapons.Count.ShouldBe(3);
        foreach (var weapon in back.Weapons)
        {
            weapon.Name!.StringsKey.ShouldBe(ids[weapon.EditorID!]);
            weapon.Name.String.ShouldBe(weapon.EditorID!.Substring("Weapon".Length));
        }
        var activator = back.Activators.ShouldHaveSingleItem();
        activator.Name!.String.ShouldBe("New");
        ids.Values.ShouldNotContain(activator.Name.StringsKey!.Value);
    }

    [Fact]
    public async Task Skyrim_NewText_TakesNoIdOfTheTextsRead()
    {
        using var temp = TempFolder.Factory();
        DirectoryPath existingTempDir = temp.Dir;
        IFileSystem fileSystem = new FileSystem();
        var mod = new SkyrimMod(new ModKey("KeptIdsSkyrim", ModType.Master), SkyrimRelease.SkyrimSE) { UsingLocalization = true };
        foreach (var name in new[] { "One", "Two", "Three" }) mod.Weapons.AddNew("Weapon" + name).Name = name;
        var path = new ModPath(mod.ModKey, Path.Combine(existingTempDir, mod.ModKey.FileName));
        await mod.BeginWrite.ToPath(path).WithNoLoadOrder().NoModKeySync().WithFileSystem(fileSystem).WriteAsync();

        var read = SkyrimMod.Create(SkyrimRelease.SkyrimSE).FromPath(path).WithFileSystem(fileSystem).Mutable().Construct();
        var ids = read.Weapons.ToDictionary(w => w.EditorID!, w => w.Name!.StringsKey!.Value);
        ids.Values.Distinct().Count().ShouldBe(3);
        read.Weapons.Select(w => w.Name!.String).ShouldBe(new[] { "One", "Two", "Three" }, ignoreOrder: true);
        read.Activators.AddNew("NewActivator").Name = "New";
        var secondFolder = Path.Combine(existingTempDir, "second");
        fileSystem.Directory.CreateDirectory(secondFolder);
        var second = new ModPath(mod.ModKey, Path.Combine(secondFolder, mod.ModKey.FileName));
        await read.BeginWrite.ToPath(second).WithNoLoadOrder().NoModKeySync().WithFileSystem(fileSystem).WriteAsync();

        var back = SkyrimMod.Create(SkyrimRelease.SkyrimSE).FromPath(second).WithFileSystem(fileSystem).Mutable().Construct();
        back.Weapons.Count.ShouldBe(3);
        foreach (var weapon in back.Weapons)
        {
            weapon.Name!.StringsKey.ShouldBe(ids[weapon.EditorID!]);
            weapon.Name.String.ShouldBe(weapon.EditorID!.Substring("Weapon".Length));
        }
        var activator = back.Activators.ShouldHaveSingleItem();
        activator.Name!.String.ShouldBe("New");
        ids.Values.ShouldNotContain(activator.Name.StringsKey!.Value);
    }
    /// <summary>
    /// The game's own files: every localized plugin under 20 MB of Starfield's Data folder (10 on the PC this was
    /// written on, SFBGS004, 006, 007, 008 and 047 among them) is read and written, and every string table comes back
    /// with the same IDs and the same texts, in every language.
    /// </summary>
    [Fact]
    [Trait("Category", "RealData")]
    public async Task RealData_Starfield_LocalizedPluginsUnder20Mb_StringTablesComeBackTheSame()
    {
        var data = Environment.GetEnvironmentVariable("MUTAGEN_STARFIELD_DATA");
        if (string.IsNullOrEmpty(data)) return; // needs the game's Data folder
        var plugins = Directory.EnumerateFiles(data, "*.esm")
            .Where(f =>
            {
                // The header's Localized flag
                using var stream = File.OpenRead(f);
                var head = new byte[12];
                return stream.Read(head, 0, 12) == 12 && (BitConverter.ToUInt32(head, 8) & 0x80) != 0;
            })
            .Where(f => new FileInfo(f).Length < 20 * 1024 * 1024)
            .OrderBy(f => new FileInfo(f).Length)
            .ToList();
        plugins.Count.ShouldBeGreaterThanOrEqualTo(3);
        int allTables = 0, allTexts = 0, withTables = 0;
        using var temp = TempFolder.Factory();
        foreach (var file in plugins)
        {
            var modKey = ModKey.FromFileName(Path.GetFileName(file));
            using (var mod = StarfieldMod.Create(StarfieldRelease.Starfield).FromPath(file)
                       .WithLoadOrderFromHeaderMasters().WithDataFolder(data).Construct())
            {
                await mod.BeginWrite.ToPath(Path.Combine(temp.Dir, modKey.FileName))
                    .WithLoadOrderFromHeaderMasters().WithDataFolder(data).WriteAsync();
            }
            var before = StringsFolderLookupOverlay.TypicalFactory(GameRelease.Starfield, modKey, data, null);
            var after = StringsFolderLookupOverlay.TypicalFactory(GameRelease.Starfield, modKey, temp.Dir, null);
            int tables = 0, texts = 0;
            foreach (var source in Enum.GetValues<StringsSource>())
            {
                foreach (var language in before.AvailableLanguages(source))
                {
                    var was = before.EnumerateStrings(source, language).ToDictionary(x => x.Key, x => x.Value);
                    var now = after.EnumerateStrings(source, language).ToDictionary(x => x.Key, x => x.Value);
                    now.Count.ShouldBe(was.Count, $"{modKey.FileName} {source} {language}");
                    foreach (var (key, text) in was)
                    {
                        now.TryGetValue(key, out var written).ShouldBeTrue($"{modKey.FileName} {source} {language} {key:X}");
                        written.ShouldBe(text, $"{modKey.FileName} {source} {language} {key:X}");
                    }
                    tables++;
                    texts += was.Count;
                }
            }
            // A plugin marked localized whose tables aren't in the Data folder has nothing to compare
            if (tables > 0) withTables++;
            allTables += tables;
            allTexts += texts;
        }
        withTables.ShouldBeGreaterThanOrEqualTo(3);
        // Left for whoever runs it by hand: how much was compared
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "mutagen-strings-roundtrip.txt"), $"{withTables} plugins with tables of {plugins.Count}, {allTables} tables, {allTexts} texts");
    }
}

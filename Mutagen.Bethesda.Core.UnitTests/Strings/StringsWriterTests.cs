using Shouldly;
using Mutagen.Bethesda.Strings;
using Mutagen.Bethesda.Testing.AutoData;
using Noggog.Testing.Extensions;
using Xunit;

namespace Mutagen.Bethesda.UnitTests.Strings;

public class StringsWriterTests
{
    [Theory]
    [MutagenAutoData]
    public void Typical(StringsWriter sut)
    {
        sut.Register(StringsSource.Normal,
                new KeyValuePair<Language, string>(Language.English, "Hello"),
                new KeyValuePair<Language, string>(Language.French, "Bonjour"))
            .ShouldEqual(1);
        sut.Register(StringsSource.DL,
                new KeyValuePair<Language, string>(Language.English, "There"),
                new KeyValuePair<Language, string>(Language.French, "Le"))
            .ShouldEqual(2);
        sut.Register(StringsSource.IL,
                new KeyValuePair<Language, string>(Language.English, "World"),
                new KeyValuePair<Language, string>(Language.French, "Monde"))
            .ShouldEqual(3);
        sut.Dispose();
        AssertStringInFile(sut, Language.English, StringsSource.Normal, "Hello", 1);
        AssertStringInFile(sut, Language.English, StringsSource.DL, "There", 2);
        AssertStringInFile(sut, Language.English, StringsSource.IL, "World", 3);
        AssertStringInFile(sut, Language.French, StringsSource.Normal, "Bonjour", 1);
        AssertStringInFile(sut, Language.French, StringsSource.DL, "Le", 2);
        AssertStringInFile(sut, Language.French, StringsSource.IL, "Monde", 3);
    }

    /// <summary>All 80 plugins installed for Skyrim have the three files in each of the game's nine languages</summary>
    [Theory]
    [MutagenAutoData]
    public void AllLanguages(StringsWriter sut)
    {
        sut.AllLanguages = true;
        var text = new TranslatedString(Language.French, "Bonjour");
        text.Set(Language.English, "Hello");
        sut.Register(text, StringsSource.Normal).ShouldBe(1u);
        sut.Dispose();
        AssertStringInFile(sut, Language.English, StringsSource.Normal, "Hello", 1);
        AssertStringInFile(sut, Language.French, StringsSource.Normal, "Bonjour", 1);
        AssertStringInFile(sut, Language.German, StringsSource.Normal, "Bonjour", 1);
        var languages = Mutagen.Bethesda.Plugins.Meta.GameConstants.SkyrimSE.StringsLanguages;
        languages.Count.ShouldBe(9);
        foreach (var language in languages)
        {
            GetStringOverlay(sut, language, StringsSource.IL).Count.ShouldBe(0);
            GetStringOverlay(sut, language, StringsSource.DL).Count.ShouldBe(0);
        }
    }

    /// <summary>Skyrim SE's English files are in Windows-1252, the others can be UTF-8</summary>
    [Theory]
    [MutagenAutoData]
    public void AllLanguagesTakesTheFirstTextThatTheFilesHold(StringsWriter sut)
    {
        const string russian = "\u041C\u0435\u0447";
        sut.AllLanguages = true;
        sut.Register(
            new TranslatedString(
                Language.Russian,
                new KeyValuePair<Language, string>(Language.Russian, russian),
                new KeyValuePair<Language, string>(Language.Polish, "Miecz")),
            StringsSource.Normal);
        // The same mod has a text in English and French, so these aren't languages that no text has
        sut.Register(new TranslatedString(Language.English, "Axe"), StringsSource.Normal);
        sut.Register(new TranslatedString(Language.French, "Hache"), StringsSource.Normal);
        sut.Dispose();

        string InFile(Language language) => string.Join(" ", GetStringOverlay(sut, language, StringsSource.Normal).Select(x => $"{x.Key}:{x.Value}"));
        InFile(Language.English).ShouldBe("1:Miecz 2:Axe 3:Hache");
        InFile(Language.French).ShouldBe($"1:{russian} 2:Axe 3:Hache");
        InFile(Language.Polish).ShouldBe("1:Miecz 2:Axe 3:Hache");
        InFile(Language.German).ShouldBe($"1:{russian} 2:Axe 3:Hache");
    }

    /// <summary>The game finds a text by halving the list of IDs at the head of the file, whatever thread its record was written by</summary>
    [Theory]
    [MutagenAutoData]
    public void IdsRiseWhenRegisteredInParallel(StringsWriter sut)
    {
        const int count = 20000;
        Parallel.For(0, count, i => sut.Register(i.ToString(), Language.English, StringsSource.DL));
        sut.Dispose();
        var bytes = sut.FileSystem.File.ReadAllBytes(GetStringPath(sut, Language.English, StringsSource.DL));
        Enumerable.Range(0, count)
            .Select(i => BitConverter.ToUInt32(bytes, 8 + i * 8))
            .ShouldBe(Enumerable.Range(1, count).Select(i => (uint)i));
    }

    /// <summary>The game looks in the files of its own language alone, and shows "LOOKUP FAILED!" for an ID that isn't there</summary>
    [Theory]
    [MutagenAutoData]
    public void FillsTheLanguagesATextLacks(StringsWriter sut)
    {
        sut.Register(
            new TranslatedString(
                Language.English,
                new KeyValuePair<Language, string>(Language.English, "Sword"),
                new KeyValuePair<Language, string>(Language.French, "Epee"),
                new KeyValuePair<Language, string>(Language.German, "Schwert")),
            StringsSource.Normal);
        sut.Register(new TranslatedString(Language.English, "Axe"), StringsSource.Normal);
        sut.Register(new TranslatedString(Language.German, "Hammer"), StringsSource.Normal);
        var takenOut = new TranslatedString(
            Language.English,
            new KeyValuePair<Language, string>(Language.English, "Bow"),
            new KeyValuePair<Language, string>(Language.French, "Arc"));
        takenOut.Set(Language.English, null);
        sut.Register(takenOut, StringsSource.Normal);
        sut.Register("By hand", Language.English, StringsSource.Normal);
        sut.Dispose();

        string InFile(Language language) => string.Join(" ", GetStringOverlay(sut, language, StringsSource.Normal).Select(x => $"{x.Key}:{x.Value}"));
        InFile(Language.English).ShouldBe("1:Sword 2:Axe 3:Hammer 5:By hand");
        InFile(Language.French).ShouldBe("1:Epee 2:Axe 3:Hammer 4:Arc");
        InFile(Language.German).ShouldBe("1:Schwert 2:Axe 3:Hammer");
    }

    /// <summary>English files are in Windows-1252, which has no Cyrillic letters: no entry there instead of question marks</summary>
    [Theory]
    [MutagenAutoData]
    public void LeavesOutALanguageWhoseEncodingHoldsNoneOfTheStrings(StringsWriter sut)
    {
        const string russian = "\u041C\u0435\u0447";
        sut.Register(new TranslatedString(Language.English, "Axe"), StringsSource.Normal);
        sut.Register(new TranslatedString(Language.Russian, russian), StringsSource.Normal);
        sut.Register(
            new TranslatedString(
                Language.Russian,
                new KeyValuePair<Language, string>(Language.Russian, russian),
                new KeyValuePair<Language, string>(Language.Polish, "Miecz")),
            StringsSource.Normal);
        sut.Dispose();

        string InFile(Language language) => string.Join(" ", GetStringOverlay(sut, language, StringsSource.Normal).Select(x => $"{x.Key}:{x.Value}"));
        InFile(Language.English).ShouldBe("1:Axe 3:Miecz");
        InFile(Language.Russian).ShouldBe($"1:Axe 2:{russian} 3:{russian}");
        InFile(Language.Polish).ShouldBe($"1:Axe 2:{russian} 3:Miecz");
    }

    public void AssertStringInFile(
        StringsWriter sut,
        Language lang, 
        StringsSource source,
        string str, 
        uint index)
    {
        StringsLookupOverlay reader = GetStringOverlay(sut, lang, source);
        reader.Count.ShouldBe(1);
        var kv = reader.First();
        kv.Key.ShouldBe(index);
        kv.Value.ShouldBe(str);
    }

    private static StringsLookupOverlay GetStringOverlay(StringsWriter sut, Language lang, StringsSource source)
    {
        string path = GetStringPath(sut, lang, source);
        var reader = new StringsLookupOverlay(
            sut.FileSystem.File.ReadAllBytes(path),
            source,
            sut.EncodingProvider.GetEncoding(GameRelease.SkyrimSE, lang));
        return reader;
    }

    private static string GetStringPath(StringsWriter sut, Language lang, StringsSource source)
    {
        return Path.Combine(sut.WriteDir, StringsUtility.GetFileName(
            sut.LanguageFormat,
            sut.ModKey, lang, source));
    }

    [Theory]
    [MutagenAutoData]
    public void WritesNothingIfEmpty(StringsWriter sut)
    {
        sut.Dispose();
        foreach (var source in Enum.GetValues<StringsSource>())
        {
            sut.FileSystem.File.Exists(GetStringPath(sut, Language.English, source)).ShouldBeFalse();
        }
    }

    [Theory]
    [MutagenAutoData]
    public void WritesOtherStringFilesIfOnlyOneNeeded(StringsWriter sut)
    {
        sut.Register(StringsSource.Normal,
                new KeyValuePair<Language, string>(Language.English, "Hello"))
            .ShouldEqual(1);
        sut.Dispose();
        foreach (var source in Enum.GetValues<StringsSource>())
        {
            sut.FileSystem.File.Exists(GetStringPath(sut, Language.English, source)).ShouldBeTrue();
        }
    }

    [Theory]
    [MutagenAutoData]
    public void FirstRegistrationIsNotZero(StringsWriter sut)
    {
        var str = new TranslatedString(Language.English, "Hello");
        sut.Register(StringsSource.Normal, str).ShouldEqual(1);
    }

    [Theory]
    [MutagenAutoData]
    public void RegisterNullsReturnZero(StringsWriter sut)
    {
        var str = new TranslatedString(Language.English, default(string?));
        sut.Register(StringsSource.Normal, str).ShouldEqual(0);
    }

    [Theory]
    [MutagenAutoData]
    public void RegisterEmptyReturnsValidIndex(StringsWriter sut)
    {
        var str = new TranslatedString(Language.English, string.Empty);
        sut.Register(StringsSource.Normal, str).ShouldNotBe<uint>(0);
    }
}

using System.Text;

namespace Mutagen.Bethesda.Strings.DI;

public interface IMutagenEncodingProvider
{
    IMutagenEncoding GetEncoding(GameRelease release, Language language);
}

public static class MutagenEncoding
{
    public static readonly IMutagenEncodingProvider Default = new MutagenEncodingProvider();
    public static readonly IMutagenEncoding _932;
    public static readonly IMutagenEncoding _1250;
    public static readonly IMutagenEncoding _1251;
    public static readonly IMutagenEncoding _1252;
    public static readonly IMutagenEncoding _1253;
    public static readonly IMutagenEncoding _1254;
    public static readonly IMutagenEncoding _1256;
    public static readonly IMutagenEncoding _utf8;

    public static readonly IMutagenEncoding _utf8_932;
    public static readonly IMutagenEncoding _utf8_1250;
    public static readonly IMutagenEncoding _utf8_1251;
    public static readonly IMutagenEncoding _utf8_1252;
    public static readonly IMutagenEncoding _utf8_1253;
    public static readonly IMutagenEncoding _utf8_1254;
    public static readonly IMutagenEncoding _utf8_1256;

    // For the languages that have no code page here, and so are in UTF-8. Their players have plugins with English texts too, whose
    // curly apostrophe (byte 92) isn't UTF-8 and came out as U+FFFD, for good
    internal static readonly IMutagenEncoding _utf8_Or1252Letters;

    static MutagenEncoding()
    {
        _932 = new MutagenEncodingWrapper(
            CodePagesEncodingProvider.Instance.GetEncoding(932)!);
        _1250 = new MutagenEncodingWrapper(
            CodePagesEncodingProvider.Instance.GetEncoding(1250)!);
        _1251 = new MutagenEncodingWrapper(
            CodePagesEncodingProvider.Instance.GetEncoding(1251)!);
        _1252 = new MutagenEncodingWrapper(
            CodePagesEncodingProvider.Instance.GetEncoding(1252)!);
        _1253 = new MutagenEncodingWrapper(
            CodePagesEncodingProvider.Instance.GetEncoding(1253)!);
        _1254 = new MutagenEncodingWrapper(
            CodePagesEncodingProvider.Instance.GetEncoding(1254)!);
        _1256 = new MutagenEncodingWrapper(
            CodePagesEncodingProvider.Instance.GetEncoding(1256)!);
        _utf8 = new MutagenEncodingWrapper(Encoding.UTF8);
        _utf8_Or1252Letters = new Utf8WithLettersOfAnother(_1252);
        // The UTF-8 the fallback encodings try first. It throws on bytes that aren't UTF-8, so those are read with the
        // code page; Encoding.UTF8 puts U+FFFD in their place instead, so the code page was never used.
        var utf8Strict = new MutagenEncodingWrapper(
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));
        _utf8_1250 = new MutagenEncodingFallbackWrapper(
            utf8Strict,
            _1250);
        _utf8_932 = new MutagenEncodingFallbackWrapper(
            utf8Strict,
            _932);
        _utf8_1251 = new MutagenEncodingFallbackWrapper(
            utf8Strict,
            _1251);
        _utf8_1252 = new MutagenEncodingFallbackWrapper(
            utf8Strict,
            _1252);
        _utf8_1253 = new MutagenEncodingFallbackWrapper(
            utf8Strict,
            _1253);
        _utf8_1254 = new MutagenEncodingFallbackWrapper(
            utf8Strict,
            _1254);
        _utf8_1256 = new MutagenEncodingFallbackWrapper(
            utf8Strict,
            _1256);
    }
    
    public static IMutagenEncoding GetEncoding(GameRelease release, Language language)
    {
        switch (release)
        {
            case GameRelease.Oblivion:
            case GameRelease.Fallout3:
            case GameRelease.FalloutNV:
            case GameRelease.EnderalLE:
            case GameRelease.SkyrimLE:
                return GetSkyrimLeEncoding(language);
            // English too: all 17 texts outside ASCII in the Special Edition's own English strings files are UTF-8 (0ED08F:Skyrim.esm,
            // a book named with French letters). Fallout 4's and Starfield's own files have theirs in Windows-1252. For a text inside a
            // plugin see GetEmbeddedEncoding
            case GameRelease.SkyrimSE when language == Language.English:
            case GameRelease.SkyrimSEGog when language == Language.English:
            case GameRelease.SkyrimVR when language == Language.English:
            case GameRelease.EnderalSE when language == Language.English:
            case GameRelease.EnderalSEGog when language == Language.English:
                return _utf8_1252;
            case GameRelease.SkyrimSE:
            case GameRelease.SkyrimSEGog:
            case GameRelease.SkyrimVR:
            case GameRelease.EnderalSE:
            case GameRelease.EnderalSEGog:
            case GameRelease.Fallout4:
            case GameRelease.Fallout4VR:
            case GameRelease.Starfield:
            case GameRelease.OblivionRE:
                return GetSkyrimSeEncoding(language);
            default:
                throw new NotImplementedException();
        }
    }

    /// <summary>
    /// The encoding of a text that stands in the plugin itself. English is Windows-1252 there in every game: that Skyrim's Special Edition
    /// has it in UTF-8 is shown by strings files alone, as no plugin at hand holds such a text itself
    /// </summary>
    internal static IMutagenEncoding GetEmbeddedEncoding(GameRelease release, Language language) =>
        language == Language.English ? _1252 : GetEncoding(release, language);

    private static IMutagenEncoding GetSkyrimLeEncoding(Language language)
    {
        switch (language)
        {
            case Language.Polish:
            case Language.Hungarian:
            case Language.Czech:
                return _1250;
            case Language.Russian:
                return _1251;
            case Language.English:
            case Language.French:
            case Language.German:
            case Language.Spanish:
            case Language.Spanish_Mexico:
            case Language.Finnish:
            case Language.Danish:
            case Language.Norwegian:
            case Language.Swedish:
            case Language.Portuguese_Brazil:
            case Language.Italian:
                return _1252;
            case Language.Greek:
                return _1253;
            case Language.Turkish:
                return _1254;
            case Language.Arabic:
                return _1256;
            case Language.Korean:
            case Language.Chinese:
            case Language.ChineseSimplified:
            case Language.ChineseTraditional:
            case Language.Japanese:
            case Language.Thai:
                return _utf8_Or1252Letters;
            default:
                throw new ArgumentOutOfRangeException(nameof(language), language, null);
        }
    }

    private static IMutagenEncoding GetSkyrimSeEncoding(Language language)
    {
        switch (language)
        {
            case Language.Japanese:
                return _utf8_932;
            case Language.Czech:
            case Language.Hungarian:
            case Language.Polish:
                return _utf8_1250;
            case Language.Russian:
                return _utf8_1251;
            case Language.English:
                return _1252;
            case Language.French:
            case Language.German:
            case Language.Italian:
            case Language.Spanish:
            case Language.Spanish_Mexico:
            case Language.Danish:
            case Language.Finnish:
            case Language.Norwegian:
            case Language.Swedish:
            case Language.Portuguese_Brazil:
                return _utf8_1252;
            case Language.Greek:
                return _utf8_1253;
            case Language.Turkish:
                return _utf8_1254;
            case Language.Arabic:
                return _utf8_1256;
            case Language.Chinese:
            case Language.ChineseSimplified:
            case Language.ChineseTraditional:
            case Language.Korean:
            case Language.Thai:
            default:
                return _utf8_Or1252Letters;
        }
    }
}

internal sealed class MutagenEncodingProvider : IMutagenEncodingProvider
{
    private readonly IMutagenEncoding? _encoding;

    public MutagenEncodingProvider()
    {
    }

    public MutagenEncodingProvider(IMutagenEncoding encoding)
    {
        _encoding = encoding;
    }

    public IMutagenEncoding GetEncoding(GameRelease release, Language language)
    {
        return _encoding ?? MutagenEncoding.GetEncoding(release, language);
    }
}
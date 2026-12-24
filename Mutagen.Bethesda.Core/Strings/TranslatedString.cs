using Mutagen.Bethesda.Plugins;
using System.Collections;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Mutagen.Bethesda.Strings;

/// <summary>
/// A string that can be represented in multiple different languages.<br/>
/// Threadsafe.
/// </summary>
[DebuggerDisplay("{String}")]
public sealed class TranslatedString : ITranslatedString, IEquatable<TranslatedString>, IOptionalStringsKeyGetter
{
    /// <summary>
    /// Whether to only consider the DefaultLanguage in equality/hash comparisons.
    /// This is not good to change during a program's execution.  It should only be 
    /// modified early during initialization.
    /// </summary>
    public static bool DefaultLanguageComparisonOnly = true;

    private static Language _defaultLanguage;

    /// <summary>
    /// The default language to use as the main target language
    /// </summary>
    public static Language DefaultLanguage
    {
        get => _defaultLanguage;
        set
        {
            _defaultLanguage = value;
            _empty = new(value, string.Empty);
        }
    }

    /// <summary>
    /// Language the string is targeting, and will be set/return when accessed normally
    /// </summary>
    public Language TargetLanguage { get; }

    private string? _directString;
    private readonly object _lock = new();
    internal Dictionary<Language, string?>? _localization;

    // Alternate way of populating a Translated String
    // Will cause it to act in a lazy lookup fashion
    internal uint? _stringsKey;
    internal IStringsFolderLookup? StringsLookup;
    internal StringsSource StringsSource;
    private ModKey? _resolvedFromMod;
    // The languages that the plugin it was read from has a table of, but not this text
    private List<Language>? _missingInItsTables;

    /// <summary>
    /// The ID of this text in its plugin's .strings tables (null for a text without one: a new text, or one read from
    /// a plugin that isn't localized).<br/>
    /// Writing a plugin gives its texts new IDs; this one is kept only for a text that has no string in any language (no strings file had
    /// one), and only in <see cref="StringsKeyPlugin"/>. Setting it keeps <see cref="StringsKeySource"/> and <see cref="StringsKeyPlugin"/>;
    /// use <see cref="SetStringsKey"/> to give a text built some other way (e.g. from JSON) the ID it had in its plugin.
    /// </summary>
    public uint? StringsKey
    {
        get => _stringsKey;
        set
        {
            lock (_lock)
            {
                // A text still looked up from its tables is read in full first, so it keeps its text
                ResolveAllStringSources();
                _stringsKey = value;
            }
        }
    }

    /// <summary>
    /// Which of the plugin's .strings tables <see cref="StringsKey"/> belongs to
    /// </summary>
    public StringsSource StringsKeySource => StringsSource;

    /// <summary>
    /// The plugin whose .strings tables <see cref="StringsKey"/> belongs to (null: none)
    /// </summary>
    public ModKey? StringsKeyPlugin => StringsMod;

    /// <summary>
    /// Ties this text to entry <paramref name="key"/> of <paramref name="plugin"/>'s .strings tables of kind
    /// <paramref name="source"/>, as if it had been read from that plugin.
    /// The text itself is not changed. A null key removes the tie.
    /// </summary>
    public void SetStringsKey(uint? key, StringsSource source, ModKey plugin)
    {
        lock (_lock)
        {
            ResolveAllStringSources();
            _stringsKey = key;
            StringsSource = source;
            _resolvedFromMod = key == null ? default(ModKey?) : plugin;
        }
    }

    /// <summary>
    /// A text of a plugin's .strings tables: entry <paramref name="key"/> of its tables of kind
    /// <paramref name="source"/>, with its text in every language <paramref name="lookup"/> has, looked up now, as
    /// reading a localized plugin does. The text keeps the ID (<see cref="StringsKey"/>, <see cref="StringsKeySource"/>,
    /// <see cref="StringsKeyPlugin"/>). An <see cref="IStringsFolderLookup"/> of one's
    /// own can return it from <see cref="IStringsFolderLookup.CreateString"/>.
    /// </summary>
    /// <param name="key">The ID in the plugin's .strings tables</param>
    /// <param name="source">Which of the plugin's tables the ID belongs to</param>
    /// <param name="targetLanguage">The language the text is read and set in by default</param>
    /// <param name="lookup">Where the texts are looked up; null: the text has the ID but no text yet</param>
    /// <param name="plugin">The plugin whose tables the ID belongs to; null: the lookup's plugin when it is a
    /// <see cref="StringsFolderLookupOverlay"/></param>
    public static TranslatedString FromStringsKey(
        uint key,
        StringsSource source,
        Language targetLanguage,
        IStringsFolderLookup? lookup = null,
        ModKey? plugin = null)
    {
        var ret = new TranslatedString(targetLanguage)
        {
            StringsLookup = lookup,
            _stringsKey = key,
            StringsSource = source,
            _resolvedFromMod = plugin,
        };
        ret.ResolveAllStringSources();
        return ret;
    }

    /// <summary>
    /// The plugin whose string tables StringsKey belongs to
    /// </summary>
    internal ModKey? StringsMod => StringsLookup switch
    {
        StringsFolderLookupOverlay overlay => overlay.ModKey,
        StringsKeysOnlyLookup keysOnly => keysOnly.ModKey,
        _ => _resolvedFromMod,
    };

    internal bool UsingLocalizationDictionary => _localization != null || StringsLookup != null;

    /// <inheritdoc />
    public string? String
    {
        get
        {
            lock (_lock)
            {
                if (!UsingLocalizationDictionary) return _directString;
                if (TryLookup(TargetLanguage, out var str))
                {
                    return str;
                }
                return null;
            }
        }
        set => Set(TargetLanguage, value);
    }

    public int NumLanguages
    {
        get
        {
            ResolveAllStringSources();
            return _localization?.Count ?? 1;
        }
    }

    private static TranslatedString _empty = new(Language.English, string.Empty);
    public static ITranslatedStringGetter Empty => _empty;

    /// <summary>
    /// Creates a translated string with empty string set for the default language
    /// </summary>
    /// <param name="language">Optional target language override</param>
    public TranslatedString(Language language)
    {
        TargetLanguage = language;
    }

    /// <summary>
    /// Creates a translated string with a value for the default language
    /// </summary>
    /// <param name="targetLanguage">Target language override</param>
    /// <param name="directString">String to register for the default language</param>
    public TranslatedString(Language targetLanguage, string? directString)
    {
        _directString = directString;
        TargetLanguage = targetLanguage;
    }

    /// <summary>
    /// Creates a translated string with a number of strings for languages.
    /// If no string is provided for the default language, string.Empty will be assigned.
    /// </summary>
    /// <param name="targetLanguage">Target language override</param>
    /// <param name="strs">Language string pairs to register</param>
    public TranslatedString(Language targetLanguage, IEnumerable<KeyValuePair<Language, string>> strs)
    {
        _localization = new Dictionary<Language, string?>();
        foreach (var str in strs)
        {
            _localization[str.Key] = str.Value;
        }
        TargetLanguage = targetLanguage;
    }

    /// <summary>
    /// Creates a translated string with a number of strings for languages.
    /// If no string is provided for the default language, string.Empty will be assigned.
    /// </summary>
    /// <param name="targetLanguage">Target language override</param>
    /// <param name="strs">Language string pairs to register</param>
    public TranslatedString(Language targetLanguage, params KeyValuePair<Language, string>[] strs)
        : this(targetLanguage, (IEnumerable<KeyValuePair<Language, string>>)strs)
    {
    }

    /// <inheritdoc />
    public bool TryLookup(Language language, [MaybeNullWhen(false)] out string str)
    {
        lock (_lock)
        {
            if (TargetLanguage == language
                && !UsingLocalizationDictionary)
            {
                str = _directString;
                return str != null;
            }

            if (_localization != null
                && _localization.TryGetValue(language, out str))
            {
                return str != null;
            }
            else if (StringsLookup != null)
            {
                if (_localization == null)
                {
                    _localization = new Dictionary<Language, string?>();
                }
                if (StringsLookup.TryLookup(StringsSource, language, StringsKey!.Value, out str))
                {
                    _localization[language] = str;
                    return true;
                }
                else
                {
                    return false;
                }
            }
        }

        str = default;
        return false;
    }

    /// <summary>
    /// Whether code took the text out of this language (set it to null), so that it isn't one that was never there
    /// </summary>
    internal bool IsTakenOut(Language language)
    {
        lock (_lock)
        {
            return _localization != null && _localization.TryGetValue(language, out var str) && str == null;
        }
    }

    /// <summary>
    /// The languages that the plugin the text was read from has a table of, but the table not this text: 86 names of armor templates in
    /// Starfield.esm have none in English (003A77). Copies of the text have them too. Null: none
    /// </summary>
    internal IReadOnlyCollection<Language>? MissingInItsTables
    {
        get
        {
            lock (_lock)
            {
                ResolveAllStringSources();
                return _missingInItsTables;
            }
        }
    }

    /// <summary>
    /// Sets the string for a specific language
    /// </summary>
    /// <param name="language">Language to register the string under</param>
    /// <param name="str">String to register</param>
    public void Set(Language language, string? str)
    {
        lock (_lock)
        {
            if (str == null && _stringsKey != null)
            {
                TakeOut(() => SetText(language, null), byName: true);
            }
            else
            {
                SetText(language, str);
            }
        }
    }

    private void SetText(Language language, string? str)
    {
        lock (_lock)
        {
            // Now it is code's text, not the one its plugin has
            if (str != null) _missingInItsTables = null;
            if (_localization == null)
            {
                if (language == TargetLanguage
                    && !UsingLocalizationDictionary
                    // Set to null, it is taken out, and that has to be known when another language gets a text (IsTakenOut)
                    && str != null)
                {
                    _directString = str;
                    return;
                }

                _localization = CreateLocalization();
            }
            _localization[language] = str;
        }
    }

    // A text that is taken out in code isn't one that was never found: with the last of it, the ID it had goes too. By name, also when
    // there was none: the caller says there is to be no text. Tidying up the other languages says nothing about a text never found
    private void TakeOut(Action takeOut, bool byName = false)
    {
        ResolveAllStringSources();
        var had = byName || HasText;
        takeOut();
        if (had && !HasText) _stringsKey = null;
    }

    private bool HasText => _directString != null || (_localization?.Values.Any(x => x != null) ?? false);

    /// <inheritdoc />
    public void RemoveNonDefault(Language language)
    {
        if (language == TargetLanguage) return;
        lock (_lock)
        {
            TakeOut(() =>
            {
                _localization ??= CreateLocalization();
                _localization[language] = null;
            });
        }
    }

    private Dictionary<Language, string?> CreateLocalization()
    {
        var ret = new Dictionary<Language, string?>();

        // Swap direct string to the internal setup where it's stored in the dictionary
        if (_directString != null)
        {
            ret[TargetLanguage] = _directString;
            _directString = null;
        }
        return ret;
    }

    /// <inheritdoc />
    public void ClearNonDefault()
    {
        lock (_lock)
        {
            // A text still looked up from its tables is read in full first: the lookup would bring back what is cleared
            TakeOut(() =>
            {
                if (_localization == null) return;
                if (!_localization.TryGetValue(TargetLanguage, out _directString))
                {
                    _directString = null;
                }
                _localization = null;
            });
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_lock)
        {
            TakeOut(() =>
            {
                _localization = null;
                _directString = null;
            }, byName: true);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public IEnumerator<KeyValuePair<Language, string>> GetEnumerator()
    {
        lock (_lock)
        {
            ResolveAllStringSources();
            if (_localization == null)
            {
                if (_directString != null)
                {
                    yield return new KeyValuePair<Language, string>(TargetLanguage, _directString);
                }
            }
            else
            {
                foreach (var item in _localization)
                {
                    if (item.Value == null) continue;
                    yield return new KeyValuePair<Language, string>(item.Key, item.Value);
                }
            }
        }
    }

    internal void ResolveAllStringSources()
    {
        lock (_lock)
        {
            if (StringsLookup == null) return;
            if (_localization == null)
            {
                _localization = new Dictionary<Language, string?>();
            }
            foreach (var lang in StringsLookup.AvailableLanguages(StringsSource))
            {
                if (_localization.ContainsKey(lang)) continue;
                if (StringsLookup.TryLookup(StringsSource, lang, StringsKey!.Value, out var str))
                {
                    _localization[lang] = str;
                }
                else
                {
                    _localization.Remove(lang);
                    (_missingInItsTables ??= new()).Add(lang);
                }
            }
            _resolvedFromMod = StringsMod;
            StringsLookup = null;
        }
    }

    [return: NotNullIfNotNull(parameterName: "str")]
    public static implicit operator TranslatedString?(string? str)
    {
        return str == null
            ? default(TranslatedString?) 
            : new TranslatedString(DefaultLanguage, str);
    }

    public static implicit operator string?(TranslatedString? str)
    {
        return str?.String;
    }

    public override string ToString()
    {
        return String ?? string.Empty;
    }

    public TranslatedString DeepCopy()
    {
        if (_directString == null)
        {
            var strs = this.ToArray();
            var ret = new TranslatedString(
                targetLanguage: TargetLanguage,
                strs: strs);
            if (IsTakenOut(TargetLanguage)) ret._localization![TargetLanguage] = null;
            ret._missingInItsTables = _missingInItsTables;
            if (strs.Length == 0 && _stringsKey != null)
            {
                // No strings file had a text for the ID: the copy still says so, for the write that lists it (M106)
                ret._stringsKey = _stringsKey;
                ret.StringsSource = StringsSource;
                ret._resolvedFromMod = StringsMod;
            }
            return ret;
        }
        else
        {
            return new TranslatedString(
                targetLanguage: TargetLanguage,
                directString: _directString);
        }
    }

    public static readonly IEqualityComparer<ITranslatedStringGetter> OnlyDefaultComparer = new TranslatedStringOnlyDefaultComparer();

    public static readonly IEqualityComparer<ITranslatedStringGetter> AllLanguageComparer = new TranslatedStringComparer();

    public override bool Equals(object? obj)
    {
        if (obj is not TranslatedString str) return false;
        return Equals(str);
    }

    public override int GetHashCode()
    {
        return (DefaultLanguageComparisonOnly ? OnlyDefaultComparer : AllLanguageComparer).GetHashCode(this);
    }

    public bool Equals(TranslatedString? other)
    {
        return (DefaultLanguageComparisonOnly ? OnlyDefaultComparer : AllLanguageComparer).Equals(this, other);
    }
}

internal sealed class TranslatedStringOnlyDefaultComparer : IEqualityComparer<ITranslatedStringGetter>
{
    public bool Equals(ITranslatedStringGetter? x, ITranslatedStringGetter? y)
    {
        if (ReferenceEquals(x, y)) return true;
        if (x?.TargetLanguage != y?.TargetLanguage) return false;
        return string.Equals(x?.String, y?.String);
    }

    public int GetHashCode(ITranslatedStringGetter obj)
    {
        var ret = new HashCode();
        ret.Add(obj.String);
        ret.Add(obj.TargetLanguage);
        return ret.ToHashCode();
    }
}

internal sealed class TranslatedStringComparer : IEqualityComparer<ITranslatedStringGetter>
{
    public bool Equals(ITranslatedStringGetter? x, ITranslatedStringGetter? y)
    {
        if (ReferenceEquals(x, y)) return true;
        if (x == null && y == null) return true;
        if (x == null || y == null) return false;
        if (x.NumLanguages != y.NumLanguages) return false;
        return x.OrderBy(kv => kv.Key).SequenceEqual(y.OrderBy(kv => kv.Key));
    }

    public int GetHashCode(ITranslatedStringGetter obj)
    {
        var code = new HashCode();
        foreach (var kv in obj)
        {
            code.Add(kv);
        }
        return code.ToHashCode();
    }
}
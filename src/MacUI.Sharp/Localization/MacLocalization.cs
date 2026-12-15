using System.Globalization;
using System.IO;
using System.Text;
#if NET8_0_OR_GREATER
using System.Text.Json;
#endif

namespace MacUI.Sharp.Localization;

/// <summary>
/// Built-in cross-TFM (.NET 4.8 through .NET 11) localization service for MacUI.Sharp
/// supporting live runtime language switching (e.g. Simplified Chinese <c>zh-CN</c> and English <c>en-US</c>),
/// NativeAOT-safe JSON dictionary loading, CLDR pluralization, hierarchical BCP-47 culture fallback,
/// and custom application dictionaries.
/// </summary>
public sealed class MacLocalization
{
    /// <summary>
    /// Canonical BCP-47 language tag for United States English (<c>"en-US"</c>).
    /// </summary>
    public const string English = "en-US";

    /// <summary>
    /// Canonical BCP-47 language tag for Simplified Chinese (<c>"zh-CN"</c>).
    /// </summary>
    public const string ChineseSimplified = "zh-CN";

    private const int JsonMaxDepth = 64;
    private static readonly string[] EnglishFallbackLanguages = { English, "en" };
    private static readonly string[] ChineseFallbackLanguages = { ChineseSimplified, "zh" };

    private readonly object _sync = new();
    private readonly Dictionary<string, Dictionary<string, string>> _dictionaries =
        new(StringComparer.OrdinalIgnoreCase);

    private string _currentLanguage = ChineseSimplified;
    private CultureInfo _currentCulture = ResolveCulture(ChineseSimplified);
    private string[] _activeFallbackChain = BuildActiveFallbackChain(ChineseSimplified);
    private string[] _fullFallbackChain = BuildFullFallbackChain(ChineseSimplified);

    /// <summary>
    /// Shared global localization instance used by built-in controls and applications.
    /// Defaults to English (<c>en-US</c>) for framework defaults and can be switched at runtime
    /// (for example to <see cref="ChineseSimplified"/>).
    /// </summary>
    public static MacLocalization Current { get; } = new(English);

    /// <summary>
    /// Raised whenever <see cref="CurrentLanguage"/> changes.
    /// </summary>
    public event Action<string>? LanguageChanged;

    /// <summary>
    /// Initializes a new localization service defaulting to Simplified Chinese (<see cref="ChineseSimplified"/>)
    /// with all built-in framework dictionaries pre-registered.
    /// </summary>
    public MacLocalization()
    {
        RegisterBuiltInDefaults();
    }

    /// <summary>
    /// Initializes a new localization service configured with <paramref name="initialLanguage"/>
    /// and all built-in framework dictionaries pre-registered.
    /// </summary>
    /// <param name="initialLanguage">Initial BCP-47 language tag or alias (normalized via <see cref="NormalizeLanguageCode"/>; defaults to <see cref="English"/> when null or whitespace).</param>
    public MacLocalization(string initialLanguage)
    {
        _currentLanguage = NormalizeLanguageCode(initialLanguage);
        _currentCulture = ResolveCulture(_currentLanguage);
        _activeFallbackChain = BuildActiveFallbackChain(_currentLanguage);
        _fullFallbackChain = BuildFullFallbackChain(_currentLanguage);
        RegisterBuiltInDefaults();
    }

    /// <summary>
    /// Active BCP-47 language code (normalized, e.g. <c>"zh-CN"</c>, <c>"en-US"</c>, or <c>"en-GB"</c>).
    /// </summary>
    public string CurrentLanguage
    {
        get
        {
            lock (_sync)
                return _currentLanguage;
        }
        set
        {
            string normalized = NormalizeLanguageCode(value);
            bool changed;
            lock (_sync)
            {
                changed = !string.Equals(_currentLanguage, normalized, StringComparison.OrdinalIgnoreCase);
                if (changed)
                {
                    _currentLanguage = normalized;
                    _currentCulture = ResolveCulture(normalized);
                    _activeFallbackChain = BuildActiveFallbackChain(normalized);
                    _fullFallbackChain = BuildFullFallbackChain(normalized);
                }
            }

            if (changed)
                LanguageChanged?.Invoke(normalized);
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when the active language is Chinese (<c>zh*</c>).
    /// </summary>
    public bool IsChinese =>
        CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Returns all currently registered language codes.
    /// </summary>
    public IReadOnlyList<string> SupportedLanguages
    {
        get
        {
            lock (_sync)
            {
                var list = new List<string>(_dictionaries.Keys);
                list.Sort(StringComparer.OrdinalIgnoreCase);
                return list;
            }
        }
    }

    /// <summary>
    /// Toggles cleanly between Simplified Chinese (<c>zh-CN</c>) and English (<c>en-US</c>).
    /// </summary>
    /// <returns>The newly active canonical language tag (<see cref="English"/> or <see cref="ChineseSimplified"/>).</returns>
    public string ToggleChineseEnglish()
    {
        string next = IsChinese ? English : ChineseSimplified;
        CurrentLanguage = next;
        return next;
    }

    /// <summary>
    /// Registers or merges a dictionary of key/value translations for <paramref name="languageCode"/>.
    /// </summary>
    /// <param name="languageCode">Target BCP-47 language tag or alias.</param>
    /// <param name="entries">Key/value localization entries to merge into the language dictionary.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="entries"/> is <see langword="null"/>.</exception>
    public void RegisterDictionary(string languageCode, IReadOnlyDictionary<string, string> entries)
    {
        if (entries == null)
            throw new ArgumentNullException(nameof(entries));

        string normalized = NormalizeLanguageCode(languageCode);
        lock (_sync)
        {
            if (!_dictionaries.TryGetValue(normalized, out Dictionary<string, string>? table))
            {
                table = new Dictionary<string, string>(StringComparer.Ordinal);
                _dictionaries[normalized] = table;
            }

            foreach (KeyValuePair<string, string> kv in entries)
            {
                if (string.IsNullOrEmpty(kv.Key))
                    continue;

                table[kv.Key] = kv.Value ?? string.Empty;
            }
        }
    }

    /// <summary>
    /// Sets or updates a single translation entry.
    /// </summary>
    /// <param name="languageCode">Target BCP-47 language tag or alias.</param>
    /// <param name="key">Non-empty localization key to set or overwrite.</param>
    /// <param name="value">Localized string value (<see langword="null"/> is stored as an empty string).</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is <see langword="null"/> or empty.</exception>
    public void SetTranslation(string languageCode, string key, string value)
    {
        if (string.IsNullOrEmpty(key))
            throw new ArgumentException("Translation key cannot be null or empty.", nameof(key));

        string normalized = NormalizeLanguageCode(languageCode);
        lock (_sync)
        {
            if (!_dictionaries.TryGetValue(normalized, out Dictionary<string, string>? table))
            {
                table = new Dictionary<string, string>(StringComparer.Ordinal);
                _dictionaries[normalized] = table;
            }

            table[key] = value ?? string.Empty;
        }
    }

    /// <summary>
    /// Parses a JSON localization dictionary string and merges all flattened entries
    /// into <paramref name="languageTag"/> without reflection (NativeAOT-safe).
    /// Supports both flat objects (<c>{"key": "value"}</c>) and nested objects flattened via
    /// dot notation (<c>{"dialog": {"ok": "OK"}}</c> -&gt; <c>"dialog.ok"</c>).
    /// </summary>
    /// <param name="languageTag">Target BCP-47 language tag or alias.</param>
    /// <param name="json">JSON document whose root is an object containing string values or nested objects.</param>
    /// <returns>The number of localization entries loaded from <paramref name="json"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">Thrown when <paramref name="json"/> is malformed, exceeds the nesting depth limit, or does not have a JSON object root.</exception>
    public int LoadJsonDictionary(string languageTag, string json)
    {
        if (json == null)
            throw new ArgumentNullException(nameof(json));

        if (json.Length > 0 && json[0] == '\uFEFF')
            json = json.Substring(1);

        Dictionary<string, string> parsed = ParseJsonDictionary(json);
        RegisterDictionary(languageTag, parsed);
        return parsed.Count;
    }

    /// <summary>
    /// Reads a UTF-8 encoded JSON localization dictionary file from <paramref name="filePath"/>
    /// and merges all flattened entries into <paramref name="languageTag"/>.
    /// </summary>
    /// <param name="languageTag">Target BCP-47 language tag or alias.</param>
    /// <param name="filePath">Path to the UTF-8 encoded JSON localization file.</param>
    /// <returns>The number of localization entries loaded from the file.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filePath"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="filePath"/> is empty or whitespace-only.</exception>
    /// <exception cref="FormatException">Thrown when the file contents are not a valid JSON localization object.</exception>
    public int LoadJsonFile(string languageTag, string filePath)
    {
        if (filePath == null)
            throw new ArgumentNullException(nameof(filePath));

        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("JSON localization file path cannot be empty or whitespace.", nameof(filePath));

        string json = File.ReadAllText(filePath, Encoding.UTF8);
        return LoadJsonDictionary(languageTag, json);
    }

    /// <summary>
    /// Resolves a localized string by key with automatic hierarchical BCP-47 fallback chain:
    /// <c>CurrentLanguage -&gt; parent/primary language (e.g. zh-Hant-TW -&gt; zh-Hant -&gt; zh) -&gt; en-US / en -&gt; zh-CN -&gt; fallback -&gt; key</c>.
    /// </summary>
    /// <param name="key">Localization key to look up.</param>
    /// <param name="fallback">Optional fallback string returned if <paramref name="key"/> is missing across all fallback dictionaries.</param>
    /// <returns>The resolved localized string, <paramref name="fallback"/> if provided, or <paramref name="key"/>.</returns>
    public string Get(string key, string? fallback = null)
    {
        if (string.IsNullOrEmpty(key))
            return fallback ?? string.Empty;

        lock (_sync)
        {
            if (TryGetFromChainLocked(_fullFallbackChain, key, out string found))
                return found;
        }

        return fallback ?? key;
    }

    /// <summary>
    /// Resolves a CLDR-pluralized localized string for <paramref name="baseKey"/> and <paramref name="count"/>,
    /// formatting it with <paramref name="formatArgs"/> (or <paramref name="count"/> as <c>{0}</c> when
    /// <paramref name="formatArgs"/> is empty).
    /// </summary>
    /// <param name="baseKey">Base localization key (suffixed with <c>.zero</c>, <c>.one</c>, <c>.few</c>, or <c>.other</c>).</param>
    /// <param name="count">Numeric quantity used both for CLDR plural category selection and default <c>{0}</c> formatting.</param>
    /// <param name="formatArgs">Optional format arguments overriding the default <paramref name="count"/> argument when non-empty.</param>
    /// <returns>The pluralized and formatted localized string, or an empty string when <paramref name="baseKey"/> is null or empty.</returns>
    /// <remarks>
    /// Plural category selection follows CLDR rules by primary language:
    /// <list type="bullet">
    /// <item><description>When <paramref name="count"/> is <c>0</c>, tries <c>"{baseKey}.zero"</c> first if registered.</description></item>
    /// <item><description>East Asian single-form languages (<c>zh</c>, <c>ja</c>, <c>ko</c>): uses <c>"{baseKey}.other"</c> (falling back to <paramref name="baseKey"/>).</description></item>
    /// <item><description>Western two-form languages (<c>en</c>, <c>de</c>, <c>es</c>, <c>fr</c>, <c>it</c>, <c>pt</c>, <c>nl</c>, and default): <c>|count| == 1</c> uses <c>"{baseKey}.one"</c>, otherwise <c>"{baseKey}.other"</c>.</description></item>
    /// <item><description>Slavic three-form languages (<c>ru</c>, <c>uk</c>, <c>pl</c>): <c>mod10 == 1 &amp;&amp; mod100 != 11</c> uses <c>".one"</c>, <c>mod10 in 2..4 &amp;&amp; mod100 not in 12..14</c> uses <c>".few"</c>, otherwise <c>".other"</c>.</description></item>
    /// </list>
    /// </remarks>
    public string GetPlural(string baseKey, long count, params object[] formatArgs)
    {
        if (string.IsNullOrEmpty(baseKey))
            return string.Empty;

        string template;
        CultureInfo culture;

        lock (_sync)
        {
            culture = _currentCulture;
            if (!TryResolvePluralTemplateLocked(_activeFallbackChain, _currentLanguage, baseKey, count, out template))
            {
                bool found = false;

                if (!ContainsLanguageIgnoreCase(_activeFallbackChain, English))
                {
                    found = TryResolvePluralTemplateLocked(EnglishFallbackLanguages, English, baseKey, count, out template);
                }

                if (!found && !ContainsLanguageIgnoreCase(_activeFallbackChain, ChineseSimplified))
                {
                    found = TryResolvePluralTemplateLocked(ChineseFallbackLanguages, ChineseSimplified, baseKey, count, out template);
                }

                if (!found)
                {
                    template = baseKey;
                }
            }
        }

        object[] args = (formatArgs != null && formatArgs.Length > 0)
            ? formatArgs
            : new object[] { count };

        try
        {
            return string.Format(culture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    /// <summary>
    /// Resolves a localized format template by key and formats it with <paramref name="args"/>
    /// using the active language's <see cref="CultureInfo"/> (falling back to <see cref="CultureInfo.InvariantCulture"/>).
    /// Malformed format templates safely return the raw template without throwing.
    /// </summary>
    /// <param name="key">Localization key of the format template.</param>
    /// <param name="args">Arguments substituted into the format template.</param>
    /// <returns>The formatted localized string, or the raw template if formatting fails or <paramref name="args"/> is empty.</returns>
    public string Format(string key, params object[] args)
    {
        string template = Get(key);
        if (args == null || args.Length == 0)
            return template;

        CultureInfo culture;
        lock (_sync)
            culture = _currentCulture;

        try
        {
            return string.Format(culture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    /// <summary>
    /// Convenience inline bilingual selector returning <paramref name="zh"/> when Chinese is active,
    /// otherwise <paramref name="en"/>.
    /// </summary>
    /// <param name="zh">Text returned when <see cref="IsChinese"/> is <see langword="true"/>.</param>
    /// <param name="en">Text returned when <see cref="IsChinese"/> is <see langword="false"/>.</param>
    /// <returns><paramref name="zh"/> when Chinese is active; otherwise, <paramref name="en"/>.</returns>
    public string Pick(string zh, string en) => IsChinese ? zh : en;

    /// <summary>
    /// Returns the localized full month name for a 1-based month (<c>1..12</c>).
    /// </summary>
    /// <param name="month">1-based month number (clamped to <c>1..12</c>).</param>
    /// <returns>The localized full month name.</returns>
    public string GetMonthName(int month)
    {
        int clamped = month < 1 ? 1 : (month > 12 ? 12 : month);
        return Get("calendar.month." + clamped.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Returns the localized abbreviated month name for a 1-based month (<c>1..12</c>).
    /// </summary>
    /// <param name="month">1-based month number (clamped to <c>1..12</c>).</param>
    /// <returns>The localized abbreviated month name.</returns>
    public string GetShortMonthName(int month)
    {
        int clamped = month < 1 ? 1 : (month > 12 ? 12 : month);
        return Get("calendar.month.short." + clamped.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Returns the localized short weekday label for a 0-based day of week (<c>0 = Sunday .. 6 = Saturday</c>).
    /// </summary>
    /// <param name="dayOfWeek">0-based day-of-week index (normalized modulo <c>7</c>).</param>
    /// <returns>The localized abbreviated weekday label.</returns>
    public string GetShortWeekdayName(int dayOfWeek)
    {
        int normalized = ((dayOfWeek % 7) + 7) % 7;
        return Get("calendar.weekday.short." + normalized.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Formats a localized month-and-year header (e.g. <c>"June 2026"</c> in <c>en-US</c>,
    /// <c>"2026年6月"</c> in <c>zh-CN</c>).
    /// </summary>
    /// <param name="year">Calendar year.</param>
    /// <param name="month">1-based calendar month (clamped to <c>1..12</c>).</param>
    /// <returns>The formatted localized month-and-year header string.</returns>
    public string FormatMonthYear(int year, int month)
    {
        string monthName = GetMonthName(month);
        return Format("calendar.monthYearFormat", year, monthName);
    }

    /// <summary>
    /// Formats a localized year header (e.g. <c>"2026"</c> in <c>en-US</c>, <c>"2026年"</c> in <c>zh-CN</c>).
    /// </summary>
    /// <param name="year">Calendar year.</param>
    /// <returns>The formatted localized year header string.</returns>
    public string FormatYear(int year) => Format("calendar.yearFormat", year);

    /// <summary>
    /// Normalizes a raw language tag or common alias (for example <c>"zh"</c>, <c>"zh_CN"</c>,
    /// <c>"en"</c>, or <c>"zh_hant_tw"</c>) into canonical BCP-47 casing.
    /// </summary>
    /// <param name="raw">Raw language code or alias; <see langword="null"/> or whitespace defaults to <see cref="English"/>.</param>
    /// <returns>The normalized canonical BCP-47 language code.</returns>
    public static string NormalizeLanguageCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return English;

        string trimmed = raw!.Trim().Replace('_', '-');
        string lower = trimmed.ToLowerInvariant();
        if (lower == "zh" || lower == "zh-cn" || lower == "zh-hans" || lower == "cn" || lower == "chinese")
            return ChineseSimplified;

        if (lower == "en" || lower == "en-us" || lower == "english")
            return English;

        string[] subtags = trimmed.Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (subtags.Length == 0)
            return English;

        bool inExtension = false;
        for (int i = 0; i < subtags.Length; i++)
        {
            string tag = subtags[i];
            if (i == 0)
            {
                subtags[i] = tag.ToLowerInvariant();
            }
            else if (inExtension)
            {
                subtags[i] = tag.ToLowerInvariant();
            }
            else if (tag.Length == 1)
            {
                subtags[i] = tag.ToLowerInvariant();
                inExtension = true;
            }
            else if (tag.Length == 2 && IsAsciiLetters(tag))
            {
                subtags[i] = tag.ToUpperInvariant();
            }
            else if (tag.Length == 4 && IsAsciiLetters(tag))
            {
                subtags[i] = char.ToUpperInvariant(tag[0]) + tag.Substring(1).ToLowerInvariant();
            }
            else
            {
                subtags[i] = tag.ToLowerInvariant();
            }
        }

        return string.Join("-", subtags);
    }

    private bool TryGetFromChainLocked(string[] languageChain, string key, out string value)
    {
        for (int i = 0; i < languageChain.Length; i++)
        {
            if (TryGetFromDictionaryLocked(languageChain[i], key, out value))
                return true;
        }

        value = string.Empty;
        return false;
    }

    private bool TryResolvePluralTemplateLocked(
        string[] languageChain,
        string ruleLanguage,
        string baseKey,
        long count,
        out string template)
    {
        if (count == 0 && TryGetFromChainLocked(languageChain, baseKey + ".zero", out template))
            return true;

        string category = GetPluralCategory(ruleLanguage, count);
        if (TryGetFromChainLocked(languageChain, baseKey + "." + category, out template))
            return true;

        if (!string.Equals(category, "other", StringComparison.Ordinal) &&
            TryGetFromChainLocked(languageChain, baseKey + ".other", out template))
        {
            return true;
        }

        if (TryGetFromChainLocked(languageChain, baseKey, out template))
            return true;

        template = string.Empty;
        return false;
    }

    private static string GetPluralCategory(string languageCode, long count)
    {
        string primary = ExtractPrimaryLanguage(languageCode);

        // East Asian single-form languages (zh, ja, ko)
        if (primary == "zh" || primary == "ja" || primary == "ko")
            return "other";

        // Slavic basic CLDR rule (ru, uk, pl)
        if (primary == "ru" || primary == "uk" || primary == "pl")
        {
            ulong absCount = count < 0
                ? unchecked((ulong)(-(count + 1)) + 1UL)
                : (ulong)count;
            ulong mod10 = absCount % 10UL;
            ulong mod100 = absCount % 100UL;

            if (mod10 == 1UL && mod100 != 11UL)
                return "one";

            if (mod10 >= 2UL && mod10 <= 4UL && (mod100 < 12UL || mod100 > 14UL))
                return "few";

            return "other";
        }

        // Western two-form languages (en, de, es, fr, it, pt, nl) and default CLDR one/other rule
        return (count == 1L || count == -1L) ? "one" : "other";
    }

    private static string ExtractPrimaryLanguage(string languageCode)
    {
        if (string.IsNullOrEmpty(languageCode))
            return "en";

        int dash = languageCode.IndexOf('-');
        string primary = dash > 0 ? languageCode.Substring(0, dash) : languageCode;
        return primary.ToLowerInvariant();
    }

    private static string[] BuildActiveFallbackChain(string languageCode)
    {
        var chain = new List<string>(4);
        AddUniqueIgnoreCase(chain, languageCode);

        // Progressive BCP-47 parent-tag fallback (e.g. "zh-Hant-TW" -> "zh-Hant" -> "zh" -> "zh-CN",
        // "en-GB" -> "en" -> "en-US", "fr-CA" -> "fr").
        int dash = languageCode.LastIndexOf('-');
        while (dash > 0)
        {
            string parent = languageCode.Substring(0, dash);
            AddUniqueIgnoreCase(chain, parent);

            string canonical = NormalizeLanguageCode(parent);
            if (!string.Equals(canonical, parent, StringComparison.OrdinalIgnoreCase))
            {
                AddUniqueIgnoreCase(chain, canonical);
            }

            dash = parent.LastIndexOf('-');
        }

        string canonicalSelf = NormalizeLanguageCode(languageCode);
        AddUniqueIgnoreCase(chain, canonicalSelf);

        return chain.ToArray();
    }

    private static string[] BuildFullFallbackChain(string languageCode)
    {
        var chain = new List<string>(BuildActiveFallbackChain(languageCode));
        AddUniqueIgnoreCase(chain, English);
        AddUniqueIgnoreCase(chain, "en");
        AddUniqueIgnoreCase(chain, ChineseSimplified);
        return chain.ToArray();
    }

    private static void AddUniqueIgnoreCase(List<string> list, string value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase))
                return;
        }

        list.Add(value);
    }

    private static bool ContainsLanguageIgnoreCase(string[] list, string value)
    {
        for (int i = 0; i < list.Length; i++)
        {
            if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

#if NET8_0_OR_GREATER
    private static Dictionary<string, string> ParseJsonDictionary(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = JsonMaxDepth
            });

            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new FormatException("JSON localization dictionary root must be a JSON object.");

            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            FlattenJsonObject(document.RootElement, string.Empty, entries);
            return entries;
        }
        catch (JsonException ex)
        {
            throw new FormatException("Invalid JSON localization dictionary: " + ex.Message, ex);
        }
    }

    private static void FlattenJsonObject(JsonElement element, string prefix, Dictionary<string, string> entries)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string name = property.Name;
            if (string.IsNullOrEmpty(name))
                continue;

            string fullKey = string.IsNullOrEmpty(prefix) ? name : prefix + "." + name;
            JsonElement value = property.Value;

            if (value.ValueKind == JsonValueKind.String)
            {
                entries[fullKey] = value.GetString() ?? string.Empty;
            }
            else if (value.ValueKind == JsonValueKind.Object)
            {
                FlattenJsonObject(value, fullKey, entries);
            }
        }
    }
#else
    private static Dictionary<string, string> ParseJsonDictionary(string json)
    {
        var parser = new StrictJsonDictionaryParser(json);
        return parser.ParseRoot();
    }

    private struct StrictJsonDictionaryParser
    {
        private readonly string _json;
        private int _pos;

        public StrictJsonDictionaryParser(string json)
        {
            _json = json;
            _pos = 0;
        }

        public Dictionary<string, string> ParseRoot()
        {
            SkipWhitespace();
            if (_pos >= _json.Length || _json[_pos] != '{')
                throw new FormatException("JSON localization dictionary root must be a JSON object.");

            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            ParseObject(string.Empty, entries, depth: 0);
            SkipWhitespace();

            if (_pos != _json.Length)
                throw new FormatException("Unexpected trailing characters after JSON localization dictionary.");

            return entries;
        }

        private void ParseObject(string prefix, Dictionary<string, string> entries, int depth)
        {
            if (depth > JsonMaxDepth)
                throw new FormatException("JSON localization dictionary exceeds maximum nesting depth.");

            Expect('{');
            SkipWhitespace();

            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return;
            }

            while (true)
            {
                SkipWhitespace();
                if (_pos >= _json.Length || _json[_pos] != '"')
                    throw new FormatException("Expected quoted property name in JSON object.");

                string name = ParseString();
                SkipWhitespace();
                Expect(':');
                SkipWhitespace();

                if (_pos >= _json.Length)
                    throw new FormatException("Unexpected end of JSON input while reading property value.");

                char next = _json[_pos];
                if (string.IsNullOrEmpty(name))
                {
                    SkipValue(depth + 1);
                }
                else
                {
                    string fullKey = string.IsNullOrEmpty(prefix) ? name : prefix + "." + name;
                    if (next == '"')
                    {
                        entries[fullKey] = ParseString();
                    }
                    else if (next == '{')
                    {
                        ParseObject(fullKey, entries, depth + 1);
                    }
                    else
                    {
                        SkipValue(depth + 1);
                    }
                }

                SkipWhitespace();
                if (_pos >= _json.Length)
                    throw new FormatException("Unterminated JSON object.");

                char sep = _json[_pos];
                if (sep == ',')
                {
                    _pos++;
                    continue;
                }

                if (sep == '}')
                {
                    _pos++;
                    return;
                }

                throw new FormatException("Expected ',' or '}' in JSON object.");
            }
        }

        private void SkipValue(int depth)
        {
            if (depth > JsonMaxDepth)
                throw new FormatException("JSON localization dictionary exceeds maximum nesting depth.");

            SkipWhitespace();
            if (_pos >= _json.Length)
                throw new FormatException("Unexpected end of JSON input.");

            char c = _json[_pos];
            switch (c)
            {
                case '"':
                    _ = ParseString();
                    break;
                case '{':
                    SkipObject(depth);
                    break;
                case '[':
                    SkipArray(depth);
                    break;
                case 't':
                    ExpectLiteral("true");
                    break;
                case 'f':
                    ExpectLiteral("false");
                    break;
                case 'n':
                    ExpectLiteral("null");
                    break;
                default:
                    if (c == '-' || (c >= '0' && c <= '9'))
                        SkipNumber();
                    else
                        throw new FormatException("Unexpected token in JSON document.");
                    break;
            }
        }

        private void SkipObject(int depth)
        {
            Expect('{');
            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return;
            }

            while (true)
            {
                SkipWhitespace();
                if (_pos >= _json.Length || _json[_pos] != '"')
                    throw new FormatException("Expected quoted property name in JSON object.");

                _ = ParseString();
                SkipWhitespace();
                Expect(':');
                SkipValue(depth + 1);
                SkipWhitespace();

                if (_pos >= _json.Length)
                    throw new FormatException("Unterminated JSON object.");

                char sep = _json[_pos];
                if (sep == ',')
                {
                    _pos++;
                    continue;
                }

                if (sep == '}')
                {
                    _pos++;
                    return;
                }

                throw new FormatException("Expected ',' or '}' in JSON object.");
            }
        }

        private void SkipArray(int depth)
        {
            Expect('[');
            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == ']')
            {
                _pos++;
                return;
            }

            while (true)
            {
                SkipValue(depth + 1);
                SkipWhitespace();

                if (_pos >= _json.Length)
                    throw new FormatException("Unterminated JSON array.");

                char sep = _json[_pos];
                if (sep == ',')
                {
                    _pos++;
                    continue;
                }

                if (sep == ']')
                {
                    _pos++;
                    return;
                }

                throw new FormatException("Expected ',' or ']' in JSON array.");
            }
        }

        private string ParseString()
        {
            Expect('"');
            int start = _pos;
            StringBuilder? sb = null;

            while (_pos < _json.Length)
            {
                char c = _json[_pos++];
                if (c == '"')
                {
                    if (sb == null)
                        return _json.Substring(start, _pos - 1 - start);

                    return sb.ToString();
                }

                if (c < 0x20)
                    throw new FormatException("Unescaped control character in JSON string.");

                if (c == '\\')
                {
                    if (sb == null)
                    {
                        sb = new StringBuilder(_pos - start + 16);
                        int plainLen = _pos - 1 - start;
                        if (plainLen > 0)
                            sb.Append(_json, start, plainLen);
                    }

                    if (_pos >= _json.Length)
                        throw new FormatException("Unterminated escape sequence in JSON string.");

                    char esc = _json[_pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            char codeUnit = ReadHex4();
                            if (char.IsHighSurrogate(codeUnit))
                            {
                                if (_pos + 6 > _json.Length || _json[_pos] != '\\' || _json[_pos + 1] != 'u')
                                    throw new FormatException("Unpaired high surrogate in JSON string.");

                                _pos += 2;
                                char low = ReadHex4();
                                if (!char.IsLowSurrogate(low))
                                    throw new FormatException("Invalid low surrogate in JSON string.");

                                sb.Append(codeUnit);
                                sb.Append(low);
                            }
                            else if (char.IsLowSurrogate(codeUnit))
                            {
                                throw new FormatException("Unexpected unpaired low surrogate in JSON string.");
                            }
                            else
                            {
                                sb.Append(codeUnit);
                            }
                            break;
                        default:
                            throw new FormatException("Invalid escape sequence in JSON string.");
                    }
                }
                else if (sb != null)
                {
                    sb.Append(c);
                }
            }

            throw new FormatException("Unterminated JSON string.");
        }

        private char ReadHex4()
        {
            if (_pos + 4 > _json.Length)
                throw new FormatException("Incomplete Unicode escape sequence in JSON string.");

            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                char ch = _json[_pos++];
                int digit;
                if (ch >= '0' && ch <= '9')
                    digit = ch - '0';
                else if (ch >= 'a' && ch <= 'f')
                    digit = 10 + (ch - 'a');
                else if (ch >= 'A' && ch <= 'F')
                    digit = 10 + (ch - 'A');
                else
                    throw new FormatException("Invalid hexadecimal digit in JSON Unicode escape sequence.");

                value = (value << 4) | digit;
            }

            return (char)value;
        }

        private void SkipNumber()
        {
            if (_pos < _json.Length && _json[_pos] == '-')
                _pos++;

            if (_pos >= _json.Length)
                throw new FormatException("Invalid JSON number.");

            char first = _json[_pos];
            if (first == '0')
            {
                _pos++;
                if (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    throw new FormatException("Invalid JSON number with leading zero.");
            }
            else if (first >= '1' && first <= '9')
            {
                _pos++;
                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;
            }
            else
            {
                throw new FormatException("Invalid JSON number.");
            }

            if (_pos < _json.Length && _json[_pos] == '.')
            {
                _pos++;
                if (_pos >= _json.Length || _json[_pos] < '0' || _json[_pos] > '9')
                    throw new FormatException("Invalid fractional part in JSON number.");

                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;
            }

            if (_pos < _json.Length && (_json[_pos] == 'e' || _json[_pos] == 'E'))
            {
                _pos++;
                if (_pos < _json.Length && (_json[_pos] == '+' || _json[_pos] == '-'))
                    _pos++;

                if (_pos >= _json.Length || _json[_pos] < '0' || _json[_pos] > '9')
                    throw new FormatException("Invalid exponent in JSON number.");

                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;
            }
        }

        private void SkipWhitespace()
        {
            while (_pos < _json.Length)
            {
                char c = _json[_pos];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r')
                    _pos++;
                else
                    break;
            }
        }

        private void Expect(char expected)
        {
            if (_pos >= _json.Length || _json[_pos] != expected)
                throw new FormatException("Unexpected character in JSON document.");

            _pos++;
        }

        private void ExpectLiteral(string literal)
        {
            if (_pos + literal.Length > _json.Length)
                throw new FormatException("Unexpected end of JSON input.");

            for (int i = 0; i < literal.Length; i++)
            {
                if (_json[_pos + i] != literal[i])
                    throw new FormatException("Invalid JSON literal.");
            }

            _pos += literal.Length;
        }
    }
#endif

    private bool TryGetFromDictionaryLocked(string languageCode, string key, out string value)
    {
        if (_dictionaries.TryGetValue(languageCode, out Dictionary<string, string>? table) &&
            table != null &&
            table.TryGetValue(key, out string? found) &&
            found != null)
        {
            value = found;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static CultureInfo ResolveCulture(string languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
            return CultureInfo.InvariantCulture;

        string candidate = languageCode;
        while (!string.IsNullOrEmpty(candidate))
        {
            try
            {
                CultureInfo culture = CultureInfo.GetCultureInfo(candidate);
                if (!string.IsNullOrEmpty(culture.Name))
                    return culture;
            }
            catch (CultureNotFoundException)
            {
                // Fall back to parent BCP-47 tag before InvariantCulture.
            }
            catch (ArgumentException)
            {
                break;
            }

            int dash = candidate.LastIndexOf('-');
            candidate = dash > 0 ? candidate.Substring(0, dash) : string.Empty;
        }

        return CultureInfo.InvariantCulture;
    }

    private static bool IsAsciiLetters(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')))
                return false;
        }

        return value.Length > 0;
    }

    private void RegisterBuiltInDefaults()
    {
        RegisterDictionary(English, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Standard framework UI string keys
            ["macui.ok"] = "OK",
            ["macui.cancel"] = "Cancel",
            ["macui.yes"] = "Yes",
            ["macui.no"] = "No",
            ["macui.close"] = "Close",
            ["macui.apply"] = "Apply",
            ["macui.reset"] = "Reset",
            ["macui.copy"] = "Copy",
            ["macui.cut"] = "Cut",
            ["macui.paste"] = "Paste",
            ["macui.selectAll"] = "Select All",
            ["macui.undo"] = "Undo",
            ["macui.redo"] = "Redo",
            ["macui.search"] = "Search",
            ["macui.clear"] = "Clear",
            ["macui.loading"] = "Loading...",
            ["macui.noData"] = "No Data",
            ["macui.itemsCount.zero"] = "No items",
            ["macui.itemsCount.one"] = "{0} item",
            ["macui.itemsCount.other"] = "{0} items",

            // Common buttons & labels
            ["common.ok"] = "OK",
            ["common.cancel"] = "Cancel",
            ["common.apply"] = "Apply",
            ["common.done"] = "Done",
            ["common.close"] = "Close",
            ["common.open"] = "Open",
            ["common.save"] = "Save",
            ["common.reset"] = "Reset",
            ["common.search"] = "Search",
            ["common.today"] = "Today",
            ["common.clear"] = "Clear",
            ["common.select"] = "Select",
            ["common.selectAll"] = "Select All",
            ["common.selectFolder"] = "Select Folder",
            ["common.selectPlaceholder"] = "Select...",
            ["common.searchPlaceholder"] = "Search...",
            ["common.next"] = "Next",
            ["common.previous"] = "Previous",
            ["common.back"] = "Back",
            ["common.skip"] = "Skip",
            ["common.finish"] = "Finish",
            ["common.alert"] = "Alert",
            ["common.total"] = "Total",
            ["common.noData"] = "No Data",
            ["common.noItems"] = "No Items",
            ["common.noResults"] = "No Matching Results",
            ["common.noMatchingItems"] = "No matching items",
            ["common.empty"] = "Empty",
            ["common.loading"] = "Loading...",
            ["common.untitled"] = "Untitled",
            ["common.yesterday"] = "Yesterday",
            ["common.itemFormat"] = "Item {0}",
            ["common.seriesFormat"] = "Series {0}",
            ["common.sliceFormat"] = "Slice {0}",
            ["common.uploadPrompt"] = "Drop files here or click to browse",
            ["common.uploadHint"] = "Supports PNG, JPG, PDF, and documents",
            ["common.browseFiles"] = "Browse Files\u2026",
            ["common.stepProgress"] = "Step {0} of {1}",
            ["tour.stepCounter"] = "{0} / {1}",

            // Theme labels
            ["theme.light"] = "Light",
            ["theme.dark"] = "Dark",
            ["theme.classic"] = "Classic",
            ["theme.liquidGlass"] = "Liquid Glass",
            ["theme.accentColor"] = "ACCENT COLOR",

            // Calendar & Date labels
            ["calendar.month.1"] = "January",
            ["calendar.month.2"] = "February",
            ["calendar.month.3"] = "March",
            ["calendar.month.4"] = "April",
            ["calendar.month.5"] = "May",
            ["calendar.month.6"] = "June",
            ["calendar.month.7"] = "July",
            ["calendar.month.8"] = "August",
            ["calendar.month.9"] = "September",
            ["calendar.month.10"] = "October",
            ["calendar.month.11"] = "November",
            ["calendar.month.12"] = "December",
            ["calendar.month.short.1"] = "Jan",
            ["calendar.month.short.2"] = "Feb",
            ["calendar.month.short.3"] = "Mar",
            ["calendar.month.short.4"] = "Apr",
            ["calendar.month.short.5"] = "May",
            ["calendar.month.short.6"] = "Jun",
            ["calendar.month.short.7"] = "Jul",
            ["calendar.month.short.8"] = "Aug",
            ["calendar.month.short.9"] = "Sep",
            ["calendar.month.short.10"] = "Oct",
            ["calendar.month.short.11"] = "Nov",
            ["calendar.month.short.12"] = "Dec",
            ["calendar.weekday.short.0"] = "Su",
            ["calendar.weekday.short.1"] = "Mo",
            ["calendar.weekday.short.2"] = "Tu",
            ["calendar.weekday.short.3"] = "We",
            ["calendar.weekday.short.4"] = "Th",
            ["calendar.weekday.short.5"] = "Fr",
            ["calendar.weekday.short.6"] = "Sa",
            ["calendar.monthYearFormat"] = "{1} {0}",
            ["calendar.yearFormat"] = "{0}",
            ["calendar.startDatePlaceholder"] = "Start date",
            ["calendar.endDatePlaceholder"] = "End date",
            ["calendar.selectRangePrompt"] = "Select start and end dates",
            ["calendar.selectEndDateFormat"] = "From {0} \u2014 select end date",
            ["calendar.daySingular"] = "day",
            ["calendar.dayPlural"] = "days",
            ["calendar.rangeSummaryFormat"] = "{0}  \u2013  {1}  ({2} {3})",

            // File dialog labels
            ["fileDialog.name"] = "Name",
            ["fileDialog.dateModified"] = "Date Modified",
            ["fileDialog.size"] = "Size",
            ["fileDialog.kind"] = "Kind",
            ["fileDialog.favorites"] = "Favorites",
            ["fileDialog.locations"] = "Locations",
            ["fileDialog.newFolder"] = "New Folder",
            ["fileDialog.searchPlaceholder"] = "Search",
            ["fileDialog.open"] = "Open",
            ["fileDialog.save"] = "Save",
            ["fileDialog.saveAs"] = "Save As:",
            ["fileDialog.select"] = "Select",
            ["fileDialog.cancel"] = "Cancel",
            ["fileDialog.folder"] = "Folder",
            ["fileDialog.document"] = "Document",
            ["fileDialog.untitled"] = "Untitled",
            ["fileDialog.emptyFolder"] = "This folder is empty",
            ["fileDialog.noMatchingFiles"] = "No matching files found",
            ["fileDialog.itemSingular"] = "1 item",
            ["fileDialog.itemPluralFormat"] = "{0} items",
            ["fileDialog.selectedCountFormat"] = " ({0} selected)",
            ["fileDialog.todayTimeFormat"] = "Today, {0}",
            ["fileDialog.yesterdayTimeFormat"] = "Yesterday, {0}"
        });

        RegisterDictionary(ChineseSimplified, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Standard framework UI string keys
            ["macui.ok"] = "好",
            ["macui.cancel"] = "取消",
            ["macui.yes"] = "是",
            ["macui.no"] = "否",
            ["macui.close"] = "关闭",
            ["macui.apply"] = "应用",
            ["macui.reset"] = "重置",
            ["macui.copy"] = "复制",
            ["macui.cut"] = "剪切",
            ["macui.paste"] = "粘贴",
            ["macui.selectAll"] = "全选",
            ["macui.undo"] = "撤销",
            ["macui.redo"] = "重做",
            ["macui.search"] = "搜索",
            ["macui.clear"] = "清除",
            ["macui.loading"] = "正在加载...",
            ["macui.noData"] = "暂无数据",
            ["macui.itemsCount.zero"] = "无项目",
            ["macui.itemsCount.one"] = "{0} 项",
            ["macui.itemsCount.other"] = "{0} 项",

            // Common buttons & labels
            ["common.ok"] = "好",
            ["common.cancel"] = "取消",
            ["common.apply"] = "应用",
            ["common.done"] = "完成",
            ["common.close"] = "关闭",
            ["common.open"] = "打开",
            ["common.save"] = "保存",
            ["common.reset"] = "重置",
            ["common.search"] = "搜索",
            ["common.today"] = "今天",
            ["common.clear"] = "清除",
            ["common.select"] = "选择",
            ["common.selectAll"] = "全选",
            ["common.selectFolder"] = "选择文件夹",
            ["common.selectPlaceholder"] = "请选择...",
            ["common.searchPlaceholder"] = "搜索...",
            ["common.next"] = "下一步",
            ["common.previous"] = "上一步",
            ["common.back"] = "上一步",
            ["common.skip"] = "跳过",
            ["common.finish"] = "完成",
            ["common.alert"] = "提示",
            ["common.total"] = "总计",
            ["common.noData"] = "暂无数据",
            ["common.noItems"] = "暂无项目",
            ["common.noResults"] = "无匹配结果",
            ["common.noMatchingItems"] = "无匹配项",
            ["common.empty"] = "空",
            ["common.loading"] = "正在加载...",
            ["common.untitled"] = "未命名",
            ["common.yesterday"] = "昨天",
            ["common.itemFormat"] = "项目 {0}",
            ["common.seriesFormat"] = "系列 {0}",
            ["common.sliceFormat"] = "扇区 {0}",
            ["common.uploadPrompt"] = "拖放文件到此处或点击浏览",
            ["common.uploadHint"] = "支持 PNG、JPG、PDF 及文档文件",
            ["common.browseFiles"] = "浏览文件\u2026",
            ["common.stepProgress"] = "第 {0} / {1} 步",
            ["tour.stepCounter"] = "第 {0} / {1} 步",

            // Theme labels
            ["theme.light"] = "浅色",
            ["theme.dark"] = "深色",
            ["theme.classic"] = "经典",
            ["theme.liquidGlass"] = "液态玻璃",
            ["theme.accentColor"] = "强调色",

            // Calendar & Date labels
            ["calendar.month.1"] = "1月",
            ["calendar.month.2"] = "2月",
            ["calendar.month.3"] = "3月",
            ["calendar.month.4"] = "4月",
            ["calendar.month.5"] = "5月",
            ["calendar.month.6"] = "6月",
            ["calendar.month.7"] = "7月",
            ["calendar.month.8"] = "8月",
            ["calendar.month.9"] = "9月",
            ["calendar.month.10"] = "10月",
            ["calendar.month.11"] = "11月",
            ["calendar.month.12"] = "12月",
            ["calendar.month.short.1"] = "1月",
            ["calendar.month.short.2"] = "2月",
            ["calendar.month.short.3"] = "3月",
            ["calendar.month.short.4"] = "4月",
            ["calendar.month.short.5"] = "5月",
            ["calendar.month.short.6"] = "6月",
            ["calendar.month.short.7"] = "7月",
            ["calendar.month.short.8"] = "8月",
            ["calendar.month.short.9"] = "9月",
            ["calendar.month.short.10"] = "10月",
            ["calendar.month.short.11"] = "11月",
            ["calendar.month.short.12"] = "12月",
            ["calendar.weekday.short.0"] = "日",
            ["calendar.weekday.short.1"] = "一",
            ["calendar.weekday.short.2"] = "二",
            ["calendar.weekday.short.3"] = "三",
            ["calendar.weekday.short.4"] = "四",
            ["calendar.weekday.short.5"] = "五",
            ["calendar.weekday.short.6"] = "六",
            ["calendar.monthYearFormat"] = "{0}年{1}",
            ["calendar.yearFormat"] = "{0}年",
            ["calendar.startDatePlaceholder"] = "开始日期",
            ["calendar.endDatePlaceholder"] = "结束日期",
            ["calendar.selectRangePrompt"] = "选择开始和结束日期",
            ["calendar.selectEndDateFormat"] = "自 {0} 起 \u2014 请选择结束日期",
            ["calendar.daySingular"] = "天",
            ["calendar.dayPlural"] = "天",
            ["calendar.rangeSummaryFormat"] = "{0}  \u2013  {1}（共 {2} {3}）",

            // File dialog labels
            ["fileDialog.name"] = "名称",
            ["fileDialog.dateModified"] = "修改日期",
            ["fileDialog.size"] = "大小",
            ["fileDialog.kind"] = "种类",
            ["fileDialog.favorites"] = "个人收藏",
            ["fileDialog.locations"] = "位置",
            ["fileDialog.newFolder"] = "新建文件夹",
            ["fileDialog.searchPlaceholder"] = "搜索",
            ["fileDialog.open"] = "打开",
            ["fileDialog.save"] = "保存",
            ["fileDialog.saveAs"] = "存储为：",
            ["fileDialog.select"] = "选择",
            ["fileDialog.cancel"] = "取消",
            ["fileDialog.folder"] = "文件夹",
            ["fileDialog.document"] = "文稿",
            ["fileDialog.untitled"] = "未命名",
            ["fileDialog.emptyFolder"] = "此文件夹为空",
            ["fileDialog.noMatchingFiles"] = "未找到匹配文件",
            ["fileDialog.itemSingular"] = "1 项",
            ["fileDialog.itemPluralFormat"] = "{0} 项",
            ["fileDialog.selectedCountFormat"] = "（已选 {0} 项）",
            ["fileDialog.todayTimeFormat"] = "今天 {0}",
            ["fileDialog.yesterdayTimeFormat"] = "昨天 {0}"
        });
    }
}

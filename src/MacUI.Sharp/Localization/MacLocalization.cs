using System.Globalization;

namespace MacUI.Sharp.Localization;

/// <summary>
/// Built-in cross-TFM (.NET 4.8 through .NET 11) localization service for MacUI.Sharp
/// supporting live runtime language switching (e.g. Simplified Chinese <c>zh-CN</c> and English <c>en-US</c>)
/// as well as custom application dictionaries.
/// </summary>
public sealed class MacLocalization
{
    public const string English = "en-US";
    public const string ChineseSimplified = "zh-CN";

    private readonly object _sync = new();
    private readonly Dictionary<string, Dictionary<string, string>> _dictionaries =
        new(StringComparer.OrdinalIgnoreCase);

    private string _currentLanguage = ChineseSimplified;
    private CultureInfo _currentCulture = ResolveCulture(ChineseSimplified);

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

    public MacLocalization()
    {
        RegisterBuiltInDefaults();
    }

    public MacLocalization(string initialLanguage)
    {
        _currentLanguage = NormalizeLanguageCode(initialLanguage);
        _currentCulture = ResolveCulture(_currentLanguage);
        RegisterBuiltInDefaults();
    }

    /// <summary>
    /// Active BCP-47 language code (normalized, e.g. <c>"zh-CN"</c> or <c>"en-US"</c>).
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
    public string ToggleChineseEnglish()
    {
        string next = IsChinese ? English : ChineseSimplified;
        CurrentLanguage = next;
        return next;
    }

    /// <summary>
    /// Registers or merges a dictionary of key/value translations for <paramref name="languageCode"/>.
    /// </summary>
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
                table[kv.Key] = kv.Value;
            }
        }
    }

    /// <summary>
    /// Sets or updates a single translation entry.
    /// </summary>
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
    /// Resolves a localized string by key with automatic BCP-47 fallback chain:
    /// <c>CurrentLanguage -&gt; parent/primary language -&gt; en-US -&gt; zh-CN -&gt; fallback -&gt; key</c>.
    /// </summary>
    public string Get(string key, string? fallback = null)
    {
        if (string.IsNullOrEmpty(key))
            return fallback ?? string.Empty;

        lock (_sync)
        {
            if (TryGetFromDictionaryLocked(_currentLanguage, key, out string found))
                return found;

            // Progressive BCP-47 parent-tag fallback (e.g. "zh-Hant-TW" -> "zh-Hant" -> "zh" -> "zh-CN",
            // "en-GB" -> "en" -> "en-US", "fr-CA" -> "fr").
            int dash = _currentLanguage.LastIndexOf('-');
            while (dash > 0)
            {
                string parent = _currentLanguage.Substring(0, dash);
                if (TryGetFromDictionaryLocked(parent, key, out found))
                    return found;

                if (parent.IndexOf('-') < 0)
                {
                    string canonicalPrimary = NormalizeLanguageCode(parent);
                    if (!string.Equals(canonicalPrimary, _currentLanguage, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(canonicalPrimary, parent, StringComparison.OrdinalIgnoreCase) &&
                        TryGetFromDictionaryLocked(canonicalPrimary, key, out found))
                    {
                        return found;
                    }
                }

                dash = parent.LastIndexOf('-');
            }

            if (!string.Equals(_currentLanguage, English, StringComparison.OrdinalIgnoreCase) &&
                TryGetFromDictionaryLocked(English, key, out found))
            {
                return found;
            }

            if (!string.Equals(_currentLanguage, ChineseSimplified, StringComparison.OrdinalIgnoreCase) &&
                TryGetFromDictionaryLocked(ChineseSimplified, key, out found))
            {
                return found;
            }
        }

        return fallback ?? key;
    }

    /// <summary>
    /// Resolves a localized format template by key and formats it with <paramref name="args"/>
    /// using the active language's <see cref="CultureInfo"/> (falling back to <see cref="CultureInfo.InvariantCulture"/>).
    /// Malformed format templates safely return the raw template without throwing.
    /// </summary>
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
    public string Pick(string zh, string en) => IsChinese ? zh : en;

    /// <summary>
    /// Returns the localized full month name for a 1-based month (<c>1..12</c>).
    /// </summary>
    public string GetMonthName(int month)
    {
        int clamped = month < 1 ? 1 : (month > 12 ? 12 : month);
        return Get("calendar.month." + clamped.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Returns the localized abbreviated month name for a 1-based month (<c>1..12</c>).
    /// </summary>
    public string GetShortMonthName(int month)
    {
        int clamped = month < 1 ? 1 : (month > 12 ? 12 : month);
        return Get("calendar.month.short." + clamped.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Returns the localized short weekday label for a 0-based day of week (<c>0 = Sunday .. 6 = Saturday</c>).
    /// </summary>
    public string GetShortWeekdayName(int dayOfWeek)
    {
        int normalized = ((dayOfWeek % 7) + 7) % 7;
        return Get("calendar.weekday.short." + normalized.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Formats a localized month-and-year header (e.g. <c>"June 2026"</c> in <c>en-US</c>,
    /// <c>"2026年6月"</c> in <c>zh-CN</c>).
    /// </summary>
    public string FormatMonthYear(int year, int month)
    {
        string monthName = GetMonthName(month);
        return Format("calendar.monthYearFormat", year, monthName);
    }

    /// <summary>
    /// Formats a localized year header (e.g. <c>"2026"</c> in <c>en-US</c>, <c>"2026年"</c> in <c>zh-CN</c>).
    /// </summary>
    public string FormatYear(int year) => Format("calendar.yearFormat", year);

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

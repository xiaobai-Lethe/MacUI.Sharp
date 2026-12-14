using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Thread-safe cache and cross-platform resolver for <see cref="SKTypeface"/> instances,
/// prioritizing custom/embedded fonts from <see cref="MacFontRegistry"/> and Apple San Francisco
/// typography with polished Windows and Linux fallback chains including true Italic/Oblique slant,
/// Color Emoji, and script-aware Chinese/Japanese/Korean (CJK) coverage.
/// </summary>
public sealed class SkiaTypefaceCache : IDisposable
{
    /// <summary>
    /// Default maximum number of primary font-family/weight/slant/script mappings retained in the LRU cache.
    /// Underlying native <see cref="SKTypeface"/> instances are deduplicated in the typeface pool
    /// so evicting a family mapping never disposes a typeface still held by callers or shared caches.
    /// </summary>
    public const int DefaultMaxPrimaryEntries = 512;

    /// <summary>
    /// Default maximum number of per-codepoint character-fallback mappings retained in the LRU cache.
    /// Underlying native <see cref="SKTypeface"/> instances are deduplicated by family and style in a
    /// shared pool so evicting a codepoint mapping never disposes a typeface still held by callers.
    /// </summary>
    public const int DefaultMaxCharFallbackEntries = 512;

    // Canonical script probe glyphs used exclusively to resolve _primaryEntries and _emojiCache slots
    // so rare ideographs, symbols, or Emoji can never poison a primary UI typeface slot.
    private const int CanonicalChineseProbeCodePoint = 0x4E2D;  // '中'
    private const int CanonicalJapaneseProbeCodePoint = 0x3042; // 'あ'
    private const int CanonicalKoreanProbeCodePoint = 0xD55C;   // '한'
    private const int CanonicalEmojiProbeCodePoint = 0x1F600;   // '😀'

    // Upper bound for sample-text scanning so very large editor buffers remain O(1) bounded.
    private const int MaxSampleScanChars = 2048;

    private static readonly string[] WindowsLatinChain =
    {
        "SF Pro Text",
        "SF Pro Display",
        "Segoe UI Variable Text",
        "Segoe UI Variable Display",
        "Segoe UI Variable",
        "Segoe UI",
        "Microsoft YaHei UI"
    };

    private static readonly string[] WindowsDisplayChain =
    {
        "SF Pro Display",
        "SF Pro Text",
        "Segoe UI Variable Display",
        "Segoe UI Variable Text",
        "Segoe UI Variable",
        "Segoe UI",
        "Microsoft YaHei UI"
    };

    private static readonly string[] WindowsChineseChain =
    {
        "SF Pro Text",
        "SF Pro Display",
        "Microsoft YaHei UI",
        "Microsoft YaHei",
        "Noto Sans CJK SC",
        "Noto Sans SC",
        "PingFang SC",
        "Segoe UI Variable Text",
        "Segoe UI Variable",
        "Segoe UI"
    };

    private static readonly string[] WindowsJapaneseChain =
    {
        "Yu Gothic UI",
        "Meiryo",
        "Meiryo UI",
        "Yu Gothic",
        "Noto Sans CJK JP",
        "Noto Sans JP",
        "MS UI Gothic",
        "Microsoft YaHei UI"
    };

    private static readonly string[] WindowsKoreanChain =
    {
        "Malgun Gothic",
        "Noto Sans CJK KR",
        "Noto Sans KR",
        "NanumGothic",
        "Nanum Gothic",
        "NanumBarunGothic",
        "Gulim",
        "Dotum"
    };

    private static readonly string[] WindowsMonoChain =
    {
        "SF Mono",
        "Cascadia Mono",
        "Consolas",
        "Segoe UI Variable Text",
        "Segoe UI Variable",
        "Segoe UI",
        "Microsoft YaHei UI"
    };

    private static readonly string[] WindowsEmojiChain =
    {
        "Segoe UI Emoji",
        "Segoe UI Symbol"
    };

    private static readonly string[] LinuxLatinChain =
    {
        "SF Pro Text",
        "SF Pro Display",
        "Inter",
        "Noto Sans",
        "Noto Sans CJK SC",
        "Noto Sans SC",
        "DejaVu Sans",
        "Liberation Sans"
    };

    private static readonly string[] LinuxChineseChain =
    {
        "SF Pro Text",
        "Noto Sans CJK SC",
        "Noto Sans SC",
        "Source Han Sans SC",
        "Noto Sans CJK TC",
        "Noto Sans CJK JP",
        "WenQuanYi Micro Hei",
        "Inter",
        "Noto Sans",
        "DejaVu Sans"
    };

    private static readonly string[] LinuxJapaneseChain =
    {
        "Noto Sans CJK JP",
        "Noto Sans JP",
        "Source Han Sans JP",
        "IPAexGothic",
        "IPAGothic",
        "TakaoPGothic",
        "VL PGothic",
        "Yu Gothic UI",
        "Meiryo",
        "Noto Sans CJK SC",
        "DejaVu Sans"
    };

    private static readonly string[] LinuxKoreanChain =
    {
        "Noto Sans CJK KR",
        "Noto Sans KR",
        "Source Han Sans KR",
        "NanumGothic",
        "Nanum Gothic",
        "NanumBarunGothic",
        "UnDotum",
        "Malgun Gothic",
        "Noto Sans CJK SC",
        "DejaVu Sans"
    };

    private static readonly string[] LinuxMonoChain =
    {
        "SF Mono",
        "JetBrains Mono",
        "Noto Sans Mono",
        "DejaVu Sans Mono",
        "Inter",
        "Noto Sans"
    };

    private static readonly string[] LinuxEmojiChain =
    {
        "Noto Color Emoji",
        "Twemoji Mozilla",
        "EmojiOne Color",
        "Symbola"
    };

    // Serializes cold-miss native SKFontManager resolution, custom font registry synchronization,
    // and isolated-cache disposal so SkiaSharp's global HandleDictionary can never hand out a
    // deduplicated SKTypeface handle that another thread is concurrently probing or disposing.
    // Strict lock ordering: ResolveSync -> instance _sync -> Shared._sync -> GlobalHandleSync.
    private static readonly object ResolveSync = new();
    private static readonly object GlobalHandleSync = new();
    private static readonly Dictionary<IntPtr, int> GlobalHandleRefCounts = new();

    private readonly object _sync = new();
    private readonly Dictionary<PrimaryCacheKey, LinkedListNode<PrimaryCacheEntry>> _primaryEntries = new();
    private readonly LinkedList<PrimaryCacheEntry> _primaryLru = new();
    private readonly Dictionary<FallbackCharKey, LinkedListNode<FallbackCharEntry>> _charFallbackEntries = new();
    private readonly LinkedList<FallbackCharEntry> _charFallbackLru = new();
    private readonly Dictionary<int, SKTypeface> _emojiCache = new();
    private readonly Dictionary<TypefacePoolKey, SKTypeface> _typefacePool = new();
    private readonly Dictionary<IntPtr, SKTypeface> _typefaceByHandle = new();
    private readonly Dictionary<string, CustomFontEntry> _customFontsById = new(StringComparer.Ordinal);
    private CustomFontEntry[] _customFonts = Array.Empty<CustomFontEntry>();
    private int _lastRegistryRevision;
    private readonly int _maxPrimaryEntries;
    private readonly int _maxCharFallbackEntries;
    private readonly bool _isSharedInstance;
    private int _disposed;

    /// <summary>
    /// Gets the process-wide shared typeface cache.
    /// </summary>
    public static SkiaTypefaceCache Shared { get; } = new(
        DefaultMaxPrimaryEntries,
        DefaultMaxCharFallbackEntries,
        isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaTypefaceCache"/> instance.
    /// </summary>
    public SkiaTypefaceCache()
        : this(DefaultMaxPrimaryEntries, DefaultMaxCharFallbackEntries, isSharedInstance: false)
    {
    }

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaTypefaceCache"/> instance with a custom
    /// per-codepoint character-fallback LRU capacity bound.
    /// </summary>
    public SkiaTypefaceCache(int maxCharFallbackEntries)
        : this(DefaultMaxPrimaryEntries, maxCharFallbackEntries, isSharedInstance: false)
    {
    }

    private SkiaTypefaceCache(int maxPrimaryEntries, int maxCharFallbackEntries, bool isSharedInstance)
    {
        if (maxPrimaryEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxPrimaryEntries),
                "Maximum primary cache entries must be at least 1.");
        }

        if (maxCharFallbackEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCharFallbackEntries),
                "Maximum character fallback entries must be at least 1.");
        }

        _maxPrimaryEntries = maxPrimaryEntries;
        _maxCharFallbackEntries = maxCharFallbackEntries;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Gets the maximum number of primary font-family mappings retained in the LRU cache.
    /// </summary>
    public int MaxPrimaryEntries => _maxPrimaryEntries;

    /// <summary>
    /// Gets the current number of primary font-family mappings stored in the bounded LRU cache.
    /// </summary>
    public int PrimaryCacheCount
    {
        get
        {
            lock (_sync)
            {
                return _primaryEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the maximum number of codepoint-to-typeface fallback mappings retained in the LRU cache.
    /// </summary>
    public int MaxCharFallbackEntries => _maxCharFallbackEntries;

    /// <summary>
    /// Gets the current number of codepoint mappings stored in the bounded character-fallback LRU cache.
    /// </summary>
    public int CharFallbackCacheCount
    {
        get
        {
            lock (_sync)
            {
                return _charFallbackEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the current number of deduplicated native <see cref="SKTypeface"/> instances retained in the pool.
    /// </summary>
    public int PooledTypefaceCount
    {
        get
        {
            lock (_sync)
            {
                return _typefacePool.Count;
            }
        }
    }

    /// <summary>
    /// Gets the current number of custom <see cref="SKTypeface"/> instances loaded from <see cref="MacFontRegistry"/>.
    /// </summary>
    public int CustomFontCount
    {
        get
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return 0;
            }

            EnsureCustomFontsSynced();
            lock (_sync)
            {
                return _customFonts.Length;
            }
        }
    }

    /// <summary>
    /// Determines whether <paramref name="codePoint"/> belongs to Korean Hangul Unicode blocks
    /// (Hangul Syllables, Hangul Jamo, or Hangul Compatibility Jamo).
    /// </summary>
    public static bool IsKoreanHangulCodePoint(int codePoint) =>
        // Hangul Jamo
        (codePoint >= 0x1100 && codePoint <= 0x11FF) ||
        // Hangul Compatibility Jamo
        (codePoint >= 0x3130 && codePoint <= 0x318F) ||
        // Hangul Jamo Extended-A
        (codePoint >= 0xA960 && codePoint <= 0xA97F) ||
        // Hangul Syllables
        (codePoint >= 0xAC00 && codePoint <= 0xD7AF) ||
        // Hangul Jamo Extended-B
        (codePoint >= 0xD7B0 && codePoint <= 0xD7FF);

    /// <summary>
    /// Determines whether <paramref name="codePoint"/> belongs to Japanese Kana Unicode blocks
    /// (Hiragana, Katakana, Katakana Phonetic Extensions, or Halfwidth Katakana).
    /// </summary>
    public static bool IsJapaneseKanaCodePoint(int codePoint) =>
        // Hiragana & Katakana
        (codePoint >= 0x3040 && codePoint <= 0x30FF) ||
        // Katakana Phonetic Extensions
        (codePoint >= 0x31F0 && codePoint <= 0x31FF) ||
        // Halfwidth Katakana
        (codePoint >= 0xFF65 && codePoint <= 0xFF9F);

    /// <summary>
    /// Determines whether <paramref name="codePoint"/> belongs to a CJK, Kana, Hangul, Bopomofo,
    /// or CJK/Fullwidth punctuation Unicode block (explicitly excluding Emoji, Symbols, Private Use Areas,
    /// and Mathematical Alphanumeric Symbols).
    /// </summary>
    public static bool IsCjkCodePoint(int codePoint) =>
        // Hangul Jamo
        (codePoint >= 0x1100 && codePoint <= 0x11FF) ||
        // CJK Radicals / Kangxi / Symbols & Punctuation / Hiragana / Katakana / Bopomofo /
        // Hangul Compat / Kanbun / Enclosed CJK / CJK Unified Ideographs Ext A & Main
        (codePoint >= 0x2E80 && codePoint <= 0x9FFF) ||
        // Hangul Jamo Extended-A
        (codePoint >= 0xA960 && codePoint <= 0xA97F) ||
        // Hangul Syllables & Hangul Jamo Extended-B
        (codePoint >= 0xAC00 && codePoint <= 0xD7FF) ||
        // CJK Compatibility Ideographs
        (codePoint >= 0xF900 && codePoint <= 0xFAFF) ||
        // CJK Compatibility Forms
        (codePoint >= 0xFE30 && codePoint <= 0xFE4F) ||
        // Halfwidth & Fullwidth Forms
        (codePoint >= 0xFF00 && codePoint <= 0xFFEF) ||
        // CJK Unified Ideographs Extensions B–I (includes CJK Compatibility Ideographs Supplement)
        (codePoint >= 0x20000 && codePoint <= 0x323AF);

    /// <summary>
    /// Determines whether <paramref name="codePoint"/> belongs to an Emoji or Pictograph Unicode block.
    /// </summary>
    public static bool IsEmojiCodePoint(int codePoint) =>
        // Mahjong, Domino, Playing Cards, Regional Indicators, Pictographs, Emoticons, Transport, Symbols Ext-A
        (codePoint >= 0x1F000 && codePoint <= 0x1FAFF) ||
        // Miscellaneous Symbols & Dingbats
        (codePoint >= 0x2600 && codePoint <= 0x27BF) ||
        // Watch / Hourglass / Media playback emoji symbols
        (codePoint >= 0x231A && codePoint <= 0x231B) ||
        (codePoint >= 0x23E9 && codePoint <= 0x23F3) ||
        (codePoint >= 0x23F8 && codePoint <= 0x23FA) ||
        codePoint == 0x2B50 ||
        codePoint == 0x2B55;

    /// <summary>
    /// Resolves the best available <see cref="SKTypeface"/> for the requested font family, weight,
    /// optional sample text (used for script-aware CJK detection without promoting Emoji/Symbols over Latin text),
    /// and font slant posture.
    /// </summary>
    public SKTypeface Resolve(
        string? fontFamily,
        MacFontWeight weight,
        string? sampleText = null,
        MacFontSlant slant = MacFontSlant.Upright)
    {
        ThrowIfDisposed();
        EnsureCustomFontsSynced();

        string normalizedFamily = NormalizeFamilyKey(fontFamily);
        AnalyzeSampleText(
            sampleText,
            out CjkScript cjkScript,
            out int sampleCjkCodePoint,
            out int firstOtherScriptCodePoint,
            out int firstEmojiCodePoint,
            out int firstSymbolCodePoint,
            out bool hasLatinLetterOrDigit,
            out bool hasAsciiPrintable,
            out bool hasEmojiPresentationSelector);

        SKTypeface resolved = GetOrAddPrimaryTypeface(normalizedFamily, weight, cjkScript, slant);

        // 1. CJK script path (Chinese / Japanese / Korean): verify coverage of the sampled CJK code point
        //    (e.g., rare CJK Ext B–I ideographs) without poisoning _primaryEntries.
        if (cjkScript != CjkScript.None)
        {
            if (sampleCjkCodePoint != 0 && !resolved.ContainsGlyph(sampleCjkCodePoint))
            {
                return ResolveCharacterFallback(weight, slant, sampleCjkCodePoint, resolved);
            }

            return resolved;
        }

        // 2. Non-Latin writing scripts (Arabic, Hebrew, Devanagari, Thai, Cyrillic, Greek, etc.):
        //    fall back when no Latin letters/digits are present and the primary typeface lacks coverage.
        if (firstOtherScriptCodePoint != 0)
        {
            if (!hasLatinLetterOrDigit && !resolved.ContainsGlyph(firstOtherScriptCodePoint))
            {
                return ResolveCharacterFallback(weight, slant, firstOtherScriptCodePoint, resolved);
            }

            return resolved;
        }

        // 3. Anti-Promotion Fix: when Latin/ASCII text appears alongside Emoji or Symbols
        //    (e.g., "Hello 🚀", "⌘ Copy", "[🚀]"), keep the primary typeface for line height and
        //    Latin characters so per-run fallback resolves ONLY the emoji/symbol clusters.
        if (hasAsciiPrintable || hasLatinLetterOrDigit)
        {
            return resolved;
        }

        // 4. Pure Emoji string (e.g., "🚀", "🎉🔥", "❤️", or single-cluster fallback):
        if (firstEmojiCodePoint != 0)
        {
            bool needsColorEmoji = !resolved.ContainsGlyph(firstEmojiCodePoint) ||
                                   (hasEmojiPresentationSelector && !IsEmojiFamily(resolved.FamilyName));
            if (needsColorEmoji)
            {
                SKTypeface emojiFace = ResolveColorEmoji(weight);
                if (emojiFace.ContainsGlyph(firstEmojiCodePoint))
                {
                    return emojiFace;
                }

                if (!resolved.ContainsGlyph(firstEmojiCodePoint))
                {
                    return ResolveCharacterFallback(weight, slant, firstEmojiCodePoint, resolved);
                }
            }

            return resolved;
        }

        // 5. Pure Symbol string (e.g., "⌘", "⌥⇧⌘", or single-symbol fallback):
        if (firstSymbolCodePoint != 0 && !resolved.ContainsGlyph(firstSymbolCodePoint))
        {
            return ResolveCharacterFallback(weight, slant, firstSymbolCodePoint, resolved);
        }

        return resolved;
    }

    /// <summary>
    /// Resolves the best available <see cref="SKTypeface"/> capable of rendering a specific Unicode
    /// <paramref name="codePoint"/> for the given font weight and slant posture.
    /// </summary>
    public SKTypeface ResolveForCodePoint(
        int codePoint,
        MacFontWeight weight = MacFontWeight.Regular,
        MacFontSlant slant = MacFontSlant.Upright,
        SKTypeface? fallback = null)
    {
        ThrowIfDisposed();
        EnsureCustomFontsSynced();

        if (codePoint == 0)
        {
            return (fallback is not null && fallback.Handle != IntPtr.Zero)
                ? fallback
                : GetOrAddPrimaryTypeface(string.Empty, weight, CjkScript.None, slant);
        }

        if (IsEmojiCodePoint(codePoint))
        {
            SKTypeface emojiFace = ResolveColorEmoji(weight);
            if (emojiFace.ContainsGlyph(codePoint))
            {
                return emojiFace;
            }
        }

        CjkScript script = ClassifyCodePointCjkScript(codePoint);
        if (script != CjkScript.None)
        {
            SKTypeface cjkFace = GetOrAddPrimaryTypeface(string.Empty, weight, script, slant);
            if (cjkFace.ContainsGlyph(codePoint))
            {
                return cjkFace;
            }
        }

        SKTypeface effectiveFallback = (fallback is not null && fallback.Handle != IntPtr.Zero)
            ? fallback
            : GetOrAddPrimaryTypeface(string.Empty, weight, CjkScript.None, slant);

        if (effectiveFallback.Handle != IntPtr.Zero && effectiveFallback.ContainsGlyph(codePoint))
        {
            return effectiveFallback;
        }

        return ResolveCharacterFallback(weight, slant, codePoint, effectiveFallback);
    }

    /// <summary>
    /// Resolves the best available <see cref="SKTypeface"/> capable of rendering a specific Unicode
    /// <paramref name="codePoint"/>, preferring <paramref name="fontFamily"/> (and custom fonts)
    /// before falling back to Color Emoji, script-aware CJK, or system character matching.
    /// </summary>
    public SKTypeface ResolveForCodePoint(
        string? fontFamily,
        MacFontWeight weight,
        int codePoint,
        MacFontSlant slant = MacFontSlant.Upright)
    {
        ThrowIfDisposed();
        EnsureCustomFontsSynced();

        string normalizedFamily = NormalizeFamilyKey(fontFamily);

        if (IsEmojiCodePoint(codePoint))
        {
            if (normalizedFamily.Length > 0)
            {
                SKTypeface explicitPrimary = GetOrAddPrimaryTypeface(normalizedFamily, weight, CjkScript.None, slant);
                if (explicitPrimary.ContainsGlyph(codePoint))
                {
                    return explicitPrimary;
                }
            }

            SKTypeface emojiFace = ResolveColorEmoji(weight);
            if (emojiFace.ContainsGlyph(codePoint))
            {
                return emojiFace;
            }

            SKTypeface fallbackPrimary = GetOrAddPrimaryTypeface(normalizedFamily, weight, CjkScript.None, slant);
            return ResolveCharacterFallback(weight, slant, codePoint, fallbackPrimary);
        }

        CjkScript script = ClassifyCodePointCjkScript(codePoint);
        SKTypeface primary = GetOrAddPrimaryTypeface(normalizedFamily, weight, script, slant);
        if (codePoint == 0 || primary.ContainsGlyph(codePoint))
        {
            return primary;
        }

        return ResolveCharacterFallback(weight, slant, codePoint, primary);
    }

    /// <summary>
    /// Resolves and caches the platform Color Emoji <see cref="SKTypeface"/>
    /// (e.g., Segoe UI Emoji on Windows, Noto Color Emoji / Twemoji Mozilla on Linux),
    /// falling back to matching canonical emoji code point <c>U+1F600</c> when none of the
    /// named platform emoji families are installed.
    /// </summary>
    public SKTypeface ResolveColorEmoji(MacFontWeight weight = MacFontWeight.Regular)
    {
        ThrowIfDisposed();
        EnsureCustomFontsSynced();

        int clampedWeight = ClampWeight((int)weight);

        lock (_sync)
        {
            ThrowIfDisposed();
            if (_emojiCache.TryGetValue(clampedWeight, out SKTypeface? cached))
            {
                return cached;
            }
        }

        lock (ResolveSync)
        {
            SyncCustomFontsIfNeededUnderResolveSync();

            CustomFontEntry[] customFontsSnapshot;
            lock (_sync)
            {
                ThrowIfDisposed();
                if (_emojiCache.TryGetValue(clampedWeight, out SKTypeface? racedBeforeResolve))
                {
                    return racedBeforeResolve;
                }

                customFontsSnapshot = _customFonts;
            }

            IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;
            SKTypeface candidate = ResolveColorEmojiUncached(
                (MacFontWeight)clampedWeight,
                customFontsSnapshot,
                defaultHandle);

            SKTypeface? redundantToDispose = null;
            SKTypeface result;

            lock (_sync)
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    redundantToDispose = candidate;
                    result = candidate;
                }
                else if (_emojiCache.TryGetValue(clampedWeight, out SKTypeface? raced))
                {
                    result = raced;
                    if (!ReferenceEquals(candidate, result) &&
                        candidate.Handle != result.Handle &&
                        candidate.Handle != defaultHandle &&
                        !_typefaceByHandle.ContainsKey(candidate.Handle))
                    {
                        redundantToDispose = candidate;
                    }
                }
                else
                {
                    result = InternTypefaceLocked(candidate, verifyCodePoint: 0, defaultHandle, out redundantToDispose);
                    _emojiCache[clampedWeight] = result;
                }
            }

            DisposeIfUnowned(redundantToDispose, defaultHandle);

            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
            }

            return result;
        }
    }

    /// <summary>
    /// Releases cached <see cref="SKTypeface"/> instances exclusively owned by this cache.
    /// Never disposes <see cref="SKTypeface.Default"/> or handles still tracked by
    /// <see cref="Shared"/> or another active <see cref="SkiaTypefaceCache"/> instance.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        lock (ResolveSync)
        {
            List<KeyValuePair<IntPtr, SKTypeface>>? trackedEntries = null;
            lock (_sync)
            {
                if (_typefaceByHandle.Count > 0)
                {
                    trackedEntries = new List<KeyValuePair<IntPtr, SKTypeface>>(_typefaceByHandle.Count);
                    foreach (KeyValuePair<IntPtr, SKTypeface> kvp in _typefaceByHandle)
                    {
                        trackedEntries.Add(kvp);
                    }
                }

                _primaryEntries.Clear();
                _primaryLru.Clear();
                _charFallbackEntries.Clear();
                _charFallbackLru.Clear();
                _emojiCache.Clear();
                _typefacePool.Clear();
                _typefaceByHandle.Clear();
                _customFontsById.Clear();
                _customFonts = Array.Empty<CustomFontEntry>();
            }

            if (trackedEntries is null)
            {
                return;
            }

            IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;
            var seenHandles = new HashSet<IntPtr>();
            var toDispose = new List<SKTypeface>(trackedEntries.Count);

            for (int i = 0; i < trackedEntries.Count; i++)
            {
                IntPtr trackedHandle = trackedEntries[i].Key;
                SKTypeface typeface = trackedEntries[i].Value;

                bool stillTrackedGlobally = ReleaseGlobalHandle(trackedHandle);
                IntPtr liveHandle = typeface.Handle;

                // Never dispose SKTypeface.Default or any handle still owned by Shared
                // (or another live isolated SkiaTypefaceCache) because SkiaSharp deduplicates
                // SkTypeface* pointers in its global HandleDictionary.
                if (!stillTrackedGlobally &&
                    liveHandle != IntPtr.Zero &&
                    liveHandle == trackedHandle &&
                    liveHandle != defaultHandle &&
                    !Shared.ContainsHandle(liveHandle) &&
                    seenHandles.Add(liveHandle))
                {
                    toDispose.Add(typeface);
                }
            }

            for (int i = 0; i < toDispose.Count; i++)
            {
                toDispose[i].Dispose();
            }
        }
    }

    private SKTypeface GetOrAddPrimaryTypeface(
        string normalizedFamily,
        MacFontWeight weight,
        CjkScript script,
        MacFontSlant slant = MacFontSlant.Upright)
    {
        var primaryKey = new PrimaryCacheKey(normalizedFamily, weight, slant, script);

        lock (_sync)
        {
            ThrowIfDisposed();
            if (_primaryEntries.TryGetValue(primaryKey, out LinkedListNode<PrimaryCacheEntry>? cachedNode))
            {
                PromoteToMostRecentLocked(_primaryLru, cachedNode);
                return cachedNode.Value.Typeface;
            }
        }

        lock (ResolveSync)
        {
            SyncCustomFontsIfNeededUnderResolveSync();

            CustomFontEntry[] customFontsSnapshot;
            lock (_sync)
            {
                ThrowIfDisposed();
                if (_primaryEntries.TryGetValue(primaryKey, out LinkedListNode<PrimaryCacheEntry>? racedBeforeResolve))
                {
                    PromoteToMostRecentLocked(_primaryLru, racedBeforeResolve);
                    return racedBeforeResolve.Value.Typeface;
                }

                customFontsSnapshot = _customFonts;
            }

            // Resolve using only canonical script probing ('中' / 'あ' / '한') when a CJK script is active.
            IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;
            SKTypeface candidate = ResolveUncached(
                primaryKey.Family,
                primaryKey.Weight,
                primaryKey.Slant,
                primaryKey.Script,
                customFontsSnapshot,
                defaultHandle);

            SKTypeface? redundantToDispose = null;
            SKTypeface result;

            lock (_sync)
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    redundantToDispose = candidate;
                    result = candidate;
                }
                else if (_primaryEntries.TryGetValue(primaryKey, out LinkedListNode<PrimaryCacheEntry>? raced))
                {
                    PromoteToMostRecentLocked(_primaryLru, raced);
                    result = raced.Value.Typeface;
                    if (!ReferenceEquals(candidate, result) &&
                        candidate.Handle != result.Handle &&
                        candidate.Handle != defaultHandle &&
                        !_typefaceByHandle.ContainsKey(candidate.Handle))
                    {
                        redundantToDispose = candidate;
                    }
                }
                else
                {
                    result = InternTypefaceLocked(candidate, verifyCodePoint: 0, defaultHandle, out redundantToDispose);
                    var node = new LinkedListNode<PrimaryCacheEntry>(new PrimaryCacheEntry(primaryKey, result));
                    _primaryLru.AddFirst(node);
                    _primaryEntries[primaryKey] = node;

                    while (_primaryEntries.Count > _maxPrimaryEntries && _primaryLru.Last is not null)
                    {
                        LinkedListNode<PrimaryCacheEntry> oldest = _primaryLru.Last;
                        _primaryLru.RemoveLast();
                        _primaryEntries.Remove(oldest.Value.Key);
                        // Do NOT dispose oldest.Value.Typeface here: shared deduplicated typefaces remain
                        // retained in _typefacePool/_typefaceByHandle (and possibly Shared) so callers never hit UAF.
                    }
                }
            }

            DisposeIfUnowned(redundantToDispose, defaultHandle);

            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
            }

            return result;
        }
    }

    private void EnsureCustomFontsSynced()
    {
        int currentRevision = MacFontRegistry.Revision;
        if (Volatile.Read(ref _lastRegistryRevision) == currentRevision)
        {
            return;
        }

        lock (ResolveSync)
        {
            SyncCustomFontsIfNeededUnderResolveSync();
        }
    }

    private void SyncCustomFontsIfNeededUnderResolveSync()
    {
        ThrowIfDisposed();

        // Read Revision strictly BEFORE GetRegisteredFonts() so a concurrent registration/unregistration
        // can never be skipped (worst case triggers one harmless follow-up sync that reuses IDs).
        int currentRevision = MacFontRegistry.Revision;
        if (Volatile.Read(ref _lastRegistryRevision) == currentRevision)
        {
            return;
        }

        IReadOnlyList<MacRegisteredFont> snapshot = MacFontRegistry.GetRegisteredFonts();
        SyncCustomFontsUnderResolveSync(snapshot, currentRevision);
    }

    private void SyncCustomFontsUnderResolveSync(IReadOnlyList<MacRegisteredFont> snapshot, int targetRevision)
    {
        IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;

        Dictionary<string, CustomFontEntry>? existingById = null;
        lock (_sync)
        {
            ThrowIfDisposed();
            if (_customFontsById.Count > 0)
            {
                existingById = new Dictionary<string, CustomFontEntry>(_customFontsById, StringComparer.Ordinal);
            }
        }

        List<CustomFontEntry>? nextList = snapshot.Count > 0 ? new List<CustomFontEntry>(snapshot.Count) : null;
        Dictionary<string, CustomFontEntry>? nextById = snapshot.Count > 0
            ? new Dictionary<string, CustomFontEntry>(snapshot.Count, StringComparer.Ordinal)
            : null;
        List<SKTypeface>? newlyCreatedTypefaces = null;

        for (int i = 0; i < snapshot.Count; i++)
        {
            MacRegisteredFont reg = snapshot[i];
            if (existingById is not null &&
                existingById.TryGetValue(reg.Id, out CustomFontEntry existing) &&
                existing.Typeface.Handle != IntPtr.Zero)
            {
                nextList!.Add(existing);
                nextById![reg.Id] = existing;
                continue;
            }

            SKTypeface? loaded = LoadCustomTypeface(reg.Data);
            if (loaded is null || loaded.Handle == IntPtr.Zero)
            {
                continue;
            }

            int effectiveWeight = reg.WeightOverride.HasValue
                ? ClampWeight((int)reg.WeightOverride.Value)
                : ClampWeight(loaded.FontWeight);
            MacFontSlant effectiveSlant = reg.SlantOverride ?? FromSkiaSlant(loaded.FontSlant);
            string nativeFamily = loaded.FamilyName ?? string.Empty;

            var customEntry = new CustomFontEntry(
                reg.AliasFamily,
                nativeFamily,
                effectiveWeight,
                effectiveSlant,
                loaded);

            nextList!.Add(customEntry);
            nextById![reg.Id] = customEntry;
            newlyCreatedTypefaces ??= new List<SKTypeface>();
            newlyCreatedTypefaces.Add(loaded);
        }

        CustomFontEntry[] nextArray = nextList is not null && nextList.Count > 0
            ? nextList.ToArray()
            : Array.Empty<CustomFontEntry>();

        List<SKTypeface>? disposeIfAborted = null;

        lock (_sync)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                disposeIfAborted = newlyCreatedTypefaces;
            }
            else
            {
                // Track newly loaded custom SKTypeface handles in _typefaceByHandle + GlobalHandleRefCounts
                // (never inserting into _typefacePool so custom fonts never collide with OS system fonts).
                if (newlyCreatedTypefaces is not null)
                {
                    for (int i = 0; i < newlyCreatedTypefaces.Count; i++)
                    {
                        SKTypeface tf = newlyCreatedTypefaces[i];
                        IntPtr handle = tf.Handle;
                        if (handle != IntPtr.Zero && handle != defaultHandle && !_typefaceByHandle.ContainsKey(handle))
                        {
                            _typefaceByHandle[handle] = tf;
                            RegisterGlobalHandle(handle);
                        }
                    }
                }

                _customFontsById.Clear();
                if (nextById is not null)
                {
                    foreach (KeyValuePair<string, CustomFontEntry> kvp in nextById)
                    {
                        _customFontsById[kvp.Key] = kvp.Value;
                    }
                }

                _customFonts = nextArray;

                // Clear stale resolution mappings so added/removed custom fonts take effect immediately,
                // without disposing shared or pooled native handles that callers may still reference.
                _primaryEntries.Clear();
                _primaryLru.Clear();
                _charFallbackEntries.Clear();
                _charFallbackLru.Clear();
                _emojiCache.Clear();

                Volatile.Write(ref _lastRegistryRevision, targetRevision);
            }
        }

        if (disposeIfAborted is not null)
        {
            for (int i = 0; i < disposeIfAborted.Count; i++)
            {
                DisposeIfUnowned(disposeIfAborted[i], defaultHandle);
            }

            throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
        }
    }

    private static SKTypeface? LoadCustomTypeface(byte[] data)
    {
        if (data is null || data.Length == 0)
        {
            return null;
        }

        using SKData? skData = SKData.CreateCopy(data);
        if (skData is null || skData.Handle == IntPtr.Zero)
        {
            return null;
        }

        return SKTypeface.FromData(skData);
    }

    private static SKTypeface? TryMatchCustomFont(
        CustomFontEntry[] customFonts,
        string candidateFamily,
        MacFontWeight weight,
        MacFontSlant slant,
        int requiredCodePoint)
    {
        if (customFonts.Length == 0 || string.IsNullOrWhiteSpace(candidateFamily))
        {
            return null;
        }

        string requested = candidateFamily.Trim();
        int requestedWeight = ClampWeight((int)weight);

        CustomFontEntry best = default;
        int bestScore = int.MaxValue;
        bool found = false;

        for (int i = 0; i < customFonts.Length; i++)
        {
            CustomFontEntry entry = customFonts[i];
            SKTypeface tf = entry.Typeface;
            if (tf.Handle == IntPtr.Zero)
            {
                continue;
            }

            int familyPenalty = GetCustomFontFamilyMatchPenalty(in entry, requested);
            if (familyPenalty < 0)
            {
                continue;
            }

            if (requiredCodePoint != 0 && !tf.ContainsGlyph(requiredCodePoint))
            {
                continue;
            }

            int slantPenalty = GetSlantMatchPenalty(entry.EffectiveSlant, slant);
            int weightPenalty = GetWeightMatchPenalty(entry.EffectiveWeight, requestedWeight);
            int score = familyPenalty + slantPenalty + weightPenalty;

            if (!found || score < bestScore)
            {
                best = entry;
                bestScore = score;
                found = true;
            }
        }

        return found ? best.Typeface : null;
    }

    private static int GetCustomFontFamilyMatchPenalty(in CustomFontEntry entry, string requested)
    {
        if (entry.AliasFamily is not null)
        {
            if (string.Equals(entry.AliasFamily, requested, StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (IsFamilyMatch(entry.AliasFamily, requested))
            {
                return 10_000;
            }
        }

        if (entry.NativeFamily.Length > 0)
        {
            if (string.Equals(entry.NativeFamily, requested, StringComparison.OrdinalIgnoreCase))
            {
                return 10;
            }

            if (IsFamilyMatch(entry.NativeFamily, requested))
            {
                return 10_010;
            }
        }

        return -1;
    }

    private static int GetSlantMatchPenalty(MacFontSlant candidateSlant, MacFontSlant requestedSlant)
    {
        if (candidateSlant == requestedSlant)
        {
            return 0;
        }

        if ((requestedSlant == MacFontSlant.Italic && candidateSlant == MacFontSlant.Oblique) ||
            (requestedSlant == MacFontSlant.Oblique && candidateSlant == MacFontSlant.Italic))
        {
            return 50;
        }

        return 2_000;
    }

    private static int GetWeightMatchPenalty(int candidateWeight, int requestedWeight)
    {
        int diff = candidateWeight >= requestedWeight
            ? candidateWeight - requestedWeight
            : requestedWeight - candidateWeight;

        int tieBreaker = 0;
        if (diff > 0)
        {
            bool preferHeavier = requestedWeight >= 600;
            bool isHeavier = candidateWeight > requestedWeight;
            tieBreaker = preferHeavier == isHeavier ? 0 : 1;
        }

        return (diff * 2) + tieBreaker;
    }

    private bool ContainsHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        lock (_sync)
        {
            return _typefaceByHandle.ContainsKey(handle);
        }
    }

    private static void RegisterGlobalHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return;
        }

        lock (GlobalHandleSync)
        {
            if (GlobalHandleRefCounts.TryGetValue(handle, out int count))
            {
                GlobalHandleRefCounts[handle] = count + 1;
            }
            else
            {
                GlobalHandleRefCounts[handle] = 1;
            }
        }
    }

    private static bool ReleaseGlobalHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        lock (GlobalHandleSync)
        {
            if (!GlobalHandleRefCounts.TryGetValue(handle, out int count))
            {
                return false;
            }

            if (count > 1)
            {
                GlobalHandleRefCounts[handle] = count - 1;
                return true;
            }

            GlobalHandleRefCounts.Remove(handle);
            return false;
        }
    }

    private static bool IsHandleTrackedGlobally(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        lock (GlobalHandleSync)
        {
            return GlobalHandleRefCounts.ContainsKey(handle);
        }
    }

    private bool CanSafelyDisposeHandle(IntPtr handle, IntPtr defaultHandle)
    {
        if (handle == IntPtr.Zero || handle == defaultHandle)
        {
            return false;
        }

        if (ContainsHandle(handle))
        {
            return false;
        }

        if (!_isSharedInstance && Shared.ContainsHandle(handle))
        {
            return false;
        }

        return !IsHandleTrackedGlobally(handle);
    }

    private void DisposeIfUnowned(SKTypeface? typeface, IntPtr defaultHandle)
    {
        if (typeface is not null && CanSafelyDisposeHandle(typeface.Handle, defaultHandle))
        {
            typeface.Dispose();
        }
    }

    private SKTypeface ResolveUncached(
        string normalizedFamily,
        MacFontWeight weight,
        MacFontSlant slant,
        CjkScript script,
        CustomFontEntry[] customFonts,
        IntPtr defaultHandle)
    {
        SKFontManager fontManager = SKFontManager.Default;
        using SKFontStyle fontStyle = CreateFontStyle(weight, slant);
        // Always probe curated CJK chains with canonical '中' / 'あ' / '한' rather than an arbitrary caller glyph.
        int probeCodePoint = GetCanonicalProbeCodePoint(script);
        bool isMonospaceRequest = IsMonospaceFamily(normalizedFamily);
        bool isDisplayRequest = IsDisplayFamily(normalizedFamily);

        // 1. Try explicit requested family name(s) first (supports comma-separated font stacks),
        //    searching registered MacFontRegistry custom fonts before querying OS system font managers.
        if (normalizedFamily.Length > 0)
        {
            string[] requestedFamilies = normalizedFamily.Split(',');
            for (int i = 0; i < requestedFamilies.Length; i++)
            {
                string candidate = requestedFamilies[i].Trim().Trim('\'', '"');
                if (candidate.Length == 0)
                {
                    continue;
                }

                SKTypeface? customMatch = TryMatchCustomFont(customFonts, candidate, weight, slant, probeCodePoint);
                if (customMatch is not null)
                {
                    return customMatch;
                }

                SKTypeface? matched = TryMatchExactFamily(fontManager, candidate, fontStyle, slant, probeCodePoint, defaultHandle);
                if (matched is not null)
                {
                    return matched;
                }
            }
        }

        // 2. Walk curated platform & script-aware fallback chain (checking custom fonts first).
        string[] fallbackChain = GetFallbackChain(isMonospaceRequest, isDisplayRequest, script);
        for (int i = 0; i < fallbackChain.Length; i++)
        {
            string chainFamily = fallbackChain[i];

            SKTypeface? customMatch = TryMatchCustomFont(customFonts, chainFamily, weight, slant, probeCodePoint);
            if (customMatch is not null)
            {
                return customMatch;
            }

            SKTypeface? matched = TryMatchExactFamily(fontManager, chainFamily, fontStyle, slant, probeCodePoint, defaultHandle);
            if (matched is not null)
            {
                return matched;
            }
        }

        // 3. Character-based fallback via system font manager (probing canonical '中' / 'あ' / '한' when CJK is required).
        if (probeCodePoint != 0)
        {
            SKTypeface? charMatch = fontManager.MatchCharacter(null, fontStyle, null, probeCodePoint);
            if (charMatch is not null)
            {
                return charMatch;
            }
        }

        // 4. Platform default family with requested weight & slant.
        SKTypeface? weightedDefault = fontManager.MatchFamily(null, fontStyle);
        if (weightedDefault is not null)
        {
            return weightedDefault;
        }

        return SKTypeface.Default;
    }

    private SKTypeface ResolveColorEmojiUncached(
        MacFontWeight weight,
        CustomFontEntry[] customFonts,
        IntPtr defaultHandle)
    {
        SKFontManager fontManager = SKFontManager.Default;
        using SKFontStyle style = CreateFontStyle(weight, MacFontSlant.Upright);
        string[] emojiChain = PlatformInfo.IsLinux ? LinuxEmojiChain : WindowsEmojiChain;

        // 1. Walk platform Color Emoji chain (checking custom fonts first) verifying U+1F600 ('😀').
        for (int i = 0; i < emojiChain.Length; i++)
        {
            string chainFamily = emojiChain[i];

            SKTypeface? customMatch = TryMatchCustomFont(
                customFonts,
                chainFamily,
                weight,
                MacFontSlant.Upright,
                CanonicalEmojiProbeCodePoint);
            if (customMatch is not null)
            {
                return customMatch;
            }

            SKTypeface? matched = TryMatchExactFamily(
                fontManager,
                chainFamily,
                style,
                MacFontSlant.Upright,
                CanonicalEmojiProbeCodePoint,
                defaultHandle);
            if (matched is not null)
            {
                return matched;
            }
        }

        // 2. Character-based fallback matching canonical emoji code point U+1F600 ('😀').
        SKTypeface? charMatch = fontManager.MatchCharacter(null, style, null, CanonicalEmojiProbeCodePoint);
        if (charMatch is not null)
        {
            return charMatch;
        }

        // 3. Accept any installed chain family without requiring U+1F600 (e.g., monochrome Symbola / Segoe UI Symbol).
        for (int i = 0; i < emojiChain.Length; i++)
        {
            SKTypeface? matched = TryMatchExactFamily(
                fontManager,
                emojiChain[i],
                style,
                MacFontSlant.Upright,
                requiredCodePoint: 0,
                defaultHandle);
            if (matched is not null)
            {
                return matched;
            }
        }

        // 4. Final fallback to platform default typeface.
        SKTypeface? weightedDefault = fontManager.MatchFamily(null, style);
        if (weightedDefault is not null)
        {
            return weightedDefault;
        }

        return SKTypeface.Default;
    }

    private SKTypeface ResolveCharacterFallback(
        MacFontWeight weight,
        MacFontSlant slant,
        int codePoint,
        SKTypeface fallback)
    {
        var key = new FallbackCharKey(weight, slant, codePoint);

        lock (_sync)
        {
            ThrowIfDisposed();
            if (_charFallbackEntries.TryGetValue(key, out LinkedListNode<FallbackCharEntry>? existingNode))
            {
                PromoteToMostRecentLocked(_charFallbackLru, existingNode);
                return existingNode.Value.Typeface;
            }
        }

        lock (ResolveSync)
        {
            SyncCustomFontsIfNeededUnderResolveSync();

            lock (_sync)
            {
                ThrowIfDisposed();
                if (_charFallbackEntries.TryGetValue(key, out LinkedListNode<FallbackCharEntry>? racedBeforeMatch))
                {
                    PromoteToMostRecentLocked(_charFallbackLru, racedBeforeMatch);
                    return racedBeforeMatch.Value.Typeface;
                }
            }

            // Query system font manager outside _sync so DirectWrite/FontConfig matching never blocks cache hits.
            SKTypeface? matched;
            using (SKFontStyle style = CreateFontStyle(weight, slant))
            {
                matched = SKFontManager.Default.MatchCharacter(null, style, null, codePoint);
            }

            IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;
            SKTypeface? redundantToDispose = null;
            SKTypeface result;

            lock (_sync)
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    redundantToDispose = matched;
                    result = fallback;
                }
                else if (_charFallbackEntries.TryGetValue(key, out LinkedListNode<FallbackCharEntry>? racedNode))
                {
                    PromoteToMostRecentLocked(_charFallbackLru, racedNode);
                    result = racedNode.Value.Typeface;
                    if (matched is not null &&
                        !ReferenceEquals(matched, result) &&
                        matched.Handle != result.Handle &&
                        matched.Handle != defaultHandle &&
                        !_typefaceByHandle.ContainsKey(matched.Handle))
                    {
                        redundantToDispose = matched;
                    }
                }
                else
                {
                    result = matched is not null
                        ? InternTypefaceLocked(matched, verifyCodePoint: codePoint, defaultHandle, out redundantToDispose)
                        : fallback;

                    var node = new LinkedListNode<FallbackCharEntry>(new FallbackCharEntry(key, result));
                    _charFallbackLru.AddFirst(node);
                    _charFallbackEntries[key] = node;

                    while (_charFallbackEntries.Count > _maxCharFallbackEntries && _charFallbackLru.Last is not null)
                    {
                        LinkedListNode<FallbackCharEntry> oldest = _charFallbackLru.Last;
                        _charFallbackLru.RemoveLast();
                        _charFallbackEntries.Remove(oldest.Value.Key);
                        // Do NOT dispose oldest.Value.Typeface here: shared deduplicated typefaces remain
                        // retained in _typefacePool for the lifetime of this cache so callers never hit UAF.
                    }
                }
            }

            DisposeIfUnowned(redundantToDispose, defaultHandle);

            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
            }

            return result;
        }
    }

    private SKTypeface InternTypefaceLocked(
        SKTypeface candidate,
        int verifyCodePoint,
        IntPtr defaultHandle,
        out SKTypeface? redundantToDispose)
    {
        redundantToDispose = null;

        if (candidate.Handle == IntPtr.Zero || candidate.Handle == defaultHandle)
        {
            return SKTypeface.Default ?? candidate;
        }

        if (_typefaceByHandle.TryGetValue(candidate.Handle, out SKTypeface? existingByHandle))
        {
            // Same underlying native SkTypeface* handle is already tracked (including custom fonts; do NOT dispose).
            return existingByHandle;
        }

        string familyName = candidate.FamilyName ?? string.Empty;
        if (familyName.Length > 0)
        {
            var poolKey = new TypefacePoolKey(
                familyName,
                candidate.FontWeight,
                candidate.FontWidth,
                candidate.FontSlant);

            if (_typefacePool.TryGetValue(poolKey, out SKTypeface? pooled) &&
                pooled.Handle != IntPtr.Zero &&
                (verifyCodePoint == 0 || pooled.ContainsGlyph(verifyCodePoint)))
            {
                if (!ReferenceEquals(candidate, pooled) && candidate.Handle != pooled.Handle)
                {
                    redundantToDispose = candidate;
                }

                return pooled;
            }

            if (!_typefacePool.ContainsKey(poolKey))
            {
                _typefacePool[poolKey] = candidate;
            }
        }

        _typefaceByHandle[candidate.Handle] = candidate;
        RegisterGlobalHandle(candidate.Handle);
        return candidate;
    }

    private static void PromoteToMostRecentLocked<T>(LinkedList<T> list, LinkedListNode<T> node)
    {
        if (!ReferenceEquals(list.First, node))
        {
            list.Remove(node);
            list.AddFirst(node);
        }
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
        }
    }

    private SKTypeface? TryMatchExactFamily(
        SKFontManager fontManager,
        string candidate,
        SKFontStyle style,
        MacFontSlant requestedSlant,
        int requiredCodePoint,
        IntPtr defaultHandle)
    {
        SKTypeface? match = fontManager.MatchFamily(candidate, style);
        if (match is null || match.Handle == IntPtr.Zero)
        {
            return null;
        }

        bool nameMatches = IsFamilyMatch(match.FamilyName, candidate);
        bool glyphMatches = requiredCodePoint == 0 || match.ContainsGlyph(requiredCodePoint);

        if (!nameMatches || !glyphMatches)
        {
            // CRITICAL: SkiaSharp deduplicates SkTypeface* handles in its global HandleDictionary,
            // so probing a font already cached in this instance, Shared, or another active cache
            // returns that live managed SKTypeface. NEVER dispose a tracked handle or SKTypeface.Default.
            DisposeIfUnowned(match, defaultHandle);
            return null;
        }

        // CSS Fonts Level 4 slant fallback: if Oblique was requested and OS returned Upright,
        // try Italic (and vice-versa for Italic -> Oblique) before settling on Upright.
        if (requestedSlant != MacFontSlant.Upright && match.FontSlant == SKFontStyleSlant.Upright)
        {
            MacFontSlant alternateSlant = requestedSlant == MacFontSlant.Oblique
                ? MacFontSlant.Italic
                : MacFontSlant.Oblique;

            using SKFontStyle altStyle = CreateFontStyleFromNumericWeight(style.Weight, alternateSlant);
            SKTypeface? altMatch = fontManager.MatchFamily(candidate, altStyle);
            if (altMatch is not null && altMatch.Handle != IntPtr.Zero)
            {
                if (altMatch.Handle != match.Handle &&
                    altMatch.FontSlant != SKFontStyleSlant.Upright &&
                    IsFamilyMatch(altMatch.FamilyName, candidate) &&
                    (requiredCodePoint == 0 || altMatch.ContainsGlyph(requiredCodePoint)))
                {
                    DisposeIfUnowned(match, defaultHandle);
                    return altMatch;
                }

                if (altMatch.Handle != match.Handle)
                {
                    DisposeIfUnowned(altMatch, defaultHandle);
                }
            }
        }

        return match;
    }

    internal static bool IsFamilyMatch(string? resolvedName, string requestedName)
    {
        if (string.IsNullOrWhiteSpace(resolvedName) || string.IsNullOrWhiteSpace(requestedName))
        {
            return false;
        }

        string resolved = resolvedName!.Trim();
        string requested = requestedName.Trim();

        if (string.Equals(resolved, requested, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Allow sub-family matches only at a clean word/hyphen boundary where every trailing
        // token is a recognized optical-size, variable-font, or weight/style variant
        // (e.g., "Segoe UI Variable" -> "Segoe UI Variable Text", "Segoe UI" -> "Segoe UI Semibold").
        // Distinct families such as "Inter" vs "Interstate" or "SF" vs "SF Mono" are rejected.
        if (resolved.Length <= requested.Length ||
            !resolved.StartsWith(requested, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        char boundary = resolved[requested.Length];
        if (boundary != ' ' && boundary != '-')
        {
            return false;
        }

        int pos = requested.Length + 1;
        int tokenCount = 0;
        while (pos < resolved.Length)
        {
            while (pos < resolved.Length && (resolved[pos] == ' ' || resolved[pos] == '-'))
            {
                pos++;
            }

            if (pos >= resolved.Length)
            {
                break;
            }

            int tokenStart = pos;
            while (pos < resolved.Length && resolved[pos] != ' ' && resolved[pos] != '-')
            {
                pos++;
            }

            int tokenLength = pos - tokenStart;
            if (!IsRecognizedFamilyVariantToken(resolved, tokenStart, tokenLength))
            {
                return false;
            }

            tokenCount++;
        }

        return tokenCount > 0;
    }

    internal static SKFontStyleSlant ToSkiaSlant(MacFontSlant slant) => slant switch
    {
        MacFontSlant.Italic => SKFontStyleSlant.Italic,
        MacFontSlant.Oblique => SKFontStyleSlant.Oblique,
        _ => SKFontStyleSlant.Upright
    };

    private static MacFontSlant FromSkiaSlant(SKFontStyleSlant slant) => slant switch
    {
        SKFontStyleSlant.Italic => MacFontSlant.Italic,
        SKFontStyleSlant.Oblique => MacFontSlant.Oblique,
        _ => MacFontSlant.Upright
    };

    private static bool IsRecognizedFamilyVariantToken(string source, int start, int length)
    {
        return EqualsTokenIgnoreCase(source, start, length, "Variable") ||
               EqualsTokenIgnoreCase(source, start, length, "Var") ||
               EqualsTokenIgnoreCase(source, start, length, "VF") ||
               EqualsTokenIgnoreCase(source, start, length, "Text") ||
               EqualsTokenIgnoreCase(source, start, length, "Display") ||
               EqualsTokenIgnoreCase(source, start, length, "Small") ||
               EqualsTokenIgnoreCase(source, start, length, "Caption") ||
               EqualsTokenIgnoreCase(source, start, length, "Subhead") ||
               EqualsTokenIgnoreCase(source, start, length, "Headline") ||
               EqualsTokenIgnoreCase(source, start, length, "Micro") ||
               EqualsTokenIgnoreCase(source, start, length, "Poster") ||
               EqualsTokenIgnoreCase(source, start, length, "Deck") ||
               EqualsTokenIgnoreCase(source, start, length, "Optical") ||
               EqualsTokenIgnoreCase(source, start, length, "Thin") ||
               EqualsTokenIgnoreCase(source, start, length, "Hairline") ||
               EqualsTokenIgnoreCase(source, start, length, "UltraLight") ||
               EqualsTokenIgnoreCase(source, start, length, "ExtraLight") ||
               EqualsTokenIgnoreCase(source, start, length, "Light") ||
               EqualsTokenIgnoreCase(source, start, length, "SemiLight") ||
               EqualsTokenIgnoreCase(source, start, length, "DemiLight") ||
               EqualsTokenIgnoreCase(source, start, length, "Book") ||
               EqualsTokenIgnoreCase(source, start, length, "Regular") ||
               EqualsTokenIgnoreCase(source, start, length, "Normal") ||
               EqualsTokenIgnoreCase(source, start, length, "Roman") ||
               EqualsTokenIgnoreCase(source, start, length, "Medium") ||
               EqualsTokenIgnoreCase(source, start, length, "SemiBold") ||
               EqualsTokenIgnoreCase(source, start, length, "DemiBold") ||
               EqualsTokenIgnoreCase(source, start, length, "Demi") ||
               EqualsTokenIgnoreCase(source, start, length, "Bold") ||
               EqualsTokenIgnoreCase(source, start, length, "ExtraBold") ||
               EqualsTokenIgnoreCase(source, start, length, "UltraBold") ||
               EqualsTokenIgnoreCase(source, start, length, "Heavy") ||
               EqualsTokenIgnoreCase(source, start, length, "Black") ||
               EqualsTokenIgnoreCase(source, start, length, "ExtraBlack") ||
               EqualsTokenIgnoreCase(source, start, length, "UltraBlack") ||
               EqualsTokenIgnoreCase(source, start, length, "Semi") ||
               EqualsTokenIgnoreCase(source, start, length, "Extra") ||
               EqualsTokenIgnoreCase(source, start, length, "Ultra") ||
               EqualsTokenIgnoreCase(source, start, length, "Italic") ||
               EqualsTokenIgnoreCase(source, start, length, "Oblique") ||
               IsOpticalPointSizeToken(source, start, length);
    }

    private static bool EqualsTokenIgnoreCase(string source, int start, int length, string expected) =>
        length == expected.Length &&
        string.Compare(source, start, expected, 0, length, StringComparison.OrdinalIgnoreCase) == 0;

    private static bool IsOpticalPointSizeToken(string source, int start, int length)
    {
        if (length < 3 || length > 5)
        {
            return false;
        }

        char p = source[start + length - 2];
        char t = source[start + length - 1];
        if ((p != 'p' && p != 'P') || (t != 't' && t != 'T'))
        {
            return false;
        }

        for (int i = 0; i < length - 2; i++)
        {
            char c = source[start + i];
            if (c < '0' || c > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static string[] GetFallbackChain(bool isMonospace, bool isDisplay, CjkScript script)
    {
        if (PlatformInfo.IsLinux)
        {
            switch (script)
            {
                case CjkScript.Chinese:
                    return LinuxChineseChain;
                case CjkScript.Japanese:
                    return LinuxJapaneseChain;
                case CjkScript.Korean:
                    return LinuxKoreanChain;
                default:
                    return isMonospace ? LinuxMonoChain : LinuxLatinChain;
            }
        }

        // Default to Windows chain on Windows (and unknown platforms).
        switch (script)
        {
            case CjkScript.Chinese:
                return WindowsChineseChain;
            case CjkScript.Japanese:
                return WindowsJapaneseChain;
            case CjkScript.Korean:
                return WindowsKoreanChain;
            default:
                if (isMonospace)
                {
                    return WindowsMonoChain;
                }

                return isDisplay ? WindowsDisplayChain : WindowsLatinChain;
        }
    }

    private static int GetCanonicalProbeCodePoint(CjkScript script) => script switch
    {
        CjkScript.Chinese => CanonicalChineseProbeCodePoint,
        CjkScript.Japanese => CanonicalJapaneseProbeCodePoint,
        CjkScript.Korean => CanonicalKoreanProbeCodePoint,
        _ => 0
    };

    private static CjkScript ClassifyCodePointCjkScript(int codePoint)
    {
        if (IsKoreanHangulCodePoint(codePoint))
        {
            return CjkScript.Korean;
        }

        if (IsJapaneseKanaCodePoint(codePoint))
        {
            return CjkScript.Japanese;
        }

        if (IsCjkCodePoint(codePoint))
        {
            return CjkScript.Chinese;
        }

        return CjkScript.None;
    }

    private static bool IsDisplayFamily(string family)
    {
        if (family.Length == 0)
        {
            return false;
        }

        return family.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsEmojiFamily(string? familyName)
    {
        if (familyName is null || familyName.Length == 0)
        {
            return false;
        }

        return familyName.IndexOf("Emoji", StringComparison.OrdinalIgnoreCase) >= 0 ||
               familyName.IndexOf("Symbola", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static int ClampWeight(int numericWeight)
    {
        if (numericWeight < 100)
        {
            return 400;
        }

        if (numericWeight > 900)
        {
            return 900;
        }

        return numericWeight;
    }

    private static SKFontStyle CreateFontStyle(MacFontWeight weight, MacFontSlant slant) =>
        CreateFontStyleFromNumericWeight((int)weight, slant);

    private static SKFontStyle CreateFontStyleFromNumericWeight(int numericWeight, MacFontSlant slant) =>
        new(ClampWeight(numericWeight), (int)SKFontStyleWidth.Normal, ToSkiaSlant(slant));

    private static string NormalizeFamilyKey(string? fontFamily)
    {
        if (string.IsNullOrWhiteSpace(fontFamily))
        {
            return string.Empty;
        }

        return fontFamily!.Trim();
    }

    private static bool IsMonospaceFamily(string family)
    {
        if (family.Length == 0)
        {
            return false;
        }

        return family.IndexOf("Mono", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Menlo", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Courier", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void AnalyzeSampleText(
        string? sampleText,
        out CjkScript cjkScript,
        out int sampleCjkCodePoint,
        out int firstOtherScriptCodePoint,
        out int firstEmojiCodePoint,
        out int firstSymbolCodePoint,
        out bool hasLatinLetterOrDigit,
        out bool hasAsciiPrintable,
        out bool hasEmojiPresentationSelector)
    {
        cjkScript = CjkScript.None;
        sampleCjkCodePoint = 0;
        firstOtherScriptCodePoint = 0;
        firstEmojiCodePoint = 0;
        firstSymbolCodePoint = 0;
        hasLatinLetterOrDigit = false;
        hasAsciiPrintable = false;
        hasEmojiPresentationSelector = false;

        if (sampleText is null || sampleText.Length == 0)
        {
            return;
        }

        string text = sampleText;
        int scanLimit = text.Length;
        if (scanLimit > MaxSampleScanChars)
        {
            scanLimit = MaxSampleScanChars;
            if (char.IsHighSurrogate(text[scanLimit - 1]) &&
                scanLimit < text.Length &&
                char.IsLowSurrogate(text[scanLimit]))
            {
                scanLimit++;
            }
        }

        int firstHanCodePoint = 0;
        int firstBmpHanCodePoint = 0;

        for (int i = 0; i < scanLimit; i++)
        {
            int codePoint;
            char ch = text[i];
            if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                codePoint = char.ConvertToUtf32(ch, text[i + 1]);
                i++;
            }
            else
            {
                codePoint = ch;
            }

            if (codePoint == 0xFE0F)
            {
                hasEmojiPresentationSelector = true;
                continue;
            }

            if (IsIgnorableSampleCodePoint(codePoint) || (codePoint <= 0xFFFF && char.IsWhiteSpace(ch)))
            {
                continue;
            }

            // 1. Script-aware CJK detection: Korean Hangul and Japanese Kana take precedence over generic Han
            //    so mixed strings like "日本語のテキスト" or "漢字 한국어" select Japanese/Korean chains cleanly.
            if (IsKoreanHangulCodePoint(codePoint))
            {
                if (cjkScript == CjkScript.None || cjkScript == CjkScript.Chinese)
                {
                    cjkScript = CjkScript.Korean;
                    sampleCjkCodePoint = codePoint;
                    return;
                }

                continue;
            }

            if (IsJapaneseKanaCodePoint(codePoint))
            {
                if (cjkScript == CjkScript.None || cjkScript == CjkScript.Chinese)
                {
                    cjkScript = CjkScript.Japanese;
                    sampleCjkCodePoint = codePoint;
                    return;
                }

                continue;
            }

            if (IsCjkCodePoint(codePoint))
            {
                if (cjkScript == CjkScript.None)
                {
                    cjkScript = CjkScript.Chinese;
                }

                if (firstHanCodePoint == 0)
                {
                    firstHanCodePoint = codePoint;
                }

                if (firstBmpHanCodePoint == 0 && codePoint <= 0xFFFF)
                {
                    firstBmpHanCodePoint = codePoint;
                }

                continue;
            }

            // 2. Basic ASCII printable characters (letters, digits, punctuation).
            if (codePoint >= 0x21 && codePoint <= 0x7E)
            {
                hasAsciiPrintable = true;
                if ((codePoint >= 'A' && codePoint <= 'Z') ||
                    (codePoint >= 'a' && codePoint <= 'z') ||
                    (codePoint >= '0' && codePoint <= '9'))
                {
                    hasLatinLetterOrDigit = true;
                }

                continue;
            }

            // 3. Extended Latin letters (Latin-1 Supplement, Latin Extended-A/B, Latin Extended Additional).
            if (IsExtendedLatinLetter(codePoint))
            {
                hasLatinLetterOrDigit = true;
                continue;
            }

            // 4. Emoji code points (kept distinct so Emoji never promotes over Latin/base text).
            if (IsEmojiCodePoint(codePoint))
            {
                if (firstEmojiCodePoint == 0)
                {
                    firstEmojiCodePoint = codePoint;
                }

                continue;
            }

            // 5. Symbols, UI technical glyphs (e.g., ⌘ ⌥ ⇧), Dingbats, Math, PUA icon ranges.
            if (IsSymbolCodePoint(codePoint))
            {
                if (firstSymbolCodePoint == 0)
                {
                    firstSymbolCodePoint = codePoint;
                }

                continue;
            }

            // 6. Other non-Latin natural scripts (Arabic, Hebrew, Cyrillic, Greek, Devanagari, Thai, etc.).
            if (firstOtherScriptCodePoint == 0 && codePoint > 0x7F)
            {
                firstOtherScriptCodePoint = codePoint;
            }
        }

        if (cjkScript == CjkScript.Chinese)
        {
            sampleCjkCodePoint = firstBmpHanCodePoint != 0 ? firstBmpHanCodePoint : firstHanCodePoint;
        }
    }

    private static bool IsExtendedLatinLetter(int codePoint) =>
        (codePoint >= 0x00C0 && codePoint <= 0x00D6) ||
        (codePoint >= 0x00D8 && codePoint <= 0x00F6) ||
        (codePoint >= 0x00F8 && codePoint <= 0x024F) ||
        (codePoint >= 0x1E00 && codePoint <= 0x1EFF);

    private static bool IsSymbolCodePoint(int codePoint) =>
        (codePoint >= 0x00A1 && codePoint <= 0x00BF) ||
        codePoint == 0x00D7 ||
        codePoint == 0x00F7 ||
        // General punctuation, currency, letterlike, arrows, math, technical (⌘ ⌥ ⇧), box drawing, geometric shapes, dingbats
        (codePoint >= 0x2000 && codePoint <= 0x2BFF) ||
        // Private Use Area (icon fonts / SF Symbols / Nerd Fonts)
        (codePoint >= 0xE000 && codePoint <= 0xF8FF) ||
        // Mathematical Alphanumeric Symbols
        (codePoint >= 0x1D400 && codePoint <= 0x1D7FF) ||
        // Emoji / Pictographs / Extended Symbols
        (codePoint >= 0x1F000 && codePoint <= 0x1FAFF);

    private static bool IsIgnorableSampleCodePoint(int codePoint) =>
        codePoint < 0x20 ||
        (codePoint >= 0x7F && codePoint <= 0xA0) ||
        codePoint == 0x00AD ||
        (codePoint >= 0x200B && codePoint <= 0x200F) ||
        (codePoint >= 0xFE00 && codePoint <= 0xFE0F) ||
        codePoint == 0xFEFF ||
        (codePoint >= 0xE0100 && codePoint <= 0xE01EF);

    private enum CjkScript : byte
    {
        None = 0,
        Chinese = 1,
        Japanese = 2,
        Korean = 3
    }

    private readonly struct CustomFontEntry
    {
        public CustomFontEntry(
            string? aliasFamily,
            string nativeFamily,
            int effectiveWeight,
            MacFontSlant effectiveSlant,
            SKTypeface typeface)
        {
            AliasFamily = aliasFamily;
            NativeFamily = nativeFamily;
            EffectiveWeight = effectiveWeight;
            EffectiveSlant = effectiveSlant;
            Typeface = typeface;
        }

        public string? AliasFamily { get; }
        public string NativeFamily { get; }
        public int EffectiveWeight { get; }
        public MacFontSlant EffectiveSlant { get; }
        public SKTypeface Typeface { get; }
    }

    private readonly struct PrimaryCacheKey : IEquatable<PrimaryCacheKey>
    {
        public PrimaryCacheKey(string family, MacFontWeight weight, MacFontSlant slant, CjkScript script)
        {
            Family = family;
            Weight = weight;
            Slant = slant;
            Script = script;
        }

        public string Family { get; }
        public MacFontWeight Weight { get; }
        public MacFontSlant Slant { get; }
        public CjkScript Script { get; }

        public bool Equals(PrimaryCacheKey other) =>
            Weight == other.Weight &&
            Slant == other.Slant &&
            Script == other.Script &&
            string.Equals(Family, other.Family, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => obj is PrimaryCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(Family);
                hash = (hash * 397) ^ (int)Weight;
                hash = (hash * 397) ^ (int)Slant;
                hash = (hash * 397) ^ (int)Script;
                return hash;
            }
        }
    }

    private readonly struct PrimaryCacheEntry
    {
        public PrimaryCacheEntry(PrimaryCacheKey key, SKTypeface typeface)
        {
            Key = key;
            Typeface = typeface;
        }

        public PrimaryCacheKey Key { get; }
        public SKTypeface Typeface { get; }
    }

    private readonly struct FallbackCharKey : IEquatable<FallbackCharKey>
    {
        public FallbackCharKey(MacFontWeight weight, MacFontSlant slant, int codePoint)
        {
            Weight = weight;
            Slant = slant;
            CodePoint = codePoint;
        }

        public MacFontWeight Weight { get; }
        public MacFontSlant Slant { get; }
        public int CodePoint { get; }

        public bool Equals(FallbackCharKey other) =>
            Weight == other.Weight &&
            Slant == other.Slant &&
            CodePoint == other.CodePoint;

        public override bool Equals(object? obj) => obj is FallbackCharKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Weight;
                hash = (hash * 397) ^ (int)Slant;
                hash = (hash * 397) ^ CodePoint;
                return hash;
            }
        }
    }

    private readonly struct FallbackCharEntry
    {
        public FallbackCharEntry(FallbackCharKey key, SKTypeface typeface)
        {
            Key = key;
            Typeface = typeface;
        }

        public FallbackCharKey Key { get; }
        public SKTypeface Typeface { get; }
    }

    private readonly struct TypefacePoolKey : IEquatable<TypefacePoolKey>
    {
        public TypefacePoolKey(string familyName, int weight, int width, SKFontStyleSlant slant)
        {
            FamilyName = familyName;
            Weight = weight;
            Width = width;
            Slant = slant;
        }

        public string FamilyName { get; }
        public int Weight { get; }
        public int Width { get; }
        public SKFontStyleSlant Slant { get; }

        public bool Equals(TypefacePoolKey other) =>
            Weight == other.Weight &&
            Width == other.Width &&
            Slant == other.Slant &&
            string.Equals(FamilyName, other.FamilyName, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => obj is TypefacePoolKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(FamilyName);
                hash = (hash * 397) ^ Weight;
                hash = (hash * 397) ^ Width;
                hash = (hash * 397) ^ (int)Slant;
                return hash;
            }
        }
    }
}

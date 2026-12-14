using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace MacUI.Sharp.Skia;

/// <summary>
/// HarfBuzz complex-script text shaper powered by <see cref="HarfBuzzSharp.Font"/> and
/// <see cref="SKShaper"/>-compatible metrics, providing OpenType GSUB/GPOS shaping (including
/// kerning and explicit feature tags such as <c>tnum</c>, <c>liga</c>, <c>calt</c>, <c>zero</c>,
/// <c>-kern</c>, <c>+smcp</c>), explicit Unicode BiDi (UAX #9) run direction control, synthetic
/// oblique slant, RTL/Indic/combining-mark/Emoji ZWJ shaping, thread-safe per-typeface shaper,
/// shaped-run, and <see cref="SKTextBlob"/> LRU caching, thread-safe <see cref="HarfBuzzSharp.Buffer"/>
/// pooling, and graceful fallback when native HarfBuzz assets are unavailable.
/// </summary>
public sealed class SkiaHarfBuzzTextShaper : IMacTextShaper, IDisposable
{
    /// <summary>
    /// Default maximum number of cached per-typeface HarfBuzz font shapers kept in memory before LRU eviction.
    /// </summary>
    public const int DefaultMaxCachedShapers = 64;

    /// <summary>
    /// Default maximum number of cached shaped/positioned <see cref="SKTextBlob"/> instances kept before LRU eviction.
    /// </summary>
    public const int DefaultMaxCachedTextBlobs = 512;

    /// <summary>
    /// Maximum text run length eligible for <see cref="SKTextBlob"/> caching (longer editor runs bypass caching).
    /// </summary>
    public const int MaxCachedBlobTextLength = 256;

    /// <summary>
    /// Default maximum number of cached <see cref="MacTextShapingResult"/> shaped-run entries retained before LRU eviction.
    /// </summary>
    public const int DefaultMaxCachedShapedRuns = 1024;

    /// <summary>
    /// Maximum text run length eligible for <see cref="MacTextShapingResult"/> shaped-run caching
    /// (longer runs bypass the cache to avoid evicting hot UI labels).
    /// </summary>
    public const int MaxCachedShapedRunTextLength = 512;

    /// <summary>
    /// Default maximum number of native <see cref="HarfBuzzSharp.Buffer"/> instances kept in the thread-safe buffer pool.
    /// </summary>
    public const int DefaultMaxPooledBuffers = 8;

    private const float GeometryEpsilon = 0.001f;
    private const float HundredthsScale = 100f;
    private const float ThousandthsScale = 1000f;
    private const float MaxQuantizableMetric = 100_000f;
    private const int HarfBuzzFontSizeScale = 512;
    private const float SyntheticObliqueSkewX = -0.22f;
    private const int MaxCachedFeatureSpecs = 128;
    private const int MaxPooledBufferTextLength = 4096;

    private const uint OpenTypeTagLiga = ((uint)'l' << 24) | ((uint)'i' << 16) | ((uint)'g' << 8) | (uint)'a';
    private const uint OpenTypeTagCalt = ((uint)'c' << 24) | ((uint)'a' << 16) | ((uint)'l' << 8) | (uint)'t';

    private static readonly MacTextShapingResult EmptyShapingResult = new(
        advanceWidth: 0f,
        glyphCount: 0,
        containsRtl: false,
        hasComplexEmoji: false,
        hasLigatures: false,
        usedHarfBuzz: false);

    private static readonly object FeatureCacheSync = new();
    private static readonly Dictionary<string, HarfBuzzSharp.Feature[]> ParsedFeatureCache = new(StringComparer.Ordinal);

    private readonly object _cacheSync = new();
    private readonly Dictionary<IntPtr, LinkedListNode<ShaperEntry>> _entries = new();
    private readonly LinkedList<ShaperEntry> _lruList = new();
    private readonly object _blobCacheSync = new();
    private readonly Dictionary<TextBlobCacheKey, LinkedListNode<TextBlobEntry>> _blobEntries = new();
    private readonly LinkedList<TextBlobEntry> _blobLruList = new();
    private readonly object _shapedRunCacheSync = new();
    private readonly Dictionary<ShapedRunCacheKey, LinkedListNode<ShapedRunEntry>> _shapedRunEntries = new();
    private readonly LinkedList<ShapedRunEntry> _shapedRunLruList = new();
    private readonly object _bufferPoolSync = new();
    private readonly HarfBuzzSharp.Buffer?[] _bufferPool;
    private readonly SkiaTypefaceCache _typefaceCache;
    private readonly SkiaTextMeasurer _textMeasurer;
    private readonly int _maxCachedShapers;
    private readonly int _maxCachedTextBlobs;
    private readonly int _maxCachedShapedRuns;
    private readonly bool _isSharedInstance;
    private long _cacheHitCount;
    private long _cacheMissCount;
    private long _shapedRunCacheGeneration;
    private long _bufferPoolGeneration;
    private int _bufferPoolCount;
    private int _nativeUnavailable;
    private bool _disposed;
    private bool _blobsDisposed;
    private bool _shapedRunsDisposed;
    private bool _bufferPoolDisposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaHarfBuzzTextShaper"/> backed by
    /// <see cref="SkiaTypefaceCache.Shared"/>.
    /// </summary>
    public static SkiaHarfBuzzTextShaper Shared { get; } = new(
        SkiaTypefaceCache.Shared,
        DefaultMaxCachedShapers,
        DefaultMaxCachedShapedRuns,
        DefaultMaxPooledBuffers,
        isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaHarfBuzzTextShaper"/> instance.
    /// </summary>
    public SkiaHarfBuzzTextShaper(
        SkiaTypefaceCache? typefaceCache = null,
        int maxCachedShapers = DefaultMaxCachedShapers)
        : this(
            typefaceCache,
            maxCachedShapers,
            DefaultMaxCachedShapedRuns,
            DefaultMaxPooledBuffers,
            isSharedInstance: false)
    {
    }

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaHarfBuzzTextShaper"/> instance with explicit
    /// typeface shaper cache, shaped-run LRU cache, and <see cref="HarfBuzzSharp.Buffer"/> pool limits.
    /// </summary>
    public SkiaHarfBuzzTextShaper(
        SkiaTypefaceCache? typefaceCache,
        int maxCachedShapers,
        int maxCachedShapedRuns,
        int maxPooledBuffers = DefaultMaxPooledBuffers)
        : this(typefaceCache, maxCachedShapers, maxCachedShapedRuns, maxPooledBuffers, isSharedInstance: false)
    {
    }

    private SkiaHarfBuzzTextShaper(
        SkiaTypefaceCache? typefaceCache,
        int maxCachedShapers,
        int maxCachedShapedRuns,
        int maxPooledBuffers,
        bool isSharedInstance)
    {
        if (maxCachedShapers <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCachedShapers),
                "Maximum cached shapers must be at least 1.");
        }

        if (maxCachedShapedRuns <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCachedShapedRuns),
                "Maximum cached shaped runs must be at least 1.");
        }

        if (maxPooledBuffers < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxPooledBuffers),
                "Maximum pooled HarfBuzz buffers cannot be negative.");
        }

        _typefaceCache = typefaceCache ?? SkiaTypefaceCache.Shared;
        _textMeasurer = ReferenceEquals(_typefaceCache, SkiaTypefaceCache.Shared)
            ? SkiaTextMeasurer.Shared
            : new SkiaTextMeasurer(_typefaceCache);
        _maxCachedShapers = maxCachedShapers;
        _maxCachedTextBlobs = DefaultMaxCachedTextBlobs;
        _maxCachedShapedRuns = maxCachedShapedRuns;
        _bufferPool = maxPooledBuffers > 0
            ? new HarfBuzzSharp.Buffer?[maxPooledBuffers]
            : Array.Empty<HarfBuzzSharp.Buffer?>();
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Registers <see cref="Shared"/> as <see cref="MacTextMetrics.TextShaper"/> when no shaper
    /// has been configured yet.
    /// </summary>
    public static void EnsureRegistered()
    {
        MacTextMetrics.TextShaper ??= Shared;
    }

    /// <summary>
    /// Parses a comma-, semicolon-, or whitespace-separated OpenType feature specification
    /// (for example <c>"tnum,liga,zero,-kern,+smcp"</c>, <c>"ss01=2, cv01=1"</c>, or CSS-style
    /// <c>"'tnum' 1, 'kern' 0"</c>) into <see cref="HarfBuzzSharp.Feature"/> values using a
    /// zero-regex, NativeAOT-safe scanner. Invalid tokens are ignored cleanly without throwing.
    /// </summary>
    public static HarfBuzzSharp.Feature[] ParseOpenTypeFeatures(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            return Array.Empty<HarfBuzzSharp.Feature>();
        }

        string text = spec!;
        int len = text.Length;
        int i = 0;
        List<HarfBuzzSharp.Feature>? parsed = null;

        while (i < len)
        {
            while (i < len && IsFeatureDelimiter(text[i]))
            {
                i++;
            }

            if (i >= len)
            {
                break;
            }

            bool hasExplicitPrefix = false;
            uint value = 1u;
            char prefix = text[i];
            if (prefix == '-')
            {
                hasExplicitPrefix = true;
                value = 0u;
                i++;
            }
            else if (prefix == '+')
            {
                hasExplicitPrefix = true;
                value = 1u;
                i++;
            }

            bool quoted = false;
            char quoteChar = '\0';
            if (i < len && (text[i] == '\'' || text[i] == '"'))
            {
                quoted = true;
                quoteChar = text[i];
                i++;
            }

            int tagStart = i;
            int tagEnd;
            if (quoted)
            {
                while (i < len && text[i] != quoteChar && text[i] != ',' && text[i] != ';')
                {
                    i++;
                }

                tagEnd = i;
                if (i < len && text[i] == quoteChar)
                {
                    i++;
                }
                else
                {
                    SkipToNextFeatureToken(text, ref i);
                    continue;
                }
            }
            else
            {
                while (i < len && !IsFeatureDelimiter(text[i]) && text[i] != '=')
                {
                    i++;
                }

                tagEnd = i;
            }

            int tagLen = tagEnd - tagStart;
            bool validTag = tagLen == 4 &&
                            IsValidOpenTypeTagChar(text[tagStart], quoted) &&
                            IsValidOpenTypeTagChar(text[tagStart + 1], quoted) &&
                            IsValidOpenTypeTagChar(text[tagStart + 2], quoted) &&
                            IsValidOpenTypeTagChar(text[tagStart + 3], quoted);

            int afterTag = i;
            while (afterTag < len && (text[afterTag] == ' ' || text[afterTag] == '\t'))
            {
                afterTag++;
            }

            bool validValue = true;
            if (afterTag < len && text[afterTag] == '=')
            {
                i = afterTag + 1;
                while (i < len && (text[i] == ' ' || text[i] == '\t'))
                {
                    i++;
                }

                int valStart = i;
                while (i < len && !IsFeatureDelimiter(text[i]))
                {
                    i++;
                }

                validValue = TryParseFeatureValue(text, valStart, i, allowBooleanWords: true, out value);
            }
            else if (validTag && !hasExplicitPrefix && afterTag > i && afterTag < len &&
                     text[afterTag] != ',' && text[afterTag] != ';' &&
                     text[afterTag] != '\'' && text[afterTag] != '"' &&
                     text[afterTag] != '+' && text[afterTag] != '-')
            {
                int valEnd = afterTag;
                while (valEnd < len && !IsFeatureDelimiter(text[valEnd]) && text[valEnd] != '=')
                {
                    valEnd++;
                }

                bool followedByEquals = valEnd < len && text[valEnd] == '=';
                if (!followedByEquals &&
                    TryParseFeatureValue(text, afterTag, valEnd, allowBooleanWords: false, out uint cssValue))
                {
                    value = cssValue;
                    i = valEnd;
                }
            }
            else if (!validTag)
            {
                SkipToNextFeatureToken(text, ref i);
                continue;
            }

            if (!validTag || !validValue)
            {
                continue;
            }

            uint rawTag = ((uint)text[tagStart] << 24) |
                          ((uint)text[tagStart + 1] << 16) |
                          ((uint)text[tagStart + 2] << 8) |
                          (uint)text[tagStart + 3];
            HarfBuzzSharp.Tag tag = rawTag;

            parsed ??= new List<HarfBuzzSharp.Feature>(4);
            parsed.Add(new HarfBuzzSharp.Feature(tag, value, 0u, uint.MaxValue));
        }

        return parsed is null || parsed.Count == 0
            ? Array.Empty<HarfBuzzSharp.Feature>()
            : parsed.ToArray();
    }

    /// <summary>
    /// Gets a value indicating whether native HarfBuzz shaping is currently available on this host.
    /// </summary>
    public bool IsHarfBuzzAvailable => Volatile.Read(ref _nativeUnavailable) == 0;

    /// <summary>
    /// Gets the number of per-typeface HarfBuzz font shapers currently cached.
    /// </summary>
    public int CachedShaperCount
    {
        get
        {
            lock (_cacheSync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of <see cref="SKTextBlob"/> instances currently cached.
    /// </summary>
    public int CachedTextBlobCount
    {
        get
        {
            lock (_blobCacheSync)
            {
                return _blobEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of <see cref="MacTextShapingResult"/> shaped-run entries currently cached.
    /// </summary>
    public int CachedShapedRunCount
    {
        get
        {
            lock (_shapedRunCacheSync)
            {
                return _shapedRunEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of reusable native <see cref="HarfBuzzSharp.Buffer"/> instances currently pooled.
    /// </summary>
    public int PooledBufferCount
    {
        get
        {
            lock (_bufferPoolSync)
            {
                return _bufferPoolCount;
            }
        }
    }

    /// <summary>
    /// Gets the cumulative number of shaped-run LRU cache hits served by <see cref="Shape(string, MacTextStyle)"/>
    /// and <see cref="ShapeRun"/>.
    /// </summary>
    public long CacheHitCount => Interlocked.Read(ref _cacheHitCount);

    /// <summary>
    /// Gets the cumulative number of shaped-run LRU cache misses (including bypassed runs longer than
    /// <see cref="MaxCachedShapedRunTextLength"/>) recorded by <see cref="Shape(string, MacTextStyle)"/>
    /// and <see cref="ShapeRun"/>.
    /// </summary>
    public long CacheMissCount => Interlocked.Read(ref _cacheMissCount);

    /// <summary>
    /// Resets <see cref="CacheHitCount"/> and <see cref="CacheMissCount"/> diagnostic counters to zero.
    /// </summary>
    public void ResetCacheStatistics()
    {
        Interlocked.Exchange(ref _cacheHitCount, 0L);
        Interlocked.Exchange(ref _cacheMissCount, 0L);
    }

    /// <inheritdoc />
    public bool RequiresComplexShaping(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        AnalyzeText(
            text,
            out bool containsRtl,
            out bool containsComplexScript,
            out bool hasCombiningMark,
            out bool hasComplexEmoji,
            out bool hasProgrammingLigature,
            out bool hasTypographicLigature,
            out _);

        return containsRtl ||
               containsComplexScript ||
               hasCombiningMark ||
               hasComplexEmoji ||
               hasProgrammingLigature ||
               hasTypographicLigature;
    }

    /// <summary>
    /// Determines whether <paramref name="text"/> requires HarfBuzz shaping given an optional
    /// <see cref="MacTextStyle"/> font and OpenType feature context.
    /// </summary>
    public bool RequiresComplexShaping(string text, MacTextStyle? style)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        // Any explicit OpenType feature request (e.g. tnum, liga, calt, zero, -kern, +smcp, -liga)
        // must route through HarfBuzz so GSUB/GPOS features apply to Latin/code runs as well.
        if (style is not null && HasEffectiveOpenTypeFeatures(style.OpenTypeFeatures))
        {
            return true;
        }

        AnalyzeText(
            text,
            out bool containsRtl,
            out bool containsComplexScript,
            out bool hasCombiningMark,
            out bool hasComplexEmoji,
            out bool hasProgrammingLigature,
            out bool hasTypographicLigature,
            out _);

        if (containsRtl ||
            containsComplexScript ||
            hasCombiningMark ||
            hasComplexEmoji ||
            hasProgrammingLigature)
        {
            return true;
        }

        if (hasTypographicLigature)
        {
            return style is null || !IsMonospaceOrCodeFont(style.FontFamily);
        }

        return false;
    }

    /// <inheritdoc />
    public MacTextShapingResult Shape(string text, MacTextStyle style) =>
        ShapeRun(text, style, forceRightToLeft: null);

    /// <summary>
    /// Shapes a single text run using HarfBuzz with optional explicit Unicode BiDi (UAX #9) run
    /// direction, OpenType features (<see cref="MacTextStyle.OpenTypeFeatures"/>), GPOS kerning,
    /// and font-fallback segmentation.
    /// </summary>
    public MacTextShapingResult ShapeRun(
        string text,
        MacTextStyle style,
        bool? forceRightToLeft = null)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text))
        {
            return EmptyShapingResult;
        }

        string normalizedFeatures = NormalizeOpenTypeFeatures(style.OpenTypeFeatures);
        bool cacheable = text.Length <= MaxCachedShapedRunTextLength;
        ShapedRunCacheKey cacheKey = default;
        long lookupGeneration = 0L;

        if (cacheable)
        {
            cacheKey = BuildShapedRunCacheKey(text, style, forceRightToLeft, normalizedFeatures);
            if (TryGetCachedShapedRun(cacheKey, out MacTextShapingResult? cachedResult, out lookupGeneration) &&
                cachedResult is not null)
            {
                Interlocked.Increment(ref _cacheHitCount);
                return cachedResult;
            }
        }

        Interlocked.Increment(ref _cacheMissCount);

        AnalyzeText(
            text,
            out bool containsRtl,
            out bool containsComplexScript,
            out bool hasCombiningMark,
            out bool hasComplexEmoji,
            out bool hasProgrammingLigature,
            out bool hasTypographicLigature,
            out int codePointCount);

        bool isMonospace = IsMonospaceOrCodeFont(style.FontFamily);
        HarfBuzzSharp.Feature[] features = GetCachedOpenTypeFeatures(normalizedFeatures);

        using SkiaFontCache.FontLease primaryLease = _textMeasurer.AcquirePrimaryFont(style, text);
        SKFont primaryFont = primaryLease.Font;
        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(style.LetterSpacing);
        float effectiveSpacing = hasLetterSpacing ? style.LetterSpacing : 0f;

        bool usedHarfBuzz = false;
        float advanceWidth = 0f;
        int glyphCount = 0;

        if (Volatile.Read(ref _nativeUnavailable) == 0)
        {
            if (_textMeasurer.TryGetFallbackRuns(text, primaryFont, style, out List<SkiaTextMeasurer.TextRun>? runs) &&
                runs is not null)
            {
                if (TryShapeMultiRun(
                        text,
                        runs,
                        primaryFont,
                        effectiveSpacing,
                        forceRightToLeft,
                        features,
                        out float multiAdvance,
                        out int multiGlyphs))
                {
                    usedHarfBuzz = true;
                    advanceWidth = multiAdvance;
                    glyphCount = multiGlyphs;
                }
            }
            else if (TryShapeSingleRun(
                         text,
                         primaryFont,
                         forceRightToLeft,
                         features,
                         computePositions: false,
                         out ShapedGlyphRun singleRun) &&
                     singleRun.GlyphCount > 0)
            {
                usedHarfBuzz = true;
                glyphCount = singleRun.GlyphCount;
                advanceWidth = hasLetterSpacing &&
                               glyphCount > 1 &&
                               singleRun.GlyphInfos is not null &&
                               singleRun.GlyphPositions is not null &&
                               singleRun.GlyphInfos.Length == glyphCount &&
                               singleRun.GlyphPositions.Length == glyphCount
                    ? ComputeClusterSpacedAdvanceWidth(
                        singleRun.Width,
                        singleRun.GlyphInfos,
                        singleRun.GlyphPositions,
                        effectiveSpacing,
                        out _)
                    : SanitizeAdvance(singleRun.Width);
            }
        }

        if (!usedHarfBuzz)
        {
            advanceWidth = MeasureFallback(text, primaryFont, style, effectiveSpacing, out glyphCount);
            if (glyphCount <= 0)
            {
                glyphCount = codePointCount;
            }
        }

        bool ligatureExplicitlyDisabled = IsFeatureExplicitlyDisabled(features, OpenTypeTagLiga);
        bool ligatureExplicitlyEnabled = IsFeatureExplicitlyEnabled(features, OpenTypeTagLiga) ||
                                         IsFeatureExplicitlyEnabled(features, OpenTypeTagCalt);

        bool observedLigatureReduction =
            usedHarfBuzz &&
            !hasComplexEmoji &&
            !containsComplexScript &&
            !hasCombiningMark &&
            !containsRtl &&
            glyphCount > 0 &&
            glyphCount < codePointCount;

        bool hasLigatures = !ligatureExplicitlyDisabled &&
                            (hasProgrammingLigature ||
                             ((!isMonospace || ligatureExplicitlyEnabled) && hasTypographicLigature) ||
                             observedLigatureReduction);

        var result = new MacTextShapingResult(
            advanceWidth: Math.Max(0f, advanceWidth),
            glyphCount: Math.Max(0, glyphCount),
            containsRtl: containsRtl || forceRightToLeft == true,
            hasComplexEmoji: hasComplexEmoji,
            hasLigatures: hasLigatures,
            usedHarfBuzz: usedHarfBuzz);

        if (cacheable)
        {
            StoreShapedRunResult(cacheKey, result, lookupGeneration);
        }

        return result;
    }

    /// <summary>
    /// Retrieves or builds a cached HarfBuzz-shaped <see cref="SKTextBlob"/> anchored at origin <c>(0, 0)</c>
    /// and invokes <paramref name="action"/> with the borrowed blob and its horizontal advance width.
    /// The blob's native lifetime is lease-protected so concurrent LRU eviction never disposes it mid-draw.
    /// Callers MUST NOT dispose the supplied <see cref="SKTextBlob"/>.
    /// </summary>
    public bool WithShapedTextBlob(
        string text,
        SKFont font,
        Action<SKTextBlob, float> action,
        float letterSpacing = 0f,
        bool? forceRightToLeft = null,
        string? openTypeFeatures = null,
        MacFontSlant slant = MacFontSlant.Upright)
    {
        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        using TextBlobLease lease = TryAcquireTextBlob(
            text,
            font,
            useHarfBuzz: true,
            letterSpacing: letterSpacing,
            forceRightToLeft: forceRightToLeft,
            openTypeFeatures: openTypeFeatures,
            slant: slant);
        if (!lease.IsValid)
        {
            return false;
        }

        action(lease.Blob!, lease.AdvanceWidth);
        return true;
    }

    /// <summary>
    /// Retrieves or builds a cached HarfBuzz-shaped <see cref="SKTextBlob"/> configured from
    /// <paramref name="style"/> (letter spacing, OpenType features, and synthetic slant) and invokes
    /// <paramref name="action"/> with the lease-protected blob and its horizontal advance width.
    /// Callers MUST NOT dispose the supplied <see cref="SKTextBlob"/>.
    /// </summary>
    public bool WithShapedTextBlob(
        string text,
        SKFont font,
        MacTextStyle style,
        Action<SKTextBlob, float> action,
        bool? forceRightToLeft = null)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        return WithShapedTextBlob(
            text,
            font,
            action,
            letterSpacing: style.LetterSpacing,
            forceRightToLeft: forceRightToLeft,
            openTypeFeatures: style.OpenTypeFeatures,
            slant: style.Slant);
    }

    /// <summary>
    /// Acquires a zero-allocation reference-counted lease for a cached (or uncached when longer than
    /// <see cref="MaxCachedBlobTextLength"/>) <see cref="SKTextBlob"/> anchored at origin <c>(0, 0)</c>.
    /// </summary>
    internal TextBlobLease TryAcquireTextBlob(
        string text,
        SKFont font,
        bool useHarfBuzz,
        float letterSpacing = 0f,
        bool? forceRightToLeft = null,
        string? openTypeFeatures = null,
        MacFontSlant slant = MacFontSlant.Upright)
    {
        if (string.IsNullOrEmpty(text) || font is null)
        {
            return default;
        }

        bool nativeAvailable = Volatile.Read(ref _nativeUnavailable) == 0;
        if (useHarfBuzz && !nativeAvailable)
        {
            return default;
        }

        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
        float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;
        string normalizedFeatures = NormalizeOpenTypeFeatures(openTypeFeatures);
        HarfBuzzSharp.Feature[] features = GetCachedOpenTypeFeatures(normalizedFeatures);
        bool hasOpenTypeFeatures = features.Length > 0;
        bool effectiveUseHarfBuzz = useHarfBuzz ||
                                    (nativeAvailable && (hasOpenTypeFeatures || forceRightToLeft == true));

        if (text.Length > MaxCachedBlobTextLength)
        {
            SKTextBlob? uncached = BuildTextBlob(
                text,
                font,
                effectiveUseHarfBuzz,
                strictHarfBuzz: useHarfBuzz,
                effectiveSpacing,
                forceRightToLeft,
                features,
                slant,
                out float uncachedAdvance);
            return uncached is not null
                ? new TextBlobLease(owner: null, entry: null, uncached, uncachedAdvance)
                : default;
        }

        SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
        IntPtr handle = typeface.Handle;
        if (handle == IntPtr.Zero)
        {
            return default;
        }

        TextBlobCacheKey key = BuildTextBlobKey(
            text,
            handle,
            typeface,
            font,
            effectiveUseHarfBuzz,
            effectiveSpacing,
            forceRightToLeft,
            normalizedFeatures,
            slant);
        SKTextBlob? staleToDispose = null;

        lock (_blobCacheSync)
        {
            if (_blobsDisposed)
            {
                return default;
            }

            if (_blobEntries.TryGetValue(key, out LinkedListNode<TextBlobEntry>? existingNode))
            {
                if (ReferenceEquals(existingNode.Value.Typeface, typeface) &&
                    existingNode.Value.Typeface.Handle == handle)
                {
                    PromoteBlobToMostRecentLocked(existingNode);
                    existingNode.Value.ActiveLeases++;
                    return new TextBlobLease(this, existingNode.Value, existingNode.Value.Blob, existingNode.Value.AdvanceWidth);
                }

                // Stale typeface handle reused after an ephemeral typeface was disposed.
                _blobEntries.Remove(key);
                _blobLruList.Remove(existingNode);
                staleToDispose = MarkBlobEntryEvictedLocked(existingNode.Value);
            }
        }

        staleToDispose?.Dispose();

        // Shape and construct SKTextBlob outside the cache lock.
        SKTextBlob? built = BuildTextBlob(
            text,
            font,
            effectiveUseHarfBuzz,
            strictHarfBuzz: useHarfBuzz,
            effectiveSpacing,
            forceRightToLeft,
            features,
            slant,
            out float builtAdvance);
        if (built is null)
        {
            return default;
        }

        List<SKTextBlob>? evictedBlobs = null;
        SKTextBlob? duplicateToDispose = null;
        TextBlobEntry? resultEntry = null;

        lock (_blobCacheSync)
        {
            if (_blobsDisposed)
            {
                duplicateToDispose = built;
            }
            else if (_blobEntries.TryGetValue(key, out LinkedListNode<TextBlobEntry>? racedNode) &&
                     ReferenceEquals(racedNode.Value.Typeface, typeface) &&
                     racedNode.Value.Typeface.Handle == handle)
            {
                duplicateToDispose = built;
                PromoteBlobToMostRecentLocked(racedNode);
                racedNode.Value.ActiveLeases++;
                resultEntry = racedNode.Value;
            }
            else
            {
                if (_blobEntries.TryGetValue(key, out LinkedListNode<TextBlobEntry>? oldNode))
                {
                    _blobEntries.Remove(key);
                    _blobLruList.Remove(oldNode);
                    SKTextBlob? oldBlob = MarkBlobEntryEvictedLocked(oldNode.Value);
                    if (oldBlob is not null)
                    {
                        evictedBlobs ??= new List<SKTextBlob>();
                        evictedBlobs.Add(oldBlob);
                    }
                }

                var entry = new TextBlobEntry(key, typeface, built, builtAdvance)
                {
                    ActiveLeases = 1
                };
                var node = new LinkedListNode<TextBlobEntry>(entry);
                _blobLruList.AddFirst(node);
                _blobEntries[key] = node;
                resultEntry = entry;

                while (_blobEntries.Count > _maxCachedTextBlobs && _blobLruList.Last is not null)
                {
                    LinkedListNode<TextBlobEntry> oldest = _blobLruList.Last;
                    _blobLruList.RemoveLast();
                    _blobEntries.Remove(oldest.Value.Key);

                    SKTextBlob? evicted = MarkBlobEntryEvictedLocked(oldest.Value);
                    if (evicted is not null)
                    {
                        evictedBlobs ??= new List<SKTextBlob>();
                        evictedBlobs.Add(evicted);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();
        DisposeTextBlobs(evictedBlobs);

        return resultEntry is not null
            ? new TextBlobLease(this, resultEntry, resultEntry.Blob, resultEntry.AdvanceWidth)
            : default;
    }

    /// <summary>
    /// Acquires a reference-counted <see cref="TextBlobLease"/> configured from <paramref name="style"/>
    /// (letter spacing, OpenType features, and synthetic slant) and an optional explicit BiDi direction.
    /// </summary>
    internal TextBlobLease TryAcquireTextBlob(
        string text,
        SKFont font,
        MacTextStyle style,
        bool useHarfBuzz,
        bool? forceRightToLeft = null)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        return TryAcquireTextBlob(
            text,
            font,
            useHarfBuzz,
            letterSpacing: style.LetterSpacing,
            forceRightToLeft: forceRightToLeft,
            openTypeFeatures: style.OpenTypeFeatures,
            slant: style.Slant);
    }

    /// <summary>
    /// Alias of <see cref="TryAcquireTextBlob(string, SKFont, bool, float, System.Nullable{bool}, string, MacFontSlant)"/>
    /// returning a lease-protected cached <see cref="SKTextBlob"/> anchored at origin <c>(0, 0)</c>.
    /// </summary>
    internal TextBlobLease GetOrCreateTextBlob(
        string text,
        SKFont font,
        bool useHarfBuzz,
        float letterSpacing = 0f,
        bool? forceRightToLeft = null,
        string? openTypeFeatures = null,
        MacFontSlant slant = MacFontSlant.Upright) =>
        TryAcquireTextBlob(text, font, useHarfBuzz, letterSpacing, forceRightToLeft, openTypeFeatures, slant);

    /// <summary>
    /// Alias of <see cref="TryAcquireTextBlob(string, SKFont, MacTextStyle, bool, System.Nullable{bool})"/> returning
    /// a lease-protected cached <see cref="SKTextBlob"/> configured from <paramref name="style"/>.
    /// </summary>
    internal TextBlobLease GetOrCreateTextBlob(
        string text,
        SKFont font,
        MacTextStyle style,
        bool useHarfBuzz,
        bool? forceRightToLeft = null) =>
        TryAcquireTextBlob(text, font, style, useHarfBuzz, forceRightToLeft);

    /// <summary>
    /// Shapes <paramref name="text"/> with HarfBuzz using <paramref name="font"/> and builds a
    /// positioned <see cref="SKTextBlob"/> anchored at origin <c>(0, 0)</c> for direct rendering
    /// on <see cref="SKCanvas"/>. Returns <see langword="null"/> if HarfBuzz is unavailable or
    /// shaping cannot produce a valid run.
    /// </summary>
    internal SKTextBlob? TryShapeToTextBlob(
        string text,
        SKFont font,
        out float advanceWidth,
        float letterSpacing = 0f,
        bool? forceRightToLeft = null,
        string? openTypeFeatures = null,
        MacFontSlant slant = MacFontSlant.Upright)
    {
        string normalizedFeatures = NormalizeOpenTypeFeatures(openTypeFeatures);
        HarfBuzzSharp.Feature[] features = GetCachedOpenTypeFeatures(normalizedFeatures);
        return BuildHarfBuzzTextBlob(
            text,
            font,
            letterSpacing,
            forceRightToLeft,
            features,
            slant,
            out advanceWidth);
    }

    /// <summary>
    /// Measures the HarfBuzz-shaped horizontal advance width for a single-typeface run without
    /// allocating an <see cref="SKTextBlob"/>.
    /// </summary>
    internal bool TryMeasureShapedWidth(
        string text,
        SKFont font,
        out float advanceWidth,
        float letterSpacing = 0f,
        bool? forceRightToLeft = null,
        string? openTypeFeatures = null,
        MacFontSlant slant = MacFontSlant.Upright)
    {
        advanceWidth = 0f;
        if (string.IsNullOrEmpty(text) || font is null || Volatile.Read(ref _nativeUnavailable) != 0)
        {
            return false;
        }

        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
        float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;
        string normalizedFeatures = NormalizeOpenTypeFeatures(openTypeFeatures);

        // Fast path: reuse cached shaped advance width if this run is already in the SKTextBlob cache.
        if (text.Length <= MaxCachedBlobTextLength)
        {
            SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
            IntPtr handle = typeface.Handle;
            if (handle != IntPtr.Zero)
            {
                TextBlobCacheKey key = BuildTextBlobKey(
                    text,
                    handle,
                    typeface,
                    font,
                    useHarfBuzz: true,
                    letterSpacing: effectiveSpacing,
                    forceRightToLeft: forceRightToLeft,
                    normalizedOpenTypeFeatures: normalizedFeatures,
                    slant: slant);
                lock (_blobCacheSync)
                {
                    if (!_blobsDisposed &&
                        _blobEntries.TryGetValue(key, out LinkedListNode<TextBlobEntry>? cachedNode) &&
                        ReferenceEquals(cachedNode.Value.Typeface, typeface) &&
                        cachedNode.Value.Typeface.Handle == handle)
                    {
                        PromoteBlobToMostRecentLocked(cachedNode);
                        advanceWidth = cachedNode.Value.AdvanceWidth;
                        return true;
                    }
                }
            }
        }

        HarfBuzzSharp.Feature[] features = GetCachedOpenTypeFeatures(normalizedFeatures);
        if (!TryShapeSingleRun(
                text,
                font,
                forceRightToLeft,
                features,
                computePositions: false,
                out ShapedGlyphRun shaped) ||
            shaped.GlyphCount == 0)
        {
            return false;
        }

        if (hasLetterSpacing &&
            shaped.GlyphCount > 1 &&
            shaped.GlyphInfos is not null &&
            shaped.GlyphPositions is not null &&
            shaped.GlyphInfos.Length == shaped.GlyphCount &&
            shaped.GlyphPositions.Length == shaped.GlyphCount)
        {
            advanceWidth = ComputeClusterSpacedAdvanceWidth(
                shaped.Width,
                shaped.GlyphInfos,
                shaped.GlyphPositions,
                effectiveSpacing,
                out _);
        }
        else
        {
            advanceWidth = SanitizeAdvance(shaped.Width);
        }

        return true;
    }

    /// <summary>
    /// Measures the HarfBuzz-shaped horizontal advance width for a single-typeface run using
    /// <paramref name="style"/> settings (letter spacing, OpenType features, and slant).
    /// </summary>
    internal bool TryMeasureShapedWidth(
        string text,
        SKFont font,
        MacTextStyle style,
        out float advanceWidth,
        bool? forceRightToLeft = null)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        return TryMeasureShapedWidth(
            text,
            font,
            out advanceWidth,
            letterSpacing: style.LetterSpacing,
            forceRightToLeft: forceRightToLeft,
            openTypeFeatures: style.OpenTypeFeatures,
            slant: style.Slant);
    }

    /// <summary>
    /// Clears and disposes all cached HarfBuzz font shapers, <see cref="SKTextBlob"/> instances,
    /// <see cref="MacTextShapingResult"/> shaped-run entries, and pooled <see cref="HarfBuzzSharp.Buffer"/>
    /// instances currently held by this shaper.
    /// </summary>
    public void ClearCache()
    {
        List<HarfBuzzSharp.Font>? fontsToDispose = null;
        List<SKTextBlob>? blobsToDispose = null;
        List<HarfBuzzSharp.Buffer>? buffersToDispose = null;

        lock (_cacheSync)
        {
            if (!_disposed && _entries.Count > 0)
            {
                fontsToDispose = new List<HarfBuzzSharp.Font>(_entries.Count);
                foreach (ShaperEntry entry in _lruList)
                {
                    HarfBuzzSharp.Font? hbFont = MarkEntryEvictedLocked(entry);
                    if (hbFont is not null)
                    {
                        fontsToDispose.Add(hbFont);
                    }
                }

                _entries.Clear();
                _lruList.Clear();
            }
        }

        lock (_blobCacheSync)
        {
            if (!_blobsDisposed && _blobEntries.Count > 0)
            {
                blobsToDispose = new List<SKTextBlob>(_blobEntries.Count);
                foreach (TextBlobEntry entry in _blobLruList)
                {
                    SKTextBlob? blob = MarkBlobEntryEvictedLocked(entry);
                    if (blob is not null)
                    {
                        blobsToDispose.Add(blob);
                    }
                }

                _blobEntries.Clear();
                _blobLruList.Clear();
            }
        }

        lock (_shapedRunCacheSync)
        {
            if (!_shapedRunsDisposed)
            {
                _shapedRunCacheGeneration++;
                if (_shapedRunEntries.Count > 0)
                {
                    _shapedRunEntries.Clear();
                    _shapedRunLruList.Clear();
                }
            }
        }

        lock (_bufferPoolSync)
        {
            if (!_bufferPoolDisposed)
            {
                buffersToDispose = DrainBufferPoolLocked(markDisposed: false);
            }
        }

        DisposeHarfBuzzFonts(fontsToDispose);
        DisposeTextBlobs(blobsToDispose);
        DisposeHarfBuzzBuffers(buffersToDispose);
    }

    /// <summary>
    /// Releases all cached HarfBuzz font shapers, <see cref="SKTextBlob"/> instances, shaped-run
    /// entries, and pooled <see cref="HarfBuzzSharp.Buffer"/> instances owned by this instance.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        List<HarfBuzzSharp.Font>? fontsToDispose = null;
        List<SKTextBlob>? blobsToDispose = null;
        List<HarfBuzzSharp.Buffer>? buffersToDispose = null;

        lock (_cacheSync)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (_lruList.Count > 0)
                {
                    fontsToDispose = new List<HarfBuzzSharp.Font>(_lruList.Count);
                    foreach (ShaperEntry entry in _lruList)
                    {
                        HarfBuzzSharp.Font? hbFont = MarkEntryEvictedLocked(entry);
                        if (hbFont is not null)
                        {
                            fontsToDispose.Add(hbFont);
                        }
                    }
                }

                _entries.Clear();
                _lruList.Clear();
            }
        }

        lock (_blobCacheSync)
        {
            if (!_blobsDisposed)
            {
                _blobsDisposed = true;
                if (_blobLruList.Count > 0)
                {
                    blobsToDispose = new List<SKTextBlob>(_blobLruList.Count);
                    foreach (TextBlobEntry entry in _blobLruList)
                    {
                        SKTextBlob? blob = MarkBlobEntryEvictedLocked(entry);
                        if (blob is not null)
                        {
                            blobsToDispose.Add(blob);
                        }
                    }
                }

                _blobEntries.Clear();
                _blobLruList.Clear();
            }
        }

        lock (_shapedRunCacheSync)
        {
            if (!_shapedRunsDisposed)
            {
                _shapedRunsDisposed = true;
                _shapedRunCacheGeneration++;
                _shapedRunEntries.Clear();
                _shapedRunLruList.Clear();
            }
        }

        lock (_bufferPoolSync)
        {
            if (!_bufferPoolDisposed)
            {
                buffersToDispose = DrainBufferPoolLocked(markDisposed: true);
            }
        }

        DisposeHarfBuzzFonts(fontsToDispose);
        DisposeTextBlobs(blobsToDispose);
        DisposeHarfBuzzBuffers(buffersToDispose);
    }

    private bool TryShapeMultiRun(
        string text,
        List<SkiaTextMeasurer.TextRun> runs,
        SKFont primaryFont,
        float letterSpacing,
        bool? forceRightToLeft,
        HarfBuzzSharp.Feature[] features,
        out float totalAdvanceWidth,
        out int totalGlyphCount)
    {
        totalAdvanceWidth = 0f;
        totalGlyphCount = 0;

        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        for (int r = 0; r < runs.Count; r++)
        {
            SkiaTextMeasurer.TextRun run = runs[r];
            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            SkiaFontCache.FontLease runLease = usePrimary ? default : SkiaTextMeasurer.AcquireFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                if (!TryShapeSingleRun(
                        segment,
                        activeFont,
                        forceRightToLeft,
                        features,
                        computePositions: false,
                        out ShapedGlyphRun runResult) ||
                    runResult.GlyphCount <= 0)
                {
                    return false;
                }

                int runGlyphCount = runResult.GlyphCount;
                float runAdvance = hasLetterSpacing &&
                                   runGlyphCount > 1 &&
                                   runResult.GlyphInfos is not null &&
                                   runResult.GlyphPositions is not null &&
                                   runResult.GlyphInfos.Length == runGlyphCount &&
                                   runResult.GlyphPositions.Length == runGlyphCount
                    ? ComputeClusterSpacedAdvanceWidth(
                        runResult.Width,
                        runResult.GlyphInfos,
                        runResult.GlyphPositions,
                        letterSpacing,
                        out _)
                    : SanitizeAdvance(runResult.Width);

                totalAdvanceWidth += runAdvance;
                if (hasLetterSpacing && r + 1 < runs.Count)
                {
                    totalAdvanceWidth += letterSpacing;
                }

                totalGlyphCount += runGlyphCount;
            }
            finally
            {
                runLease.Dispose();
            }
        }

        totalAdvanceWidth = Math.Max(0f, totalAdvanceWidth);
        return true;
    }

    private bool TryShapeSingleRun(
        string text,
        SKFont font,
        bool? forceRightToLeft,
        HarfBuzzSharp.Feature[]? features,
        bool computePositions,
        out ShapedGlyphRun shaped)
    {
        shaped = default;

        if (string.IsNullOrEmpty(text) || font is null || Volatile.Read(ref _nativeUnavailable) != 0)
        {
            return false;
        }

        SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
        if (typeface is null || typeface.Handle == IntPtr.Zero)
        {
            return false;
        }

        ShaperEntry? entry = AcquireShaperEntry(typeface);
        if (entry is null)
        {
            return false;
        }

        HarfBuzzSharp.Buffer? buffer = null;
        long bufferPoolGeneration = 0L;
        bool canPoolBuffer = text.Length <= MaxPooledBufferTextLength;

        try
        {
            buffer = RentHarfBuzzBuffer(out bufferPoolGeneration);
            buffer.AddUtf16(text, 0, text.Length);

            if (forceRightToLeft.HasValue)
            {
                // Set explicit UAX #9 run direction BEFORE GuessSegmentProperties() so HarfBuzz
                // auto-detects script & language while strictly honoring our BiDi direction.
                buffer.Direction = forceRightToLeft.Value
                    ? HarfBuzzSharp.Direction.RightToLeft
                    : HarfBuzzSharp.Direction.LeftToRight;
            }

            buffer.GuessSegmentProperties();

            if (forceRightToLeft.HasValue)
            {
                HarfBuzzSharp.Direction explicitDirection = forceRightToLeft.Value
                    ? HarfBuzzSharp.Direction.RightToLeft
                    : HarfBuzzSharp.Direction.LeftToRight;
                if (buffer.Direction != explicitDirection)
                {
                    buffer.Direction = explicitDirection;
                }
            }

            HarfBuzzSharp.Feature[] activeFeatures = features ?? Array.Empty<HarfBuzzSharp.Feature>();
            lock (entry.ShapeLock)
            {
                entry.HbFont.Shape(buffer, activeFeatures);
            }

            if (buffer.Length > MaxPooledBufferTextLength)
            {
                canPoolBuffer = false;
            }

            if (buffer.Length <= 0)
            {
                return false;
            }

            HarfBuzzSharp.GlyphInfo[]? glyphInfos = buffer.GlyphInfos;
            HarfBuzzSharp.GlyphPosition[]? glyphPositions = buffer.GlyphPositions;
            if (glyphInfos is null ||
                glyphPositions is null ||
                glyphInfos.Length == 0 ||
                glyphInfos.Length != glyphPositions.Length)
            {
                return false;
            }

            int count = glyphInfos.Length;
            float safeFontSize = font.Size > 0f && !float.IsNaN(font.Size) && !float.IsInfinity(font.Size)
                ? font.Size
                : 13f;
            float fontScaleX = font.ScaleX != 0f && !float.IsNaN(font.ScaleX) && !float.IsInfinity(font.ScaleX)
                ? font.ScaleX
                : 1f;
            float textSizeY = safeFontSize / HarfBuzzFontSizeScale;
            float textSizeX = (safeFontSize * fontScaleX) / HarfBuzzFontSizeScale;

            if (!computePositions)
            {
                float advanceX = 0f;
                for (int i = 0; i < count; i++)
                {
                    advanceX += glyphPositions[i].XAdvance * textSizeX;
                }

                shaped = new ShapedGlyphRun(
                    codepoints: null,
                    points: null,
                    width: SanitizeAdvance(advanceX),
                    glyphCount: count,
                    glyphInfos: glyphInfos,
                    glyphPositions: glyphPositions);
                return true;
            }

            var codepoints = new uint[count];
            var points = new SKPoint[count];
            float xPos = 0f;
            float yPos = 0f;

            for (int i = 0; i < count; i++)
            {
                codepoints[i] = glyphInfos[i].Codepoint;
                HarfBuzzSharp.GlyphPosition pos = glyphPositions[i];
                // HarfBuzz uses +Y up; Skia uses +Y down, so negate YOffset and YAdvance.
                points[i] = new SKPoint(
                    xPos + (pos.XOffset * textSizeX),
                    yPos - (pos.YOffset * textSizeY));

                xPos += pos.XAdvance * textSizeX;
                yPos -= pos.YAdvance * textSizeY;
            }

            shaped = new ShapedGlyphRun(
                codepoints: codepoints,
                points: points,
                width: SanitizeAdvance(xPos),
                glyphCount: count,
                glyphInfos: glyphInfos,
                glyphPositions: glyphPositions);
            return true;
        }
        catch (Exception ex) when (IsNativeHarfBuzzLoadFailure(ex))
        {
            canPoolBuffer = false;
            Volatile.Write(ref _nativeUnavailable, 1);
            return false;
        }
        catch
        {
            canPoolBuffer = false;
            return false;
        }
        finally
        {
            if (buffer is not null)
            {
                ReturnHarfBuzzBuffer(buffer, bufferPoolGeneration, canPoolBuffer);
            }

            ReleaseShaperLease(entry);
        }
    }

    private static HarfBuzzSharp.Font? CreateHarfBuzzFont(SKTypeface typeface)
    {
        SKStreamAsset? stream = typeface.OpenStream(out int ttcIndex);
        if (stream is null)
        {
            return null;
        }

        if (stream.HasLength && stream.Length <= 0)
        {
            stream.Dispose();
            return null;
        }

        try
        {
            HarfBuzzSharp.Blob? blob = stream.ToHarfBuzzBlob();
            if (blob is null)
            {
                stream.Dispose();
                return null;
            }

            // Ownership of stream has transferred to blob's native release delegate.
            stream = null;

            int safeIndex = ttcIndex >= 0 ? ttcIndex : 0;
            using (blob)
            using (var face = new HarfBuzzSharp.Face(blob, safeIndex))
            {
                face.Index = safeIndex;
                if (typeface.UnitsPerEm > 0)
                {
                    face.UnitsPerEm = typeface.UnitsPerEm;
                }

                var hbFont = new HarfBuzzSharp.Font(face);
                try
                {
                    hbFont.SetScale(HarfBuzzFontSizeScale, HarfBuzzFontSizeScale);
                    hbFont.SetFunctionsOpenType();
                    return hbFont;
                }
                catch
                {
                    hbFont.Dispose();
                    throw;
                }
            }
        }
        catch
        {
            stream?.Dispose();
            throw;
        }
    }

    private ShaperEntry? AcquireShaperEntry(SKTypeface typeface)
    {
        IntPtr handle = typeface.Handle;
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        HarfBuzzSharp.Font? staleToDispose = null;

        lock (_cacheSync)
        {
            if (_disposed)
            {
                return null;
            }

            if (_entries.TryGetValue(handle, out LinkedListNode<ShaperEntry>? existingNode))
            {
                if (ReferenceEquals(existingNode.Value.Typeface, typeface) &&
                    existingNode.Value.Typeface.Handle == handle)
                {
                    PromoteToMostRecentLocked(existingNode);
                    existingNode.Value.ActiveLeases++;
                    return existingNode.Value;
                }

                // Stale handle reused after an ephemeral typeface was disposed; evict it cleanly.
                _entries.Remove(handle);
                _lruList.Remove(existingNode);
                staleToDispose = MarkEntryEvictedLocked(existingNode.Value);
            }
        }

        staleToDispose?.Dispose();

        // Construct HarfBuzzSharp.Font outside the cache lock to keep lookups uncontended.
        HarfBuzzSharp.Font? created;
        try
        {
            created = CreateHarfBuzzFont(typeface);
        }
        catch (Exception ex) when (IsNativeHarfBuzzLoadFailure(ex))
        {
            Volatile.Write(ref _nativeUnavailable, 1);
            return null;
        }
        catch
        {
            return null;
        }

        if (created is null)
        {
            return null;
        }

        List<HarfBuzzSharp.Font>? evictedFonts = null;
        HarfBuzzSharp.Font? duplicateToDispose = null;
        ShaperEntry? resultEntry = null;

        lock (_cacheSync)
        {
            if (_disposed)
            {
                duplicateToDispose = created;
            }
            else if (_entries.TryGetValue(handle, out LinkedListNode<ShaperEntry>? racedNode) &&
                     ReferenceEquals(racedNode.Value.Typeface, typeface))
            {
                duplicateToDispose = created;
                PromoteToMostRecentLocked(racedNode);
                racedNode.Value.ActiveLeases++;
                resultEntry = racedNode.Value;
            }
            else
            {
                if (_entries.TryGetValue(handle, out LinkedListNode<ShaperEntry>? oldNode))
                {
                    _entries.Remove(handle);
                    _lruList.Remove(oldNode);
                    HarfBuzzSharp.Font? oldFont = MarkEntryEvictedLocked(oldNode.Value);
                    if (oldFont is not null)
                    {
                        evictedFonts ??= new List<HarfBuzzSharp.Font>();
                        evictedFonts.Add(oldFont);
                    }
                }

                var entry = new ShaperEntry(handle, typeface, created)
                {
                    ActiveLeases = 1
                };
                var node = new LinkedListNode<ShaperEntry>(entry);
                _lruList.AddFirst(node);
                _entries[handle] = node;
                resultEntry = entry;

                while (_entries.Count > _maxCachedShapers && _lruList.Last is not null)
                {
                    LinkedListNode<ShaperEntry> oldest = _lruList.Last;
                    _lruList.RemoveLast();
                    _entries.Remove(oldest.Value.Handle);

                    HarfBuzzSharp.Font? evicted = MarkEntryEvictedLocked(oldest.Value);
                    if (evicted is not null)
                    {
                        evictedFonts ??= new List<HarfBuzzSharp.Font>();
                        evictedFonts.Add(evicted);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();
        DisposeHarfBuzzFonts(evictedFonts);
        return resultEntry;
    }

    private void ReleaseShaperLease(ShaperEntry entry)
    {
        HarfBuzzSharp.Font? toDispose = null;

        lock (_cacheSync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                toDispose = entry.HbFont;
            }
        }

        toDispose?.Dispose();
    }

    private void PromoteToMostRecentLocked(LinkedListNode<ShaperEntry> node)
    {
        if (!ReferenceEquals(_lruList.First, node))
        {
            _lruList.Remove(node);
            _lruList.AddFirst(node);
        }
    }

    private static HarfBuzzSharp.Font? MarkEntryEvictedLocked(ShaperEntry entry)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            return entry.HbFont;
        }

        return null;
    }

    private static void DisposeHarfBuzzFonts(List<HarfBuzzSharp.Font>? fonts)
    {
        if (fonts is null)
        {
            return;
        }

        for (int i = 0; i < fonts.Count; i++)
        {
            fonts[i].Dispose();
        }
    }

    private float MeasureFallback(
        string text,
        SKFont primaryFont,
        MacTextStyle style,
        float letterSpacing,
        out int glyphCount)
    {
        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);

        if (!_textMeasurer.TryGetFallbackRuns(text, primaryFont, style, out List<SkiaTextMeasurer.TextRun>? runs) ||
            runs is null)
        {
            if (hasLetterSpacing)
            {
                float[] widths = primaryFont.GetGlyphWidths(text);
                glyphCount = widths.Length;
                return SkiaTextMeasurer.ComputeGlyphTotalWidth(widths, letterSpacing);
            }

            ushort[] glyphs = primaryFont.GetGlyphs(text);
            glyphCount = glyphs.Length;
            return SanitizeAdvance(primaryFont.MeasureText(text));
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float totalWidth = 0f;
        int totalGlyphs = 0;

        for (int r = 0; r < runs.Count; r++)
        {
            SkiaTextMeasurer.TextRun run = runs[r];
            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            SkiaFontCache.FontLease runLease = usePrimary ? default : SkiaTextMeasurer.AcquireFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                if (hasLetterSpacing)
                {
                    float[] widths = activeFont.GetGlyphWidths(segment);
                    for (int j = 0; j < widths.Length; j++)
                    {
                        totalWidth += widths[j];
                    }

                    if (widths.Length > 1)
                    {
                        totalWidth += (widths.Length - 1) * letterSpacing;
                    }

                    if (r + 1 < runs.Count)
                    {
                        totalWidth += letterSpacing;
                    }

                    totalGlyphs += widths.Length;
                }
                else
                {
                    totalWidth += SanitizeAdvance(activeFont.MeasureText(segment));
                    totalGlyphs += activeFont.GetGlyphs(segment).Length;
                }
            }
            finally
            {
                runLease.Dispose();
            }
        }

        glyphCount = totalGlyphs;
        return Math.Max(0f, totalWidth);
    }

    private static void AnalyzeText(
        string text,
        out bool containsRtl,
        out bool containsComplexScript,
        out bool hasCombiningMark,
        out bool hasComplexEmoji,
        out bool hasProgrammingLigature,
        out bool hasTypographicLigature,
        out int codePointCount)
    {
        containsRtl = false;
        containsComplexScript = false;
        hasCombiningMark = false;
        hasComplexEmoji = false;
        hasProgrammingLigature = false;
        hasTypographicLigature = false;
        codePointCount = 0;

        int len = text.Length;
        for (int i = 0; i < len; i++)
        {
            int charIndex = i;
            char ch = text[i];
            int codePoint;
            if (char.IsHighSurrogate(ch) && i + 1 < len && char.IsLowSurrogate(text[i + 1]))
            {
                codePoint = char.ConvertToUtf32(ch, text[i + 1]);
                i++;
            }
            else
            {
                codePoint = ch;
            }

            codePointCount++;

            if (!containsRtl && IsRtlCodePoint(codePoint))
            {
                containsRtl = true;
            }

            if (!containsComplexScript && IsComplexIndicOrSeaCodePoint(codePoint))
            {
                containsComplexScript = true;
            }

            if (!hasCombiningMark && IsCombiningMarkCodePoint(codePoint, text, charIndex))
            {
                hasCombiningMark = true;
            }

            if (!hasComplexEmoji && IsComplexEmojiCodePoint(codePoint))
            {
                hasComplexEmoji = true;
            }

            if (codePoint < 0x80 && i + 1 < len)
            {
                char next = text[i + 1];

                if (!hasProgrammingLigature)
                {
                    if ((ch == '-' && next == '>') ||
                        (ch == '<' && (next == '-' || next == '=')) ||
                        (ch == '=' && (next == '>' || next == '=')) ||
                        (ch == '!' && next == '=') ||
                        (ch == '>' && next == '=') ||
                        (ch == '&' && next == '&') ||
                        (ch == '|' && next == '|'))
                    {
                        hasProgrammingLigature = true;
                    }
                }

                if (!hasTypographicLigature && ch == 'f' &&
                    (next == 'i' ||
                     next == 'l' ||
                     (next == 'f' && i + 2 < len && (text[i + 2] == 'i' || text[i + 2] == 'l'))))
                {
                    hasTypographicLigature = true;
                }
            }
        }
    }

    private static bool IsRtlCodePoint(int cp) =>
        // Hebrew (0590–05FF, including Hebrew niqqud & cantillation) + Hebrew Presentation Forms (FB1D–FB4F)
        (cp >= 0x0590 && cp <= 0x05FF) ||
        (cp >= 0xFB1D && cp <= 0xFB4F) ||
        // Arabic (0600–06FF, including Arabic harakat) & Arabic Supplement (0750–077F)
        (cp >= 0x0600 && cp <= 0x06FF) ||
        (cp >= 0x0750 && cp <= 0x077F) ||
        // Syriac (0700–074F) & Syriac Supplement (0860–086F)
        (cp >= 0x0700 && cp <= 0x074F) ||
        (cp >= 0x0860 && cp <= 0x086F) ||
        // Thaana (0780–07BF)
        (cp >= 0x0780 && cp <= 0x07BF) ||
        // NKo (07C0–07FF)
        (cp >= 0x07C0 && cp <= 0x07FF) ||
        // Samaritan (0800–083F)
        (cp >= 0x0800 && cp <= 0x083F) ||
        // Mandaic (0840–085F)
        (cp >= 0x0840 && cp <= 0x085F) ||
        // Arabic Extended-B / Extended-A (0870–08FF, includes 08A0–08FF)
        (cp >= 0x0870 && cp <= 0x08FF) ||
        // Arabic Presentation Forms-A (FB50–FDFF) & Forms-B (FE70–FEFE; excludes U+FEFF BOM)
        (cp >= 0xFB50 && cp <= 0xFDFF) ||
        (cp >= 0xFE70 && cp <= 0xFEFE) ||
        // Explicit BiDi RTL control characters (RLM, RLE, RLO, RLI)
        cp == 0x200F ||
        cp == 0x202B ||
        cp == 0x202E ||
        cp == 0x2067;

    private static bool IsComplexIndicOrSeaCodePoint(int cp) =>
        // Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu, Kannada, Malayalam, Sinhala, Thai (0900–0E7F)
        // plus Lao (0E80–0EFF), Tibetan (0F00–0FFF), and Myanmar (1000–109F)
        (cp >= 0x0900 && cp <= 0x109F) ||
        // Khmer (1780–17FF)
        (cp >= 0x1780 && cp <= 0x17FF) ||
        // Vedic Extensions (1CD0–1CFF), Devanagari Extended (A8E0–A8FF), Myanmar Extended-A/B
        (cp >= 0x1CD0 && cp <= 0x1CFF) ||
        (cp >= 0xA8E0 && cp <= 0xA8FF) ||
        (cp >= 0xA9E0 && cp <= 0xA9FF) ||
        (cp >= 0xAA60 && cp <= 0xAA7F);

    private static bool IsCombiningMarkCodePoint(int cp, string text, int utf16Index)
    {
        if (cp < 0x0300)
        {
            return false;
        }

        // Fast-path common combining mark blocks:
        // Combining Diacritical Marks (0300–036F), Hebrew Niqqud/Cantillation (0591–05C7),
        // Arabic Harakat/Tashkil (0610–061A, 064B–065F, 0670, 06D6–06ED),
        // Combining Extended/Supplement/Symbols (1AB0–1AFF, 1DC0–1DFF, 20D0–20FF incl. U+20E3),
        // and Combining Half Marks (FE20–FE2F).
        if ((cp >= 0x0300 && cp <= 0x036F) ||
            (cp >= 0x0591 && cp <= 0x05BD) ||
            cp == 0x05BF ||
            cp == 0x05C1 ||
            cp == 0x05C2 ||
            cp == 0x05C4 ||
            cp == 0x05C5 ||
            cp == 0x05C7 ||
            (cp >= 0x0610 && cp <= 0x061A) ||
            (cp >= 0x064B && cp <= 0x065F) ||
            cp == 0x0670 ||
            (cp >= 0x06D6 && cp <= 0x06DC) ||
            (cp >= 0x06DF && cp <= 0x06E4) ||
            cp == 0x06E7 ||
            cp == 0x06E8 ||
            (cp >= 0x06EA && cp <= 0x06ED) ||
            (cp >= 0x1AB0 && cp <= 0x1AFF) ||
            (cp >= 0x1DC0 && cp <= 0x1DFF) ||
            (cp >= 0x20D0 && cp <= 0x20FF) ||
            (cp >= 0xFE20 && cp <= 0xFE2F))
        {
            return true;
        }

        UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(text, utf16Index);
        return cat == UnicodeCategory.NonSpacingMark ||
               cat == UnicodeCategory.EnclosingMark ||
               cat == UnicodeCategory.SpacingCombiningMark;
    }

    private static bool IsComplexEmojiCodePoint(int cp) =>
        // Emoji ZWJ, Emoji Variation Selector-16, Combining Enclosing Keycap
        cp == 0x200D ||
        cp == 0xFE0F ||
        cp == 0x20E3 ||
        // Fitzpatrick skin-tone modifiers (U+1F3FB..U+1F3FF)
        (cp >= 0x1F3FB && cp <= 0x1F3FF) ||
        // Regional indicator symbols for country flags (U+1F1E6..U+1F1FF)
        (cp >= 0x1F1E6 && cp <= 0x1F1FF) ||
        // Unicode tag characters for subdivision flags (U+E0020..U+E007F)
        (cp >= 0xE0020 && cp <= 0xE007F);

    private static bool IsMonospaceOrCodeFont(string? fontFamily)
    {
        if (string.IsNullOrEmpty(fontFamily))
        {
            return false;
        }

        string family = fontFamily!;
        return family.IndexOf("Mono", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Code", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Menlo", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Courier", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Cascadia", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Fira", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Iosevka", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Hack", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string NormalizeOpenTypeFeatures(string? spec) =>
        string.IsNullOrWhiteSpace(spec) ? string.Empty : spec!.Trim();

    private static bool HasEffectiveOpenTypeFeatures(string? spec)
    {
        string normalized = NormalizeOpenTypeFeatures(spec);
        return normalized.Length > 0 && GetCachedOpenTypeFeatures(normalized).Length > 0;
    }

    private static HarfBuzzSharp.Feature[] GetCachedOpenTypeFeatures(string? normalizedSpec)
    {
        if (string.IsNullOrEmpty(normalizedSpec))
        {
            return Array.Empty<HarfBuzzSharp.Feature>();
        }

        string key = normalizedSpec!;
        lock (FeatureCacheSync)
        {
            if (ParsedFeatureCache.TryGetValue(key, out HarfBuzzSharp.Feature[]? cached))
            {
                return cached;
            }
        }

        HarfBuzzSharp.Feature[] parsed = ParseOpenTypeFeatures(key);

        lock (FeatureCacheSync)
        {
            if (ParsedFeatureCache.TryGetValue(key, out HarfBuzzSharp.Feature[]? raced))
            {
                return raced;
            }

            if (ParsedFeatureCache.Count >= MaxCachedFeatureSpecs)
            {
                ParsedFeatureCache.Clear();
            }

            ParsedFeatureCache[key] = parsed;
            return parsed;
        }
    }

    private static bool IsFeatureExplicitlyDisabled(HarfBuzzSharp.Feature[] features, uint rawTag)
    {
        bool disabled = false;
        for (int i = 0; i < features.Length; i++)
        {
            if ((uint)features[i].Tag == rawTag)
            {
                disabled = features[i].Value == 0u;
            }
        }

        return disabled;
    }

    private static bool IsFeatureExplicitlyEnabled(HarfBuzzSharp.Feature[] features, uint rawTag)
    {
        bool enabled = false;
        for (int i = 0; i < features.Length; i++)
        {
            if ((uint)features[i].Tag == rawTag)
            {
                enabled = features[i].Value != 0u;
            }
        }

        return enabled;
    }

    private static bool IsFeatureDelimiter(char ch) =>
        ch == ',' || ch == ';' || ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n';

    private static bool IsValidOpenTypeTagChar(char ch, bool allowSpace) =>
        allowSpace ? (ch >= 0x20 && ch <= 0x7E) : (ch > 0x20 && ch <= 0x7E);

    private static void SkipToNextFeatureToken(string text, ref int index)
    {
        int len = text.Length;
        while (index < len && !IsFeatureDelimiter(text[index]))
        {
            index++;
        }
    }

    private static bool TryParseFeatureValue(
        string text,
        int start,
        int end,
        bool allowBooleanWords,
        out uint value)
    {
        if (TryParseUnsignedInt(text, start, end, out value))
        {
            return true;
        }

        if (EqualsIgnoreCaseAscii(text, start, end, "on") ||
            (allowBooleanWords && EqualsIgnoreCaseAscii(text, start, end, "true")))
        {
            value = 1u;
            return true;
        }

        if (EqualsIgnoreCaseAscii(text, start, end, "off") ||
            (allowBooleanWords && EqualsIgnoreCaseAscii(text, start, end, "false")))
        {
            value = 0u;
            return true;
        }

        value = 0u;
        return false;
    }

    private static bool TryParseUnsignedInt(string text, int start, int end, out uint value)
    {
        value = 0u;
        if (start >= end)
        {
            return false;
        }

        ulong acc = 0ul;
        for (int p = start; p < end; p++)
        {
            char ch = text[p];
            if (ch < '0' || ch > '9')
            {
                return false;
            }

            acc = (acc * 10ul) + (ulong)(ch - '0');
            if (acc > uint.MaxValue)
            {
                return false;
            }
        }

        value = (uint)acc;
        return true;
    }

    private static bool EqualsIgnoreCaseAscii(string text, int start, int end, string lowerLiteral)
    {
        if (end - start != lowerLiteral.Length)
        {
            return false;
        }

        for (int k = 0; k < lowerLiteral.Length; k++)
        {
            char ch = text[start + k];
            if (ch >= 'A' && ch <= 'Z')
            {
                ch = (char)(ch + 32);
            }

            if (ch != lowerLiteral[k])
            {
                return false;
            }
        }

        return true;
    }

    private static bool NeedsSyntheticOblique(SKFont font, SKTypeface typeface, MacFontSlant slant) =>
        slant != MacFontSlant.Upright &&
        typeface.FontSlant == SKFontStyleSlant.Upright &&
        Math.Abs(font.SkewX) < GeometryEpsilon;

    private static float ResolveEffectiveSkewX(SKFont font, SKTypeface typeface, MacFontSlant slant) =>
        NeedsSyntheticOblique(font, typeface, slant) ? SyntheticObliqueSkewX : font.SkewX;

    private static SKFont? CreateSyntheticObliqueFontIfNeeded(SKFont font, SKTypeface typeface, MacFontSlant slant)
    {
        if (!NeedsSyntheticOblique(font, typeface, slant))
        {
            return null;
        }

        return new SKFont(typeface, font.Size, font.ScaleX, SyntheticObliqueSkewX)
        {
            Edging = font.Edging,
            Subpixel = font.Subpixel,
            Hinting = font.Hinting,
            BaselineSnap = font.BaselineSnap,
            LinearMetrics = font.LinearMetrics,
            Embolden = font.Embolden,
            EmbeddedBitmaps = font.EmbeddedBitmaps,
            ForceAutoHinting = font.ForceAutoHinting
        };
    }

    private static bool IsFiniteNonZeroLetterSpacing(float letterSpacing) =>
        !float.IsNaN(letterSpacing) &&
        !float.IsInfinity(letterSpacing) &&
        Math.Abs(letterSpacing) >= GeometryEpsilon;

    internal static int CountAdvancingClusters(
        HarfBuzzSharp.GlyphInfo[] glyphInfos,
        HarfBuzzSharp.GlyphPosition[] glyphPositions)
    {
        int count = Math.Min(glyphInfos.Length, glyphPositions.Length);
        int advancingClusters = 0;
        int idx = 0;

        while (idx < count)
        {
            uint cluster = glyphInfos[idx].Cluster;
            bool hasAdvance = glyphPositions[idx].XAdvance > 0;
            idx++;

            while (idx < count && glyphInfos[idx].Cluster == cluster)
            {
                if (glyphPositions[idx].XAdvance > 0)
                {
                    hasAdvance = true;
                }

                idx++;
            }

            if (hasAdvance)
            {
                advancingClusters++;
            }
        }

        return advancingClusters;
    }

    internal static float ComputeClusterSpacedAdvanceWidth(
        float rawWidth,
        HarfBuzzSharp.GlyphInfo[] glyphInfos,
        HarfBuzzSharp.GlyphPosition[] glyphPositions,
        float letterSpacing,
        out int advancingClusterCount)
    {
        advancingClusterCount = CountAdvancingClusters(glyphInfos, glyphPositions);
        float sanitized = SanitizeAdvance(rawWidth);
        if (!IsFiniteNonZeroLetterSpacing(letterSpacing) || advancingClusterCount <= 1)
        {
            return sanitized;
        }

        return Math.Max(0f, sanitized + ((advancingClusterCount - 1) * letterSpacing));
    }

    private static float SanitizeAdvance(float width) =>
        float.IsNaN(width) || float.IsInfinity(width) || width < 0f ? 0f : width;

    private static bool IsNativeHarfBuzzLoadFailure(Exception ex)
    {
        Exception? current = ex;
        while (current is not null)
        {
            if (current is DllNotFoundException ||
                current is EntryPointNotFoundException ||
                current is BadImageFormatException)
            {
                return true;
            }

            current = current.InnerException;
        }

        return false;
    }

    private SKTextBlob? BuildTextBlob(
        string text,
        SKFont font,
        bool useHarfBuzz,
        bool strictHarfBuzz,
        float letterSpacing,
        bool? forceRightToLeft,
        HarfBuzzSharp.Feature[] features,
        MacFontSlant slant,
        out float advanceWidth)
    {
        if (useHarfBuzz)
        {
            SKTextBlob? shapedBlob = BuildHarfBuzzTextBlob(
                text,
                font,
                letterSpacing,
                forceRightToLeft,
                features,
                slant,
                out advanceWidth);
            if (shapedBlob is not null || strictHarfBuzz)
            {
                return shapedBlob;
            }
        }

        advanceWidth = 0f;
        if (string.IsNullOrEmpty(text) || font is null)
        {
            return null;
        }

        SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
        using SKFont? syntheticFont = CreateSyntheticObliqueFontIfNeeded(font, typeface, slant);
        SKFont blobFont = syntheticFont ?? font;

        if (Math.Abs(letterSpacing) < GeometryEpsilon)
        {
            SKTextBlob? simpleBlob = SKTextBlob.Create(text, blobFont, SKPoint.Empty);
            if (simpleBlob is null)
            {
                return null;
            }

            advanceWidth = SanitizeAdvance(blobFont.MeasureText(text));
            return simpleBlob;
        }

        float[] widths = blobFont.GetGlyphWidths(text);
        if (widths.Length == 0)
        {
            return null;
        }

        var xPositions = new float[widths.Length];
        float cursor = 0f;
        for (int i = 0; i < widths.Length; i++)
        {
            xPositions[i] = cursor;
            cursor += widths[i] + letterSpacing;
        }

        SKTextBlob? spacedBlob = SKTextBlob.CreateHorizontal(text, blobFont, xPositions, 0f);
        if (spacedBlob is null)
        {
            return null;
        }

        advanceWidth = SkiaTextMeasurer.ComputeGlyphTotalWidth(widths, letterSpacing);
        return spacedBlob;
    }

    private SKTextBlob? BuildHarfBuzzTextBlob(
        string text,
        SKFont font,
        float letterSpacing,
        bool? forceRightToLeft,
        HarfBuzzSharp.Feature[] features,
        MacFontSlant slant,
        out float advanceWidth)
    {
        advanceWidth = 0f;
        if (string.IsNullOrEmpty(text) || font is null || Volatile.Read(ref _nativeUnavailable) != 0)
        {
            return null;
        }

        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
        if (!TryShapeSingleRun(
                text,
                font,
                forceRightToLeft,
                features,
                computePositions: true,
                out ShapedGlyphRun shaped) ||
            shaped.Codepoints is null ||
            shaped.Points is null ||
            shaped.GlyphCount == 0 ||
            shaped.Codepoints.Length != shaped.Points.Length)
        {
            return null;
        }

        int count = shaped.GlyphCount;
        uint[] codepoints = shaped.Codepoints;
        SKPoint[] points = shaped.Points;
        var glyphs = new ushort[count];
        for (int i = 0; i < count; i++)
        {
            glyphs[i] = unchecked((ushort)codepoints[i]);
        }

        SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
        using SKFont? syntheticFont = CreateSyntheticObliqueFontIfNeeded(font, typeface, slant);
        SKFont blobFont = syntheticFont ?? font;

        using var builder = new SKTextBlobBuilder();
        SKPositionedRunBuffer runBuffer = builder.AllocatePositionedRun(blobFont, count);
        runBuffer.SetGlyphs(glyphs);

        if (hasLetterSpacing &&
            count > 1 &&
            shaped.GlyphInfos is not null &&
            shaped.GlyphPositions is not null &&
            shaped.GlyphInfos.Length == count &&
            shaped.GlyphPositions.Length == count)
        {
            // Accumulate inter-cluster tracking only when advancing to a new glyph cluster with
            // positive advance so zero-advance combining marks/diacritics stay anchored to their
            // base glyph and never inflate the total run width.
            var adjustedPoints = new SKPoint[count];
            HarfBuzzSharp.GlyphInfo[] glyphInfos = shaped.GlyphInfos;
            HarfBuzzSharp.GlyphPosition[] glyphPositions = shaped.GlyphPositions;
            float extraOffset = 0f;
            int advancingClusterCount = 0;
            int idx = 0;

            while (idx < count)
            {
                uint cluster = glyphInfos[idx].Cluster;
                int clusterEnd = idx + 1;
                bool clusterHasAdvance = glyphPositions[idx].XAdvance > 0;

                while (clusterEnd < count && glyphInfos[clusterEnd].Cluster == cluster)
                {
                    if (glyphPositions[clusterEnd].XAdvance > 0)
                    {
                        clusterHasAdvance = true;
                    }

                    clusterEnd++;
                }

                if (clusterHasAdvance)
                {
                    if (advancingClusterCount > 0)
                    {
                        extraOffset += letterSpacing;
                    }

                    advancingClusterCount++;
                }

                for (int k = idx; k < clusterEnd; k++)
                {
                    adjustedPoints[k] = new SKPoint(points[k].X + extraOffset, points[k].Y);
                }

                idx = clusterEnd;
            }

            runBuffer.SetPositions(adjustedPoints);
            float extraWidth = advancingClusterCount > 1
                ? (advancingClusterCount - 1) * letterSpacing
                : 0f;
            advanceWidth = Math.Max(0f, SanitizeAdvance(shaped.Width) + extraWidth);
        }
        else
        {
            runBuffer.SetPositions(points);
            advanceWidth = SanitizeAdvance(shaped.Width);
        }

        return builder.Build();
    }

    private static TextBlobCacheKey BuildTextBlobKey(
        string text,
        IntPtr typefaceHandle,
        SKTypeface typeface,
        SKFont font,
        bool useHarfBuzz,
        float letterSpacing,
        bool? forceRightToLeft,
        string normalizedOpenTypeFeatures,
        MacFontSlant slant)
    {
        int sizeQ = Math.Max(1, (int)Math.Round(font.Size * HundredthsScale, MidpointRounding.AwayFromZero));
        int letterSpacingQ = Math.Abs(letterSpacing) < GeometryEpsilon
            ? 0
            : (int)Math.Round(letterSpacing * HundredthsScale, MidpointRounding.AwayFromZero);

        float effectiveSkewX = ResolveEffectiveSkewX(font, typeface, slant);
        int skewXQ = Math.Abs(effectiveSkewX) < GeometryEpsilon
            ? 0
            : (int)Math.Round(effectiveSkewX * HundredthsScale, MidpointRounding.AwayFromZero);

        byte flags = (byte)((font.Subpixel ? 1 : 0) |
                            (font.BaselineSnap ? 2 : 0) |
                            (useHarfBuzz ? 4 : 0) |
                            (((int)font.Edging & 0x3) << 3) |
                            (((int)font.Hinting & 0x3) << 5));

        sbyte biDiDirection = forceRightToLeft.HasValue
            ? (forceRightToLeft.Value ? (sbyte)1 : (sbyte)0)
            : (sbyte)-1;

        return new TextBlobCacheKey(
            text,
            typefaceHandle,
            sizeQ,
            letterSpacingQ,
            flags,
            slant,
            skewXQ,
            biDiDirection,
            normalizedOpenTypeFeatures);
    }

    private void ReleaseBlobLease(TextBlobEntry entry)
    {
        SKTextBlob? toDispose = null;

        lock (_blobCacheSync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                toDispose = entry.Blob;
            }
        }

        toDispose?.Dispose();
    }

    private void PromoteBlobToMostRecentLocked(LinkedListNode<TextBlobEntry> node)
    {
        if (!ReferenceEquals(_blobLruList.First, node))
        {
            _blobLruList.Remove(node);
            _blobLruList.AddFirst(node);
        }
    }

    private static SKTextBlob? MarkBlobEntryEvictedLocked(TextBlobEntry entry)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            return entry.Blob;
        }

        return null;
    }

    private static void DisposeTextBlobs(List<SKTextBlob>? blobs)
    {
        if (blobs is null)
        {
            return;
        }

        for (int i = 0; i < blobs.Count; i++)
        {
            blobs[i].Dispose();
        }
    }

    private static ShapedRunCacheKey BuildShapedRunCacheKey(
        string text,
        MacTextStyle style,
        bool? forceRightToLeft,
        string normalizedOpenTypeFeatures)
    {
        float safeSize = style.FontSize > 0f && !float.IsNaN(style.FontSize) && !float.IsInfinity(style.FontSize)
            ? style.FontSize
            : 13f;
        float clampedSize = safeSize > MaxQuantizableMetric ? MaxQuantizableMetric : safeSize;
        int fontSizeThousandths = Math.Max(
            1,
            (int)Math.Round(clampedSize * ThousandthsScale, MidpointRounding.AwayFromZero));

        int letterSpacingThousandths;
        if (!IsFiniteNonZeroLetterSpacing(style.LetterSpacing))
        {
            letterSpacingThousandths = 0;
        }
        else
        {
            float clampedSpacing = style.LetterSpacing;
            if (clampedSpacing > MaxQuantizableMetric)
            {
                clampedSpacing = MaxQuantizableMetric;
            }
            else if (clampedSpacing < -MaxQuantizableMetric)
            {
                clampedSpacing = -MaxQuantizableMetric;
            }

            letterSpacingThousandths = (int)Math.Round(
                clampedSpacing * ThousandthsScale,
                MidpointRounding.AwayFromZero);
        }

        sbyte biDiDirection = forceRightToLeft.HasValue
            ? (forceRightToLeft.Value ? (sbyte)1 : (sbyte)0)
            : (sbyte)-1;

        return new ShapedRunCacheKey(
            text: text,
            fontFamily: style.FontFamily ?? string.Empty,
            fontSizeThousandths: fontSizeThousandths,
            weight: style.Weight,
            slant: style.Slant,
            letterSpacingThousandths: letterSpacingThousandths,
            flowDirection: style.FlowDirection,
            biDiDirection: biDiDirection,
            renderingMode: MacTextMetrics.TextRenderingMode,
            fontRegistryRevision: MacFontRegistry.Revision,
            openTypeFeatures: normalizedOpenTypeFeatures);
    }

    private bool TryGetCachedShapedRun(
        ShapedRunCacheKey key,
        out MacTextShapingResult? result,
        out long generation)
    {
        lock (_shapedRunCacheSync)
        {
            generation = _shapedRunCacheGeneration;
            if (_shapedRunsDisposed)
            {
                result = null;
                return false;
            }

            if (_shapedRunEntries.TryGetValue(key, out LinkedListNode<ShapedRunEntry>? existingNode))
            {
                PromoteShapedRunToMostRecentLocked(existingNode);
                result = existingNode.Value.Result;
                return true;
            }
        }

        result = null;
        return false;
    }

    private void StoreShapedRunResult(
        ShapedRunCacheKey key,
        MacTextShapingResult result,
        long expectedGeneration)
    {
        lock (_shapedRunCacheSync)
        {
            if (_shapedRunsDisposed || _shapedRunCacheGeneration != expectedGeneration)
            {
                return;
            }

            if (_shapedRunEntries.TryGetValue(key, out LinkedListNode<ShapedRunEntry>? existingNode))
            {
                existingNode.Value = new ShapedRunEntry(key, result);
                PromoteShapedRunToMostRecentLocked(existingNode);
                return;
            }

            var node = new LinkedListNode<ShapedRunEntry>(new ShapedRunEntry(key, result));
            _shapedRunLruList.AddFirst(node);
            _shapedRunEntries[key] = node;

            while (_shapedRunEntries.Count > _maxCachedShapedRuns && _shapedRunLruList.Last is not null)
            {
                LinkedListNode<ShapedRunEntry> oldest = _shapedRunLruList.Last;
                _shapedRunLruList.RemoveLast();
                _shapedRunEntries.Remove(oldest.Value.Key);
            }
        }
    }

    private void PromoteShapedRunToMostRecentLocked(LinkedListNode<ShapedRunEntry> node)
    {
        if (!ReferenceEquals(_shapedRunLruList.First, node))
        {
            _shapedRunLruList.Remove(node);
            _shapedRunLruList.AddFirst(node);
        }
    }

    private HarfBuzzSharp.Buffer RentHarfBuzzBuffer(out long poolGeneration)
    {
        if (_bufferPool.Length > 0)
        {
            lock (_bufferPoolSync)
            {
                poolGeneration = _bufferPoolGeneration;
                if (!_bufferPoolDisposed && _bufferPoolCount > 0)
                {
                    int index = --_bufferPoolCount;
                    HarfBuzzSharp.Buffer? pooled = _bufferPool[index];
                    _bufferPool[index] = null;
                    if (pooled is not null)
                    {
                        return pooled;
                    }
                }
            }
        }
        else
        {
            poolGeneration = 0L;
        }

        return new HarfBuzzSharp.Buffer();
    }

    private void ReturnHarfBuzzBuffer(HarfBuzzSharp.Buffer buffer, long poolGeneration, bool canPool)
    {
        if (!canPool || _bufferPool.Length == 0 || buffer.Handle == IntPtr.Zero)
        {
            buffer.Dispose();
            return;
        }

        // Clear content, length, direction, script, and language via ClearContents(), then invoke
        // Reset() to restore buffer flags, cluster level, replacement codepoint, and unicode
        // functions to pristine newly-created defaults while retaining native buffer capacity.
        try
        {
            buffer.ClearContents();
            buffer.Reset();
        }
        catch
        {
            buffer.Dispose();
            return;
        }

        bool returned = false;
        lock (_bufferPoolSync)
        {
            if (!_bufferPoolDisposed &&
                _bufferPoolGeneration == poolGeneration &&
                _bufferPoolCount < _bufferPool.Length)
            {
                _bufferPool[_bufferPoolCount++] = buffer;
                returned = true;
            }
        }

        if (!returned)
        {
            buffer.Dispose();
        }
    }

    private List<HarfBuzzSharp.Buffer>? DrainBufferPoolLocked(bool markDisposed)
    {
        if (markDisposed)
        {
            _bufferPoolDisposed = true;
        }

        _bufferPoolGeneration++;

        if (_bufferPoolCount == 0)
        {
            return null;
        }

        var drained = new List<HarfBuzzSharp.Buffer>(_bufferPoolCount);
        for (int i = 0; i < _bufferPoolCount; i++)
        {
            HarfBuzzSharp.Buffer? buffer = _bufferPool[i];
            _bufferPool[i] = null;
            if (buffer is not null)
            {
                drained.Add(buffer);
            }
        }

        _bufferPoolCount = 0;
        return drained;
    }

    private static void DisposeHarfBuzzBuffers(List<HarfBuzzSharp.Buffer>? buffers)
    {
        if (buffers is null)
        {
            return;
        }

        for (int i = 0; i < buffers.Count; i++)
        {
            buffers[i].Dispose();
        }
    }

    private readonly struct ShapedRunCacheKey : IEquatable<ShapedRunCacheKey>
    {
        public ShapedRunCacheKey(
            string text,
            string fontFamily,
            int fontSizeThousandths,
            MacFontWeight weight,
            MacFontSlant slant,
            int letterSpacingThousandths,
            MacFlowDirection flowDirection,
            sbyte biDiDirection,
            MacTextRenderingMode renderingMode,
            int fontRegistryRevision,
            string openTypeFeatures)
        {
            Text = text ?? string.Empty;
            FontFamily = fontFamily ?? string.Empty;
            FontSizeThousandths = fontSizeThousandths;
            Weight = weight;
            Slant = slant;
            LetterSpacingThousandths = letterSpacingThousandths;
            FlowDirection = flowDirection;
            BiDiDirection = biDiDirection;
            RenderingMode = renderingMode;
            FontRegistryRevision = fontRegistryRevision;
            OpenTypeFeatures = openTypeFeatures ?? string.Empty;
        }

        public string Text { get; }
        public string FontFamily { get; }
        public int FontSizeThousandths { get; }
        public MacFontWeight Weight { get; }
        public MacFontSlant Slant { get; }
        public int LetterSpacingThousandths { get; }
        public MacFlowDirection FlowDirection { get; }
        public sbyte BiDiDirection { get; }
        public MacTextRenderingMode RenderingMode { get; }
        public int FontRegistryRevision { get; }
        public string OpenTypeFeatures { get; }

        public bool Equals(ShapedRunCacheKey other) =>
            FontSizeThousandths == other.FontSizeThousandths &&
            Weight == other.Weight &&
            Slant == other.Slant &&
            LetterSpacingThousandths == other.LetterSpacingThousandths &&
            FlowDirection == other.FlowDirection &&
            BiDiDirection == other.BiDiDirection &&
            RenderingMode == other.RenderingMode &&
            FontRegistryRevision == other.FontRegistryRevision &&
            string.Equals(Text, other.Text, StringComparison.Ordinal) &&
            string.Equals(FontFamily, other.FontFamily, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(OpenTypeFeatures, other.OpenTypeFeatures, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ShapedRunCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Text);
                hash = (hash * 31) + StringComparer.OrdinalIgnoreCase.GetHashCode(FontFamily);
                hash = (hash * 31) + FontSizeThousandths;
                hash = (hash * 31) + (int)Weight;
                hash = (hash * 31) + (int)Slant;
                hash = (hash * 31) + LetterSpacingThousandths;
                hash = (hash * 31) + (int)FlowDirection;
                hash = (hash * 31) + BiDiDirection;
                hash = (hash * 31) + (int)RenderingMode;
                hash = (hash * 31) + FontRegistryRevision;
                if (OpenTypeFeatures.Length > 0)
                {
                    hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(OpenTypeFeatures);
                }

                return hash;
            }
        }
    }

    private readonly struct ShapedRunEntry
    {
        public ShapedRunEntry(ShapedRunCacheKey key, MacTextShapingResult result)
        {
            Key = key;
            Result = result;
        }

        public ShapedRunCacheKey Key { get; }
        public MacTextShapingResult Result { get; }
    }

    private readonly struct ShapedGlyphRun
    {
        public ShapedGlyphRun(
            uint[]? codepoints,
            SKPoint[]? points,
            float width,
            int glyphCount,
            HarfBuzzSharp.GlyphInfo[]? glyphInfos,
            HarfBuzzSharp.GlyphPosition[]? glyphPositions)
        {
            Codepoints = codepoints;
            Points = points;
            Width = width;
            GlyphCount = glyphCount;
            GlyphInfos = glyphInfos;
            GlyphPositions = glyphPositions;
        }

        public uint[]? Codepoints { get; }
        public SKPoint[]? Points { get; }
        public float Width { get; }
        public int GlyphCount { get; }
        public HarfBuzzSharp.GlyphInfo[]? GlyphInfos { get; }
        public HarfBuzzSharp.GlyphPosition[]? GlyphPositions { get; }
    }

    internal readonly struct TextBlobLease : IDisposable
    {
        private readonly SkiaHarfBuzzTextShaper? _owner;
        private readonly TextBlobEntry? _entry;
        private readonly SKTextBlob? _blob;

        public TextBlobLease(SkiaHarfBuzzTextShaper? owner, TextBlobEntry? entry, SKTextBlob? blob, float advanceWidth)
        {
            _owner = owner;
            _entry = entry;
            _blob = blob;
            AdvanceWidth = advanceWidth;
        }

        public bool IsValid => _blob is not null;
        public SKTextBlob? Blob => _blob;
        public float AdvanceWidth { get; }

        public void Dispose()
        {
            if (_owner is not null && _entry is not null)
            {
                _owner.ReleaseBlobLease(_entry);
            }
            else if (_owner is null && _blob is not null)
            {
                _blob.Dispose();
            }
        }
    }

    internal readonly struct TextBlobCacheKey : IEquatable<TextBlobCacheKey>
    {
        public TextBlobCacheKey(
            string text,
            IntPtr typefaceHandle,
            int fontSizeHundredths,
            int letterSpacingHundredths,
            byte fontFlags,
            MacFontSlant slant = MacFontSlant.Upright,
            int skewXHundredths = 0,
            sbyte biDiDirection = -1,
            string? openTypeFeatures = null)
        {
            Text = text;
            TypefaceHandle = typefaceHandle;
            FontSizeHundredths = fontSizeHundredths;
            LetterSpacingHundredths = letterSpacingHundredths;
            FontFlags = fontFlags;
            Slant = slant;
            SkewXHundredths = skewXHundredths;
            BiDiDirection = biDiDirection;
            OpenTypeFeatures = openTypeFeatures ?? string.Empty;
        }

        public string Text { get; }
        public IntPtr TypefaceHandle { get; }
        public int FontSizeHundredths { get; }
        public int LetterSpacingHundredths { get; }
        public byte FontFlags { get; }
        public MacFontSlant Slant { get; }
        public int SkewXHundredths { get; }
        public sbyte BiDiDirection { get; }
        public string OpenTypeFeatures { get; }

        public bool Equals(TextBlobCacheKey other) =>
            TypefaceHandle == other.TypefaceHandle &&
            FontSizeHundredths == other.FontSizeHundredths &&
            LetterSpacingHundredths == other.LetterSpacingHundredths &&
            FontFlags == other.FontFlags &&
            Slant == other.Slant &&
            SkewXHundredths == other.SkewXHundredths &&
            BiDiDirection == other.BiDiDirection &&
            string.Equals(Text, other.Text, StringComparison.Ordinal) &&
            string.Equals(OpenTypeFeatures, other.OpenTypeFeatures, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is TextBlobCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Text);
                hash = (hash * 31) + TypefaceHandle.GetHashCode();
                hash = (hash * 31) + FontSizeHundredths;
                hash = (hash * 31) + LetterSpacingHundredths;
                hash = (hash * 31) + FontFlags;
                hash = (hash * 31) + (int)Slant;
                hash = (hash * 31) + SkewXHundredths;
                hash = (hash * 31) + BiDiDirection;
                if (OpenTypeFeatures.Length > 0)
                {
                    hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(OpenTypeFeatures);
                }

                return hash;
            }
        }
    }

    internal sealed class TextBlobEntry
    {
        public TextBlobEntry(TextBlobCacheKey key, SKTypeface typeface, SKTextBlob blob, float advanceWidth)
        {
            Key = key;
            Typeface = typeface;
            Blob = blob;
            AdvanceWidth = advanceWidth;
        }

        public TextBlobCacheKey Key { get; }
        public SKTypeface Typeface { get; }
        public SKTextBlob Blob { get; }
        public float AdvanceWidth { get; }
        public int ActiveLeases { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }

    private sealed class ShaperEntry
    {
        public ShaperEntry(IntPtr handle, SKTypeface typeface, HarfBuzzSharp.Font hbFont)
        {
            Handle = handle;
            Typeface = typeface;
            HbFont = hbFont;
            ShapeLock = new object();
        }

        public IntPtr Handle { get; }
        public SKTypeface Typeface { get; }
        public HarfBuzzSharp.Font HbFont { get; }
        public object ShapeLock { get; }
        public int ActiveLeases { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }
}

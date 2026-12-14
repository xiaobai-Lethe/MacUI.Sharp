#if NET8_0_OR_GREATER
using System.Buffers;
#endif
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Real SkiaSharp <see cref="SKFont"/> implementation of <see cref="IMacTextMeasurer"/> providing
/// exact Latin, CJK, and mixed-script text measurement, caret hit-testing, and multi-line wrapping
/// matching <see cref="SkiaMacCanvas"/> rendering.
/// </summary>
public sealed class SkiaTextMeasurer : IMacTextMeasurer
{
    /// <summary>
    /// Default maximum number of cached <see cref="Measure"/> results retained before LRU eviction.
    /// </summary>
    public const int DefaultMaxMeasureCacheEntries = 512;

    /// <summary>
    /// Default maximum number of cached wrapped line arrays retained before LRU eviction.
    /// </summary>
    public const int DefaultMaxLayoutCacheEntries = 512;

    /// <summary>
    /// Default maximum number of cached single-line width entries retained before LRU eviction.
    /// </summary>
    public const int DefaultMaxSingleLineWidthCacheEntries = 1024;

    /// <summary>
    /// Default maximum number of cached per-line caret cluster geometries retained before LRU eviction.
    /// </summary>
    public const int DefaultMaxCaretGeometryCacheEntries = 256;

    /// <summary>
    /// Maximum string length eligible for measurement, line-layout, single-line width, and caret-cluster
    /// caching (longer strings such as massive unbroken documents bypass the cache while paragraphs up to
    /// 4096 characters remain cached under a bounded total character budget).
    /// </summary>
    public const int MaxCachedTextLength = 4096;

    /// <summary>
    /// Default maximum cumulative UTF-16 character budget retained across LRU cache entries in the
    /// measurement, line-layout, and single-line width caches (512K characters).
    /// </summary>
    public const int DefaultMaxCachedCharacters = 512 * 1024;

    /// <summary>
    /// Default maximum cumulative UTF-16 character budget retained across LRU entries in the
    /// per-line caret cluster geometry cache (256K characters).
    /// </summary>
    public const int DefaultMaxCaretGeometryCachedCharacters = 256 * 1024;

    private const string Ellipsis = "\u2026";
    private const float GeometryEpsilon = 0.001f;
    private const float FloatMatchEpsilon = 0.0001f;
    private const float HundredthsScale = 100f;
    private const float MaxQuantizableWidth = 10_000_000f;
    private const int StackAllocGlyphThreshold = 256;
    private const float HarfBuzzFontSizeScale = 512f;
    private const int MaxHitTestShapers = 32;
    private const int MaxEntriesPerLayoutBucket = 8;
    internal const float SyntheticObliqueSkewX = -0.22f;

    private static readonly string[] EmptySingleLine = { string.Empty };
    private static readonly HitTestShaperPool SharedHitTestShapers = new(MaxHitTestShapers);

    private readonly SkiaTypefaceCache _typefaceCache;

    private readonly object _measureCacheSync = new();
    private readonly Dictionary<MeasureCacheKey, LinkedListNode<MeasureCacheEntry>> _measureEntries = new();
    private readonly LinkedList<MeasureCacheEntry> _measureLru = new();
    private long _measureTotalChars;

    private readonly object _layoutCacheSync = new();
    private readonly Dictionary<LayoutBaseKey, List<LinkedListNode<LayoutCacheEntry>>> _layoutBuckets = new();
    private readonly LinkedList<LayoutCacheEntry> _layoutLru = new();
    private long _layoutTotalChars;

    private readonly object _singleLineWidthCacheSync = new();
    private readonly Dictionary<SingleLineWidthCacheKey, LinkedListNode<SingleLineWidthCacheEntry>> _singleLineWidthEntries = new();
    private readonly LinkedList<SingleLineWidthCacheEntry> _singleLineWidthLru = new();
    private long _singleLineWidthTotalChars;

    private readonly object _caretGeometryCacheSync = new();
    private readonly Dictionary<CaretGeometryCacheKey, LinkedListNode<CaretGeometryCacheEntry>> _caretGeometryEntries = new();
    private readonly LinkedList<CaretGeometryCacheEntry> _caretGeometryLru = new();
    private long _caretGeometryTotalChars;

    private long _measureCacheHits;
    private long _measureCacheMisses;
    private long _layoutCacheHits;
    private long _layoutCacheMisses;
    private long _singleLineWidthCacheHits;
    private long _singleLineWidthCacheMisses;
    private long _caretGeometryCacheHits;
    private long _caretGeometryCacheMisses;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaTextMeasurer"/> backed by
    /// <see cref="SkiaTypefaceCache.Shared"/>.
    /// </summary>
    public static SkiaTextMeasurer Shared { get; } = new(SkiaTypefaceCache.Shared);

    /// <summary>
    /// Initializes a new <see cref="SkiaTextMeasurer"/> backed by <paramref name="typefaceCache"/>
    /// (defaults to <see cref="SkiaTypefaceCache.Shared"/>).
    /// </summary>
    public SkiaTextMeasurer(SkiaTypefaceCache? typefaceCache = null)
    {
        _typefaceCache = typefaceCache ?? SkiaTypefaceCache.Shared;
    }

    /// <summary>
    /// Gets the number of <see cref="Measure"/> results currently cached.
    /// </summary>
    public int MeasureCacheCount
    {
        get
        {
            lock (_measureCacheSync)
            {
                return _measureEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of wrapped line-layout arrays currently cached.
    /// </summary>
    public int LayoutCacheCount
    {
        get
        {
            lock (_layoutCacheSync)
            {
                return _layoutLru.Count;
            }
        }
    }

    /// <summary>
    /// Gets the cumulative UTF-16 character count currently retained in the line-layout cache.
    /// </summary>
    public long LayoutCacheCharacterCount
    {
        get
        {
            lock (_layoutCacheSync)
            {
                return _layoutTotalChars;
            }
        }
    }

    /// <summary>
    /// Gets the number of single-line width entries currently cached.
    /// </summary>
    public int SingleLineWidthCacheCount
    {
        get
        {
            lock (_singleLineWidthCacheSync)
            {
                return _singleLineWidthEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of per-line caret cluster geometry entries currently cached.
    /// </summary>
    public int CaretGeometryCacheCount
    {
        get
        {
            lock (_caretGeometryCacheSync)
            {
                return _caretGeometryEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of cached HarfBuzz hit-test <see cref="SKShaper"/> instances currently held.
    /// </summary>
    public int HitTestShaperCacheCount => SharedHitTestShapers.Count;

    /// <summary>
    /// Gets the cumulative number of line-layout cache hits since creation or the last
    /// <see cref="ResetCacheDiagnostics"/> call.
    /// </summary>
    public long LayoutCacheHitCount => Interlocked.Read(ref _layoutCacheHits);

    /// <summary>
    /// Gets the cumulative number of line-layout cache misses since creation or the last
    /// <see cref="ResetCacheDiagnostics"/> call.
    /// </summary>
    public long LayoutCacheMissCount => Interlocked.Read(ref _layoutCacheMisses);

    /// <summary>
    /// Gets the cumulative number of <see cref="Measure"/> cache hits since creation or the last
    /// <see cref="ResetCacheDiagnostics"/> call.
    /// </summary>
    public long MeasureCacheHitCount => Interlocked.Read(ref _measureCacheHits);

    /// <summary>
    /// Gets the cumulative number of <see cref="Measure"/> cache misses since creation or the last
    /// <see cref="ResetCacheDiagnostics"/> call.
    /// </summary>
    public long MeasureCacheMissCount => Interlocked.Read(ref _measureCacheMisses);

    /// <summary>
    /// Gets the cumulative number of single-line width cache hits since creation or the last
    /// <see cref="ResetCacheDiagnostics"/> call.
    /// </summary>
    public long SingleLineWidthCacheHitCount => Interlocked.Read(ref _singleLineWidthCacheHits);

    /// <summary>
    /// Gets the cumulative number of single-line width cache misses since creation or the last
    /// <see cref="ResetCacheDiagnostics"/> call.
    /// </summary>
    public long SingleLineWidthCacheMissCount => Interlocked.Read(ref _singleLineWidthCacheMisses);

    /// <summary>
    /// Gets the cumulative number of caret cluster geometry cache hits since creation or the last
    /// <see cref="ResetCacheDiagnostics"/> call.
    /// </summary>
    public long CaretGeometryCacheHitCount => Interlocked.Read(ref _caretGeometryCacheHits);

    /// <summary>
    /// Gets the cumulative number of caret cluster geometry cache misses since creation or the last
    /// <see cref="ResetCacheDiagnostics"/> call.
    /// </summary>
    public long CaretGeometryCacheMissCount => Interlocked.Read(ref _caretGeometryCacheMisses);

    /// <summary>
    /// Resets all cache hit and miss diagnostic counters on this measurer to zero without
    /// evicting cached entries.
    /// </summary>
    public void ResetCacheDiagnostics()
    {
        Interlocked.Exchange(ref _measureCacheHits, 0L);
        Interlocked.Exchange(ref _measureCacheMisses, 0L);
        Interlocked.Exchange(ref _layoutCacheHits, 0L);
        Interlocked.Exchange(ref _layoutCacheMisses, 0L);
        Interlocked.Exchange(ref _singleLineWidthCacheHits, 0L);
        Interlocked.Exchange(ref _singleLineWidthCacheMisses, 0L);
        Interlocked.Exchange(ref _caretGeometryCacheHits, 0L);
        Interlocked.Exchange(ref _caretGeometryCacheMisses, 0L);
    }

    /// <summary>
    /// Clears all cached measurement, line-layout, single-line width, caret cluster geometry,
    /// and HarfBuzz hit-test shaper entries held by this measurer and disposes all unleased
    /// native hit-test <see cref="SKShaper"/> instances.
    /// </summary>
    public void ClearCaches()
    {
        lock (_measureCacheSync)
        {
            _measureEntries.Clear();
            _measureLru.Clear();
            _measureTotalChars = 0L;
        }

        lock (_layoutCacheSync)
        {
            _layoutBuckets.Clear();
            _layoutLru.Clear();
            _layoutTotalChars = 0L;
        }

        lock (_singleLineWidthCacheSync)
        {
            _singleLineWidthEntries.Clear();
            _singleLineWidthLru.Clear();
            _singleLineWidthTotalChars = 0L;
        }

        lock (_caretGeometryCacheSync)
        {
            _caretGeometryEntries.Clear();
            _caretGeometryLru.Clear();
            _caretGeometryTotalChars = 0L;
        }

        SharedHitTestShapers.Clear();
    }

    /// <summary>
    /// Registers <see cref="Shared"/> as <see cref="MacTextMetrics.CustomMeasurer"/> when no custom
    /// measurer has been configured yet.
    /// </summary>
    public static void EnsureRegistered()
    {
        MacTextMetrics.CustomMeasurer ??= Shared;
    }

    /// <inheritdoc />
    public float MeasureSingleLineWidth(string text, MacTextStyle style)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text))
        {
            return 0f;
        }

        SKTypeface typeface = _typefaceCache.Resolve(style.FontFamily, style.Weight, text, style.Slant);
        float safeSize = SanitizeFontSize(style.FontSize);
        bool cacheable = text.Length <= MaxCachedTextLength;
        SingleLineWidthCacheKey cacheKey = default;

        if (cacheable)
        {
            cacheKey = BuildSingleLineWidthCacheKey(text, typeface.Handle, safeSize, scaleX: 1f, style);
            if (TryGetSingleLineWidth(cacheKey, typeface, out float cachedWidth))
            {
                return cachedWidth;
            }
        }
        else
        {
            Interlocked.Increment(ref _singleLineWidthCacheMisses);
        }

        using ScopedFont fontLease = AcquireScopedFont(typeface, safeSize, style.Slant);
        float measured = MeasureLineWidthCore(text, fontLease.Font, style);
        if (cacheable)
        {
            StoreSingleLineWidth(cacheKey, typeface, measured);
        }

        return measured;
    }

    /// <inheritdoc />
    public float MeasurePrefixWidth(string text, int length, MacTextStyle style)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text))
        {
            return 0f;
        }

        int clamped = AlignToCodePointBoundary(text, MathHelper.Clamp(length, 0, text.Length));
        if (clamped <= 0 &&
            style.FlowDirection != MacFlowDirection.RightToLeft &&
            !MacUnicodeBiDi.ContainsRtlCharacters(text))
        {
            return 0f;
        }

        if (text.Length <= MaxCachedTextLength)
        {
            LineCaretGeometry geometry = GetOrBuildCaretGeometry(text, style);
            return geometry.MeasurePrefixWidth(clamped);
        }

        Interlocked.Increment(ref _caretGeometryCacheMisses);
        return MeasurePrefixWidthUncached(text, clamped, style);
    }

    /// <inheritdoc />
    public int HitTestCaretIndex(string text, float localX, MacTextStyle style)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text) || float.IsNaN(localX))
        {
            return 0;
        }

        if (style.FlowDirection != MacFlowDirection.RightToLeft &&
            !MacUnicodeBiDi.ContainsRtlCharacters(text))
        {
            if (localX <= 0f)
            {
                return 0;
            }

            if (float.IsPositiveInfinity(localX))
            {
                return text.Length;
            }
        }

        if (text.Length <= MaxCachedTextLength)
        {
            LineCaretGeometry geometry = GetOrBuildCaretGeometry(text, style);
            return geometry.HitTestCaretIndex(text, localX);
        }

        Interlocked.Increment(ref _caretGeometryCacheMisses);
        return HitTestCaretIndexUncached(text, localX, style);
    }

    private float MeasurePrefixWidthUncached(string text, int clamped, MacTextStyle style)
    {
        IReadOnlyList<MacBiDiRun>? bidiRuns = ResolveBiDiRunsIfNeeded(text, style.FlowDirection);

        // Fast-path for single-run pure LTR text: zero BiDi overhead.
        if (bidiRuns is null)
        {
            if (clamped <= 0)
            {
                return 0f;
            }

            // Resolve typeface using the full text context so prefix metrics match SkiaMacCanvas.DrawText(text).
            using ScopedFont fontLease = AcquireScopedPrimaryFont(style, text);
            SKFont primaryFont = fontLease.Font;

            float letterSpacing = style.LetterSpacing;
            bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
            float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;

            if (clamped >= text.Length)
            {
                return MeasureLtrLineWidth(text, primaryFont, style, hasLetterSpacing, effectiveSpacing);
            }

            if (RequiresComplexShapingOrMarks(text, style))
            {
                if (TryMeasurePrefixWidthHarfBuzz(
                        text,
                        clamped,
                        primaryFont,
                        style,
                        hasLetterSpacing,
                        effectiveSpacing,
                        out float shapedPrefixWidth,
                        forceRightToLeft: false))
                {
                    return shapedPrefixWidth;
                }

                string fallbackPrefix = text.Substring(0, clamped);
                float fallbackWidth = MeasureLtrLineWidth(fallbackPrefix, primaryFont, style, hasLetterSpacing, effectiveSpacing);
                if (hasLetterSpacing && fallbackWidth > GeometryEpsilon)
                {
                    float fullWidth = MeasureLtrLineWidth(text, primaryFont, style, hasLetterSpacing, effectiveSpacing);
                    fallbackWidth = Math.Min(fullWidth, Math.Max(0f, fallbackWidth + effectiveSpacing));
                }

                return Math.Max(0f, fallbackWidth);
            }

            return MeasurePrefixWidthSimple(text, clamped, primaryFont, style, hasLetterSpacing, effectiveSpacing);
        }

        // Full BiDi / RTL caret measurement: walk visual runs left-to-right and apply RTL right-to-left geometry.
        using ScopedFont bidiFontLease = AcquireScopedPrimaryFont(style, text);
        SKFont bidiPrimaryFont = bidiFontLease.Font;
        float bidiLetterSpacing = style.LetterSpacing;
        bool bidiHasLetterSpacing = IsFiniteNonZeroLetterSpacing(bidiLetterSpacing);
        float bidiEffectiveSpacing = bidiHasLetterSpacing ? bidiLetterSpacing : 0f;

        return MeasurePrefixWidthBiDi(
            text,
            clamped,
            bidiRuns,
            bidiPrimaryFont,
            style,
            bidiHasLetterSpacing,
            bidiEffectiveSpacing);
    }

    private int HitTestCaretIndexUncached(string text, float localX, MacTextStyle style)
    {
        IReadOnlyList<MacBiDiRun>? bidiRuns = ResolveBiDiRunsIfNeeded(text, style.FlowDirection);

        // Fast-path for single-run pure LTR text: zero BiDi overhead.
        if (bidiRuns is null)
        {
            if (localX <= 0f)
            {
                return 0;
            }

            if (float.IsPositiveInfinity(localX))
            {
                return text.Length;
            }

            using ScopedFont fontLease = AcquireScopedPrimaryFont(style, text);
            SKFont primaryFont = fontLease.Font;
            float letterSpacing = style.LetterSpacing;
            bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
            float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;

            if (RequiresComplexShapingOrMarks(text, style) &&
                TryHitTestCaretIndexHarfBuzz(
                    text,
                    localX,
                    primaryFont,
                    style,
                    hasLetterSpacing,
                    effectiveSpacing,
                    out int shapedCaretIndex,
                    forceRightToLeft: false))
            {
                return AlignToCodePointBoundary(text, shapedCaretIndex);
            }

            return HitTestCaretIndexSimple(text, localX, primaryFont, style, hasLetterSpacing, effectiveSpacing);
        }

        // Full BiDi / RTL hit-testing across ordered visual runs.
        if (localX <= 0f)
        {
            MacBiDiRun firstVisual = bidiRuns[0];
            int leftMostIndex = firstVisual.IsRightToLeft
                ? firstVisual.StartIndex + firstVisual.Length
                : firstVisual.StartIndex;
            return AlignToCodePointBoundary(text, leftMostIndex);
        }

        if (float.IsPositiveInfinity(localX))
        {
            MacBiDiRun lastVisual = bidiRuns[bidiRuns.Count - 1];
            int rightMostIndex = lastVisual.IsRightToLeft
                ? lastVisual.StartIndex
                : lastVisual.StartIndex + lastVisual.Length;
            return AlignToCodePointBoundary(text, rightMostIndex);
        }

        using ScopedFont bidiFontLease = AcquireScopedPrimaryFont(style, text);
        SKFont bidiPrimaryFont = bidiFontLease.Font;
        float bidiLetterSpacing = style.LetterSpacing;
        bool bidiHasLetterSpacing = IsFiniteNonZeroLetterSpacing(bidiLetterSpacing);
        float bidiEffectiveSpacing = bidiHasLetterSpacing ? bidiLetterSpacing : 0f;

        return HitTestCaretIndexBiDi(
            text,
            localX,
            bidiRuns,
            bidiPrimaryFont,
            style,
            bidiHasLetterSpacing,
            bidiEffectiveSpacing);
    }

    private static IReadOnlyList<MacBiDiRun>? ResolveBiDiRunsIfNeeded(string text, MacFlowDirection flowDirection)
    {
        if (flowDirection != MacFlowDirection.RightToLeft && !MacUnicodeBiDi.ContainsRtlCharacters(text))
        {
            return null;
        }

        IReadOnlyList<MacBiDiRun> runs = MacUnicodeBiDi.ResolveVisualRuns(text, flowDirection);
        if (runs.Count == 0 || (runs.Count == 1 && !runs[0].IsRightToLeft))
        {
            return null;
        }

        return runs;
    }

    private float MeasurePrefixWidthBiDi(
        string text,
        int charIndex,
        IReadOnlyList<MacBiDiRun> bidiRuns,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing)
    {
        int targetVisualIndex = FindBiDiRunForCaret(bidiRuns, charIndex, text.Length);
        if (targetVisualIndex < 0)
        {
            return 0f;
        }

        float runVisualStartX = 0f;
        for (int i = 0; i < targetVisualIndex; i++)
        {
            MacBiDiRun precedingRun = bidiRuns[i];
            if (precedingRun.Length <= 0)
            {
                continue;
            }

            string precedingText = precedingRun.StartIndex == 0 && precedingRun.Length == text.Length
                ? text
                : text.Substring(precedingRun.StartIndex, precedingRun.Length);
            runVisualStartX += MeasureUnidirectionalRunWidth(
                precedingText,
                precedingRun.IsRightToLeft,
                primaryFont,
                style,
                hasLetterSpacing,
                letterSpacing);

            if (hasLetterSpacing)
            {
                runVisualStartX += letterSpacing;
            }
        }

        MacBiDiRun targetRun = bidiRuns[targetVisualIndex];
        if (targetRun.Length <= 0)
        {
            return Math.Max(0f, runVisualStartX);
        }

        string targetText = targetRun.StartIndex == 0 && targetRun.Length == text.Length
            ? text
            : text.Substring(targetRun.StartIndex, targetRun.Length);
        int localCharIndex = MathHelper.Clamp(charIndex - targetRun.StartIndex, 0, targetRun.Length);

        float localCaretX = MeasureUnidirectionalRunCaretX(
            targetText,
            localCharIndex,
            targetRun.IsRightToLeft,
            primaryFont,
            style,
            hasLetterSpacing,
            letterSpacing);

        return Math.Max(0f, runVisualStartX + localCaretX);
    }

    private static int FindBiDiRunForCaret(IReadOnlyList<MacBiDiRun> bidiRuns, int charIndex, int textLength)
    {
        if (bidiRuns.Count == 0)
        {
            return -1;
        }

        if (charIndex < textLength)
        {
            for (int i = 0; i < bidiRuns.Count; i++)
            {
                MacBiDiRun run = bidiRuns[i];
                if (run.Length > 0 && charIndex >= run.StartIndex && charIndex < run.StartIndex + run.Length)
                {
                    return i;
                }
            }
        }

        int bestIndex = -1;
        int bestLogicalEnd = -1;
        for (int i = 0; i < bidiRuns.Count; i++)
        {
            MacBiDiRun run = bidiRuns[i];
            if (run.Length <= 0)
            {
                continue;
            }

            int runEnd = run.StartIndex + run.Length;
            if (runEnd == charIndex)
            {
                return i;
            }

            if (runEnd > bestLogicalEnd)
            {
                bestLogicalEnd = runEnd;
                bestIndex = i;
            }
        }

        return bestIndex >= 0 ? bestIndex : 0;
    }

    private float MeasureUnidirectionalRunCaretX(
        string runText,
        int localCharIndex,
        bool isRtl,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing)
    {
        int clamped = AlignToCodePointBoundary(runText, MathHelper.Clamp(localCharIndex, 0, runText.Length));

        if (!isRtl)
        {
            if (clamped <= 0)
            {
                return 0f;
            }

            if (clamped >= runText.Length)
            {
                return MeasureLtrLineWidth(runText, primaryFont, style, hasLetterSpacing, letterSpacing);
            }

            if (RequiresComplexShapingOrMarks(runText, style))
            {
                if (TryMeasurePrefixWidthHarfBuzz(
                        runText,
                        clamped,
                        primaryFont,
                        style,
                        hasLetterSpacing,
                        letterSpacing,
                        out float shapedLtrPrefix,
                        forceRightToLeft: false))
                {
                    return shapedLtrPrefix;
                }

                string fallbackPrefix = runText.Substring(0, clamped);
                float fallbackWidth = MeasureLtrLineWidth(fallbackPrefix, primaryFont, style, hasLetterSpacing, letterSpacing);
                if (hasLetterSpacing && fallbackWidth > GeometryEpsilon)
                {
                    float fullWidth = MeasureLtrLineWidth(runText, primaryFont, style, hasLetterSpacing, letterSpacing);
                    fallbackWidth = Math.Min(fullWidth, Math.Max(0f, fallbackWidth + letterSpacing));
                }

                return Math.Max(0f, fallbackWidth);
            }

            return MeasurePrefixWidthSimple(runText, clamped, primaryFont, style, hasLetterSpacing, letterSpacing);
        }

        // RTL run: caret 0 is at the RIGHT edge (runTotalWidth) and caret runText.Length is at the LEFT edge (0).
        if (clamped >= runText.Length)
        {
            return 0f;
        }

        if (clamped <= 0)
        {
            return MeasureUnidirectionalRunWidth(runText, isRtl: true, primaryFont, style, hasLetterSpacing, letterSpacing);
        }

        if (TryMeasurePrefixWidthHarfBuzz(
                runText,
                clamped,
                primaryFont,
                style,
                hasLetterSpacing,
                letterSpacing,
                out float shapedRtlCaretX,
                forceRightToLeft: true))
        {
            return shapedRtlCaretX;
        }

        float totalRunWidth = MeasureUnidirectionalRunWidth(runText, isRtl: true, primaryFont, style, hasLetterSpacing, letterSpacing);
        float logicalPrefixWidth = MeasurePrefixWidthSimple(runText, clamped, primaryFont, style, hasLetterSpacing, letterSpacing);
        return Math.Max(0f, totalRunWidth - logicalPrefixWidth);
    }

    private int HitTestCaretIndexBiDi(
        string text,
        float localX,
        IReadOnlyList<MacBiDiRun> bidiRuns,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing)
    {
        float cursorX = 0f;
        int lastNonEmptyIndex = -1;

        for (int i = 0; i < bidiRuns.Count; i++)
        {
            MacBiDiRun run = bidiRuns[i];
            if (run.Length <= 0)
            {
                continue;
            }

            lastNonEmptyIndex = i;
            float relX = localX - cursorX;
            if (relX <= 0f)
            {
                int leftEdgeIndex = run.IsRightToLeft
                    ? run.StartIndex + run.Length
                    : run.StartIndex;
                return AlignToCodePointBoundary(text, leftEdgeIndex);
            }

            bool hasFollowingVisualRun = false;
            for (int next = i + 1; next < bidiRuns.Count; next++)
            {
                if (bidiRuns[next].Length > 0)
                {
                    hasFollowingVisualRun = true;
                    break;
                }
            }

            string runText = run.StartIndex == 0 && run.Length == text.Length
                ? text
                : text.Substring(run.StartIndex, run.Length);
            int rightEdgeIndex = run.IsRightToLeft
                ? run.StartIndex
                : run.StartIndex + run.Length;
            bool preferCurrentAtExactBoundary = !hasFollowingVisualRun || rightEdgeIndex == text.Length;

            float runWidth = MeasureAndTryHitTestUnidirectionalRun(
                runText,
                run.StartIndex,
                run.IsRightToLeft,
                relX,
                primaryFont,
                style,
                hasLetterSpacing,
                letterSpacing,
                hasFollowingVisualRun,
                preferCurrentAtExactBoundary,
                out bool hitInsideRun,
                out int hitLogicalIndex);

            if (hitInsideRun)
            {
                return AlignToCodePointBoundary(text, hitLogicalIndex);
            }

            cursorX += runWidth;
            if (hasLetterSpacing && hasFollowingVisualRun)
            {
                if (letterSpacing > 0f && localX < cursorX + (letterSpacing * 0.5f))
                {
                    return AlignToCodePointBoundary(text, rightEdgeIndex);
                }

                cursorX += letterSpacing;
            }
        }

        if (lastNonEmptyIndex >= 0)
        {
            MacBiDiRun lastRun = bidiRuns[lastNonEmptyIndex];
            int rightMostIndex = lastRun.IsRightToLeft
                ? lastRun.StartIndex
                : lastRun.StartIndex + lastRun.Length;
            return AlignToCodePointBoundary(text, rightMostIndex);
        }

        return 0;
    }

    private float MeasureAndTryHitTestUnidirectionalRun(
        string runText,
        int runLogicalStart,
        bool isRtl,
        float relX,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing,
        bool hasFollowingVisualRun,
        bool preferCurrentAtExactBoundary,
        out bool hitInsideRun,
        out int hitLogicalIndex)
    {
        hitInsideRun = false;
        hitLogicalIndex = runLogicalStart;

        if (!TryGetFallbackRuns(runText, primaryFont, style, out List<TextRun>? fontRuns) || fontRuns is null)
        {
            return MeasureAndTryHitTestSingleSegment(
                runText,
                runLogicalStart,
                isRtl,
                relX,
                primaryFont,
                style,
                hasLetterSpacing,
                letterSpacing,
                hasFollowingVisualRun,
                preferCurrentAtExactBoundary,
                out hitInsideRun,
                out hitLogicalIndex);
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float subCursorX = 0f;

        for (int v = 0; v < fontRuns.Count; v++)
        {
            int r = isRtl ? (fontRuns.Count - 1 - v) : v;
            TextRun fontRun = fontRuns[r];
            string segment = runText.Substring(fontRun.Start, fontRun.Length);
            bool usePrimary = fontRun.Typeface.Handle == primaryTypeface.Handle;
            bool hasFollowingFontSubRun = v + 1 < fontRuns.Count;
            bool hasFollowingVisualUnit = hasFollowingFontSubRun || hasFollowingVisualRun;
            bool subPreferCurrentAtBoundary = !hasFollowingFontSubRun && preferCurrentAtExactBoundary;
            float subRelX = relX - subCursorX;

            if (subRelX <= 0f)
            {
                hitInsideRun = true;
                hitLogicalIndex = isRtl
                    ? (runLogicalStart + fontRun.Start + fontRun.Length)
                    : (runLogicalStart + fontRun.Start);
                return Math.Max(0f, subCursorX);
            }

            ScopedFont runFont = usePrimary ? default : AcquireScopedFont(fontRun.Typeface, primaryFont.Size, style.Slant);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runFont.Font;
                float segWidth = MeasureAndTryHitTestSingleSegment(
                    segment,
                    runLogicalStart + fontRun.Start,
                    isRtl,
                    subRelX,
                    activeFont,
                    style,
                    hasLetterSpacing,
                    letterSpacing,
                    hasFollowingVisualUnit,
                    subPreferCurrentAtBoundary,
                    out bool hitSub,
                    out int subLogicalIndex);

                if (hitSub)
                {
                    hitInsideRun = true;
                    hitLogicalIndex = subLogicalIndex;
                    return Math.Max(0f, subCursorX + segWidth);
                }

                subCursorX += segWidth;
                if (hasLetterSpacing && hasFollowingFontSubRun)
                {
                    if (letterSpacing > 0f && relX < subCursorX + (letterSpacing * 0.5f))
                    {
                        hitInsideRun = true;
                        hitLogicalIndex = isRtl
                            ? (runLogicalStart + fontRun.Start)
                            : (runLogicalStart + fontRun.Start + fontRun.Length);
                        return Math.Max(0f, subCursorX);
                    }

                    subCursorX += letterSpacing;
                }
            }
            finally
            {
                runFont.Dispose();
            }
        }

        return Math.Max(0f, subCursorX);
    }

    private static float MeasureAndTryHitTestSingleSegment(
        string segment,
        int logicalStart,
        bool isRtl,
        float relX,
        SKFont activeFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing,
        bool hasFollowingVisualUnit,
        bool preferCurrentAtExactBoundary,
        out bool hitInsideSegment,
        out int hitLogicalIndex)
    {
        hitInsideSegment = false;
        hitLogicalIndex = logicalStart;

        int rightEdgeIndex = isRtl ? logicalStart : (logicalStart + segment.Length);
        bool useHarfBuzz = (isRtl || RequiresComplexShapingOrMarks(segment, style)) &&
                           SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable &&
                           SharedHitTestShapers.IsAvailable;

        if (useHarfBuzz &&
            TryShapeVisualClusters(
                segment,
                activeFont,
                letterSpacing,
                out List<VisualCluster>? clusters,
                out float runWidth,
                out bool shapedIsRtl,
                forceRightToLeft: isRtl) &&
            clusters is not null &&
            clusters.Count > 0)
        {
            float effectiveSpan = hasLetterSpacing && hasFollowingVisualUnit && letterSpacing < 0f
                ? Math.Max(0f, runWidth + letterSpacing)
                : runWidth;

            if (relX < effectiveSpan - GeometryEpsilon)
            {
                hitInsideSegment = true;
                hitLogicalIndex = HitTestVisualClusters(segment, logicalStart, clusters, relX, shapedIsRtl);
                return runWidth;
            }

            if (Math.Abs(relX - effectiveSpan) <= GeometryEpsilon && preferCurrentAtExactBoundary)
            {
                hitInsideSegment = true;
                hitLogicalIndex = rightEdgeIndex;
                return runWidth;
            }

            return runWidth;
        }

        float[] widths = activeFont.GetGlyphWidths(segment);
        float simpleWidth = hasLetterSpacing
            ? ComputeGlyphTotalWidth(widths, letterSpacing)
            : Math.Max(0f, activeFont.MeasureText(segment));
        float simpleEffectiveSpan = hasLetterSpacing && hasFollowingVisualUnit && letterSpacing < 0f
            ? Math.Max(0f, simpleWidth + letterSpacing)
            : simpleWidth;

        if (relX < simpleEffectiveSpan - GeometryEpsilon)
        {
            hitInsideSegment = true;
            hitLogicalIndex = HitTestSimpleSegment(
                segment,
                logicalStart,
                activeFont,
                widths,
                relX,
                simpleWidth,
                isRtl,
                hasLetterSpacing,
                letterSpacing,
                hasFollowingVisualUnit);
            return simpleWidth;
        }

        if (Math.Abs(relX - simpleEffectiveSpan) <= GeometryEpsilon && preferCurrentAtExactBoundary)
        {
            hitInsideSegment = true;
            hitLogicalIndex = rightEdgeIndex;
            return simpleWidth;
        }

        return simpleWidth;
    }

    private static int HitTestSimpleSegment(
        string segment,
        int logicalStart,
        SKFont font,
        float[] widths,
        float relX,
        float segmentWidth,
        bool isRtl,
        bool hasLetterSpacing,
        float letterSpacing,
        bool hasFollowingChars)
    {
        if (relX <= 0f)
        {
            return isRtl ? (logicalStart + segment.Length) : logicalStart;
        }

        if (relX >= segmentWidth)
        {
            return isRtl ? logicalStart : (logicalStart + segment.Length);
        }

        float targetX = isRtl ? Math.Max(0f, segmentWidth - relX) : relX;
        float cursorX = 0f;
        int charIndex = 0;
        int glyphIndex = 0;

        while (charIndex < segment.Length)
        {
            int nextIndex = AdvanceOneCodePoint(segment, charIndex);
            float glyphW = glyphIndex < widths.Length
                ? widths[glyphIndex]
                : font.MeasureText(segment.Substring(charIndex, nextIndex - charIndex));
            bool hasNext = hasFollowingChars || nextIndex < segment.Length;
            float rawStep = glyphW + (hasLetterSpacing && hasNext ? letterSpacing : 0f);
            float splitHalf = Math.Max(0f, Math.Min(glyphW, rawStep)) * 0.5f;
            if (targetX < cursorX + splitHalf)
            {
                return logicalStart + charIndex;
            }

            cursorX += rawStep;
            glyphIndex++;
            charIndex = nextIndex;
        }

        return logicalStart + segment.Length;
    }

    private float MeasurePrefixWidthSimple(
        string text,
        int clampedLength,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing)
    {
        if (!TryGetFallbackRuns(text, primaryFont, style, out List<TextRun>? runs) || runs is null)
        {
            return Math.Max(
                0f,
                MeasureSimpleRunPrefixWidth(
                    text,
                    clampedLength,
                    primaryFont,
                    hasLetterSpacing,
                    letterSpacing,
                    hasFollowingChars: false));
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float cursorX = 0f;

        for (int r = 0; r < runs.Count; r++)
        {
            TextRun run = runs[r];
            if (clampedLength <= run.Start)
            {
                break;
            }

            int localLen = Math.Min(run.Length, clampedLength - run.Start);
            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            ScopedFont runLease = usePrimary ? default : AcquireScopedFont(run.Typeface, primaryFont.Size, style.Slant);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                bool hasFollowingRun = (r + 1) < runs.Count;
                cursorX += MeasureSimpleRunPrefixWidth(
                    segment,
                    localLen,
                    activeFont,
                    hasLetterSpacing,
                    letterSpacing,
                    hasFollowingChars: hasFollowingRun);
            }
            finally
            {
                runLease.Dispose();
            }
        }

        return Math.Max(0f, cursorX);
    }

    private bool TryMeasurePrefixWidthHarfBuzz(
        string text,
        int clampedLength,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing,
        out float prefixWidth,
        bool? forceRightToLeft = null)
    {
        prefixWidth = 0f;
        if (!SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable || !SharedHitTestShapers.IsAvailable)
        {
            return false;
        }

        float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;

        if (!TryGetFallbackRuns(text, primaryFont, style, out List<TextRun>? runs) || runs is null)
        {
            if (!TryShapeVisualClusters(
                    text,
                    primaryFont,
                    effectiveSpacing,
                    out List<VisualCluster>? clusters,
                    out float runWidth,
                    out bool isRtl,
                    forceRightToLeft) ||
                clusters is null ||
                clusters.Count == 0)
            {
                return false;
            }

            prefixWidth = isRtl
                ? Math.Max(0f, MeasureRtlCaretInVisualClusters(text, clusters, clampedLength, runWidth))
                : Math.Max(0f, MeasureLtrPrefixInVisualClusters(text, clusters, clampedLength, runWidth));
            return true;
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float cursorX = 0f;
        bool isRtlFlow = forceRightToLeft == true;

        for (int v = 0; v < runs.Count; v++)
        {
            int r = isRtlFlow ? (runs.Count - 1 - v) : v;
            TextRun run = runs[r];
            int runEnd = run.Start + run.Length;

            if (!isRtlFlow && clampedLength <= run.Start)
            {
                prefixWidth = Math.Max(0f, cursorX);
                return true;
            }

            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            bool hasFollowingVisualRun = v + 1 < runs.Count;
            ScopedFont runLease = usePrimary ? default : AcquireScopedFont(run.Typeface, primaryFont.Size, style.Slant);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                bool segmentComplex = isRtlFlow || RequiresComplexShapingOrMarks(segment, style);
                bool caretInRtlSubRun = isRtlFlow &&
                                        ((clampedLength >= run.Start && clampedLength < runEnd) ||
                                         (clampedLength >= text.Length && runEnd == text.Length));

                if (segmentComplex &&
                    TryShapeVisualClusters(
                        segment,
                        activeFont,
                        effectiveSpacing,
                        out List<VisualCluster>? clusters,
                        out float runWidth,
                        out bool runIsRtl,
                        forceRightToLeft) &&
                    clusters is not null &&
                    clusters.Count > 0)
                {
                    if (isRtlFlow)
                    {
                        if (caretInRtlSubRun)
                        {
                            float localRtlX = MeasureRtlCaretInVisualClusters(segment, clusters, clampedLength - run.Start, runWidth);
                            prefixWidth = Math.Max(0f, cursorX + localRtlX);
                            return true;
                        }

                        cursorX += runWidth;
                        if (hasLetterSpacing && hasFollowingVisualRun)
                        {
                            cursorX += effectiveSpacing;
                        }

                        continue;
                    }

                    if (clampedLength < runEnd)
                    {
                        float localW = runIsRtl
                            ? MeasureRtlCaretInVisualClusters(segment, clusters, clampedLength - run.Start, runWidth)
                            : MeasureLtrPrefixInVisualClusters(segment, clusters, clampedLength - run.Start, runWidth);
                        prefixWidth = Math.Max(0f, cursorX + localW);
                        return true;
                    }

                    cursorX += runWidth;
                    if (hasLetterSpacing && hasFollowingVisualRun)
                    {
                        cursorX += effectiveSpacing;
                    }

                    if (clampedLength == runEnd)
                    {
                        prefixWidth = Math.Max(0f, cursorX);
                        return true;
                    }
                }
                else
                {
                    if (isRtlFlow)
                    {
                        float segTotalWidth = MeasureSimpleRunPrefixWidth(
                            segment,
                            segment.Length,
                            activeFont,
                            hasLetterSpacing,
                            effectiveSpacing,
                            hasFollowingChars: false);
                        if (caretInRtlSubRun)
                        {
                            float localLogicalPrefix = MeasureSimpleRunPrefixWidth(
                                segment,
                                clampedLength - run.Start,
                                activeFont,
                                hasLetterSpacing,
                                effectiveSpacing,
                                hasFollowingChars: false);
                            prefixWidth = Math.Max(0f, cursorX + Math.Max(0f, segTotalWidth - localLogicalPrefix));
                            return true;
                        }

                        cursorX += segTotalWidth;
                        if (hasLetterSpacing && hasFollowingVisualRun)
                        {
                            cursorX += effectiveSpacing;
                        }

                        continue;
                    }

                    if (clampedLength < runEnd)
                    {
                        float localW = MeasureSimpleRunPrefixWidth(
                            segment,
                            clampedLength - run.Start,
                            activeFont,
                            hasLetterSpacing,
                            effectiveSpacing,
                            hasFollowingChars: true);
                        prefixWidth = Math.Max(0f, cursorX + localW);
                        return true;
                    }

                    float segWidth = MeasureSimpleRunPrefixWidth(
                        segment,
                        segment.Length,
                        activeFont,
                        hasLetterSpacing,
                        effectiveSpacing,
                        hasFollowingChars: hasFollowingVisualRun);
                    cursorX += segWidth;
                    if (clampedLength == runEnd)
                    {
                        prefixWidth = Math.Max(0f, cursorX);
                        return true;
                    }
                }
            }
            finally
            {
                runLease.Dispose();
            }
        }

        prefixWidth = Math.Max(0f, cursorX);
        return true;
    }

    private static float MeasureSimpleRunPrefixWidth(
        string segment,
        int localLength,
        SKFont font,
        bool hasLetterSpacing,
        float letterSpacing,
        bool hasFollowingChars)
    {
        if (localLength <= 0 || segment.Length == 0)
        {
            return 0f;
        }

        int clamped = AlignToCodePointBoundary(segment, Math.Min(localLength, segment.Length));
        if (clamped <= 0)
        {
            return 0f;
        }

        if (!hasLetterSpacing)
        {
            string prefix = clamped == segment.Length ? segment : segment.Substring(0, clamped);
            return Math.Max(0f, font.MeasureText(prefix));
        }

        float[] widths = font.GetGlyphWidths(segment);
        float cursorX = 0f;
        int offset = 0;
        int glyphIndex = 0;

        while (offset < clamped && offset < segment.Length)
        {
            int nextOffset = AdvanceOneCodePoint(segment, offset);
            float glyphW = glyphIndex < widths.Length
                ? widths[glyphIndex]
                : font.MeasureText(segment.Substring(offset, nextOffset - offset));
            bool hasNext = hasFollowingChars || nextOffset < segment.Length;
            // Match SkiaHarfBuzzTextShaper.BuildTextBlob and SkiaMacCanvas.DrawLetterSpacedLine
            // exactly: do not clamp per-glyph negative-tracking steps to zero so subsequent
            // caret positions stay aligned with rendered glyph X origins. Callers clamp the final X.
            cursorX += glyphW + (hasNext ? letterSpacing : 0f);
            glyphIndex++;
            offset = nextOffset;
        }

        return cursorX;
    }

    private static float MeasureLtrPrefixInVisualClusters(
        string segment,
        List<VisualCluster> clusters,
        int localLength,
        float runWidth)
    {
        if (localLength <= 0 || clusters.Count == 0)
        {
            return 0f;
        }

        if (localLength >= segment.Length)
        {
            return runWidth;
        }

        for (int i = 0; i < clusters.Count; i++)
        {
            VisualCluster c = clusters[i];
            if (localLength <= c.ClusterStart)
            {
                return c.StartX;
            }

            if (localLength < c.ClusterEnd)
            {
                float hitSpan = Math.Max(0f, Math.Min(c.AdvanceWidth, c.Width));
                if (c.ClusterEnd - c.ClusterStart > 1 &&
                    IsPureAsciiSpan(segment, c.ClusterStart, c.ClusterEnd))
                {
                    float fraction = (float)(localLength - c.ClusterStart) / (c.ClusterEnd - c.ClusterStart);
                    return c.StartX + (hitSpan * fraction);
                }

                // Atomic grapheme cluster (combining marks, Indic conjuncts, Emoji ZWJ):
                // clamp to the cluster's glyph advance without overshooting into the next cluster's gap.
                return c.StartX + hitSpan;
            }
        }

        return runWidth;
    }

    private static float MeasureRtlCaretInVisualClusters(
        string segment,
        List<VisualCluster> clusters,
        int localCharIndex,
        float runWidth)
    {
        if (localCharIndex <= 0)
        {
            return runWidth;
        }

        if (localCharIndex >= segment.Length || clusters.Count == 0)
        {
            return 0f;
        }

        // HarfBuzz emits RTL clusters in visual left-to-right order (logically descending):
        // - localCharIndex == c.ClusterStart is the leading (right) edge of cluster c (c.StartX + c.Width).
        // - localCharIndex strictly inside [c.ClusterStart, c.ClusterEnd) snaps to its trailing (left) edge (c.StartX).
        for (int i = 0; i < clusters.Count; i++)
        {
            VisualCluster c = clusters[i];
            if (localCharIndex == c.ClusterStart)
            {
                return MathHelper.Clamp(c.StartX + c.Width, 0f, runWidth);
            }

            if (localCharIndex > c.ClusterStart && localCharIndex < c.ClusterEnd)
            {
                return MathHelper.Clamp(c.StartX, 0f, runWidth);
            }
        }

        for (int i = 0; i < clusters.Count; i++)
        {
            VisualCluster c = clusters[i];
            if (localCharIndex == c.ClusterEnd)
            {
                return MathHelper.Clamp(c.StartX, 0f, runWidth);
            }
        }

        for (int i = 0; i < clusters.Count; i++)
        {
            if (clusters[i].ClusterStart < localCharIndex)
            {
                return MathHelper.Clamp(clusters[i].StartX, 0f, runWidth);
            }
        }

        return 0f;
    }

    private int HitTestCaretIndexSimple(
        string text,
        float localX,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing)
    {
        float cursorX = 0f;

        if (!TryGetFallbackRuns(text, primaryFont, style, out List<TextRun>? runs) || runs is null)
        {
            float[] widths = primaryFont.GetGlyphWidths(text);
            int charIndex = 0;
            int glyphIndex = 0;
            while (charIndex < text.Length)
            {
                int nextIndex = AdvanceOneCodePoint(text, charIndex);
                float glyphW = glyphIndex < widths.Length
                    ? widths[glyphIndex]
                    : primaryFont.MeasureText(text.Substring(charIndex, nextIndex - charIndex));
                bool hasNext = nextIndex < text.Length;
                float rawStep = glyphW + (hasLetterSpacing && hasNext ? letterSpacing : 0f);
                float splitHalf = Math.Max(0f, Math.Min(glyphW, rawStep)) * 0.5f;
                if (localX < cursorX + splitHalf)
                {
                    return charIndex;
                }

                cursorX += rawStep;
                glyphIndex++;
                charIndex = nextIndex;
            }

            return text.Length;
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        for (int r = 0; r < runs.Count; r++)
        {
            TextRun run = runs[r];
            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            ScopedFont runLease = usePrimary ? default : AcquireScopedFont(run.Typeface, primaryFont.Size, style.Slant);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                float[] runWidths = activeFont.GetGlyphWidths(segment);
                int segOffset = 0;
                int localGlyphIndex = 0;

                while (segOffset < segment.Length)
                {
                    int nextSegOffset = AdvanceOneCodePoint(segment, segOffset);
                    float glyphW = localGlyphIndex < runWidths.Length
                        ? runWidths[localGlyphIndex]
                        : activeFont.MeasureText(segment.Substring(segOffset, nextSegOffset - segOffset));
                    bool hasNext = (run.Start + nextSegOffset) < text.Length;
                    float rawStep = glyphW + (hasLetterSpacing && hasNext ? letterSpacing : 0f);
                    float splitHalf = Math.Max(0f, Math.Min(glyphW, rawStep)) * 0.5f;
                    if (localX < cursorX + splitHalf)
                    {
                        return run.Start + segOffset;
                    }

                    cursorX += rawStep;
                    localGlyphIndex++;
                    segOffset = nextSegOffset;
                }
            }
            finally
            {
                runLease.Dispose();
            }
        }

        return text.Length;
    }

    private bool TryHitTestCaretIndexHarfBuzz(
        string text,
        float localX,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing,
        out int caretIndex,
        bool? forceRightToLeft = null)
    {
        caretIndex = 0;
        if (!SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable || !SharedHitTestShapers.IsAvailable)
        {
            return false;
        }

        float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;

        if (!TryGetFallbackRuns(text, primaryFont, style, out List<TextRun>? runs) || runs is null)
        {
            if (!TryShapeVisualClusters(
                    text,
                    primaryFont,
                    effectiveSpacing,
                    out List<VisualCluster>? clusters,
                    out float runWidth,
                    out bool isRtl,
                    forceRightToLeft) ||
                clusters is null ||
                clusters.Count == 0)
            {
                return false;
            }

            if (localX <= 0f)
            {
                caretIndex = isRtl ? text.Length : 0;
                return true;
            }

            if (float.IsPositiveInfinity(localX) || localX >= runWidth)
            {
                caretIndex = isRtl ? 0 : text.Length;
                return true;
            }

            caretIndex = HitTestVisualClusters(text, runStart: 0, clusters, localX, isRtl);
            return true;
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float cursorX = 0f;
        bool allRunsRtl = true;

        for (int r = 0; r < runs.Count; r++)
        {
            TextRun run = runs[r];
            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            ScopedFont runLease = usePrimary ? default : AcquireScopedFont(run.Typeface, primaryFont.Size, style.Slant);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                bool segmentComplex = RequiresComplexShapingOrMarks(segment, style);

                if (segmentComplex &&
                    TryShapeVisualClusters(
                        segment,
                        activeFont,
                        effectiveSpacing,
                        out List<VisualCluster>? clusters,
                        out float runWidth,
                        out bool runIsRtl,
                        forceRightToLeft) &&
                    clusters is not null &&
                    clusters.Count > 0)
                {
                    if (!runIsRtl)
                    {
                        allRunsRtl = false;
                    }

                    if (r == 0 && localX <= 0f)
                    {
                        caretIndex = runIsRtl ? (run.Start + run.Length) : run.Start;
                        return true;
                    }

                    float effectiveRunSpan = hasLetterSpacing && r + 1 < runs.Count && letterSpacing < 0f
                        ? Math.Max(0f, runWidth + letterSpacing)
                        : runWidth;

                    if (localX < cursorX + effectiveRunSpan)
                    {
                        caretIndex = HitTestVisualClusters(segment, run.Start, clusters, localX - cursorX, runIsRtl);
                        return true;
                    }

                    cursorX += runWidth;
                    if (hasLetterSpacing && r + 1 < runs.Count)
                    {
                        if (letterSpacing > 0f && localX < cursorX + (letterSpacing * 0.5f))
                        {
                            caretIndex = runIsRtl ? run.Start : (run.Start + run.Length);
                            return true;
                        }

                        cursorX += letterSpacing;
                    }
                }
                else
                {
                    allRunsRtl = false;
                    if (r == 0 && localX <= 0f)
                    {
                        caretIndex = 0;
                        return true;
                    }

                    float[] runWidths = activeFont.GetGlyphWidths(segment);
                    int segOffset = 0;
                    int localGlyphIndex = 0;
                    bool hasFollowingRun = r + 1 < runs.Count;
                    bool consumedNegativeInterRunGap = false;

                    while (segOffset < segment.Length)
                    {
                        int nextSegOffset = AdvanceOneCodePoint(segment, segOffset);
                        float glyphW = localGlyphIndex < runWidths.Length
                            ? runWidths[localGlyphIndex]
                            : activeFont.MeasureText(segment.Substring(segOffset, nextSegOffset - segOffset));
                        bool isLastInRun = nextSegOffset >= segment.Length;
                        bool applySpacingToGlyph;
                        if (!isLastInRun)
                        {
                            applySpacingToGlyph = hasLetterSpacing;
                        }
                        else if (hasLetterSpacing && hasFollowingRun && letterSpacing < 0f)
                        {
                            applySpacingToGlyph = true;
                            consumedNegativeInterRunGap = true;
                        }
                        else
                        {
                            applySpacingToGlyph = false;
                        }

                        float rawStep = glyphW + (applySpacingToGlyph ? letterSpacing : 0f);
                        float splitHalf = Math.Max(0f, Math.Min(glyphW, rawStep)) * 0.5f;
                        if (localX < cursorX + splitHalf)
                        {
                            caretIndex = run.Start + segOffset;
                            return true;
                        }

                        cursorX += rawStep;
                        localGlyphIndex++;
                        segOffset = nextSegOffset;
                    }

                    if (hasLetterSpacing && hasFollowingRun && !consumedNegativeInterRunGap)
                    {
                        if (letterSpacing > 0f && localX < cursorX + (letterSpacing * 0.5f))
                        {
                            caretIndex = run.Start + run.Length;
                            return true;
                        }

                        cursorX += letterSpacing;
                    }
                }
            }
            finally
            {
                runLease.Dispose();
            }
        }

        caretIndex = allRunsRtl && runs.Count == 1 ? 0 : text.Length;
        return true;
    }

    private static bool TryShapeVisualClusters(
        string segment,
        SKFont font,
        float letterSpacing,
        out List<VisualCluster>? clusters,
        out float totalWidth,
        out bool isRtl,
        bool? forceRightToLeft = null)
    {
        clusters = null;
        totalWidth = 0f;
        isRtl = false;

        if (!SharedHitTestShapers.TryShapeUtf16(
                segment,
                font,
                out HarfBuzzSharp.GlyphInfo[]? glyphInfos,
                out HarfBuzzSharp.GlyphPosition[]? glyphPositions,
                out bool rtl,
                forceRightToLeft))
        {
            return false;
        }

        if (glyphInfos is null || glyphPositions is null || glyphInfos.Length == 0 || glyphInfos.Length != glyphPositions.Length)
        {
            return false;
        }

        isRtl = rtl;
        int glyphCount = glyphInfos.Length;
        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
        float fontScaleX = font.ScaleX != 0f ? font.ScaleX : 1f;
        float hbScaleX = (font.Size * fontScaleX) / HarfBuzzFontSizeScale;

        // Pass 1: group contiguous glyphs belonging to the same HarfBuzz cluster so combining
        // marks/diacritics stay bound to their base cluster without receiving spurious tracking.
        var rawClusterStarts = new List<int>(glyphCount);
        var rawClusterAdvances = new List<float>(glyphCount);
        var rawClusterHasAdvance = new List<bool>(glyphCount);
        var uniqueStarts = new List<int>(glyphCount);
        int lastAdvancingClusterIndex = -1;
        int g = 0;

        while (g < glyphCount)
        {
            uint rawHbCluster = glyphInfos[g].Cluster;
            int rawCluster = (int)Math.Min((uint)segment.Length, rawHbCluster);
            int clusterStart = AlignToCodePointBoundary(segment, rawCluster);
            float clusterAdvance = 0f;
            bool hasAdvance = false;

            while (g < glyphCount && glyphInfos[g].Cluster == rawHbCluster)
            {
                if (glyphPositions[g].XAdvance > 0)
                {
                    hasAdvance = true;
                    float rawAdv = glyphPositions[g].XAdvance * hbScaleX;
                    if (!float.IsNaN(rawAdv) && !float.IsInfinity(rawAdv) && rawAdv > 0f)
                    {
                        clusterAdvance += rawAdv;
                    }
                }

                g++;
            }

            if (hasAdvance)
            {
                lastAdvancingClusterIndex = rawClusterStarts.Count;
            }

            rawClusterStarts.Add(clusterStart);
            rawClusterAdvances.Add(clusterAdvance);
            rawClusterHasAdvance.Add(hasAdvance);
            uniqueStarts.Add(clusterStart);
        }

        uniqueStarts.Sort();
        int uniqueCount = 0;
        for (int i = 0; i < uniqueStarts.Count; i++)
        {
            if (uniqueCount == 0 || uniqueStarts[i] != uniqueStarts[uniqueCount - 1])
            {
                uniqueStarts[uniqueCount++] = uniqueStarts[i];
            }
        }

        // Pass 2: assign visual StartX and cell stride, adding letterSpacing ONLY between
        // advancing clusters so zero-advance marks/control glyphs never inflate width or detach.
        // Do not clamp individual negative-tracking cluster strides to zero so subsequent cluster
        // origins match SkiaHarfBuzzTextShaper.BuildHarfBuzzTextBlob glyph positions.
        var resolved = new List<VisualCluster>(rawClusterStarts.Count);
        float relX = 0f;
        for (int i = 0; i < rawClusterStarts.Count; i++)
        {
            int clusterStart = rawClusterStarts[i];
            float advanceWidth = rawClusterAdvances[i];
            bool applyTrailingSpacing = hasLetterSpacing && rawClusterHasAdvance[i] && i < lastAdvancingClusterIndex;
            float cellWidth = applyTrailingSpacing
                ? advanceWidth + letterSpacing
                : advanceWidth;

            int pos = uniqueStarts.BinarySearch(0, uniqueCount, clusterStart, Comparer<int>.Default);
            int rawEnd = (pos >= 0 && pos + 1 < uniqueCount) ? uniqueStarts[pos + 1] : segment.Length;
            int clusterEnd = AlignToCodePointBoundary(segment, Math.Max(clusterStart, rawEnd));

            resolved.Add(new VisualCluster(clusterStart, clusterEnd, relX, advanceWidth, cellWidth));
            relX += cellWidth;
        }

        clusters = resolved;
        totalWidth = Math.Max(0f, relX);
        return true;
    }

    private static int HitTestVisualClusters(
        string segment,
        int runStart,
        List<VisualCluster> clusters,
        float relX,
        bool isRtl)
    {
        if (clusters.Count == 0)
        {
            return runStart;
        }

        if (relX <= 0f)
        {
            VisualCluster first = clusters[0];
            int leadingOffset = isRtl ? first.ClusterEnd : first.ClusterStart;
            return runStart + AlignToCodePointBoundary(segment, leadingOffset);
        }

        for (int i = 0; i < clusters.Count; i++)
        {
            VisualCluster c = clusters[i];
            float endX = c.StartX + c.Width;
            if (relX < endX || i == clusters.Count - 1)
            {
                float hitSpan = Math.Max(0f, Math.Min(c.AdvanceWidth, c.Width));

                // Subdivide pure-ASCII multi-character ligatures (e.g. "fi", "->", "===") proportionally
                // while keeping combining marks, Indic conjuncts, ZWJ emoji, and RTL clusters atomic.
                if (!isRtl &&
                    c.ClusterEnd - c.ClusterStart > 1 &&
                    IsPureAsciiSpan(segment, c.ClusterStart, c.ClusterEnd))
                {
                    int charCount = c.ClusterEnd - c.ClusterStart;
                    float fraction = hitSpan > GeometryEpsilon
                        ? MathHelper.Clamp((relX - c.StartX) / hitSpan, 0f, 1f)
                        : 0f;
                    int subOffset = (int)Math.Round(fraction * charCount, MidpointRounding.AwayFromZero);
                    return runStart + c.ClusterStart + MathHelper.Clamp(subOffset, 0, charCount);
                }

                bool isLeftHalf = relX < c.StartX + (hitSpan * 0.5f);
                int offset = isRtl
                    ? (isLeftHalf ? c.ClusterEnd : c.ClusterStart)
                    : (isLeftHalf ? c.ClusterStart : c.ClusterEnd);
                return runStart + AlignToCodePointBoundary(segment, offset);
            }
        }

        VisualCluster last = clusters[clusters.Count - 1];
        int trailingOffset = isRtl ? last.ClusterStart : last.ClusterEnd;
        return runStart + AlignToCodePointBoundary(segment, trailingOffset);
    }

    private static bool IsPureAsciiSpan(string text, int start, int end)
    {
        for (int i = start; i < end && i < text.Length; i++)
        {
            if (text[i] >= 0x80)
            {
                return false;
            }
        }

        return end > start;
    }

    private static bool IsFiniteNonZeroLetterSpacing(float letterSpacing) =>
        !float.IsNaN(letterSpacing) &&
        !float.IsInfinity(letterSpacing) &&
        Math.Abs(letterSpacing) >= GeometryEpsilon;

    internal static bool RequiresComplexShapingOrMarks(
        string text,
        MacTextStyle? style,
        SkiaHarfBuzzTextShaper? shaper = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(style?.OpenTypeFeatures))
        {
            return true;
        }

        SkiaHarfBuzzTextShaper activeShaper = shaper ?? SkiaHarfBuzzTextShaper.Shared;
        return activeShaper.RequiresComplexShaping(text, style) || ContainsCombiningMark(text);
    }

    internal static bool ContainsCombiningMark(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch < 0x0300)
            {
                continue;
            }

            if ((ch >= 0x0300 && ch <= 0x036F) ||
                (ch >= 0x1AB0 && ch <= 0x1AFF) ||
                (ch >= 0x1DC0 && ch <= 0x1DFF) ||
                (ch >= 0x20D0 && ch <= 0x20FF) ||
                (ch >= 0xFE20 && ch <= 0xFE2F))
            {
                return true;
            }

            UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(text, i);
            if (cat == UnicodeCategory.NonSpacingMark ||
                cat == UnicodeCategory.EnclosingMark ||
                cat == UnicodeCategory.SpacingCombiningMark)
            {
                return true;
            }

            if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public MacSize Measure(string? text, MacTextStyle style, float maxWidth = float.PositiveInfinity)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text))
        {
            using ScopedFont emptyFontLease = AcquireScopedPrimaryFont(style, sampleText: null);
            float emptyLineHeight = ResolveLineHeight(emptyFontLease.Metrics, emptyFontLease.Font.Size, style);
            return new MacSize(0f, emptyLineHeight);
        }

        string nonEmptyText = text!;
        bool cacheable = nonEmptyText.Length <= MaxCachedTextLength;
        MeasureCacheKey cacheKey = default;

        if (cacheable)
        {
            cacheKey = BuildMeasureCacheKey(nonEmptyText, style, maxWidth);
            lock (_measureCacheSync)
            {
                if (_measureEntries.TryGetValue(cacheKey, out LinkedListNode<MeasureCacheEntry>? cachedNode))
                {
                    PromoteToMostRecentLocked(_measureLru, cachedNode);
                    Interlocked.Increment(ref _measureCacheHits);
                    return cachedNode.Value.Size;
                }
            }
        }

        Interlocked.Increment(ref _measureCacheMisses);

        using ScopedFont fontLease = AcquireScopedPrimaryFont(style, nonEmptyText);
        SKFont primaryFont = fontLease.Font;
        float lineHeight = ResolveLineHeight(fontLease.Metrics, primaryFont.Size, style);

        IReadOnlyList<string> lines = LayoutTextLinesCachedCore(
            nonEmptyText,
            primaryFont,
            style,
            maxWidth,
            out float cachedMaxLineWidth);
        if (lines.Count == 0)
        {
            var emptyResult = new MacSize(0f, lineHeight);
            if (cacheable)
            {
                StoreMeasureResult(cacheKey, emptyResult);
            }

            return emptyResult;
        }

        bool shouldTrim = !style.WordWrap &&
                          style.Trimming != MacTextTrimming.None &&
                          !float.IsPositiveInfinity(maxWidth) &&
                          !float.IsNaN(maxWidth) &&
                          maxWidth > 0f;

        float widest;
        if (!shouldTrim && !float.IsNaN(cachedMaxLineWidth))
        {
            widest = cachedMaxLineWidth;
        }
        else
        {
            widest = 0f;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                if (shouldTrim)
                {
                    line = TruncateLine(line, primaryFont, style, maxWidth, style.Trimming);
                }

                float width = MeasureLineWidth(line, primaryFont, style);
                if (width > widest)
                {
                    widest = width;
                }
            }

            if (cacheable && !shouldTrim && float.IsNaN(cachedMaxLineWidth))
            {
                TryStampUnwrappedLayoutMaxWidth(nonEmptyText, primaryFont, style, widest);
            }
        }

        var result = new MacSize(widest, lines.Count * lineHeight);
        if (cacheable)
        {
            StoreMeasureResult(cacheKey, result);
        }

        return result;
    }

    internal SkiaFontCache.FontLease AcquirePrimaryFont(MacTextStyle style, string? sampleText)
    {
        SKTypeface typeface = _typefaceCache.Resolve(style.FontFamily, style.Weight, sampleText, style.Slant);
        return SkiaFontCache.Shared.AcquireForCurrentRenderingMode(typeface, style.FontSize);
    }

    internal static SkiaFontCache.FontLease AcquireFont(SKTypeface typeface, float fontSize) =>
        SkiaFontCache.Shared.AcquireForCurrentRenderingMode(typeface, fontSize);

    internal static bool NeedsSyntheticOblique(MacFontSlant slant, SKTypeface? typeface) =>
        slant != MacFontSlant.Upright &&
        (typeface is null || typeface.FontSlant == SKFontStyleSlant.Upright);

    private ScopedFont AcquireScopedPrimaryFont(MacTextStyle style, string? sampleText)
    {
        SKTypeface typeface = _typefaceCache.Resolve(style.FontFamily, style.Weight, sampleText, style.Slant);
        return AcquireScopedFont(typeface, style.FontSize, style.Slant);
    }

    private static ScopedFont AcquireScopedFont(SKTypeface typeface, float fontSize, MacFontSlant slant)
    {
        if (NeedsSyntheticOblique(slant, typeface))
        {
            return new ScopedFont(CreateFont(typeface, fontSize, slant));
        }

        return new ScopedFont(SkiaFontCache.Shared.AcquireForCurrentRenderingMode(typeface, fontSize));
    }

    internal SKFont CreatePrimaryFont(MacTextStyle style, string? sampleText)
    {
        SKTypeface typeface = _typefaceCache.Resolve(style.FontFamily, style.Weight, sampleText, style.Slant);
        return CreateFont(typeface, style.FontSize, style.Slant);
    }

    internal static SKFont CreateFont(SKTypeface typeface, float fontSize, MacFontSlant slant = MacFontSlant.Upright)
    {
        float safeSize = SanitizeFontSize(fontSize);

        SKTypeface resolvedTypeface = typeface ?? SKTypeface.Default;
        SkiaFontCache.ResolveFontSettings(
            MacTextMetrics.TextRenderingMode,
            out SKFontEdging edging,
            out SKFontHinting hinting,
            out bool baselineSnap);

        var font = new SKFont(resolvedTypeface, safeSize)
        {
            Edging = edging,
            Subpixel = true,
            Hinting = hinting,
            BaselineSnap = baselineSnap
        };

        if (NeedsSyntheticOblique(slant, resolvedTypeface))
        {
            font.SkewX = SyntheticObliqueSkewX;
        }

        return font;
    }

    private static float SanitizeFontSize(float fontSize) =>
        fontSize > 0f && !float.IsNaN(fontSize) && !float.IsInfinity(fontSize)
            ? fontSize
            : 13f;

    internal static float ResolveLineHeight(SKFont font, MacTextStyle style)
    {
        if (style.LineHeight > 0f && !float.IsNaN(style.LineHeight) && !float.IsInfinity(style.LineHeight))
        {
            return style.LineHeight;
        }

        return ResolveLineHeight(font.Metrics, font.Size, style);
    }

    internal static float ResolveLineHeight(SKFontMetrics metrics, float fontSize, MacTextStyle style)
    {
        if (style.LineHeight > 0f && !float.IsNaN(style.LineHeight) && !float.IsInfinity(style.LineHeight))
        {
            return style.LineHeight;
        }

        float natural = (-metrics.Ascent) + metrics.Descent + Math.Max(0f, metrics.Leading);
        return natural > 0f ? natural : fontSize * 1.25f;
    }

    internal float MeasureLineWidth(string line, SKFont primaryFont, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(line))
        {
            return 0f;
        }

        SKTypeface typeface = primaryFont.Typeface ?? SKTypeface.Default;
        bool cacheable = line.Length <= MaxCachedTextLength;
        SingleLineWidthCacheKey cacheKey = default;

        if (cacheable)
        {
            float scaleX = primaryFont.ScaleX != 0f && !float.IsNaN(primaryFont.ScaleX) && !float.IsInfinity(primaryFont.ScaleX)
                ? primaryFont.ScaleX
                : 1f;
            cacheKey = BuildSingleLineWidthCacheKey(line, typeface.Handle, primaryFont.Size, scaleX, style);
            if (TryGetSingleLineWidth(cacheKey, typeface, out float cachedWidth))
            {
                return cachedWidth;
            }
        }
        else
        {
            Interlocked.Increment(ref _singleLineWidthCacheMisses);
        }

        float width = MeasureLineWidthCore(line, primaryFont, style);
        if (cacheable)
        {
            StoreSingleLineWidth(cacheKey, typeface, width);
        }

        return width;
    }

    private float MeasureLineWidthCore(string line, SKFont primaryFont, MacTextStyle style)
    {
        bool needObliquePrimary = NeedsSyntheticOblique(style.Slant, primaryFont.Typeface) &&
                                  Math.Abs(primaryFont.SkewX) < GeometryEpsilon;
        using ScopedFont obliquePrimary = needObliquePrimary
            ? new ScopedFont(CreateFont(primaryFont.Typeface ?? SKTypeface.Default, primaryFont.Size, style.Slant))
            : default;
        SKFont activePrimaryFont = needObliquePrimary ? obliquePrimary.Font : primaryFont;

        float letterSpacing = style.LetterSpacing;
        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
        float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;

        IReadOnlyList<MacBiDiRun>? bidiRuns = ResolveBiDiRunsIfNeeded(line, style.FlowDirection);
        if (bidiRuns is null)
        {
            return MeasureLtrLineWidth(line, activePrimaryFont, style, hasLetterSpacing, effectiveSpacing);
        }

        float totalWidth = 0f;
        bool hasMeasuredRun = false;
        for (int i = 0; i < bidiRuns.Count; i++)
        {
            MacBiDiRun bidiRun = bidiRuns[i];
            if (bidiRun.Length <= 0)
            {
                continue;
            }

            if (hasLetterSpacing && hasMeasuredRun)
            {
                totalWidth += effectiveSpacing;
            }

            string runText = bidiRun.StartIndex == 0 && bidiRun.Length == line.Length
                ? line
                : line.Substring(bidiRun.StartIndex, bidiRun.Length);
            totalWidth += MeasureUnidirectionalRunWidth(
                runText,
                bidiRun.IsRightToLeft,
                activePrimaryFont,
                style,
                hasLetterSpacing,
                effectiveSpacing);
            hasMeasuredRun = true;
        }

        return Math.Max(0f, totalWidth);
    }

    private float MeasureLtrLineWidth(
        string line,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing)
    {
        if (!TryGetFallbackRuns(line, primaryFont, style, out List<TextRun>? runs) || runs is null)
        {
            if (RequiresComplexShapingOrMarks(line, style) &&
                SkiaHarfBuzzTextShaper.Shared.TryMeasureShapedWidth(line, primaryFont, style, out float shapedWidth, forceRightToLeft: false))
            {
                return shapedWidth;
            }

            if (!hasLetterSpacing)
            {
                return Math.Max(0f, primaryFont.MeasureText(line));
            }

            float[] widths = primaryFont.GetGlyphWidths(line);
            return ComputeGlyphTotalWidth(widths, letterSpacing);
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float totalWidth = 0f;

        for (int r = 0; r < runs.Count; r++)
        {
            TextRun run = runs[r];
            string segment = line.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            ScopedFont runLease = usePrimary ? default : AcquireScopedFont(run.Typeface, primaryFont.Size, style.Slant);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                if (!hasLetterSpacing)
                {
                    if (RequiresComplexShapingOrMarks(segment, style) &&
                        SkiaHarfBuzzTextShaper.Shared.TryMeasureShapedWidth(segment, activeFont, style, out float shapedSegmentWidth, forceRightToLeft: false))
                    {
                        totalWidth += shapedSegmentWidth;
                    }
                    else
                    {
                        totalWidth += activeFont.MeasureText(segment);
                    }
                }
                else
                {
                    if (RequiresComplexShapingOrMarks(segment, style) &&
                        SkiaHarfBuzzTextShaper.Shared.TryMeasureShapedWidth(segment, activeFont, style, out float shapedSegmentSpaced, forceRightToLeft: false))
                    {
                        totalWidth += shapedSegmentSpaced;
                    }
                    else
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
                    }

                    if (r + 1 < runs.Count)
                    {
                        totalWidth += letterSpacing;
                    }
                }
            }
            finally
            {
                runLease.Dispose();
            }
        }

        return Math.Max(0f, totalWidth);
    }

    private float MeasureUnidirectionalRunWidth(
        string runText,
        bool isRtl,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float letterSpacing)
    {
        if (!isRtl)
        {
            return MeasureLtrLineWidth(runText, primaryFont, style, hasLetterSpacing, letterSpacing);
        }

        if (!TryGetFallbackRuns(runText, primaryFont, style, out List<TextRun>? fontRuns) || fontRuns is null)
        {
            if (SkiaHarfBuzzTextShaper.Shared.TryMeasureShapedWidth(runText, primaryFont, style, out float shapedRtlWidth, forceRightToLeft: true))
            {
                return shapedRtlWidth;
            }

            if (SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable &&
                SharedHitTestShapers.IsAvailable &&
                TryShapeVisualClusters(
                    runText,
                    primaryFont,
                    letterSpacing,
                    out _,
                    out float clusterRtlWidth,
                    out _,
                    forceRightToLeft: true))
            {
                return clusterRtlWidth;
            }

            if (!hasLetterSpacing)
            {
                return Math.Max(0f, primaryFont.MeasureText(runText));
            }

            return ComputeGlyphTotalWidth(primaryFont.GetGlyphWidths(runText), letterSpacing);
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float totalWidth = 0f;

        for (int v = 0; v < fontRuns.Count; v++)
        {
            int r = fontRuns.Count - 1 - v;
            TextRun run = fontRuns[r];
            string segment = runText.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            ScopedFont runLease = usePrimary ? default : AcquireScopedFont(run.Typeface, primaryFont.Size, style.Slant);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                if (SkiaHarfBuzzTextShaper.Shared.TryMeasureShapedWidth(segment, activeFont, style, out float shapedSegWidth, forceRightToLeft: true))
                {
                    totalWidth += shapedSegWidth;
                }
                else if (SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable &&
                         SharedHitTestShapers.IsAvailable &&
                         TryShapeVisualClusters(
                             segment,
                             activeFont,
                             letterSpacing,
                             out _,
                             out float clusterSegWidth,
                             out _,
                             forceRightToLeft: true))
                {
                    totalWidth += clusterSegWidth;
                }
                else if (!hasLetterSpacing)
                {
                    totalWidth += Math.Max(0f, activeFont.MeasureText(segment));
                }
                else
                {
                    totalWidth += ComputeGlyphTotalWidth(activeFont.GetGlyphWidths(segment), letterSpacing);
                }

                if (hasLetterSpacing && v + 1 < fontRuns.Count)
                {
                    totalWidth += letterSpacing;
                }
            }
            finally
            {
                runLease.Dispose();
            }
        }

        return Math.Max(0f, totalWidth);
    }

    internal bool TryGetFallbackRuns(
        string text,
        SKFont primaryFont,
        MacTextStyle style,
        out List<TextRun>? runs)
    {
        runs = null;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        if (!MayContainEmojiCluster(text) && !HasMissingGlyphs(text, primaryFont))
        {
            return false;
        }

        List<TextRun> segmented = SegmentRuns(text, primaryFont, style);
        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        if (segmented.Count == 0 ||
            (segmented.Count == 1 && segmented[0].Typeface.Handle == primaryTypeface.Handle))
        {
            return false;
        }

        runs = segmented;
        return true;
    }

    /// <summary>
    /// Lays out <paramref name="text"/> into immutable wrapped lines, backed by a bounded thread-safe
    /// width-interval LRU cache for strings up to <see cref="MaxCachedTextLength"/> characters.
    /// Callers MUST NOT attempt to mutate the returned read-only line sequence.
    /// </summary>
    public IReadOnlyList<string> LayoutTextLinesCached(
        string text,
        SKFont primaryFont,
        MacTextStyle style,
        float maxWidth) =>
        LayoutTextLinesCachedCore(text, primaryFont, style, maxWidth, out _);

    private IReadOnlyList<string> LayoutTextLinesCachedCore(
        string text,
        SKFont primaryFont,
        MacTextStyle style,
        float maxWidth,
        out float cachedMaxLineWidth)
    {
        if (primaryFont is null)
        {
            throw new ArgumentNullException(nameof(primaryFont));
        }

        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text))
        {
            cachedMaxLineWidth = 0f;
            return EmptySingleLine;
        }

        bool shouldWrap = style.WordWrap &&
                          maxWidth > 0f &&
                          !float.IsPositiveInfinity(maxWidth) &&
                          !float.IsNaN(maxWidth);

        bool cacheable = text.Length <= MaxCachedTextLength;
        SKTypeface typeface = primaryFont.Typeface ?? SKTypeface.Default;
        LayoutBaseKey baseKey = default;
        int requestedMaxWidthQ = -1;
        LinkedListNode<LayoutCacheEntry>? deferredUnwrappedNode = null;
        string[]? deferredUnwrappedLines = null;

        if (cacheable)
        {
            baseKey = BuildLayoutBaseKey(text, typeface.Handle, primaryFont.Size, style);
            requestedMaxWidthQ = shouldWrap ? QuantizeWidth(maxWidth) : -1;

            lock (_layoutCacheSync)
            {
                if (_layoutBuckets.TryGetValue(baseKey, out List<LinkedListNode<LayoutCacheEntry>>? bucket))
                {
                    for (int i = bucket.Count - 1; i >= 0; i--)
                    {
                        LinkedListNode<LayoutCacheEntry> node = bucket[i];
                        LayoutCacheEntry entry = node.Value;

                        if (!ReferenceEquals(entry.Typeface, typeface) ||
                            entry.Typeface.Handle != typeface.Handle)
                        {
                            RemoveLayoutNodeLocked(bucket, i, baseKey);
                            continue;
                        }

                        if (!shouldWrap)
                        {
                            if (entry.RequestedMaxWidthQ == -1 || float.IsPositiveInfinity(entry.ValidMaxWidth))
                            {
                                PromoteToMostRecentLocked(_layoutLru, node);
                                Interlocked.Increment(ref _layoutCacheHits);
                                cachedMaxLineWidth = entry.MaxLineWidth;
                                return entry.Lines;
                            }
                        }
                        else
                        {
                            if (entry.RequestedMaxWidthQ == requestedMaxWidthQ)
                            {
                                PromoteToMostRecentLocked(_layoutLru, node);
                                Interlocked.Increment(ref _layoutCacheHits);
                                cachedMaxLineWidth = entry.MaxLineWidth;
                                return entry.Lines;
                            }

                            if (!float.IsNaN(entry.ValidMinWidth))
                            {
                                if (maxWidth + FloatMatchEpsilon >= entry.ValidMinWidth &&
                                    maxWidth < entry.ValidMaxWidth)
                                {
                                    PromoteToMostRecentLocked(_layoutLru, node);
                                    Interlocked.Increment(ref _layoutCacheHits);
                                    cachedMaxLineWidth = entry.MaxLineWidth;
                                    return entry.Lines;
                                }
                            }
                            else if (entry.RequestedMaxWidthQ == -1 && deferredUnwrappedNode is null)
                            {
                                deferredUnwrappedNode = node;
                                deferredUnwrappedLines = entry.Lines;
                            }
                        }
                    }
                }
            }
        }

        // If an unwrapped entry existed whose line widths had not been measured yet, measure once
        // outside the lock and promote it to a cache hit whenever the requested width already fits.
        if (deferredUnwrappedNode is not null && deferredUnwrappedLines is not null)
        {
            float widest = 0f;
            for (int i = 0; i < deferredUnwrappedLines.Length; i++)
            {
                float lineWidth = MeasureLineWidth(deferredUnwrappedLines[i], primaryFont, style);
                if (lineWidth > widest)
                {
                    widest = lineWidth;
                }
            }

            lock (_layoutCacheSync)
            {
                if (ReferenceEquals(deferredUnwrappedNode.List, _layoutLru) &&
                    ReferenceEquals(deferredUnwrappedNode.Value.Typeface, typeface) &&
                    deferredUnwrappedNode.Value.Typeface.Handle == typeface.Handle)
                {
                    deferredUnwrappedNode.Value = deferredUnwrappedNode.Value.WithMeasuredUnwrappedWidth(widest);
                    if (maxWidth + FloatMatchEpsilon >= widest)
                    {
                        PromoteToMostRecentLocked(_layoutLru, deferredUnwrappedNode);
                        Interlocked.Increment(ref _layoutCacheHits);
                        cachedMaxLineWidth = widest;
                        return deferredUnwrappedLines;
                    }
                }
            }
        }

        Interlocked.Increment(ref _layoutCacheMisses);

        string[] lines = ComputeLayoutLinesArray(
            text,
            primaryFont,
            style,
            shouldWrap,
            maxWidth,
            out float validMinWidth,
            out float validMaxWidth,
            out float maxLineWidth);

        cachedMaxLineWidth = maxLineWidth;

        if (cacheable)
        {
            StoreLayoutLines(baseKey, requestedMaxWidthQ, typeface, lines, validMinWidth, validMaxWidth, maxLineWidth);
        }

        return lines;
    }

    internal List<string> LayoutTextLines(string text, SKFont primaryFont, MacTextStyle style, float maxWidth)
    {
        IReadOnlyList<string> cached = LayoutTextLinesCached(text, primaryFont, style, maxWidth);
        var copy = new List<string>(cached.Count);
        for (int i = 0; i < cached.Count; i++)
        {
            copy.Add(cached[i]);
        }

        return copy;
    }

    private string[] ComputeLayoutLinesArray(
        string text,
        SKFont primaryFont,
        MacTextStyle style,
        bool shouldWrap,
        float maxWidth,
        out float validMinWidth,
        out float validMaxWidth,
        out float maxLineWidth)
    {
        bool hasNewLines = text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0;

        // Fast path: single unwrapped line with no newline characters avoids List<string> allocation entirely.
        if (!shouldWrap && !hasNewLines)
        {
            validMinWidth = float.NaN;
            validMaxWidth = float.PositiveInfinity;
            maxLineWidth = float.NaN;
            return new[] { text };
        }

        bool needObliquePrimary = shouldWrap &&
                                  NeedsSyntheticOblique(style.Slant, primaryFont.Typeface) &&
                                  Math.Abs(primaryFont.SkewX) < GeometryEpsilon;
        using ScopedFont obliquePrimary = needObliquePrimary
            ? new ScopedFont(CreateFont(primaryFont.Typeface ?? SKTypeface.Default, primaryFont.Size, style.Slant))
            : default;
        SKFont activePrimaryFont = needObliquePrimary ? obliquePrimary.Font : primaryFont;

        // Fast path: single-paragraph wrapped text that fits on one line avoids List<string> and token buffers.
        if (shouldWrap && !hasNewLines)
        {
            float singleWidth = MeasureLineWidth(text, activePrimaryFont, style);
            if (singleWidth <= maxWidth)
            {
                validMinWidth = singleWidth;
                validMaxWidth = float.PositiveInfinity;
                maxLineWidth = singleWidth;
                return new[] { text };
            }
        }

        validMinWidth = shouldWrap ? 0f : float.NaN;
        validMaxWidth = float.PositiveInfinity;
        maxLineWidth = shouldWrap ? 0f : float.NaN;

        var result = new List<string>();
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            bool isEnd = i == text.Length;
            bool isNewLine = !isEnd && (text[i] == '\n' || text[i] == '\r');
            if (!isEnd && !isNewLine)
            {
                continue;
            }

            string paragraph = text.Substring(start, i - start);
            if (!shouldWrap || paragraph.Length == 0)
            {
                result.Add(paragraph);
            }
            else
            {
                WrapParagraph(
                    paragraph,
                    activePrimaryFont,
                    style,
                    maxWidth,
                    result,
                    ref validMinWidth,
                    ref validMaxWidth,
                    ref maxLineWidth);
            }

            if (!isEnd && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            start = i + 1;
        }

        return result.ToArray();
    }

    internal string TruncateLine(
        string line,
        SKFont primaryFont,
        MacTextStyle style,
        float maxWidth,
        MacTextTrimming trimming)
    {
        if (string.IsNullOrEmpty(line) || trimming == MacTextTrimming.None)
        {
            return line;
        }

        if (MeasureLineWidth(line, primaryFont, style) <= maxWidth)
        {
            return line;
        }

        float ellipsisWidth = MeasureLineWidth(Ellipsis, primaryFont, style);
        if (ellipsisWidth >= maxWidth)
        {
            return maxWidth > 0f ? Ellipsis : string.Empty;
        }

        // Binary search for the longest prefix that fits with the trailing ellipsis.
        int low = 0;
        int high = line.Length;
        int bestLength = 0;

        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            int adjustedMid = AlignToCodePointBoundary(line, mid);
            string candidate = line.Substring(0, adjustedMid).TrimEnd() + Ellipsis;

            if (MeasureLineWidth(candidate, primaryFont, style) <= maxWidth)
            {
                bestLength = adjustedMid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        if (bestLength <= 0)
        {
            return Ellipsis;
        }

        if (trimming == MacTextTrimming.WordEllipsis)
        {
            int wordBreak = FindPreviousWordBoundary(line, bestLength);
            if (wordBreak > 0)
            {
                bestLength = wordBreak;
            }
        }

        string prefix = line.Substring(0, bestLength).TrimEnd();
        return prefix.Length == 0 ? Ellipsis : prefix + Ellipsis;
    }

    internal static float ComputeGlyphTotalWidth(float[] widths, float letterSpacing)
    {
        if (widths.Length == 0)
        {
            return 0f;
        }

        float total = 0f;
        for (int i = 0; i < widths.Length; i++)
        {
            total += widths[i];
        }

        if (widths.Length > 1)
        {
            total += (widths.Length - 1) * letterSpacing;
        }

        return Math.Max(0f, total);
    }

    internal static bool IsCjkChar(char ch) => SkiaTypefaceCache.IsCjkCodePoint(ch);

    private void WrapParagraph(
        string paragraph,
        SKFont activePrimaryFont,
        MacTextStyle style,
        float maxWidth,
        List<string> output,
        ref float validMinWidth,
        ref float validMaxWidth,
        ref float maxLineWidth)
    {
        float paragraphWidth = MeasureLineWidth(paragraph, activePrimaryFont, style);
        if (paragraphWidth <= maxWidth)
        {
            if (paragraphWidth > validMinWidth)
            {
                validMinWidth = paragraphWidth;
            }

            if (paragraphWidth > maxLineWidth)
            {
                maxLineWidth = paragraphWidth;
            }

            output.Add(paragraph);
            return;
        }

        if (paragraphWidth < validMaxWidth)
        {
            validMaxWidth = paragraphWidth;
        }

        float letterSpacing = style.LetterSpacing;
        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
        float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;
        bool isBiDi = ResolveBiDiRunsIfNeeded(paragraph, style.FlowDirection) is not null;

        // O(N) fast path: pure LTR non-complex paragraphs with non-negative letter spacing
        // compute per-codepoint prefix-sum advances ONCE and slice token/line widths in O(1).
        if (!isBiDi &&
            (!hasLetterSpacing || effectiveSpacing >= 0f) &&
            !RequiresComplexShapingOrMarks(paragraph, style) &&
            TryBuildSimplePrefixAdvances(
                paragraph,
                activePrimaryFont,
                style,
                effectiveSpacing,
                out double[]? pooledArray,
                out double[]? cumAdvances) &&
            cumAdvances is not null)
        {
            try
            {
                WrapParagraphFromPrefixAdvances(
                    paragraph,
                    cumAdvances,
                    effectiveSpacing,
                    maxWidth,
                    output,
                    ref validMinWidth,
                    ref validMaxWidth,
                    ref maxLineWidth);
                return;
            }
            finally
            {
#if NET8_0_OR_GREATER
                if (pooledArray is not null)
                {
                    ArrayPool<double>.Shared.Return(pooledArray);
                }
#else
                _ = pooledArray;
#endif
            }
        }

        WrapParagraphComplex(
            paragraph,
            activePrimaryFont,
            style,
            hasLetterSpacing,
            effectiveSpacing,
            maxWidth,
            output,
            ref validMinWidth,
            ref validMaxWidth,
            ref maxLineWidth);
    }

    private bool TryBuildSimplePrefixAdvances(
        string paragraph,
        SKFont activePrimaryFont,
        MacTextStyle style,
        float effectiveSpacing,
        out double[]? pooledArray,
        out double[]? cumAdvances)
    {
        pooledArray = null;
        cumAdvances = null;

        int requiredLength = paragraph.Length + 1;
        double[] buffer;
#if NET8_0_OR_GREATER
        pooledArray = ArrayPool<double>.Shared.Rent(requiredLength);
        buffer = pooledArray;
#else
        buffer = new double[requiredLength];
#endif

        try
        {
            buffer[0] = 0.0;
            double running = 0.0;

            if (!TryGetFallbackRuns(paragraph, activePrimaryFont, style, out List<TextRun>? runs) || runs is null)
            {
                float[] widths = activePrimaryFont.GetGlyphWidths(paragraph);
                int offset = 0;
                int glyphIndex = 0;
                while (offset < paragraph.Length)
                {
                    int nextOffset = AdvanceOneCodePoint(paragraph, offset);
                    float glyphW = glyphIndex < widths.Length
                        ? widths[glyphIndex]
                        : activePrimaryFont.MeasureText(paragraph.Substring(offset, nextOffset - offset));
                    if (float.IsNaN(glyphW) || float.IsInfinity(glyphW) || glyphW < 0f)
                    {
                        glyphW = 0f;
                    }

                    running += glyphW + effectiveSpacing;
                    for (int k = offset + 1; k <= nextOffset; k++)
                    {
                        buffer[k] = running;
                    }

                    glyphIndex++;
                    offset = nextOffset;
                }

                cumAdvances = buffer;
                return true;
            }

            SKTypeface primaryTypeface = activePrimaryFont.Typeface ?? SKTypeface.Default;
            for (int r = 0; r < runs.Count; r++)
            {
                TextRun run = runs[r];
                string segment = paragraph.Substring(run.Start, run.Length);
                if (RequiresComplexShapingOrMarks(segment, style))
                {
#if NET8_0_OR_GREATER
                    if (pooledArray is not null)
                    {
                        ArrayPool<double>.Shared.Return(pooledArray);
                        pooledArray = null;
                    }
#endif
                    return false;
                }

                bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
                ScopedFont runLease = usePrimary ? default : AcquireScopedFont(run.Typeface, activePrimaryFont.Size, style.Slant);
                try
                {
                    SKFont activeFont = usePrimary ? activePrimaryFont : runLease.Font;
                    float[] widths = activeFont.GetGlyphWidths(segment);
                    int segOffset = 0;
                    int glyphIndex = 0;
                    while (segOffset < segment.Length)
                    {
                        int nextSegOffset = AdvanceOneCodePoint(segment, segOffset);
                        float glyphW = glyphIndex < widths.Length
                            ? widths[glyphIndex]
                            : activeFont.MeasureText(segment.Substring(segOffset, nextSegOffset - segOffset));
                        if (float.IsNaN(glyphW) || float.IsInfinity(glyphW) || glyphW < 0f)
                        {
                            glyphW = 0f;
                        }

                        running += glyphW + effectiveSpacing;
                        int absStart = run.Start + segOffset;
                        int absEnd = run.Start + nextSegOffset;
                        for (int k = absStart + 1; k <= absEnd; k++)
                        {
                            buffer[k] = running;
                        }

                        glyphIndex++;
                        segOffset = nextSegOffset;
                    }
                }
                finally
                {
                    runLease.Dispose();
                }
            }

            cumAdvances = buffer;
            return true;
        }
        catch
        {
#if NET8_0_OR_GREATER
            if (pooledArray is not null)
            {
                ArrayPool<double>.Shared.Return(pooledArray);
                pooledArray = null;
            }
#endif
            throw;
        }
    }

    private static float SlicePrefixAdvanceWidth(double[] cumAdvances, int start, int end, float effectiveSpacing)
    {
        if (end <= start)
        {
            return 0f;
        }

        double raw = (cumAdvances[end] - cumAdvances[start]) - effectiveSpacing;
        return raw > 0.0 ? (float)raw : 0f;
    }

    private static void WrapParagraphFromPrefixAdvances(
        string paragraph,
        double[] cumAdvances,
        float effectiveSpacing,
        float maxWidth,
        List<string> output,
        ref float validMinWidth,
        ref float validMaxWidth,
        ref float maxLineWidth)
    {
        int beforeCount = output.Count;
        List<WrapToken> tokens = TokenizeForWrapSpans(paragraph);
        int lineStart = -1;
        int lineEnd = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            WrapToken token = tokens[i];
            if (lineStart < 0 && token.IsWhitespace)
            {
                continue;
            }

            int candStart = lineStart < 0 ? token.Start : lineStart;
            int candEnd = token.Start + token.Length;
            float candWidth = SlicePrefixAdvanceWidth(cumAdvances, candStart, candEnd, effectiveSpacing);

            if (candWidth <= maxWidth)
            {
                if (!token.IsWhitespace && candWidth > validMinWidth)
                {
                    validMinWidth = candWidth;
                }

                lineStart = candStart;
                lineEnd = candEnd;
                continue;
            }

            if (candWidth < validMaxWidth)
            {
                validMaxWidth = candWidth;
            }

            if (lineStart >= 0)
            {
                int trimmedEnd = TrimEndIndex(paragraph, lineStart, lineEnd);
                string emitted = paragraph.Substring(lineStart, trimmedEnd - lineStart);
                float emittedWidth = SlicePrefixAdvanceWidth(cumAdvances, lineStart, trimmedEnd, effectiveSpacing);
                if (emittedWidth <= maxWidth && emittedWidth > validMinWidth)
                {
                    validMinWidth = emittedWidth;
                }

                if (emittedWidth > maxLineWidth)
                {
                    maxLineWidth = emittedWidth;
                }

                output.Add(emitted);
                lineStart = -1;
                lineEnd = -1;
            }

            if (token.IsWhitespace)
            {
                continue;
            }

            float tokenWidth = SlicePrefixAdvanceWidth(cumAdvances, token.Start, candEnd, effectiveSpacing);
            if (tokenWidth <= maxWidth)
            {
                if (tokenWidth > validMinWidth)
                {
                    validMinWidth = tokenWidth;
                }

                lineStart = token.Start;
                lineEnd = candEnd;
            }
            else
            {
                if (tokenWidth < validMaxWidth)
                {
                    validMaxWidth = tokenWidth;
                }

                BreakLongTokenFromPrefixAdvances(
                    paragraph,
                    token.Start,
                    candEnd,
                    cumAdvances,
                    effectiveSpacing,
                    maxWidth,
                    output,
                    ref validMinWidth,
                    ref validMaxWidth,
                    ref maxLineWidth,
                    out lineStart,
                    out lineEnd);
            }
        }

        if (lineStart >= 0)
        {
            int trimmedEnd = TrimEndIndex(paragraph, lineStart, lineEnd);
            string emitted = paragraph.Substring(lineStart, trimmedEnd - lineStart);
            float emittedWidth = SlicePrefixAdvanceWidth(cumAdvances, lineStart, trimmedEnd, effectiveSpacing);
            if (emittedWidth <= maxWidth && emittedWidth > validMinWidth)
            {
                validMinWidth = emittedWidth;
            }

            if (emittedWidth > maxLineWidth)
            {
                maxLineWidth = emittedWidth;
            }

            output.Add(emitted);
        }
        else if (output.Count == beforeCount)
        {
            output.Add(string.Empty);
        }
    }

    private static void BreakLongTokenFromPrefixAdvances(
        string paragraph,
        int tokenStart,
        int tokenEnd,
        double[] cumAdvances,
        float effectiveSpacing,
        float maxWidth,
        List<string> output,
        ref float validMinWidth,
        ref float validMaxWidth,
        ref float maxLineWidth,
        out int remainderStart,
        out int remainderEnd)
    {
        int pos = tokenStart;
        while (pos < tokenEnd)
        {
            int bestEnd = pos;
            int scan = pos;
            while (scan < tokenEnd)
            {
                int next = AdvanceOneCodePoint(paragraph, scan);
                float width = SlicePrefixAdvanceWidth(cumAdvances, pos, next, effectiveSpacing);
                if (width <= maxWidth)
                {
                    bestEnd = next;
                    scan = next;
                }
                else
                {
                    if (width < validMaxWidth)
                    {
                        validMaxWidth = width;
                    }

                    break;
                }
            }

            float pieceWidth;
            if (bestEnd <= pos)
            {
                bestEnd = AdvanceOneCodePoint(paragraph, pos);
                pieceWidth = SlicePrefixAdvanceWidth(cumAdvances, pos, bestEnd, effectiveSpacing);
                if (bestEnd < tokenEnd)
                {
                    int nextAfterForced = AdvanceOneCodePoint(paragraph, bestEnd);
                    float twoUnitWidth = SlicePrefixAdvanceWidth(cumAdvances, pos, nextAfterForced, effectiveSpacing);
                    if (twoUnitWidth > maxWidth && twoUnitWidth < validMaxWidth)
                    {
                        validMaxWidth = twoUnitWidth;
                    }
                }
            }
            else
            {
                pieceWidth = SlicePrefixAdvanceWidth(cumAdvances, pos, bestEnd, effectiveSpacing);
                if (pieceWidth > validMinWidth)
                {
                    validMinWidth = pieceWidth;
                }
            }

            if (pieceWidth > maxLineWidth)
            {
                maxLineWidth = pieceWidth;
            }

            if (bestEnd < tokenEnd)
            {
                output.Add(paragraph.Substring(pos, bestEnd - pos));
                pos = bestEnd;
            }
            else
            {
                remainderStart = pos;
                remainderEnd = bestEnd;
                return;
            }
        }

        remainderStart = -1;
        remainderEnd = -1;
    }

    private void WrapParagraphComplex(
        string paragraph,
        SKFont activePrimaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float effectiveSpacing,
        float maxWidth,
        List<string> output,
        ref float validMinWidth,
        ref float validMaxWidth,
        ref float maxLineWidth)
    {
        int beforeCount = output.Count;
        List<WrapToken> tokens = TokenizeForWrapSpans(paragraph);
        int lineStart = -1;
        int lineEnd = -1;
        int lineTokenCount = 0;
        float currentWidth = 0f;
        bool currentWidthIsExact = true;
        bool allowIncrementalFastAccept = !hasLetterSpacing || effectiveSpacing >= 0f;
        float verifyMargin = Math.Max(activePrimaryFont.Size * 1.25f, maxWidth * 0.08f);

        for (int i = 0; i < tokens.Count; i++)
        {
            WrapToken token = tokens[i];
            if (lineStart < 0 && token.IsWhitespace)
            {
                continue;
            }

            int tokenEnd = token.Start + token.Length;
            string tokenText = paragraph.Substring(token.Start, token.Length);
            float tokenWidth = MeasureLineWidth(tokenText, activePrimaryFont, style);

            if (lineStart < 0)
            {
                if (tokenWidth <= maxWidth)
                {
                    if (tokenWidth > validMinWidth)
                    {
                        validMinWidth = tokenWidth;
                    }

                    lineStart = token.Start;
                    lineEnd = tokenEnd;
                    lineTokenCount = 1;
                    currentWidth = tokenWidth;
                    currentWidthIsExact = true;
                }
                else
                {
                    if (tokenWidth < validMaxWidth)
                    {
                        validMaxWidth = tokenWidth;
                    }

                    BreakLongTokenComplex(
                        paragraph,
                        token.Start,
                        tokenEnd,
                        activePrimaryFont,
                        style,
                        maxWidth,
                        output,
                        ref validMinWidth,
                        ref validMaxWidth,
                        ref maxLineWidth,
                        out lineStart,
                        out lineEnd,
                        out currentWidth);
                    lineTokenCount = lineStart >= 0 ? 1 : 0;
                    currentWidthIsExact = true;
                }

                continue;
            }

            float approxCandWidth = currentWidth + (hasLetterSpacing ? effectiveSpacing : 0f) + tokenWidth;
            if (allowIncrementalFastAccept && approxCandWidth <= maxWidth - verifyMargin)
            {
                lineEnd = tokenEnd;
                lineTokenCount++;
                currentWidth = approxCandWidth;
                currentWidthIsExact = false;
                continue;
            }

            string candidateText = paragraph.Substring(lineStart, tokenEnd - lineStart);
            float exactCandWidth = MeasureLineWidth(candidateText, activePrimaryFont, style);
            if (exactCandWidth <= maxWidth)
            {
                if ((!token.IsWhitespace || (hasLetterSpacing && effectiveSpacing < 0f)) &&
                    exactCandWidth > validMinWidth)
                {
                    validMinWidth = exactCandWidth;
                }

                lineEnd = tokenEnd;
                lineTokenCount++;
                currentWidth = exactCandWidth;
                currentWidthIsExact = true;
                continue;
            }

            // Guard against rare positive-kerning fonts where an unverified fast-accepted line
            // exceeded maxWidth before this token.
            if (!currentWidthIsExact && lineTokenCount > 1)
            {
                bool backtracked = false;
                float currentExact = MeasureLineWidth(paragraph.Substring(lineStart, lineEnd - lineStart), activePrimaryFont, style);
                while (currentExact > maxWidth && lineTokenCount > 1 && i > 0)
                {
                    if (currentExact < validMaxWidth)
                    {
                        validMaxWidth = currentExact;
                    }

                    i--;
                    lineTokenCount--;
                    token = tokens[i];
                    tokenEnd = token.Start + token.Length;
                    lineEnd = tokens[i - 1].Start + tokens[i - 1].Length;
                    backtracked = true;
                    currentExact = MeasureLineWidth(paragraph.Substring(lineStart, lineEnd - lineStart), activePrimaryFont, style);
                }

                if (backtracked)
                {
                    tokenText = paragraph.Substring(token.Start, token.Length);
                    tokenWidth = MeasureLineWidth(tokenText, activePrimaryFont, style);
                    exactCandWidth = MeasureLineWidth(paragraph.Substring(lineStart, tokenEnd - lineStart), activePrimaryFont, style);
                }
            }

            if (exactCandWidth > maxWidth && exactCandWidth < validMaxWidth)
            {
                validMaxWidth = exactCandWidth;
            }

            int trimmedEnd = TrimEndIndex(paragraph, lineStart, lineEnd);
            string emitted = paragraph.Substring(lineStart, trimmedEnd - lineStart);
            float emittedWidth = MeasureLineWidth(emitted, activePrimaryFont, style);
            if (emittedWidth <= maxWidth && emittedWidth > validMinWidth)
            {
                validMinWidth = emittedWidth;
            }

            if (emittedWidth > maxLineWidth)
            {
                maxLineWidth = emittedWidth;
            }

            output.Add(emitted);
            lineStart = -1;
            lineEnd = -1;
            lineTokenCount = 0;
            currentWidth = 0f;
            currentWidthIsExact = true;

            if (token.IsWhitespace)
            {
                continue;
            }

            if (tokenWidth <= maxWidth)
            {
                if (tokenWidth > validMinWidth)
                {
                    validMinWidth = tokenWidth;
                }

                lineStart = token.Start;
                lineEnd = tokenEnd;
                lineTokenCount = 1;
                currentWidth = tokenWidth;
                currentWidthIsExact = true;
            }
            else
            {
                if (tokenWidth < validMaxWidth)
                {
                    validMaxWidth = tokenWidth;
                }

                BreakLongTokenComplex(
                    paragraph,
                    token.Start,
                    tokenEnd,
                    activePrimaryFont,
                    style,
                    maxWidth,
                    output,
                    ref validMinWidth,
                    ref validMaxWidth,
                    ref maxLineWidth,
                    out lineStart,
                    out lineEnd,
                    out currentWidth);
                lineTokenCount = lineStart >= 0 ? 1 : 0;
                currentWidthIsExact = true;
            }
        }

        if (lineStart >= 0)
        {
            int trimmedEnd = TrimEndIndex(paragraph, lineStart, lineEnd);
            string emitted = paragraph.Substring(lineStart, trimmedEnd - lineStart);
            float emittedWidth = MeasureLineWidth(emitted, activePrimaryFont, style);
            if (emittedWidth <= maxWidth && emittedWidth > validMinWidth)
            {
                validMinWidth = emittedWidth;
            }

            if (emittedWidth > maxLineWidth)
            {
                maxLineWidth = emittedWidth;
            }

            output.Add(emitted);
        }
        else if (output.Count == beforeCount)
        {
            output.Add(string.Empty);
        }
    }

    private void BreakLongTokenComplex(
        string paragraph,
        int tokenStart,
        int tokenEnd,
        SKFont activePrimaryFont,
        MacTextStyle style,
        float maxWidth,
        List<string> output,
        ref float validMinWidth,
        ref float validMaxWidth,
        ref float maxLineWidth,
        out int remainderStart,
        out int remainderEnd,
        out float remainderWidth)
    {
        int pos = tokenStart;
        while (pos < tokenEnd)
        {
            int prevFit = pos;
            float prevFitWidth = 0f;
            int probe = pos;
            int step = 1;
            int overBound = tokenEnd;
            bool foundOverflow = false;

            // Galloping (exponential) probe avoids O(N^2) measurement over the full remaining token.
            while (probe < tokenEnd)
            {
                int target = pos + step;
                if (target > tokenEnd)
                {
                    target = tokenEnd;
                }

                int nextProbe = target == tokenEnd ? tokenEnd : AlignToComplexBreakBoundary(paragraph, target);
                if (nextProbe <= probe)
                {
                    nextProbe = AdvanceComplexBreakUnit(paragraph, probe, tokenEnd);
                }

                float width = MeasureLineWidth(paragraph.Substring(pos, nextProbe - pos), activePrimaryFont, style);
                if (width <= maxWidth)
                {
                    prevFit = nextProbe;
                    prevFitWidth = width;
                    probe = nextProbe;
                    if (probe >= tokenEnd)
                    {
                        break;
                    }

                    int remaining = tokenEnd - pos;
                    step = step <= (remaining >> 1) ? (step << 1) : remaining;
                }
                else
                {
                    overBound = nextProbe;
                    if (width < validMaxWidth)
                    {
                        validMaxWidth = width;
                    }

                    foundOverflow = true;
                    break;
                }
            }

            int bestEnd = prevFit;
            float bestWidth = prevFitWidth;

            if (foundOverflow)
            {
                int low = prevFit + 1;
                int high = overBound - 1;
                while (low <= high)
                {
                    int mid = low + ((high - low) >> 1);
                    int adjusted = AlignToComplexBreakBoundary(paragraph, mid);
                    if (adjusted <= bestEnd)
                    {
                        low = mid + 1;
                        continue;
                    }

                    if (adjusted >= overBound)
                    {
                        high = mid - 1;
                        continue;
                    }

                    float width = MeasureLineWidth(paragraph.Substring(pos, adjusted - pos), activePrimaryFont, style);
                    if (width <= maxWidth)
                    {
                        bestEnd = adjusted;
                        bestWidth = width;
                        low = mid + 1;
                    }
                    else
                    {
                        if (width < validMaxWidth)
                        {
                            validMaxWidth = width;
                        }

                        overBound = adjusted;
                        high = mid - 1;
                    }
                }
            }

            if (bestEnd <= pos)
            {
                bestEnd = AdvanceComplexBreakUnit(paragraph, pos, tokenEnd);
                bestWidth = MeasureLineWidth(paragraph.Substring(pos, bestEnd - pos), activePrimaryFont, style);
                if (bestEnd < tokenEnd)
                {
                    int nextAfter = AdvanceComplexBreakUnit(paragraph, bestEnd, tokenEnd);
                    float twoUnitWidth = MeasureLineWidth(paragraph.Substring(pos, nextAfter - pos), activePrimaryFont, style);
                    if (twoUnitWidth > maxWidth && twoUnitWidth < validMaxWidth)
                    {
                        validMaxWidth = twoUnitWidth;
                    }
                }
            }
            else if (bestWidth > validMinWidth)
            {
                validMinWidth = bestWidth;
            }

            if (bestWidth > maxLineWidth)
            {
                maxLineWidth = bestWidth;
            }

            if (bestEnd < tokenEnd)
            {
                output.Add(paragraph.Substring(pos, bestEnd - pos));
                pos = bestEnd;
            }
            else
            {
                remainderStart = pos;
                remainderEnd = bestEnd;
                remainderWidth = bestWidth;
                return;
            }
        }

        remainderStart = -1;
        remainderEnd = -1;
        remainderWidth = 0f;
    }

    private static int TrimEndIndex(string text, int start, int end)
    {
        int trimmed = end;
        while (trimmed > start && char.IsWhiteSpace(text[trimmed - 1]))
        {
            trimmed--;
        }

        return trimmed;
    }

    private static int AdvanceComplexBreakUnit(string text, int index, int limit)
    {
        if (index >= limit)
        {
            return limit;
        }

        int clusterEnd = MacGraphemeCluster.GetNextClusterEnd(text, index);
        if (clusterEnd <= index)
        {
            clusterEnd = AdvanceOneCodePoint(text, index);
        }

        return clusterEnd > limit ? limit : clusterEnd;
    }

    private static int AlignToComplexBreakBoundary(string text, int index)
    {
        int aligned = AlignToCodePointBoundary(text, index);
        if (aligned <= 0 || aligned >= text.Length)
        {
            return aligned;
        }

        int prevStart = MacGraphemeCluster.GetPreviousClusterStart(text, aligned);
        if (prevStart < aligned)
        {
            int prevEnd = MacGraphemeCluster.GetNextClusterEnd(text, prevStart);
            if (prevEnd > aligned)
            {
                return prevStart;
            }
        }

        return aligned;
    }

    private List<TextRun> SegmentRuns(string text, SKFont primaryFont, MacTextStyle style)
    {
        var runs = new List<TextRun>();
        if (text.Length == 0)
        {
            return runs;
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        SKTypeface currentTypeface = primaryTypeface;
        SKTypeface? cachedEmojiTypeface = null;
        bool resolvedEmojiTypeface = false;
        int runStart = 0;
        int clusterStart = 0;

        while (clusterStart < text.Length)
        {
            // Step strictly by Unicode Extended Grapheme Cluster (UAX #29) so ZWJ emoji chains,
            // VS16/keycap/flag/skin-tone sequences, and base + combining-mark sequences (Latin diacritics,
            // Arabic harakat, Hebrew niqqud, etc.) NEVER split across separate typeface runs.
            int clusterEnd = MacGraphemeCluster.GetNextClusterEnd(text, clusterStart);
            if (clusterEnd <= clusterStart)
            {
                clusterEnd = AdvanceOneCodePoint(text, clusterStart);
            }
            else if (clusterEnd > text.Length)
            {
                clusterEnd = text.Length;
            }

            int clusterLen = clusterEnd - clusterStart;
            int baseEnd = AdvanceOneCodePoint(text, clusterStart);
            if (baseEnd > clusterEnd)
            {
                baseEnd = clusterEnd;
            }

            int baseCodePoint = DecodeCodePoint(text, clusterStart, baseEnd);
            SKTypeface clusterTypeface;

            if (MacGraphemeCluster.IsClusterEmojiPreferred(text, clusterStart, clusterLen))
            {
                if (!resolvedEmojiTypeface)
                {
                    cachedEmojiTypeface = _typefaceCache.ResolveColorEmoji(style.Weight);
                    resolvedEmojiTypeface = true;
                }

                if (cachedEmojiTypeface is not null &&
                    cachedEmojiTypeface.Handle != IntPtr.Zero &&
                    EmojiTypefaceCoversCluster(cachedEmojiTypeface, text, clusterStart, clusterEnd, baseCodePoint))
                {
                    clusterTypeface = cachedEmojiTypeface;
                }
                else
                {
                    clusterTypeface = ResolveNonEmojiClusterTypeface(
                        text,
                        clusterStart,
                        baseEnd,
                        baseCodePoint,
                        primaryTypeface,
                        currentTypeface,
                        style);
                }
            }
            else
            {
                clusterTypeface = ResolveNonEmojiClusterTypeface(
                    text,
                    clusterStart,
                    baseEnd,
                    baseCodePoint,
                    primaryTypeface,
                    currentTypeface,
                    style);
            }

            if (clusterStart == 0)
            {
                currentTypeface = clusterTypeface;
                runStart = 0;
            }
            else if (clusterTypeface.Handle != currentTypeface.Handle)
            {
                runs.Add(new TextRun(runStart, clusterStart - runStart, currentTypeface));
                currentTypeface = clusterTypeface;
                runStart = clusterStart;
            }

            clusterStart = clusterEnd;
        }

        if (runStart < text.Length)
        {
            runs.Add(new TextRun(runStart, text.Length - runStart, currentTypeface));
        }

        return runs;
    }

    private SKTypeface ResolveNonEmojiClusterTypeface(
        string text,
        int clusterStart,
        int baseEnd,
        int baseCodePoint,
        SKTypeface primaryTypeface,
        SKTypeface currentTypeface,
        MacTextStyle style)
    {
        if (IsJoinerOrVariationSelector(baseCodePoint))
        {
            return clusterStart > 0 ? currentTypeface : primaryTypeface;
        }

        if (IsIgnoredForFallback(baseCodePoint) || primaryTypeface.ContainsGlyph(baseCodePoint))
        {
            return primaryTypeface;
        }

        if (currentTypeface.Handle != primaryTypeface.Handle && currentTypeface.ContainsGlyph(baseCodePoint))
        {
            return currentTypeface;
        }

        string baseGlyphText = text.Substring(clusterStart, baseEnd - clusterStart);
        SKTypeface fallback = _typefaceCache.Resolve(style.FontFamily, style.Weight, baseGlyphText, style.Slant);
        return fallback.ContainsGlyph(baseCodePoint) ? fallback : primaryTypeface;
    }

    private static bool EmojiTypefaceCoversCluster(
        SKTypeface emojiTypeface,
        string text,
        int clusterStart,
        int clusterEnd,
        int baseCodePoint)
    {
        if (baseCodePoint < 0x80)
        {
            // Keycap emoji clusters (e.g. "1️⃣", "#️⃣", "*️⃣") start with an ASCII base character;
            // require the emoji typeface to cover the enclosing keycap mark (U+20E3) so plain Latin
            // fallback fonts are never mistaken for color emoji fonts.
            return ContainsCodePoint(text, clusterStart, clusterEnd, 0x20E3) &&
                   emojiTypeface.ContainsGlyph(0x20E3);
        }

        if (emojiTypeface.ContainsGlyph(baseCodePoint))
        {
            return true;
        }

        int offset = AdvanceOneCodePoint(text, clusterStart);
        while (offset < clusterEnd)
        {
            int next = AdvanceOneCodePoint(text, offset);
            int cp = DecodeCodePoint(text, offset, next);
            if (!IsIgnoredForFallback(cp) && emojiTypeface.ContainsGlyph(cp))
            {
                return true;
            }

            offset = next;
        }

        return false;
    }

    private static bool ContainsCodePoint(string text, int startIndex, int endIndex, int targetCodePoint)
    {
        int offset = startIndex;
        while (offset < endIndex)
        {
            int next = AdvanceOneCodePoint(text, offset);
            if (next > endIndex)
            {
                next = endIndex;
            }

            if (DecodeCodePoint(text, offset, next) == targetCodePoint)
            {
                return true;
            }

            offset = next;
        }

        return false;
    }

    private static bool MayContainEmojiCluster(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch < 0x200D)
            {
                continue;
            }

            if (char.IsHighSurrogate(ch) ||
                ch == '\u200D' ||
                ch == '\u20E3' ||
                ch == '\uFE0F' ||
                (ch >= '\u2300' && ch <= '\u27BF') ||
                (ch >= '\u2B00' && ch <= '\u2BFF'))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasMissingGlyphs(string text, SKFont primaryFont)
    {
        if (text.Length == 0)
        {
            return false;
        }

        if (text.Length <= StackAllocGlyphThreshold)
        {
            int glyphCount = primaryFont.CountGlyphs(text);
            if (glyphCount <= 0)
            {
                return false;
            }

            if (glyphCount <= StackAllocGlyphThreshold)
            {
                Span<ushort> stackGlyphs = stackalloc ushort[glyphCount];
                primaryFont.GetGlyphs(text, stackGlyphs);
                return ContainsMissingGlyph(text, stackGlyphs);
            }
        }

        ushort[] glyphs = primaryFont.GetGlyphs(text);
        if (glyphs.Length == 0)
        {
            return false;
        }

        return ContainsMissingGlyph(text, glyphs);
    }

    private static bool ContainsMissingGlyph(string text, ReadOnlySpan<ushort> glyphs)
    {
        int charIndex = 0;
        int glyphIndex = 0;
        while (charIndex < text.Length && glyphIndex < glyphs.Length)
        {
            int nextIndex = AdvanceOneCodePoint(text, charIndex);
            if (glyphs[glyphIndex] == 0)
            {
                int codePoint = DecodeCodePoint(text, charIndex, nextIndex);
                if (!IsIgnoredForFallback(codePoint))
                {
                    return true;
                }
            }

            charIndex = nextIndex;
            glyphIndex++;
        }

        return false;
    }

    private static bool IsIgnoredForFallback(int codePoint) =>
        codePoint < 0x20 ||
        codePoint == 0x00AD ||
        codePoint == 0x200B ||
        codePoint == 0xFEFF ||
        IsJoinerOrVariationSelector(codePoint);

    private static bool IsJoinerOrVariationSelector(int codePoint) =>
        codePoint == 0x200C ||
        codePoint == 0x200D ||
        codePoint == 0x20E3 ||
        codePoint == 0xFE0E ||
        codePoint == 0xFE0F;

    private static List<WrapToken> TokenizeForWrapSpans(string text)
    {
        var tokens = new List<WrapToken>(Math.Min(text.Length, 256));
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                int start = i;
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                {
                    i++;
                }

                tokens.Add(new WrapToken(start, i - start, isWhitespace: true));
            }
            else if (SkiaTypefaceCache.IsCjkCodePoint(DecodeCodePoint(text, i, AdvanceOneCodePoint(text, i))))
            {
                int next = AdvanceOneCodePoint(text, i);
                tokens.Add(new WrapToken(i, next - i, isWhitespace: false));
                i = next;
            }
            else
            {
                int start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]))
                {
                    int next = AdvanceOneCodePoint(text, i);
                    if (SkiaTypefaceCache.IsCjkCodePoint(DecodeCodePoint(text, i, next)))
                    {
                        break;
                    }

                    char current = text[i];
                    i = next;
                    if (current == '-' && i < text.Length)
                    {
                        break;
                    }
                }

                tokens.Add(new WrapToken(start, i - start, isWhitespace: false));
            }
        }

        return tokens;
    }

    private static int FindPreviousWordBoundary(string text, int maxLength)
    {
        if (maxLength < text.Length && char.IsWhiteSpace(text[maxLength]))
        {
            return maxLength;
        }

        for (int i = maxLength - 1; i > 0; i--)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return i;
            }
        }

        return 0;
    }

    private static int AlignToCodePointBoundary(string text, int index)
    {
        if (index <= 0)
        {
            return 0;
        }

        if (index >= text.Length)
        {
            return text.Length;
        }

        // Avoid splitting a UTF-16 surrogate pair in half.
        if (char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
        {
            return index - 1;
        }

        return index;
    }

    private static int AdvanceOneCodePoint(string text, int index)
    {
        if (index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]))
        {
            return index + 2;
        }

        return index + 1;
    }

    private static int DecodeCodePoint(string text, int startIndex, int endIndex)
    {
        if (endIndex - startIndex == 2 &&
            char.IsHighSurrogate(text[startIndex]) &&
            char.IsLowSurrogate(text[startIndex + 1]))
        {
            return char.ConvertToUtf32(text[startIndex], text[startIndex + 1]);
        }

        return text[startIndex];
    }

    private static string NormalizeOpenTypeFeatures(string? openTypeFeatures) =>
        string.IsNullOrWhiteSpace(openTypeFeatures) ? string.Empty : openTypeFeatures!.Trim();

    private static int QuantizeWidth(float width) =>
        (int)Math.Round(Math.Min(width, MaxQuantizableWidth) * HundredthsScale, MidpointRounding.AwayFromZero);

    private static MeasureCacheKey BuildMeasureCacheKey(string text, MacTextStyle style, float maxWidth)
    {
        float safeSize = SanitizeFontSize(style.FontSize);
        int sizeQ = Math.Max(1, (int)Math.Round(safeSize * HundredthsScale, MidpointRounding.AwayFromZero));

        int letterSpacingQ = float.IsNaN(style.LetterSpacing) || float.IsInfinity(style.LetterSpacing)
            ? 0
            : (int)Math.Round(style.LetterSpacing * HundredthsScale, MidpointRounding.AwayFromZero);

        int lineHeightQ = style.LineHeight > 0f && !float.IsNaN(style.LineHeight) && !float.IsInfinity(style.LineHeight)
            ? (int)Math.Round(style.LineHeight * HundredthsScale, MidpointRounding.AwayFromZero)
            : 0;

        bool maxWidthMatters = style.WordWrap || style.Trimming != MacTextTrimming.None;
        int maxWidthQ = !maxWidthMatters ||
                        maxWidth <= 0f ||
                        float.IsNaN(maxWidth) ||
                        float.IsPositiveInfinity(maxWidth)
            ? -1
            : QuantizeWidth(maxWidth);

        return new MeasureCacheKey(
            text,
            style.FontFamily ?? string.Empty,
            sizeQ,
            style.Weight,
            style.Slant,
            style.FlowDirection,
            NormalizeOpenTypeFeatures(style.OpenTypeFeatures),
            letterSpacingQ,
            lineHeightQ,
            style.Trimming,
            style.WordWrap,
            MacTextMetrics.TextRenderingMode,
            MacFontRegistry.Revision,
            maxWidthQ);
    }

    private static LayoutBaseKey BuildLayoutBaseKey(
        string text,
        IntPtr typefaceHandle,
        float fontSize,
        MacTextStyle style)
    {
        float safeSize = SanitizeFontSize(fontSize);
        int sizeQ = Math.Max(1, (int)Math.Round(safeSize * HundredthsScale, MidpointRounding.AwayFromZero));
        int letterSpacingQ = float.IsNaN(style.LetterSpacing) || float.IsInfinity(style.LetterSpacing)
            ? 0
            : (int)Math.Round(style.LetterSpacing * HundredthsScale, MidpointRounding.AwayFromZero);

        return new LayoutBaseKey(
            text,
            typefaceHandle,
            style.FontFamily ?? string.Empty,
            style.Weight,
            style.Slant,
            style.FlowDirection,
            NormalizeOpenTypeFeatures(style.OpenTypeFeatures),
            sizeQ,
            letterSpacingQ,
            MacTextMetrics.TextRenderingMode,
            MacFontRegistry.Revision);
    }

    private static SingleLineWidthCacheKey BuildSingleLineWidthCacheKey(
        string text,
        IntPtr typefaceHandle,
        float fontSize,
        float scaleX,
        MacTextStyle style)
    {
        float safeSize = SanitizeFontSize(fontSize);
        int sizeQ = Math.Max(1, (int)Math.Round(safeSize * HundredthsScale, MidpointRounding.AwayFromZero));
        int scaleXQ = Math.Max(1, (int)Math.Round(Math.Abs(scaleX) * HundredthsScale, MidpointRounding.AwayFromZero));
        int letterSpacingQ = float.IsNaN(style.LetterSpacing) || float.IsInfinity(style.LetterSpacing)
            ? 0
            : (int)Math.Round(style.LetterSpacing * HundredthsScale, MidpointRounding.AwayFromZero);

        return new SingleLineWidthCacheKey(
            text,
            typefaceHandle,
            style.FontFamily ?? string.Empty,
            style.Weight,
            style.Slant,
            style.FlowDirection,
            NormalizeOpenTypeFeatures(style.OpenTypeFeatures),
            sizeQ,
            scaleXQ,
            letterSpacingQ,
            MacTextMetrics.TextRenderingMode,
            MacFontRegistry.Revision);
    }

    private static CaretGeometryCacheKey BuildCaretGeometryCacheKey(
        string text,
        IntPtr typefaceHandle,
        float fontSize,
        MacTextStyle style)
    {
        float safeSize = SanitizeFontSize(fontSize);
        int sizeQ = Math.Max(1, (int)Math.Round(safeSize * HundredthsScale, MidpointRounding.AwayFromZero));
        int letterSpacingQ = float.IsNaN(style.LetterSpacing) || float.IsInfinity(style.LetterSpacing)
            ? 0
            : (int)Math.Round(style.LetterSpacing * HundredthsScale, MidpointRounding.AwayFromZero);

        return new CaretGeometryCacheKey(
            text,
            typefaceHandle,
            style.FontFamily ?? string.Empty,
            style.Weight,
            style.Slant,
            style.FlowDirection,
            NormalizeOpenTypeFeatures(style.OpenTypeFeatures),
            sizeQ,
            letterSpacingQ,
            MacTextMetrics.TextRenderingMode,
            MacFontRegistry.Revision);
    }

    private void StoreMeasureResult(MeasureCacheKey key, MacSize size)
    {
        int charCost = key.Text.Length;
        lock (_measureCacheSync)
        {
            if (_measureEntries.TryGetValue(key, out LinkedListNode<MeasureCacheEntry>? existingNode))
            {
                existingNode.Value = new MeasureCacheEntry(key, size);
                PromoteToMostRecentLocked(_measureLru, existingNode);
                return;
            }

            var node = new LinkedListNode<MeasureCacheEntry>(new MeasureCacheEntry(key, size));
            _measureLru.AddFirst(node);
            _measureEntries[key] = node;
            _measureTotalChars += charCost;

            while ((_measureEntries.Count > DefaultMaxMeasureCacheEntries ||
                    _measureTotalChars > DefaultMaxCachedCharacters) &&
                   _measureLru.Count > 1 &&
                   _measureLru.Last is not null)
            {
                LinkedListNode<MeasureCacheEntry> oldest = _measureLru.Last;
                _measureLru.RemoveLast();
                _measureEntries.Remove(oldest.Value.Key);
                _measureTotalChars -= oldest.Value.Key.Text.Length;
            }
        }
    }

    private void StoreLayoutLines(
        LayoutBaseKey baseKey,
        int requestedMaxWidthQ,
        SKTypeface typeface,
        string[] lines,
        float validMinWidth,
        float validMaxWidth,
        float maxLineWidth)
    {
        int charCost = baseKey.Text.Length;
        var newEntry = new LayoutCacheEntry(
            baseKey,
            requestedMaxWidthQ,
            typeface,
            lines,
            validMinWidth,
            validMaxWidth,
            maxLineWidth,
            charCost);

        lock (_layoutCacheSync)
        {
            if (!_layoutBuckets.TryGetValue(baseKey, out List<LinkedListNode<LayoutCacheEntry>>? bucket))
            {
                bucket = new List<LinkedListNode<LayoutCacheEntry>>(2);
                _layoutBuckets[baseKey] = bucket;
            }
            else
            {
                for (int i = bucket.Count - 1; i >= 0; i--)
                {
                    LinkedListNode<LayoutCacheEntry> existing = bucket[i];
                    if (existing.Value.RequestedMaxWidthQ == requestedMaxWidthQ &&
                        ReferenceEquals(existing.Value.Typeface, typeface) &&
                        existing.Value.Typeface.Handle == typeface.Handle)
                    {
                        _layoutTotalChars += charCost - existing.Value.CharCost;
                        existing.Value = newEntry;
                        PromoteToMostRecentLocked(_layoutLru, existing);
                        return;
                    }
                }

                while (bucket.Count >= MaxEntriesPerLayoutBucket)
                {
                    RemoveLayoutNodeLocked(bucket, 0, baseKey);
                    if (!_layoutBuckets.TryGetValue(baseKey, out bucket))
                    {
                        bucket = new List<LinkedListNode<LayoutCacheEntry>>(2);
                        _layoutBuckets[baseKey] = bucket;
                        break;
                    }
                }
            }

            var node = new LinkedListNode<LayoutCacheEntry>(newEntry);
            _layoutLru.AddFirst(node);
            bucket.Add(node);
            _layoutTotalChars += charCost;

            while ((_layoutLru.Count > DefaultMaxLayoutCacheEntries ||
                    _layoutTotalChars > DefaultMaxCachedCharacters) &&
                   _layoutLru.Count > 1 &&
                   _layoutLru.Last is not null)
            {
                LinkedListNode<LayoutCacheEntry> oldest = _layoutLru.Last;
                _layoutLru.RemoveLast();
                _layoutTotalChars -= oldest.Value.CharCost;

                LayoutBaseKey oldestKey = oldest.Value.BaseKey;
                if (_layoutBuckets.TryGetValue(oldestKey, out List<LinkedListNode<LayoutCacheEntry>>? oldestBucket))
                {
                    for (int i = oldestBucket.Count - 1; i >= 0; i--)
                    {
                        if (ReferenceEquals(oldestBucket[i], oldest))
                        {
                            oldestBucket.RemoveAt(i);
                            break;
                        }
                    }

                    if (oldestBucket.Count == 0)
                    {
                        _layoutBuckets.Remove(oldestKey);
                    }
                }
            }
        }
    }

    private void TryStampUnwrappedLayoutMaxWidth(
        string text,
        SKFont primaryFont,
        MacTextStyle style,
        float maxLineWidth)
    {
        if (float.IsNaN(maxLineWidth) || float.IsInfinity(maxLineWidth) || maxLineWidth < 0f)
        {
            return;
        }

        SKTypeface typeface = primaryFont.Typeface ?? SKTypeface.Default;
        LayoutBaseKey baseKey = BuildLayoutBaseKey(text, typeface.Handle, primaryFont.Size, style);

        lock (_layoutCacheSync)
        {
            if (!_layoutBuckets.TryGetValue(baseKey, out List<LinkedListNode<LayoutCacheEntry>>? bucket))
            {
                return;
            }

            for (int i = bucket.Count - 1; i >= 0; i--)
            {
                LinkedListNode<LayoutCacheEntry> node = bucket[i];
                LayoutCacheEntry entry = node.Value;
                if (entry.RequestedMaxWidthQ == -1 &&
                    float.IsNaN(entry.ValidMinWidth) &&
                    ReferenceEquals(entry.Typeface, typeface) &&
                    entry.Typeface.Handle == typeface.Handle)
                {
                    node.Value = entry.WithMeasuredUnwrappedWidth(maxLineWidth);
                    return;
                }
            }
        }
    }

    private void RemoveLayoutNodeLocked(
        List<LinkedListNode<LayoutCacheEntry>> bucket,
        int bucketIndex,
        LayoutBaseKey baseKey)
    {
        LinkedListNode<LayoutCacheEntry> node = bucket[bucketIndex];
        bucket.RemoveAt(bucketIndex);
        if (ReferenceEquals(node.List, _layoutLru))
        {
            _layoutLru.Remove(node);
            _layoutTotalChars -= node.Value.CharCost;
        }

        if (bucket.Count == 0)
        {
            _layoutBuckets.Remove(baseKey);
        }
    }

    private bool TryGetSingleLineWidth(SingleLineWidthCacheKey key, SKTypeface typeface, out float width)
    {
        lock (_singleLineWidthCacheSync)
        {
            if (_singleLineWidthEntries.TryGetValue(key, out LinkedListNode<SingleLineWidthCacheEntry>? existingNode))
            {
                if (ReferenceEquals(existingNode.Value.Typeface, typeface) &&
                    existingNode.Value.Typeface.Handle == typeface.Handle)
                {
                    PromoteToMostRecentLocked(_singleLineWidthLru, existingNode);
                    Interlocked.Increment(ref _singleLineWidthCacheHits);
                    width = existingNode.Value.Width;
                    return true;
                }

                _singleLineWidthEntries.Remove(key);
                _singleLineWidthLru.Remove(existingNode);
                _singleLineWidthTotalChars -= existingNode.Value.Key.Text.Length;
            }
        }

        Interlocked.Increment(ref _singleLineWidthCacheMisses);
        width = 0f;
        return false;
    }

    private void StoreSingleLineWidth(SingleLineWidthCacheKey key, SKTypeface typeface, float width)
    {
        int charCost = key.Text.Length;
        lock (_singleLineWidthCacheSync)
        {
            if (_singleLineWidthEntries.TryGetValue(key, out LinkedListNode<SingleLineWidthCacheEntry>? existingNode))
            {
                existingNode.Value = new SingleLineWidthCacheEntry(key, typeface, width);
                PromoteToMostRecentLocked(_singleLineWidthLru, existingNode);
                return;
            }

            var node = new LinkedListNode<SingleLineWidthCacheEntry>(new SingleLineWidthCacheEntry(key, typeface, width));
            _singleLineWidthLru.AddFirst(node);
            _singleLineWidthEntries[key] = node;
            _singleLineWidthTotalChars += charCost;

            while ((_singleLineWidthEntries.Count > DefaultMaxSingleLineWidthCacheEntries ||
                    _singleLineWidthTotalChars > DefaultMaxCachedCharacters) &&
                   _singleLineWidthLru.Count > 1 &&
                   _singleLineWidthLru.Last is not null)
            {
                LinkedListNode<SingleLineWidthCacheEntry> oldest = _singleLineWidthLru.Last;
                _singleLineWidthLru.RemoveLast();
                _singleLineWidthEntries.Remove(oldest.Value.Key);
                _singleLineWidthTotalChars -= oldest.Value.Key.Text.Length;
            }
        }
    }

    private LineCaretGeometry GetOrBuildCaretGeometry(string text, MacTextStyle style)
    {
        SKTypeface typeface = _typefaceCache.Resolve(style.FontFamily, style.Weight, text, style.Slant);
        float safeSize = SanitizeFontSize(style.FontSize);
        CaretGeometryCacheKey key = BuildCaretGeometryCacheKey(text, typeface.Handle, safeSize, style);

        lock (_caretGeometryCacheSync)
        {
            if (_caretGeometryEntries.TryGetValue(key, out LinkedListNode<CaretGeometryCacheEntry>? existingNode))
            {
                if (ReferenceEquals(existingNode.Value.Typeface, typeface) &&
                    existingNode.Value.Typeface.Handle == typeface.Handle)
                {
                    PromoteToMostRecentLocked(_caretGeometryLru, existingNode);
                    Interlocked.Increment(ref _caretGeometryCacheHits);
                    return existingNode.Value.Geometry;
                }

                _caretGeometryEntries.Remove(key);
                _caretGeometryLru.Remove(existingNode);
                _caretGeometryTotalChars -= existingNode.Value.Key.Text.Length;
            }
        }

        Interlocked.Increment(ref _caretGeometryCacheMisses);

        using ScopedFont fontLease = AcquireScopedFont(typeface, safeSize, style.Slant);
        LineCaretGeometry built = BuildCaretGeometry(text, fontLease.Font, style);
        StoreCaretGeometry(key, typeface, built);
        return built;
    }

    private void StoreCaretGeometry(CaretGeometryCacheKey key, SKTypeface typeface, LineCaretGeometry geometry)
    {
        int charCost = key.Text.Length;
        lock (_caretGeometryCacheSync)
        {
            if (_caretGeometryEntries.TryGetValue(key, out LinkedListNode<CaretGeometryCacheEntry>? existingNode))
            {
                existingNode.Value = new CaretGeometryCacheEntry(key, typeface, geometry);
                PromoteToMostRecentLocked(_caretGeometryLru, existingNode);
                return;
            }

            var node = new LinkedListNode<CaretGeometryCacheEntry>(new CaretGeometryCacheEntry(key, typeface, geometry));
            _caretGeometryLru.AddFirst(node);
            _caretGeometryEntries[key] = node;
            _caretGeometryTotalChars += charCost;

            while ((_caretGeometryEntries.Count > DefaultMaxCaretGeometryCacheEntries ||
                    _caretGeometryTotalChars > DefaultMaxCaretGeometryCachedCharacters) &&
                   _caretGeometryLru.Count > 1 &&
                   _caretGeometryLru.Last is not null)
            {
                LinkedListNode<CaretGeometryCacheEntry> oldest = _caretGeometryLru.Last;
                _caretGeometryLru.RemoveLast();
                _caretGeometryEntries.Remove(oldest.Value.Key);
                _caretGeometryTotalChars -= oldest.Value.Key.Text.Length;
            }
        }
    }

    private LineCaretGeometry BuildCaretGeometry(string text, SKFont primaryFont, MacTextStyle style)
    {
        float letterSpacing = style.LetterSpacing;
        bool hasLetterSpacing = IsFiniteNonZeroLetterSpacing(letterSpacing);
        float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;

        IReadOnlyList<MacBiDiRun>? bidiRuns = ResolveBiDiRunsIfNeeded(text, style.FlowDirection);
        if (bidiRuns is null)
        {
            return BuildLtrCaretGeometry(text, primaryFont, style, hasLetterSpacing, effectiveSpacing);
        }

        return BuildBiDiCaretGeometry(text, bidiRuns, primaryFont, style, hasLetterSpacing, effectiveSpacing);
    }

    private LineCaretGeometry BuildLtrCaretGeometry(
        string text,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float effectiveSpacing)
    {
        var clusters = new List<CaretCluster>(text.Length);
        float cursorX = 0f;
        float totalWidth;

        if (!TryGetFallbackRuns(text, primaryFont, style, out List<TextRun>? runs) || runs is null)
        {
            bool useHarfBuzz = RequiresComplexShapingOrMarks(text, style) &&
                               SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable &&
                               SharedHitTestShapers.IsAvailable;
            if (useHarfBuzz &&
                TryShapeVisualClusters(
                    text,
                    primaryFont,
                    effectiveSpacing,
                    out List<VisualCluster>? shapedClusters,
                    out float shapedWidth,
                    out bool shapedIsRtl,
                    forceRightToLeft: false) &&
                shapedClusters is not null &&
                shapedClusters.Count > 0)
            {
                AppendHarfBuzzClusters(
                    text,
                    logicalBase: 0,
                    runStartX: 0f,
                    shapedClusters,
                    shapedIsRtl,
                    trailingInterRunSpacing: 0f,
                    clusters);
                totalWidth = shapedWidth;
            }
            else
            {
                AppendSimpleLtrClusters(
                    text,
                    logicalBase: 0,
                    primaryFont,
                    hasLetterSpacing,
                    effectiveSpacing,
                    hasFollowingRun: false,
                    ref cursorX,
                    clusters);
                totalWidth = hasLetterSpacing
                    ? Math.Max(0f, cursorX)
                    : Math.Max(0f, primaryFont.MeasureText(text));
            }
        }
        else
        {
            SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
            for (int r = 0; r < runs.Count; r++)
            {
                TextRun run = runs[r];
                string segment = text.Substring(run.Start, run.Length);
                bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
                bool hasFollowingRun = r + 1 < runs.Count;
                ScopedFont runLease = usePrimary ? default : AcquireScopedFont(run.Typeface, primaryFont.Size, style.Slant);
                try
                {
                    SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                    bool segmentComplex = RequiresComplexShapingOrMarks(segment, style) &&
                                          SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable &&
                                          SharedHitTestShapers.IsAvailable;
                    if (segmentComplex &&
                        TryShapeVisualClusters(
                            segment,
                            activeFont,
                            effectiveSpacing,
                            out List<VisualCluster>? shapedClusters,
                            out float shapedRunWidth,
                            out bool runIsRtl,
                            forceRightToLeft: false) &&
                        shapedClusters is not null &&
                        shapedClusters.Count > 0)
                    {
                        float trailingGap = hasLetterSpacing && hasFollowingRun ? effectiveSpacing : 0f;
                        AppendHarfBuzzClusters(
                            segment,
                            logicalBase: run.Start,
                            runStartX: cursorX,
                            shapedClusters,
                            runIsRtl,
                            trailingGap,
                            clusters);
                        cursorX += shapedRunWidth + trailingGap;
                    }
                    else
                    {
                        AppendSimpleLtrClusters(
                            segment,
                            logicalBase: run.Start,
                            activeFont,
                            hasLetterSpacing,
                            effectiveSpacing,
                            hasFollowingRun,
                            ref cursorX,
                            clusters);
                    }
                }
                finally
                {
                    runLease.Dispose();
                }
            }

            totalWidth = Math.Max(0f, cursorX);
        }

        CaretCluster[] clusterArray = clusters.ToArray();
        bool isVisualXMonotonic = CheckVisualXMonotonic(clusterArray, 0, clusterArray.Length);
        bool isLogicallyMonotonic = CheckLogicallyMonotonic(clusterArray, 0, clusterArray.Length, isRtl: false);

        return new LineCaretGeometry(
            text.Length,
            totalWidth,
            clusterArray,
            visualRuns: null,
            logicalRunOrder: null,
            isVisualXMonotonic,
            isLogicallyMonotonic);
    }

    private LineCaretGeometry BuildBiDiCaretGeometry(
        string text,
        IReadOnlyList<MacBiDiRun> bidiRuns,
        SKFont primaryFont,
        MacTextStyle style,
        bool hasLetterSpacing,
        float effectiveSpacing)
    {
        var visualSegments = new List<BiDiVisualSegment>(bidiRuns.Count);
        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;

        for (int i = 0; i < bidiRuns.Count; i++)
        {
            MacBiDiRun bidiRun = bidiRuns[i];
            if (bidiRun.Length <= 0)
            {
                continue;
            }

            string runText = bidiRun.StartIndex == 0 && bidiRun.Length == text.Length
                ? text
                : text.Substring(bidiRun.StartIndex, bidiRun.Length);

            if (!TryGetFallbackRuns(runText, primaryFont, style, out List<TextRun>? fontRuns) || fontRuns is null)
            {
                visualSegments.Add(new BiDiVisualSegment(
                    bidiRun.StartIndex,
                    bidiRun.Length,
                    runText,
                    primaryTypeface,
                    usePrimaryFont: true,
                    bidiRun.IsRightToLeft));
            }
            else
            {
                for (int v = 0; v < fontRuns.Count; v++)
                {
                    int r = bidiRun.IsRightToLeft ? (fontRuns.Count - 1 - v) : v;
                    TextRun fontRun = fontRuns[r];
                    string segText = runText.Substring(fontRun.Start, fontRun.Length);
                    bool usePrimary = fontRun.Typeface.Handle == primaryTypeface.Handle;
                    visualSegments.Add(new BiDiVisualSegment(
                        bidiRun.StartIndex + fontRun.Start,
                        fontRun.Length,
                        segText,
                        fontRun.Typeface,
                        usePrimary,
                        bidiRun.IsRightToLeft));
                }
            }
        }

        if (visualSegments.Count == 0)
        {
            return new LineCaretGeometry(
                text.Length,
                0f,
                Array.Empty<CaretCluster>(),
                Array.Empty<CaretVisualRun>(),
                Array.Empty<int>(),
                isVisualXMonotonic: true,
                isLogicallyMonotonic: true);
        }

        var clusters = new List<CaretCluster>(text.Length);
        var visualRuns = new CaretVisualRun[visualSegments.Count];
        float cursorX = 0f;

        for (int s = 0; s < visualSegments.Count; s++)
        {
            BiDiVisualSegment seg = visualSegments[s];
            bool hasFollowingVisualRun = s + 1 < visualSegments.Count;
            float runStartX = cursorX;
            int clusterOffset = clusters.Count;
            float runWidth;

            ScopedFont segLease = seg.UsePrimaryFont ? default : AcquireScopedFont(seg.Typeface, primaryFont.Size, style.Slant);
            try
            {
                SKFont activeFont = seg.UsePrimaryFont ? primaryFont : segLease.Font;
                bool useHarfBuzz = (seg.IsRtl || RequiresComplexShapingOrMarks(seg.Text, style)) &&
                                   SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable &&
                                   SharedHitTestShapers.IsAvailable;

                if (useHarfBuzz &&
                    TryShapeVisualClusters(
                        seg.Text,
                        activeFont,
                        effectiveSpacing,
                        out List<VisualCluster>? shapedClusters,
                        out float shapedWidth,
                        out bool shapedIsRtl,
                        forceRightToLeft: seg.IsRtl) &&
                    shapedClusters is not null &&
                    shapedClusters.Count > 0)
                {
                    AppendHarfBuzzClusters(
                        seg.Text,
                        logicalBase: seg.LogicalStart,
                        runStartX: runStartX,
                        shapedClusters,
                        shapedIsRtl,
                        trailingInterRunSpacing: 0f,
                        clusters);
                    runWidth = shapedWidth;
                }
                else
                {
                    runWidth = AppendSimpleUnidirectionalClusters(
                        seg.Text,
                        logicalBase: seg.LogicalStart,
                        runStartX: runStartX,
                        activeFont,
                        seg.IsRtl,
                        hasLetterSpacing,
                        effectiveSpacing,
                        clusters);
                }
            }
            finally
            {
                segLease.Dispose();
            }

            int clusterCount = clusters.Count - clusterOffset;
            float interRunSpacing = hasLetterSpacing && hasFollowingVisualRun ? effectiveSpacing : 0f;
            float effectiveSpan = hasLetterSpacing && hasFollowingVisualRun && effectiveSpacing < 0f
                ? Math.Max(0f, runWidth + effectiveSpacing)
                : runWidth;
            int rightEdgeIndex = seg.IsRtl ? seg.LogicalStart : (seg.LogicalStart + seg.Length);
            bool preferCurrentAtExactBoundary = !hasFollowingVisualRun || rightEdgeIndex == text.Length;
            float nextVisualStartX = runStartX + runWidth + interRunSpacing;

            bool clusterVisualXMonotonic = CheckVisualXMonotonic(clusters, clusterOffset, clusterCount);
            bool clusterLogicallyMonotonic = CheckLogicallyMonotonic(clusters, clusterOffset, clusterCount, seg.IsRtl);

            visualRuns[s] = new CaretVisualRun(
                seg.LogicalStart,
                seg.LogicalStart + seg.Length,
                runStartX,
                runWidth,
                effectiveSpan,
                interRunSpacing,
                nextVisualStartX,
                clusterOffset,
                clusterCount,
                seg.IsRtl,
                hasFollowingVisualRun,
                preferCurrentAtExactBoundary,
                clusterVisualXMonotonic,
                clusterLogicallyMonotonic);

            cursorX = nextVisualStartX;
        }

        // Build logical-order index mapping via insertion sort (BiDi run counts are typically 1-8).
        var logicalRunOrder = new int[visualRuns.Length];
        for (int i = 0; i < logicalRunOrder.Length; i++)
        {
            logicalRunOrder[i] = i;
        }

        for (int i = 1; i < logicalRunOrder.Length; i++)
        {
            int keyIdx = logicalRunOrder[i];
            int keyStart = visualRuns[keyIdx].LogicalStart;
            int j = i - 1;
            while (j >= 0 && visualRuns[logicalRunOrder[j]].LogicalStart > keyStart)
            {
                logicalRunOrder[j + 1] = logicalRunOrder[j];
                j--;
            }

            logicalRunOrder[j + 1] = keyIdx;
        }

        bool runsVisualXMonotonic = true;
        for (int i = 1; i < visualRuns.Length; i++)
        {
            if (visualRuns[i].VisualStartX < visualRuns[i - 1].VisualStartX ||
                visualRuns[i].NextVisualStartX < visualRuns[i - 1].NextVisualStartX)
            {
                runsVisualXMonotonic = false;
                break;
            }
        }

        CaretCluster[] clusterArray = clusters.ToArray();
        return new LineCaretGeometry(
            text.Length,
            Math.Max(0f, cursorX),
            clusterArray,
            visualRuns,
            logicalRunOrder,
            runsVisualXMonotonic,
            isLogicallyMonotonic: true);
    }

    private static void AppendHarfBuzzClusters(
        string segment,
        int logicalBase,
        float runStartX,
        List<VisualCluster> shapedClusters,
        bool isRtl,
        float trailingInterRunSpacing,
        List<CaretCluster> output)
    {
        int count = shapedClusters.Count;
        for (int i = 0; i < count; i++)
        {
            VisualCluster vc = shapedClusters[i];
            bool isLast = i == count - 1;
            float startX = runStartX + vc.StartX;
            float cellWidth = isLast ? (vc.Width + trailingInterRunSpacing) : vc.Width;
            float endX = isLast
                ? (startX + cellWidth)
                : (runStartX + shapedClusters[i + 1].StartX);
            bool subdivideAscii = !isRtl &&
                                  (vc.ClusterEnd - vc.ClusterStart > 1) &&
                                  IsPureAsciiSpan(segment, vc.ClusterStart, vc.ClusterEnd);

            output.Add(new CaretCluster(
                logicalBase + vc.ClusterStart,
                logicalBase + vc.ClusterEnd,
                startX,
                endX,
                vc.AdvanceWidth,
                cellWidth,
                isRtl,
                subdivideAscii));
        }
    }

    private static void AppendSimpleLtrClusters(
        string segment,
        int logicalBase,
        SKFont activeFont,
        bool hasLetterSpacing,
        float effectiveSpacing,
        bool hasFollowingRun,
        ref float cursorX,
        List<CaretCluster> output)
    {
        float[] widths = activeFont.GetGlyphWidths(segment);
        int offset = 0;
        int glyphIndex = 0;

        while (offset < segment.Length)
        {
            int nextOffset = AdvanceOneCodePoint(segment, offset);
            float glyphW = glyphIndex < widths.Length
                ? widths[glyphIndex]
                : activeFont.MeasureText(segment.Substring(offset, nextOffset - offset));
            bool hasNext = hasFollowingRun || nextOffset < segment.Length;
            float cellW = glyphW + (hasLetterSpacing && hasNext ? effectiveSpacing : 0f);
            float startX = cursorX;
            cursorX += cellW;

            output.Add(new CaretCluster(
                logicalBase + offset,
                logicalBase + nextOffset,
                startX,
                cursorX,
                glyphW,
                cellW,
                isRtl: false,
                subdivideAscii: false));

            glyphIndex++;
            offset = nextOffset;
        }
    }

    private static float AppendSimpleUnidirectionalClusters(
        string segment,
        int logicalBase,
        float runStartX,
        SKFont activeFont,
        bool isRtl,
        bool hasLetterSpacing,
        float effectiveSpacing,
        List<CaretCluster> output)
    {
        float[] widths = activeFont.GetGlyphWidths(segment);
        if (!isRtl)
        {
            float cursorX = runStartX;
            AppendSimpleLtrClusters(
                segment,
                logicalBase,
                activeFont,
                hasLetterSpacing,
                effectiveSpacing,
                hasFollowingRun: false,
                ref cursorX,
                output);
            return hasLetterSpacing
                ? Math.Max(0f, cursorX - runStartX)
                : Math.Max(0f, activeFont.MeasureText(segment));
        }

        // Collect logical code points then emit in visual left-to-right (logically descending) order.
        var logicalStarts = new List<int>(segment.Length);
        var logicalEnds = new List<int>(segment.Length);
        var glyphAdvances = new List<float>(segment.Length);

        int offset = 0;
        int glyphIndex = 0;
        while (offset < segment.Length)
        {
            int nextOffset = AdvanceOneCodePoint(segment, offset);
            float glyphW = glyphIndex < widths.Length
                ? widths[glyphIndex]
                : activeFont.MeasureText(segment.Substring(offset, nextOffset - offset));
            logicalStarts.Add(logicalBase + offset);
            logicalEnds.Add(logicalBase + nextOffset);
            glyphAdvances.Add(glyphW);
            glyphIndex++;
            offset = nextOffset;
        }

        float rtlCursorX = runStartX;
        for (int i = logicalStarts.Count - 1; i >= 0; i--)
        {
            float glyphW = glyphAdvances[i];
            bool hasFollowingVisual = i > 0;
            float cellW = glyphW + (hasLetterSpacing && hasFollowingVisual ? effectiveSpacing : 0f);
            float startX = rtlCursorX;
            rtlCursorX += cellW;

            output.Add(new CaretCluster(
                logicalStarts[i],
                logicalEnds[i],
                startX,
                rtlCursorX,
                glyphW,
                cellW,
                isRtl: true,
                subdivideAscii: false));
        }

        return hasLetterSpacing
            ? Math.Max(0f, rtlCursorX - runStartX)
            : Math.Max(0f, activeFont.MeasureText(segment));
    }

    private static bool CheckVisualXMonotonic(IReadOnlyList<CaretCluster> clusters, int offset, int count)
    {
        if (count <= 0)
        {
            return true;
        }

        if (clusters[offset].EndX < clusters[offset].StartX)
        {
            return false;
        }

        for (int i = 1; i < count; i++)
        {
            CaretCluster prev = clusters[offset + i - 1];
            CaretCluster curr = clusters[offset + i];
            if (curr.StartX < prev.StartX || curr.EndX < curr.StartX || curr.EndX < prev.EndX)
            {
                return false;
            }
        }

        return true;
    }

    private static bool CheckLogicallyMonotonic(IReadOnlyList<CaretCluster> clusters, int offset, int count, bool isRtl)
    {
        for (int i = 1; i < count; i++)
        {
            CaretCluster prev = clusters[offset + i - 1];
            CaretCluster curr = clusters[offset + i];
            if (isRtl)
            {
                if (curr.LogicalEnd > prev.LogicalStart)
                {
                    return false;
                }
            }
            else
            {
                if (curr.LogicalStart < prev.LogicalEnd)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void PromoteToMostRecentLocked<T>(LinkedList<T> list, LinkedListNode<T> node)
    {
        if (!ReferenceEquals(list.First, node))
        {
            list.Remove(node);
            list.AddFirst(node);
        }
    }

    private readonly struct WrapToken
    {
        public WrapToken(int start, int length, bool isWhitespace)
        {
            Start = start;
            Length = length;
            IsWhitespace = isWhitespace;
        }

        public int Start { get; }
        public int Length { get; }
        public bool IsWhitespace { get; }
    }

    private readonly struct BiDiVisualSegment
    {
        public BiDiVisualSegment(
            int logicalStart,
            int length,
            string text,
            SKTypeface typeface,
            bool usePrimaryFont,
            bool isRtl)
        {
            LogicalStart = logicalStart;
            Length = length;
            Text = text;
            Typeface = typeface;
            UsePrimaryFont = usePrimaryFont;
            IsRtl = isRtl;
        }

        public int LogicalStart { get; }
        public int Length { get; }
        public string Text { get; }
        public SKTypeface Typeface { get; }
        public bool UsePrimaryFont { get; }
        public bool IsRtl { get; }
    }

    private readonly struct CaretCluster
    {
        public CaretCluster(
            int logicalStart,
            int logicalEnd,
            float startX,
            float endX,
            float advanceWidth,
            float cellWidth,
            bool isRtl,
            bool subdivideAscii)
        {
            LogicalStart = logicalStart;
            LogicalEnd = logicalEnd;
            StartX = startX;
            EndX = endX;
            AdvanceWidth = advanceWidth;
            CellWidth = cellWidth;
            IsRtl = isRtl;
            SubdivideAscii = subdivideAscii;
        }

        public int LogicalStart { get; }
        public int LogicalEnd { get; }
        public float StartX { get; }
        public float EndX { get; }
        public float AdvanceWidth { get; }
        public float CellWidth { get; }
        public bool IsRtl { get; }
        public bool SubdivideAscii { get; }
    }

    private readonly struct CaretVisualRun
    {
        public CaretVisualRun(
            int logicalStart,
            int logicalEnd,
            float visualStartX,
            float runWidth,
            float effectiveSpan,
            float interRunSpacing,
            float nextVisualStartX,
            int clusterOffset,
            int clusterCount,
            bool isRtl,
            bool hasFollowingVisualRun,
            bool preferCurrentAtExactBoundary,
            bool isVisualXMonotonic,
            bool isLogicallyMonotonic)
        {
            LogicalStart = logicalStart;
            LogicalEnd = logicalEnd;
            VisualStartX = visualStartX;
            RunWidth = runWidth;
            EffectiveSpan = effectiveSpan;
            InterRunSpacing = interRunSpacing;
            NextVisualStartX = nextVisualStartX;
            ClusterOffset = clusterOffset;
            ClusterCount = clusterCount;
            IsRtl = isRtl;
            HasFollowingVisualRun = hasFollowingVisualRun;
            PreferCurrentAtExactBoundary = preferCurrentAtExactBoundary;
            IsVisualXMonotonic = isVisualXMonotonic;
            IsLogicallyMonotonic = isLogicallyMonotonic;
        }

        public int LogicalStart { get; }
        public int LogicalEnd { get; }
        public float VisualStartX { get; }
        public float RunWidth { get; }
        public float EffectiveSpan { get; }
        public float InterRunSpacing { get; }
        public float NextVisualStartX { get; }
        public int ClusterOffset { get; }
        public int ClusterCount { get; }
        public bool IsRtl { get; }
        public bool HasFollowingVisualRun { get; }
        public bool PreferCurrentAtExactBoundary { get; }
        public bool IsVisualXMonotonic { get; }
        public bool IsLogicallyMonotonic { get; }

        public int LeftEdgeLogicalIndex => IsRtl ? LogicalEnd : LogicalStart;
        public int RightEdgeLogicalIndex => IsRtl ? LogicalStart : LogicalEnd;
    }

    private sealed class LineCaretGeometry
    {
        private readonly int _textLength;
        private readonly float _totalWidth;
        private readonly CaretCluster[] _clusters;
        private readonly CaretVisualRun[]? _visualRuns;
        private readonly int[]? _logicalRunOrder;
        private readonly bool _isVisualXMonotonic;
        private readonly bool _isLogicallyMonotonic;

        public LineCaretGeometry(
            int textLength,
            float totalWidth,
            CaretCluster[] clusters,
            CaretVisualRun[]? visualRuns,
            int[]? logicalRunOrder,
            bool isVisualXMonotonic,
            bool isLogicallyMonotonic)
        {
            _textLength = textLength;
            _totalWidth = totalWidth;
            _clusters = clusters;
            _visualRuns = visualRuns;
            _logicalRunOrder = logicalRunOrder;
            _isVisualXMonotonic = isVisualXMonotonic;
            _isLogicallyMonotonic = isLogicallyMonotonic;
        }

        public float MeasurePrefixWidth(int clamped)
        {
            if (_visualRuns is null)
            {
                return MeasurePrefixWidthLtr(clamped);
            }

            return MeasurePrefixWidthBiDi(clamped);
        }

        public int HitTestCaretIndex(string text, float localX)
        {
            if (_visualRuns is null)
            {
                return HitTestCaretIndexLtr(text, localX);
            }

            return HitTestCaretIndexBiDi(text, localX);
        }

        private float MeasurePrefixWidthLtr(int clamped)
        {
            if (clamped <= 0 || _clusters.Length == 0)
            {
                return 0f;
            }

            if (clamped >= _textLength)
            {
                return _totalWidth;
            }

            if (_isLogicallyMonotonic)
            {
                int lo = 0;
                int hi = _clusters.Length - 1;
                int match = -1;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (clamped < _clusters[mid].LogicalEnd)
                    {
                        match = mid;
                        hi = mid - 1;
                    }
                    else
                    {
                        lo = mid + 1;
                    }
                }

                if (match < 0)
                {
                    return _totalWidth;
                }

                return EvaluateLtrClusterCaretX(_clusters[match], clamped);
            }

            for (int i = 0; i < _clusters.Length; i++)
            {
                CaretCluster c = _clusters[i];
                if (clamped <= c.LogicalStart)
                {
                    return Math.Max(0f, c.StartX);
                }

                if (clamped < c.LogicalEnd)
                {
                    return EvaluateLtrClusterCaretX(c, clamped);
                }
            }

            return _totalWidth;
        }

        private float MeasurePrefixWidthBiDi(int clamped)
        {
            CaretVisualRun[] runs = _visualRuns!;
            int[] logicalOrder = _logicalRunOrder!;
            if (runs.Length == 0)
            {
                return 0f;
            }

            int visualIndex = FindVisualRunForCaret(runs, logicalOrder, clamped);
            CaretVisualRun run = runs[visualIndex];
            float runStartX = run.VisualStartX;
            float runEndX = run.VisualStartX + run.RunWidth;

            if (!run.IsRtl)
            {
                if (clamped <= run.LogicalStart)
                {
                    return Math.Max(0f, runStartX);
                }

                if (clamped >= run.LogicalEnd || run.ClusterCount == 0)
                {
                    return Math.Max(0f, runEndX);
                }

                if (run.IsLogicallyMonotonic)
                {
                    int lo = run.ClusterOffset;
                    int hi = run.ClusterOffset + run.ClusterCount - 1;
                    int match = -1;
                    while (lo <= hi)
                    {
                        int mid = lo + ((hi - lo) >> 1);
                        if (clamped < _clusters[mid].LogicalEnd)
                        {
                            match = mid;
                            hi = mid - 1;
                        }
                        else
                        {
                            lo = mid + 1;
                        }
                    }

                    if (match >= 0)
                    {
                        return Math.Max(0f, EvaluateLtrClusterCaretX(_clusters[match], clamped));
                    }

                    return Math.Max(0f, runEndX);
                }

                int endOffset = run.ClusterOffset + run.ClusterCount;
                for (int i = run.ClusterOffset; i < endOffset; i++)
                {
                    CaretCluster c = _clusters[i];
                    if (clamped <= c.LogicalStart)
                    {
                        return Math.Max(0f, c.StartX);
                    }

                    if (clamped < c.LogicalEnd)
                    {
                        return Math.Max(0f, EvaluateLtrClusterCaretX(c, clamped));
                    }
                }

                return Math.Max(0f, runEndX);
            }

            // RTL run: caret LogicalStart sits at the RIGHT edge (runEndX), LogicalEnd sits at the LEFT edge (runStartX).
            if (clamped >= run.LogicalEnd || run.ClusterCount == 0)
            {
                return Math.Max(0f, runStartX);
            }

            if (clamped <= run.LogicalStart)
            {
                return Math.Max(0f, runEndX);
            }

            if (run.IsLogicallyMonotonic)
            {
                int lo = run.ClusterOffset;
                int hi = run.ClusterOffset + run.ClusterCount - 1;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    CaretCluster c = _clusters[mid];
                    if (clamped >= c.LogicalStart && clamped < c.LogicalEnd)
                    {
                        float x = clamped == c.LogicalStart ? c.EndX : c.StartX;
                        return Math.Max(0f, MathHelper.Clamp(x, runStartX, runEndX));
                    }

                    if (clamped >= c.LogicalEnd)
                    {
                        hi = mid - 1;
                    }
                    else
                    {
                        lo = mid + 1;
                    }
                }
            }

            // Linear fallback matching MeasureRtlCaretInVisualClusters for non-monotonic or gap indices.
            int rtlEnd = run.ClusterOffset + run.ClusterCount;
            for (int i = run.ClusterOffset; i < rtlEnd; i++)
            {
                CaretCluster c = _clusters[i];
                if (clamped == c.LogicalStart)
                {
                    return Math.Max(0f, MathHelper.Clamp(c.EndX, runStartX, runEndX));
                }

                if (clamped > c.LogicalStart && clamped < c.LogicalEnd)
                {
                    return Math.Max(0f, MathHelper.Clamp(c.StartX, runStartX, runEndX));
                }
            }

            for (int i = run.ClusterOffset; i < rtlEnd; i++)
            {
                CaretCluster c = _clusters[i];
                if (clamped == c.LogicalEnd)
                {
                    return Math.Max(0f, MathHelper.Clamp(c.StartX, runStartX, runEndX));
                }
            }

            for (int i = run.ClusterOffset; i < rtlEnd; i++)
            {
                if (_clusters[i].LogicalStart < clamped)
                {
                    return Math.Max(0f, MathHelper.Clamp(_clusters[i].StartX, runStartX, runEndX));
                }
            }

            return Math.Max(0f, runStartX);
        }

        private int FindVisualRunForCaret(CaretVisualRun[] runs, int[] logicalOrder, int clamped)
        {
            if (clamped < _textLength)
            {
                int lo = 0;
                int hi = logicalOrder.Length - 1;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    CaretVisualRun run = runs[logicalOrder[mid]];
                    if (clamped >= run.LogicalStart && clamped < run.LogicalEnd)
                    {
                        return logicalOrder[mid];
                    }

                    if (clamped < run.LogicalStart)
                    {
                        hi = mid - 1;
                    }
                    else
                    {
                        lo = mid + 1;
                    }
                }
            }

            // Logical end of line (or gap fallback): prefer the run whose LogicalEnd matches clamped,
            // otherwise the logically last run (matching FindBiDiRunForCaret).
            int lastLogicalRunIndex = logicalOrder[logicalOrder.Length - 1];
            if (runs[lastLogicalRunIndex].LogicalEnd == clamped)
            {
                return lastLogicalRunIndex;
            }

            for (int i = 0; i < runs.Length; i++)
            {
                if (runs[i].LogicalEnd == clamped)
                {
                    return i;
                }
            }

            return lastLogicalRunIndex;
        }

        private int HitTestCaretIndexLtr(string text, float localX)
        {
            if (localX <= 0f || _clusters.Length == 0)
            {
                return 0;
            }

            if (float.IsPositiveInfinity(localX))
            {
                return _textLength;
            }

            if (_isVisualXMonotonic)
            {
                int lo = 0;
                int hi = _clusters.Length - 1;
                int match = -1;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (localX < _clusters[mid].EndX)
                    {
                        match = mid;
                        hi = mid - 1;
                    }
                    else
                    {
                        lo = mid + 1;
                    }
                }

                if (match < 0)
                {
                    return _textLength;
                }

                return EvaluateClusterHit(text, _clusters[match], localX);
            }

            // Linear scan for extreme negative letter spacing where visual X can step backward.
            for (int i = 0; i < _clusters.Length; i++)
            {
                CaretCluster c = _clusters[i];
                float hitSpan = Math.Max(0f, Math.Min(c.AdvanceWidth, c.CellWidth));
                if (localX < c.StartX + (hitSpan * 0.5f))
                {
                    return AlignToCodePointBoundary(text, c.LogicalStart);
                }

                if (localX < c.EndX)
                {
                    return EvaluateClusterHit(text, c, localX);
                }
            }

            return _textLength;
        }

        private int HitTestCaretIndexBiDi(string text, float localX)
        {
            CaretVisualRun[] runs = _visualRuns!;
            if (runs.Length == 0)
            {
                return 0;
            }

            if (localX <= 0f)
            {
                return AlignToCodePointBoundary(text, runs[0].LeftEdgeLogicalIndex);
            }

            if (float.IsPositiveInfinity(localX))
            {
                return AlignToCodePointBoundary(text, runs[runs.Length - 1].RightEdgeLogicalIndex);
            }

            if (_isVisualXMonotonic)
            {
                int lo = 0;
                int hi = runs.Length - 1;
                int match = runs.Length - 1;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (localX < runs[mid].NextVisualStartX)
                    {
                        match = mid;
                        hi = mid - 1;
                    }
                    else
                    {
                        lo = mid + 1;
                    }
                }

                // Check if localX sits within GeometryEpsilon of the previous run's exact boundary
                // when that run prefers current at exact boundary.
                if (match > 0)
                {
                    CaretVisualRun prev = runs[match - 1];
                    float prevRelX = localX - prev.VisualStartX;
                    if (Math.Abs(prevRelX - prev.EffectiveSpan) <= GeometryEpsilon &&
                        prev.PreferCurrentAtExactBoundary)
                    {
                        return AlignToCodePointBoundary(text, prev.RightEdgeLogicalIndex);
                    }
                }

                return HitTestBiDiRun(text, runs, match, localX);
            }

            // Linear fallback for extreme negative inter-run tracking.
            for (int i = 0; i < runs.Length; i++)
            {
                CaretVisualRun run = runs[i];
                float relX = localX - run.VisualStartX;
                if (relX <= 0f)
                {
                    return AlignToCodePointBoundary(text, run.LeftEdgeLogicalIndex);
                }

                if (relX < run.EffectiveSpan - GeometryEpsilon)
                {
                    return HitTestClustersInRun(text, run, localX);
                }

                if (Math.Abs(relX - run.EffectiveSpan) <= GeometryEpsilon && run.PreferCurrentAtExactBoundary)
                {
                    return AlignToCodePointBoundary(text, run.RightEdgeLogicalIndex);
                }

                if (run.HasFollowingVisualRun &&
                    run.InterRunSpacing > 0f &&
                    localX < run.VisualStartX + run.RunWidth + (run.InterRunSpacing * 0.5f))
                {
                    return AlignToCodePointBoundary(text, run.RightEdgeLogicalIndex);
                }
            }

            return AlignToCodePointBoundary(text, runs[runs.Length - 1].RightEdgeLogicalIndex);
        }

        private int HitTestBiDiRun(string text, CaretVisualRun[] runs, int runIndex, float localX)
        {
            CaretVisualRun run = runs[runIndex];
            float relX = localX - run.VisualStartX;
            if (relX <= 0f)
            {
                return AlignToCodePointBoundary(text, run.LeftEdgeLogicalIndex);
            }

            if (relX < run.EffectiveSpan - GeometryEpsilon)
            {
                return HitTestClustersInRun(text, run, localX);
            }

            if (Math.Abs(relX - run.EffectiveSpan) <= GeometryEpsilon && run.PreferCurrentAtExactBoundary)
            {
                return AlignToCodePointBoundary(text, run.RightEdgeLogicalIndex);
            }

            if (run.HasFollowingVisualRun &&
                run.InterRunSpacing > 0f &&
                localX < run.VisualStartX + run.RunWidth + (run.InterRunSpacing * 0.5f))
            {
                return AlignToCodePointBoundary(text, run.RightEdgeLogicalIndex);
            }

            if (runIndex + 1 < runs.Length)
            {
                return AlignToCodePointBoundary(text, runs[runIndex + 1].LeftEdgeLogicalIndex);
            }

            return AlignToCodePointBoundary(text, run.RightEdgeLogicalIndex);
        }

        private int HitTestClustersInRun(string text, CaretVisualRun run, float localX)
        {
            if (run.ClusterCount <= 0)
            {
                return AlignToCodePointBoundary(text, run.LeftEdgeLogicalIndex);
            }

            int startOffset = run.ClusterOffset;
            int lastOffset = startOffset + run.ClusterCount - 1;

            if (run.IsVisualXMonotonic)
            {
                int lo = startOffset;
                int hi = lastOffset;
                int match = lastOffset;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (localX < _clusters[mid].EndX)
                    {
                        match = mid;
                        hi = mid - 1;
                    }
                    else
                    {
                        lo = mid + 1;
                    }
                }

                return EvaluateClusterHit(text, _clusters[match], localX);
            }

            for (int i = startOffset; i <= lastOffset; i++)
            {
                CaretCluster c = _clusters[i];
                if (localX < c.EndX || i == lastOffset)
                {
                    return EvaluateClusterHit(text, c, localX);
                }
            }

            return AlignToCodePointBoundary(text, run.RightEdgeLogicalIndex);
        }

        private static float EvaluateLtrClusterCaretX(CaretCluster c, int clamped)
        {
            if (clamped <= c.LogicalStart)
            {
                return Math.Max(0f, c.StartX);
            }

            float hitSpan = Math.Max(0f, Math.Min(c.AdvanceWidth, c.CellWidth));
            if (c.SubdivideAscii && c.LogicalEnd - c.LogicalStart > 1)
            {
                float fraction = (float)(clamped - c.LogicalStart) / (c.LogicalEnd - c.LogicalStart);
                return Math.Max(0f, c.StartX + (hitSpan * fraction));
            }

            return Math.Max(0f, c.StartX + hitSpan);
        }

        private static int EvaluateClusterHit(string text, CaretCluster c, float localX)
        {
            float hitSpan = Math.Max(0f, Math.Min(c.AdvanceWidth, c.CellWidth));

            if (c.SubdivideAscii && !c.IsRtl && c.LogicalEnd - c.LogicalStart > 1)
            {
                int charCount = c.LogicalEnd - c.LogicalStart;
                float fraction = hitSpan > GeometryEpsilon
                    ? MathHelper.Clamp((localX - c.StartX) / hitSpan, 0f, 1f)
                    : 0f;
                int subOffset = (int)Math.Round(fraction * charCount, MidpointRounding.AwayFromZero);
                return c.LogicalStart + MathHelper.Clamp(subOffset, 0, charCount);
            }

            bool isLeftHalf = localX < c.StartX + (hitSpan * 0.5f);
            int offset = c.IsRtl
                ? (isLeftHalf ? c.LogicalEnd : c.LogicalStart)
                : (isLeftHalf ? c.LogicalStart : c.LogicalEnd);
            return AlignToCodePointBoundary(text, offset);
        }
    }

    private readonly struct MeasureCacheKey : IEquatable<MeasureCacheKey>
    {
        public MeasureCacheKey(
            string text,
            string fontFamily,
            int fontSizeHundredths,
            MacFontWeight weight,
            MacFontSlant slant,
            MacFlowDirection flowDirection,
            string openTypeFeatures,
            int letterSpacingHundredths,
            int lineHeightHundredths,
            MacTextTrimming trimming,
            bool wordWrap,
            MacTextRenderingMode renderingMode,
            int fontRegistryRevision,
            int maxWidthHundredths)
        {
            Text = text;
            FontFamily = fontFamily;
            FontSizeHundredths = fontSizeHundredths;
            Weight = weight;
            Slant = slant;
            FlowDirection = flowDirection;
            OpenTypeFeatures = openTypeFeatures;
            LetterSpacingHundredths = letterSpacingHundredths;
            LineHeightHundredths = lineHeightHundredths;
            Trimming = trimming;
            WordWrap = wordWrap;
            RenderingMode = renderingMode;
            FontRegistryRevision = fontRegistryRevision;
            MaxWidthHundredths = maxWidthHundredths;
        }

        public string Text { get; }
        public string FontFamily { get; }
        public int FontSizeHundredths { get; }
        public MacFontWeight Weight { get; }
        public MacFontSlant Slant { get; }
        public MacFlowDirection FlowDirection { get; }
        public string OpenTypeFeatures { get; }
        public int LetterSpacingHundredths { get; }
        public int LineHeightHundredths { get; }
        public MacTextTrimming Trimming { get; }
        public bool WordWrap { get; }
        public MacTextRenderingMode RenderingMode { get; }
        public int FontRegistryRevision { get; }
        public int MaxWidthHundredths { get; }

        public bool Equals(MeasureCacheKey other) =>
            FontSizeHundredths == other.FontSizeHundredths &&
            Weight == other.Weight &&
            Slant == other.Slant &&
            FlowDirection == other.FlowDirection &&
            LetterSpacingHundredths == other.LetterSpacingHundredths &&
            LineHeightHundredths == other.LineHeightHundredths &&
            Trimming == other.Trimming &&
            WordWrap == other.WordWrap &&
            RenderingMode == other.RenderingMode &&
            FontRegistryRevision == other.FontRegistryRevision &&
            MaxWidthHundredths == other.MaxWidthHundredths &&
            string.Equals(Text, other.Text, StringComparison.Ordinal) &&
            string.Equals(FontFamily, other.FontFamily, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(OpenTypeFeatures, other.OpenTypeFeatures, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is MeasureCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Text);
                hash = (hash * 31) + StringComparer.OrdinalIgnoreCase.GetHashCode(FontFamily);
                hash = (hash * 31) + FontSizeHundredths;
                hash = (hash * 31) + (int)Weight;
                hash = (hash * 31) + (int)Slant;
                hash = (hash * 31) + (int)FlowDirection;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(OpenTypeFeatures);
                hash = (hash * 31) + LetterSpacingHundredths;
                hash = (hash * 31) + LineHeightHundredths;
                hash = (hash * 31) + (int)Trimming;
                hash = (hash * 31) + (WordWrap ? 1 : 0);
                hash = (hash * 31) + (int)RenderingMode;
                hash = (hash * 31) + FontRegistryRevision;
                hash = (hash * 31) + MaxWidthHundredths;
                return hash;
            }
        }
    }

    private readonly struct MeasureCacheEntry
    {
        public MeasureCacheEntry(MeasureCacheKey key, MacSize size)
        {
            Key = key;
            Size = size;
        }

        public MeasureCacheKey Key { get; }
        public MacSize Size { get; }
    }

    private readonly struct LayoutBaseKey : IEquatable<LayoutBaseKey>
    {
        public LayoutBaseKey(
            string text,
            IntPtr typefaceHandle,
            string fontFamily,
            MacFontWeight weight,
            MacFontSlant slant,
            MacFlowDirection flowDirection,
            string openTypeFeatures,
            int fontSizeHundredths,
            int letterSpacingHundredths,
            MacTextRenderingMode renderingMode,
            int fontRegistryRevision)
        {
            Text = text;
            TypefaceHandle = typefaceHandle;
            FontFamily = fontFamily;
            Weight = weight;
            Slant = slant;
            FlowDirection = flowDirection;
            OpenTypeFeatures = openTypeFeatures;
            FontSizeHundredths = fontSizeHundredths;
            LetterSpacingHundredths = letterSpacingHundredths;
            RenderingMode = renderingMode;
            FontRegistryRevision = fontRegistryRevision;
        }

        public string Text { get; }
        public IntPtr TypefaceHandle { get; }
        public string FontFamily { get; }
        public MacFontWeight Weight { get; }
        public MacFontSlant Slant { get; }
        public MacFlowDirection FlowDirection { get; }
        public string OpenTypeFeatures { get; }
        public int FontSizeHundredths { get; }
        public int LetterSpacingHundredths { get; }
        public MacTextRenderingMode RenderingMode { get; }
        public int FontRegistryRevision { get; }

        public bool Equals(LayoutBaseKey other) =>
            TypefaceHandle == other.TypefaceHandle &&
            Weight == other.Weight &&
            Slant == other.Slant &&
            FlowDirection == other.FlowDirection &&
            FontSizeHundredths == other.FontSizeHundredths &&
            LetterSpacingHundredths == other.LetterSpacingHundredths &&
            RenderingMode == other.RenderingMode &&
            FontRegistryRevision == other.FontRegistryRevision &&
            string.Equals(Text, other.Text, StringComparison.Ordinal) &&
            string.Equals(FontFamily, other.FontFamily, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(OpenTypeFeatures, other.OpenTypeFeatures, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is LayoutBaseKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Text);
                hash = (hash * 31) + TypefaceHandle.GetHashCode();
                hash = (hash * 31) + StringComparer.OrdinalIgnoreCase.GetHashCode(FontFamily);
                hash = (hash * 31) + (int)Weight;
                hash = (hash * 31) + (int)Slant;
                hash = (hash * 31) + (int)FlowDirection;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(OpenTypeFeatures);
                hash = (hash * 31) + FontSizeHundredths;
                hash = (hash * 31) + LetterSpacingHundredths;
                hash = (hash * 31) + (int)RenderingMode;
                hash = (hash * 31) + FontRegistryRevision;
                return hash;
            }
        }
    }

    private readonly struct SingleLineWidthCacheKey : IEquatable<SingleLineWidthCacheKey>
    {
        public SingleLineWidthCacheKey(
            string text,
            IntPtr typefaceHandle,
            string fontFamily,
            MacFontWeight weight,
            MacFontSlant slant,
            MacFlowDirection flowDirection,
            string openTypeFeatures,
            int fontSizeHundredths,
            int scaleXHundredths,
            int letterSpacingHundredths,
            MacTextRenderingMode renderingMode,
            int fontRegistryRevision)
        {
            Text = text;
            TypefaceHandle = typefaceHandle;
            FontFamily = fontFamily;
            Weight = weight;
            Slant = slant;
            FlowDirection = flowDirection;
            OpenTypeFeatures = openTypeFeatures;
            FontSizeHundredths = fontSizeHundredths;
            ScaleXHundredths = scaleXHundredths;
            LetterSpacingHundredths = letterSpacingHundredths;
            RenderingMode = renderingMode;
            FontRegistryRevision = fontRegistryRevision;
        }

        public string Text { get; }
        public IntPtr TypefaceHandle { get; }
        public string FontFamily { get; }
        public MacFontWeight Weight { get; }
        public MacFontSlant Slant { get; }
        public MacFlowDirection FlowDirection { get; }
        public string OpenTypeFeatures { get; }
        public int FontSizeHundredths { get; }
        public int ScaleXHundredths { get; }
        public int LetterSpacingHundredths { get; }
        public MacTextRenderingMode RenderingMode { get; }
        public int FontRegistryRevision { get; }

        public bool Equals(SingleLineWidthCacheKey other) =>
            TypefaceHandle == other.TypefaceHandle &&
            Weight == other.Weight &&
            Slant == other.Slant &&
            FlowDirection == other.FlowDirection &&
            FontSizeHundredths == other.FontSizeHundredths &&
            ScaleXHundredths == other.ScaleXHundredths &&
            LetterSpacingHundredths == other.LetterSpacingHundredths &&
            RenderingMode == other.RenderingMode &&
            FontRegistryRevision == other.FontRegistryRevision &&
            string.Equals(Text, other.Text, StringComparison.Ordinal) &&
            string.Equals(FontFamily, other.FontFamily, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(OpenTypeFeatures, other.OpenTypeFeatures, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is SingleLineWidthCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Text);
                hash = (hash * 31) + TypefaceHandle.GetHashCode();
                hash = (hash * 31) + StringComparer.OrdinalIgnoreCase.GetHashCode(FontFamily);
                hash = (hash * 31) + (int)Weight;
                hash = (hash * 31) + (int)Slant;
                hash = (hash * 31) + (int)FlowDirection;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(OpenTypeFeatures);
                hash = (hash * 31) + FontSizeHundredths;
                hash = (hash * 31) + ScaleXHundredths;
                hash = (hash * 31) + LetterSpacingHundredths;
                hash = (hash * 31) + (int)RenderingMode;
                hash = (hash * 31) + FontRegistryRevision;
                return hash;
            }
        }
    }

    private readonly struct SingleLineWidthCacheEntry
    {
        public SingleLineWidthCacheEntry(SingleLineWidthCacheKey key, SKTypeface typeface, float width)
        {
            Key = key;
            Typeface = typeface;
            Width = width;
        }

        public SingleLineWidthCacheKey Key { get; }
        public SKTypeface Typeface { get; }
        public float Width { get; }
    }

    private readonly struct CaretGeometryCacheKey : IEquatable<CaretGeometryCacheKey>
    {
        public CaretGeometryCacheKey(
            string text,
            IntPtr typefaceHandle,
            string fontFamily,
            MacFontWeight weight,
            MacFontSlant slant,
            MacFlowDirection flowDirection,
            string openTypeFeatures,
            int fontSizeHundredths,
            int letterSpacingHundredths,
            MacTextRenderingMode renderingMode,
            int fontRegistryRevision)
        {
            Text = text;
            TypefaceHandle = typefaceHandle;
            FontFamily = fontFamily;
            Weight = weight;
            Slant = slant;
            FlowDirection = flowDirection;
            OpenTypeFeatures = openTypeFeatures;
            FontSizeHundredths = fontSizeHundredths;
            LetterSpacingHundredths = letterSpacingHundredths;
            RenderingMode = renderingMode;
            FontRegistryRevision = fontRegistryRevision;
        }

        public string Text { get; }
        public IntPtr TypefaceHandle { get; }
        public string FontFamily { get; }
        public MacFontWeight Weight { get; }
        public MacFontSlant Slant { get; }
        public MacFlowDirection FlowDirection { get; }
        public string OpenTypeFeatures { get; }
        public int FontSizeHundredths { get; }
        public int LetterSpacingHundredths { get; }
        public MacTextRenderingMode RenderingMode { get; }
        public int FontRegistryRevision { get; }

        public bool Equals(CaretGeometryCacheKey other) =>
            TypefaceHandle == other.TypefaceHandle &&
            Weight == other.Weight &&
            Slant == other.Slant &&
            FlowDirection == other.FlowDirection &&
            FontSizeHundredths == other.FontSizeHundredths &&
            LetterSpacingHundredths == other.LetterSpacingHundredths &&
            RenderingMode == other.RenderingMode &&
            FontRegistryRevision == other.FontRegistryRevision &&
            string.Equals(Text, other.Text, StringComparison.Ordinal) &&
            string.Equals(FontFamily, other.FontFamily, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(OpenTypeFeatures, other.OpenTypeFeatures, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is CaretGeometryCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Text);
                hash = (hash * 31) + TypefaceHandle.GetHashCode();
                hash = (hash * 31) + StringComparer.OrdinalIgnoreCase.GetHashCode(FontFamily);
                hash = (hash * 31) + (int)Weight;
                hash = (hash * 31) + (int)Slant;
                hash = (hash * 31) + (int)FlowDirection;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(OpenTypeFeatures);
                hash = (hash * 31) + FontSizeHundredths;
                hash = (hash * 31) + LetterSpacingHundredths;
                hash = (hash * 31) + (int)RenderingMode;
                hash = (hash * 31) + FontRegistryRevision;
                return hash;
            }
        }
    }

    private readonly struct CaretGeometryCacheEntry
    {
        public CaretGeometryCacheEntry(CaretGeometryCacheKey key, SKTypeface typeface, LineCaretGeometry geometry)
        {
            Key = key;
            Typeface = typeface;
            Geometry = geometry;
        }

        public CaretGeometryCacheKey Key { get; }
        public SKTypeface Typeface { get; }
        public LineCaretGeometry Geometry { get; }
    }

    private readonly struct ScopedFont : IDisposable
    {
        private readonly SkiaFontCache.FontLease _lease;
        private readonly SKFont? _ownedFont;

        public ScopedFont(SkiaFontCache.FontLease lease)
        {
            _lease = lease;
            _ownedFont = null;
        }

        public ScopedFont(SKFont ownedFont)
        {
            _lease = default;
            _ownedFont = ownedFont;
        }

        public SKFont Font => _ownedFont ?? _lease.Font;

        public SKFontMetrics Metrics => _ownedFont is not null ? _ownedFont.Metrics : _lease.Metrics;

        public void Dispose()
        {
            if (_ownedFont is not null)
            {
                _ownedFont.Dispose();
            }
            else
            {
                _lease.Dispose();
            }
        }
    }

    private readonly struct LayoutCacheEntry
    {
        public LayoutCacheEntry(
            LayoutBaseKey baseKey,
            int requestedMaxWidthQ,
            SKTypeface typeface,
            string[] lines,
            float validMinWidth,
            float validMaxWidth,
            float maxLineWidth,
            int charCost)
        {
            BaseKey = baseKey;
            RequestedMaxWidthQ = requestedMaxWidthQ;
            Typeface = typeface;
            Lines = lines;
            ValidMinWidth = validMinWidth;
            ValidMaxWidth = validMaxWidth;
            MaxLineWidth = maxLineWidth;
            CharCost = charCost;
        }

        public LayoutBaseKey BaseKey { get; }
        public int RequestedMaxWidthQ { get; }
        public SKTypeface Typeface { get; }
        public string[] Lines { get; }
        public float ValidMinWidth { get; }
        public float ValidMaxWidth { get; }
        public float MaxLineWidth { get; }
        public int CharCost { get; }

        public LayoutCacheEntry WithMeasuredUnwrappedWidth(float measuredMaxLineWidth) =>
            new(
                BaseKey,
                RequestedMaxWidthQ,
                Typeface,
                Lines,
                validMinWidth: measuredMaxLineWidth,
                validMaxWidth: ValidMaxWidth,
                maxLineWidth: measuredMaxLineWidth,
                CharCost);
    }

    internal readonly struct TextRun
    {
        public TextRun(int start, int length, SKTypeface typeface)
        {
            Start = start;
            Length = length;
            Typeface = typeface;
        }

        public int Start { get; }
        public int Length { get; }
        public SKTypeface Typeface { get; }
    }

    private readonly struct VisualCluster
    {
        public VisualCluster(int clusterStart, int clusterEnd, float startX, float advanceWidth, float width)
        {
            ClusterStart = clusterStart;
            ClusterEnd = clusterEnd;
            StartX = startX;
            AdvanceWidth = advanceWidth;
            Width = width;
        }

        public int ClusterStart { get; }
        public int ClusterEnd { get; }
        public float StartX { get; }
        public float AdvanceWidth { get; }
        public float Width { get; }
    }

    private sealed class HitTestShaperPool : IDisposable
    {
        private readonly object _sync = new();
        private readonly Dictionary<IntPtr, LinkedListNode<ShaperEntry>> _entries = new();
        private readonly LinkedList<ShaperEntry> _lruList = new();
        private readonly int _maxEntries;
        private int _nativeUnavailable;
        private bool _disposed;

        public HitTestShaperPool(int maxEntries)
        {
            _maxEntries = Math.Max(1, maxEntries);
        }

        public bool IsAvailable => Volatile.Read(ref _nativeUnavailable) == 0;

        public int Count
        {
            get
            {
                lock (_sync)
                {
                    return _entries.Count;
                }
            }
        }

        public void Clear()
        {
            List<SKShaper>? shapersToDispose = null;
            lock (_sync)
            {
                if (_disposed || _entries.Count == 0)
                {
                    return;
                }

                shapersToDispose = new List<SKShaper>(_entries.Count);
                foreach (ShaperEntry entry in _lruList)
                {
                    SKShaper? shaper = MarkEvictedLocked(entry);
                    if (shaper is not null)
                    {
                        shapersToDispose.Add(shaper);
                    }
                }

                _entries.Clear();
                _lruList.Clear();
            }

            DisposeShapers(shapersToDispose);
        }

        public void Dispose()
        {
            List<SKShaper>? shapersToDispose = null;
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                if (_lruList.Count > 0)
                {
                    shapersToDispose = new List<SKShaper>(_lruList.Count);
                    foreach (ShaperEntry entry in _lruList)
                    {
                        SKShaper? shaper = MarkEvictedLocked(entry);
                        if (shaper is not null)
                        {
                            shapersToDispose.Add(shaper);
                        }
                    }
                }

                _entries.Clear();
                _lruList.Clear();
            }

            DisposeShapers(shapersToDispose);
        }

        public bool TryShapeUtf16(
            string text,
            SKFont font,
            out HarfBuzzSharp.GlyphInfo[]? glyphInfos,
            out HarfBuzzSharp.GlyphPosition[]? glyphPositions,
            out bool isRtl,
            bool? forceRightToLeft = null)
        {
            glyphInfos = null;
            glyphPositions = null;
            isRtl = false;

            if (string.IsNullOrEmpty(text) || font is null || Volatile.Read(ref _nativeUnavailable) != 0)
            {
                return false;
            }

            SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
            if (typeface is null || typeface.Handle == IntPtr.Zero)
            {
                return false;
            }

            ShaperEntry? entry = AcquireEntry(typeface);
            if (entry is null)
            {
                return false;
            }

            try
            {
                using var buffer = new HarfBuzzSharp.Buffer();
                buffer.AddUtf16(text, 0, text.Length);
                if (forceRightToLeft.HasValue)
                {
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

                isRtl = buffer.Direction == HarfBuzzSharp.Direction.RightToLeft;

                lock (entry.ShapeLock)
                {
                    _ = entry.Shaper.Shape(buffer, font);
                }

                if (buffer.Length <= 0)
                {
                    return false;
                }

                glyphInfos = buffer.GlyphInfos;
                glyphPositions = buffer.GlyphPositions;
                return glyphInfos is not null &&
                       glyphPositions is not null &&
                       glyphInfos.Length > 0 &&
                       glyphInfos.Length == glyphPositions.Length;
            }
            catch (Exception ex) when (IsNativeHarfBuzzLoadFailure(ex))
            {
                Volatile.Write(ref _nativeUnavailable, 1);
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseLease(entry);
            }
        }

        private ShaperEntry? AcquireEntry(SKTypeface typeface)
        {
            IntPtr handle = typeface.Handle;
            if (handle == IntPtr.Zero)
            {
                return null;
            }

            SKShaper? staleToDispose = null;
            lock (_sync)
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
                        PromoteToMostRecentLocked(_lruList, existingNode);
                        existingNode.Value.ActiveLeases++;
                        return existingNode.Value;
                    }

                    _entries.Remove(handle);
                    _lruList.Remove(existingNode);
                    staleToDispose = MarkEvictedLocked(existingNode.Value);
                }
            }

            staleToDispose?.Dispose();

            SKShaper created;
            try
            {
                created = new SKShaper(typeface);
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

            List<SKShaper>? evictedShapers = null;
            SKShaper? duplicateToDispose = null;
            ShaperEntry? resultEntry = null;

            lock (_sync)
            {
                if (_disposed)
                {
                    duplicateToDispose = created;
                }
                else if (_entries.TryGetValue(handle, out LinkedListNode<ShaperEntry>? racedNode) &&
                         ReferenceEquals(racedNode.Value.Typeface, typeface) &&
                         racedNode.Value.Typeface.Handle == handle)
                {
                    duplicateToDispose = created;
                    PromoteToMostRecentLocked(_lruList, racedNode);
                    racedNode.Value.ActiveLeases++;
                    resultEntry = racedNode.Value;
                }
                else
                {
                    if (_entries.TryGetValue(handle, out LinkedListNode<ShaperEntry>? oldNode))
                    {
                        _entries.Remove(handle);
                        _lruList.Remove(oldNode);
                        SKShaper? oldShaper = MarkEvictedLocked(oldNode.Value);
                        if (oldShaper is not null)
                        {
                            evictedShapers ??= new List<SKShaper>();
                            evictedShapers.Add(oldShaper);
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

                    while (_entries.Count > _maxEntries && _lruList.Last is not null)
                    {
                        LinkedListNode<ShaperEntry> oldest = _lruList.Last;
                        _lruList.RemoveLast();
                        _entries.Remove(oldest.Value.Handle);

                        SKShaper? evicted = MarkEvictedLocked(oldest.Value);
                        if (evicted is not null)
                        {
                            evictedShapers ??= new List<SKShaper>();
                            evictedShapers.Add(evicted);
                        }
                    }
                }
            }

            duplicateToDispose?.Dispose();
            DisposeShapers(evictedShapers);
            return resultEntry;
        }

        private void ReleaseLease(ShaperEntry entry)
        {
            SKShaper? toDispose = null;
            lock (_sync)
            {
                if (entry.ActiveLeases > 0)
                {
                    entry.ActiveLeases--;
                }

                if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
                {
                    entry.Disposed = true;
                    toDispose = entry.Shaper;
                }
            }

            toDispose?.Dispose();
        }

        private static SKShaper? MarkEvictedLocked(ShaperEntry entry)
        {
            entry.Evicted = true;
            if (entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                return entry.Shaper;
            }

            return null;
        }

        private static void DisposeShapers(List<SKShaper>? shapers)
        {
            if (shapers is null)
            {
                return;
            }

            for (int i = 0; i < shapers.Count; i++)
            {
                shapers[i].Dispose();
            }
        }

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

        private sealed class ShaperEntry
        {
            public ShaperEntry(IntPtr handle, SKTypeface typeface, SKShaper shaper)
            {
                Handle = handle;
                Typeface = typeface;
                Shaper = shaper;
                ShapeLock = new object();
            }

            public IntPtr Handle { get; }
            public SKTypeface Typeface { get; }
            public SKShaper Shaper { get; }
            public object ShapeLock { get; }
            public int ActiveLeases { get; set; }
            public bool Evicted { get; set; }
            public bool Disposed { get; set; }
        }
    }
}

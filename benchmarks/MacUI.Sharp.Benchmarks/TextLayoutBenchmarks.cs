using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Text;

namespace MacUI.Sharp.Benchmarks;

/// <summary>
/// BenchmarkDotNet suite measuring Series 0.6 typography, text layout caching, incremental paragraph
/// wrapping, binary-search caret hit-testing, HarfBuzz complex-script shaping, and Unicode BiDi (UAX #9)
/// resolution hot paths.
/// </summary>
[MemoryDiagnoser]
public class TextLayoutBenchmarks
{
    private const int CanvasWidth = 640;
    private const int CanvasHeight = 320;
    private const float MultilineLabelMaxWidth = 280f;
    private const float MultilineLabelBoxHeight = 180f;
    private const int LongParagraphTargetChars = 2400;
    private const int CaretProbeCount = 10;
    private const int WrapWidthCycleCount = 256;
    private const int WrapWidthStride = 99;

    private static readonly MacTextStyle DefaultStyle = new("Segoe UI", 14f);

    private SkiaSurfaceHost? _surfaceHost;
    private SkiaMacCanvas? _canvas;

    private string _multilineLabelText = string.Empty;
    private MacTextStyle _multilineLabelStyle = DefaultStyle;

    private string _longParagraph2400 = string.Empty;
    private MacTextStyle _paragraphStyle = DefaultStyle;
    private float[] _wrapWidths = Array.Empty<float>();
    private int _wrapWidthCursor;

    private string _caretLine = string.Empty;
    private MacTextStyle _caretStyle = DefaultStyle;
    private int[] _caretOffsets = Array.Empty<int>();
    private float[] _caretProbeXs = Array.Empty<float>();

    private string _mixedBiDiEmojiText = string.Empty;
    private MacTextStyle _bidiEmojiStyle = DefaultStyle;

    private string _mixedBiDiParagraph = string.Empty;
    private bool _isInitialized;

    /// <summary>
    /// Initializes reusable Skia software rendering surfaces, text styles, benchmark text payloads,
    /// and primed measurement, layout, and caret-geometry caches.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        Cleanup();

        SkiaTextMeasurer.EnsureRegistered();
        SkiaHarfBuzzTextShaper.EnsureRegistered();

        try
        {
            SkiaTextMeasurer measurer = SkiaTextMeasurer.Shared;
            measurer.ClearCaches();
            measurer.ResetCacheDiagnostics();

            SkiaHarfBuzzTextShaper shaper = SkiaHarfBuzzTextShaper.Shared;
            shaper.ClearCache();
            shaper.ResetCacheStatistics();

            _surfaceHost = SkiaSurfaceHost.CreateSoftware(CanvasWidth, CanvasHeight);
            _surfaceHost.ApplyPerformanceMode(MacPerformanceMode.Balanced);
            _canvas = _surfaceHost.BorrowCanvas();

            _multilineLabelText =
                "MacUI.Sharp V0.6 aligns Measure and DrawText layout cache intervals so every wrapped " +
                "multiline label avoids redundant line breaking during 120Hz Liquid Glass repaint frames.";
            _multilineLabelStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 13.5f,
                Weight: MacFontWeight.Regular,
                LineHeight: 19f,
                Color: MacColor.FromRgb(24, 28, 34),
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Top,
                Trimming: MacTextTrimming.None,
                WordWrap: true);

            // Warm Measure -> DrawText caches so MeasureThenDrawText_WarmCacheHit exercises the hot hit path.
            MacSize warmLabel = measurer.Measure(_multilineLabelText, _multilineLabelStyle, MultilineLabelMaxWidth);
            _canvas.Clear(MacColor.White);
            _canvas.DrawText(
                _multilineLabelText,
                new MacRect(16f, 16f, warmLabel.Width, MultilineLabelBoxHeight),
                _multilineLabelStyle);

            _longParagraph2400 = BuildLongParagraph(LongParagraphTargetChars);
            _paragraphStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 13f,
                Weight: MacFontWeight.Regular,
                LineHeight: 18.5f,
                Color: MacColor.FromRgb(20, 24, 30),
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Top,
                Trimming: MacTextTrimming.None,
                WordWrap: true);

            // Build a 256-width permutation (stride 99, coprime to 256) spanning 220..679 DIP so
            // WrapLongParagraph_2400Chars continuously exercises real O(N) incremental wrapping
            // beyond both the 8-entry layout bucket and the 512K-character measurement budget.
            _wrapWidths = new float[WrapWidthCycleCount];
            for (int i = 0; i < WrapWidthCycleCount; i++)
            {
                int permuted = (i * WrapWidthStride) & (WrapWidthCycleCount - 1);
                _wrapWidths[i] = 220f + (permuted * 1.8f);
            }

            _wrapWidthCursor = 0;

            _caretLine =
                "MacUI.Sharp V0.6 SkiaTextMeasurer caches per-line cluster geometry (液态玻璃渲染API) for O(log N) caret hit-testing.";
            _caretStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 14f,
                Weight: MacFontWeight.Regular,
                LineHeight: 20f,
                Color: MacColor.Black,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.None,
                WordWrap: false);

            _caretOffsets = new int[CaretProbeCount];
            _caretProbeXs = new float[CaretProbeCount];
            int lineLength = _caretLine.Length;
            for (int i = 0; i < CaretProbeCount; i++)
            {
                _caretOffsets[i] = (int)Math.Round((i + 1) * (double)lineLength / (CaretProbeCount + 1));
            }

            // Prime the per-line caret cluster geometry cache and capture realistic hit-test X coordinates.
            for (int i = 0; i < CaretProbeCount; i++)
            {
                _caretProbeXs[i] = measurer.MeasurePrefixWidth(_caretLine, _caretOffsets[i], _caretStyle);
            }

            _mixedBiDiEmojiText =
                "MacUI.Sharp \u0645\u0631\u062D\u0628\u0627 \u0628\u0627\u0644\u0639\u0627\u0644\u0645 2026 " +
                "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466 " +
                "\U0001F926\u200D\u2640\uFE0F => Liquid Glass";
            _bidiEmojiStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 14f,
                Weight: MacFontWeight.Regular,
                LineHeight: 20f,
                Color: MacColor.Black)
            {
                OpenTypeFeatures = "liga,calt,kern"
            };

            _mixedBiDiParagraph =
                "Release 2026: \u0645\u0631\u062D\u0628\u0627 \u0628\u0627\u0644\u0639\u0627\u0644\u0645 (v0.6.0-rc.4) - " +
                "Order #48219 \u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD 100% ready.\n" +
                "\u0627\u0644\u0639\u0631\u0628\u064A\u0629 + English 123.45 [RTL/LTR] \u0648\u0627\u062C\u0647\u0629 \u0627\u0644\u0645\u0633\u062A\u062E\u062F\u0645 60Hz-360Hz.\n" +
                "Metric (\u0642\u064A\u0627\u0633 99.95%) -> Skia/HarfBuzz \u05D1\u05D3\u05D9\u05E7\u05EA \u05D1\u05D9\u05E6\u05D5\u05E2\u05D9\u05DD 2026.";

            _isInitialized = true;
        }
        catch
        {
            Cleanup();
            throw;
        }
    }

    /// <summary>
    /// Releases native Skia surfaces and clears shared typography and HarfBuzz caches.
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _canvas = null;

        if (_surfaceHost is not null)
        {
            _surfaceHost.Dispose();
            _surfaceHost = null;
        }

        SkiaTextMeasurer.Shared.ClearCaches();
        SkiaHarfBuzzTextShaper.Shared.ClearCache();
        _isInitialized = false;
    }

    /// <summary>
    /// Measures and renders a wrapped multiline label on <see cref="SkiaMacCanvas"/> via the primed
    /// <see cref="SkiaTextMeasurer.Measure"/> and <see cref="SkiaMacCanvas.DrawText"/> warm cache path.
    /// </summary>
    [Benchmark]
    public MacSize MeasureThenDrawText_WarmCacheHit()
    {
        SkiaMacCanvas canvas = _canvas
            ?? throw new InvalidOperationException("TextLayoutBenchmarks.Setup() must run before benchmarking.");

        MacSize measured = SkiaTextMeasurer.Shared.Measure(
            _multilineLabelText,
            _multilineLabelStyle,
            MultilineLabelMaxWidth);

        canvas.DrawText(
            _multilineLabelText,
            new MacRect(16f, 16f, measured.Width, MultilineLabelBoxHeight),
            _multilineLabelStyle);

        return measured;
    }

    /// <summary>
    /// Measures and wraps a ~2,400-character paragraph via <see cref="SkiaTextMeasurer.Shared"/>
    /// across rotating column widths to exercise the Series 0.6 O(N) incremental paragraph wrapper.
    /// </summary>
    [Benchmark]
    public MacSize WrapLongParagraph_2400Chars()
    {
        float wrapWidth = _wrapWidths[_wrapWidthCursor++ & (WrapWidthCycleCount - 1)];
        return SkiaTextMeasurer.Shared.Measure(_longParagraph2400, _paragraphStyle, wrapWidth);
    }

    /// <summary>
    /// Runs <see cref="SkiaTextMeasurer.MeasurePrefixWidth"/> and <see cref="SkiaTextMeasurer.HitTestCaretIndex"/>
    /// across 10 logical/visual probe offsets on a cached line geometry using O(log N) binary search.
    /// </summary>
    [Benchmark]
    public float CaretHitTestAndPrefixWidth_BinarySearch()
    {
        SkiaTextMeasurer measurer = SkiaTextMeasurer.Shared;
        float totalWidth = 0f;
        int totalIndex = 0;

        for (int i = 0; i < CaretProbeCount; i++)
        {
            float prefixWidth = measurer.MeasurePrefixWidth(_caretLine, _caretOffsets[i], _caretStyle);
            int caretIndex = measurer.HitTestCaretIndex(_caretLine, _caretProbeXs[i], _caretStyle);
            totalWidth += prefixWidth;
            totalIndex += caretIndex;
        }

        return totalWidth + totalIndex;
    }

    /// <summary>
    /// Runs <see cref="SkiaHarfBuzzTextShaper.Shape"/> on mixed Arabic RTL, Latin, digits,
    /// OpenType ligatures, and ZWJ Emoji text.
    /// </summary>
    [Benchmark]
    public MacTextShapingResult HarfBuzzShape_MixedBiDiArabicAndEmoji()
    {
        return SkiaHarfBuzzTextShaper.Shared.Shape(_mixedBiDiEmojiText, _bidiEmojiStyle);
    }

    /// <summary>
    /// Runs <see cref="MacUnicodeBiDi.ResolveVisualRuns"/> on a multi-paragraph mixed RTL/LTR/numeric
    /// text sample with Arabic, Hebrew, Latin, numbers, and paired brackets.
    /// </summary>
    [Benchmark]
    public int UnicodeBiDi_ResolveMixedParagraph()
    {
        IReadOnlyList<MacBiDiRun> runs = MacUnicodeBiDi.ResolveVisualRuns(
            _mixedBiDiParagraph,
            MacFlowDirection.Auto);
        return runs.Count;
    }

    /// <summary>
    /// Executes each <see cref="BenchmarkAttribute"/> method once, validates core typography and cache
    /// invariants, and returns a concise summary string for <c>--smoke</c> verification.
    /// </summary>
    public string RunSmokeVerification()
    {
        bool ownedSetup = false;
        if (!_isInitialized)
        {
            Setup();
            ownedSetup = true;
        }

        try
        {
            SkiaTextMeasurer measurer = SkiaTextMeasurer.Shared;

            long measureHitsBefore = measurer.MeasureCacheHitCount;
            long layoutHitsBefore = measurer.LayoutCacheHitCount;
            MacSize labelSize = MeasureThenDrawText_WarmCacheHit();
            long measureHitsDelta = measurer.MeasureCacheHitCount - measureHitsBefore;
            long layoutHitsDelta = measurer.LayoutCacheHitCount - layoutHitsBefore;

            if (labelSize.Width <= 0f || labelSize.Height <= 0f)
            {
                throw new InvalidOperationException(
                    $"Expected non-empty measured label size, got {labelSize.Width}x{labelSize.Height}.");
            }

            if (measureHitsDelta < 1L || layoutHitsDelta < 1L)
            {
                throw new InvalidOperationException(
                    $"Expected MeasureThenDrawText_WarmCacheHit to hit measure and layout caches (measureHits=+{measureHitsDelta}, layoutHits=+{layoutHitsDelta}).");
            }

            MacSize paragraphSize = WrapLongParagraph_2400Chars();
            if (_longParagraph2400.Length < 2300 || paragraphSize.Width <= 0f || paragraphSize.Height <= 0f)
            {
                throw new InvalidOperationException(
                    $"Expected valid ~2400-char wrapped paragraph metrics, got len={_longParagraph2400.Length}, size={paragraphSize.Width}x{paragraphSize.Height}.");
            }

            long caretHitsBefore = measurer.CaretGeometryCacheHitCount;
            float caretChecksum = CaretHitTestAndPrefixWidth_BinarySearch();
            long caretHitsDelta = measurer.CaretGeometryCacheHitCount - caretHitsBefore;
            if (caretChecksum <= 0f || caretHitsDelta < CaretProbeCount * 2L)
            {
                throw new InvalidOperationException(
                    $"Expected cached caret binary-search hits >= {CaretProbeCount * 2}, got checksum={caretChecksum}, hits=+{caretHitsDelta}.");
            }

            MacTextShapingResult shaping = HarfBuzzShape_MixedBiDiArabicAndEmoji();
            if (shaping.AdvanceWidth <= 0f || shaping.GlyphCount <= 0 || !shaping.ContainsRtl || !shaping.HasComplexEmoji)
            {
                throw new InvalidOperationException(
                    $"Expected valid mixed BiDi/Emoji HarfBuzz shaping result, got advance={shaping.AdvanceWidth}, glyphs={shaping.GlyphCount}, rtl={shaping.ContainsRtl}, emoji={shaping.HasComplexEmoji}.");
            }

            int bidiRunCount = UnicodeBiDi_ResolveMixedParagraph();
            if (bidiRunCount < 6)
            {
                throw new InvalidOperationException(
                    $"Expected mixed RTL/LTR/numeric paragraph to produce >= 6 BiDi visual runs, got {bidiRunCount}.");
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "label={0:F1}x{1:F1} (layoutHits+{2}), wrap2400={3}ch/{4:F1}x{5:F1}, caretSum={6:F1} (caretHits+{7}), hbGlyphs={8} (hb={9}), bidiRuns={10}",
                labelSize.Width,
                labelSize.Height,
                layoutHitsDelta,
                _longParagraph2400.Length,
                paragraphSize.Width,
                paragraphSize.Height,
                caretChecksum,
                caretHitsDelta,
                shaping.GlyphCount,
                shaping.UsedHarfBuzz,
                bidiRunCount);
        }
        finally
        {
            if (ownedSetup)
            {
                Cleanup();
            }
        }
    }

    private static string BuildLongParagraph(int targetLength)
    {
        const string segment =
            "MacUI.Sharp delivers crisp macOS Sequoia and Liquid Glass typography on Windows and Linux with O(N) incremental paragraph wrapping and HiDPI ClearType text. ";

        var sb = new StringBuilder(targetLength + segment.Length + 16);
        int index = 1;
        while (sb.Length < targetLength)
        {
            sb.Append('[').Append(index++).Append("] ").Append(segment);
        }

        return sb.ToString();
    }
}

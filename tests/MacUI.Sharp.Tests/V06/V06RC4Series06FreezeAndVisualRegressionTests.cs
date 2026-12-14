using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V06;

/// <summary>
/// Series 0.6 Freeze (<c>V0.6-RC4</c>) end-to-end cross-feature visual and performance regression gate
/// across all 5 target frameworks (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>).
/// Combines <see cref="MacRichTextBlock"/> (bold/italic/underline/strikethrough, Arabic BiDi, CJK,
/// English, and ZWJ Emoji), <see cref="MacDrawingSurface"/> (<see cref="IMacVectorCanvas"/>
/// <see cref="IMacVectorCanvas.ClipPath"/> + dashed gradient <see cref="MacStrokeStyle"/> +
/// <see cref="MacMatrix2D"/>), <see cref="MacSvgIcon"/> (<c>EvenOdd</c> + <c>&lt;clipPath&gt;</c>),
/// <see cref="MacIconButton"/> (<see cref="MacIconButton.SvgIcon"/> + <see cref="MacIconButton.ImageIcon"/>),
/// 9-slice outer shadows, optical Liquid Glass <see cref="IMacCanvas.DrawBackdropBlur"/>,
/// multi-format export (PNG/JPEG/WebP/SVG/2-page PDF), 20-frame cache stability, dynamic DPI
/// transition recovery, and headless-Linux-safe CJK/BiDi/Emoji rendering invariants.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V06RC4Series06FreezeAndVisualRegressionTests : IDisposable
{
    private const int SheetLogicalWidth = 960;
    private const int SheetLogicalHeight = 640;
    private const float RetinaScale = 2f;

    private static readonly MacSize SheetLogicalSize = new(SheetLogicalWidth, SheetLogicalHeight);
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private const string CompositeZwjFamily = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466";
    private const string CompositeZwjFacepalm = "\U0001F926\u200D\u2640\uFE0F";
    private const string CompositeFlagCn = "\U0001F1E8\U0001F1F3";

    private const string CompositeSvgEvenOddClipMarkup = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="100" height="100">
          <defs>
            <linearGradient id="sg" x1="0%" y1="0%" x2="100%" y2="0%">
              <stop offset="0%" stop-color="#FF3B30" />
              <stop offset="100%" stop-color="#0A84FF" />
            </linearGradient>
            <clipPath id="sc">
              <circle cx="50" cy="50" r="42" />
            </clipPath>
          </defs>
          <path fill-rule="evenodd" fill="#007AFF" d="M 10 10 H 90 V 90 H 10 Z M 34 34 H 66 V 66 H 34 Z" />
          <path clip-path="url(#sc)" fill="none" stroke="url(#sg)" stroke-width="6" stroke-dasharray="6 3" stroke-linecap="butt" stroke-linejoin="bevel" d="M 4 50 L 96 50" />
        </svg>
        """;

    private const string ToolbarSvgBadgeMarkup = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24">
          <defs>
            <linearGradient id="btnGrad" x1="0%" y1="0%" x2="100%" y2="100%">
              <stop offset="0%" stop-color="#0A84FF" />
              <stop offset="100%" stop-color="#BF5AF2" />
            </linearGradient>
          </defs>
          <circle cx="12" cy="12" r="9" fill="url(#btnGrad)" />
          <path d="M 8 12 L 11 15 L 16.5 9.5" fill="none" stroke="#FFFFFF" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" />
        </svg>
        """;

    public V06RC4Series06FreezeAndVisualRegressionTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacFontRegistry.UnregisterAll();
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        SkiaSurfaceHost.PlatformPixelGeometryDetector = null;
        SkiaImageCache.MaxCacheBytes = SkiaImageCache.DefaultMaxCacheBytes;
        SkiaResourceCaches.ClearAll();
        SkiaShadowBitmapCache.Shared.ResetStatistics();
        SkiaResourceCaches.SharedGradientShaderCache.ResetStatistics();
        SkiaTextMeasurer.Shared.ClearCaches();
        SkiaTextMeasurer.Shared.ResetCacheDiagnostics();
        SkiaHarfBuzzTextShaper.Shared.ClearCache();
        SkiaHarfBuzzTextShaper.Shared.ResetCacheStatistics();
        SkiaTextMeasurer.EnsureRegistered();
        SkiaHarfBuzzTextShaper.EnsureRegistered();
        SkiaAnimatedImageDecoder.EnsureRegistered();
        SkiaResourceCaches.EnsureDpiListenerRegistered();
    }

    // -------------------------------------------------------------------------
    // 1. Full Series 0.6 Retina 2x Composite Visual Sheet (Light Glass & Dark Glass)
    // -------------------------------------------------------------------------

    [Fact]
    public void Series06CompositeVisualSheet_LightAndDarkRetina2x_RendersDistinctLuminanceAndValidSubRegions()
    {
        Series06CompositePanel lightPanel = CreatePreparedCompositePanel(MacTheme.Light(MacVisualStyle.LiquidGlass));
        Series06CompositePanel darkPanel = CreatePreparedCompositePanel(MacTheme.Dark(MacVisualStyle.LiquidGlass));

        byte[] lightPng = SkiaSnapshotExporter.RenderToPngBytes(
            SheetLogicalSize,
            RetinaScale,
            (canvas, _) => lightPanel.Render(canvas));

        byte[] darkPng = SkiaSnapshotExporter.RenderToPngBytes(
            SheetLogicalSize,
            RetinaScale,
            (canvas, _) => darkPanel.Render(canvas));

        AssertHasPngSignature(lightPng);
        AssertHasPngSignature(darkPng);

        using SKBitmap? lightBmp = SKBitmap.Decode(lightPng);
        using SKBitmap? darkBmp = SKBitmap.Decode(darkPng);
        Assert.NotNull(lightBmp);
        Assert.NotNull(darkBmp);

        int expectedPxW = (int)(SheetLogicalWidth * RetinaScale);
        int expectedPxH = (int)(SheetLogicalHeight * RetinaScale);
        Assert.Equal(expectedPxW, lightBmp!.Width);
        Assert.Equal(expectedPxH, lightBmp.Height);
        Assert.Equal(expectedPxW, darkBmp!.Width);
        Assert.Equal(expectedPxH, darkBmp.Height);

        // Full sheet luminance and RGB/alpha integrity.
        RegionStats lightFull = AnalyzeRegion(lightBmp, new MacRect(0f, 0f, SheetLogicalWidth, SheetLogicalHeight), RetinaScale, stridePx: 4);
        RegionStats darkFull = AnalyzeRegion(darkBmp, new MacRect(0f, 0f, SheetLogicalWidth, SheetLogicalHeight), RetinaScale, stridePx: 4);

        Assert.Equal(0, lightFull.CorruptedAlphaPixels);
        Assert.Equal(0, darkFull.CorruptedAlphaPixels);
        Assert.True(lightFull.DistinctQuantizedColors >= 24, $"Expected rich Light Glass palette, got {lightFull.DistinctQuantizedColors}.");
        Assert.True(darkFull.DistinctQuantizedColors >= 24, $"Expected rich Dark Glass palette, got {darkFull.DistinctQuantizedColors}.");
        Assert.True(
            lightFull.MeanLuminance > 175.0,
            string.Format(CultureInfo.InvariantCulture, "Expected bright Light Liquid Glass sheet (>175), got {0:F2}.", lightFull.MeanLuminance));
        Assert.True(
            darkFull.MeanLuminance < 85.0,
            string.Format(CultureInfo.InvariantCulture, "Expected dark Dark Liquid Glass sheet (<85), got {0:F2}.", darkFull.MeanLuminance));
        Assert.True(
            lightFull.MeanLuminance - darkFull.MeanLuminance >= 100.0,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected strong Light vs Dark luminance separation (>=100), got Light={0:F2}, Dark={1:F2}.",
                lightFull.MeanLuminance,
                darkFull.MeanLuminance));

        // Verify every composite sub-region independently is non-blank, uncorrupted, and theme-distinct.
        (string Name, MacRect Rect)[] regions =
        {
            ("HeaderGlassBanner", Series06CompositePanel.HeaderRect),
            ("RichTextCard", Series06CompositePanel.RichTextCardRect),
            ("RichTextContent", Series06CompositePanel.RichTextBounds),
            ("VectorDrawingSurfaceCard", Series06CompositePanel.VectorCardRect),
            ("VectorDrawingSurface", Series06CompositePanel.VectorSurfaceBounds),
            ("SvgAndButtonsCard", Series06CompositePanel.SvgCardRect),
            ("SvgEvenOddIcon", Series06CompositePanel.SvgIconBounds),
            ("SvgIconButton", Series06CompositePanel.BodySvgButtonBounds),
            ("ImageIconButton", Series06CompositePanel.BodyImageButtonBounds),
            ("OpticalGlassGalleryCard", Series06CompositePanel.OpticalGlassCardRect),
            ("OpticalGlassDockBar", Series06CompositePanel.OpticalDockBounds)
        };

        for (int i = 0; i < regions.Length; i++)
        {
            string name = regions[i].Name;
            MacRect rect = regions[i].Rect;

            RegionStats lightStats = AnalyzeRegion(lightBmp, rect, RetinaScale, stridePx: 2);
            RegionStats darkStats = AnalyzeRegion(darkBmp, rect, RetinaScale, stridePx: 2);

            Assert.True(lightStats.SampleCount > 0, $"Sub-region '{name}' had zero samples.");
            Assert.Equal(0, lightStats.CorruptedAlphaPixels);
            Assert.Equal(0, darkStats.CorruptedAlphaPixels);
            Assert.True(
                lightStats.DistinctQuantizedColors >= 3,
                $"Light sub-region '{name}' appears blank/uniform (distinct={lightStats.DistinctQuantizedColors}).");
            Assert.True(
                darkStats.DistinctQuantizedColors >= 3,
                $"Dark sub-region '{name}' appears blank/uniform (distinct={darkStats.DistinctQuantizedColors}).");

            double subDiff = ComputeMeanPixelDelta(lightBmp, darkBmp, rect, RetinaScale, stridePx: 2);
            Assert.True(
                subDiff >= 8.0,
                string.Format(CultureInfo.InvariantCulture, "Sub-region '{0}' did not visibly respond to Light vs Dark glass theme (delta={1:F2}).", name, subDiff));
        }
    }

    // -------------------------------------------------------------------------
    // 2. Multi-Format Export of Exact Same Composite Scene (PNG/JPEG/WebP/SVG/2-Page PDF)
    // -------------------------------------------------------------------------

    [Fact]
    public void Series06CompositeVisualSheet_ExportsIdenticalSceneToPngJpegWebpSvgAndTwoPagePdf()
    {
        Series06CompositePanel lightPanel = CreatePreparedCompositePanel(MacTheme.Light(MacVisualStyle.LiquidGlass));
        Series06CompositePanel darkPanel = CreatePreparedCompositePanel(MacTheme.Dark(MacVisualStyle.LiquidGlass));

        void DrawLight(IMacCanvas canvas, MacSize _) => lightPanel.Render(canvas);
        void DrawDark(IMacCanvas canvas, MacSize _) => darkPanel.Render(canvas);

        // 1. PNG @ 2x Retina
        byte[] pngBytes = SkiaSnapshotExporter.RenderToEncodedBytes(
            SheetLogicalSize,
            RetinaScale,
            MacImageExportFormat.Png,
            100,
            DrawLight);
        AssertHasPngSignature(pngBytes);

        // 2. JPEG @ 2x Retina
        byte[] jpegBytes = SkiaSnapshotExporter.RenderToEncodedBytes(
            SheetLogicalSize,
            RetinaScale,
            MacImageExportFormat.Jpeg,
            90,
            DrawLight);
        Assert.True(jpegBytes.Length > 2048);
        Assert.Equal((byte)0xFF, jpegBytes[0]);
        Assert.Equal((byte)0xD8, jpegBytes[1]);
        Assert.Equal((byte)0xFF, jpegBytes[2]);

        // 3. WebP @ 2x Retina
        byte[] webpBytes = SkiaSnapshotExporter.RenderToEncodedBytes(
            SheetLogicalSize,
            RetinaScale,
            MacImageExportFormat.Webp,
            85,
            DrawLight);
        Assert.True(webpBytes.Length > 1024);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(webpBytes, 0, 4));
        Assert.Equal("WEBP", Encoding.ASCII.GetString(webpBytes, 8, 4));

        // Decode all three raster formats and verify identical 1920x1280 geometry and close visual fidelity.
        using SKBitmap? pngBmp = SKBitmap.Decode(pngBytes);
        using SKBitmap? jpegBmp = SKBitmap.Decode(jpegBytes);
        using SKBitmap? webpBmp = SKBitmap.Decode(webpBytes);
        Assert.NotNull(pngBmp);
        Assert.NotNull(jpegBmp);
        Assert.NotNull(webpBmp);

        Assert.Equal(1920, pngBmp!.Width);
        Assert.Equal(1280, pngBmp.Height);
        Assert.Equal(1920, jpegBmp!.Width);
        Assert.Equal(1280, jpegBmp.Height);
        Assert.Equal(1920, webpBmp!.Width);
        Assert.Equal(1280, webpBmp.Height);

        double pngVsJpegDelta = ComputeMeanPixelDelta(pngBmp, jpegBmp, new MacRect(0f, 0f, SheetLogicalWidth, SheetLogicalHeight), RetinaScale, stridePx: 6);
        double pngVsWebpDelta = ComputeMeanPixelDelta(pngBmp, webpBmp, new MacRect(0f, 0f, SheetLogicalWidth, SheetLogicalHeight), RetinaScale, stridePx: 6);
        Assert.True(
            pngVsJpegDelta < 12.0,
            string.Format(CultureInfo.InvariantCulture, "JPEG export drifted excessively from PNG reference (delta={0:F2}).", pngVsJpegDelta));
        Assert.True(
            pngVsWebpDelta < 12.0,
            string.Format(CultureInfo.InvariantCulture, "WebP export drifted excessively from PNG reference (delta={0:F2}).", pngVsWebpDelta));

        // 4. Vector SVG of the exact same composite scene
        byte[] svgBytes = SkiaSnapshotExporter.RenderToSvgBytes(SheetLogicalSize, DrawLight);
        string svgMarkup = Encoding.UTF8.GetString(svgBytes);
        Assert.True(svgBytes.Length > 2048, $"Expected rich composite SVG output, got {svgBytes.Length} bytes.");
        Assert.Contains("<svg", svgMarkup, StringComparison.Ordinal);
        Assert.Contains("</svg>", svgMarkup, StringComparison.Ordinal);
        Assert.True(
            svgMarkup.IndexOf("<path", StringComparison.Ordinal) >= 0 ||
            svgMarkup.IndexOf("<rect", StringComparison.Ordinal) >= 0,
            "Expected composite SVG document to contain vector geometry primitives.");

        // 5. 2-Page Vector PDF (Page 1: Light Liquid Glass, Page 2: Dark Liquid Glass)
        var metadata = new MacPdfMetadata
        {
            Title = "MacUI.Sharp Series 0.6 Freeze Composite Sheet",
            Author = "MacUI.Sharp",
            Subject = "Light Glass & Dark Glass End-to-End Visual Regression",
            Keywords = "macui,v0.6-rc4,liquid-glass,vector,bidi,svg,pdf",
            Creator = "MacUI.Sharp V0.6-RC4",
            RasterDpi = 144f
        };

        var pages = new[]
        {
            new MacPdfPage(SheetLogicalSize, DrawLight),
            new MacPdfPage(SheetLogicalSize, DrawDark)
        };

        byte[] pdfBytes = SkiaSnapshotExporter.RenderToPdfBytes(pages, metadata);
        Assert.True(pdfBytes.Length > 2048, $"Expected substantial 2-page PDF document, got {pdfBytes.Length} bytes.");

        string pdfAscii = Encoding.ASCII.GetString(pdfBytes);
        Assert.StartsWith("%PDF-", pdfAscii, StringComparison.Ordinal);
        Assert.Contains("%%EOF", pdfAscii, StringComparison.Ordinal);
        Assert.Equal(2, CountPdfPageDictionaries(pdfAscii));
    }

    // -------------------------------------------------------------------------
    // 3. Structural RecordingCanvas Contract Across Every Series 0.6 Feature
    // -------------------------------------------------------------------------

    [Fact]
    public void Series06CompositeVisualSheet_RecordingCanvas_EmitsBalancedFullVectorAndRichTextCommands()
    {
        MacTheme theme = MacTheme.Light(MacVisualStyle.LiquidGlass);
        var panel = new Series06CompositePanel(theme);
        var root = new MacWindowRoot(theme)
        {
            Content = panel,
            EnablePartialRepaint = false
        };
        root.TitleBar.IsVisible = false;

        var recording = new RecordingCanvas();
        root.RenderToCanvas(recording, SheetLogicalSize);

        Assert.Equal(0, recording.SaveDepth);
        Assert.True(recording.ClipPathCount >= 2, $"Expected ClipPath from both MacDrawingSurface and MacSvgIcon, got {recording.ClipPathCount}.");
        Assert.True(recording.StyledPathDrawCount >= 2, $"Expected dashed gradient stroke draws >= 2, got {recording.StyledPathDrawCount}.");
        Assert.True(recording.ConcatMatrixCount >= 1, $"Expected MacMatrix2D ConcatMatrix >= 1, got {recording.ConcatMatrixCount}.");
        Assert.True(recording.BlendLayerCount >= 1, $"Expected MacBlendMode SaveLayer >= 1, got {recording.BlendLayerCount}.");
        Assert.Contains(recording.BlendLayers, l => l.BlendMode == MacBlendMode.Multiply);
        Assert.True(recording.CountCommands(nameof(IMacCanvas.DrawShadow)) >= 8, "Expected 9-slice outer shadow draws across cards and glass tiles.");
        Assert.True(recording.CountCommands(nameof(IMacCanvas.DrawBackdropBlur)) >= 8, "Expected Liquid Glass DrawBackdropBlur across cards and tiles.");
        Assert.True(recording.CountCommands(nameof(IMacCanvas.DrawImage)) >= 2, "Expected DrawImage for MacIconButton.ImageIcon controls.");

        // Confirm MacRichTextBlock emitted bold, italic, underline, strikethrough, Arabic BiDi, Chinese, and ZWJ Emoji spans.
        Assert.Contains(
            recording.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("Series Freeze", StringComparison.Ordinal) >= 0);
        Assert.Contains(
            recording.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("Optical Glass", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("slant=Italic", StringComparison.Ordinal) >= 0);
        Assert.Contains(
            recording.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("Underlined", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("Underline", StringComparison.Ordinal) >= 0);
        Assert.Contains(
            recording.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("Legacy", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("Strikethrough", StringComparison.Ordinal) >= 0);
        Assert.Contains(
            recording.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("中文排版渲染API", StringComparison.Ordinal) >= 0);
        Assert.Contains(
            recording.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("مرحبا", StringComparison.Ordinal) >= 0);
    }

    // -------------------------------------------------------------------------
    // 4. End-to-End Cache Stability Across 20 Consecutive Frames
    // -------------------------------------------------------------------------

    [Fact]
    public void EndToEndCacheStability_20ConsecutiveFrames_GrowsAllCacheHitsAndPlateausMisses()
    {
        SkiaResourceCaches.ClearAll();
        SkiaShadowBitmapCache.Shared.ResetStatistics();
        SkiaResourceCaches.SharedGradientShaderCache.ResetStatistics();
        SkiaTextMeasurer.Shared.ClearCaches();
        SkiaTextMeasurer.Shared.ResetCacheDiagnostics();

        Series06CompositePanel panel = CreatePreparedCompositePanel(MacTheme.Light(MacVisualStyle.LiquidGlass));

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(SheetLogicalWidth, SheetLogicalHeight);

        // Frame 1 (cold cache warm-up)
        RenderPanelFrame(host, panel, dpiScale: 1f);
        byte[] frame1Pixels = host.CopyPixelsBgra();

        long frame1LayoutHits = SkiaTextMeasurer.Shared.LayoutCacheHitCount;
        long frame1LayoutMisses = SkiaTextMeasurer.Shared.LayoutCacheMissCount;
        long frame1NineSliceHits = SkiaShadowBitmapCache.Shared.NineSliceHitCount;
        long frame1NineSliceMisses = SkiaShadowBitmapCache.Shared.NineSliceMissCount;
        long frame1GradHits = SkiaResourceCaches.SharedGradientShaderCache.HitCount;
        long frame1GradMisses = SkiaResourceCaches.SharedGradientShaderCache.MissCount;

        Assert.True(frame1LayoutMisses > 0L, "Expected Frame 1 to populate SkiaTextMeasurer layout cache.");
        Assert.True(frame1NineSliceMisses > 0L, "Expected Frame 1 to populate 9-slice shadow bitmap cache.");
        Assert.True(frame1GradMisses > 0L, "Expected Frame 1 to populate SharedGradientShaderCache.");
        Assert.True(SkiaImageCache.CurrentCacheBytes > 0L, "Expected Frame 1 to cache ImageIcon bitmaps.");
        Assert.True(SkiaImageCache.CurrentCacheBytes <= SkiaImageCache.MaxCacheBytes);

        // Frames 2..20 (steady-state loop with periodic deferred-retirement trimming)
        long prevLayoutHits = frame1LayoutHits;
        long prevNineSliceHits = frame1NineSliceHits;
        long prevGradHits = frame1GradHits;

        for (int frame = 2; frame <= 20; frame++)
        {
            RenderPanelFrame(host, panel, dpiScale: 1f);

            if ((frame % 5) == 0)
            {
                SkiaResourceCaches.TrimExpiredRetirements();
            }

            long currentLayoutHits = SkiaTextMeasurer.Shared.LayoutCacheHitCount;
            long currentNineSliceHits = SkiaShadowBitmapCache.Shared.NineSliceHitCount;
            long currentGradHits = SkiaResourceCaches.SharedGradientShaderCache.HitCount;

            Assert.True(
                currentLayoutHits > prevLayoutHits,
                $"Expected LayoutCacheHitCount to grow on frame {frame} (prev={prevLayoutHits}, current={currentLayoutHits}).");
            Assert.True(
                currentNineSliceHits > prevNineSliceHits,
                $"Expected NineSliceHitCount to grow on frame {frame} (prev={prevNineSliceHits}, current={currentNineSliceHits}).");
            Assert.True(
                currentGradHits > prevGradHits,
                $"Expected SharedGradientShaderCache.HitCount to grow on frame {frame} (prev={prevGradHits}, current={currentGradHits}).");
            Assert.True(
                SkiaImageCache.CurrentCacheBytes <= SkiaImageCache.MaxCacheBytes,
                $"Image cache exceeded byte budget on frame {frame}: {SkiaImageCache.CurrentCacheBytes} > {SkiaImageCache.MaxCacheBytes}.");

            prevLayoutHits = currentLayoutHits;
            prevNineSliceHits = currentNineSliceHits;
            prevGradHits = currentGradHits;
        }

        // Miss counts MUST strictly plateau after Frame 1 across all 19 steady-state frames.
        Assert.Equal(frame1LayoutMisses, SkiaTextMeasurer.Shared.LayoutCacheMissCount);
        Assert.Equal(frame1NineSliceMisses, SkiaShadowBitmapCache.Shared.NineSliceMissCount);
        Assert.Equal(frame1GradMisses, SkiaResourceCaches.SharedGradientShaderCache.MissCount);

        // Verify substantial cumulative cache hit growth over 20 frames.
        Assert.True(
            SkiaTextMeasurer.Shared.LayoutCacheHitCount >= frame1LayoutHits + (19L * 4L),
            $"Expected >= 76 incremental layout cache hits across 19 frames, got {SkiaTextMeasurer.Shared.LayoutCacheHitCount - frame1LayoutHits}.");
        Assert.True(
            SkiaShadowBitmapCache.Shared.NineSliceHitCount >= frame1NineSliceHits + (19L * 5L),
            $"Expected >= 95 incremental 9-slice shadow hits across 19 frames, got {SkiaShadowBitmapCache.Shared.NineSliceHitCount - frame1NineSliceHits}.");
        Assert.True(
            SkiaResourceCaches.SharedGradientShaderCache.HitCount >= frame1GradHits + (19L * 3L),
            $"Expected >= 57 incremental gradient shader hits across 19 frames, got {SkiaResourceCaches.SharedGradientShaderCache.HitCount - frame1GradHits}.");

        // Final frame pixels must remain byte-for-byte identical to Frame 1 despite TrimExpiredRetirements().
        byte[] frame20Pixels = host.CopyPixelsBgra();
        Assert.Equal(frame1Pixels, frame20Pixels);
    }

    // -------------------------------------------------------------------------
    // 5. DPI Transition End-to-End Visual Recovery (1.0x -> NotifyDpiScaleChanged -> 2.0x)
    // -------------------------------------------------------------------------

    [Fact]
    public void DpiTransition_MidSession1xTo2x_InvalidatesCachesAndRecoversCrispIdenticalRetinaVisuals()
    {
        Series06CompositePanel panel = CreatePreparedCompositePanel(MacTheme.Dark(MacVisualStyle.LiquidGlass));

        // 1. Render cleanly at 1.0x and confirm all DPI-sensitive caches are warm.
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(SheetLogicalWidth, SheetLogicalHeight);
        RenderPanelFrame(host, panel, dpiScale: 1f);
        RenderPanelFrame(host, panel, dpiScale: 1f);

        Assert.True(SkiaShadowBitmapCache.Shared.NineSliceEntryCount > 0);
        Assert.True(SkiaFontCache.Shared.EntryCount > 0);
        Assert.True(SkiaResourceCaches.SharedGradientShaderCache.Count > 0);
        Assert.True(SkiaTextMeasurer.Shared.LayoutCacheCount > 0);

        // 2. Trigger mid-session DPI transition 1.0x -> 2.0x and verify full cache invalidation.
        long beforeInvalidationCount = SkiaResourceCaches.DpiInvalidationCount;
        MacConfig.NotifyDpiScaleChanged(1f, 2f);

        Assert.Equal(beforeInvalidationCount + 1L, SkiaResourceCaches.DpiInvalidationCount);
        Assert.Equal(0, SkiaShadowBitmapCache.Shared.NineSliceEntryCount);
        Assert.Equal(0, SkiaShadowBitmapCache.Shared.EntryCount);
        Assert.Equal(0, SkiaFontCache.Shared.EntryCount);
        Assert.Equal(0, SkiaResourceCaches.SharedGradientShaderCache.Count);
        Assert.Equal(0, SkiaTextMeasurer.Shared.LayoutCacheCount);
        Assert.Equal(0, SkiaTextMeasurer.Shared.MeasureCacheCount);

        // 3. Resize the existing host + pooled BorrowCanvas to 2.0x Retina (1920x1280) and render 3 frames.
        int retinaPxW = (int)(SheetLogicalWidth * RetinaScale);
        int retinaPxH = (int)(SheetLogicalHeight * RetinaScale);
        host.Resize(retinaPxW, retinaPxH);

        SkiaShadowBitmapCache.Shared.ResetStatistics();
        SkiaResourceCaches.SharedGradientShaderCache.ResetStatistics();
        SkiaTextMeasurer.Shared.ResetCacheDiagnostics();

        RenderPanelFrame(host, panel, dpiScale: RetinaScale);
        long afterRetinaFrame1Misses = SkiaTextMeasurer.Shared.LayoutCacheMissCount;
        long afterRetinaFrame1Hits = SkiaTextMeasurer.Shared.LayoutCacheHitCount;

        RenderPanelFrame(host, panel, dpiScale: RetinaScale);
        SkiaResourceCaches.TrimExpiredRetirements();
        RenderPanelFrame(host, panel, dpiScale: RetinaScale);

        Assert.Equal(afterRetinaFrame1Misses, SkiaTextMeasurer.Shared.LayoutCacheMissCount);
        Assert.True(SkiaTextMeasurer.Shared.LayoutCacheHitCount > afterRetinaFrame1Hits);
        Assert.True(SkiaShadowBitmapCache.Shared.NineSliceEntryCount > 0);
        Assert.True(SkiaShadowBitmapCache.Shared.NineSliceHitCount > 0L);
        Assert.True(SkiaResourceCaches.SharedGradientShaderCache.HitCount > 0L);

        byte[] recoveredRetinaPixels = host.CopyPixelsBgra();
        Assert.Equal(retinaPxW * retinaPxH * 4, recoveredRetinaPixels.Length);

        // 4. Compare against a fresh clean 2.0x render to prove identical crisp visual recovery.
        SkiaResourceCaches.ClearAll();
        SkiaTextMeasurer.Shared.ClearCaches();

        using SkiaSurfaceHost freshHost = SkiaSurfaceHost.CreateSoftware(retinaPxW, retinaPxH);
        Series06CompositePanel freshPanel = CreatePreparedCompositePanel(MacTheme.Dark(MacVisualStyle.LiquidGlass));
        RenderPanelFrame(freshHost, freshPanel, dpiScale: RetinaScale);
        byte[] referenceRetinaPixels = freshHost.CopyPixelsBgra();

        Assert.Equal(referenceRetinaPixels, recoveredRetinaPixels);
    }

    // -------------------------------------------------------------------------
    // 6. Repeated Multi-Monitor DPI Oscillation (1.0x -> 2.0x -> 1.5x -> 1.25x -> 1.0x -> 2.0x)
    // -------------------------------------------------------------------------

    [Fact]
    public void DpiTransition_RepeatedMultiMonitorOscillation_RemainsLeakFreeAndDeterministicallyRecovers()
    {
        Series06CompositePanel panel = CreatePreparedCompositePanel(MacTheme.Light(MacVisualStyle.LiquidGlass));

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(SheetLogicalWidth, SheetLogicalHeight);
        RenderPanelFrame(host, panel, dpiScale: 1f);
        byte[] initial1xPixels = host.CopyPixelsBgra();

        float[] transitions = { 2.0f, 1.5f, 1.25f, 1.0f, 2.0f };
        byte[]? first2xPixels = null;
        byte[]? second2xPixels = null;
        byte[]? recovered1xPixels = null;

        for (int i = 0; i < transitions.Length; i++)
        {
            float targetScale = transitions[i];
            int pxW = (int)Math.Ceiling(SheetLogicalWidth * targetScale);
            int pxH = (int)Math.Ceiling(SheetLogicalHeight * targetScale);

            long beforeDpiCount = SkiaResourceCaches.DpiInvalidationCount;
            host.NotifyDpiScaleChanged(targetScale);
            Assert.Equal(targetScale, host.CurrentDpiScale);
            Assert.True(SkiaResourceCaches.DpiInvalidationCount > beforeDpiCount);

            host.Resize(pxW, pxH);
            RenderPanelFrame(host, panel, dpiScale: targetScale);
            SkiaResourceCaches.TrimExpiredRetirements();

            Assert.True(SkiaImageCache.CurrentCacheBytes <= SkiaImageCache.MaxCacheBytes);

            byte[] framePixels = host.CopyPixelsBgra();
            Assert.Equal(pxW * pxH * 4, framePixels.Length);
            AssertBgraNonBlankAndOpaque(framePixels, pxW, pxH, string.Format(CultureInfo.InvariantCulture, "dpi-{0:F2}x", targetScale));

            if (i == 0)
            {
                first2xPixels = framePixels;
            }
            else if (i == 3)
            {
                recovered1xPixels = framePixels;
            }
            else if (i == 4)
            {
                second2xPixels = framePixels;
            }
        }

        Assert.NotNull(recovered1xPixels);
        Assert.NotNull(first2xPixels);
        Assert.NotNull(second2xPixels);
        Assert.Equal(initial1xPixels, recovered1xPixels);
        Assert.Equal(first2xPixels, second2xPixels);
    }

    // -------------------------------------------------------------------------
    // 7. Headless-Linux-Safe CJK / Arabic BiDi / ZWJ Emoji Guard
    // -------------------------------------------------------------------------

    [Fact]
    public void HeadlessLinuxSafe_CjkArabicBiDiAndZwjEmoji_LayoutShapingAndRenderingContractsNeverFailOnTofuFallback()
    {
        IMacTextMeasurer measurer = SkiaTextMeasurer.Shared;
        var baseStyle = new MacTextStyle("SF Pro Text", 15f, MacFontWeight.Regular, LineHeight: 22f, WordWrap: true);

        // 1. Pure OS-independent Unicode BiDi (UAX #9) and ZWJ Grapheme invariants.
        const string pureArabic = "مرحبا بالعالم 2026";
        const string mixedBiDi = "Hello مرحبا 123";
        const string chinese = "液态玻璃渲染API 2026";
        const string japanese = "こんにちは世界";
        const string korean = "안녕하세요";
        string zwjLine = "Emoji " + CompositeZwjFamily + " " + CompositeZwjFacepalm + " " + CompositeFlagCn;

        Assert.Equal(MacFlowDirection.RightToLeft, MacUnicodeBiDi.DetectParagraphDirection(pureArabic));
        Assert.Equal(MacFlowDirection.LeftToRight, MacUnicodeBiDi.DetectParagraphDirection(mixedBiDi));
        Assert.True(MacUnicodeBiDi.ContainsRtlCharacters(pureArabic));
        Assert.True(MacUnicodeBiDi.ContainsRtlCharacters(mixedBiDi));
        Assert.False(MacUnicodeBiDi.ContainsRtlCharacters(chinese));

        IReadOnlyList<MacBiDiRun> mixedRuns = MacUnicodeBiDi.ResolveVisualRuns(mixedBiDi);
        Assert.Equal(3, mixedRuns.Count);
        Assert.Equal("Hello ", mixedBiDi.Substring(mixedRuns[0].StartIndex, mixedRuns[0].Length));
        Assert.Equal("123", mixedBiDi.Substring(mixedRuns[1].StartIndex, mixedRuns[1].Length));
        Assert.Equal("مرحبا ", mixedBiDi.Substring(mixedRuns[2].StartIndex, mixedRuns[2].Length));
        Assert.True(mixedRuns[2].IsRightToLeft);

        Assert.Equal(CompositeZwjFamily.Length, MacGraphemeCluster.GetNextClusterEnd(CompositeZwjFamily, 0));
        Assert.Equal(0, MacGraphemeCluster.GetPreviousClusterStart(CompositeZwjFamily, CompositeZwjFamily.Length));
        Assert.Equal(CompositeZwjFacepalm.Length, MacGraphemeCluster.GetNextClusterEnd(CompositeZwjFacepalm, 0));
        Assert.Equal(CompositeFlagCn.Length, MacGraphemeCluster.GetNextClusterEnd(CompositeFlagCn, 0));

        // 2. Headless-Linux-safe measurement & HarfBuzz shaping contracts:
        //    never requires specific OS CJK/Arabic/Emoji fonts; must return finite positive metrics even if tofu fallback occurs.
        (string Label, string Sample, bool ExpectRtl, bool ExpectComplexEmoji)[] samples =
        {
            ("Chinese", chinese, false, false),
            ("Japanese", japanese, false, false),
            ("Korean", korean, false, false),
            ("Arabic", pureArabic, true, false),
            ("MixedBiDi", mixedBiDi, true, false),
            ("ZwjEmoji", zwjLine, false, true)
        };

        for (int i = 0; i < samples.Length; i++)
        {
            string label = samples[i].Label;
            string sample = samples[i].Sample;

            MacSize measured = measurer.Measure(sample, baseStyle, 360f);
            Assert.True(
                !float.IsNaN(measured.Width) && !float.IsInfinity(measured.Width) && measured.Width > 0f,
                $"Expected finite positive measured width for {label}, got {measured.Width}.");
            Assert.True(
                !float.IsNaN(measured.Height) && !float.IsInfinity(measured.Height) && measured.Height > 0f,
                $"Expected finite positive measured height for {label}, got {measured.Height}.");

            float singleWidth = measurer.MeasureSingleLineWidth(sample, baseStyle);
            Assert.True(
                !float.IsNaN(singleWidth) && !float.IsInfinity(singleWidth) && singleWidth > 0f,
                $"Expected finite positive single-line width for {label}, got {singleWidth}.");

            // Caret hit-testing at left/mid/right must stay within valid [0..Length] string bounds.
            int hitLeft = measurer.HitTestCaretIndex(sample, 0f, baseStyle);
            int hitMid = measurer.HitTestCaretIndex(sample, singleWidth * 0.5f, baseStyle);
            int hitRight = measurer.HitTestCaretIndex(sample, singleWidth + 20f, baseStyle);
            Assert.InRange(hitLeft, 0, sample.Length);
            Assert.InRange(hitMid, 0, sample.Length);
            Assert.InRange(hitRight, 0, sample.Length);

            MacTextShapingResult shaped = SkiaHarfBuzzTextShaper.Shared.Shape(sample, baseStyle);
            Assert.True(
                !float.IsNaN(shaped.AdvanceWidth) && !float.IsInfinity(shaped.AdvanceWidth) && shaped.AdvanceWidth > 0f,
                $"Expected finite positive shaped advance width for {label}, got {shaped.AdvanceWidth}.");
            Assert.True(shaped.GlyphCount > 0, $"Expected positive glyph count (including tofu fallback) for {label}.");
            Assert.Equal(samples[i].ExpectRtl, shaped.ContainsRtl);
            Assert.Equal(samples[i].ExpectComplexEmoji, shaped.HasComplexEmoji);
        }

        // 3. Render all multilingual lines inside a real MacRichTextBlock onto an offscreen Skia surface.
        var formatted = new MacFormattedText()
            .AppendBold("Series 0.6 I18N: ")
            .Append(chinese)
            .Append(" | ")
            .AppendItalic(japanese)
            .Append(" | ")
            .AppendUnderline(korean)
            .Append("\n")
            .Append(mixedBiDi)
            .Append(" | ")
            .AppendStrikethrough(pureArabic)
            .Append("\n")
            .Append(zwjLine);

        var richText = new MacRichTextBlock(formatted)
        {
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass),
            Width = 460f,
            Padding = new MacThickness(12f),
            WordWrap = true
        };
        richText.Measure(new MacSize(460f, 220f));
        richText.Arrange(new MacRect(10f, 10f, 460f, 200f));

        byte[] png = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(480f, 220f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                richText.Render(canvas);
            });

        using SKBitmap? bmp = SKBitmap.Decode(png);
        Assert.NotNull(bmp);
        int inkPixels = CountPixelsMatching(bmp!, 10, 10, 460, 200, px => px.Red < 235 || px.Green < 235 || px.Blue < 235);
        Assert.True(inkPixels > 300, $"Expected visible multilingual/fallback glyph ink pixels, found {inkPixels}.");
    }

    // -------------------------------------------------------------------------
    // 8. Optical Liquid Glass Refraction Toggle Inside Composite Scene
    // -------------------------------------------------------------------------

    [Fact]
    public void OpticalLiquidGlass_CompositeCardAndRefractionToggle_PreservesLegibleInteriorAndDistinctRim()
    {
        bool prevEnabled = MacConfig.LiquidGlassRefractionEnabled;
        float prevStrength = MacConfig.LiquidGlassRefractionStrength;

        try
        {
            Series06CompositePanel darkPanel = CreatePreparedCompositePanel(MacTheme.Dark(MacVisualStyle.LiquidGlass));

            MacConfig.LiquidGlassRefractionEnabled = true;
            MacConfig.LiquidGlassRefractionStrength = 0.85f;
            byte[] enabledPng = SkiaSnapshotExporter.RenderToPngBytes(
                SheetLogicalSize,
                1f,
                (canvas, _) => darkPanel.Render(canvas));

            MacConfig.LiquidGlassRefractionEnabled = false;
            byte[] disabledPng = SkiaSnapshotExporter.RenderToPngBytes(
                SheetLogicalSize,
                1f,
                (canvas, _) => darkPanel.Render(canvas));

            using SKBitmap? enabledBmp = SKBitmap.Decode(enabledPng);
            using SKBitmap? disabledBmp = SKBitmap.Decode(disabledPng);
            Assert.NotNull(enabledBmp);
            Assert.NotNull(disabledBmp);

            // Deep interior sample of the optical dock glass bar stays identical so text/icons remain sharp.
            SKColor interiorOn = enabledBmp!.GetPixel(835, 553);
            SKColor interiorOff = disabledBmp!.GetPixel(835, 553);
            Assert.Equal(interiorOff, interiorOn);

            if (SkiaLiquidGlassShader.IsAvailable)
            {
                int rimDiffPixels = 0;
                long enabledTopLum = 0;
                long disabledTopLum = 0;

                // Inspect inner top bevel strip of OpticalGlassCardRect (492, 382, 444, 234): x = 524..904, y = 383..387.
                for (int y = 383; y <= 387; y++)
                {
                    for (int x = 524; x <= 904; x++)
                    {
                        SKColor onPx = enabledBmp.GetPixel(x, y);
                        SKColor offPx = disabledBmp.GetPixel(x, y);
                        int delta = Math.Abs(onPx.Red - offPx.Red) +
                                    Math.Abs(onPx.Green - offPx.Green) +
                                    Math.Abs(onPx.Blue - offPx.Blue);
                        if (delta >= 5)
                        {
                            rimDiffPixels++;
                        }

                        enabledTopLum += onPx.Red + onPx.Green + onPx.Blue;
                        disabledTopLum += offPx.Red + offPx.Green + offPx.Blue;
                    }
                }

                Assert.True(
                    rimDiffPixels >= 120,
                    $"Expected distinct optical Liquid Glass refraction rim pixels in composite card, got {rimDiffPixels}.");
                Assert.True(
                    enabledTopLum > disabledTopLum,
                    $"Expected optical refraction rim to brighten top Dark Glass bevel (enabled={enabledTopLum}, disabled={disabledTopLum}).");
            }
        }
        finally
        {
            MacConfig.LiquidGlassRefractionEnabled = prevEnabled;
            MacConfig.LiquidGlassRefractionStrength = prevStrength;
        }
    }

    // -------------------------------------------------------------------------
    // 9. MacSvgIcon (EvenOdd + <clipPath>) & MacIconButton (SvgIcon + ImageIcon) Pixel Audit
    // -------------------------------------------------------------------------

    [Fact]
    public void SvgIconEvenOddClipPathAndIconButtons_PixelIntegrityAt1xAnd2xRetina()
    {
        var svgIcon = new MacSvgIcon
        {
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass),
            SvgMarkup = CompositeSvgEvenOddClipMarkup,
            IconSize = 100f,
            Stretch = MacImageStretch.Uniform
        };
        svgIcon.Measure(new MacSize(100f, 100f));
        svgIcon.Arrange(new MacRect(0f, 0f, 100f, 100f));

        float[] scales = { 1f, 2f };
        for (int s = 0; s < scales.Length; s++)
        {
            float scale = scales[s];
            byte[] png = SkiaSnapshotExporter.RenderToPngBytes(
                new MacSize(100f, 100f),
                scale,
                (canvas, _) =>
                {
                    canvas.Clear(MacColor.Transparent);
                    svgIcon.Render(canvas);
                });

            using SKBitmap? bmp = SKBitmap.Decode(png);
            Assert.NotNull(bmp);

            int sx = (int)scale;
            // Outside donut and clip circle -> transparent.
            Assert.Equal(0, bmp!.GetPixel(2 * sx, 2 * sx).Alpha);
            // Stroke starts at x=4, y=50, but <clipPath> circle (cx=50, r=42 -> x in [8..92]) clips (6, 50).
            Assert.Equal(0, bmp.GetPixel(6 * sx, 50 * sx).Alpha);
            // Inside EvenOdd ring at (20, 30) -> opaque blue fill.
            SKColor ringPx = bmp.GetPixel(20 * sx, 30 * sx);
            Assert.Equal(255, ringPx.Alpha);
            Assert.True(ringPx.Blue > 200 && ringPx.Red < 40, $"Expected blue EvenOdd ring at {scale}x, got {ringPx}.");
            // Inside EvenOdd hole above y=50 stroke at (50, 38) -> cleanly punched transparent!
            Assert.Equal(0, bmp.GetPixel(50 * sx, 38 * sx).Alpha);

            // Clipped dashed gradient stroke along y=50 must contain both painted dash pixels and transparent gaps.
            int dashPainted = 0;
            int dashGaps = 0;
            for (int x = 14 * sx; x <= 86 * sx; x++)
            {
                SKColor px = bmp.GetPixel(x, 50 * sx);
                // Inside donut hole x in [35..65] only the dashed stroke paints; gaps remain transparent.
                if (x >= 36 * sx && x <= 64 * sx)
                {
                    if (px.Alpha > 200)
                    {
                        dashPainted++;
                    }
                    else if (px.Alpha == 0)
                    {
                        dashGaps++;
                    }
                }
            }

            Assert.True(dashPainted > 6 * sx, $"Expected dashed stroke pixels inside hole at {scale}x, found {dashPainted}.");
            Assert.True(dashGaps > 3 * sx, $"Expected dashed stroke gaps inside hole at {scale}x, found {dashGaps}.");
        }

        // Verify MacIconButton with SvgIcon and ImageIcon both render distinct non-blank cores at 2x Retina.
        MacSvgDocument badgeDoc = MacSvgDocument.Parse(ToolbarSvgBadgeMarkup);
        MacImageSource rasterBadge = MacImageSource.CreateGradientBitmap(
            32,
            32,
            MacColor.FromHex("#34C759"),
            MacColor.FromHex("#FF9500"),
            "v06rc4-btn-raster");

        var svgBtn = new MacIconButton(MacIconGlyph.None, MacUI.Sharp.Theme.ControlSize.Large, showBackground: true)
        {
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass),
            SvgIcon = badgeDoc
        };
        svgBtn.Measure(new MacSize(48f, 48f));
        svgBtn.Arrange(new MacRect(4f, 4f, 40f, 40f));

        var imgBtn = new MacIconButton(MacIconGlyph.None, MacUI.Sharp.Theme.ControlSize.Large, showBackground: true)
        {
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass),
            ImageIcon = rasterBadge
        };
        imgBtn.Measure(new MacSize(48f, 48f));
        imgBtn.Arrange(new MacRect(52f, 4f, 40f, 40f));

        byte[] buttonsPng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(96f, 48f),
            RetinaScale,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.FromRgb(242, 244, 248));
                svgBtn.Render(canvas);
                imgBtn.Render(canvas);
            });

        using SKBitmap? btnBmp = SKBitmap.Decode(buttonsPng);
        Assert.NotNull(btnBmp);
        RegionStats svgBtnStats = AnalyzeRegion(btnBmp!, new MacRect(10f, 10f, 28f, 28f), RetinaScale, stridePx: 1);
        RegionStats imgBtnStats = AnalyzeRegion(btnBmp!, new MacRect(58f, 10f, 28f, 28f), RetinaScale, stridePx: 1);
        Assert.True(svgBtnStats.DistinctQuantizedColors >= 4, $"Expected crisp SvgIcon button pixels, got {svgBtnStats.DistinctQuantizedColors} colors.");
        Assert.True(imgBtnStats.DistinctQuantizedColors >= 4, $"Expected crisp ImageIcon button pixels, got {imgBtnStats.DistinctQuantizedColors} colors.");
    }

    // -------------------------------------------------------------------------
    // 10. MacDrawingSurface: ClipPath, Dashed Gradient MacStrokeStyle, MacMatrix2D & Animation
    // -------------------------------------------------------------------------

    [Fact]
    public void DrawingSurface_VectorClipPathDashedGradientStrokeAndMatrix2D_PixelAndAnimationIntegrity()
    {
        var clipDiamond = new MacVectorPath()
            .MoveTo(100f, 12f)
            .LineTo(188f, 60f)
            .LineTo(100f, 108f)
            .LineTo(12f, 60f)
            .Close();

        var strokeGrad = MacLinearGradientBrush.Horizontal(
            MacColor.FromRgb(255, 45, 85),
            MacColor.FromRgb(10, 132, 255));

        var surface = new MacDrawingSurface
        {
            Width = 200f,
            Height = 120f,
            ClipToBounds = true,
            CornerRadius = new MacCornerRadius(18f),
            Background = new MacSolidBrush(MacColor.FromRgb(22, 26, 36)),
            OnAnimatedDraw = (canvas, bounds, elapsed) =>
            {
                var vector = Assert.IsAssignableFrom<IMacVectorCanvas>(canvas);
                float phase = (float)(elapsed * 20.0);

                var strokeStyle = new MacStrokeStyle(
                    Width: 7f,
                    Cap: MacStrokeCap.Butt,
                    Join: MacStrokeJoin.Round,
                    MiterLimit: 4f,
                    DashPattern: new[] { 12f, 6f },
                    DashPhase: phase,
                    Brush: strokeGrad);

                var linePath = new MacVectorPath()
                    .MoveTo(0f, 0f)
                    .LineTo(148f, 0f);

                canvas.Save();
                try
                {
                    vector.ClipPath(clipDiamond);
                    canvas.DrawRect(bounds, new MacSolidBrush(MacColor.FromRgb(30, 42, 68)));

                    canvas.Save();
                    try
                    {
                        MacMatrix2D xform = MacMatrix2D.Multiply(
                            MacMatrix2D.CreateTranslation(26f, 60f),
                            MacMatrix2D.CreateSkewX(14f));
                        vector.ConcatMatrix(xform);
                        vector.DrawPath(linePath, fill: null, strokeStyle: strokeStyle);
                    }
                    finally
                    {
                        canvas.Restore();
                    }

                    vector.SaveLayer(0.85f, MacBlendMode.Multiply, bounds);
                    try
                    {
                        canvas.DrawEllipse(new MacRect(82f, 42f, 36f, 36f), new MacSolidBrush(MacColor.FromRgb(255, 214, 10)));
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }
                finally
                {
                    canvas.Restore();
                }
            }
        };

        surface.Measure(new MacSize(200f, 120f));
        surface.Arrange(new MacRect(0f, 0f, 200f, 120f));

        // Verify balanced RecordingCanvas state first.
        var rec = new RecordingCanvas();
        surface.Render(rec);
        Assert.Equal(0, rec.SaveDepth);
        Assert.Equal(1, rec.ClipPathCount);
        Assert.Equal(1, rec.StyledPathDrawCount);
        Assert.Equal(1, rec.ConcatMatrixCount);
        Assert.Equal(1, rec.BlendLayerCount);

        // Render frame at t=0 and t=0.45s and verify pixels.
        byte[] frame0Png = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(200f, 120f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.Transparent);
                surface.Render(canvas);
            });

        surface.StepAnimation(0.45);
        byte[] frame1Png = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(200f, 120f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.Transparent);
                surface.Render(canvas);
            });

        using SKBitmap? bmp0 = SKBitmap.Decode(frame0Png);
        using SKBitmap? bmp1 = SKBitmap.Decode(frame1Png);
        Assert.NotNull(bmp0);
        Assert.NotNull(bmp1);

        // Outside CornerRadius at (1, 1) stays completely transparent.
        Assert.Equal(0, bmp0!.GetPixel(1, 1).Alpha);
        // Inside CornerRadius but outside ClipPath diamond at (20, 20) keeps dark surface background (22, 26, 36).
        SKColor outsideClip = bmp0.GetPixel(20, 20);
        Assert.Equal(255, outsideClip.Alpha);
        Assert.InRange(outsideClip.Red, (byte)18, (byte)28);
        Assert.InRange(outsideClip.Blue, (byte)30, (byte)42);

        // Inside ClipPath diamond at (100, 24) shows the clipped indigo fill (30, 42, 68).
        SKColor insideClip = bmp0.GetPixel(100, 24);
        Assert.Equal(255, insideClip.Alpha);
        Assert.True(insideClip.Blue > outsideClip.Blue + 15);

        // Stepping DashPhase via StepAnimation visibly changes pixels along the dashed stroke centerline (y=60).
        int animatedDiffPixels = 0;
        for (int x = 32; x <= 168; x++)
        {
            SKColor p0 = bmp0.GetPixel(x, 60);
            SKColor p1 = bmp1!.GetPixel(x, 60);
            if (Math.Abs(p0.Red - p1.Red) + Math.Abs(p0.Green - p1.Green) + Math.Abs(p0.Blue - p1.Blue) > 15)
            {
                animatedDiffPixels++;
            }
        }

        Assert.True(animatedDiffPixels >= 20, $"Expected animated dash-phase shift along stroke centerline, got {animatedDiffPixels} differing pixels.");
    }

    // -------------------------------------------------------------------------
    // 11. Interactive Controls & Performance Modes End-to-End Regression
    // -------------------------------------------------------------------------

    [Fact]
    public void MultiControlInteractiveAndPerformanceModes_SelectionCopyClicksAndAllProfilesSucceed()
    {
        MacPerformanceMode prevMode = MacConfig.PerformanceMode;

        try
        {
            MacTheme theme = MacTheme.Light(MacVisualStyle.LiquidGlass);
            var panel = new Series06CompositePanel(theme);
            var clipboard = new InMemoryClipboard();
            var root = new MacWindowRoot(theme)
            {
                Clipboard = clipboard,
                Content = panel,
                EnablePartialRepaint = false
            };
            root.TitleBar.IsVisible = false;

            int svgClicks = 0;
            int imageClicks = 0;
            panel.HeaderSvgButton.Clicked += () => svgClicks++;
            panel.HeaderImageButton.Clicked += () => imageClicks++;

            panel.HeaderSvgButton.Click();
            panel.HeaderImageButton.Click();
            Assert.Equal(1, svgClicks);
            Assert.Equal(1, imageClicks);

            // Verify MacRichTextBlock SelectAll + Copy preserves full multilingual PlainText.
            panel.RichTextBlock.SelectAll();
            Assert.True(panel.RichTextBlock.HasSelection);
            panel.RichTextBlock.Copy();

            string copied = clipboard.GetText() ?? string.Empty;
            Assert.Equal(panel.RichTextBlock.FormattedText.PlainText, copied);
            Assert.Contains("Series Freeze", copied, StringComparison.Ordinal);
            Assert.Contains("中文排版渲染API", copied, StringComparison.Ordinal);
            Assert.Contains("مرحبا", copied, StringComparison.Ordinal);
            Assert.Contains(CompositeZwjFamily, copied, StringComparison.Ordinal);
            panel.RichTextBlock.ClearSelection();

            // Render the full MacWindowRoot composite tree across HighQuality, Balanced, and PowerSaver profiles.
            MacPerformanceMode[] modes =
            {
                MacPerformanceMode.HighQuality,
                MacPerformanceMode.Balanced,
                MacPerformanceMode.PowerSaver
            };

            using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(SheetLogicalWidth, SheetLogicalHeight);

            for (int i = 0; i < modes.Length; i++)
            {
                MacPerformanceMode mode = modes[i];
                MacConfig.PerformanceMode = mode;
                host.ApplyPerformanceMode(mode);

                SkiaMacCanvas canvas = host.BorrowCanvas();
                canvas.Save();
                try
                {
                    root.InvalidateVisual();
                    root.RenderToCanvas(canvas, SheetLogicalSize);
                }
                finally
                {
                    canvas.Restore();
                }

                host.Flush();

                byte[] pixels = host.CopyPixelsBgra();
                // MacWindowRoot clips to rounded Squircle corners (Alpha=0 at outer corners) while interior is 100% opaque.
                Assert.Equal((byte)0, pixels[3]);
                AssertBgraNonBlankAndOpaque(pixels, SheetLogicalWidth, SheetLogicalHeight, $"perf-{mode}", insetPx: 36);
            }
        }
        finally
        {
            MacConfig.PerformanceMode = prevMode;
        }
    }

    // -------------------------------------------------------------------------
    // 12. Cross-Feature Cache Governance Under Tight Image Byte Budget & Retirement Trimming
    // -------------------------------------------------------------------------

    [Fact]
    public void CrossFeatureCacheGovernance_ImageByteBudgetAndDeferredRetirementUnderLoad_StaysBoundedAndSafe()
    {
        long originalMaxImageBytes = SkiaImageCache.MaxCacheBytes;

        try
        {
            SkiaResourceCaches.ClearAll();
            const long tightBudgetBytes = 256L * 1024L; // 256 KiB -> fits at most four 128x128 BGRA images (64 KiB each)
            SkiaImageCache.MaxCacheBytes = tightBudgetBytes;
            Assert.Equal(tightBudgetBytes, SkiaImageCache.MaxCacheBytes);

            Series06CompositePanel panel = CreatePreparedCompositePanel(MacTheme.Dark(MacVisualStyle.LiquidGlass));
            using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(SheetLogicalWidth, SheetLogicalHeight);

            // Swap 8 distinct 128x128 raster icons (512 KiB aggregate > 256 KiB budget) through the live composite scene.
            for (int i = 0; i < 8; i++)
            {
                panel.HeaderImageButton.ImageIcon = MacImageSource.CreateGradientBitmap(
                    128,
                    128,
                    MacColor.FromRgb((byte)(30 + (i * 25)), 120, 240),
                    MacColor.FromRgb(240, (byte)(40 + (i * 20)), 90),
                    $"v06rc4-budget-icon-{i}");

                RenderPanelFrame(host, panel, dpiScale: 1f);

                Assert.True(SkiaImageCache.CurrentCacheBytes > 0L);
                Assert.True(
                    SkiaImageCache.CurrentCacheBytes <= tightBudgetBytes,
                    $"Iteration {i}: SkiaImageCache.CurrentCacheBytes ({SkiaImageCache.CurrentCacheBytes}) exceeded budget ({tightBudgetBytes}).");

                SkiaResourceCaches.TrimExpiredRetirements();
            }

            // Explicit full retirement drain must not invalidate live entries or cause disposed-object exceptions on next frame.
            SkiaResourceCaches.TrimAll();
            Assert.Equal(0, SkiaImageCache.Shared.DeferredRetirementCount);

            RenderPanelFrame(host, panel, dpiScale: 1f);
            RenderPanelFrame(host, panel, dpiScale: 1f);

            byte[] finalPixels = host.CopyPixelsBgra();
            AssertBgraNonBlankAndOpaque(finalPixels, SheetLogicalWidth, SheetLogicalHeight, "post-trim-composite");
            Assert.True(SkiaImageCache.CurrentCacheBytes <= tightBudgetBytes);
        }
        finally
        {
            SkiaImageCache.Shared.Clear();
            SkiaImageCache.MaxCacheBytes = originalMaxImageBytes;
        }
    }

    // -------------------------------------------------------------------------
    // Shared Series 0.6 Composite Visual Sheet Control Tree (960x640 Logical DIP)
    // -------------------------------------------------------------------------

    private static Series06CompositePanel CreatePreparedCompositePanel(MacTheme theme)
    {
        var panel = new Series06CompositePanel(theme);
        panel.Measure(SheetLogicalSize);
        panel.Arrange(new MacRect(0f, 0f, SheetLogicalWidth, SheetLogicalHeight));
        return panel;
    }

    private static void RenderPanelFrame(SkiaSurfaceHost host, Series06CompositePanel panel, float dpiScale)
    {
        SkiaMacCanvas canvas = host.BorrowCanvas();
        canvas.Save();
        try
        {
            if (Math.Abs(dpiScale - 1f) > 0.0001f)
            {
                canvas.Scale(dpiScale, dpiScale);
            }

            panel.Render(canvas);
        }
        finally
        {
            canvas.Restore();
        }

        host.Flush();
    }

    private sealed class Series06CompositePanel : MacElement
    {
        public static readonly MacRect HeaderRect = new(24f, 20f, 912f, 76f);
        public static readonly MacRect HeaderSvgButtonBounds = new(824f, 38f, 40f, 40f);
        public static readonly MacRect HeaderImageButtonBounds = new(876f, 38f, 40f, 40f);

        public static readonly MacRect RichTextCardRect = new(24f, 114f, 444f, 248f);
        public static readonly MacRect RichTextBounds = new(40f, 154f, 412f, 194f);

        public static readonly MacRect VectorCardRect = new(492f, 114f, 444f, 248f);
        public static readonly MacRect VectorSurfaceBounds = new(508f, 154f, 412f, 194f);

        public static readonly MacRect SvgCardRect = new(24f, 382f, 444f, 234f);
        public static readonly MacRect SvgIconBounds = new(44f, 430f, 148f, 148f);
        public static readonly MacRect BodySvgButtonBounds = new(224f, 444f, 44f, 44f);
        public static readonly MacRect BodyImageButtonBounds = new(282f, 444f, 44f, 44f);
        public static readonly MacRect BodyGlyphButtonBounds = new(340f, 444f, 44f, 44f);

        public static readonly MacRect OpticalGlassCardRect = new(492f, 382f, 444f, 234f);
        public static readonly MacRect OpticalTileLeftBounds = new(516f, 428f, 118f, 72f);
        public static readonly MacRect OpticalTileMidBounds = new(648f, 428f, 126f, 72f);
        public static readonly MacRect OpticalTileRightBounds = new(788f, 428f, 126f, 72f);
        public static readonly MacRect OpticalDockBounds = new(516f, 514f, 398f, 78f);

        private readonly MacTheme _theme;
        private readonly MacLinearGradientBrush _wallpaperGradient;
        private readonly MacRadialGradientBrush _ambientBlobLeft;
        private readonly MacRadialGradientBrush _ambientBlobRight;
        private readonly MacLinearGradientBrush _chromaticStripBrush;
        private readonly MacRadialGradientBrush _vectorFillGradient;
        private readonly MacStrokeStyle _vectorDashedGradientStroke;
        private readonly MacVectorPath _vectorClipHexagon;
        private readonly MacVectorPath _vectorWavePath;
        private readonly MacBoxShadow _cardShadow;
        private readonly MacBoxShadow _tileShadow;
        private readonly MacCornerRadius _headerRadius = new(18f);
        private readonly MacCornerRadius _cardRadius = new(16f);
        private readonly MacCornerRadius _tileRadius = new(14f);
        private readonly MacTextStyle _bannerTitleStyle;
        private readonly MacTextStyle _bannerSubtitleStyle;
        private readonly MacTextStyle _cardHeaderStyle;
        private readonly MacTextStyle _wrappedCaptionStyle;
        private readonly MacTextStyle _dockLabelStyle;

        public Series06CompositePanel(MacTheme theme)
        {
            _theme = theme;
            LocalTheme = theme;
            bool isDark = theme.IsDark;

            _wallpaperGradient = isDark
                ? new MacLinearGradientBrush(
                    new MacPoint(0f, 0f),
                    new MacPoint(1f, 1f),
                    new[]
                    {
                        new MacGradientStop(0f, MacColor.FromRgb(14, 21, 38)),
                        new MacGradientStop(0.5f, MacColor.FromRgb(26, 20, 50)),
                        new MacGradientStop(1f, MacColor.FromRgb(12, 31, 44))
                    })
                : new MacLinearGradientBrush(
                    new MacPoint(0f, 0f),
                    new MacPoint(1f, 1f),
                    new[]
                    {
                        new MacGradientStop(0f, MacColor.FromRgb(226, 238, 255)),
                        new MacGradientStop(0.5f, MacColor.FromRgb(245, 232, 255)),
                        new MacGradientStop(1f, MacColor.FromRgb(224, 248, 240))
                    });

            _ambientBlobLeft = new MacRadialGradientBrush(
                new MacPoint(0.28f, 0.34f),
                0.42f,
                new[]
                {
                    new MacGradientStop(0f, isDark ? MacColor.FromArgb(145, 36, 118, 255) : MacColor.FromArgb(115, 96, 168, 255)),
                    new MacGradientStop(1f, MacColor.Transparent)
                });

            _ambientBlobRight = new MacRadialGradientBrush(
                new MacPoint(0.76f, 0.72f),
                0.45f,
                new[]
                {
                    new MacGradientStop(0f, isDark ? MacColor.FromArgb(140, 178, 76, 245) : MacColor.FromArgb(110, 212, 134, 255)),
                    new MacGradientStop(1f, MacColor.Transparent)
                });

            _chromaticStripBrush = new MacLinearGradientBrush(
                new MacPoint(0f, 0f),
                new MacPoint(1f, 0f),
                new[]
                {
                    new MacGradientStop(0f, MacColor.FromRgb(255, 59, 48)),
                    new MacGradientStop(0.35f, MacColor.FromRgb(255, 204, 0)),
                    new MacGradientStop(0.68f, MacColor.FromRgb(52, 199, 89)),
                    new MacGradientStop(1f, MacColor.FromRgb(10, 132, 255))
                });

            _vectorFillGradient = new MacRadialGradientBrush(
                new MacPoint(0.5f, 0.5f),
                0.55f,
                new[]
                {
                    new MacGradientStop(0f, isDark ? MacColor.FromRgb(42, 68, 122) : MacColor.FromRgb(215, 234, 255)),
                    new MacGradientStop(1f, isDark ? MacColor.FromRgb(18, 26, 46) : MacColor.FromRgb(176, 204, 246))
                });

            _vectorDashedGradientStroke = new MacStrokeStyle(
                Width: 5f,
                Cap: MacStrokeCap.Round,
                Join: MacStrokeJoin.Round,
                MiterLimit: 4f,
                DashPattern: new[] { 12f, 6f },
                DashPhase: 0f,
                Brush: MacLinearGradientBrush.Horizontal(
                    MacColor.FromRgb(255, 55, 95),
                    MacColor.FromRgb(10, 132, 255)));

            _vectorClipHexagon = new MacVectorPath()
                .MoveTo(VectorSurfaceBounds.X + 72f, VectorSurfaceBounds.Y + 14f)
                .LineTo(VectorSurfaceBounds.Right - 72f, VectorSurfaceBounds.Y + 14f)
                .LineTo(VectorSurfaceBounds.Right - 16f, VectorSurfaceBounds.CenterY)
                .LineTo(VectorSurfaceBounds.Right - 72f, VectorSurfaceBounds.Bottom - 14f)
                .LineTo(VectorSurfaceBounds.X + 72f, VectorSurfaceBounds.Bottom - 14f)
                .LineTo(VectorSurfaceBounds.X + 16f, VectorSurfaceBounds.CenterY)
                .Close();

            _vectorWavePath = new MacVectorPath()
                .MoveTo(0f, 44f)
                .CubicTo(70f, 0f, 140f, 88f, 210f, 44f)
                .CubicTo(260f, 12f, 305f, 76f, 344f, 38f);

            _cardShadow = new MacBoxShadow(
                OffsetX: 0f,
                OffsetY: 6f,
                BlurRadius: 18f,
                Spread: 0f,
                Color: isDark ? MacColor.FromArgb(145, 0, 0, 0) : MacColor.FromArgb(72, 16, 24, 48));

            _tileShadow = new MacBoxShadow(
                OffsetX: 0f,
                OffsetY: 4f,
                BlurRadius: 12f,
                Spread: 0f,
                Color: isDark ? MacColor.FromArgb(135, 0, 0, 0) : MacColor.FromArgb(64, 16, 24, 48));

            _bannerTitleStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 18f,
                Weight: MacFontWeight.Bold,
                Color: theme.LabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Top,
                Trimming: MacTextTrimming.None,
                WordWrap: false);

            _bannerSubtitleStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 12.5f,
                Weight: MacFontWeight.Regular,
                Color: theme.SecondaryLabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Top,
                Trimming: MacTextTrimming.None,
                WordWrap: false);

            _cardHeaderStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 14f,
                Weight: MacFontWeight.SemiBold,
                Color: theme.LabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Top,
                Trimming: MacTextTrimming.None,
                WordWrap: false);

            _wrappedCaptionStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 12.5f,
                Weight: MacFontWeight.Regular,
                Color: theme.SecondaryLabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Top,
                Trimming: MacTextTrimming.None,
                WordWrap: true);

            _dockLabelStyle = new MacTextStyle(
                FontFamily: "Segoe UI",
                FontSize: 13f,
                Weight: MacFontWeight.Medium,
                Color: theme.LabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.None,
                WordWrap: false);

            MacSvgDocument badgeSvg = MacSvgDocument.Parse(ToolbarSvgBadgeMarkup);
            MacImageSource headerRaster = MacImageSource.CreateGradientBitmap(
                32,
                32,
                MacColor.FromHex("#FF2D55"),
                MacColor.FromHex("#5856D6"),
                "v06rc4-header-raster");
            MacImageSource bodyRaster = MacImageSource.CreateGradientBitmap(
                32,
                32,
                MacColor.FromHex("#34C759"),
                MacColor.FromHex("#0A84FF"),
                "v06rc4-body-raster");

            HeaderSvgButton = new MacIconButton(MacIconGlyph.None, MacUI.Sharp.Theme.ControlSize.Large, showBackground: true)
            {
                SvgIcon = badgeSvg
            };

            HeaderImageButton = new MacIconButton(MacIconGlyph.None, MacUI.Sharp.Theme.ControlSize.Large, showBackground: true)
            {
                ImageIcon = headerRaster
            };

            MacColor codePillBg = isDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : MacColor.FromRgba(10, 132, 255, 0.14);

            var formatted = new MacFormattedText()
                .Append("MacUI.Sharp V0.6 ")
                .AppendBold("Series Freeze", theme.AccentColor)
                .Append(" ")
                .AppendItalic("Optical Glass")
                .Append(" ")
                .AppendUnderline("Underlined")
                .Append(" ")
                .AppendStrikethrough("Legacy")
                .Append(" ")
                .AppendCode("9-Slice", background: codePillBg)
                .Append(" ")
                .AppendLink("Spec", "https://macui.dev/v06", theme.LinkColor)
                .Append("\n中文排版渲染API • مرحبا 2026 • English • " + CompositeZwjFamily + " " + CompositeZwjFacepalm);

            RichTextBlock = new MacRichTextBlock(formatted)
            {
                WordWrap = true,
                LineSpacing = 5f,
                Padding = new MacThickness(6f)
            };

            DrawingSurface = new MacDrawingSurface
            {
                ClipToBounds = true,
                CornerRadius = new MacCornerRadius(14f),
                Background = new MacSolidBrush(isDark ? MacColor.FromRgb(22, 28, 42) : MacColor.FromRgb(236, 243, 254)),
                OnDraw = RenderVectorScene
            };

            SvgIcon = new MacSvgIcon
            {
                SvgMarkup = CompositeSvgEvenOddClipMarkup,
                IconSize = 148f,
                Stretch = MacImageStretch.Uniform
            };

            BodySvgButton = new MacIconButton(MacIconGlyph.None, MacUI.Sharp.Theme.ControlSize.Large, showBackground: true)
            {
                SvgIcon = badgeSvg
            };

            BodyImageButton = new MacIconButton(MacIconGlyph.None, MacUI.Sharp.Theme.ControlSize.Large, showBackground: true)
            {
                ImageIcon = bodyRaster
            };

            BodyGlyphButton = new MacIconButton(MacIconGlyph.Sparkles, MacUI.Sharp.Theme.ControlSize.Large, showBackground: true);

            AddChild(HeaderSvgButton);
            AddChild(HeaderImageButton);
            AddChild(RichTextBlock);
            AddChild(DrawingSurface);
            AddChild(SvgIcon);
            AddChild(BodySvgButton);
            AddChild(BodyImageButton);
            AddChild(BodyGlyphButton);
        }

        public MacIconButton HeaderSvgButton { get; }
        public MacIconButton HeaderImageButton { get; }
        public MacRichTextBlock RichTextBlock { get; }
        public MacDrawingSurface DrawingSurface { get; }
        public MacSvgIcon SvgIcon { get; }
        public MacIconButton BodySvgButton { get; }
        public MacIconButton BodyImageButton { get; }
        public MacIconButton BodyGlyphButton { get; }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            HeaderSvgButton.Measure(HeaderSvgButtonBounds.Size);
            HeaderImageButton.Measure(HeaderImageButtonBounds.Size);
            RichTextBlock.Measure(RichTextBounds.Size);
            DrawingSurface.Measure(VectorSurfaceBounds.Size);
            SvgIcon.Measure(SvgIconBounds.Size);
            BodySvgButton.Measure(BodySvgButtonBounds.Size);
            BodyImageButton.Measure(BodyImageButtonBounds.Size);
            BodyGlyphButton.Measure(BodyGlyphButtonBounds.Size);
            return SheetLogicalSize;
        }

        protected override void ArrangeOverride(MacRect finalRect)
        {
            HeaderSvgButton.Arrange(HeaderSvgButtonBounds);
            HeaderImageButton.Arrange(HeaderImageButtonBounds);
            RichTextBlock.Arrange(RichTextBounds);
            DrawingSurface.Arrange(VectorSurfaceBounds);
            SvgIcon.Arrange(SvgIconBounds);
            BodySvgButton.Arrange(BodySvgButtonBounds);
            BodyImageButton.Arrange(BodyImageButtonBounds);
            BodyGlyphButton.Arrange(BodyGlyphButtonBounds);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            MacRect full = new(0f, 0f, SheetLogicalWidth, SheetLogicalHeight);

            // 1. Wallpaper backdrop + dual ambient radial blobs (exercises linear + radial gradient shader cache).
            canvas.DrawRect(full, _wallpaperGradient);
            canvas.DrawRect(full, _ambientBlobLeft);
            canvas.DrawRect(full, _ambientBlobRight);

            // 2. Top Liquid Glass header banner with 9-slice outer shadow.
            canvas.DrawShadow(HeaderRect, _headerRadius, _cardShadow, squircle: true);
            canvas.DrawBackdropBlur(HeaderRect, _headerRadius, _theme.OverlayGlass, squircle: true);
            canvas.DrawText(
                "MacUI.Sharp V0.6-RC4 Series 0.6 Freeze Composite Visual Sheet",
                new MacRect(44f, 34f, 750f, 26f),
                _bannerTitleStyle);
            canvas.DrawText(
                "BiDi RichText • IMacVectorCanvas • SVG EvenOdd/ClipPath • 9-Slice Shadows • Optical Liquid Glass",
                new MacRect(44f, 62f, 750f, 20f),
                _bannerSubtitleStyle);

            // 3. Four elevated Liquid Glass quadrant cards sharing the same 9-slice shadow entry across varied sizes.
            DrawGlassCard(canvas, RichTextCardRect, "Multilingual Rich Typography");
            DrawGlassCard(canvas, VectorCardRect, "IMacVectorCanvas Drawing Surface");
            DrawGlassCard(canvas, SvgCardRect, "SVG EvenOdd + ClipPath & Icon Buttons");
            DrawGlassCard(canvas, OpticalGlassCardRect, "Optical Liquid Glass & 9-Slice Elevation");

            // 4. Wrapped descriptive caption inside the SVG & Buttons quadrant (exercises multi-line layout caching).
            canvas.DrawText(
                "MacSvgIcon renders EvenOdd hollow fills with <clipPath> dashed gradient strokes alongside SvgIcon and ImageIcon toolbar buttons.",
                new MacRect(220f, 504f, 232f, 94f),
                _wrappedCaptionStyle);

            // 5. Vivid chromatic strip behind nested floating Liquid Glass tiles & optical dock bar.
            canvas.DrawRoundRect(
                new MacRect(516f, 444f, 398f, 128f),
                new MacCornerRadius(12f),
                _chromaticStripBrush,
                squircle: true);

            MacRect[] tiles = { OpticalTileLeftBounds, OpticalTileMidBounds, OpticalTileRightBounds, OpticalDockBounds };
            for (int i = 0; i < tiles.Length; i++)
            {
                canvas.DrawShadow(tiles[i], _tileRadius, _tileShadow, squircle: true);
                canvas.DrawBackdropBlur(tiles[i], _tileRadius, _theme.CardGlass, squircle: true);
            }

            // Place optical dock label strictly on the left half so the right interior at (835, 553) stays clean glass.
            canvas.DrawText(
                "Liquid Glass Optical Dock",
                new MacRect(536f, 536f, 230f, 32f),
                _dockLabelStyle);
        }

        private void DrawGlassCard(IMacCanvas canvas, MacRect rect, string headerTitle)
        {
            canvas.DrawShadow(rect, _cardRadius, _cardShadow, squircle: true);
            canvas.DrawBackdropBlur(rect, _cardRadius, _theme.CardGlass, squircle: true);
            canvas.DrawText(
                headerTitle,
                new MacRect(rect.X + 16f, rect.Y + 14f, rect.Width - 32f, 22f),
                _cardHeaderStyle);
        }

        private void RenderVectorScene(IMacCanvas canvas, MacRect bounds)
        {
            if (canvas is not IMacVectorCanvas vector)
            {
                return;
            }

            canvas.Save();
            try
            {
                vector.ClipPath(_vectorClipHexagon);
                canvas.DrawRect(bounds, _vectorFillGradient);

                canvas.Save();
                try
                {
                    MacMatrix2D transform = MacMatrix2D.Multiply(
                        MacMatrix2D.CreateTranslation(bounds.X + 26f, bounds.Y + 54f),
                        MacMatrix2D.CreateSkewX(10f));
                    vector.ConcatMatrix(transform);
                    vector.DrawPath(_vectorWavePath, fill: null, strokeStyle: _vectorDashedGradientStroke);
                }
                finally
                {
                    canvas.Restore();
                }

                vector.SaveLayer(0.85f, MacBlendMode.Multiply, bounds);
                try
                {
                    canvas.DrawEllipse(
                        new MacRect(bounds.CenterX - 34f, bounds.CenterY - 34f, 68f, 68f),
                        new MacSolidBrush(MacColor.FromRgb(255, 204, 0)));
                }
                finally
                {
                    canvas.Restore();
                }
            }
            finally
            {
                canvas.Restore();
            }
        }
    }

    // -------------------------------------------------------------------------
    // Pixel & Export Inspection Helpers (5-TFM Safe: net48 through net11.0)
    // -------------------------------------------------------------------------

    private readonly struct RegionStats
    {
        public RegionStats(int sampleCount, double meanLuminance, int distinctQuantizedColors, int corruptedAlphaPixels)
        {
            SampleCount = sampleCount;
            MeanLuminance = meanLuminance;
            DistinctQuantizedColors = distinctQuantizedColors;
            CorruptedAlphaPixels = corruptedAlphaPixels;
        }

        public int SampleCount { get; }
        public double MeanLuminance { get; }
        public int DistinctQuantizedColors { get; }
        public int CorruptedAlphaPixels { get; }
    }

    private static RegionStats AnalyzeRegion(SKBitmap bitmap, MacRect logicalRect, float scale, int stridePx)
    {
        int x0 = Math.Max(0, (int)Math.Floor(logicalRect.Left * scale));
        int y0 = Math.Max(0, (int)Math.Floor(logicalRect.Top * scale));
        int x1 = Math.Min(bitmap.Width, (int)Math.Ceiling(logicalRect.Right * scale));
        int y1 = Math.Min(bitmap.Height, (int)Math.Ceiling(logicalRect.Bottom * scale));
        int step = Math.Max(1, stridePx);

        int samples = 0;
        int corruptedAlpha = 0;
        double sumLuminance = 0.0;
        var quantizedColors = new HashSet<int>();

        for (int y = y0; y < y1; y += step)
        {
            for (int x = x0; x < x1; x += step)
            {
                SKColor px = bitmap.GetPixel(x, y);
                samples++;

                if (px.Alpha != 255)
                {
                    corruptedAlpha++;
                }

                sumLuminance += (0.2126 * px.Red) + (0.7152 * px.Green) + (0.0722 * px.Blue);

                int quantized = ((px.Red >> 4) << 8) | ((px.Green >> 4) << 4) | (px.Blue >> 4);
                quantizedColors.Add(quantized);
            }
        }

        double meanLum = samples > 0 ? sumLuminance / samples : 0.0;
        return new RegionStats(samples, meanLum, quantizedColors.Count, corruptedAlpha);
    }

    private static double ComputeMeanPixelDelta(SKBitmap a, SKBitmap b, MacRect logicalRect, float scale, int stridePx)
    {
        int x0 = Math.Max(0, (int)Math.Floor(logicalRect.Left * scale));
        int y0 = Math.Max(0, (int)Math.Floor(logicalRect.Top * scale));
        int x1 = Math.Min(Math.Min(a.Width, b.Width), (int)Math.Ceiling(logicalRect.Right * scale));
        int y1 = Math.Min(Math.Min(a.Height, b.Height), (int)Math.Ceiling(logicalRect.Bottom * scale));
        int step = Math.Max(1, stridePx);

        long totalDelta = 0L;
        int samples = 0;

        for (int y = y0; y < y1; y += step)
        {
            for (int x = x0; x < x1; x += step)
            {
                SKColor pa = a.GetPixel(x, y);
                SKColor pb = b.GetPixel(x, y);
                totalDelta += Math.Abs(pa.Red - pb.Red) +
                              Math.Abs(pa.Green - pb.Green) +
                              Math.Abs(pa.Blue - pb.Blue);
                samples++;
            }
        }

        return samples > 0 ? totalDelta / (samples * 3.0) : 0.0;
    }

    private static void AssertHasPngSignature(byte[] bytes)
    {
        Assert.True(bytes.Length > 256, $"Expected substantial PNG payload, got {bytes.Length} bytes.");
        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], bytes[i]);
        }
    }

    private static void AssertBgraNonBlankAndOpaque(byte[] bgraPixels, int width, int height, string label, int insetPx = 0)
    {
        int stride = width * 4;
        var colors = new HashSet<int>();
        int nonOpaque = 0;

        int safeInset = Math.Max(0, insetPx);
        int startX = Math.Min(safeInset, Math.Max(0, width - 1));
        int startY = Math.Min(safeInset, Math.Max(0, height - 1));
        int endX = Math.Max(startX + 1, width - safeInset);
        int endY = Math.Max(startY + 1, height - safeInset);

        for (int y = startY; y < endY; y += 6)
        {
            int rowOffset = y * stride;
            for (int x = startX; x < endX; x += 6)
            {
                int idx = rowOffset + (x * 4);
                byte b = bgraPixels[idx + 0];
                byte g = bgraPixels[idx + 1];
                byte r = bgraPixels[idx + 2];
                byte a = bgraPixels[idx + 3];

                if (a != 255)
                {
                    nonOpaque++;
                }

                colors.Add(((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4));
            }
        }

        Assert.Equal(0, nonOpaque);
        Assert.True(colors.Count >= 16, $"Frame '{label}' appears blank or collapsed (distinct quantized colors={colors.Count}).");
    }

    private static int CountPixelsMatching(
        SKBitmap bitmap,
        int startX,
        int startY,
        int width,
        int height,
        Func<SKColor, bool> predicate)
    {
        int x0 = Math.Max(0, startX);
        int y0 = Math.Max(0, startY);
        int x1 = Math.Min(bitmap.Width, startX + width);
        int y1 = Math.Min(bitmap.Height, startY + height);
        int count = 0;

        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                if (predicate(bitmap.GetPixel(x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static int CountPdfPageDictionaries(string pdfAscii)
    {
        const string marker = "/Type /Page";
        int count = 0;
        int searchIndex = 0;

        while (true)
        {
            int found = pdfAscii.IndexOf(marker, searchIndex, StringComparison.Ordinal);
            if (found < 0)
            {
                break;
            }

            int after = found + marker.Length;
            // Distinguish "/Type /Page" from "/Type /Pages"
            if (after >= pdfAscii.Length || !char.IsLetter(pdfAscii[after]))
            {
                count++;
            }

            searchIndex = after;
        }

        return count;
    }
}

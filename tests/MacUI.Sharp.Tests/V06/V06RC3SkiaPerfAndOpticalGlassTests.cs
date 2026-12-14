using System.Collections.Concurrent;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V06;

/// <summary>
/// Series 0.6 V0.6-RC3 Skia rendering performance, cache governance, optical Liquid Glass SkSL
/// refraction rim, dynamic DPI invalidation, real display subpixel geometry detection,
/// zero-leak <see cref="MacGenieEffectRenderer"/>, cached large-document viewport culling for
/// <see cref="MacTextArea"/> and <see cref="MacMarkdownView"/>, zero-allocation
/// <see cref="SquirclePathBuilder.BuildInto(SKPath, SKRect, MacCornerRadius)"/>, and concurrent
/// pooled <see cref="SkiaHarfBuzzTextShaper"/> tests across all 5 target frameworks
/// (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>).
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V06RC3SkiaPerfAndOpticalGlassTests : IDisposable
{
    public V06RC3SkiaPerfAndOpticalGlassTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        SkiaSurfaceHost.PlatformPixelGeometryDetector = null;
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
    // 1. SkiaTextMeasurer: Measure -> SkiaMacCanvas.DrawText Layout Cache Hit + Pixels
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTextMeasurer_MeasureFollowedByDrawText_HitsLayoutCacheAndRendersPixels()
    {
        SkiaTextMeasurer measurer = SkiaTextMeasurer.Shared;
        measurer.ClearCaches();
        measurer.ResetCacheDiagnostics();

        const string sampleText =
            "MacUI.Sharp V0.6-RC3 aligns Measure and DrawText layout cache intervals so every wrapped paragraph avoids redundant line breaking.";

        var style = new MacTextStyle(
            FontFamily: "Segoe UI",
            FontSize: 14f,
            Weight: MacFontWeight.Regular,
            Color: MacColor.FromRgb(18, 22, 28),
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Top,
            Trimming: MacTextTrimming.None,
            WordWrap: true);

        const float boxWidth = 260f;
        MacSize measured = measurer.Measure(sampleText, style, boxWidth);

        Assert.True(measured.Width > 40f && measured.Width <= boxWidth + 2f);
        Assert.True(measured.Height > 36f);
        Assert.Equal(1L, measurer.LayoutCacheMissCount);
        Assert.Equal(0L, measurer.LayoutCacheHitCount);

        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(300f, 180f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                // Controls measure at boxWidth, arrange to measured.Width, and DrawText adds DrawFitTolerance (+0.02f):
                // both must hit the cached layout interval without re-wrapping.
                canvas.DrawText(sampleText, new MacRect(16f, 16f, measured.Width, 148f), style);
                canvas.DrawText(sampleText, new MacRect(16f, 16f, measured.Width, 148f), style);
            });

        Assert.True(
            measurer.LayoutCacheHitCount >= 2L,
            $"Expected Measure -> DrawText to hit layout cache at least twice, actual hits={measurer.LayoutCacheHitCount}.");
        Assert.Equal(1L, measurer.LayoutCacheMissCount);

        using SKBitmap? bitmap = SKBitmap.Decode(pngBytes);
        Assert.NotNull(bitmap);
        int darkTextPixels = CountPixelsMatching(bitmap!, 16, 16, 260, 140, px => px.Red < 180 && px.Green < 180 && px.Blue < 180);
        Assert.True(darkTextPixels > 120, $"Expected visible rendered text pixels, found {darkTextPixels}.");
    }

    // -------------------------------------------------------------------------
    // 2. SkiaTextMeasurer: 2,000+ Character Wrapped Paragraph Cache Cliff Removal
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTextMeasurer_LongParagraphOver2000Chars_EliminatesCacheCliffAndWrapsCleanly()
    {
        Assert.True(
            SkiaTextMeasurer.MaxCachedTextLength >= 2048,
            $"Expected MaxCachedTextLength >= 2048 to eliminate the legacy 256-char cache cliff, got {SkiaTextMeasurer.MaxCachedTextLength}.");

        SkiaTextMeasurer measurer = SkiaTextMeasurer.Shared;
        measurer.ClearCaches();
        measurer.ResetCacheDiagnostics();

        string longParagraph = BuildLongParagraph(targetLength: 2350);
        Assert.True(longParagraph.Length > 2000 && longParagraph.Length <= SkiaTextMeasurer.MaxCachedTextLength);

        var style = new MacTextStyle(
            FontFamily: "Segoe UI",
            FontSize: 13f,
            Weight: MacFontWeight.Regular,
            Color: MacColor.Black,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Top,
            Trimming: MacTextTrimming.None,
            WordWrap: true);

        const float wrapWidth = 300f;
        MacSize first = measurer.Measure(longParagraph, style, wrapWidth);
        Assert.True(first.Width > 100f && first.Width <= wrapWidth + 2f);
        Assert.True(first.Height > 220f, $"Expected multi-line wrapped height > 220 DIP for 2000+ char paragraph, got {first.Height}.");
        Assert.Equal(1L, measurer.LayoutCacheMissCount);
        Assert.Equal(1, measurer.LayoutCacheCount);

        // Second Measure hits Measure cache cleanly with zero extra layout misses.
        MacSize second = measurer.Measure(longParagraph, style, wrapWidth);
        Assert.Equal(first, second);
        Assert.Equal(1L, measurer.MeasureCacheHitCount);
        Assert.Equal(1L, measurer.LayoutCacheMissCount);

        // Subsequent DrawText at measured width hits the cached 2,000+ char layout cleanly without re-wrapping.
        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(340f, 240f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                canvas.DrawText(longParagraph, new MacRect(16f, 12f, first.Width, 216f), style);
            });

        Assert.True(measurer.LayoutCacheHitCount >= 1L);
        Assert.Equal(1L, measurer.LayoutCacheMissCount);

        using SKBitmap? bitmap = SKBitmap.Decode(pngBytes);
        Assert.NotNull(bitmap);
        int inkPixels = CountPixelsMatching(bitmap!, 16, 12, 300, 216, px => px.Red < 180 && px.Green < 180 && px.Blue < 180);
        Assert.True(inkPixels > 300, $"Expected rich wrapped glyph ink for 2000+ char paragraph, found {inkPixels}.");

        // ClearCaches and ResetCacheDiagnostics reset entries and counters cleanly.
        measurer.ClearCaches();
        Assert.Equal(0, measurer.LayoutCacheCount);
        Assert.Equal(0, measurer.MeasureCacheCount);

        measurer.ResetCacheDiagnostics();
        Assert.Equal(0L, measurer.LayoutCacheHitCount);
        Assert.Equal(0L, measurer.LayoutCacheMissCount);
    }

    // -------------------------------------------------------------------------
    // 3. SkiaTextMeasurer: Single-Line Width & Caret Geometry Caches
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTextMeasurer_SingleLineWidthAndCaretGeometryCaches_HitDeterministically()
    {
        SkiaTextMeasurer measurer = SkiaTextMeasurer.Shared;
        measurer.ClearCaches();
        measurer.ResetCacheDiagnostics();

        const string line = "Liquid Glass Typography 液态玻璃 2026";
        var style = new MacTextStyle("Segoe UI", 14f);

        float width1 = measurer.MeasureSingleLineWidth(line, style);
        float width2 = measurer.MeasureSingleLineWidth(line, style);
        Assert.True(width1 > 40f);
        Assert.Equal(width1, width2);
        Assert.True(measurer.SingleLineWidthCacheHitCount >= 1L);

        float prefixA = measurer.MeasurePrefixWidth(line, 6, style);
        float prefixB = measurer.MeasurePrefixWidth(line, 12, style);
        float prefixFull = measurer.MeasurePrefixWidth(line, line.Length, style);
        Assert.True(prefixA > 0f && prefixB > prefixA && prefixFull >= prefixB);

        int hitStart = measurer.HitTestCaretIndex(line, 0f, style);
        int hitMid = measurer.HitTestCaretIndex(line, prefixB, style);
        int hitEnd = measurer.HitTestCaretIndex(line, width1 + 50f, style);
        Assert.Equal(0, hitStart);
        Assert.InRange(hitMid, 10, 14);
        Assert.Equal(line.Length, hitEnd);
        Assert.True(measurer.CaretGeometryCacheHitCount >= 1L);
    }

    // -------------------------------------------------------------------------
    // 4. SkiaShadowBitmapCache: 9-Slice Shadows Across Varied Card Sizes (Pixels + Cache Hit)
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaShadowBitmapCache_NineSliceShadows_RenderCrispPixelsAcrossVariedCardSizesWithSharedEntry()
    {
        SkiaShadowBitmapCache cache = SkiaShadowBitmapCache.Shared;
        cache.Clear();
        cache.ResetStatistics();

        var cardRadius = new MacCornerRadius(12f);
        var cardShadow = new MacBoxShadow(
            OffsetX: 0f,
            OffsetY: 6f,
            BlurRadius: 14f,
            Spread: 0f,
            Color: MacColor.FromArgb(145, 0, 0, 0),
            IsInset: false);

        var cardSmall = new MacRect(28f, 24f, 110f, 70f);
        var cardMedium = new MacRect(168f, 24f, 180f, 96f);
        var cardLarge = new MacRect(28f, 152f, 290f, 124f);

        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(380f, 320f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);

                MacRect[] cards = { cardSmall, cardMedium, cardLarge };
                var cardFill = new MacSolidBrush(MacColor.White);
                MacColor cardBorder = MacColor.FromArgb(40, 0, 0, 0);

                for (int i = 0; i < cards.Length; i++)
                {
                    canvas.DrawShadow(cards[i], cardRadius, cardShadow, squircle: true);
                    canvas.DrawRoundRect(cards[i], cardRadius, cardFill, cardBorder, 1f, squircle: true);
                }
            });

        Assert.Equal(1, cache.NineSliceEntryCount);
        Assert.Equal(1L, cache.NineSliceMissCount);
        Assert.True(
            cache.NineSliceHitCount >= 2L,
            $"Expected varied card sizes with identical corner/shadow style to reuse the 9-slice cache entry (hits={cache.NineSliceHitCount}).");

        using SKBitmap? bitmap = SKBitmap.Decode(pngBytes);
        Assert.NotNull(bitmap);

        // Background margin far from all cards must stay pure white.
        SKColor cornerMargin = bitmap!.GetPixel(3, 3);
        Assert.Equal(255, cornerMargin.Red);
        Assert.Equal(255, cornerMargin.Green);
        Assert.Equal(255, cornerMargin.Blue);

        // Every varied card size must display crisp darkened shadow pixels right below its bottom edge.
        AssertCardHasShadowBelow(bitmap, cardSmall, "cardSmall");
        AssertCardHasShadowBelow(bitmap, cardMedium, "cardMedium");
        AssertCardHasShadowBelow(bitmap, cardLarge, "cardLarge");
    }

    // -------------------------------------------------------------------------
    // 5. SkiaShadowBitmapCache: Direct TryAcquireNineSliceShadow Geometry, Lease & Guardrails
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaShadowBitmapCache_TryAcquireNineSliceShadow_ValidatesGeometryLeaseLifetimeAndIneligibility()
    {
        using var cache = new SkiaShadowBitmapCache(maxEntries: 8);
        var radius = new MacCornerRadius(14f, 10f, 14f, 10f);
        var shadow = new MacBoxShadow(0f, 4f, 16f, 0f, MacColor.FromArgb(120, 10, 20, 40));

        bool acquired1 = cache.TryAcquireNineSliceShadow(
            radius,
            shadow,
            squircle: true,
            dpiScale: 2f,
            out SkiaShadowBitmapCache.ShadowBitmapLease lease1,
            out SKRectI centerSlice1,
            out SKRect inset1);

        Assert.True(acquired1);
        using (lease1)
        {
            Assert.True(lease1.IsValid);
            Assert.NotNull(lease1.Image);
            Assert.True(lease1.Image!.Width > 0 && lease1.Image.Height > 0);
            Assert.True(centerSlice1.Left > 0 && centerSlice1.Top > 0);
            Assert.True(centerSlice1.Right < lease1.Image.Width && centerSlice1.Bottom < lease1.Image.Height);
            Assert.True(centerSlice1.Width > 0 && centerSlice1.Height > 0);
            Assert.True(inset1.Left > 0f && inset1.Top > 0f && inset1.Right > 0f && inset1.Bottom > 0f);
            Assert.Equal(1, cache.NineSliceEntryCount);
            Assert.Equal(1L, cache.NineSliceMissCount);
            Assert.Equal(0L, cache.NineSliceHitCount);

            // Identical lookup hits cache and returns matching centerSlice / inset.
            bool acquired2 = cache.TryAcquireNineSliceShadow(
                radius,
                shadow,
                squircle: true,
                dpiScale: 2f,
                out SkiaShadowBitmapCache.ShadowBitmapLease lease2,
                out SKRectI centerSlice2,
                out SKRect inset2);

            Assert.True(acquired2);
            using (lease2)
            {
                Assert.True(lease2.IsValid);
                Assert.Same(lease1.Image, lease2.Image);
                Assert.Equal(centerSlice1, centerSlice2);
                Assert.Equal(inset1, inset2);
                Assert.Equal(1L, cache.NineSliceHitCount);
                Assert.Equal(1L, cache.NineSliceMissCount);
            }

            // Clearing the cache while lease1 is still active drops entry count without disposing leased image.
            cache.Clear();
            Assert.Equal(0, cache.NineSliceEntryCount);
            Assert.True(lease1.Image.Width > 0);
        }

        // Inset, zero-blur, and transparent shadows are cleanly rejected.
        Assert.False(cache.TryAcquireNineSliceShadow(
            radius,
            shadow with { IsInset = true },
            squircle: true,
            dpiScale: 1f,
            out _,
            out _,
            out _));
        Assert.False(cache.TryAcquireNineSliceShadow(
            radius,
            shadow with { BlurRadius = 0f },
            squircle: true,
            dpiScale: 1f,
            out _,
            out _,
            out _));
        Assert.False(cache.TryAcquireNineSliceShadow(
            radius,
            shadow with { Color = MacColor.Transparent },
            squircle: true,
            dpiScale: 1f,
            out _,
            out _,
            out _));
    }

    // -------------------------------------------------------------------------
    // 6. SkiaGradientShaderCache: Linear & Radial LRU Caching + Canvas Pixel Check
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaGradientShaderCache_LinearAndRadial_CachesEvictsAndRendersViaCanvas()
    {
        using (var isolated = new SkiaGradientShaderCache(maxEntries: 3))
        {
            var bounds = new MacRect(0f, 0f, 120f, 60f);
            var linearA = MacLinearGradientBrush.Horizontal(MacColor.FromRgb(230, 30, 30), MacColor.FromRgb(30, 60, 230));
            var linearB = MacLinearGradientBrush.Vertical(MacColor.FromRgb(20, 190, 80), MacColor.FromRgb(10, 90, 40));
            var radialA = new MacRadialGradientBrush(
                new MacPoint(0.5f, 0.5f),
                0.5f,
                new[]
                {
                    new MacGradientStop(0f, MacColor.FromRgb(255, 220, 40)),
                    new MacGradientStop(1f, MacColor.FromRgb(20, 35, 110))
                });
            var radialB = new MacRadialGradientBrush(
                new MacPoint(0.25f, 0.25f),
                0.75f,
                new[]
                {
                    new MacGradientStop(0f, MacColor.White),
                    new MacGradientStop(1f, MacColor.Black)
                });

            Assert.True(isolated.TryAcquireLinear(bounds, linearA, out GradientShaderLease lin1));
            using (lin1)
            {
                Assert.True(lin1.IsValid);
                Assert.NotNull(lin1.Shader);
                Assert.Equal(1, isolated.Count);
                Assert.Equal(1L, isolated.MissCount);
                Assert.Equal(0L, isolated.HitCount);

                Assert.True(isolated.TryAcquireLinear(bounds, linearA, out GradientShaderLease lin2));
                using (lin2)
                {
                    Assert.Same(lin1.Shader, lin2.Shader);
                    Assert.Equal(1L, isolated.HitCount);
                }
            }

            Assert.True(isolated.TryAcquireLinear(bounds, linearB, out GradientShaderLease linB));
            linB.Dispose();
            Assert.True(isolated.TryAcquireRadial(bounds, radialA, out GradientShaderLease radA1));
            using (radA1)
            {
                Assert.True(radA1.IsValid);
                Assert.NotNull(radA1.Shader);
            }

            Assert.True(isolated.TryAcquireRadial(bounds, radialA, out GradientShaderLease radA2));
            radA2.Dispose();
            Assert.Equal(2L, isolated.HitCount);
            Assert.Equal(3, isolated.Count);

            // Inserting a 4th distinct gradient respects maxEntries=3 LRU capacity.
            Assert.True(isolated.TryAcquireRadial(bounds, radialB, out GradientShaderLease radB));
            radB.Dispose();
            Assert.Equal(3, isolated.Count);

            // Degenerate brush with fewer than 2 stops returns false.
            var singleStop = new MacLinearGradientBrush(
                new MacPoint(0f, 0f),
                new MacPoint(1f, 0f),
                new[] { new MacGradientStop(0f, MacColor.Black) });
            Assert.False(isolated.TryAcquireLinear(bounds, singleStop, out _));

            isolated.Clear();
            Assert.Equal(0, isolated.Count);
        }

        // SharedGradientShaderCache wired into SkiaMacCanvas hits on repeated gradient fills and renders accurate colors.
        SkiaGradientShaderCache shared = SkiaResourceCaches.SharedGradientShaderCache;
        shared.Clear();
        shared.ResetStatistics();

        var linRect = new MacRect(10f, 10f, 140f, 50f);
        var radRect = new MacRect(10f, 74f, 140f, 60f);
        var linBrush = MacLinearGradientBrush.Horizontal(MacColor.FromRgb(240, 20, 20), MacColor.FromRgb(20, 40, 240));
        var radBrush = new MacRadialGradientBrush(
            new MacPoint(0.5f, 0.5f),
            0.5f,
            new[]
            {
                new MacGradientStop(0f, MacColor.FromRgb(250, 230, 30)),
                new MacGradientStop(1f, MacColor.FromRgb(20, 30, 140))
            });

        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(160f, 148f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                canvas.DrawRoundRect(linRect, new MacCornerRadius(8f), linBrush);
                canvas.DrawRoundRect(linRect, new MacCornerRadius(8f), linBrush);
                canvas.DrawRoundRect(radRect, new MacCornerRadius(8f), radBrush);
                canvas.DrawRoundRect(radRect, new MacCornerRadius(8f), radBrush);
            });

        Assert.True(shared.HitCount >= 2L, $"Expected SharedGradientShaderCache hits >= 2, got {shared.HitCount}.");
        Assert.True(shared.Count >= 2);

        using SKBitmap? bitmap = SKBitmap.Decode(pngBytes);
        Assert.NotNull(bitmap);
        SKColor leftLin = bitmap!.GetPixel(22, 35);
        SKColor rightLin = bitmap.GetPixel(138, 35);
        Assert.True(leftLin.Red > 180 && leftLin.Blue < 80);
        Assert.True(rightLin.Blue > 180 && rightLin.Red < 80);

        SKColor centerRad = bitmap.GetPixel(80, 104);
        SKColor edgeRad = bitmap.GetPixel(20, 104);
        Assert.True(centerRad.Red > 180 && centerRad.Green > 160);
        Assert.True(edgeRad.Blue > edgeRad.Red);
    }

    // -------------------------------------------------------------------------
    // 7. SkiaLiquidGlassShader: Direct SkSL Rim Highlight & Clear Interior Pixel Check
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaLiquidGlassShader_TryCreateRefractionRimShader_RendersDistinctRimAndClearInterior()
    {
        if (SkiaLiquidGlassShader.IsAvailable)
        {
            Assert.Null(SkiaLiquidGlassShader.CompileError);
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(SkiaLiquidGlassShader.CompileError));
        }

        var bounds = SKRect.Create(16f, 16f, 160f, 100f);
        MacColor accent = MacColor.FromArgb(200, 70, 165, 255);

        // Guardrails: zero/negative/non-finite strength and tiny bounds always return null.
        Assert.Null(SkiaLiquidGlassShader.TryCreateRefractionRimShader(bounds, 16f, 0f, isDark: true, accent));
        Assert.Null(SkiaLiquidGlassShader.TryCreateRefractionRimShader(bounds, 16f, 0.0005f, isDark: true, accent));
        Assert.Null(SkiaLiquidGlassShader.TryCreateRefractionRimShader(bounds, 16f, float.NaN, isDark: true, accent));
        Assert.Null(SkiaLiquidGlassShader.TryCreateRefractionRimShader(bounds, 16f, float.PositiveInfinity, isDark: true, accent));
        Assert.Null(SkiaLiquidGlassShader.TryCreateRefractionRimShader(SKRect.Create(0f, 0f, 3f, 30f), 4f, 0.8f, isDark: true, accent));
        Assert.Null(SkiaLiquidGlassShader.TryCreateRefractionRimShader(SKRect.Create(0f, 0f, 30f, 3f), 4f, 0.8f, isDark: true, accent));

        if (!SkiaLiquidGlassShader.IsAvailable)
        {
            return;
        }

        using SKShader? rimShader = SkiaLiquidGlassShader.TryCreateRefractionRimShader(
            bounds,
            cornerRadius: 18f,
            strength: 0.9f,
            isDark: true,
            accentHint: accent);
        Assert.NotNull(rimShader);

        var imageInfo = new SKImageInfo(200, 140, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(imageInfo);
        Assert.NotNull(surface);
        surface!.Canvas.Clear(SKColors.Transparent);

        using (var paint = new SKPaint { Shader = rimShader, IsAntialias = true })
        {
            surface.Canvas.DrawRect(bounds, paint);
        }

        using SKImage? snapshot = surface.Snapshot();
        Assert.NotNull(snapshot);
        using SKBitmap? bitmap = SKBitmap.FromImage(snapshot!);
        Assert.NotNull(bitmap);

        // Top bevel strip right inside bounds (y = 17..20, x = 40..150) must carry distinct non-zero optical highlight alpha.
        int rimHighlightPixels = CountPixelsMatching(bitmap!, 40, 17, 110, 4, px => px.Alpha >= 20);
        Assert.True(rimHighlightPixels > 100, $"Expected crisp SkSL rim highlight pixels along top bevel, found {rimHighlightPixels}.");

        // Deep interior center and outside region must remain completely transparent (zero alpha).
        SKColor centerPx = bitmap!.GetPixel(96, 66);
        SKColor outsidePx = bitmap.GetPixel(4, 4);
        Assert.Equal(0, centerPx.Alpha);
        Assert.Equal(0, outsidePx.Alpha);
    }

    // -------------------------------------------------------------------------
    // 8. Optical Liquid Glass DrawBackdropBlur: Refraction Enabled vs Disabled Pixel Check
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaMacCanvas_DrawBackdropBlur_OpticalRefractionToggleProducesDistinctRimPixels()
    {
        bool prevEnabled = MacConfig.LiquidGlassRefractionEnabled;
        float prevStrength = MacConfig.LiquidGlassRefractionStrength;

        try
        {
            var glassRect = new MacRect(24f, 24f, 172f, 104f);
            var glassRadius = new MacCornerRadius(16f);
            var blurStyle = new MacBackdropBlurStyle(
                BlurRadius: 20f,
                TintColor: MacColor.FromArgb(145, 22, 30, 46),
                SpecularBorderColor: MacColor.FromArgb(135, 110, 195, 255),
                BorderThickness: 1f,
                NoiseOpacity: 0f,
                TopSpecularHighlight: null);

            void DrawScene(IMacCanvas canvas, MacSize size)
            {
                canvas.Clear(MacColor.FromRgb(18, 28, 52));
                canvas.DrawRect(
                    new MacRect(0f, 0f, size.Width, size.Height),
                    MacLinearGradientBrush.Horizontal(
                        MacColor.FromRgb(16, 46, 98),
                        MacColor.FromRgb(72, 22, 86)));
                canvas.DrawBackdropBlur(glassRect, glassRadius, blurStyle, squircle: true);
            }

            MacConfig.LiquidGlassRefractionEnabled = true;
            MacConfig.LiquidGlassRefractionStrength = 0.85f;
            byte[] enabledPng = SkiaSnapshotExporter.RenderToPngBytes(new MacSize(220f, 152f), 1f, DrawScene);

            MacConfig.LiquidGlassRefractionEnabled = false;
            byte[] disabledPng = SkiaSnapshotExporter.RenderToPngBytes(new MacSize(220f, 152f), 1f, DrawScene);

            using SKBitmap? enabledBmp = SKBitmap.Decode(enabledPng);
            using SKBitmap? disabledBmp = SKBitmap.Decode(disabledPng);
            Assert.NotNull(enabledBmp);
            Assert.NotNull(disabledBmp);

            // Deep interior center must stay identical so text over Liquid Glass stays crystal clear.
            Assert.Equal(disabledBmp!.GetPixel(110, 76), enabledBmp!.GetPixel(110, 76));

            if (SkiaLiquidGlassShader.IsAvailable)
            {
                int rimDiffPixels = 0;
                long enabledTopLum = 0;
                long disabledTopLum = 0;

                // Inspect inner top bevel strip right inside the glass rect (x = 46..174, y = 25..29).
                for (int y = 25; y <= 29; y++)
                {
                    for (int x = 46; x <= 174; x++)
                    {
                        SKColor onPx = enabledBmp.GetPixel(x, y);
                        SKColor offPx = disabledBmp.GetPixel(x, y);
                        int delta = Math.Abs(onPx.Red - offPx.Red) +
                                    Math.Abs(onPx.Green - offPx.Green) +
                                    Math.Abs(onPx.Blue - offPx.Blue);
                        if (delta >= 6)
                        {
                            rimDiffPixels++;
                        }

                        enabledTopLum += onPx.Red + onPx.Green + onPx.Blue;
                        disabledTopLum += offPx.Red + offPx.Green + offPx.Blue;
                    }
                }

                Assert.True(
                    rimDiffPixels >= 80,
                    $"Expected distinct optical refraction rim pixels when enabled vs disabled, got {rimDiffPixels}.");
                Assert.True(
                    enabledTopLum > disabledTopLum,
                    $"Expected refraction rim to brighten top glass bevel (enabled={enabledTopLum}, disabled={disabledTopLum}).");
            }
        }
        finally
        {
            MacConfig.LiquidGlassRefractionEnabled = prevEnabled;
            MacConfig.LiquidGlassRefractionStrength = prevStrength;
        }
    }

    // -------------------------------------------------------------------------
    // 9. MacConfig: LiquidGlassRefraction, PreferredSubpixelGeometry, DpiScaleChanged & ResetDefaults
    // -------------------------------------------------------------------------

    [Fact]
    public void MacConfig_V06RC3OpticalSubpixelAndDpiProperties_ClampValidateNotifyAndReset()
    {
        bool prevEnabled = MacConfig.LiquidGlassRefractionEnabled;
        float prevStrength = MacConfig.LiquidGlassRefractionStrength;
        MacSubpixelGeometry prevGeometry = MacConfig.PreferredSubpixelGeometry;

        var received = new List<(float OldScale, float NewScale)>();
        void GoodHandler(float oldScale, float newScale) => received.Add((oldScale, newScale));
        void ThrowingHandler(float _, float __) => throw new InvalidOperationException("Simulated subscriber failure.");

        MacConfig.DpiScaleChanged += ThrowingHandler;
        MacConfig.DpiScaleChanged += GoodHandler;

        try
        {
            Assert.True(MacConfig.LiquidGlassRefractionEnabled);
            Assert.InRange(MacConfig.LiquidGlassRefractionStrength, 0.34f, 0.36f);
            Assert.Equal(MacSubpixelGeometry.Auto, MacConfig.PreferredSubpixelGeometry);

            MacConfig.LiquidGlassRefractionEnabled = false;
            Assert.False(MacConfig.LiquidGlassRefractionEnabled);

            // Clamping and non-finite guards on LiquidGlassRefractionStrength.
            MacConfig.LiquidGlassRefractionStrength = -2f;
            Assert.Equal(0f, MacConfig.LiquidGlassRefractionStrength);
            MacConfig.LiquidGlassRefractionStrength = 5f;
            Assert.Equal(1f, MacConfig.LiquidGlassRefractionStrength);
            MacConfig.LiquidGlassRefractionStrength = 0.62f;
            Assert.InRange(MacConfig.LiquidGlassRefractionStrength, 0.619f, 0.621f);
            MacConfig.LiquidGlassRefractionStrength = float.NaN;
            MacConfig.LiquidGlassRefractionStrength = float.PositiveInfinity;
            MacConfig.LiquidGlassRefractionStrength = float.NegativeInfinity;
            Assert.InRange(MacConfig.LiquidGlassRefractionStrength, 0.619f, 0.621f);

            // PreferredSubpixelGeometry round-trips all enum values.
            MacSubpixelGeometry[] modes =
            {
                MacSubpixelGeometry.Unknown,
                MacSubpixelGeometry.RgbHorizontal,
                MacSubpixelGeometry.BgrHorizontal,
                MacSubpixelGeometry.RgbVertical,
                MacSubpixelGeometry.BgrVertical,
                MacSubpixelGeometry.Auto
            };
            for (int i = 0; i < modes.Length; i++)
            {
                MacConfig.PreferredSubpixelGeometry = modes[i];
                Assert.Equal(modes[i], MacConfig.PreferredSubpixelGeometry);
            }

            // Invalid or sub-threshold DPI notifications are ignored.
            MacConfig.NotifyDpiScaleChanged(float.NaN, 2f);
            MacConfig.NotifyDpiScaleChanged(1f, float.PositiveInfinity);
            MacConfig.NotifyDpiScaleChanged(0f, 2f);
            MacConfig.NotifyDpiScaleChanged(1f, -1f);
            MacConfig.NotifyDpiScaleChanged(1f, 1.005f);
            Assert.Empty(received);

            // Valid DPI notification isolates ThrowingHandler and delivers to GoodHandler.
            MacConfig.NotifyDpiScaleChanged(1f, 2f);
            Assert.Single(received);
            Assert.Equal((1f, 2f), received[0]);

            // ResetDefaults restores all V0.6-RC3 defaults.
            MacConfig.LiquidGlassRefractionEnabled = false;
            MacConfig.LiquidGlassRefractionStrength = 0.9f;
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.BgrVertical;
            MacConfig.ResetDefaults();

            Assert.True(MacConfig.LiquidGlassRefractionEnabled);
            Assert.InRange(MacConfig.LiquidGlassRefractionStrength, 0.34f, 0.36f);
            Assert.Equal(MacSubpixelGeometry.Auto, MacConfig.PreferredSubpixelGeometry);
        }
        finally
        {
            MacConfig.DpiScaleChanged -= ThrowingHandler;
            MacConfig.DpiScaleChanged -= GoodHandler;
            MacConfig.LiquidGlassRefractionEnabled = prevEnabled;
            MacConfig.LiquidGlassRefractionStrength = prevStrength;
            MacConfig.PreferredSubpixelGeometry = prevGeometry;
        }
    }

    // -------------------------------------------------------------------------
    // 10. Dynamic DPI Invalidation: MacConfig.NotifyDpiScaleChanged -> SkiaResourceCaches
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaResourceCaches_DynamicDpiChange_IncrementsInvalidationCountAndClearsCaches()
    {
        // Calling EnsureDpiListenerRegistered repeatedly must remain idempotent (only 1 invalidation per event).
        SkiaResourceCaches.EnsureDpiListenerRegistered();
        SkiaResourceCaches.EnsureDpiListenerRegistered();

        // Populate every DPI-sensitive shared cache.
        var shadow = new MacBoxShadow(0f, 4f, 12f, 0f, MacColor.FromArgb(120, 0, 0, 0));
        Assert.True(SkiaShadowBitmapCache.Shared.TryAcquireNineSliceShadow(
            new MacCornerRadius(10f), shadow, squircle: true, dpiScale: 1f, out SkiaShadowBitmapCache.ShadowBitmapLease shadowLease, out _, out _));
        shadowLease.Dispose();

        _ = SkiaFontCache.Shared.GetMetrics(SKTypeface.Default, 14f);

        Assert.True(SkiaResourceCaches.SharedGradientShaderCache.TryAcquireLinear(
            new MacRect(0f, 0f, 100f, 40f),
            MacLinearGradientBrush.Horizontal(MacColor.Black, MacColor.White),
            out GradientShaderLease gradLease));
        gradLease.Dispose();

        _ = SkiaTextMeasurer.Shared.Measure("Dynamic DPI invalidation test", new MacTextStyle("Segoe UI", 14f), 220f);

        Assert.True(SkiaShadowBitmapCache.Shared.NineSliceEntryCount > 0);
        Assert.True(SkiaFontCache.Shared.EntryCount > 0);
        Assert.True(SkiaResourceCaches.SharedGradientShaderCache.Count > 0);
        Assert.True(SkiaTextMeasurer.Shared.LayoutCacheCount > 0);
        Assert.True(SkiaTextMeasurer.Shared.MeasureCacheCount > 0);

        long beforeCount = SkiaResourceCaches.DpiInvalidationCount;
        MacConfig.NotifyDpiScaleChanged(1f, 2f);

        Assert.Equal(beforeCount + 1L, SkiaResourceCaches.DpiInvalidationCount);
        Assert.Equal(0, SkiaShadowBitmapCache.Shared.NineSliceEntryCount);
        Assert.Equal(0, SkiaShadowBitmapCache.Shared.EntryCount);
        Assert.Equal(0, SkiaFontCache.Shared.EntryCount);
        Assert.Equal(0, SkiaResourceCaches.SharedGradientShaderCache.Count);
        Assert.Equal(0, SkiaTextMeasurer.Shared.LayoutCacheCount);
        Assert.Equal(0, SkiaTextMeasurer.Shared.MeasureCacheCount);

        // Direct invalid / sub-threshold OnDpiScaleChanged calls are no-ops.
        SkiaResourceCaches.OnDpiScaleChanged(float.NaN, 2f);
        SkiaResourceCaches.OnDpiScaleChanged(0f, 2f);
        SkiaResourceCaches.OnDpiScaleChanged(1.5f, 1.501f);
        Assert.Equal(beforeCount + 1L, SkiaResourceCaches.DpiInvalidationCount);
    }

    // -------------------------------------------------------------------------
    // 11. SkiaSurfaceHost: ResolveEffectivePixelGeometry (Per-Pixel Alpha, Overrides & Detector)
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaSurfaceHost_ResolveEffectivePixelGeometry_HonorsPerPixelAlphaOverridesAndDetector()
    {
        MacSubpixelGeometry prevGeometry = MacConfig.PreferredSubpixelGeometry;
        Func<SKPixelGeometry>? prevDetector = SkiaSurfaceHost.PlatformPixelGeometryDetector;

        try
        {
            int detectorCalls = 0;
            SkiaSurfaceHost.PlatformPixelGeometryDetector = () =>
            {
                detectorCalls++;
                return SKPixelGeometry.BgrHorizontal;
            };

            // 1. Per-pixel alpha ALWAYS forces Unknown regardless of Auto or explicit overrides.
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.Auto;
            Assert.Equal(SKPixelGeometry.Unknown, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: true));
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.RgbHorizontal;
            Assert.Equal(SKPixelGeometry.Unknown, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: true));
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.BgrHorizontal;
            Assert.Equal(SKPixelGeometry.Unknown, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: true));
            Assert.Equal(0, detectorCalls);

            // 2. Explicit MacConfig.PreferredSubpixelGeometry overrides bypass PlatformPixelGeometryDetector.
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.RgbHorizontal;
            Assert.Equal(SKPixelGeometry.RgbHorizontal, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: false));
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.BgrHorizontal;
            Assert.Equal(SKPixelGeometry.BgrHorizontal, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: false));
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.RgbVertical;
            Assert.Equal(SKPixelGeometry.RgbVertical, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: false));
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.BgrVertical;
            Assert.Equal(SKPixelGeometry.BgrVertical, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: false));
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.Unknown;
            Assert.Equal(SKPixelGeometry.Unknown, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: false));
            Assert.Equal(0, detectorCalls);

            // 3. Auto mode invokes PlatformPixelGeometryDetector and returns detected geometry.
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.Auto;
            Assert.Equal(SKPixelGeometry.BgrHorizontal, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: false));
            Assert.Equal(1, detectorCalls);

            // 4. Null detector or throwing detector falls back safely to RgbHorizontal.
            SkiaSurfaceHost.PlatformPixelGeometryDetector = null;
            Assert.Equal(SKPixelGeometry.RgbHorizontal, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: false));

            SkiaSurfaceHost.PlatformPixelGeometryDetector = () => throw new InvalidOperationException("Simulated OS query failure.");
            Assert.Equal(SKPixelGeometry.RgbHorizontal, SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: false));
        }
        finally
        {
            MacConfig.PreferredSubpixelGeometry = prevGeometry;
            SkiaSurfaceHost.PlatformPixelGeometryDetector = prevDetector;
        }
    }

    // -------------------------------------------------------------------------
    // 12. SkiaSurfaceHost: ActivePixelGeometry & CurrentDpiScale Dynamic Updates
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaSurfaceHost_ActivePixelGeometryAndDpiScale_TrackDynamicUpdates()
    {
        MacSubpixelGeometry prevGeometry = MacConfig.PreferredSubpixelGeometry;
        Func<SKPixelGeometry>? prevDetector = SkiaSurfaceHost.PlatformPixelGeometryDetector;

        try
        {
            MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.BgrHorizontal;
            using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(160, 100);

            Assert.Equal(SKPixelGeometry.BgrHorizontal, host.ActivePixelGeometry);
            Assert.Equal(1f, host.CurrentDpiScale);

            // Switching to per-pixel alpha drops pixel geometry to Unknown to avoid color fringing.
            host.SetRequiresPerPixelAlpha(true);
            Assert.True(host.RequiresPerPixelAlpha);
            Assert.Equal(SKPixelGeometry.Unknown, host.ActivePixelGeometry);

            host.SetRequiresPerPixelAlpha(false);
            Assert.False(host.RequiresPerPixelAlpha);
            Assert.Equal(SKPixelGeometry.BgrHorizontal, host.ActivePixelGeometry);

            // Sub-threshold and invalid DPI changes are ignored.
            long beforeDpi = SkiaResourceCaches.DpiInvalidationCount;
            host.NotifyDpiScaleChanged(1.01f);
            host.NotifyDpiScaleChanged(float.NaN);
            host.NotifyDpiScaleChanged(0f);
            Assert.Equal(1f, host.CurrentDpiScale);
            Assert.Equal(beforeDpi, SkiaResourceCaches.DpiInvalidationCount);

            // Real DPI scale change updates CurrentDpiScale and triggers cache invalidation.
            host.NotifyDpiScaleChanged(2f);
            Assert.Equal(2f, host.CurrentDpiScale);
            Assert.True(SkiaResourceCaches.DpiInvalidationCount > beforeDpi);
        }
        finally
        {
            MacConfig.PreferredSubpixelGeometry = prevGeometry;
            SkiaSurfaceHost.PlatformPixelGeometryDetector = prevDetector;
        }
    }

    // -------------------------------------------------------------------------
    // 13. MacGenieEffectRenderer: Multi-Frame & Multi-Threaded Render Stability
    // -------------------------------------------------------------------------

    [Fact]
    public void MacGenieEffectRenderer_MultiFrameAndConcurrentThreads_RendersCleanlyWithoutExceptions()
    {
        using SKBitmap snapshot = CreateWindowSnapshotBitmap(160, 110);
        MacGenieGeometry geometry = MacGenieMeshCalculator.ComputeOverlayGeometry(
            new MacRect(100f, 80f, 160f, 110f),
            new MacRect(150f, 240f, 48f, 16f),
            MacDockEdge.Bottom,
            padding: 12f);

        int overlayW = Math.Max(1, (int)Math.Ceiling(geometry.OverlayBounds.Width));
        int overlayH = Math.Max(1, (int)Math.Ceiling(geometry.OverlayBounds.Height));

        MacWindowMinimizeEffect[] effects =
        {
            MacWindowMinimizeEffect.Genie,
            MacWindowMinimizeEffect.Scale,
            MacWindowMinimizeEffect.FadeSlide,
            MacWindowMinimizeEffect.Suck,
            MacWindowMinimizeEffect.FlipCollapse
        };
        float[] progresses = { 0f, 0.25f, 0.5f, 0.75f, 0.95f };

        // Sequential multi-frame verification via both static API and reusable MacGenieRenderSession.
        using (var target = new SKBitmap(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul))
        using (var session = new MacGenieRenderSession())
        {
            for (int e = 0; e < effects.Length; e++)
            {
                for (int p = 0; p < progresses.Length; p++)
                {
                    MacGenieEffectRenderer.RenderFrameToBitmap(
                        target, snapshot, geometry, effects[e], progresses[p], cols: 16, rows: 20, drawShadow: true);

                    if (progresses[p] <= 0.5f)
                    {
                        int opaquePixels = CountPixelsMatching(target, 0, 0, overlayW, overlayH, px => px.Alpha > 20);
                        Assert.True(
                            opaquePixels > 50,
                            $"Expected visible warped pixels for {effects[e]} at progress {progresses[p]}, found {opaquePixels}.");
                    }

                    session.RenderFrameToBitmap(
                        target, snapshot, geometry, effects[e], progresses[p], cols: 16, rows: 20, drawShadow: true);
                }
            }
        }

        // Concurrent 6-thread multi-frame render stress without [ThreadStatic] leaks or exceptions.
        const int threadCount = 6;
        const int framesPerThread = 15;
        using var startGate = new ManualResetEventSlim(false);
        var errors = new ConcurrentQueue<Exception>();
        int nonEmptyThreadRenders = 0;
        var threads = new Thread[threadCount];

        for (int t = 0; t < threadCount; t++)
        {
            int threadId = t;
            threads[t] = new Thread(() =>
            {
                try
                {
                    using SKBitmap localSnapshot = CreateWindowSnapshotBitmap(128, 96);
                    using SKImage? localImage = SKImage.FromBitmap(localSnapshot);
                    if (localImage is null)
                    {
                        throw new InvalidOperationException("SKImage.FromBitmap returned null.");
                    }

                    using var localTarget = new SKBitmap(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul);

                    startGate.Wait();

                    int localVisible = 0;
                    for (int f = 0; f < framesPerThread; f++)
                    {
                        MacWindowMinimizeEffect effect = effects[(threadId + f) % effects.Length];
                        float progress = (f / (float)framesPerThread) * 0.85f;
                        MacGenieEffectRenderer.RenderFrameToBitmap(
                            localTarget,
                            localImage,
                            geometry,
                            effect,
                            progress,
                            cols: 14,
                            rows: 18,
                            drawShadow: (f & 1) == 0);

                        if (CountPixelsMatching(localTarget, 0, 0, overlayW, overlayH, px => px.Alpha > 15) > 20)
                        {
                            localVisible++;
                        }
                    }

                    if (localVisible > 0)
                    {
                        Interlocked.Increment(ref nonEmptyThreadRenders);
                    }
                }
                catch (Exception ex)
                {
                    errors.Enqueue(ex);
                }
            });
            threads[t].Start();
        }

        startGate.Set();
        for (int t = 0; t < threadCount; t++)
        {
            threads[t].Join();
        }

        Assert.Empty(errors);
        Assert.Equal(threadCount, nonEmptyThreadRenders);

        // Pool release followed by fresh render must succeed cleanly.
        MacGenieEffectRenderer.ReleaseCachedResources();
        using (var postReleaseTarget = new SKBitmap(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul))
        {
            MacGenieEffectRenderer.RenderFrameToBitmap(
                postReleaseTarget, snapshot, geometry, MacWindowMinimizeEffect.Genie, 0.35f);
            int visible = CountPixelsMatching(postReleaseTarget, 0, 0, overlayW, overlayH, px => px.Alpha > 20);
            Assert.True(visible > 50);
        }
    }

    // -------------------------------------------------------------------------
    // 14. MacTextArea: 200-Line Document Cached Layout Stability & Viewport Culling
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextArea_200LineDocument_KeepsLayoutRebuildCountConstantAcrossRendersAndScrolls()
    {
        var sb = new StringBuilder(16384);
        for (int i = 1; i <= 200; i++)
        {
            if (i > 1)
            {
                sb.Append('\n');
            }

            sb.Append("Line ");
            sb.Append(i);
            sb.Append(": MacUI.Sharp cached wrapped layout and viewport culling benchmark paragraph for stable 120fps scrolling.");
        }

        var area = new MacTextArea
        {
            Width = 420f,
            Height = 200f,
            WordWrap = true,
            ShowLineNumbers = true,
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass),
            Text = sb.ToString()
        };

        var viewportSize = new MacSize(420f, 200f);
        var viewportRect = new MacRect(0f, 0f, 420f, 200f);

        area.Measure(viewportSize);
        area.Arrange(viewportRect);
        var initialCanvas = new RecordingCanvas();
        area.Render(initialCanvas);

        long baselineRebuilds = area.CachedLayoutRebuildCount;
        Assert.True(baselineRebuilds >= 1L);
        Assert.Equal(200, area.LineCount);

        // Repeated Measure/Arrange/Render at the same width and across scroll positions must NOT rebuild layout.
        float[] scrollOffsets = { 0f, 240f, 960f, 1800f, 0f };
        for (int i = 0; i < scrollOffsets.Length; i++)
        {
            area.ScrollOffsetY = scrollOffsets[i];
            area.Measure(viewportSize);
            area.Arrange(viewportRect);

            var frameCanvas = new RecordingCanvas();
            area.Render(frameCanvas);
            Assert.Equal(0, frameCanvas.SaveDepth);

            int textDrawCalls = frameCanvas.CountCommands(nameof(IMacCanvas.DrawText));
            Assert.True(textDrawCalls > 0, "Expected visible lines to be drawn.");
            Assert.True(
                textDrawCalls < 80,
                $"Expected viewport culling to render only visible lines (< 80 DrawText calls for 200-line doc), got {textDrawCalls}.");
        }

        Assert.Equal(baselineRebuilds, area.CachedLayoutRebuildCount);

        // Changing width forces exactly a layout rebuild.
        area.Width = 260f;
        area.Measure(new MacSize(260f, 200f));
        area.Arrange(new MacRect(0f, 0f, 260f, 200f));
        area.Render(new RecordingCanvas());
        long afterWidthChange = area.CachedLayoutRebuildCount;
        Assert.True(afterWidthChange > baselineRebuilds);

        // Mutating text forces another layout rebuild.
        area.Text = area.Text + "\nLine 201: freshly appended line.";
        area.Render(new RecordingCanvas());
        Assert.True(area.CachedLayoutRebuildCount > afterWidthChange);
    }

    // -------------------------------------------------------------------------
    // 15. MacMarkdownView: 200-Block Document Cached Layout Stability & Viewport Culling
    // -------------------------------------------------------------------------

    [Fact]
    public void MacMarkdownView_200BlockDocument_KeepsLayoutRebuildCountConstantAcrossRendersAndScrolls()
    {
        var md = new StringBuilder(32768);
        for (int i = 1; i <= 50; i++)
        {
            md.Append("## Section ").Append(i).Append(" — Skia Performance\n\n");
            md.Append("Paragraph ").Append(i).Append(" with **bold**, *italic*, and `cached_layout()` spans for viewport culling.\n\n");
            md.Append("> Blockquote ").Append(i).Append(" confirming zero redundant layout rebuilds while scrolling.\n\n");
            md.Append("- Bullet item A").Append(i).Append("\n- Bullet item B").Append(i).Append("\n\n");
        }

        var view = new MacMarkdownView(md.ToString())
        {
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass)
        };

        Assert.True(view.Blocks.Count >= 200, $"Expected >= 200 parsed Markdown blocks, got {view.Blocks.Count}.");

        var viewportSize = new MacSize(520f, 260f);
        var viewportRect = new MacRect(0f, 0f, 520f, 260f);

        view.Measure(viewportSize);
        view.Arrange(viewportRect);
        var firstCanvas = new RecordingCanvas();
        view.Render(firstCanvas);

        long baselineRebuilds = view.LayoutRebuildCount;
        Assert.Equal(1L, baselineRebuilds);
        Assert.True(view.MaxScrollOffsetY > 1000f);

        // Repeated Measure/Arrange/Render and scrolling across document positions keep LayoutRebuildCount constant.
        float[] scrollTargets = { 0f, 450f, 1600f, 3200f, 0f };
        for (int i = 0; i < scrollTargets.Length; i++)
        {
            view.ScrollTo(scrollTargets[i]);
            view.Measure(viewportSize);
            view.Arrange(viewportRect);

            var frameCanvas = new RecordingCanvas();
            view.Render(frameCanvas);
            Assert.Equal(0, frameCanvas.SaveDepth);

            int textDrawCalls = frameCanvas.CountCommands(nameof(IMacCanvas.DrawText));
            Assert.True(textDrawCalls > 0);
            Assert.True(
                textDrawCalls < 100,
                $"Expected viewport culling to skip offscreen blocks (< 100 DrawText calls for 200-block doc), got {textDrawCalls}.");
        }

        Assert.Equal(baselineRebuilds, view.LayoutRebuildCount);

        // Changing width increments LayoutRebuildCount.
        view.Measure(new MacSize(360f, 260f));
        view.Arrange(new MacRect(0f, 0f, 360f, 260f));
        view.Render(new RecordingCanvas());
        long afterWidthChange = view.LayoutRebuildCount;
        Assert.Equal(baselineRebuilds + 1L, afterWidthChange);

        // Changing Markdown increments LayoutRebuildCount again.
        view.Markdown = view.Markdown + "\n\n### Appended Section\nUpdated Markdown content.";
        view.Measure(new MacSize(360f, 260f));
        view.Arrange(new MacRect(0f, 0f, 360f, 260f));
        view.Render(new RecordingCanvas());
        Assert.True(view.LayoutRebuildCount > afterWidthChange);
    }

    // -------------------------------------------------------------------------
    // 16. SquirclePathBuilder: BuildInto Matches CreateSquircle Geometry & Pixels
    // -------------------------------------------------------------------------

    [Fact]
    public void SquirclePathBuilder_BuildInto_MatchesCreateSquircleGeometryAndPixels()
    {
        Assert.Throws<ArgumentNullException>(() =>
            SquirclePathBuilder.BuildInto(null!, SKRect.Create(0f, 0f, 100f, 50f), new MacCornerRadius(12f)));

        var cases = new (SKRect Rect, MacCornerRadius Radius, float Smoothing)[]
        {
            (SKRect.Create(12f, 14f, 180f, 104f), new MacCornerRadius(18f), SquirclePathBuilder.DefaultSmoothing),
            (SKRect.Create(20f, 10f, 160f, 96f), new MacCornerRadius(24f, 8f, 16f, 0f), SquirclePathBuilder.DefaultSmoothing),
            (SKRect.Create(16f, 16f, 140f, 80f), new MacCornerRadius(0f), SquirclePathBuilder.DefaultSmoothing),
            (SKRect.Create(18f, 32f, 150f, 32f), new MacCornerRadius(999f), SquirclePathBuilder.DefaultSmoothing),
            (SKRect.Create(12f, 12f, 160f, 90f), new MacCornerRadius(16f), 0.35f),
            (SKRect.Create(0f, 0f, 0f, 50f), new MacCornerRadius(12f), SquirclePathBuilder.DefaultSmoothing)
        };

        // Reuse the exact same SKPath across every case to confirm BuildInto rewinds prior geometry cleanly.
        using var reusable = new SKPath();
        reusable.AddRect(SKRect.Create(0f, 0f, 999f, 999f));

        for (int i = 0; i < cases.Length; i++)
        {
            SKRect rect = cases[i].Rect;
            MacCornerRadius radius = cases[i].Radius;
            float smoothing = cases[i].Smoothing;

            using SKPath created = SquirclePathBuilder.CreateSquircle(rect, radius, smoothing);
            SKPath returned = Math.Abs(smoothing - SquirclePathBuilder.DefaultSmoothing) < 0.0001f
                ? SquirclePathBuilder.BuildInto(reusable, rect, radius)
                : SquirclePathBuilder.BuildInto(reusable, rect, radius, smoothing);

            Assert.Same(reusable, returned);
            Assert.Equal(created.IsEmpty, reusable.IsEmpty);
            Assert.Equal(created.PointCount, reusable.PointCount);
            Assert.Equal(created.Bounds, reusable.Bounds);

            byte[] createdPixels = RasterizePathToBgra(220, 140, created);
            byte[] builtIntoPixels = RasterizePathToBgra(220, 140, reusable);
            Assert.Equal(createdPixels, builtIntoPixels);
        }

        // Also verify uniform float radius BuildInto overload matches CreateSquircle.
        SKRect uniformRect = SKRect.Create(14f, 18f, 170f, 92f);
        using SKPath createdUniform = SquirclePathBuilder.CreateSquircle(uniformRect, 20f);
        SKPath builtUniform = SquirclePathBuilder.BuildInto(reusable, uniformRect, 20f);
        Assert.Same(reusable, builtUniform);
        Assert.Equal(createdUniform.PointCount, reusable.PointCount);
        Assert.Equal(RasterizePathToBgra(220, 140, createdUniform), RasterizePathToBgra(220, 140, reusable));
    }

    // -------------------------------------------------------------------------
    // 17. SkiaHarfBuzzTextShaper: Cache Hit/Miss, ClearCache & ResetCacheStatistics
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaHarfBuzzTextShaper_CacheHitMissClearAndReset_TracksDeterministicMetrics()
    {
        using var shaper = new SkiaHarfBuzzTextShaper();
        var style = new MacTextStyle("Segoe UI", 14f)
        {
            OpenTypeFeatures = "liga,kern"
        };

        const string mixedText = "Hello مرحبا 123 👨‍👩‍👧‍👦 => fi";

        MacTextShapingResult first = shaper.Shape(mixedText, style);
        Assert.True(first.AdvanceWidth > 0f);
        Assert.True(first.GlyphCount > 0);
        Assert.True(first.ContainsRtl);
        Assert.True(first.HasComplexEmoji);
        Assert.Equal(1L, shaper.CacheMissCount);
        Assert.Equal(0L, shaper.CacheHitCount);
        Assert.Equal(1, shaper.CachedShapedRunCount);

        MacTextShapingResult second = shaper.Shape(mixedText, style);
        Assert.Equal(first.AdvanceWidth, second.AdvanceWidth);
        Assert.Equal(first.GlyphCount, second.GlyphCount);
        Assert.Equal(1L, shaper.CacheHitCount);
        Assert.Equal(1L, shaper.CacheMissCount);

        shaper.ClearCache();
        Assert.Equal(0, shaper.CachedShapedRunCount);

        MacTextShapingResult third = shaper.Shape(mixedText, style);
        Assert.Equal(first.AdvanceWidth, third.AdvanceWidth);
        Assert.Equal(first.GlyphCount, third.GlyphCount);
        Assert.Equal(2L, shaper.CacheMissCount);

        shaper.ResetCacheStatistics();
        Assert.Equal(0L, shaper.CacheHitCount);
        Assert.Equal(0L, shaper.CacheMissCount);
    }

    // -------------------------------------------------------------------------
    // 18. SkiaHarfBuzzTextShaper: Concurrent 8-Thread Shaping With Pooled HarfBuzz Buffers
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaHarfBuzzTextShaper_Concurrent8Threads_MixedArabicLatinEmoji_DeterministicWithCacheHits()
    {
        using var shaper = new SkiaHarfBuzzTextShaper();
        var style = new MacTextStyle("Segoe UI", 14f)
        {
            OpenTypeFeatures = "liga,calt"
        };

        string[] sharedSamples =
        {
            "Hello مرحبا بالعالم 2026",
            "שלום World 12345",
            "Family 👨‍👩‍👧‍👦 and Wave 👋🏽 Emoji",
            "Ligatures => !== === -> fi fl",
            "Accents cafe\u0301 re\u0301sume\u0301",
            "Mixed العربية + English + 🚀✨"
        };

        // Compute deterministic sequential reference baseline, then clear cache so threads race on cold + warm entries.
        var baseline = new MacTextShapingResult[sharedSamples.Length];
        for (int i = 0; i < sharedSamples.Length; i++)
        {
            baseline[i] = shaper.Shape(sharedSamples[i], style);
            Assert.True(baseline[i].AdvanceWidth > 0f);
            Assert.True(baseline[i].GlyphCount > 0);
        }

        shaper.ClearCache();
        shaper.ResetCacheStatistics();

        const int threadCount = 8;
        const int iterationsPerThread = 25;
        using var startGate = new ManualResetEventSlim(false);
        var errors = new ConcurrentQueue<Exception>();
        var threads = new Thread[threadCount];

        for (int t = 0; t < threadCount; t++)
        {
            int threadId = t;
            threads[t] = new Thread(() =>
            {
                try
                {
                    startGate.Wait();

                    for (int iter = 0; iter < iterationsPerThread; iter++)
                    {
                        for (int s = 0; s < sharedSamples.Length; s++)
                        {
                            MacTextShapingResult result = shaper.Shape(sharedSamples[s], style);
                            MacTextShapingResult expected = baseline[s];
                            if (Math.Abs(result.AdvanceWidth - expected.AdvanceWidth) > 0.01f ||
                                result.GlyphCount != expected.GlyphCount ||
                                result.ContainsRtl != expected.ContainsRtl ||
                                result.HasComplexEmoji != expected.HasComplexEmoji)
                            {
                                throw new InvalidOperationException(
                                    $"Non-deterministic shaping on thread {threadId} sample {s}: " +
                                    $"expected ({expected.AdvanceWidth}, {expected.GlyphCount}), " +
                                    $"actual ({result.AdvanceWidth}, {result.GlyphCount}).");
                            }
                        }

                        // Exercise cold concurrent buffer-pool rentals across all 8 threads simultaneously.
                        string uniqueRun = $"مرحبا T{threadId}-I{iter} 👨‍👩‍👧‍👦 =>";
                        MacTextShapingResult uniqueResult = shaper.Shape(uniqueRun, style);
                        if (uniqueResult.AdvanceWidth <= 0f || uniqueResult.GlyphCount <= 0)
                        {
                            throw new InvalidOperationException(
                                $"Invalid concurrent shaping output for unique run '{uniqueRun}'.");
                        }
                    }
                }
                catch (Exception ex)
                {
                    errors.Enqueue(ex);
                }
            });
            threads[t].Start();
        }

        startGate.Set();
        for (int t = 0; t < threadCount; t++)
        {
            threads[t].Join();
        }

        Assert.Empty(errors);
        Assert.True(
            shaper.CacheHitCount >= 100L,
            $"Expected substantial concurrent HarfBuzz shaping cache hits, got {shaper.CacheHitCount}.");
        Assert.True(shaper.CacheMissCount > 0L);
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static string BuildLongParagraph(int targetLength)
    {
        const string segment =
            "MacUI.Sharp delivers native-feel Apple macOS desktop rendering across Windows and Linux with incremental O(N) text layout caching and crisp HiDPI typography. ";
        var sb = new StringBuilder(targetLength + segment.Length);
        int index = 1;
        while (sb.Length < targetLength)
        {
            sb.Append('[').Append(index++).Append("] ").Append(segment);
        }

        return sb.ToString();
    }

    private static void AssertCardHasShadowBelow(SKBitmap bitmap, MacRect card, string label)
    {
        int startX = (int)Math.Floor(card.Left + 16f);
        int width = Math.Max(1, (int)Math.Floor(card.Width - 32f));
        int startY = (int)Math.Ceiling(card.Bottom + 2f);
        int height = 14;

        int shadowPixels = CountPixelsMatching(
            bitmap,
            startX,
            startY,
            width,
            height,
            px => px.Red < 245 && px.Green < 245 && px.Blue < 245);

        Assert.True(
            shadowPixels > width * 2,
            $"Expected crisp non-empty 9-slice shadow pixels below {label}, found {shadowPixels}.");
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

    private static SKBitmap CreateWindowSnapshotBitmap(int width, int height)
    {
        var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(28, 122, 240, 255));
        using var paint = new SKPaint { Color = new SKColor(245, 248, 255, 255), IsAntialias = true };
        canvas.DrawRoundRect(SKRect.Create(12f, 12f, width - 24f, height - 24f), 10f, 10f, paint);
        canvas.Flush();
        return bitmap;
    }

    private static byte[] RasterizePathToBgra(int width, int height, SKPath path)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(info);
        Assert.NotNull(surface);

        SKCanvas canvas = surface!.Canvas;
        canvas.Clear(SKColors.Transparent);
        using (var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(20, 110, 240, 255)
        })
        {
            canvas.DrawPath(path, paint);
        }

        canvas.Flush();
        using SKImage? snapshot = surface.Snapshot();
        Assert.NotNull(snapshot);
        using SKBitmap? bitmap = SKBitmap.FromImage(snapshot!);
        Assert.NotNull(bitmap);
        return bitmap!.Bytes;
    }
}

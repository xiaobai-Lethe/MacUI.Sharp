using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.Skia;

public sealed class SkiaCacheAndTextMeasurerTests
{
    [Fact]
    public void SquirclePathCache_TracksHitsMisses_QuantizesBuckets_AndClears()
    {
        using var cache = new SquirclePathCache(maxEntries: 16);
        Assert.Equal(0, cache.EntryCount);
        Assert.Equal(0L, cache.CacheHits);
        Assert.Equal(0L, cache.CacheMisses);

        var rectA = SKRect.Create(10f, 20f, 200f, 120f);
        var radius = new MacCornerRadius(16f);

        int pointCountA = 0;
        cache.WithOriginPath(rectA, radius, path =>
        {
            Assert.False(path.IsEmpty);
            Assert.InRange(path.Bounds.Left, -0.5f, 0.5f);
            Assert.InRange(path.Bounds.Top, -0.5f, 0.5f);
            Assert.InRange(path.Bounds.Right, 199.5f, 200.5f);
            Assert.InRange(path.Bounds.Bottom, 119.5f, 120.5f);
            pointCountA = path.PointCount;
        });

        Assert.True(pointCountA >= 8);
        Assert.Equal(1, cache.EntryCount);
        Assert.Equal(0L, cache.CacheHits);
        Assert.Equal(1L, cache.CacheMisses);

        // Same dimensions at a completely different position must hit origin-normalized cache.
        var rectB = SKRect.Create(340f, 85f, 200f, 120f);
        cache.WithOriginPath(rectB, radius, path => Assert.Equal(pointCountA, path.PointCount));
        Assert.Equal(1, cache.EntryCount);
        Assert.Equal(1L, cache.CacheHits);
        Assert.Equal(1L, cache.CacheMisses);

        // Sub-0.25 DIP jitter falls into the same quantized bucket and hits cache.
        var rectJitter = SKRect.Create(0f, 0f, 200.08f, 119.94f);
        var radiusJitter = new MacCornerRadius(16.05f);
        cache.WithOriginPath(rectJitter, radiusJitter, path => Assert.Equal(pointCountA, path.PointCount));
        Assert.Equal(1, cache.EntryCount);
        Assert.Equal(2L, cache.CacheHits);
        Assert.Equal(1L, cache.CacheMisses);

        // Oversized pill radii normalize to the same half-height radius and share a cache entry.
        var pillRect = SKRect.Create(0f, 0f, 80f, 24f);
        using (SKPath pill1 = cache.CreateTranslatedCopy(pillRect, new MacCornerRadius(12f)))
        using (SKPath pill2 = cache.CreateTranslatedCopy(pillRect, new MacCornerRadius(999f)))
        {
            Assert.False(pill1.IsEmpty);
            Assert.Equal(pill1.PointCount, pill2.PointCount);
        }

        Assert.Equal(2, cache.EntryCount);
        Assert.Equal(3L, cache.CacheHits);
        Assert.Equal(2L, cache.CacheMisses);

        // Distinct quantized width causes a new cache miss.
        cache.WithOriginPath(SKRect.Create(0f, 0f, 200.5f, 120f), radius, path => Assert.False(path.IsEmpty));
        Assert.Equal(3, cache.EntryCount);
        Assert.Equal(3L, cache.CacheHits);
        Assert.Equal(3L, cache.CacheMisses);

        // Clearing releases entries; next lookup misses.
        cache.Clear();
        Assert.Equal(0, cache.EntryCount);
        cache.WithOriginPath(rectA, radius, path => Assert.False(path.IsEmpty));
        Assert.Equal(1, cache.EntryCount);
        Assert.Equal(4L, cache.CacheMisses);

        cache.ResetStatistics();
        Assert.Equal(0L, cache.CacheHits);
        Assert.Equal(0L, cache.CacheMisses);
    }

    [Fact]
    public void SquirclePathCache_LruEviction_MaintainsBoundedCapacity()
    {
        using var cache = new SquirclePathCache(maxEntries: 3);
        var radius = new MacCornerRadius(10f);

        var rectA = SKRect.Create(0f, 0f, 100f, 40f);
        var rectB = SKRect.Create(0f, 0f, 120f, 40f);
        var rectC = SKRect.Create(0f, 0f, 140f, 40f);
        var rectD = SKRect.Create(0f, 0f, 160f, 40f);

        using var scratch = new SKPath();
        cache.CopyTranslatedTo(rectA, radius, scratch);
        cache.CopyTranslatedTo(rectB, radius, scratch);
        cache.CopyTranslatedTo(rectC, radius, scratch);
        Assert.Equal(3, cache.EntryCount);
        Assert.Equal(3L, cache.CacheMisses);
        Assert.Equal(0L, cache.CacheHits);

        // Touch A so B becomes least-recently-used.
        cache.CopyTranslatedTo(rectA, radius, scratch);
        Assert.Equal(1L, cache.CacheHits);

        // Insert D -> must evict B while keeping A, C, D.
        cache.CopyTranslatedTo(rectD, radius, scratch);
        Assert.Equal(3, cache.EntryCount);
        Assert.Equal(4L, cache.CacheMisses);

        cache.CopyTranslatedTo(rectA, radius, scratch);
        cache.CopyTranslatedTo(rectC, radius, scratch);
        cache.CopyTranslatedTo(rectD, radius, scratch);
        Assert.Equal(4L, cache.CacheHits);
        Assert.Equal(4L, cache.CacheMisses);

        // B was evicted so looking it up again must miss.
        cache.CopyTranslatedTo(rectB, radius, scratch);
        Assert.Equal(5L, cache.CacheMisses);
        Assert.Equal(3, cache.EntryCount);

        // Stress capacity bound across many distinct geometries.
        for (int i = 0; i < 25; i++)
        {
            cache.CopyTranslatedTo(SKRect.Create(i * 2f, 0f, 50f + (i * 8f), 32f), radius, scratch);
            Assert.True(cache.EntryCount <= 3, $"Cache exceeded maxEntries=3 (actual {cache.EntryCount}).");
        }

        Assert.Equal(3, cache.EntryCount);
    }

    [Fact]
    public void SquirclePathCache_ProducesPixelIdenticalGeometryToSquirclePathBuilder()
    {
        const int surfaceW = 240;
        const int surfaceH = 160;
        var rect = SKRect.Create(24f, 18f, 180f, 112f);

        MacCornerRadius[] radiiCases =
        {
            new MacCornerRadius(20f),
            new MacCornerRadius(TopLeft: 24f, TopRight: 8f, BottomRight: 16f, BottomLeft: 0f)
        };

        using var cache = new SquirclePathCache(maxEntries: 16);
        using var scratch = new SKPath();

        for (int c = 0; c < radiiCases.Length; c++)
        {
            MacCornerRadius radius = radiiCases[c];

            byte[] directPixels = RenderSinglePathToPixels(surfaceW, surfaceH, () =>
                SquirclePathBuilder.CreateSquircle(rect, radius));

            byte[] cachedPixels = RenderWithScratchPathToPixels(surfaceW, surfaceH, path =>
                cache.CopyTranslatedTo(rect, radius, path));

            Assert.Equal(directPixels.Length, cachedPixels.Length);
            Assert.Equal(directPixels, cachedPixels);

            // Second draw hits cache and still produces identical pixels.
            byte[] cachedPixelsSecond = RenderWithScratchPathToPixels(surfaceW, surfaceH, path =>
            {
                cache.CopyTranslatedTo(rect, radius, scratch);
                path.AddPath(scratch);
            });

            Assert.Equal(directPixels, cachedPixelsSecond);
        }

        Assert.True(cache.CacheHits >= radiiCases.Length);

        // Verify SkiaMacCanvas reuses injected SquirclePathCache across DrawRoundRect calls.
        cache.ResetStatistics();
        cache.Clear();

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(260, 120);
        using (var canvas = new SkiaMacCanvas(host.Surface.Canvas, SkiaTypefaceCache.Shared, SkiaImageCache.Shared, cache))
        {
            canvas.Clear(MacColor.White);
            var brush = MacLinearGradientBrush.Vertical(MacColor.FromHex("#0A84FF"), MacColor.FromHex("#005FCC"));
            var border = MacColor.FromHex("#004999");

            canvas.DrawRoundRect(new MacRect(10f, 16f, 110f, 36f), new MacCornerRadius(10f), brush, border, 1f, squircle: true);
            canvas.DrawRoundRect(new MacRect(136f, 16f, 110f, 36f), new MacCornerRadius(10f), brush, border, 1f, squircle: true);
        }

        Assert.True(cache.CacheHits >= 2, $"Expected at least 2 squircle cache hits (fill + stroke), got {cache.CacheHits}.");
    }

    [Fact]
    public void FrostedGrainShaderCache_ReturnsSameCachedInstance_AndDrawBackdropBlurSucceeds()
    {
        SKShader? shader1 = FrostedGrainShaderCache.GetOrCreate();
        SKShader? shader2 = SkiaResourceCaches.GetFrostedGrainShader();
        SKShader? shader3 = FrostedGrainShaderCache.Shared;

        Assert.NotNull(shader1);
        Assert.Same(shader1, shader2);
        Assert.Same(shader1, shader3);
        Assert.NotEqual(IntPtr.Zero, shader1!.Handle);

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(320, 200);
        using (SkiaMacCanvas canvas = host.CreateCanvas())
        {
            canvas.Clear(MacColor.FromHex("#1C2434"));
            canvas.DrawRoundRect(
                new MacRect(12f, 12f, 296f, 176f),
                new MacCornerRadius(18f),
                MacLinearGradientBrush.Horizontal(MacColor.FromHex("#FF375F"), MacColor.FromHex("#0A84FF")));

            var blurStyle = new MacBackdropBlurStyle(
                BlurRadius: 20f,
                TintColor: MacColor.FromRgba(255, 255, 255, 0.24),
                SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.55),
                BorderThickness: 1f,
                NoiseOpacity: 0.04f,
                TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.65));

            // Draw multiple frosted cards sequentially to verify shared shader stays alive and undisposed.
            canvas.DrawBackdropBlur(new MacRect(28f, 28f, 124f, 144f), new MacCornerRadius(16f), blurStyle, squircle: true);
            canvas.DrawBackdropBlur(new MacRect(168f, 28f, 124f, 144f), new MacCornerRadius(16f), blurStyle, squircle: true);
        }

        host.Flush();
        byte[] pixels = host.CopyPixelsBgra();
        Assert.Equal(320 * 200 * 4, pixels.Length);

        // Shared shader handle must still be valid and identical after backdrop blur rendering.
        SKShader? shaderAfter = SkiaResourceCaches.GetFrostedGrainShader();
        Assert.Same(shader1, shaderAfter);
        Assert.NotEqual(IntPtr.Zero, shaderAfter!.Handle);

        // Sample interior pixel inside frosted glass card.
        int sampleOffset = ((100 * 320) + 90) * 4;
        Assert.True(pixels[sampleOffset + 3] > 0);
    }

    [Fact]
    public void SkiaTextMeasurer_MeasuresEnglishChineseAndMixedText_AndMatchesCanvas()
    {
        IMacTextMeasurer measurer = SkiaTextMeasurer.Shared;
        var style = new MacTextStyle("SF Pro Text", 14f, MacFontWeight.Regular, LineHeight: 20f);

        Assert.Equal(0f, measurer.MeasureSingleLineWidth(string.Empty, style));
        MacSize emptySize = measurer.Measure(null, style);
        Assert.Equal(0f, emptySize.Width);
        Assert.Equal(20f, emptySize.Height);

        const string english = "Hello macOS Sequoia";
        const string chinese = "苹果液态玻璃设计语言";
        const string mixed = "macOS 26 液态玻璃 Liquid Glass";

        float enWidth = measurer.MeasureSingleLineWidth(english, style);
        float zhWidth = measurer.MeasureSingleLineWidth(chinese, style);
        float singleZhWidth = measurer.MeasureSingleLineWidth("苹", style);
        float mixedWidth = measurer.MeasureSingleLineWidth(mixed, style);
        float mixedPrefixEn = measurer.MeasureSingleLineWidth("macOS 26", style);

        Assert.True(enWidth > 40f, $"Expected realistic English width > 40 DIP, got {enWidth}.");
        Assert.True(zhWidth > singleZhWidth * 5f, $"Expected 10-char Chinese width ({zhWidth}) >> single char ({singleZhWidth}).");
        Assert.True(mixedWidth > mixedPrefixEn + singleZhWidth * 3f, $"Expected mixed width ({mixedWidth}) to include Latin + CJK.");

        // Positive letter spacing strictly increases measured width.
        float spacedEnWidth = measurer.MeasureSingleLineWidth(english, style with { LetterSpacing = 2f });
        Assert.True(spacedEnWidth > enWidth + 10f);

        // Measure and SkiaMacCanvas.MeasureText must agree identically.
        MacSize measurerSize = measurer.Measure(mixed, style);
        Assert.InRange(measurerSize.Width, mixedWidth - 0.05f, mixedWidth + 0.05f);
        Assert.Equal(20f, measurerSize.Height);

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(64, 64);
        using SkiaMacCanvas canvas = host.CreateCanvas();
        MacSize canvasSize = canvas.MeasureText(mixed, style);
        Assert.InRange(canvasSize.Width, measurerSize.Width - 0.05f, measurerSize.Width + 0.05f);
        Assert.Equal(measurerSize.Height, canvasSize.Height);

        // SkiaMacCanvas static constructor registers SkiaTextMeasurer automatically.
        Assert.NotNull(MacTextMetrics.CustomMeasurer);
    }

    [Fact]
    public void SkiaTextMeasurer_MeasurePrefixWidth_AndHitTestCaretIndex_RoundTripForLatinCjkAndMixed()
    {
        IMacTextMeasurer measurer = SkiaTextMeasurer.Shared;
        MacTextStyle[] styles =
        {
            new MacTextStyle("SF Pro Text", 14f, MacFontWeight.Regular, LetterSpacing: 0f, LineHeight: 20f),
            new MacTextStyle("SF Pro Text", 14f, MacFontWeight.Medium, LetterSpacing: 1.5f, LineHeight: 20f)
        };

        string[] samples =
        {
            "Hello macOS",
            "苹果液态玻璃",
            "Save 保存 2026"
        };

        for (int s = 0; s < styles.Length; s++)
        {
            MacTextStyle style = styles[s];
            for (int t = 0; t < samples.Length; t++)
            {
                string text = samples[t];
                float fullWidth = measurer.MeasureSingleLineWidth(text, style);

                Assert.Equal(0f, measurer.MeasurePrefixWidth(text, 0, style));
                Assert.Equal(0f, measurer.MeasurePrefixWidth(text, -5, style));
                Assert.InRange(measurer.MeasurePrefixWidth(text, text.Length, style), fullWidth - 0.05f, fullWidth + 0.05f);
                Assert.InRange(measurer.MeasurePrefixWidth(text, text.Length + 20, style), fullWidth - 0.05f, fullWidth + 0.05f);

                Assert.Equal(0, measurer.HitTestCaretIndex(text, -12f, style));
                Assert.Equal(0, measurer.HitTestCaretIndex(text, 0f, style));
                Assert.Equal(text.Length, measurer.HitTestCaretIndex(text, fullWidth + 100f, style));

                float prevWidth = -1f;
                for (int i = 0; i <= text.Length; i++)
                {
                    float prefixW = measurer.MeasurePrefixWidth(text, i, style);
                    Assert.True(prefixW >= prevWidth - 0.001f, $"Prefix width regressed at index {i} for '{text}'.");
                    prevWidth = prefixW;

                    int hitIndex = measurer.HitTestCaretIndex(text, prefixW, style);
                    Assert.Equal(i, hitIndex);
                }
            }
        }
    }

    [Fact]
    public void SkiaTextMeasurer_WrapsLongSpacelessChineseAndUnbrokenTokensWithinMaxWidth()
    {
        IMacTextMeasurer measurer = SkiaTextMeasurer.Shared;
        const float lineHeight = 20f;
        var wrapStyle = new MacTextStyle(
            "SF Pro Text",
            14f,
            MacFontWeight.Regular,
            LineHeight: lineHeight,
            Trimming: MacTextTrimming.None,
            WordWrap: true);

        // Long Simplified Chinese paragraph with ZERO spaces.
        const string longChinese =
            "苹果液态玻璃界面设计语言融合了连续曲率超椭圆圆角实时高斯模糊光学折射高光以及精致细腻的字体排版效果";

        float singleLineWidth = measurer.MeasureSingleLineWidth(longChinese, wrapStyle);
        Assert.True(singleLineWidth > 300f, $"Expected unwrapped Chinese width > 300 DIP, got {singleLineWidth}.");

        const float maxWidth = 140f;
        MacSize wrappedChinese = measurer.Measure(longChinese, wrapStyle, maxWidth);
        int chineseLines = (int)Math.Round(wrappedChinese.Height / lineHeight);

        Assert.True(wrappedChinese.Width > 0f && wrappedChinese.Width <= maxWidth + 0.05f,
            $"Expected wrapped Chinese width <= {maxWidth}, got {wrappedChinese.Width}.");
        Assert.True(chineseLines >= 3,
            $"Expected spaceless Chinese paragraph to wrap into >= 3 lines within {maxWidth} DIP, got {chineseLines}.");

        // Mixed CJK + Latin sentence wrapping.
        const string mixedSentence = "MacUI.Sharp支持macOS液态玻璃与Sequoia经典双风格界面渲染引擎";
        MacSize wrappedMixed = measurer.Measure(mixedSentence, wrapStyle, maxWidth);
        int mixedLines = (int)Math.Round(wrappedMixed.Height / lineHeight);

        Assert.True(wrappedMixed.Width > 0f && wrappedMixed.Width <= maxWidth + 0.05f);
        Assert.True(mixedLines >= 2, $"Expected mixed sentence to wrap into >= 2 lines, got {mixedLines}.");

        // Overlong unbroken Latin token (no spaces) must hard-wrap cleanly within maxWidth.
        const string longUrl = "https://developer.apple.com/design/human-interface-guidelines/macos/overview/themes";
        MacSize wrappedUrl = measurer.Measure(longUrl, wrapStyle, maxWidth: 110f);
        int urlLines = (int)Math.Round(wrappedUrl.Height / lineHeight);

        Assert.True(wrappedUrl.Width > 0f && wrappedUrl.Width <= 110.05f);
        Assert.True(urlLines >= 3, $"Expected long unbroken URL to hard-wrap into >= 3 lines, got {urlLines}.");
    }

    private static byte[] RenderSinglePathToPixels(int width, int height, Func<SKPath> createPath)
    {
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);
        SKCanvas canvas = host.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        using SKPath path = createPath();
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(0x0A, 0x84, 0xFF, 0xFF)
        };

        canvas.DrawPath(path, paint);
        host.Flush();
        return host.CopyPixelsBgra();
    }

    private static byte[] RenderWithScratchPathToPixels(int width, int height, Action<SKPath> populatePath)
    {
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);
        SKCanvas canvas = host.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        using var path = new SKPath();
        populatePath(path);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(0x0A, 0x84, 0xFF, 0xFF)
        };

        canvas.DrawPath(path, paint);
        host.Flush();
        return host.CopyPixelsBgra();
    }
}

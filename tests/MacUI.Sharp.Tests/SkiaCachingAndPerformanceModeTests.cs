using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests;

public sealed class SkiaCachingAndPerformanceModeTests
{
    [Fact]
    public void SkiaSurfaceHost_BorrowCanvas_ReusesInstanceAcrossFramesAndResize_AppliesMode_AndPurgesSafely()
    {
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(200, 120);
        Assert.Equal(MacPerformanceMode.Balanced, host.PerformanceMode);
        Assert.True(host.SupportsPreservedBackBuffer);
        Assert.False(host.IsRetainedGpuLayerActive);
        Assert.Equal(0L, host.GpuResourceCacheBytes);

        SkiaMacCanvas canvas1 = host.BorrowCanvas();
        Assert.Equal(MacPerformanceMode.Balanced, canvas1.PerformanceMode);
        canvas1.Clear(MacColor.FromHex("#10141C"));
        canvas1.DrawRect(new MacRect(10f, 10f, 80f, 40f), new MacSolidBrush(MacColor.FromHex("#0A84FF")));
        host.Flush();

        // Consecutive BorrowCanvas() returns the exact same pooled instance (zero re-allocation).
        SkiaMacCanvas canvas2 = host.BorrowCanvas();
        Assert.Same(canvas1, canvas2);

        // ApplyPerformanceMode updates both host and pooled canvas immediately.
        host.ApplyPerformanceMode(MacPerformanceMode.PowerSaver);
        Assert.Equal(MacPerformanceMode.PowerSaver, host.PerformanceMode);
        Assert.Equal(MacPerformanceMode.PowerSaver, canvas1.PerformanceMode);

        SkiaMacCanvas canvas3 = host.BorrowCanvas();
        Assert.Same(canvas1, canvas3);
        Assert.Equal(MacPerformanceMode.PowerSaver, canvas3.PerformanceMode);

        // Resize rebinds the SAME pooled canvas cleanly to the newly allocated surface.
        host.Resize(320, 180);
        Assert.Equal(320, host.PixelWidth);
        Assert.Equal(180, host.PixelHeight);

        SkiaMacCanvas canvasAfterResize = host.BorrowCanvas();
        Assert.Same(canvas1, canvasAfterResize);
        canvasAfterResize.Clear(MacColor.Black);
        canvasAfterResize.DrawRect(new MacRect(240f, 120f, 60f, 40f), new MacSolidBrush(MacColor.FromHex("#34C759")));
        host.Flush();

        byte[] bgra = host.CopyPixelsBgra();
        Assert.Equal(320 * 180 * 4, bgra.Length);
        int sampleOffset = ((140 * 320) + 270) * 4;
        Assert.Equal(255, bgra[sampleOffset + 3]);
        Assert.True(bgra[sampleOffset + 1] > 180, $"Expected bright green in resized region, got G={bgra[sampleOffset + 1]}.");

        // PurgeIdleResources is a safe no-op on software hosts and leaves the host usable.
        host.PurgeIdleResources();
        host.ApplyPerformanceMode(MacPerformanceMode.HighQuality);
        SkiaMacCanvas canvasAfterPurge = host.BorrowCanvas();
        Assert.Same(canvas1, canvasAfterPurge);
        Assert.Equal(MacPerformanceMode.HighQuality, canvasAfterPurge.PerformanceMode);
        canvasAfterPurge.Clear(MacColor.White);
        host.Flush();
    }

    [Fact]
    public void SkiaBlurFilterCache_CachesFullAndDownsampledFiltersAndMaskFilters_WithLruBound()
    {
        using var cache = new SkiaBlurFilterCache(maxEntries: 3);
        Assert.Equal(0, cache.BlurFilterCount);
        Assert.Equal(0, cache.MaskFilterCount);
        Assert.Equal(0L, cache.CacheHits);
        Assert.Equal(0L, cache.CacheMisses);

        // Zero / NaN sigma returns null safely.
        Assert.Null(cache.GetOrCreateBlurImageFilter(0f, downsampled: false));
        Assert.Null(cache.GetOrCreateBlurImageFilter(float.NaN, downsampled: true));
        Assert.Null(cache.GetOrCreateMaskBlurFilter(0f));

        // Full-res and downsampled share separate keys and hit cache on repeated lookups.
        SKImageFilter? full1 = cache.GetOrCreateBlurImageFilter(12f, downsampled: false);
        SKImageFilter? full2 = cache.GetOrCreateBlurImageFilter(12.1f, downsampled: false); // same 0.5px bucket
        SKImageFilter? half1 = cache.GetOrCreateBlurImageFilter(12f, downsampled: true);
        SKImageFilter? half2 = cache.GetOrCreateBlurImageFilter(12f, downsampled: true);

        Assert.NotNull(full1);
        Assert.Same(full1, full2);
        Assert.NotNull(half1);
        Assert.Same(half1, half2);
        Assert.NotSame(full1, half1);
        Assert.Equal(2, cache.BlurFilterCount);
        Assert.Equal(2L, cache.CacheMisses);
        Assert.Equal(2L, cache.CacheHits);

        // Mask blur filters cache and quantize to 0.25px steps.
        SKMaskFilter? mask1 = cache.GetOrCreateMaskBlurFilter(6f);
        SKMaskFilter? mask2 = cache.GetOrCreateMaskBlurFilter(6.05f);
        Assert.NotNull(mask1);
        Assert.Same(mask1, mask2);
        Assert.Equal(1, cache.MaskFilterCount);

        SKMaskFilter? leasedMask = null;
        cache.WithMaskBlurFilter(6f, m => leasedMask = m);
        Assert.Same(mask1, leasedMask);

        // Enforce strict LRU capacity bound across many distinct sigmas for both tables.
        for (int i = 1; i <= 12; i++)
        {
            Assert.NotNull(cache.GetOrCreateBlurImageFilter(i * 3f, downsampled: (i & 1) == 0));
            Assert.True(cache.BlurFilterCount <= 3, $"BlurFilterCount exceeded maxEntries=3 (actual {cache.BlurFilterCount}).");

            Assert.NotNull(cache.GetOrCreateMaskBlurFilter(i * 2f));
            Assert.True(cache.MaskFilterCount <= 3, $"MaskFilterCount exceeded maxEntries=3 (actual {cache.MaskFilterCount}).");
        }

        Assert.Equal(3, cache.BlurFilterCount);
        Assert.Equal(3, cache.MaskFilterCount);

        cache.Clear();
        Assert.Equal(0, cache.BlurFilterCount);
        Assert.Equal(0, cache.MaskFilterCount);
    }

    [Fact]
    public void BalancedDownsampledBackdropBlur_AtNonZeroOffset_AlignsCleanlyWithHighQualityFullResBlur()
    {
        const int width = 420;
        const int height = 300;
        var cardRect = new MacRect(180f, 120f, 180f, 110f);
        var cardRadius = new MacCornerRadius(16f);
        var blurStyle = new MacBackdropBlurStyle(
            BlurRadius: 20f,
            TintColor: MacColor.FromRgba(255, 255, 255, 0.20),
            SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.55),
            BorderThickness: 1f,
            NoiseOpacity: 0f,
            TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.45));

        byte[] highQualityBgra = RenderOffsetBackdropBlurScene(width, height, cardRect, cardRadius, blurStyle, MacPerformanceMode.HighQuality);
        byte[] balancedBgra = RenderOffsetBackdropBlurScene(width, height, cardRect, cardRadius, blurStyle, MacPerformanceMode.Balanced);

        // Left half of the card (X=205, Y=175) sits over vivid red (#FF2D55); right half (X=335, Y=175) over vivid blue (#0A84FF).
        // If downsampled blur had ANY coordinate translation offset, left/right color alignment would break completely!
        AssertPixelColorBias(highQualityBgra, width, x: 205, y: 175, expectRedDominant: true, "HighQuality-Left");
        AssertPixelColorBias(balancedBgra, width, x: 205, y: 175, expectRedDominant: true, "Balanced-Left");
        AssertPixelColorBias(highQualityBgra, width, x: 335, y: 175, expectRedDominant: false, "HighQuality-Right");
        AssertPixelColorBias(balancedBgra, width, x: 335, y: 175, expectRedDominant: false, "Balanced-Right");

        // Compare interior pixels across the entire non-zero card rect (194..346, 134..216) for tight visual agreement.
        double totalChannelDiff = 0.0;
        long sampleCount = 0;
        for (int y = 134; y <= 216; y++)
        {
            for (int x = 194; x <= 346; x++)
            {
                int idx = ((y * width) + x) * 4;
                Assert.Equal(255, highQualityBgra[idx + 3]);
                Assert.Equal(255, balancedBgra[idx + 3]);

                totalChannelDiff += Math.Abs(highQualityBgra[idx] - balancedBgra[idx]);
                totalChannelDiff += Math.Abs(highQualityBgra[idx + 1] - balancedBgra[idx + 1]);
                totalChannelDiff += Math.Abs(highQualityBgra[idx + 2] - balancedBgra[idx + 2]);
                sampleCount += 3;
            }
        }

        double meanAbsDiff = totalChannelDiff / sampleCount;
        Assert.True(
            meanAbsDiff < 14.0,
            $"Balanced downsampled blur at (180,120) diverged too far from HighQuality (MAE={meanAbsDiff:F2} / 255).");
    }

    [Fact]
    public void SkiaShadowBitmapCache_HitsAcrossPositions_RespectsLruBound_AndSkipsOversizedAndInsetShadows()
    {
        using var cache = new SkiaShadowBitmapCache(maxEntries: 3);
        var radius = new MacCornerRadius(14f);
        var outerShadow = new MacBoxShadow(0f, 6f, 18f, 0f, MacColor.FromRgba(0, 0, 0, 0.25));

        SKImage? imgA = null;
        float padA = 0f;
        bool drewA = cache.WithShadowBitmap(SKRect.Create(12f, 20f, 180f, 96f), radius, outerShadow, squircle: true, (img, pad) =>
        {
            imgA = img;
            padA = pad;
        });
        Assert.True(drewA);
        Assert.NotNull(imgA);
        Assert.True(padA > 0f);
        Assert.Equal(1, cache.EntryCount);
        Assert.Equal(1L, cache.CacheMisses);
        Assert.Equal(0L, cache.CacheHits);

        // Identical size/style at a completely different (X, Y) position hits the same cached SKImage.
        SKImage? imgB = null;
        float padB = 0f;
        bool drewB = cache.WithShadowBitmap(SKRect.Create(420f, 310f, 180f, 96f), radius, outerShadow, squircle: true, (img, pad) =>
        {
            imgB = img;
            padB = pad;
        });
        Assert.True(drewB);
        Assert.Same(imgA, imgB);
        Assert.Equal(padA, padB);
        Assert.Equal(1, cache.EntryCount);
        Assert.Equal(1L, cache.CacheHits);
        Assert.Equal(1L, cache.CacheMisses);

        // Inset shadows, zero-blur, zero-alpha, and oversized geometries are bypassed cleanly.
        var insetShadow = new MacBoxShadow(0f, 2f, 8f, 0f, MacColor.FromRgba(0, 0, 0, 0.30), IsInset: true);
        Assert.False(cache.WithShadowBitmap(SKRect.Create(0f, 0f, 180f, 96f), radius, insetShadow, squircle: true, (_, _) => { }));

        var zeroBlurShadow = new MacBoxShadow(0f, 2f, 0f, 0f, MacColor.FromRgba(0, 0, 0, 0.30));
        Assert.False(cache.WithShadowBitmap(SKRect.Create(0f, 0f, 180f, 96f), radius, zeroBlurShadow, squircle: true, (_, _) => { }));

        var oversizedWidthRect = SKRect.Create(0f, 0f, SkiaShadowBitmapCache.MaxCacheableWidthDip + 64f, 120f);
        Assert.False(cache.WithShadowBitmap(oversizedWidthRect, radius, outerShadow, squircle: true, (_, _) => { }));

        var oversizedBlurShadow = new MacBoxShadow(0f, 4f, SkiaShadowBitmapCache.MaxCacheableBlurRadius + 16f, 0f, MacColor.FromRgba(0, 0, 0, 0.25));
        Assert.False(cache.WithShadowBitmap(SKRect.Create(0f, 0f, 180f, 96f), radius, oversizedBlurShadow, squircle: true, (_, _) => { }));

        Assert.Equal(1, cache.EntryCount);

        // Enforce LRU capacity bound across 10 distinct card dimensions.
        for (int i = 0; i < 10; i++)
        {
            bool cached = cache.WithShadowBitmap(
                SKRect.Create(0f, 0f, 100f + (i * 20f), 60f),
                radius,
                outerShadow,
                squircle: true,
                (img, _) => Assert.True(img.Width > 100 && img.Height > 60));
            Assert.True(cached);
            Assert.True(cache.EntryCount <= 3, $"Shadow cache exceeded maxEntries=3 (actual {cache.EntryCount}).");
        }

        Assert.Equal(3, cache.EntryCount);
    }

    [Fact]
    public void SkiaFontCache_SkiaTextMeasurer_AndHarfBuzzTextShaper_CachesEnforceLruAnd256CharBypass_AndRenderIdentically()
    {
        // 1. SkiaFontCache: hit reuse, metrics precomputation, and LRU bound.
        using (var fontCache = new SkiaFontCache(maxEntries: 3))
        {
            SKTypeface tf = SkiaTypefaceCache.Shared.Resolve("SF Pro Text", MacFontWeight.Regular, "Hello");
            SKFont? fontA = null;
            SKFontMetrics metricsA = default;
            fontCache.WithFont(tf, 14f, (f, m) =>
            {
                fontA = f;
                metricsA = m;
            });

            SKFont? fontB = null;
            fontCache.WithFont(tf, 14f, (f, _) => fontB = f);

            Assert.NotNull(fontA);
            Assert.Same(fontA, fontB);
            Assert.True(metricsA.Ascent < 0f && metricsA.Descent >= 0f);
            Assert.Equal(1L, fontCache.CacheMisses);
            Assert.Equal(1L, fontCache.CacheHits);

            for (int i = 0; i < 8; i++)
            {
                SKFontMetrics m = fontCache.GetMetrics(tf, 10f + i * 2f);
                Assert.True(m.Ascent < 0f);
                Assert.True(fontCache.EntryCount <= 3);
            }

            Assert.Equal(3, fontCache.EntryCount);
        }

        // 2. SkiaTextMeasurer: Measure & LayoutTextLinesCached caching, >256-char bypass, and LRU capacity cap.
        var measurer = new SkiaTextMeasurer();
        var style = new MacTextStyle("SF Pro Text", 13f, MacFontWeight.Regular, LineHeight: 18f, WordWrap: true);

        const string sampleText = "MacUI.Sharp 液态玻璃 Liquid Glass 渲染引擎";
        MacSize measured1 = measurer.Measure(sampleText, style, maxWidth: 160f);
        Assert.Equal(1, measurer.MeasureCacheCount);
        Assert.Equal(1, measurer.LayoutCacheCount);

        MacSize measured2 = measurer.Measure(sampleText, style, maxWidth: 160f);
        Assert.Equal(measured1, measured2);
        Assert.Equal(1, measurer.MeasureCacheCount);

        using (SKFont primaryFont = new SKFont(SkiaTypefaceCache.Shared.Resolve(style.FontFamily, style.Weight, sampleText), style.FontSize))
        {
            IReadOnlyList<string> lines1 = measurer.LayoutTextLinesCached(sampleText, primaryFont, style, 160f);
            IReadOnlyList<string> lines2 = measurer.LayoutTextLinesCached(sampleText, primaryFont, style, 160f);
            Assert.Same(lines1, lines2);
            Assert.True(lines1.Count >= 2);

            // >256-char string MUST bypass both Measure and LayoutTextLinesCached caches.
            string overlong = new string('A', SkiaTextMeasurer.MaxCachedTextLength + 48);
            int measureCountBefore = measurer.MeasureCacheCount;
            int layoutCountBefore = measurer.LayoutCacheCount;

            MacSize overlongSize = measurer.Measure(overlong, style, maxWidth: 200f);
            Assert.True(overlongSize.Width > 0f && overlongSize.Height >= 18f);
            IReadOnlyList<string> overlongLines = measurer.LayoutTextLinesCached(overlong, primaryFont, style, 200f);
            Assert.True(overlongLines.Count >= 2);

            Assert.Equal(measureCountBefore, measurer.MeasureCacheCount);
            Assert.Equal(layoutCountBefore, measurer.LayoutCacheCount);

            // LRU bound: inserting > DefaultMaxMeasureCacheEntries unique labels stays strictly capped at 512.
            for (int i = 0; i < SkiaTextMeasurer.DefaultMaxMeasureCacheEntries + 40; i++)
            {
                string label = "Label-" + i.ToString(CultureInfo.InvariantCulture);
                measurer.Measure(label, style, maxWidth: 220f);
            }

            Assert.True(measurer.MeasureCacheCount <= SkiaTextMeasurer.DefaultMaxMeasureCacheEntries);
            Assert.True(measurer.LayoutCacheCount <= SkiaTextMeasurer.DefaultMaxLayoutCacheEntries);
            Assert.Equal(SkiaTextMeasurer.DefaultMaxMeasureCacheEntries, measurer.MeasureCacheCount);
            Assert.Equal(SkiaTextMeasurer.DefaultMaxLayoutCacheEntries, measurer.LayoutCacheCount);
        }

        // 3. SkiaHarfBuzzTextShaper: WithShapedTextBlob LRU cache, hit reuse, >256-char bypass, and CJK+Latin fidelity.
        using (var shaper = new SkiaHarfBuzzTextShaper(maxCachedShapers: 4))
        {
            SKTypeface latinTf = SkiaTypefaceCache.Shared.Resolve("SF Pro Text", MacFontWeight.Regular, "Hello => World");
            using var font = new SKFont(latinTf, 14f);

            SKTextBlob? blob1 = null;
            float adv1 = 0f;
            bool ok1 = shaper.WithShapedTextBlob("Hello => World", font, (b, adv) =>
            {
                blob1 = b;
                adv1 = adv;
            });

            if (shaper.IsHarfBuzzAvailable)
            {
                Assert.True(ok1);
                Assert.NotNull(blob1);
                Assert.True(adv1 > 20f);
                Assert.Equal(1, shaper.CachedTextBlobCount);

                SKTextBlob? blob2 = null;
                float adv2 = 0f;
                Assert.True(shaper.WithShapedTextBlob("Hello => World", font, (b, adv) =>
                {
                    blob2 = b;
                    adv2 = adv;
                }));
                Assert.Same(blob1, blob2);
                Assert.Equal(adv1, adv2, precision: 3);
                Assert.Equal(1, shaper.CachedTextBlobCount);

                // >256-char text bypasses SKTextBlob cache.
                string longShaped = new string('x', SkiaHarfBuzzTextShaper.MaxCachedBlobTextLength + 32);
                int blobsBefore = shaper.CachedTextBlobCount;
                Assert.True(shaper.WithShapedTextBlob(longShaped, font, (b, adv) =>
                {
                    Assert.NotNull(b);
                    Assert.True(adv > 100f);
                }));
                Assert.Equal(blobsBefore, shaper.CachedTextBlobCount);

                // LRU bound on SKTextBlob cache (DefaultMaxCachedTextBlobs = 512).
                for (int i = 0; i < SkiaHarfBuzzTextShaper.DefaultMaxCachedTextBlobs + 30; i++)
                {
                    string run = "Item->" + i.ToString(CultureInfo.InvariantCulture);
                    Assert.True(shaper.WithShapedTextBlob(run, font, (_, _) => { }));
                }

                Assert.Equal(SkiaHarfBuzzTextShaper.DefaultMaxCachedTextBlobs, shaper.CachedTextBlobCount);
            }
        }

        // 4. Pixel-faithful CJK + Latin text rendering (cold vs warm cache must be 100% identical).
        const string mixedText = "MacUI.Sharp 液态玻璃 2026 ClearType";
        var renderStyle = new MacTextStyle("SF Pro Text", 14f, MacFontWeight.Medium, Color: MacColor.Black, LineHeight: 22f);

        byte[] firstRender = RenderTextSample(mixedText, renderStyle);
        byte[] secondRender = RenderTextSample(mixedText, renderStyle);
        Assert.Equal(firstRender, secondRender);

        int darkInkPixels = CountNonWhitePixels(firstRender);
        Assert.True(darkInkPixels > 100, $"Expected crisp CJK+Latin text ink pixels > 100, got {darkInkPixels}.");
    }

    [Fact]
    public void SkiaMacCanvas_ThreePerformanceModes_RenderCrispLiquidGlassCardsWithDistinctExpectedBehavior()
    {
        const int width = 360;
        const int height = 220;
        var cardRect = new MacRect(48f, 36f, 264f, 144f);

        byte[] hqPixels = RenderLiquidGlassCardScene(width, height, cardRect, MacPerformanceMode.HighQuality, out _);
        byte[] balancedPixels = RenderLiquidGlassCardScene(width, height, cardRect, MacPerformanceMode.Balanced, out long balancedShadowHitsDelta);
        byte[] powerSaverPixels = RenderLiquidGlassCardScene(width, height, cardRect, MacPerformanceMode.PowerSaver, out _);

        // Every mode must produce opaque, non-blank RGBA pixels with crisp text ink and border inside the card.
        VerifyRenderedCardPixels(hqPixels, width, height, cardRect, "HighQuality");
        VerifyRenderedCardPixels(balancedPixels, width, height, cardRect, "Balanced");
        VerifyRenderedCardPixels(powerSaverPixels, width, height, cardRect, "PowerSaver");

        // Balanced mode must hit SkiaShadowBitmapCache on repeated card shadow draws.
        Assert.True(
            balancedShadowHitsDelta >= 1,
            $"Expected Balanced mode repeated shadow draw to hit SkiaShadowBitmapCache, delta={balancedShadowHitsDelta}.");

        // PowerSaver skips the heavy Gaussian backdrop blur (boosting frosted tint instead), so its output
        // over the high-contrast split backdrop is measurably distinct from HighQuality while still visibly tinted!
        double diffPowerVsHq = ComputeMeanAbsRgbDiff(hqPixels, powerSaverPixels, width, 60, 50, 290, 165);
        Assert.True(
            diffPowerVsHq > 3.0,
            $"Expected PowerSaver (no Gaussian backdrop blur + boosted tint) to differ visibly from HighQuality, MAE={diffPowerVsHq:F2}.");

        // Verify PowerSaver interior card region is visibly tinted (differs from bare red/blue backdrop).
        int sampleIdx = ((145 * width) + 90) * 4; // over red (#FF2D55 -> B=85, G=45, R=255)
        Assert.True(
            powerSaverPixels[sampleIdx + 1] > 75,
            $"Expected PowerSaver glass tint to lift green channel over pure red backdrop, got G={powerSaverPixels[sampleIdx + 1]}.");
    }

    [Fact]
    public void SkiaSurfaceHost_TryCreateSoftwareDirect_AndRebind_DrawsDirectlyIntoCallerMemory()
    {
        const int w1 = 64;
        const int h1 = 48;
        int stride1 = w1 * 4;
        IntPtr mem1 = System.Runtime.InteropServices.Marshal.AllocHGlobal(stride1 * h1);
        IntPtr mem2 = IntPtr.Zero;

        try
        {
            using SkiaSurfaceHost? host = SkiaSurfaceHost.TryCreateSoftwareDirect(mem1, w1, h1, stride1);
            Assert.NotNull(host);
            Assert.False(host!.IsGpuAccelerated);
            Assert.True(host.SupportsPreservedBackBuffer);

            SkiaMacCanvas c1 = host.BorrowCanvas();
            c1.Clear(MacColor.FromHex("#0A84FF"));
            host.Flush();

            // Verify pixels were written straight into caller memory without ReadPixelsTo!
            byte b = System.Runtime.InteropServices.Marshal.ReadByte(mem1, 0);
            byte g = System.Runtime.InteropServices.Marshal.ReadByte(mem1, 1);
            byte r = System.Runtime.InteropServices.Marshal.ReadByte(mem1, 2);
            byte a = System.Runtime.InteropServices.Marshal.ReadByte(mem1, 3);
            Assert.Equal(255, b);
            Assert.Equal(132, g);
            Assert.Equal(10, r);
            Assert.Equal(255, a);

            const int w2 = 96;
            const int h2 = 64;
            int stride2 = w2 * 4;
            mem2 = System.Runtime.InteropServices.Marshal.AllocHGlobal(stride2 * h2);
            Assert.True(host.RebindSoftwareDirect(mem2, w2, h2, stride2));
            Assert.Equal(w2, host.PixelWidth);
            Assert.Equal(h2, host.PixelHeight);

            SkiaMacCanvas c2 = host.BorrowCanvas();
            Assert.Same(c1, c2);
            c2.Clear(MacColor.FromHex("#34C759"));
            host.Flush();

            Assert.Equal(89, System.Runtime.InteropServices.Marshal.ReadByte(mem2, 0));
            Assert.Equal(199, System.Runtime.InteropServices.Marshal.ReadByte(mem2, 1));
            Assert.Equal(52, System.Runtime.InteropServices.Marshal.ReadByte(mem2, 2));
            Assert.Equal(255, System.Runtime.InteropServices.Marshal.ReadByte(mem2, 3));
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(mem1);
            if (mem2 != IntPtr.Zero)
                System.Runtime.InteropServices.Marshal.FreeHGlobal(mem2);
        }
    }

    [Fact]
    public void Win32SoftwarePresenter_ZeroCopyDirectDib_AndDirtyRectPresent_WorksCleanly()
    {
        if (!MacUI.Sharp.Platform.PlatformInfo.IsWindows)
            return;

        using var presenter = new MacUI.Sharp.Win32.Win32SoftwarePresenter(IntPtr.Zero, 320, 200);
        Assert.True(presenter.IsZeroCopyDirectDibActive);
        Assert.True(presenter.SupportsPreservedBackBuffer);
        Assert.Contains("Zero-Copy DIB BitBlt", presenter.RendererDescription, StringComparison.Ordinal);

        IMacCanvas? c1 = presenter.BeginFrame(320, 200, 1.5f);
        Assert.NotNull(c1);
        c1!.Clear(MacColor.White);
        presenter.SetFrameDirtyRect(new MacRect(10f, 10f, 80f, 40f));
        presenter.EndFrame();

        presenter.Resize(480, 300);
        IMacCanvas? c2 = presenter.BeginFrame(480, 300, 2f);
        Assert.NotNull(c2);
        c2!.Clear(MacColor.Black);
        presenter.SetFrameDirtyRect(null);
        presenter.EndFrame();
    }

    [Fact]
    public void CaptureSnapshot_AndAutoTextRendering_ProduceZeroLcdRainbowFringingOnChineseText()
    {
        MacTextRenderingMode previous = MacUI.Sharp.Core.MacTextMetrics.TextRenderingMode;
        try
        {
            // Verify BOTH Auto and explicit ClearTypeGridFit suppress LCD RGB fringing inside transparent CaptureSnapshot!
            foreach (MacTextRenderingMode mode in new[] { MacTextRenderingMode.Auto, MacTextRenderingMode.ClearTypeGridFit })
            {
                MacUI.Sharp.Core.MacTextMetrics.TextRenderingMode = mode;
                using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(360, 80);
                SkiaMacCanvas canvas = host.BorrowCanvas();

                var style = new MacTextStyle("SF Pro Display", 22f, MacFontWeight.Bold, Color: MacColor.Black, LineHeight: 30f);
                using IMacCanvasSnapshot? snap = canvas.CaptureSnapshot(
                    new MacRect(0f, 0f, 360f, 80f),
                    c => c.DrawText("MacUI.Sharp 示例 日期时间与取色", new MacRect(8f, 12f, 344f, 40f), style));
                Assert.NotNull(snap);

                canvas.Clear(MacColor.White);
                Assert.True(canvas.TryDrawSnapshot(snap!, new MacRect(0f, 0f, 360f, 80f), opacity: 1f));
                host.Flush();

                byte[] bgra = host.CopyPixelsBgra();
                int darkInkPixels = 0;
                int rainbowFringePixels = 0;
                for (int i = 0; i < bgra.Length; i += 4)
                {
                    byte b = bgra[i];
                    byte g = bgra[i + 1];
                    byte r = bgra[i + 2];
                    if (r < 120 && g < 120 && b < 120)
                        darkInkPixels++;
                    int maxCh = Math.Max(r, Math.Max(g, b));
                    int minCh = Math.Min(r, Math.Min(g, b));
                    if (maxCh - minCh > 4)
                        rainbowFringePixels++;
                }

                Assert.True(darkInkPixels > 150, $"[{mode}] Expected crisp dark Chinese glyphs, got {darkInkPixels}.");
                Assert.Equal(0, rainbowFringePixels);
            }
        }
        finally
        {
            MacUI.Sharp.Core.MacTextMetrics.TextRenderingMode = previous;
        }
    }

    private static byte[] RenderOffsetBackdropBlurScene(
        int width,
        int height,
        MacRect cardRect,
        MacCornerRadius radius,
        MacBackdropBlurStyle blurStyle,
        MacPerformanceMode mode)
    {
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);
        host.ApplyPerformanceMode(mode);
        SkiaMacCanvas canvas = host.BorrowCanvas();
        canvas.ForceSoftwareBackdropBlur = true;

        canvas.Clear(MacColor.FromHex("#141923"));
        // High-contrast split right down the middle of the card (X = 270) so any translation shift fails loudly.
        canvas.DrawRect(new MacRect(0f, 0f, 270f, height), new MacSolidBrush(MacColor.FromHex("#FF2D55")));
        canvas.DrawRect(new MacRect(270f, 0f, width - 270f, height), new MacSolidBrush(MacColor.FromHex("#0A84FF")));
        canvas.DrawRect(new MacRect(180f, 120f, 180f, 24f), new MacSolidBrush(MacColor.FromHex("#34C759")));

        canvas.DrawBackdropBlur(cardRect, radius, blurStyle, squircle: true);
        host.Flush();
        return host.CopyPixelsBgra();
    }

    private static byte[] RenderLiquidGlassCardScene(
        int width,
        int height,
        MacRect cardRect,
        MacPerformanceMode mode,
        out long shadowCacheHitsDelta)
    {
        var radius = new MacCornerRadius(18f);
        var shadow = new MacBoxShadow(0f, 8f, 20f, 0f, MacColor.FromRgba(0, 0, 0, 0.34));
        var blurStyle = new MacBackdropBlurStyle(
            BlurRadius: 22f,
            TintColor: MacColor.FromRgba(255, 255, 255, 0.24),
            SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.72),
            BorderThickness: 1.5f,
            NoiseOpacity: 0.03f,
            TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.65));

        var titleStyle = new MacTextStyle("SF Pro Text", 15f, MacFontWeight.SemiBold, Color: MacColor.FromHex("#111111"), LineHeight: 22f);
        var bodyStyle = new MacTextStyle("SF Pro Text", 13f, MacFontWeight.Regular, Color: MacColor.FromHex("#1F2329"), LineHeight: 19f);

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);
        host.ApplyPerformanceMode(mode);

        long hitsBefore = SkiaShadowBitmapCache.Shared.CacheHits;

        // Draw twice to warm & verify cache hit behavior on the second pass.
        for (int pass = 0; pass < 2; pass++)
        {
            SkiaMacCanvas canvas = host.BorrowCanvas();
            canvas.Clear(MacColor.FromHex("#1E2430"));
            // High-contrast vertical color split behind the card.
            canvas.DrawRect(new MacRect(0f, 0f, width * 0.5f, height), new MacSolidBrush(MacColor.FromHex("#FF2D55")));
            canvas.DrawRect(new MacRect(width * 0.5f, 0f, width * 0.5f, height), new MacSolidBrush(MacColor.FromHex("#0A84FF")));

            canvas.DrawShadow(cardRect, radius, shadow, squircle: true);
            canvas.DrawBackdropBlur(cardRect, radius, blurStyle, squircle: true);
            canvas.DrawText("液态玻璃 Liquid Glass", new MacRect(cardRect.X + 18f, cardRect.Y + 18f, cardRect.Width - 36f, 26f), titleStyle);
            canvas.DrawText("GPU & CPU 性能优化模式", new MacRect(cardRect.X + 18f, cardRect.Y + 50f, cardRect.Width - 36f, 24f), bodyStyle);
        }

        shadowCacheHitsDelta = SkiaShadowBitmapCache.Shared.CacheHits - hitsBefore;
        host.Flush();
        return host.CopyPixelsBgra();
    }

    private static void VerifyRenderedCardPixels(byte[] bgra, int width, int height, MacRect cardRect, string modeLabel)
    {
        Assert.Equal(width * height * 4, bgra.Length);

        // Verify dark text ink pixels exist inside the text band of the card.
        int darkTextPixels = 0;
        int minX = (int)cardRect.X + 16;
        int maxX = (int)cardRect.Right - 16;
        int minY = (int)cardRect.Y + 16;
        int maxY = (int)cardRect.Y + 80;

        for (int y = minY; y < maxY; y++)
        {
            for (int x = minX; x < maxX; x++)
            {
                int idx = ((y * width) + x) * 4;
                Assert.Equal(255, bgra[idx + 3]);
                int luminance = (bgra[idx + 2] + bgra[idx + 1] + bgra[idx]) / 3;
                if (luminance < 70)
                    darkTextPixels++;
            }
        }

        Assert.True(darkTextPixels > 40, $"[{modeLabel}] Expected crisp dark CJK+Latin text pixels > 40, got {darkTextPixels}.");

        // Verify shadow below card darkens the pure blue/red backdrop slightly just beneath the bottom edge.
        int shadowX = (int)cardRect.Center.X + 40; // over pure blue (#0A84FF -> R=10, G=132, B=255)
        int shadowY = (int)cardRect.Bottom + 4;
        int shadowIdx = ((shadowY * width) + shadowX) * 4;
        Assert.True(
            bgra[shadowIdx] < 245,
            $"[{modeLabel}] Expected visible outer drop shadow beneath card (blue channel < 245), got B={bgra[shadowIdx]}.");
    }

    private static void AssertPixelColorBias(byte[] bgra, int width, int x, int y, bool expectRedDominant, string label)
    {
        int idx = ((y * width) + x) * 4;
        byte b = bgra[idx];
        byte g = bgra[idx + 1];
        byte r = bgra[idx + 2];
        byte a = bgra[idx + 3];

        Assert.Equal(255, a);
        if (expectRedDominant)
        {
            Assert.True(r > b + 35, $"[{label}] Expected red-dominant pixel at ({x},{y}), got RGBA=({r},{g},{b},{a}).");
        }
        else
        {
            Assert.True(b > r + 35, $"[{label}] Expected blue-dominant pixel at ({x},{y}), got RGBA=({r},{g},{b},{a}).");
        }
    }

    private static double ComputeMeanAbsRgbDiff(byte[] a, byte[] b, int width, int x0, int y0, int x1, int y1)
    {
        double sum = 0.0;
        long count = 0;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                int idx = ((y * width) + x) * 4;
                sum += Math.Abs(a[idx] - b[idx]);
                sum += Math.Abs(a[idx + 1] - b[idx + 1]);
                sum += Math.Abs(a[idx + 2] - b[idx + 2]);
                count += 3;
            }
        }

        return count > 0 ? sum / count : 0.0;
    }

    private static byte[] RenderTextSample(string text, MacTextStyle style)
    {
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(320, 48);
        SkiaMacCanvas canvas = host.BorrowCanvas();
        canvas.Clear(MacColor.White);
        canvas.DrawText(text, new MacRect(8f, 6f, 304f, 36f), style);
        host.Flush();
        return host.CopyPixelsBgra();
    }

    private static int CountNonWhitePixels(byte[] bgra)
    {
        int count = 0;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i] < 220 || bgra[i + 1] < 220 || bgra[i + 2] < 220)
                count++;
        }

        return count;
    }
}

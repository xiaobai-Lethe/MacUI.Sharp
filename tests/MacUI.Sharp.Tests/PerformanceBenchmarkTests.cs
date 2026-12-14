using System.Diagnostics;
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests;

[Collection("MacConfigGlobal")]
public sealed class PerformanceBenchmarkTests
{
    private readonly ITestOutputHelper _output;

    public PerformanceBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Benchmark_SteadyStateStepAnimations_100ElementTree_NearZeroManagedAllocations()
    {
        var grid = new MacUniformGrid(columns: 5, rows: 5, spacing: 8f)
        {
            Padding = new MacThickness(12f)
        };

        for (int i = 0; i < 25; i++)
        {
            var body = new MacStackPanel(MacOrientation.Vertical, 4f);
            body.AddChild(new MacLabel($"Metric #{i}"));
            body.AddChild(new MacPushButton("Inspect") { Width = 80f, Height = 26f });
            body.AddChild(new MacBadge("OK"));

            grid.Add(new MacCard($"Card {i}", "Idle")
            {
                Content = body
            });
        }

        var root = new MacWindowRoot(MacTheme.Light()) { Content = grid };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(1200f, 800f));

        int totalElements = 0;
        foreach (MacElement _ in root.WalkVisualTree())
            totalElements++;
        Assert.True(totalElements >= 100, $"Expected >= 100 elements in tree, got {totalElements}.");

        // Warm up JIT past TieredCompilation Tier-1 promotion (~30 calls) and internal reusable snapshot buffer capacity.
        const int warmupIterations = 60;
        for (int i = 0; i < warmupIterations; i++)
        {
            root.StepAnimations(0.016);
            _ = root.GetNextAnimationWakeDelaySeconds();
        }

        const int iterations = 200;

#if NET8_0_OR_GREATER
        // Run up to 3 trials and keep the best measurement so background Tier-1 recompilation
        // during the first trial cannot introduce spurious one-time allocation noise on CI.
        long bestStepAllocatedBytes = long.MaxValue;
        long bestWakeAllocatedBytes = long.MaxValue;
        double bestElapsedMs = double.MaxValue;

        for (int trial = 0; trial < 3; trial++)
        {
            long allocBeforeStep = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                Assert.False(root.StepAnimations(0.016));
            }
            sw.Stop();
            long stepAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocBeforeStep;

            long allocBeforeWake = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < iterations; i++)
            {
                Assert.Null(root.GetNextAnimationWakeDelaySeconds());
            }
            long wakeAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocBeforeWake;

            if (stepAllocatedBytes < bestStepAllocatedBytes)
                bestStepAllocatedBytes = stepAllocatedBytes;
            if (wakeAllocatedBytes < bestWakeAllocatedBytes)
                bestWakeAllocatedBytes = wakeAllocatedBytes;
            if (sw.Elapsed.TotalMilliseconds < bestElapsedMs)
                bestElapsedMs = sw.Elapsed.TotalMilliseconds;

            if (bestStepAllocatedBytes <= 256 && bestWakeAllocatedBytes <= 64)
                break;
        }

        Assert.False(root.HasPendingRender);

        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "[StepAnimations Benchmark] elements={0}, iterations={1}, bestElapsed={2:F3}ms, stepAlloc={3}B ({4:F2}B/iter), wakeAlloc={5}B",
            totalElements,
            iterations,
            bestElapsedMs,
            bestStepAllocatedBytes,
            bestStepAllocatedBytes / (double)iterations,
            bestWakeAllocatedBytes));

        Assert.True(
            bestStepAllocatedBytes <= 256,
            $"Expected near-zero managed allocations for {iterations} steady-state StepAnimations calls, actual {bestStepAllocatedBytes} bytes.");
        Assert.True(
            bestWakeAllocatedBytes <= 64,
            $"Expected zero managed allocations for {iterations} steady-state GetNextAnimationWakeDelaySeconds calls, actual {bestWakeAllocatedBytes} bytes.");
#else
        // On .NET Framework 4.8, avoid asserting process-wide GC.CollectionCount(0) == 0 (parallel tests can
        // trigger Gen0 collections on other threads) and use median-of-trials with a CI-safe ceiling.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        const int trials = 5;
        var trialMs = new double[trials];
        int gen0Before = GC.CollectionCount(0);

        for (int t = 0; t < trials; t++)
        {
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                Assert.False(root.StepAnimations(0.016));
                Assert.Null(root.GetNextAnimationWakeDelaySeconds());
            }
            sw.Stop();
            trialMs[t] = sw.Elapsed.TotalMilliseconds;
        }

        int gen0Delta = GC.CollectionCount(0) - gen0Before;
        double medianMs = ComputeMedian(trialMs);

        Assert.False(root.HasPendingRender);

        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "[StepAnimations Benchmark net48] elements={0}, iterations={1}, medianElapsed={2:F3}ms, gen0Collections={3}",
            totalElements,
            iterations,
            medianMs,
            gen0Delta));

        Assert.True(
            medianMs < 1500.0,
            $"Expected fast steady-state StepAnimations loop (median across {trials} trials < 1500ms), took {medianMs:F2}ms.");
#endif
    }

    [Fact]
    public void Benchmark_LiquidGlassCardGrid_PerformanceModesEnforceCachingAndBlurReductionInvariants()
    {
        const int width = 640;
        const int height = 420;
        const int cols = 4;
        const int rows = 3;
        const int measuredFrames = 9;

        var cardRects = new MacRect[cols * rows];
        var cardTitles = new string[cols * rows];
        float cardW = (width - 50f) / cols;
        float cardH = (height - 40f) / rows;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                int idx = (r * cols) + c;
                cardRects[idx] = new MacRect(
                    10f + c * (cardW + 10f),
                    10f + r * (cardH + 10f),
                    cardW,
                    cardH);
                cardTitles[idx] = $"液态玻璃卡片 #{idx + 1}";
            }
        }

        var radius = new MacCornerRadius(14f);
        var shadow = new MacBoxShadow(0f, 8f, 24f, 0f, MacColor.FromRgba(0, 0, 0, 0.28));
        var blurStyle = new MacBackdropBlurStyle(
            BlurRadius: 32f,
            TintColor: MacColor.FromRgba(255, 255, 255, 0.22),
            SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.55),
            BorderThickness: 1f,
            NoiseOpacity: 0f,
            TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.60));
        var titleStyle = new MacTextStyle("SF Pro Text", 13f, MacFontWeight.SemiBold, Color: MacColor.White, LineHeight: 18f);
        var subtitleStyle = new MacTextStyle("SF Pro Text", 11.5f, MacFontWeight.Regular, Color: MacColor.FromRgba(255, 255, 255, 0.82), LineHeight: 16f);

        // Warm up JIT past Tier-1 promotion (>= 45 invocations across all three modes) on a tiny surface.
        var warmupRects = new[] { new MacRect(10f, 10f, 140f, 80f) };
        var warmupTitles = new[] { "Warmup 预热" };
        using (SkiaSurfaceHost jitHost = SkiaSurfaceHost.CreateSoftware(160, 100))
        {
            for (int i = 0; i < 15; i++)
            {
                jitHost.ApplyPerformanceMode(MacPerformanceMode.HighQuality);
                RenderGridFrame(jitHost, 160, 100, warmupRects, warmupTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
                jitHost.ApplyPerformanceMode(MacPerformanceMode.Balanced);
                RenderGridFrame(jitHost, 160, 100, warmupRects, warmupTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
                jitHost.ApplyPerformanceMode(MacPerformanceMode.PowerSaver);
                RenderGridFrame(jitHost, 160, 100, warmupRects, warmupTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
            }
        }

        // Verify deterministic policy table invariants across the three performance profiles.
        Assert.Equal(1.0f, MacPerformancePolicy.GetBackdropBlurScale(MacPerformanceMode.HighQuality));
        Assert.Equal(0.5f, MacPerformancePolicy.GetBackdropBlurScale(MacPerformanceMode.Balanced));
        Assert.Equal(0.0f, MacPerformancePolicy.GetBackdropBlurScale(MacPerformanceMode.PowerSaver));
        Assert.False(MacPerformancePolicy.UseShadowBitmapCache(MacPerformanceMode.HighQuality));
        Assert.True(MacPerformancePolicy.UseShadowBitmapCache(MacPerformanceMode.Balanced));
        Assert.False(MacPerformancePolicy.UseShadowBitmapCache(MacPerformanceMode.PowerSaver));
        Assert.False(MacPerformancePolicy.UseFastNoBlurShadow(MacPerformanceMode.HighQuality));
        Assert.False(MacPerformancePolicy.UseFastNoBlurShadow(MacPerformanceMode.Balanced));
        Assert.True(MacPerformancePolicy.UseFastNoBlurShadow(MacPerformanceMode.PowerSaver));

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);

        // 1. HighQuality: populates and hits full-res Gaussian backdrop blur + mask blur + squircle/font caches.
        host.ApplyPerformanceMode(MacPerformanceMode.HighQuality);
        RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        long hqBlurHitsBefore = SkiaBlurFilterCache.Shared.CacheHits;
        long hqSquircleHitsBefore = SquirclePathCache.Shared.CacheHits;
        long hqFontHitsBefore = SkiaFontCache.Shared.CacheHits;
        var hqSamples = new double[measuredFrames];
        for (int i = 0; i < measuredFrames; i++)
        {
            var sw = Stopwatch.StartNew();
            RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
            sw.Stop();
            hqSamples[i] = sw.Elapsed.TotalMilliseconds;
        }
        long hqBlurHitsDelta = SkiaBlurFilterCache.Shared.CacheHits - hqBlurHitsBefore;
        long hqSquircleHitsDelta = SquirclePathCache.Shared.CacheHits - hqSquircleHitsBefore;
        long hqFontHitsDelta = SkiaFontCache.Shared.CacheHits - hqFontHitsBefore;
        byte[] hqPixels = host.CopyPixelsBgra();

        // 2. Balanced: hits cached shadow bitmaps + squircle/font caches on repeated frames.
        host.ApplyPerformanceMode(MacPerformanceMode.Balanced);
        RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        long balancedShadowHitsBefore = SkiaShadowBitmapCache.Shared.CacheHits;
        long balancedSquircleHitsBefore = SquirclePathCache.Shared.CacheHits;
        var balancedSamples = new double[measuredFrames];
        for (int i = 0; i < measuredFrames; i++)
        {
            var sw = Stopwatch.StartNew();
            RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
            sw.Stop();
            balancedSamples[i] = sw.Elapsed.TotalMilliseconds;
        }
        long balancedShadowHitsDelta = SkiaShadowBitmapCache.Shared.CacheHits - balancedShadowHitsBefore;
        long balancedSquircleHitsDelta = SquirclePathCache.Shared.CacheHits - balancedSquircleHitsBefore;
        byte[] balancedPixels = host.CopyPixelsBgra();

        // 2b. Balanced with GPU-equivalent Gaussian backdrop blur forced on software:
        // verifies the half-resolution downsampled blur filter cache is populated and reused across cards/frames.
        RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle, forceSoftwareBackdropBlur: true);
        long balancedHalfBlurHitsBefore = SkiaBlurFilterCache.Shared.CacheHits;
        for (int i = 0; i < 2; i++)
        {
            RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle, forceSoftwareBackdropBlur: true);
        }
        long balancedHalfBlurHitsDelta = SkiaBlurFilterCache.Shared.CacheHits - balancedHalfBlurHitsBefore;

        // 3. PowerSaver: skips multi-pass Gaussian backdrop blur and shadow bitmap cache while still hitting squircle cache.
        host.ApplyPerformanceMode(MacPerformanceMode.PowerSaver);
        RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        long psSquircleHitsBefore = SquirclePathCache.Shared.CacheHits;
        var powerSaverSamples = new double[measuredFrames];
        for (int i = 0; i < measuredFrames; i++)
        {
            var sw = Stopwatch.StartNew();
            RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
            sw.Stop();
            powerSaverSamples[i] = sw.Elapsed.TotalMilliseconds;
        }
        long psSquircleHitsDelta = SquirclePathCache.Shared.CacheHits - psSquircleHitsBefore;
        byte[] powerSaverPixels = host.CopyPixelsBgra();

        double hqMedianMs = ComputeMedian(hqSamples);
        double balancedMedianMs = ComputeMedian(balancedSamples);
        double powerSaverMedianMs = ComputeMedian(powerSaverSamples);
        double powerVsHqMae = ComputeMeanAbsRgbDiff(hqPixels, powerSaverPixels);

        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "[Liquid Glass 12-Card Grid 640x420] medianMs: HQ={0:F2}, Balanced={1:F2}, PowerSaver={2:F2} | hits: hqBlur={3}, balShadow={4}, balHalfBlur={5}, psSquircle={6}, psVsHqMAE={7:F2}",
            hqMedianMs,
            balancedMedianMs,
            powerSaverMedianMs,
            hqBlurHitsDelta,
            balancedShadowHitsDelta,
            balancedHalfBlurHitsDelta,
            psSquircleHitsDelta,
            powerVsHqMae));

        // Deterministic structural invariants: cache reuse across repeated frames.
        int expectedCardDraws = cardRects.Length * measuredFrames;
        Assert.True(
            hqBlurHitsDelta >= expectedCardDraws,
            $"Expected HighQuality repeated frames to hit SkiaBlurFilterCache >= {expectedCardDraws} times, got {hqBlurHitsDelta}.");
        Assert.True(
            hqSquircleHitsDelta >= expectedCardDraws,
            $"Expected HighQuality repeated frames to hit SquirclePathCache >= {expectedCardDraws} times, got {hqSquircleHitsDelta}.");
        Assert.True(
            hqFontHitsDelta >= expectedCardDraws,
            $"Expected HighQuality repeated frames to hit SkiaFontCache >= {expectedCardDraws} times, got {hqFontHitsDelta}.");
        Assert.True(
            balancedShadowHitsDelta >= expectedCardDraws,
            $"Expected Balanced repeated frames to hit SkiaShadowBitmapCache >= {expectedCardDraws} times, got {balancedShadowHitsDelta}.");
        Assert.True(
            balancedHalfBlurHitsDelta >= cardRects.Length * 2,
            $"Expected Balanced downsampled backdrop blur to hit SkiaBlurFilterCache >= {cardRects.Length * 2} times, got {balancedHalfBlurHitsDelta}.");
        Assert.True(
            balancedSquircleHitsDelta >= expectedCardDraws,
            $"Expected Balanced repeated frames to hit SquirclePathCache >= {expectedCardDraws} times, got {balancedSquircleHitsDelta}.");
        Assert.True(
            psSquircleHitsDelta >= expectedCardDraws,
            $"Expected PowerSaver repeated frames to hit SquirclePathCache >= {expectedCardDraws} times, got {psSquircleHitsDelta}.");

        // PowerSaver skips multi-pass Gaussian backdrop blur (boosting frosted vibrancy tint instead),
        // producing measurably distinct pixel output vs HighQuality while all three render valid frames.
        Assert.Equal(width * height * 4, hqPixels.Length);
        Assert.Equal(width * height * 4, balancedPixels.Length);
        Assert.Equal(width * height * 4, powerSaverPixels.Length);
        Assert.True(
            powerVsHqMae > 1.0,
            $"Expected PowerSaver (no Gaussian blur + boosted tint) to differ visibly from HighQuality, MAE={powerVsHqMae:F2}.");

        // Generous CI-safe median frame-time ceilings (resistant to shared-VM CPU preemption spikes).
        Assert.True(hqMedianMs < 4000.0, $"HighQuality median frame time exceeded CI budget: {hqMedianMs:F2}ms.");
        Assert.True(balancedMedianMs < 2000.0, $"Balanced median frame time exceeded CI budget: {balancedMedianMs:F2}ms.");
        Assert.True(powerSaverMedianMs < 2000.0, $"PowerSaver median frame time exceeded CI budget: {powerSaverMedianMs:F2}ms.");
    }

    [Fact]
    public void Benchmark_PartialRepaintSingleButton_In1280x800_30CardLiquidGlassWindow_MatchesPixelsAndReducesWork()
    {
        MacPerformanceMode originalMode = MacConfig.PerformanceMode;
        try
        {
            MacConfig.SetPerformanceMode(MacPerformanceMode.Balanced);

            const int width = 1280;
            const int height = 800;
            var viewport = new MacSize(width, height);

            var syncButton = new MacPushButton("Sync Now", MacButtonVariant.Primary)
            {
                Width = 100f,
                Height = 36f
            };

            var toolbar = new MacStackPanel(MacOrientation.Horizontal, 12f)
            {
                Height = 44f
            };
            toolbar.AddChild(syncButton);
            toolbar.AddChild(new MacLabel("30-Card Liquid Glass Dashboard"));

            var cardGrid = new MacUniformGrid(columns: 6, rows: 5, spacing: 10f);
            for (int i = 0; i < 30; i++)
            {
                cardGrid.Add(new MacCard($"Service {i + 1}", "Active • 99.9%")
                {
                    UseLiquidGlass = true,
                    Content = new MacLabel($"Node #{i + 1} 正常")
                });
            }

            var layout = new MacDockPanel
            {
                Padding = new MacThickness(14f)
            };
            layout.Add(toolbar, MacDock.Top);
            layout.Add(cardGrid);

            var root = new MacWindowRoot(MacTheme.Dark(MacVisualStyle.LiquidGlass))
            {
                Content = layout
            };

            using SkiaSurfaceHost fullHost = SkiaSurfaceHost.CreateSoftware(width, height);
            using SkiaSurfaceHost partialHost = SkiaSurfaceHost.CreateSoftware(width, height);
            fullHost.ApplyPerformanceMode(MacPerformanceMode.Balanced);
            partialHost.ApplyPerformanceMode(MacPerformanceMode.Balanced);

            // Warm up layout, JIT past Tier-1 (>= 50 render passes), and all Skia caches on both paths.
            for (int i = 0; i < 25; i++)
            {
                root.EnablePartialRepaint = false;
                root.InvalidateVisual(null);
                root.RenderToCanvas(fullHost.BorrowCanvas(), viewport);
                fullHost.Flush();

                root.EnablePartialRepaint = true;
                syncButton.InvalidateVisual();
                root.RenderToCanvas(partialHost.BorrowCanvas(), viewport);
                partialHost.Flush();
            }

            // Pixel equivalence check: render identical initial full frame onto both hosts, then mutate
            // pure visual state on syncButton and compare partial dirty-rect output against full repaint.
            syncButton.Opacity = 1.0f;
            root.EnablePartialRepaint = false;
            root.InvalidateVisual(null);
            root.RenderToCanvas(fullHost.BorrowCanvas(), viewport);
            fullHost.Flush();

            root.InvalidateVisual(null);
            root.RenderToCanvas(partialHost.BorrowCanvas(), viewport);
            partialHost.Flush();
            byte[] baselinePixels = partialHost.CopyPixelsBgra();

            syncButton.Opacity = 0.65f;
            int partialCountBeforeEq = root.PartialRepaintFrameCount;
            root.EnablePartialRepaint = true;
            root.RenderToCanvas(partialHost.BorrowCanvas(), viewport);
            partialHost.Flush();
            Assert.True(root.LastFrameWasPartialRepaint);
            Assert.Equal(partialCountBeforeEq + 1, root.PartialRepaintFrameCount);
            byte[] partialPixels = partialHost.CopyPixelsBgra();

            root.EnablePartialRepaint = false;
            root.InvalidateVisual(null);
            root.RenderToCanvas(fullHost.BorrowCanvas(), viewport);
            fullHost.Flush();
            byte[] fullPixels = fullHost.CopyPixelsBgra();

            // Verify syncButton region actually changed from baseline and matches full repaint output.
            double buttonChangeMae = ComputeMeanAbsRgbDiffInRect(baselinePixels, partialPixels, width, height, syncButton.Bounds);
            int maxChannelDiff = ComputeMaxAbsChannelDiff(fullPixels, partialPixels, width, out int diffX, out int diffY, out int diffCh);
            Assert.True(
                buttonChangeMae > 1.0,
                $"Expected partial repaint to update syncButton pixels (MAE vs baseline > 1.0), got {buttonChangeMae:F2}.");
            Assert.True(
                maxChannelDiff <= 2,
                $"Expected partial repaint pixel output to match full repaint (max channel diff <= 2), actual max diff={maxChannelDiff} at ({diffX},{diffY}) ch={diffCh} dirty={root.LastFrameDirtyRect} btn={syncButton.Bounds}.");

            // Interleaved median-of-15 timing measurement to avoid thermal/VM burst skew.
            const int iterations = 15;
            var fullSamples = new double[iterations];
            var partialSamples = new double[iterations];
            int partialFramesBefore = root.PartialRepaintFrameCount;

            for (int i = 0; i < iterations; i++)
            {
                root.EnablePartialRepaint = false;
                syncButton.InvalidateVisual();
                var swFull = Stopwatch.StartNew();
                root.RenderToCanvas(fullHost.BorrowCanvas(), viewport);
                fullHost.Flush();
                swFull.Stop();
                fullSamples[i] = swFull.Elapsed.TotalMilliseconds;

                root.EnablePartialRepaint = true;
                syncButton.InvalidateVisual();
                var swPartial = Stopwatch.StartNew();
                root.RenderToCanvas(partialHost.BorrowCanvas(), viewport);
                partialHost.Flush();
                swPartial.Stop();
                partialSamples[i] = swPartial.Elapsed.TotalMilliseconds;

                Assert.True(root.LastFrameWasPartialRepaint);
            }

            int partialFramesAdded = root.PartialRepaintFrameCount - partialFramesBefore;
            double fullMedianMs = ComputeMedian(fullSamples);
            double partialMedianMs = ComputeMedian(partialSamples);
            double speedup = fullMedianMs / Math.Max(0.001, partialMedianMs);

            _output.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "[1280x800 30-Card Liquid Glass Partial Repaint] fullMedian={0:F2}ms/f, partialMedian={1:F2}ms/f, speedup={2:F2}x, dirtyArea={3:F2}%, culled={4}, partialFrames=+{5}, maxPixelDiff={6}",
                fullMedianMs,
                partialMedianMs,
                speedup,
                root.Telemetry.LastDirtyAreaPercent,
                root.Telemetry.CulledElementCount,
                partialFramesAdded,
                maxChannelDiff));

            // Deterministic structural work-reduction invariants (zero VM timing sensitivity).
            Assert.Equal(iterations, partialFramesAdded);
            Assert.True(root.LastFrameWasPartialRepaint);
            Assert.True(
                root.Telemetry.LastDirtyAreaPercent > 0f && root.Telemetry.LastDirtyAreaPercent < 5f,
                $"Expected button partial repaint dirty area in (0%, 5%), got {root.Telemetry.LastDirtyAreaPercent:F2}%.");
            Assert.True(
                root.Telemetry.CulledElementCount >= 20,
                $"Expected >= 20 culled cards during top-left button repaint, got {root.Telemetry.CulledElementCount}.");

            // CI-safe timing assertions using median of 15 interleaved samples.
            Assert.True(
                partialMedianMs < 500.0,
                $"Expected partial repaint median frame time < 500ms on CI, actual {partialMedianMs:F2}ms.");
            Assert.True(
                partialMedianMs <= fullMedianMs + 5.0,
                $"Expected partial repaint median ({partialMedianMs:F2}ms/f) not to regress behind full repaint ({fullMedianMs:F2}ms/f).");
        }
        finally
        {
            MacConfig.SetPerformanceMode(originalMode);
        }
    }

    private static void RenderGridFrame(
        SkiaSurfaceHost host,
        int width,
        int height,
        MacRect[] cardRects,
        string[] titles,
        MacCornerRadius radius,
        MacBoxShadow shadow,
        MacBackdropBlurStyle blurStyle,
        MacTextStyle titleStyle,
        MacTextStyle subtitleStyle,
        bool forceSoftwareBackdropBlur = false)
    {
        SkiaMacCanvas canvas = host.BorrowCanvas();
        canvas.ForceSoftwareBackdropBlur = forceSoftwareBackdropBlur;
        canvas.Clear(MacColor.FromHex("#141923"));
        canvas.DrawRect(
            new MacRect(0f, 0f, width, height),
            MacLinearGradientBrush.Horizontal(MacColor.FromHex("#2E1A47"), MacColor.FromHex("#0A4C8A")));

        for (int i = 0; i < cardRects.Length; i++)
        {
            MacRect rect = cardRects[i];
            canvas.DrawShadow(rect, radius, shadow, squircle: true);
            canvas.DrawBackdropBlur(rect, radius, blurStyle, squircle: true);
            canvas.DrawText(titles[i], new MacRect(rect.X + 10f, rect.Y + 12f, rect.Width - 20f, 22f), titleStyle);
            canvas.DrawText("60–360Hz Cached", new MacRect(rect.X + 10f, rect.Y + 38f, rect.Width - 20f, 20f), subtitleStyle);
        }

        canvas.ForceSoftwareBackdropBlur = false;
        host.Flush();
    }

    private static double ComputeMedian(double[] samples)
    {
        var copy = new double[samples.Length];
        Array.Copy(samples, copy, samples.Length);
        Array.Sort(copy);
        int mid = copy.Length / 2;
        return (copy.Length & 1) == 1 ? copy[mid] : (copy[mid - 1] + copy[mid]) * 0.5;
    }

    private static double ComputeMeanAbsRgbDiff(byte[] a, byte[] b)
    {
        int len = Math.Min(a.Length, b.Length);
        if (len < 4)
            return 0.0;

        long sum = 0;
        int pixels = len / 4;
        for (int i = 0; i < pixels; i++)
        {
            int idx = i * 4;
            sum += Math.Abs(a[idx] - b[idx]);
            sum += Math.Abs(a[idx + 1] - b[idx + 1]);
            sum += Math.Abs(a[idx + 2] - b[idx + 2]);
        }

        return sum / (double)(pixels * 3);
    }

    private static double ComputeMeanAbsRgbDiffInRect(byte[] a, byte[] b, int width, int height, MacRect rect)
    {
        int x0 = Math.Max(0, (int)Math.Floor(rect.Left));
        int y0 = Math.Max(0, (int)Math.Floor(rect.Top));
        int x1 = Math.Min(width, (int)Math.Ceiling(rect.Right));
        int y1 = Math.Min(height, (int)Math.Ceiling(rect.Bottom));
        if (x1 <= x0 || y1 <= y0)
            return 0.0;

        long sum = 0;
        int count = 0;
        for (int y = y0; y < y1; y++)
        {
            int rowStart = y * width * 4;
            for (int x = x0; x < x1; x++)
            {
                int idx = rowStart + (x * 4);
                sum += Math.Abs(a[idx] - b[idx]);
                sum += Math.Abs(a[idx + 1] - b[idx + 1]);
                sum += Math.Abs(a[idx + 2] - b[idx + 2]);
                count++;
            }
        }

        return count == 0 ? 0.0 : sum / (double)(count * 3);
    }

    private static int ComputeMaxAbsChannelDiff(byte[] a, byte[] b, int width, out int maxX, out int maxY, out int maxCh)
    {
        int len = Math.Min(a.Length, b.Length);
        int maxDiff = 0;
        maxX = 0;
        maxY = 0;
        maxCh = 0;
        for (int i = 0; i < len; i++)
        {
            int d = Math.Abs(a[i] - b[i]);
            if (d > maxDiff)
            {
                maxDiff = d;
                int px = i / 4;
                maxX = px % width;
                maxY = px / width;
                maxCh = i % 4;
            }
        }

        return maxDiff;
    }
}

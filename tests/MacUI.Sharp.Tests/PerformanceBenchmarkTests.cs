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

        // Warm up JIT and internal reusable snapshot buffer capacity.
        for (int i = 0; i < 10; i++)
        {
            root.StepAnimations(0.016);
            _ = root.GetNextAnimationWakeDelaySeconds();
        }

        const int iterations = 200;

#if NET8_0_OR_GREATER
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

        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "[StepAnimations Benchmark] elements={0}, iterations={1}, elapsed={2:F3}ms, stepAlloc={3}B ({4:F2}B/iter), wakeAlloc={5}B",
            totalElements,
            iterations,
            sw.Elapsed.TotalMilliseconds,
            stepAllocatedBytes,
            stepAllocatedBytes / (double)iterations,
            wakeAllocatedBytes));

        Assert.True(
            stepAllocatedBytes <= 256,
            $"Expected near-zero managed allocations for {iterations} steady-state StepAnimations calls, actual {stepAllocatedBytes} bytes.");
        Assert.True(
            wakeAllocatedBytes <= 64,
            $"Expected zero managed allocations for {iterations} steady-state GetNextAnimationWakeDelaySeconds calls, actual {wakeAllocatedBytes} bytes.");
#else
        int gen0Before = GC.CollectionCount(0);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < iterations; i++)
        {
            Assert.False(root.StepAnimations(0.016));
            Assert.Null(root.GetNextAnimationWakeDelaySeconds());
        }
        sw.Stop();
        int gen0Delta = GC.CollectionCount(0) - gen0Before;

        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "[StepAnimations Benchmark net48] elements={0}, iterations={1}, elapsed={2:F3}ms, gen0Collections={3}",
            totalElements,
            iterations,
            sw.Elapsed.TotalMilliseconds,
            gen0Delta));

        Assert.Equal(0, gen0Delta);
        Assert.True(sw.Elapsed.TotalMilliseconds < 250.0, $"Expected fast steady-state StepAnimations loop, took {sw.Elapsed.TotalMilliseconds:F2}ms.");
#endif
    }

    [Fact]
    public void Benchmark_LiquidGlassCardGrid_CachedBalancedAndPowerSaverBeatHighQualityAndColdPath()
    {
        const int width = 640;
        const int height = 420;
        const int cols = 4;
        const int rows = 3;
        const int measuredFrames = 6;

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

        // Warm up JIT cleanly on a tiny surface before clearing caches for cold vs warm measurement.
        using (SkiaSurfaceHost jitHost = SkiaSurfaceHost.CreateSoftware(160, 100))
        {
            jitHost.ApplyPerformanceMode(MacPerformanceMode.HighQuality);
            RenderGridFrame(jitHost, 160, 100, new[] { new MacRect(10f, 10f, 140f, 80f) }, new[] { "Warmup 预热" }, radius, shadow, blurStyle, titleStyle, subtitleStyle);
            jitHost.ApplyPerformanceMode(MacPerformanceMode.Balanced);
            RenderGridFrame(jitHost, 160, 100, new[] { new MacRect(10f, 10f, 140f, 80f) }, new[] { "Warmup 预热" }, radius, shadow, blurStyle, titleStyle, subtitleStyle);
            jitHost.ApplyPerformanceMode(MacPerformanceMode.PowerSaver);
            RenderGridFrame(jitHost, 160, 100, new[] { new MacRect(10f, 10f, 140f, 80f) }, new[] { "Warmup 预热" }, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        }

        // Clear caches to time a true cold uncached HighQuality frame.
        SquirclePathCache.Shared.Clear();
        SkiaBlurFilterCache.Shared.Clear();
        SkiaShadowBitmapCache.Shared.Clear();
        SkiaFontCache.Shared.Clear();
        SkiaTextMeasurer.Shared.ClearCaches();
        SkiaHarfBuzzTextShaper.Shared.ClearCache();

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);

        host.ApplyPerformanceMode(MacPerformanceMode.HighQuality);
        var swCold = Stopwatch.StartNew();
        RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        swCold.Stop();
        double coldMs = swCold.Elapsed.TotalMilliseconds;

        // Warm HighQuality loop.
        var swHq = Stopwatch.StartNew();
        for (int i = 0; i < measuredFrames; i++)
            RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        swHq.Stop();
        double hqAvgMs = swHq.Elapsed.TotalMilliseconds / measuredFrames;

        // Warm Balanced loop (1 warmup frame populates downsampled blur + shadow bitmap cache).
        host.ApplyPerformanceMode(MacPerformanceMode.Balanced);
        RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        var swBalanced = Stopwatch.StartNew();
        for (int i = 0; i < measuredFrames; i++)
            RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        swBalanced.Stop();
        double balancedAvgMs = swBalanced.Elapsed.TotalMilliseconds / measuredFrames;

        // Warm PowerSaver loop (skips Gaussian backdrop blur + fast dual-layer shadow).
        host.ApplyPerformanceMode(MacPerformanceMode.PowerSaver);
        RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        var swPowerSaver = Stopwatch.StartNew();
        for (int i = 0; i < measuredFrames; i++)
            RenderGridFrame(host, width, height, cardRects, cardTitles, radius, shadow, blurStyle, titleStyle, subtitleStyle);
        swPowerSaver.Stop();
        double powerSaverAvgMs = swPowerSaver.Elapsed.TotalMilliseconds / measuredFrames;

        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "[Liquid Glass 12-Card Grid 640x420] cold={0:F2}ms, HighQuality={1:F2}ms/f, Balanced={2:F2}ms/f ({3:F2}x vs HQ), PowerSaver={4:F2}ms/f ({5:F2}x vs HQ)",
            coldMs,
            hqAvgMs,
            balancedAvgMs,
            hqAvgMs / Math.Max(0.001, balancedAvgMs),
            powerSaverAvgMs,
            hqAvgMs / Math.Max(0.001, powerSaverAvgMs)));

        Assert.True(
            balancedAvgMs < coldMs,
            $"Expected cached Balanced ({balancedAvgMs:F2}ms) to beat cold uncached frame ({coldMs:F2}ms).");
        Assert.True(
            balancedAvgMs < hqAvgMs,
            $"Expected Balanced ({balancedAvgMs:F2}ms/f) to beat HighQuality ({hqAvgMs:F2}ms/f) on Liquid Glass card grid.");
        Assert.True(
            powerSaverAvgMs < balancedAvgMs && powerSaverAvgMs < hqAvgMs,
            $"Expected PowerSaver ({powerSaverAvgMs:F2}ms/f) to beat Balanced ({balancedAvgMs:F2}ms/f) and HighQuality ({hqAvgMs:F2}ms/f).");
    }

    [Fact]
    public void Benchmark_PartialRepaintSingleButton_In1280x800_30CardLiquidGlassWindow_BeatsFullRepaintByOver2x()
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

            using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);
            host.ApplyPerformanceMode(MacPerformanceMode.Balanced);

            // Warm up layout, JIT, and all Skia caches on both full and partial paths.
            root.EnablePartialRepaint = false;
            root.RenderToCanvas(host.BorrowCanvas(), viewport);
            host.Flush();

            root.EnablePartialRepaint = true;
            syncButton.InvalidateVisual();
            root.RenderToCanvas(host.BorrowCanvas(), viewport);
            host.Flush();

            const int iterations = 4;

            // Measure full-frame repaint.
            root.EnablePartialRepaint = false;
            var swFull = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                syncButton.InvalidateVisual();
                root.RenderToCanvas(host.BorrowCanvas(), viewport);
                host.Flush();
            }
            swFull.Stop();
            double fullAvgMs = swFull.Elapsed.TotalMilliseconds / iterations;

            // Measure single-button dirty-rect partial repaint.
            root.EnablePartialRepaint = true;
            var swPartial = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                syncButton.InvalidateVisual();
                root.RenderToCanvas(host.BorrowCanvas(), viewport);
                host.Flush();
            }
            swPartial.Stop();
            double partialAvgMs = swPartial.Elapsed.TotalMilliseconds / iterations;

            double speedup = fullAvgMs / Math.Max(0.001, partialAvgMs);

            _output.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "[1280x800 30-Card Liquid Glass Partial Repaint] full={0:F2}ms/f, partial={1:F2}ms/f, speedup={2:F2}x, dirtyArea={3:F2}%, culled={4}",
                fullAvgMs,
                partialAvgMs,
                speedup,
                root.Telemetry.LastDirtyAreaPercent,
                root.Telemetry.CulledElementCount));

            Assert.True(root.LastFrameWasPartialRepaint);
            Assert.True(
                root.Telemetry.LastDirtyAreaPercent < 10f,
                $"Expected button partial repaint dirty area < 10%, got {root.Telemetry.LastDirtyAreaPercent:F2}%.");
            Assert.True(
                root.Telemetry.CulledElementCount >= 20,
                $"Expected >= 20 culled cards during top-left button repaint, got {root.Telemetry.CulledElementCount}.");
            Assert.True(
                speedup > 2.0,
                $"Expected partial repaint ({partialAvgMs:F2}ms/f) to be > 2x faster than full repaint ({fullAvgMs:F2}ms/f), actual speedup={speedup:F2}x.");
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
        MacTextStyle subtitleStyle)
    {
        SkiaMacCanvas canvas = host.BorrowCanvas();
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

        host.Flush();
    }
}

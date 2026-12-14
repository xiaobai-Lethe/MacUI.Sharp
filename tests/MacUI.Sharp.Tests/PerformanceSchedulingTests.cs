using System.IO;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests;

public sealed class PerformanceSchedulingTests : IDisposable
{
    public PerformanceSchedulingTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacUIContext.Clear();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
    }

    [Fact]
    public void IdleMacWindowRoot_WithStaticControls_ReturnsNullWakeDelayAndZeroActiveAnimations()
    {
        var stack = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(24f)
        };
        stack.AddChild(new MacCard("Overview", "Static content")
        {
            Content = new MacLabel("No animations running")
        });
        stack.AddChild(new MacPushButton("Apply") { Width = 110f, Height = 32f });
        stack.AddChild(new MacProgressBar(45.0, 100.0) { IsIndeterminate = false, Width = 220f });
        stack.AddChild(new MacProgressRing(20f, isAnimating: false));
        stack.AddChild(new MacSkeleton(MacSkeletonShape.RoundedRect) { IsAnimated = false, Width = 200f, Height = 16f });
        stack.AddChild(new MacTextField("Unfocused input") { Width = 240f });

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(1024f, 700f));

        Assert.Null(root.GetNextAnimationWakeDelaySeconds());
        Assert.False(root.HasPendingRender);
        Assert.Equal(0, root.Telemetry.ActiveAnimationCount);
        Assert.Equal(0, root.Telemetry.ScheduledWakeCount);
        Assert.Null(root.Telemetry.NextWakeDelaySeconds);
        Assert.Equal(0, canvas.SaveDepth);
    }

    [Theory]
    [InlineData("MacTextField")]
    [InlineData("MacTextArea")]
    [InlineData("MacCodeEditor")]
    [InlineData("MacNumericUpDown")]
    [InlineData("MacOtpInput")]
    [InlineData("MacAutoCompleteBox")]
    [InlineData("MacEditableComboBox")]
    [InlineData("MacTagInput")]
    public void FocusedCaretControls_ScheduleTimedWakeDelay_SkipIdleTicks_AndInvalidateSmallCaretDirtyRect(string controlKind)
    {
        MacElement control = CreateCaretControl(controlKind);
        var container = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(24f)
        };
        container.AddChild(control);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = container };
        var mockWindow = new MockPerformanceWindow { ActiveBackend = RenderBackendType.Software };
        root.AttachPlatformWindow(mockWindow);

        var viewport = new MacSize(1200f, 800f);
        var canvas = new RecordingCanvas();

        // Render initial unfocused frame: completely idle.
        root.RenderToCanvas(canvas, viewport);
        Assert.Null(control.GetNextAnimationWakeDelaySeconds());
        Assert.Null(root.GetNextAnimationWakeDelaySeconds());

        // Focus control and settle initial focus visual frame.
        root.FocusManager.SetFocus(control);
        root.RenderToCanvas(canvas, viewport);

        double? controlWake = control.GetNextAnimationWakeDelaySeconds();
        double? rootWake = root.GetNextAnimationWakeDelaySeconds();
        Assert.True(controlWake.HasValue, $"{controlKind} should report a timed wake delay when focused.");
        Assert.True(rootWake.HasValue, $"MacWindowRoot should propagate timed wake delay for focused {controlKind}.");
        Assert.True(
            controlWake!.Value > 0.01 && controlWake.Value <= 0.55,
            $"{controlKind} expected wake delay in (0.01, 0.55], got {controlWake.Value}.");
        Assert.True(
            rootWake!.Value > 0.01 && rootWake.Value <= 0.55,
            $"Window root expected wake delay in (0.01, 0.55] for {controlKind}, got {rootWake.Value}.");

        // Short tick within the same blink half-cycle must NOT invalidate the window.
        int invalidationsBeforeSmallTick = mockWindow.InvalidateCount;
        bool stepInvalidated = root.StepAnimations(0.016);
        Assert.False(stepInvalidated, $"{controlKind} should not invalidate on a 16ms non-toggle tick.");
        Assert.Equal(invalidationsBeforeSmallTick, mockWindow.InvalidateCount);

        double? remainingAfterSmallTick = control.GetNextAnimationWakeDelaySeconds();
        Assert.True(remainingAfterSmallTick.HasValue && remainingAfterSmallTick.Value > 0.01 && remainingAfterSmallTick.Value <= 0.55);

        // Tick crossing the 0.53s blink boundary toggles caret visibility and invalidates ONLY a tiny caret dirty rect.
        control.OnAnimationTick(0.55);
        Assert.True(
            mockWindow.InvalidateCount > invalidationsBeforeSmallTick,
            $"{controlKind} should invalidate when caret visibility toggles after 0.55s.");

        canvas.Reset();
        root.RenderToCanvas(canvas, viewport);

        Assert.True(root.LastFrameWasPartialRepaint, $"{controlKind} caret blink should execute as a partial repaint.");
        Assert.True(root.LastFrameDirtyRect.HasValue);

        MacRect dirtyRect = root.LastFrameDirtyRect!.Value;
        float dirtyAreaRatio = (dirtyRect.Width * dirtyRect.Height) / (viewport.Width * viewport.Height);
        Assert.True(
            dirtyAreaRatio < 0.05f,
            $"{controlKind} caret dirty rect area ratio expected < 5%, got {dirtyAreaRatio * 100f:F2}% ({dirtyRect.Width:F1}x{dirtyRect.Height:F1}).");
        Assert.True(root.Telemetry.LastDirtyAreaPercent < 5f);
        Assert.Equal(0, canvas.SaveDepth);
    }

    [Fact]
    public void MacToastManager_ReturnsZeroDuringEnter_ThenPositiveCountdownWithoutIdleInvalidation()
    {
        var toastManager = new MacToastManager();
        var root = new MacWindowRoot(MacTheme.Light()) { Content = toastManager };
        var mockWindow = new MockPerformanceWindow { ActiveBackend = RenderBackendType.Software };
        root.AttachPlatformWindow(mockWindow);

        var viewport = new MacSize(1024f, 680f);
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, viewport);
        Assert.Null(toastManager.GetNextAnimationWakeDelaySeconds());

        toastManager.Show("Settings saved", MacAlertSeverity.Success, durationSeconds: 4.0);

        // During enter spring animation -> immediate continuous frames (0.0).
        Assert.Equal(0.0, toastManager.GetNextAnimationWakeDelaySeconds());
        Assert.Equal(0.0, root.GetNextAnimationWakeDelaySeconds());

        // Step past enter spring duration (1.0s total -> ~3.0s remaining before auto-dismiss).
        for (int i = 0; i < 60; i++)
            root.StepAnimations(1.0 / 60.0);

        double? settledWake = toastManager.GetNextAnimationWakeDelaySeconds();
        Assert.True(settledWake.HasValue);
        Assert.True(
            settledWake!.Value > 0.5 && settledWake.Value <= 3.5,
            $"Expected settled toast countdown delay > 0.5s, got {settledWake.Value}.");
        Assert.Equal(settledWake.Value, root.GetNextAnimationWakeDelaySeconds()!.Value, precision: 4);

        // Idle countdown tick must NOT invalidate the window while waiting for expiry.
        root.RenderToCanvas(canvas, viewport);
        int invalidationsBefore = mockWindow.InvalidateCount;
        bool stepInvalidated = root.StepAnimations(0.1);
        Assert.False(stepInvalidated);
        Assert.Equal(invalidationsBefore, mockWindow.InvalidateCount);

        // Advancing past remaining lifetime enters dismiss animation (0.0), then settles to completely idle (null).
        toastManager.OnAnimationTick(3.5);
        Assert.Equal(0.0, toastManager.GetNextAnimationWakeDelaySeconds());

        for (int i = 0; i < 60; i++)
            root.StepAnimations(1.0 / 60.0);

        Assert.Empty(toastManager.Items);
        Assert.Null(toastManager.GetNextAnimationWakeDelaySeconds());
        Assert.Null(root.GetNextAnimationWakeDelaySeconds());
    }

    [Fact]
    public void MacNotificationCenter_ReturnsZeroDuringEnter_ThenPositiveCountdownWithoutIdleInvalidation()
    {
        var center = new MacNotificationCenter();
        var root = new MacWindowRoot(MacTheme.Dark()) { Content = center };
        var mockWindow = new MockPerformanceWindow { ActiveBackend = RenderBackendType.Software };
        root.AttachPlatformWindow(mockWindow);

        var viewport = new MacSize(1024f, 680f);
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, viewport);
        Assert.Null(center.GetNextAnimationWakeDelaySeconds());

        center.Show("Build Succeeded", "All 5 target frameworks compiled cleanly.", MacAlertSeverity.Success, durationSeconds: 5.0);

        // During slide-in spring animation -> immediate continuous frames (0.0).
        Assert.Equal(0.0, center.GetNextAnimationWakeDelaySeconds());
        Assert.Equal(0.0, root.GetNextAnimationWakeDelaySeconds());

        // Step past slide-in spring settle (1.0s elapsed -> ~4.0s remaining).
        for (int i = 0; i < 60; i++)
            root.StepAnimations(1.0 / 60.0);

        double? settledWake = center.GetNextAnimationWakeDelaySeconds();
        Assert.True(settledWake.HasValue);
        Assert.True(
            settledWake!.Value > 0.5 && settledWake.Value <= 4.5,
            $"Expected settled notification countdown delay > 0.5s, got {settledWake.Value}.");
        Assert.Equal(settledWake.Value, root.GetNextAnimationWakeDelaySeconds()!.Value, precision: 4);

        // Idle countdown tick must NOT trigger unnecessary redraws.
        root.RenderToCanvas(canvas, viewport);
        int invalidationsBefore = mockWindow.InvalidateCount;
        bool stepInvalidated = root.StepAnimations(0.1);
        Assert.False(stepInvalidated);
        Assert.Equal(invalidationsBefore, mockWindow.InvalidateCount);

        // Expire and finish dismiss spring -> returns null when empty.
        center.OnAnimationTick(4.5);
        Assert.Equal(0.0, center.GetNextAnimationWakeDelaySeconds());

        for (int i = 0; i < 60; i++)
            root.StepAnimations(1.0 / 60.0);

        Assert.Empty(center.Items);
        Assert.Null(center.GetNextAnimationWakeDelaySeconds());
        Assert.Null(root.GetNextAnimationWakeDelaySeconds());
    }

    [Fact]
    public void MacProgressRing_SchedulesDiscreteSpokeWakeDelay_SkipsSameSpokeTick_AndInvalidatesSmallBounds()
    {
        var ring = new MacProgressRing(24f, isAnimating: true);
        var stack = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(32f)
        };
        stack.AddChild(ring);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        var mockWindow = new MockPerformanceWindow { ActiveBackend = RenderBackendType.Software };
        root.AttachPlatformWindow(mockWindow);

        var viewport = new MacSize(1200f, 800f);
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, viewport);

        double? initialWake = ring.GetNextAnimationWakeDelaySeconds();
        Assert.True(initialWake.HasValue);
        Assert.True(
            initialWake!.Value > 0.0 && initialWake.Value <= (1.0 / 12.0) + 0.01,
            $"Expected MacProgressRing wake delay in (0, 1/12 + 0.01], got {initialWake.Value}.");

        // Prime initial spoke index (step 0) and settle frame.
        ring.OnAnimationTick(0.005);
        root.RenderToCanvas(canvas, viewport);
        int invalidationsBefore = mockWindow.InvalidateCount;

        // Tiny tick staying within spoke 0 (< 1/12 = 0.0833s) must NOT invalidate.
        ring.OnAnimationTick(0.016);
        Assert.Equal(invalidationsBefore, mockWindow.InvalidateCount);

        // Crossing the 1/12s spoke boundary invalidates ONLY the ring's small bounds.
        ring.OnAnimationTick(0.085);
        Assert.True(mockWindow.InvalidateCount > invalidationsBefore);

        canvas.Reset();
        root.RenderToCanvas(canvas, viewport);
        Assert.True(root.LastFrameWasPartialRepaint);
        Assert.True(root.LastFrameDirtyRect.HasValue);
        MacRect dirtyRect = root.LastFrameDirtyRect!.Value;
        Assert.True(dirtyRect.Contains(ring.Bounds.Center));
        float areaRatio = (dirtyRect.Width * dirtyRect.Height) / (viewport.Width * viewport.Height);
        Assert.True(areaRatio < 0.05f, $"Expected small progress ring dirty area < 5%, got {areaRatio * 100f:F2}%.");

        ring.IsAnimating = false;
        Assert.Null(ring.GetNextAnimationWakeDelaySeconds());
        Assert.Null(root.GetNextAnimationWakeDelaySeconds());
    }

    [Fact]
    public void LowFrequencyIndicators_MacProgressBarAndMacSkeleton_SlowCadenceAcrossPerformanceModes()
    {
        MacPerformanceMode originalMode = MacConfig.PerformanceMode;
        try
        {
            VerifyLowFrequencyCadence(() => new MacProgressBar { IsIndeterminate = true, Width = 220f });
            VerifyLowFrequencyCadence(() => new MacSkeleton(MacSkeletonShape.RoundedRect) { IsAnimated = true, Width = 220f, Height = 16f });

            var idleBar = new MacProgressBar(50.0, 100.0) { IsIndeterminate = false };
            Assert.Null(idleBar.GetNextAnimationWakeDelaySeconds());

            var idleSkeleton = new MacSkeleton { IsAnimated = false };
            Assert.Null(idleSkeleton.GetNextAnimationWakeDelaySeconds());
        }
        finally
        {
            MacConfig.SetPerformanceMode(originalMode);
        }
    }

    [Fact]
    public void MacConfig_PerformanceModeAndFrameRatePolicy_SyncToAttachedCapabilityWindowAndAllowHighCaps()
    {
        MacPerformanceMode originalPerf = MacConfig.PerformanceMode;
        MacFrameRateLimitMode originalFpsMode = MacConfig.FrameRateMode;
        int originalTargetFps = MacConfig.TargetFps;

        var observedPerfModes = new List<MacPerformanceMode>();
        var observedFpsPolicies = new List<(MacFrameRateLimitMode Mode, int TargetFps)>();

        Action<MacPerformanceMode> onPerfChanged = m => observedPerfModes.Add(m);
        Action<MacFrameRateLimitMode, int> onFpsChanged = (m, fps) => observedFpsPolicies.Add((m, fps));

        MacConfig.PerformanceModeChanged += onPerfChanged;
        MacConfig.FrameRatePolicyChanged += onFpsChanged;

        try
        {
            Assert.Equal(MacPerformanceMode.Balanced, MacConfig.PerformanceMode);
            Assert.Equal(MacFrameRateLimitMode.AutoVSync, MacConfig.FrameRateMode);
            Assert.Equal(0, MacConfig.TargetFps);
            Assert.False(MacConfig.UnlockFrameRate);

            var root = new MacWindowRoot();
            var perfWindow = new MockPerformanceWindow();
            using IDisposable attachment = MacConfig.AttachWindow(root, perfWindow);

            Assert.Equal(1, perfWindow.ApplyPerformanceModeCalls);
            Assert.Equal(MacPerformanceMode.Balanced, perfWindow.LastAppliedPerformanceMode);
            Assert.Equal(1, perfWindow.ApplyFrameRatePolicyCalls);
            Assert.Equal(MacFrameRateLimitMode.AutoVSync, perfWindow.LastAppliedFrameRateMode);
            Assert.Equal(0, perfWindow.LastAppliedTargetFps);

            // PerformanceMode changes raise event and sync to attached IPerformanceWindowCapability.
            MacConfig.PerformanceMode = MacPerformanceMode.PowerSaver;
            Assert.Equal(MacPerformanceMode.PowerSaver, MacConfig.PerformanceMode);
            Assert.Equal(MacPerformanceMode.PowerSaver, perfWindow.LastAppliedPerformanceMode);
            Assert.Single(observedPerfModes);
            Assert.Equal(MacPerformanceMode.PowerSaver, observedPerfModes[0]);

            // Redundant assignment must not re-fire event.
            MacConfig.PerformanceMode = MacPerformanceMode.PowerSaver;
            Assert.Single(observedPerfModes);

            MacConfig.PerformanceMode = MacPerformanceMode.HighQuality;
            Assert.Equal(MacPerformanceMode.HighQuality, perfWindow.LastAppliedPerformanceMode);
            Assert.Equal(2, observedPerfModes.Count);

            // Arbitrary high FixedCap values (144, 240, 360, 1000) are preserved without clamping at 240!
            int[] highCaps = { 144, 240, 360, 1000 };
            for (int i = 0; i < highCaps.Length; i++)
            {
                int cap = highCaps[i];
                MacConfig.TargetFps = cap;
                Assert.Equal(MacFrameRateLimitMode.FixedCap, MacConfig.FrameRateMode);
                Assert.Equal(cap, MacConfig.TargetFps);
                Assert.False(MacConfig.UnlockFrameRate);
                Assert.Equal(MacFrameRateLimitMode.FixedCap, perfWindow.LastAppliedFrameRateMode);
                Assert.Equal(cap, perfWindow.LastAppliedTargetFps);
            }

            // UnlockFrameRate switches to Unlimited and syncs cleanly.
            MacConfig.UnlockFrameRate = true;
            Assert.True(MacConfig.UnlockFrameRate);
            Assert.Equal(MacFrameRateLimitMode.Unlimited, MacConfig.FrameRateMode);
            Assert.Equal(MacFrameRateLimitMode.Unlimited, perfWindow.LastAppliedFrameRateMode);

            // Turning off UnlockFrameRate restores FixedCap (since TargetFps is still 1000).
            MacConfig.UnlockFrameRate = false;
            Assert.False(MacConfig.UnlockFrameRate);
            Assert.Equal(MacFrameRateLimitMode.FixedCap, MacConfig.FrameRateMode);
            Assert.Equal(1000, MacConfig.TargetFps);

            // Setting TargetFps to 0 returns to AutoVSync.
            MacConfig.TargetFps = 0;
            Assert.Equal(MacFrameRateLimitMode.AutoVSync, MacConfig.FrameRateMode);
            Assert.Equal(0, MacConfig.TargetFps);
            Assert.True(observedFpsPolicies.Count >= 6);
        }
        finally
        {
            MacConfig.PerformanceModeChanged -= onPerfChanged;
            MacConfig.FrameRatePolicyChanged -= onFpsChanged;
            MacConfig.SetPerformanceMode(originalPerf);
            MacConfig.SetFrameRateLimit(originalFpsMode, originalTargetFps);
        }
    }

    [Fact]
    public void MacPerformancePolicy_EffectiveFrameIntervalAndVSyncDecision_CoversAllModesAndCaps()
    {
        // Unlimited always returns 0.0ms interval and disables VSync.
        Assert.Equal(0.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.HighQuality, MacFrameRateLimitMode.Unlimited, 0, 144));
        Assert.Equal(0.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.Balanced, MacFrameRateLimitMode.Unlimited, 360, 60));
        Assert.Equal(0.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.PowerSaver, MacFrameRateLimitMode.Unlimited, 0, 60));
        Assert.False(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.Balanced, MacFrameRateLimitMode.Unlimited, 0, 144));
        Assert.False(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.HighQuality, MacFrameRateLimitMode.Unlimited, 60, 60));

        // FixedCap supports 144 / 240 / 360 / 1000 FPS with VSync disabled whenever cap != monitor Hz.
        Assert.Equal(1000.0 / 144.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.Balanced, MacFrameRateLimitMode.FixedCap, 144, 60), precision: 4);
        Assert.Equal(1000.0 / 240.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.Balanced, MacFrameRateLimitMode.FixedCap, 240, 60), precision: 4);
        Assert.Equal(1000.0 / 360.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.Balanced, MacFrameRateLimitMode.FixedCap, 360, 144), precision: 4);
        Assert.Equal(1.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.Balanced, MacFrameRateLimitMode.FixedCap, 1000, 144), precision: 4);

        Assert.False(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.Balanced, MacFrameRateLimitMode.FixedCap, 360, 144));
        Assert.False(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.Balanced, MacFrameRateLimitMode.FixedCap, 120, 60));
        Assert.True(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.Balanced, MacFrameRateLimitMode.FixedCap, 144, 144));

        // AutoVSync enables VSync and follows display Hz (PowerSaver caps Auto at 60Hz on >60Hz displays).
        Assert.Equal(1000.0 / 144.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.Balanced, MacFrameRateLimitMode.AutoVSync, 0, 144), precision: 4);
        Assert.Equal(1000.0 / 60.0, MacPerformancePolicy.GetEffectiveFrameIntervalMs(MacPerformanceMode.PowerSaver, MacFrameRateLimitMode.AutoVSync, 0, 144), precision: 4);
        Assert.True(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.Balanced, MacFrameRateLimitMode.AutoVSync, 0, 144));
        Assert.True(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.HighQuality, MacFrameRateLimitMode.AutoVSync, 0, 60));
        Assert.True(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.PowerSaver, MacFrameRateLimitMode.AutoVSync, 0, 60));
        Assert.False(MacPerformancePolicy.ShouldEnableVSync(MacPerformanceMode.PowerSaver, MacFrameRateLimitMode.AutoVSync, 0, 144));
    }

    [Fact]
    public void MacAppBuilder_ConfiguresPerformanceModeHighTargetFpsAndUnlimitedFrameRate()
    {
        MacPerformanceMode originalPerf = MacConfig.PerformanceMode;
        MacFrameRateLimitMode originalFpsMode = MacConfig.FrameRateMode;
        int originalTargetFps = MacConfig.TargetFps;

        try
        {
            var hostA = new FakePlatformHost();
            MacApp.Create()
                .UseHost(hostA)
                .UseTitle("High-FPS Test")
                .UsePerformanceMode(MacPerformanceMode.HighQuality)
                .UseTargetFps(360)
                .UseContent(new MacLabel("360 FPS"))
                .Run();

            Assert.NotNull(hostA.LastPlatformOptions);
            Assert.Equal(MacPerformanceMode.HighQuality, hostA.LastPlatformOptions!.PerformanceMode);
            Assert.Equal(MacFrameRateLimitMode.FixedCap, hostA.LastPlatformOptions.FrameRateMode);
            Assert.Equal(360, hostA.LastPlatformOptions.TargetFps);
            Assert.Equal(MacPerformanceMode.HighQuality, MacConfig.PerformanceMode);
            Assert.Equal(360, MacConfig.TargetFps);

            var hostB = new FakePlatformHost();
            MacApp.Create()
                .UseHost(hostB)
                .UseTitle("Unlimited FPS Test")
                .UsePerformanceMode(MacPerformanceMode.PowerSaver)
                .UseUnlimitedFrameRate(true)
                .UseContent(new MacLabel("Unlocked"))
                .Run();

            Assert.NotNull(hostB.LastPlatformOptions);
            Assert.Equal(MacPerformanceMode.PowerSaver, hostB.LastPlatformOptions!.PerformanceMode);
            Assert.Equal(MacFrameRateLimitMode.Unlimited, hostB.LastPlatformOptions.FrameRateMode);
            Assert.True(MacConfig.UnlockFrameRate);
            Assert.Equal(MacFrameRateLimitMode.Unlimited, MacConfig.FrameRateMode);
        }
        finally
        {
            MacConfig.SetPerformanceMode(originalPerf);
            MacConfig.SetFrameRateLimit(originalFpsMode, originalTargetFps);
        }
    }

    [Fact]
    public void Win32PlatformHost_ResolveInitialTargetFps_SupportsHighCapsWithoutClampingAt240()
    {
        Assert.Equal(144, Win32PlatformHost.ResolveInitialTargetFps(new MacPlatformOptions { TargetFps = 144 }));
        Assert.Equal(240, Win32PlatformHost.ResolveInitialTargetFps(new MacPlatformOptions { TargetFps = 240 }));
        Assert.Equal(360, Win32PlatformHost.ResolveInitialTargetFps(new MacPlatformOptions { TargetFps = 360 }));
        Assert.Equal(1000, Win32PlatformHost.ResolveInitialTargetFps(new MacPlatformOptions { TargetFps = 1000 }));
        Assert.Equal(MacPerformancePolicy.MinExplicitFps, Win32PlatformHost.ResolveInitialTargetFps(new MacPlatformOptions { TargetFps = 5 }));
        Assert.Equal(MacPerformancePolicy.MaxExplicitFps, Win32PlatformHost.ResolveInitialTargetFps(new MacPlatformOptions { TargetFps = 50000 }));

        int autoHz = Win32PlatformHost.ResolveInitialTargetFps(new MacPlatformOptions { TargetFps = 0 });
        Assert.InRange(autoHz, 30, 1000);
    }

    [Fact]
    public void Win32AngleEglPresenter_GetCandidateAngleLibraryPaths_PrefersArchNativeSubdirectoriesBeforeRoot()
    {
        string baseDir = Path.Combine("C:", "MacUIApp");

        IReadOnlyList<string> x64Paths = Win32AngleEglPresenter.GetCandidateAngleLibraryPaths(baseDir, Architecture.X64);
        Assert.Equal(4, x64Paths.Count);
        Assert.Equal(Path.Combine(baseDir, "runtimes", "win-x64", "native", "av_libglesv2.dll"), x64Paths[0]);
        Assert.Equal(Path.Combine(baseDir, "x64", "av_libglesv2.dll"), x64Paths[1]);
        Assert.Equal(Path.Combine(baseDir, "av_libglesv2.dll"), x64Paths[2]);
        Assert.Equal("av_libGLESv2.dll", x64Paths[3]);

        IReadOnlyList<string> arm64Paths = Win32AngleEglPresenter.GetCandidateAngleLibraryPaths(baseDir, Architecture.Arm64);
        Assert.Equal(Path.Combine(baseDir, "runtimes", "win-arm64", "native", "av_libglesv2.dll"), arm64Paths[0]);
        Assert.Equal(Path.Combine(baseDir, "arm64", "av_libglesv2.dll"), arm64Paths[1]);
        Assert.Equal(Path.Combine(baseDir, "av_libglesv2.dll"), arm64Paths[2]);

        IReadOnlyList<string> x86Paths = Win32AngleEglPresenter.GetCandidateAngleLibraryPaths(baseDir, Architecture.X86);
        Assert.Equal(Path.Combine(baseDir, "runtimes", "win-x86", "native", "av_libglesv2.dll"), x86Paths[0]);
        Assert.Equal(Path.Combine(baseDir, "x86", "av_libglesv2.dll"), x86Paths[1]);
        Assert.Equal(Path.Combine(baseDir, "av_libglesv2.dll"), x86Paths[2]);
    }

    private static void VerifyLowFrequencyCadence(Func<MacElement> factory)
    {
        double hqDelay = MeasureModeCadence(factory, MacPerformanceMode.HighQuality, subStepSeconds: 0.010, boundaryStepSeconds: 0.010);
        double balancedDelay = MeasureModeCadence(factory, MacPerformanceMode.Balanced, subStepSeconds: 0.020, boundaryStepSeconds: 0.020);
        double powerSaverDelay = MeasureModeCadence(factory, MacPerformanceMode.PowerSaver, subStepSeconds: 0.035, boundaryStepSeconds: 0.020);

        Assert.InRange(hqDelay, 0.014, 0.019);
        Assert.InRange(balancedDelay, 0.030, 0.036);
        Assert.InRange(powerSaverDelay, 0.047, 0.053);
        Assert.True(hqDelay < balancedDelay && balancedDelay < powerSaverDelay,
            $"Expected cadence to slow from HighQuality ({hqDelay:F4}s) -> Balanced ({balancedDelay:F4}s) -> PowerSaver ({powerSaverDelay:F4}s).");
    }

    private static double MeasureModeCadence(
        Func<MacElement> factory,
        MacPerformanceMode mode,
        double subStepSeconds,
        double boundaryStepSeconds)
    {
        MacConfig.SetPerformanceMode(mode);
        MacElement control = factory();
        var root = new MacWindowRoot(MacTheme.Light()) { Content = control };
        var mockWindow = new MockPerformanceWindow { ActiveBackend = RenderBackendType.Software };
        root.AttachPlatformWindow(mockWindow);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 360f));

        double? wake = control.GetNextAnimationWakeDelaySeconds();
        Assert.True(wake.HasValue);

        int before = mockWindow.InvalidateCount;
        control.OnAnimationTick(subStepSeconds);
        Assert.Equal(before, mockWindow.InvalidateCount);

        control.OnAnimationTick(boundaryStepSeconds);
        Assert.True(mockWindow.InvalidateCount > before);

        return wake!.Value;
    }

    private static MacElement CreateCaretControl(string controlKind)
    {
        return controlKind switch
        {
            "MacTextField" => new MacTextField("Search") { Width = 240f, Text = "Hello" },
            "MacTextArea" => new MacTextArea("Notes") { Width = 260f, Height = 100f, Text = "Line 1\nLine 2" },
            "MacCodeEditor" => new MacCodeEditor { Width = 320f, Height = 140f, Text = "int x = 42;" },
            "MacNumericUpDown" => new MacNumericUpDown(42.0, 0.0, 100.0) { Width = 180f },
            "MacOtpInput" => new MacOtpInput(6),
            "MacAutoCompleteBox" => new MacAutoCompleteBox("Filter...") { Width = 240f, Text = "Mac" },
            "MacEditableComboBox" => new MacEditableComboBox("Select...") { Width = 240f, Text = "Alpha" },
            "MacTagInput" => new MacTagInput("Add tag...") { Width = 260f },
            _ => throw new ArgumentOutOfRangeException(nameof(controlKind), controlKind, "Unsupported caret control.")
        };
    }

    private sealed class FakePlatformHost : IPlatformHost
    {
        public string PlatformName => "FakePerformanceHost";
        public MacPlatformOptions? LastPlatformOptions { get; private set; }
        public MockPerformanceWindow? CreatedWindow { get; private set; }

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        {
            LastPlatformOptions = platformOptions;
            CreatedWindow = new MockPerformanceWindow { Title = windowOptions.Title };
            return CreatedWindow;
        }

        public void Run(IPlatformWindow mainWindow)
        {
        }

        public void RequestExit()
        {
        }

        public void PostToUiThread(Action action) => action();

        public void Dispose()
        {
            CreatedWindow?.Dispose();
        }
    }

    private sealed class MockPerformanceWindow : IPlatformWindow, IPerformanceWindowCapability
    {
        public IntPtr NativeHandle => IntPtr.Zero;
        public MacSize ClientSize => new(1200f, 800f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend { get; set; } = RenderBackendType.Software;
        public string RendererDescription => "MockPerformance";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "MockPerformance", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; } = MacWindowMinimizeEffect.None;
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost => null;
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public bool SupportsPreservedBackBuffer { get; set; } = true;
        public bool IsRetainedGpuLayerActive { get; set; }
        public long GpuResourceCacheBytes { get; set; }
        public Func<double?>? NextWakeDelayProvider { get; set; }

        public int InvalidateCount { get; private set; }
        public int ApplyPerformanceModeCalls { get; private set; }
        public MacPerformanceMode LastAppliedPerformanceMode { get; private set; } = MacPerformanceMode.Balanced;
        public int ApplyFrameRatePolicyCalls { get; private set; }
        public MacFrameRateLimitMode LastAppliedFrameRateMode { get; private set; } = MacFrameRateLimitMode.AutoVSync;
        public int LastAppliedTargetFps { get; private set; }
        public int PurgeIdleResourcesCalls { get; private set; }

        public void ApplyPerformanceMode(MacPerformanceMode mode)
        {
            ApplyPerformanceModeCalls++;
            LastAppliedPerformanceMode = mode;
        }

        public void ApplyFrameRatePolicy(MacFrameRateLimitMode mode, int targetFps)
        {
            ApplyFrameRatePolicyCalls++;
            LastAppliedFrameRateMode = mode;
            LastAppliedTargetFps = targetFps;
        }

        public void PurgeIdleResources() => PurgeIdleResourcesCalls++;

        public void Show() { }
        public void Close() { }
        public void Minimize() { }
        public void ToggleMaximize() { }
        public void BeginWindowDrag() { }
        public void SetCursor(MacCursorType cursor) { }
        public void Invalidate() => InvalidateCount++;
        public void PlayMinimizeEffectPreview() { }
        public void PlayMaximizeEffectPreview() { }
        public void SetImeCaretRect(MacRect dipRect) { }
        public void SetWindowIcon(MacImageSource? icon) { }
        public void SetBackdrop(MacWindowBackdropType backdrop) { }
        public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0) { }
        public void Dispose() { }

        public event Action<IMacCanvas, MacSize, float>? RenderFrame { add { } remove { } }
        public event Action<MacSize>? Resized { add { } remove { } }
        public event Action<float>? DpiChanged { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerReleased { add { } remove { } }
        public event Action? PointerExited { add { } remove { } }
        public event Action<MacScrollEventArgs>? ScrollWheel { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyDown { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyUp { add { } remove { } }
        public event Action<MacTextInputEventArgs>? TextInput { add { } remove { } }
        public event Action<MacImeCompositionEventArgs>? ImeComposition { add { } remove { } }
        public event Action<bool>? ActivationChanged { add { } remove { } }
        public event Action<MacWindowClosingEventArgs>? Closing { add { } remove { } }
        public event Action<MacFileDropEventArgs>? FilesDropped { add { } remove { } }
        public event Action<MacThemeMode>? SystemThemeChanged { add { } remove { } }
        public event Action? Closed { add { } remove { } }
    }
}

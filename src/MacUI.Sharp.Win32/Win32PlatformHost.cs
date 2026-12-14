using System.Collections.Concurrent;
using System.Diagnostics;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Windows desktop platform host implementing Win32 message pumping, dynamic VSync and unlocked FPS support,
/// event-driven timed wakeups, idle GPU cache purging, and cross-thread UI dispatching.
/// </summary>
public sealed class Win32PlatformHost : IPlatformHost
{
    private const double ImmediateWakeThresholdSeconds = 0.0005;
    private const uint IdleWaitMs = 250;
    private const double HighResTimerHoldMs = 250.0;

    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private readonly object _windowsLock = new();
    private readonly object _policyLock = new();
    private readonly List<Win32Window> _windows = new();
    private readonly List<Win32Window> _pendingDisposeWindows = new();
    private readonly List<Win32Window> _renderSnapshot = new();
    private Win32Window? _mainWindow;
    private MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private MacFrameRateLimitMode _frameRateMode = MacFrameRateLimitMode.AutoVSync;
    private int _configuredTargetFps;
    private int _targetFps = 60;
    private bool _exitRequested;
    private bool _disposed;

    static Win32PlatformHost()
    {
        // Enable Per-Monitor V2 DPI awareness before ANY user32.dll call (such as EnumDisplaySettingsW)
        // so Windows never falls back to blurry DWM bitmap scaling even without an app.manifest.
        Win32Native.TryEnablePerMonitorDpiAwareness();
        RegisterTrayBackend();
        if (PlatformInfo.IsWindows)
            MacFileDialog.RegisterProvider(new Win32FileDialogProvider());
        MacApp.RegisterWindowsHostFactory(
            () => new Win32PlatformHost(),
            (win, isDark) =>
            {
                if (win is Win32Window w)
                    w.SetDarkTitleBarHint(isDark);
            });
    }

    public Win32PlatformHost()
    {
        Win32Native.TryEnablePerMonitorDpiAwareness();
        RegisterTrayBackend();
        DetectedRefreshRateHz = Win32Native.QueryPrimaryMonitorRefreshRate();
        lock (_policyLock)
        {
            _performanceMode = MacConfig.PerformanceMode;
            _frameRateMode = MacConfig.FrameRateMode;
            _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps);
            UpdateEffectiveTargetFpsLocked();
        }
    }

    private static void RegisterTrayBackend()
    {
        if (PlatformInfo.IsWindows)
            MacTrayIcon.PlatformBackendFactory = owner => PlatformInfo.IsWindows ? new Win32TrayIcon(owner) : null;
    }

    public string PlatformName => "Windows (Win32)";

    /// <summary>
    /// Gets the primary monitor refresh rate detected via <see cref="Win32Native.QueryPrimaryMonitorRefreshRate"/>
    /// (clamped to <c>[30 .. 1000]</c> Hz, fallback <c>60</c> Hz).
    /// </summary>
    public int DetectedRefreshRateHz { get; private set; }

    /// <summary>
    /// Gets the current effective active-animation target frame rate used by the message loop
    /// (<c>0</c> when unlocked via <see cref="MacFrameRateLimitMode.Unlimited"/>).
    /// </summary>
    public int TargetFps
    {
        get
        {
            lock (_policyLock)
                return _targetFps;
        }
    }

    /// <summary>
    /// Resolves the initial animation frame rate for the supplied platform options.
    /// When <see cref="MacPlatformOptions.TargetFps"/> is positive, normalizes via
    /// <see cref="MacPerformancePolicy.NormalizeTargetFps(int)"/> (<c>15..10000</c> FPS);
    /// otherwise automatically uses the primary display's native refresh rate.
    /// </summary>
    public static int ResolveInitialTargetFps(MacPlatformOptions? options)
    {
        if (options != null && options.TargetFps > 0)
            return MacPerformancePolicy.NormalizeTargetFps(options.TargetFps);

        return Win32Native.QueryPrimaryMonitorRefreshRate();
    }

    /// <summary>
    /// Resolves the optimal animation frame rate for the supplied platform options.
    /// When <see cref="MacPlatformOptions.TargetFps"/> is less than or equal to <c>0</c>,
    /// automatically uses the primary display's native refresh rate (e.g. 60 / 120 / 144 / 240 / 360 Hz).
    /// When <see cref="MacPlatformOptions.TargetFps"/> is positive, normalizes up to 10,000 FPS.
    /// </summary>
    public static int GetOptimalRefreshRate(MacPlatformOptions? options) =>
        ResolveInitialTargetFps(options);

    public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
    {
        if (!PlatformInfo.IsWindows)
            throw new PlatformNotSupportedException("Win32PlatformHost can only create windows on Windows.");

        var effectiveOptions = platformOptions ?? new MacPlatformOptions
        {
            PerformanceMode = MacConfig.PerformanceMode,
            FrameRateMode = MacConfig.FrameRateMode,
            TargetFps = MacConfig.TargetFps,
            RenderOnDemand = MacConfig.RenderOnDemand
        };

        DetectedRefreshRateHz = Win32Native.QueryPrimaryMonitorRefreshRate();

        int normalizedFps = MacPerformancePolicy.NormalizeTargetFps(effectiveOptions.TargetFps);
        MacFrameRateLimitMode effectiveMode =
            effectiveOptions.FrameRateMode == MacFrameRateLimitMode.AutoVSync && normalizedFps > 0
                ? MacFrameRateLimitMode.FixedCap
                : effectiveOptions.FrameRateMode;

        lock (_policyLock)
        {
            _performanceMode = effectiveOptions.PerformanceMode;
            _frameRateMode = effectiveMode;
            _configuredTargetFps = normalizedFps;
            UpdateEffectiveTargetFpsLocked();
        }

        if (effectiveOptions.EnablePerMonitorDpi)
            Win32Native.TryEnablePerMonitorDpiAwareness();

        var window = new Win32Window(windowOptions, effectiveOptions);
        void OnWindowClosed()
        {
            window.Closed -= OnWindowClosed;
            HandleWindowClosed(window);
        }

        window.Closed += OnWindowClosed;
        lock (_windowsLock)
        {
            _windows.Add(window);
        }

        return window;
    }

    public void Run(IPlatformWindow mainWindow)
    {
        if (mainWindow == null)
            throw new ArgumentNullException(nameof(mainWindow));

        if (mainWindow is not Win32Window win32Main)
            throw new ArgumentException("Window must be created by Win32PlatformHost.", nameof(mainWindow));

        _mainWindow = win32Main;
        _exitRequested = false;

        using IDisposable uiSyncContext = MacDispatcher.InstallSynchronizationContext(this);

        // Initialize active loop policy from mainWindow (which reflects either explicit MacPlatformOptions
        // or policies applied during MacWindowRoot.AttachPlatformWindow / MacConfig.AttachWindow).
        MacPerformanceMode lastWindowPerfMode = win32Main.PerformanceMode;
        MacFrameRateLimitMode lastWindowFrameRateMode = win32Main.FrameRateMode;
        int lastWindowTargetFps = win32Main.ConfiguredTargetFps;
        lock (_policyLock)
        {
            _performanceMode = lastWindowPerfMode;
            _frameRateMode = lastWindowFrameRateMode;
            _configuredTargetFps = lastWindowTargetFps;
            UpdateEffectiveTargetFpsLocked();
        }

        void OnPerformanceModeChanged(MacPerformanceMode mode)
        {
            lock (_policyLock)
            {
                _performanceMode = mode;
                UpdateEffectiveTargetFpsLocked();
            }

            PostToUiThread(() => SyncPerformanceModeToWindows(mode));
        }

        void OnFrameRatePolicyChanged(MacFrameRateLimitMode mode, int targetFps)
        {
            int normalized = MacPerformancePolicy.NormalizeTargetFps(targetFps);
            lock (_policyLock)
            {
                _frameRateMode = mode;
                _configuredTargetFps = normalized;
                UpdateEffectiveTargetFpsLocked();
            }

            PostToUiThread(() => SyncFrameRatePolicyToWindows(mode, normalized));
        }

        MacConfig.PerformanceModeChanged += OnPerformanceModeChanged;
        MacConfig.FrameRatePolicyChanged += OnFrameRatePolicyChanged;
        win32Main.Closed += OnMainWindowClosed;
        win32Main.Show();

        var stopwatch = Stopwatch.StartNew();
        double nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
        double lastActiveRenderAtMs = nextFrameAtMs;
        double idleSinceMs = -1.0;
        bool purgedDuringCurrentIdle = false;
        bool highResTimerActive = false;

        try
        {
            while (!_exitRequested && !win32Main.IsClosed)
            {
                while (Win32Native.PeekMessageW(out var msg, IntPtr.Zero, 0, 0, Win32Native.PM_REMOVE))
                {
                    if (msg.message == Win32Native.WM_QUIT)
                    {
                        _exitRequested = true;
                        break;
                    }

                    Win32Native.TranslateMessage(ref msg);
                    Win32Native.DispatchMessageW(ref msg);
                }

                if (_exitRequested || win32Main.IsClosed)
                    break;

                DrainUiQueue();
                DisposePendingClosedWindows();

                SyncPolicyFromWindowIfChanged(
                    win32Main,
                    ref lastWindowPerfMode,
                    ref lastWindowFrameRateMode,
                    ref lastWindowTargetFps);

                GetActivePolicy(
                    out MacPerformanceMode perfMode,
                    out MacFrameRateLimitMode fpsMode,
                    out int configuredFps);

                double frameIntervalMs = MacPerformancePolicy.GetEffectiveFrameIntervalMs(
                    perfMode,
                    fpsMode,
                    configuredFps,
                    DetectedRefreshRateHz);

                long nowTicks = Stopwatch.GetTimestamp();
                double? minWakeDelaySec = GetMinRemainingWakeDelaySeconds(nowTicks, out bool hasImmediateContinuous);

                if (minWakeDelaySec.HasValue && minWakeDelaySec.Value <= ImmediateWakeThresholdSeconds)
                {
                    // Case 1: Immediate render needed (explicit invalidation, continuous animation, or due timed wake).
                    idleSinceMs = -1.0;
                    purgedDuringCurrentIdle = false;

                    if (!hasImmediateContinuous)
                    {
                        // A scheduled timed wakeup (e.g. 530ms caret blink, 83ms progress ring, 3.5s toast countdown)
                        // just expired: step & render due timed windows without forcing high-resolution timer.
                        RenderDueWindows(nowTicks);
                        double afterRenderMs = stopwatch.Elapsed.TotalMilliseconds;
                        nextFrameAtMs = afterRenderMs;

                        double? afterTimedDelaySec = GetMinRemainingWakeDelaySeconds(
                            Stopwatch.GetTimestamp(),
                            out bool transitionedToContinuous);
                        if (transitionedToContinuous &&
                            afterTimedDelaySec.HasValue &&
                            afterTimedDelaySec.Value <= ImmediateWakeThresholdSeconds)
                        {
                            lastActiveRenderAtMs = afterRenderMs;
                        }
                    }
                    else if (frameIntervalMs <= 0.0)
                    {
                        // Subcase 1A: Unlocked FPS (MacFrameRateLimitMode.Unlimited) — run completely uncapped
                        // while active animations/transitions are running, draining Win32 input every iteration.
                        if (highResTimerActive && (stopwatch.Elapsed.TotalMilliseconds - lastActiveRenderAtMs) > HighResTimerHoldMs)
                        {
                            Win32Native.TryEndHighResolutionTimer(1);
                            highResTimerActive = false;
                        }

                        RenderDueWindows(nowTicks);
                        lastActiveRenderAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        nextFrameAtMs = lastActiveRenderAtMs;
                    }
                    else
                    {
                        // Subcase 1B: Paced FPS (AutoVSync or FixedCap).
                        if (!highResTimerActive)
                            highResTimerActive = Win32Native.TryBeginHighResolutionTimer(1);

                        double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                        if (nowMs >= nextFrameAtMs)
                        {
                            RenderDueWindows(nowTicks);
                            lastActiveRenderAtMs = stopwatch.Elapsed.TotalMilliseconds;

                            double targetNext = nextFrameAtMs + frameIntervalMs;
                            if (targetNext < lastActiveRenderAtMs)
                                targetNext = lastActiveRenderAtMs;
                            else if (targetNext > lastActiveRenderAtMs + frameIntervalMs)
                                targetNext = lastActiveRenderAtMs + frameIntervalMs;
                            nextFrameAtMs = targetNext;
                        }

                        if (_uiQueue.IsEmpty)
                        {
                            double? afterDelaySec = GetMinRemainingWakeDelaySeconds(
                                Stopwatch.GetTimestamp(),
                                out bool stillContinuous);
                            if (stillContinuous &&
                                afterDelaySec.HasValue &&
                                afterDelaySec.Value <= ImmediateWakeThresholdSeconds)
                            {
                                double remainingMs = nextFrameAtMs - stopwatch.Elapsed.TotalMilliseconds;
                                if (remainingMs > 1.8)
                                {
                                    uint maxActiveWaitMs = (uint)MathHelper.Clamp((int)Math.Ceiling(frameIntervalMs), 1, 50);
                                    uint waitMs = (uint)Math.Min(maxActiveWaitMs, Math.Max(1, (int)Math.Floor(remainingMs - 1.0)));
                                    Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, waitMs, Win32Native.QS_ALLINPUT);
                                }
                                else if (remainingMs > 0.15)
                                {
                                    Thread.Yield();
                                }
                            }
                        }
                    }
                }
                else if (minWakeDelaySec.HasValue)
                {
                    // Case 2: Event-driven timed future wake (> 0.5 ms, e.g. 530ms caret blink, 83ms spinner, 3.5s toast).
                    idleSinceMs = -1.0;
                    purgedDuringCurrentIdle = false;

                    if (_uiQueue.IsEmpty)
                    {
                        double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                        if (highResTimerActive && (nowMs - lastActiveRenderAtMs) > HighResTimerHoldMs)
                        {
                            Win32Native.TryEndHighResolutionTimer(1);
                            highResTimerActive = false;
                        }

                        int rawWaitMs = (int)Math.Ceiling(minWakeDelaySec.Value * 1000.0);
                        uint waitMs = (uint)MathHelper.Clamp(rawWaitMs, 1, 1000);
                        Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, waitMs, Win32Native.QS_ALLINPUT);
                        nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                    }
                }
                else if (_uiQueue.IsEmpty)
                {
                    // Case 3: Completely idle (0.0% CPU & 0.0% GPU, with automatic idle GPU resource cache purge).
                    double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                    if (idleSinceMs < 0.0)
                    {
                        idleSinceMs = nowMs;
                        purgedDuringCurrentIdle = false;
                    }

                    if (!purgedDuringCurrentIdle)
                    {
                        double purgeDelayMs = MacPerformancePolicy.GetIdlePurgeDelaySeconds(perfMode) * 1000.0;
                        if ((nowMs - idleSinceMs) >= purgeDelayMs)
                        {
                            PurgeIdleResourcesAllWindows();
                            purgedDuringCurrentIdle = true;
                        }
                    }

                    if (highResTimerActive && (nowMs - lastActiveRenderAtMs) > HighResTimerHoldMs)
                    {
                        Win32Native.TryEndHighResolutionTimer(1);
                        highResTimerActive = false;
                    }

                    Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, IdleWaitMs, Win32Native.QS_ALLINPUT);
                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }
            }
        }
        finally
        {
            if (highResTimerActive)
                Win32Native.TryEndHighResolutionTimer(1);

            MacConfig.PerformanceModeChanged -= OnPerformanceModeChanged;
            MacConfig.FrameRatePolicyChanged -= OnFrameRatePolicyChanged;
            win32Main.Closed -= OnMainWindowClosed;
            DrainUiQueue();
            DisposePendingClosedWindows();
        }
    }

    public void RequestExit()
    {
        _exitRequested = true;
        if (PlatformInfo.IsWindows)
            Win32Native.PostQuitMessage(0);
    }

    public void PostToUiThread(Action action)
    {
        if (action == null)
            return;

        _uiQueue.Enqueue(action);

        IntPtr wakeHwnd = IntPtr.Zero;
        Win32Window? mainWindow = _mainWindow;
        if (mainWindow != null && !mainWindow.IsClosed && mainWindow.NativeHandle != IntPtr.Zero)
        {
            wakeHwnd = mainWindow.NativeHandle;
        }
        else
        {
            lock (_windowsLock)
            {
                for (int i = 0; i < _windows.Count; i++)
                {
                    Win32Window candidate = _windows[i];
                    if (!candidate.IsClosed && candidate.NativeHandle != IntPtr.Zero)
                    {
                        wakeHwnd = candidate.NativeHandle;
                        break;
                    }
                }
            }
        }

        if (wakeHwnd != IntPtr.Zero)
            Win32Native.PostMessageW(wakeHwnd, Win32Native.WM_MACUI_WAKE, IntPtr.Zero, IntPtr.Zero);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        List<Win32Window> toDispose;
        lock (_windowsLock)
        {
            toDispose = new List<Win32Window>(_windows.Count + _pendingDisposeWindows.Count);
            toDispose.AddRange(_windows);
            for (int i = 0; i < _pendingDisposeWindows.Count; i++)
            {
                Win32Window pending = _pendingDisposeWindows[i];
                if (!toDispose.Contains(pending))
                    toDispose.Add(pending);
            }

            _windows.Clear();
            _pendingDisposeWindows.Clear();
        }

        _renderSnapshot.Clear();
        for (int i = 0; i < toDispose.Count; i++)
            toDispose[i].Dispose();

        _mainWindow = null;
    }

    private void OnMainWindowClosed()
    {
        _exitRequested = true;
        Win32Native.PostQuitMessage(0);
    }

    private void HandleWindowClosed(Win32Window window)
    {
        if (_disposed || ReferenceEquals(window, _mainWindow))
            return;

        bool shouldScheduleDispose = false;
        lock (_windowsLock)
        {
            _windows.Remove(window);
            if (!window.IsDisposed && !_pendingDisposeWindows.Contains(window))
            {
                _pendingDisposeWindows.Add(window);
                shouldScheduleDispose = true;
            }
        }

        if (shouldScheduleDispose)
            PostToUiThread(DisposePendingClosedWindows);
    }

    private void DisposePendingClosedWindows()
    {
        List<Win32Window> toDispose;
        lock (_windowsLock)
        {
            if (_pendingDisposeWindows.Count == 0)
                return;

            toDispose = new List<Win32Window>(_pendingDisposeWindows);
            _pendingDisposeWindows.Clear();
        }

        for (int i = 0; i < toDispose.Count; i++)
            toDispose[i].Dispose();
    }

    private void DrainUiQueue()
    {
        while (_uiQueue.TryDequeue(out Action? action))
        {
            action();
        }
    }

    private void FillRenderSnapshot()
    {
        _renderSnapshot.Clear();
        bool hasClosedSecondary = false;
        lock (_windowsLock)
        {
            for (int i = 0; i < _windows.Count; i++)
            {
                Win32Window w = _windows[i];
                if (w.IsClosed)
                {
                    if (!ReferenceEquals(w, _mainWindow))
                        hasClosedSecondary = true;
                    continue;
                }

                _renderSnapshot.Add(w);
            }

            if (hasClosedSecondary)
            {
                for (int i = _windows.Count - 1; i >= 0; i--)
                {
                    Win32Window w = _windows[i];
                    if (w.IsClosed && !ReferenceEquals(w, _mainWindow))
                    {
                        _windows.RemoveAt(i);
                        if (!w.IsDisposed && !_pendingDisposeWindows.Contains(w))
                            _pendingDisposeWindows.Add(w);
                    }
                }
            }
        }
    }

    private void UpdateEffectiveTargetFpsLocked()
    {
        if (_frameRateMode == MacFrameRateLimitMode.Unlimited)
        {
            _targetFps = 0;
            return;
        }

        if (_frameRateMode == MacFrameRateLimitMode.FixedCap && _configuredTargetFps > 0)
        {
            _targetFps = _configuredTargetFps;
            return;
        }

        int displayHz = DetectedRefreshRateHz > 0 ? DetectedRefreshRateHz : 60;
        _targetFps = _performanceMode == MacPerformanceMode.PowerSaver
            ? Math.Min(displayHz, 60)
            : displayHz;
    }

    private void GetActivePolicy(
        out MacPerformanceMode perfMode,
        out MacFrameRateLimitMode fpsMode,
        out int configuredFps)
    {
        lock (_policyLock)
        {
            perfMode = _performanceMode;
            fpsMode = _frameRateMode;
            configuredFps = _configuredTargetFps;
        }
    }

    private void SyncPolicyFromWindowIfChanged(
        Win32Window mainWindow,
        ref MacPerformanceMode lastWindowPerfMode,
        ref MacFrameRateLimitMode lastWindowFrameRateMode,
        ref int lastWindowTargetFps)
    {
        MacPerformanceMode winPerf = mainWindow.PerformanceMode;
        MacFrameRateLimitMode winFpsMode = mainWindow.FrameRateMode;
        int winFps = mainWindow.ConfiguredTargetFps;

        if (winPerf == lastWindowPerfMode &&
            winFpsMode == lastWindowFrameRateMode &&
            winFps == lastWindowTargetFps)
        {
            return;
        }

        lastWindowPerfMode = winPerf;
        lastWindowFrameRateMode = winFpsMode;
        lastWindowTargetFps = winFps;

        lock (_policyLock)
        {
            _performanceMode = winPerf;
            _frameRateMode = winFpsMode;
            _configuredTargetFps = winFps;
            UpdateEffectiveTargetFpsLocked();
        }
    }

    private void SyncPerformanceModeToWindows(MacPerformanceMode mode)
    {
        FillRenderSnapshot();
        try
        {
            for (int i = 0; i < _renderSnapshot.Count; i++)
            {
                Win32Window w = _renderSnapshot[i];
                if (!w.IsClosed && w.PerformanceMode != mode)
                    w.ApplyPerformanceMode(mode);
            }
        }
        finally
        {
            _renderSnapshot.Clear();
        }
    }

    private void SyncFrameRatePolicyToWindows(MacFrameRateLimitMode mode, int targetFps)
    {
        int normalized = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        FillRenderSnapshot();
        try
        {
            for (int i = 0; i < _renderSnapshot.Count; i++)
            {
                Win32Window w = _renderSnapshot[i];
                if (!w.IsClosed && (w.FrameRateMode != mode || w.ConfiguredTargetFps != normalized))
                    w.ApplyFrameRatePolicy(mode, normalized);
            }
        }
        finally
        {
            _renderSnapshot.Clear();
        }
    }

    private static double? ComputeRemainingWakeDelaySeconds(
        Win32Window window,
        long nowTicks,
        out bool isImmediateContinuous)
    {
        isImmediateContinuous = false;
        double? rawDelay = window.GetNextWakeDelaySeconds();
        if (!rawDelay.HasValue)
            return null;

        double delay = rawDelay.Value;
        if (double.IsNaN(delay) || double.IsInfinity(delay) || delay <= ImmediateWakeThresholdSeconds)
        {
            isImmediateContinuous = true;
            return 0.0;
        }

        long lastTicks = window.LastRenderTimestampTicks;
        double elapsedSec = lastTicks > 0 && nowTicks > lastTicks
            ? (nowTicks - lastTicks) / (double)Stopwatch.Frequency
            : 0.0;

        double remaining = delay - elapsedSec;
        return remaining <= ImmediateWakeThresholdSeconds ? 0.0 : remaining;
    }

    private double? GetMinRemainingWakeDelaySeconds(long nowTicks, out bool hasImmediateContinuous)
    {
        hasImmediateContinuous = false;
        double? minDelay = null;
        FillRenderSnapshot();
        try
        {
            for (int i = 0; i < _renderSnapshot.Count; i++)
            {
                Win32Window w = _renderSnapshot[i];
                if (w.IsClosed || !w.CanRender)
                    continue;

                double? delay = ComputeRemainingWakeDelaySeconds(w, nowTicks, out bool isContinuous);
                if (!delay.HasValue)
                    continue;

                if (isContinuous)
                    hasImmediateContinuous = true;

                if (!minDelay.HasValue || delay.Value < minDelay.Value)
                    minDelay = delay.Value;
            }

            return minDelay;
        }
        finally
        {
            _renderSnapshot.Clear();
        }
    }

    private void RenderDueWindows(long nowTicks)
    {
        FillRenderSnapshot();
        try
        {
            for (int i = 0; i < _renderSnapshot.Count; i++)
            {
                Win32Window w = _renderSnapshot[i];
                if (w.IsClosed || !w.CanRender)
                    continue;

                double? remainingSec = ComputeRemainingWakeDelaySeconds(w, nowTicks, out _);
                if (remainingSec.HasValue && remainingSec.Value <= ImmediateWakeThresholdSeconds)
                    w.RenderNow();
            }
        }
        finally
        {
            _renderSnapshot.Clear();
        }
    }

    private void PurgeIdleResourcesAllWindows()
    {
        FillRenderSnapshot();
        try
        {
            for (int i = 0; i < _renderSnapshot.Count; i++)
            {
                Win32Window w = _renderSnapshot[i];
                if (!w.IsClosed)
                    w.PurgeIdleResources();
            }
        }
        finally
        {
            _renderSnapshot.Clear();
        }
    }
}

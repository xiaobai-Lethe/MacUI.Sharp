using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Linux platform host managing X11 and native Wayland display connections, event routing,
/// dynamic frame-rate policy (VSync / FixedCap / Unlimited), event-driven timed animation wakeups,
/// idle GPU cache purging, native file dialog registration, and thread-safe UI dispatching.
/// </summary>
public sealed class LinuxPlatformHost : IPlatformHost
{
    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private readonly object _windowsLock = new();
    private readonly object _x11WakeLock = new();
    private readonly AutoResetEvent _wakeEvent = new(false);
    private readonly Dictionary<IntPtr, X11Window> _windows = new();
    private readonly List<X11Window> _pendingDisposeX11Windows = new();
    private readonly List<WaylandWindow> _waylandWindows = new();
    private readonly List<WaylandWindow> _pendingDisposeWaylandWindows = new();
    private IntPtr _display;
    private IntPtr _wakeAtom;
    private IntPtr _waylandDisplay;
    private volatile MacPerformanceMode _performanceMode = MacConfig.PerformanceMode;
    private volatile MacFrameRateLimitMode _frameRateMode = MacConfig.FrameRateMode;
    private volatile int _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps);
    private volatile int _detectedDisplayHz = 60;
    private volatile bool _hasExplicitPerformanceOverride;
    private volatile bool _hasExplicitFrameRateOverride;
    private volatile bool _policySyncPending;
    private volatile bool _exitRequested;
    private volatile bool _disposed;

    static LinuxPlatformHost()
    {
        RegisterTrayBackend();
        RegisterFileDialogProvider(overwriteExisting: true);
        MacApp.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
    }

    public LinuxPlatformHost()
    {
        RegisterTrayBackend();
        RegisterFileDialogProvider(overwriteExisting: false);
    }

    public string PlatformName
    {
        get
        {
            lock (_windowsLock)
            {
                return _waylandWindows.Count > 0 && _windows.Count == 0
                    ? "Linux (Wayland)"
                    : "Linux (X11)";
            }
        }
    }

    /// <summary>
    /// Gets the detected host display refresh rate in Hz (fallback <c>60</c> Hz when unavailable).
    /// </summary>
    public int DetectedRefreshRateHz => _detectedDisplayHz;

    /// <summary>
    /// Gets the active animation target frame rate used by the Linux event loop
    /// (<c>0</c> when <see cref="MacFrameRateLimitMode.Unlimited"/> is active).
    /// </summary>
    public int TargetFps =>
        _frameRateMode == MacFrameRateLimitMode.Unlimited
            ? 0
            : (_configuredTargetFps > 0 ? _configuredTargetFps : _detectedDisplayHz);

    /// <summary>
    /// Determines whether <see cref="CreateWindow"/> should instantiate <see cref="WaylandWindow"/>
    /// instead of falling back to <see cref="X11Window"/> via XWayland.
    /// </summary>
    /// <remarks>
    /// Because <see cref="WaylandWindow"/> currently renders into an offscreen <c>SkiaSurfaceHost</c>
    /// without full <c>xdg_wm_base</c>/<c>wl_surface</c>/<c>wl_seat</c> interactive compositor presentation,
    /// native Wayland is only used when <see cref="MacPlatformOptions.PreferWayland"/> is <see langword="true"/>,
    /// a Wayland session is available, and either <see cref="MacPlatformOptions.PreferredBackends"/> explicitly
    /// requests <see cref="RenderBackendType.WaylandEgl"/> or <see cref="RenderBackendType.WaylandShm"/>,
    /// or no X11/XWayland <c>DISPLAY</c> is available.
    /// </remarks>
    public static bool ShouldUseNativeWayland(
        MacPlatformOptions? options,
        bool waylandAvailable,
        bool x11DisplayAvailable)
    {
        if (options == null || !options.PreferWayland || !waylandAvailable)
            return false;

        if (!x11DisplayAvailable)
            return true;

        IReadOnlyList<RenderBackendType>? preferred = options.PreferredBackends;
        if (preferred != null)
        {
            for (int i = 0; i < preferred.Count; i++)
            {
                RenderBackendType backend = preferred[i];
                if (backend == RenderBackendType.WaylandEgl || backend == RenderBackendType.WaylandShm)
                    return true;
            }
        }

        return false;
    }

    public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
    {
        if (!PlatformInfo.IsLinux)
            throw new PlatformNotSupportedException("LinuxPlatformHost can only create windows on Linux.");

        if (windowOptions == null)
            throw new ArgumentNullException(nameof(windowOptions));

        var effectiveOptions = platformOptions ?? new MacPlatformOptions();
        int normalizedOptionsFps = MacPerformancePolicy.NormalizeTargetFps(effectiveOptions.TargetFps);
        MacFrameRateLimitMode optionsFpsMode = effectiveOptions.FrameRateMode;
        if (normalizedOptionsFps > 0 && optionsFpsMode == MacFrameRateLimitMode.AutoVSync)
            optionsFpsMode = MacFrameRateLimitMode.FixedCap;

        bool explicitPerf = platformOptions != null &&
            platformOptions.PerformanceMode != MacPerformanceMode.Balanced;
        bool explicitFps = platformOptions != null &&
            (platformOptions.FrameRateMode != MacFrameRateLimitMode.AutoVSync || normalizedOptionsFps > 0);

        _hasExplicitPerformanceOverride = explicitPerf;
        _hasExplicitFrameRateOverride = explicitFps;
        _performanceMode = explicitPerf ? effectiveOptions.PerformanceMode : MacConfig.PerformanceMode;
        _frameRateMode = explicitFps ? optionsFpsMode : MacConfig.FrameRateMode;
        _configuredTargetFps = explicitFps
            ? normalizedOptionsFps
            : MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps);

        bool waylandAvailable = effectiveOptions.PreferWayland && WaylandNative.IsWaylandSessionAvailable();
        bool x11DisplayAvailable = _display != IntPtr.Zero ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));

        if (ShouldUseNativeWayland(effectiveOptions, waylandAvailable, x11DisplayAvailable))
        {
            WaylandWindow? waylandWindow = TryCreateWaylandWindow(windowOptions, effectiveOptions);
            if (waylandWindow != null)
            {
                waylandWindow.ApplyPerformanceMode(_performanceMode);
                waylandWindow.ApplyFrameRatePolicy(_frameRateMode, _configuredTargetFps);

                lock (_windowsLock)
                {
                    _waylandWindows.Add(waylandWindow);
                }

                waylandWindow.Closed += () => OnTrackedWaylandWindowClosed(waylandWindow);
                return waylandWindow;
            }
        }

        EnsureDisplayOpen();

        var window = new X11Window(_display, windowOptions, effectiveOptions);
        _detectedDisplayHz = window.DetectedDisplayHz;
        window.ApplyPerformanceMode(_performanceMode);
        window.ApplyFrameRatePolicy(_frameRateMode, _configuredTargetFps);

        IntPtr windowHandle = window.NativeHandle;
        lock (_windowsLock)
        {
            _windows[windowHandle] = window;
        }

        window.Closed += () => OnTrackedX11WindowClosed(windowHandle, window);
        return window;
    }

    public void Run(IPlatformWindow mainWindow)
    {
        if (mainWindow == null)
            throw new ArgumentNullException(nameof(mainWindow));

        using IDisposable uiSyncContext = MacDispatcher.InstallSynchronizationContext(this);

        if (mainWindow is WaylandWindow waylandMain)
        {
            RunWaylandLoop(waylandMain);
            return;
        }

        if (mainWindow is not X11Window x11Main)
            throw new ArgumentException("Window must be created by LinuxPlatformHost.", nameof(mainWindow));

        RunX11Loop(x11Main);
    }

    public void RequestExit()
    {
        _exitRequested = true;
        SignalWakeEvent();
        TryWakeX11EventLoop();
    }

    public void PostToUiThread(Action action)
    {
        if (action == null)
            return;

        _uiQueue.Enqueue(action);
        SignalWakeEvent();
        TryWakeX11EventLoop();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        X11Window[] x11ToDispose;
        WaylandWindow[] waylandToDispose;
        lock (_windowsLock)
        {
            var x11Set = new List<X11Window>(_windows.Count + _pendingDisposeX11Windows.Count);
            foreach (X11Window w in _windows.Values)
            {
                if (!x11Set.Contains(w))
                    x11Set.Add(w);
            }

            for (int i = 0; i < _pendingDisposeX11Windows.Count; i++)
            {
                X11Window w = _pendingDisposeX11Windows[i];
                if (!x11Set.Contains(w))
                    x11Set.Add(w);
            }

            x11ToDispose = x11Set.ToArray();
            _windows.Clear();
            _pendingDisposeX11Windows.Clear();

            var waylandSet = new List<WaylandWindow>(_waylandWindows.Count + _pendingDisposeWaylandWindows.Count);
            for (int i = 0; i < _waylandWindows.Count; i++)
            {
                WaylandWindow w = _waylandWindows[i];
                if (!waylandSet.Contains(w))
                    waylandSet.Add(w);
            }

            for (int i = 0; i < _pendingDisposeWaylandWindows.Count; i++)
            {
                WaylandWindow w = _pendingDisposeWaylandWindows[i];
                if (!waylandSet.Contains(w))
                    waylandSet.Add(w);
            }

            waylandToDispose = waylandSet.ToArray();
            _waylandWindows.Clear();
            _pendingDisposeWaylandWindows.Clear();
        }

        // Wait for any in-flight cross-thread X11 wakeup to finish before destroying windows/display.
        lock (_x11WakeLock)
        {
        }

        for (int i = 0; i < x11ToDispose.Length; i++)
        {
            try { x11ToDispose[i].Dispose(); } catch { }
        }

        for (int i = 0; i < waylandToDispose.Length; i++)
        {
            try { waylandToDispose[i].Dispose(); } catch { }
        }

        IntPtr displayToClose;
        lock (_x11WakeLock)
        {
            displayToClose = _display;
            _display = IntPtr.Zero;
            _wakeAtom = IntPtr.Zero;
        }

        if (displayToClose != IntPtr.Zero)
        {
            try { X11Native.XCloseDisplay(displayToClose); } catch { }
        }

        if (_waylandDisplay != IntPtr.Zero)
        {
            try { WaylandNative.wl_display_disconnect(_waylandDisplay); } catch { }
            _waylandDisplay = IntPtr.Zero;
        }

        try { _wakeEvent.Set(); } catch { }
        try { _wakeEvent.Dispose(); } catch { }
    }

    private void RunX11Loop(X11Window x11Main)
    {
        _exitRequested = false;
        _detectedDisplayHz = x11Main.DetectedDisplayHz;
        x11Main.Closed += OnMainWindowClosed;
        MacConfig.PerformanceModeChanged += OnMacConfigPerformanceModeChanged;
        MacConfig.FrameRatePolicyChanged += OnMacConfigFrameRatePolicyChanged;

        if (!_hasExplicitPerformanceOverride)
            _performanceMode = MacConfig.PerformanceMode;
        if (!_hasExplicitFrameRateOverride)
        {
            _frameRateMode = MacConfig.FrameRateMode;
            _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps);
        }

        const int idleWaitMs = 250;
        var stopwatch = Stopwatch.StartNew();
        var renderSnapshot = new List<X11Window>(4);
        double nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
        double idleSinceMs = double.NaN;
        bool idlePurged = false;

        x11Main.Show();
        ApplyActivePolicyToX11Windows(renderSnapshot);
        _policySyncPending = false;

        try
        {
            while (!_exitRequested && !x11Main.IsClosed && _display != IntPtr.Zero)
            {
                while (X11Native.XPending(_display) > 0)
                {
                    X11Native.XNextEvent(_display, out var ev);
                    IntPtr wakeAtom = _wakeAtom;
                    if (ev.type == X11Native.ClientMessage &&
                        wakeAtom != IntPtr.Zero &&
                        ev.ClientMessageEvent.message_type == wakeAtom)
                    {
                        continue;
                    }

                    X11Window? target;
                    lock (_windowsLock)
                    {
                        _windows.TryGetValue(ev.AnyEvent.window, out target);
                    }

                    target?.ProcessEvent(ref ev);
                }

                if (_exitRequested || x11Main.IsClosed)
                    break;

                DrainUiQueue();

                if (_policySyncPending)
                {
                    _policySyncPending = false;
                    ApplyActivePolicyToX11Windows(renderSnapshot);
                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }

                PruneClosedX11Windows(x11Main);

                if (_exitRequested || x11Main.IsClosed)
                    break;

                MacPerformanceMode perfMode = _performanceMode;
                MacFrameRateLimitMode fpsMode = _frameRateMode;
                int configuredFps = _configuredTargetFps;
                double frameIntervalMs = MacPerformancePolicy.GetEffectiveFrameIntervalMs(
                    perfMode,
                    fpsMode,
                    configuredFps,
                    _detectedDisplayHz);

                double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                EvaluateX11WakeState(
                    renderSnapshot,
                    nowMs,
                    out bool hasImmediate,
                    out bool hasDueTimed,
                    out double? minWakeDelaySeconds);

                if (hasImmediate)
                {
                    idleSinceMs = double.NaN;
                    idlePurged = false;

                    if (frameIntervalMs <= 0.0)
                    {
                        RenderDueX11Windows(renderSnapshot, nowMs, renderImmediate: true, renderDueTimed: hasDueTimed);
                        PruneClosedX11Windows(x11Main);
                        nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        continue;
                    }

                    if (nowMs >= nextFrameAtMs)
                    {
                        RenderDueX11Windows(renderSnapshot, nowMs, renderImmediate: true, renderDueTimed: hasDueTimed);
                        PruneClosedX11Windows(x11Main);

                        double afterRenderMs = stopwatch.Elapsed.TotalMilliseconds;
                        nextFrameAtMs += frameIntervalMs;
                        if (nextFrameAtMs <= nowMs)
                            nextFrameAtMs = nowMs + frameIntervalMs;
                        if (nextFrameAtMs < afterRenderMs)
                            nextFrameAtMs = afterRenderMs;
                    }

                    if (_exitRequested || x11Main.IsClosed)
                        break;

                    if (X11Native.XPending(_display) == 0 && _uiQueue.IsEmpty)
                    {
                        double postRenderNowMs = stopwatch.Elapsed.TotalMilliseconds;
                        EvaluateX11WakeState(
                            renderSnapshot,
                            postRenderNowMs,
                            out bool stillImmediate,
                            out bool stillDueTimed,
                            out double? postWakeDelaySeconds);

                        if (stillImmediate)
                        {
                            double remainingMs = nextFrameAtMs - postRenderNowMs;
                            if (remainingMs > 1.5)
                            {
                                int waitMs = MathHelper.Clamp((int)Math.Floor(remainingMs - 0.5), 1, 16);
                                WaitForX11EventsOrSleep(waitMs);
                            }
                            else if (remainingMs > 0.15)
                            {
                                Thread.Yield();
                            }
                        }
                        else if (!stillDueTimed)
                        {
                            nextFrameAtMs = postRenderNowMs;
                            if (postWakeDelaySeconds.HasValue)
                            {
                                int waitMs = MathHelper.Clamp((int)Math.Ceiling(postWakeDelaySeconds.Value * 1000.0), 1, 1000);
                                WaitForX11EventsOrSleep(waitMs);
                            }
                            else
                            {
                                idleSinceMs = postRenderNowMs;
                                WaitForX11EventsOrSleep(idleWaitMs);
                            }
                        }
                    }
                }
                else if (hasDueTimed)
                {
                    idleSinceMs = double.NaN;
                    idlePurged = false;

                    RenderDueX11Windows(renderSnapshot, nowMs, renderImmediate: false, renderDueTimed: true);
                    PruneClosedX11Windows(x11Main);
                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }
                else if (minWakeDelaySeconds.HasValue)
                {
                    idleSinceMs = double.NaN;
                    idlePurged = false;
                    nextFrameAtMs = nowMs;

                    if (X11Native.XPending(_display) == 0 && _uiQueue.IsEmpty)
                    {
                        int waitMs = MathHelper.Clamp((int)Math.Ceiling(minWakeDelaySeconds.Value * 1000.0), 1, 1000);
                        WaitForX11EventsOrSleep(waitMs);
                    }
                }
                else
                {
                    if (double.IsNaN(idleSinceMs))
                        idleSinceMs = nowMs;

                    if (!idlePurged)
                    {
                        double idlePurgeDelayMs = MacPerformancePolicy.GetIdlePurgeDelaySeconds(perfMode) * 1000.0;
                        if ((nowMs - idleSinceMs) >= idlePurgeDelayMs)
                        {
                            PurgeIdleX11Windows(renderSnapshot);
                            idlePurged = true;
                        }
                    }

                    nextFrameAtMs = nowMs;

                    if (X11Native.XPending(_display) == 0 && _uiQueue.IsEmpty)
                        WaitForX11EventsOrSleep(idleWaitMs);
                }
            }
        }
        finally
        {
            MacConfig.PerformanceModeChanged -= OnMacConfigPerformanceModeChanged;
            MacConfig.FrameRatePolicyChanged -= OnMacConfigFrameRatePolicyChanged;
            x11Main.Closed -= OnMainWindowClosed;
            DrainUiQueue();
            PruneClosedX11Windows(x11Main);
        }
    }

    private void RunWaylandLoop(WaylandWindow waylandMain)
    {
        _exitRequested = false;
        waylandMain.Closed += OnMainWindowClosed;
        MacConfig.PerformanceModeChanged += OnMacConfigPerformanceModeChanged;
        MacConfig.FrameRatePolicyChanged += OnMacConfigFrameRatePolicyChanged;

        if (!_hasExplicitPerformanceOverride)
            _performanceMode = MacConfig.PerformanceMode;
        if (!_hasExplicitFrameRateOverride)
        {
            _frameRateMode = MacConfig.FrameRateMode;
            _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps);
        }

        const int idleWaitMs = 250;
        var stopwatch = Stopwatch.StartNew();
        var renderSnapshot = new List<WaylandWindow>(4);
        double nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
        double idleSinceMs = double.NaN;
        bool idlePurged = false;
        IntPtr activeDisplay = _waylandDisplay != IntPtr.Zero ? _waylandDisplay : waylandMain.WaylandDisplayHandle;

        waylandMain.Show();
        ApplyActivePolicyToWaylandWindows(waylandMain, renderSnapshot);
        _policySyncPending = false;

        try
        {
            while (!_exitRequested && !waylandMain.IsClosed)
            {
                DispatchPendingWaylandEvents();

                if (_exitRequested || waylandMain.IsClosed)
                    break;

                DrainUiQueue();

                if (_policySyncPending)
                {
                    _policySyncPending = false;
                    ApplyActivePolicyToWaylandWindows(waylandMain, renderSnapshot);
                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }

                PruneClosedWaylandWindows(waylandMain);

                if (_exitRequested || waylandMain.IsClosed)
                    break;

                MacPerformanceMode perfMode = _performanceMode;
                MacFrameRateLimitMode fpsMode = _frameRateMode;
                int configuredFps = _configuredTargetFps;
                double frameIntervalMs = MacPerformancePolicy.GetEffectiveFrameIntervalMs(
                    perfMode,
                    fpsMode,
                    configuredFps,
                    _detectedDisplayHz);

                double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                EvaluateWaylandWakeState(
                    waylandMain,
                    renderSnapshot,
                    nowMs,
                    out bool hasImmediate,
                    out bool hasDueTimed,
                    out double? minWakeDelaySeconds);

                if (hasImmediate)
                {
                    idleSinceMs = double.NaN;
                    idlePurged = false;

                    if (frameIntervalMs <= 0.0)
                    {
                        RenderDueWaylandWindows(waylandMain, renderSnapshot, nowMs, renderImmediate: true, renderDueTimed: hasDueTimed);
                        PruneClosedWaylandWindows(waylandMain);
                        nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        continue;
                    }

                    if (nowMs >= nextFrameAtMs)
                    {
                        RenderDueWaylandWindows(waylandMain, renderSnapshot, nowMs, renderImmediate: true, renderDueTimed: hasDueTimed);
                        PruneClosedWaylandWindows(waylandMain);

                        double afterRenderMs = stopwatch.Elapsed.TotalMilliseconds;
                        nextFrameAtMs += frameIntervalMs;
                        if (nextFrameAtMs <= nowMs)
                            nextFrameAtMs = nowMs + frameIntervalMs;
                        if (nextFrameAtMs < afterRenderMs)
                            nextFrameAtMs = afterRenderMs;
                    }

                    if (_exitRequested || waylandMain.IsClosed)
                        break;

                    if (_uiQueue.IsEmpty)
                    {
                        double postRenderNowMs = stopwatch.Elapsed.TotalMilliseconds;
                        EvaluateWaylandWakeState(
                            waylandMain,
                            renderSnapshot,
                            postRenderNowMs,
                            out bool stillImmediate,
                            out bool stillDueTimed,
                            out double? postWakeDelaySeconds);

                        if (stillImmediate)
                        {
                            double remainingMs = nextFrameAtMs - postRenderNowMs;
                            if (remainingMs > 1.5)
                            {
                                int waitMs = MathHelper.Clamp((int)Math.Floor(remainingMs - 0.5), 1, 16);
                                WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                            }
                            else if (remainingMs > 0.15)
                            {
                                Thread.Yield();
                            }
                        }
                        else if (!stillDueTimed)
                        {
                            nextFrameAtMs = postRenderNowMs;
                            if (postWakeDelaySeconds.HasValue)
                            {
                                int waitMs = MathHelper.Clamp((int)Math.Ceiling(postWakeDelaySeconds.Value * 1000.0), 1, 1000);
                                WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                            }
                            else
                            {
                                idleSinceMs = postRenderNowMs;
                                WaitForWaylandEventsOrSleep(activeDisplay, idleWaitMs);
                            }
                        }
                    }
                }
                else if (hasDueTimed)
                {
                    idleSinceMs = double.NaN;
                    idlePurged = false;

                    RenderDueWaylandWindows(waylandMain, renderSnapshot, nowMs, renderImmediate: false, renderDueTimed: true);
                    PruneClosedWaylandWindows(waylandMain);
                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }
                else if (minWakeDelaySeconds.HasValue)
                {
                    idleSinceMs = double.NaN;
                    idlePurged = false;
                    nextFrameAtMs = nowMs;

                    if (_uiQueue.IsEmpty)
                    {
                        int waitMs = MathHelper.Clamp((int)Math.Ceiling(minWakeDelaySeconds.Value * 1000.0), 1, 1000);
                        WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                    }
                }
                else
                {
                    if (double.IsNaN(idleSinceMs))
                        idleSinceMs = nowMs;

                    if (!idlePurged)
                    {
                        double idlePurgeDelayMs = MacPerformancePolicy.GetIdlePurgeDelaySeconds(perfMode) * 1000.0;
                        if ((nowMs - idleSinceMs) >= idlePurgeDelayMs)
                        {
                            PurgeIdleWaylandWindows(waylandMain, renderSnapshot);
                            idlePurged = true;
                        }
                    }

                    nextFrameAtMs = nowMs;

                    if (_uiQueue.IsEmpty)
                        WaitForWaylandEventsOrSleep(activeDisplay, idleWaitMs);
                }
            }
        }
        finally
        {
            MacConfig.PerformanceModeChanged -= OnMacConfigPerformanceModeChanged;
            MacConfig.FrameRatePolicyChanged -= OnMacConfigFrameRatePolicyChanged;
            waylandMain.Closed -= OnMainWindowClosed;
            DrainUiQueue();
            PruneClosedWaylandWindows(waylandMain);
        }
    }

    private WaylandWindow? TryCreateWaylandWindow(MacWindowOptions windowOptions, MacPlatformOptions effectiveOptions)
    {
        try
        {
            if (_waylandDisplay == IntPtr.Zero)
            {
                _waylandDisplay = WaylandNative.wl_display_connect(null);
                if (_waylandDisplay == IntPtr.Zero)
                    return null;
            }

            return new WaylandWindow(_waylandDisplay, ownsDisplay: false, windowOptions, effectiveOptions);
        }
        catch
        {
            // Transparently fall back to X11 / XWayland when Wayland setup fails.
            bool noTrackedWaylandWindows;
            lock (_windowsLock)
                noTrackedWaylandWindows = _waylandWindows.Count == 0;

            if (noTrackedWaylandWindows && _waylandDisplay != IntPtr.Zero)
            {
                try { WaylandNative.wl_display_disconnect(_waylandDisplay); } catch { }
                _waylandDisplay = IntPtr.Zero;
            }

            return null;
        }
    }

    private void EnsureDisplayOpen()
    {
        if (_display != IntPtr.Zero)
            return;

        X11Native.XInitThreads();
        IntPtr display = X11Native.XOpenDisplay(null);
        if (display == IntPtr.Zero)
            throw new InvalidOperationException("Failed to open X11 display (check DISPLAY environment variable).");

        lock (_x11WakeLock)
        {
            _display = display;
            try
            {
                _wakeAtom = X11Native.XInternAtom(_display, "_MACUI_WAKE", false);
            }
            catch
            {
                _wakeAtom = IntPtr.Zero;
            }
        }
    }

    private void TryWakeX11EventLoop()
    {
        if (!PlatformInfo.IsLinux || _disposed)
            return;

        lock (_x11WakeLock)
        {
            if (_disposed || _display == IntPtr.Zero)
                return;

            IntPtr targetWindow = GetOpenX11WakeWindowHandle();
            if (targetWindow == IntPtr.Zero)
                return;

            try
            {
                if (_wakeAtom == IntPtr.Zero)
                    _wakeAtom = X11Native.XInternAtom(_display, "_MACUI_WAKE", false);

                if (_wakeAtom == IntPtr.Zero)
                    return;

                var ev = new X11Native.XEvent();
                ev.ClientMessageEvent = new X11Native.XClientMessageEvent
                {
                    type = X11Native.ClientMessage,
                    display = _display,
                    window = targetWindow,
                    message_type = _wakeAtom,
                    format = 32,
                    ptr1 = IntPtr.Zero,
                    ptr2 = IntPtr.Zero,
                    ptr3 = IntPtr.Zero,
                    ptr4 = IntPtr.Zero,
                    ptr5 = IntPtr.Zero
                };

                X11Native.XSendEvent(_display, targetWindow, false, IntPtr.Zero, ref ev);
                X11Native.XFlush(_display);
            }
            catch
            {
                // Ignore wake failures during display teardown or disconnected X11 sessions.
            }
        }
    }

    private IntPtr GetOpenX11WakeWindowHandle()
    {
        lock (_windowsLock)
        {
            foreach (KeyValuePair<IntPtr, X11Window> entry in _windows)
            {
                if (entry.Key != IntPtr.Zero && !entry.Value.IsClosed && entry.Value.NativeHandle != IntPtr.Zero)
                    return entry.Value.NativeHandle;
            }
        }

        return IntPtr.Zero;
    }

    private void OnTrackedX11WindowClosed(IntPtr windowHandle, X11Window window)
    {
        lock (_windowsLock)
        {
            if (_windows.TryGetValue(windowHandle, out X11Window? existing) && ReferenceEquals(existing, window))
                _windows.Remove(windowHandle);

            if (!_pendingDisposeX11Windows.Contains(window))
                _pendingDisposeX11Windows.Add(window);
        }
    }

    private void OnTrackedWaylandWindowClosed(WaylandWindow window)
    {
        lock (_windowsLock)
        {
            _waylandWindows.Remove(window);

            if (!_pendingDisposeWaylandWindows.Contains(window))
                _pendingDisposeWaylandWindows.Add(window);
        }
    }

    private void PruneClosedX11Windows(X11Window? activeMainWindow)
    {
        List<X11Window>? toDispose = null;

        lock (_windowsLock)
        {
            if (_windows.Count > 0)
            {
                List<IntPtr>? closedKeys = null;
                foreach (KeyValuePair<IntPtr, X11Window> entry in _windows)
                {
                    if (entry.Value.IsClosed)
                    {
                        closedKeys ??= new List<IntPtr>();
                        closedKeys.Add(entry.Key);
                        if (!_pendingDisposeX11Windows.Contains(entry.Value))
                            _pendingDisposeX11Windows.Add(entry.Value);
                    }
                }

                if (closedKeys != null)
                {
                    for (int i = 0; i < closedKeys.Count; i++)
                        _windows.Remove(closedKeys[i]);
                }
            }

            for (int i = _pendingDisposeX11Windows.Count - 1; i >= 0; i--)
            {
                X11Window w = _pendingDisposeX11Windows[i];
                if (!ReferenceEquals(w, activeMainWindow))
                {
                    _pendingDisposeX11Windows.RemoveAt(i);
                    toDispose ??= new List<X11Window>();
                    toDispose.Add(w);
                }
            }
        }

        if (toDispose != null)
        {
            // Ensure any concurrent TryWakeX11EventLoop() using a removed window handle completes first.
            lock (_x11WakeLock)
            {
            }

            for (int i = 0; i < toDispose.Count; i++)
            {
                try
                {
                    toDispose[i].Dispose();
                }
                catch
                {
                    // Best-effort cleanup for closed secondary X11 windows.
                }
            }
        }
    }

    private void PruneClosedWaylandWindows(WaylandWindow? activeMainWindow)
    {
        List<WaylandWindow>? toDispose = null;

        lock (_windowsLock)
        {
            for (int i = _waylandWindows.Count - 1; i >= 0; i--)
            {
                WaylandWindow w = _waylandWindows[i];
                if (w.IsClosed)
                {
                    _waylandWindows.RemoveAt(i);
                    if (!_pendingDisposeWaylandWindows.Contains(w))
                        _pendingDisposeWaylandWindows.Add(w);
                }
            }

            for (int i = _pendingDisposeWaylandWindows.Count - 1; i >= 0; i--)
            {
                WaylandWindow w = _pendingDisposeWaylandWindows[i];
                if (!ReferenceEquals(w, activeMainWindow))
                {
                    _pendingDisposeWaylandWindows.RemoveAt(i);
                    toDispose ??= new List<WaylandWindow>();
                    toDispose.Add(w);
                }
            }
        }

        if (toDispose != null)
        {
            for (int i = 0; i < toDispose.Count; i++)
            {
                try
                {
                    toDispose[i].Dispose();
                }
                catch
                {
                    // Best-effort cleanup for closed secondary Wayland windows.
                }
            }
        }
    }

    private void OnMacConfigPerformanceModeChanged(MacPerformanceMode mode)
    {
        _hasExplicitPerformanceOverride = false;
        _performanceMode = mode;
        _policySyncPending = true;
        SignalWakeEvent();
        TryWakeX11EventLoop();
    }

    private void OnMacConfigFrameRatePolicyChanged(MacFrameRateLimitMode mode, int targetFps)
    {
        _hasExplicitFrameRateOverride = false;
        _frameRateMode = mode;
        _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        _policySyncPending = true;
        SignalWakeEvent();
        TryWakeX11EventLoop();
    }

    private void FillX11WindowSnapshot(List<X11Window> buffer)
    {
        buffer.Clear();
        lock (_windowsLock)
        {
            foreach (X11Window w in _windows.Values)
                buffer.Add(w);
        }
    }

    private void FillWaylandWindowSnapshot(WaylandWindow primary, List<WaylandWindow> buffer)
    {
        buffer.Clear();
        buffer.Add(primary);
        lock (_windowsLock)
        {
            for (int i = 0; i < _waylandWindows.Count; i++)
            {
                WaylandWindow w = _waylandWindows[i];
                if (!ReferenceEquals(w, primary))
                    buffer.Add(w);
            }
        }
    }

    private void OnMainWindowClosed()
    {
        _exitRequested = true;
        SignalWakeEvent();
    }

    private void DrainUiQueue()
    {
        while (_uiQueue.TryDequeue(out Action? action))
        {
            action();
        }
    }

    private static void RegisterTrayBackend()
    {
        if (PlatformInfo.IsLinux)
            MacTrayIcon.PlatformBackendFactory = owner => PlatformInfo.IsLinux ? new LinuxTrayIcon(owner) : null;
    }

    private static void RegisterFileDialogProvider(bool overwriteExisting)
    {
        if (!PlatformInfo.IsLinux)
            return;

        if (overwriteExisting || !MacFileDialog.HasProvider)
            MacFileDialog.RegisterProvider(new LinuxFileDialogProvider());
    }

    private void ApplyActivePolicyToX11Windows(List<X11Window> snapshot)
    {
        MacPerformanceMode perfMode = _performanceMode;
        MacFrameRateLimitMode fpsMode = _frameRateMode;
        int targetFps = _configuredTargetFps;

        FillX11WindowSnapshot(snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            X11Window window = snapshot[i];
            if (!window.IsClosed)
            {
                window.ApplyPerformanceMode(perfMode);
                window.ApplyFrameRatePolicy(fpsMode, targetFps);
            }
        }
    }

    private void EvaluateX11WakeState(
        List<X11Window> snapshot,
        double nowMs,
        out bool hasImmediate,
        out bool hasDueTimed,
        out double? minScheduledDelaySeconds)
    {
        hasImmediate = false;
        hasDueTimed = false;
        minScheduledDelaySeconds = null;

        FillX11WindowSnapshot(snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            X11Window window = snapshot[i];
            double? delay = window.GetNextWakeDelaySeconds();
            if (!delay.HasValue)
            {
                window.ClearScheduledWakeDeadline();
                continue;
            }

            double d = delay.Value;
            if (d <= 0.0005)
            {
                window.ClearScheduledWakeDeadline();
                hasImmediate = true;
                minScheduledDelaySeconds = 0.0;
                continue;
            }

            double remainingSeconds = window.UpdateScheduledWakeDeadline(nowMs, d);
            if (remainingSeconds <= 0.0)
            {
                hasDueTimed = true;
                if (!minScheduledDelaySeconds.HasValue || 0.0 < minScheduledDelaySeconds.Value)
                    minScheduledDelaySeconds = 0.0;
            }
            else if (!hasImmediate && !hasDueTimed)
            {
                if (!minScheduledDelaySeconds.HasValue || remainingSeconds < minScheduledDelaySeconds.Value)
                    minScheduledDelaySeconds = remainingSeconds;
            }
        }
    }

    private void RenderDueX11Windows(List<X11Window> snapshot, double nowMs, bool renderImmediate, bool renderDueTimed)
    {
        FillX11WindowSnapshot(snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            X11Window window = snapshot[i];
            if (window.IsClosed || !window.CanRender || window.WindowState == MacWindowState.Minimized)
                continue;

            bool shouldRender = false;
            if (renderDueTimed && window.IsScheduledWakeDue(nowMs))
            {
                shouldRender = true;
            }
            else if (renderImmediate)
            {
                double? delay = window.GetNextWakeDelaySeconds();
                if (delay.HasValue && delay.Value <= 0.0005)
                    shouldRender = true;
            }

            if (shouldRender)
                window.RenderNow();
        }
    }

    private void PurgeIdleX11Windows(List<X11Window> snapshot)
    {
        FillX11WindowSnapshot(snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            X11Window window = snapshot[i];
            if (!window.IsClosed)
                window.PurgeIdleResources();
        }
    }

    private void DispatchPendingWaylandEvents()
    {
        if (_waylandDisplay != IntPtr.Zero)
        {
            try
            {
                WaylandNative.wl_display_dispatch_pending(_waylandDisplay);
                WaylandNative.wl_display_flush(_waylandDisplay);
            }
            catch
            {
                // Ignore transient Wayland errors.
            }
        }
    }

    private void ApplyActivePolicyToWaylandWindows(WaylandWindow primary, List<WaylandWindow> snapshot)
    {
        MacPerformanceMode perfMode = _performanceMode;
        MacFrameRateLimitMode fpsMode = _frameRateMode;
        int targetFps = _configuredTargetFps;

        FillWaylandWindowSnapshot(primary, snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            WaylandWindow w = snapshot[i];
            if (!w.IsClosed)
            {
                w.ApplyPerformanceMode(perfMode);
                w.ApplyFrameRatePolicy(fpsMode, targetFps);
            }
        }
    }

    private void EvaluateWaylandWakeState(
        WaylandWindow primary,
        List<WaylandWindow> snapshot,
        double nowMs,
        out bool hasImmediate,
        out bool hasDueTimed,
        out double? minScheduledDelaySeconds)
    {
        hasImmediate = false;
        hasDueTimed = false;
        minScheduledDelaySeconds = null;

        FillWaylandWindowSnapshot(primary, snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            WaylandWindow w = snapshot[i];
            double? delay = w.GetNextWakeDelaySeconds();
            if (!delay.HasValue)
            {
                w.ClearScheduledWakeDeadline();
                continue;
            }

            double d = delay.Value;
            if (d <= 0.0005)
            {
                w.ClearScheduledWakeDeadline();
                hasImmediate = true;
                minScheduledDelaySeconds = 0.0;
                continue;
            }

            double remainingSeconds = w.UpdateScheduledWakeDeadline(nowMs, d);
            if (remainingSeconds <= 0.0)
            {
                hasDueTimed = true;
                if (!minScheduledDelaySeconds.HasValue || 0.0 < minScheduledDelaySeconds.Value)
                    minScheduledDelaySeconds = 0.0;
            }
            else if (!hasImmediate && !hasDueTimed)
            {
                if (!minScheduledDelaySeconds.HasValue || remainingSeconds < minScheduledDelaySeconds.Value)
                    minScheduledDelaySeconds = remainingSeconds;
            }
        }
    }

    private void RenderDueWaylandWindows(
        WaylandWindow primary,
        List<WaylandWindow> snapshot,
        double nowMs,
        bool renderImmediate,
        bool renderDueTimed)
    {
        FillWaylandWindowSnapshot(primary, snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            WaylandWindow w = snapshot[i];
            if (w.IsClosed || !w.CanRender || w.WindowState == MacWindowState.Minimized)
                continue;

            bool shouldRender = false;
            if (renderDueTimed && w.IsScheduledWakeDue(nowMs))
            {
                shouldRender = true;
            }
            else if (renderImmediate)
            {
                double? delay = w.GetNextWakeDelaySeconds();
                if (delay.HasValue && delay.Value <= 0.0005)
                    shouldRender = true;
            }

            if (shouldRender)
                w.RenderNow();
        }
    }

    private void PurgeIdleWaylandWindows(WaylandWindow primary, List<WaylandWindow> snapshot)
    {
        FillWaylandWindowSnapshot(primary, snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            WaylandWindow w = snapshot[i];
            if (!w.IsClosed)
                w.PurgeIdleResources();
        }
    }

    private void SignalWakeEvent()
    {
        if (_disposed)
            return;

        try
        {
            _wakeEvent.Set();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void WaitOnWakeEvent(int timeoutMs)
    {
        if (timeoutMs <= 0)
            return;

        if (_disposed)
        {
            Thread.Sleep(timeoutMs);
            return;
        }

        try
        {
            _wakeEvent.WaitOne(timeoutMs);
        }
        catch (ObjectDisposedException)
        {
            Thread.Sleep(timeoutMs);
        }
    }

    private void WaitForX11EventsOrSleep(int timeoutMs)
    {
        if (timeoutMs <= 0)
            return;

        if (!X11Native.TryWaitForDisplayEvent(_display, timeoutMs))
            WaitOnWakeEvent(timeoutMs);
    }

    private void WaitForWaylandEventsOrSleep(IntPtr waylandDisplay, int timeoutMs)
    {
        if (timeoutMs <= 0)
            return;

        if (waylandDisplay == IntPtr.Zero || !WaylandNative.TryWaitForDisplayEvent(waylandDisplay, timeoutMs))
            WaitOnWakeEvent(timeoutMs);
    }
}

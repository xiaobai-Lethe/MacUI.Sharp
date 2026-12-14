using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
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
    private const double MonitorRefreshCacheTtlSeconds = 2.0;
    private const uint WmNull = 0x0000;

    private static readonly object ActiveHostLock = new();
    private static WeakReference<Win32PlatformHost>? s_activeHost;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEXW
    {
        public uint cbSize;
        public Win32Native.RECT rcMonitor;
        public Win32Native.RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string? szDevice;
    }

    [DllImport(Win32Native.Kernel32)]
    private static extern uint GetCurrentThreadId();

    [DllImport(Win32Native.User32, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessageW(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport(Win32Native.User32, CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoExW(IntPtr hMonitor, ref MONITORINFOEXW lpmi);

    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private readonly object _windowsLock = new();
    private readonly object _policyLock = new();
    private readonly object _oleLock = new();
    private readonly Dictionary<int, int> _oleInitRefCounts = new();
    private readonly Dictionary<int, int> _comInitRefCounts = new();
    private readonly List<Win32Window> _windows = new();
    private readonly List<Win32Window> _pendingDisposeWindows = new();
    private readonly List<Win32Window> _renderSnapshot = new();
    private readonly Dictionary<IntPtr, int> _monitorRefreshHzCache = new();
    private long _monitorCacheLastResetTicks;
    private Win32Window? _mainWindow;
    private MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private MacFrameRateLimitMode _frameRateMode = MacFrameRateLimitMode.AutoVSync;
    private int _configuredTargetFps;
    private int _effectiveDisplayHz = 60;
    private int _targetFps = 60;
    private volatile int _uiManagedThreadId;
    private volatile uint _uiNativeThreadId;
    private volatile bool _exitRequested;
    private volatile bool _disposed;

    static Win32PlatformHost()
    {
        // Enable Per-Monitor V2 DPI awareness before ANY user32.dll call (such as EnumDisplaySettingsW)
        // so Windows never falls back to blurry DWM bitmap scaling even without an app.manifest.
        Win32Native.TryEnablePerMonitorDpiAwareness();
        RegisterTrayBackend();
        if (PlatformInfo.IsWindows)
        {
            MacFileDialog.RegisterProvider(new Win32FileDialogProvider());
            MacScreen.RegisterProvider(new Win32ScreenProvider());
        }
        MacPlatformRegistry.RegisterWin32HostFactory(() => new Win32PlatformHost());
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
        EnsureHostOleInitializedOnCurrentThread();
        RegisterTrayBackend();
        DetectedRefreshRateHz = Win32Native.QueryPrimaryMonitorRefreshRate();
        lock (_policyLock)
        {
            _effectiveDisplayHz = DetectedRefreshRateHz > 0 ? DetectedRefreshRateHz : 60;
            _performanceMode = MacConfig.PerformanceMode;
            _frameRateMode = MacConfig.FrameRateMode;
            _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps);
            UpdateEffectiveTargetFpsLocked();
        }
    }

    internal static int ActiveUiManagedThreadId
    {
        get
        {
            Win32PlatformHost? active = GetActiveHost();
            if (active != null && !active._disposed && active._uiManagedThreadId != 0)
                return active._uiManagedThreadId;

            return MacDispatcher.UiThreadId ?? 0;
        }
    }

    internal static bool TryPostToActiveUiThread(Action action)
    {
        if (action == null)
            return false;

        Win32PlatformHost? active = GetActiveHost();
        if (active != null && !active._disposed)
        {
            active.PostToUiThread(action);
            return true;
        }

        if (MacDispatcher.CurrentHost is Win32PlatformHost boundHost && !boundHost._disposed)
        {
            boundHost.PostToUiThread(action);
            return true;
        }

        return false;
    }

    private static Win32PlatformHost? GetActiveHost()
    {
        lock (ActiveHostLock)
        {
            if (s_activeHost != null && s_activeHost.TryGetTarget(out Win32PlatformHost? target))
                return target;
            return null;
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

        bool isFirstWindow;
        lock (_windowsLock)
            isFirstWindow = _windows.Count == 0 && _mainWindow == null;

        MacPlatformOptions effectiveOptions;
        if (platformOptions != null)
        {
            effectiveOptions = platformOptions;
        }
        else if (!isFirstWindow)
        {
            GetActivePolicy(
                out MacPerformanceMode activePerf,
                out MacFrameRateLimitMode activeFpsMode,
                out int activeConfiguredFps);
            effectiveOptions = new MacPlatformOptions
            {
                PerformanceMode = activePerf,
                FrameRateMode = activeFpsMode,
                TargetFps = activeConfiguredFps,
                RenderOnDemand = MacConfig.RenderOnDemand
            };
        }
        else
        {
            effectiveOptions = new MacPlatformOptions
            {
                PerformanceMode = MacConfig.PerformanceMode,
                FrameRateMode = MacConfig.FrameRateMode,
                TargetFps = MacConfig.TargetFps,
                RenderOnDemand = MacConfig.RenderOnDemand
            };
        }

        // Only apply initial host-wide policy for the first (primary) window so creating secondary
        // dialogs/windows never clobbers the live host performance or frame-rate settings.
        if (isFirstWindow)
        {
            DetectedRefreshRateHz = Win32Native.QueryPrimaryMonitorRefreshRate();

            int normalizedFps = MacPerformancePolicy.NormalizeTargetFps(effectiveOptions.TargetFps);
            MacFrameRateLimitMode effectiveMode =
                effectiveOptions.FrameRateMode == MacFrameRateLimitMode.AutoVSync && normalizedFps > 0
                    ? MacFrameRateLimitMode.FixedCap
                    : effectiveOptions.FrameRateMode;

            lock (_policyLock)
            {
                _effectiveDisplayHz = DetectedRefreshRateHz > 0 ? DetectedRefreshRateHz : 60;
                _performanceMode = effectiveOptions.PerformanceMode;
                _frameRateMode = effectiveMode;
                _configuredTargetFps = normalizedFps;
                UpdateEffectiveTargetFpsLocked();
            }
        }

        if (effectiveOptions.EnablePerMonitorDpi)
            Win32Native.TryEnablePerMonitorDpiAwareness();

        // Ensure OLE is initialized on the calling UI thread BEFORE creating the window so
        // Win32OleDropTarget.TryCreateAndRegister sees an active OLE apartment immediately.
        EnsureHostOleInitializedOnCurrentThread();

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
        _uiManagedThreadId = Thread.CurrentThread.ManagedThreadId;
        _uiNativeThreadId = PlatformInfo.IsWindows ? GetCurrentThreadId() : 0u;

        WeakReference<Win32PlatformHost>? previousActiveHost;
        lock (ActiveHostLock)
        {
            previousActiveHost = s_activeHost;
            s_activeHost = new WeakReference<Win32PlatformHost>(this);
        }

        // Initialize OLE (which also initializes STA COM) on the Win32 UI thread for Shell dialogs,
        // UI Automation, ITaskbarList3, and OLE RegisterDragDrop / DoDragDrop. Track S_OK (0) / S_FALSE (1)
        // so OleUninitialize() (or fallback CoUninitialize()) is strictly paired only when refcount incremented.
        TryInitializeOleOrComOnCurrentThread(out bool oleInitialized, out bool comInitialized);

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

                if (_exitRequested || win32Main.IsClosed)
                    break;

                SyncPolicyFromWindowIfChanged(
                    win32Main,
                    ref lastWindowPerfMode,
                    ref lastWindowFrameRateMode,
                    ref lastWindowTargetFps);

                GetActivePolicy(
                    out MacPerformanceMode perfMode,
                    out MacFrameRateLimitMode fpsMode,
                    out int configuredFps);

                long nowTicks = Stopwatch.GetTimestamp();
                double? minWakeDelaySec = GetMinRemainingWakeDelaySeconds(
                    nowTicks,
                    out bool hasImmediateContinuous,
                    out int activeDisplayHz);

                UpdateEffectiveDisplayHzIfChanged(activeDisplayHz);

                double frameIntervalMs = MacPerformancePolicy.GetEffectiveFrameIntervalMs(
                    perfMode,
                    fpsMode,
                    configuredFps,
                    activeDisplayHz);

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
                            out bool transitionedToContinuous,
                            out _);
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
                                out bool stillContinuous,
                                out _);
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

            _uiNativeThreadId = 0u;
            _uiManagedThreadId = 0;

            lock (ActiveHostLock)
            {
                if (s_activeHost != null && s_activeHost.TryGetTarget(out Win32PlatformHost? current) && ReferenceEquals(current, this))
                    s_activeHost = previousActiveHost;
            }

            UninitializeOleOrComOnCurrentThread(oleInitialized, comInitialized);
            if (_disposed)
                ReleaseHostOleOnCurrentThread();
        }
    }

    public void RequestExit()
    {
        _exitRequested = true;
        if (!PlatformInfo.IsWindows)
            return;

        // Do NOT call or enqueue PostQuitMessage(0): if the message loop exits via _exitRequested
        // before DrainUiQueue() runs in finally, a queued PostQuitMessage(0) would leave a stale
        // WM_QUIT on the thread queue and terminate the next message loop prematurely.
        // Setting _exitRequested and posting a benign wake message (WM_MACUI_WAKE / WM_NULL)
        // unblocks MsgWaitForMultipleObjects cleanly with zero WM_QUIT pollution.
        WakeUiThread(alsoPostThreadWake: true);
    }

    public void PostToUiThread(Action action)
    {
        if (action == null)
            return;

        _uiQueue.Enqueue(action);
        WakeUiThread(alsoPostThreadWake: false);
    }

    private void WakeUiThread(bool alsoPostThreadWake)
    {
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

        bool postedWake = false;
        if (wakeHwnd != IntPtr.Zero)
            postedWake = Win32Native.PostMessageW(wakeHwnd, Win32Native.WM_MACUI_WAKE, IntPtr.Zero, IntPtr.Zero);

        if ((alsoPostThreadWake || !postedWake) && PlatformInfo.IsWindows)
        {
            uint uiNativeId = _uiNativeThreadId;
            if (uiNativeId != 0u)
            {
                try
                {
                    PostThreadMessageW(uiNativeId, WmNull, IntPtr.Zero, IntPtr.Zero);
                }
                catch
                {
                    // Ignore wake failures if the UI thread has already exited.
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        lock (ActiveHostLock)
        {
            if (s_activeHost != null && s_activeHost.TryGetTarget(out Win32PlatformHost? current) && ReferenceEquals(current, this))
                s_activeHost = null;
        }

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
        _monitorRefreshHzCache.Clear();
        for (int i = 0; i < toDispose.Count; i++)
            toDispose[i].Dispose();

        _mainWindow = null;
        ReleaseHostOleOnCurrentThread();
    }

    private void EnsureHostOleInitializedOnCurrentThread()
    {
        if (_disposed || !PlatformInfo.IsWindows)
            return;

        int threadId = Thread.CurrentThread.ManagedThreadId;
        lock (_oleLock)
        {
            if (_disposed)
                return;

            if ((_oleInitRefCounts.TryGetValue(threadId, out int existingOle) && existingOle > 0) ||
                (_comInitRefCounts.TryGetValue(threadId, out int existingCom) && existingCom > 0))
            {
                return;
            }
        }

        TryInitializeOleOrComOnCurrentThread(out bool oleInitialized, out bool comInitialized);
        if (!oleInitialized && !comInitialized)
            return;

        bool rollbackImmediately = false;
        lock (_oleLock)
        {
            if (_disposed)
            {
                rollbackImmediately = true;
            }
            else if (oleInitialized)
            {
                _oleInitRefCounts.TryGetValue(threadId, out int current);
                _oleInitRefCounts[threadId] = current + 1;
            }
            else if (comInitialized)
            {
                _comInitRefCounts.TryGetValue(threadId, out int current);
                _comInitRefCounts[threadId] = current + 1;
            }
        }

        if (rollbackImmediately)
            UninitializeOleOrComOnCurrentThread(oleInitialized, comInitialized);
    }

    private void ReleaseHostOleOnCurrentThread()
    {
        if (!PlatformInfo.IsWindows)
            return;

        int threadId = Thread.CurrentThread.ManagedThreadId;
        int oleCount = 0;
        int comCount = 0;

        lock (_oleLock)
        {
            if (_oleInitRefCounts.TryGetValue(threadId, out oleCount))
                _oleInitRefCounts.Remove(threadId);
            if (_comInitRefCounts.TryGetValue(threadId, out comCount))
                _comInitRefCounts.Remove(threadId);
        }

        for (int i = 0; i < oleCount; i++)
            UninitializeOleOrComOnCurrentThread(oleInitialized: true, comInitialized: false);

        for (int i = 0; i < comCount; i++)
            UninitializeOleOrComOnCurrentThread(oleInitialized: false, comInitialized: true);
    }

    private static void TryInitializeOleOrComOnCurrentThread(out bool oleInitialized, out bool comInitialized)
    {
        oleInitialized = false;
        comInitialized = false;
        if (!PlatformInfo.IsWindows)
            return;

        try
        {
            int hr = Win32Native.OleInitialize(IntPtr.Zero);
            oleInitialized = hr == Win32Native.S_OK || hr == Win32Native.S_FALSE;
        }
        catch
        {
            oleInitialized = false;
            try
            {
                int hr = Win32Native.CoInitializeEx(IntPtr.Zero, Win32Native.COINIT_APARTMENTTHREADED);
                comInitialized = hr == Win32Native.S_OK || hr == Win32Native.S_FALSE;
            }
            catch
            {
                comInitialized = false;
            }
        }
    }

    private static void UninitializeOleOrComOnCurrentThread(bool oleInitialized, bool comInitialized)
    {
        if (oleInitialized)
        {
            try
            {
                Win32Native.OleUninitialize();
            }
            catch
            {
                // Ignore OLE teardown errors during shutdown.
            }
        }
        else if (comInitialized)
        {
            try
            {
                Win32Native.CoUninitialize();
            }
            catch
            {
                // Ignore COM teardown errors during shutdown.
            }
        }
    }

    private void OnMainWindowClosed()
    {
        RequestExit();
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

    private void UpdateEffectiveDisplayHzIfChanged(int displayHz)
    {
        int safeHz = MathHelper.Clamp(displayHz > 0 ? displayHz : 60, 30, 1000);
        lock (_policyLock)
        {
            if (_effectiveDisplayHz == safeHz)
                return;

            _effectiveDisplayHz = safeHz;
            UpdateEffectiveTargetFpsLocked();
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

        int displayHz = _effectiveDisplayHz > 0
            ? _effectiveDisplayHz
            : (DetectedRefreshRateHz > 0 ? DetectedRefreshRateHz : 60);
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

    private double? GetMinRemainingWakeDelaySeconds(
        long nowTicks,
        out bool hasImmediateContinuous,
        out int activeDisplayHz)
    {
        hasImmediateContinuous = false;
        double? minDelay = null;
        int maxContinuousHz = 0;
        int maxVisibleHz = 0;
        FillRenderSnapshot();
        try
        {
            for (int i = 0; i < _renderSnapshot.Count; i++)
            {
                Win32Window w = _renderSnapshot[i];
                if (w.IsClosed || !w.CanRender)
                    continue;

                int windowHz = QueryWindowRefreshRateHz(w, nowTicks);
                if (windowHz > maxVisibleHz)
                    maxVisibleHz = windowHz;

                double? delay = ComputeRemainingWakeDelaySeconds(w, nowTicks, out bool isContinuous);
                if (!delay.HasValue)
                    continue;

                if (isContinuous)
                {
                    hasImmediateContinuous = true;
                    if (windowHz > maxContinuousHz)
                        maxContinuousHz = windowHz;
                }

                if (!minDelay.HasValue || delay.Value < minDelay.Value)
                    minDelay = delay.Value;
            }

            activeDisplayHz = maxContinuousHz > 0
                ? maxContinuousHz
                : (maxVisibleHz > 0 ? maxVisibleHz : (DetectedRefreshRateHz > 0 ? DetectedRefreshRateHz : 60));
            return minDelay;
        }
        finally
        {
            _renderSnapshot.Clear();
        }
    }

    private int QueryWindowRefreshRateHz(Win32Window window, long nowTicks)
    {
        int fallbackHz = DetectedRefreshRateHz > 0 ? DetectedRefreshRateHz : 60;
        if (!PlatformInfo.IsWindows)
            return fallbackHz;

        IntPtr hwnd = window.NativeHandle;
        if (hwnd == IntPtr.Zero)
            return fallbackHz;

        if (_monitorCacheLastResetTicks == 0 ||
            (nowTicks - _monitorCacheLastResetTicks) / (double)Stopwatch.Frequency >= MonitorRefreshCacheTtlSeconds)
        {
            _monitorRefreshHzCache.Clear();
            _monitorCacheLastResetTicks = nowTicks;
        }

        try
        {
            IntPtr hMonitor = Win32Native.MonitorFromWindow(hwnd, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero)
                return fallbackHz;

            if (_monitorRefreshHzCache.TryGetValue(hMonitor, out int cachedHz))
                return cachedHz;

            int resolvedHz = fallbackHz;
            var monitorInfo = new MONITORINFOEXW
            {
                cbSize = (uint)Marshal.SizeOf<MONITORINFOEXW>(),
                szDevice = string.Empty
            };

            if (GetMonitorInfoExW(hMonitor, ref monitorInfo) &&
                !string.IsNullOrEmpty(monitorInfo.szDevice))
            {
                var devMode = new Win32Native.DEVMODEW
                {
                    dmSize = (ushort)Marshal.SizeOf<Win32Native.DEVMODEW>()
                };

                if (Win32Native.EnumDisplaySettingsW(monitorInfo.szDevice, Win32Native.ENUM_CURRENT_SETTINGS, ref devMode) &&
                    devMode.dmDisplayFrequency > 1)
                {
                    resolvedHz = MathHelper.Clamp((int)devMode.dmDisplayFrequency, 30, 1000);
                }
            }

            _monitorRefreshHzCache[hMonitor] = resolvedHz;
            return resolvedHz;
        }
        catch
        {
            return fallbackHz;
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

#if NET8_0_OR_GREATER
internal static class Win32PlatformModuleInitializer
{
#pragma warning disable CA2255
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        MacPlatformRegistry.RegisterWin32HostFactory(() => new Win32PlatformHost());
        MacApp.RegisterWindowsHostFactory(
            () => new Win32PlatformHost(),
            (win, isDark) =>
            {
                if (win is Win32Window w)
                    w.SetDarkTitleBarHint(isDark);
            });
    }
}
#endif

/// <summary>
/// NativeAOT-friendly fluent extensions for explicitly wiring the Windows (Win32) platform host
/// into <see cref="MacAppBuilder"/> without runtime reflection.
/// </summary>
public static class MacWin32Extensions
{
    /// <summary>
    /// Explicitly registers and selects <see cref="Win32PlatformHost"/> as the desktop platform host.
    /// </summary>
    public static MacAppBuilder UseWin32(this MacAppBuilder builder)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        MacPlatformRegistry.RegisterWin32HostFactory(() => new Win32PlatformHost());
        MacApp.RegisterWindowsHostFactory(
            () => new Win32PlatformHost(),
            (win, isDark) =>
            {
                if (win is Win32Window w)
                    w.SetDarkTitleBarHint(isDark);
            });
        return builder.UseHostFactory(() => new Win32PlatformHost());
    }
}

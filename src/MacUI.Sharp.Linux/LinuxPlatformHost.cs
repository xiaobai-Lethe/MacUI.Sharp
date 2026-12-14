using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Linux platform host managing X11 and native Wayland display connections, event routing,
/// dynamic frame-rate policy (VSync / FixedCap / Unlimited), event-driven timed animation wakeups,
/// idle GPU cache purging, native file dialog registration, and thread-safe UI dispatching.
/// </summary>
public sealed class LinuxPlatformHost : IPlatformHost
{
    private const string LibC = "libc";
    private const int F_GETFD = 1;
    private const int F_SETFD = 2;
    private const int F_GETFL = 3;
    private const int F_SETFL = 4;
    private const int FD_CLOEXEC = 1;
    private const int O_NONBLOCK = 0x0800;
    private const short POLLOUT = 0x0004;
    private const short POLLERR = 0x0008;
    private const short POLLHUP = 0x0010;
    private const short POLLNVAL = 0x0020;
    private const int EINTR = 4;
    private const int MaxModalPumpEventsPerTick = 256;
    private const int MaxDeferredModalX11Events = 256;

#pragma warning disable CS0649 // Populated from native Xlib XErrorEvent pointer
    [StructLayout(LayoutKind.Sequential)]
    private struct XErrorEvent
    {
        public int type;
        public IntPtr display;
        public IntPtr resourceid;
        public UIntPtr serial;
        public byte error_code;
        public byte request_code;
        public byte minor_code;
    }
#pragma warning restore CS0649

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int X11ErrorHandlerDelegate(IntPtr display, IntPtr errorEventPtr);

    [DllImport(X11Native.LibX11, EntryPoint = "XSetErrorHandler")]
    private static extern IntPtr XSetErrorHandler(X11ErrorHandlerDelegate handler);

    [DllImport(LibC, EntryPoint = "pipe", SetLastError = true)]
    private static unsafe extern int PipeNative(int* fds);

    [DllImport(LibC, EntryPoint = "fcntl", SetLastError = true)]
    private static extern int FcntlNative(int fd, int cmd, int arg);

    [DllImport(LibC, EntryPoint = "poll", SetLastError = true)]
    private static unsafe extern int PollNative(X11Native.PollFd* fds, UIntPtr nfds, int timeout);

    [DllImport(LibC, EntryPoint = "read", SetLastError = true)]
    private static unsafe extern IntPtr ReadNative(int fd, byte* buf, UIntPtr count);

    [DllImport(LibC, EntryPoint = "write", SetLastError = true)]
    private static unsafe extern IntPtr WriteNative(int fd, byte* buf, UIntPtr count);

    [DllImport(LibC, EntryPoint = "close", SetLastError = true)]
    private static extern int CloseNative(int fd);

    // Static GC-pinned delegate so Xlib's global XErrorHandler pointer is never collected.
    private static readonly X11ErrorHandlerDelegate s_x11ErrorHandler = OnX11ProtocolError;
    private static readonly object s_xInitThreadsLock = new();
    private static readonly object s_knownHandlesLock = new();
    private static readonly Dictionary<IntPtr, int> s_knownX11WindowHandles = new();
    private static readonly Dictionary<IntPtr, int> s_knownWaylandWindowHandles = new();
    private static volatile bool s_xInitThreadsInitialized;
    private static int s_lastX11ErrorCode;
    private static int s_lastX11RequestCode;
    private static int s_lastX11MinorCode;
    private static long s_x11ErrorCount;
    private static volatile bool s_pollUnavailable;
    private static volatile bool s_xrandrUnavailable;
    private static volatile LinuxPlatformHost? s_activeHost;
    private static readonly object s_screenProviderLock = new();
    private static volatile WaylandScreenProvider? s_waylandScreenProvider;

    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private readonly object _windowsLock = new();
    private readonly object _x11WakeLock = new();
    private readonly object _wakePipeReadLock = new();
    private readonly object _wakePipeWriteLock = new();
    private readonly object _deferredModalEventsLock = new();
    private readonly AutoResetEvent _wakeEvent = new(false);
    private readonly Dictionary<IntPtr, X11Window> _windows = new();
    private readonly List<X11Window> _pendingDisposeX11Windows = new();
    private readonly List<WaylandWindow> _waylandWindows = new();
    private readonly Dictionary<WaylandWindow, IntPtr> _waylandWindowHandles = new();
    private readonly List<WaylandWindow> _pendingDisposeWaylandWindows = new();
    private readonly Queue<X11Native.XEvent> _deferredModalX11Events = new();
    private readonly Action _portalWaitPumpCallback;
    private IntPtr _display;
    private IntPtr _wakeAtom;
    private IntPtr _wmProtocolsAtom;
    private IntPtr _netWmPingAtom;
    private IntPtr _waylandDisplay;
    private IntPtr _activeWaylandLoopDisplay;
    private int _wakeReadFd = -1;
    private int _wakeWriteFd = -1;
    private int _xrandrEventBase = -1;
    private bool _hasXrandrEventBase;
    private volatile int _deferredModalX11EventCount;
    private volatile int _eventLoopThreadId;
    private bool _isPumpingModalDialog;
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
        RegisterScreenProvider();
        MacApp.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
        MacPlatformRegistry.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
    }

    public LinuxPlatformHost()
    {
        _portalWaitPumpCallback = PumpEventsDuringModalDialog;
        RegisterTrayBackend();
        RegisterFileDialogProvider(overwriteExisting: false);
        RegisterScreenProvider();
        TryInitializeWakePipe();
    }

    internal static LinuxPlatformHost? ActiveHost => s_activeHost;

    internal bool IsWaylandActive
    {
        get
        {
            lock (_windowsLock)
            {
                return _waylandWindows.Count > 0 && _windows.Count == 0;
            }
        }
    }

    /// <summary>
    /// Calls <see cref="X11Native.XInitThreads"/> exactly once per process before any X11 display
    /// connection opens, ensuring Xlib thread safety regardless of whether the first display connection
    /// is opened by <see cref="LinuxPlatformHost"/>, <see cref="X11ScreenProvider"/>, or <see cref="LinuxTrayIcon"/>.
    /// </summary>
    internal static void EnsureXInitThreads()
    {
        if (!PlatformInfo.IsLinux || s_xInitThreadsInitialized)
            return;

        lock (s_xInitThreadsLock)
        {
            if (s_xInitThreadsInitialized)
                return;

            try
            {
                X11Native.XInitThreads();
            }
            catch
            {
                // Ignore if libX11 is unavailable on headless/non-X11 hosts.
            }

            s_xInitThreadsInitialized = true;
        }
    }

    internal static bool IsKnownX11WindowHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
            return false;

        lock (s_knownHandlesLock)
        {
            return s_knownX11WindowHandles.TryGetValue(handle, out int count) && count > 0;
        }
    }

    internal static bool IsKnownWaylandWindowHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
            return false;

        lock (s_knownHandlesLock)
        {
            return s_knownWaylandWindowHandles.TryGetValue(handle, out int count) && count > 0;
        }
    }

    private static void RegisterKnownWindowHandle(Dictionary<IntPtr, int> registry, IntPtr handle)
    {
        if (handle == IntPtr.Zero)
            return;

        lock (s_knownHandlesLock)
        {
            registry[handle] = registry.TryGetValue(handle, out int count) ? count + 1 : 1;
        }
    }

    private static void UnregisterKnownWindowHandle(Dictionary<IntPtr, int> registry, IntPtr handle)
    {
        if (handle == IntPtr.Zero)
            return;

        lock (s_knownHandlesLock)
        {
            if (!registry.TryGetValue(handle, out int count))
                return;

            if (count <= 1)
                registry.Remove(handle);
            else
                registry[handle] = count - 1;
        }
    }

    /// <summary>Gets the most recent non-fatal X11 protocol error code captured by the installed XErrorHandler.</summary>
    public static int LastX11ErrorCode => Volatile.Read(ref s_lastX11ErrorCode);

    /// <summary>Gets the major request opcode of the most recent captured X11 protocol error.</summary>
    public static int LastX11RequestCode => Volatile.Read(ref s_lastX11RequestCode);

    /// <summary>Gets the minor request opcode of the most recent captured X11 protocol error.</summary>
    public static int LastX11MinorCode => Volatile.Read(ref s_lastX11MinorCode);

    /// <summary>Gets the total number of non-fatal X11 protocol errors intercepted instead of terminating the process.</summary>
    public static long X11ErrorCount => Interlocked.Read(ref s_x11ErrorCount);

    /// <summary>
    /// Gets the latest diagnostic note recorded when falling back from a Wayland request to X11/XWayland
    /// or rejecting a pure-Wayland interactive launch.
    /// </summary>
    public string? LastWaylandFallbackDiagnostic { get; private set; }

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

        bool isFirstWindow;
        lock (_windowsLock)
        {
            isFirstWindow = _windows.Count == 0 && _waylandWindows.Count == 0;
        }

        var effectiveOptions = platformOptions ?? new MacPlatformOptions
        {
            PerformanceMode = isFirstWindow ? MacConfig.PerformanceMode : _performanceMode,
            FrameRateMode = isFirstWindow ? MacConfig.FrameRateMode : _frameRateMode,
            TargetFps = isFirstWindow
                ? MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps)
                : _configuredTargetFps,
            RenderOnDemand = MacConfig.RenderOnDemand
        };

        int normalizedOptionsFps = MacPerformancePolicy.NormalizeTargetFps(effectiveOptions.TargetFps);
        MacFrameRateLimitMode optionsFpsMode = effectiveOptions.FrameRateMode;
        if (normalizedOptionsFps > 0 && optionsFpsMode == MacFrameRateLimitMode.AutoVSync)
            optionsFpsMode = MacFrameRateLimitMode.FixedCap;

        bool explicitPerf = platformOptions != null &&
            platformOptions.PerformanceMode != MacPerformanceMode.Balanced;
        bool explicitFps = platformOptions != null &&
            (platformOptions.FrameRateMode != MacFrameRateLimitMode.AutoVSync || normalizedOptionsFps > 0);

        MacPerformanceMode windowPerfMode;
        MacFrameRateLimitMode windowFpsMode;
        int windowTargetFps;

        if (isFirstWindow)
        {
            _hasExplicitPerformanceOverride = explicitPerf;
            _hasExplicitFrameRateOverride = explicitFps;
            _performanceMode = explicitPerf ? effectiveOptions.PerformanceMode : MacConfig.PerformanceMode;
            _frameRateMode = explicitFps ? optionsFpsMode : MacConfig.FrameRateMode;
            _configuredTargetFps = explicitFps
                ? normalizedOptionsFps
                : MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps);

            windowPerfMode = _performanceMode;
            windowFpsMode = _frameRateMode;
            windowTargetFps = _configuredTargetFps;
        }
        else
        {
            // Do not overwrite host-wide performance/FPS policy when opening secondary windows or dialogs.
            windowPerfMode = explicitPerf ? effectiveOptions.PerformanceMode : _performanceMode;
            windowFpsMode = explicitFps ? optionsFpsMode : _frameRateMode;
            windowTargetFps = explicitFps ? normalizedOptionsFps : _configuredTargetFps;
        }

        bool waylandSessionAvailable = WaylandNative.IsWaylandSessionAvailable();
        bool interactiveWaylandAvailable = WaylandNative.IsInteractiveWaylandAvailable();
        bool x11DisplayAvailable = _display != IntPtr.Zero ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));
        bool allowHeadlessWayland = IsHeadlessWaylandAllowed();

        bool shouldTryInteractiveWayland = interactiveWaylandAvailable &&
            (effectiveOptions.PreferWayland || !x11DisplayAvailable || ShouldUseNativeWayland(effectiveOptions, waylandSessionAvailable, x11DisplayAvailable));
        bool shouldTryHeadlessWayland = !shouldTryInteractiveWayland &&
            allowHeadlessWayland &&
            ShouldUseNativeWayland(effectiveOptions, waylandSessionAvailable, x11DisplayAvailable);

        if (shouldTryInteractiveWayland || shouldTryHeadlessWayland)
        {
            bool requireInteractive = shouldTryInteractiveWayland && !allowHeadlessWayland;
            WaylandWindow? waylandWindow = TryCreateWaylandWindow(windowOptions, effectiveOptions, requireInteractive);
            if (waylandWindow != null)
            {
                if (isFirstWindow)
                    TryRefreshWaylandDisplayHz();
                waylandWindow.ApplyPerformanceMode(windowPerfMode);
                waylandWindow.ApplyFrameRatePolicy(windowFpsMode, windowTargetFps);

                lock (_windowsLock)
                {
                    _waylandWindows.Add(waylandWindow);
                    IntPtr wlHandle = waylandWindow.NativeHandle;
                    _waylandWindowHandles[waylandWindow] = wlHandle;
                    RegisterKnownWindowHandle(s_knownWaylandWindowHandles, wlHandle);
                }

                waylandWindow.Closed += () => OnTrackedWaylandWindowClosed(waylandWindow);
                return waylandWindow;
            }

            if (x11DisplayAvailable)
            {
                LastWaylandFallbackDiagnostic =
                    "Native Wayland compositor connection or xdg_wm_base/wl_surface binding failed; " +
                    "falling back smoothly to interactive X11/XWayland via DISPLAY.";
                Trace.TraceWarning("[MacUI.Sharp.Linux] " + LastWaylandFallbackDiagnostic);
            }
            else
            {
                LastWaylandFallbackDiagnostic =
                    "Pure Wayland session detected without X11/XWayland DISPLAY, and native Wayland surface binding failed.";
                throw new PlatformNotSupportedException(
                    "Pure Wayland session detected (WAYLAND_DISPLAY is set) without an X11/XWayland DISPLAY, " +
                    "and native Wayland interactive surface binding (wl_compositor/xdg_wm_base/wl_shm) failed. " +
                    "Enable XWayland (ensure DISPLAY is set) for fallback, or set " +
                    "MACUI_ALLOW_HEADLESS_WAYLAND=1 for headless offscreen Wayland testing.");
            }
        }
        else if (!x11DisplayAvailable && waylandSessionAvailable)
        {
            LastWaylandFallbackDiagnostic =
                "Pure Wayland session detected without X11/XWayland DISPLAY, and native Wayland interactive protocol symbols are unavailable.";
            throw new PlatformNotSupportedException(
                "No X11/XWayland DISPLAY is available in this pure Wayland session (WAYLAND_DISPLAY is set), " +
                "and libwayland-client interactive surface protocol symbols could not be loaded. " +
                "Enable XWayland so DISPLAY is set, or set MACUI_ALLOW_HEADLESS_WAYLAND=1 with PreferWayland=true for headless offscreen testing.");
        }

        EnsureDisplayOpen();

        var window = new X11Window(_display, windowOptions, effectiveOptions);
        if (isFirstWindow)
            _detectedDisplayHz = window.DetectedDisplayHz;
        window.ApplyPerformanceMode(windowPerfMode);
        window.ApplyFrameRatePolicy(windowFpsMode, windowTargetFps);

        IntPtr windowHandle = window.NativeHandle;
        lock (_windowsLock)
        {
            _windows[windowHandle] = window;
            RegisterKnownWindowHandle(s_knownX11WindowHandles, windowHandle);
        }

        window.Closed += () => OnTrackedX11WindowClosed(windowHandle, window);
        return window;
    }

    public void Run(IPlatformWindow mainWindow)
    {
        if (mainWindow == null)
            throw new ArgumentNullException(nameof(mainWindow));

        using IDisposable uiSyncContext = MacDispatcher.InstallSynchronizationContext(this);
        LinuxPlatformHost? previousActiveHost = s_activeHost;
        s_activeHost = this;

        try
        {
            if (mainWindow is WaylandWindow waylandMain)
            {
                RunWaylandLoop(waylandMain);
                return;
            }

            if (mainWindow is not X11Window x11Main)
                throw new ArgumentException("Window must be created by LinuxPlatformHost.", nameof(mainWindow));

            RunX11Loop(x11Main);
        }
        finally
        {
            if (ReferenceEquals(s_activeHost, this))
                s_activeHost = previousActiveHost;
        }
    }

    public void RequestExit()
    {
        _exitRequested = true;
        SignalWakeEvent();
        if (!SignalWakePipe())
            TryWakeX11EventLoop();
    }

    public void PostToUiThread(Action action)
    {
        if (action == null)
            return;

        _uiQueue.Enqueue(action);
        SignalWakeEvent();
        if (!SignalWakePipe())
            TryWakeX11EventLoop();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _exitRequested = true;
        _disposed = true;
        if (ReferenceEquals(LinuxFileDialogProvider.PortalWaitPumpCallback, _portalWaitPumpCallback))
            LinuxFileDialogProvider.PortalWaitPumpCallback = null;
        _eventLoopThreadId = 0;
        _activeWaylandLoopDisplay = IntPtr.Zero;
        ClearDeferredModalX11Events();
        CloseWakePipe();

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
            foreach (IntPtr handle in _windows.Keys)
                UnregisterKnownWindowHandle(s_knownX11WindowHandles, handle);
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
            foreach (IntPtr wlHandle in _waylandWindowHandles.Values)
                UnregisterKnownWindowHandle(s_knownWaylandWindowHandles, wlHandle);
            _waylandWindowHandles.Clear();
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
            _wmProtocolsAtom = IntPtr.Zero;
            _netWmPingAtom = IntPtr.Zero;
            _hasXrandrEventBase = false;
            _xrandrEventBase = -1;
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

        int previousLoopThreadId = _eventLoopThreadId;
        IntPtr previousWaylandLoopDisplay = _activeWaylandLoopDisplay;
        Action? previousPortalPumpCallback = LinuxFileDialogProvider.PortalWaitPumpCallback;
        _eventLoopThreadId = Environment.CurrentManagedThreadId;
        _activeWaylandLoopDisplay = IntPtr.Zero;
        LinuxFileDialogProvider.PortalWaitPumpCallback = _portalWaitPumpCallback;

        try
        {
            x11Main.Show();
            ApplyActivePolicyToX11Windows(renderSnapshot);
            _policySyncPending = false;

            while (!_exitRequested && !x11Main.IsClosed && _display != IntPtr.Zero)
            {
                DrainPendingX11Events();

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

                X11OsPopupWindow.RenderDirtyPopups();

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

                    if (!HasPendingX11Events() && _uiQueue.IsEmpty)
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

                    if (!HasPendingX11Events() && _uiQueue.IsEmpty)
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

                    if (!HasPendingX11Events() && _uiQueue.IsEmpty)
                        WaitForX11EventsOrSleep(idleWaitMs);
                }
            }
        }
        finally
        {
            if (ReferenceEquals(LinuxFileDialogProvider.PortalWaitPumpCallback, _portalWaitPumpCallback))
                LinuxFileDialogProvider.PortalWaitPumpCallback = previousPortalPumpCallback;
            _activeWaylandLoopDisplay = previousWaylandLoopDisplay;
            _eventLoopThreadId = previousLoopThreadId;
            ClearDeferredModalX11Events();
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
        TryRefreshWaylandDisplayHz();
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
        int previousLoopThreadId = _eventLoopThreadId;
        IntPtr previousWaylandLoopDisplay = _activeWaylandLoopDisplay;
        Action? previousPortalPumpCallback = LinuxFileDialogProvider.PortalWaitPumpCallback;
        _eventLoopThreadId = Environment.CurrentManagedThreadId;
        _activeWaylandLoopDisplay = activeDisplay;
        LinuxFileDialogProvider.PortalWaitPumpCallback = _portalWaitPumpCallback;

        try
        {
            waylandMain.Show();
            ApplyActivePolicyToWaylandWindows(waylandMain, renderSnapshot);
            _policySyncPending = false;
            while (!_exitRequested && !waylandMain.IsClosed)
            {
                if (!DispatchPendingWaylandEvents(activeDisplay))
                {
                    _exitRequested = true;
                    break;
                }

                if (_exitRequested || waylandMain.IsClosed)
                    break;

                PumpWaylandKeyRepeats(waylandMain, renderSnapshot);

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
                    out double? minWakeDelaySeconds,
                    out bool hasPendingFrameCallback);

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
                            out double? postWakeDelaySeconds,
                            out bool postPendingFrameCallback);

                        if (stillImmediate)
                        {
                            int keyRepeatDelayMs = GetMinWaylandKeyRepeatDelayMs(waylandMain, renderSnapshot);
                            double remainingMs = nextFrameAtMs - postRenderNowMs;
                            if (keyRepeatDelayMs == 0)
                            {
                                // Key repeat is due immediately; return to top of loop without sleeping.
                            }
                            else if (remainingMs > 1.5)
                            {
                                int waitMs = MathHelper.Clamp((int)Math.Floor(remainingMs - 0.5), 1, 16);
                                waitMs = Math.Min(waitMs, keyRepeatDelayMs);
                                if (waitMs > 0)
                                    WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                            }
                            else if (remainingMs > 0.15)
                            {
                                Thread.Yield();
                            }
                        }
                        else if (!stillDueTimed)
                        {
                            if (postPendingFrameCallback)
                            {
                                // Compositor owns frame pacing via wl_surface::frame / wl_callback::done.
                                // In AutoVSync (non-PowerSaver), align nextFrameAtMs so wl_callback::done
                                // renders immediately; in FixedCap/PowerSaver, preserve nextFrameAtMs.
                                if (fpsMode == MacFrameRateLimitMode.AutoVSync && perfMode != MacPerformanceMode.PowerSaver)
                                    nextFrameAtMs = postRenderNowMs;

                                int baseWaitMs = postWakeDelaySeconds.HasValue
                                    ? MathHelper.Clamp((int)Math.Ceiling(postWakeDelaySeconds.Value * 1000.0), 1, 1000)
                                    : idleWaitMs;
                                int waitMs = ComputeWaylandPollTimeoutMs(waylandMain, renderSnapshot, baseWaitMs);
                                if (waitMs > 0)
                                    WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                            }
                            else
                            {
                                nextFrameAtMs = postRenderNowMs;
                                if (postWakeDelaySeconds.HasValue)
                                {
                                    int baseWaitMs = MathHelper.Clamp((int)Math.Ceiling(postWakeDelaySeconds.Value * 1000.0), 1, 1000);
                                    int waitMs = ComputeWaylandPollTimeoutMs(waylandMain, renderSnapshot, baseWaitMs);
                                    if (waitMs > 0)
                                        WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                                }
                                else
                                {
                                    idleSinceMs = postRenderNowMs;
                                    int waitMs = ComputeWaylandPollTimeoutMs(waylandMain, renderSnapshot, idleWaitMs);
                                    if (waitMs > 0)
                                        WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                                }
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
                    if (!hasPendingFrameCallback ||
                        (fpsMode == MacFrameRateLimitMode.AutoVSync && perfMode != MacPerformanceMode.PowerSaver))
                    {
                        nextFrameAtMs = nowMs;
                    }

                    if (_uiQueue.IsEmpty)
                    {
                        int baseWaitMs = MathHelper.Clamp((int)Math.Ceiling(minWakeDelaySeconds.Value * 1000.0), 1, 1000);
                        int waitMs = ComputeWaylandPollTimeoutMs(waylandMain, renderSnapshot, baseWaitMs);
                        if (waitMs > 0)
                            WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                    }
                }
                else if (hasPendingFrameCallback)
                {
                    // At least one animating window is waiting on wl_callback::done from the compositor.
                    // Sleep in poll() on the Wayland socket + wake pipe so input, explicit wakeups,
                    // key repeats, and wl_callback::done wake us immediately without spinning CPU.
                    idleSinceMs = double.NaN;
                    idlePurged = false;
                    if (fpsMode == MacFrameRateLimitMode.AutoVSync && perfMode != MacPerformanceMode.PowerSaver)
                        nextFrameAtMs = nowMs;

                    if (_uiQueue.IsEmpty)
                    {
                        int waitMs = ComputeWaylandPollTimeoutMs(waylandMain, renderSnapshot, idleWaitMs);
                        if (waitMs > 0)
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
                    {
                        int waitMs = ComputeWaylandPollTimeoutMs(waylandMain, renderSnapshot, idleWaitMs);
                        if (waitMs > 0)
                            WaitForWaylandEventsOrSleep(activeDisplay, waitMs);
                    }
                }
            }
        }
        finally
        {
            if (ReferenceEquals(LinuxFileDialogProvider.PortalWaitPumpCallback, _portalWaitPumpCallback))
                LinuxFileDialogProvider.PortalWaitPumpCallback = previousPortalPumpCallback;
            _activeWaylandLoopDisplay = previousWaylandLoopDisplay;
            _eventLoopThreadId = previousLoopThreadId;
            MacConfig.PerformanceModeChanged -= OnMacConfigPerformanceModeChanged;
            MacConfig.FrameRatePolicyChanged -= OnMacConfigFrameRatePolicyChanged;
            waylandMain.Closed -= OnMainWindowClosed;
            DrainUiQueue();
            PruneClosedWaylandWindows(waylandMain);
        }
    }

    private WaylandWindow? TryCreateWaylandWindow(
        MacWindowOptions windowOptions,
        MacPlatformOptions effectiveOptions,
        bool requireInteractiveSurface)
    {
        try
        {
            if (_waylandDisplay == IntPtr.Zero)
            {
                _waylandDisplay = WaylandNative.wl_display_connect(null);
                if (_waylandDisplay == IntPtr.Zero)
                    return null;
            }

            var window = new WaylandWindow(_waylandDisplay, ownsDisplay: false, windowOptions, effectiveOptions);
            if (requireInteractiveSurface && !window.IsInteractiveSurfaceBound)
            {
                try { window.Dispose(); } catch { }
                CleanupUnusedWaylandDisplay();
                return null;
            }

            return window;
        }
        catch
        {
            // Transparently fall back to X11 / XWayland when Wayland setup fails.
            CleanupUnusedWaylandDisplay();
            return null;
        }
    }

    private void CleanupUnusedWaylandDisplay()
    {
        bool noTrackedWaylandWindows;
        lock (_windowsLock)
            noTrackedWaylandWindows = _waylandWindows.Count == 0;

        if (noTrackedWaylandWindows && _waylandDisplay != IntPtr.Zero)
        {
            try { WaylandNative.wl_display_disconnect(_waylandDisplay); } catch { }
            _waylandDisplay = IntPtr.Zero;
        }
    }

    private void EnsureDisplayOpen()
    {
        if (_display != IntPtr.Zero)
            return;

        EnsureXInitThreads();
        InstallX11ErrorHandler();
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

            try
            {
                _wmProtocolsAtom = X11Native.XInternAtom(_display, "WM_PROTOCOLS", false);
            }
            catch
            {
                _wmProtocolsAtom = IntPtr.Zero;
            }

            try
            {
                _netWmPingAtom = X11Native.XInternAtom(_display, "_NET_WM_PING", false);
            }
            catch
            {
                _netWmPingAtom = IntPtr.Zero;
            }
        }

        TryInitializeXrandrEvents(display);

        if (PlatformInfo.IsLinux)
        {
            var x11Provider = new X11ScreenProvider(() =>
            {
                IntPtr active = ActiveHost?._display ?? IntPtr.Zero;
                return active != IntPtr.Zero ? active : (_disposed ? IntPtr.Zero : _display);
            });
            MacScreen.RegisterProvider(new CompositeLinuxScreenProvider(GetOrCreateWaylandScreenProvider(), x11Provider));
        }
    }

    internal int XrandrEventBase => _hasXrandrEventBase ? _xrandrEventBase : -1;

    internal static bool IsXrandrScreenChangeEvent(int eventType, int xrandrEventBase) =>
        xrandrEventBase > 0 && eventType == (xrandrEventBase + X11Native.RRScreenChangeNotify);

    private bool IsXrandrScreenChangeEvent(int eventType) =>
        _hasXrandrEventBase && IsXrandrScreenChangeEvent(eventType, _xrandrEventBase);

    private void TryInitializeXrandrEvents(IntPtr display)
    {
        _hasXrandrEventBase = false;
        _xrandrEventBase = -1;

        if (!PlatformInfo.IsLinux || s_xrandrUnavailable || display == IntPtr.Zero)
            return;

        try
        {
            if (!X11Native.XRRQueryExtension(display, out int eventBase, out _) || eventBase <= 0)
                return;

            _xrandrEventBase = eventBase;
            _hasXrandrEventBase = true;
        }
        catch (DllNotFoundException)
        {
            s_xrandrUnavailable = true;
            return;
        }
        catch (EntryPointNotFoundException)
        {
            s_xrandrUnavailable = true;
            return;
        }
        catch
        {
            return;
        }

        try
        {
            int screen = X11Native.XDefaultScreen(display);
            IntPtr rootWindow = X11Native.XRootWindow(display, screen);
            if (rootWindow != IntPtr.Zero)
                X11Native.XRRSelectInput(display, rootWindow, X11Native.RRScreenChangeNotifyMask);
        }
        catch (DllNotFoundException)
        {
            s_xrandrUnavailable = true;
        }
        catch (EntryPointNotFoundException)
        {
            // Keep _hasXrandrEventBase active even if XRRSelectInput is unavailable on legacy libXrandr.
        }
        catch
        {
            // Ignore non-fatal XRRSelectInput failures on headless/Xvfb servers.
        }
    }

    private bool HasPendingX11Events()
    {
        if (_deferredModalX11EventCount > 0)
            return true;

        IntPtr display = _display;
        return display != IntPtr.Zero && X11Native.XPending(display) > 0;
    }

    private void DrainPendingX11Events()
    {
        while (!_exitRequested && _display != IntPtr.Zero)
        {
            if (TryDequeueDeferredModalX11Event(out X11Native.XEvent deferredEv))
            {
                DispatchX11Event(ref deferredEv);
                continue;
            }

            if (X11Native.XPending(_display) <= 0)
                break;

            X11Native.XNextEvent(_display, out var ev);
            DispatchX11Event(ref ev);
        }
    }

    private void DispatchX11Event(ref X11Native.XEvent ev)
    {
        IntPtr wakeAtom = _wakeAtom;
        if (ev.type == X11Native.ClientMessage &&
            wakeAtom != IntPtr.Zero &&
            ev.ClientMessageEvent.message_type == wakeAtom)
        {
            return;
        }

        if (IsXrandrScreenChangeEvent(ev.type))
        {
            HandleXrandrScreenChangeNotify(ref ev);
            return;
        }

        // Call XFilterEvent at the top level of the X11 event pump BEFORE dispatching KeyPress,
        // KeyRelease, or XIM transport events to X11Window so IBus, Fcitx5, and other XIM input
        // methods intercept compose sequences and candidate keystrokes cleanly.
        if (TryFilterX11Event(ref ev))
            return;

        X11Window? target;
        lock (_windowsLock)
        {
            _windows.TryGetValue(ev.AnyEvent.window, out target);
        }

        if (target != null)
            target.ProcessEvent(ref ev);
        else
            X11OsPopupWindow.TryDispatchEvent(ref ev);
    }

    private static bool TryFilterX11Event(ref X11Native.XEvent ev)
    {
        if (!PlatformInfo.IsLinux)
            return false;

        try
        {
            return X11Native.XFilterEvent(ref ev, IntPtr.Zero);
        }
        catch
        {
            // Ignore XIM filter failures and continue standard X11 event dispatch.
            return false;
        }
    }

    private void HandleXrandrScreenChangeNotify(ref X11Native.XEvent ev)
    {
        IntPtr display = _display;
        if (PlatformInfo.IsLinux && display != IntPtr.Zero && !s_xrandrUnavailable)
        {
            try
            {
                X11Native.XRRUpdateConfiguration(ref ev);
            }
            catch (DllNotFoundException)
            {
                s_xrandrUnavailable = true;
            }
            catch (EntryPointNotFoundException)
            {
                // Ignore if XRRUpdateConfiguration is unavailable on legacy libXrandr.
            }
            catch
            {
                // Ignore transient XRandR configuration update errors.
            }
        }

        try
        {
            X11ScreenProvider.NotifyMonitorsChanged();
        }
        catch
        {
            // Keep the event loop resilient if a monitor-change listener throws.
        }

        RefreshX11DisplayHz(display);
    }

    private void RefreshX11DisplayHz(IntPtr display)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero)
            return;

        try
        {
            int refreshedHz = X11Native.QueryDisplayRefreshRate(display);
            if (refreshedHz > 0)
            {
                int clampedHz = MathHelper.Clamp(refreshedHz, 24, 1000);
                if (_detectedDisplayHz != clampedHz)
                {
                    _detectedDisplayHz = clampedHz;
                    _policySyncPending = true;
                }
            }
        }
        catch
        {
            // Keep existing refresh rate when XRandR refresh-rate probing is unavailable.
        }
    }

    private void PumpEventsDuringModalDialog()
    {
        if (_disposed || _isPumpingModalDialog || !PlatformInfo.IsLinux)
            return;

        int loopThreadId = _eventLoopThreadId;
        if (loopThreadId == 0 || Environment.CurrentManagedThreadId != loopThreadId)
            return;

        _isPumpingModalDialog = true;
        try
        {
            IntPtr waylandDisplay = _activeWaylandLoopDisplay;
            if (waylandDisplay != IntPtr.Zero)
            {
                PumpWaylandEventsDuringModalDialog(waylandDisplay);
                return;
            }

            if (_display != IntPtr.Zero)
                PumpX11EventsDuringModalDialog();
        }
        finally
        {
            _isPumpingModalDialog = false;
        }
    }

    private void PumpWaylandEventsDuringModalDialog(IntPtr waylandDisplay)
    {
        if (waylandDisplay == IntPtr.Zero)
            return;

        try
        {
            if (!DispatchPendingWaylandEvents(waylandDisplay))
                _exitRequested = true;
        }
        catch
        {
            // Keep native file dialog wait resilient against transient Wayland dispatch failures.
        }
    }

    private void PumpX11EventsDuringModalDialog()
    {
        IntPtr display = _display;
        if (display == IntPtr.Zero)
            return;

        List<X11Window>? exposedWindows = null;
        bool renderDirtyPopups = false;

        try
        {
            int processed = 0;
            while (processed < MaxModalPumpEventsPerTick &&
                   !_disposed &&
                   _display == display &&
                   X11Native.XPending(display) > 0)
            {
                processed++;
                X11Native.XNextEvent(display, out var ev);

                IntPtr wakeAtom = _wakeAtom;
                if (ev.type == X11Native.ClientMessage &&
                    wakeAtom != IntPtr.Zero &&
                    ev.ClientMessageEvent.message_type == wakeAtom)
                {
                    continue;
                }

                if (IsXrandrScreenChangeEvent(ev.type))
                {
                    HandleXrandrScreenChangeNotify(ref ev);
                    continue;
                }

                if (IsNetWmPingEvent(ref ev))
                {
                    ReplyToNetWmPing(ref ev);
                    continue;
                }

                switch (ev.type)
                {
                    case X11Native.Expose:
                    {
                        X11Window? target;
                        lock (_windowsLock)
                        {
                            _windows.TryGetValue(ev.ExposeEvent.window, out target);
                        }

                        if (target != null)
                        {
                            target.ProcessEvent(ref ev);
                            if (ev.ExposeEvent.count == 0)
                            {
                                exposedWindows ??= new List<X11Window>(2);
                                if (!exposedWindows.Contains(target))
                                    exposedWindows.Add(target);
                            }
                        }
                        else if (X11OsPopupWindow.TryDispatchEvent(ref ev))
                        {
                            renderDirtyPopups = true;
                        }
                        break;
                    }

                    case X11Native.SelectionRequest:
                    {
                        X11Window? target;
                        lock (_windowsLock)
                        {
                            _windows.TryGetValue(ev.SelectionRequestEvent.owner, out target);
                        }

                        if (target != null)
                            target.ProcessEvent(ref ev);
                        break;
                    }

                    case X11Native.SelectionClear:
                    {
                        X11Window? target;
                        lock (_windowsLock)
                        {
                            _windows.TryGetValue(ev.SelectionClearEvent.window, out target);
                        }

                        if (target != null)
                            target.ProcessEvent(ref ev);
                        break;
                    }

                    // Swallow user pointer/keyboard/XInput2 input events while a modal native
                    // file dialog is open so clicks or keys on the parent window cannot re-enter
                    // modal user handlers or fire stale activations once the dialog closes.
                    case X11Native.ButtonPress:
                    case X11Native.ButtonRelease:
                    case X11Native.MotionNotify:
                    case X11Native.KeyPress:
                    case X11Native.KeyRelease:
                    case X11Native.EnterNotify:
                    case X11Native.LeaveNotify:
                    case X11Native.GenericEvent:
                        break;

                    default:
                        EnqueueDeferredModalX11Event(in ev);
                        break;
                }
            }

            if (exposedWindows != null)
            {
                for (int i = 0; i < exposedWindows.Count; i++)
                {
                    X11Window window = exposedWindows[i];
                    if (!window.IsClosed && window.CanRender && window.WindowState != MacWindowState.Minimized)
                        window.RenderNow();
                }
            }

            if (renderDirtyPopups)
                X11OsPopupWindow.RenderDirtyPopups();

            if (!_disposed && _display == display)
                X11Native.XFlush(display);
        }
        catch
        {
            // Keep modal file dialog wait resilient against transient X11 errors.
        }
    }

    private bool IsNetWmPingEvent(ref X11Native.XEvent ev)
    {
        if (ev.type != X11Native.ClientMessage)
            return false;

        IntPtr wmProtocolsAtom = _wmProtocolsAtom;
        IntPtr netWmPingAtom = _netWmPingAtom;
        return wmProtocolsAtom != IntPtr.Zero &&
               netWmPingAtom != IntPtr.Zero &&
               ev.ClientMessageEvent.message_type == wmProtocolsAtom &&
               ev.ClientMessageEvent.ptr1 == netWmPingAtom;
    }

    private void ReplyToNetWmPing(ref X11Native.XEvent ev)
    {
        IntPtr display = _display;
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero)
            return;

        try
        {
            int screen = X11Native.XDefaultScreen(display);
            IntPtr rootWindow = X11Native.XRootWindow(display, screen);
            if (rootWindow == IntPtr.Zero)
                return;

            X11Native.XEvent reply = ev;
            reply.ClientMessageEvent.window = rootWindow;
            X11Native.XSendEvent(
                display,
                rootWindow,
                false,
                new IntPtr(X11Native.SubstructureRedirectMask | X11Native.SubstructureNotifyMask),
                ref reply);
            X11Native.XFlush(display);
        }
        catch
        {
            // Ignore transient X11 errors while replying to _NET_WM_PING.
        }
    }

    private void EnqueueDeferredModalX11Event(in X11Native.XEvent ev)
    {
        lock (_deferredModalEventsLock)
        {
            if (_deferredModalX11Events.Count >= MaxDeferredModalX11Events)
                return;

            _deferredModalX11Events.Enqueue(ev);
            _deferredModalX11EventCount = _deferredModalX11Events.Count;
        }
    }

    private bool TryDequeueDeferredModalX11Event(out X11Native.XEvent ev)
    {
        if (_deferredModalX11EventCount == 0)
        {
            ev = default;
            return false;
        }

        lock (_deferredModalEventsLock)
        {
            if (_deferredModalX11Events.Count == 0)
            {
                _deferredModalX11EventCount = 0;
                ev = default;
                return false;
            }

            ev = _deferredModalX11Events.Dequeue();
            _deferredModalX11EventCount = _deferredModalX11Events.Count;
            return true;
        }
    }

    private void ClearDeferredModalX11Events()
    {
        lock (_deferredModalEventsLock)
        {
            _deferredModalX11Events.Clear();
            _deferredModalX11EventCount = 0;
        }
    }

    private static void InstallX11ErrorHandler()
    {
        if (!PlatformInfo.IsLinux)
            return;

        try
        {
            XSetErrorHandler(s_x11ErrorHandler);
        }
        catch
        {
            // Ignore if libX11 is unavailable during probing.
        }
    }

    private static int OnX11ProtocolError(IntPtr display, IntPtr errorEventPtr)
    {
        try
        {
            if (errorEventPtr != IntPtr.Zero)
            {
                unsafe
                {
                    XErrorEvent ev = *(XErrorEvent*)errorEventPtr;
                    Volatile.Write(ref s_lastX11ErrorCode, ev.error_code);
                    Volatile.Write(ref s_lastX11RequestCode, ev.request_code);
                    Volatile.Write(ref s_lastX11MinorCode, ev.minor_code);
                }
            }

            Interlocked.Increment(ref s_x11ErrorCount);
        }
        catch
        {
            // Never allow managed exceptions to unwind across native Xlib frames.
        }

        // Return 0 so transient BadWindow / BadDrawable / BadMatch errors do not trigger Xlib's exit(1).
        return 0;
    }

    private static bool IsHeadlessWaylandAllowed()
    {
        string? raw = Environment.GetEnvironmentVariable("MACUI_ALLOW_HEADLESS_WAYLAND");
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string trimmed = raw!.Trim();
        return string.Equals(trimmed, "1", StringComparison.Ordinal) ||
               string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase);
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
            {
                _windows.Remove(windowHandle);
                UnregisterKnownWindowHandle(s_knownX11WindowHandles, windowHandle);
            }

            if (!_pendingDisposeX11Windows.Contains(window))
                _pendingDisposeX11Windows.Add(window);
        }
    }

    private void OnTrackedWaylandWindowClosed(WaylandWindow window)
    {
        lock (_windowsLock)
        {
            if (_waylandWindows.Remove(window) && _waylandWindowHandles.TryGetValue(window, out IntPtr wlHandle))
            {
                _waylandWindowHandles.Remove(window);
                UnregisterKnownWindowHandle(s_knownWaylandWindowHandles, wlHandle);
            }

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
                    {
                        if (_windows.Remove(closedKeys[i]))
                            UnregisterKnownWindowHandle(s_knownX11WindowHandles, closedKeys[i]);
                    }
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
                    if (_waylandWindowHandles.TryGetValue(w, out IntPtr wlHandle))
                    {
                        _waylandWindowHandles.Remove(w);
                        UnregisterKnownWindowHandle(s_knownWaylandWindowHandles, wlHandle);
                    }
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
        if (!SignalWakePipe())
            TryWakeX11EventLoop();
    }

    private void OnMacConfigFrameRatePolicyChanged(MacFrameRateLimitMode mode, int targetFps)
    {
        _hasExplicitFrameRateOverride = false;
        _frameRateMode = mode;
        _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        _policySyncPending = true;
        SignalWakeEvent();
        if (!SignalWakePipe())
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
        SignalWakePipe();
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

    private static WaylandScreenProvider GetOrCreateWaylandScreenProvider()
    {
        WaylandScreenProvider? existing = s_waylandScreenProvider;
        if (existing != null)
            return existing;

        lock (s_screenProviderLock)
        {
            WaylandScreenProvider? current = s_waylandScreenProvider;
            if (current == null)
            {
                current = new WaylandScreenProvider();
                s_waylandScreenProvider = current;
            }

            return current;
        }
    }

    private static void RegisterScreenProvider()
    {
        if (!PlatformInfo.IsLinux)
            return;

        var x11Provider = new X11ScreenProvider(() => ActiveHost?._display ?? IntPtr.Zero);
        MacScreen.RegisterProvider(new CompositeLinuxScreenProvider(GetOrCreateWaylandScreenProvider(), x11Provider));
    }

    private void TryRefreshWaylandDisplayHz()
    {
        if (!PlatformInfo.IsLinux)
            return;

        try
        {
            MacScreenInfo? primary = GetOrCreateWaylandScreenProvider().GetPrimaryScreen();
            if (primary != null && primary.RefreshRateHz > 0)
                _detectedDisplayHz = MathHelper.Clamp(primary.RefreshRateHz, 24, 1000);
        }
        catch
        {
            // Keep existing refresh rate when Wayland output metadata is unavailable.
        }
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

        X11OsPopupWindow.RenderDirtyPopups();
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

    private bool DispatchPendingWaylandEvents(IntPtr activeDisplay)
    {
        if (activeDisplay == IntPtr.Zero)
            return true;

        // Always perform a non-blocking (timeoutMs = 0) prepare_read / poll / read_events /
        // dispatch_pending cycle so Wayland input, configure, close, and frame callbacks are
        // never starved even under Unlimited FPS (where WaitForWaylandEventsOrSleep is skipped).
        TryPollWaylandDisplay(
            activeDisplay,
            timeoutMs: 0,
            includeWakePipe: false,
            dispatchAfterRead: true,
            out bool disconnected);

        if (disconnected)
        {
            LogWaylandDisconnect(activeDisplay);
            return false;
        }

        return true;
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

    private void PumpWaylandKeyRepeats(WaylandWindow primary, List<WaylandWindow> snapshot)
    {
        FillWaylandWindowSnapshot(primary, snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            WaylandWindow w = snapshot[i];
            if (!w.IsClosed)
                w.PumpKeyRepeat();
        }
    }

    private int GetMinWaylandKeyRepeatDelayMs(WaylandWindow primary, List<WaylandWindow> snapshot)
    {
        int minDelayMs = int.MaxValue;
        FillWaylandWindowSnapshot(primary, snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            WaylandWindow w = snapshot[i];
            if (w.IsClosed)
                continue;

            int delayMs = w.GetNextKeyRepeatDelayMs();
            if (delayMs >= 0 && delayMs < minDelayMs)
                minDelayMs = delayMs;
        }

        return minDelayMs;
    }

    private int ComputeWaylandPollTimeoutMs(WaylandWindow primary, List<WaylandWindow> snapshot, int timeoutMs)
    {
        int safeTimeoutMs = timeoutMs < 0 ? 0 : timeoutMs;
        if (safeTimeoutMs == 0)
            return 0;

        int keyRepeatDelayMs = GetMinWaylandKeyRepeatDelayMs(primary, snapshot);
        if (keyRepeatDelayMs >= 0)
            safeTimeoutMs = Math.Min(safeTimeoutMs, keyRepeatDelayMs);

        return safeTimeoutMs;
    }

    private void EvaluateWaylandWakeState(
        WaylandWindow primary,
        List<WaylandWindow> snapshot,
        double nowMs,
        out bool hasImmediate,
        out bool hasDueTimed,
        out double? minScheduledDelaySeconds,
        out bool hasPendingFrameCallback)
    {
        hasImmediate = false;
        hasDueTimed = false;
        minScheduledDelaySeconds = null;
        hasPendingFrameCallback = false;

        FillWaylandWindowSnapshot(primary, snapshot);
        for (int i = 0; i < snapshot.Count; i++)
        {
            WaylandWindow w = snapshot[i];
            if (w.IsClosed)
                continue;

            double? delay = w.GetNextWakeDelaySeconds();
            if (!delay.HasValue)
            {
                w.ClearScheduledWakeDeadline();
                continue;
            }

            if (w.IsWaitingForFrameCallback)
            {
                double waitingDelay = delay.Value;
                if (waitingDelay <= 0.0005)
                {
                    w.ClearScheduledWakeDeadline();
                    hasPendingFrameCallback = true;
                    continue;
                }

                double waitingRemaining = w.UpdateScheduledWakeDeadline(nowMs, waitingDelay);
                if (waitingRemaining <= 0.0)
                {
                    hasPendingFrameCallback = true;
                    continue;
                }

                if (!hasImmediate && !hasDueTimed)
                {
                    if (!minScheduledDelaySeconds.HasValue || waitingRemaining < minScheduledDelaySeconds.Value)
                        minScheduledDelaySeconds = waitingRemaining;
                }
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
            if (w.IsClosed || !w.CanRender || w.WindowState == MacWindowState.Minimized || w.IsWaitingForFrameCallback)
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

    private void TryInitializeWakePipe()
    {
        if (!PlatformInfo.IsLinux)
            return;

        try
        {
            int readFd = -1;
            int writeFd = -1;
            unsafe
            {
                int* fds = stackalloc int[2];
                if (PipeNative(fds) != 0)
                    return;

                readFd = fds[0];
                writeFd = fds[1];
            }

            if (readFd < 0 || writeFd < 0)
            {
                if (readFd >= 0) try { CloseNative(readFd); } catch { }
                if (writeFd >= 0) try { CloseNative(writeFd); } catch { }
                return;
            }

            ConfigureWakePipeFd(readFd);
            ConfigureWakePipeFd(writeFd);

            _wakeReadFd = readFd;
            _wakeWriteFd = writeFd;
        }
        catch
        {
            _wakeReadFd = -1;
            _wakeWriteFd = -1;
        }
    }

    private static void ConfigureWakePipeFd(int fd)
    {
        try
        {
            int fdFlags = FcntlNative(fd, F_GETFD, 0);
            if (fdFlags >= 0)
                FcntlNative(fd, F_SETFD, fdFlags | FD_CLOEXEC);

            int flFlags = FcntlNative(fd, F_GETFL, 0);
            if (flFlags >= 0)
                FcntlNative(fd, F_SETFL, flFlags | O_NONBLOCK);
        }
        catch
        {
            // Keep pipe usable even if fcntl flags cannot be adjusted.
        }
    }

    private bool SignalWakePipe()
    {
        if (!PlatformInfo.IsLinux || _disposed)
            return false;

        lock (_wakePipeWriteLock)
        {
            int writeFd = _wakeWriteFd;
            if (_disposed || writeFd < 0)
                return false;

            try
            {
                unsafe
                {
                    byte wakeByte = 1;
                    WriteNative(writeFd, &wakeByte, new UIntPtr(1u));
                }

                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private static void DrainWakePipe(int readFd)
    {
        if (readFd < 0)
            return;

        try
        {
            unsafe
            {
                byte* buf = stackalloc byte[64];
                for (int i = 0; i < 1024; i++)
                {
                    long bytesRead = ReadNative(readFd, buf, new UIntPtr(64u)).ToInt64();
                    if (bytesRead > 0)
                        continue;

                    if (bytesRead < 0 && Marshal.GetLastWin32Error() == EINTR)
                        continue;

                    break;
                }
            }
        }
        catch
        {
            // Ignore transient read errors during teardown.
        }
    }

    private void CloseWakePipe()
    {
        if (!PlatformInfo.IsLinux)
            return;

        // Close write end first (writing a wake byte best-effort) so any blocked poll() wakes immediately via POLLHUP.
        int writeFdToClose = -1;
        lock (_wakePipeWriteLock)
        {
            writeFdToClose = _wakeWriteFd;
            _wakeWriteFd = -1;
            if (writeFdToClose >= 0)
            {
                try
                {
                    unsafe
                    {
                        byte wakeByte = 1;
                        WriteNative(writeFdToClose, &wakeByte, new UIntPtr(1u));
                    }
                }
                catch
                {
                }
            }
        }

        if (writeFdToClose >= 0)
        {
            try { CloseNative(writeFdToClose); } catch { }
        }

        int readFdToClose = -1;
        lock (_wakePipeReadLock)
        {
            readFdToClose = _wakeReadFd;
            _wakeReadFd = -1;
        }

        if (readFdToClose >= 0)
        {
            try { CloseNative(readFdToClose); } catch { }
        }
    }

    private bool TryPollDisplayAndWakeFd(int displayFd, int timeoutMs)
    {
        if (s_pollUnavailable || !PlatformInfo.IsLinux || timeoutMs <= 0)
            return false;

        lock (_wakePipeReadLock)
        {
            int wakeReadFd = _disposed ? -1 : _wakeReadFd;
            if (displayFd < 0 && wakeReadFd < 0)
                return false;

            try
            {
                unsafe
                {
                    X11Native.PollFd* fds = stackalloc X11Native.PollFd[2];
                    int count = 0;
                    int wakeIdx = -1;

                    if (displayFd >= 0)
                    {
                        fds[count].fd = displayFd;
                        fds[count].events = X11Native.POLLIN;
                        fds[count].revents = 0;
                        count++;
                    }

                    if (wakeReadFd >= 0)
                    {
                        wakeIdx = count;
                        fds[count].fd = wakeReadFd;
                        fds[count].events = X11Native.POLLIN;
                        fds[count].revents = 0;
                        count++;
                    }

                    int pollResult = PollNative(fds, new UIntPtr((uint)count), timeoutMs);
                    if (pollResult > 0 && wakeIdx >= 0 && (fds[wakeIdx].revents & (X11Native.POLLIN | POLLHUP | POLLERR)) != 0)
                        DrainWakePipe(wakeReadFd);
                }

                // poll() already waited up to timeoutMs (or returned early on event/EINTR); never fall into a second wait.
                return true;
            }
            catch (DllNotFoundException)
            {
                s_pollUnavailable = true;
                return false;
            }
            catch (EntryPointNotFoundException)
            {
                s_pollUnavailable = true;
                return false;
            }
            catch
            {
                return false;
            }
        }
    }

    private void WaitForWakeOrDisplayEvent(int displayFd, int timeoutMs)
    {
        if (timeoutMs <= 0)
            return;

        if (TryPollDisplayAndWakeFd(displayFd, timeoutMs))
            return;

        WaitOnWakeEvent(timeoutMs);
    }

    private void WaitForX11EventsOrSleep(int timeoutMs)
    {
        if (timeoutMs <= 0 || _deferredModalX11EventCount > 0)
            return;

        int displayFd = -1;
        IntPtr display = _display;
        if (PlatformInfo.IsLinux && display != IntPtr.Zero)
        {
            try
            {
                if (X11Native.XPending(display) > 0)
                    return;

                displayFd = X11Native.XConnectionNumber(display);
            }
            catch
            {
                displayFd = -1;
            }
        }

        WaitForWakeOrDisplayEvent(displayFd, timeoutMs);
    }

    private void WaitForWaylandEventsOrSleep(IntPtr waylandDisplay, int timeoutMs)
    {
        int safeTimeoutMs = timeoutMs < 0 ? 0 : timeoutMs;

        if (waylandDisplay == IntPtr.Zero)
        {
            if (safeTimeoutMs > 0)
                WaitForWakeOrDisplayEvent(-1, safeTimeoutMs);
            return;
        }

        bool polled = TryPollWaylandDisplay(
            waylandDisplay,
            safeTimeoutMs,
            includeWakePipe: safeTimeoutMs > 0,
            dispatchAfterRead: safeTimeoutMs == 0,
            out bool disconnected);

        if (disconnected)
        {
            LogWaylandDisconnect(waylandDisplay);
            _exitRequested = true;
            return;
        }

        if (!polled && safeTimeoutMs > 0)
            WaitOnWakeEvent(safeTimeoutMs);
    }

    private bool TryPollWaylandDisplay(
        IntPtr waylandDisplay,
        int timeoutMs,
        bool includeWakePipe,
        bool dispatchAfterRead,
        out bool disconnected)
    {
        disconnected = false;
        if (!PlatformInfo.IsLinux || waylandDisplay == IntPtr.Zero)
            return false;

        int safeTimeoutMs = timeoutMs < 0 ? 0 : timeoutMs;

        if (HasWaylandDisplayError(waylandDisplay))
        {
            disconnected = true;
            return true;
        }

        if (s_pollUnavailable)
        {
            if (!TryDispatchAndFlushWaylandFallback(waylandDisplay))
                disconnected = true;
            return false;
        }

        bool preparedRead = false;
        bool prepareReadSupported = true;
        try
        {
            if (safeTimeoutMs == 0)
            {
                // Drain already-queued events before taking a Wayland read lock for non-blocking poll(0).
                while (WaylandNative.wl_display_prepare_read(waylandDisplay) != 0)
                {
                    if (WaylandNative.wl_display_dispatch_pending(waylandDisplay) < 0 ||
                        HasWaylandDisplayError(waylandDisplay))
                    {
                        disconnected = true;
                        return true;
                    }
                }

                preparedRead = true;
            }
            else
            {
                // During timed waits, if Wayland already has queued events ready to dispatch,
                // return immediately without sleeping so the loop processes and renders them right away.
                if (WaylandNative.wl_display_prepare_read(waylandDisplay) == 0)
                {
                    preparedRead = true;
                }
                else
                {
                    if (HasWaylandDisplayError(waylandDisplay))
                        disconnected = true;
                    return true;
                }
            }
        }
        catch (EntryPointNotFoundException)
        {
            // Older libwayland without wl_display_prepare_read; fall through to raw fd poll + dispatch.
            prepareReadSupported = false;
        }
        catch
        {
            if (HasWaylandDisplayError(waylandDisplay))
            {
                disconnected = true;
                return true;
            }
            return false;
        }

        try
        {
            bool needPollOut = false;
            int flushResult = WaylandNative.wl_display_flush(waylandDisplay);
            if (flushResult < 0)
            {
                if (HasWaylandDisplayError(waylandDisplay))
                {
                    disconnected = true;
                    return true;
                }

                // Socket send buffer temporarily full (EAGAIN); wake on POLLOUT during timed waits.
                needPollOut = safeTimeoutMs > 0;
            }

            int displayFd = WaylandNative.wl_display_get_fd(waylandDisplay);
            if (displayFd < 0)
            {
                if (HasWaylandDisplayError(waylandDisplay))
                {
                    disconnected = true;
                    return true;
                }
                return false;
            }

            int pollResult;
            int pollErrNo;
            short displayRevents;

            if (includeWakePipe)
            {
                lock (_wakePipeReadLock)
                {
                    int wakeReadFd = _disposed ? -1 : _wakeReadFd;
                    pollResult = PollWaylandAndOptionalWakeFd(
                        displayFd,
                        wakeReadFd,
                        needPollOut,
                        safeTimeoutMs,
                        out displayRevents,
                        out pollErrNo,
                        out bool wakeSignaled);
                    if (wakeSignaled && wakeReadFd >= 0)
                        DrainWakePipe(wakeReadFd);
                }
            }
            else
            {
                pollResult = PollWaylandAndOptionalWakeFd(
                    displayFd,
                    wakeReadFd: -1,
                    needPollOut,
                    safeTimeoutMs,
                    out displayRevents,
                    out pollErrNo,
                    out _);
            }

            bool hasInput = pollResult > 0 && (displayRevents & X11Native.POLLIN) != 0;
            bool hasHangup = pollResult > 0 && (displayRevents & POLLHUP) != 0;
            bool hasError = pollResult > 0 && (displayRevents & (POLLERR | POLLNVAL)) != 0;
            bool hasWritable = pollResult > 0 && (displayRevents & POLLOUT) != 0;

            if (preparedRead)
            {
                preparedRead = false;
                if (hasInput)
                {
                    int readResult = WaylandNative.wl_display_read_events(waylandDisplay);
                    if (readResult < 0 || HasWaylandDisplayError(waylandDisplay))
                    {
                        disconnected = true;
                        return true;
                    }
                }
                else
                {
                    WaylandNative.wl_display_cancel_read(waylandDisplay);
                }
            }

            if ((hasHangup && !hasInput) || hasError)
            {
                disconnected = true;
                return true;
            }

            if (pollResult < 0 && pollErrNo != EINTR && HasWaylandDisplayError(waylandDisplay))
            {
                disconnected = true;
                return true;
            }

            if (hasWritable)
            {
                if (WaylandNative.wl_display_flush(waylandDisplay) < 0 && HasWaylandDisplayError(waylandDisplay))
                {
                    disconnected = true;
                    return true;
                }
            }

            if (dispatchAfterRead || !prepareReadSupported)
            {
                if (WaylandNative.wl_display_dispatch_pending(waylandDisplay) < 0 ||
                    HasWaylandDisplayError(waylandDisplay))
                {
                    disconnected = true;
                    return true;
                }

                if (WaylandNative.wl_display_flush(waylandDisplay) < 0 && HasWaylandDisplayError(waylandDisplay))
                {
                    disconnected = true;
                    return true;
                }
            }

            if (hasHangup && HasWaylandDisplayError(waylandDisplay))
            {
                disconnected = true;
                return true;
            }

            return true;
        }
        catch (DllNotFoundException)
        {
            s_pollUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_pollUnavailable = true;
            return false;
        }
        catch
        {
            if (HasWaylandDisplayError(waylandDisplay))
            {
                disconnected = true;
                return true;
            }
            return false;
        }
        finally
        {
            if (preparedRead)
            {
                try { WaylandNative.wl_display_cancel_read(waylandDisplay); } catch { }
            }
        }
    }

    private static unsafe int PollWaylandAndOptionalWakeFd(
        int displayFd,
        int wakeReadFd,
        bool includePollOut,
        int timeoutMs,
        out short displayRevents,
        out int pollErrNo,
        out bool wakeSignaled)
    {
        displayRevents = 0;
        pollErrNo = 0;
        wakeSignaled = false;

        X11Native.PollFd* fds = stackalloc X11Native.PollFd[2];
        int count = 0;
        int displayIdx = -1;
        int wakeIdx = -1;

        if (displayFd >= 0)
        {
            displayIdx = count;
            fds[count].fd = displayFd;
            fds[count].events = includePollOut ? (short)(X11Native.POLLIN | POLLOUT) : X11Native.POLLIN;
            fds[count].revents = 0;
            count++;
        }

        if (wakeReadFd >= 0)
        {
            wakeIdx = count;
            fds[count].fd = wakeReadFd;
            fds[count].events = X11Native.POLLIN;
            fds[count].revents = 0;
            count++;
        }

        if (count == 0)
            return 0;

        int result = PollNative(fds, new UIntPtr((uint)count), timeoutMs);
        if (result < 0)
        {
            pollErrNo = Marshal.GetLastWin32Error();
            return result;
        }

        if (result > 0)
        {
            if (displayIdx >= 0)
                displayRevents = fds[displayIdx].revents;

            if (wakeIdx >= 0 && (fds[wakeIdx].revents & (X11Native.POLLIN | POLLHUP | POLLERR)) != 0)
                wakeSignaled = true;
        }

        return result;
    }

    private static bool HasWaylandDisplayError(IntPtr waylandDisplay)
    {
        if (waylandDisplay == IntPtr.Zero)
            return false;

        try
        {
            return WaylandNative.wl_display_get_error(waylandDisplay) != 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryDispatchAndFlushWaylandFallback(IntPtr waylandDisplay)
    {
        try
        {
            if (WaylandNative.wl_display_dispatch_pending(waylandDisplay) < 0 ||
                HasWaylandDisplayError(waylandDisplay))
            {
                return false;
            }

            if (WaylandNative.wl_display_flush(waylandDisplay) < 0 &&
                HasWaylandDisplayError(waylandDisplay))
            {
                return false;
            }

            return true;
        }
        catch
        {
            return !HasWaylandDisplayError(waylandDisplay);
        }
    }

    private static void LogWaylandDisconnect(IntPtr waylandDisplay)
    {
        int err = 0;
        try
        {
            if (waylandDisplay != IntPtr.Zero)
                err = WaylandNative.wl_display_get_error(waylandDisplay);
        }
        catch
        {
        }

        Trace.TraceWarning(
            $"[MacUI.Sharp.Linux] Wayland compositor disconnected (wl_display_get_error={err}); exiting Wayland event loop cleanly.");
    }

    private sealed class CompositeLinuxScreenProvider : IMacScreenProvider
    {
        private readonly WaylandScreenProvider _waylandProvider;
        private readonly X11ScreenProvider _x11Provider;

        public CompositeLinuxScreenProvider(WaylandScreenProvider waylandProvider, X11ScreenProvider x11Provider)
        {
            _waylandProvider = waylandProvider ?? throw new ArgumentNullException(nameof(waylandProvider));
            _x11Provider = x11Provider ?? throw new ArgumentNullException(nameof(x11Provider));
        }

        private bool ShouldPreferWayland()
        {
            try
            {
                if (_waylandProvider.HasOutputs)
                    return true;
            }
            catch
            {
                // Fall back to active-host state / X11 if Wayland output state is unavailable.
            }

            return ActiveHost?.IsWaylandActive == true;
        }

        public IReadOnlyList<MacScreenInfo> GetAllScreens()
        {
            if (ShouldPreferWayland())
            {
                try
                {
                    IReadOnlyList<MacScreenInfo> waylandScreens = _waylandProvider.GetAllScreens();
                    if (waylandScreens != null && waylandScreens.Count > 0)
                        return waylandScreens;
                }
                catch
                {
                    // Fall back cleanly to X11.
                }
            }

            return _x11Provider.GetAllScreens();
        }

        public MacScreenInfo? GetScreenFromWindow(IntPtr nativeHandle)
        {
            bool isKnownWayland = IsKnownWaylandWindowHandle(nativeHandle);
            bool isKnownX11 = !isKnownWayland && IsKnownX11WindowHandle(nativeHandle);

            if (isKnownX11)
                return _x11Provider.GetScreenFromWindow(nativeHandle);

            bool preferWayland = isKnownWayland || ShouldPreferWayland();
            if (preferWayland)
            {
                try
                {
                    MacScreenInfo? waylandScreen = _waylandProvider.GetScreenFromWindow(nativeHandle);
                    if (waylandScreen != null)
                        return waylandScreen;
                }
                catch
                {
                    // Fall back below when safe.
                }

                // Never pass a Wayland wl_surface pointer to X11 XGetWindowAttributes
                // (which would trigger an X11 BadWindow protocol error).
                if (isKnownWayland || ActiveHost?.IsWaylandActive == true)
                    return null;
            }

            return _x11Provider.GetScreenFromWindow(nativeHandle);
        }

        public MacScreenInfo? GetScreenFromPoint(MacPoint screenPoint)
        {
            if (ShouldPreferWayland())
            {
                try
                {
                    MacScreenInfo? waylandScreen = _waylandProvider.GetScreenFromPoint(screenPoint);
                    if (waylandScreen != null)
                        return waylandScreen;
                }
                catch
                {
                    // Fall back cleanly to X11.
                }
            }

            return _x11Provider.GetScreenFromPoint(screenPoint);
        }
    }
}

#if NET8_0_OR_GREATER
internal static class LinuxPlatformModuleInitializer
{
#pragma warning disable CA2255
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        MacPlatformRegistry.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
        MacApp.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
    }
}
#endif

/// <summary>
/// NativeAOT-friendly fluent extensions for configuring <see cref="MacAppBuilder"/> with the Linux platform host.
/// </summary>
public static class MacLinuxExtensions
{
    /// <summary>
    /// Explicitly binds <see cref="LinuxPlatformHost"/> onto <paramref name="builder"/> without reflection
    /// (safe for NativeAOT and trimmed .NET 8+ deployments) and registers it in <see cref="MacPlatformRegistry"/>.
    /// </summary>
    public static MacAppBuilder UseLinux(this MacAppBuilder builder)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        MacPlatformRegistry.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
        MacApp.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
        return builder.UseHostFactory(() => new LinuxPlatformHost());
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Linux platform host managing X11 and native Wayland display connections, event routing,
/// high-resolution frame pacing, native file dialog registration, and thread-safe UI dispatching.
/// </summary>
public sealed class LinuxPlatformHost : IPlatformHost
{
    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private readonly object _windowsLock = new();
    private readonly object _x11WakeLock = new();
    private readonly Dictionary<IntPtr, X11Window> _windows = new();
    private readonly List<X11Window> _pendingDisposeX11Windows = new();
    private readonly List<WaylandWindow> _waylandWindows = new();
    private readonly List<WaylandWindow> _pendingDisposeWaylandWindows = new();
    private IntPtr _display;
    private IntPtr _wakeAtom;
    private IntPtr _waylandDisplay;
    private int _targetFps = 60;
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
    /// Gets the active animation target frame rate used by the Linux event loop.
    /// </summary>
    public int TargetFps => _targetFps;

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
        _targetFps = effectiveOptions.TargetFps <= 0
            ? 60
            : MathHelper.Clamp(effectiveOptions.TargetFps, 15, 240);

        bool waylandAvailable = effectiveOptions.PreferWayland && WaylandNative.IsWaylandSessionAvailable();
        bool x11DisplayAvailable = _display != IntPtr.Zero ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));

        if (ShouldUseNativeWayland(effectiveOptions, waylandAvailable, x11DisplayAvailable))
        {
            WaylandWindow? waylandWindow = TryCreateWaylandWindow(windowOptions, effectiveOptions);
            if (waylandWindow != null)
            {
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
        TryWakeX11EventLoop();
    }

    public void PostToUiThread(Action action)
    {
        if (action == null)
            return;

        _uiQueue.Enqueue(action);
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
    }

    private void RunX11Loop(X11Window x11Main)
    {
        _exitRequested = false;
        x11Main.Closed += OnMainWindowClosed;
        x11Main.Show();

        double frameIntervalMs = 1000.0 / Math.Max(15, _targetFps);
        const int idleWaitMs = 16;
        var stopwatch = Stopwatch.StartNew();
        double nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;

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
                PruneClosedX11Windows(x11Main);

                if (_exitRequested || x11Main.IsClosed)
                    break;

                if (HasAnyPendingX11Render())
                {
                    double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                    if (nowMs >= nextFrameAtMs)
                    {
                        RenderActiveX11Windows();
                        PruneClosedX11Windows(x11Main);
                        nextFrameAtMs += frameIntervalMs;
                        if (nextFrameAtMs <= nowMs)
                            nextFrameAtMs = nowMs + frameIntervalMs;
                    }

                    if (_exitRequested || x11Main.IsClosed)
                        break;

                    if (X11Native.XPending(_display) == 0 && _uiQueue.IsEmpty)
                    {
                        if (HasAnyPendingX11Render())
                        {
                            double remainingMs = nextFrameAtMs - stopwatch.Elapsed.TotalMilliseconds;
                            if (remainingMs > 1.5)
                                WaitForX11EventsOrSleep(Math.Min(8, (int)remainingMs));
                        }
                        else
                        {
                            WaitForX11EventsOrSleep(idleWaitMs);
                            nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        }
                    }
                }
                else
                {
                    if (X11Native.XPending(_display) == 0 && _uiQueue.IsEmpty)
                        WaitForX11EventsOrSleep(idleWaitMs);

                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }
            }
        }
        finally
        {
            x11Main.Closed -= OnMainWindowClosed;
            DrainUiQueue();
            PruneClosedX11Windows(x11Main);
        }
    }

    private void RunWaylandLoop(WaylandWindow waylandMain)
    {
        _exitRequested = false;
        waylandMain.Closed += OnMainWindowClosed;
        waylandMain.Show();

        double frameIntervalMs = 1000.0 / Math.Max(15, _targetFps);
        const int idleWaitMs = 16;
        var stopwatch = Stopwatch.StartNew();
        double nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
        IntPtr activeDisplay = _waylandDisplay != IntPtr.Zero ? _waylandDisplay : waylandMain.WaylandDisplayHandle;

        try
        {
            while (!_exitRequested && !waylandMain.IsClosed)
            {
                DispatchPendingWaylandEvents();

                if (_exitRequested || waylandMain.IsClosed)
                    break;

                DrainUiQueue();
                PruneClosedWaylandWindows(waylandMain);

                if (_exitRequested || waylandMain.IsClosed)
                    break;

                if (HasAnyPendingWaylandRender(waylandMain))
                {
                    double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                    if (nowMs >= nextFrameAtMs)
                    {
                        RenderActiveWaylandWindows(waylandMain);
                        PruneClosedWaylandWindows(waylandMain);
                        nextFrameAtMs += frameIntervalMs;
                        if (nextFrameAtMs <= nowMs)
                            nextFrameAtMs = nowMs + frameIntervalMs;
                    }

                    if (_exitRequested || waylandMain.IsClosed)
                        break;

                    if (_uiQueue.IsEmpty)
                    {
                        if (HasAnyPendingWaylandRender(waylandMain))
                        {
                            double remainingMs = nextFrameAtMs - stopwatch.Elapsed.TotalMilliseconds;
                            if (remainingMs > 1.5)
                                WaitForWaylandEventsOrSleep(activeDisplay, Math.Min(8, (int)remainingMs));
                        }
                        else
                        {
                            WaitForWaylandEventsOrSleep(activeDisplay, idleWaitMs);
                            nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        }
                    }
                }
                else
                {
                    if (_uiQueue.IsEmpty)
                        WaitForWaylandEventsOrSleep(activeDisplay, idleWaitMs);

                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }
            }
        }
        finally
        {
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

    private X11Window[] GetX11WindowSnapshot()
    {
        lock (_windowsLock)
        {
            if (_windows.Count == 0)
                return Array.Empty<X11Window>();

            var snapshot = new X11Window[_windows.Count];
            _windows.Values.CopyTo(snapshot, 0);
            return snapshot;
        }
    }

    private WaylandWindow[] GetWaylandWindowSnapshot()
    {
        lock (_windowsLock)
        {
            return _waylandWindows.Count == 0
                ? Array.Empty<WaylandWindow>()
                : _waylandWindows.ToArray();
        }
    }

    private void OnMainWindowClosed()
    {
        _exitRequested = true;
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

    private bool HasAnyPendingX11Render()
    {
        X11Window[] snapshot = GetX11WindowSnapshot();
        for (int i = 0; i < snapshot.Length; i++)
        {
            X11Window window = snapshot[i];
            if (!window.IsClosed && window.CanRender && (!window.RenderOnDemand || window.ShouldRenderFrame))
                return true;
        }

        return false;
    }

    private void RenderActiveX11Windows()
    {
        X11Window[] snapshot = GetX11WindowSnapshot();
        for (int i = 0; i < snapshot.Length; i++)
        {
            X11Window window = snapshot[i];
            if (!window.IsClosed && window.CanRender && (!window.RenderOnDemand || window.ShouldRenderFrame))
                window.RenderNow();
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

    private bool HasAnyPendingWaylandRender(WaylandWindow primary)
    {
        if (!primary.IsClosed && primary.CanRender && (!primary.RenderOnDemand || primary.ShouldRenderFrame))
            return true;

        WaylandWindow[] snapshot = GetWaylandWindowSnapshot();
        for (int i = 0; i < snapshot.Length; i++)
        {
            WaylandWindow w = snapshot[i];
            if (!ReferenceEquals(w, primary) && !w.IsClosed && w.CanRender && (!w.RenderOnDemand || w.ShouldRenderFrame))
                return true;
        }

        return false;
    }

    private void RenderActiveWaylandWindows(WaylandWindow primary)
    {
        if (!primary.IsClosed && primary.CanRender && (!primary.RenderOnDemand || primary.ShouldRenderFrame))
            primary.RenderNow();

        WaylandWindow[] snapshot = GetWaylandWindowSnapshot();
        for (int i = 0; i < snapshot.Length; i++)
        {
            WaylandWindow w = snapshot[i];
            if (!ReferenceEquals(w, primary) && !w.IsClosed && w.CanRender && (!w.RenderOnDemand || w.ShouldRenderFrame))
                w.RenderNow();
        }
    }

    private void WaitForX11EventsOrSleep(int timeoutMs)
    {
        if (timeoutMs <= 0)
            return;

        if (!X11Native.TryWaitForDisplayEvent(_display, timeoutMs))
            Thread.Sleep(timeoutMs);
    }

    private static void WaitForWaylandEventsOrSleep(IntPtr waylandDisplay, int timeoutMs)
    {
        if (timeoutMs <= 0)
            return;

        if (waylandDisplay == IntPtr.Zero || !WaylandNative.TryWaitForDisplayEvent(waylandDisplay, timeoutMs))
            Thread.Sleep(timeoutMs);
    }
}

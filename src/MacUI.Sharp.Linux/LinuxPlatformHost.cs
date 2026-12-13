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
    private readonly Dictionary<IntPtr, X11Window> _windows = new();
    private readonly List<WaylandWindow> _waylandWindows = new();
    private IntPtr _display;
    private IntPtr _waylandDisplay;
    private int _targetFps = 60;
    private bool _exitRequested;
    private bool _disposed;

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

    public string PlatformName =>
        _waylandWindows.Count > 0 && _windows.Count == 0
            ? "Linux (Wayland)"
            : "Linux (X11)";

    /// <summary>
    /// Gets the active animation target frame rate used by the Linux event loop.
    /// </summary>
    public int TargetFps => _targetFps;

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

        if (effectiveOptions.PreferWayland && WaylandNative.IsWaylandSessionAvailable())
        {
            WaylandWindow? waylandWindow = TryCreateWaylandWindow(windowOptions, effectiveOptions);
            if (waylandWindow != null)
            {
                _waylandWindows.Add(waylandWindow);
                return waylandWindow;
            }
        }

        EnsureDisplayOpen();

        var window = new X11Window(_display, windowOptions, effectiveOptions);
        _windows[window.NativeHandle] = window;
        return window;
    }

    public void Run(IPlatformWindow mainWindow)
    {
        if (mainWindow == null)
            throw new ArgumentNullException(nameof(mainWindow));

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
    }

    public void PostToUiThread(Action action)
    {
        if (action == null)
            return;

        _uiQueue.Enqueue(action);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        foreach (X11Window window in _windows.Values)
            window.Dispose();
        _windows.Clear();

        for (int i = 0; i < _waylandWindows.Count; i++)
            _waylandWindows[i].Dispose();
        _waylandWindows.Clear();

        if (_display != IntPtr.Zero)
        {
            X11Native.XCloseDisplay(_display);
            _display = IntPtr.Zero;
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
                    if (_windows.TryGetValue(ev.AnyEvent.window, out X11Window? target))
                        target.ProcessEvent(ref ev);
                }

                if (_exitRequested || x11Main.IsClosed)
                    break;

                DrainUiQueue();

                if (HasAnyPendingX11Render())
                {
                    double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                    if (nowMs >= nextFrameAtMs)
                    {
                        RenderActiveX11Windows();
                        nextFrameAtMs += frameIntervalMs;
                        if (nextFrameAtMs <= nowMs)
                            nextFrameAtMs = nowMs + frameIntervalMs;
                    }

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

                if (HasAnyPendingWaylandRender(waylandMain))
                {
                    double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                    if (nowMs >= nextFrameAtMs)
                    {
                        RenderActiveWaylandWindows(waylandMain);
                        nextFrameAtMs += frameIntervalMs;
                        if (nextFrameAtMs <= nowMs)
                            nextFrameAtMs = nowMs + frameIntervalMs;
                    }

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
            if (_waylandWindows.Count == 0 && _waylandDisplay != IntPtr.Zero)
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
        _display = X11Native.XOpenDisplay(null);
        if (_display == IntPtr.Zero)
            throw new InvalidOperationException("Failed to open X11 display (check DISPLAY environment variable).");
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
        foreach (X11Window window in _windows.Values)
        {
            if (!window.IsClosed && window.CanRender && (!window.RenderOnDemand || window.ShouldRenderFrame))
                return true;
        }

        return false;
    }

    private void RenderActiveX11Windows()
    {
        foreach (X11Window window in _windows.Values)
        {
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

        for (int i = 0; i < _waylandWindows.Count; i++)
        {
            WaylandWindow w = _waylandWindows[i];
            if (!ReferenceEquals(w, primary) && !w.IsClosed && w.CanRender && (!w.RenderOnDemand || w.ShouldRenderFrame))
                return true;
        }

        return false;
    }

    private void RenderActiveWaylandWindows(WaylandWindow primary)
    {
        if (!primary.IsClosed && primary.CanRender && (!primary.RenderOnDemand || primary.ShouldRenderFrame))
            primary.RenderNow();

        for (int i = 0; i < _waylandWindows.Count; i++)
        {
            WaylandWindow w = _waylandWindows[i];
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

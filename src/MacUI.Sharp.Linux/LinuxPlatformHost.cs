using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Linux X11 platform host managing the X11 display connection, event routing,
/// high-resolution frame pacing, and thread-safe UI dispatching.
/// </summary>
public sealed class LinuxPlatformHost : IPlatformHost
{
    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private readonly Dictionary<IntPtr, X11Window> _windows = new();
    private IntPtr _display;
    private int _targetFps = 60;
    private bool _exitRequested;
    private bool _disposed;

    static LinuxPlatformHost()
    {
        RegisterTrayBackend();
        MacApp.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
    }

    public LinuxPlatformHost()
    {
        RegisterTrayBackend();
    }

    public string PlatformName => "Linux (X11)";

    /// <summary>
    /// Gets the active animation target frame rate used by the X11 event loop.
    /// </summary>
    public int TargetFps => _targetFps;

    public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
    {
        if (!PlatformInfo.IsLinux)
            throw new PlatformNotSupportedException("LinuxPlatformHost can only create windows on Linux.");

        var effectiveOptions = platformOptions ?? new MacPlatformOptions();
        _targetFps = effectiveOptions.TargetFps <= 0
            ? 60
            : MathHelper.Clamp(effectiveOptions.TargetFps, 15, 240);

        EnsureDisplayOpen();

        var window = new X11Window(_display, windowOptions, effectiveOptions);
        _windows[window.NativeHandle] = window;
        return window;
    }

    public void Run(IPlatformWindow mainWindow)
    {
        if (mainWindow == null)
            throw new ArgumentNullException(nameof(mainWindow));

        if (mainWindow is not X11Window x11Main)
            throw new ArgumentException("Window must be created by LinuxPlatformHost.", nameof(mainWindow));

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

                if (HasAnyPendingRender())
                {
                    double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                    if (nowMs >= nextFrameAtMs)
                    {
                        RenderActiveWindows();
                        nextFrameAtMs += frameIntervalMs;
                        if (nextFrameAtMs <= nowMs)
                            nextFrameAtMs = nowMs + frameIntervalMs;
                    }

                    if (X11Native.XPending(_display) == 0 && _uiQueue.IsEmpty)
                    {
                        if (HasAnyPendingRender())
                        {
                            double remainingMs = nextFrameAtMs - stopwatch.Elapsed.TotalMilliseconds;
                            if (remainingMs > 1.5)
                                WaitForEventsOrSleep(Math.Min(8, (int)remainingMs));
                        }
                        else
                        {
                            WaitForEventsOrSleep(idleWaitMs);
                            nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        }
                    }
                }
                else
                {
                    if (X11Native.XPending(_display) == 0 && _uiQueue.IsEmpty)
                        WaitForEventsOrSleep(idleWaitMs);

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

        if (_display != IntPtr.Zero)
        {
            X11Native.XCloseDisplay(_display);
            _display = IntPtr.Zero;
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

    private bool HasAnyPendingRender()
    {
        foreach (X11Window window in _windows.Values)
        {
            if (!window.IsClosed && window.CanRender && (!window.RenderOnDemand || window.ShouldRenderFrame))
                return true;
        }

        return false;
    }

    private void RenderActiveWindows()
    {
        foreach (X11Window window in _windows.Values)
        {
            if (!window.IsClosed && window.CanRender && (!window.RenderOnDemand || window.ShouldRenderFrame))
                window.RenderNow();
        }
    }

    private void WaitForEventsOrSleep(int timeoutMs)
    {
        if (timeoutMs <= 0)
            return;

        if (!X11Native.TryWaitForDisplayEvent(_display, timeoutMs))
            Thread.Sleep(timeoutMs);
    }
}

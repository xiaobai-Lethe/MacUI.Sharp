using System.Collections.Concurrent;
using System.Diagnostics;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Windows desktop platform host implementing Win32 message pumping, high-resolution frame pacing,
/// and cross-thread UI dispatching.
/// </summary>
public sealed class Win32PlatformHost : IPlatformHost
{
    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private readonly List<Win32Window> _windows = new();
    private Win32Window? _mainWindow;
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
    }

    private static void RegisterTrayBackend()
    {
        if (PlatformInfo.IsWindows)
            MacTrayIcon.PlatformBackendFactory = owner => PlatformInfo.IsWindows ? new Win32TrayIcon(owner) : null;
    }

    public string PlatformName => "Windows (Win32)";

    /// <summary>
    /// Gets the primary monitor refresh rate detected via <see cref="Win32Native.QueryPrimaryMonitorRefreshRate"/>
    /// (clamped to <c>[30 .. 240]</c> Hz, fallback <c>60</c> Hz).
    /// </summary>
    public int DetectedRefreshRateHz { get; private set; }

    /// <summary>
    /// Gets the active animation target frame rate used by the message loop.
    /// </summary>
    public int TargetFps => _targetFps;

    /// <summary>
    /// Resolves the optimal animation frame rate for the supplied platform options.
    /// When <see cref="MacPlatformOptions.TargetFps"/> is less than or equal to <c>0</c>,
    /// automatically uses the primary display's native refresh rate (e.g. 60 / 120 / 144 / 240 Hz).
    /// When <see cref="MacPlatformOptions.TargetFps"/> is positive, preserves the explicitly specified rate.
    /// </summary>
    public static int GetOptimalRefreshRate(MacPlatformOptions? options)
    {
        if (options != null && options.TargetFps > 0)
            return MathHelper.Clamp(options.TargetFps, 15, 240);

        return Win32Native.QueryPrimaryMonitorRefreshRate();
    }

    public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
    {
        if (!PlatformInfo.IsWindows)
            throw new PlatformNotSupportedException("Win32PlatformHost can only create windows on Windows.");

        var effectiveOptions = platformOptions ?? new MacPlatformOptions();
        DetectedRefreshRateHz = Win32Native.QueryPrimaryMonitorRefreshRate();
        _targetFps = effectiveOptions.TargetFps <= 0
            ? DetectedRefreshRateHz
            : MathHelper.Clamp(effectiveOptions.TargetFps, 15, 240);

        if (effectiveOptions.EnablePerMonitorDpi)
            Win32Native.TryEnablePerMonitorDpiAwareness();

        var window = new Win32Window(windowOptions, effectiveOptions);
        _windows.Add(window);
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

        win32Main.Closed += OnMainWindowClosed;
        win32Main.Show();

        double frameIntervalMs = 1000.0 / Math.Max(15, _targetFps);
        uint maxActiveWaitMs = (uint)MathHelper.Clamp((int)Math.Ceiling(frameIntervalMs), 1, 16);
        const uint idleWaitMs = 100;
        var stopwatch = Stopwatch.StartNew();
        double nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;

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

                    if (_uiQueue.IsEmpty)
                    {
                        if (HasAnyPendingRender())
                        {
                            double remainingMs = nextFrameAtMs - stopwatch.Elapsed.TotalMilliseconds;
                            if (remainingMs > 0.5)
                            {
                                uint waitMs = (uint)Math.Min(maxActiveWaitMs, Math.Max(1, (int)Math.Floor(remainingMs)));
                                Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, waitMs, Win32Native.QS_ALLINPUT);
                            }
                        }
                        else
                        {
                            Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, idleWaitMs, Win32Native.QS_ALLINPUT);
                            nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        }
                    }
                }
                else if (_uiQueue.IsEmpty)
                {
                    Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, idleWaitMs, Win32Native.QS_ALLINPUT);
                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }
            }
        }
        finally
        {
            win32Main.Closed -= OnMainWindowClosed;
            DrainUiQueue();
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
        if (_mainWindow != null && _mainWindow.NativeHandle != IntPtr.Zero)
            Win32Native.PostMessageW(_mainWindow.NativeHandle, Win32Native.WM_MACUI_WAKE, IntPtr.Zero, IntPtr.Zero);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        foreach (Win32Window window in _windows)
            window.Dispose();

        _windows.Clear();
        _mainWindow = null;
    }

    private void OnMainWindowClosed()
    {
        _exitRequested = true;
        Win32Native.PostQuitMessage(0);
    }

    private void DrainUiQueue()
    {
        while (_uiQueue.TryDequeue(out Action? action))
        {
            action();
        }
    }

    private bool HasAnyPendingRender()
    {
        for (int i = 0; i < _windows.Count; i++)
        {
            Win32Window w = _windows[i];
            if (!w.IsClosed && w.CanRender && (!w.RenderOnDemand || w.ShouldRenderFrame))
                return true;
        }

        return false;
    }

    private void RenderActiveWindows()
    {
        for (int i = 0; i < _windows.Count; i++)
        {
            Win32Window w = _windows[i];
            if (!w.IsClosed && w.CanRender && (!w.RenderOnDemand || w.ShouldRenderFrame))
                w.RenderNow();
        }
    }
}

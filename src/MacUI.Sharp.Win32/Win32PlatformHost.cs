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
    private readonly object _windowsLock = new();
    private readonly List<Win32Window> _windows = new();
    private readonly List<Win32Window> _pendingDisposeWindows = new();
    private readonly List<Win32Window> _renderSnapshot = new();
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

        win32Main.Closed += OnMainWindowClosed;
        win32Main.Show();

        double frameIntervalMs = 1000.0 / Math.Max(15, _targetFps);
        uint maxActiveWaitMs = (uint)MathHelper.Clamp((int)Math.Ceiling(frameIntervalMs), 1, 16);
        const uint idleWaitMs = 100;
        const double highResTimerHoldMs = 250.0;
        var stopwatch = Stopwatch.StartNew();
        double nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
        double lastActiveRenderAtMs = 0.0;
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

                if (HasAnyPendingRender())
                {
                    if (!highResTimerActive)
                        highResTimerActive = Win32Native.TryBeginHighResolutionTimer(1);

                    double nowMs = stopwatch.Elapsed.TotalMilliseconds;
                    if (nowMs >= nextFrameAtMs)
                    {
                        RenderActiveWindows();
                        lastActiveRenderAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        nextFrameAtMs += frameIntervalMs;
                        if (nextFrameAtMs <= lastActiveRenderAtMs)
                            nextFrameAtMs = lastActiveRenderAtMs + frameIntervalMs;
                    }

                    if (_uiQueue.IsEmpty)
                    {
                        if (HasAnyPendingRender())
                        {
                            double remainingMs = nextFrameAtMs - stopwatch.Elapsed.TotalMilliseconds;
                            if (remainingMs > 1.5)
                            {
                                uint waitMs = (uint)Math.Min(maxActiveWaitMs, Math.Max(1, (int)Math.Floor(remainingMs - 0.8)));
                                Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, waitMs, Win32Native.QS_ALLINPUT);
                            }
                            else if (remainingMs > 0.2)
                            {
                                Thread.Yield();
                            }
                        }
                        else
                        {
                            if (highResTimerActive && (stopwatch.Elapsed.TotalMilliseconds - lastActiveRenderAtMs) > highResTimerHoldMs)
                            {
                                Win32Native.TryEndHighResolutionTimer(1);
                                highResTimerActive = false;
                            }

                            Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, idleWaitMs, Win32Native.QS_ALLINPUT);
                            nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                        }
                    }
                }
                else if (_uiQueue.IsEmpty)
                {
                    if (highResTimerActive && (stopwatch.Elapsed.TotalMilliseconds - lastActiveRenderAtMs) > highResTimerHoldMs)
                    {
                        Win32Native.TryEndHighResolutionTimer(1);
                        highResTimerActive = false;
                    }

                    Win32Native.MsgWaitForMultipleObjects(0, IntPtr.Zero, false, idleWaitMs, Win32Native.QS_ALLINPUT);
                    nextFrameAtMs = stopwatch.Elapsed.TotalMilliseconds;
                }
            }
        }
        finally
        {
            if (highResTimerActive)
                Win32Native.TryEndHighResolutionTimer(1);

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

    private bool HasAnyPendingRender()
    {
        FillRenderSnapshot();
        try
        {
            for (int i = 0; i < _renderSnapshot.Count; i++)
            {
                Win32Window w = _renderSnapshot[i];
                if (!w.IsClosed && w.CanRender && (!w.RenderOnDemand || w.ShouldRenderFrame))
                    return true;
            }

            return false;
        }
        finally
        {
            _renderSnapshot.Clear();
        }
    }

    private void RenderActiveWindows()
    {
        FillRenderSnapshot();
        try
        {
            for (int i = 0; i < _renderSnapshot.Count; i++)
            {
                Win32Window w = _renderSnapshot[i];
                if (!w.IsClosed && w.CanRender && (!w.RenderOnDemand || w.ShouldRenderFrame))
                    w.RenderNow();
            }
        }
        finally
        {
            _renderSnapshot.Clear();
        }
    }
}

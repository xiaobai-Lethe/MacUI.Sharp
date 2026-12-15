using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Headless;

/// <summary>
/// Windowless, deterministic <see cref="IPlatformHost"/> and <see cref="IMacScreenProvider"/> backed by
/// <see cref="MacHeadlessWindow"/> instances, an in-memory UI dispatch queue, a virtual clock,
/// and offscreen Skia rendering for automated UI testing on Windows and Linux without a display server.
/// </summary>
public sealed class MacHeadlessPlatformHost : IPlatformHost, IMacScreenProvider
{
    private const double DefaultFrameDeltaSeconds = 1.0 / 60.0;
    private static readonly MacSize FallbackScreenSize = new(1920f, 1080f);

    private readonly object _windowsLock = new();
    private readonly object _screensLock = new();
    private readonly object _timeLock = new();
    private readonly List<MacHeadlessWindow> _windows = new();
    private readonly ConcurrentQueue<Action> _uiQueue = new();
    private readonly AutoResetEvent _wakeEvent = new(false);

    private IReadOnlyList<MacScreenInfo>? _customScreens;
    private float _dpiScale;
    private MacSize _defaultScreenSize;
    private int _refreshRateHz = 60;
    private double _virtualTimeSeconds;
    private int _isRunning;
    private volatile bool _quitRequested;
    private int _disposedFlag;

    /// <summary>
    /// Initializes a new <see cref="MacHeadlessPlatformHost"/> with optional display scaling,
    /// virtual primary screen size, and auto-quit behavior for <see cref="Run(IPlatformWindow)"/>.
    /// </summary>
    /// <param name="dpiScale">Default display DPI scale factor applied to created windows (must be finite and positive; defaults to <c>1.0</c>).</param>
    /// <param name="defaultScreenSize">Optional logical DIP size of the default virtual monitor (defaults to <c>1920 x 1080</c>).</param>
    /// <param name="autoQuitOnRun">
    /// When <see langword="true"/> (default), <see cref="Run(IPlatformWindow)"/> pumps initial frames and exits
    /// cleanly without blocking so headless tests never hang.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="dpiScale"/> is not finite and positive, or <paramref name="defaultScreenSize"/> does not have finite positive dimensions.
    /// </exception>
    public MacHeadlessPlatformHost(
        float dpiScale = 1f,
        MacSize? defaultScreenSize = null,
        bool autoQuitOnRun = true)
    {
        ValidateDpiScale(dpiScale, nameof(dpiScale));
        MacSize resolvedScreenSize = defaultScreenSize ?? FallbackScreenSize;
        ValidateScreenSize(resolvedScreenSize, nameof(defaultScreenSize));

        _dpiScale = dpiScale;
        _defaultScreenSize = resolvedScreenSize;
        AutoQuitOnRun = autoQuitOnRun;
        Clipboard = new InMemoryClipboard();

        MacHeadlessExtensions.EnsureSkiaRegistered();
    }

    /// <inheritdoc />
    public string PlatformName => "Headless (Skia Offscreen)";

    /// <summary>
    /// Gets or sets the default display DPI scale factor assigned to new headless windows and the default virtual screen.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the assigned value is not finite and positive.</exception>
    public float DpiScale
    {
        get => _dpiScale;
        set
        {
            ValidateDpiScale(value, nameof(value));
            _dpiScale = value;
        }
    }

    /// <summary>
    /// Gets or sets the logical DIP dimensions of the default virtual display monitor.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the assigned size does not have finite positive width and height.</exception>
    public MacSize DefaultScreenSize
    {
        get => _defaultScreenSize;
        set
        {
            ValidateScreenSize(value, nameof(value));
            _defaultScreenSize = value;
        }
    }

    /// <summary>
    /// Gets or sets the simulated display refresh rate in Hz reported by virtual screens (defaults to <c>60</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the assigned refresh rate is less than or equal to zero.</exception>
    public int RefreshRateHz
    {
        get => _refreshRateHz;
        set
        {
            if (value <= 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "Refresh rate must be positive.");
            _refreshRateHz = value;
        }
    }

    /// <summary>
    /// Gets the total virtual elapsed time in seconds accumulated via <see cref="AdvanceTime(double)"/>
    /// and <see cref="PumpFrames(int, double)"/>.
    /// </summary>
    public double VirtualTimeSeconds
    {
        get
        {
            lock (_timeLock)
                return _virtualTimeSeconds;
        }
    }

    /// <summary>
    /// Gets a thread-safe snapshot of all currently open <see cref="MacHeadlessWindow"/> instances
    /// created and tracked by this host.
    /// </summary>
    public IReadOnlyList<MacHeadlessWindow> Windows
    {
        get
        {
            lock (_windowsLock)
                return _windows.ToArray();
        }
    }

    /// <summary>
    /// Gets the primary <see cref="MacHeadlessWindow"/> most recently passed to <see cref="Run(IPlatformWindow)"/>
    /// or created by this host, if any.
    /// </summary>
    public MacHeadlessWindow? MainWindow { get; private set; }

    /// <summary>
    /// Gets the shared <see cref="InMemoryClipboard"/> used by all headless windows created by this host.
    /// </summary>
    public InMemoryClipboard Clipboard { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Run(IPlatformWindow)"/> is currently executing.
    /// </summary>
    public bool IsRunning => Volatile.Read(ref _isRunning) != 0;

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="Run(IPlatformWindow)"/> exits automatically
    /// after pumping <see cref="AutoRunFrameCount"/> initial frame(s) instead of waiting for <see cref="Quit"/>
    /// (defaults to <see langword="true"/>).
    /// </summary>
    public bool AutoQuitOnRun { get; set; }

    /// <summary>
    /// Gets or sets the number of initial frames pumped during <see cref="Run(IPlatformWindow)"/> when
    /// <see cref="AutoQuitOnRun"/> is <see langword="true"/> (defaults to <c>1</c>).
    /// </summary>
    public int AutoRunFrameCount { get; set; } = 1;

    /// <summary>
    /// Gets or sets whether frames pumped automatically inside <see cref="Run(IPlatformWindow)"/> use the
    /// offscreen Skia rendering API to populate <see cref="MacHeadlessWindow.LastRenderedPngBytes"/>
    /// (defaults to <see langword="false"/> for fast test execution).
    /// </summary>
    public bool RenderWithSkiaOnRun { get; set; }

    /// <summary>
    /// Gets the number of UI actions currently waiting in the dispatch queue.
    /// </summary>
    public int PendingUiActionCount => _uiQueue.Count;

    /// <summary>
    /// Creates and tracks a new <see cref="MacHeadlessWindow"/> configured with <paramref name="windowOptions"/>
    /// and <paramref name="platformOptions"/>.
    /// </summary>
    /// <param name="windowOptions">Optional window options; defaults to <see cref="MacWindowOptions"/> defaults when <see langword="null"/>.</param>
    /// <param name="platformOptions">Optional platform rendering policy options.</param>
    /// <returns>The newly created and tracked <see cref="MacHeadlessWindow"/>.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when this host has been disposed.</exception>
    public MacHeadlessWindow CreateWindow(
        MacWindowOptions? windowOptions = null,
        MacPlatformOptions? platformOptions = null)
    {
        ThrowIfDisposed();

        var window = new MacHeadlessWindow(
            windowOptions,
            platformOptions,
            _dpiScale,
            Clipboard,
            ownerHost: this);

        void OnWindowClosed()
        {
            window.Closed -= OnWindowClosed;
            RemoveTrackedWindow(window);
            SignalWakeEvent();
        }

        window.Closed += OnWindowClosed;

        lock (_windowsLock)
        {
            _windows.Add(window);
            if (MainWindow == null)
                MainWindow = window;
        }

        return window;
    }

    /// <inheritdoc />
    IPlatformWindow IPlatformHost.CreateWindow(
        MacWindowOptions windowOptions,
        MacPlatformOptions? platformOptions)
    {
        if (windowOptions == null)
            throw new ArgumentNullException(nameof(windowOptions));

        return CreateWindow(windowOptions, platformOptions);
    }

    /// <summary>
    /// Advances <see cref="VirtualTimeSeconds"/> by <paramref name="deltaSeconds"/>, drains queued UI actions,
    /// and steps animations on all open tracked windows' attached <see cref="MacWindowRoot"/> instances without
    /// forcing an extra render frame.
    /// </summary>
    /// <param name="deltaSeconds">Non-negative finite elapsed virtual time in seconds.</param>
    /// <exception cref="ObjectDisposedException">Thrown when this host has been disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="deltaSeconds"/> is negative, <see cref="double.NaN"/>, or infinite.</exception>
    public void AdvanceTime(double deltaSeconds)
    {
        ThrowIfDisposed();
        ValidateNonNegativeFinite(deltaSeconds, nameof(deltaSeconds));

        if (deltaSeconds > 0.0)
        {
            lock (_timeLock)
                _virtualTimeSeconds += deltaSeconds;
        }

        DrainUiQueue();

        if (deltaSeconds > 0.0)
        {
            MacHeadlessWindow[] snapshot = GetOpenWindowsSnapshot();
            for (int i = 0; i < snapshot.Length; i++)
            {
                MacHeadlessWindow window = snapshot[i];
                if (!window.IsClosed && window.Root != null)
                {
                    window.Root.StepAnimations(deltaSeconds);
                }
            }

            DrainUiQueue();
        }
    }

    /// <summary>
    /// Pumps <paramref name="count"/> deterministic headless frames across all open tracked windows,
    /// advancing <see cref="VirtualTimeSeconds"/> by <paramref name="deltaSecondsPerFrame"/> on each frame
    /// and draining queued UI thread actions before and after each frame.
    /// </summary>
    /// <param name="count">Number of frames to pump (must be non-negative; defaults to <c>1</c>).</param>
    /// <param name="deltaSecondsPerFrame">Virtual elapsed time in seconds per frame (defaults to <c>1.0 / 60.0</c>).</param>
    /// <exception cref="ObjectDisposedException">Thrown when this host has been disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="count"/> is negative or <paramref name="deltaSecondsPerFrame"/> is not finite and non-negative.</exception>
    public void PumpFrames(int count = 1, double deltaSecondsPerFrame = DefaultFrameDeltaSeconds) =>
        PumpFrames(count, deltaSecondsPerFrame, renderWithSkia: false);

    /// <summary>
    /// Pumps <paramref name="count"/> deterministic headless frames across all open tracked windows,
    /// optionally rasterizing each frame via the offscreen Skia rendering API.
    /// </summary>
    /// <param name="count">Number of frames to pump (must be non-negative).</param>
    /// <param name="deltaSecondsPerFrame">Virtual elapsed time in seconds per frame.</param>
    /// <param name="renderWithSkia">
    /// <see langword="true"/> to rasterize each frame with Skia and capture PNG bytes into
    /// <see cref="MacHeadlessWindow.LastRenderedPngBytes"/>; <see langword="false"/> to use <see cref="RecordingCanvas"/>.
    /// </param>
    /// <exception cref="ObjectDisposedException">Thrown when this host has been disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="count"/> is negative or <paramref name="deltaSecondsPerFrame"/> is not finite and non-negative.</exception>
    public void PumpFrames(int count, double deltaSecondsPerFrame, bool renderWithSkia)
    {
        ThrowIfDisposed();

        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), count, "Frame count cannot be negative.");
        ValidateNonNegativeFinite(deltaSecondsPerFrame, nameof(deltaSecondsPerFrame));

        if (count == 0)
        {
            DrainUiQueue();
            return;
        }

        for (int frame = 0; frame < count; frame++)
        {
            DrainUiQueue();

            if (deltaSecondsPerFrame > 0.0)
            {
                lock (_timeLock)
                    _virtualTimeSeconds += deltaSecondsPerFrame;
            }

            MacHeadlessWindow[] snapshot = GetOpenWindowsSnapshot();
            for (int i = 0; i < snapshot.Length; i++)
            {
                MacHeadlessWindow window = snapshot[i];
                if (!window.IsClosed)
                {
                    window.PumpFrame(deltaSecondsPerFrame, renderWithSkia);
                }
            }

            DrainUiQueue();
        }
    }

    /// <summary>
    /// Executes all actions currently queued via <see cref="PostToUiThread(Action)"/> on the calling thread.
    /// </summary>
    /// <returns>The total number of queued actions executed.</returns>
    public int DrainUiQueue()
    {
        int executed = 0;
        while (_uiQueue.TryDequeue(out Action? action))
        {
            executed++;
            action();
        }

        return executed;
    }

    /// <summary>
    /// Starts the headless message loop for <paramref name="mainWindow"/>.
    /// When <see cref="AutoQuitOnRun"/> is <see langword="true"/> (default), shows the window, drains pending
    /// UI actions, pumps <see cref="AutoRunFrameCount"/> frame(s), and exits cleanly without hanging.
    /// When <see cref="AutoQuitOnRun"/> is <see langword="false"/>, pumps events until <see cref="Quit"/>,
    /// <see cref="RequestExit"/>, or <paramref name="mainWindow"/> closes.
    /// </summary>
    /// <param name="mainWindow">The primary platform window to run.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="mainWindow"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this host has been disposed.</exception>
    public void Run(IPlatformWindow mainWindow)
    {
        if (mainWindow == null)
            throw new ArgumentNullException(nameof(mainWindow));
        ThrowIfDisposed();

        MacHeadlessWindow? headlessMain = mainWindow as MacHeadlessWindow;
        if (headlessMain != null)
        {
            lock (_windowsLock)
            {
                if (!headlessMain.IsClosed && !_windows.Contains(headlessMain))
                    _windows.Add(headlessMain);
                MainWindow = headlessMain;
            }
        }

        bool mainClosed = headlessMain?.IsClosed ?? false;
        void OnMainWindowClosed()
        {
            mainClosed = true;
            SignalWakeEvent();
        }

        Interlocked.Exchange(ref _isRunning, 1);
        using IDisposable uiSyncContext = MacDispatcher.InstallSynchronizationContext(this);
        MacScreen.RegisterProvider(this);
        mainWindow.Closed += OnMainWindowClosed;

        try
        {
            if (!mainClosed)
                mainWindow.Show();

            DrainUiQueue();

            if (AutoQuitOnRun)
            {
                int framesToPump = Math.Max(0, AutoRunFrameCount);
                if (framesToPump > 0 && !_quitRequested && !mainClosed && !(headlessMain?.IsClosed ?? false))
                {
                    double stepSeconds = 1.0 / Math.Max(1, _refreshRateHz);
                    for (int i = 0; i < framesToPump && !_quitRequested && !mainClosed; i++)
                    {
                        double dt = i == 0 ? 0.0 : stepSeconds;
                        PumpFrames(1, dt, RenderWithSkiaOnRun);
                    }
                }

                DrainUiQueue();
                return;
            }

            double idleStepSeconds = 1.0 / Math.Max(1, _refreshRateHz);
            bool renderedInitialFrame = false;

            while (!_quitRequested &&
                   Volatile.Read(ref _disposedFlag) == 0 &&
                   !mainClosed &&
                   !(headlessMain?.IsClosed ?? false))
            {
                int drained = DrainUiQueue();

                bool renderedAny = false;
                MacHeadlessWindow[] snapshot = GetOpenWindowsSnapshot();
                double frameDelta = renderedInitialFrame ? idleStepSeconds : 0.0;

                for (int i = 0; i < snapshot.Length; i++)
                {
                    MacHeadlessWindow window = snapshot[i];
                    if (!window.IsClosed && window.HasPendingRender)
                    {
                        if (frameDelta > 0.0 && !renderedAny)
                        {
                            lock (_timeLock)
                                _virtualTimeSeconds += frameDelta;
                        }

                        window.PumpFrame(frameDelta, RenderWithSkiaOnRun);
                        renderedAny = true;
                    }
                }

                if (renderedAny)
                    renderedInitialFrame = true;

                if (_quitRequested || mainClosed || (headlessMain?.IsClosed ?? false))
                    break;

                if (drained == 0 && _uiQueue.IsEmpty)
                {
                    WaitForWakeSignal(renderedAny ? 1 : 15);
                }
            }
        }
        finally
        {
            mainWindow.Closed -= OnMainWindowClosed;
            DrainUiQueue();
            _quitRequested = false;
            Interlocked.Exchange(ref _isRunning, 0);
        }
    }

    /// <summary>
    /// Signals the headless host event loop to exit cleanly.
    /// </summary>
    public void Quit()
    {
        _quitRequested = true;
        SignalWakeEvent();
    }

    /// <inheritdoc />
    public void RequestExit() => Quit();

    /// <inheritdoc />
    public void PostToUiThread(Action action)
    {
        if (action == null)
            return;
        ThrowIfDisposed();

        _uiQueue.Enqueue(action);
        SignalWakeEvent();
    }

    /// <summary>
    /// Configures custom virtual monitor descriptors returned by <see cref="IMacScreenProvider"/> queries,
    /// or passes <see langword="null"/>/empty to restore the default single-monitor layout derived from
    /// <see cref="DefaultScreenSize"/> and <see cref="DpiScale"/>.
    /// </summary>
    /// <param name="screens">Virtual monitor descriptors, or <see langword="null"/> to reset to default.</param>
    public void SetScreens(IReadOnlyList<MacScreenInfo>? screens)
    {
        lock (_screensLock)
        {
            if (screens == null || screens.Count == 0)
            {
                _customScreens = null;
                return;
            }

            var copy = new List<MacScreenInfo>(screens.Count);
            for (int i = 0; i < screens.Count; i++)
            {
                if (screens[i] != null)
                    copy.Add(screens[i]);
            }

            _customScreens = copy.Count > 0 ? copy.ToArray() : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<MacScreenInfo> GetAllScreens()
    {
        lock (_screensLock)
        {
            if (_customScreens != null && _customScreens.Count > 0)
                return _customScreens;
        }

        return new[] { CreateDefaultPrimaryScreen() };
    }

    /// <inheritdoc />
    public MacScreenInfo? GetScreenFromWindow(IntPtr nativeHandle)
    {
        if (nativeHandle != IntPtr.Zero)
        {
            MacHeadlessWindow? matched = null;
            lock (_windowsLock)
            {
                for (int i = 0; i < _windows.Count; i++)
                {
                    if (_windows[i].NativeHandle == nativeHandle)
                    {
                        matched = _windows[i];
                        break;
                    }
                }
            }

            if (matched != null)
            {
                float scale = matched.DpiScale;
                var centerPx = new MacPoint(
                    (matched.Position.X + matched.Width * 0.5f) * scale,
                    (matched.Position.Y + matched.Height * 0.5f) * scale);
                return GetScreenFromPoint(centerPx);
            }
        }

        return GetPrimaryScreen();
    }

    /// <inheritdoc />
    public MacScreenInfo? GetScreenFromPoint(MacPoint screenPoint)
    {
        IReadOnlyList<MacScreenInfo> screens = GetAllScreens();
        for (int i = 0; i < screens.Count; i++)
        {
            if (screens[i].Bounds.Contains(screenPoint))
                return screens[i];
        }

        return GetPrimaryScreen(screens);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        _quitRequested = true;
        SignalWakeEvent();

        MacHeadlessWindow[] toDispose;
        lock (_windowsLock)
        {
            toDispose = _windows.ToArray();
            _windows.Clear();
        }

        for (int i = 0; i < toDispose.Length; i++)
        {
            try
            {
                toDispose[i].Dispose();
            }
            catch
            {
                // Best-effort cleanup during headless host teardown.
            }
        }

        while (_uiQueue.TryDequeue(out _))
        {
        }

        try
        {
            _wakeEvent.Dispose();
        }
        catch
        {
            // Ignore duplicate or concurrent handle disposal.
        }
    }

    private MacScreenInfo CreateDefaultPrimaryScreen()
    {
        float scale = _dpiScale;
        float pixelWidth = Math.Max(1f, _defaultScreenSize.Width * scale);
        float pixelHeight = Math.Max(1f, _defaultScreenSize.Height * scale);
        float taskbarHeight = Math.Min(40f * scale, pixelHeight * 0.1f);
        float workHeight = Math.Max(1f, pixelHeight - taskbarHeight);

        return new MacScreenInfo(
            deviceName: "Headless-Primary",
            bounds: new MacRect(0f, 0f, pixelWidth, pixelHeight),
            workingArea: new MacRect(0f, 0f, pixelWidth, workHeight),
            dpiScale: scale,
            refreshRateHz: _refreshRateHz,
            isPrimary: true);
    }

    private MacScreenInfo GetPrimaryScreen(IReadOnlyList<MacScreenInfo>? screens = null)
    {
        IReadOnlyList<MacScreenInfo> list = screens ?? GetAllScreens();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].IsPrimary)
                return list[i];
        }

        return list[0];
    }

    private MacHeadlessWindow[] GetOpenWindowsSnapshot()
    {
        lock (_windowsLock)
            return _windows.ToArray();
    }

    private void RemoveTrackedWindow(MacHeadlessWindow window)
    {
        lock (_windowsLock)
            _windows.Remove(window);
    }

    private void SignalWakeEvent()
    {
        try
        {
            _wakeEvent.Set();
        }
        catch (ObjectDisposedException)
        {
            // Host already disposed.
        }
    }

    private void WaitForWakeSignal(int timeoutMs)
    {
        try
        {
            _wakeEvent.WaitOne(timeoutMs);
        }
        catch (ObjectDisposedException)
        {
            // Host already disposed.
        }
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposedFlag) != 0)
            throw new ObjectDisposedException(nameof(MacHeadlessPlatformHost));
    }

    private static void ValidateDpiScale(float dpiScale, string paramName)
    {
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                dpiScale,
                "DPI scale must be a finite positive number.");
        }
    }

    private static void ValidateScreenSize(MacSize size, string paramName)
    {
        if (float.IsNaN(size.Width) || float.IsInfinity(size.Width) || size.Width <= 0f ||
            float.IsNaN(size.Height) || float.IsInfinity(size.Height) || size.Height <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                size,
                "Default screen size must have finite positive width and height.");
        }
    }

    private static void ValidateNonNegativeFinite(double value, string paramName)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                value,
                "Time delta must be a finite non-negative number.");
        }
    }
}

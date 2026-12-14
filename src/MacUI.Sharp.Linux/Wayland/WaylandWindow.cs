using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Offscreen Linux Wayland desktop window implementing <see cref="IPlatformWindow"/> with
/// per-pixel ARGB8888 transparency, CPU <see cref="SkiaSurfaceHost"/> software rendering,
/// cancellable closing, file-drop URI decoding, system dark-mode notifications, and AT-SPI2 accessibility bridging.
/// Note: native Wayland interactive surface presentation (<c>wl_surface</c> / <c>xdg_wm_base</c> / <c>wl_seat</c>)
/// is not yet bound, so this window honestly reports <see cref="RenderBackendType.Software"/>.
/// </summary>
public sealed class WaylandWindow : IPlatformWindow, IPerformanceWindowCapability
{
    private readonly MacWindowOptions _windowOptions;
    private readonly MacPlatformOptions _platformOptions;
    private readonly bool _ownsDisplay;
    private readonly InMemoryClipboard _clipboard = new();
    private readonly LinuxAccessibilityBridge _accessibilityBridge;
    private readonly LinuxSystemThemeProvider _systemThemeProvider;
    private readonly SkiaSurfaceHost _surfaceHost;

    private IntPtr _display;
    private int _pixelWidth;
    private int _pixelHeight;
    private float _dpiScale;
    private MacWindowState _windowState = MacWindowState.Normal;
    private bool _isActive = true;
    private string _title;
    private bool _isShown;
    private bool _isClosed;
    private bool _disposed;
    private bool _needsRender = true;
    private MacCursorType _currentCursor = MacCursorType.Arrow;
    private MacRect _imeCaretRectDip;
    private MacWindowMinimizeEffect _minimizeEffect;
    private int _minimizeEffectDurationMs;
    private MacWindowMaximizeEffect _maximizeEffect;
    private int _maximizeEffectDurationMs;
    private MacWindowBackdropType _activeBackdrop;
    private MacTaskbarProgressState _taskbarProgressState = MacTaskbarProgressState.None;
    private double _taskbarProgressValue;
    private MacImageSource? _windowIcon;
    private long _renderedFrameCount;
    private MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private MacFrameRateLimitMode _frameRateMode = MacFrameRateLimitMode.AutoVSync;
    private int _configuredTargetFps;
    private double _scheduledWakeDeadlineMs = double.NaN;

    /// <summary>
    /// Initializes a new <see cref="WaylandWindow"/>. When running inside a live Linux Wayland session,
    /// connects to the default compositor via <see cref="WaylandNative.wl_display_connect"/>;
    /// otherwise operates cleanly with an offline <see cref="SkiaSurfaceHost"/> for headless inspection and testing.
    /// </summary>
    public WaylandWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        : this(TryConnectDisplayIfAvailable(), ownsDisplay: true, windowOptions, platformOptions ?? new MacPlatformOptions())
    {
    }

    internal WaylandWindow(
        IntPtr display,
        bool ownsDisplay,
        MacWindowOptions windowOptions,
        MacPlatformOptions platformOptions)
    {
        _windowOptions = windowOptions ?? throw new ArgumentNullException(nameof(windowOptions));
        _platformOptions = platformOptions ?? new MacPlatformOptions();
        _display = display;
        _ownsDisplay = ownsDisplay;
        _title = _windowOptions.Title ?? "MacUI.Sharp";

        MacWindowTransitionOptions transitions = _windowOptions.TransitionOptions ?? new MacWindowTransitionOptions();
        _minimizeEffect = transitions.MinimizeEffect;
        _minimizeEffectDurationMs = MathHelper.Clamp(transitions.DurationMs > 0 ? transitions.DurationMs : 360, 60, 3000);
        _maximizeEffect = transitions.MaximizeEffect;
        _maximizeEffectDurationMs = MathHelper.Clamp(transitions.MaximizeDurationMs > 0 ? transitions.MaximizeDurationMs : 280, 60, 3000);

        _dpiScale = _platformOptions.EnablePerMonitorDpi ? WaylandNative.QueryWaylandDpiScale() : 1f;
        _pixelWidth = Math.Max(1, (int)Math.Round(_windowOptions.Width * _dpiScale));
        _pixelHeight = Math.Max(1, (int)Math.Round(_windowOptions.Height * _dpiScale));
        _performanceMode = _platformOptions.PerformanceMode;
        _frameRateMode = _platformOptions.FrameRateMode;
        _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(_platformOptions.TargetFps);

        _surfaceHost = SkiaSurfaceHost.CreateSoftware(_pixelWidth, _pixelHeight);
        _surfaceHost.ApplyPerformanceMode(_performanceMode);
        _accessibilityBridge = new LinuxAccessibilityBridge(_display);
        _systemThemeProvider = new LinuxSystemThemeProvider();

        BackendDiagnostics = SelectWaylandBackend(_display, _platformOptions, out RenderBackendType selectedBackend, out string description);
        ActiveBackend = selectedBackend;
        RendererDescription = description;

        if (_windowOptions.Icon != null)
            SetWindowIcon(_windowOptions.Icon);

        if (_windowOptions.Backdrop != MacWindowBackdropType.None)
            SetBackdrop(_windowOptions.Backdrop);

        if (PlatformInfo.IsLinux && _display != IntPtr.Zero)
        {
            try
            {
                WaylandNative.wl_display_roundtrip(_display);
            }
            catch
            {
                // Keep surface host usable even if compositor roundtrip fails.
            }

            _systemThemeProvider.StartWatching(DispatchSystemThemeChanged);
        }
    }

    /// <summary>
    /// Computes the ordered backend evaluation sequence for native Wayland windows.
    /// </summary>
    public static IReadOnlyList<RenderBackendType> GetDefaultBackendOrder(MacPlatformOptions? options)
    {
        options ??= new MacPlatformOptions();
        var ordered = new List<RenderBackendType>();

        void AddUnique(RenderBackendType backend)
        {
            if (!ordered.Contains(backend))
                ordered.Add(backend);
        }

        void AddWaylandDefaults()
        {
            AddUnique(RenderBackendType.WaylandEgl);
            if (options.EnableVulkan)
                AddUnique(RenderBackendType.Vulkan);
            AddUnique(RenderBackendType.WaylandShm);
        }

        if (options.PreferredBackends == null || options.PreferredBackends.Count == 0)
        {
            AddWaylandDefaults();
            return ordered;
        }

        foreach (RenderBackendType requested in options.PreferredBackends)
        {
            if (requested == RenderBackendType.Auto)
                AddWaylandDefaults();
            else
                AddUnique(requested);
        }

        if (options.EnableVulkan && !ordered.Contains(RenderBackendType.Vulkan))
        {
            int shmIndex = ordered.IndexOf(RenderBackendType.WaylandShm);
            if (shmIndex >= 0)
                ordered.Insert(shmIndex, RenderBackendType.Vulkan);
            else
                ordered.Add(RenderBackendType.Vulkan);
        }

        AddUnique(RenderBackendType.WaylandShm);
        return ordered;
    }

    /// <inheritdoc />
    public IntPtr NativeHandle => _display;

    /// <summary>
    /// Gets a value indicating whether this window holds an active <c>wl_display</c> compositor connection.
    /// </summary>
    public bool IsConnected => PlatformInfo.IsLinux && _display != IntPtr.Zero && !_disposed;

    /// <inheritdoc />
    public MacSize ClientSize => new(_pixelWidth / _dpiScale, _pixelHeight / _dpiScale);

    /// <inheritdoc />
    public float DpiScale => _dpiScale;

    /// <inheritdoc />
    public MacWindowState WindowState => _windowState;

    /// <inheritdoc />
    public bool IsActive => _isActive;

    /// <inheritdoc />
    public bool SupportsPerPixelTransparency => true;

    /// <inheritdoc />
    public string Title
    {
        get => _title;
        set => _title = value ?? string.Empty;
    }

    /// <inheritdoc />
    public RenderBackendType ActiveBackend { get; }

    /// <inheritdoc />
    public string RendererDescription { get; }

    /// <inheritdoc />
    public BackendSelectionResult BackendDiagnostics { get; }

    /// <inheritdoc />
    public IMacClipboard Clipboard => _clipboard;

    /// <inheritdoc />
    public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }

    /// <inheritdoc />
    public Func<bool>? HasPendingRenderCallback { get; set; }

    /// <inheritdoc />
    public bool SupportsPreservedBackBuffer => !_disposed && _surfaceHost.SupportsPreservedBackBuffer;

    /// <inheritdoc />
    public bool IsRetainedGpuLayerActive => !_disposed && _surfaceHost.IsRetainedGpuLayerActive;

    /// <inheritdoc />
    public long GpuResourceCacheBytes => _disposed ? 0L : _surfaceHost.GpuResourceCacheBytes;

    /// <inheritdoc />
    public Func<double?>? NextWakeDelayProvider { get; set; }

    /// <inheritdoc />
    public MacWindowMinimizeEffect MinimizeEffect
    {
        get => _minimizeEffect;
        set => _minimizeEffect = value;
    }

    /// <inheritdoc />
    public int MinimizeEffectDurationMs
    {
        get => _minimizeEffectDurationMs;
        set => _minimizeEffectDurationMs = MathHelper.Clamp(value, 60, 3000);
    }

    /// <inheritdoc />
    public MacWindowMaximizeEffect MaximizeEffect
    {
        get => _maximizeEffect;
        set => _maximizeEffect = value;
    }

    /// <inheritdoc />
    public int MaximizeEffectDurationMs
    {
        get => _maximizeEffectDurationMs;
        set => _maximizeEffectDurationMs = MathHelper.Clamp(value, 60, 3000);
    }

    /// <inheritdoc />
    public IMacNativeChildHost? NativeChildHost => null;

    /// <inheritdoc />
    public IMacAccessibilityProvider? AccessibilityProvider
    {
        get => _accessibilityBridge.Provider;
        set => _accessibilityBridge.Provider = value;
    }

    /// <summary>Gets the AT-SPI2 accessibility bridge bound to this Wayland window.</summary>
    public LinuxAccessibilityBridge AccessibilityBridge => _accessibilityBridge;

    /// <summary>Gets the active backdrop material configured on this window.</summary>
    public MacWindowBackdropType ActiveBackdrop => _activeBackdrop;

    /// <summary>Gets the current taskbar progress state.</summary>
    public MacTaskbarProgressState TaskbarProgressState => _taskbarProgressState;

    /// <summary>Gets the current normalized taskbar progress value (<c>0.0..1.0</c>).</summary>
    public double TaskbarProgressValue => _taskbarProgressValue;

    /// <summary>Gets the currently assigned window icon, if any.</summary>
    public MacImageSource? CurrentIcon => _windowIcon;

    /// <summary>Gets the active cursor shape requested for this window.</summary>
    public MacCursorType CurrentCursor => _currentCursor;

    /// <summary>Gets the total number of frames rendered into the backing <see cref="SkiaSurfaceHost"/>.</summary>
    public long RenderedFrameCount => _renderedFrameCount;

    internal bool IsClosed => _isClosed || _disposed;
    internal bool NeedsRender => _needsRender;
    internal bool RenderOnDemand => _platformOptions.RenderOnDemand;
    internal bool CanRender => !_disposed && !_isClosed && _isShown && _pixelWidth > 0 && _pixelHeight > 0;
    internal bool ShouldRenderFrame => GetNextWakeDelaySeconds() is double delay && delay <= 0.0005;
    internal MacRect ImeCaretRectDip => _imeCaretRectDip;
    internal IntPtr WaylandDisplayHandle => _display;

    internal double? GetNextWakeDelaySeconds()
    {
        if (!CanRender || _windowState == MacWindowState.Minimized)
            return null;

        if (_needsRender || !RenderOnDemand)
            return 0.0;

        Func<double?>? wakeProvider = NextWakeDelayProvider;
        if (wakeProvider != null)
        {
            double? delay = wakeProvider();
            if (delay.HasValue)
            {
                double seconds = delay.Value;
                if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0.0005)
                    return 0.0;

                return seconds;
            }
        }

        return HasPendingRenderCallback?.Invoke() == true ? 0.0 : (double?)null;
    }

    internal void ClearScheduledWakeDeadline()
    {
        _scheduledWakeDeadlineMs = double.NaN;
    }

    internal double UpdateScheduledWakeDeadline(double nowMs, double delaySeconds)
    {
        double candidateMs = nowMs + (delaySeconds * 1000.0);
        if (double.IsNaN(_scheduledWakeDeadlineMs) || candidateMs < _scheduledWakeDeadlineMs)
            _scheduledWakeDeadlineMs = candidateMs;

        double remainingMs = _scheduledWakeDeadlineMs - nowMs;
        return remainingMs <= 0.0 ? 0.0 : remainingMs / 1000.0;
    }

    internal bool IsScheduledWakeDue(double nowMs)
    {
        return !double.IsNaN(_scheduledWakeDeadlineMs) && nowMs >= _scheduledWakeDeadlineMs;
    }

    /// <inheritdoc />
    public event Action<IMacCanvas, MacSize, float>? RenderFrame;
    /// <inheritdoc />
    public event Action<MacSize>? Resized;
    /// <inheritdoc />
    public event Action<float>? DpiChanged;
    /// <inheritdoc />
    public event Action<MacPointerEventArgs>? PointerMoved;
    /// <inheritdoc />
    public event Action<MacPointerEventArgs>? PointerPressed;
    /// <inheritdoc />
    public event Action<MacPointerEventArgs>? PointerReleased;
    /// <inheritdoc />
    public event Action? PointerExited;
    /// <inheritdoc />
    public event Action<MacScrollEventArgs>? ScrollWheel;
    /// <inheritdoc />
    public event Action<MacKeyEventArgs>? KeyDown;
    /// <inheritdoc />
    public event Action<MacKeyEventArgs>? KeyUp;
    /// <inheritdoc />
    public event Action<MacTextInputEventArgs>? TextInput;
    /// <inheritdoc />
    public event Action<MacImeCompositionEventArgs>? ImeComposition;
    /// <inheritdoc />
    public event Action<bool>? ActivationChanged;
    /// <inheritdoc />
    public event Action<MacWindowClosingEventArgs>? Closing;
    /// <inheritdoc />
    public event Action<MacFileDropEventArgs>? FilesDropped;
    /// <inheritdoc />
    public event Action<MacThemeMode>? SystemThemeChanged;
    /// <inheritdoc />
    public event Action? Closed;

    /// <inheritdoc />
    public void Show()
    {
        if (_disposed || _isClosed)
            return;

        _isShown = true;
        FlushWaylandDisplay();
        Invalidate();
    }

    /// <inheritdoc />
    public void Close()
    {
        RequestClose(MacWindowCloseReason.Programmatic);
    }

    /// <summary>
    /// Requests closing the window with the given <paramref name="reason"/>, honoring
    /// <see cref="MacWindowClosingEventArgs.Cancel"/> if any <see cref="Closing"/> subscriber cancels.
    /// </summary>
    public bool RequestClose(MacWindowCloseReason reason)
    {
        if (_disposed || _isClosed)
            return false;

        var closingArgs = new MacWindowClosingEventArgs(reason);
        Closing?.Invoke(closingArgs);
        if (closingArgs.Cancel)
            return false;

        _isClosed = true;
        FlushWaylandDisplay();
        Closed?.Invoke();
        return true;
    }

    /// <inheritdoc />
    public void Minimize()
    {
        if (_disposed || _isClosed)
            return;

        _windowState = MacWindowState.Minimized;
        ClearScheduledWakeDeadline();
        PurgeIdleResources();
        FlushWaylandDisplay();
    }

    /// <inheritdoc />
    public void ToggleMaximize()
    {
        if (_disposed || _isClosed || !_windowOptions.Resizable)
            return;

        _windowState = _windowState == MacWindowState.Maximized
            ? MacWindowState.Normal
            : MacWindowState.Maximized;
        FlushWaylandDisplay();
        Invalidate();
    }

    /// <inheritdoc />
    public void BeginWindowDrag()
    {
        FlushWaylandDisplay();
    }

    /// <inheritdoc />
    public void SetCursor(MacCursorType cursor)
    {
        if (_disposed)
            return;

        _currentCursor = cursor;
    }

    /// <inheritdoc />
    public void Invalidate()
    {
        _needsRender = true;
    }

    /// <inheritdoc />
    public void PlayMinimizeEffectPreview()
    {
        if (_disposed || _isClosed)
            return;

        Invalidate();
    }

    /// <inheritdoc />
    public void PlayMaximizeEffectPreview()
    {
        if (_disposed || _isClosed)
            return;

        Invalidate();
    }

    /// <inheritdoc />
    public void SetImeCaretRect(MacRect dipRect)
    {
        _imeCaretRectDip = dipRect;
    }

    /// <inheritdoc />
    public void SetWindowIcon(MacImageSource? icon)
    {
        if (_disposed)
            return;

        _windowIcon = icon;
    }

    /// <inheritdoc />
    public void SetBackdrop(MacWindowBackdropType backdrop)
    {
        if (_disposed)
            return;

        _activeBackdrop = backdrop;
        Invalidate();
    }

    /// <inheritdoc />
    public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0)
    {
        if (_disposed)
            return;

        _taskbarProgressState = state;
        _taskbarProgressValue = (double.IsNaN(progress) || double.IsInfinity(progress))
            ? 0.0
            : MathHelper.Clamp(progress, 0.0, 1.0);
    }

    /// <inheritdoc />
    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        _performanceMode = mode;
        if (!_disposed)
            _surfaceHost.ApplyPerformanceMode(mode);
    }

    /// <inheritdoc />
    public void ApplyFrameRatePolicy(MacFrameRateLimitMode mode, int targetFps)
    {
        _frameRateMode = mode;
        _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        _ = MacPerformancePolicy.ShouldEnableVSync(_performanceMode, _frameRateMode, _configuredTargetFps, 60);
    }

    /// <inheritdoc />
    public void PurgeIdleResources()
    {
        if (!_disposed)
            _surfaceHost.PurgeIdleResources();
    }

    /// <summary>
    /// Renders a single frame into the Wayland ARGB8888 <see cref="SkiaSurfaceHost"/> and flushes the compositor queue.
    /// </summary>
    public void RenderNow()
    {
        if (_disposed || _isClosed || !_isShown || _pixelWidth <= 0 || _pixelHeight <= 0)
            return;

        _needsRender = false;
        _scheduledWakeDeadlineMs = double.NaN;
        if (_surfaceHost.PixelWidth != _pixelWidth || _surfaceHost.PixelHeight != _pixelHeight)
            _surfaceHost.Resize(_pixelWidth, _pixelHeight, 0);

        SkiaMacCanvas canvas = _surfaceHost.BorrowCanvas();
        canvas.Save();
        if (_dpiScale > 0f && Math.Abs(_dpiScale - 1f) > 0.001f)
            canvas.Scale(_dpiScale, _dpiScale);

        try
        {
            RenderFrame?.Invoke(canvas, ClientSize, _dpiScale);
        }
        finally
        {
            canvas.Restore();
        }

        _surfaceHost.Flush();
        _renderedFrameCount++;
        FlushWaylandDisplay();
    }

    /// <summary>
    /// Copies the latest rendered Wayland SHM frame pixels in tightly-packed premultiplied BGRA8888 format.
    /// </summary>
    public byte[] CopyLastFrameBgra()
    {
        if (_disposed)
            return Array.Empty<byte>();

        return _surfaceHost.CopyPixelsBgra();
    }

    /// <summary>
    /// Dispatches pending events from the connected Wayland display socket without blocking.
    /// </summary>
    public void DispatchPendingEvents()
    {
        if (!IsConnected)
            return;

        try
        {
            WaylandNative.wl_display_dispatch_pending(_display);
            WaylandNative.wl_display_flush(_display);
        }
        catch
        {
            // Ignore transient Wayland dispatch errors during teardown.
        }
    }

    /// <summary>Handles a compositor configure / resize update in physical pixels.</summary>
    public void DispatchResized(int physicalPixelWidth, int physicalPixelHeight)
    {
        if (_disposed || _isClosed)
            return;

        int safeW = Math.Max(1, physicalPixelWidth);
        int safeH = Math.Max(1, physicalPixelHeight);
        if (safeW == _pixelWidth && safeH == _pixelHeight)
            return;

        _pixelWidth = safeW;
        _pixelHeight = safeH;
        _surfaceHost.Resize(safeW, safeH, 0);
        Resized?.Invoke(ClientSize);
        Invalidate();
    }

    /// <summary>Handles a Wayland output scale change.</summary>
    public void DispatchDpiChanged(float dpiScale)
    {
        if (_disposed || float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0.25f)
            return;

        float clamped = MathHelper.Clamp(dpiScale, 0.5f, 4.0f);
        if (Math.Abs(_dpiScale - clamped) <= 0.01f)
            return;

        _dpiScale = clamped;
        DpiChanged?.Invoke(_dpiScale);
        Resized?.Invoke(ClientSize);
        Invalidate();
    }

    public void DispatchPointerMoved(MacPointerEventArgs args)
    {
        if (!_disposed && args != null)
            PointerMoved?.Invoke(args);
    }

    public void DispatchPointerPressed(MacPointerEventArgs args)
    {
        if (!_disposed && args != null)
            PointerPressed?.Invoke(args);
    }

    public void DispatchPointerReleased(MacPointerEventArgs args)
    {
        if (!_disposed && args != null)
            PointerReleased?.Invoke(args);
    }

    public void DispatchPointerExited()
    {
        if (!_disposed)
            PointerExited?.Invoke();
    }

    public void DispatchScrollWheel(MacScrollEventArgs args)
    {
        if (!_disposed && args != null)
            ScrollWheel?.Invoke(args);
    }

    public void DispatchKeyDown(MacKeyEventArgs args)
    {
        if (!_disposed && args != null)
            KeyDown?.Invoke(args);
    }

    public void DispatchKeyUp(MacKeyEventArgs args)
    {
        if (!_disposed && args != null)
            KeyUp?.Invoke(args);
    }

    public void DispatchTextInput(MacTextInputEventArgs args)
    {
        if (!_disposed && args != null)
            TextInput?.Invoke(args);
    }

    public void DispatchImeComposition(MacImeCompositionEventArgs args)
    {
        if (!_disposed && args != null)
            ImeComposition?.Invoke(args);
    }

    public void DispatchActivationChanged(bool isActive)
    {
        if (_disposed || _isActive == isActive)
            return;

        _isActive = isActive;
        ActivationChanged?.Invoke(isActive);
        Invalidate();
    }

    /// <summary>
    /// Decodes a Wayland <c>wl_data_offer</c> <c>text/uri-list</c> drop payload and raises <see cref="FilesDropped"/>.
    /// </summary>
    public void DispatchUriListDrop(MacPoint dipPosition, string uriList, MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        if (_disposed)
            return;

        IReadOnlyList<string> files = LinuxFileDialogProvider.DecodeFileUriList(uriList);
        if (files.Count > 0)
            DispatchFilesDropped(new MacFileDropEventArgs(dipPosition, files, modifiers));
    }

    public void DispatchFilesDropped(MacFileDropEventArgs args)
    {
        if (!_disposed && args != null)
        {
            FilesDropped?.Invoke(args);
            Invalidate();
        }
    }

    public void DispatchSystemThemeChanged(MacThemeMode mode)
    {
        if (!_disposed)
            SystemThemeChanged?.Invoke(mode);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _systemThemeProvider.Dispose();
        _surfaceHost.Dispose();

        if (_ownsDisplay && PlatformInfo.IsLinux && _display != IntPtr.Zero)
        {
            try { WaylandNative.wl_display_disconnect(_display); } catch { }
            _display = IntPtr.Zero;
        }
    }

    private void FlushWaylandDisplay()
    {
        if (!IsConnected)
            return;

        try
        {
            WaylandNative.wl_display_flush(_display);
        }
        catch
        {
            // Ignore Wayland socket errors during teardown.
        }
    }

    private static IntPtr TryConnectDisplayIfAvailable()
    {
        if (!WaylandNative.IsWaylandSessionAvailable())
            return IntPtr.Zero;

        try
        {
            return WaylandNative.wl_display_connect(null);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static BackendSelectionResult SelectWaylandBackend(
        IntPtr display,
        MacPlatformOptions options,
        out RenderBackendType selectedBackend,
        out string selectedDescription)
    {
        IReadOnlyList<RenderBackendType> candidates = GetDefaultBackendOrder(options);
        var attempts = new List<BackendAttemptRecord>(candidates.Count + 1);
        string softwareDesc = display != IntPtr.Zero
            ? "Skia Offscreen Software Raster (ARGB8888; native Wayland wl_surface/xdg_wm_base protocol not yet bound)"
            : "Skia Offscreen Software Surface (ARGB8888, Offline; native Wayland wl_surface/xdg_wm_base protocol not yet bound)";

        for (int i = 0; i < candidates.Count; i++)
        {
            RenderBackendType candidate = candidates[i];
            switch (candidate)
            {
                case RenderBackendType.WaylandEgl:
                {
                    string eglReason;
                    if (display == IntPtr.Zero)
                    {
                        eglReason = "Wayland EGL requires an active wl_display connection and native wl_surface/xdg_wm_base/wl_egl_window protocol bindings (not yet bound); falling back to Software.";
                    }
                    else if (WaylandNative.IsWaylandEglAvailable())
                    {
                        eglReason = "libwayland-egl.so.1 detected, but native Wayland wl_surface/xdg_wm_base/wl_egl_window surface protocol is not yet bound; backing surface is CPU Software.";
                    }
                    else
                    {
                        eglReason = "libwayland-egl.so.1 or libEGL.so.1 unavailable and native Wayland wl_surface protocol is not yet bound; falling back to Software.";
                    }

                    attempts.Add(new BackendAttemptRecord(RenderBackendType.WaylandEgl, false, eglReason));
                    break;
                }

                case RenderBackendType.Vulkan:
                {
                    LinuxVulkanDiagnostics vk = X11VulkanProbe.ProbeDetailed();
                    string reason = vk.LoaderAvailable
                        ? $"{vk.Description}; Skia Wayland Vulkan swapchain bridge not enabled in this build, continuing fallback."
                        : vk.Description;
                    attempts.Add(new BackendAttemptRecord(RenderBackendType.Vulkan, false, reason));
                    break;
                }

                case RenderBackendType.WaylandShm:
                {
                    string shmReason = display != IntPtr.Zero
                        ? "Native Wayland wl_shm/wl_surface/xdg_wm_base compositor presentation is not yet bound; backing surface is offscreen CPU Software."
                        : "Wayland SHM requires an active wl_display connection and bound wl_shm/wl_surface protocol; falling back to offscreen Software.";
                    attempts.Add(new BackendAttemptRecord(RenderBackendType.WaylandShm, false, shmReason));
                    break;
                }

                case RenderBackendType.Software:
                {
                    attempts.Add(new BackendAttemptRecord(RenderBackendType.Software, true, softwareDesc));
                    selectedBackend = RenderBackendType.Software;
                    selectedDescription = softwareDesc;
                    return new BackendSelectionResult(selectedBackend, selectedDescription, attempts);
                }

                default:
                    attempts.Add(new BackendAttemptRecord(
                        candidate,
                        false,
                        $"Backend '{candidate}' is not supported on native Wayland."));
                    break;
            }
        }

        attempts.Add(new BackendAttemptRecord(RenderBackendType.Software, true, softwareDesc));
        selectedBackend = RenderBackendType.Software;
        selectedDescription = softwareDesc;
        return new BackendSelectionResult(selectedBackend, selectedDescription, attempts);
    }
}

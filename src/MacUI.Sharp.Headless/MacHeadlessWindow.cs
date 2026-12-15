using System;
using System.Collections.Generic;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Headless;

/// <summary>
/// Headless in-memory implementation of <see cref="IPlatformWindow"/> and optional desktop window
/// capabilities for deterministic automated UI testing, virtual-clock frame pumping, input injection,
/// and offscreen Skia rendering without an OS display server.
/// </summary>
public sealed class MacHeadlessWindow :
    IPlatformWindow,
    IPerformanceWindowCapability,
    IDirtyRectPresentCapability,
    IPointerCaptureLossCapability,
    IImeCompositionCapability,
    IImeCompositionRefreshCapability,
    IAdvancedWindowCapability,
    IWindowTitleBarThemeCapability,
    IWindowAttentionCapability,
    IWindowSizeConstraintsCapability,
    IOsDragDropCapability
{
    private const float DefaultWidthDip = 1120f;
    private const float DefaultHeightDip = 740f;
    private const float Epsilon = 0.0001f;

    private static int s_nextSyntheticHandle = 0x10000;

    private readonly MacHeadlessPlatformHost? _ownerHost;
    private readonly RecordingCanvas _recordingCanvas = new();

    private MacWindowRoot? _root;
    private bool _attachingRoot;
    private string _title;
    private float _width;
    private float _height;
    private float _dpiScale;
    private bool _isVisible;
    private bool _isActive = true;
    private bool _isClosed;
    private int _disposedFlag;
    private bool _needsRender = true;
    private MacWindowState _windowState;
    private MacWindowState _preMinimizeState = MacWindowState.Normal;
    private MacSize _preMaximizeSize;
    private MacPoint _preMaximizePosition;
    private bool _hasPreMaximizeSize;
    private MacPoint _position;
    private float _windowOpacity = 1f;
    private int _maxWidth;
    private int _maxHeight;
    private MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private MacFrameRateLimitMode _frameRateMode = MacFrameRateLimitMode.AutoVSync;
    private int _targetFps;

    /// <summary>
    /// Initializes a new <see cref="MacHeadlessWindow"/> using optional <see cref="MacWindowOptions"/>,
    /// <see cref="MacPlatformOptions"/>, DPI scale, and shared <see cref="InMemoryClipboard"/>.
    /// </summary>
    /// <param name="options">Optional window creation options.</param>
    /// <param name="platformOptions">Optional platform rendering policy options.</param>
    /// <param name="dpiScale">Initial display DPI scale factor (must be finite and positive; defaults to <c>1.0</c>).</param>
    /// <param name="clipboard">Optional shared in-memory clipboard; a dedicated instance is created when <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="dpiScale"/> is not finite and positive.</exception>
    public MacHeadlessWindow(
        MacWindowOptions? options = null,
        MacPlatformOptions? platformOptions = null,
        float dpiScale = 1f,
        InMemoryClipboard? clipboard = null)
        : this(options, platformOptions, dpiScale, clipboard, ownerHost: null)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacHeadlessWindow"/> with an explicit title, logical DIP dimensions,
    /// and DPI scale factor.
    /// </summary>
    /// <param name="title">Initial window title.</param>
    /// <param name="width">Initial logical width in DIPs.</param>
    /// <param name="height">Initial logical height in DIPs.</param>
    /// <param name="dpiScale">Initial display DPI scale factor (must be finite and positive; defaults to <c>1.0</c>).</param>
    /// <param name="clipboard">Optional shared in-memory clipboard; a dedicated instance is created when <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="dpiScale"/> is not finite and positive.</exception>
    public MacHeadlessWindow(
        string title,
        float width,
        float height,
        float dpiScale = 1f,
        InMemoryClipboard? clipboard = null)
        : this(
            new MacWindowOptions
            {
                Title = title ?? string.Empty,
                Width = Math.Max(1, (int)Math.Round(SanitizeDimension(width, DefaultWidthDip))),
                Height = Math.Max(1, (int)Math.Round(SanitizeDimension(height, DefaultHeightDip)))
            },
            platformOptions: null,
            dpiScale: dpiScale,
            clipboard: clipboard,
            ownerHost: null)
    {
        _width = SanitizeDimension(width, DefaultWidthDip);
        _height = SanitizeDimension(height, DefaultHeightDip);
    }

    internal MacHeadlessWindow(
        MacWindowOptions? options,
        MacPlatformOptions? platformOptions,
        float dpiScale,
        InMemoryClipboard? clipboard,
        MacHeadlessPlatformHost? ownerHost)
    {
        ValidateDpiScale(dpiScale, nameof(dpiScale));

        _ownerHost = ownerHost;
        _dpiScale = dpiScale;
        Clipboard = clipboard ?? new InMemoryClipboard();
        NativeHandle = new IntPtr(Interlocked.Increment(ref s_nextSyntheticHandle));

        MacWindowOptions effective = options ?? new MacWindowOptions();
        _title = effective.Title ?? string.Empty;
        _width = effective.Width > 0 ? effective.Width : DefaultWidthDip;
        _height = effective.Height > 0 ? effective.Height : DefaultHeightDip;
        _maxWidth = Math.Max(0, effective.MaxWidth);
        _maxHeight = Math.Max(0, effective.MaxHeight);
        if (_maxWidth > 0 && _width > _maxWidth)
            _width = _maxWidth;
        if (_maxHeight > 0 && _height > _maxHeight)
            _height = _maxHeight;

        _position = effective.InitialPosition ?? MacPoint.Zero;
        TopMost = effective.TopMost;
        ShowInTaskbar = effective.ShowInTaskbar;
        CanMinimize = effective.CanMinimize;
        CanMaximize = effective.CanMaximize;
        ClickThrough = effective.ClickThrough;
        _windowOpacity = SanitizeOpacity(effective.WindowOpacity);
        Backdrop = effective.Backdrop;
        WindowIcon = effective.Icon;
        _windowState = effective.StartFullscreen ? MacWindowState.Fullscreen : MacWindowState.Normal;

        MacWindowTransitionOptions transitions = effective.TransitionOptions ?? new MacWindowTransitionOptions();
        MinimizeEffect = transitions.MinimizeEffect;
        MinimizeEffectDurationMs = transitions.DurationMs;
        MaximizeEffect = transitions.MaximizeEffect;
        MaximizeEffectDurationMs = transitions.MaximizeDurationMs;

        if (platformOptions != null)
        {
            _performanceMode = platformOptions.PerformanceMode;
            _frameRateMode = platformOptions.FrameRateMode;
            _targetFps = MacPerformancePolicy.NormalizeTargetFps(platformOptions.TargetFps);
        }
        else
        {
            _performanceMode = MacConfig.PerformanceMode;
            _frameRateMode = MacConfig.FrameRateMode;
            _targetFps = MacPerformancePolicy.NormalizeTargetFps(MacConfig.TargetFps);
        }

        BackendDiagnostics = new BackendSelectionResult(
            RenderBackendType.Software,
            RendererDescription,
            new[]
            {
                new BackendAttemptRecord(RenderBackendType.Software, true, RendererDescription)
            });
    }

    /// <inheritdoc />
    public IntPtr NativeHandle { get; }

    /// <inheritdoc />
    public string Title
    {
        get => _title;
        set => _title = value ?? string.Empty;
    }

    /// <summary>
    /// Gets the current logical client width in device-independent pixels (DIPs).
    /// </summary>
    public float Width => _width;

    /// <summary>
    /// Gets the current logical client height in device-independent pixels (DIPs).
    /// </summary>
    public float Height => _height;

    /// <inheritdoc />
    public MacSize ClientSize => new(_width, _height);

    /// <inheritdoc />
    public float DpiScale => _dpiScale;

    /// <summary>
    /// Gets a value indicating whether this headless window is currently visible.
    /// </summary>
    public bool IsVisible => _isVisible;

    /// <inheritdoc />
    public bool IsActive => _isActive;

    /// <summary>
    /// Gets a value indicating whether this headless window has been closed or disposed.
    /// </summary>
    public bool IsClosed => _isClosed || Volatile.Read(ref _disposedFlag) != 0;

    /// <inheritdoc />
    public MacWindowState WindowState => _windowState;

    /// <inheritdoc />
    public bool SupportsPerPixelTransparency { get; set; } = true;

    /// <inheritdoc />
    public RenderBackendType ActiveBackend => RenderBackendType.Software;

    /// <inheritdoc />
    public string RendererDescription => "Headless (Skia Offscreen)";

    /// <inheritdoc />
    public BackendSelectionResult BackendDiagnostics { get; }

    /// <summary>
    /// Gets the strongly typed <see cref="InMemoryClipboard"/> backing this headless window.
    /// </summary>
    public InMemoryClipboard Clipboard { get; }

    /// <inheritdoc />
    IMacClipboard IPlatformWindow.Clipboard => Clipboard;

    /// <summary>
    /// Gets or sets the <see cref="MacWindowRoot"/> attached to this headless window.
    /// Assigning a root that is not yet attached automatically calls
    /// <see cref="MacWindowRoot.AttachPlatformWindow(IPlatformWindow)"/>.
    /// </summary>
    public MacWindowRoot? Root
    {
        get => _root;
        set => AttachRoot(value);
    }

    /// <summary>
    /// Gets the total number of frames executed by <see cref="PumpFrame(double, bool)"/>.
    /// </summary>
    public int FrameCount { get; private set; }

    /// <summary>
    /// Gets the total number of frames presented during <see cref="PumpFrame(double, bool)"/>.
    /// </summary>
    public int PresentCount { get; private set; }

    /// <summary>
    /// Gets the total number of <see cref="Invalidate"/> notifications received by this window.
    /// </summary>
    public int InvalidationCount { get; private set; }

    /// <summary>
    /// Gets the most recent cursor icon requested via <see cref="SetCursor(MacCursorType)"/>.
    /// </summary>
    public MacCursorType LastCursor { get; private set; } = MacCursorType.Arrow;

    /// <summary>
    /// Gets the most recent IME caret anchor rectangle reported via <see cref="SetImeCaretRect(MacRect)"/>,
    /// or <see langword="null"/> if no caret rectangle has been reported yet.
    /// </summary>
    public MacRect? LastImeCaretRect { get; private set; }

    /// <summary>
    /// Gets the encoded lossless PNG bytes captured by the most recent
    /// <see cref="PumpFrame(double, bool)"/> invocation with <c>renderWithSkia: true</c>
    /// (or <see cref="RenderToPngBytes"/>), or <see langword="null"/> before any Skia render.
    /// </summary>
    public byte[]? LastRenderedPngBytes { get; private set; }

    /// <summary>
    /// Gets the <see cref="RecordingCanvas"/> populated by the most recent non-Skia
    /// <see cref="PumpFrame(double, bool)"/> invocation, or <see langword="null"/> if none has run yet.
    /// </summary>
    public RecordingCanvas? LastRecordingCanvas { get; private set; }

    /// <summary>
    /// Gets the most recent pointer location injected into this headless window in DIP coordinates.
    /// </summary>
    public MacPoint LastPointerPosition { get; private set; } = MacPoint.Zero;

    /// <summary>
    /// Gets the active backdrop material applied via <see cref="SetBackdrop(MacWindowBackdropType)"/>.
    /// </summary>
    public MacWindowBackdropType Backdrop { get; private set; }

    /// <summary>
    /// Gets the window icon applied via <see cref="SetWindowIcon(MacImageSource)"/>.
    /// </summary>
    public MacImageSource? WindowIcon { get; private set; }

    /// <summary>
    /// Gets the taskbar progress state applied via <see cref="SetTaskbarProgress(MacTaskbarProgressState, double)"/>.
    /// </summary>
    public MacTaskbarProgressState TaskbarProgressState { get; private set; }

    /// <summary>
    /// Gets the normalized taskbar progress value in <c>[0.0..1.0]</c> applied via
    /// <see cref="SetTaskbarProgress(MacTaskbarProgressState, double)"/>.
    /// </summary>
    public double TaskbarProgressValue { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="BeginWindowDrag"/> has been called.
    /// </summary>
    public int WindowDragCount { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="PlayMinimizeEffectPreview"/> has been called.
    /// </summary>
    public int MinimizePreviewCount { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="PlayMaximizeEffectPreview"/> has been called.
    /// </summary>
    public int MaximizePreviewCount { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="RefreshImeCompositionMode"/> has been called.
    /// </summary>
    public int ImeCompositionRefreshCount { get; private set; }

    /// <summary>
    /// Gets the most recent dark titlebar hint applied via <see cref="SetDarkTitleBarHint(bool)"/>.
    /// </summary>
    public bool IsDarkTitleBarHint { get; private set; }

    /// <summary>
    /// Gets the most recent taskbar flash mode requested via <see cref="FlashWindow(MacWindowFlashMode, int)"/>.
    /// </summary>
    public MacWindowFlashMode LastFlashMode { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="FlashWindow(MacWindowFlashMode, int)"/> has been called.
    /// </summary>
    public int FlashCount { get; private set; }

    /// <summary>
    /// Gets the taskbar overlay badge icon set via <see cref="SetTaskbarOverlayIcon(MacImageSource, string)"/>.
    /// </summary>
    public MacImageSource? TaskbarOverlayIcon { get; private set; }

    /// <summary>
    /// Gets the taskbar overlay badge accessibility description set via
    /// <see cref="SetTaskbarOverlayIcon(MacImageSource, string)"/>.
    /// </summary>
    public string? TaskbarOverlayDescription { get; private set; }

    /// <summary>
    /// Gets the last dirty DIP rectangle communicated via <see cref="SetFrameDirtyRect"/>.
    /// </summary>
    public MacRect? LastPresentedDirtyRect { get; private set; }

    /// <summary>
    /// Gets the active <see cref="MacPerformanceMode"/> applied to this window.
    /// </summary>
    public MacPerformanceMode PerformanceMode => _performanceMode;

    /// <summary>
    /// Gets the active <see cref="MacFrameRateLimitMode"/> applied to this window.
    /// </summary>
    public MacFrameRateLimitMode FrameRateMode => _frameRateMode;

    /// <summary>
    /// Gets the configured animation target FPS cap applied to this window (<c>0</c> = auto).
    /// </summary>
    public int TargetFps => _targetFps;

    /// <summary>
    /// Gets the number of times <see cref="PurgeIdleResources"/> has been called.
    /// </summary>
    public int PurgeIdleResourcesCount { get; private set; }

    /// <summary>
    /// Gets or sets the simulated OS theme mode returned by <see cref="QueryCurrentSystemThemeMode"/>.
    /// </summary>
    public MacThemeMode SystemThemeMode { get; set; } = MacThemeMode.Light;

    /// <summary>
    /// Gets or sets the drag-drop effect returned by <see cref="StartOsDrag(MacDataObject, MacDragDropEffects)"/>
    /// intersected with the caller's allowed effects.
    /// </summary>
    public MacDragDropEffects NextOsDragResult { get; set; } = MacDragDropEffects.Copy;

    /// <summary>
    /// Gets a cloned snapshot of the data payload passed to the most recent
    /// <see cref="StartOsDrag(MacDataObject, MacDragDropEffects)"/> invocation.
    /// </summary>
    public MacDataObject? LastStartedOsDragData { get; private set; }

    /// <inheritdoc />
    public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }

    /// <inheritdoc />
    public Func<bool>? HasPendingRenderCallback { get; set; }

    /// <inheritdoc />
    public MacWindowMinimizeEffect MinimizeEffect { get; set; }

    /// <inheritdoc />
    public int MinimizeEffectDurationMs { get; set; }

    /// <inheritdoc />
    public MacWindowMaximizeEffect MaximizeEffect { get; set; }

    /// <inheritdoc />
    public int MaximizeEffectDurationMs { get; set; }

    /// <inheritdoc />
    public IMacNativeChildHost? NativeChildHost => null;

    /// <inheritdoc />
    public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

    /// <inheritdoc />
    public bool SupportsPreservedBackBuffer { get; set; }

    /// <inheritdoc />
    public bool IsRetainedGpuLayerActive => false;

    /// <inheritdoc />
    public long GpuResourceCacheBytes => 0L;

    /// <inheritdoc />
    public Func<double?>? NextWakeDelayProvider { get; set; }

    /// <inheritdoc />
    public Func<bool>? SupportsInlineImeCompositionProvider { get; set; }

    /// <inheritdoc />
    public MacPoint Position
    {
        get => _position;
        set => _position = value;
    }

    /// <inheritdoc />
    public bool IsFullscreen => _windowState == MacWindowState.Fullscreen;

    /// <inheritdoc />
    public bool TopMost { get; set; }

    /// <inheritdoc />
    public bool ShowInTaskbar { get; set; } = true;

    /// <inheritdoc />
    public float WindowOpacity
    {
        get => _windowOpacity;
        set => _windowOpacity = SanitizeOpacity(value);
    }

    /// <inheritdoc />
    public bool ClickThrough { get; set; }

    /// <inheritdoc />
    public bool CanMinimize { get; set; } = true;

    /// <inheritdoc />
    public bool CanMaximize { get; set; } = true;

    /// <inheritdoc />
    public int MaxWidth
    {
        get => _maxWidth;
        set => _maxWidth = Math.Max(0, value);
    }

    /// <inheritdoc />
    public int MaxHeight
    {
        get => _maxHeight;
        set => _maxHeight = Math.Max(0, value);
    }

    internal bool HasPendingRender =>
        !IsClosed && (_needsRender || (HasPendingRenderCallback?.Invoke() ?? false));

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
    public event Action? PointerCaptureLost;

    /// <inheritdoc />
    public event Action<MacDragEventArgs>? OsDragEntered;

    /// <inheritdoc />
    public event Action<MacDragEventArgs>? OsDragOver;

    /// <inheritdoc />
    public event Action? OsDragLeft;

    /// <inheritdoc />
    public event Action<MacDragEventArgs>? OsDropped;

    /// <summary>
    /// Attaches <paramref name="root"/> to this headless window (or detaches the current root when
    /// <see langword="null"/>), keeping <see cref="Root"/> synchronized with
    /// <see cref="MacWindowRoot.AttachPlatformWindow(IPlatformWindow)"/>.
    /// </summary>
    /// <param name="root">The window root to attach, or <see langword="null"/> to detach.</param>
    public void AttachRoot(MacWindowRoot? root)
    {
        if (ReferenceEquals(_root, root))
        {
            if (root != null && !ReferenceEquals(root.AttachedWindow, this) && !_attachingRoot && !IsClosed)
            {
                AttachRootInternal(root);
            }

            return;
        }

        MacWindowRoot? previous = _root;
        _root = root;

        if (previous != null && ReferenceEquals(previous.AttachedWindow, this))
        {
            previous.DetachPlatformWindow();
        }

        if (root != null && !ReferenceEquals(root.AttachedWindow, this) && !IsClosed)
        {
            AttachRootInternal(root);
        }
    }

    private void AttachRootInternal(MacWindowRoot root)
    {
        if (_attachingRoot)
            return;

        _attachingRoot = true;
        try
        {
            root.AttachPlatformWindow(this);
        }
        finally
        {
            _attachingRoot = false;
        }
    }

    /// <inheritdoc />
    public void Show()
    {
        if (IsClosed)
            return;

        bool wasVisible = _isVisible;
        _isVisible = true;
        if (_windowState == MacWindowState.Minimized)
        {
            _windowState = _preMinimizeState;
        }

        if (!wasVisible)
        {
            _needsRender = true;
        }

        SetActive(true);
    }

    /// <summary>
    /// Hides this headless window without closing or disposing it, and deactivates it if currently active.
    /// </summary>
    public void Hide()
    {
        if (IsClosed)
            return;

        _isVisible = false;
        SetActive(false);
    }

    /// <inheritdoc />
    public void Close() => Close(MacWindowCloseReason.Programmatic);

    /// <summary>
    /// Attempts to close this headless window using the specified <paramref name="reason"/>,
    /// raising <see cref="Closing"/> first so handlers may cancel closure.
    /// </summary>
    /// <param name="reason">The reason closure was requested.</param>
    public void Close(MacWindowCloseReason reason)
    {
        if (IsClosed)
            return;

        var closingArgs = new MacWindowClosingEventArgs(reason);
        Closing?.Invoke(closingArgs);
        if (closingArgs.Cancel)
            return;

        CompleteClose();
    }

    /// <inheritdoc />
    public void Minimize()
    {
        if (IsClosed || !CanMinimize)
            return;

        if (_windowState != MacWindowState.Minimized)
        {
            _preMinimizeState = _windowState;
            _windowState = MacWindowState.Minimized;
            SetActive(false);
        }
    }

    /// <inheritdoc />
    public void ToggleMaximize()
    {
        if (IsClosed || !CanMaximize)
            return;

        if (_windowState == MacWindowState.Maximized || _windowState == MacWindowState.Fullscreen)
        {
            Restore();
            return;
        }

        _preMaximizeSize = ClientSize;
        _preMaximizePosition = _position;
        _hasPreMaximizeSize = true;
        _windowState = MacWindowState.Maximized;

        if (_ownerHost != null)
        {
            MacSize screenSize = _ownerHost.DefaultScreenSize;
            Resize(screenSize.Width, screenSize.Height);
        }
        else
        {
            Invalidate();
        }
    }

    /// <inheritdoc />
    public void Restore()
    {
        if (IsClosed)
            return;

        if (_windowState == MacWindowState.Minimized)
        {
            _windowState = _preMinimizeState;
            _isVisible = true;
            SetActive(true);
            Invalidate();
            return;
        }

        if (_windowState == MacWindowState.Maximized || _windowState == MacWindowState.Fullscreen)
        {
            _windowState = MacWindowState.Normal;
            if (_hasPreMaximizeSize)
            {
                _hasPreMaximizeSize = false;
                _position = _preMaximizePosition;
                Resize(_preMaximizeSize.Width, _preMaximizeSize.Height);
            }
            else
            {
                Invalidate();
            }
        }
    }

    /// <inheritdoc />
    public void Activate()
    {
        if (IsClosed)
            return;

        _isVisible = true;
        SetActive(true);
    }

    /// <inheritdoc />
    public void SetFullscreen(bool fullscreen)
    {
        if (IsClosed)
            return;

        if (fullscreen)
        {
            if (_windowState == MacWindowState.Fullscreen)
                return;

            if (_windowState == MacWindowState.Normal)
            {
                _preMaximizeSize = ClientSize;
                _preMaximizePosition = _position;
                _hasPreMaximizeSize = true;
            }

            _windowState = MacWindowState.Fullscreen;
            if (_ownerHost != null)
            {
                MacSize screenSize = _ownerHost.DefaultScreenSize;
                Resize(screenSize.Width, screenSize.Height);
            }
            else
            {
                Invalidate();
            }
        }
        else if (_windowState == MacWindowState.Fullscreen)
        {
            Restore();
        }
    }

    /// <summary>
    /// Resizes this headless window to the specified logical DIP dimensions and raises <see cref="Resized"/>
    /// when the dimensions change.
    /// </summary>
    /// <param name="width">New logical width in DIPs.</param>
    /// <param name="height">New logical height in DIPs.</param>
    public void Resize(float width, float height)
    {
        if (IsClosed)
            return;

        if (float.IsNaN(width) || float.IsInfinity(width) ||
            float.IsNaN(height) || float.IsInfinity(height))
        {
            return;
        }

        float newWidth = Math.Max(1f, width);
        float newHeight = Math.Max(1f, height);

        if (_maxWidth > 0 && newWidth > _maxWidth)
            newWidth = _maxWidth;
        if (_maxHeight > 0 && newHeight > _maxHeight)
            newHeight = _maxHeight;

        if (Math.Abs(_width - newWidth) <= Epsilon && Math.Abs(_height - newHeight) <= Epsilon)
            return;

        _width = newWidth;
        _height = newHeight;
        Invalidate();
        Resized?.Invoke(ClientSize);
    }

    /// <inheritdoc />
    public void Resize(double logicalWidth, double logicalHeight)
    {
        if (double.IsNaN(logicalWidth) || double.IsInfinity(logicalWidth) ||
            double.IsNaN(logicalHeight) || double.IsInfinity(logicalHeight))
        {
            return;
        }

        Resize((float)logicalWidth, (float)logicalHeight);
    }

    /// <summary>
    /// Updates the display DPI scale factor of this headless window, invalidates visuals, and raises
    /// <see cref="DpiChanged"/> when the scale changes.
    /// </summary>
    /// <param name="dpiScale">New finite positive DPI scale factor (for example <c>1.0</c>, <c>1.5</c>, or <c>2.0</c>).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="dpiScale"/> is not finite and positive.</exception>
    public void SetDpiScale(float dpiScale)
    {
        ValidateDpiScale(dpiScale, nameof(dpiScale));

        if (IsClosed)
            return;

        if (Math.Abs(_dpiScale - dpiScale) <= Epsilon)
            return;

        float previous = _dpiScale;
        _dpiScale = dpiScale;
        MacConfig.NotifyDpiScaleChanged(previous, dpiScale);
        Invalidate();
        DpiChanged?.Invoke(dpiScale);
    }

    /// <summary>
    /// Updates <see cref="IsActive"/> and raises <see cref="ActivationChanged"/> when the activation state changes.
    /// </summary>
    /// <param name="active"><see langword="true"/> to activate the window; <see langword="false"/> to deactivate it.</param>
    public void SetActive(bool active)
    {
        if (IsClosed)
            return;

        if (_isActive == active)
            return;

        _isActive = active;
        ActivationChanged?.Invoke(active);
    }

    /// <summary>
    /// Advances attached root animations by <paramref name="deltaSeconds"/> (when positive) and executes
    /// one complete layout and render frame onto either a fast in-memory <see cref="RecordingCanvas"/>
    /// or an offscreen Skia software surface (capturing <see cref="LastRenderedPngBytes"/>).
    /// </summary>
    /// <param name="deltaSeconds">Non-negative virtual elapsed time in seconds to step animations prior to rendering.</param>
    /// <param name="renderWithSkia">
    /// <see langword="true"/> to rasterize via the offscreen Skia rendering API and update
    /// <see cref="LastRenderedPngBytes"/>; <see langword="false"/> to execute against <see cref="RecordingCanvas"/>.
    /// </param>
    public void PumpFrame(double deltaSeconds = 0.0, bool renderWithSkia = false)
    {
        if (IsClosed)
            return;

        double safeDelta = double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0.0
            ? 0.0
            : deltaSeconds;

        if (safeDelta > 0.0 && _root != null)
        {
            _root.StepAnimations(safeDelta);
        }

        MacSize size = ClientSize;
        float dpi = _dpiScale;

        if (renderWithSkia)
        {
            MacHeadlessExtensions.EnsureSkiaRegistered();
            byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
                size,
                dpi,
                (canvas, logicalSize) => DispatchRenderFrame(canvas, logicalSize, dpi));
            LastRenderedPngBytes = pngBytes;
        }
        else
        {
            _recordingCanvas.Reset();
            DispatchRenderFrame(_recordingCanvas, size, dpi);
            LastRecordingCanvas = _recordingCanvas;
        }

        FrameCount++;
        PresentCount++;
        _needsRender = false;
    }

    /// <summary>
    /// Renders the current window state via the offscreen Skia rendering API and returns the lossless PNG bytes.
    /// </summary>
    /// <returns>The encoded PNG image bytes for the rendered frame.</returns>
    public byte[] RenderToPngBytes()
    {
        PumpFrame(deltaSeconds: 0.0, renderWithSkia: true);
        return LastRenderedPngBytes ?? Array.Empty<byte>();
    }

    /// <summary>
    /// Injects a pointer move event at <paramref name="position"/> in logical DIP coordinates.
    /// </summary>
    /// <param name="position">Pointer location in window logical DIP coordinates.</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <returns>The constructed <see cref="MacPointerEventArgs"/> dispatched to <see cref="PointerMoved"/>.</returns>
    public MacPointerEventArgs InjectPointerMove(
        MacPoint position,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        var args = new MacPointerEventArgs(position, MacPointerButton.None, modifiers);
        InjectPointerMove(args);
        return args;
    }

    /// <summary>
    /// Injects a pointer move event at (<paramref name="x"/>, <paramref name="y"/>) in logical DIP coordinates.
    /// </summary>
    /// <param name="x">Horizontal pointer coordinate in window logical DIPs.</param>
    /// <param name="y">Vertical pointer coordinate in window logical DIPs.</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <returns>The constructed <see cref="MacPointerEventArgs"/> dispatched to <see cref="PointerMoved"/>.</returns>
    public MacPointerEventArgs InjectPointerMove(
        float x,
        float y,
        MacKeyModifiers modifiers = MacKeyModifiers.None) =>
        InjectPointerMove(new MacPoint(x, y), modifiers);

    /// <summary>
    /// Injects a pointer move event using a pre-constructed <see cref="MacPointerEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The pointer event payload to dispatch to <see cref="PointerMoved"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectPointerMove(MacPointerEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        LastPointerPosition = args.Position;
        PointerMoved?.Invoke(args);
    }

    /// <summary>
    /// Injects a pointer button press event at <paramref name="position"/> in logical DIP coordinates.
    /// </summary>
    /// <param name="position">Pointer location in window logical DIP coordinates.</param>
    /// <param name="button">Pointer button pressed (defaults to <see cref="MacPointerButton.Left"/>).</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <param name="clickCount">Click count reported on the press event (clamped to at least <c>1</c>; defaults to <c>1</c>).</param>
    /// <returns>The constructed <see cref="MacPointerEventArgs"/> dispatched to <see cref="PointerPressed"/>.</returns>
    public MacPointerEventArgs InjectPointerDown(
        MacPoint position,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1)
    {
        var args = new MacPointerEventArgs(position, button, modifiers, Math.Max(1, clickCount));
        InjectPointerDown(args);
        return args;
    }

    /// <summary>
    /// Injects a pointer button press event at (<paramref name="x"/>, <paramref name="y"/>) in logical DIP coordinates.
    /// </summary>
    /// <param name="x">Horizontal pointer coordinate in window logical DIPs.</param>
    /// <param name="y">Vertical pointer coordinate in window logical DIPs.</param>
    /// <param name="button">Pointer button pressed (defaults to <see cref="MacPointerButton.Left"/>).</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <param name="clickCount">Click count reported on the press event (clamped to at least <c>1</c>; defaults to <c>1</c>).</param>
    /// <returns>The constructed <see cref="MacPointerEventArgs"/> dispatched to <see cref="PointerPressed"/>.</returns>
    public MacPointerEventArgs InjectPointerDown(
        float x,
        float y,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1) =>
        InjectPointerDown(new MacPoint(x, y), button, modifiers, clickCount);

    /// <summary>
    /// Injects a pointer button press event using a pre-constructed <see cref="MacPointerEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The pointer event payload to dispatch to <see cref="PointerPressed"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectPointerDown(MacPointerEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        LastPointerPosition = args.Position;
        PointerPressed?.Invoke(args);
    }

    /// <summary>
    /// Injects a pointer button release event at <paramref name="position"/> in logical DIP coordinates.
    /// </summary>
    /// <param name="position">Pointer location in window logical DIP coordinates.</param>
    /// <param name="button">Pointer button released (defaults to <see cref="MacPointerButton.Left"/>).</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <param name="clickCount">Click count associated with the release event (clamped to at least <c>1</c>; defaults to <c>1</c>).</param>
    /// <returns>The constructed <see cref="MacPointerEventArgs"/> dispatched to <see cref="PointerReleased"/>.</returns>
    public MacPointerEventArgs InjectPointerUp(
        MacPoint position,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1)
    {
        var args = new MacPointerEventArgs(position, button, modifiers, Math.Max(1, clickCount));
        InjectPointerUp(args);
        return args;
    }

    /// <summary>
    /// Injects a pointer button release event at (<paramref name="x"/>, <paramref name="y"/>) in logical DIP coordinates.
    /// </summary>
    /// <param name="x">Horizontal pointer coordinate in window logical DIPs.</param>
    /// <param name="y">Vertical pointer coordinate in window logical DIPs.</param>
    /// <param name="button">Pointer button released (defaults to <see cref="MacPointerButton.Left"/>).</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <param name="clickCount">Click count associated with the release event (clamped to at least <c>1</c>; defaults to <c>1</c>).</param>
    /// <returns>The constructed <see cref="MacPointerEventArgs"/> dispatched to <see cref="PointerReleased"/>.</returns>
    public MacPointerEventArgs InjectPointerUp(
        float x,
        float y,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1) =>
        InjectPointerUp(new MacPoint(x, y), button, modifiers, clickCount);

    /// <summary>
    /// Injects a pointer button release event using a pre-constructed <see cref="MacPointerEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The pointer event payload to dispatch to <see cref="PointerReleased"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectPointerUp(MacPointerEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        LastPointerPosition = args.Position;
        PointerReleased?.Invoke(args);
    }

    /// <summary>
    /// Injects a pointer-exited notification indicating the cursor left the window client area.
    /// </summary>
    public void InjectPointerExit()
    {
        if (IsClosed)
            return;

        PointerExited?.Invoke();
    }

    /// <summary>
    /// Injects a pointer-capture-lost notification (equivalent to OS <c>WM_CAPTURECHANGED</c>).
    /// </summary>
    public void InjectPointerCaptureLost()
    {
        if (IsClosed)
            return;

        PointerCaptureLost?.Invoke();
    }

    /// <summary>
    /// Injects a scroll wheel event at <paramref name="position"/> in logical DIP coordinates.
    /// </summary>
    /// <param name="position">Pointer location in window logical DIP coordinates.</param>
    /// <param name="deltaX">Horizontal scroll delta.</param>
    /// <param name="deltaY">Vertical scroll delta.</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <param name="isPrecisionTouchpad"><see langword="true"/> to mark the event as high-precision touchpad scrolling; otherwise <see langword="false"/>.</param>
    /// <returns>The constructed <see cref="MacScrollEventArgs"/> dispatched to <see cref="ScrollWheel"/>.</returns>
    public MacScrollEventArgs InjectPointerWheel(
        MacPoint position,
        float deltaX,
        float deltaY,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        bool isPrecisionTouchpad = false)
    {
        var args = new MacScrollEventArgs(position, deltaX, deltaY, modifiers, isPrecisionTouchpad);
        InjectPointerWheel(args);
        return args;
    }

    /// <summary>
    /// Injects a scroll wheel event at (<paramref name="x"/>, <paramref name="y"/>) in logical DIP coordinates.
    /// </summary>
    /// <param name="x">Horizontal pointer coordinate in window logical DIPs.</param>
    /// <param name="y">Vertical pointer coordinate in window logical DIPs.</param>
    /// <param name="deltaX">Horizontal scroll delta.</param>
    /// <param name="deltaY">Vertical scroll delta.</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <param name="isPrecisionTouchpad"><see langword="true"/> to mark the event as high-precision touchpad scrolling; otherwise <see langword="false"/>.</param>
    /// <returns>The constructed <see cref="MacScrollEventArgs"/> dispatched to <see cref="ScrollWheel"/>.</returns>
    public MacScrollEventArgs InjectPointerWheel(
        float x,
        float y,
        float deltaX,
        float deltaY,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        bool isPrecisionTouchpad = false) =>
        InjectPointerWheel(new MacPoint(x, y), deltaX, deltaY, modifiers, isPrecisionTouchpad);

    /// <summary>
    /// Injects a scroll wheel event using a pre-constructed <see cref="MacScrollEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The scroll wheel event payload to dispatch to <see cref="ScrollWheel"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectPointerWheel(MacScrollEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        LastPointerPosition = args.Position;
        ScrollWheel?.Invoke(args);
    }

    /// <summary>
    /// Injects a keyboard key-down event.
    /// </summary>
    /// <param name="key">Keyboard key pressed.</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <param name="isRepeat"><see langword="true"/> if this event represents an auto-repeat keystroke; otherwise <see langword="false"/>.</param>
    /// <returns>The constructed <see cref="MacKeyEventArgs"/> dispatched to <see cref="KeyDown"/>.</returns>
    public MacKeyEventArgs InjectKeyDown(
        MacKey key,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        bool isRepeat = false)
    {
        var args = new MacKeyEventArgs(key, modifiers, isRepeat);
        InjectKeyDown(args);
        return args;
    }

    /// <summary>
    /// Injects a keyboard key-down event using a pre-constructed <see cref="MacKeyEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The keyboard event payload to dispatch to <see cref="KeyDown"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectKeyDown(MacKeyEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        KeyDown?.Invoke(args);
    }

    /// <summary>
    /// Injects a keyboard key-up event.
    /// </summary>
    /// <param name="key">Keyboard key released.</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <returns>The constructed <see cref="MacKeyEventArgs"/> dispatched to <see cref="KeyUp"/>.</returns>
    public MacKeyEventArgs InjectKeyUp(
        MacKey key,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        var args = new MacKeyEventArgs(key, modifiers, isRepeat: false);
        InjectKeyUp(args);
        return args;
    }

    /// <summary>
    /// Injects a keyboard key-up event using a pre-constructed <see cref="MacKeyEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The keyboard event payload to dispatch to <see cref="KeyUp"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectKeyUp(MacKeyEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        KeyUp?.Invoke(args);
    }

    /// <summary>
    /// Injects committed Unicode text input (equivalent to OS <c>WM_CHAR</c> / text commit).
    /// </summary>
    /// <param name="text">Committed Unicode text string (treated as empty when <see langword="null"/>).</param>
    /// <returns>The constructed <see cref="MacTextInputEventArgs"/> dispatched to <see cref="TextInput"/>.</returns>
    public MacTextInputEventArgs InjectTextInput(string text)
    {
        var args = new MacTextInputEventArgs(text ?? string.Empty);
        InjectTextInput(args);
        return args;
    }

    /// <summary>
    /// Injects committed Unicode text input using a pre-constructed <see cref="MacTextInputEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The text input event payload to dispatch to <see cref="TextInput"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectTextInput(MacTextInputEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        TextInput?.Invoke(args);
    }

    /// <summary>
    /// Injects an IME (CJK) pre-edit or committed composition event.
    /// </summary>
    /// <param name="compositionText">Composition string (or committed text when <paramref name="isCommitted"/> is <see langword="true"/>).</param>
    /// <param name="cursorIndex">Caret index within <paramref name="compositionText"/> (defaults to <c>0</c>).</param>
    /// <param name="isActive"><see langword="true"/> while an IME composition session is active (defaults to <see langword="true"/>).</param>
    /// <param name="isCommitted"><see langword="true"/> when <paramref name="compositionText"/> is finalized and committed (defaults to <see langword="false"/>).</param>
    /// <param name="clauses">Optional per-clause IME attribute spans.</param>
    /// <returns>The constructed <see cref="MacImeCompositionEventArgs"/> dispatched to <see cref="ImeComposition"/>.</returns>
    public MacImeCompositionEventArgs InjectImeComposition(
        string compositionText,
        int cursorIndex = 0,
        bool isActive = true,
        bool isCommitted = false,
        IReadOnlyList<MacImeClauseSpan>? clauses = null)
    {
        var args = new MacImeCompositionEventArgs(compositionText ?? string.Empty, cursorIndex, isActive, isCommitted)
        {
            Clauses = clauses ?? Array.Empty<MacImeClauseSpan>()
        };
        InjectImeComposition(args);
        return args;
    }

    /// <summary>
    /// Injects an IME composition event using a pre-constructed <see cref="MacImeCompositionEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The IME composition event payload to dispatch to <see cref="ImeComposition"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectImeComposition(MacImeCompositionEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        ImeComposition?.Invoke(args);
    }

    /// <summary>
    /// Injects an OS shell file drop event at <paramref name="position"/>.
    /// </summary>
    /// <param name="position">Drop location in window logical DIP coordinates.</param>
    /// <param name="files">Dropped file system paths.</param>
    /// <param name="modifiers">Active keyboard modifier keys (defaults to <see cref="MacKeyModifiers.None"/>).</param>
    /// <returns>The constructed <see cref="MacFileDropEventArgs"/> dispatched to <see cref="FilesDropped"/>.</returns>
    public MacFileDropEventArgs InjectFilesDropped(
        MacPoint position,
        IReadOnlyList<string> files,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        var args = new MacFileDropEventArgs(position, files, modifiers);
        InjectFilesDropped(args);
        return args;
    }

    /// <summary>
    /// Injects an OS shell file drop event using a pre-constructed <see cref="MacFileDropEventArgs"/> payload.
    /// </summary>
    /// <param name="args">The file drop event payload to dispatch to <see cref="FilesDropped"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectFilesDropped(MacFileDropEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        FilesDropped?.Invoke(args);
    }

    /// <summary>
    /// Updates <see cref="SystemThemeMode"/> and raises <see cref="SystemThemeChanged"/>.
    /// </summary>
    /// <param name="mode">The new simulated OS theme mode.</param>
    public void InjectSystemThemeChanged(MacThemeMode mode)
    {
        if (IsClosed)
            return;

        SystemThemeMode = mode;
        SystemThemeChanged?.Invoke(mode);
    }

    /// <summary>
    /// Injects an external OS drag-enter notification.
    /// </summary>
    /// <param name="args">The OS drag event payload to dispatch to <see cref="OsDragEntered"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectOsDragEnter(MacDragEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        OsDragEntered?.Invoke(args);
    }

    /// <summary>
    /// Injects an external OS drag-over notification.
    /// </summary>
    /// <param name="args">The OS drag event payload to dispatch to <see cref="OsDragOver"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectOsDragOver(MacDragEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        OsDragOver?.Invoke(args);
    }

    /// <summary>
    /// Injects an external OS drag-leave notification.
    /// </summary>
    public void InjectOsDragLeave()
    {
        if (IsClosed)
            return;

        OsDragLeft?.Invoke();
    }

    /// <summary>
    /// Injects an external OS drop completion notification.
    /// </summary>
    /// <param name="args">The OS drag event payload to dispatch to <see cref="OsDropped"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    public void InjectOsDrop(MacDragEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));
        if (IsClosed)
            return;

        OsDropped?.Invoke(args);
    }

    /// <inheritdoc />
    public void BeginWindowDrag()
    {
        if (IsClosed)
            return;

        WindowDragCount++;
    }

    /// <inheritdoc />
    public void SetCursor(MacCursorType cursor)
    {
        LastCursor = cursor;
    }

    /// <inheritdoc />
    public void Invalidate()
    {
        if (IsClosed)
            return;

        InvalidationCount++;
        _needsRender = true;
    }

    /// <inheritdoc />
    public void PlayMinimizeEffectPreview()
    {
        if (IsClosed)
            return;

        MinimizePreviewCount++;
    }

    /// <inheritdoc />
    public void PlayMaximizeEffectPreview()
    {
        if (IsClosed)
            return;

        MaximizePreviewCount++;
    }

    /// <inheritdoc />
    public void SetImeCaretRect(MacRect dipRect)
    {
        LastImeCaretRect = dipRect;
    }

    /// <inheritdoc />
    public void SetWindowIcon(MacImageSource? icon)
    {
        WindowIcon = icon;
    }

    /// <inheritdoc />
    public void SetBackdrop(MacWindowBackdropType backdrop)
    {
        Backdrop = backdrop;
    }

    /// <inheritdoc />
    public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0)
    {
        TaskbarProgressState = state;
        TaskbarProgressValue = double.IsNaN(progress) || double.IsInfinity(progress)
            ? 0.0
            : MathHelper.Clamp(progress, 0.0, 1.0);
    }

    /// <inheritdoc />
    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        _performanceMode = mode;
    }

    /// <inheritdoc />
    public void ApplyFrameRatePolicy(MacFrameRateLimitMode mode, int targetFps)
    {
        _frameRateMode = mode;
        _targetFps = MacPerformancePolicy.NormalizeTargetFps(targetFps);
    }

    /// <inheritdoc />
    public void PurgeIdleResources()
    {
        PurgeIdleResourcesCount++;
    }

    /// <inheritdoc />
    public void SetFrameDirtyRect(MacRect? dirtyDipRect)
    {
        LastPresentedDirtyRect = dirtyDipRect;
    }

    /// <inheritdoc />
    public void RefreshImeCompositionMode()
    {
        ImeCompositionRefreshCount++;
    }

    /// <inheritdoc />
    public void SetDarkTitleBarHint(bool isDark)
    {
        IsDarkTitleBarHint = isDark;
    }

    /// <inheritdoc />
    public void FlashWindow(MacWindowFlashMode mode = MacWindowFlashMode.UntilForeground, int count = 3)
    {
        if (IsClosed)
            return;

        LastFlashMode = mode;
        FlashCount++;
    }

    /// <inheritdoc />
    public void SetTaskbarOverlayIcon(MacImageSource? badgeIcon, string? description = null)
    {
        TaskbarOverlayIcon = badgeIcon;
        TaskbarOverlayDescription = description;
    }

    /// <inheritdoc />
    public MacThemeMode QueryCurrentSystemThemeMode() => SystemThemeMode;

    /// <inheritdoc />
    public MacDragDropEffects StartOsDrag(MacDataObject data, MacDragDropEffects allowedEffects)
    {
        if (IsClosed || data == null)
            return MacDragDropEffects.None;

        LastStartedOsDragData = data.Clone();
        return NextOsDragResult & allowedEffects;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        if (!_isClosed)
        {
            CompleteClose();
        }
    }

    private void CompleteClose()
    {
        _isClosed = true;
        _isVisible = false;
        _needsRender = false;

        if (_isActive)
        {
            _isActive = false;
            ActivationChanged?.Invoke(false);
        }

        Closed?.Invoke();
    }

    private void DispatchRenderFrame(IMacCanvas canvas, MacSize logicalSize, float dpiScale)
    {
        Action<IMacCanvas, MacSize, float>? handler = RenderFrame;
        if (handler != null)
        {
            handler.Invoke(canvas, logicalSize, dpiScale);
        }
        else if (_root != null)
        {
            _root.RenderToCanvas(canvas, logicalSize);
        }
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

    private static float SanitizeDimension(float value, float fallback)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            return fallback;

        return Math.Max(1f, value);
    }

    private static float SanitizeOpacity(float opacity)
    {
        if (float.IsNaN(opacity) || float.IsInfinity(opacity))
            return 1f;

        return MathHelper.Clamp(opacity, 0f, 1f);
    }
}

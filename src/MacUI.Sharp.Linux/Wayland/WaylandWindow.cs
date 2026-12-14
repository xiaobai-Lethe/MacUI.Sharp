using System.Diagnostics;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Interactive native Linux Wayland desktop window implementing <see cref="IPlatformWindow"/>,
/// <see cref="IPerformanceWindowCapability"/>, <see cref="IAdvancedWindowCapability"/>, and
/// <see cref="IWindowTitleBarThemeCapability"/> using <c>wl_compositor</c>, <c>wl_surface</c>,
/// <c>xdg_wm_base</c>, <c>xdg_surface</c>, <c>xdg_toplevel</c>, <c>wl_seat</c> (<c>wl_pointer</c> /
/// <c>wl_keyboard</c>), and either Wayland EGL (<see cref="RenderBackendType.WaylandEgl"/>) or
/// double-buffered <c>wl_shm</c> ARGB8888 (<see cref="RenderBackendType.WaylandShm"/>), with graceful
/// offline <see cref="RenderBackendType.Software"/> fallback for headless testing.
/// </summary>
public sealed class WaylandWindow :
    IPlatformWindow,
    IPerformanceWindowCapability,
    IAdvancedWindowCapability,
    IWindowTitleBarThemeCapability
{
    private const int InitialShmBufferCount = 2;
    private const int MaxShmBufferCount = 4;
    private const uint PointerButtonMaskLeft = 1u << 0;
    private const uint PointerButtonMaskRight = 1u << 1;
    private const uint PointerButtonMaskMiddle = 1u << 2;
    private const long DoubleClickMaxDelayMs = 400;
    private const float DoubleClickMaxDistanceDip = 5f;
    private const int XkbKeymapFormatTextV1 = 1;
    private const int XkbStateModsEffective = 8;

    private static readonly object s_eglDisplayLock = new();
    private static readonly Dictionary<IntPtr, int> s_eglDisplayRefCounts = new();

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void RegistryGlobalDelegate(IntPtr data, IntPtr registry, uint name, IntPtr ifaceName, uint version);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void RegistryGlobalRemoveDelegate(IntPtr data, IntPtr registry, uint name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ShmFormatDelegate(IntPtr data, IntPtr shm, uint format);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void BufferReleaseDelegate(IntPtr data, IntPtr buffer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XdgWmBasePingDelegate(IntPtr data, IntPtr wmBase, uint serial);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XdgSurfaceConfigureDelegate(IntPtr data, IntPtr xdgSurface, uint serial);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XdgToplevelConfigureDelegate(IntPtr data, IntPtr toplevel, int width, int height, IntPtr statesArray);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XdgToplevelCloseDelegate(IntPtr data, IntPtr toplevel);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SeatCapabilitiesDelegate(IntPtr data, IntPtr seat, uint capabilities);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SeatNameDelegate(IntPtr data, IntPtr seat, IntPtr name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerEnterDelegate(IntPtr data, IntPtr pointer, uint serial, IntPtr surface, int sx, int sy);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerLeaveDelegate(IntPtr data, IntPtr pointer, uint serial, IntPtr surface);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerMotionDelegate(IntPtr data, IntPtr pointer, uint time, int sx, int sy);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerButtonDelegate(IntPtr data, IntPtr pointer, uint serial, uint time, uint button, uint state);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerAxisDelegate(IntPtr data, IntPtr pointer, uint time, uint axis, int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerFrameDelegate(IntPtr data, IntPtr pointer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerAxisSourceDelegate(IntPtr data, IntPtr pointer, uint axisSource);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerAxisStopDelegate(IntPtr data, IntPtr pointer, uint time, uint axis);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerAxisDiscreteDelegate(IntPtr data, IntPtr pointer, uint axis, int discrete);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void KeyboardKeymapDelegate(IntPtr data, IntPtr keyboard, uint format, int fd, uint size);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void KeyboardEnterDelegate(IntPtr data, IntPtr keyboard, uint serial, IntPtr surface, IntPtr keysArray);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void KeyboardLeaveDelegate(IntPtr data, IntPtr keyboard, uint serial, IntPtr surface);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void KeyboardKeyDelegate(IntPtr data, IntPtr keyboard, uint serial, uint time, uint key, uint state);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void KeyboardModifiersDelegate(
        IntPtr data,
        IntPtr keyboard,
        uint serial,
        uint modsDepressed,
        uint modsLatched,
        uint modsLocked,
        uint group);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void KeyboardRepeatInfoDelegate(IntPtr data, IntPtr keyboard, int rate, int delay);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr EglGetPlatformDisplayExtDelegate(int platform, IntPtr nativeDisplay, IntPtr attribList);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GlGetStringDelegate(uint name);
#endif

    private sealed class ShmSlot
    {
        public int Fd = -1;
        public IntPtr MappedPtr;
        public int ByteSize;
        public int Width;
        public int Height;
        public int Stride;
        public IntPtr WlPool;
        public IntPtr WlBuffer;
#if NET8_0_OR_GREATER
        public WaylandWindow? Owner;
        public GCHandle SlotHandle;
#else
        public IntPtr ListenerTable;
        public BufferReleaseDelegate? ReleaseDelegate;
#endif
        public volatile bool Busy;
    }

    private readonly MacWindowOptions _windowOptions;
    private readonly MacPlatformOptions _platformOptions;
    private readonly bool _ownsDisplay;
    private readonly InMemoryClipboard _clipboard = new();
    private readonly LinuxAccessibilityBridge _accessibilityBridge;
    private readonly LinuxSystemThemeProvider _systemThemeProvider;
#if NET8_0_OR_GREATER
    private GCHandle _selfHandle;
#else
    private readonly List<Delegate> _pinnedDelegates = new();
    private readonly List<IntPtr> _allocatedListenerTables = new();
#endif
    private readonly List<ShmSlot> _shmSlots = new(MaxShmBufferCount);
    private bool _shmPresentDeferred;

    private SkiaSurfaceHost _surfaceHost;
    private bool _surfaceHostInitialized;
    private GRGlInterface? _glInterface;
    private IntPtr _display;
    private IntPtr _wlRegistry;
    private IntPtr _wlCompositor;
    private uint _wlCompositorVersion;
    private IntPtr _wlShm;
    private IntPtr _xdgWmBase;
    private IntPtr _wlSeat;
    private uint _wlSeatVersion;
    private IntPtr _wlPointer;
    private IntPtr _wlKeyboard;
    private IntPtr _wlSurface;
    private IntPtr _xdgSurface;
    private IntPtr _xdgToplevel;
    private IntPtr _wlEglWindow;
    private IntPtr _eglDisplay;
    private IntPtr _eglSurface;
    private IntPtr _eglContext;
    private bool _eglInitialized;
    private bool _shmArgb8888Supported = true;
    private bool _xdgConfigured;
    private bool _awaitingInitialConfigure;
    private int _pendingConfigureWidth;
    private int _pendingConfigureHeight;
    private bool _pendingConfigureMaximized;
    private bool _pendingConfigureFullscreen;
    private bool _pendingConfigureResizing;
    private bool _pendingConfigureActivated = true;
    private bool _hasPendingToplevelConfigure;

    private WaylandXkbHelper? _xkb;
    private bool _hasPointerFocus;
    private bool _hasKeyboardFocus;
    private uint _pressedPointerButtonsMask;
    private MacPointerButton _primaryPressedButton = MacPointerButton.None;
    private MacPoint _lastPointerPos;
    private uint _lastPointerButtonSerial;
    private long _lastClickTickMs;
    private MacPointerButton _lastClickButton;
    private MacPoint _lastClickPos;
    private int _clickCount;
    private float _pendingScrollX;
    private float _pendingScrollY;
    private bool _hasPendingScroll;
    private bool _hasDiscreteScrollX;
    private bool _hasDiscreteScrollY;
    private MacKeyModifiers _currentModifiers;
    private bool _leftShiftDown;
    private bool _rightShiftDown;
    private bool _leftCtrlDown;
    private bool _rightCtrlDown;
    private bool _leftAltDown;
    private bool _rightAltDown;
    private bool _leftMetaDown;
    private bool _rightMetaDown;

    private int _pixelWidth;
    private int _pixelHeight;
    private float _dpiScale;
    private int _bufferScale = 1;
    private MacPoint _position;
    private MacWindowState _windowState = MacWindowState.Normal;
    private bool _isActive = true;
    private string _title;
    private bool _isShown;
    private bool _isClosed;
    private bool _disposed;
    private bool _needsRender = true;
    private bool _topMost;
    private bool _showInTaskbar = true;
    private float _windowOpacity = 1f;
    private bool _clickThrough;
    private bool _canMinimize = true;
    private bool _canMaximize = true;
    private bool _isDarkTitleBarHint;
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
    /// connects to the default compositor via <see cref="WaylandNative.wl_display_connect"/> and binds
    /// interactive <c>wl_compositor</c>/<c>xdg_wm_base</c>/<c>wl_shm</c>/<c>wl_seat</c> surfaces;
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
        _position = _windowOptions.InitialPosition ?? MacPoint.Zero;
        _topMost = _windowOptions.TopMost;
        _showInTaskbar = _windowOptions.ShowInTaskbar;
        _windowOpacity = MathHelper.Clamp(_windowOptions.WindowOpacity, 0f, 1f);
        _clickThrough = _windowOptions.ClickThrough;
        _canMinimize = _windowOptions.CanMinimize;
        _canMaximize = _windowOptions.CanMaximize;

        MacWindowTransitionOptions transitions = _windowOptions.TransitionOptions ?? new MacWindowTransitionOptions();
        _minimizeEffect = transitions.MinimizeEffect;
        _minimizeEffectDurationMs = MathHelper.Clamp(transitions.DurationMs > 0 ? transitions.DurationMs : 360, 60, 3000);
        _maximizeEffect = transitions.MaximizeEffect;
        _maximizeEffectDurationMs = MathHelper.Clamp(transitions.MaximizeDurationMs > 0 ? transitions.MaximizeDurationMs : 280, 60, 3000);

        float queriedDpi = _platformOptions.EnablePerMonitorDpi ? WaylandNative.QueryWaylandDpiScale() : 1f;
        _bufferScale = ComputeBufferScale(queriedDpi);
        _dpiScale = _bufferScale;
        _pixelWidth = LogicalToAlignedPhysicalPixels(_windowOptions.Width);
        _pixelHeight = LogicalToAlignedPhysicalPixels(_windowOptions.Height);
        _performanceMode = _platformOptions.PerformanceMode;
        _frameRateMode = _platformOptions.FrameRateMode;
        _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(_platformOptions.TargetFps);

        for (int i = 0; i < InitialShmBufferCount; i++)
            _shmSlots.Add(new ShmSlot());

        if (PlatformInfo.IsLinux && _display != IntPtr.Zero)
        {
            TryBindWaylandProtocolObjects();
        }

        BackendDiagnostics = InitializeWaylandSurfaceBackend(out RenderBackendType selectedBackend, out string description, out SkiaSurfaceHost surfaceHost);
        ActiveBackend = selectedBackend;
        RendererDescription = description;
        _surfaceHost = surfaceHost;
        _surfaceHostInitialized = true;
        _surfaceHost.ApplyPerformanceMode(_performanceMode);

        _accessibilityBridge = new LinuxAccessibilityBridge(_wlSurface != IntPtr.Zero ? _wlSurface : _display);
        _systemThemeProvider = new LinuxSystemThemeProvider();

        if (_windowOptions.Icon != null)
            SetWindowIcon(_windowOptions.Icon);

        if (_windowOptions.Backdrop != MacWindowBackdropType.None)
            SetBackdrop(_windowOptions.Backdrop);

        if (_clickThrough && _wlSurface != IntPtr.Zero)
            ApplyWaylandClickThrough(true);

        if (_windowOptions.StartFullscreen)
            SetFullscreen(true);

        if (PlatformInfo.IsLinux && _display != IntPtr.Zero)
            _systemThemeProvider.StartWatching(DispatchSystemThemeChanged);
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
    public IntPtr NativeHandle => _wlSurface != IntPtr.Zero ? _wlSurface : _display;

    /// <summary>
    /// Gets a value indicating whether this window holds an active <c>wl_display</c> compositor connection.
    /// </summary>
    public bool IsConnected => PlatformInfo.IsLinux && _display != IntPtr.Zero && !_disposed;

    /// <summary>
    /// Gets a value indicating whether a live Wayland compositor surface (<c>wl_surface</c> +
    /// <c>xdg_surface</c> + <c>xdg_toplevel</c>) and presentation backend (<see cref="RenderBackendType.WaylandEgl"/>
    /// or <see cref="RenderBackendType.WaylandShm"/>) are actively bound.
    /// </summary>
    public bool IsInteractiveSurfaceBound =>
        IsConnected &&
        _wlSurface != IntPtr.Zero &&
        _xdgSurface != IntPtr.Zero &&
        _xdgToplevel != IntPtr.Zero &&
        (ActiveBackend == RenderBackendType.WaylandEgl || ActiveBackend == RenderBackendType.WaylandShm);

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
        set
        {
            _title = value ?? string.Empty;
            if (IsConnected && _xdgToplevel != IntPtr.Zero)
            {
                try
                {
                    WaylandNative.XdgToplevelSetTitle(_xdgToplevel, _title);
                    FlushWaylandDisplay();
                }
                catch
                {
                }
            }
        }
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

    /// <inheritdoc />
    public MacPoint Position
    {
        get => _position;
        set => _position = value;
    }

    /// <inheritdoc />
    public bool IsFullscreen => _windowState == MacWindowState.Fullscreen;

    /// <inheritdoc />
    public bool TopMost
    {
        get => _topMost;
        set => _topMost = value;
    }

    /// <inheritdoc />
    public bool ShowInTaskbar
    {
        get => _showInTaskbar;
        set => _showInTaskbar = value;
    }

    /// <inheritdoc />
    public float WindowOpacity
    {
        get => _windowOpacity;
        set => _windowOpacity = MathHelper.Clamp(value, 0f, 1f);
    }

    /// <inheritdoc />
    public bool ClickThrough
    {
        get => _clickThrough;
        set
        {
            if (_clickThrough == value)
                return;

            _clickThrough = value;
            ApplyWaylandClickThrough(value);
        }
    }

    /// <inheritdoc />
    public bool CanMinimize
    {
        get => _canMinimize;
        set => _canMinimize = value;
    }

    /// <inheritdoc />
    public bool CanMaximize
    {
        get => _canMaximize;
        set => _canMaximize = value;
    }

    /// <summary>Gets the last dark titlebar hint applied via <see cref="SetDarkTitleBarHint"/>.</summary>
    public bool IsDarkTitleBarHint => _isDarkTitleBarHint;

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
    internal bool CanRender => !_disposed && !_isClosed && _isShown && _pixelWidth > 0 && _pixelHeight > 0 &&
        (!IsInteractiveSurfaceBound || _xdgConfigured);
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
        if (IsConnected && _wlSurface != IntPtr.Zero && !_xdgConfigured)
        {
            RequestXdgConfigureSequence();
        }

        FlushWaylandDisplay();
        Invalidate();
    }

    /// <inheritdoc />
    public void Hide()
    {
        if (_disposed || _isClosed)
            return;

        _isShown = false;
        _hasPointerFocus = false;
        _hasKeyboardFocus = false;
        _shmPresentDeferred = false;
        ClearPressedPointerButtons();
        ClearPendingPointerScroll();
        ResetKeyboardModifiers();

        if (IsConnected && _wlSurface != IntPtr.Zero)
        {
            try
            {
                WaylandNative.SurfaceAttach(_wlSurface, IntPtr.Zero, 0, 0);
                WaylandNative.SurfaceCommit(_wlSurface);
                FlushWaylandDisplay();
            }
            catch
            {
            }

            // Unmapping an xdg_toplevel by attaching a null buffer resets xdg_surface configuration.
            // Reset configure flags so Show() performs the mandatory empty commit + configure/ack handshake
            // before attaching any new buffer (avoiding xdg_surface::unconfigured_buffer protocol kills).
            ResetXdgConfigureState();
        }
    }

    /// <inheritdoc />
    public void Activate()
    {
        if (_disposed || _isClosed)
            return;

        DispatchActivationChanged(true);
        Invalidate();
    }

    /// <inheritdoc />
    public void Restore()
    {
        if (_disposed || _isClosed)
            return;

        if (_windowState == MacWindowState.Fullscreen)
        {
            SetFullscreen(false);
        }
        else if (_windowState == MacWindowState.Maximized && IsConnected && _xdgToplevel != IntPtr.Zero)
        {
            try { WaylandNative.XdgToplevelUnsetMaximized(_xdgToplevel); } catch { }
        }

        _windowState = MacWindowState.Normal;
        _isShown = true;
        if (IsConnected && _wlSurface != IntPtr.Zero && !_xdgConfigured)
        {
            RequestXdgConfigureSequence();
        }

        FlushWaylandDisplay();
        Invalidate();
    }

    /// <inheritdoc />
    public void Resize(double logicalWidth, double logicalHeight)
    {
        if (_disposed || _isClosed)
            return;

        double safeLogicalW = Math.Max(1.0, double.IsNaN(logicalWidth) || double.IsInfinity(logicalWidth) ? _windowOptions.Width : logicalWidth);
        double safeLogicalH = Math.Max(1.0, double.IsNaN(logicalHeight) || double.IsInfinity(logicalHeight) ? _windowOptions.Height : logicalHeight);

        int logicalW = Math.Max(1, (int)Math.Round(safeLogicalW));
        int logicalH = Math.Max(1, (int)Math.Round(safeLogicalH));
        int physW = LogicalToAlignedPhysicalPixels(logicalW);
        int physH = LogicalToAlignedPhysicalPixels(logicalH);

        if (IsConnected && _xdgSurface != IntPtr.Zero)
        {
            try
            {
                WaylandNative.XdgSurfaceSetWindowGeometry(
                    _xdgSurface,
                    0,
                    0,
                    logicalW,
                    logicalH);
                FlushWaylandDisplay();
            }
            catch
            {
            }
        }

        DispatchResized(physW, physH);
    }

    /// <inheritdoc />
    public void SetFullscreen(bool fullscreen)
    {
        if (_disposed || _isClosed)
            return;

        if (IsConnected && _xdgToplevel != IntPtr.Zero)
        {
            try
            {
                if (fullscreen)
                    WaylandNative.XdgToplevelSetFullscreen(_xdgToplevel, IntPtr.Zero);
                else
                    WaylandNative.XdgToplevelUnsetFullscreen(_xdgToplevel);
                FlushWaylandDisplay();
            }
            catch
            {
            }
        }

        _windowState = fullscreen ? MacWindowState.Fullscreen : MacWindowState.Normal;
        Invalidate();
    }

    /// <inheritdoc />
    public MacThemeMode QueryCurrentSystemThemeMode()
    {
        return _systemThemeProvider.DetectSystemThemeMode();
    }

    /// <inheritdoc />
    public void SetDarkTitleBarHint(bool isDark)
    {
        _isDarkTitleBarHint = isDark;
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
        if (_disposed || _isClosed || !_canMinimize)
            return;

        if (IsConnected && _xdgToplevel != IntPtr.Zero)
        {
            try { WaylandNative.XdgToplevelSetMinimized(_xdgToplevel); } catch { }
        }

        _windowState = MacWindowState.Minimized;
        ClearScheduledWakeDeadline();
        PurgeIdleResources();
        FlushWaylandDisplay();
    }

    /// <inheritdoc />
    public void ToggleMaximize()
    {
        if (_disposed || _isClosed || !_windowOptions.Resizable || !_canMaximize)
            return;

        bool targetMaximized = _windowState != MacWindowState.Maximized;
        if (IsConnected && _xdgToplevel != IntPtr.Zero)
        {
            try
            {
                if (targetMaximized)
                    WaylandNative.XdgToplevelSetMaximized(_xdgToplevel);
                else
                    WaylandNative.XdgToplevelUnsetMaximized(_xdgToplevel);
            }
            catch
            {
            }
        }

        _windowState = targetMaximized ? MacWindowState.Maximized : MacWindowState.Normal;
        FlushWaylandDisplay();
        Invalidate();
    }

    /// <inheritdoc />
    public void BeginWindowDrag()
    {
        if (_disposed || _isClosed)
            return;

        if (IsConnected && _xdgToplevel != IntPtr.Zero && _wlSeat != IntPtr.Zero && _lastPointerButtonSerial != 0u)
        {
            try
            {
                ClearPressedPointerButtons();
                WaylandNative.XdgToplevelMove(_xdgToplevel, _wlSeat, _lastPointerButtonSerial);
            }
            catch
            {
            }
        }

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
        _scheduledWakeDeadlineMs = double.NaN;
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
        bool vsync = MacPerformancePolicy.ShouldEnableVSync(_performanceMode, _frameRateMode, _configuredTargetFps, 60);
        if (_eglInitialized && _eglDisplay != IntPtr.Zero && _eglSurface != IntPtr.Zero && _eglContext != IntPtr.Zero)
        {
            try
            {
                if (X11Native.eglMakeCurrent(_eglDisplay, _eglSurface, _eglSurface, _eglContext) != 0)
                    X11Native.eglSwapInterval(_eglDisplay, vsync ? 1 : 0);
            }
            catch
            {
            }
        }
    }

    /// <inheritdoc />
    public void PurgeIdleResources()
    {
        if (_disposed)
            return;

        if (_eglInitialized && _eglDisplay != IntPtr.Zero && _eglSurface != IntPtr.Zero && _eglContext != IntPtr.Zero)
        {
            try
            {
                if (X11Native.eglMakeCurrent(_eglDisplay, _eglSurface, _eglSurface, _eglContext) != 0)
                    _surfaceHost.PurgeIdleResources();
            }
            catch
            {
            }

            return;
        }

        _surfaceHost.PurgeIdleResources();
    }

    /// <summary>
    /// Renders a single frame into the backing Wayland EGL or ARGB8888 SHM <see cref="SkiaSurfaceHost"/>
    /// and presents it to the Wayland compositor.
    /// </summary>
    public void RenderNow()
    {
        if (_disposed || _isClosed || !_isShown || _pixelWidth <= 0 || _pixelHeight <= 0)
            return;

        if (IsInteractiveSurfaceBound && !_xdgConfigured)
        {
            // Never attach/swap a buffer before xdg_surface::configure + ack_configure completes;
            // keep dirty so rendering starts immediately once the compositor configures the surface.
            _needsRender = true;
            return;
        }

        _needsRender = false;
        _scheduledWakeDeadlineMs = double.NaN;

        if (ActiveBackend == RenderBackendType.WaylandEgl && _eglInitialized)
        {
            RenderEglFrame();
            return;
        }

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

        if (ActiveBackend == RenderBackendType.WaylandShm && IsConnected && _wlSurface != IntPtr.Zero && _xdgConfigured)
        {
            PresentShmFrame();
        }
        else
        {
            FlushWaylandDisplay();
        }
    }

    /// <summary>
    /// Copies the latest rendered frame pixels in tightly-packed premultiplied BGRA8888 format.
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

        int safeW = AlignToBufferScale(physicalPixelWidth, _bufferScale);
        int safeH = AlignToBufferScale(physicalPixelHeight, _bufferScale);
        if (safeW == _pixelWidth && safeH == _pixelHeight)
            return;

        _pixelWidth = safeW;
        _pixelHeight = safeH;

        if (_eglInitialized && _wlEglWindow != IntPtr.Zero)
        {
            try
            {
                WaylandNative.wl_egl_window_resize(_wlEglWindow, safeW, safeH, 0, 0);
                if (X11Native.eglMakeCurrent(_eglDisplay, _eglSurface, _eglSurface, _eglContext) != 0)
                    _surfaceHost.Resize(safeW, safeH, 0);
            }
            catch
            {
            }
        }
        else
        {
            _surfaceHost.Resize(safeW, safeH, 0);
        }

        Resized?.Invoke(ClientSize);
        Invalidate();
    }

    /// <summary>Handles a Wayland output scale change.</summary>
    public void DispatchDpiChanged(float dpiScale)
    {
        if (_disposed || float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0.25f)
            return;

        float clamped = MathHelper.Clamp(dpiScale, 0.5f, 4.0f);
        int nextBufferScale = (_wlCompositor != IntPtr.Zero && _wlCompositorVersion < 3u)
            ? 1
            : ComputeBufferScale(clamped);
        float nextDpiScale = nextBufferScale;
        if (nextBufferScale == _bufferScale && Math.Abs(_dpiScale - nextDpiScale) <= 0.01f)
            return;

        int previousScale = Math.Max(1, _bufferScale);
        int logicalW = Math.Max(1, (int)Math.Round(_pixelWidth / (double)previousScale));
        int logicalH = Math.Max(1, (int)Math.Round(_pixelHeight / (double)previousScale));

        _bufferScale = nextBufferScale;
        _dpiScale = nextDpiScale;

        if (IsConnected && _wlSurface != IntPtr.Zero && _wlCompositorVersion >= 3u)
        {
            try { WaylandNative.SurfaceSetBufferScale(_wlSurface, _bufferScale); } catch { }
        }

        int alignedW = LogicalToAlignedPhysicalPixels(logicalW);
        int alignedH = LogicalToAlignedPhysicalPixels(logicalH);
        if (alignedW != _pixelWidth || alignedH != _pixelHeight)
        {
            _pixelWidth = alignedW;
            _pixelHeight = alignedH;

            if (_surfaceHostInitialized)
            {
                if (_eglInitialized && _wlEglWindow != IntPtr.Zero)
                {
                    try
                    {
                        WaylandNative.wl_egl_window_resize(_wlEglWindow, alignedW, alignedH, 0, 0);
                        if (X11Native.eglMakeCurrent(_eglDisplay, _eglSurface, _eglSurface, _eglContext) != 0)
                            _surfaceHost.Resize(alignedW, alignedH, 0);
                    }
                    catch
                    {
                    }
                }
                else
                {
                    _surfaceHost.Resize(alignedW, alignedH, 0);
                }
            }
        }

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

        // 1. Dispose Skia + EGL resources before destroying wl_surface.
        if (_eglInitialized)
        {
            bool madeCurrent = false;
            try
            {
                madeCurrent = _eglDisplay != IntPtr.Zero && _eglSurface != IntPtr.Zero && _eglContext != IntPtr.Zero &&
                    X11Native.eglMakeCurrent(_eglDisplay, _eglSurface, _eglSurface, _eglContext) != 0;
            }
            catch
            {
                madeCurrent = false;
            }

            if (!madeCurrent)
                _surfaceHost.AbandonGpuContext();

            _surfaceHost.Dispose();
            _glInterface?.Dispose();
            _glInterface = null;

            if (_eglDisplay != IntPtr.Zero)
            {
                try { X11Native.eglMakeCurrent(_eglDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } catch { }
                if (_eglContext != IntPtr.Zero)
                    try { X11Native.eglDestroyContext(_eglDisplay, _eglContext); } catch { }
                if (_eglSurface != IntPtr.Zero)
                    try { X11Native.eglDestroySurface(_eglDisplay, _eglSurface); } catch { }
                ReleaseEglDisplay(_eglDisplay);
            }

            if (_wlEglWindow != IntPtr.Zero)
                try { WaylandNative.wl_egl_window_destroy(_wlEglWindow); } catch { }

            _eglDisplay = IntPtr.Zero;
            _eglSurface = IntPtr.Zero;
            _eglContext = IntPtr.Zero;
            _wlEglWindow = IntPtr.Zero;
            _eglInitialized = false;
        }
        else
        {
            _surfaceHost.Dispose();
        }

        // 2. Release SHM buffers and pools.
        for (int i = 0; i < _shmSlots.Count; i++)
            DestroyShmSlot(_shmSlots[i]);
        _shmSlots.Clear();

        // 3. Destroy Wayland protocol proxies in strict reverse dependency order.
        if (PlatformInfo.IsLinux && _display != IntPtr.Zero)
        {
            if (_xdgToplevel != IntPtr.Zero) { try { WaylandNative.XdgToplevelDestroy(_xdgToplevel); } catch { } _xdgToplevel = IntPtr.Zero; }
            if (_xdgSurface != IntPtr.Zero) { try { WaylandNative.XdgSurfaceDestroy(_xdgSurface); } catch { } _xdgSurface = IntPtr.Zero; }
            if (_wlSurface != IntPtr.Zero) { try { WaylandNative.SurfaceDestroy(_wlSurface); } catch { } _wlSurface = IntPtr.Zero; }
            if (_wlPointer != IntPtr.Zero) { try { WaylandNative.PointerRelease(_wlPointer, _wlSeatVersion); } catch { } _wlPointer = IntPtr.Zero; }
            if (_wlKeyboard != IntPtr.Zero) { try { WaylandNative.KeyboardRelease(_wlKeyboard, _wlSeatVersion); } catch { } _wlKeyboard = IntPtr.Zero; }
            if (_wlSeat != IntPtr.Zero) { try { WaylandNative.SeatRelease(_wlSeat, _wlSeatVersion); } catch { } _wlSeat = IntPtr.Zero; }
            if (_xdgWmBase != IntPtr.Zero) { try { WaylandNative.XdgWmBaseDestroy(_xdgWmBase); } catch { } _xdgWmBase = IntPtr.Zero; }
            if (_wlShm != IntPtr.Zero) { try { WaylandNative.wl_proxy_destroy(_wlShm); } catch { } _wlShm = IntPtr.Zero; }
            if (_wlCompositor != IntPtr.Zero) { try { WaylandNative.wl_proxy_destroy(_wlCompositor); } catch { } _wlCompositor = IntPtr.Zero; }
            if (_wlRegistry != IntPtr.Zero) { try { WaylandNative.wl_proxy_destroy(_wlRegistry); } catch { } _wlRegistry = IntPtr.Zero; }

            try { WaylandNative.wl_display_flush(_display); } catch { }
        }

#if NET8_0_OR_GREATER
        // 4. Release self GCHandle ONLY after all proxies are destroyed.
        if (_selfHandle.IsAllocated)
        {
            _selfHandle.Free();
            _selfHandle = default;
        }
#else
        // 4. Free listener function-pointer tables ONLY after all proxies are destroyed.
        for (int i = 0; i < _allocatedListenerTables.Count; i++)
        {
            IntPtr ptr = _allocatedListenerTables[i];
            if (ptr != IntPtr.Zero)
                Marshal.FreeHGlobal(ptr);
        }
        _allocatedListenerTables.Clear();
        _pinnedDelegates.Clear();
#endif

        _xkb?.Dispose();
        _xkb = null;

        if (_ownsDisplay && PlatformInfo.IsLinux && _display != IntPtr.Zero)
        {
            try { WaylandNative.wl_display_disconnect(_display); } catch { }
            _display = IntPtr.Zero;
        }
    }

    // -------------------------------------------------------------------------
    // Wayland Protocol Binding & Listeners
    // -------------------------------------------------------------------------

    private void TryBindWaylandProtocolObjects()
    {
        try
        {
            _wlRegistry = WaylandNative.DisplayGetRegistry(_display);
            if (_wlRegistry == IntPtr.Zero)
                return;

#if NET8_0_OR_GREATER
            AttachNativeListener(_wlRegistry, NativeListenerTables.Instance.Registry);
#else
            var onGlobal = new RegistryGlobalDelegate(OnRegistryGlobal);
            var onGlobalRemove = new RegistryGlobalRemoveDelegate(OnRegistryGlobalRemove);
            AttachListenerTable(
                _wlRegistry,
                PinCallback(onGlobal, Marshal.GetFunctionPointerForDelegate<RegistryGlobalDelegate>(onGlobal)),
                PinCallback(onGlobalRemove, Marshal.GetFunctionPointerForDelegate<RegistryGlobalRemoveDelegate>(onGlobalRemove)));
#endif

            if (WaylandNative.wl_display_roundtrip(_display) < 0)
                return;

            // Second roundtrip delivers wl_shm::format and wl_seat::capabilities events.
            if (WaylandNative.wl_display_roundtrip(_display) < 0)
                return;

            if (_wlCompositor == IntPtr.Zero || _xdgWmBase == IntPtr.Zero)
                return;

            _wlSurface = WaylandNative.CompositorCreateSurface(_wlCompositor);
            if (_wlSurface == IntPtr.Zero)
                return;

            if (_wlCompositorVersion >= 3u)
            {
                if (_bufferScale > 1)
                    WaylandNative.SurfaceSetBufferScale(_wlSurface, _bufferScale);
            }
            else if (_bufferScale != 1)
            {
                // Legacy wl_compositor v1/v2 does not support wl_surface::set_buffer_scale; keep 1x scale.
                int logicalW = Math.Max(1, _pixelWidth / Math.Max(1, _bufferScale));
                int logicalH = Math.Max(1, _pixelHeight / Math.Max(1, _bufferScale));
                _bufferScale = 1;
                _dpiScale = 1f;
                _pixelWidth = logicalW;
                _pixelHeight = logicalH;
            }

            _xdgSurface = WaylandNative.XdgWmBaseGetXdgSurface(_xdgWmBase, _wlSurface);
            if (_xdgSurface == IntPtr.Zero)
                return;

#if NET8_0_OR_GREATER
            AttachNativeListener(_xdgSurface, NativeListenerTables.Instance.XdgSurface);
#else
            var onXdgSurfaceConfigure = new XdgSurfaceConfigureDelegate(OnXdgSurfaceConfigure);
            AttachListenerTable(
                _xdgSurface,
                PinCallback(onXdgSurfaceConfigure, Marshal.GetFunctionPointerForDelegate<XdgSurfaceConfigureDelegate>(onXdgSurfaceConfigure)));
#endif

            _xdgToplevel = WaylandNative.XdgSurfaceGetToplevel(_xdgSurface);
            if (_xdgToplevel == IntPtr.Zero)
                return;

#if NET8_0_OR_GREATER
            AttachNativeListener(_xdgToplevel, NativeListenerTables.Instance.XdgToplevel);
#else
            var onToplevelConfigure = new XdgToplevelConfigureDelegate(OnXdgToplevelConfigure);
            var onToplevelClose = new XdgToplevelCloseDelegate(OnXdgToplevelClose);
            AttachListenerTable(
                _xdgToplevel,
                PinCallback(onToplevelConfigure, Marshal.GetFunctionPointerForDelegate<XdgToplevelConfigureDelegate>(onToplevelConfigure)),
                PinCallback(onToplevelClose, Marshal.GetFunctionPointerForDelegate<XdgToplevelCloseDelegate>(onToplevelClose)));
#endif

            ApplyXdgToplevelMetadata();

            // Initial empty commit requests the mandatory initial xdg_surface::configure sequence.
            _awaitingInitialConfigure = true;
            WaylandNative.SurfaceCommit(_wlSurface);
            WaylandNative.wl_display_roundtrip(_display);
        }
        catch
        {
            // Keep constructor non-throwing; backend selection will honestly report failure and fall back cleanly.
        }
    }

    private void OnRegistryGlobal(IntPtr data, IntPtr registry, uint name, IntPtr ifaceNamePtr, uint version)
    {
        try
        {
            if (_disposed || ifaceNamePtr == IntPtr.Zero)
                return;

            string ifaceName = DecodeUtf8(ifaceNamePtr);
            WaylandNative.WaylandProtocolInterfaces ifaces = WaylandNative.ProtocolInterfaces;

            if (string.Equals(ifaceName, "wl_compositor", StringComparison.Ordinal) && _wlCompositor == IntPtr.Zero)
            {
                uint bindVer = Math.Min(version, 4u);
                _wlCompositor = WaylandNative.RegistryBind(registry, name, ifaces.WlCompositor, bindVer);
                _wlCompositorVersion = bindVer;
            }
            else if (string.Equals(ifaceName, "wl_shm", StringComparison.Ordinal) && _wlShm == IntPtr.Zero)
            {
                _wlShm = WaylandNative.RegistryBind(registry, name, ifaces.WlShm, 1u);
                if (_wlShm != IntPtr.Zero)
                {
#if NET8_0_OR_GREATER
                    AttachNativeListener(_wlShm, NativeListenerTables.Instance.Shm);
#else
                    var onShmFormat = new ShmFormatDelegate(OnShmFormat);
                    AttachListenerTable(
                        _wlShm,
                        PinCallback(onShmFormat, Marshal.GetFunctionPointerForDelegate<ShmFormatDelegate>(onShmFormat)));
#endif
                }
            }
            else if (string.Equals(ifaceName, "xdg_wm_base", StringComparison.Ordinal) && _xdgWmBase == IntPtr.Zero)
            {
                uint bindVer = Math.Min(version, 2u);
                _xdgWmBase = WaylandNative.RegistryBind(registry, name, ifaces.XdgWmBase, bindVer);
                if (_xdgWmBase != IntPtr.Zero)
                {
#if NET8_0_OR_GREATER
                    AttachNativeListener(_xdgWmBase, NativeListenerTables.Instance.XdgWmBase);
#else
                    var onPing = new XdgWmBasePingDelegate(OnXdgWmBasePing);
                    AttachListenerTable(
                        _xdgWmBase,
                        PinCallback(onPing, Marshal.GetFunctionPointerForDelegate<XdgWmBasePingDelegate>(onPing)));
#endif
                }
            }
            else if (string.Equals(ifaceName, "wl_seat", StringComparison.Ordinal) && _wlSeat == IntPtr.Zero)
            {
                uint bindVer = Math.Min(version, 5u);
                _wlSeat = WaylandNative.RegistryBind(registry, name, ifaces.WlSeat, bindVer);
                _wlSeatVersion = bindVer;
                if (_wlSeat != IntPtr.Zero)
                {
#if NET8_0_OR_GREATER
                    AttachNativeListener(_wlSeat, NativeListenerTables.Instance.Seat);
#else
                    var onCaps = new SeatCapabilitiesDelegate(OnSeatCapabilities);
                    var onName = new SeatNameDelegate(OnSeatName);
                    AttachListenerTable(
                        _wlSeat,
                        PinCallback(onCaps, Marshal.GetFunctionPointerForDelegate<SeatCapabilitiesDelegate>(onCaps)),
                        PinCallback(onName, Marshal.GetFunctionPointerForDelegate<SeatNameDelegate>(onName)));
#endif
                }
            }
        }
        catch
        {
        }
    }

    private void OnRegistryGlobalRemove(IntPtr data, IntPtr registry, uint name)
    {
        // Globals removed dynamically are safely tolerated.
    }

    private void OnShmFormat(IntPtr data, IntPtr shm, uint format)
    {
        if (format == WaylandNative.WL_SHM_FORMAT_ARGB8888)
            _shmArgb8888Supported = true;
    }

    private void OnXdgWmBasePing(IntPtr data, IntPtr wmBase, uint serial)
    {
        try
        {
            if (!_disposed && wmBase != IntPtr.Zero)
            {
                WaylandNative.XdgWmBasePong(wmBase, serial);
                WaylandNative.wl_display_flush(_display);
            }
        }
        catch
        {
        }
    }

    private unsafe void OnXdgToplevelConfigure(IntPtr data, IntPtr toplevel, int width, int height, IntPtr statesArrayPtr)
    {
        try
        {
            if (_disposed)
                return;

            _pendingConfigureWidth = width;
            _pendingConfigureHeight = height;
            _pendingConfigureMaximized = false;
            _pendingConfigureFullscreen = false;
            _pendingConfigureResizing = false;
            _pendingConfigureActivated = false;

            if (statesArrayPtr != IntPtr.Zero)
            {
                WaylandNative.wl_array arr = *(WaylandNative.wl_array*)statesArrayPtr;
                ulong byteSize = arr.size.ToUInt64();
                if (arr.data != IntPtr.Zero && byteSize >= 4UL)
                {
                    int count = (int)Math.Min(64UL, byteSize / 4UL);
                    uint* states = (uint*)arr.data;
                    for (int i = 0; i < count; i++)
                    {
                        uint st = states[i];
                        if (st == WaylandNative.XDG_TOPLEVEL_STATE_MAXIMIZED)
                            _pendingConfigureMaximized = true;
                        else if (st == WaylandNative.XDG_TOPLEVEL_STATE_FULLSCREEN)
                            _pendingConfigureFullscreen = true;
                        else if (st == WaylandNative.XDG_TOPLEVEL_STATE_RESIZING)
                            _pendingConfigureResizing = true;
                        else if (st == WaylandNative.XDG_TOPLEVEL_STATE_ACTIVATED)
                            _pendingConfigureActivated = true;
                    }
                }
            }

            _hasPendingToplevelConfigure = true;
        }
        catch
        {
        }
    }

    private void OnXdgToplevelClose(IntPtr data, IntPtr toplevel)
    {
        try
        {
            if (!_disposed)
                RequestClose(MacWindowCloseReason.User);
        }
        catch
        {
        }
    }

    private void OnXdgSurfaceConfigure(IntPtr data, IntPtr xdgSurface, uint serial)
    {
        try
        {
            if (_disposed || xdgSurface == IntPtr.Zero)
                return;

            WaylandNative.XdgSurfaceAckConfigure(xdgSurface, serial);
            _xdgConfigured = true;
            _awaitingInitialConfigure = false;

            if (_hasPendingToplevelConfigure)
            {
                _hasPendingToplevelConfigure = false;

                bool hasConfiguredSize = _pendingConfigureWidth > 0 && _pendingConfigureHeight > 0;
                int configuredPhysW = hasConfiguredSize ? LogicalToAlignedPhysicalPixels(_pendingConfigureWidth) : _pixelWidth;
                int configuredPhysH = hasConfiguredSize ? LogicalToAlignedPhysicalPixels(_pendingConfigureHeight) : _pixelHeight;
                bool hasSizeChange = hasConfiguredSize && (configuredPhysW != _pixelWidth || configuredPhysH != _pixelHeight);
                bool hasInteractiveResize = _pendingConfigureResizing && hasConfiguredSize;

                MacWindowState nextState = _pendingConfigureFullscreen
                    ? MacWindowState.Fullscreen
                    : (_pendingConfigureMaximized ? MacWindowState.Maximized : MacWindowState.Normal);

                // xdg-shell has no explicit unminimize event; exit MacWindowState.Minimized whenever
                // the compositor activates, maximizes, fullscreens, interactively resizes, or changes size.
                bool shouldExitMinimized =
                    _pendingConfigureActivated ||
                    _pendingConfigureMaximized ||
                    _pendingConfigureFullscreen ||
                    hasInteractiveResize ||
                    hasSizeChange;

                if (_windowState != MacWindowState.Minimized || shouldExitMinimized)
                    _windowState = nextState;

                if (hasConfiguredSize)
                {
                    if (_surfaceHostInitialized)
                        DispatchResized(configuredPhysW, configuredPhysH);
                    else
                    {
                        _pixelWidth = configuredPhysW;
                        _pixelHeight = configuredPhysH;
                    }
                }

                DispatchActivationChanged(_pendingConfigureActivated);
            }

            Invalidate();
            FlushWaylandDisplay();
        }
        catch
        {
        }
    }

    private void OnSeatCapabilities(IntPtr data, IntPtr seat, uint capabilities)
    {
        try
        {
            if (_disposed || seat == IntPtr.Zero)
                return;

            bool hasPointer = (capabilities & WaylandNative.WL_SEAT_CAPABILITY_POINTER) != 0u;
            if (hasPointer && _wlPointer == IntPtr.Zero)
            {
                _wlPointer = WaylandNative.SeatGetPointer(seat);
                if (_wlPointer != IntPtr.Zero)
                {
#if NET8_0_OR_GREATER
                    AttachNativeListener(_wlPointer, NativeListenerTables.Instance.Pointer);
#else
                    var onEnter = new PointerEnterDelegate(OnPointerEnter);
                    var onLeave = new PointerLeaveDelegate(OnPointerLeave);
                    var onMotion = new PointerMotionDelegate(OnPointerMotion);
                    var onButton = new PointerButtonDelegate(OnPointerButton);
                    var onAxis = new PointerAxisDelegate(OnPointerAxis);
                    var onFrame = new PointerFrameDelegate(OnPointerFrame);
                    var onAxisSource = new PointerAxisSourceDelegate(OnPointerAxisSource);
                    var onAxisStop = new PointerAxisStopDelegate(OnPointerAxisStop);
                    var onAxisDiscrete = new PointerAxisDiscreteDelegate(OnPointerAxisDiscrete);

                    AttachListenerTable(
                        _wlPointer,
                        PinCallback(onEnter, Marshal.GetFunctionPointerForDelegate<PointerEnterDelegate>(onEnter)),
                        PinCallback(onLeave, Marshal.GetFunctionPointerForDelegate<PointerLeaveDelegate>(onLeave)),
                        PinCallback(onMotion, Marshal.GetFunctionPointerForDelegate<PointerMotionDelegate>(onMotion)),
                        PinCallback(onButton, Marshal.GetFunctionPointerForDelegate<PointerButtonDelegate>(onButton)),
                        PinCallback(onAxis, Marshal.GetFunctionPointerForDelegate<PointerAxisDelegate>(onAxis)),
                        PinCallback(onFrame, Marshal.GetFunctionPointerForDelegate<PointerFrameDelegate>(onFrame)),
                        PinCallback(onAxisSource, Marshal.GetFunctionPointerForDelegate<PointerAxisSourceDelegate>(onAxisSource)),
                        PinCallback(onAxisStop, Marshal.GetFunctionPointerForDelegate<PointerAxisStopDelegate>(onAxisStop)),
                        PinCallback(onAxisDiscrete, Marshal.GetFunctionPointerForDelegate<PointerAxisDiscreteDelegate>(onAxisDiscrete)));
#endif
                }
            }
            else if (!hasPointer && _wlPointer != IntPtr.Zero)
            {
                _hasPointerFocus = false;
                ClearPressedPointerButtons();
                ClearPendingPointerScroll();
                WaylandNative.PointerRelease(_wlPointer, _wlSeatVersion);
                _wlPointer = IntPtr.Zero;
            }

            bool hasKeyboard = (capabilities & WaylandNative.WL_SEAT_CAPABILITY_KEYBOARD) != 0u;
            if (hasKeyboard && _wlKeyboard == IntPtr.Zero)
            {
                _wlKeyboard = WaylandNative.SeatGetKeyboard(seat);
                if (_wlKeyboard != IntPtr.Zero)
                {
#if NET8_0_OR_GREATER
                    AttachNativeListener(_wlKeyboard, NativeListenerTables.Instance.Keyboard);
#else
                    var onKeymap = new KeyboardKeymapDelegate(OnKeyboardKeymap);
                    var onKbEnter = new KeyboardEnterDelegate(OnKeyboardEnter);
                    var onKbLeave = new KeyboardLeaveDelegate(OnKeyboardLeave);
                    var onKbKey = new KeyboardKeyDelegate(OnKeyboardKey);
                    var onKbMods = new KeyboardModifiersDelegate(OnKeyboardModifiers);
                    var onRepeat = new KeyboardRepeatInfoDelegate(OnKeyboardRepeatInfo);

                    AttachListenerTable(
                        _wlKeyboard,
                        PinCallback(onKeymap, Marshal.GetFunctionPointerForDelegate<KeyboardKeymapDelegate>(onKeymap)),
                        PinCallback(onKbEnter, Marshal.GetFunctionPointerForDelegate<KeyboardEnterDelegate>(onKbEnter)),
                        PinCallback(onKbLeave, Marshal.GetFunctionPointerForDelegate<KeyboardLeaveDelegate>(onKbLeave)),
                        PinCallback(onKbKey, Marshal.GetFunctionPointerForDelegate<KeyboardKeyDelegate>(onKbKey)),
                        PinCallback(onKbMods, Marshal.GetFunctionPointerForDelegate<KeyboardModifiersDelegate>(onKbMods)),
                        PinCallback(onRepeat, Marshal.GetFunctionPointerForDelegate<KeyboardRepeatInfoDelegate>(onRepeat)));
#endif
                }
            }
            else if (!hasKeyboard && _wlKeyboard != IntPtr.Zero)
            {
                _hasKeyboardFocus = false;
                ResetKeyboardModifiers();
                WaylandNative.KeyboardRelease(_wlKeyboard, _wlSeatVersion);
                _wlKeyboard = IntPtr.Zero;
            }
        }
        catch
        {
        }
    }

    private void OnSeatName(IntPtr data, IntPtr seat, IntPtr namePtr)
    {
        // Informational seat name.
    }

    private void OnPointerEnter(IntPtr data, IntPtr pointer, uint serial, IntPtr surface, int sx, int sy)
    {
        try
        {
            if (_disposed)
                return;

            if (surface == IntPtr.Zero || surface != _wlSurface)
            {
                if (_hasPointerFocus)
                {
                    _hasPointerFocus = false;
                    ClearPressedPointerButtons();
                    ClearPendingPointerScroll();
                    DispatchPointerExited();
                }

                return;
            }

            _hasPointerFocus = true;
            if (_windowState == MacWindowState.Minimized)
            {
                _windowState = MacWindowState.Normal;
                Invalidate();
            }

            _lastPointerPos = new MacPoint(sx / 256f, sy / 256f);
            DispatchPointerMoved(new MacPointerEventArgs(_lastPointerPos, ResolveActivePointerButton(), _currentModifiers));
        }
        catch
        {
        }
    }

    private void OnPointerLeave(IntPtr data, IntPtr pointer, uint serial, IntPtr surface)
    {
        try
        {
            if (_disposed || surface == IntPtr.Zero || surface != _wlSurface)
                return;

            _hasPointerFocus = false;
            ClearPressedPointerButtons();
            ClearPendingPointerScroll();
            DispatchPointerExited();
        }
        catch
        {
        }
    }

    private void OnPointerMotion(IntPtr data, IntPtr pointer, uint time, int sx, int sy)
    {
        try
        {
            if (_disposed || !_hasPointerFocus)
                return;

            _lastPointerPos = new MacPoint(sx / 256f, sy / 256f);
            DispatchPointerMoved(new MacPointerEventArgs(_lastPointerPos, ResolveActivePointerButton(), _currentModifiers));
        }
        catch
        {
        }
    }

    private void OnPointerButton(IntPtr data, IntPtr pointer, uint serial, uint time, uint button, uint state)
    {
        try
        {
            if (_disposed || !_hasPointerFocus)
                return;

            MacPointerButton macButton = button switch
            {
                WaylandNative.BTN_LEFT => MacPointerButton.Left,
                WaylandNative.BTN_RIGHT => MacPointerButton.Right,
                WaylandNative.BTN_MIDDLE => MacPointerButton.Middle,
                _ => MacPointerButton.None
            };

            if (macButton == MacPointerButton.None)
                return;

            if (state == WaylandNative.WL_POINTER_BUTTON_STATE_PRESSED)
            {
                _lastPointerButtonSerial = serial;
                long nowMs = Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
                float dx = _lastPointerPos.X - _lastClickPos.X;
                float dy = _lastPointerPos.Y - _lastClickPos.Y;
                bool withinDoubleClick =
                    _lastClickButton == macButton &&
                    (nowMs - _lastClickTickMs) <= DoubleClickMaxDelayMs &&
                    (dx * dx + dy * dy) <= (DoubleClickMaxDistanceDip * DoubleClickMaxDistanceDip);

                _clickCount = withinDoubleClick ? _clickCount + 1 : 1;
                _lastClickTickMs = nowMs;
                _lastClickButton = macButton;
                _lastClickPos = _lastPointerPos;

                if (macButton == MacPointerButton.Left && HitTestCallback != null)
                {
                    MacHitTestResult hit = HitTestCallback(_lastPointerPos);
                    if (hit == MacHitTestResult.Caption)
                    {
                        if (_clickCount >= 2 && _windowOptions.Resizable && _canMaximize)
                        {
                            ToggleMaximize();
                            return;
                        }

                        if (_xdgToplevel != IntPtr.Zero && _wlSeat != IntPtr.Zero)
                        {
                            WaylandNative.XdgToplevelMove(_xdgToplevel, _wlSeat, serial);
                            FlushWaylandDisplay();
                            return;
                        }
                    }
                    else if (hit != MacHitTestResult.Client && _windowOptions.Resizable && _xdgToplevel != IntPtr.Zero && _wlSeat != IntPtr.Zero)
                    {
                        uint edge = WaylandNative.MapHitTestToXdgResizeEdge(hit);
                        if (edge != WaylandNative.XDG_TOPLEVEL_RESIZE_EDGE_NONE)
                        {
                            WaylandNative.XdgToplevelResize(_xdgToplevel, _wlSeat, serial, edge);
                            FlushWaylandDisplay();
                            return;
                        }
                    }
                }

                UpdatePressedPointerButton(macButton, isPressed: true);
                DispatchPointerPressed(new MacPointerEventArgs(_lastPointerPos, macButton, _currentModifiers, _clickCount));
            }
            else if (state == WaylandNative.WL_POINTER_BUTTON_STATE_RELEASED)
            {
                UpdatePressedPointerButton(macButton, isPressed: false);
                DispatchPointerReleased(new MacPointerEventArgs(_lastPointerPos, macButton, _currentModifiers, 1));
            }
        }
        catch
        {
        }
    }

    private void OnPointerAxis(IntPtr data, IntPtr pointer, uint time, uint axis, int value)
    {
        try
        {
            if (_disposed || !_hasPointerFocus)
                return;

            float steps = -(value / 256f) / 10f;
            if (axis == WaylandNative.WL_POINTER_AXIS_VERTICAL_SCROLL)
            {
                if (!_hasDiscreteScrollY)
                    _pendingScrollY += steps;
                _hasPendingScroll = true;
            }
            else if (axis == WaylandNative.WL_POINTER_AXIS_HORIZONTAL_SCROLL)
            {
                if (!_hasDiscreteScrollX)
                    _pendingScrollX += steps;
                _hasPendingScroll = true;
            }

            if (_wlSeatVersion < 5u)
                FlushPendingPointerScroll();
        }
        catch
        {
        }
    }

    private void OnPointerFrame(IntPtr data, IntPtr pointer)
    {
        try
        {
            if (!_disposed && _hasPointerFocus)
                FlushPendingPointerScroll();
        }
        catch
        {
        }
    }

    private void OnPointerAxisSource(IntPtr data, IntPtr pointer, uint axisSource)
    {
    }

    private void OnPointerAxisStop(IntPtr data, IntPtr pointer, uint time, uint axis)
    {
    }

    private void OnPointerAxisDiscrete(IntPtr data, IntPtr pointer, uint axis, int discrete)
    {
        try
        {
            if (_disposed || !_hasPointerFocus || discrete == 0)
                return;

            if (axis == WaylandNative.WL_POINTER_AXIS_VERTICAL_SCROLL)
            {
                _pendingScrollY = -discrete;
                _hasDiscreteScrollY = true;
                _hasPendingScroll = true;
            }
            else if (axis == WaylandNative.WL_POINTER_AXIS_HORIZONTAL_SCROLL)
            {
                _pendingScrollX = -discrete;
                _hasDiscreteScrollX = true;
                _hasPendingScroll = true;
            }
        }
        catch
        {
        }
    }

    private void ClearPendingPointerScroll()
    {
        _pendingScrollX = 0f;
        _pendingScrollY = 0f;
        _hasPendingScroll = false;
        _hasDiscreteScrollX = false;
        _hasDiscreteScrollY = false;
    }

    private void FlushPendingPointerScroll()
    {
        if (!_hasPendingScroll)
            return;

        float dx = _pendingScrollX;
        float dy = _pendingScrollY;
        ClearPendingPointerScroll();

        if (Math.Abs(dx) > 0.0001f || Math.Abs(dy) > 0.0001f)
            DispatchScrollWheel(new MacScrollEventArgs(_lastPointerPos, dx, dy, _currentModifiers));
    }

    private void OnKeyboardKeymap(IntPtr data, IntPtr keyboard, uint format, int fd, uint size)
    {
        try
        {
            if (_disposed || format != WaylandNative.WL_KEYBOARD_KEYMAP_FORMAT_XKB_V1 || fd < 0 || size == 0u)
                return;

            if (WaylandNative.TryMapReadOnlyFd(fd, size, out IntPtr mapped))
            {
                try
                {
                    _xkb ??= WaylandXkbHelper.TryLoad();
                    _xkb?.LoadKeymapFromMemory(mapped);
                }
                finally
                {
                    WaylandNative.UnmapMemory(mapped, size);
                }
            }
        }
        catch
        {
        }
        finally
        {
            if (fd >= 0)
                WaylandNative.CloseFd(fd);
        }
    }

    private void OnKeyboardEnter(IntPtr data, IntPtr keyboard, uint serial, IntPtr surface, IntPtr keysArray)
    {
        try
        {
            if (_disposed)
                return;

            if (surface == IntPtr.Zero || surface != _wlSurface)
            {
                if (_hasKeyboardFocus)
                {
                    _hasKeyboardFocus = false;
                    ResetKeyboardModifiers();
                }

                return;
            }

            _hasKeyboardFocus = true;
            if (_windowState == MacWindowState.Minimized)
            {
                _windowState = MacWindowState.Normal;
                Invalidate();
            }

            DispatchActivationChanged(true);
        }
        catch
        {
        }
    }

    private void OnKeyboardLeave(IntPtr data, IntPtr keyboard, uint serial, IntPtr surface)
    {
        try
        {
            if (_disposed || surface == IntPtr.Zero || surface != _wlSurface)
                return;

            _hasKeyboardFocus = false;
            ResetKeyboardModifiers();
        }
        catch
        {
        }
    }

    private void OnKeyboardModifiers(
        IntPtr data,
        IntPtr keyboard,
        uint serial,
        uint modsDepressed,
        uint modsLatched,
        uint modsLocked,
        uint group)
    {
        try
        {
            if (_disposed || !_hasKeyboardFocus)
                return;

            if (_xkb != null && _xkb.HasState)
            {
                _xkb.UpdateMask(modsDepressed, modsLatched, modsLocked, group);
                _currentModifiers = _xkb.QueryActiveModifiers();
            }
            else
            {
                MacKeyModifiers mods = MacKeyModifiers.None;
                if ((modsDepressed & 0x01u) != 0u || _leftShiftDown || _rightShiftDown) mods |= MacKeyModifiers.Shift;
                if ((modsDepressed & 0x04u) != 0u || _leftCtrlDown || _rightCtrlDown) mods |= MacKeyModifiers.Control;
                if ((modsDepressed & 0x08u) != 0u || _leftAltDown || _rightAltDown) mods |= MacKeyModifiers.Alt;
                if ((modsDepressed & 0x40u) != 0u || _leftMetaDown || _rightMetaDown) mods |= MacKeyModifiers.Meta;
                _currentModifiers = mods;
            }
        }
        catch
        {
        }
    }

    private void OnKeyboardKey(IntPtr data, IntPtr keyboard, uint serial, uint time, uint key, uint state)
    {
        try
        {
            if (_disposed || !_hasKeyboardFocus)
                return;

            bool isPressed = state == WaylandNative.WL_KEYBOARD_KEY_STATE_PRESSED;
            UpdateTrackedModifierKey(key, isPressed);

            MacKey macKey = MacKey.Unknown;
            uint xkbKeyCode = key + 8u;
            if (_xkb != null && _xkb.HasState)
            {
                uint sym = _xkb.GetOneKeySym(xkbKeyCode);
                if (sym != 0u)
                    macKey = X11Native.MapKeySym(sym);
            }

            if (macKey == MacKey.Unknown)
                macKey = WaylandNative.MapEvdevKeyCode(key);

            if (isPressed)
            {
                bool keyHandled = false;
                if (macKey != MacKey.Unknown)
                {
                    var keyArgs = new MacKeyEventArgs(macKey, _currentModifiers);
                    DispatchKeyDown(keyArgs);
                    keyHandled = keyArgs.Handled;
                }

                if (!keyHandled && (_currentModifiers & (MacKeyModifiers.Control | MacKeyModifiers.Alt | MacKeyModifiers.Meta)) == 0)
                {
                    string? text = _xkb != null && _xkb.HasState
                        ? _xkb.GetUtf8String(xkbKeyCode)
                        : WaylandNative.MapEvdevKeyToFallbackText(key, _currentModifiers);

                    if (!string.IsNullOrEmpty(text))
                    {
                        string filtered = FilterPrintableText(text!);
                        if (filtered.Length > 0)
                            DispatchTextInput(new MacTextInputEventArgs(filtered));
                    }
                }
            }
            else if (state == WaylandNative.WL_KEYBOARD_KEY_STATE_RELEASED)
            {
                if (macKey != MacKey.Unknown)
                    DispatchKeyUp(new MacKeyEventArgs(macKey, _currentModifiers));
            }
        }
        catch
        {
        }
    }

    private void OnKeyboardRepeatInfo(IntPtr data, IntPtr keyboard, int rate, int delay)
    {
    }

    private void UpdateTrackedModifierKey(uint evdevKey, bool pressed)
    {
        switch (evdevKey)
        {
            case 42: _leftShiftDown = pressed; break;
            case 54: _rightShiftDown = pressed; break;
            case 29: _leftCtrlDown = pressed; break;
            case 97: _rightCtrlDown = pressed; break;
            case 56: _leftAltDown = pressed; break;
            case 100: _rightAltDown = pressed; break;
            case 125: _leftMetaDown = pressed; break;
            case 126: _rightMetaDown = pressed; break;
            default: return;
        }

        if (_xkb == null || !_xkb.HasState)
        {
            MacKeyModifiers mods = MacKeyModifiers.None;
            if (_leftShiftDown || _rightShiftDown) mods |= MacKeyModifiers.Shift;
            if (_leftCtrlDown || _rightCtrlDown) mods |= MacKeyModifiers.Control;
            if (_leftAltDown || _rightAltDown) mods |= MacKeyModifiers.Alt;
            if (_leftMetaDown || _rightMetaDown) mods |= MacKeyModifiers.Meta;
            _currentModifiers = mods;
        }
    }

    private static string FilterPrintableText(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= 0x20 && c != 0x7F)
                sb.Append(c);
        }
        return sb.ToString();
    }

    private static string DecodeUtf8(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return string.Empty;

#if NET8_0_OR_GREATER
        return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
#else
        return WaylandNative.PtrToStringUtf8(ptr);
#endif
    }

#if NET8_0_OR_GREATER
    private IntPtr GetSelfUserData()
    {
        if (!_selfHandle.IsAllocated)
            _selfHandle = GCHandle.Alloc(this, GCHandleType.Normal);

        return GCHandle.ToIntPtr(_selfHandle);
    }

    private void AttachNativeListener(IntPtr proxy, IntPtr listenerTable)
    {
        if (proxy == IntPtr.Zero || listenerTable == IntPtr.Zero)
            return;

        WaylandNative.wl_proxy_add_listener(proxy, listenerTable, GetSelfUserData());
    }

    private static WaylandWindow? TryGetWindowFromData(IntPtr data)
    {
        if (data == IntPtr.Zero)
            return null;

        GCHandle handle = GCHandle.FromIntPtr(data);
        return handle.IsAllocated ? handle.Target as WaylandWindow : null;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnRegistryGlobal(IntPtr data, IntPtr registry, uint name, IntPtr ifaceNamePtr, uint version)
    {
        try { TryGetWindowFromData(data)?.OnRegistryGlobal(data, registry, name, ifaceNamePtr, version); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnRegistryGlobalRemove(IntPtr data, IntPtr registry, uint name)
    {
        try { TryGetWindowFromData(data)?.OnRegistryGlobalRemove(data, registry, name); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnShmFormat(IntPtr data, IntPtr shm, uint format)
    {
        try { TryGetWindowFromData(data)?.OnShmFormat(data, shm, format); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnBufferRelease(IntPtr data, IntPtr buffer)
    {
        try
        {
            if (data == IntPtr.Zero)
                return;

            GCHandle handle = GCHandle.FromIntPtr(data);
            if (!handle.IsAllocated || handle.Target is not ShmSlot slot)
                return;

            slot.Busy = false;
            WaylandWindow? owner = slot.Owner;
            if (owner != null && !owner._disposed && owner._shmPresentDeferred)
            {
                owner._shmPresentDeferred = false;
                owner.Invalidate();
            }
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnXdgWmBasePing(IntPtr data, IntPtr wmBase, uint serial)
    {
        try { TryGetWindowFromData(data)?.OnXdgWmBasePing(data, wmBase, serial); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnXdgSurfaceConfigure(IntPtr data, IntPtr xdgSurface, uint serial)
    {
        try { TryGetWindowFromData(data)?.OnXdgSurfaceConfigure(data, xdgSurface, serial); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnXdgToplevelConfigure(IntPtr data, IntPtr toplevel, int width, int height, IntPtr statesArrayPtr)
    {
        try { TryGetWindowFromData(data)?.OnXdgToplevelConfigure(data, toplevel, width, height, statesArrayPtr); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnXdgToplevelClose(IntPtr data, IntPtr toplevel)
    {
        try { TryGetWindowFromData(data)?.OnXdgToplevelClose(data, toplevel); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnSeatCapabilities(IntPtr data, IntPtr seat, uint capabilities)
    {
        try { TryGetWindowFromData(data)?.OnSeatCapabilities(data, seat, capabilities); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnSeatName(IntPtr data, IntPtr seat, IntPtr namePtr)
    {
        try { TryGetWindowFromData(data)?.OnSeatName(data, seat, namePtr); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerEnter(IntPtr data, IntPtr pointer, uint serial, IntPtr surface, int sx, int sy)
    {
        try { TryGetWindowFromData(data)?.OnPointerEnter(data, pointer, serial, surface, sx, sy); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerLeave(IntPtr data, IntPtr pointer, uint serial, IntPtr surface)
    {
        try { TryGetWindowFromData(data)?.OnPointerLeave(data, pointer, serial, surface); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerMotion(IntPtr data, IntPtr pointer, uint time, int sx, int sy)
    {
        try { TryGetWindowFromData(data)?.OnPointerMotion(data, pointer, time, sx, sy); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerButton(IntPtr data, IntPtr pointer, uint serial, uint time, uint button, uint state)
    {
        try { TryGetWindowFromData(data)?.OnPointerButton(data, pointer, serial, time, button, state); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerAxis(IntPtr data, IntPtr pointer, uint time, uint axis, int value)
    {
        try { TryGetWindowFromData(data)?.OnPointerAxis(data, pointer, time, axis, value); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerFrame(IntPtr data, IntPtr pointer)
    {
        try { TryGetWindowFromData(data)?.OnPointerFrame(data, pointer); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerAxisSource(IntPtr data, IntPtr pointer, uint axisSource)
    {
        try { TryGetWindowFromData(data)?.OnPointerAxisSource(data, pointer, axisSource); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerAxisStop(IntPtr data, IntPtr pointer, uint time, uint axis)
    {
        try { TryGetWindowFromData(data)?.OnPointerAxisStop(data, pointer, time, axis); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPointerAxisDiscrete(IntPtr data, IntPtr pointer, uint axis, int discrete)
    {
        try { TryGetWindowFromData(data)?.OnPointerAxisDiscrete(data, pointer, axis, discrete); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnKeyboardKeymap(IntPtr data, IntPtr keyboard, uint format, int fd, uint size)
    {
        try
        {
            WaylandWindow? window = TryGetWindowFromData(data);
            if (window != null)
                window.OnKeyboardKeymap(data, keyboard, format, fd, size);
            else if (fd >= 0)
                WaylandNative.CloseFd(fd);
        }
        catch
        {
            if (fd >= 0)
                WaylandNative.CloseFd(fd);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnKeyboardEnter(IntPtr data, IntPtr keyboard, uint serial, IntPtr surface, IntPtr keysArray)
    {
        try { TryGetWindowFromData(data)?.OnKeyboardEnter(data, keyboard, serial, surface, keysArray); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnKeyboardLeave(IntPtr data, IntPtr keyboard, uint serial, IntPtr surface)
    {
        try { TryGetWindowFromData(data)?.OnKeyboardLeave(data, keyboard, serial, surface); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnKeyboardKey(IntPtr data, IntPtr keyboard, uint serial, uint time, uint key, uint state)
    {
        try { TryGetWindowFromData(data)?.OnKeyboardKey(data, keyboard, serial, time, key, state); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnKeyboardModifiers(
        IntPtr data,
        IntPtr keyboard,
        uint serial,
        uint modsDepressed,
        uint modsLatched,
        uint modsLocked,
        uint group)
    {
        try
        {
            TryGetWindowFromData(data)?.OnKeyboardModifiers(
                data,
                keyboard,
                serial,
                modsDepressed,
                modsLatched,
                modsLocked,
                group);
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnKeyboardRepeatInfo(IntPtr data, IntPtr keyboard, int rate, int delay)
    {
        try { TryGetWindowFromData(data)?.OnKeyboardRepeatInfo(data, keyboard, rate, delay); } catch { }
    }

    private sealed class NativeListenerTables
    {
        private static readonly object s_lock = new();
        private static NativeListenerTables? s_instance;

        public readonly IntPtr Registry;
        public readonly IntPtr Shm;
        public readonly IntPtr Buffer;
        public readonly IntPtr XdgWmBase;
        public readonly IntPtr XdgSurface;
        public readonly IntPtr XdgToplevel;
        public readonly IntPtr Seat;
        public readonly IntPtr Pointer;
        public readonly IntPtr Keyboard;

        public static NativeListenerTables Instance
        {
            get
            {
                NativeListenerTables? current = s_instance;
                if (current != null)
                    return current;

                lock (s_lock)
                {
                    s_instance ??= new NativeListenerTables();
                    return s_instance;
                }
            }
        }

        private unsafe NativeListenerTables()
        {
            Registry = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, uint, void>)&NativeOnRegistryGlobal,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnRegistryGlobalRemove);

            Shm = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnShmFormat);

            Buffer = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnBufferRelease);

            XdgWmBase = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnXdgWmBasePing);

            XdgSurface = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnXdgSurfaceConfigure);

            XdgToplevel = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, IntPtr, void>)&NativeOnXdgToplevelConfigure,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnXdgToplevelClose);

            Seat = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnSeatCapabilities,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnSeatName);

            Pointer = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, int, int, void>)&NativeOnPointerEnter,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, void>)&NativeOnPointerLeave,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, int, int, void>)&NativeOnPointerMotion,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, uint, uint, uint, void>)&NativeOnPointerButton,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, uint, int, void>)&NativeOnPointerAxis,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnPointerFrame,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnPointerAxisSource,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, uint, void>)&NativeOnPointerAxisStop,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, int, void>)&NativeOnPointerAxisDiscrete);

            Keyboard = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, int, uint, void>)&NativeOnKeyboardKeymap,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, IntPtr, void>)&NativeOnKeyboardEnter,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, void>)&NativeOnKeyboardLeave,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, uint, uint, uint, void>)&NativeOnKeyboardKey,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, uint, uint, uint, uint, void>)&NativeOnKeyboardModifiers,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, void>)&NativeOnKeyboardRepeatInfo);
        }

        private static IntPtr AllocTable(params IntPtr[] entries)
        {
            IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * entries.Length);
            for (int i = 0; i < entries.Length; i++)
                Marshal.WriteIntPtr(table, i * IntPtr.Size, entries[i]);
            return table;
        }
    }
#else
    private IntPtr PinCallback(Delegate callback, IntPtr functionPointer)
    {
        _pinnedDelegates.Add(callback);
        return functionPointer;
    }

    private void AttachListenerTable(IntPtr proxy, params IntPtr[] functionPointers)
    {
        if (proxy == IntPtr.Zero || functionPointers == null || functionPointers.Length == 0)
            return;

        IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * functionPointers.Length);
        _allocatedListenerTables.Add(table);

        for (int i = 0; i < functionPointers.Length; i++)
            Marshal.WriteIntPtr(table, i * IntPtr.Size, functionPointers[i]);

        WaylandNative.wl_proxy_add_listener(proxy, table, IntPtr.Zero);
    }
#endif

    private static int ComputeBufferScale(float dpiScale)
    {
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 1f)
            return 1;

        return MathHelper.Clamp((int)Math.Ceiling(dpiScale - 0.001f), 1, 4);
    }

    private static int AlignToBufferScale(int pixels, int bufferScale)
    {
        int scale = Math.Max(1, bufferScale);
        int clamped = Math.Max(scale, pixels);
        int remainder = clamped % scale;
        if (remainder == 0)
            return clamped;

        int roundedUp = clamped + (scale - remainder);
        return roundedUp > 0 ? roundedUp : (clamped - remainder);
    }

    private int LogicalToAlignedPhysicalPixels(double logicalDimension)
    {
        int scale = Math.Max(1, _bufferScale);
        int maxLogical = Math.Max(1, 32768 / scale);
        double safe = (double.IsNaN(logicalDimension) || double.IsInfinity(logicalDimension)) ? 1.0 : logicalDimension;
        int logical = MathHelper.Clamp((int)Math.Round(safe), 1, maxLogical);
        return logical * scale;
    }

    private void ResetXdgConfigureState()
    {
        _xdgConfigured = false;
        _awaitingInitialConfigure = false;
        _hasPendingToplevelConfigure = false;
        _pendingConfigureWidth = 0;
        _pendingConfigureHeight = 0;
        _pendingConfigureMaximized = false;
        _pendingConfigureFullscreen = false;
        _pendingConfigureResizing = false;
        _pendingConfigureActivated = false;
    }

    private void ApplyXdgToplevelMetadata()
    {
        if (_xdgToplevel == IntPtr.Zero)
            return;

        WaylandNative.XdgToplevelSetTitle(_xdgToplevel, _title);
        WaylandNative.XdgToplevelSetAppId(_xdgToplevel, "MacUI.Sharp");

        int minW = Math.Max(0, _windowOptions.MinWidth);
        int minH = Math.Max(0, _windowOptions.MinHeight);
        if (minW > 0 && minH > 0)
            WaylandNative.XdgToplevelSetMinSize(_xdgToplevel, minW, minH);

        if (!_windowOptions.Resizable)
            WaylandNative.XdgToplevelSetMaxSize(_xdgToplevel, Math.Max(1, _windowOptions.Width), Math.Max(1, _windowOptions.Height));
    }

    private void RequestXdgConfigureSequence()
    {
        if (!IsConnected || _wlSurface == IntPtr.Zero || _xdgConfigured)
            return;

        try
        {
            if (!_awaitingInitialConfigure)
            {
                if (_wlCompositorVersion >= 3u)
                    WaylandNative.SurfaceSetBufferScale(_wlSurface, Math.Max(1, _bufferScale));

                ApplyXdgToplevelMetadata();

                if (_xdgToplevel != IntPtr.Zero)
                {
                    if (_windowState == MacWindowState.Fullscreen)
                        WaylandNative.XdgToplevelSetFullscreen(_xdgToplevel, IntPtr.Zero);
                    else if (_windowState == MacWindowState.Maximized)
                        WaylandNative.XdgToplevelSetMaximized(_xdgToplevel);
                }

                if (_clickThrough && _wlCompositor != IntPtr.Zero)
                    ApplyWaylandClickThroughRegion(true);

                _awaitingInitialConfigure = true;
                // Mandatory empty commit (no buffer attached) requests xdg_surface::configure before buffer attachment.
                WaylandNative.SurfaceCommit(_wlSurface);
            }

            WaylandNative.wl_display_roundtrip(_display);
        }
        catch
        {
        }
    }

    private void UpdatePressedPointerButton(MacPointerButton button, bool isPressed)
    {
        uint bit = button switch
        {
            MacPointerButton.Left => PointerButtonMaskLeft,
            MacPointerButton.Right => PointerButtonMaskRight,
            MacPointerButton.Middle => PointerButtonMaskMiddle,
            _ => 0u
        };

        if (bit == 0u)
            return;

        if (isPressed)
        {
            _pressedPointerButtonsMask |= bit;
            _primaryPressedButton = button;
        }
        else
        {
            _pressedPointerButtonsMask &= ~bit;
            if (_primaryPressedButton == button)
                _primaryPressedButton = ResolvePointerButtonFromMask(_pressedPointerButtonsMask);
        }
    }

    private void ClearPressedPointerButtons()
    {
        _pressedPointerButtonsMask = 0u;
        _primaryPressedButton = MacPointerButton.None;
    }

    private MacPointerButton ResolveActivePointerButton()
    {
        if (_primaryPressedButton != MacPointerButton.None)
            return _primaryPressedButton;

        return ResolvePointerButtonFromMask(_pressedPointerButtonsMask);
    }

    private static MacPointerButton ResolvePointerButtonFromMask(uint mask)
    {
        if ((mask & PointerButtonMaskLeft) != 0u)
            return MacPointerButton.Left;
        if ((mask & PointerButtonMaskRight) != 0u)
            return MacPointerButton.Right;
        if ((mask & PointerButtonMaskMiddle) != 0u)
            return MacPointerButton.Middle;

        return MacPointerButton.None;
    }

    private void ResetKeyboardModifiers()
    {
        _leftShiftDown = _rightShiftDown = false;
        _leftCtrlDown = _rightCtrlDown = false;
        _leftAltDown = _rightAltDown = false;
        _leftMetaDown = _rightMetaDown = false;
        _currentModifiers = MacKeyModifiers.None;
    }

    private static bool TryAcquireEglDisplay(IntPtr eglDisplay, out int major, out int minor)
    {
        major = 0;
        minor = 0;
        if (eglDisplay == IntPtr.Zero)
            return false;

        lock (s_eglDisplayLock)
        {
            if (X11Native.eglInitialize(eglDisplay, out major, out minor) == 0)
                return false;

            s_eglDisplayRefCounts.TryGetValue(eglDisplay, out int refCount);
            s_eglDisplayRefCounts[eglDisplay] = refCount + 1;
            return true;
        }
    }

    private static void ReleaseEglDisplay(IntPtr eglDisplay)
    {
        if (eglDisplay == IntPtr.Zero)
            return;

        lock (s_eglDisplayLock)
        {
            if (!s_eglDisplayRefCounts.TryGetValue(eglDisplay, out int refCount))
                return;

            refCount--;
            if (refCount > 0)
            {
                s_eglDisplayRefCounts[eglDisplay] = refCount;
                return;
            }

            s_eglDisplayRefCounts.Remove(eglDisplay);
            try { X11Native.eglTerminate(eglDisplay); } catch { }
        }
    }

    // -------------------------------------------------------------------------
    // Backend Initialization (WaylandEgl -> WaylandShm -> Software)
    // -------------------------------------------------------------------------

    private BackendSelectionResult InitializeWaylandSurfaceBackend(
        out RenderBackendType selectedBackend,
        out string selectedDescription,
        out SkiaSurfaceHost selectedHost)
    {
        IReadOnlyList<RenderBackendType> candidates = GetDefaultBackendOrder(_platformOptions);
        var attempts = new List<BackendAttemptRecord>(candidates.Count + 1);
        bool hasInteractiveShell = PlatformInfo.IsLinux &&
            _display != IntPtr.Zero &&
            _wlSurface != IntPtr.Zero &&
            _xdgSurface != IntPtr.Zero &&
            _xdgToplevel != IntPtr.Zero;

        for (int i = 0; i < candidates.Count; i++)
        {
            RenderBackendType candidate = candidates[i];
            switch (candidate)
            {
                case RenderBackendType.WaylandEgl:
                {
                    if (!hasInteractiveShell)
                    {
                        string reason = _display == IntPtr.Zero
                            ? "Wayland EGL requires an active wl_display connection and xdg_toplevel surface."
                            : "Wayland compositor did not provide wl_compositor/xdg_wm_base surface for EGL.";
                        attempts.Add(new BackendAttemptRecord(RenderBackendType.WaylandEgl, false, reason));
                        break;
                    }

                    if (!WaylandNative.IsWaylandEglAvailable())
                    {
                        attempts.Add(new BackendAttemptRecord(
                            RenderBackendType.WaylandEgl,
                            false,
                            "libwayland-egl.so.1 or libEGL.so.1 is unavailable on this host."));
                        break;
                    }

                    if (TryInitializeWaylandEgl(out SkiaSurfaceHost? eglHost, out string eglDesc, out string eglFailure) &&
                        eglHost != null)
                    {
                        attempts.Add(new BackendAttemptRecord(RenderBackendType.WaylandEgl, true, eglDesc));
                        selectedBackend = RenderBackendType.WaylandEgl;
                        selectedDescription = eglDesc;
                        selectedHost = eglHost;
                        return new BackendSelectionResult(selectedBackend, selectedDescription, attempts);
                    }

                    attempts.Add(new BackendAttemptRecord(RenderBackendType.WaylandEgl, false, eglFailure));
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
                    if (!hasInteractiveShell || _wlShm == IntPtr.Zero || !_shmArgb8888Supported)
                    {
                        string reason = _display == IntPtr.Zero
                            ? "Wayland SHM requires an active wl_display connection and bound wl_shm/xdg_toplevel surface."
                            : "Wayland compositor did not expose wl_shm ARGB8888 + xdg_wm_base for interactive presentation.";
                        attempts.Add(new BackendAttemptRecord(RenderBackendType.WaylandShm, false, reason));
                        break;
                    }

                    if (_shmSlots.Count > 0 && EnsureShmSlotReady(_shmSlots[0], _pixelWidth, _pixelHeight))
                    {
                        string shmDesc = "Skia Software Raster (Native Wayland wl_shm ARGB8888)";
                        attempts.Add(new BackendAttemptRecord(RenderBackendType.WaylandShm, true, shmDesc));
                        selectedBackend = RenderBackendType.WaylandShm;
                        selectedDescription = shmDesc;
                        selectedHost = SkiaSurfaceHost.CreateSoftware(_pixelWidth, _pixelHeight);
                        return new BackendSelectionResult(selectedBackend, selectedDescription, attempts);
                    }

                    attempts.Add(new BackendAttemptRecord(
                        RenderBackendType.WaylandShm,
                        false,
                        "Failed to allocate shared-memory wl_shm buffer via memfd_create/shm_open."));
                    break;
                }

                case RenderBackendType.Software:
                {
                    string softwareDesc = _display != IntPtr.Zero
                        ? "Skia Offscreen Software Raster (ARGB8888)"
                        : "Skia Offscreen Software Surface (ARGB8888, Offline)";
                    attempts.Add(new BackendAttemptRecord(RenderBackendType.Software, true, softwareDesc));
                    selectedBackend = RenderBackendType.Software;
                    selectedDescription = softwareDesc;
                    selectedHost = SkiaSurfaceHost.CreateSoftware(_pixelWidth, _pixelHeight);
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

        string fallbackDesc = _display != IntPtr.Zero
            ? "Skia Offscreen Software Raster (ARGB8888, Fallback)"
            : "Skia Offscreen Software Surface (ARGB8888, Offline)";
        attempts.Add(new BackendAttemptRecord(RenderBackendType.Software, true, fallbackDesc));
        selectedBackend = RenderBackendType.Software;
        selectedDescription = fallbackDesc;
        selectedHost = SkiaSurfaceHost.CreateSoftware(_pixelWidth, _pixelHeight);
        return new BackendSelectionResult(selectedBackend, selectedDescription, attempts);
    }

    private bool TryInitializeWaylandEgl(
        out SkiaSurfaceHost? surfaceHost,
        out string description,
        out string failureReason)
    {
        surfaceHost = null;
        description = string.Empty;
        failureReason = "Wayland EGL initialization failed.";

        IntPtr eglDisplay = IntPtr.Zero;
        IntPtr wlEglWindow = IntPtr.Zero;
        IntPtr eglSurface = IntPtr.Zero;
        IntPtr eglContext = IntPtr.Zero;
        bool initialized = false;
        bool madeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? createdHost = null;

        try
        {
            IntPtr getPlatformDispPtr = X11Native.eglGetProcAddress("eglGetPlatformDisplayEXT");
            if (getPlatformDispPtr != IntPtr.Zero)
            {
#if NET8_0_OR_GREATER
                unsafe
                {
                    eglDisplay = ((delegate* unmanaged[Cdecl]<int, IntPtr, IntPtr, IntPtr>)getPlatformDispPtr)(
                        WaylandNative.EGL_PLATFORM_WAYLAND_KHR,
                        _display,
                        IntPtr.Zero);
                }
#else
                var getPlatformDisplay = Marshal.GetDelegateForFunctionPointer<EglGetPlatformDisplayExtDelegate>(getPlatformDispPtr);
                eglDisplay = getPlatformDisplay(WaylandNative.EGL_PLATFORM_WAYLAND_KHR, _display, IntPtr.Zero);
#endif
            }

            if (eglDisplay == IntPtr.Zero)
                eglDisplay = X11Native.eglGetDisplay(_display);

            if (eglDisplay == IntPtr.Zero)
                return Fail("eglGetDisplay failed for Wayland wl_display.", out surfaceHost, out description, out failureReason);

            if (!TryAcquireEglDisplay(eglDisplay, out int major, out int minor))
                return Fail("eglInitialize failed for Wayland EGL.", out surfaceHost, out description, out failureReason);
            initialized = true;

            X11Native.eglBindAPI(X11Native.EGL_OPENGL_ES_API);

            IntPtr[] configs = new IntPtr[1];
            int[] es3Attribs =
            {
                X11Native.EGL_SURFACE_TYPE, X11Native.EGL_WINDOW_BIT,
                X11Native.EGL_RENDERABLE_TYPE, X11Native.EGL_OPENGL_ES3_BIT,
                X11Native.EGL_RED_SIZE, 8,
                X11Native.EGL_GREEN_SIZE, 8,
                X11Native.EGL_BLUE_SIZE, 8,
                X11Native.EGL_ALPHA_SIZE, 8,
                X11Native.EGL_STENCIL_SIZE, 8,
                X11Native.EGL_NONE
            };

            bool es3 = X11Native.eglChooseConfig(eglDisplay, es3Attribs, configs, 1, out int numConfigs) != 0 &&
                numConfigs > 0 && configs[0] != IntPtr.Zero;

            if (!es3)
            {
                int[] es2Attribs =
                {
                    X11Native.EGL_SURFACE_TYPE, X11Native.EGL_WINDOW_BIT,
                    X11Native.EGL_RENDERABLE_TYPE, X11Native.EGL_OPENGL_ES2_BIT,
                    X11Native.EGL_RED_SIZE, 8,
                    X11Native.EGL_GREEN_SIZE, 8,
                    X11Native.EGL_BLUE_SIZE, 8,
                    X11Native.EGL_ALPHA_SIZE, 8,
                    X11Native.EGL_STENCIL_SIZE, 8,
                    X11Native.EGL_NONE
                };
                if (X11Native.eglChooseConfig(eglDisplay, es2Attribs, configs, 1, out numConfigs) == 0 ||
                    numConfigs <= 0 || configs[0] == IntPtr.Zero)
                {
                    return Fail("eglChooseConfig failed to locate an ARGB8888 Wayland EGL config.", out surfaceHost, out description, out failureReason);
                }
            }

            IntPtr config = configs[0];
            wlEglWindow = WaylandNative.wl_egl_window_create(_wlSurface, _pixelWidth, _pixelHeight);
            if (wlEglWindow == IntPtr.Zero)
                return Fail("wl_egl_window_create failed.", out surfaceHost, out description, out failureReason);

            eglSurface = X11Native.eglCreateWindowSurface(eglDisplay, config, wlEglWindow, null);
            if (eglSurface == IntPtr.Zero)
                return Fail("eglCreateWindowSurface failed for wl_egl_window.", out surfaceHost, out description, out failureReason);

            if (es3)
            {
                eglContext = X11Native.eglCreateContext(
                    eglDisplay,
                    config,
                    IntPtr.Zero,
                    new[] { X11Native.EGL_CONTEXT_CLIENT_VERSION, 3, X11Native.EGL_NONE });
            }

            if (eglContext == IntPtr.Zero)
            {
                eglContext = X11Native.eglCreateContext(
                    eglDisplay,
                    config,
                    IntPtr.Zero,
                    new[] { X11Native.EGL_CONTEXT_CLIENT_VERSION, 2, X11Native.EGL_NONE });
            }

            if (eglContext == IntPtr.Zero)
                return Fail("eglCreateContext failed for Wayland EGL.", out surfaceHost, out description, out failureReason);

            if (X11Native.eglMakeCurrent(eglDisplay, eglSurface, eglSurface, eglContext) == 0)
                return Fail("eglMakeCurrent failed for Wayland EGL.", out surfaceHost, out description, out failureReason);
            madeCurrent = true;

            string renderer = QueryWaylandEglRenderer() ?? "Wayland EGL OpenGL ES";
            if (_platformOptions.EnableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, _platformOptions.AdditionalBlacklistedRenderers))
            {
                return Fail($"Wayland EGL renderer '{renderer}' is blacklisted.", out surfaceHost, out description, out failureReason);
            }

            glInterface = GRGlInterface.CreateGles(X11Native.eglGetProcAddress)
                ?? GRGlInterface.Create(X11Native.eglGetProcAddress);
            if (glInterface == null || !glInterface.Validate())
                return Fail("Skia GRGlInterface validation failed on Wayland EGL.", out surfaceHost, out description, out failureReason);

            createdHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                _pixelWidth,
                _pixelHeight,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: true);
            if (createdHost == null)
                return Fail("SkiaSurfaceHost.TryCreateGl failed on Wayland EGL.", out surfaceHost, out description, out failureReason);

            bool initialVSync = MacPerformancePolicy.ShouldEnableVSync(
                _performanceMode,
                _frameRateMode,
                _configuredTargetFps,
                60);
            try { X11Native.eglSwapInterval(eglDisplay, initialVSync ? 1 : 0); } catch { }

            _eglDisplay = eglDisplay;
            _wlEglWindow = wlEglWindow;
            _eglSurface = eglSurface;
            _eglContext = eglContext;
            _glInterface = glInterface;
            _eglInitialized = true;

            surfaceHost = createdHost;
            description = $"Wayland EGL {major}.{minor} ({renderer})";
            failureReason = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            return Fail($"Wayland EGL initialization exception: {ex.Message}", out surfaceHost, out description, out failureReason);
        }

        bool Fail(string reason, out SkiaSurfaceHost? failHost, out string failDesc, out string failReason)
        {
            if (createdHost != null)
            {
                if (!madeCurrent)
                    createdHost.AbandonGpuContext();
                createdHost.Dispose();
            }

            glInterface?.Dispose();

            if (eglDisplay != IntPtr.Zero)
            {
                if (madeCurrent)
                    try { X11Native.eglMakeCurrent(eglDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } catch { }
                if (eglContext != IntPtr.Zero)
                    try { X11Native.eglDestroyContext(eglDisplay, eglContext); } catch { }
                if (eglSurface != IntPtr.Zero)
                    try { X11Native.eglDestroySurface(eglDisplay, eglSurface); } catch { }
                if (initialized)
                {
                    initialized = false;
                    ReleaseEglDisplay(eglDisplay);
                }
            }

            if (wlEglWindow != IntPtr.Zero)
                try { WaylandNative.wl_egl_window_destroy(wlEglWindow); } catch { }

            failHost = null;
            failDesc = string.Empty;
            failReason = reason;
            return false;
        }
    }

    private static string? QueryWaylandEglRenderer()
    {
        try
        {
            IntPtr proc = X11Native.eglGetProcAddress("glGetString");
            if (proc == IntPtr.Zero)
                return null;

            IntPtr strPtr;
#if NET8_0_OR_GREATER
            unsafe
            {
                strPtr = ((delegate* unmanaged[Cdecl]<uint, IntPtr>)proc)(X11Native.GL_RENDERER);
            }
            if (strPtr == IntPtr.Zero)
                return null;

            return Marshal.PtrToStringUTF8(strPtr);
#else
            var glGetString = Marshal.GetDelegateForFunctionPointer<GlGetStringDelegate>(proc);
            strPtr = glGetString(X11Native.GL_RENDERER);
            if (strPtr == IntPtr.Zero)
                return null;

            return Marshal.PtrToStringAnsi(strPtr);
#endif
        }
        catch
        {
            return null;
        }
    }

    // -------------------------------------------------------------------------
    // Wayland EGL & SHM Frame Presentation
    // -------------------------------------------------------------------------

    private void RenderEglFrame()
    {
        if (!_eglInitialized || _eglDisplay == IntPtr.Zero || _eglSurface == IntPtr.Zero || _eglContext == IntPtr.Zero || !_xdgConfigured)
            return;

        try
        {
            if (X11Native.eglMakeCurrent(_eglDisplay, _eglSurface, _eglSurface, _eglContext) == 0)
                return;

            int targetW = AlignToBufferScale(_pixelWidth, _bufferScale);
            int targetH = AlignToBufferScale(_pixelHeight, _bufferScale);
            if (_surfaceHost.PixelWidth != targetW || _surfaceHost.PixelHeight != targetH)
            {
                WaylandNative.wl_egl_window_resize(_wlEglWindow, targetW, targetH, 0, 0);
                _surfaceHost.Resize(targetW, targetH, 0);
            }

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
            X11Native.eglSwapBuffers(_eglDisplay, _eglSurface);
            FlushWaylandDisplay();
        }
        catch
        {
        }
    }

    private void PresentShmFrame()
    {
        if (!_xdgConfigured || _wlSurface == IntPtr.Zero)
            return;

        int targetW = AlignToBufferScale(_pixelWidth, _bufferScale);
        int targetH = AlignToBufferScale(_pixelHeight, _bufferScale);
        ShmSlot? slot = AcquireAvailableShmSlot(targetW, targetH);
        if (slot == null || slot.MappedPtr == IntPtr.Zero || slot.WlBuffer == IntPtr.Zero)
        {
            // All SHM slots up to MaxShmBufferCount are still busy in the compositor;
            // defer presentation until wl_buffer::release frees a slot instead of corrupting live memory.
            _shmPresentDeferred = true;
            return;
        }

        _shmPresentDeferred = false;

        // Re-validate after any dispatch/roundtrip inside AcquireAvailableShmSlot in case a resize/hide/close arrived.
        if (_disposed || _isClosed || !_isShown || !_xdgConfigured ||
            _surfaceHost.PixelWidth != slot.Width || _surfaceHost.PixelHeight != slot.Height)
        {
            Invalidate();
            return;
        }

        try
        {
            _surfaceHost.ReadPixelsTo(slot.MappedPtr, slot.Stride);
            slot.Busy = true;

            WaylandNative.SurfaceAttach(_wlSurface, slot.WlBuffer, 0, 0);
            if (_wlCompositorVersion >= 4u)
            {
                WaylandNative.SurfaceDamageBuffer(_wlSurface, 0, 0, slot.Width, slot.Height);
            }
            else
            {
                int scale = Math.Max(1, _bufferScale);
                WaylandNative.SurfaceDamage(
                    _wlSurface,
                    0,
                    0,
                    Math.Max(1, slot.Width / scale),
                    Math.Max(1, slot.Height / scale));
            }

            WaylandNative.SurfaceCommit(_wlSurface);
            FlushWaylandDisplay();
        }
        catch
        {
            slot.Busy = false;
        }
    }

    private ShmSlot? AcquireAvailableShmSlot(int width, int height)
    {
        ShmSlot? idle = TryAcquireIdleShmSlot(width, height);
        if (idle != null)
            return idle;

        // Flush and process any already-queued wl_buffer::release events before allocating another slot.
        if (IsConnected)
        {
            try
            {
                WaylandNative.wl_display_flush(_display);
                WaylandNative.wl_display_dispatch_pending(_display);
            }
            catch
            {
            }

            idle = TryAcquireIdleShmSlot(width, height);
            if (idle != null)
                return idle;
        }

        // Grow the SHM slot ring up to MaxShmBufferCount so active compositor buffers are never overwritten.
        if (_shmSlots.Count < MaxShmBufferCount)
        {
            var extraSlot = new ShmSlot();
            if (EnsureShmSlotReady(extraSlot, width, height))
            {
                _shmSlots.Add(extraSlot);
                return extraSlot;
            }

            DestroyShmSlot(extraSlot);
        }

        // At max ring capacity with all slots still busy: roundtrip once to collect pending compositor releases.
        if (IsConnected)
        {
            try
            {
                WaylandNative.wl_display_roundtrip(_display);
            }
            catch
            {
            }

            idle = TryAcquireIdleShmSlot(width, height);
            if (idle != null)
                return idle;
        }

        return null;
    }

    private ShmSlot? TryAcquireIdleShmSlot(int width, int height)
    {
        // Prefer an idle slot already matching the requested dimensions to avoid unnecessary pool churn.
        for (int i = 0; i < _shmSlots.Count; i++)
        {
            ShmSlot candidate = _shmSlots[i];
            if (!candidate.Busy &&
                candidate.WlBuffer != IntPtr.Zero &&
                candidate.MappedPtr != IntPtr.Zero &&
                candidate.Width == width &&
                candidate.Height == height)
            {
                return candidate;
            }
        }

        for (int i = 0; i < _shmSlots.Count; i++)
        {
            ShmSlot candidate = _shmSlots[i];
            if (!candidate.Busy && EnsureShmSlotReady(candidate, width, height))
                return candidate;
        }

        return null;
    }

    private bool EnsureShmSlotReady(ShmSlot slot, int width, int height)
    {
        if (_wlShm == IntPtr.Zero || width <= 0 || height <= 0)
            return false;

        if (slot.WlBuffer != IntPtr.Zero &&
            slot.MappedPtr != IntPtr.Zero &&
            slot.Width == width &&
            slot.Height == height)
        {
            return true;
        }

        DestroyShmSlot(slot);

        int stride = checked(width * 4);
        int byteSize = checked(stride * height);
        if (!WaylandNative.TryCreateShmBufferMemory(byteSize, out int fd, out IntPtr mappedPtr))
            return false;

        IntPtr pool = IntPtr.Zero;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            pool = WaylandNative.ShmCreatePool(_wlShm, fd, byteSize);
            if (pool == IntPtr.Zero)
            {
                WaylandNative.ReleaseShmBufferMemory(fd, mappedPtr, byteSize);
                return false;
            }

            buffer = WaylandNative.ShmPoolCreateBuffer(pool, 0, width, height, stride, WaylandNative.WL_SHM_FORMAT_ARGB8888);
            if (buffer == IntPtr.Zero)
            {
                WaylandNative.ShmPoolDestroy(pool);
                WaylandNative.ReleaseShmBufferMemory(fd, mappedPtr, byteSize);
                return false;
            }

            slot.Fd = fd;
            slot.MappedPtr = mappedPtr;
            slot.ByteSize = byteSize;
            slot.Width = width;
            slot.Height = height;
            slot.Stride = stride;
            slot.WlPool = pool;
            slot.WlBuffer = buffer;
            slot.Busy = false;

#if NET8_0_OR_GREATER
            slot.Owner = this;
            slot.SlotHandle = GCHandle.Alloc(slot, GCHandleType.Normal);
            WaylandNative.wl_proxy_add_listener(
                buffer,
                NativeListenerTables.Instance.Buffer,
                GCHandle.ToIntPtr(slot.SlotHandle));
#else
            BufferReleaseDelegate releaseCallback = (_, _) =>
            {
                slot.Busy = false;
                if (!_disposed && _shmPresentDeferred)
                {
                    _shmPresentDeferred = false;
                    Invalidate();
                }
            };
            slot.ReleaseDelegate = releaseCallback;
            slot.ListenerTable = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(slot.ListenerTable, 0, Marshal.GetFunctionPointerForDelegate<BufferReleaseDelegate>(releaseCallback));
            WaylandNative.wl_proxy_add_listener(buffer, slot.ListenerTable, IntPtr.Zero);
#endif
            return true;
        }
        catch
        {
            if (slot.WlBuffer != IntPtr.Zero || slot.WlPool != IntPtr.Zero || slot.Fd >= 0)
            {
                DestroyShmSlot(slot);
            }
            else
            {
                if (buffer != IntPtr.Zero)
                    try { WaylandNative.BufferDestroy(buffer); } catch { }
                if (pool != IntPtr.Zero)
                    try { WaylandNative.ShmPoolDestroy(pool); } catch { }
                WaylandNative.ReleaseShmBufferMemory(fd, mappedPtr, byteSize);
            }
            return false;
        }
    }

    private static void DestroyShmSlot(ShmSlot slot)
    {
        if (slot.WlBuffer != IntPtr.Zero)
        {
            try { WaylandNative.BufferDestroy(slot.WlBuffer); } catch { }
            slot.WlBuffer = IntPtr.Zero;
        }

        if (slot.WlPool != IntPtr.Zero)
        {
            try { WaylandNative.ShmPoolDestroy(slot.WlPool); } catch { }
            slot.WlPool = IntPtr.Zero;
        }

#if NET8_0_OR_GREATER
        if (slot.SlotHandle.IsAllocated)
        {
            slot.SlotHandle.Free();
            slot.SlotHandle = default;
        }

        slot.Owner = null;
#else
        if (slot.ListenerTable != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(slot.ListenerTable);
            slot.ListenerTable = IntPtr.Zero;
        }

        slot.ReleaseDelegate = null;
#endif
        WaylandNative.ReleaseShmBufferMemory(slot.Fd, slot.MappedPtr, slot.ByteSize);
        slot.Fd = -1;
        slot.MappedPtr = IntPtr.Zero;
        slot.ByteSize = 0;
        slot.Width = 0;
        slot.Height = 0;
        slot.Stride = 0;
        slot.Busy = false;
    }

    private void ApplyWaylandClickThrough(bool clickThrough)
    {
        if (!IsConnected || _wlSurface == IntPtr.Zero || _wlCompositor == IntPtr.Zero)
            return;

        try
        {
            ApplyWaylandClickThroughRegion(clickThrough);
            WaylandNative.SurfaceCommit(_wlSurface);
            FlushWaylandDisplay();
        }
        catch
        {
        }
    }

    private void ApplyWaylandClickThroughRegion(bool clickThrough)
    {
        if (clickThrough)
        {
            IntPtr emptyRegion = WaylandNative.CompositorCreateRegion(_wlCompositor);
            if (emptyRegion != IntPtr.Zero)
            {
                WaylandNative.SurfaceSetInputRegion(_wlSurface, emptyRegion);
                WaylandNative.RegionDestroy(emptyRegion);
            }
        }
        else
        {
            WaylandNative.SurfaceSetInputRegion(_wlSurface, IntPtr.Zero);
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

    // -------------------------------------------------------------------------
    // Optional libxkbcommon.so.0 Keymap / UTF-8 Lookup Helper
    // -------------------------------------------------------------------------

    private sealed class WaylandXkbHelper : IDisposable
    {
#if !NET8_0_OR_GREATER
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr XkbContextNewDelegate(int flags);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void XkbContextUnrefDelegate(IntPtr ctx);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr XkbKeymapNewFromStringDelegate(IntPtr ctx, IntPtr text, int format, int flags);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void XkbKeymapUnrefDelegate(IntPtr keymap);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr XkbStateNewDelegate(IntPtr keymap);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void XkbStateUnrefDelegate(IntPtr state);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint XkbStateUpdateMaskDelegate(
            IntPtr state,
            uint depressedMods,
            uint latchedMods,
            uint lockedMods,
            uint depressedLayout,
            uint latchedLayout,
            uint lockedLayout);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint XkbStateKeyGetOneSymDelegate(IntPtr state, uint key);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int XkbStateKeyGetUtf8Delegate(IntPtr state, uint key, IntPtr buffer, UIntPtr size);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int XkbStateModNameIsActiveDelegate(IntPtr state, IntPtr name, int type);
#endif

        private readonly IntPtr _libHandle;
#if NET8_0_OR_GREATER
        private readonly IntPtr _contextUnrefProc;
        private readonly IntPtr _keymapNewFromStringProc;
        private readonly IntPtr _keymapUnrefProc;
        private readonly IntPtr _stateNewProc;
        private readonly IntPtr _stateUnrefProc;
        private readonly IntPtr _stateUpdateMaskProc;
        private readonly IntPtr _keyGetOneSymProc;
        private readonly IntPtr _keyGetUtf8Proc;
        private readonly IntPtr _modNameIsActiveProc;
#else
        private readonly XkbContextUnrefDelegate _contextUnref;
        private readonly XkbKeymapNewFromStringDelegate _keymapNewFromString;
        private readonly XkbKeymapUnrefDelegate _keymapUnref;
        private readonly XkbStateNewDelegate _stateNew;
        private readonly XkbStateUnrefDelegate _stateUnref;
        private readonly XkbStateUpdateMaskDelegate _stateUpdateMask;
        private readonly XkbStateKeyGetOneSymDelegate _keyGetOneSym;
        private readonly XkbStateKeyGetUtf8Delegate _keyGetUtf8;
        private readonly XkbStateModNameIsActiveDelegate? _modNameIsActive;
#endif
        private readonly IntPtr _modShiftName;
        private readonly IntPtr _modCtrlName;
        private readonly IntPtr _modAltName;
        private readonly IntPtr _modLogoName;

        private IntPtr _context;
        private IntPtr _keymap;
        private IntPtr _state;
        private bool _disposed;

        private WaylandXkbHelper(
            IntPtr libHandle,
            IntPtr context,
#if NET8_0_OR_GREATER
            IntPtr contextUnrefProc,
            IntPtr keymapNewFromStringProc,
            IntPtr keymapUnrefProc,
            IntPtr stateNewProc,
            IntPtr stateUnrefProc,
            IntPtr stateUpdateMaskProc,
            IntPtr keyGetOneSymProc,
            IntPtr keyGetUtf8Proc,
            IntPtr modNameIsActiveProc)
#else
            XkbContextUnrefDelegate contextUnref,
            XkbKeymapNewFromStringDelegate keymapNewFromString,
            XkbKeymapUnrefDelegate keymapUnref,
            XkbStateNewDelegate stateNew,
            XkbStateUnrefDelegate stateUnref,
            XkbStateUpdateMaskDelegate stateUpdateMask,
            XkbStateKeyGetOneSymDelegate keyGetOneSym,
            XkbStateKeyGetUtf8Delegate keyGetUtf8,
            XkbStateModNameIsActiveDelegate? modNameIsActive)
#endif
        {
            _libHandle = libHandle;
            _context = context;
#if NET8_0_OR_GREATER
            _contextUnrefProc = contextUnrefProc;
            _keymapNewFromStringProc = keymapNewFromStringProc;
            _keymapUnrefProc = keymapUnrefProc;
            _stateNewProc = stateNewProc;
            _stateUnrefProc = stateUnrefProc;
            _stateUpdateMaskProc = stateUpdateMaskProc;
            _keyGetOneSymProc = keyGetOneSymProc;
            _keyGetUtf8Proc = keyGetUtf8Proc;
            _modNameIsActiveProc = modNameIsActiveProc;
#else
            _contextUnref = contextUnref;
            _keymapNewFromString = keymapNewFromString;
            _keymapUnref = keymapUnref;
            _stateNew = stateNew;
            _stateUnref = stateUnref;
            _stateUpdateMask = stateUpdateMask;
            _keyGetOneSym = keyGetOneSym;
            _keyGetUtf8 = keyGetUtf8;
            _modNameIsActive = modNameIsActive;
#endif
            _modShiftName = WaylandNative.AllocUtf8String("Shift");
            _modCtrlName = WaylandNative.AllocUtf8String("Control");
            _modAltName = WaylandNative.AllocUtf8String("Mod1");
            _modLogoName = WaylandNative.AllocUtf8String("Mod4");
        }

        public bool HasState => !_disposed && _state != IntPtr.Zero;

        public static WaylandXkbHelper? TryLoad()
        {
            if (!PlatformInfo.IsLinux)
                return null;

            IntPtr lib = IntPtr.Zero;
            try
            {
                lib = X11Native.dlopen(WaylandNative.LibXkbCommon, X11Native.RTLD_LAZY | X11Native.RTLD_LOCAL);
                if (lib == IntPtr.Zero)
                    return null;

                IntPtr pCtxNew = X11Native.dlsym(lib, "xkb_context_new");
                IntPtr pCtxUnref = X11Native.dlsym(lib, "xkb_context_unref");
                IntPtr pKmNew = X11Native.dlsym(lib, "xkb_keymap_new_from_string");
                IntPtr pKmUnref = X11Native.dlsym(lib, "xkb_keymap_unref");
                IntPtr pStNew = X11Native.dlsym(lib, "xkb_state_new");
                IntPtr pStUnref = X11Native.dlsym(lib, "xkb_state_unref");
                IntPtr pStUpd = X11Native.dlsym(lib, "xkb_state_update_mask");
                IntPtr pSym = X11Native.dlsym(lib, "xkb_state_key_get_one_sym");
                IntPtr pUtf8 = X11Native.dlsym(lib, "xkb_state_key_get_utf8");
                IntPtr pModActive = X11Native.dlsym(lib, "xkb_state_mod_name_is_active");

                if (pCtxNew == IntPtr.Zero || pCtxUnref == IntPtr.Zero || pKmNew == IntPtr.Zero ||
                    pKmUnref == IntPtr.Zero || pStNew == IntPtr.Zero || pStUnref == IntPtr.Zero ||
                    pStUpd == IntPtr.Zero || pSym == IntPtr.Zero || pUtf8 == IntPtr.Zero)
                {
                    X11Native.dlclose(lib);
                    return null;
                }

#if NET8_0_OR_GREATER
                IntPtr ctx;
                unsafe
                {
                    ctx = ((delegate* unmanaged[Cdecl]<int, IntPtr>)pCtxNew)(0);
                }
                if (ctx == IntPtr.Zero)
                {
                    X11Native.dlclose(lib);
                    return null;
                }

                return new WaylandXkbHelper(
                    lib,
                    ctx,
                    pCtxUnref,
                    pKmNew,
                    pKmUnref,
                    pStNew,
                    pStUnref,
                    pStUpd,
                    pSym,
                    pUtf8,
                    pModActive);
#else
                var ctxNew = Marshal.GetDelegateForFunctionPointer<XkbContextNewDelegate>(pCtxNew);
                IntPtr ctx = ctxNew(0);
                if (ctx == IntPtr.Zero)
                {
                    X11Native.dlclose(lib);
                    return null;
                }

                return new WaylandXkbHelper(
                    lib,
                    ctx,
                    Marshal.GetDelegateForFunctionPointer<XkbContextUnrefDelegate>(pCtxUnref),
                    Marshal.GetDelegateForFunctionPointer<XkbKeymapNewFromStringDelegate>(pKmNew),
                    Marshal.GetDelegateForFunctionPointer<XkbKeymapUnrefDelegate>(pKmUnref),
                    Marshal.GetDelegateForFunctionPointer<XkbStateNewDelegate>(pStNew),
                    Marshal.GetDelegateForFunctionPointer<XkbStateUnrefDelegate>(pStUnref),
                    Marshal.GetDelegateForFunctionPointer<XkbStateUpdateMaskDelegate>(pStUpd),
                    Marshal.GetDelegateForFunctionPointer<XkbStateKeyGetOneSymDelegate>(pSym),
                    Marshal.GetDelegateForFunctionPointer<XkbStateKeyGetUtf8Delegate>(pUtf8),
                    pModActive != IntPtr.Zero
                        ? Marshal.GetDelegateForFunctionPointer<XkbStateModNameIsActiveDelegate>(pModActive)
                        : null);
#endif
            }
            catch
            {
                if (lib != IntPtr.Zero)
                    try { X11Native.dlclose(lib); } catch { }
                return null;
            }
        }

        public void LoadKeymapFromMemory(IntPtr mappedTextPtr)
        {
            if (_disposed || _context == IntPtr.Zero || mappedTextPtr == IntPtr.Zero)
                return;

#if NET8_0_OR_GREATER
            unsafe
            {
                IntPtr nextKeymap = ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, IntPtr>)_keymapNewFromStringProc)(
                    _context,
                    mappedTextPtr,
                    XkbKeymapFormatTextV1,
                    0);
                if (nextKeymap == IntPtr.Zero)
                    return;

                IntPtr nextState = ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)_stateNewProc)(nextKeymap);
                if (nextState == IntPtr.Zero)
                {
                    ((delegate* unmanaged[Cdecl]<IntPtr, void>)_keymapUnrefProc)(nextKeymap);
                    return;
                }

                if (_state != IntPtr.Zero)
                    ((delegate* unmanaged[Cdecl]<IntPtr, void>)_stateUnrefProc)(_state);
                if (_keymap != IntPtr.Zero)
                    ((delegate* unmanaged[Cdecl]<IntPtr, void>)_keymapUnrefProc)(_keymap);

                _keymap = nextKeymap;
                _state = nextState;
            }
#else
            IntPtr nextKeymap = _keymapNewFromString(_context, mappedTextPtr, XkbKeymapFormatTextV1, 0);
            if (nextKeymap == IntPtr.Zero)
                return;

            IntPtr nextState = _stateNew(nextKeymap);
            if (nextState == IntPtr.Zero)
            {
                _keymapUnref(nextKeymap);
                return;
            }

            if (_state != IntPtr.Zero)
                _stateUnref(_state);
            if (_keymap != IntPtr.Zero)
                _keymapUnref(_keymap);

            _keymap = nextKeymap;
            _state = nextState;
#endif
        }

        public void UpdateMask(uint depressed, uint latched, uint locked, uint group)
        {
            if (!_disposed && _state != IntPtr.Zero)
            {
#if NET8_0_OR_GREATER
                unsafe
                {
                    ((delegate* unmanaged[Cdecl]<IntPtr, uint, uint, uint, uint, uint, uint, uint>)_stateUpdateMaskProc)(
                        _state,
                        depressed,
                        latched,
                        locked,
                        0u,
                        0u,
                        group);
                }
#else
                _stateUpdateMask(_state, depressed, latched, locked, 0u, 0u, group);
#endif
            }
        }

        public uint GetOneKeySym(uint xkbKeyCode)
        {
            if (_disposed || _state == IntPtr.Zero)
                return 0u;

#if NET8_0_OR_GREATER
            unsafe
            {
                return ((delegate* unmanaged[Cdecl]<IntPtr, uint, uint>)_keyGetOneSymProc)(_state, xkbKeyCode);
            }
#else
            return _keyGetOneSym(_state, xkbKeyCode);
#endif
        }

        public unsafe string? GetUtf8String(uint xkbKeyCode)
        {
            if (_disposed || _state == IntPtr.Zero)
                return null;

            byte* stackBuf = stackalloc byte[64];
#if NET8_0_OR_GREATER
            int len = ((delegate* unmanaged[Cdecl]<IntPtr, uint, IntPtr, UIntPtr, int>)_keyGetUtf8Proc)(
                _state,
                xkbKeyCode,
                new IntPtr(stackBuf),
                new UIntPtr(64u));
            if (len <= 0)
                return null;

            int copyLen = Math.Min(len, 63);
            return Encoding.UTF8.GetString(stackBuf, copyLen);
#else
            int len = _keyGetUtf8(_state, xkbKeyCode, new IntPtr(stackBuf), new UIntPtr(64u));
            if (len <= 0)
                return null;

            int copyLen = Math.Min(len, 63);
            byte[] managed = new byte[copyLen];
            Marshal.Copy(new IntPtr(stackBuf), managed, 0, copyLen);
            return Encoding.UTF8.GetString(managed);
#endif
        }

        public MacKeyModifiers QueryActiveModifiers()
        {
#if NET8_0_OR_GREATER
            if (_disposed || _state == IntPtr.Zero || _modNameIsActiveProc == IntPtr.Zero)
                return MacKeyModifiers.None;

            MacKeyModifiers mods = MacKeyModifiers.None;
            unsafe
            {
                var modNameIsActive = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int>)_modNameIsActiveProc;
                if (modNameIsActive(_state, _modShiftName, XkbStateModsEffective) > 0) mods |= MacKeyModifiers.Shift;
                if (modNameIsActive(_state, _modCtrlName, XkbStateModsEffective) > 0) mods |= MacKeyModifiers.Control;
                if (modNameIsActive(_state, _modAltName, XkbStateModsEffective) > 0) mods |= MacKeyModifiers.Alt;
                if (modNameIsActive(_state, _modLogoName, XkbStateModsEffective) > 0) mods |= MacKeyModifiers.Meta;
            }
            return mods;
#else
            if (_disposed || _state == IntPtr.Zero || _modNameIsActive == null)
                return MacKeyModifiers.None;

            MacKeyModifiers mods = MacKeyModifiers.None;
            if (_modNameIsActive(_state, _modShiftName, XkbStateModsEffective) > 0) mods |= MacKeyModifiers.Shift;
            if (_modNameIsActive(_state, _modCtrlName, XkbStateModsEffective) > 0) mods |= MacKeyModifiers.Control;
            if (_modNameIsActive(_state, _modAltName, XkbStateModsEffective) > 0) mods |= MacKeyModifiers.Alt;
            if (_modNameIsActive(_state, _modLogoName, XkbStateModsEffective) > 0) mods |= MacKeyModifiers.Meta;
            return mods;
#endif
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

#if NET8_0_OR_GREATER
            if (_state != IntPtr.Zero)
            {
                try { unsafe { ((delegate* unmanaged[Cdecl]<IntPtr, void>)_stateUnrefProc)(_state); } } catch { }
                _state = IntPtr.Zero;
            }
            if (_keymap != IntPtr.Zero)
            {
                try { unsafe { ((delegate* unmanaged[Cdecl]<IntPtr, void>)_keymapUnrefProc)(_keymap); } } catch { }
                _keymap = IntPtr.Zero;
            }
            if (_context != IntPtr.Zero)
            {
                try { unsafe { ((delegate* unmanaged[Cdecl]<IntPtr, void>)_contextUnrefProc)(_context); } } catch { }
                _context = IntPtr.Zero;
            }
#else
            if (_state != IntPtr.Zero) { try { _stateUnref(_state); } catch { } _state = IntPtr.Zero; }
            if (_keymap != IntPtr.Zero) { try { _keymapUnref(_keymap); } catch { } _keymap = IntPtr.Zero; }
            if (_context != IntPtr.Zero) { try { _contextUnref(_context); } catch { } _context = IntPtr.Zero; }
#endif

            if (_modShiftName != IntPtr.Zero) Marshal.FreeHGlobal(_modShiftName);
            if (_modCtrlName != IntPtr.Zero) Marshal.FreeHGlobal(_modCtrlName);
            if (_modAltName != IntPtr.Zero) Marshal.FreeHGlobal(_modAltName);
            if (_modLogoName != IntPtr.Zero) Marshal.FreeHGlobal(_modLogoName);

            if (_libHandle != IntPtr.Zero)
                try { X11Native.dlclose(_libHandle); } catch { }
        }
    }
}

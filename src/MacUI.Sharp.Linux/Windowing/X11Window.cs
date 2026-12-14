using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Pure helper methods for converting device-independent IME caret anchor rectangles
/// into physical X11 XIM <c>XNSpotLocation</c> pixel coordinates.
/// </summary>
public static class X11ImeHelper
{
    /// <summary>
    /// Converts a DIP-space caret rectangle into physical client pixel coordinates (<see cref="X11Native.XPoint"/>)
    /// anchored at the caret bottom-left <c>(X, Bottom)</c> for XIM <c>XNSpotLocation</c>.
    /// </summary>
    public static X11Native.XPoint ComputePhysicalSpotPoint(MacRect dipRect, float dpiScale)
    {
        float scale = float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0f
            ? 1f
            : dpiScale;

        float safeX = float.IsNaN(dipRect.X) || float.IsInfinity(dipRect.X) ? 0f : dipRect.X;
        float safeY = float.IsNaN(dipRect.Y) || float.IsInfinity(dipRect.Y) ? 0f : dipRect.Y;
        float safeH = float.IsNaN(dipRect.Height) || float.IsInfinity(dipRect.Height) || dipRect.Height < 0f
            ? 0f
            : dipRect.Height;

        float bottom = safeY + safeH;
        if (float.IsNaN(bottom) || float.IsInfinity(bottom))
            bottom = 0f;

        double scaledX = Math.Round((double)safeX * scale);
        double scaledY = Math.Round((double)bottom * scale);

        int clampedX = (int)MathHelper.Clamp(scaledX, 0.0, short.MaxValue);
        int clampedY = (int)MathHelper.Clamp(scaledY, 0.0, short.MaxValue);

        return new X11Native.XPoint
        {
            x = (short)clampedX,
            y = (short)clampedY
        };
    }
}

/// <summary>
/// Native Linux X11 desktop window supporting 32-bit ARGB TrueColor visuals, borderless CSD chrome,
/// <c>_NET_WM_MOVERESIZE</c> drag/resize, DPI scaling, and GPU/CPU presentation.
/// </summary>
public sealed class X11Window :
    IPlatformWindow,
    IPerformanceWindowCapability,
    IDirtyRectPresentCapability,
    IPointerCaptureLossCapability,
    IAdvancedWindowCapability,
    IWindowTitleBarThemeCapability,
    IWindowAttentionCapability,
    IWindowSizeConstraintsCapability,
    IOsDragDropCapability,
    IOsPopupHostCapability
{
    private const float DefaultResizeBorderDip = 6f;
    private const long DoubleClickThresholdMs = 400;
    private const float DoubleClickMaxDistancePx = 4f;
    private const int X11UnmapNotify = X11Native.UnmapNotify;
    private const int X11MapNotify = X11Native.MapNotify;
    private const int MaxSnapshotDimension = 16384;
    private const int MaxConsecutiveGpuContextLosses = 2;
    private const double ResourceManagerProbeIntervalSeconds = 0.5;
    private const int UnconstrainedMaxHintDimension = 32767;
    private const long BaseWindowEventMask =
        X11Native.ExposureMask |
        X11Native.StructureNotifyMask |
        X11Native.PropertyChangeMask |
        X11Native.KeyPressMask |
        X11Native.KeyReleaseMask |
        X11Native.ButtonPressMask |
        X11Native.ButtonReleaseMask |
        X11Native.PointerMotionMask |
        X11Native.EnterWindowMask |
        X11Native.LeaveWindowMask |
        X11Native.FocusChangeMask;

    private static readonly char[] s_xftTrimChars = { ' ', '\t', '\r', '\n', '\0' };
    private static readonly object s_dbusSendResolveLock = new();
    private static readonly object s_localeInitLock = new();
    private static readonly object s_modalChildrenLock = new();
    private static readonly Dictionary<IntPtr, X11Window> s_activeModalChildByOwner = new();
    private static readonly Dictionary<IntPtr, List<X11Window>> s_modalChildStackByOwner = new();
    private static volatile bool s_localeInitialized;
    private static bool s_dbusSendResolved;
    private static string? s_dbusSendPath;
    private static string? s_unityDesktopId;
    private static volatile SKPixelGeometry _detectedLinuxPixelGeometry = SKPixelGeometry.RgbHorizontal;
    private static float s_lastNotifiedDpiScale = 1f;

    private readonly IntPtr _display;
    private readonly int _screen;
    private readonly IntPtr _rootWindow;
    private readonly MacWindowOptions _windowOptions;
    private readonly MacPlatformOptions _platformOptions;
    private IntPtr _colormap;
    private IntPtr _visualInfoPtr;
    private readonly X11Native.XVisualInfo _visualInfo;
    private readonly bool _has32BitArgb;
    private ISurfacePresenter _presenter;
    private BackendSelectionResult _backendDiagnostics;
    private bool _isRecoveringPresenter;
    private int _consecutiveContextLossCount;
    private readonly X11Clipboard _clipboard;
    private readonly X11NativeChildHost _nativeChildHost;
    private readonly LinuxAccessibilityBridge _accessibilityBridge;
    private readonly LinuxSystemThemeProvider _systemThemeProvider;
    private readonly X11SmoothScrollTracker _smoothScrollTracker = new();
    private readonly X11XdndManager _xdndManager = new();

    private readonly IntPtr _wmProtocolsAtom;
    private readonly IntPtr _wmDeleteWindowAtom;
    private readonly IntPtr _netWmPingAtom;
    private readonly IntPtr _utf8StringAtom;
    private readonly IntPtr _netWmNameAtom;
    private readonly IntPtr _netWmIconNameAtom;
    private readonly IntPtr _netWmStateAtom;
    private readonly IntPtr _netWmStateMaxHorzAtom;
    private readonly IntPtr _netWmStateMaxVertAtom;
    private readonly IntPtr _netWmStateHiddenAtom;
    private readonly IntPtr _netWmStateFullscreenAtom;
    private readonly IntPtr _netWmStateModalAtom;
    private readonly IntPtr _netWmStateAboveAtom;
    private readonly IntPtr _netWmStateSkipTaskbarAtom;
    private readonly IntPtr _netWmStateDemandsAttentionAtom;
    private readonly IntPtr _netActiveWindowAtom;
    private readonly IntPtr _netWmWindowOpacityAtom;
    private readonly IntPtr _netWmAllowedActionsAtom;
    private readonly IntPtr _netWmActionMoveAtom;
    private readonly IntPtr _netWmActionResizeAtom;
    private readonly IntPtr _netWmActionMinimizeAtom;
    private readonly IntPtr _netWmActionMaxHorzAtom;
    private readonly IntPtr _netWmActionMaxVertAtom;
    private readonly IntPtr _netWmActionFullscreenAtom;
    private readonly IntPtr _netWmActionCloseAtom;
    private readonly IntPtr _motifWmHintsAtom;
    private readonly IntPtr _gtkThemeVariantAtom;
    private readonly IntPtr _netWmMoveResizeAtom;
    private readonly IntPtr _netWmIconAtom;
    private readonly IntPtr _netWmIconGeometryAtom;
    private readonly IntPtr _netWorkareaAtom;
    private readonly IntPtr _kdeBlurBehindRegionAtom;
    private readonly IntPtr _resourceManagerAtom;

    // Xdnd v5 Drag & Drop atoms
    private readonly IntPtr _xdndAwareAtom;
    private readonly IntPtr _xdndEnterAtom;
    private readonly IntPtr _xdndPositionAtom;
    private readonly IntPtr _xdndStatusAtom;
    private readonly IntPtr _xdndDropAtom;
    private readonly IntPtr _xdndLeaveAtom;
    private readonly IntPtr _xdndSelectionAtom;
    private readonly IntPtr _xdndFinishedAtom;
    private readonly IntPtr _xdndTypeListAtom;
    private readonly IntPtr _xdndActionCopyAtom;
    private readonly IntPtr _xdndActionMoveAtom;
    private readonly IntPtr _xdndActionLinkAtom;
    private readonly IntPtr _textUriListAtom;
    private readonly IntPtr _textPlainAtom;
    private readonly IntPtr _textPlainUtf8Atom;
    private readonly IntPtr _stringAtom;
    private readonly IntPtr _incrAtom;
    private readonly IntPtr _xdndDataPropertyAtom;

    private IntPtr _xdndSourceWindow;
    private bool _xdndSupportsUriList;
    private bool _xdndSupportsText;
    private IntPtr _xdndPreferredTextAtom;
    private bool _xdndEnteredRaised;
    private MacDragDropEffects _xdndAllowedEffects = MacDragDropEffects.Copy;
    private MacDragDropEffects _xdndLastAcceptedEffects = MacDragDropEffects.None;
    private MacKeyModifiers _xdndLastModifiers = MacKeyModifiers.None;
    private IntPtr _xdndPendingTargetAtom;
    private MacPoint _xdndLastDropPositionDip;

    private readonly List<X11OsPopupWindow> _ownedPopups = new();

    private MacWindowBackdropType _activeBackdrop;
    private MacTaskbarProgressState _taskbarProgressState = MacTaskbarProgressState.None;
    private double _taskbarProgressValue;
    private readonly object _taskbarSync = new();
    private int _taskbarDispatchActive;
    private bool _taskbarUpdatePending;
    private MacTaskbarProgressState _pendingTaskbarState;
    private double _pendingTaskbarValue;
    private MacImageSource? _windowIcon;
    private MacImageSource? _taskbarOverlayIcon;
    private string? _taskbarOverlayDescription;
    private bool _demandsAttention;

    private IntPtr _window;
    private bool _hasActiveCursor;
    private MacCursorType _activeCursorType;
    private int _cachedCursorPixelSize;
    private Dictionary<MacCursorType, IntPtr>? _cursorCache;
    private int _xiOpcode;
    private bool _xinput2SmoothScrollActive;
    private MacPoint _lastPointerPosDip;
    private bool _hasLastPointerPos;
    private int _xrandrEventBase = -1;
    private int _maxWidth;
    private int _maxHeight;
    private IntPtr _xim;
    private IntPtr _xic;
    private IntPtr _ximFontSet;
    private bool _ximUsesPreeditPosition;
    private readonly bool _detectableAutoRepeatEnabled;
    private readonly HashSet<uint> _pressedKeyCodes = new();
    private uint _pendingRepeatKeyCode;
    private IntPtr _pendingRepeatTime;
    private uint _pressedButtonMask;
    private MacRect _imeCaretRectDip;
    private int _imeSpotX;
    private int _imeSpotY;
    private bool _hasAppliedImeSpot;
    private X11Native.XPoint _lastAppliedImeSpot;
    private int _pixelWidth;
    private int _pixelHeight;
    private float _dpiScale;
    private float _lastObservedResourceDpiScale;
    private long _lastResourceManagerProbeTimestamp;
    private MacWindowState _windowState = MacWindowState.Normal;
    private bool _isActive = true;
    private string _title;
    private bool _isShown;
    private bool _isClosed;
    private int _disposeState;
    private volatile bool _disposed;
    private bool _needsRender = true;
    private bool _hasLastClick;
    private long _lastClickTimeMs;
    private uint _lastClickButton;
    private int _lastClickCount;
    private MacPoint _lastClickPos;
    private MacWindowMinimizeEffect _minimizeEffect;
    private int _minimizeEffectDurationMs;
    private MacWindowMaximizeEffect _maximizeEffect;
    private int _maximizeEffectDurationMs;
    private readonly int _meshColumns;
    private readonly int _meshRows;
    private bool _isPlayingTransition;
    private bool _isCapturingSnapshot;
    private bool _topMost;
    private bool _showInTaskbar = true;
    private float _windowOpacity = 1f;
    private bool _clickThrough;
    private bool _canMinimize = true;
    private bool _canMaximize = true;
    private MacWindowState _preFullscreenState = MacWindowState.Normal;
    private bool _pendingStartFullscreen;
    private SKImage? _minimizedSnapshot;
    private MacRect _preMinimizeScreenRect;
    private MacRect _savedNormalScreenRect;
    private bool _hasSavedNormalScreenRect;
    private MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private MacFrameRateLimitMode _frameRateMode = MacFrameRateLimitMode.AutoVSync;
    private int _configuredTargetFps;
    private int _detectedDisplayHz = 60;
    private double _scheduledWakeDeadlineMs = double.NaN;

    internal X11Window(IntPtr display, MacWindowOptions windowOptions, MacPlatformOptions platformOptions)
    {
        if (display == IntPtr.Zero)
            throw new InvalidOperationException("X11 Display handle is null.");

        _display = display;
        _windowOptions = windowOptions ?? throw new ArgumentNullException(nameof(windowOptions));
        _platformOptions = platformOptions ?? new MacPlatformOptions();
        _title = windowOptions.Title ?? "MacUI.Sharp";

        MacWindowTransitionOptions transitions = _windowOptions.TransitionOptions ?? new MacWindowTransitionOptions();
        _minimizeEffect = transitions.MinimizeEffect;
        _minimizeEffectDurationMs = MathHelper.Clamp(transitions.DurationMs > 0 ? transitions.DurationMs : 360, 60, 3000);
        _maximizeEffect = transitions.MaximizeEffect;
        _maximizeEffectDurationMs = MathHelper.Clamp(transitions.MaximizeDurationMs > 0 ? transitions.MaximizeDurationMs : 280, 60, 3000);
        _meshColumns = MathHelper.Clamp(transitions.MeshColumns > 0 ? transitions.MeshColumns : 24, 4, 128);
        _meshRows = MathHelper.Clamp(transitions.MeshRows > 0 ? transitions.MeshRows : 32, 4, 128);

        _screen = X11Native.XDefaultScreen(_display);
        _rootWindow = X11Native.XRootWindow(_display, _screen);
        _resourceManagerAtom = X11Native.XInternAtom(_display, "RESOURCE_MANAGER", false);
        string? initialResources = PlatformInfo.IsLinux
            ? TryReadResourceManagerString(_display, _rootWindow, _resourceManagerAtom)
            : null;
        _detectedLinuxPixelGeometry = ParseXftRgbaPixelGeometry(initialResources);
        if (PlatformInfo.IsLinux)
            SkiaSurfaceHost.PlatformPixelGeometryDetector ??= DetectLinuxPixelGeometry;

        _lastObservedResourceDpiScale = ResolveDpiScaleFromResources(initialResources);
        _lastResourceManagerProbeTimestamp = Stopwatch.GetTimestamp();
        _dpiScale = _platformOptions.EnablePerMonitorDpi ? _lastObservedResourceDpiScale : 1f;
        _detectedDisplayHz = PlatformInfo.IsLinux ? X11Native.QueryDisplayRefreshRate(_display) : 60;
        _performanceMode = _platformOptions.PerformanceMode;
        _frameRateMode = _platformOptions.FrameRateMode;
        _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(_platformOptions.TargetFps);

        if (PlatformInfo.IsLinux)
        {
            try
            {
                if (X11Native.XkbSetDetectableAutoRepeat(_display, true, out bool supported) && supported)
                    _detectableAutoRepeatEnabled = true;
            }
            catch
            {
                _detectableAutoRepeatEnabled = false;
            }
        }

        _wmProtocolsAtom = X11Native.XInternAtom(_display, "WM_PROTOCOLS", false);
        _wmDeleteWindowAtom = X11Native.XInternAtom(_display, "WM_DELETE_WINDOW", false);
        _netWmPingAtom = X11Native.XInternAtom(_display, "_NET_WM_PING", false);
        _utf8StringAtom = X11Native.XInternAtom(_display, "UTF8_STRING", false);
        _netWmNameAtom = X11Native.XInternAtom(_display, "_NET_WM_NAME", false);
        _netWmIconNameAtom = X11Native.XInternAtom(_display, "_NET_WM_ICON_NAME", false);
        _netWmStateAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE", false);
        _netWmStateMaxHorzAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_MAXIMIZED_HORZ", false);
        _netWmStateMaxVertAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_MAXIMIZED_VERT", false);
        _netWmStateHiddenAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_HIDDEN", false);
        _netWmStateFullscreenAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_FULLSCREEN", false);
        _netWmStateModalAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_MODAL", false);
        _netWmStateAboveAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_ABOVE", false);
        _netWmStateSkipTaskbarAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_SKIP_TASKBAR", false);
        _netWmStateDemandsAttentionAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_DEMANDS_ATTENTION", false);
        _netActiveWindowAtom = X11Native.XInternAtom(_display, "_NET_ACTIVE_WINDOW", false);
        _netWmWindowOpacityAtom = X11Native.XInternAtom(_display, "_NET_WM_WINDOW_OPACITY", false);
        _netWmAllowedActionsAtom = X11Native.XInternAtom(_display, "_NET_WM_ALLOWED_ACTIONS", false);
        _netWmActionMoveAtom = X11Native.XInternAtom(_display, "_NET_WM_ACTION_MOVE", false);
        _netWmActionResizeAtom = X11Native.XInternAtom(_display, "_NET_WM_ACTION_RESIZE", false);
        _netWmActionMinimizeAtom = X11Native.XInternAtom(_display, "_NET_WM_ACTION_MINIMIZE", false);
        _netWmActionMaxHorzAtom = X11Native.XInternAtom(_display, "_NET_WM_ACTION_MAXIMIZE_HORZ", false);
        _netWmActionMaxVertAtom = X11Native.XInternAtom(_display, "_NET_WM_ACTION_MAXIMIZE_VERT", false);
        _netWmActionFullscreenAtom = X11Native.XInternAtom(_display, "_NET_WM_ACTION_FULLSCREEN", false);
        _netWmActionCloseAtom = X11Native.XInternAtom(_display, "_NET_WM_ACTION_CLOSE", false);
        _motifWmHintsAtom = X11Native.XInternAtom(_display, "_MOTIF_WM_HINTS", false);
        _gtkThemeVariantAtom = X11Native.XInternAtom(_display, "_GTK_THEME_VARIANT", false);
        _netWmMoveResizeAtom = X11Native.XInternAtom(_display, "_NET_WM_MOVERESIZE", false);
        _netWmIconAtom = X11Native.XInternAtom(_display, "_NET_WM_ICON", false);
        _netWmIconGeometryAtom = X11Native.XInternAtom(_display, "_NET_WM_ICON_GEOMETRY", false);
        _netWorkareaAtom = X11Native.XInternAtom(_display, "_NET_WORKAREA", false);
        _kdeBlurBehindRegionAtom = X11Native.XInternAtom(_display, "_KDE_NET_WM_BLUR_BEHIND_REGION", false);

        // Xdnd v5 protocol atoms
        _xdndAwareAtom = X11Native.XInternAtom(_display, "XdndAware", false);
        _xdndEnterAtom = X11Native.XInternAtom(_display, "XdndEnter", false);
        _xdndPositionAtom = X11Native.XInternAtom(_display, "XdndPosition", false);
        _xdndStatusAtom = X11Native.XInternAtom(_display, "XdndStatus", false);
        _xdndDropAtom = X11Native.XInternAtom(_display, "XdndDrop", false);
        _xdndLeaveAtom = X11Native.XInternAtom(_display, "XdndLeave", false);
        _xdndSelectionAtom = X11Native.XInternAtom(_display, "XdndSelection", false);
        _xdndFinishedAtom = X11Native.XInternAtom(_display, "XdndFinished", false);
        _xdndTypeListAtom = X11Native.XInternAtom(_display, "XdndTypeList", false);
        _xdndActionCopyAtom = X11Native.XInternAtom(_display, "XdndActionCopy", false);
        _xdndActionMoveAtom = X11Native.XInternAtom(_display, "XdndActionMove", false);
        _xdndActionLinkAtom = X11Native.XInternAtom(_display, "XdndActionLink", false);
        _textUriListAtom = X11Native.XInternAtom(_display, "text/uri-list", false);
        _textPlainAtom = X11Native.XInternAtom(_display, "text/plain", false);
        _textPlainUtf8Atom = X11Native.XInternAtom(_display, "text/plain;charset=utf-8", false);
        _stringAtom = new IntPtr(X11Native.XA_STRING);
        _incrAtom = X11Native.XInternAtom(_display, "INCR", false);
        _xdndDataPropertyAtom = X11Native.XInternAtom(_display, "MACUI_XDND_DATA", false);

        _maxWidth = Math.Max(0, _windowOptions.MaxWidth);
        _maxHeight = Math.Max(0, _windowOptions.MaxHeight);
        _topMost = _windowOptions.TopMost;
        _showInTaskbar = _windowOptions.ShowInTaskbar;
        _canMinimize = _windowOptions.CanMinimize;
        _canMaximize = _windowOptions.CanMaximize;
        _windowOpacity = SanitizeWindowOpacity(_windowOptions.WindowOpacity);
        _clickThrough = _windowOptions.ClickThrough;
        _pendingStartFullscreen = _windowOptions.StartFullscreen;
        if (_pendingStartFullscreen)
            _windowState = MacWindowState.Fullscreen;

        _pixelWidth = Math.Max(1, (int)Math.Round(_windowOptions.Width * _dpiScale));
        _pixelHeight = Math.Max(1, (int)Math.Round(_windowOptions.Height * _dpiScale));

        X11Native.XVisualInfo visualInfo;
        _has32BitArgb = X11Native.XMatchVisualInfo(_display, _screen, 32, X11Native.TrueColor, out visualInfo) != 0;
        if (!_has32BitArgb)
        {
            int defaultDepth = X11Native.XDefaultDepth(_display, _screen);
            if (X11Native.XMatchVisualInfo(_display, _screen, defaultDepth, X11Native.TrueColor, out visualInfo) == 0)
            {
                IntPtr defaultVisual = X11Native.XDefaultVisual(_display, _screen);
                IntPtr defaultVisualId = IntPtr.Zero;
                if (defaultVisual != IntPtr.Zero)
                {
                    try { defaultVisualId = X11Native.XVisualIDFromVisual(defaultVisual); } catch { }
                }

                visualInfo = new X11Native.XVisualInfo
                {
                    visual = defaultVisual,
                    visualid = defaultVisualId,
                    screen = _screen,
                    depth = defaultDepth,
                    c_class = X11Native.TrueColor
                };
            }
        }

        _visualInfo = visualInfo;
        _visualInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<X11Native.XVisualInfo>());
        Marshal.StructureToPtr<X11Native.XVisualInfo>(visualInfo, _visualInfoPtr, false);

        _colormap = X11Native.XCreateColormap(_display, _rootWindow, visualInfo.visual, X11Native.AllocNone);

        var attrs = new X11Native.XSetWindowAttributes
        {
            colormap = _colormap,
            border_pixel = IntPtr.Zero,
            background_pixel = IntPtr.Zero,
            event_mask = new IntPtr(BaseWindowEventMask)
        };

        int x = 100;
        int y = 100;
        bool hasExplicitInitialPosition = false;
        if (_windowOptions.InitialPosition.HasValue)
        {
            MacPoint initPos = _windowOptions.InitialPosition.Value;
            if (!float.IsNaN(initPos.X) && !float.IsInfinity(initPos.X) &&
                !float.IsNaN(initPos.Y) && !float.IsInfinity(initPos.Y))
            {
                x = (int)Math.Round(initPos.X * _dpiScale);
                y = (int)Math.Round(initPos.Y * _dpiScale);
                hasExplicitInitialPosition = true;
            }
        }

        if (!hasExplicitInitialPosition && _windowOptions.StartCentered)
        {
            ResolveStartCenteredPosition(out x, out y);
        }

        ulong valueMask = X11Native.CWColormap | X11Native.CWBorderPixel | X11Native.CWBackPixel | X11Native.CWEventMask;
        _window = X11Native.XCreateWindow(
            _display,
            _rootWindow,
            x,
            y,
            (uint)_pixelWidth,
            (uint)_pixelHeight,
            0,
            visualInfo.depth,
            (uint)X11Native.InputOutput,
            visualInfo.visual,
            new UIntPtr(valueMask),
            ref attrs);

        if (_window == IntPtr.Zero)
        {
            DisposeNativeResources();
            throw new InvalidOperationException("XCreateWindow failed to create Linux X11 window.");
        }

        _clipboard = new X11Clipboard(_display, _window);
        _nativeChildHost = new X11NativeChildHost(_display, _window, _rootWindow);
        _accessibilityBridge = new LinuxAccessibilityBridge(_window);
        _systemThemeProvider = new LinuxSystemThemeProvider();

        ApplyWindowTitle(_title);

        var wmProtocols = new List<IntPtr>(2);
        if (_wmDeleteWindowAtom != IntPtr.Zero)
            wmProtocols.Add(_wmDeleteWindowAtom);
        if (_netWmPingAtom != IntPtr.Zero)
            wmProtocols.Add(_netWmPingAtom);
        if (wmProtocols.Count > 0)
            X11Native.XSetWMProtocols(_display, _window, wmProtocols.ToArray(), wmProtocols.Count);

        AdvertiseXdndAware();
        ApplySizeHints();
        ApplyOwnerAndModalHints();
        ApplyWindowChromeConstraints();
        ApplyNetWmStateProperties();

        if (_windowOpacity < 0.9999f)
            ApplyWindowOpacityProperty();

        if (_clickThrough)
            X11Native.TrySetClickThroughInputShape(_display, _window);

        if (_windowOptions.Icon != null)
            SetWindowIcon(_windowOptions.Icon);

        if (_windowOptions.Backdrop != MacWindowBackdropType.None)
            SetBackdrop(_windowOptions.Backdrop);

        if (hasExplicitInitialPosition || _windowOptions.StartCentered)
            X11Native.XMoveWindow(_display, _window, x, y);

        InitializeXim();
        InitializeXInput2();
        InitializeXRandRHotplug();

        if (PlatformInfo.IsLinux)
            _systemThemeProvider.StartWatching(OnSystemThemeChanged);

        X11Native.XFlush(_display);

        var (presenter, diagnostics) = CreateWindowPresenter(visualInfo);

        _presenter = presenter;
        _backendDiagnostics = diagnostics;

        ApplyPerformanceMode(_performanceMode);
        ApplyFrameRatePolicy(_frameRateMode, _configuredTargetFps);

        float prevNotifiedDpi = Interlocked.Exchange(ref s_lastNotifiedDpiScale, _dpiScale);
        if (Math.Abs(_dpiScale - prevNotifiedDpi) > 0.01f)
            MacConfig.NotifyDpiScaleChanged(prevNotifiedDpi, _dpiScale);
    }

    public IntPtr NativeHandle => _window;

    public MacSize ClientSize => new(_pixelWidth / _dpiScale, _pixelHeight / _dpiScale);

    public float DpiScale => _dpiScale;

    public bool SupportsPerPixelTransparency => _has32BitArgb;

    public MacWindowState WindowState => _windowState;

    public bool IsActive => _isActive;

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            if (!_disposed && _window != IntPtr.Zero)
            {
                ApplyWindowTitle(_title);
                X11Native.XFlush(_display);
            }
        }
    }

    public RenderBackendType ActiveBackend => _presenter.BackendType;

    public string RendererDescription => _presenter.RendererDescription;

    public BackendSelectionResult BackendDiagnostics => _backendDiagnostics;

    public IMacClipboard Clipboard => _clipboard;

    public IMacNativeChildHost? NativeChildHost => _nativeChildHost;

    public IMacAccessibilityProvider? AccessibilityProvider
    {
        get => _accessibilityBridge.Provider;
        set => _accessibilityBridge.Provider = value;
    }

    /// <summary>Gets the AT-SPI2 accessibility bridge attached to this X11 window.</summary>
    public LinuxAccessibilityBridge AccessibilityBridge => _accessibilityBridge;

    /// <summary>Gets the active window backdrop material.</summary>
    public MacWindowBackdropType ActiveBackdrop => _activeBackdrop;

    /// <summary>Gets the current taskbar progress state.</summary>
    public MacTaskbarProgressState TaskbarProgressState => _taskbarProgressState;

    /// <summary>Gets the current normalized taskbar progress value (<c>0.0..1.0</c>).</summary>
    public double TaskbarProgressValue => _taskbarProgressValue;

    /// <summary>Gets the currently applied native window icon, if any.</summary>
    public MacImageSource? CurrentIcon => _windowIcon;

    /// <summary>Gets the currently stored taskbar overlay badge icon, if any.</summary>
    public MacImageSource? TaskbarOverlayIcon => _taskbarOverlayIcon;

    /// <summary>Gets the accessibility description associated with <see cref="TaskbarOverlayIcon"/>.</summary>
    public string? TaskbarOverlayDescription => _taskbarOverlayDescription;

    public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }

    public Func<bool>? HasPendingRenderCallback { get; set; }

    /// <inheritdoc />
    public bool SupportsPreservedBackBuffer =>
        !_isCapturingSnapshot &&
        (_presenter is IRetainedSurfaceCapability retained
            ? retained.SupportsPreservedBackBuffer
            : _presenter.BackendType == RenderBackendType.Software);

    /// <inheritdoc />
    public bool IsRetainedGpuLayerActive =>
        _presenter is IRetainedSurfaceCapability retained && retained.IsRetainedGpuLayerActive;

    /// <inheritdoc />
    public long GpuResourceCacheBytes =>
        _presenter is IRetainedSurfaceCapability retained ? retained.GpuResourceCacheBytes : 0L;

    /// <inheritdoc />
    public Func<double?>? NextWakeDelayProvider { get; set; }

    public MacWindowMinimizeEffect MinimizeEffect
    {
        get => _minimizeEffect;
        set => _minimizeEffect = value;
    }

    public int MinimizeEffectDurationMs
    {
        get => _minimizeEffectDurationMs;
        set => _minimizeEffectDurationMs = MathHelper.Clamp(value, 60, 3000);
    }

    public MacWindowMaximizeEffect MaximizeEffect
    {
        get => _maximizeEffect;
        set => _maximizeEffect = value;
    }

    public int MaximizeEffectDurationMs
    {
        get => _maximizeEffectDurationMs;
        set => _maximizeEffectDurationMs = MathHelper.Clamp(value, 60, 3000);
    }

    internal bool IsClosed => _isClosed || _disposed;
    internal bool NeedsRender => _needsRender;
    internal bool RenderOnDemand => _platformOptions.RenderOnDemand;
    internal int DetectedDisplayHz => _detectedDisplayHz;
    internal bool CanRender => !_disposed && !_isClosed && _isShown && _window != IntPtr.Zero && _pixelWidth > 0 && _pixelHeight > 0;
    internal bool ShouldRenderFrame => GetNextWakeDelaySeconds() is double delay && delay <= 0.0005;
    internal MacRect ImeCaretRectDip => _imeCaretRectDip;
    internal (int X, int Y) ImeSpotPixel => (_imeSpotX, _imeSpotY);
    internal bool XimUsesPreeditPosition => _ximUsesPreeditPosition;
    internal int XInput2Opcode => _xiOpcode;
    internal bool IsXInput2SmoothScrollActive => _xinput2SmoothScrollActive;
    internal int XRandREventBase => _xrandrEventBase;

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

    public event Action<IMacCanvas, MacSize, float>? RenderFrame;
    public event Action<MacSize>? Resized;
    public event Action<float>? DpiChanged;
    public event Action<MacPointerEventArgs>? PointerMoved;
    public event Action<MacPointerEventArgs>? PointerPressed;
    public event Action<MacPointerEventArgs>? PointerReleased;
    public event Action? PointerExited;
    public event Action? PointerCaptureLost;
    public event Action<MacScrollEventArgs>? ScrollWheel;
    public event Action<MacKeyEventArgs>? KeyDown;
    public event Action<MacKeyEventArgs>? KeyUp;
    public event Action<MacTextInputEventArgs>? TextInput;
    public event Action<MacImeCompositionEventArgs>? ImeComposition;
    public event Action<bool>? ActivationChanged;
    public event Action<MacWindowClosingEventArgs>? Closing;
    public event Action<MacFileDropEventArgs>? FilesDropped;
    public event Action<MacDragEventArgs>? OsDragEntered;
    public event Action<MacDragEventArgs>? OsDragOver;
    public event Action? OsDragLeft;
    public event Action<MacDragEventArgs>? OsDropped;
    public event Action<MacThemeMode>? SystemThemeChanged;
    public event Action? Closed;

    /// <inheritdoc />
    public bool SupportsOsTopLevelPopups =>
        PlatformInfo.IsLinux && !_disposed && _display != IntPtr.Zero && _window != IntPtr.Zero;

    /// <inheritdoc />
    public IOsPopupWindow? CreateOsPopup(MacRect dipBoundsRelativeToOwner)
    {
        if (!SupportsOsTopLevelPopups)
            return null;

        var popup = new X11OsPopupWindow(
            _display,
            _screen,
            _rootWindow,
            _window,
            () => _dpiScale,
            () => _performanceMode,
            dipBoundsRelativeToOwner,
            OnOwnedPopupDisposed);

        lock (_ownedPopups)
        {
            _ownedPopups.Add(popup);
        }

        return popup;
    }

    /// <inheritdoc />
    public MacPoint Position
    {
        get
        {
            if (_disposed || _window == IntPtr.Zero)
                return MacPoint.Zero;

            float scale = _dpiScale > 0f ? _dpiScale : 1f;
            try
            {
                if (X11Native.XTranslateCoordinates(_display, _window, _rootWindow, 0, 0, out int rootX, out int rootY, out _))
                    return new MacPoint(rootX / scale, rootY / scale);

                if (X11Native.XGetWindowAttributes(_display, _window, out X11Native.XWindowAttributes attrs) != 0)
                    return new MacPoint(attrs.x / scale, attrs.y / scale);
            }
            catch
            {
                // Keep default origin if coordinate query fails.
            }

            return MacPoint.Zero;
        }
        set
        {
            if (_disposed || _window == IntPtr.Zero)
                return;

            if (float.IsNaN(value.X) || float.IsInfinity(value.X) ||
                float.IsNaN(value.Y) || float.IsInfinity(value.Y))
            {
                return;
            }

            float scale = _dpiScale > 0f ? _dpiScale : 1f;
            int px = (int)Math.Round(value.X * scale);
            int py = (int)Math.Round(value.Y * scale);
            X11Native.XMoveWindow(_display, _window, px, py);
            X11Native.XFlush(_display);
            SyncOwnedPopupPositions();
        }
    }

    /// <inheritdoc />
    public void Resize(double logicalWidth, double logicalHeight)
    {
        if (_disposed || _window == IntPtr.Zero)
            return;

        if (double.IsNaN(logicalWidth) || double.IsInfinity(logicalWidth) ||
            double.IsNaN(logicalHeight) || double.IsInfinity(logicalHeight))
        {
            return;
        }

        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        int pxW = Math.Max(1, (int)Math.Round(logicalWidth * scale));
        int pxH = Math.Max(1, (int)Math.Round(logicalHeight * scale));

        if (_windowOptions.Resizable)
        {
            int minW = Math.Max(160, (int)Math.Round(_windowOptions.MinWidth * scale));
            int minH = Math.Max(120, (int)Math.Round(_windowOptions.MinHeight * scale));
            if (_maxWidth > 0)
            {
                int maxW = Math.Max(minW, (int)Math.Round(_maxWidth * scale));
                if (pxW > maxW)
                    pxW = maxW;
            }
            if (_maxHeight > 0)
            {
                int maxH = Math.Max(minH, (int)Math.Round(_maxHeight * scale));
                if (pxH > maxH)
                    pxH = maxH;
            }
        }

        bool sizeChanged = pxW != _pixelWidth || pxH != _pixelHeight;
        _pixelWidth = pxW;
        _pixelHeight = pxH;

        if (!_windowOptions.Resizable)
            ApplySizeHints();

        X11Native.XResizeWindow(_display, _window, (uint)pxW, (uint)pxH);
        X11Native.XFlush(_display);

        if (sizeChanged)
        {
            _presenter.Resize(_pixelWidth, _pixelHeight);
            Resized?.Invoke(ClientSize);
            Invalidate();
        }
    }

    /// <inheritdoc />
    public void Hide()
    {
        if (_disposed || _window == IntPtr.Zero)
            return;

        _isShown = false;
        UnregisterAsActiveModalChild();
        DismissOwnedPopups();
        ClearScheduledWakeDeadline();
        X11Native.XUnmapWindow(_display, _window);
        X11Native.XFlush(_display);
    }

    /// <inheritdoc />
    public void Activate()
    {
        if (_disposed || _isClosed || _window == IntPtr.Zero)
            return;

        if (!_isShown)
            _isShown = true;

        X11Native.XMapRaised(_display, _window);
        RegisterAsActiveModalChildIfNeeded();

        if (_netActiveWindowAtom != IntPtr.Zero)
        {
            var ev = new X11Native.XEvent();
            ev.ClientMessageEvent = new X11Native.XClientMessageEvent
            {
                type = X11Native.ClientMessage,
                display = _display,
                window = _window,
                message_type = _netActiveWindowAtom,
                format = 32,
                ptr1 = new IntPtr(1), // Application source
                ptr2 = new IntPtr(X11Native.CurrentTime),
                ptr3 = IntPtr.Zero,
                ptr4 = IntPtr.Zero,
                ptr5 = IntPtr.Zero
            };

            X11Native.XSendEvent(
                _display,
                _rootWindow,
                false,
                new IntPtr(X11Native.SubstructureRedirectMask | X11Native.SubstructureNotifyMask),
                ref ev);
        }

        X11Native.XFlush(_display);
        Invalidate();
    }

    /// <inheritdoc />
    public void Restore()
    {
        if (_disposed || _isClosed || _window == IntPtr.Zero)
            return;

        if (_windowState == MacWindowState.Fullscreen)
            SetFullscreen(false);

        if (_windowState == MacWindowState.Maximized)
        {
            SendNetWmStateMaximizeToggle(becomingMax: false);
            if (_hasSavedNormalScreenRect &&
                _savedNormalScreenRect.Width > 0f &&
                _savedNormalScreenRect.Height > 0f)
            {
                X11Native.XMoveResizeWindow(
                    _display,
                    _window,
                    (int)Math.Round(_savedNormalScreenRect.X),
                    (int)Math.Round(_savedNormalScreenRect.Y),
                    (uint)Math.Max(1, (int)Math.Round(_savedNormalScreenRect.Width)),
                    (uint)Math.Max(1, (int)Math.Round(_savedNormalScreenRect.Height)));
            }
        }

        if (!_isShown || _windowState == MacWindowState.Minimized)
        {
            _isShown = true;
            _windowState = MacWindowState.Normal;
            X11Native.XMapWindow(_display, _window);
            RegisterAsActiveModalChildIfNeeded();
        }
        else if (_windowState != MacWindowState.Normal)
        {
            _windowState = MacWindowState.Normal;
        }

        X11Native.XFlush(_display);
        Invalidate();
    }

    /// <inheritdoc />
    public bool IsFullscreen => _windowState == MacWindowState.Fullscreen;

    /// <inheritdoc />
    public void SetFullscreen(bool fullscreen)
    {
        if (_disposed || _isClosed || _window == IntPtr.Zero)
            return;

        if (fullscreen == IsFullscreen)
            return;

        if (fullscreen)
        {
            _preFullscreenState = _windowState == MacWindowState.Maximized
                ? MacWindowState.Maximized
                : MacWindowState.Normal;

            if (_windowState == MacWindowState.Normal)
            {
                MacRect rect = GetWindowScreenRect();
                if (rect.Width > 0f && rect.Height > 0f)
                {
                    _savedNormalScreenRect = rect;
                    _hasSavedNormalScreenRect = true;
                }
            }

            _windowState = MacWindowState.Fullscreen;
            _pendingStartFullscreen = !_isShown;
        }
        else
        {
            _pendingStartFullscreen = false;
            _windowState = _preFullscreenState;
        }

        if (_isShown)
            SendNetWmStateSingleAtom(_netWmStateFullscreenAtom, add: fullscreen);
        else
            ApplyNetWmStateProperties();

        Invalidate();
    }

    /// <inheritdoc />
    public bool TopMost
    {
        get => _topMost;
        set
        {
            if (_topMost == value)
                return;

            _topMost = value;
            if (_disposed || _window == IntPtr.Zero)
                return;

            if (_isShown)
                SendNetWmStateSingleAtom(_netWmStateAboveAtom, add: value);
            else
                ApplyNetWmStateProperties();
        }
    }

    /// <inheritdoc />
    public bool ShowInTaskbar
    {
        get => _showInTaskbar;
        set
        {
            if (_showInTaskbar == value)
                return;

            _showInTaskbar = value;
            if (_disposed || _window == IntPtr.Zero)
                return;

            if (_isShown)
                SendNetWmStateSingleAtom(_netWmStateSkipTaskbarAtom, add: !value);
            else
                ApplyNetWmStateProperties();
        }
    }

    /// <inheritdoc />
    public float WindowOpacity
    {
        get => _windowOpacity;
        set
        {
            float sanitized = SanitizeWindowOpacity(value);
            if (Math.Abs(_windowOpacity - sanitized) < 0.0005f)
                return;

            _windowOpacity = sanitized;
            if (!_disposed && _window != IntPtr.Zero)
            {
                ApplyWindowOpacityProperty();
                X11Native.XFlush(_display);
            }
        }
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
            if (!_disposed && _window != IntPtr.Zero)
            {
                X11Native.TrySetClickThrough(_display, _window, value);
                X11Native.XFlush(_display);
            }
        }
    }

    /// <inheritdoc />
    public bool CanMinimize
    {
        get => _canMinimize;
        set
        {
            if (_canMinimize == value)
                return;

            _canMinimize = value;
            if (!_disposed && _window != IntPtr.Zero)
            {
                ApplyWindowChromeConstraints();
                X11Native.XFlush(_display);
            }
        }
    }

    /// <inheritdoc />
    public bool CanMaximize
    {
        get => _canMaximize;
        set
        {
            if (_canMaximize == value)
                return;

            _canMaximize = value;
            if (!_disposed && _window != IntPtr.Zero)
            {
                ApplyWindowChromeConstraints();
                X11Native.XFlush(_display);
            }
        }
    }

    /// <summary>
    /// Gets or sets the optional maximum logical window width in DIP (<c>0</c> = unconstrained).
    /// </summary>
    public int MaxWidth
    {
        get => _maxWidth;
        set
        {
            int sanitized = value > 0 ? value : 0;
            if (_maxWidth == sanitized)
                return;

            _maxWidth = sanitized;
            if (!_disposed && _window != IntPtr.Zero)
            {
                ApplySizeHints();
                EnforceMaxSizeConstraintsIfNeeded();
                X11Native.XFlush(_display);
            }
        }
    }

    /// <summary>
    /// Gets or sets the optional maximum logical window height in DIP (<c>0</c> = unconstrained).
    /// </summary>
    public int MaxHeight
    {
        get => _maxHeight;
        set
        {
            int sanitized = value > 0 ? value : 0;
            if (_maxHeight == sanitized)
                return;

            _maxHeight = sanitized;
            if (!_disposed && _window != IntPtr.Zero)
            {
                ApplySizeHints();
                EnforceMaxSizeConstraintsIfNeeded();
                X11Native.XFlush(_display);
            }
        }
    }

    private void EnforceMaxSizeConstraintsIfNeeded()
    {
        if (_disposed || _isClosed || _window == IntPtr.Zero || !PlatformInfo.IsLinux)
            return;

        if (!_windowOptions.Resizable || (_maxWidth <= 0 && _maxHeight <= 0))
            return;

        if (_windowState == MacWindowState.Minimized ||
            _windowState == MacWindowState.Maximized ||
            _windowState == MacWindowState.Fullscreen)
        {
            return;
        }

        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        int minW = Math.Max(160, (int)Math.Round(_windowOptions.MinWidth * scale));
        int minH = Math.Max(120, (int)Math.Round(_windowOptions.MinHeight * scale));
        int targetW = _pixelWidth;
        int targetH = _pixelHeight;

        if (_maxWidth > 0)
        {
            int maxW = Math.Max(minW, (int)Math.Round(_maxWidth * scale));
            if (targetW > maxW)
                targetW = maxW;
        }

        if (_maxHeight > 0)
        {
            int maxH = Math.Max(minH, (int)Math.Round(_maxHeight * scale));
            if (targetH > maxH)
                targetH = maxH;
        }

        if (targetW != _pixelWidth || targetH != _pixelHeight)
        {
            _pixelWidth = Math.Max(1, targetW);
            _pixelHeight = Math.Max(1, targetH);
            X11Native.XResizeWindow(_display, _window, (uint)_pixelWidth, (uint)_pixelHeight);
            _presenter.Resize(_pixelWidth, _pixelHeight);
            Resized?.Invoke(ClientSize);
            Invalidate();
        }
    }

    /// <summary>
    /// Requests or clears user attention for this X11 window by sending an EWMH
    /// <c>_NET_WM_STATE</c> <c>_NET_WM_STATE_DEMANDS_ATTENTION</c> client message to the root window.
    /// </summary>
    public void FlashWindow(MacWindowFlashMode mode = MacWindowFlashMode.UntilForeground, int count = 3)
    {
        if (_disposed || _isClosed || _window == IntPtr.Zero)
            return;

        bool add = mode != MacWindowFlashMode.Stop;
        _demandsAttention = add;

        if (_netWmStateAtom == IntPtr.Zero || _netWmStateDemandsAttentionAtom == IntPtr.Zero)
            return;

        try
        {
            if (_isShown)
                SendNetWmStateSingleAtom(_netWmStateDemandsAttentionAtom, add: add);
            else
                ApplyNetWmStateProperties();
        }
        catch
        {
            // Ignore non-fatal _NET_WM_STATE_DEMANDS_ATTENTION failures on minimal X11 window managers.
        }
    }

    /// <summary>
    /// Stores the optional taskbar overlay badge icon and accessibility description cleanly
    /// without throwing on X11 desktops where native taskbar overlay badges are not supported.
    /// </summary>
    public void SetTaskbarOverlayIcon(MacImageSource? badgeIcon, string? description = null)
    {
        if (_disposed)
            return;

        _taskbarOverlayIcon = badgeIcon;
        _taskbarOverlayDescription = badgeIcon != null ? description : null;
    }

    /// <inheritdoc />
    public MacThemeMode QueryCurrentSystemThemeMode() => _systemThemeProvider.DetectSystemThemeMode();

    /// <inheritdoc />
    public void SetDarkTitleBarHint(bool isDark)
    {
        if (_disposed || _window == IntPtr.Zero || _gtkThemeVariantAtom == IntPtr.Zero || _utf8StringAtom == IntPtr.Zero)
            return;

        try
        {
            X11Native.TrySetUtf8Property(
                _display,
                _window,
                _gtkThemeVariantAtom,
                _utf8StringAtom,
                isDark ? "dark" : "light");
            X11Native.XFlush(_display);
        }
        catch
        {
            // Ignore non-fatal _GTK_THEME_VARIANT hint failures on minimal X11 window managers.
        }
    }

    public void Show()
    {
        if (_disposed || _window == IntPtr.Zero)
            return;

        bool firstMap = !_isShown;
        _isShown = true;
        X11Native.XMapWindow(_display, _window);
        RegisterAsActiveModalChildIfNeeded();

        if (firstMap)
        {
            if (_topMost)
                SendNetWmStateSingleAtom(_netWmStateAboveAtom, add: true);
            if (!_showInTaskbar)
                SendNetWmStateSingleAtom(_netWmStateSkipTaskbarAtom, add: true);
            if (_demandsAttention)
                SendNetWmStateSingleAtom(_netWmStateDemandsAttentionAtom, add: true);
            if (_pendingStartFullscreen || _windowState == MacWindowState.Fullscreen)
            {
                _pendingStartFullscreen = false;
                SendNetWmStateSingleAtom(_netWmStateFullscreenAtom, add: true);
            }
        }

        X11Native.XFlush(_display);
        Invalidate();
    }

    public void Close()
    {
        RequestClose(MacWindowCloseReason.Programmatic);
    }

    private void RequestClose(MacWindowCloseReason reason)
    {
        if (_disposed || _isClosed)
            return;

        var closingArgs = new MacWindowClosingEventArgs(reason);
        Closing?.Invoke(closingArgs);
        if (closingArgs.Cancel)
            return;

        _isClosed = true;
        _isShown = false;
        UnregisterAsActiveModalChild();
        DismissOwnedPopups();
        if (_window != IntPtr.Zero)
        {
            X11Native.XUnmapWindow(_display, _window);
            X11Native.XFlush(_display);
        }

        Closed?.Invoke();
    }

    public void Minimize()
    {
        if (_disposed || _window == IntPtr.Zero || !_canMinimize)
            return;

        DismissOwnedPopups();

        if (TryPlayAnimatedMinimize())
            return;

        _windowState = MacWindowState.Minimized;
        ClearScheduledWakeDeadline();
        X11Native.XIconifyWindow(_display, _window, _screen);
        X11Native.XFlush(_display);
        PurgeIdleResources();
    }

    private bool TryPlayAnimatedMinimize()
    {
        if (!PlatformInfo.IsLinux ||
            _minimizeEffect == MacWindowMinimizeEffect.None ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled ||
            _isPlayingTransition ||
            !_isShown ||
            _windowState == MacWindowState.Minimized)
        {
            return false;
        }

        SKImage? snapshot = CaptureWindowSnapshot();
        if (snapshot == null)
            return false;

        MacRect windowScreenRect = GetWindowScreenRect();
        MacRect dockTargetRect = ResolveDockTargetRect(windowScreenRect, out MacDockEdge edge);

        ReplaceMinimizedSnapshot(snapshot);
        _preMinimizeScreenRect = windowScreenRect;
        _isPlayingTransition = true;
        bool iconified = false;

        try
        {
            X11GenieAnimator.PlayMinimize(
                _display,
                _screen,
                _rootWindow,
                snapshot,
                windowScreenRect,
                dockTargetRect,
                edge,
                _minimizeEffect,
                _minimizeEffectDurationMs,
                onFirstFrameShown: () =>
                {
                    if (!_disposed && _window != IntPtr.Zero)
                    {
                        _windowState = MacWindowState.Minimized;
                        X11Native.XIconifyWindow(_display, _window, _screen);
                        X11Native.XFlush(_display);
                        iconified = true;
                    }
                },
                meshCols: _meshColumns,
                meshRows: _meshRows,
                displayHz: _detectedDisplayHz);

            if (!iconified && !_disposed && _window != IntPtr.Zero)
            {
                _windowState = MacWindowState.Minimized;
                X11Native.XIconifyWindow(_display, _window, _screen);
                X11Native.XFlush(_display);
            }
        }
        finally
        {
            _isPlayingTransition = false;
        }

        ClearScheduledWakeDeadline();
        PurgeIdleResources();
        return true;
    }

    public void PlayMinimizeEffectPreview()
    {
        if (_disposed ||
            _isClosed ||
            !_isShown ||
            !PlatformInfo.IsLinux ||
            _window == IntPtr.Zero ||
            _isPlayingTransition ||
            _windowState == MacWindowState.Minimized ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled)
        {
            return;
        }

        using SKImage? snapshot = CaptureWindowSnapshot();
        if (snapshot == null)
            return;

        MacRect windowScreenRect = GetWindowScreenRect();
        MacRect dockTargetRect = ResolveDockTargetRect(windowScreenRect, out MacDockEdge edge);

        MacWindowMinimizeEffect previewEffect = _minimizeEffect == MacWindowMinimizeEffect.None
            ? MacWindowMinimizeEffect.Genie
            : _minimizeEffect;

        _isPlayingTransition = true;
        try
        {
            X11GenieAnimator.PlayPreview(
                _display,
                _screen,
                _rootWindow,
                snapshot,
                windowScreenRect,
                dockTargetRect,
                edge,
                previewEffect,
                _minimizeEffectDurationMs,
                onFirstFrameShown: null,
                onCompleted: () => RenderNow(),
                pauseMs: 120,
                meshCols: _meshColumns,
                meshRows: _meshRows,
                displayHz: _detectedDisplayHz);
        }
        finally
        {
            _isPlayingTransition = false;
            Invalidate();
        }
    }

    public void PlayMaximizeEffectPreview()
    {
        if (_disposed ||
            _isClosed ||
            !_isShown ||
            !PlatformInfo.IsLinux ||
            _window == IntPtr.Zero ||
            _isPlayingTransition ||
            _windowState == MacWindowState.Minimized ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled)
        {
            return;
        }

        MacRect fromScreenRect = GetWindowScreenRect();
        if (fromScreenRect.Width <= 0f || fromScreenRect.Height <= 0f)
            return;

        bool previewMaximizing = _windowState != MacWindowState.Maximized;
        MacRect toScreenRect = previewMaximizing
            ? GetMaximizeTargetScreenRect()
            : GetRestoreTargetScreenRect();

        if (toScreenRect.Width <= 0f || toScreenRect.Height <= 0f)
            return;

        MacWindowMaximizeEffect previewEffect = _maximizeEffect == MacWindowMaximizeEffect.None
            ? MacWindowMaximizeEffect.SmoothMorph
            : _maximizeEffect;

        MacWindowState previousState = _windowState;
        MacWindowState targetState = previewMaximizing ? MacWindowState.Maximized : MacWindowState.Normal;
        int targetPixelW = Math.Max(1, (int)Math.Round(toScreenRect.Width));
        int targetPixelH = Math.Max(1, (int)Math.Round(toScreenRect.Height));

        SKImage? toSnapshot = null;
        SKImage? fromSnapshot = null;
        try
        {
            _windowState = targetState;
            try
            {
                toSnapshot = CaptureWindowSnapshotAtSize(targetPixelW, targetPixelH);
            }
            finally
            {
                _windowState = previousState;
            }

            fromSnapshot = CaptureWindowSnapshot();
            if (fromSnapshot == null)
                return;

            float scale = _dpiScale > 0f ? _dpiScale : 1f;
            float normalCornerRadius = _windowOptions.BorderlessCustomChrome ? 12f * scale : 0f;

            _isPlayingTransition = true;
            bool hiddenForPreview = false;
            try
            {
                X11GenieAnimator.PlayMaximizePreview(
                    _display,
                    _screen,
                    _rootWindow,
                    fromSnapshot,
                    toSnapshot,
                    fromScreenRect,
                    toScreenRect,
                    previewEffect,
                    _maximizeEffectDurationMs,
                    isMaximizing: previewMaximizing,
                    normalCornerRadius: normalCornerRadius,
                    onFirstFrameShown: () =>
                    {
                        if (!_disposed && _window != IntPtr.Zero)
                        {
                            X11Native.XUnmapWindow(_display, _window);
                            X11Native.XFlush(_display);
                            hiddenForPreview = true;
                        }
                    },
                    onCompleted: () =>
                    {
                        if (hiddenForPreview && !_disposed && _window != IntPtr.Zero)
                        {
                            X11Native.XMapWindow(_display, _window);
                            X11Native.XFlush(_display);
                            hiddenForPreview = false;
                        }
                        RenderNow();
                    },
                    pauseMs: 140,
                    displayHz: _detectedDisplayHz);
            }
            finally
            {
                if (hiddenForPreview && !_disposed && _window != IntPtr.Zero)
                {
                    X11Native.XMapWindow(_display, _window);
                    X11Native.XFlush(_display);
                }
                DrainTransitionMapEvents();
                _windowState = previousState;
                _isPlayingTransition = false;
                Invalidate();
            }
        }
        finally
        {
            fromSnapshot?.Dispose();
            toSnapshot?.Dispose();
        }
    }

    public void ToggleMaximize()
    {
        if (_disposed || _window == IntPtr.Zero || !_windowOptions.Resizable || !_canMaximize)
            return;

        if (_netWmStateAtom == IntPtr.Zero)
            return;

        DismissOwnedPopups();

        bool becomingMax = _windowState != MacWindowState.Maximized;
        MacRect fromScreenRect = GetWindowScreenRect();
        if (becomingMax && fromScreenRect.Width > 0f && fromScreenRect.Height > 0f)
        {
            _savedNormalScreenRect = fromScreenRect;
            _hasSavedNormalScreenRect = true;
        }

        if (PlatformInfo.IsLinux &&
            _maximizeEffect != MacWindowMaximizeEffect.None &&
            !MacConfig.ReduceMotion &&
            MacConfig.AnimationEnabled &&
            !_isPlayingTransition &&
            _isShown &&
            _windowOptions.Resizable &&
            fromScreenRect.Width > 0f &&
            fromScreenRect.Height > 0f)
        {
            MacRect toScreenRect = becomingMax
                ? GetMaximizeTargetScreenRect()
                : GetRestoreTargetScreenRect();

            if (toScreenRect.Width > 0f && toScreenRect.Height > 0f)
            {
                MacWindowState previousState = _windowState;
                MacWindowState targetState = becomingMax ? MacWindowState.Maximized : MacWindowState.Normal;
                int targetPixelW = Math.Max(1, (int)Math.Round(toScreenRect.Width));
                int targetPixelH = Math.Max(1, (int)Math.Round(toScreenRect.Height));

                SKImage? toSnapshot = null;
                SKImage? fromSnapshot = null;
                try
                {
                    _windowState = targetState;
                    try
                    {
                        toSnapshot = CaptureWindowSnapshotAtSize(targetPixelW, targetPixelH);
                    }
                    finally
                    {
                        _windowState = previousState;
                    }

                    fromSnapshot = CaptureWindowSnapshot();
                    if (fromSnapshot != null)
                    {
                        float scale = _dpiScale > 0f ? _dpiScale : 1f;
                        float normalCornerRadius = _windowOptions.BorderlessCustomChrome ? 12f * scale : 0f;

                        _isPlayingTransition = true;
                        bool toggled = false;
                        bool hiddenForTransition = false;
                        try
                        {
                            X11GenieAnimator.PlayMaximizeTransition(
                                _display,
                                _screen,
                                _rootWindow,
                                fromSnapshot,
                                toSnapshot,
                                fromScreenRect,
                                toScreenRect,
                                _maximizeEffect,
                                _maximizeEffectDurationMs,
                                isMaximizing: becomingMax,
                                normalCornerRadius: normalCornerRadius,
                                onFirstFrameShown: () =>
                                {
                                    if (!_disposed && _window != IntPtr.Zero)
                                    {
                                        X11Native.XUnmapWindow(_display, _window);
                                        X11Native.XFlush(_display);
                                        hiddenForTransition = true;
                                    }
                                },
                                onCompleted: () =>
                                {
                                    if (!_disposed && _window != IntPtr.Zero)
                                    {
                                        if (hiddenForTransition)
                                        {
                                            ApplyNetWmStateMaximizeProperty(becomingMax);
                                            if (!becomingMax && toScreenRect.Width > 0f && toScreenRect.Height > 0f)
                                            {
                                                X11Native.XMoveResizeWindow(
                                                    _display,
                                                    _window,
                                                    (int)Math.Round(toScreenRect.X),
                                                    (int)Math.Round(toScreenRect.Y),
                                                    (uint)Math.Max(1, (int)Math.Round(toScreenRect.Width)),
                                                    (uint)Math.Max(1, (int)Math.Round(toScreenRect.Height)));
                                            }
                                            X11Native.XMapWindow(_display, _window);
                                            hiddenForTransition = false;
                                        }

                                        SendNetWmStateMaximizeToggle(becomingMax);
                                        toggled = true;
                                    }
                                },
                                displayHz: _detectedDisplayHz);

                            if (hiddenForTransition && !_disposed && _window != IntPtr.Zero)
                            {
                                X11Native.XMapWindow(_display, _window);
                                X11Native.XFlush(_display);
                                hiddenForTransition = false;
                            }

                            if (!toggled && !_disposed && _window != IntPtr.Zero)
                            {
                                SendNetWmStateMaximizeToggle(becomingMax);
                                toggled = true;
                            }
                        }
                        finally
                        {
                            if (hiddenForTransition && !_disposed && _window != IntPtr.Zero)
                            {
                                X11Native.XMapWindow(_display, _window);
                                X11Native.XFlush(_display);
                            }
                            DrainTransitionMapEvents();
                            _windowState = toggled ? targetState : previousState;
                            _isPlayingTransition = false;
                            Invalidate();
                        }

                        return;
                    }
                }
                finally
                {
                    fromSnapshot?.Dispose();
                    toSnapshot?.Dispose();
                }
            }
        }

        SendNetWmStateMaximizeToggle(becomingMax);
    }

    private void DrainTransitionMapEvents()
    {
        if (_disposed || !PlatformInfo.IsLinux || _display == IntPtr.Zero || _window == IntPtr.Zero)
            return;

        try
        {
            // Force a round-trip so UnmapNotify/MapNotify generated by our own transition
            // XUnmapWindow/XMapWindow arrive in Xlib's queue and are discarded BEFORE
            // _isPlayingTransition is cleared, preventing spurious Minimized -> Normal clobber
            // and PurgeIdleResources().
            X11Native.XSync(_display, false);
            while (X11Native.XCheckTypedWindowEvent(_display, _window, X11UnmapNotify, out _))
            {
            }
            while (X11Native.XCheckTypedWindowEvent(_display, _window, X11MapNotify, out _))
            {
            }
        }
        catch
        {
            // Ignore non-fatal event drain failures on disconnected displays.
        }
    }

    private void SendNetWmStateSingleAtom(IntPtr stateAtom, bool add)
    {
        if (_disposed || _window == IntPtr.Zero || _netWmStateAtom == IntPtr.Zero || stateAtom == IntPtr.Zero)
            return;

        var ev = new X11Native.XEvent();
        ev.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = _display,
            window = _window,
            message_type = _netWmStateAtom,
            format = 32,
            ptr1 = new IntPtr(add ? X11Native._NET_WM_STATE_ADD : X11Native._NET_WM_STATE_REMOVE),
            ptr2 = stateAtom,
            ptr3 = IntPtr.Zero,
            ptr4 = new IntPtr(1),
            ptr5 = IntPtr.Zero
        };

        X11Native.XSendEvent(
            _display,
            _rootWindow,
            false,
            new IntPtr(X11Native.SubstructureRedirectMask | X11Native.SubstructureNotifyMask),
            ref ev);
        X11Native.XFlush(_display);
    }

    private void SendNetWmStateMaximizeToggle(bool becomingMax)
    {
        _windowState = becomingMax ? MacWindowState.Maximized : MacWindowState.Normal;

        var ev = new X11Native.XEvent();
        ev.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = _display,
            window = _window,
            message_type = _netWmStateAtom,
            format = 32,
            ptr1 = new IntPtr(becomingMax ? X11Native._NET_WM_STATE_ADD : X11Native._NET_WM_STATE_REMOVE),
            ptr2 = _netWmStateMaxHorzAtom,
            ptr3 = _netWmStateMaxVertAtom,
            ptr4 = new IntPtr(1),
            ptr5 = IntPtr.Zero
        };

        X11Native.XSendEvent(
            _display,
            _rootWindow,
            false,
            new IntPtr(X11Native.SubstructureRedirectMask | X11Native.SubstructureNotifyMask),
            ref ev);
        X11Native.XFlush(_display);
    }

    private void ApplyNetWmStateMaximizeProperty(bool becomingMax)
    {
        ApplyNetWmStateProperties(overrideMaximized: becomingMax);
    }

    private void ApplyNetWmStateProperties(bool? overrideMaximized = null)
    {
        if (_disposed || _window == IntPtr.Zero || _netWmStateAtom == IntPtr.Zero)
            return;

        try
        {
            var atoms = new List<IntPtr>(7);
            if (_windowOptions.IsModal && _netWmStateModalAtom != IntPtr.Zero)
                atoms.Add(_netWmStateModalAtom);
            if (_topMost && _netWmStateAboveAtom != IntPtr.Zero)
                atoms.Add(_netWmStateAboveAtom);
            if (!_showInTaskbar && _netWmStateSkipTaskbarAtom != IntPtr.Zero)
                atoms.Add(_netWmStateSkipTaskbarAtom);
            if (_demandsAttention && _netWmStateDemandsAttentionAtom != IntPtr.Zero)
                atoms.Add(_netWmStateDemandsAttentionAtom);
            if ((_pendingStartFullscreen || _windowState == MacWindowState.Fullscreen) && _netWmStateFullscreenAtom != IntPtr.Zero)
                atoms.Add(_netWmStateFullscreenAtom);

            bool isMax = overrideMaximized ?? (_windowState == MacWindowState.Maximized);
            if (isMax)
            {
                if (_netWmStateMaxHorzAtom != IntPtr.Zero) atoms.Add(_netWmStateMaxHorzAtom);
                if (_netWmStateMaxVertAtom != IntPtr.Zero) atoms.Add(_netWmStateMaxVertAtom);
            }

            if (atoms.Count == 0)
            {
                X11Native.XDeleteProperty(_display, _window, _netWmStateAtom);
                return;
            }

            IntPtr[] atomArray = atoms.ToArray();
            IntPtr mem = Marshal.AllocHGlobal(atomArray.Length * IntPtr.Size);
            try
            {
                Marshal.Copy(atomArray, 0, mem, atomArray.Length);
                X11Native.XChangeProperty(
                    _display,
                    _window,
                    _netWmStateAtom,
                    new IntPtr(X11Native.XA_ATOM),
                    32,
                    X11Native.PropModeReplace,
                    mem,
                    atomArray.Length);
            }
            finally
            {
                Marshal.FreeHGlobal(mem);
            }
        }
        catch
        {
            // Ignore non-fatal EWMH state property failures on minimal WMs.
        }
    }

    public void BeginWindowDrag()
    {
        BeginMoveResize(X11Native._NET_WM_MOVERESIZE_MOVE);
    }

    public void SetCursor(MacCursorType cursor)
    {
        if (_disposed || _window == IntPtr.Zero || _display == IntPtr.Zero)
            return;

        int targetPixelSize = X11CursorThemeHelper.ComputeCursorPixelSize(_dpiScale);
        if (_hasActiveCursor && _activeCursorType == cursor && _cachedCursorPixelSize == targetPixelSize)
            return;

        if (_cursorCache != null && _cachedCursorPixelSize != targetPixelSize)
            FreeCursorCache();

        _cursorCache ??= new Dictionary<MacCursorType, IntPtr>(7);
        _cachedCursorPixelSize = targetPixelSize;

        if (!_cursorCache.TryGetValue(cursor, out IntPtr cursorHandle) || cursorHandle == IntPtr.Zero)
        {
            cursorHandle = X11CursorThemeHelper.TryLoadHiDpiCursor(_display, cursor, _dpiScale);
            if (cursorHandle == IntPtr.Zero)
                return;

            _cursorCache[cursor] = cursorHandle;
        }

        X11Native.XDefineCursor(_display, _window, cursorHandle);
        X11Native.XFlush(_display);

        _activeCursorType = cursor;
        _hasActiveCursor = true;
    }

    private void FreeCursorCache()
    {
        if (_cursorCache != null)
        {
            if (_display != IntPtr.Zero)
            {
                foreach (IntPtr cachedCursor in _cursorCache.Values)
                {
                    if (cachedCursor != IntPtr.Zero)
                    {
                        try { X11Native.XFreeCursor(_display, cachedCursor); } catch { }
                    }
                }
            }

            _cursorCache.Clear();
            _cursorCache = null;
        }

        _cachedCursorPixelSize = 0;
        _hasActiveCursor = false;
    }

    public void Invalidate()
    {
        _needsRender = true;
    }

    public void SetImeCaretRect(MacRect dipRect)
    {
        _imeCaretRectDip = dipRect;
        UpdateImeSpotCoordinates();
        ApplyXimSpotLocation();
    }

    /// <inheritdoc />
    public void SetWindowIcon(MacImageSource? icon)
    {
        if (_disposed || _window == IntPtr.Zero)
            return;

        _windowIcon = icon;

        if (_netWmIconAtom == IntPtr.Zero)
            return;

        try
        {
            if (icon == null)
            {
                X11Native.XDeleteProperty(_display, _window, _netWmIconAtom);
                X11Native.XFlush(_display);
                return;
            }

            uint[]? iconData = EncodeNetWmIconData(icon);
            if (iconData == null || iconData.Length < 3)
                return;

            IntPtr[] cardinals = new IntPtr[iconData.Length];
            if (IntPtr.Size == 8)
            {
                for (int i = 0; i < iconData.Length; i++)
                    cardinals[i] = new IntPtr(unchecked((long)iconData[i]));
            }
            else
            {
                for (int i = 0; i < iconData.Length; i++)
                    cardinals[i] = new IntPtr(unchecked((int)iconData[i]));
            }

            IntPtr mem = Marshal.AllocHGlobal(cardinals.Length * IntPtr.Size);
            try
            {
                Marshal.Copy(cardinals, 0, mem, cardinals.Length);
                X11Native.XChangeProperty(
                    _display,
                    _window,
                    _netWmIconAtom,
                    new IntPtr(X11Native.XA_CARDINAL),
                    32,
                    X11Native.PropModeReplace,
                    mem,
                    cardinals.Length);
                X11Native.XFlush(_display);
            }
            finally
            {
                Marshal.FreeHGlobal(mem);
            }
        }
        catch
        {
            // Ignore non-fatal icon property errors on minimal X11 window managers.
        }
    }

    /// <summary>
    /// Encodes a <see cref="MacImageSource"/> (raw premultiplied BGRA or encoded PNG/JPEG/WebP bytes)
    /// into an EWMH <c>_NET_WM_ICON</c> <c>CARDINAL</c> payload (<c>[width, height, ARGB32...]</c>).
    /// </summary>
    public static uint[]? EncodeNetWmIconData(MacImageSource? icon)
    {
        if (icon == null)
            return null;

        const int maxIconDimension = 256;

        try
        {
            if (icon.IsRawBgra && icon.BgraPixels != null)
            {
                int width = icon.PixelWidth;
                int height = icon.PixelHeight;
                long requiredBytes = (long)width * height * 4L;
                if (width <= 0 || height <= 0 || icon.BgraPixels.Length < requiredBytes)
                    return null;

                if (width <= maxIconDimension && height <= maxIconDimension)
                    return PackPremultipliedBgraToNetWmIcon(icon.BgraPixels, width, height);

                var srcInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
                using var srcBitmap = new SKBitmap(srcInfo);
                IntPtr srcPixels = srcBitmap.GetPixels();
                if (srcPixels == IntPtr.Zero || srcBitmap.ByteCount < requiredBytes)
                    return null;

                Marshal.Copy(icon.BgraPixels, 0, srcPixels, (int)requiredBytes);
                return ConvertBitmapToNetWmIcon(srcBitmap, maxIconDimension);
            }

            if (icon.IsEncoded && icon.EncodedBytes != null && icon.EncodedBytes.Length > 0)
            {
                using SKBitmap? decoded = SKBitmap.Decode(icon.EncodedBytes);
                if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0)
                    return null;

                return ConvertBitmapToNetWmIcon(decoded, maxIconDimension);
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    /// <inheritdoc />
    public void SetBackdrop(MacWindowBackdropType backdrop)
    {
        if (_disposed || _window == IntPtr.Zero)
            return;

        _activeBackdrop = backdrop;

        if (_kdeBlurBehindRegionAtom == IntPtr.Zero)
            return;

        try
        {
            if (backdrop == MacWindowBackdropType.None)
            {
                X11Native.XDeleteProperty(_display, _window, _kdeBlurBehindRegionAtom);
            }
            else
            {
                // Empty CARDINAL[32] property requests KWin / composited X11 blur behind the entire window.
                X11Native.XChangeProperty(
                    _display,
                    _window,
                    _kdeBlurBehindRegionAtom,
                    new IntPtr(X11Native.XA_CARDINAL),
                    32,
                    X11Native.PropModeReplace,
                    IntPtr.Zero,
                    0);
            }

            X11Native.XFlush(_display);
        }
        catch
        {
            // Safely ignore on X11 window managers without KDE blur-behind support.
        }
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

        if (PlatformInfo.IsLinux && _window != IntPtr.Zero)
            QueueUnityLauncherProgressUpdate(_taskbarProgressState, _taskbarProgressValue);
    }

    /// <inheritdoc />
    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        _performanceMode = mode;
        if (_disposed)
            return;

        if (_presenter is IRetainedSurfaceCapability retained)
        {
            retained.ApplyPerformanceMode(mode);
            bool enableVSync = MacPerformancePolicy.ShouldEnableVSync(
                _performanceMode,
                _frameRateMode,
                _configuredTargetFps,
                _detectedDisplayHz);
            retained.SetVSyncEnabled(enableVSync);
        }
    }

    /// <inheritdoc />
    public void ApplyFrameRatePolicy(MacFrameRateLimitMode mode, int targetFps)
    {
        _frameRateMode = mode;
        _configuredTargetFps = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        if (_disposed)
            return;

        if (_presenter is IRetainedSurfaceCapability retained)
        {
            bool enableVSync = MacPerformancePolicy.ShouldEnableVSync(
                _performanceMode,
                _frameRateMode,
                _configuredTargetFps,
                _detectedDisplayHz);
            retained.SetVSyncEnabled(enableVSync);
        }
    }

    /// <inheritdoc />
    public void PurgeIdleResources()
    {
        if (_disposed)
            return;

        if (_presenter is IRetainedSurfaceCapability retained)
            retained.PurgeIdleResources();
    }

    /// <inheritdoc />
    public void SetFrameDirtyRect(MacRect? dirtyDipRect)
    {
        if (_disposed)
            return;

        if (_presenter is IDirtyRectPresentCapability dirtyPresent)
            dirtyPresent.SetFrameDirtyRect(dirtyDipRect);
    }

    internal void RenderNow()
    {
        if (_disposed || _isClosed || !_isShown || _window == IntPtr.Zero)
            return;

        if (_pixelWidth <= 0 || _pixelHeight <= 0)
            return;

        if (IsPresenterContextLost())
            RecoverLostPresenter();

        _needsRender = false;
        _scheduledWakeDeadlineMs = double.NaN;
        IMacCanvas? canvas = _presenter.BeginFrame(_pixelWidth, _pixelHeight, _dpiScale);
        if (canvas == null)
        {
            if (IsPresenterContextLost())
                RecoverLostPresenter();
            return;
        }

        try
        {
            RenderFrame?.Invoke(canvas, ClientSize, _dpiScale);
        }
        finally
        {
            _presenter.EndFrame();
        }

        if (IsPresenterContextLost())
        {
            RecoverLostPresenter();
        }
        else
        {
            _consecutiveContextLossCount = 0;
        }
    }

    private bool IsPresenterContextLost() =>
        _presenter is X11GlxEglPresenter gl && gl.NeedsSurfaceReset;

    private void RecoverLostPresenter()
    {
        if (_isRecoveringPresenter || _disposed || _isClosed || _window == IntPtr.Zero)
            return;

        _isRecoveringPresenter = true;
        try
        {
            _consecutiveContextLossCount++;
            bool forceSoftware = _consecutiveContextLossCount >= MaxConsecutiveGpuContextLosses;

            try { _presenter.Dispose(); } catch { }

            ISurfacePresenter nextPresenter;
            BackendSelectionResult nextDiagnostics;
            if (forceSoftware)
            {
                int depth = _visualInfo.depth > 0 ? _visualInfo.depth : 24;
                var sw = new X11SoftwarePresenter(_display, _window, _visualInfo.visual, depth, _pixelWidth, _pixelHeight);
                sw.ApplyPerformanceMode(_performanceMode);
                nextPresenter = sw;
                nextDiagnostics = new BackendSelectionResult(
                    RenderBackendType.Software,
                    sw.RendererDescription,
                    new[] { new BackendAttemptRecord(RenderBackendType.Software, true, sw.RendererDescription) });
            }
            else
            {
                (nextPresenter, nextDiagnostics) = CreateWindowPresenter(_visualInfo);
            }

            _presenter = nextPresenter;
            _backendDiagnostics = nextDiagnostics;
            ApplyPerformanceMode(_performanceMode);
            ApplyFrameRatePolicy(_frameRateMode, _configuredTargetFps);
            Invalidate();
        }
        finally
        {
            _isRecoveringPresenter = false;
        }
    }

    internal void ProcessEvent(ref X11Native.XEvent ev)
    {
        switch (ev.type)
        {
            case X11Native.Expose:
                if (ev.ExposeEvent.count == 0)
                {
                    if (_presenter is X11SoftwarePresenter sw)
                        sw.MarkFullPresentRequired();
                    Invalidate();
                }
                break;

            case X11Native.PropertyNotify:
                if (_netWmStateAtom != IntPtr.Zero && ev.PropertyEvent.atom == _netWmStateAtom)
                    SyncWindowStateFromNetWmState();
                else if (_resourceManagerAtom != IntPtr.Zero && ev.PropertyEvent.atom == _resourceManagerAtom)
                    RefreshXftResources(notifyDpiChanges: true, respectThrottle: false);
                break;

            case X11Native.ConfigureNotify:
            {
                int newW = Math.Max(1, ev.ConfigureEvent.width);
                int newH = Math.Max(1, ev.ConfigureEvent.height);
                if (newW != _pixelWidth || newH != _pixelHeight)
                {
                    _pixelWidth = newW;
                    _pixelHeight = newH;
                    _presenter.Resize(_pixelWidth, _pixelHeight);
                    Resized?.Invoke(ClientSize);
                    Invalidate();
                }
                RefreshXftResources(notifyDpiChanges: true, respectThrottle: true);
                SyncOwnedPopupPositions();
                break;
            }

            case X11UnmapNotify:
                if (!_isClosed && _isShown && !_isPlayingTransition && _windowState != MacWindowState.Minimized)
                {
                    DismissOwnedPopups();
                    _windowState = MacWindowState.Minimized;
                    ClearScheduledWakeDeadline();
                    PurgeIdleResources();
                }
                break;

            case X11MapNotify:
                if (!_isPlayingTransition && _windowState == MacWindowState.Minimized)
                {
                    _windowState = MacWindowState.Normal;
                    TryPlayAnimatedRestore();
                    Invalidate();
                }
                break;

            case X11Native.FocusIn:
                HandleFocusIn();
                break;

            case X11Native.FocusOut:
            {
                if (_xic != IntPtr.Zero)
                {
                    try { X11Native.XUnsetICFocus(_xic); } catch { }
                }
                DismissOwnedPopups();
                _pressedKeyCodes.Clear();
                _pendingRepeatKeyCode = 0;
                bool hadPressedButtons = _pressedButtonMask != 0;
                _pressedButtonMask = 0;
                if (hadPressedButtons || _isActive)
                    PointerCaptureLost?.Invoke();
                if (_isActive)
                {
                    _isActive = false;
                    ActivationChanged?.Invoke(false);
                    Invalidate();
                }
                break;
            }

            case X11Native.EnterNotify:
                _smoothScrollTracker.ResetValuatorHistory();
                break;

            case X11Native.LeaveNotify:
                _hasLastPointerPos = false;
                PointerExited?.Invoke();
                break;

            case X11Native.MotionNotify:
            {
                if (GetActiveModalChild() != null)
                    break;

                var pos = new MacPoint(ev.MotionEvent.x / _dpiScale, ev.MotionEvent.y / _dpiScale);
                _lastPointerPosDip = pos;
                _hasLastPointerPos = true;
                uint liveButtonMask = ev.MotionEvent.state &
                    (X11Native.Button1Mask | X11Native.Button2Mask | X11Native.Button3Mask);
                uint effectiveButtonMask = liveButtonMask != 0 ? liveButtonMask : _pressedButtonMask;
                MacPointerButton activeButton = ResolvePointerButtonFromMask(effectiveButtonMask);
                PointerMoved?.Invoke(new MacPointerEventArgs(
                    pos,
                    activeButton,
                    X11Native.MapModifiers(ev.MotionEvent.state)));
                break;
            }

            case X11Native.ButtonPress:
            {
                uint button = ev.ButtonEvent.button;
                bool isWheelButton = button == 4 || button == 5 || button == 6 || button == 7;

                X11Window? activeModalChild = GetActiveModalChild();
                if (activeModalChild != null)
                {
                    if (!isWheelButton)
                        activeModalChild.Activate();
                    break;
                }

                var pos = new MacPoint(ev.ButtonEvent.x / _dpiScale, ev.ButtonEvent.y / _dpiScale);
                MacKeyModifiers mods = X11Native.MapModifiers(ev.ButtonEvent.state);

                if (isWheelButton)
                {
                    // Legacy Button 4/5/6/7 wheel fallback when XInput2 2.2+ smooth scrolling is unavailable
                    // (or for explicitly synthesized XSendEvent wheel messages).
                    if (!_xinput2SmoothScrollActive || !_smoothScrollTracker.HasRegisteredAxes || ev.ButtonEvent.send_event != 0)
                    {
                        float dx = button == 6 ? 1f : button == 7 ? -1f : 0f;
                        float dy = button == 4 ? 1f : button == 5 ? -1f : 0f;
                        ScrollWheel?.Invoke(new MacScrollEventArgs(pos, dx, dy, mods));
                    }
                    break;
                }

                DismissOwnedPopups();

                long timeMs = ev.ButtonEvent.time.ToInt64();
                int clickCount = ResolveClickCount(button, pos, timeMs);

                if (button == 1 && _windowOptions.BorderlessCustomChrome)
                {
                    MacHitTestResult hit = EvaluateHitTest(pos);
                    if (hit == MacHitTestResult.Caption)
                    {
                        if (clickCount == 2 && _windowOptions.Resizable && _canMaximize)
                        {
                            _hasLastClick = false;
                            ToggleMaximize();
                            break;
                        }

                        BeginMoveResize(X11Native._NET_WM_MOVERESIZE_MOVE, ev.ButtonEvent.x_root, ev.ButtonEvent.y_root);
                        break;
                    }

                    int moveResizeDir = X11Native.MapHitTestToMoveResizeDirection(hit);
                    if (moveResizeDir >= 0)
                    {
                        BeginMoveResize(moveResizeDir, ev.ButtonEvent.x_root, ev.ButtonEvent.y_root);
                        break;
                    }
                }

                UpdatePressedButtonMask(button, isPressed: true);

                MacPointerButton macBtn = MapMouseButton(button);
                if (macBtn != MacPointerButton.None)
                    PointerPressed?.Invoke(new MacPointerEventArgs(pos, macBtn, mods, clickCount));
                break;
            }

            case X11Native.ButtonRelease:
            {
                UpdatePressedButtonMask(ev.ButtonEvent.button, isPressed: false);

                if (GetActiveModalChild() != null)
                    break;

                MacPointerButton macBtn = MapMouseButton(ev.ButtonEvent.button);
                if (macBtn != MacPointerButton.None)
                {
                    var pos = new MacPoint(ev.ButtonEvent.x / _dpiScale, ev.ButtonEvent.y / _dpiScale);
                    PointerReleased?.Invoke(new MacPointerEventArgs(
                        pos,
                        macBtn,
                        X11Native.MapModifiers(ev.ButtonEvent.state),
                        1));
                }
                break;
            }

            case X11Native.KeyPress:
            {
                if (GetActiveModalChild() != null)
                    break;

                if (_xic != IntPtr.Zero)
                {
                    try
                    {
                        if (X11Native.XFilterEvent(ref ev, IntPtr.Zero))
                            break;
                    }
                    catch
                    {
                        // Ignore XIM filter failures and continue standard key processing.
                    }
                }

                var keyEvent = ev.KeyEvent;
                bool isRepeat =
                    _pressedKeyCodes.Contains(keyEvent.keycode) ||
                    (_pendingRepeatKeyCode != 0 &&
                     _pendingRepeatKeyCode == keyEvent.keycode &&
                     _pendingRepeatTime == keyEvent.time);
                _pressedKeyCodes.Add(keyEvent.keycode);
                _pendingRepeatKeyCode = 0;

                MacKeyModifiers mods = X11Native.MapModifiers(keyEvent.state);
                byte[] buffer = new byte[128];
                int len = 0;
                ulong keysym = 0;
                bool isXimCommittedChars = false;

                if (_xic != IntPtr.Zero)
                {
                    try
                    {
                        len = X11Native.Xutf8LookupString(_xic, ref keyEvent, buffer, buffer.Length, out IntPtr keysymPtr, out int status);
                        if (status == X11Native.XBufferOverflow && len > 0)
                        {
                            buffer = new byte[len + 1];
                            len = X11Native.Xutf8LookupString(_xic, ref keyEvent, buffer, buffer.Length, out keysymPtr, out status);
                        }

                        if (status == X11Native.XLookupKeySym || status == X11Native.XLookupBoth)
                            keysym = unchecked((ulong)keysymPtr.ToInt64());

                        if (status == X11Native.XLookupChars)
                        {
                            isXimCommittedChars = true;
                        }
                        else if (status != X11Native.XLookupBoth)
                        {
                            len = 0;
                        }
                    }
                    catch
                    {
                        len = X11Native.XLookupString(ref keyEvent, buffer, buffer.Length, out IntPtr fallbackKeysymPtr, IntPtr.Zero);
                        keysym = unchecked((ulong)fallbackKeysymPtr.ToInt64());
                    }
                }
                else
                {
                    len = X11Native.XLookupString(ref keyEvent, buffer, buffer.Length, out IntPtr keysymPtr, IntPtr.Zero);
                    keysym = unchecked((ulong)keysymPtr.ToInt64());
                }

                if (isXimCommittedChars)
                {
                    if (len > 0)
                    {
                        string committedText = Encoding.UTF8.GetString(buffer, 0, len);
                        if (!string.IsNullOrEmpty(committedText))
                        {
                            var imeArgs = new MacImeCompositionEventArgs(
                                committedText,
                                committedText.Length,
                                isActive: false,
                                isCommitted: true);
                            ImeComposition?.Invoke(imeArgs);
                            if (!imeArgs.Handled)
                                TextInput?.Invoke(new MacTextInputEventArgs(committedText));
                        }
                    }
                    break;
                }

                ulong group0Keysym = X11KeyboardLayoutHelper.TryQueryGroup0Keysym(_display, keyEvent.keycode);
                if (group0Keysym == 0UL)
                    group0Keysym = unchecked((ulong)X11Native.XLookupKeysym(ref keyEvent, 0).ToInt64());

                if (keysym == 0UL)
                    keysym = group0Keysym;

                MacKey key = X11KeyboardLayoutHelper.ResolveShortcutKey(
                    keyEvent.keycode,
                    keysym,
                    group0Keysym,
                    mods);
                var keyArgs = new MacKeyEventArgs(key, mods, isRepeat);
                KeyDown?.Invoke(keyArgs);

                if (!keyArgs.Handled && len > 0 && (mods & (MacKeyModifiers.Control | MacKeyModifiers.Alt | MacKeyModifiers.Meta)) == 0)
                {
                    string text = Encoding.UTF8.GetString(buffer, 0, len);
                    if (!string.IsNullOrEmpty(text) && !char.IsControl(text[0]))
                        TextInput?.Invoke(new MacTextInputEventArgs(text));
                }
                break;
            }

            case X11Native.KeyRelease:
            {
                var keyEvent = ev.KeyEvent;
                if (GetActiveModalChild() != null)
                {
                    _pressedKeyCodes.Remove(keyEvent.keycode);
                    _pendingRepeatKeyCode = 0;
                    break;
                }

                if (!_detectableAutoRepeatEnabled && X11Native.XPending(_display) > 0)
                {
                    try
                    {
                        X11Native.XPeekEvent(_display, out X11Native.XEvent nextEv);
                        if (nextEv.type == X11Native.KeyPress &&
                            nextEv.KeyEvent.window == keyEvent.window &&
                            nextEv.KeyEvent.keycode == keyEvent.keycode &&
                            nextEv.KeyEvent.time == keyEvent.time)
                        {
                            _pendingRepeatKeyCode = keyEvent.keycode;
                            _pendingRepeatTime = keyEvent.time;
                            break;
                        }
                    }
                    catch
                    {
                        // Ignore peek failures and proceed with normal KeyUp.
                    }
                }

                _pressedKeyCodes.Remove(keyEvent.keycode);
                MacKeyModifiers mods = X11Native.MapModifiers(keyEvent.state);
                ulong activeKeysym = unchecked((ulong)X11Native.XLookupKeysym(ref keyEvent, 0).ToInt64());
                ulong group0Keysym = X11KeyboardLayoutHelper.TryQueryGroup0Keysym(_display, keyEvent.keycode);
                if (group0Keysym == 0UL)
                    group0Keysym = activeKeysym;

                MacKey key = X11KeyboardLayoutHelper.ResolveShortcutKey(
                    keyEvent.keycode,
                    activeKeysym,
                    group0Keysym,
                    mods);
                KeyUp?.Invoke(new MacKeyEventArgs(key, mods, false));
                break;
            }

            case X11Native.GenericEvent:
                HandleGenericEvent(ref ev);
                break;

            case X11Native.SelectionRequest:
                if (_xdndSelectionAtom != IntPtr.Zero && ev.SelectionRequestEvent.selection == _xdndSelectionAtom)
                    RefuseXdndSelectionRequest(ref ev.SelectionRequestEvent);
                else
                    _clipboard.HandleSelectionRequest(ref ev.SelectionRequestEvent);
                break;

            case X11Native.SelectionClear:
                if (_xdndSelectionAtom == IntPtr.Zero || ev.SelectionClearEvent.selection != _xdndSelectionAtom)
                    _clipboard.HandleSelectionClear(ref ev.SelectionClearEvent);
                break;

            case X11Native.SelectionNotify:
                if (_xdndSelectionAtom != IntPtr.Zero && ev.SelectionEvent.selection == _xdndSelectionAtom)
                    HandleXdndSelectionNotify(ref ev.SelectionEvent);
                break;

            case X11Native.ClientMessage:
            {
                bool isWmProtocol = _wmProtocolsAtom == IntPtr.Zero ||
                    ev.ClientMessageEvent.message_type == _wmProtocolsAtom;

                if (isWmProtocol && _wmDeleteWindowAtom != IntPtr.Zero && ev.ClientMessageEvent.ptr1 == _wmDeleteWindowAtom)
                {
                    RequestClose(MacWindowCloseReason.User);
                }
                else if (isWmProtocol && _netWmPingAtom != IntPtr.Zero && ev.ClientMessageEvent.ptr1 == _netWmPingAtom)
                {
                    HandleNetWmPing(ref ev);
                }
                else if (_xdndEnterAtom != IntPtr.Zero && ev.ClientMessageEvent.message_type == _xdndEnterAtom)
                {
                    HandleXdndEnter(ref ev.ClientMessageEvent);
                }
                else if (_xdndPositionAtom != IntPtr.Zero && ev.ClientMessageEvent.message_type == _xdndPositionAtom)
                {
                    HandleXdndPosition(ref ev.ClientMessageEvent);
                }
                else if (_xdndDropAtom != IntPtr.Zero && ev.ClientMessageEvent.message_type == _xdndDropAtom)
                {
                    HandleXdndDrop(ref ev.ClientMessageEvent);
                }
                else if (_xdndLeaveAtom != IntPtr.Zero && ev.ClientMessageEvent.message_type == _xdndLeaveAtom)
                {
                    HandleXdndLeave();
                }
                break;
            }

            case X11Native.DestroyNotify:
                _isShown = false;
                UnregisterAsActiveModalChild();
                if (!_isClosed)
                {
                    _isClosed = true;
                    _window = IntPtr.Zero;
                    DismissOwnedPopups();
                    Closed?.Invoke();
                }
                else
                {
                    _window = IntPtr.Zero;
                    DismissOwnedPopups();
                }
                break;

            default:
                if (_xrandrEventBase >= 0 &&
                    (ev.type == _xrandrEventBase + X11Native.RRScreenChangeNotify ||
                     ev.type == _xrandrEventBase + X11Native.RRNotify))
                {
                    HandleXRandRHotplugEvent(ref ev);
                }
                break;
        }
    }

    private void HandleFocusIn()
    {
        _smoothScrollTracker.ResetValuatorHistory();
        _demandsAttention = false;

        if (_xic != IntPtr.Zero)
        {
            try { X11Native.XSetICFocus(_xic); } catch { }
            ApplyXimSpotLocation();
        }

        RefreshXftResources(notifyDpiChanges: true, respectThrottle: false);
        if (_windowState == MacWindowState.Minimized)
        {
            _windowState = MacWindowState.Normal;
            if (!_isPlayingTransition)
                ReplaceMinimizedSnapshot(null);
        }

        if (!_isActive)
        {
            _isActive = true;
            ActivationChanged?.Invoke(true);
            Invalidate();
        }
    }

    private void InitializeXInput2()
    {
        if (!PlatformInfo.IsLinux || _display == IntPtr.Zero || _window == IntPtr.Zero)
            return;

        try
        {
            if (!X11Native.XQueryExtension(_display, "XInputExtension", out int opcode, out _, out _))
                return;

            int major = 2;
            int minor = 2;
            if (X11Native.XIQueryVersion(_display, ref major, ref minor) != 0)
                return;

            if (major < 2 || (major == 2 && minor < 2))
                return;

            int maskLen = Math.Max(4, X11Native.XIMaskLen(X11Native.XI_FocusIn));
            byte[] maskBytes = new byte[maskLen];
            X11Native.XISetMask(maskBytes, X11Native.XI_Motion);
            X11Native.XISetMask(maskBytes, X11Native.XI_Enter);
            X11Native.XISetMask(maskBytes, X11Native.XI_FocusIn);
            X11Native.XISetMask(maskBytes, X11Native.XI_DeviceChanged);

            IntPtr maskPtr = Marshal.AllocHGlobal(maskBytes.Length);
            try
            {
                Marshal.Copy(maskBytes, 0, maskPtr, maskBytes.Length);
                var evMask = new X11Native.XIEventMask
                {
                    deviceid = X11Native.XIAllMasterDevices,
                    mask_len = maskBytes.Length,
                    mask = maskPtr
                };

                if (X11Native.XISelectEvents(_display, _window, ref evMask, 1) == 0)
                {
                    _xiOpcode = opcode;
                    _xinput2SmoothScrollActive = _smoothScrollTracker.TryDiscoverXInput2ScrollAxes(_display);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(maskPtr);
            }
        }
        catch
        {
            _xiOpcode = 0;
            _xinput2SmoothScrollActive = false;
        }
    }

    private void HandleGenericEvent(ref X11Native.XEvent ev)
    {
        if (_disposed || _isClosed || _display == IntPtr.Zero)
            return;

        X11Native.XGenericEventCookie cookie = ev.GenericEventCookie;
        if (_xiOpcode <= 0 || cookie.extension != _xiOpcode)
            return;

        bool ownsCookieData = false;
        if (cookie.data == IntPtr.Zero)
        {
            try
            {
                if (!X11Native.XGetEventData(_display, ref cookie))
                    return;
                ownsCookieData = true;
            }
            catch
            {
                return;
            }
        }

        try
        {
            if (cookie.data == IntPtr.Zero)
                return;

            switch (cookie.evtype)
            {
                case X11Native.XI_Motion:
                    HandleXiMotionEvent(cookie.data);
                    break;

                case X11Native.XI_Enter:
                    HandleXiEnterEvent(cookie.data);
                    break;

                case X11Native.XI_FocusIn:
                    HandleXiFocusInEvent(cookie.data);
                    break;

                case X11Native.XI_DeviceChanged:
                    HandleXiDeviceChangedEvent(cookie.data);
                    break;
            }
        }
        catch
        {
            // Ignore malformed or unsupported XInput2 generic event payloads.
        }
        finally
        {
            if (ownsCookieData)
            {
                try { X11Native.XFreeEventData(_display, ref cookie); } catch { }
            }
        }
    }

    private void HandleXiMotionEvent(IntPtr cookieData)
    {
        X11Native.XIDeviceEvent devEv = Marshal.PtrToStructure<X11Native.XIDeviceEvent>(cookieData);
        if (devEv.xevent != IntPtr.Zero && devEv.xevent != _window)
            return;

        if (GetActiveModalChild() != null)
            return;

        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        var pos = new MacPoint((float)(devEv.event_x / scale), (float)(devEv.event_y / scale));
        MacKeyModifiers mods = X11Native.MapModifiers(unchecked((uint)devEv.mods.effective));

        float totalScrollX = 0f;
        float totalScrollY = 0f;
        bool isPrecisionTouchpad = false;
        bool hasScrollDelta = false;

        if (_xinput2SmoothScrollActive &&
            devEv.valuators.mask != IntPtr.Zero &&
            devEv.valuators.values != IntPtr.Zero &&
            devEv.valuators.mask_len > 0)
        {
            int maxBits = Math.Min(devEv.valuators.mask_len * 8, 256);
            int valueIndex = 0;
            for (int valuatorNumber = 0; valuatorNumber < maxBits; valuatorNumber++)
            {
                if (!X11Native.XIMaskIsSet(devEv.valuators.mask, devEv.valuators.mask_len, valuatorNumber))
                    continue;

                long rawBits = Marshal.ReadInt64(devEv.valuators.values, valueIndex * sizeof(double));
                valueIndex++;
                double rawValue = BitConverter.Int64BitsToDouble(rawBits);

                int trackerDeviceId = _smoothScrollTracker.HasRegisteredValuator(devEv.sourceid, valuatorNumber)
                    ? devEv.sourceid
                    : devEv.deviceid;

                var (dx, dy, precision, hasDelta) = _smoothScrollTracker.ProcessValuatorSample(
                    trackerDeviceId,
                    valuatorNumber,
                    rawValue);

                if (hasDelta)
                {
                    totalScrollX += dx;
                    totalScrollY += dy;
                    isPrecisionTouchpad |= precision;
                    hasScrollDelta = true;
                }
            }
        }

        if (hasScrollDelta)
        {
            ScrollWheel?.Invoke(new MacScrollEventArgs(
                pos,
                totalScrollX,
                totalScrollY,
                mods,
                isPrecisionTouchpad));
        }

        bool pointerMoved = !_hasLastPointerPos ||
            Math.Abs(pos.X - _lastPointerPosDip.X) > 0.001f ||
            Math.Abs(pos.Y - _lastPointerPosDip.Y) > 0.001f;

        if (!hasScrollDelta || pointerMoved)
        {
            _lastPointerPosDip = pos;
            _hasLastPointerPos = true;
            uint liveButtonMask = ExtractXiButtonMask(devEv.buttons);
            uint effectiveButtonMask = liveButtonMask != 0u ? liveButtonMask : _pressedButtonMask;
            MacPointerButton activeButton = ResolvePointerButtonFromMask(effectiveButtonMask);
            PointerMoved?.Invoke(new MacPointerEventArgs(pos, activeButton, mods));
        }
    }

    private void HandleXiEnterEvent(IntPtr cookieData)
    {
        X11Native.XIEnterEvent enterEv = Marshal.PtrToStructure<X11Native.XIEnterEvent>(cookieData);
        if (enterEv.xevent != IntPtr.Zero && enterEv.xevent != _window)
            return;

        _smoothScrollTracker.ResetValuatorHistory();
    }

    private void HandleXiFocusInEvent(IntPtr cookieData)
    {
        X11Native.XIEnterEvent focusEv = Marshal.PtrToStructure<X11Native.XIEnterEvent>(cookieData);
        if (focusEv.xevent != IntPtr.Zero && focusEv.xevent != _window)
            return;

        HandleFocusIn();
    }

    private void HandleXiDeviceChangedEvent(IntPtr cookieData)
    {
        X11Native.XIDeviceChangedEvent changedEv = Marshal.PtrToStructure<X11Native.XIDeviceChangedEvent>(cookieData);
        _smoothScrollTracker.ResetValuatorHistory();

        if (changedEv.reason == X11Native.XIDeviceChange && PlatformInfo.IsLinux && _display != IntPtr.Zero)
        {
            try
            {
                _xinput2SmoothScrollActive = _smoothScrollTracker.TryDiscoverXInput2ScrollAxes(_display);
            }
            catch
            {
                // Preserve existing tracker state if re-discovery fails transiently.
            }
        }
    }

    private static uint ExtractXiButtonMask(X11Native.XIButtonState buttons)
    {
        if (buttons.mask == IntPtr.Zero || buttons.mask_len <= 0)
            return 0u;

        uint mask = 0u;
        if (X11Native.XIMaskIsSet(buttons.mask, buttons.mask_len, 1))
            mask |= X11Native.Button1Mask;
        if (X11Native.XIMaskIsSet(buttons.mask, buttons.mask_len, 2))
            mask |= X11Native.Button2Mask;
        if (X11Native.XIMaskIsSet(buttons.mask, buttons.mask_len, 3))
            mask |= X11Native.Button3Mask;
        return mask;
    }

    private void HandleNetWmPing(ref X11Native.XEvent ev)
    {
        if (_disposed || _display == IntPtr.Zero || _rootWindow == IntPtr.Zero)
            return;

        try
        {
            X11Native.XEvent reply = ev;
            reply.ClientMessageEvent.window = _rootWindow;
            X11Native.XSendEvent(
                _display,
                _rootWindow,
                false,
                new IntPtr(X11Native.SubstructureRedirectMask | X11Native.SubstructureNotifyMask),
                ref reply);
            X11Native.XFlush(_display);
        }
        catch
        {
            // Ignore non-fatal _NET_WM_PING echo failures on disconnected displays.
        }
    }

    private void InitializeXRandRHotplug()
    {
        if (!PlatformInfo.IsLinux || _display == IntPtr.Zero || _window == IntPtr.Zero)
            return;

        try
        {
            if (!X11Native.XRRQueryExtension(_display, out int eventBase, out _))
                return;

            _xrandrEventBase = eventBase;
            X11Native.XRRSelectInput(_display, _window, X11Native.RRScreenChangeNotifyMask);
        }
        catch
        {
            _xrandrEventBase = -1;
        }
    }

    private void HandleXRandRHotplugEvent(ref X11Native.XEvent ev)
    {
        if (_disposed || _isClosed || !PlatformInfo.IsLinux || _display == IntPtr.Zero)
            return;

        try
        {
            X11Native.XRRUpdateConfiguration(ref ev);
        }
        catch
        {
            // Ignore if XRRUpdateConfiguration is unavailable on legacy libXrandr.
        }

        RefreshXftResources(notifyDpiChanges: true, respectThrottle: false);

        try
        {
            int refreshedHz = X11Native.QueryDisplayRefreshRate(_display);
            if (refreshedHz >= 24 && refreshedHz <= 1000 && refreshedHz != _detectedDisplayHz)
            {
                _detectedDisplayHz = refreshedHz;
                ApplyFrameRatePolicy(_frameRateMode, _configuredTargetFps);
            }
        }
        catch
        {
            // Preserve previous display refresh rate on query failure.
        }

        Invalidate();
    }

    internal static bool HasActiveModalChild(IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero)
            return false;

        lock (s_modalChildrenLock)
        {
            return s_activeModalChildByOwner.TryGetValue(ownerHandle, out X11Window? child) &&
                   !child._disposed &&
                   !child._isClosed &&
                   child._isShown;
        }
    }

    private void RegisterAsActiveModalChildIfNeeded()
    {
        if (!_windowOptions.IsModal ||
            _windowOptions.OwnerHandle == IntPtr.Zero ||
            _windowOptions.OwnerHandle == _window ||
            _disposed ||
            _isClosed ||
            !_isShown)
        {
            return;
        }

        IntPtr ownerHandle = _windowOptions.OwnerHandle;
        lock (s_modalChildrenLock)
        {
            if (!s_modalChildStackByOwner.TryGetValue(ownerHandle, out List<X11Window>? stack))
            {
                stack = new List<X11Window>(2);
                s_modalChildStackByOwner[ownerHandle] = stack;
            }

            stack.Remove(this);
            stack.Add(this);
            s_activeModalChildByOwner[ownerHandle] = this;
        }
    }

    private void UnregisterAsActiveModalChild()
    {
        IntPtr ownerHandle = _windowOptions.OwnerHandle;
        if (!_windowOptions.IsModal || ownerHandle == IntPtr.Zero)
            return;

        lock (s_modalChildrenLock)
        {
            if (s_modalChildStackByOwner.TryGetValue(ownerHandle, out List<X11Window>? stack))
            {
                stack.Remove(this);
                while (stack.Count > 0)
                {
                    X11Window top = stack[stack.Count - 1];
                    if (top._disposed || top._isClosed || !top._isShown)
                        stack.RemoveAt(stack.Count - 1);
                    else
                        break;
                }

                if (stack.Count > 0)
                {
                    s_activeModalChildByOwner[ownerHandle] = stack[stack.Count - 1];
                }
                else
                {
                    s_modalChildStackByOwner.Remove(ownerHandle);
                    s_activeModalChildByOwner.Remove(ownerHandle);
                }
            }
            else if (s_activeModalChildByOwner.TryGetValue(ownerHandle, out X11Window? current) && ReferenceEquals(current, this))
            {
                s_activeModalChildByOwner.Remove(ownerHandle);
            }
        }
    }

    private X11Window? GetActiveModalChild()
    {
        IntPtr handle = _window;
        if (handle == IntPtr.Zero)
            return null;

        lock (s_modalChildrenLock)
        {
            X11Window? active = null;
            IntPtr cursor = handle;
            for (int depth = 0; depth < 16; depth++)
            {
                if (!s_activeModalChildByOwner.TryGetValue(cursor, out X11Window? child))
                    break;

                if (child._disposed || child._isClosed || !child._isShown)
                {
                    s_activeModalChildByOwner.Remove(cursor);
                    if (s_modalChildStackByOwner.TryGetValue(cursor, out List<X11Window>? stack))
                    {
                        stack.Remove(child);
                        while (stack.Count > 0)
                        {
                            X11Window top = stack[stack.Count - 1];
                            if (top._disposed || top._isClosed || !top._isShown)
                                stack.RemoveAt(stack.Count - 1);
                            else
                                break;
                        }

                        if (stack.Count > 0)
                        {
                            child = stack[stack.Count - 1];
                            s_activeModalChildByOwner[cursor] = child;
                        }
                        else
                        {
                            s_modalChildStackByOwner.Remove(cursor);
                            break;
                        }
                    }
                    else
                    {
                        break;
                    }
                }

                active = child;
                if (child._window == IntPtr.Zero || child._window == cursor)
                    break;
                cursor = child._window;
            }

            return active;
        }
    }

    internal SKImage? CaptureWindowSnapshot() =>
        CaptureWindowSnapshotAtSize(_pixelWidth, _pixelHeight);

    internal SKImage? CaptureWindowSnapshotAtSize(int pixelWidth, int pixelHeight)
    {
        if (_disposed ||
            _isClosed ||
            pixelWidth <= 0 ||
            pixelHeight <= 0 ||
            pixelWidth > MaxSnapshotDimension ||
            pixelHeight > MaxSnapshotDimension)
        {
            return null;
        }

        var info = new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.Unknown);
        using SKSurface? surface = SKSurface.Create(info, surfaceProps) ?? SKSurface.Create(info);
        if (surface == null)
            return null;

        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        var dipSize = new MacSize(pixelWidth / scale, pixelHeight / scale);

        surface.Canvas.Clear(SKColors.Transparent);
        bool prevCapturing = _isCapturingSnapshot;
        _isCapturingSnapshot = true;
        try
        {
            using (SkiaFontCache.SuppressLcdSubpixel())
            using (var canvas = new SkiaMacCanvas(surface.Canvas) { PerformanceMode = _performanceMode })
            {
                canvas.Save();
                if (Math.Abs(scale - 1f) > 0.001f)
                    canvas.Scale(scale, scale);

                try
                {
                    RenderFrame?.Invoke(canvas, dipSize, _dpiScale);
                }
                finally
                {
                    canvas.Restore();
                }
            }
        }
        finally
        {
            _isCapturingSnapshot = prevCapturing;
        }

        surface.Flush();
        return surface.Snapshot();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
            return;

        _disposed = true;
        _isShown = false;
        UnregisterAsActiveModalChild();
        try
        {
            try { DisposeOwnedPopups(); } catch { }
            try { _systemThemeProvider.Dispose(); } catch { }
            try { _nativeChildHost.DetachAll(); } catch { }
            try { ReplaceMinimizedSnapshot(null); } catch { }
            try { _presenter.Dispose(); } catch { }
        }
        finally
        {
            DisposeNativeResources();
        }
    }

    private void DisposeNativeResources()
    {
        try { _clipboard?.ReleaseSelectionIfOwned(); } catch { }

        if (_xic != IntPtr.Zero)
        {
            try { X11Native.XDestroyIC(_xic); } catch { }
            _xic = IntPtr.Zero;
        }

        if (_ximFontSet != IntPtr.Zero)
        {
            if (_display != IntPtr.Zero)
            {
                try { X11Native.XFreeFontSet(_display, _ximFontSet); } catch { }
            }
            _ximFontSet = IntPtr.Zero;
        }

        if (_xim != IntPtr.Zero)
        {
            try { X11Native.XCloseIM(_xim); } catch { }
            _xim = IntPtr.Zero;
        }

        if (_window != IntPtr.Zero)
        {
            if (_display != IntPtr.Zero)
            {
                try { X11Native.XDestroyWindow(_display, _window); } catch { }
            }
            _window = IntPtr.Zero;
        }

        FreeCursorCache();

        if (_colormap != IntPtr.Zero)
        {
            if (_display != IntPtr.Zero)
            {
                try { X11Native.XFreeColormap(_display, _colormap); } catch { }
            }
            _colormap = IntPtr.Zero;
        }

        if (_visualInfoPtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_visualInfoPtr);
            _visualInfoPtr = IntPtr.Zero;
        }

        if (_display != IntPtr.Zero)
        {
            try { X11Native.XFlush(_display); } catch { }
        }
    }

    private void ApplyWindowChromeConstraints()
    {
        if (_disposed || _window == IntPtr.Zero)
            return;

        ApplyMotifWmHints();
        ApplyNetWmAllowedActions();
    }

    private void ApplyMotifWmHints()
    {
        IntPtr motifAtom = _motifWmHintsAtom != IntPtr.Zero
            ? _motifWmHintsAtom
            : X11Native.XInternAtom(_display, "_MOTIF_WM_HINTS", false);
        if (motifAtom == IntPtr.Zero)
            return;

        long functions = X11Native.MWM_FUNC_MOVE | X11Native.MWM_FUNC_CLOSE;
        if (_windowOptions.Resizable)
            functions |= X11Native.MWM_FUNC_RESIZE;
        if (_canMinimize)
            functions |= X11Native.MWM_FUNC_MINIMIZE;
        if (_canMaximize && _windowOptions.Resizable)
            functions |= X11Native.MWM_FUNC_MAXIMIZE;

        long flags = X11Native.MWM_HINTS_FUNCTIONS;
        long decorations = 1L;
        if (_windowOptions.BorderlessCustomChrome)
        {
            flags |= X11Native.MWM_HINTS_DECORATIONS;
            decorations = 0L;
        }

        var hints = new X11Native.MotifWmHints
        {
            flags = new IntPtr(flags),
            functions = new IntPtr(functions),
            decorations = new IntPtr(decorations)
        };

        int size = Marshal.SizeOf<X11Native.MotifWmHints>();
        IntPtr mem = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr<X11Native.MotifWmHints>(hints, mem, false);
            X11Native.XChangeProperty(_display, _window, motifAtom, motifAtom, 32, X11Native.PropModeReplace, mem, 5);
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }

    private void ApplyNetWmAllowedActions()
    {
        if (_disposed || _window == IntPtr.Zero || _netWmAllowedActionsAtom == IntPtr.Zero)
            return;

        try
        {
            var actions = new List<IntPtr>(7);
            if (_netWmActionMoveAtom != IntPtr.Zero)
                actions.Add(_netWmActionMoveAtom);
            if (_netWmActionCloseAtom != IntPtr.Zero)
                actions.Add(_netWmActionCloseAtom);
            if (_windowOptions.Resizable && _netWmActionResizeAtom != IntPtr.Zero)
                actions.Add(_netWmActionResizeAtom);
            if (_canMinimize && _netWmActionMinimizeAtom != IntPtr.Zero)
                actions.Add(_netWmActionMinimizeAtom);
            if (_canMaximize && _windowOptions.Resizable)
            {
                if (_netWmActionMaxHorzAtom != IntPtr.Zero) actions.Add(_netWmActionMaxHorzAtom);
                if (_netWmActionMaxVertAtom != IntPtr.Zero) actions.Add(_netWmActionMaxVertAtom);
                if (_netWmActionFullscreenAtom != IntPtr.Zero) actions.Add(_netWmActionFullscreenAtom);
            }

            if (actions.Count == 0)
                return;

            IntPtr[] atomArray = actions.ToArray();
            IntPtr mem = Marshal.AllocHGlobal(atomArray.Length * IntPtr.Size);
            try
            {
                Marshal.Copy(atomArray, 0, mem, atomArray.Length);
                X11Native.XChangeProperty(
                    _display,
                    _window,
                    _netWmAllowedActionsAtom,
                    new IntPtr(X11Native.XA_ATOM),
                    32,
                    X11Native.PropModeReplace,
                    mem,
                    atomArray.Length);
            }
            finally
            {
                Marshal.FreeHGlobal(mem);
            }
        }
        catch
        {
            // Ignore non-fatal _NET_WM_ALLOWED_ACTIONS property failures on minimal window managers.
        }
    }

    private void ApplyWindowOpacityProperty()
    {
        if (_disposed || _window == IntPtr.Zero || _netWmWindowOpacityAtom == IntPtr.Zero)
            return;

        try
        {
            if (_windowOpacity >= 0.9999f)
            {
                X11Native.XDeleteProperty(_display, _window, _netWmWindowOpacityAtom);
                return;
            }

            uint cardinal = (uint)Math.Round((double)_windowOpacity * uint.MaxValue);
            IntPtr mem = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                IntPtr value = IntPtr.Size == 8
                    ? new IntPtr(unchecked((long)cardinal))
                    : new IntPtr(unchecked((int)cardinal));
                Marshal.WriteIntPtr(mem, value);
                X11Native.XChangeProperty(
                    _display,
                    _window,
                    _netWmWindowOpacityAtom,
                    new IntPtr(X11Native.XA_CARDINAL),
                    32,
                    X11Native.PropModeReplace,
                    mem,
                    1);
            }
            finally
            {
                Marshal.FreeHGlobal(mem);
            }
        }
        catch
        {
            // Ignore non-fatal _NET_WM_WINDOW_OPACITY failures on non-composited X11 servers.
        }
    }

    private static float SanitizeWindowOpacity(float opacity)
    {
        if (float.IsNaN(opacity) || float.IsInfinity(opacity))
            return 1f;
        return MathHelper.Clamp(opacity, 0f, 1f);
    }

    private void OnOwnedPopupDisposed(X11OsPopupWindow popup)
    {
        lock (_ownedPopups)
        {
            _ownedPopups.Remove(popup);
        }
    }

    private void SyncOwnedPopupPositions()
    {
        X11OsPopupWindow[] snapshot;
        lock (_ownedPopups)
        {
            if (_ownedPopups.Count == 0)
                return;
            snapshot = _ownedPopups.ToArray();
        }

        for (int i = 0; i < snapshot.Length; i++)
        {
            if (snapshot[i].IsVisible)
                snapshot[i].SyncPositionWithOwner();
        }
    }

    private void DismissOwnedPopups()
    {
        X11OsPopupWindow[] snapshot;
        lock (_ownedPopups)
        {
            if (_ownedPopups.Count == 0)
                return;
            snapshot = _ownedPopups.ToArray();
        }

        for (int i = 0; i < snapshot.Length; i++)
        {
            if (snapshot[i].IsVisible)
                snapshot[i].RequestDismissFromOwner();
        }
    }

    private void DisposeOwnedPopups()
    {
        X11OsPopupWindow[] snapshot;
        lock (_ownedPopups)
        {
            if (_ownedPopups.Count == 0)
                return;
            snapshot = _ownedPopups.ToArray();
            _ownedPopups.Clear();
        }

        for (int i = 0; i < snapshot.Length; i++)
        {
            try { snapshot[i].Dispose(); } catch { }
        }
    }

    private void ApplySizeHints()
    {
        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        int minW;
        int minH;
        int maxW;
        int maxH;
        long flags;

        if (!_windowOptions.Resizable)
        {
            minW = Math.Max(1, _pixelWidth);
            minH = Math.Max(1, _pixelHeight);
            maxW = minW;
            maxH = minH;
            flags = X11Native.PMinSize | X11Native.PMaxSize;
        }
        else
        {
            minW = Math.Max(160, (int)Math.Round(_windowOptions.MinWidth * scale));
            minH = Math.Max(120, (int)Math.Round(_windowOptions.MinHeight * scale));
            flags = X11Native.PMinSize;

            if (_maxWidth > 0 || _maxHeight > 0)
            {
                flags |= X11Native.PMaxSize;
                maxW = _maxWidth > 0
                    ? Math.Max(minW, (int)Math.Round(_maxWidth * scale))
                    : UnconstrainedMaxHintDimension;
                maxH = _maxHeight > 0
                    ? Math.Max(minH, (int)Math.Round(_maxHeight * scale))
                    : UnconstrainedMaxHintDimension;
            }
            else
            {
                maxW = _pixelWidth;
                maxH = _pixelHeight;
            }
        }

        var hints = new X11Native.XSizeHints
        {
            flags = new IntPtr(flags),
            min_width = minW,
            min_height = minH,
            max_width = maxW,
            max_height = maxH
        };

        X11Native.XSetWMNormalHints(_display, _window, ref hints);
    }

    private void ApplyOwnerAndModalHints()
    {
        if (_window == IntPtr.Zero)
            return;

        if (_windowOptions.OwnerHandle != IntPtr.Zero)
        {
            try
            {
                X11Native.XSetTransientForHint(_display, _window, _windowOptions.OwnerHandle);
            }
            catch
            {
                // Ignore transient-for failures on minimal X11 window managers.
            }
        }

        if (_windowOptions.IsModal && _netWmStateAtom != IntPtr.Zero && _netWmStateModalAtom != IntPtr.Zero)
        {
            try
            {
                IntPtr mem = Marshal.AllocHGlobal(IntPtr.Size);
                try
                {
                    Marshal.WriteIntPtr(mem, _netWmStateModalAtom);
                    X11Native.XChangeProperty(
                        _display,
                        _window,
                        _netWmStateAtom,
                        new IntPtr(X11Native.XA_ATOM),
                        32,
                        X11Native.PropModeReplace,
                        mem,
                        1);
                }
                finally
                {
                    Marshal.FreeHGlobal(mem);
                }
            }
            catch
            {
                // Ignore modal state hint failures on minimal X11 window managers.
            }
        }
    }

    private void BeginMoveResize(int direction, int? rootX = null, int? rootY = null)
    {
        if (_disposed || _window == IntPtr.Zero || _netWmMoveResizeAtom == IntPtr.Zero)
            return;

        DismissOwnedPopups();

        int rx = rootX ?? 0;
        int ry = rootY ?? 0;
        if (!rootX.HasValue || !rootY.HasValue)
        {
            X11Native.XQueryPointer(_display, _rootWindow, out _, out _, out rx, out ry, out _, out _, out _);
        }

        _pressedButtonMask = 0;
        X11Native.XUngrabPointer(_display, IntPtr.Zero);

        var ev = new X11Native.XEvent();
        ev.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = _display,
            window = _window,
            message_type = _netWmMoveResizeAtom,
            format = 32,
            ptr1 = new IntPtr(rx),
            ptr2 = new IntPtr(ry),
            ptr3 = new IntPtr(direction),
            ptr4 = new IntPtr(1), // Left mouse button
            ptr5 = new IntPtr(1)  // Normal application source
        };

        X11Native.XSendEvent(
            _display,
            _rootWindow,
            false,
            new IntPtr(X11Native.SubstructureRedirectMask | X11Native.SubstructureNotifyMask),
            ref ev);
        X11Native.XFlush(_display);
    }

    private MacHitTestResult EvaluateHitTest(MacPoint dipPt)
    {
        if (HitTestCallback != null)
        {
            MacHitTestResult hit = HitTestCallback(dipPt);
            if (!_windowOptions.Resizable && hit >= MacHitTestResult.ResizeLeft)
                return MacHitTestResult.Client;
            return hit;
        }

        MacSize size = ClientSize;
        if (_windowOptions.Resizable && _windowState != MacWindowState.Maximized)
        {
            bool left = dipPt.X < DefaultResizeBorderDip;
            bool right = dipPt.X >= size.Width - DefaultResizeBorderDip;
            bool top = dipPt.Y < DefaultResizeBorderDip;
            bool bottom = dipPt.Y >= size.Height - DefaultResizeBorderDip;

            if (top && left) return MacHitTestResult.ResizeTopLeft;
            if (top && right) return MacHitTestResult.ResizeTopRight;
            if (bottom && left) return MacHitTestResult.ResizeBottomLeft;
            if (bottom && right) return MacHitTestResult.ResizeBottomRight;
            if (left) return MacHitTestResult.ResizeLeft;
            if (right) return MacHitTestResult.ResizeRight;
            if (top) return MacHitTestResult.ResizeTop;
            if (bottom) return MacHitTestResult.ResizeBottom;
        }

        if (dipPt.Y >= 0 && dipPt.Y <= _windowOptions.TitleBarHeight)
            return MacHitTestResult.Caption;

        return MacHitTestResult.Client;
    }

    private int ResolveClickCount(uint button, MacPoint pos, long timeMs)
    {
        long elapsedMs = timeMs - _lastClickTimeMs;
        float dx = pos.X - _lastClickPos.X;
        float dy = pos.Y - _lastClickPos.Y;
        bool withinDistance = (dx * dx + dy * dy) <= (DoubleClickMaxDistancePx * DoubleClickMaxDistancePx);
        bool withinTime = elapsedMs >= 0 && elapsedMs < DoubleClickThresholdMs;

        int clickCount;
        if (_hasLastClick && _lastClickButton == button && withinTime && withinDistance)
        {
            clickCount = _lastClickCount >= 3 ? 1 : _lastClickCount + 1;
        }
        else
        {
            clickCount = 1;
        }

        _hasLastClick = true;
        _lastClickButton = button;
        _lastClickTimeMs = timeMs;
        _lastClickPos = pos;
        _lastClickCount = clickCount;
        return clickCount;
    }

    private static MacPointerButton MapMouseButton(uint button) => button switch
    {
        1 => MacPointerButton.Left,
        2 => MacPointerButton.Middle,
        3 => MacPointerButton.Right,
        _ => MacPointerButton.None
    };

    private void UpdatePressedButtonMask(uint button, bool isPressed)
    {
        uint bit = button switch
        {
            1 => X11Native.Button1Mask,
            2 => X11Native.Button2Mask,
            3 => X11Native.Button3Mask,
            _ => 0u
        };

        if (bit == 0u)
            return;

        if (isPressed)
            _pressedButtonMask |= bit;
        else
            _pressedButtonMask &= ~bit;
    }

    private static MacPointerButton ResolvePointerButtonFromMask(uint mask)
    {
        if ((mask & X11Native.Button1Mask) != 0)
            return MacPointerButton.Left;
        if ((mask & X11Native.Button3Mask) != 0)
            return MacPointerButton.Right;
        if ((mask & X11Native.Button2Mask) != 0)
            return MacPointerButton.Middle;
        return MacPointerButton.None;
    }

    private void ApplyWindowTitle(string title)
    {
        string safeTitle = title ?? string.Empty;
        X11Native.XStoreName(_display, _window, safeTitle);
        if (_utf8StringAtom != IntPtr.Zero)
        {
            if (_netWmNameAtom != IntPtr.Zero)
                X11Native.TrySetUtf8Property(_display, _window, _netWmNameAtom, _utf8StringAtom, safeTitle);
            if (_netWmIconNameAtom != IntPtr.Zero)
                X11Native.TrySetUtf8Property(_display, _window, _netWmIconNameAtom, _utf8StringAtom, safeTitle);
        }
    }

    private (ISurfacePresenter Presenter, BackendSelectionResult Diagnostics) CreateWindowPresenter(
        X11Native.XVisualInfo visualInfo)
    {
        IReadOnlyList<RenderBackendType> candidates = X11PresenterFactory.GetDefaultOrder(_platformOptions);
        bool requiresPerPixelAlpha = _has32BitArgb &&
            (_windowOptions.BorderlessCustomChrome || _activeBackdrop != MacWindowBackdropType.None);
        IntPtr visualPtr = visualInfo.visual;
        IntPtr visualId = visualInfo.visualid;
        int depth = visualInfo.depth > 0 ? visualInfo.depth : 24;

        var (presenter, diagnostics) = BackendFallbackSelector.Select<ISurfacePresenter>(
            candidates,
            backend => backend switch
            {
                RenderBackendType.Egl => TryCreateEglPresenter(visualId, requiresPerPixelAlpha),
                RenderBackendType.Glx => TryCreateGlxPresenter(requiresPerPixelAlpha),
                RenderBackendType.Vulkan => ProbeVulkanPresenter(),
                RenderBackendType.Software => CreateSoftwarePresenter(visualPtr, depth),
                _ => (null, string.Empty, $"Backend '{backend}' is not supported on Linux X11.")
            });

        if (presenter != null)
            return (presenter, diagnostics);

        var fallback = new X11SoftwarePresenter(_display, _window, visualPtr, depth, _pixelWidth, _pixelHeight);
        fallback.ApplyPerformanceMode(_platformOptions.PerformanceMode);
        var attempts = new List<BackendAttemptRecord>(diagnostics.Attempts)
        {
            new BackendAttemptRecord(RenderBackendType.Software, true, fallback.RendererDescription)
        };
        return (fallback, new BackendSelectionResult(RenderBackendType.Software, fallback.RendererDescription, attempts));
    }

    private (ISurfacePresenter? Presenter, string Description, string? FailureReason) TryCreateEglPresenter(
        IntPtr visualId,
        bool requiresPerPixelAlpha)
    {
        var (presenter, description, failure) = X11GlxEglPresenter.TryCreateEgl(
            _display,
            _window,
            _pixelWidth,
            _pixelHeight,
            _platformOptions,
            visualId,
            _detectedDisplayHz,
            requiresPerPixelAlpha);
        return (presenter, description, failure);
    }

    private (ISurfacePresenter? Presenter, string Description, string? FailureReason) TryCreateGlxPresenter(
        bool requiresPerPixelAlpha)
    {
        var (presenter, description, failure) = X11GlxEglPresenter.TryCreateGlx(
            _display,
            _window,
            _visualInfoPtr,
            _pixelWidth,
            _pixelHeight,
            _platformOptions,
            _detectedDisplayHz,
            requiresPerPixelAlpha);
        return (presenter, description, failure);
    }

    private static (ISurfacePresenter? Presenter, string Description, string? FailureReason) ProbeVulkanPresenter()
    {
        LinuxVulkanDiagnostics diag = X11VulkanProbe.ProbeDetailed();
        string reason = diag.LoaderAvailable
            ? $"{diag.Description}; Skia Vulkan swapchain bridge not enabled in this build, continuing fallback."
            : diag.Description;
        return (null, string.Empty, reason);
    }

    private (ISurfacePresenter? Presenter, string Description, string? FailureReason) CreateSoftwarePresenter(
        IntPtr visual,
        int depth)
    {
        var sw = new X11SoftwarePresenter(_display, _window, visual, depth, _pixelWidth, _pixelHeight);
        sw.ApplyPerformanceMode(_platformOptions.PerformanceMode);
        return (sw, sw.RendererDescription, null);
    }

    private void SyncWindowStateFromNetWmState()
    {
        if (_disposed || _isClosed || _isPlayingTransition || _window == IntPtr.Zero || _netWmStateAtom == IntPtr.Zero)
            return;

        try
        {
            int status = X11Native.XGetWindowProperty(
                _display,
                _window,
                _netWmStateAtom,
                IntPtr.Zero,
                new IntPtr(64),
                false,
                new IntPtr(X11Native.XA_ATOM),
                out _,
                out int actualFormat,
                out IntPtr nitems,
                out _,
                out IntPtr propData);

            if (status != 0 || propData == IntPtr.Zero)
                return;

            bool hasHidden = false;
            bool hasFullscreen = false;
            bool hasMaxHorz = false;
            bool hasMaxVert = false;

            try
            {
                if (actualFormat != 32)
                    return;

                int count = (int)Math.Min(64L, Math.Max(0L, nitems.ToInt64()));
                for (int i = 0; i < count; i++)
                {
                    IntPtr atom = Marshal.ReadIntPtr(propData, i * IntPtr.Size);
                    if (_netWmStateHiddenAtom != IntPtr.Zero && atom == _netWmStateHiddenAtom)
                        hasHidden = true;
                    else if (_netWmStateFullscreenAtom != IntPtr.Zero && atom == _netWmStateFullscreenAtom)
                        hasFullscreen = true;
                    else if (_netWmStateMaxHorzAtom != IntPtr.Zero && atom == _netWmStateMaxHorzAtom)
                        hasMaxHorz = true;
                    else if (_netWmStateMaxVertAtom != IntPtr.Zero && atom == _netWmStateMaxVertAtom)
                        hasMaxVert = true;
                }
            }
            finally
            {
                X11Native.XFree(propData);
            }

            MacWindowState nextState = hasHidden
                ? MacWindowState.Minimized
                : hasFullscreen
                    ? MacWindowState.Fullscreen
                    : (hasMaxHorz && hasMaxVert)
                        ? MacWindowState.Maximized
                        : MacWindowState.Normal;

            if (nextState != _windowState)
            {
                _windowState = nextState;
                if (nextState == MacWindowState.Minimized)
                {
                    ClearScheduledWakeDeadline();
                    PurgeIdleResources();
                }
                else
                {
                    Invalidate();
                }
            }
        }
        catch
        {
            // Ignore non-fatal _NET_WM_STATE property read failures.
        }
    }

    private void QueueUnityLauncherProgressUpdate(MacTaskbarProgressState state, double value)
    {
        lock (_taskbarSync)
        {
            _pendingTaskbarState = state;
            _pendingTaskbarValue = value;
            _taskbarUpdatePending = true;
        }

        if (Interlocked.CompareExchange(ref _taskbarDispatchActive, 1, 0) == 0)
        {
            ThreadPool.QueueUserWorkItem(_ => DrainUnityLauncherProgressUpdates());
        }
    }

    private void DrainUnityLauncherProgressUpdates()
    {
        try
        {
            string? dbusPath = ResolveDbusSendPath();
            if (string.IsNullOrEmpty(dbusPath))
            {
                lock (_taskbarSync)
                    _taskbarUpdatePending = false;
                return;
            }

            string desktopId = ResolveUnityDesktopId();
            while (true)
            {
                MacTaskbarProgressState state;
                double value;
                lock (_taskbarSync)
                {
                    if (!_taskbarUpdatePending || _disposed)
                        return;

                    _taskbarUpdatePending = false;
                    state = _pendingTaskbarState;
                    value = _pendingTaskbarValue;
                }

                TryEmitUnityLauncherProgressSignal(dbusPath!, desktopId, state, value);
            }
        }
        catch
        {
            // Never propagate background D-Bus helper errors onto ThreadPool threads.
        }
        finally
        {
            Interlocked.Exchange(ref _taskbarDispatchActive, 0);

            bool hasMore;
            lock (_taskbarSync)
                hasMore = _taskbarUpdatePending && !_disposed;

            if (hasMore && Interlocked.CompareExchange(ref _taskbarDispatchActive, 1, 0) == 0)
            {
                ThreadPool.QueueUserWorkItem(_ => DrainUnityLauncherProgressUpdates());
            }
        }
    }

    private static string? ResolveDbusSendPath()
    {
        lock (s_dbusSendResolveLock)
        {
            if (s_dbusSendResolved)
                return s_dbusSendPath;

            s_dbusSendPath = LinuxFileDialogProvider.FindExecutableInPath("dbus-send");
            s_dbusSendResolved = true;
            return s_dbusSendPath;
        }
    }

    private static string ResolveUnityDesktopId()
    {
        if (!string.IsNullOrEmpty(s_unityDesktopId))
            return s_unityDesktopId!;

        string? envId = Environment.GetEnvironmentVariable("MACUI_DESKTOP_ID");
        string raw = !string.IsNullOrWhiteSpace(envId) ? envId!.Trim() : string.Empty;
        if (raw.Length == 0)
        {
            try
            {
                using Process current = Process.GetCurrentProcess();
                raw = current.ProcessName ?? "macui";
            }
            catch
            {
                raw = "macui";
            }
        }

        var sb = new StringBuilder(raw.Length + 8);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_')
                sb.Append(c);
        }

        string sanitized = sb.Length > 0 ? sb.ToString() : "macui";
        if (!sanitized.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase))
            sanitized += ".desktop";

        s_unityDesktopId = sanitized;
        return sanitized;
    }

    private static void TryEmitUnityLauncherProgressSignal(
        string dbusSendPath,
        string desktopId,
        MacTaskbarProgressState state,
        double value)
    {
        bool progressVisible = state != MacTaskbarProgressState.None;
        bool urgent = state == MacTaskbarProgressState.Error;
        double reportedProgress = state == MacTaskbarProgressState.None || state == MacTaskbarProgressState.Indeterminate
            ? 0.0
            : value;

        string progressText = reportedProgress.ToString("0.####", CultureInfo.InvariantCulture);
        string visibleText = progressVisible ? "true" : "false";
        string urgentText = urgent ? "true" : "false";

        string[] args =
        {
            "--session",
            "--type=signal",
            "/com/canonical/unity/launcherentry/macui",
            "com.canonical.Unity.LauncherEntry.Update",
            "string:application://" + desktopId,
            $"dict:string:variant:progress,double:{progressText},progress-visible,boolean:{visibleText},urgent,boolean:{urgentText}"
        };

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = dbusSendPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

#if NET8_0_OR_GREATER
            for (int i = 0; i < args.Length; i++)
                startInfo.ArgumentList.Add(args[i]);
#else
            var argBuilder = new StringBuilder();
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0) argBuilder.Append(' ');
                argBuilder.Append(LinuxFileDialogProvider.EscapeProcessArgument(args[i]));
            }
            startInfo.Arguments = argBuilder.ToString();
#endif

            using Process? proc = Process.Start(startInfo);
            if (proc == null)
                return;

            proc.OutputDataReceived += (_, _) => { };
            proc.ErrorDataReceived += (_, _) => { };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            if (!proc.WaitForExit(500))
            {
                try { proc.Kill(); } catch { }
            }
        }
        catch
        {
            // Safely ignore missing D-Bus session or non-Unity desktop shells.
        }
    }

    internal void NotifyDpiScale(float dpiScale)
    {
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale))
            return;

        if (dpiScale > 0.25f && Math.Abs(_dpiScale - dpiScale) > 0.01f)
        {
            float oldDpi = _dpiScale;
            _dpiScale = dpiScale;
            Interlocked.Exchange(ref s_lastNotifiedDpiScale, _dpiScale);
            MacConfig.NotifyDpiScaleChanged(oldDpi, _dpiScale);
            if (!_disposed && _window != IntPtr.Zero && _display != IntPtr.Zero && PlatformInfo.IsLinux)
            {
                try { ApplySizeHints(); } catch { }

                int nextCursorPixelSize = X11CursorThemeHelper.ComputeCursorPixelSize(_dpiScale);
                if (_cachedCursorPixelSize != nextCursorPixelSize)
                {
                    bool hadActiveCursor = _hasActiveCursor;
                    MacCursorType previousCursor = _activeCursorType;
                    FreeCursorCache();
                    if (hadActiveCursor)
                    {
                        try { SetCursor(previousCursor); } catch { }
                    }
                }
            }
            UpdateImeSpotCoordinates();
            ApplyXimSpotLocation();
            DpiChanged?.Invoke(_dpiScale);
            Resized?.Invoke(ClientSize);
            Invalidate();
        }
    }

    private static SKPixelGeometry DetectLinuxPixelGeometry() => _detectedLinuxPixelGeometry;

    /// <summary>
    /// Parses the Linux X11 <c>RESOURCE_MANAGER</c> resource string for <c>Xft.rgba</c> and maps it to the
    /// matching Skia <see cref="SKPixelGeometry"/>. Falls back to <see cref="SKPixelGeometry.RgbHorizontal"/>
    /// when <c>Xft.rgba</c> is absent or unrecognized.
    /// </summary>
    public static SKPixelGeometry ParseXftRgbaPixelGeometry(string? resourceManager)
    {
        return TryParseXftRgbaPixelGeometry(resourceManager, out SKPixelGeometry pixelGeometry)
            ? pixelGeometry
            : SKPixelGeometry.RgbHorizontal;
    }

    internal static bool TryParseXftRgbaPixelGeometry(string? resourceManager, out SKPixelGeometry pixelGeometry)
    {
        pixelGeometry = SKPixelGeometry.RgbHorizontal;
        if (string.IsNullOrWhiteSpace(resourceManager))
            return false;

        bool found = false;
        string raw = resourceManager!;
        int start = 0;
        while (start < raw.Length)
        {
            int end = raw.IndexOf('\n', start);
            if (end < 0)
                end = raw.Length;

            string line = raw.Substring(start, end - start).Trim(s_xftTrimChars);
            start = end + 1;

            if (line.Length == 0 || line[0] == '!' || line[0] == '#')
                continue;

            int colonIdx = line.IndexOf(':');
            if (colonIdx <= 0)
                continue;

            string key = line.Substring(0, colonIdx).Trim(s_xftTrimChars);
            if (!key.Equals("Xft.rgba", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("*Xft.rgba", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string value = line.Substring(colonIdx + 1).Trim(s_xftTrimChars);
            if (TryMapXftRgbaValue(value, out SKPixelGeometry mapped))
            {
                pixelGeometry = mapped;
                found = true;
            }
        }

        return found;
    }

    private static bool TryMapXftRgbaValue(string value, out SKPixelGeometry pixelGeometry)
    {
        if (value.Equals("rgb", StringComparison.OrdinalIgnoreCase))
        {
            pixelGeometry = SKPixelGeometry.RgbHorizontal;
            return true;
        }

        if (value.Equals("bgr", StringComparison.OrdinalIgnoreCase))
        {
            pixelGeometry = SKPixelGeometry.BgrHorizontal;
            return true;
        }

        if (value.Equals("vrgb", StringComparison.OrdinalIgnoreCase))
        {
            pixelGeometry = SKPixelGeometry.RgbVertical;
            return true;
        }

        if (value.Equals("vbgr", StringComparison.OrdinalIgnoreCase))
        {
            pixelGeometry = SKPixelGeometry.BgrVertical;
            return true;
        }

        if (value.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            pixelGeometry = SKPixelGeometry.Unknown;
            return true;
        }

        pixelGeometry = SKPixelGeometry.RgbHorizontal;
        return false;
    }

    internal static bool TryParseXftDpiScale(string? resourceManager, out float dpiScale)
    {
        dpiScale = 1f;
        if (string.IsNullOrWhiteSpace(resourceManager))
            return false;

        bool found = false;
        string raw = resourceManager!;
        int start = 0;
        while (start < raw.Length)
        {
            int end = raw.IndexOf('\n', start);
            if (end < 0)
                end = raw.Length;

            string line = raw.Substring(start, end - start).Trim(s_xftTrimChars);
            start = end + 1;

            if (line.Length == 0 || line[0] == '!' || line[0] == '#')
                continue;

            int colonIdx = line.IndexOf(':');
            if (colonIdx <= 0)
                continue;

            string key = line.Substring(0, colonIdx).Trim(s_xftTrimChars);
            if (!key.Equals("Xft.dpi", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("*Xft.dpi", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string value = line.Substring(colonIdx + 1).Trim(s_xftTrimChars);
            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float dpi) &&
                dpi >= 72f && dpi <= 480f)
            {
                dpiScale = dpi / 96f;
                found = true;
            }
        }

        return found;
    }

    private static float ResolveDpiScaleFromResources(string? resourceManager)
    {
        if (TryReadEnvironmentDpiScale("GDK_SCALE", out float gdkScale))
            return gdkScale;

        if (TryReadEnvironmentDpiScale("QT_SCALE_FACTOR", out float qtScale))
            return qtScale;

        if (TryParseXftDpiScale(resourceManager, out float xftScale))
            return xftScale;

        return 1f;
    }

    private static bool TryReadEnvironmentDpiScale(string variableName, out float scale)
    {
        scale = 1f;
        string? raw = Environment.GetEnvironmentVariable(variableName);
        if (!string.IsNullOrWhiteSpace(raw) &&
            float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) &&
            parsed >= 0.5f && parsed <= 4f)
        {
            scale = parsed;
            return true;
        }

        return false;
    }

    private static string? TryReadResourceManagerString(
        IntPtr display,
        IntPtr rootWindow,
        IntPtr resourceManagerAtom)
    {
        if (display == IntPtr.Zero)
            return null;

        if (rootWindow != IntPtr.Zero && resourceManagerAtom != IntPtr.Zero)
        {
            try
            {
                int status = X11Native.XGetWindowProperty(
                    display,
                    rootWindow,
                    resourceManagerAtom,
                    IntPtr.Zero,
                    new IntPtr(65536),
                    false,
                    IntPtr.Zero,
                    out _,
                    out int actualFormat,
                    out IntPtr nitems,
                    out _,
                    out IntPtr propData);

                if (status == 0 && propData != IntPtr.Zero)
                {
                    try
                    {
                        if (actualFormat == 8)
                        {
                            long itemCount = nitems.ToInt64();
                            if (itemCount > 0)
                            {
                                int byteLength = (int)Math.Min(1024L * 1024L, itemCount);
                                byte[] buffer = new byte[byteLength];
                                Marshal.Copy(propData, buffer, 0, byteLength);
                                return Encoding.UTF8.GetString(buffer, 0, byteLength);
                            }
                        }
                    }
                    finally
                    {
                        X11Native.XFree(propData);
                    }
                }
            }
            catch
            {
                // Fall back to Xlib cached XResourceManagerString below.
            }
        }

        try
        {
            IntPtr resPtr = X11Native.XResourceManagerString(display);
            if (resPtr != IntPtr.Zero)
                return Marshal.PtrToStringAnsi(resPtr);
        }
        catch
        {
            // Ignore resource manager query failure.
        }

        return null;
    }

    private void RefreshXftResources(bool notifyDpiChanges, bool respectThrottle)
    {
        if (_disposed || _isClosed || !PlatformInfo.IsLinux || _display == IntPtr.Zero)
            return;

        long nowTicks = Stopwatch.GetTimestamp();
        if (respectThrottle && _lastResourceManagerProbeTimestamp != 0 && Stopwatch.Frequency > 0)
        {
            double elapsedSeconds = (double)(nowTicks - _lastResourceManagerProbeTimestamp) / Stopwatch.Frequency;
            if (elapsedSeconds < ResourceManagerProbeIntervalSeconds)
                return;
        }

        _lastResourceManagerProbeTimestamp = nowTicks;

        string? resourceManager = TryReadResourceManagerString(_display, _rootWindow, _resourceManagerAtom);
        SKPixelGeometry nextPixelGeometry = ParseXftRgbaPixelGeometry(resourceManager);
        if (_detectedLinuxPixelGeometry != nextPixelGeometry)
        {
            _detectedLinuxPixelGeometry = nextPixelGeometry;
            Invalidate();
        }

        if (notifyDpiChanges && _platformOptions.EnablePerMonitorDpi)
        {
            float liveDpiScale = ResolveDpiScaleFromResources(resourceManager);
            if (Math.Abs(liveDpiScale - _lastObservedResourceDpiScale) > 0.01f)
            {
                _lastObservedResourceDpiScale = liveDpiScale;
                NotifyDpiScale(liveDpiScale);
            }
        }
    }

    private static void EnsureX11LocaleInitialized()
    {
        if (!PlatformInfo.IsLinux || s_localeInitialized)
            return;

        lock (s_localeInitLock)
        {
            if (s_localeInitialized)
                return;

            try
            {
                X11Native.setlocale(X11Native.LC_CTYPE, string.Empty);
            }
            catch
            {
                // Ignore setlocale failures on minimal environments.
            }

            try
            {
                IntPtr modifiers = X11Native.XSetLocaleModifiers(string.Empty);
                if (modifiers == IntPtr.Zero)
                    X11Native.XSetLocaleModifiers("@im=none");
            }
            catch
            {
                // Ignore XSetLocaleModifiers failures on headless/minimal X11 environments.
            }

            s_localeInitialized = true;
        }
    }

    private void InitializeXim()
    {
        try
        {
            EnsureX11LocaleInitialized();
            _xim = X11Native.XOpenIM(_display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (_xim == IntPtr.Zero)
            {
                // Fallback when XMODIFIERS points to a non-running IM daemon so compose still works.
                try { X11Native.XSetLocaleModifiers("@im=none"); } catch { }
                _xim = X11Native.XOpenIM(_display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (_xim == IntPtr.Zero)
                    return;
            }

            _xic = TryCreatePreeditPositionXic();
            if (_xic != IntPtr.Zero)
            {
                _ximUsesPreeditPosition = true;
                ApplyXicFilterEventMask();
                return;
            }

            if (_ximFontSet != IntPtr.Zero)
            {
                try { X11Native.XFreeFontSet(_display, _ximFontSet); } catch { }
                _ximFontSet = IntPtr.Zero;
            }

            _ximUsesPreeditPosition = false;
            _xic = X11Native.XCreateIC(
                _xim,
                X11Native.XNInputStyle,
                new IntPtr(X11Native.XIMPreeditNothing | X11Native.XIMStatusNothing),
                X11Native.XNClientWindow,
                _window,
                X11Native.XNFocusWindow,
                _window,
                IntPtr.Zero);

            if (_xic == IntPtr.Zero)
            {
                X11Native.XCloseIM(_xim);
                _xim = IntPtr.Zero;
                return;
            }

            ApplyXicFilterEventMask();
        }
        catch
        {
            if (_ximFontSet != IntPtr.Zero)
            {
                try { X11Native.XFreeFontSet(_display, _ximFontSet); } catch { }
                _ximFontSet = IntPtr.Zero;
            }
            _ximUsesPreeditPosition = false;
            _xic = IntPtr.Zero;
            _xim = IntPtr.Zero;
        }
    }

    private void ApplyXicFilterEventMask()
    {
        if (_xic == IntPtr.Zero || _display == IntPtr.Zero || _window == IntPtr.Zero)
            return;

        try
        {
            if (X11Native.XGetICValues(_xic, X11Native.XNFilterEvents, out IntPtr filterEvents, IntPtr.Zero) == IntPtr.Zero &&
                filterEvents != IntPtr.Zero)
            {
                long combinedMask = BaseWindowEventMask | filterEvents.ToInt64();
                X11Native.XSelectInput(_display, _window, new IntPtr(combinedMask));
            }
        }
        catch
        {
            // Ignore XGetICValues / XSelectInput failures on minimal XIM implementations.
        }
    }

    private IntPtr TryCreatePreeditPositionXic()
    {
        IntPtr spotPtr = IntPtr.Zero;
        IntPtr spotKeyPtr = IntPtr.Zero;
        IntPtr fontSetKeyPtr = IntPtr.Zero;
        IntPtr preeditAttr = IntPtr.Zero;

        try
        {
            _ximFontSet = TryCreateXimFontSet();

            var initialSpot = new X11Native.XPoint { x = 0, y = 0 };
            spotPtr = Marshal.AllocHGlobal(Marshal.SizeOf<X11Native.XPoint>());
            Marshal.StructureToPtr<X11Native.XPoint>(initialSpot, spotPtr, false);

            spotKeyPtr = Marshal.StringToHGlobalAnsi(X11Native.XNSpotLocation);
            if (_ximFontSet != IntPtr.Zero)
            {
                fontSetKeyPtr = Marshal.StringToHGlobalAnsi(X11Native.XNFontSet);
                preeditAttr = X11Native.XVaCreateNestedList(
                    spotKeyPtr,
                    spotPtr,
                    fontSetKeyPtr,
                    _ximFontSet,
                    IntPtr.Zero);
            }
            else
            {
                preeditAttr = X11Native.XVaCreateNestedList(
                    spotKeyPtr,
                    spotPtr,
                    IntPtr.Zero);
            }

            if (preeditAttr == IntPtr.Zero)
                return IntPtr.Zero;

            return X11Native.XCreateIC(
                _xim,
                X11Native.XNInputStyle,
                new IntPtr(X11Native.XIMPreeditPosition | X11Native.XIMStatusNothing),
                X11Native.XNClientWindow,
                _window,
                X11Native.XNFocusWindow,
                _window,
                X11Native.XNPreeditAttributes,
                preeditAttr,
                IntPtr.Zero);
        }
        catch
        {
            return IntPtr.Zero;
        }
        finally
        {
            if (preeditAttr != IntPtr.Zero)
            {
                try { X11Native.XFree(preeditAttr); } catch { }
            }

            if (fontSetKeyPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(fontSetKeyPtr);

            if (spotKeyPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(spotKeyPtr);

            if (spotPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(spotPtr);
        }
    }

    private IntPtr TryCreateXimFontSet()
    {
        string[] candidates =
        {
            "-misc-fixed-medium-r-normal--14-*-*-*-*-*-*-*,*",
            "-*-*-medium-r-normal--14-*-*-*-*-*-*-*,*",
            "fixed,*"
        };

        for (int i = 0; i < candidates.Length; i++)
        {
            IntPtr missingList = IntPtr.Zero;
            try
            {
                IntPtr fontSet = X11Native.XCreateFontSet(
                    _display,
                    candidates[i],
                    out missingList,
                    out _,
                    out _);

                if (missingList != IntPtr.Zero)
                {
                    try { X11Native.XFreeStringList(missingList); } catch { }
                    missingList = IntPtr.Zero;
                }

                if (fontSet != IntPtr.Zero)
                    return fontSet;
            }
            catch
            {
                if (missingList != IntPtr.Zero)
                {
                    try { X11Native.XFreeStringList(missingList); } catch { }
                }
            }
        }

        return IntPtr.Zero;
    }

    private void UpdateImeSpotCoordinates()
    {
        X11Native.XPoint spot = X11ImeHelper.ComputePhysicalSpotPoint(_imeCaretRectDip, _dpiScale);
        _imeSpotX = spot.x;
        _imeSpotY = spot.y;
    }

    private void ApplyXimSpotLocation()
    {
        if (_disposed || _isClosed || !PlatformInfo.IsLinux || _xic == IntPtr.Zero || _display == IntPtr.Zero)
            return;

        X11Native.XPoint spot = X11ImeHelper.ComputePhysicalSpotPoint(_imeCaretRectDip, _dpiScale);
        if (_hasAppliedImeSpot && _lastAppliedImeSpot.x == spot.x && _lastAppliedImeSpot.y == spot.y)
            return;

        IntPtr spotPtr = IntPtr.Zero;
        IntPtr spotKeyPtr = IntPtr.Zero;
        IntPtr preeditAttr = IntPtr.Zero;
        try
        {
            spotPtr = Marshal.AllocHGlobal(Marshal.SizeOf<X11Native.XPoint>());
            Marshal.StructureToPtr<X11Native.XPoint>(spot, spotPtr, false);

            spotKeyPtr = Marshal.StringToHGlobalAnsi(X11Native.XNSpotLocation);
            preeditAttr = X11Native.XVaCreateNestedList(
                spotKeyPtr,
                spotPtr,
                IntPtr.Zero);

            if (preeditAttr == IntPtr.Zero)
                return;

            X11Native.XSetICValues(
                _xic,
                X11Native.XNPreeditAttributes,
                preeditAttr,
                IntPtr.Zero);

            _lastAppliedImeSpot = spot;
            _hasAppliedImeSpot = true;
        }
        catch
        {
            // Safely ignore missing XIM extensions or unsupported XSetICValues calls.
        }
        finally
        {
            if (preeditAttr != IntPtr.Zero)
            {
                try { X11Native.XFree(preeditAttr); } catch { }
            }

            if (spotKeyPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(spotKeyPtr);

            if (spotPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(spotPtr);
        }
    }

    private MacRect GetWindowScreenRect()
    {
        int x = 0;
        int y = 0;
        try
        {
            if (X11GenieAnimator.XTranslateCoordinates(_display, _window, _rootWindow, 0, 0, out int rootX, out int rootY, out _))
            {
                x = rootX;
                y = rootY;
            }
            else if (X11Native.XGetWindowAttributes(_display, _window, out X11Native.XWindowAttributes attrs) != 0)
            {
                x = attrs.x;
                y = attrs.y;
            }
        }
        catch
        {
            // Keep default origin if coordinate query fails.
        }

        return new MacRect(x, y, Math.Max(1, _pixelWidth), Math.Max(1, _pixelHeight));
    }

    private void ResolveStartCenteredPosition(out int x, out int y)
    {
        int? refX = null;
        int? refY = null;

        if (_windowOptions.OwnerHandle != IntPtr.Zero)
        {
            try
            {
                if (X11Native.XGetWindowAttributes(_display, _windowOptions.OwnerHandle, out X11Native.XWindowAttributes ownerAttrs) != 0 &&
                    ownerAttrs.width > 0 &&
                    ownerAttrs.height > 0)
                {
                    int ownerX = ownerAttrs.x;
                    int ownerY = ownerAttrs.y;
                    if (X11Native.XTranslateCoordinates(_display, _windowOptions.OwnerHandle, _rootWindow, 0, 0, out int rootX, out int rootY, out _))
                    {
                        ownerX = rootX;
                        ownerY = rootY;
                    }

                    refX = ownerX + ownerAttrs.width / 2;
                    refY = ownerY + ownerAttrs.height / 2;
                }
            }
            catch
            {
                // Fall back to active cursor / primary monitor below.
            }
        }

        MacRect workarea = GetMonitorWorkareaForPoint(refX, refY);
        x = (int)Math.Round(workarea.X + Math.Max(0f, (workarea.Width - _pixelWidth) * 0.5f));
        y = (int)Math.Round(workarea.Y + Math.Max(0f, (workarea.Height - _pixelHeight) * 0.5f));
    }

    private MacRect SelectMonitorFromList(MacRect[] monitors, int primaryIndex, int? referenceX, int? referenceY)
    {
        int targetX;
        int targetY;
        bool hasTargetPoint;

        if (referenceX.HasValue && referenceY.HasValue)
        {
            targetX = referenceX.Value;
            targetY = referenceY.Value;
            hasTargetPoint = true;
        }
        else
        {
            hasTargetPoint = TryQueryRootPointer(out targetX, out targetY);
        }

        if (hasTargetPoint)
        {
            for (int i = 0; i < monitors.Length; i++)
            {
                MacRect m = monitors[i];
                if (targetX >= m.Left && targetX < m.Right && targetY >= m.Top && targetY < m.Bottom)
                    return m;
            }

            int closestIdx = 0;
            double closestDistSq = double.MaxValue;
            for (int i = 0; i < monitors.Length; i++)
            {
                double dx = targetX - monitors[i].CenterX;
                double dy = targetY - monitors[i].CenterY;
                double distSq = dx * dx + dy * dy;
                if (distSq < closestDistSq)
                {
                    closestDistSq = distSq;
                    closestIdx = i;
                }
            }

            return monitors[closestIdx];
        }

        int idx = primaryIndex >= 0 && primaryIndex < monitors.Length ? primaryIndex : 0;
        return monitors[idx];
    }

    private MacRect GetMonitorBoundsForPoint(int? referenceX, int? referenceY)
    {
        if (PlatformInfo.IsLinux &&
            X11Native.TryQueryMonitors(_display, _rootWindow, out MacRect[] monitors, out int primaryIndex) &&
            monitors.Length > 0)
        {
            return SelectMonitorFromList(monitors, primaryIndex, referenceX, referenceY);
        }

        int screenW = Math.Max(1, X11Native.XDisplayWidth(_display, _screen));
        int screenH = Math.Max(1, X11Native.XDisplayHeight(_display, _screen));
        return new MacRect(0f, 0f, screenW, screenH);
    }

    private MacRect GetMonitorWorkareaForPoint(int? referenceX, int? referenceY)
    {
        bool hasNetWorkarea = TryQueryNetWorkarea(out MacRect netWorkarea);

        if (PlatformInfo.IsLinux &&
            X11Native.TryQueryMonitors(_display, _rootWindow, out MacRect[] monitors, out int primaryIndex) &&
            monitors.Length > 0)
        {
            MacRect monitor = SelectMonitorFromList(monitors, primaryIndex, referenceX, referenceY);
            if (hasNetWorkarea)
            {
                float left = Math.Max(monitor.Left, netWorkarea.Left);
                float top = Math.Max(monitor.Top, netWorkarea.Top);
                float right = Math.Min(monitor.Right, netWorkarea.Right);
                float bottom = Math.Min(monitor.Bottom, netWorkarea.Bottom);
                float width = right - left;
                float height = bottom - top;
                if (width >= monitor.Width * 0.5f && height >= monitor.Height * 0.5f)
                    return new MacRect(left, top, width, height);
            }

            return monitor;
        }

        if (hasNetWorkarea)
            return netWorkarea;

        int screenW = Math.Max(1, X11Native.XDisplayWidth(_display, _screen));
        int screenH = Math.Max(1, X11Native.XDisplayHeight(_display, _screen));
        return new MacRect(0f, 0f, screenW, screenH);
    }

    private bool TryQueryRootPointer(out int rootX, out int rootY)
    {
        rootX = 0;
        rootY = 0;

        if (!PlatformInfo.IsLinux || _display == IntPtr.Zero || _rootWindow == IntPtr.Zero)
            return false;

        try
        {
            return X11Native.XQueryPointer(
                _display,
                _rootWindow,
                out _,
                out _,
                out rootX,
                out rootY,
                out _,
                out _,
                out _) != 0;
        }
        catch
        {
            return false;
        }
    }

    private bool TryQueryNetWorkarea(out MacRect workarea)
    {
        workarea = MacRect.Empty;
        if (!PlatformInfo.IsLinux || _netWorkareaAtom == IntPtr.Zero || _rootWindow == IntPtr.Zero)
            return false;

        try
        {
            int screenW = Math.Max(1, X11Native.XDisplayWidth(_display, _screen));
            int screenH = Math.Max(1, X11Native.XDisplayHeight(_display, _screen));

            int status = X11Native.XGetWindowProperty(
                _display,
                _rootWindow,
                _netWorkareaAtom,
                IntPtr.Zero,
                new IntPtr(4),
                false,
                new IntPtr(X11Native.XA_CARDINAL),
                out _,
                out int actualFormat,
                out IntPtr nitems,
                out _,
                out IntPtr propData);

            if (status == 0 && propData != IntPtr.Zero)
            {
                try
                {
                    if (actualFormat == 32 && nitems.ToInt64() >= 4)
                    {
                        int x = (int)Marshal.ReadIntPtr(propData, 0 * IntPtr.Size).ToInt64();
                        int y = (int)Marshal.ReadIntPtr(propData, 1 * IntPtr.Size).ToInt64();
                        int w = (int)Marshal.ReadIntPtr(propData, 2 * IntPtr.Size).ToInt64();
                        int h = (int)Marshal.ReadIntPtr(propData, 3 * IntPtr.Size).ToInt64();
                        if (w > 0 && h > 0 && w <= screenW && h <= screenH)
                        {
                            workarea = new MacRect(x, y, w, h);
                            return true;
                        }
                    }
                }
                finally
                {
                    X11Native.XFree(propData);
                }
            }
        }
        catch
        {
            // Fall back to full monitor / display bounds when _NET_WORKAREA is unavailable.
        }

        return false;
    }

    private MacRect GetMaximizeTargetScreenRect()
    {
        MacRect currentRect = GetWindowScreenRect();
        int centerX = (int)Math.Round(currentRect.CenterX);
        int centerY = (int)Math.Round(currentRect.CenterY);
        return GetMonitorWorkareaForPoint(centerX, centerY);
    }

    private MacRect GetRestoreTargetScreenRect()
    {
        if (_hasSavedNormalScreenRect &&
            _savedNormalScreenRect.Width > 0f &&
            _savedNormalScreenRect.Height > 0f)
        {
            return _savedNormalScreenRect;
        }

        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        MacRect currentRect = GetWindowScreenRect();
        MacRect workarea = GetMonitorWorkareaForPoint(
            (int)Math.Round(currentRect.CenterX),
            (int)Math.Round(currentRect.CenterY));
        int maxW = Math.Max(1, (int)Math.Round(workarea.Width));
        int maxH = Math.Max(1, (int)Math.Round(workarea.Height));
        int w = Math.Max(1, Math.Min(maxW, (int)Math.Round(_windowOptions.Width * scale)));
        int h = Math.Max(1, Math.Min(maxH, (int)Math.Round(_windowOptions.Height * scale)));
        int x = (int)Math.Round(workarea.X + Math.Max(0f, (workarea.Width - w) * 0.5f));
        int y = (int)Math.Round(workarea.Y + Math.Max(0f, (workarea.Height - h) * 0.5f));
        return new MacRect(x, y, w, h);
    }

    private void TryPlayAnimatedRestore()
    {
        if (!PlatformInfo.IsLinux ||
            _minimizeEffect == MacWindowMinimizeEffect.None ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled ||
            _isPlayingTransition ||
            _disposed ||
            _isClosed ||
            _window == IntPtr.Zero ||
            _minimizedSnapshot == null ||
            _preMinimizeScreenRect.Width <= 0f ||
            _preMinimizeScreenRect.Height <= 0f)
        {
            ReplaceMinimizedSnapshot(null);
            return;
        }

        MacRect dockTargetRect = ResolveDockTargetRect(_preMinimizeScreenRect, out MacDockEdge edge);

        _isPlayingTransition = true;
        try
        {
            X11GenieAnimator.PlayRestore(
                _display,
                _screen,
                _rootWindow,
                _minimizedSnapshot,
                _preMinimizeScreenRect,
                dockTargetRect,
                edge,
                _minimizeEffect,
                _minimizeEffectDurationMs,
                onCompleted: () => RenderNow(),
                meshCols: _meshColumns,
                meshRows: _meshRows,
                displayHz: _detectedDisplayHz);
        }
        finally
        {
            _isPlayingTransition = false;
            ReplaceMinimizedSnapshot(null);
        }
    }

    private MacRect ResolveDockTargetRect(MacRect windowScreenRect, out MacDockEdge edge)
    {
        int screenW = X11Native.XDisplayWidth(_display, _screen);
        int screenH = X11Native.XDisplayHeight(_display, _screen);

        if (PlatformInfo.IsLinux && _netWmIconGeometryAtom != IntPtr.Zero && _window != IntPtr.Zero)
        {
            try
            {
                int status = X11Native.XGetWindowProperty(
                    _display,
                    _window,
                    _netWmIconGeometryAtom,
                    IntPtr.Zero,
                    new IntPtr(4),
                    false,
                    new IntPtr(X11Native.XA_CARDINAL),
                    out _,
                    out int actualFormat,
                    out IntPtr nitems,
                    out _,
                    out IntPtr propData);

                if (status == 0 && propData != IntPtr.Zero)
                {
                    try
                    {
                        if (actualFormat == 32 && nitems.ToInt64() >= 4)
                        {
                            int[] raw =
                            {
                                (int)Marshal.ReadIntPtr(propData, 0 * IntPtr.Size).ToInt64(),
                                (int)Marshal.ReadIntPtr(propData, 1 * IntPtr.Size).ToInt64(),
                                (int)Marshal.ReadIntPtr(propData, 2 * IntPtr.Size).ToInt64(),
                                (int)Marshal.ReadIntPtr(propData, 3 * IntPtr.Size).ToInt64()
                            };

                            if (X11GenieAnimator.TryResolveIconGeometryTarget(raw, screenW, screenH, out edge, out MacRect iconRect))
                                return iconRect;
                        }
                    }
                    finally
                    {
                        X11Native.XFree(propData);
                    }
                }
            }
            catch
            {
                // Fall back to default bottom dock target when _NET_WM_ICON_GEOMETRY is unavailable.
            }
        }

        MacRect monitor = GetMonitorBoundsForPoint(
            (int)Math.Round(windowScreenRect.CenterX),
            (int)Math.Round(windowScreenRect.CenterY));
        var localWindowRect = new MacRect(
            windowScreenRect.X - monitor.X,
            windowScreenRect.Y - monitor.Y,
            windowScreenRect.Width,
            windowScreenRect.Height);
        MacRect localDock = X11GenieAnimator.ComputeDefaultDockTarget(
            localWindowRect,
            Math.Max(1, (int)Math.Round(monitor.Width)),
            Math.Max(1, (int)Math.Round(monitor.Height)),
            _dpiScale,
            out edge);
        return new MacRect(
            localDock.X + monitor.X,
            localDock.Y + monitor.Y,
            localDock.Width,
            localDock.Height);
    }

    private void ReplaceMinimizedSnapshot(SKImage? nextSnapshot)
    {
        if (ReferenceEquals(_minimizedSnapshot, nextSnapshot))
            return;

        _minimizedSnapshot?.Dispose();
        _minimizedSnapshot = nextSnapshot;
    }

    private void OnSystemThemeChanged(MacThemeMode mode)
    {
        if (!_disposed && !_isClosed)
            SystemThemeChanged?.Invoke(mode);
    }

    private void AdvertiseXdndAware()
    {
        if (_xdndAwareAtom == IntPtr.Zero || _window == IntPtr.Zero)
            return;

        IntPtr mem = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            Marshal.WriteIntPtr(mem, new IntPtr(5)); // Xdnd protocol version 5
            X11Native.XChangeProperty(
                _display,
                _window,
                _xdndAwareAtom,
                new IntPtr(X11Native.XA_ATOM),
                32,
                X11Native.PropModeReplace,
                mem,
                1);
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }

    /// <inheritdoc />
    public MacDragDropEffects StartOsDrag(MacDataObject data, MacDragDropEffects allowedEffects)
    {
        if (_disposed ||
            _isClosed ||
            !PlatformInfo.IsLinux ||
            _window == IntPtr.Zero ||
            data == null ||
            data.IsEmpty ||
            allowedEffects == MacDragDropEffects.None)
        {
            return MacDragDropEffects.None;
        }

        DismissOwnedPopups();
        _pressedButtonMask = 0;

        return _xdndManager.StartOutboundDrag(_display, _window, data, allowedEffects);
    }

    private void RefuseXdndSelectionRequest(ref X11Native.XSelectionRequestEvent request)
    {
        if (request.requestor == IntPtr.Zero || _display == IntPtr.Zero)
            return;

        var notify = new X11Native.XEvent();
        notify.SelectionEvent = new X11Native.XSelectionEvent
        {
            type = X11Native.SelectionNotify,
            display = request.display != IntPtr.Zero ? request.display : _display,
            requestor = request.requestor,
            selection = request.selection,
            target = request.target,
            property = IntPtr.Zero,
            time = request.time
        };

        try
        {
            X11Native.XSendEvent(_display, request.requestor, false, IntPtr.Zero, ref notify);
            X11Native.XFlush(_display);
        }
        catch
        {
            // Ignore disconnected requestor windows.
        }
    }

    private void HandleXdndEnter(ref X11Native.XClientMessageEvent msg)
    {
        if (_xdndEnteredRaised)
            OsDragLeft?.Invoke();

        ResetXdndState();
        _xdndSourceWindow = msg.ptr1;

        if (_xdndSourceWindow == IntPtr.Zero)
            return;

        long flags = msg.ptr2.ToInt64();
        bool hasMoreThanThreeTypes = (flags & 1L) != 0;

        if (!hasMoreThanThreeTypes)
        {
            RecordXdndOfferedAtom(msg.ptr3);
            RecordXdndOfferedAtom(msg.ptr4);
            RecordXdndOfferedAtom(msg.ptr5);
            return;
        }

        if (_xdndTypeListAtom == IntPtr.Zero)
            return;

        try
        {
            int status = X11Native.XGetWindowProperty(
                _display,
                _xdndSourceWindow,
                _xdndTypeListAtom,
                IntPtr.Zero,
                new IntPtr(1024),
                false,
                new IntPtr(X11Native.XA_ATOM),
                out _,
                out int actualFormat,
                out IntPtr nitems,
                out _,
                out IntPtr propData);

            if (status != 0 || propData == IntPtr.Zero)
                return;

            try
            {
                if (actualFormat != 32)
                    return;

                int count = (int)Math.Min(1024L, Math.Max(0L, nitems.ToInt64()));
                for (int i = 0; i < count; i++)
                {
                    IntPtr atom = Marshal.ReadIntPtr(propData, i * IntPtr.Size);
                    RecordXdndOfferedAtom(atom);
                }
            }
            finally
            {
                X11Native.XFree(propData);
            }
        }
        catch
        {
            _xdndSupportsUriList = false;
            _xdndSupportsText = false;
            _xdndPreferredTextAtom = IntPtr.Zero;
        }
    }

    private void RecordXdndOfferedAtom(IntPtr atom)
    {
        if (atom == IntPtr.Zero)
            return;

        if (_textUriListAtom != IntPtr.Zero && atom == _textUriListAtom)
        {
            _xdndSupportsUriList = true;
            return;
        }

        if (_textPlainUtf8Atom != IntPtr.Zero && atom == _textPlainUtf8Atom)
        {
            _xdndSupportsText = true;
            _xdndPreferredTextAtom = _textPlainUtf8Atom;
        }
        else if (_utf8StringAtom != IntPtr.Zero && atom == _utf8StringAtom)
        {
            _xdndSupportsText = true;
            if (_xdndPreferredTextAtom != _textPlainUtf8Atom)
                _xdndPreferredTextAtom = _utf8StringAtom;
        }
        else if (_textPlainAtom != IntPtr.Zero && atom == _textPlainAtom)
        {
            _xdndSupportsText = true;
            if (_xdndPreferredTextAtom == IntPtr.Zero || _xdndPreferredTextAtom == _stringAtom)
                _xdndPreferredTextAtom = _textPlainAtom;
        }
        else if (_stringAtom != IntPtr.Zero && atom == _stringAtom)
        {
            _xdndSupportsText = true;
            if (_xdndPreferredTextAtom == IntPtr.Zero)
                _xdndPreferredTextAtom = _stringAtom;
        }
    }

    private void HandleXdndPosition(ref X11Native.XClientMessageEvent msg)
    {
        IntPtr source = msg.ptr1;
        if (source == IntPtr.Zero)
            return;

        if (_xdndSourceWindow == IntPtr.Zero)
            _xdndSourceWindow = source;

        long packedCoords = msg.ptr3.ToInt64();
        int rootX = (short)((packedCoords >> 16) & 0xFFFF);
        int rootY = (short)(packedCoords & 0xFFFF);

        int clientX = rootX;
        int clientY = rootY;
        try
        {
            if (X11Native.XTranslateCoordinates(_display, _rootWindow, _window, rootX, rootY, out int winX, out int winY, out _))
            {
                clientX = winX;
                clientY = winY;
            }
            else
            {
                MacRect screenRect = GetWindowScreenRect();
                clientX = rootX - (int)Math.Round(screenRect.X);
                clientY = rootY - (int)Math.Round(screenRect.Y);
            }
        }
        catch
        {
            // Keep screen fallback coordinates if translation fails.
        }

        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        _xdndLastDropPositionDip = new MacPoint(clientX / scale, clientY / scale);
        _xdndAllowedEffects = MapXdndActionAtomToEffects(msg.ptr5);
        _xdndLastModifiers = QueryLiveModifiers();

        bool hasSupportedType = _xdndSupportsUriList || _xdndSupportsText;
        MacDragDropEffects resolvedEffects = MacDragDropEffects.None;

        if (hasSupportedType)
        {
            if (OsDragEntered != null || OsDragOver != null)
            {
                MacDataObject previewData = BuildXdndPreviewDataObject();
                var dragArgs = new MacDragEventArgs(
                    _xdndLastDropPositionDip,
                    previewData,
                    _xdndAllowedEffects,
                    _xdndLastModifiers,
                    sourceElement: null,
                    isExternalOsDrag: true);

                if (!_xdndEnteredRaised)
                {
                    _xdndEnteredRaised = true;
                    OsDragEntered?.Invoke(dragArgs);
                }

                OsDragOver?.Invoke(dragArgs);
                resolvedEffects = dragArgs.Effects;

                // Preserve legacy FilesDropped-only compatibility when no OsDropped listener overrides effects.
                if (resolvedEffects == MacDragDropEffects.None &&
                    _xdndSupportsUriList &&
                    FilesDropped != null &&
                    OsDropped == null &&
                    !dragArgs.Handled)
                {
                    resolvedEffects = MacDragDropEffects.Copy;
                }
            }
            else if (_xdndSupportsUriList || (_xdndSupportsText && OsDropped != null))
            {
                resolvedEffects = MacDragDropEffects.Copy;
            }
        }

        _xdndLastAcceptedEffects = resolvedEffects;
        bool accepted = hasSupportedType && resolvedEffects != MacDragDropEffects.None;
        IntPtr actionAtom = accepted ? MapEffectsToXdndActionAtom(resolvedEffects) : IntPtr.Zero;

        if (_xdndStatusAtom == IntPtr.Zero)
            return;

        // bit 0: accept drop; bit 1: keep sending XdndPosition updates while moving inside this window
        IntPtr statusFlags = accepted ? new IntPtr(3) : new IntPtr(2);

        var statusReply = new X11Native.XEvent();
        statusReply.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = _display,
            window = source,
            message_type = _xdndStatusAtom,
            format = 32,
            ptr1 = _window,
            ptr2 = statusFlags,
            ptr3 = IntPtr.Zero,
            ptr4 = IntPtr.Zero,
            ptr5 = actionAtom
        };

        X11Native.XSendEvent(_display, source, false, IntPtr.Zero, ref statusReply);
        X11Native.XFlush(_display);
    }

    private void HandleXdndDrop(ref X11Native.XClientMessageEvent msg)
    {
        IntPtr source = msg.ptr1 != IntPtr.Zero ? msg.ptr1 : _xdndSourceWindow;
        _xdndSourceWindow = source;

        IntPtr targetAtom = IntPtr.Zero;
        if (_xdndSupportsUriList && _textUriListAtom != IntPtr.Zero)
            targetAtom = _textUriListAtom;
        else if (_xdndSupportsText && _xdndPreferredTextAtom != IntPtr.Zero)
            targetAtom = _xdndPreferredTextAtom;

        bool rejectedByHover = (OsDragEntered != null || OsDragOver != null) &&
            _xdndLastAcceptedEffects == MacDragDropEffects.None &&
            !(_xdndSupportsUriList && FilesDropped != null && OsDropped == null);

        if (targetAtom == IntPtr.Zero ||
            rejectedByHover ||
            _xdndSelectionAtom == IntPtr.Zero ||
            _xdndDataPropertyAtom == IntPtr.Zero)
        {
            bool wasEntered = _xdndEnteredRaised;
            SendXdndFinished(source, accepted: false, actionAtom: IntPtr.Zero);
            ResetXdndState();
            if (wasEntered)
                OsDragLeft?.Invoke();
            return;
        }

        _xdndPendingTargetAtom = targetAtom;
        IntPtr timestamp = msg.ptr3 != IntPtr.Zero ? msg.ptr3 : new IntPtr(X11Native.CurrentTime);
        X11Native.XDeleteProperty(_display, _window, _xdndDataPropertyAtom);
        X11Native.XConvertSelection(
            _display,
            _xdndSelectionAtom,
            targetAtom,
            _xdndDataPropertyAtom,
            _window,
            timestamp);
        X11Native.XFlush(_display);
    }

    private void HandleXdndSelectionNotify(ref X11Native.XSelectionEvent selectionEvent)
    {
        IntPtr source = _xdndSourceWindow;
        MacPoint dropPositionDip = _xdndLastDropPositionDip;
        MacDragDropEffects allowedEffects = _xdndAllowedEffects;
        MacDragDropEffects lastAcceptedEffects = _xdndLastAcceptedEffects;
        MacKeyModifiers modifiers = _xdndLastModifiers;
        IntPtr targetAtom = _xdndPendingTargetAtom != IntPtr.Zero ? _xdndPendingTargetAtom : selectionEvent.target;

        var dataObj = new MacDataObject();
        IReadOnlyList<string> droppedFiles = Array.Empty<string>();

        if (selectionEvent.property != IntPtr.Zero)
        {
            byte[]? rawBytes = X11XdndManager.ReadSelectionPropertyWithIncr(
                _display,
                _window,
                selectionEvent.property,
                _incrAtom,
                X11XdndManager.DefaultMaxIncrBytes);

            if (rawBytes != null && rawBytes.Length > 0)
            {
                if (_textUriListAtom != IntPtr.Zero && targetAtom == _textUriListAtom)
                {
                    string payload = Encoding.UTF8.GetString(rawBytes);
                    droppedFiles = LinuxFileDialogProvider.DecodeFileUriList(payload);
                    if (droppedFiles.Count > 0)
                        dataObj.Files = droppedFiles;
                }
                else
                {
                    string? mime = X11Native.TryGetAtomName(_display, targetAtom);
                    if (!string.IsNullOrWhiteSpace(mime))
                    {
                        X11XdndManager.PopulateInboundPayload(dataObj, mime, rawBytes);
                    }
                    else
                    {
                        dataObj.Text = Encoding.UTF8.GetString(rawBytes);
                    }
                }
            }
        }

        bool accepted = false;
        bool wasEntered = _xdndEnteredRaised;
        MacDragDropEffects finalEffect = lastAcceptedEffects != MacDragDropEffects.None
            ? lastAcceptedEffects
            : MacDragDropEffects.Copy;

        ResetXdndState();

        if (!dataObj.IsEmpty)
        {
            if (OsDropped != null)
            {
                var dropArgs = new MacDragEventArgs(
                    dropPositionDip,
                    dataObj,
                    allowedEffects,
                    modifiers,
                    sourceElement: null,
                    isExternalOsDrag: true)
                {
                    Effects = finalEffect
                };

                OsDropped.Invoke(dropArgs);
                accepted = dropArgs.Handled || dropArgs.Effects != MacDragDropEffects.None;
                if (dropArgs.Effects != MacDragDropEffects.None)
                    finalEffect = dropArgs.Effects;

                if (!dropArgs.Handled && droppedFiles.Count > 0 && FilesDropped != null)
                {
                    FilesDropped.Invoke(new MacFileDropEventArgs(dropPositionDip, droppedFiles, modifiers));
                    accepted = true;
                }
            }
            else if (droppedFiles.Count > 0)
            {
                FilesDropped?.Invoke(new MacFileDropEventArgs(dropPositionDip, droppedFiles, modifiers));
                accepted = true;
            }
        }
        else if (wasEntered)
        {
            OsDragLeft?.Invoke();
        }

        IntPtr finishedAction = accepted ? MapEffectsToXdndActionAtom(finalEffect) : IntPtr.Zero;
        SendXdndFinished(source, accepted, finishedAction);

        if (accepted)
            Invalidate();
    }

    private void HandleXdndLeave()
    {
        bool wasEntered = _xdndEnteredRaised;
        ResetXdndState();
        if (wasEntered)
            OsDragLeft?.Invoke();
    }

    private void SendXdndFinished(IntPtr sourceWindow, bool accepted, IntPtr actionAtom)
    {
        if (sourceWindow == IntPtr.Zero || _xdndFinishedAtom == IntPtr.Zero || _window == IntPtr.Zero)
            return;

        IntPtr resolvedAction = accepted
            ? (actionAtom != IntPtr.Zero ? actionAtom : _xdndActionCopyAtom)
            : IntPtr.Zero;

        var finished = new X11Native.XEvent();
        finished.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = _display,
            window = sourceWindow,
            message_type = _xdndFinishedAtom,
            format = 32,
            ptr1 = _window,
            ptr2 = accepted ? new IntPtr(1) : IntPtr.Zero,
            ptr3 = resolvedAction,
            ptr4 = IntPtr.Zero,
            ptr5 = IntPtr.Zero
        };

        X11Native.XSendEvent(_display, sourceWindow, false, IntPtr.Zero, ref finished);
        X11Native.XFlush(_display);
    }

    private void ResetXdndState()
    {
        _xdndSourceWindow = IntPtr.Zero;
        _xdndSupportsUriList = false;
        _xdndSupportsText = false;
        _xdndPreferredTextAtom = IntPtr.Zero;
        _xdndEnteredRaised = false;
        _xdndAllowedEffects = MacDragDropEffects.Copy;
        _xdndLastAcceptedEffects = MacDragDropEffects.None;
        _xdndLastModifiers = MacKeyModifiers.None;
        _xdndPendingTargetAtom = IntPtr.Zero;
    }

    private MacDataObject BuildXdndPreviewDataObject()
    {
        var data = new MacDataObject();
        if (_xdndSupportsUriList)
            data.SetData(MacDataFormats.Files, Array.Empty<string>());
        if (_xdndSupportsText)
            data.Text = string.Empty;
        return data;
    }

    private MacDragDropEffects MapXdndActionAtomToEffects(IntPtr actionAtom)
    {
        if (actionAtom == IntPtr.Zero)
            return MacDragDropEffects.All;
        if (_xdndActionCopyAtom != IntPtr.Zero && actionAtom == _xdndActionCopyAtom)
            return MacDragDropEffects.Copy;
        if (_xdndActionMoveAtom != IntPtr.Zero && actionAtom == _xdndActionMoveAtom)
            return MacDragDropEffects.Move;
        if (_xdndActionLinkAtom != IntPtr.Zero && actionAtom == _xdndActionLinkAtom)
            return MacDragDropEffects.Link;
        return MacDragDropEffects.All;
    }

    private IntPtr MapEffectsToXdndActionAtom(MacDragDropEffects effects)
    {
        if ((effects & MacDragDropEffects.Move) != 0 && _xdndActionMoveAtom != IntPtr.Zero)
            return _xdndActionMoveAtom;
        if ((effects & MacDragDropEffects.Link) != 0 && _xdndActionLinkAtom != IntPtr.Zero)
            return _xdndActionLinkAtom;
        if ((effects & MacDragDropEffects.Copy) != 0 && _xdndActionCopyAtom != IntPtr.Zero)
            return _xdndActionCopyAtom;
        return _xdndActionCopyAtom;
    }

    private MacKeyModifiers QueryLiveModifiers()
    {
        if (!PlatformInfo.IsLinux || _display == IntPtr.Zero || _rootWindow == IntPtr.Zero)
            return MacKeyModifiers.None;

        try
        {
            if (X11Native.XQueryPointer(
                    _display,
                    _rootWindow,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _,
                    out uint mask) != 0)
            {
                return X11Native.MapModifiers(mask);
            }
        }
        catch
        {
            // Ignore modifier query failure.
        }

        return MacKeyModifiers.None;
    }

    private static uint[] PackPremultipliedBgraToNetWmIcon(byte[] bgraPixels, int width, int height)
    {
        int pixelCount = checked(width * height);
        uint[] result = new uint[checked(2 + pixelCount)];
        result[0] = (uint)width;
        result[1] = (uint)height;

        for (int i = 0; i < pixelCount; i++)
        {
            int offset = i * 4;
            byte b = bgraPixels[offset + 0];
            byte g = bgraPixels[offset + 1];
            byte r = bgraPixels[offset + 2];
            byte a = bgraPixels[offset + 3];

            if (a == 0)
            {
                result[2 + i] = 0u;
            }
            else if (a == 255)
            {
                result[2 + i] = ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b;
            }
            else
            {
                int halfA = a >> 1;
                uint ur = (uint)Math.Min(255, (r * 255 + halfA) / a);
                uint ug = (uint)Math.Min(255, (g * 255 + halfA) / a);
                uint ub = (uint)Math.Min(255, (b * 255 + halfA) / a);
                result[2 + i] = ((uint)a << 24) | (ur << 16) | (ug << 8) | ub;
            }
        }

        return result;
    }

    private static uint[]? ConvertBitmapToNetWmIcon(SKBitmap source, int maxDimension)
    {
        int targetW = source.Width;
        int targetH = source.Height;
        if (targetW > maxDimension || targetH > maxDimension)
        {
            double scale = Math.Min((double)maxDimension / targetW, (double)maxDimension / targetH);
            targetW = Math.Max(1, (int)Math.Round(targetW * scale));
            targetH = Math.Max(1, (int)Math.Round(targetH * scale));
        }

        var dstInfo = new SKImageInfo(targetW, targetH, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var converted = new SKBitmap(dstInfo);
        if (!source.ScalePixels(converted, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None)))
            return null;

        IntPtr pixelPtr = converted.GetPixels();
        if (pixelPtr == IntPtr.Zero)
            return null;

        int pixelCount = checked(targetW * targetH);
        int byteCount = checked(pixelCount * 4);
        byte[] bgra = new byte[byteCount];
        Marshal.Copy(pixelPtr, bgra, 0, byteCount);

        uint[] result = new uint[checked(2 + pixelCount)];
        result[0] = (uint)targetW;
        result[1] = (uint)targetH;
        for (int i = 0; i < pixelCount; i++)
        {
            int offset = i * 4;
            uint b = bgra[offset + 0];
            uint g = bgra[offset + 1];
            uint r = bgra[offset + 2];
            uint a = bgra[offset + 3];
            result[2 + i] = (a << 24) | (r << 16) | (g << 8) | b;
        }

        return result;
    }
}

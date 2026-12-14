using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Pure helper methods for converting device-independent IME caret anchor rectangles
/// into physical Win32 client pixel coordinates.
/// </summary>
public static class Win32ImeHelper
{
    /// <summary>
    /// Converts a DIP-space caret rectangle into physical client pixel coordinates for Win32 <c>imm32</c> APIs.
    /// </summary>
    public static Win32Native.RECT ComputePhysicalCaretRect(MacRect dipRect, float dpiScale)
    {
        float scale = float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0f
            ? 1f
            : dpiScale;

        float safeX = float.IsNaN(dipRect.X) || float.IsInfinity(dipRect.X) ? 0f : dipRect.X;
        float safeY = float.IsNaN(dipRect.Y) || float.IsInfinity(dipRect.Y) ? 0f : dipRect.Y;
        float safeW = float.IsNaN(dipRect.Width) || float.IsInfinity(dipRect.Width) || dipRect.Width < 0f ? 0f : dipRect.Width;
        float safeH = float.IsNaN(dipRect.Height) || float.IsInfinity(dipRect.Height) || dipRect.Height < 0f ? 0f : dipRect.Height;

        int left = Math.Max(0, (int)Math.Round(safeX * scale));
        int top = Math.Max(0, (int)Math.Round(safeY * scale));
        int width = Math.Max(1, (int)Math.Round(safeW * scale));
        int height = Math.Max(1, (int)Math.Round(safeH * scale));

        return new Win32Native.RECT
        {
            Left = left,
            Top = top,
            Right = left + width,
            Bottom = top + height
        };
    }

    /// <summary>
    /// Returns <see langword="true"/> only for <c>WM_IME_NOTIFY</c> commands where repositioning the
    /// candidate window is safe and needed (<see cref="Win32Native.IMN_OPENCANDIDATE"/> and
    /// <see cref="Win32Native.IMN_CHANGECANDIDATE"/>). Commands synchronously raised by
    /// <c>ImmSetCompositionWindow</c> / <c>ImmSetCandidateWindow</c> themselves (such as
    /// <see cref="Win32Native.IMN_SETCOMPOSITIONWINDOW"/> and <see cref="Win32Native.IMN_SETCANDIDATEPOS"/>)
    /// MUST return <see langword="false"/> to prevent infinite recursion and <see cref="StackOverflowException"/>.
    /// </summary>
    public static bool ShouldUpdateImePositionOnNotify(int notifyCommand) =>
        notifyCommand == Win32Native.IMN_OPENCANDIDATE ||
        notifyCommand == Win32Native.IMN_CHANGECANDIDATE;

    /// <summary>
    /// Maps Win32 <c>GCS_COMPATTR</c> attribute bytes and <c>GCS_COMPCLAUSE</c> boundary offsets
    /// into contiguous <see cref="MacImeClauseSpan"/> segments for inline CJK IME pre-edit rendering.
    /// </summary>
    public static IReadOnlyList<MacImeClauseSpan> ParseImeCompositionClauses(
        string compositionText,
        byte[]? compAttr,
        int[]? compClause) =>
        Win32Window.ParseImeCompositionClauses(compositionText, compAttr, compClause);
}

/// <summary>
/// Native Win32 desktop window implementing borderless macOS-style custom chrome,
/// Per-Monitor V2 DPI scaling, hardware/software presentation, and full pointer/keyboard routing.
/// </summary>
public sealed class Win32Window :
    IPlatformWindow,
    IPerformanceWindowCapability,
    IDirtyRectPresentCapability,
    IPointerCaptureLossCapability,
    IImeCompositionCapability,
    IAdvancedWindowCapability,
    IWindowTitleBarThemeCapability,
    IImeCompositionRefreshCapability,
    IOsDragDropCapability,
    IOsPopupHostCapability,
    IWindowAttentionCapability,
    IWindowSizeConstraintsCapability
{
    private const float DefaultResizeBorderDip = 6f;
    private const int ScMaximize = 0xF030;
    private const uint WmNcLButtonDblClk = 0x00A3;
    private const uint WmNcRButtonDown = 0x00A4;
    private const int CoENotInitialized = unchecked((int)0x800401F0);
    private const int MaxConsecutiveGpuContextLosses = 3;
    private const string SharedWindowClassName = "MacUISharpWin32Window";
    private const uint SpiGetFontSmoothing = 0x004A;
    private const uint SpiSetFontSmoothing = 0x004B;
    private const uint SpiGetFontSmoothingType = 0x200A;
    private const uint SpiSetFontSmoothingType = 0x200B;
    private const uint SpiGetFontSmoothingOrientation = 0x2012;
    private const uint SpiSetFontSmoothingOrientation = 0x2013;
    private const uint SpiSetWheelScrollLines = 0x0069;
    private const uint SpiSetWheelScrollChars = 0x006D;
    private const uint WheelPageScroll = 0xFFFFFFFFu;
    private const int DefaultWheelScrollLines = 3;
    private const int PageScrollEquivalentLines = 12;
    private const int LogFontWeightNormal = 400;
    private const byte LogFontDefaultCharSet = 1;
    private const byte LogFontClearTypeQuality = 5;
    private const uint FeFontSmoothingClearType = 0x0002;
    private const uint FeFontSmoothingOrientationBgr = 0x0000;
    private const uint FeFontSmoothingOrientationRgb = 0x0001;
    private static readonly Guid ClsidTaskbarList = new("56FDF344-FD6D-11d0-958A-006097C9A090");
    private static readonly Guid IidTaskbarList3 = new("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF");

    private static readonly object s_classLock = new();
    private static readonly ConcurrentDictionary<IntPtr, Win32Window> s_liveWindows = new();
    private static readonly Win32Native.WndProcDelegate s_sharedWndProc = SharedWndProc;
    private static readonly uint s_taskbarButtonCreatedMsg = RegisterTaskbarButtonCreatedMessage();
    private static bool s_classRegistered;
    private static IntPtr s_registeredHInstance;
    private static int s_cachedPixelGeometry = -1;
    private static int s_cachedWheelScrollLines = int.MinValue;
    private static int s_cachedWheelScrollChars = int.MinValue;
    private static float s_lastNotifiedDpiScale = 1f;

    [ThreadStatic]
    private static Win32Window? s_creatingWindow;

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ComReleaseDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int TaskbarHrInitDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int TaskbarSetProgressValueDelegate(IntPtr self, IntPtr hwnd, ulong ullCompleted, ulong ullTotal);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int TaskbarSetProgressStateDelegate(IntPtr self, IntPtr hwnd, uint tbpFlags);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int TaskbarSetOverlayIconDelegate(IntPtr self, IntPtr hwnd, IntPtr hIcon, string? pszDescription);
#endif

    private readonly MacWindowOptions _windowOptions;
    private readonly MacPlatformOptions _platformOptions;
    private readonly IntPtr _hInstance;
    private readonly int _uiThreadId;
    private readonly object _pinSync = new();
    private readonly object _activePopupsLock = new();
    private readonly Win32Native.WndProcDelegate _wndProcDelegate;
    private readonly Stopwatch _clickWatch = Stopwatch.StartNew();
    private readonly object _taskbarProgressSync = new();
    private readonly Win32SystemThemeProvider _systemThemeProvider = new();
    private readonly List<Win32OsPopupWindow> _activePopups = new();

    private ISurfacePresenter? _presenter;
    private bool _presenterDisposed = true;
    private bool _isRecoveringPresenter;
    private int _consecutiveContextLossCount;

    private GCHandle _wndProcPin;
    private bool _wndProcPinAllocated;
    private IntPtr _hwnd;
    private IntPtr _nativeHwndForTeardown;
    private volatile bool _wmDestroySeen;
    private int _wndProcDepth;
    private int _disposedFlag;
    private int _pixelWidth;
    private int _pixelHeight;
    private float _dpiScale = 1f;
    private int _detectedDisplayHz = 60;
    private IntPtr _currentMonitorHandle;
    private MacWindowState _windowState = MacWindowState.Normal;
    private bool _isActive = true;
    private string _title;
    private IntPtr _currentCursorHandle;
    private bool _trackingMouse;
    private bool _trackingNcMouse;
    private bool _ncMaxButtonPressed;
    private bool _hoveringNcMaxButton;
    private bool _needsRender = true;
    private bool _isRendering;
    private bool _isCapturingSnapshot;
    private long _lastRenderTimestampTicks;
    private MacPerformanceMode _performanceMode;
    private MacFrameRateLimitMode _frameRateMode;
    private int _targetFps;
    private bool _isShown;
    private bool _isClosed;
    private volatile bool _disposed;
    private bool _inSizeMove;
    private bool _inDpiChanged;
    private bool _wmSizeDispatchedInDpiChanged;
    private bool _ownerDisabledByModal;
    private char _pendingHighSurrogate;
    private bool _imeCompositionActive;
    private int _pressedButtonMask;
    private bool _hasPointerCapture;
    private bool _releasingCaptureInternally;
    private MacPointerButton _lastClickButton = MacPointerButton.None;
    private int _lastClickCount;
    private long _lastClickTimeMs;
    private MacPoint _lastClickPos;
    private MacRect _imeCaretRectDip = new(0f, 0f, 1f, 20f);
    private bool _hasImeCaretRect;
    private bool _isApplyingImePosition;
    private bool _hasLastAppliedImeRect;
    private Win32Native.RECT _lastAppliedImeRect;
    private float _lastAppliedImeDpiScale;
    private bool? _lastAppliedInlineImeMode;
    private MacWindowMinimizeEffect _minimizeEffect;
    private int _minimizeEffectDurationMs;
    private MacWindowMaximizeEffect _maximizeEffect;
    private int _maximizeEffectDurationMs;
    private readonly int _meshColumns;
    private readonly int _meshRows;
    private bool _isPlayingTransition;
    private SKImage? _minimizedSnapshot;
    private MacRect _preMinimizeScreenRect;
    private MacRect _preMinimizeTaskbarRect;
    private MacDockEdge _preMinimizeDockEdge = MacDockEdge.Bottom;
    private bool _wasMaximizedBeforeMinimize;
    private MacRect _preMaximizeScreenRect;
    private MacWindowBackdropType _backdrop = MacWindowBackdropType.None;
    private bool _isDarkTitleBarHint;
    private IntPtr _bigIconHandle;
    private IntPtr _smallIconHandle;
    private IntPtr _overlayIconHandle;
    private IntPtr _taskbarList3Ptr;
    private bool _taskbarList3InitAttempted;
    private bool _comInitializedForTaskbar;
    private bool _hasPendingTaskbarProgress;
    private MacTaskbarProgressState _pendingTaskbarState;
    private double _pendingTaskbarProgress;
    private bool _hasLastProgress;
    private MacTaskbarProgressState _lastProgressState;
    private double _lastProgressValue;
    private bool _hasPendingTaskbarOverlay;
    private bool _taskbarWakePosted;
    private MacImageSource? _pendingTaskbarOverlayIcon;
    private string? _pendingTaskbarOverlayDescription;
    private MacImageSource? _lastOverlayIcon;
    private string? _lastOverlayDescription;
    private Win32AccessibilityProvider? _uiaProvider;
    private Win32OleDropTarget? _oleDropTarget;
    private bool _isFullscreen;
    private Win32Native.RECT _preFullscreenWindowRect;
    private bool _hasPreFullscreenWindowRect;
    private bool _wasMaximizedBeforeFullscreen;
    private uint _preFullscreenStyle;
    private bool _topMost;
    private bool _showInTaskbar = true;
    private float _windowOpacity = 1f;
    private bool _clickThrough;
    private bool _canMinimize = true;
    private bool _canMaximize = true;
    private int _maxWidth;
    private int _maxHeight;
    private MacPoint _lastKnownPositionDip;

    static Win32Window()
    {
        EnsurePlatformPixelGeometryDetectorRegistered();
    }

    internal Win32Window(MacWindowOptions windowOptions, MacPlatformOptions platformOptions)
    {
        _windowOptions = windowOptions ?? throw new ArgumentNullException(nameof(windowOptions));
        _platformOptions = platformOptions ?? new MacPlatformOptions();
        _uiThreadId = Environment.CurrentManagedThreadId;
        _title = windowOptions.Title ?? "MacUI.Sharp";
        _performanceMode = _platformOptions.PerformanceMode;
        _targetFps = MacPerformancePolicy.NormalizeTargetFps(_platformOptions.TargetFps);
        _frameRateMode = _platformOptions.FrameRateMode == MacFrameRateLimitMode.AutoVSync && _targetFps > 0
            ? MacFrameRateLimitMode.FixedCap
            : _platformOptions.FrameRateMode;
        _lastRenderTimestampTicks = Stopwatch.GetTimestamp();

        MacWindowTransitionOptions transitions = _windowOptions.TransitionOptions ?? new MacWindowTransitionOptions();
        _minimizeEffect = transitions.MinimizeEffect;
        _minimizeEffectDurationMs = MathHelper.Clamp(transitions.DurationMs > 0 ? transitions.DurationMs : 360, 60, 3000);
        _maximizeEffect = transitions.MaximizeEffect;
        _maximizeEffectDurationMs = MathHelper.Clamp(transitions.MaximizeDurationMs > 0 ? transitions.MaximizeDurationMs : 280, 60, 3000);
        _meshColumns = MathHelper.Clamp(transitions.MeshColumns > 0 ? transitions.MeshColumns : 24, 4, 128);
        _meshRows = MathHelper.Clamp(transitions.MeshRows > 0 ? transitions.MeshRows : 32, 4, 128);
        _hInstance = Win32Native.GetModuleHandleW(null);
        _wndProcDelegate = WndProc;
        _currentCursorHandle = Win32Native.LoadCursorW(IntPtr.Zero, new IntPtr(Win32Native.IDC_ARROW));

        EnsureWindowClassRegistered(_hInstance);

        _topMost = _windowOptions.TopMost;
        _showInTaskbar = _windowOptions.ShowInTaskbar;
        _canMinimize = _windowOptions.CanMinimize;
        _canMaximize = _windowOptions.CanMaximize;
        _maxWidth = Math.Max(0, _windowOptions.MaxWidth);
        _maxHeight = Math.Max(0, _windowOptions.MaxHeight);
        _windowOpacity = SanitizeOpacity(_windowOptions.WindowOpacity);
        _clickThrough = _windowOptions.ClickThrough;

        uint style = Win32Native.WS_OVERLAPPED | Win32Native.WS_CAPTION | Win32Native.WS_SYSMENU |
                     Win32Native.WS_CLIPCHILDREN | Win32Native.WS_CLIPSIBLINGS;

        if (_canMinimize)
            style |= Win32Native.WS_MINIMIZEBOX;

        if (_windowOptions.Resizable)
        {
            style |= Win32Native.WS_THICKFRAME;
            if (_canMaximize)
                style |= Win32Native.WS_MAXIMIZEBOX;
        }

        IntPtr ownerHandle = _windowOptions.OwnerHandle != IntPtr.Zero && Win32Native.IsWindow(_windowOptions.OwnerHandle)
            ? _windowOptions.OwnerHandle
            : IntPtr.Zero;

        // Estimate initial DPI from the owner window (when present) or primary screen before creation.
        float estimatedDpi = _platformOptions.EnablePerMonitorDpi
            ? QueryWindowDpiScale(ownerHandle)
            : 1f;
        _dpiScale = estimatedDpi;
        int initialW = Math.Max(1, (int)Math.Round(_windowOptions.Width * _dpiScale));
        int initialH = Math.Max(1, (int)Math.Round(_windowOptions.Height * _dpiScale));

        int x = 100;
        int y = 100;
        bool hasCenterWorkArea = false;
        Win32Native.RECT centerWorkArea = default;
        bool hasExplicitPosition = _windowOptions.InitialPosition.HasValue &&
                                   !float.IsNaN(_windowOptions.InitialPosition.Value.X) &&
                                   !float.IsInfinity(_windowOptions.InitialPosition.Value.X) &&
                                   !float.IsNaN(_windowOptions.InitialPosition.Value.Y) &&
                                   !float.IsInfinity(_windowOptions.InitialPosition.Value.Y);

        if (hasExplicitPosition)
        {
            MacPoint initialPos = _windowOptions.InitialPosition!.Value;
            x = (int)Math.Round(initialPos.X * _dpiScale);
            y = (int)Math.Round(initialPos.Y * _dpiScale);
            _lastKnownPositionDip = initialPos;
        }
        else if (_windowOptions.StartCentered)
        {
            hasCenterWorkArea = TryGetInitialCenterWorkArea(ownerHandle, out centerWorkArea);
            if (hasCenterWorkArea)
            {
                x = centerWorkArea.Left + Math.Max(0, (centerWorkArea.Width - initialW) / 2);
                y = centerWorkArea.Top + Math.Max(0, (centerWorkArea.Height - initialH) / 2);
            }
            else
            {
                int screenW = Win32Native.GetSystemMetrics(Win32Native.SM_CXSCREEN);
                int screenH = Win32Native.GetSystemMetrics(Win32Native.SM_CYSCREEN);
                x = Math.Max(0, (screenW - initialW) / 2);
                y = Math.Max(0, (screenH - initialH) / 2);
            }
        }

        uint exStyle = 0u;
        if (!_showInTaskbar)
            exStyle |= Win32Native.WS_EX_TOOLWINDOW;
        else if (ownerHandle == IntPtr.Zero)
            exStyle |= Win32Native.WS_EX_APPWINDOW;

        if (_topMost)
            exStyle |= Win32Native.WS_EX_TOPMOST;

        _wndProcPin = GCHandle.Alloc(_wndProcDelegate);
        _wndProcPinAllocated = true;

        Win32Window? prevCreating = s_creatingWindow;
        s_creatingWindow = this;
        IntPtr createdHwnd;
        try
        {
            createdHwnd = Win32Native.CreateWindowExW(
                exStyle,
                SharedWindowClassName,
                _title,
                style,
                x,
                y,
                initialW,
                initialH,
                ownerHandle,
                IntPtr.Zero,
                _hInstance,
                IntPtr.Zero);
        }
        finally
        {
            s_creatingWindow = prevCreating;
        }

        if (createdHwnd == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            if (_hwnd != IntPtr.Zero)
            {
                s_liveWindows.TryRemove(_hwnd, out _);
                _hwnd = IntPtr.Zero;
            }
            _nativeHwndForTeardown = IntPtr.Zero;
            _wmDestroySeen = true;
            FinalizePinTeardown();
            throw new Win32Exception(err, $"CreateWindowExW failed (Win32 error {err}).");
        }

        _hwnd = createdHwnd;
        _nativeHwndForTeardown = createdHwnd;
        s_liveWindows[_hwnd] = this;

        Clipboard = new Win32Clipboard(_hwnd);
        NativeChildHost = new Win32NativeChildHost(_hwnd);

        // Register NativeAOT-safe manual COM IDropTarget first; gracefully fall back to WM_DROPFILES
        // when OLE initialization is unavailable (e.g., MTA host threads).
        if (!Win32OleDropTarget.TryCreateAndRegister(
                _hwnd,
                () => _dpiScale,
                HandleOleDragEnter,
                HandleOleDragOver,
                HandleOleDragLeave,
                HandleOleDrop,
                out _oleDropTarget))
        {
            try
            {
                Win32Native.DragAcceptFiles(_hwnd, true);
            }
            catch
            {
                // Ignore shell drag-and-drop registration failures in restricted sessions.
            }
        }

        _dpiScale = _platformOptions.EnablePerMonitorDpi ? QueryWindowDpiScale(_hwnd) : 1f;
        if (_platformOptions.EnablePerMonitorDpi && Math.Abs(_dpiScale - estimatedDpi) > 0.01f)
        {
            // Re-scale and re-center when created on a secondary monitor whose DPI differs from the initial estimate.
            int adjustedW = Math.Max(1, (int)Math.Round(_windowOptions.Width * _dpiScale));
            int adjustedH = Math.Max(1, (int)Math.Round(_windowOptions.Height * _dpiScale));
            int adjustedX = x;
            int adjustedY = y;
            if (hasExplicitPosition)
            {
                adjustedX = (int)Math.Round(_lastKnownPositionDip.X * _dpiScale);
                adjustedY = (int)Math.Round(_lastKnownPositionDip.Y * _dpiScale);
            }
            else if (_windowOptions.StartCentered && hasCenterWorkArea)
            {
                adjustedX = centerWorkArea.Left + Math.Max(0, (centerWorkArea.Width - adjustedW) / 2);
                adjustedY = centerWorkArea.Top + Math.Max(0, (centerWorkArea.Height - adjustedH) / 2);
            }

            Win32Native.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                adjustedX,
                adjustedY,
                adjustedW,
                adjustedH,
                Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
        }

        if (Win32Native.GetWindowRect(_hwnd, out Win32Native.RECT initialRc))
        {
            float safeScale = _dpiScale > 0f ? _dpiScale : 1f;
            _lastKnownPositionDip = new MacPoint(initialRc.Left / safeScale, initialRc.Top / safeScale);
        }

        if (_windowOpacity < 0.999f || _clickThrough)
            ApplyLayeredAndClickThroughStyles();

        _currentMonitorHandle = Win32Native.MonitorFromWindow(_hwnd, Win32Native.MONITOR_DEFAULTTONEAREST);
        _detectedDisplayHz = Win32Native.QueryMonitorRefreshRate(_hwnd);

        if (_windowOptions.BorderlessCustomChrome)
        {
            Win32Native.ApplyDwmWindowChrome(_hwnd, darkMode: false, roundedCorners: true, _windowOptions.Backdrop);
            Win32Native.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                Win32Native.SWP_FRAMECHANGED | Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE |
                Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
        }

        _backdrop = _windowOptions.Backdrop;
        if (_backdrop != MacWindowBackdropType.None)
            Win32Native.ApplyDwmBackdrop(_hwnd, _backdrop);

        if (_windowOptions.Icon != null)
            SetWindowIcon(_windowOptions.Icon);

        UpdateClientMetrics();

        EnsurePlatformPixelGeometryDetectorRegistered();
        var (presenter, diagnostics) = Win32PresenterFactory.CreatePresenter(
            _hwnd,
            Math.Max(1, _pixelWidth),
            Math.Max(1, _pixelHeight),
            _platformOptions,
            preferDirectComposition: _backdrop != MacWindowBackdropType.None);

        _presenter = presenter;
        _presenterDisposed = false;
        BackendDiagnostics = diagnostics;

        if (_presenter is IRetainedSurfaceCapability retained)
        {
            retained.ApplyPerformanceMode(_performanceMode);
            ApplyResolvedVSync(retained);
        }

        NotifyInitialDpiScale(_dpiScale);

        if (_windowOptions.StartFullscreen)
            SetFullscreen(true);
    }

    public IntPtr NativeHandle => _hwnd;

    public MacSize ClientSize => new(_pixelWidth / _dpiScale, _pixelHeight / _dpiScale);

    public float DpiScale => _dpiScale;

    public bool SupportsPerPixelTransparency =>
        !_disposed &&
        !_presenterDisposed &&
        _backdrop != MacWindowBackdropType.None &&
        _presenter is Win32AngleEglPresenter { IsDirectCompositionActive: true };

    public MacWindowState WindowState => _windowState;

    public bool IsActive => _isActive;

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            if (_hwnd != IntPtr.Zero)
                Win32Native.SetWindowTextW(_hwnd, _title);
        }
    }

    public RenderBackendType ActiveBackend => _presenter?.BackendType ?? RenderBackendType.Software;

    public string RendererDescription => _presenter?.RendererDescription ?? string.Empty;

    public BackendSelectionResult BackendDiagnostics { get; private set; }

    public IMacClipboard Clipboard { get; }

    public IMacNativeChildHost? NativeChildHost { get; }

    public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

    public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }

    public Func<bool>? HasPendingRenderCallback { get; set; }

    public Func<bool>? SupportsInlineImeCompositionProvider { get; set; }

    public bool SupportsPreservedBackBuffer =>
        !_disposed &&
        !_presenterDisposed &&
        !_isCapturingSnapshot &&
        (_presenter is IRetainedSurfaceCapability cap
            ? cap.SupportsPreservedBackBuffer
            : ActiveBackend == RenderBackendType.Software);

    public bool IsRetainedGpuLayerActive =>
        !_disposed && !_presenterDisposed && _presenter is IRetainedSurfaceCapability cap && cap.IsRetainedGpuLayerActive;

    public long GpuResourceCacheBytes =>
        !_disposed && !_presenterDisposed && _presenter is IRetainedSurfaceCapability cap ? cap.GpuResourceCacheBytes : 0L;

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
    internal bool IsDisposed => _disposed;
    internal bool NeedsRender => _needsRender;
    internal bool RenderOnDemand => _platformOptions.RenderOnDemand;
    internal MacPerformanceMode PerformanceMode => _performanceMode;
    internal MacFrameRateLimitMode FrameRateMode => _frameRateMode;
    internal int ConfiguredTargetFps => _targetFps;
    internal int DetectedDisplayHz => _detectedDisplayHz;
    internal long LastRenderTimestampTicks => _lastRenderTimestampTicks;
    internal bool CanRender => !_disposed && !_isClosed && !_presenterDisposed && _presenter != null && _isShown && _hwnd != IntPtr.Zero &&
                               _windowState != MacWindowState.Minimized && _pixelWidth > 0 && _pixelHeight > 0;

    internal bool HasPendingRender
    {
        get
        {
            if (!CanRender)
                return false;

            if (_needsRender || !_platformOptions.RenderOnDemand)
                return true;

            Func<double?>? wakeProvider = NextWakeDelayProvider;
            if (wakeProvider != null)
            {
                double? wakeDelay = wakeProvider.Invoke();
                return wakeDelay.HasValue &&
                       (double.IsNaN(wakeDelay.Value) ||
                        double.IsInfinity(wakeDelay.Value) ||
                        wakeDelay.Value <= 0.0001);
            }

            return HasPendingRenderCallback?.Invoke() ?? false;
        }
    }

    internal bool ShouldRenderFrame => HasPendingRender;

    internal double? GetNextWakeDelaySeconds()
    {
        if (!CanRender)
            return null;

        if (_needsRender || !_platformOptions.RenderOnDemand)
            return 0.0;

        Func<double?>? wakeProvider = NextWakeDelayProvider;
        if (wakeProvider != null)
        {
            double? delay = wakeProvider.Invoke();
            if (!delay.HasValue)
                return null;

            double value = delay.Value;
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
                return 0.0;

            return value;
        }

        return HasPendingRenderCallback?.Invoke() == true ? 0.0 : (double?)null;
    }

    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        _performanceMode = mode;
        if (_disposed || _isClosed || _presenterDisposed)
            return;

        if (_presenter is IRetainedSurfaceCapability cap)
        {
            cap.ApplyPerformanceMode(mode);
            ApplyResolvedVSync(cap);
        }

        Invalidate();
    }

    public void ApplyFrameRatePolicy(MacFrameRateLimitMode mode, int targetFps)
    {
        _frameRateMode = mode;
        _targetFps = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        if (_disposed || _isClosed || _presenterDisposed)
            return;

        if (_presenter is IRetainedSurfaceCapability cap)
        {
            ApplyResolvedVSync(cap);
        }
    }

    public void PurgeIdleResources()
    {
        if (_disposed || _isClosed || _presenterDisposed)
            return;

        if (_presenter is IRetainedSurfaceCapability cap)
            cap.PurgeIdleResources();
    }

    public void SetFrameDirtyRect(MacRect? dirtyDipRect)
    {
        if (_disposed || _isClosed || _presenterDisposed)
            return;

        if (_presenter is IDirtyRectPresentCapability dirtyPresent)
            dirtyPresent.SetFrameDirtyRect(dirtyDipRect);
    }

    private void ApplyResolvedVSync(IRetainedSurfaceCapability cap)
    {
        int displayHz = _detectedDisplayHz > 0 ? _detectedDisplayHz : Win32Native.QueryMonitorRefreshRate(_hwnd);
        bool shouldVSync = MacPerformancePolicy.ShouldEnableVSync(
            _performanceMode,
            _frameRateMode,
            _targetFps,
            displayHz);
        cap.SetVSyncEnabled(shouldVSync);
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
    public event Action<MacThemeMode>? SystemThemeChanged;
    public event Action? Closed;
    public event Action<MacDragEventArgs>? OsDragEntered;
    public event Action<MacDragEventArgs>? OsDragOver;
    public event Action? OsDragLeft;
    public event Action<MacDragEventArgs>? OsDropped;

    public bool SupportsOsTopLevelPopups =>
        !_disposed && !_isClosed && _hwnd != IntPtr.Zero && PlatformInfo.IsWindows;

    public IOsPopupWindow? CreateOsPopup(MacRect dipBoundsRelativeToOwner)
    {
        if (!SupportsOsTopLevelPopups)
            return null;

        var popup = new Win32OsPopupWindow(
            _hwnd,
            () => _dpiScale,
            () => _performanceMode,
            dipBoundsRelativeToOwner,
            onDisposed: p =>
            {
                lock (_activePopupsLock)
                    _activePopups.Remove(p);
            },
            enablePerMonitorDpi: _platformOptions.EnablePerMonitorDpi);

        if (popup.NativeHandle == IntPtr.Zero)
        {
            popup.Dispose();
            return null;
        }

        lock (_activePopupsLock)
            _activePopups.Add(popup);
        return popup;
    }

    public MacDragDropEffects StartOsDrag(MacDataObject data, MacDragDropEffects allowedEffects)
    {
        if (_disposed || _isClosed || !PlatformInfo.IsWindows || data == null || data.IsEmpty || allowedEffects == MacDragDropEffects.None)
            return MacDragDropEffects.None;

        return Win32OleDragDrop.StartOsDrag(data, allowedEffects);
    }

    public MacPoint Position
    {
        get
        {
            if (!_disposed && _hwnd != IntPtr.Zero && PlatformInfo.IsWindows &&
                Win32Native.GetWindowRect(_hwnd, out Win32Native.RECT rc))
            {
                float scale = _dpiScale > 0f ? _dpiScale : 1f;
                _lastKnownPositionDip = new MacPoint(rc.Left / scale, rc.Top / scale);
            }

            return _lastKnownPositionDip;
        }
        set
        {
            if (float.IsNaN(value.X) || float.IsInfinity(value.X) ||
                float.IsNaN(value.Y) || float.IsInfinity(value.Y))
            {
                return;
            }

            _lastKnownPositionDip = value;
            if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
                return;

            float scale = _dpiScale > 0f ? _dpiScale : 1f;
            int physX = (int)Math.Round(value.X * scale);
            int physY = (int)Math.Round(value.Y * scale);
            Win32Native.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                physX,
                physY,
                0,
                0,
                Win32Native.SWP_NOSIZE | Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
        }
    }

    public void Resize(double logicalWidth, double logicalHeight)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (double.IsNaN(logicalWidth) || double.IsInfinity(logicalWidth) ||
            double.IsNaN(logicalHeight) || double.IsInfinity(logicalHeight))
        {
            return;
        }

        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        int physW = Math.Max(1, (int)Math.Round(Math.Max(1.0, logicalWidth) * scale));
        int physH = Math.Max(1, (int)Math.Round(Math.Max(1.0, logicalHeight) * scale));
        Win32Native.SetWindowPos(
            _hwnd,
            IntPtr.Zero,
            0,
            0,
            physW,
            physH,
            Win32Native.SWP_NOMOVE | Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
    }

    public void Hide()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        _isShown = false;
        DismissActivePopups();
        if (_windowOptions.IsModal)
            RestoreModalOwner();
        Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
    }

    public void Activate()
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        _isShown = true;
        if (Win32Native.IsIconic(_hwnd))
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_RESTORE);
        else
            Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOW);

        Win32Native.SetForegroundWindow(_hwnd);
    }

    public void Restore()
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (_isFullscreen)
        {
            SetFullscreen(false);
            return;
        }

        _isShown = true;
        Win32Native.ShowWindow(_hwnd, Win32Native.SW_RESTORE);
        Win32Native.SetForegroundWindow(_hwnd);
    }

    public bool IsFullscreen => _isFullscreen;

    public void SetFullscreen(bool fullscreen)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (fullscreen == _isFullscreen)
            return;

        DismissActivePopups();

        if (fullscreen)
        {
            if (Win32Native.IsIconic(_hwnd))
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_RESTORE);

            _wasMaximizedBeforeFullscreen = Win32Native.IsZoomed(_hwnd);
            _preFullscreenStyle = unchecked((uint)Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_STYLE).ToInt64());

            if (!_wasMaximizedBeforeFullscreen && Win32Native.GetWindowRect(_hwnd, out Win32Native.RECT curRc) &&
                curRc.Width > 0 && curRc.Height > 0)
            {
                _preFullscreenWindowRect = curRc;
                _hasPreFullscreenWindowRect = true;
            }
            else if (_preMaximizeScreenRect.Width > 0f && _preMaximizeScreenRect.Height > 0f)
            {
                _preFullscreenWindowRect = new Win32Native.RECT
                {
                    Left = (int)Math.Round(_preMaximizeScreenRect.Left),
                    Top = (int)Math.Round(_preMaximizeScreenRect.Top),
                    Right = (int)Math.Round(_preMaximizeScreenRect.Right),
                    Bottom = (int)Math.Round(_preMaximizeScreenRect.Bottom)
                };
                _hasPreFullscreenWindowRect = true;
            }

            Win32Native.RECT monitorRect = QueryFullMonitorRect(_hwnd);
            _isFullscreen = true;
            _windowState = MacWindowState.Fullscreen;

            uint fullscreenStyle = _preFullscreenStyle &
                ~(Win32Native.WS_CAPTION | Win32Native.WS_THICKFRAME | Win32Native.WS_MAXIMIZE);
            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_STYLE, StyleUIntToIntPtr(fullscreenStyle));

            try
            {
                int noRound = Win32Native.DWMWCP_DONOTROUND;
                Win32Native.DwmSetWindowAttribute(_hwnd, Win32Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref noRound, sizeof(int));
            }
            catch
            {
                // Ignore on pre-Windows 11 builds.
            }

            uint swpFlags = Win32Native.SWP_FRAMECHANGED |
                            (_isShown ? Win32Native.SWP_SHOWWINDOW : Win32Native.SWP_NOACTIVATE);
            Win32Native.SetWindowPos(
                _hwnd,
                _topMost ? Win32Native.HWND_TOPMOST : Win32Native.HWND_TOP,
                monitorRect.Left,
                monitorRect.Top,
                Math.Max(1, monitorRect.Width),
                Math.Max(1, monitorRect.Height),
                swpFlags);

            UpdateClientMetrics();
            if (!_presenterDisposed)
                _presenter?.Resize(_pixelWidth, _pixelHeight);
            Resized?.Invoke(ClientSize);
            Invalidate();
        }
        else
        {
            _isFullscreen = false;

            uint restoredStyle = _preFullscreenStyle != 0
                ? (_preFullscreenStyle & ~Win32Native.WS_MAXIMIZE)
                : (Win32Native.WS_OVERLAPPED | Win32Native.WS_CAPTION | Win32Native.WS_SYSMENU |
                   Win32Native.WS_CLIPCHILDREN | Win32Native.WS_CLIPSIBLINGS);

            if (_canMinimize)
                restoredStyle |= Win32Native.WS_MINIMIZEBOX;
            else
                restoredStyle &= ~Win32Native.WS_MINIMIZEBOX;

            if (_windowOptions.Resizable)
            {
                restoredStyle |= Win32Native.WS_THICKFRAME;
                if (_canMaximize)
                    restoredStyle |= Win32Native.WS_MAXIMIZEBOX;
                else
                    restoredStyle &= ~Win32Native.WS_MAXIMIZEBOX;
            }
            else
            {
                restoredStyle &= ~(Win32Native.WS_THICKFRAME | Win32Native.WS_MAXIMIZEBOX);
            }

            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_STYLE, StyleUIntToIntPtr(restoredStyle));

            if (_windowOptions.BorderlessCustomChrome)
                Win32Native.ApplyDwmWindowChrome(_hwnd, _isDarkTitleBarHint, roundedCorners: true, _backdrop);

            if (_hasPreFullscreenWindowRect && _preFullscreenWindowRect.Width > 0 && _preFullscreenWindowRect.Height > 0)
            {
                Win32Native.SetWindowPos(
                    _hwnd,
                    _topMost ? Win32Native.HWND_TOPMOST : Win32Native.HWND_NOTOPMOST,
                    _preFullscreenWindowRect.Left,
                    _preFullscreenWindowRect.Top,
                    _preFullscreenWindowRect.Width,
                    _preFullscreenWindowRect.Height,
                    Win32Native.SWP_FRAMECHANGED | Win32Native.SWP_NOACTIVATE);
            }
            else
            {
                Win32Native.SetWindowPos(
                    _hwnd,
                    _topMost ? Win32Native.HWND_TOPMOST : Win32Native.HWND_NOTOPMOST,
                    0,
                    0,
                    0,
                    0,
                    Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_FRAMECHANGED | Win32Native.SWP_NOACTIVATE);
            }

            if (_wasMaximizedBeforeFullscreen && _canMaximize && _windowOptions.Resizable)
            {
                _windowState = MacWindowState.Maximized;
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWMAXIMIZED);
            }
            else
            {
                _windowState = MacWindowState.Normal;
                if (_isShown)
                    Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNORMAL);
            }

            _wasMaximizedBeforeFullscreen = false;
            UpdateClientMetrics();
            if (!_presenterDisposed)
                _presenter?.Resize(_pixelWidth, _pixelHeight);
            Resized?.Invoke(ClientSize);
            Invalidate();
        }
    }

    public bool TopMost
    {
        get => _topMost;
        set
        {
            _topMost = value;
            if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
                return;

            Win32Native.SetWindowPos(
                _hwnd,
                value ? Win32Native.HWND_TOPMOST : Win32Native.HWND_NOTOPMOST,
                0,
                0,
                0,
                0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE);

            SyncActivePopupsTopMost();
        }
    }

    public bool ShowInTaskbar
    {
        get => _showInTaskbar;
        set
        {
            if (_showInTaskbar == value)
                return;

            _showInTaskbar = value;
            if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
                return;

            bool wasVisible = Win32Native.IsWindowVisible(_hwnd);
            uint ex = unchecked((uint)Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE).ToInt64());
            if (value)
                ex = (ex | Win32Native.WS_EX_APPWINDOW) & ~Win32Native.WS_EX_TOOLWINDOW;
            else
                ex = (ex & ~Win32Native.WS_EX_APPWINDOW) | Win32Native.WS_EX_TOOLWINDOW;

            if (wasVisible)
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);

            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, StyleUIntToIntPtr(ex));
            Win32Native.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOZORDER |
                Win32Native.SWP_NOACTIVATE | Win32Native.SWP_FRAMECHANGED);

            if (wasVisible)
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
        }
    }

    public float WindowOpacity
    {
        get => _windowOpacity;
        set
        {
            _windowOpacity = SanitizeOpacity(value);
            ApplyLayeredAndClickThroughStyles();
        }
    }

    public bool ClickThrough
    {
        get => _clickThrough;
        set
        {
            if (_clickThrough == value)
                return;

            _clickThrough = value;
            ApplyLayeredAndClickThroughStyles();
        }
    }

    public bool CanMinimize
    {
        get => _canMinimize;
        set
        {
            if (_canMinimize == value)
                return;

            _canMinimize = value;
            if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
                return;

            uint style = unchecked((uint)Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_STYLE).ToInt64());
            if (value)
                style |= Win32Native.WS_MINIMIZEBOX;
            else
                style &= ~Win32Native.WS_MINIMIZEBOX;

            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_STYLE, StyleUIntToIntPtr(style));
            Win32Native.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOZORDER |
                Win32Native.SWP_NOACTIVATE | Win32Native.SWP_FRAMECHANGED);
        }
    }

    public bool CanMaximize
    {
        get => _canMaximize;
        set
        {
            if (_canMaximize == value)
                return;

            _canMaximize = value;
            if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
                return;

            uint style = unchecked((uint)Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_STYLE).ToInt64());
            if (value && _windowOptions.Resizable)
                style |= Win32Native.WS_MAXIMIZEBOX;
            else
                style &= ~Win32Native.WS_MAXIMIZEBOX;

            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_STYLE, StyleUIntToIntPtr(style));
            Win32Native.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOZORDER |
                Win32Native.SWP_NOACTIVATE | Win32Native.SWP_FRAMECHANGED);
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
            EnforceMaxSizeConstraintsIfNeeded();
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
            EnforceMaxSizeConstraintsIfNeeded();
        }
    }

    private void EnforceMaxSizeConstraintsIfNeeded()
    {
        if (_disposed || _isClosed || _isFullscreen || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (_maxWidth <= 0 && _maxHeight <= 0)
            return;

        if (Win32Native.IsIconic(_hwnd) || Win32Native.IsZoomed(_hwnd))
            return;

        if (!Win32Native.GetWindowRect(_hwnd, out Win32Native.RECT rect))
            return;

        float scale = NormalizeDpiScale(_dpiScale);
        int minTrackW = ScaleMinTrackDimension(_windowOptions.MinWidth, scale);
        int minTrackH = ScaleMinTrackDimension(_windowOptions.MinHeight, scale);
        int targetW = rect.Width;
        int targetH = rect.Height;

        if (_maxWidth > 0)
        {
            int maxTrackW = Math.Max(minTrackW, ScaleMinTrackDimension(_maxWidth, scale));
            if (targetW > maxTrackW)
                targetW = maxTrackW;
        }

        if (_maxHeight > 0)
        {
            int maxTrackH = Math.Max(minTrackH, ScaleMinTrackDimension(_maxHeight, scale));
            if (targetH > maxTrackH)
                targetH = maxTrackH;
        }

        if (targetW != rect.Width || targetH != rect.Height)
        {
            Win32Native.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                0,
                0,
                Math.Max(1, targetW),
                Math.Max(1, targetH),
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
        }
    }

    public MacThemeMode QueryCurrentSystemThemeMode() =>
        _systemThemeProvider.DetectSystemThemeMode();

    /// <summary>
    /// Refreshes native Windows IME composition UI visibility immediately when keyboard focus switches
    /// between inline-composition controls and non-inline controls inside the same HWND (fixes stale
    /// <c>WM_IME_SETCONTEXT</c> state without flickering window focus).
    /// </summary>
    public void RefreshImeCompositionMode()
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        bool isInline = SupportsInlineImeCompositionProvider?.Invoke() == true;
        if (_lastAppliedInlineImeMode.HasValue && _lastAppliedInlineImeMode.Value == isInline)
            return;

        _lastAppliedInlineImeMode = isInline;

        try
        {
            IntPtr hImc = Win32Native.ImmGetContext(_hwnd);
            if (hImc != IntPtr.Zero)
            {
                try
                {
                    Win32Native.ImmNotifyIME(
                        hImc,
                        Win32Native.NI_COMPOSITIONSTR,
                        Win32Native.CPS_CANCEL,
                        0);
                }
                finally
                {
                    Win32Native.ImmReleaseContext(_hwnd, hImc);
                }
            }

            if (_imeCompositionActive)
            {
                _imeCompositionActive = false;
                ImeComposition?.Invoke(new MacImeCompositionEventArgs(string.Empty, 0, isActive: false, isCommitted: false));
            }

            long desiredFlags = isInline
                ? (Win32Native.ISC_SHOWUIALL & ~Win32Native.ISC_SHOWUICOMPOSITIONWINDOW)
                : Win32Native.ISC_SHOWUIALL;
            IntPtr desiredLParam = IntPtr.Size == 4
                ? new IntPtr(unchecked((int)desiredFlags))
                : new IntPtr(desiredFlags);

            Win32Native.DefWindowProcW(
                _hwnd,
                Win32Native.WM_IME_SETCONTEXT,
                new IntPtr(1),
                desiredLParam);
        }
        catch
        {
            // Ignore when IME / imm32 is disabled or unavailable.
        }
    }

    public void Show()
    {
        if (_disposed || _hwnd == IntPtr.Zero)
            return;

        _isShown = true;

        if (_windowOptions.IsModal &&
            _windowOptions.OwnerHandle != IntPtr.Zero &&
            !_ownerDisabledByModal &&
            Win32Native.IsWindow(_windowOptions.OwnerHandle))
        {
            Win32Native.EnableWindow(_windowOptions.OwnerHandle, false);
            _ownerDisabledByModal = true;
        }

        // Pre-render the first frame into the swap chain before revealing the HWND so DWM
        // never flashes an uninitialized blank white frame on window startup.
        if (RenderFrame != null)
            RenderNow();

        Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOW);
        Win32Native.UpdateWindow(_hwnd);
    }

    public void Close()
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero)
            return;

        Win32Native.PostMessageW(_hwnd, Win32Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public void Minimize()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !_canMinimize || _isPlayingTransition)
            return;

        DismissActivePopups();

        if (TryPlayAnimatedMinimize())
            return;

        Win32Native.ShowWindow(_hwnd, Win32Native.SW_MINIMIZE);
    }

    public void PlayMinimizeEffectPreview()
    {
        if (_disposed ||
            _isClosed ||
            !_isShown ||
            _hwnd == IntPtr.Zero ||
            _isPlayingTransition ||
            _windowState == MacWindowState.Minimized ||
            Win32Native.IsIconic(_hwnd))
        {
            return;
        }

        if (!Win32Native.TryGetVisibleWindowScreenRect(_hwnd, _windowOptions.BorderlessCustomChrome, out MacRect windowScreenRect) ||
            windowScreenRect.Width <= 0f ||
            windowScreenRect.Height <= 0f)
        {
            return;
        }

        using SKImage? snapshot = CaptureWindowSnapshot();
        if (snapshot == null)
            return;

        Win32Native.QueryTaskbarEdgeAndTarget(
            _hwnd,
            windowScreenRect,
            _preMinimizeTaskbarRect,
            _preMinimizeDockEdge,
            out MacDockEdge edge,
            out MacRect dockTargetRect);
        _preMinimizeTaskbarRect = dockTargetRect;
        _preMinimizeDockEdge = edge;

        MacWindowMinimizeEffect previewEffect = _minimizeEffect == MacWindowMinimizeEffect.None
            ? MacWindowMinimizeEffect.Genie
            : _minimizeEffect;

        _isPlayingTransition = true;
        bool cloakedForPreview = false;
        bool hiddenForPreview = false;

        try
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, true);
            Win32GenieAnimator.PlayPreview(
                snapshot,
                windowScreenRect,
                dockTargetRect,
                edge,
                previewEffect,
                _minimizeEffectDurationMs,
                onFirstFrameShown: () =>
                {
                    if (!_disposed && _hwnd != IntPtr.Zero)
                    {
                        if (Win32Native.TrySetWindowCloaked(_hwnd, true))
                        {
                            cloakedForPreview = true;
                        }
                        else
                        {
                            Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
                            hiddenForPreview = true;
                        }
                    }
                },
                onCompleted: () =>
                {
                    if (!_disposed && _hwnd != IntPtr.Zero && (cloakedForPreview || hiddenForPreview))
                    {
                        if (cloakedForPreview)
                        {
                            RenderNow();
                            Win32Native.TrySetWindowCloaked(_hwnd, false);
                            cloakedForPreview = false;
                        }

                        if (hiddenForPreview)
                        {
                            Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOW);
                            Win32Native.SetForegroundWindow(_hwnd);
                            hiddenForPreview = false;
                            RenderNow();
                        }
                    }
                },
                pauseMs: 120,
                meshCols: _meshColumns,
                meshRows: _meshRows,
                sourceHwnd: _hwnd);
        }
        finally
        {
            if (cloakedForPreview && _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd))
            {
                Win32Native.TrySetWindowCloaked(_hwnd, false);
            }

            if (hiddenForPreview && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOW);
                Win32Native.SetForegroundWindow(_hwnd);
            }

            if (_hwnd != IntPtr.Zero)
                Win32Native.SetDwmTransitionsDisabled(_hwnd, false);
            _isPlayingTransition = false;
            Invalidate();
        }
    }

    public void PlayMaximizeEffectPreview()
    {
        if (_disposed ||
            _isClosed ||
            !_isShown ||
            _hwnd == IntPtr.Zero ||
            _isPlayingTransition ||
            _windowState == MacWindowState.Minimized ||
            Win32Native.IsIconic(_hwnd))
        {
            return;
        }

        if (!Win32Native.TryGetVisibleWindowScreenRect(_hwnd, _windowOptions.BorderlessCustomChrome, out MacRect currentScreenRect) ||
            currentScreenRect.Width <= 0f ||
            currentScreenRect.Height <= 0f)
        {
            return;
        }

        bool currentlyMaximized = Win32Native.IsZoomed(_hwnd);

        MacRect oppositeScreenRect;
        if (currentlyMaximized)
        {
            oppositeScreenRect = _preMaximizeScreenRect.Width > 0f && _preMaximizeScreenRect.Height > 0f
                ? _preMaximizeScreenRect
                : ComputeFallbackNormalScreenRect(currentScreenRect);
        }
        else if (!TryGetMonitorWorkAreaRect(_hwnd, out oppositeScreenRect))
        {
            int screenW = Win32Native.GetSystemMetrics(Win32Native.SM_CXSCREEN);
            int screenH = Win32Native.GetSystemMetrics(Win32Native.SM_CYSCREEN);
            if (screenW <= 0 || screenH <= 0)
                return;
            oppositeScreenRect = new MacRect(0f, 0f, screenW, screenH);
        }

        using SKImage? currentSnapshot = CaptureWindowSnapshot();
        if (currentSnapshot == null)
            return;

        using SKImage? oppositeSnapshot = CaptureWindowSnapshotAtSize(
            (int)Math.Round(oppositeScreenRect.Width),
            (int)Math.Round(oppositeScreenRect.Height),
            roundedCorners: currentlyMaximized);

        MacWindowMaximizeEffect previewEffect = _maximizeEffect == MacWindowMaximizeEffect.None
            ? MacWindowMaximizeEffect.SmoothMorph
            : _maximizeEffect;

        float cornerRadiusPx = 10f * _dpiScale;

        _isPlayingTransition = true;
        bool cloakedForPreview = false;
        bool hiddenForPreview = false;

        try
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, true);

            Action onFirstFrameShown = () =>
            {
                if (!_disposed && _hwnd != IntPtr.Zero)
                {
                    if (Win32Native.TrySetWindowCloaked(_hwnd, true))
                    {
                        cloakedForPreview = true;
                    }
                    else
                    {
                        Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
                        hiddenForPreview = true;
                    }
                }
            };

            Action onCompleted = () =>
            {
                if (!_disposed && _hwnd != IntPtr.Zero && (cloakedForPreview || hiddenForPreview))
                {
                    if (cloakedForPreview)
                    {
                        RenderNow();
                        Win32Native.TrySetWindowCloaked(_hwnd, false);
                        cloakedForPreview = false;
                    }

                    if (hiddenForPreview)
                    {
                        Win32Native.ShowWindow(
                            _hwnd,
                            currentlyMaximized ? Win32Native.SW_SHOWMAXIMIZED : Win32Native.SW_SHOW);
                        Win32Native.SetForegroundWindow(_hwnd);
                        hiddenForPreview = false;
                        RenderNow();
                    }
                }
            };

            if (!currentlyMaximized)
            {
                Win32GenieAnimator.PlayMaximizePreview(
                    normalSnapshot: currentSnapshot,
                    maximizedSnapshot: oppositeSnapshot,
                    normalScreenRect: currentScreenRect,
                    workAreaScreenRect: oppositeScreenRect,
                    effect: previewEffect,
                    durationMs: _maximizeEffectDurationMs,
                    normalCornerRadius: cornerRadiusPx,
                    onFirstFrameShown: onFirstFrameShown,
                    onCompleted: onCompleted,
                    pauseMs: 180,
                    sourceHwnd: _hwnd);
            }
            else
            {
                Win32GenieAnimator.PlayMaximizeRoundTripPreview(
                    fromSnapshot: currentSnapshot,
                    toSnapshot: oppositeSnapshot,
                    fromScreenRect: currentScreenRect,
                    toScreenRect: oppositeScreenRect,
                    effect: previewEffect,
                    durationMs: _maximizeEffectDurationMs,
                    firstPhaseIsMaximizing: false,
                    normalCornerRadius: cornerRadiusPx,
                    onFirstFrameShown: onFirstFrameShown,
                    onCompleted: onCompleted,
                    pauseMs: 180,
                    sourceHwnd: _hwnd);
            }
        }
        finally
        {
            if (cloakedForPreview && _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd))
            {
                Win32Native.TrySetWindowCloaked(_hwnd, false);
            }

            if (hiddenForPreview && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(
                    _hwnd,
                    currentlyMaximized ? Win32Native.SW_SHOWMAXIMIZED : Win32Native.SW_SHOW);
                Win32Native.SetForegroundWindow(_hwnd);
                RenderNow();
            }

            if (_hwnd != IntPtr.Zero)
                Win32Native.SetDwmTransitionsDisabled(_hwnd, false);
            _isPlayingTransition = false;
            Invalidate();
        }
    }

    public void ToggleMaximize()
    {
        if (_disposed || _hwnd == IntPtr.Zero || _isPlayingTransition)
            return;

        if (_isFullscreen)
        {
            SetFullscreen(false);
            return;
        }

        if (!_windowOptions.Resizable || !_canMaximize)
            return;

        DismissActivePopups();

        bool isMax = Win32Native.IsZoomed(_hwnd);
        if (_maximizeEffect == MacWindowMaximizeEffect.None ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled ||
            !_isShown ||
            _windowState == MacWindowState.Minimized)
        {
            Win32Native.ShowWindow(_hwnd, isMax ? Win32Native.SW_RESTORE : Win32Native.SW_SHOWMAXIMIZED);
            return;
        }

        if (TryPlayAnimatedMaximizeToggle(targetMaximized: !isMax))
            return;

        Win32Native.ShowWindow(_hwnd, isMax ? Win32Native.SW_RESTORE : Win32Native.SW_SHOWMAXIMIZED);
    }

    public void BeginWindowDrag()
    {
        if (_disposed || _hwnd == IntPtr.Zero)
            return;

        Win32Native.ReleaseCapture();
        Win32Native.SendMessageW(_hwnd, Win32Native.WM_NCLBUTTONDOWN, new IntPtr(Win32Native.HTCAPTION), IntPtr.Zero);
    }

    public void SetCursor(MacCursorType cursor)
    {
        if (_disposed)
            return;

        int cursorId = Win32Native.MapCursorId(cursor);
        _currentCursorHandle = Win32Native.LoadCursorW(IntPtr.Zero, new IntPtr(cursorId));
        if (_currentCursorHandle != IntPtr.Zero)
            Win32Native.SetCursor(_currentCursorHandle);
    }

    public void Invalidate()
    {
        if (_isRendering)
            return;

        _needsRender = true;
        if (!_disposed && _hwnd != IntPtr.Zero)
            Win32Native.InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    public void SetImeCaretRect(MacRect dipRect)
    {
        _imeCaretRectDip = dipRect;
        _hasImeCaretRect = true;
        ApplyWin32ImePosition();
    }

    /// <summary>
    /// Updates Windows 11 DWM immersive dark mode frame hint to match active theme.
    /// </summary>
    public void SetDarkTitleBarHint(bool isDark)
    {
        _isDarkTitleBarHint = isDark;
        if (!_disposed && _hwnd != IntPtr.Zero)
            Win32Native.ApplyDwmWindowChrome(_hwnd, _isDarkTitleBarHint, _windowOptions.BorderlessCustomChrome && !_isFullscreen, _backdrop);
    }

    /// <summary>
    /// Applies a native Win32 taskbar and title-bar icon decoded from <paramref name="icon"/>
    /// (both 32x32 <c>ICON_BIG</c> and 16x16 <c>ICON_SMALL</c>) and releases any previously allocated <c>HICON</c> handles.
    /// </summary>
    public void SetWindowIcon(MacImageSource? icon)
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (icon == null)
        {
            Win32Native.SendMessageW(_hwnd, Win32Native.WM_SETICON, new IntPtr(Win32Native.ICON_BIG), IntPtr.Zero);
            Win32Native.SendMessageW(_hwnd, Win32Native.WM_SETICON, new IntPtr(Win32Native.ICON_SMALL), IntPtr.Zero);
            DestroyOwnedWindowIcons();
            return;
        }

        IntPtr newBig = IntPtr.Zero;
        IntPtr newSmall = IntPtr.Zero;

        try
        {
            using SKBitmap? decoded = DecodeIconBitmap(icon);
            if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0)
                return;

            newBig = CreateHIconFromBitmap(decoded, 32, 32);
            newSmall = CreateHIconFromBitmap(decoded, 16, 16);

            if (newBig == IntPtr.Zero && newSmall == IntPtr.Zero)
                return;

            IntPtr oldBig = _bigIconHandle;
            IntPtr oldSmall = _smallIconHandle;

            _bigIconHandle = newBig;
            _smallIconHandle = newSmall;

            Win32Native.SendMessageW(
                _hwnd,
                Win32Native.WM_SETICON,
                new IntPtr(Win32Native.ICON_BIG),
                newBig != IntPtr.Zero ? newBig : newSmall);

            Win32Native.SendMessageW(
                _hwnd,
                Win32Native.WM_SETICON,
                new IntPtr(Win32Native.ICON_SMALL),
                newSmall != IntPtr.Zero ? newSmall : newBig);

            if (oldBig != IntPtr.Zero)
                Win32Native.DestroyIcon(oldBig);
            if (oldSmall != IntPtr.Zero)
                Win32Native.DestroyIcon(oldSmall);
        }
        catch
        {
            if (newBig != IntPtr.Zero && newBig != _bigIconHandle)
                Win32Native.DestroyIcon(newBig);
            if (newSmall != IntPtr.Zero && newSmall != _smallIconHandle)
                Win32Native.DestroyIcon(newSmall);
        }
    }

    /// <summary>
    /// Applies a Windows 11 DWM translucent system backdrop material (Mica, MicaAlt/Tabbed, Acrylic, or None)
    /// and updates DWM client frame margins and ANGLE DirectComposition surface mode accordingly.
    /// </summary>
    public void SetBackdrop(MacWindowBackdropType backdrop)
    {
        MacWindowBackdropType previous = _backdrop;
        _backdrop = backdrop;
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        Win32Native.ApplyDwmBackdrop(_hwnd, backdrop);

        bool needsTransparency = backdrop != MacWindowBackdropType.None;
        bool hadTransparency = previous != MacWindowBackdropType.None;
        if (!_presenterDisposed && _presenter is Win32AngleEglPresenter anglePresenter)
        {
            if (anglePresenter.IsDirectCompositionActive != needsTransparency &&
                (hadTransparency != needsTransparency || !needsTransparency))
            {
                RecreatePresenter(preferDirectComposition: needsTransparency);
            }
            else
            {
                anglePresenter.SetRequiresPerPixelAlpha(needsTransparency);
            }
        }

        if (previous != backdrop && !_presenterDisposed && _presenter is Win32SoftwarePresenter swPresenter)
            swPresenter.MarkFullPresentRequired();

        Invalidate();
    }

    /// <summary>
    /// Flashes the window caption and/or taskbar button via <see cref="Win32Native.FlashWindowEx"/>
    /// to request user attention.
    /// </summary>
    public void FlashWindow(MacWindowFlashMode mode = MacWindowFlashMode.UntilForeground, int count = 3)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        uint flags = mode switch
        {
            MacWindowFlashMode.Stop => Win32Native.FLASHW_STOP,
            MacWindowFlashMode.Caption => Win32Native.FLASHW_CAPTION,
            MacWindowFlashMode.Tray => Win32Native.FLASHW_TRAY,
            MacWindowFlashMode.All => Win32Native.FLASHW_ALL,
            MacWindowFlashMode.UntilForeground => Win32Native.FLASHW_ALL | Win32Native.FLASHW_TIMERNOFG,
            _ => Win32Native.FLASHW_ALL | Win32Native.FLASHW_TIMERNOFG
        };

        uint flashCount = mode == MacWindowFlashMode.Stop
            ? 0u
            : (uint)Math.Max(0, count);

        try
        {
            var info = new Win32Native.FLASHWINFO
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.FLASHWINFO>(),
                hwnd = _hwnd,
                dwFlags = flags,
                uCount = flashCount,
                dwTimeout = 0u
            };
            Win32Native.FlashWindowEx(ref info);
        }
        catch
        {
            // Ignore on headless or restricted sessions.
        }
    }

    /// <summary>
    /// Sets or clears a small badge overlay icon on the Windows taskbar button via
    /// <c>ITaskbarList3::SetOverlayIcon</c> (vtable slot 18). Marshals automatically onto the UI STA thread
    /// and caches the badge so it is restored automatically if <c>explorer.exe</c> restarts.
    /// </summary>
    public void SetTaskbarOverlayIcon(MacImageSource? badgeIcon, string? description = null)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (Environment.CurrentManagedThreadId != _uiThreadId)
        {
            bool shouldPost;
            lock (_taskbarProgressSync)
            {
                _pendingTaskbarOverlayIcon = badgeIcon;
                _pendingTaskbarOverlayDescription = description;
                _hasPendingTaskbarOverlay = true;
                shouldPost = !_taskbarWakePosted;
                _taskbarWakePosted = true;
            }

            if (shouldPost)
                PostTaskbarUpdatesToUiThread();
            return;
        }

        lock (_taskbarProgressSync)
        {
            _hasPendingTaskbarOverlay = false;
        }

        ApplyTaskbarOverlayIconOnUiThread(badgeIcon, description);
    }

    /// <summary>
    /// Updates the Windows shell taskbar button progress state and normalized value (<c>0.0..1.0</c>)
    /// using the <c>ITaskbarList3</c> COM vtable interface. Marshals automatically onto the window's
    /// UI STA thread when invoked off-thread. Safely ignored in headless or non-Explorer sessions.
    /// </summary>
    public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (Environment.CurrentManagedThreadId != _uiThreadId)
        {
            bool shouldPost;
            lock (_taskbarProgressSync)
            {
                _pendingTaskbarState = state;
                _pendingTaskbarProgress = progress;
                _hasPendingTaskbarProgress = true;
                shouldPost = !_taskbarWakePosted;
                _taskbarWakePosted = true;
            }

            if (shouldPost)
                PostTaskbarUpdatesToUiThread();
            return;
        }

        lock (_taskbarProgressSync)
        {
            _hasPendingTaskbarProgress = false;
        }

        ApplyTaskbarProgressOnUiThread(state, progress);
    }

    private void PostTaskbarUpdatesToUiThread()
    {
        IPlatformHost? host = MacDispatcher.CurrentHost;
        if (host != null)
        {
            host.PostToUiThread(ApplyPendingTaskbarUpdatesOnUiThread);
        }
        else
        {
            IntPtr hwnd = _hwnd;
            if (hwnd != IntPtr.Zero)
                Win32Native.PostMessageW(hwnd, Win32Native.WM_MACUI_WAKE, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private void ApplyPendingTaskbarUpdatesOnUiThread()
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || Environment.CurrentManagedThreadId != _uiThreadId)
            return;

        bool applyProgress;
        MacTaskbarProgressState state;
        double progress;
        bool applyOverlay;
        MacImageSource? overlayIcon;
        string? overlayDescription;

        lock (_taskbarProgressSync)
        {
            _taskbarWakePosted = false;
            applyProgress = _hasPendingTaskbarProgress;
            _hasPendingTaskbarProgress = false;
            state = _pendingTaskbarState;
            progress = _pendingTaskbarProgress;

            applyOverlay = _hasPendingTaskbarOverlay;
            _hasPendingTaskbarOverlay = false;
            overlayIcon = _pendingTaskbarOverlayIcon;
            overlayDescription = _pendingTaskbarOverlayDescription;
            _pendingTaskbarOverlayIcon = null;
            _pendingTaskbarOverlayDescription = null;
        }

        if (applyProgress)
            ApplyTaskbarProgressOnUiThread(state, progress);
        if (applyOverlay)
            ApplyTaskbarOverlayIconOnUiThread(overlayIcon, overlayDescription);
    }

    private void ApplyTaskbarProgressOnUiThread(MacTaskbarProgressState state, double progress)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        _hasLastProgress = true;
        _lastProgressState = state;
        _lastProgressValue = progress;

        try
        {
            IntPtr taskbarPtr = EnsureTaskbarList3();
            if (taskbarPtr == IntPtr.Zero)
                return;

            uint tbpFlags = Win32Native.MapTaskbarProgressState(state);

            if (state == MacTaskbarProgressState.Normal ||
                state == MacTaskbarProgressState.Error ||
                state == MacTaskbarProgressState.Paused)
            {
                double safeProgress = double.IsNaN(progress) || double.IsInfinity(progress)
                    ? 0.0
                    : MathHelper.Clamp(progress, 0.0, 1.0);
                ulong completed = (ulong)Math.Round(safeProgress * 10000.0);

                InvokeTaskbarSetProgressValue(taskbarPtr, _hwnd, completed, 10000UL);
            }

            InvokeTaskbarSetProgressState(taskbarPtr, _hwnd, tbpFlags);
        }
        catch
        {
            // Ignore COM / Explorer shell errors in headless or minimal Windows sessions.
        }
    }

    private void ApplyTaskbarOverlayIconOnUiThread(MacImageSource? badgeIcon, string? description)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        _lastOverlayIcon = badgeIcon;
        _lastOverlayDescription = description;

        if (badgeIcon == null)
        {
            try
            {
                IntPtr taskbarPtr = EnsureTaskbarList3();
                if (taskbarPtr != IntPtr.Zero)
                    InvokeTaskbarSetOverlayIcon(taskbarPtr, _hwnd, IntPtr.Zero, null);
            }
            catch
            {
                // Ignore COM / Explorer shell errors in headless or minimal Windows sessions.
            }

            DestroyOwnedOverlayIcon();
            return;
        }

        IntPtr newOverlay = IntPtr.Zero;
        try
        {
            IntPtr taskbarPtr = EnsureTaskbarList3();
            if (taskbarPtr == IntPtr.Zero)
                return;

            using SKBitmap? decoded = DecodeIconBitmap(badgeIcon);
            if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0)
                return;

            uint dpi = (uint)MathHelper.Clamp((int)Math.Round(96f * NormalizeDpiScale(_dpiScale)), 72, 960);
            int iconW = MathHelper.Clamp(Win32Native.TryGetSystemMetricsForDpi(Win32Native.SM_CXSMICON, dpi, 16), 16, 64);
            int iconH = MathHelper.Clamp(Win32Native.TryGetSystemMetricsForDpi(Win32Native.SM_CYSMICON, dpi, 16), 16, 64);

            newOverlay = CreateHIconFromBitmap(decoded, iconW, iconH);
            if (newOverlay == IntPtr.Zero)
                return;

            InvokeTaskbarSetOverlayIcon(taskbarPtr, _hwnd, newOverlay, description);

            IntPtr oldOverlay = _overlayIconHandle;
            _overlayIconHandle = newOverlay;
            if (oldOverlay != IntPtr.Zero)
                Win32Native.DestroyIcon(oldOverlay);
        }
        catch
        {
            if (newOverlay != IntPtr.Zero && newOverlay != _overlayIconHandle)
                Win32Native.DestroyIcon(newOverlay);
        }
    }

    private void HandleTaskbarButtonCreated()
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        // Release any stale ITaskbarList3 pointer (e.g. after explorer.exe restarted) and recreate fresh COM state.
        ReleaseTaskbarList3PointerOnly();
        _taskbarList3InitAttempted = false;

        ApplyPendingTaskbarUpdatesOnUiThread();

        if (_hasLastProgress && _lastProgressState != MacTaskbarProgressState.None)
            ApplyTaskbarProgressOnUiThread(_lastProgressState, _lastProgressValue);

        if (_lastOverlayIcon != null)
            ApplyTaskbarOverlayIconOnUiThread(_lastOverlayIcon, _lastOverlayDescription);
    }

    /// <summary>
    /// Converts a Win32 <c>WM_MOUSEWHEEL</c> / <c>WM_MOUSEHWHEEL</c> delta and system scroll lines/chars setting
    /// into normalized scroll steps while detecting Windows Precision Touchpad fractional deltas.
    /// </summary>
    public static (float ScaledDelta, bool IsPrecisionTouchpad) ComputeWin32WheelScroll(
        int rawWheelDelta,
        int systemScrollLines,
        bool isHorizontal)
    {
        if (rawWheelDelta == 0)
            return (0f, false);

        bool isPrecisionTouchpad = (rawWheelDelta % Win32Native.WHEEL_DELTA) != 0;
        float scaled = rawWheelDelta / (float)Win32Native.WHEEL_DELTA;

        if (!isPrecisionTouchpad)
        {
            int effectiveLines = systemScrollLines == unchecked((int)WheelPageScroll)
                ? PageScrollEquivalentLines
                : (systemScrollLines <= 0
                    ? DefaultWheelScrollLines
                    : Math.Min(systemScrollLines, 100));
            scaled *= effectiveLines / (float)DefaultWheelScrollLines;
        }

        // Win32 WM_MOUSEHWHEEL reports positive deltas when tilting right; MacUI.Sharp uses negative DeltaX
        // to scroll right (matching X11 Button 7, Wayland, and MacDataGrid).
        if (isHorizontal)
            scaled = -scaled;

        return (scaled, isPrecisionTouchpad);
    }

    /// <summary>
    /// Maps Win32 <c>GCS_COMPATTR</c> attribute bytes and <c>GCS_COMPCLAUSE</c> boundary offsets
    /// into contiguous <see cref="MacImeClauseSpan"/> segments for inline CJK IME pre-edit rendering.
    /// </summary>
    public static IReadOnlyList<MacImeClauseSpan> ParseImeCompositionClauses(
        string compositionText,
        byte[]? compAttr,
        int[]? compClause)
    {
        if (string.IsNullOrEmpty(compositionText))
            return Array.Empty<MacImeClauseSpan>();

        int textLen = compositionText.Length;
        bool hasAttr = compAttr != null && compAttr.Length > 0;
        bool hasClause = compClause != null && compClause.Length >= 2;
        if (!hasAttr && !hasClause)
            return Array.Empty<MacImeClauseSpan>();

        var spans = new List<MacImeClauseSpan>();

        if (hasClause)
        {
            int coveredEnd = 0;
            for (int i = 0; i < compClause!.Length - 1; i++)
            {
                int rawStart = MathHelper.Clamp(compClause[i], 0, textLen);
                int rawEnd = MathHelper.Clamp(compClause[i + 1], 0, textLen);
                int start = Math.Max(rawStart, coveredEnd);
                if (rawEnd <= start)
                    continue;

                AppendImeAttributeRuns(spans, start, rawEnd, compAttr);
                coveredEnd = rawEnd;
                if (coveredEnd >= textLen)
                    break;
            }

            if (spans.Count > 0)
            {
                if (coveredEnd < textLen)
                    AppendImeAttributeRuns(spans, coveredEnd, textLen, compAttr);
                return spans;
            }
        }

        if (hasAttr)
        {
            AppendImeAttributeRuns(spans, 0, textLen, compAttr);
            return spans;
        }

        return Array.Empty<MacImeClauseSpan>();
    }

    private static void AppendImeAttributeRuns(
        List<MacImeClauseSpan> spans,
        int start,
        int end,
        byte[]? compAttr)
    {
        if (end <= start)
            return;

        if (compAttr == null || compAttr.Length == 0)
        {
            spans.Add(new MacImeClauseSpan(start, end - start, MacImeClauseAttribute.Input));
            return;
        }

        int runStart = start;
        MacImeClauseAttribute runAttr = start < compAttr.Length
            ? MapImeClauseAttribute(compAttr[start])
            : MacImeClauseAttribute.Input;

        for (int i = start + 1; i < end; i++)
        {
            MacImeClauseAttribute nextAttr = i < compAttr.Length
                ? MapImeClauseAttribute(compAttr[i])
                : MacImeClauseAttribute.Input;
            if (nextAttr != runAttr)
            {
                spans.Add(new MacImeClauseSpan(runStart, i - runStart, runAttr));
                runStart = i;
                runAttr = nextAttr;
            }
        }

        spans.Add(new MacImeClauseSpan(runStart, end - runStart, runAttr));
    }

    private static MacImeClauseAttribute MapImeClauseAttribute(byte attr) => attr switch
    {
        Win32Native.ATTR_TARGET_CONVERTED => MacImeClauseAttribute.TargetConverted,
        Win32Native.ATTR_CONVERTED => MacImeClauseAttribute.Converted,
        Win32Native.ATTR_TARGET_NOTCONVERTED => MacImeClauseAttribute.TargetNotConverted,
        Win32Native.ATTR_INPUT_ERROR => MacImeClauseAttribute.InputError,
        _ => MacImeClauseAttribute.Input
    };

    internal void RenderNow(bool fromWmPaint = false)
    {
        ISurfacePresenter? presenter = _presenter;
        if (_disposed || _isClosed || _presenterDisposed || presenter == null || !_isShown || _hwnd == IntPtr.Zero)
            return;

        if (_windowState == MacWindowState.Minimized || _pixelWidth <= 0 || _pixelHeight <= 0)
            return;

        if (IsPresenterContextLost())
        {
            RecoverLostPresenter();
            return;
        }

        _needsRender = false;
        IMacCanvas? canvas = presenter.BeginFrame(_pixelWidth, _pixelHeight, _dpiScale);
        if (canvas == null)
        {
            _lastRenderTimestampTicks = Stopwatch.GetTimestamp();
            if (IsPresenterContextLost())
                RecoverLostPresenter();
            return;
        }

        bool prevRendering = _isRendering;
        _isRendering = true;
        try
        {
            RenderFrame?.Invoke(canvas, ClientSize, _dpiScale);
        }
        finally
        {
            _isRendering = prevRendering;
            if (!_presenterDisposed && ReferenceEquals(_presenter, presenter))
                presenter.EndFrame();
            _lastRenderTimestampTicks = Stopwatch.GetTimestamp();
            if (!fromWmPaint && !_disposed && _hwnd != IntPtr.Zero)
                Win32Native.ValidateRect(_hwnd, IntPtr.Zero);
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
        !_presenterDisposed &&
        _presenter switch
        {
            Win32AngleEglPresenter angle => angle.NeedsSurfaceReset,
            Win32WglPresenter wgl => wgl.NeedsSurfaceReset,
            _ => false
        };

    private void RecoverLostPresenter()
    {
        if (_isRecoveringPresenter || _disposed || _isClosed || _hwnd == IntPtr.Zero)
            return;

        _isRecoveringPresenter = true;
        try
        {
            _consecutiveContextLossCount++;
            bool forceSoftware = _consecutiveContextLossCount >= MaxConsecutiveGpuContextLosses;
            RecreatePresenter(
                preferDirectComposition: !forceSoftware && _backdrop != MacWindowBackdropType.None,
                forceSoftwareFallback: forceSoftware);
            Invalidate();
        }
        finally
        {
            _isRecoveringPresenter = false;
        }
    }

    private void RecreatePresenter(bool preferDirectComposition, bool forceSoftwareFallback = false)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero)
            return;

        DisposePresenterSafely();

        EnsurePlatformPixelGeometryDetectorRegistered();
        int safeW = Math.Max(1, _pixelWidth);
        int safeH = Math.Max(1, _pixelHeight);

        ISurfacePresenter nextPresenter;
        BackendSelectionResult nextDiagnostics;

        if (forceSoftwareFallback)
        {
            var sw = new Win32SoftwarePresenter(_hwnd, safeW, safeH);
            nextPresenter = sw;
            nextDiagnostics = new BackendSelectionResult(
                RenderBackendType.Software,
                sw.RendererDescription,
                new[] { new BackendAttemptRecord(RenderBackendType.Software, true, sw.RendererDescription) });
        }
        else
        {
            (nextPresenter, nextDiagnostics) = Win32PresenterFactory.CreatePresenter(
                _hwnd,
                safeW,
                safeH,
                _platformOptions,
                preferDirectComposition: preferDirectComposition);
        }

        _presenter = nextPresenter;
        _presenterDisposed = false;
        BackendDiagnostics = nextDiagnostics;

        if (_presenter is IRetainedSurfaceCapability retained)
        {
            retained.ApplyPerformanceMode(_performanceMode);
            ApplyResolvedVSync(retained);
        }
    }

    private void DisposePresenterSafely()
    {
        if (_presenterDisposed)
            return;

        _presenterDisposed = true;
        ISurfacePresenter? presenter = _presenter;
        if (presenter == null)
            return;

        try
        {
            presenter.Dispose();
        }
        catch
        {
            // Ignore GPU driver teardown errors during window destruction or recovery.
        }
    }

    private void DisconnectUiaProvider()
    {
        Win32AccessibilityProvider? provider = _uiaProvider;
        if (provider == null)
            return;

        _uiaProvider = null;
        provider.Disconnect();
    }

    private void RefreshMonitorRefreshRate(bool forceQuery = false)
    {
        if (_disposed || _isClosed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        IntPtr monitor = Win32Native.MonitorFromWindow(_hwnd, Win32Native.MONITOR_DEFAULTTONEAREST);
        if (!forceQuery && monitor != IntPtr.Zero && monitor == _currentMonitorHandle)
            return;

        _currentMonitorHandle = monitor;
        int nextHz = Win32Native.QueryMonitorRefreshRate(_hwnd);
        if (nextHz != _detectedDisplayHz)
        {
            _detectedDisplayHz = nextHz;
            if (!_presenterDisposed && _presenter is IRetainedSurfaceCapability retained)
                ApplyResolvedVSync(retained);
        }
    }

    internal SKImage? CaptureWindowSnapshot()
    {
        if (_disposed || _isClosed || _pixelWidth <= 0 || _pixelHeight <= 0)
            return null;

        return CaptureWindowSnapshotAtSize(
            _pixelWidth,
            _pixelHeight,
            roundedCorners: _windowState == MacWindowState.Normal);
    }

    internal SKImage? CaptureWindowSnapshotAtSize(int pixelWidth, int pixelHeight, bool roundedCorners)
    {
        if (_disposed || _isClosed || pixelWidth <= 0 || pixelHeight <= 0)
            return null;

        int safeW = MathHelper.Clamp(pixelWidth, 1, 8192);
        int safeH = MathHelper.Clamp(pixelHeight, 1, 8192);
        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        var dipSize = new MacSize(safeW / scale, safeH / scale);

        void RenderSnapshotContent(IMacCanvas canvas)
        {
            canvas.Save();
            if (Math.Abs(scale - 1f) > 0.001f)
                canvas.Scale(scale, scale);

            MacWindowState savedState = _windowState;
            bool prevCapturing = _isCapturingSnapshot;
            _windowState = roundedCorners ? MacWindowState.Normal : MacWindowState.Maximized;
            _isCapturingSnapshot = true;
            try
            {
                if (_windowOptions.BorderlessCustomChrome && roundedCorners)
                {
                    canvas.ClipRoundRect(
                        new MacRect(0f, 0f, dipSize.Width, dipSize.Height),
                        new MacCornerRadius(8f),
                        squircle: true);
                }

                RenderFrame?.Invoke(canvas, dipSize, scale);
            }
            finally
            {
                _isCapturingSnapshot = prevCapturing;
                _windowState = savedState;
                canvas.Restore();
            }
        }

        // Fast GPU offscreen capture (~2–4 ms even on Liquid Glass pages) with automatic CPU raster fallback.
        SKImage? gpuCaptured = _presenterDisposed
            ? null
            : _presenter switch
            {
                Win32AngleEglPresenter angle => angle.TryCaptureGpuRasterSnapshot(safeW, safeH, RenderSnapshotContent),
                Win32WglPresenter wgl => wgl.TryCaptureGpuRasterSnapshot(safeW, safeH, RenderSnapshotContent),
                _ => null
            };
        if (gpuCaptured != null)
            return gpuCaptured;

        var info = new SKImageInfo(safeW, safeH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(info);
        if (surface == null)
            return null;

        surface.Canvas.Clear(SKColors.Transparent);
        using (var canvas = new SkiaMacCanvas(surface.Canvas) { PerformanceMode = _performanceMode })
        {
            RenderSnapshotContent(canvas);
        }

        surface.Flush();
        return surface.Snapshot();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        _disposed = true;
        bool onUiThread = Environment.CurrentManagedThreadId == _uiThreadId;

        if (onUiThread)
        {
            DisposeActivePopups();
            RevokeOleDropTarget();
            RestoreModalOwner();
            ReplaceMinimizedSnapshot(null);
            DisconnectUiaProvider();
            ReleaseTaskbarList3();
            DisposePresenterSafely();
            _systemThemeProvider.Dispose();

            IntPtr hwndToDestroy = _hwnd;
            if (hwndToDestroy != IntPtr.Zero)
            {
                try
                {
                    if (_wmDestroySeen || !Win32Native.IsWindow(hwndToDestroy))
                    {
                        _wmDestroySeen = true;
                        _hwnd = IntPtr.Zero;
                        _nativeHwndForTeardown = IntPtr.Zero;
                        s_liveWindows.TryRemove(hwndToDestroy, out _);
                    }
                    else if (Win32Native.DestroyWindow(hwndToDestroy))
                    {
                        _wmDestroySeen = true;
                        _hwnd = IntPtr.Zero;
                        _nativeHwndForTeardown = IntPtr.Zero;
                        s_liveWindows.TryRemove(hwndToDestroy, out _);
                    }
                    else
                    {
                        // Keep _hwnd intact and _wndProcPin alive; post WM_CLOSE so teardown runs on the owning thread.
                        Win32Native.PostMessageW(hwndToDestroy, Win32Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                }
                catch
                {
                    // Keep WndProc delegate pinned if DestroyWindow failed unexpectedly.
                }
            }
            else if (_nativeHwndForTeardown == IntPtr.Zero)
            {
                _wmDestroySeen = true;
            }

            DestroyOwnedIcons();

            if (_wmDestroySeen && Volatile.Read(ref _wndProcDepth) == 0)
                FinalizePinTeardown();
        }
        else
        {
            // Off-thread Dispose(): never call DestroyWindow across threads and never free _wndProcPin
            // while the native HWND is still alive. Post WM_CLOSE so full UI-thread teardown executes
            // safely inside WM_CLOSE -> WM_DESTROY -> WM_NCDESTROY.
            _systemThemeProvider.Dispose();

            IntPtr hwndToDestroy = _hwnd;
            if (hwndToDestroy != IntPtr.Zero)
            {
                try
                {
                    if (_wmDestroySeen || !Win32Native.IsWindow(hwndToDestroy))
                    {
                        _wmDestroySeen = true;
                        _hwnd = IntPtr.Zero;
                        _nativeHwndForTeardown = IntPtr.Zero;
                        s_liveWindows.TryRemove(hwndToDestroy, out _);
                        RestoreModalOwner();
                        ReplaceMinimizedSnapshot(null);
                        DestroyOwnedIcons();
                    }
                    else
                    {
                        Win32Native.PostMessageW(hwndToDestroy, Win32Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                }
                catch
                {
                    // Keep WndProc delegate pinned if teardown check failed.
                }
            }
            else if (_nativeHwndForTeardown == IntPtr.Zero)
            {
                _wmDestroySeen = true;
                RestoreModalOwner();
                ReplaceMinimizedSnapshot(null);
                DestroyOwnedIcons();
            }

            if (_wmDestroySeen && Volatile.Read(ref _wndProcDepth) == 0)
                FinalizePinTeardown();
        }
    }

    private void FinalizePinTeardown()
    {
        if (!_wmDestroySeen)
            return;

        lock (_pinSync)
        {
            if (_wndProcPinAllocated)
            {
                _wndProcPinAllocated = false;
                if (_wndProcPin.IsAllocated)
                    _wndProcPin.Free();
            }
        }
    }

    private void RestoreModalOwner()
    {
        if (!_ownerDisabledByModal || _windowOptions.OwnerHandle == IntPtr.Zero)
            return;

        _ownerDisabledByModal = false;
        if (Win32Native.IsWindow(_windowOptions.OwnerHandle))
        {
            Win32Native.EnableWindow(_windowOptions.OwnerHandle, true);
            Win32Native.SetForegroundWindow(_windowOptions.OwnerHandle);
        }
    }

    private static void EnsureWindowClassRegistered(IntPtr hInstance)
    {
        lock (s_classLock)
        {
            if (s_classRegistered && s_registeredHInstance == hInstance)
                return;

            var wndClass = new Win32Native.WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.WNDCLASSEXW>(),
                style = Win32Native.CS_HREDRAW | Win32Native.CS_VREDRAW | Win32Native.CS_DBLCLKS | Win32Native.CS_OWNDC,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate<Win32Native.WndProcDelegate>(s_sharedWndProc),
                hInstance = hInstance,
                hCursor = Win32Native.LoadCursorW(IntPtr.Zero, new IntPtr(Win32Native.IDC_ARROW)),
                hbrBackground = IntPtr.Zero,
                lpszClassName = SharedWindowClassName
            };

            ushort atom = Win32Native.RegisterClassExW(ref wndClass);
            if (atom == 0)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != Win32Native.ERROR_CLASS_ALREADY_EXISTS)
                    throw new Win32Exception(err, $"RegisterClassExW failed (Win32 error {err}).");
            }

            s_classRegistered = true;
            s_registeredHInstance = hInstance;
        }
    }

    private static IntPtr SharedWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (!s_liveWindows.TryGetValue(hWnd, out Win32Window? window))
        {
            Win32Window? creating = s_creatingWindow;
            if (creating != null && (creating._hwnd == IntPtr.Zero || creating._hwnd == hWnd))
            {
                creating._hwnd = hWnd;
                creating._nativeHwndForTeardown = hWnd;
                s_liveWindows[hWnd] = creating;
                window = creating;
            }
        }

        if (window != null)
            return window.WndProc(hWnd, msg, wParam, lParam);

        return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void UpdateClientMetrics()
    {
        if (_hwnd == IntPtr.Zero)
            return;

        if (Win32Native.GetClientRect(_hwnd, out var rect))
        {
            _pixelWidth = Math.Max(1, rect.Width);
            _pixelHeight = Math.Max(1, rect.Height);
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        Interlocked.Increment(ref _wndProcDepth);
        try
        {
            return WndProcCore(hWnd, msg, wParam, lParam);
        }
        finally
        {
            if (Interlocked.Decrement(ref _wndProcDepth) == 0 && (_disposed || _wmDestroySeen))
                FinalizePinTeardown();
            GC.KeepAlive(_wndProcDelegate);
        }
    }

    private IntPtr WndProcCore(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (s_taskbarButtonCreatedMsg != 0u && msg == s_taskbarButtonCreatedMsg)
        {
            HandleTaskbarButtonCreated();
            return IntPtr.Zero;
        }

        switch (msg)
        {
            case Win32Native.WM_NCCALCSIZE:
                if (_isFullscreen && wParam != IntPtr.Zero)
                    return IntPtr.Zero;

                if (_windowOptions.BorderlessCustomChrome && wParam != IntPtr.Zero)
                {
                    if (Win32Native.IsZoomed(hWnd))
                    {
                        var ncParams = Marshal.PtrToStructure<Win32Native.NCCALCSIZE_PARAMS>(lParam);
                        IntPtr monitor = Win32Native.MonitorFromWindow(hWnd, Win32Native.MONITOR_DEFAULTTONEAREST);
                        if (monitor != IntPtr.Zero)
                        {
                            var monitorInfo = new Win32Native.MONITORINFO
                            {
                                cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFO>()
                            };
                            if (Win32Native.GetMonitorInfoW(monitor, ref monitorInfo))
                            {
                                ncParams.rgrc0 = AdjustMaximizedRectForAutoHideTaskbar(monitorInfo.rcMonitor, monitorInfo.rcWork);
                                Marshal.StructureToPtr<Win32Native.NCCALCSIZE_PARAMS>(ncParams, lParam, false);
                            }
                        }
                    }

                    return IntPtr.Zero;
                }
                break;

            case Win32Native.WM_NCHITTEST:
                if (_windowOptions.BorderlessCustomChrome)
                {
                    return HandleNcHitTest(hWnd, lParam);
                }
                break;

            case Win32Native.WM_NCMOUSEMOVE:
            {
                int hitTest = unchecked((int)wParam.ToInt64());
                if (hitTest == Win32Native.HTMAXBUTTON && _windowOptions.BorderlessCustomChrome)
                {
                    _hoveringNcMaxButton = true;
                    EnsureNcMouseTracking(hWnd);
                    var pt = new Win32Native.POINT
                    {
                        X = Win32Native.SignedLowWord(lParam),
                        Y = Win32Native.SignedHighWord(lParam)
                    };
                    Win32Native.ScreenToClient(hWnd, ref pt);
                    float scale = NormalizeDpiScale(_dpiScale);
                    var dipPos = new MacPoint(pt.X / scale, pt.Y / scale);
                    MacPointerButton activeBtn = _ncMaxButtonPressed ? MacPointerButton.Left : MacPointerButton.None;
                    PointerMoved?.Invoke(new MacPointerEventArgs(dipPos, activeBtn, Win32Native.GetCurrentKeyModifiers()));
                    return IntPtr.Zero;
                }

                if (_hoveringNcMaxButton || _ncMaxButtonPressed)
                {
                    _hoveringNcMaxButton = false;
                    _ncMaxButtonPressed = false;
                    if (!_trackingMouse)
                        PointerExited?.Invoke();
                }
                break;
            }

            case Win32Native.WM_NCMOUSELEAVE:
            {
                _trackingNcMouse = false;
                _ncMaxButtonPressed = false;
                bool wasHoveringMax = _hoveringNcMaxButton;
                _hoveringNcMaxButton = false;
                if (wasHoveringMax || !_trackingMouse)
                    PointerExited?.Invoke();
                return IntPtr.Zero;
            }

            case Win32Native.WM_NCLBUTTONDOWN:
            case WmNcLButtonDblClk:
            {
                DismissActivePopups();
                int hitTest = unchecked((int)wParam.ToInt64());
                if (hitTest == Win32Native.HTMAXBUTTON && _windowOptions.BorderlessCustomChrome)
                {
                    _ncMaxButtonPressed = true;
                    return IntPtr.Zero;
                }
                break;
            }

            case Win32Native.WM_NCLBUTTONUP:
            {
                int hitTest = unchecked((int)wParam.ToInt64());
                if (hitTest == Win32Native.HTMAXBUTTON && _ncMaxButtonPressed)
                {
                    _ncMaxButtonPressed = false;
                    ToggleMaximize();
                    return IntPtr.Zero;
                }
                _ncMaxButtonPressed = false;
                break;
            }

            case WmNcRButtonDown:
                DismissActivePopups();
                break;

            case Win32Native.WM_GETMINMAXINFO:
                HandleGetMinMaxInfo(hWnd, lParam);
                return IntPtr.Zero;

            case Win32Native.WM_ERASEBKGND:
                return new IntPtr(1);

            case Win32Native.WM_PAINT:
            {
                Win32Native.BeginPaint(hWnd, out var ps);
                try
                {
                    if (!_presenterDisposed && _presenter is Win32SoftwarePresenter swPresenter)
                        swPresenter.MarkFullPresentRequired();
                    RenderNow(fromWmPaint: true);
                }
                finally
                {
                    Win32Native.EndPaint(hWnd, ref ps);
                }
                return IntPtr.Zero;
            }

            case Win32Native.WM_SYSCOMMAND:
            {
                int command = unchecked((int)(wParam.ToInt64() & 0xFFF0L));
                if (command == Win32Native.SC_MINIMIZE)
                {
                    if (!_canMinimize)
                        return IntPtr.Zero;
                    DismissActivePopups();
                    if (_isPlayingTransition || TryPlayAnimatedMinimize())
                        return IntPtr.Zero;
                }
                else if (command == ScMaximize)
                {
                    if (!_canMaximize || !_windowOptions.Resizable || _isFullscreen)
                        return IntPtr.Zero;
                    DismissActivePopups();
                    if (_isPlayingTransition || TryPlayAnimatedMaximizeToggle(targetMaximized: true))
                        return IntPtr.Zero;
                }
                else if (command == Win32Native.SC_RESTORE)
                {
                    if (_isPlayingTransition)
                        return IntPtr.Zero;
                    if (_isFullscreen)
                    {
                        SetFullscreen(false);
                        return IntPtr.Zero;
                    }
                    if (_windowState == MacWindowState.Minimized || Win32Native.IsIconic(_hwnd))
                    {
                        if (TryPlayAnimatedRestore())
                            return IntPtr.Zero;
                    }
                    else if (Win32Native.IsZoomed(_hwnd))
                    {
                        if (TryPlayAnimatedMaximizeToggle(targetMaximized: false))
                            return IntPtr.Zero;
                    }
                }
                break;
            }

            case Win32Native.WM_MOVE:
                if (!Win32Native.IsIconic(hWnd) && Win32Native.GetWindowRect(hWnd, out Win32Native.RECT movedRc))
                {
                    float scale = _dpiScale > 0f ? _dpiScale : 1f;
                    _lastKnownPositionDip = new MacPoint(movedRc.Left / scale, movedRc.Top / scale);
                }
                DismissActivePopups();
                break;

            case Win32Native.WM_WINDOWPOSCHANGED:
                RefreshMonitorRefreshRate(forceQuery: false);
                break;

            case Win32Native.WM_DISPLAYCHANGE:
                RefreshMonitorRefreshRate(forceQuery: true);
                break;

            case Win32Native.WM_ENTERSIZEMOVE:
                _inSizeMove = true;
                return IntPtr.Zero;

            case Win32Native.WM_EXITSIZEMOVE:
                _inSizeMove = false;
                if (!Win32Native.IsZoomed(hWnd) &&
                    !Win32Native.IsIconic(hWnd) &&
                    Win32Native.TryGetVisibleWindowScreenRect(hWnd, _windowOptions.BorderlessCustomChrome, out MacRect settledRect) &&
                    settledRect.Width > 0f &&
                    settledRect.Height > 0f)
                {
                    _preMaximizeScreenRect = settledRect;
                }
                Invalidate();
                return IntPtr.Zero;

            case Win32Native.WM_SIZE:
            {
                int sizeType = wParam.ToInt32();
                MacWindowState prevState = _windowState;
                _windowState = sizeType switch
                {
                    Win32Native.SIZE_MINIMIZED => MacWindowState.Minimized,
                    Win32Native.SIZE_MAXIMIZED => _isFullscreen ? MacWindowState.Fullscreen : MacWindowState.Maximized,
                    _ => _isFullscreen ? MacWindowState.Fullscreen : MacWindowState.Normal
                };

                DismissActivePopups();

                if (sizeType == Win32Native.SIZE_MINIMIZED)
                {
                    if (prevState != MacWindowState.Minimized)
                        PurgeIdleResources();
                    return IntPtr.Zero;
                }

                int newW = Math.Max(1, Win32Native.LowWord(lParam));
                int newH = Math.Max(1, Win32Native.HighWord(lParam));
                if (newW > 0 && newH > 0)
                {
                    if (_inDpiChanged)
                        _wmSizeDispatchedInDpiChanged = true;

                    if (!_isPlayingTransition)
                        ReplaceMinimizedSnapshot(null);

                    _pixelWidth = newW;
                    _pixelHeight = newH;
                    if (!_presenterDisposed)
                        _presenter?.Resize(_pixelWidth, _pixelHeight);
                    Resized?.Invoke(ClientSize);
                    if (_inSizeMove && _isShown)
                        RenderNow();
                    else
                        Invalidate();
                }
                return IntPtr.Zero;
            }

            case Win32Native.WM_DPICHANGED:
            {
                if (!_platformOptions.EnablePerMonitorDpi)
                    return IntPtr.Zero;

                int newDpi = Win32Native.LowWord(wParam);
                if (newDpi >= 72 && newDpi <= 960)
                {
                    float oldDpiScale = NormalizeDpiScale(_dpiScale);
                    float newDpiScale = newDpi / 96f;
                    _dpiScale = newDpiScale;
                    RefreshMonitorRefreshRate(forceQuery: true);
                    if (Math.Abs(newDpiScale - oldDpiScale) > 0.001f)
                    {
                        Interlocked.Exchange(ref s_lastNotifiedDpiScale, newDpiScale);
                        MacConfig.NotifyDpiScaleChanged(oldDpiScale, newDpiScale);
                    }
                    DpiChanged?.Invoke(_dpiScale);

                    bool prevDpiTracking = _inDpiChanged;
                    _inDpiChanged = true;
                    _wmSizeDispatchedInDpiChanged = false;
                    try
                    {
                        var suggested = Marshal.PtrToStructure<Win32Native.RECT>(lParam);
                        Win32Native.SetWindowPos(
                            hWnd,
                            IntPtr.Zero,
                            suggested.Left,
                            suggested.Top,
                            suggested.Width,
                            suggested.Height,
                            Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
                    }
                    finally
                    {
                        _inDpiChanged = prevDpiTracking;
                    }

                    if (!_wmSizeDispatchedInDpiChanged)
                    {
                        UpdateClientMetrics();
                        if (!_presenterDisposed)
                            _presenter?.Resize(_pixelWidth, _pixelHeight);
                        Resized?.Invoke(ClientSize);
                    }

                    ApplyWin32ImePosition(force: true);
                    if (_lastOverlayIcon != null)
                        ApplyTaskbarOverlayIconOnUiThread(_lastOverlayIcon, _lastOverlayDescription);
                    Invalidate();
                }
                return IntPtr.Zero;
            }

            case Win32Native.WM_ACTIVATE:
            {
                bool active = Win32Native.LowWord(wParam) != 0;
                if (!active)
                {
                    _ncMaxButtonPressed = false;
                    _hoveringNcMaxButton = false;
                    if (lParam == IntPtr.Zero || !IsOwnedPopupHandle(lParam))
                        DismissActivePopups();
                }

                if (_isActive != active)
                {
                    _isActive = active;
                    ActivationChanged?.Invoke(active);
                    Invalidate();
                }
                return IntPtr.Zero;
            }

            case Win32Native.WM_SETCURSOR:
            {
                int hitTest = Win32Native.LowWord(lParam);
                if (hitTest == Win32Native.HTCLIENT && _currentCursorHandle != IntPtr.Zero)
                {
                    Win32Native.SetCursor(_currentCursorHandle);
                    return new IntPtr(1);
                }
                break;
            }

            case Win32Native.WM_MOUSEMOVE:
            {
                _ncMaxButtonPressed = false;
                _hoveringNcMaxButton = false;
                EnsureMouseTracking(hWnd);
                MacPoint pos = ExtractClientDipPoint(lParam);
                MacPointerButton activeButton = ResolveActivePointerButton(wParam);
                PointerMoved?.Invoke(new MacPointerEventArgs(pos, activeButton, Win32Native.GetCurrentKeyModifiers()));
                return IntPtr.Zero;
            }

            case Win32Native.WM_MOUSELEAVE:
                _trackingMouse = false;
                PointerExited?.Invoke();
                return IntPtr.Zero;

            case Win32Native.WM_CAPTURECHANGED:
            case Win32Native.WM_CANCELMODE:
            case Win32Native.WM_KILLFOCUS:
            {
                if (msg == Win32Native.WM_CAPTURECHANGED && lParam == hWnd)
                    break;

                _ncMaxButtonPressed = false;
                _hoveringNcMaxButton = false;

                if (msg == Win32Native.WM_KILLFOCUS)
                {
                    _pendingHighSurrogate = '\0';
                    CancelActiveImeCompositionOnFocusLoss(hWnd);
                }

                bool hadActivePointerState = !_releasingCaptureInternally &&
                                             (_pressedButtonMask != 0 || _hasPointerCapture);
                _pressedButtonMask = 0;
                _hasPointerCapture = false;
                if (hadActivePointerState)
                    PointerCaptureLost?.Invoke();
                break;
            }

            case Win32Native.WM_LBUTTONDOWN:
                HandlePointerButtonDown(hWnd, MacPointerButton.Left, lParam, isDoubleClick: false);
                return IntPtr.Zero;

            case Win32Native.WM_LBUTTONDBLCLK:
                HandlePointerButtonDown(hWnd, MacPointerButton.Left, lParam, isDoubleClick: true);
                return IntPtr.Zero;

            case Win32Native.WM_LBUTTONUP:
                HandlePointerButtonUp(MacPointerButton.Left, lParam);
                return IntPtr.Zero;

            case Win32Native.WM_RBUTTONDOWN:
                HandlePointerButtonDown(hWnd, MacPointerButton.Right, lParam, isDoubleClick: false);
                return IntPtr.Zero;

            case Win32Native.WM_RBUTTONDBLCLK:
                HandlePointerButtonDown(hWnd, MacPointerButton.Right, lParam, isDoubleClick: true);
                return IntPtr.Zero;

            case Win32Native.WM_RBUTTONUP:
                HandlePointerButtonUp(MacPointerButton.Right, lParam);
                return IntPtr.Zero;

            case Win32Native.WM_MBUTTONDOWN:
                HandlePointerButtonDown(hWnd, MacPointerButton.Middle, lParam, isDoubleClick: false);
                return IntPtr.Zero;

            case Win32Native.WM_MBUTTONDBLCLK:
                HandlePointerButtonDown(hWnd, MacPointerButton.Middle, lParam, isDoubleClick: true);
                return IntPtr.Zero;

            case Win32Native.WM_MBUTTONUP:
                HandlePointerButtonUp(MacPointerButton.Middle, lParam);
                return IntPtr.Zero;

            case Win32Native.WM_MOUSEWHEEL:
            case Win32Native.WM_MOUSEHWHEEL:
            {
                var pt = new Win32Native.POINT
                {
                    X = Win32Native.SignedLowWord(lParam),
                    Y = Win32Native.SignedHighWord(lParam)
                };
                Win32Native.ScreenToClient(hWnd, ref pt);
                bool isHorizontal = msg == Win32Native.WM_MOUSEHWHEEL;
                int rawWheelDelta = Win32Native.SignedHighWord(wParam);
                int systemScrollUnits = isHorizontal
                    ? GetSystemWheelScrollChars()
                    : GetSystemWheelScrollLines();
                var (scaledDelta, isPrecisionTouchpad) = ComputeWin32WheelScroll(
                    rawWheelDelta,
                    systemScrollUnits,
                    isHorizontal);
                float dx = isHorizontal ? scaledDelta : 0f;
                float dy = isHorizontal ? 0f : scaledDelta;
                var pos = new MacPoint(pt.X / _dpiScale, pt.Y / _dpiScale);
                ScrollWheel?.Invoke(new MacScrollEventArgs(
                    pos,
                    dx,
                    dy,
                    Win32Native.GetCurrentKeyModifiers(),
                    isPrecisionTouchpad));
                return IntPtr.Zero;
            }

            case Win32Native.WM_KEYDOWN:
            case Win32Native.WM_SYSKEYDOWN:
            {
                int vk = wParam.ToInt32();
                bool isRepeat = ((lParam.ToInt64() >> 30) & 1L) != 0;
                var args = new MacKeyEventArgs(Win32Native.MapVirtualKey(vk), Win32Native.GetCurrentKeyModifiers(), isRepeat);
                KeyDown?.Invoke(args);
                if (args.Handled)
                    return IntPtr.Zero;
                break;
            }

            case Win32Native.WM_KEYUP:
            case Win32Native.WM_SYSKEYUP:
            {
                int vk = wParam.ToInt32();
                var args = new MacKeyEventArgs(Win32Native.MapVirtualKey(vk), Win32Native.GetCurrentKeyModifiers(), false);
                KeyUp?.Invoke(args);
                if (args.Handled)
                    return IntPtr.Zero;
                break;
            }

            case Win32Native.WM_CHAR:
            {
                char ch = (char)(wParam.ToInt32() & 0xFFFF);
                if (char.IsHighSurrogate(ch))
                {
                    _pendingHighSurrogate = ch;
                    return IntPtr.Zero;
                }

                string text;
                if (char.IsLowSurrogate(ch) && _pendingHighSurrogate != '\0')
                {
                    text = new string(new[] { _pendingHighSurrogate, ch });
                    _pendingHighSurrogate = '\0';
                }
                else
                {
                    _pendingHighSurrogate = '\0';
                    if (ch < 0x20 || ch == 0x7F)
                        return IntPtr.Zero;
                    text = ch.ToString();
                }

                TextInput?.Invoke(new MacTextInputEventArgs(text));
                return IntPtr.Zero;
            }

            case Win32Native.WM_IME_SETCONTEXT:
            {
                if (wParam == IntPtr.Zero)
                    return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);

                bool isInline = SupportsInlineImeCompositionProvider?.Invoke() == true;
                _lastAppliedInlineImeMode = isInline;
                IntPtr nextLParam = lParam;
                if (isInline)
                {
                    long masked = lParam.ToInt64() & ~Win32Native.ISC_SHOWUICOMPOSITIONWINDOW;
                    nextLParam = IntPtr.Size == 4
                        ? new IntPtr(unchecked((int)masked))
                        : new IntPtr(masked);
                }
                return Win32Native.DefWindowProcW(hWnd, msg, wParam, nextLParam);
            }

            case Win32Native.WM_IME_NOTIFY:
            {
                int notifyCmd = unchecked((int)wParam.ToInt64());
                if (Win32ImeHelper.ShouldUpdateImePositionOnNotify(notifyCmd))
                    ApplyWin32ImePosition(force: true);
                break;
            }

            case Win32Native.WM_IME_REQUEST:
            {
                if (HandleImeRequest(hWnd, wParam, lParam, out IntPtr imeRequestResult))
                    return imeRequestResult;
                break;
            }

            case Win32Native.WM_IME_STARTCOMPOSITION:
            {
                _imeCompositionActive = true;
                ApplyWin32ImePosition(force: true);
                ImeComposition?.Invoke(new MacImeCompositionEventArgs(string.Empty, 0, isActive: true, isCommitted: false));
                if (SupportsInlineImeCompositionProvider?.Invoke() == true)
                    return IntPtr.Zero;
                break;
            }

            case Win32Native.WM_IME_COMPOSITION:
            {
                bool handled = HandleImeComposition(hWnd, lParam);
                if (handled)
                {
                    if (SupportsInlineImeCompositionProvider?.Invoke() == true)
                        return IntPtr.Zero;

                    // When the focused control does not draw inline pre-edit text, allow DefWindowProcW
                    // to render Windows' native composition popup while stripping GCS_RESULTSTR so
                    // committed CJK text is not delivered a second time via WM_CHAR.
                    long flags = lParam.ToInt64();
                    if ((flags & Win32Native.GCS_RESULTSTR) != 0)
                    {
                        long nonResultFlags = flags & ~Win32Native.GCS_RESULTSTR;
                        if (nonResultFlags == 0)
                            return IntPtr.Zero;
                        IntPtr nextLParam = IntPtr.Size == 4
                            ? new IntPtr(unchecked((int)nonResultFlags))
                            : new IntPtr(nonResultFlags);
                        return Win32Native.DefWindowProcW(hWnd, msg, wParam, nextLParam);
                    }
                }
                break;
            }

            case Win32Native.WM_IME_ENDCOMPOSITION:
            {
                _imeCompositionActive = false;
                ImeComposition?.Invoke(new MacImeCompositionEventArgs(string.Empty, 0, isActive: false, isCommitted: false));
                if (SupportsInlineImeCompositionProvider?.Invoke() == true)
                    return IntPtr.Zero;
                break;
            }

            case Win32Native.WM_DROPFILES:
            {
                HandleDropFiles(wParam);
                return IntPtr.Zero;
            }

            case Win32Native.WM_SETTINGCHANGE:
            {
                uint spiAction = unchecked((uint)wParam.ToInt64());
                if (spiAction == SpiSetFontSmoothing ||
                    spiAction == SpiSetFontSmoothingType ||
                    spiAction == SpiSetFontSmoothingOrientation)
                {
                    Volatile.Write(ref s_cachedPixelGeometry, -1);
                    Invalidate();
                }

                if (spiAction == SpiSetWheelScrollLines ||
                    spiAction == SpiSetWheelScrollChars ||
                    spiAction == 0u)
                {
                    Volatile.Write(ref s_cachedWheelScrollLines, int.MinValue);
                    Volatile.Write(ref s_cachedWheelScrollChars, int.MinValue);
                }

                if (lParam != IntPtr.Zero)
                {
                    string? setting = Marshal.PtrToStringUni(lParam);
                    if (string.Equals(setting, "ImmersiveColorSet", StringComparison.OrdinalIgnoreCase))
                    {
                        MacThemeMode mode = Win32SystemThemeProvider.DetectCurrentSystemThemeMode();
                        SystemThemeChanged?.Invoke(mode);
                    }
                }
                break;
            }

            case Win32Native.WM_GETOBJECT:
            {
                int objId = unchecked((int)lParam.ToInt64());
                if (objId == Win32AccessibilityProvider.UiaRootObjectId && AccessibilityProvider != null)
                {
                    _uiaProvider ??= new Win32AccessibilityProvider(hWnd, () => AccessibilityProvider, () => _dpiScale);
                    IntPtr uiaResult = Win32AccessibilityProvider.ReturnRawElementProvider(hWnd, wParam, lParam, _uiaProvider);
                    if (uiaResult != IntPtr.Zero)
                        return uiaResult;
                }
                break;
            }

            case Win32Native.WM_MACUI_WAKE:
                ApplyPendingTaskbarUpdatesOnUiThread();
                return IntPtr.Zero;

            case Win32Native.WM_CLOSE:
            {
                if (!_disposed)
                {
                    var closingArgs = new MacWindowClosingEventArgs(MacWindowCloseReason.User);
                    Closing?.Invoke(closingArgs);
                    if (closingArgs.Cancel)
                        return IntPtr.Zero;
                }

                RestoreModalOwner();
                Win32Native.DestroyWindow(hWnd);
                return IntPtr.Zero;
            }

            case Win32Native.WM_DESTROY:
                DisposeActivePopups();
                RevokeOleDropTarget();
                RestoreModalOwner();
                DisconnectUiaProvider();
                // Dispose the GPU presenter synchronously while hWnd and its DC are still valid
                // (BEFORE clearing _hwnd) so MakeCurrent succeeds cleanly and never touches another window's GL context.
                DisposePresenterSafely();
                ReleaseTaskbarList3();
                ReplaceMinimizedSnapshot(null);
                DestroyOwnedIcons();
                if (!_isClosed)
                {
                    _isClosed = true;
                    _hwnd = IntPtr.Zero;
                    Closed?.Invoke();
                }
                return IntPtr.Zero;

            case Win32Native.WM_NCDESTROY:
                _wmDestroySeen = true;
                _hwnd = IntPtr.Zero;
                _nativeHwndForTeardown = IntPtr.Zero;
                s_liveWindows.TryRemove(hWnd, out _);
                DestroyOwnedIcons();
                return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
        }

        return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private IntPtr HandleNcHitTest(IntPtr hWnd, IntPtr lParam)
    {
        var screenPt = new Win32Native.POINT
        {
            X = Win32Native.SignedLowWord(lParam),
            Y = Win32Native.SignedHighWord(lParam)
        };

        var clientPt = screenPt;
        Win32Native.ScreenToClient(hWnd, ref clientPt);
        var dipPt = new MacPoint(clientPt.X / _dpiScale, clientPt.Y / _dpiScale);

        if (HitTestCallback != null)
        {
            MacHitTestResult result = HitTestCallback(dipPt);
            if (result == MacHitTestResult.MaximizeButton)
            {
                if (_canMaximize && _windowOptions.Resizable && !_isFullscreen)
                    return new IntPtr(Win32Native.HTMAXBUTTON);

                return new IntPtr(Win32Native.HTCLIENT);
            }

            bool isResizeEdge = result >= MacHitTestResult.ResizeLeft &&
                                result <= MacHitTestResult.ResizeBottomRight;
            if (isResizeEdge && (!_windowOptions.Resizable || _isFullscreen || Win32Native.IsZoomed(hWnd)))
            {
                result = MacHitTestResult.Client;
            }
            return new IntPtr(Win32Native.MapHitTestResult(result));
        }

        MacSize size = ClientSize;
        if (_windowOptions.Resizable && !_isFullscreen && !Win32Native.IsZoomed(hWnd))
        {
            bool left = dipPt.X < DefaultResizeBorderDip;
            bool right = dipPt.X >= size.Width - DefaultResizeBorderDip;
            bool top = dipPt.Y < DefaultResizeBorderDip;
            bool bottom = dipPt.Y >= size.Height - DefaultResizeBorderDip;

            if (top && left) return new IntPtr(Win32Native.HTTOPLEFT);
            if (top && right) return new IntPtr(Win32Native.HTTOPRIGHT);
            if (bottom && left) return new IntPtr(Win32Native.HTBOTTOMLEFT);
            if (bottom && right) return new IntPtr(Win32Native.HTBOTTOMRIGHT);
            if (left) return new IntPtr(Win32Native.HTLEFT);
            if (right) return new IntPtr(Win32Native.HTRIGHT);
            if (top) return new IntPtr(Win32Native.HTTOP);
            if (bottom) return new IntPtr(Win32Native.HTBOTTOM);
        }

        if (dipPt.Y >= 0 && dipPt.Y <= _windowOptions.TitleBarHeight)
            return new IntPtr(Win32Native.HTCAPTION);

        return new IntPtr(Win32Native.HTCLIENT);
    }

    private void HandleGetMinMaxInfo(IntPtr hWnd, IntPtr lParam)
    {
        if (lParam == IntPtr.Zero)
            return;

        var mmi = Marshal.PtrToStructure<Win32Native.MINMAXINFO>(lParam);
        float scale = _dpiScale > 0f && !float.IsNaN(_dpiScale) && !float.IsInfinity(_dpiScale)
            ? _dpiScale
            : 1f;
        mmi.ptMinTrackSize.X = ScaleMinTrackDimension(_windowOptions.MinWidth, scale);
        mmi.ptMinTrackSize.Y = ScaleMinTrackDimension(_windowOptions.MinHeight, scale);

        if (_windowOptions.BorderlessCustomChrome && hWnd != IntPtr.Zero)
        {
            IntPtr monitor = Win32Native.MonitorFromWindow(hWnd, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                var monitorInfo = new Win32Native.MONITORINFO
                {
                    cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFO>()
                };
                if (Win32Native.GetMonitorInfoW(monitor, ref monitorInfo) &&
                    monitorInfo.rcWork.Width > 0 &&
                    monitorInfo.rcWork.Height > 0)
                {
                    Win32Native.RECT work = AdjustMaximizedRectForAutoHideTaskbar(monitorInfo.rcMonitor, monitorInfo.rcWork);
                    mmi.ptMaxPosition.X = work.Left - monitorInfo.rcMonitor.Left;
                    mmi.ptMaxPosition.Y = work.Top - monitorInfo.rcMonitor.Top;
                    mmi.ptMaxSize.X = Math.Max(1, work.Width);
                    mmi.ptMaxSize.Y = Math.Max(1, work.Height);
                    mmi.ptMaxTrackSize.X = Math.Max(mmi.ptMaxTrackSize.X, Math.Max(mmi.ptMaxSize.X, monitorInfo.rcMonitor.Width));
                    mmi.ptMaxTrackSize.Y = Math.Max(mmi.ptMaxTrackSize.Y, Math.Max(mmi.ptMaxSize.Y, monitorInfo.rcMonitor.Height));
                }
            }
        }

        // Ensure maximizing on a larger secondary monitor (e.g. 4K secondary with 1080p primary)
        // is never clamped to the primary monitor's default max tracking dimensions.
        mmi.ptMaxTrackSize.X = Math.Max(mmi.ptMaxTrackSize.X, mmi.ptMaxSize.X);
        mmi.ptMaxTrackSize.Y = Math.Max(mmi.ptMaxTrackSize.Y, mmi.ptMaxSize.Y);

        // Enforce runtime MaxWidth / MaxHeight constraints only when explicitly positive (0 = unconstrained),
        // preserving 4K multi-monitor non-clipped tracking when unconstrained and full-monitor span in fullscreen.
        if (!_isFullscreen)
        {
            if (_maxWidth > 0)
            {
                int maxW = Math.Max(mmi.ptMinTrackSize.X, ScaleMinTrackDimension(_maxWidth, scale));
                mmi.ptMaxTrackSize.X = maxW;
                if (mmi.ptMaxSize.X > maxW)
                    mmi.ptMaxSize.X = maxW;
            }

            if (_maxHeight > 0)
            {
                int maxH = Math.Max(mmi.ptMinTrackSize.Y, ScaleMinTrackDimension(_maxHeight, scale));
                mmi.ptMaxTrackSize.Y = maxH;
                if (mmi.ptMaxSize.Y > maxH)
                    mmi.ptMaxSize.Y = maxH;
            }
        }

        Marshal.StructureToPtr<Win32Native.MINMAXINFO>(mmi, lParam, false);
    }

    private static int ScaleMinTrackDimension(int dipValue, float dpiScale)
    {
        if (dipValue <= 0)
            return 1;

        double scaled = Math.Round(dipValue * (double)dpiScale);
        if (scaled <= 1.0)
            return 1;
        if (scaled >= int.MaxValue)
            return int.MaxValue;
        return (int)scaled;
    }

    private static bool TryGetInitialCenterWorkArea(IntPtr ownerHandle, out Win32Native.RECT workArea)
    {
        workArea = default;
        if (!PlatformInfo.IsWindows)
            return false;

        try
        {
            IntPtr monitor = IntPtr.Zero;
            if (ownerHandle != IntPtr.Zero && Win32Native.IsWindow(ownerHandle))
            {
                monitor = Win32Native.MonitorFromWindow(ownerHandle, Win32Native.MONITOR_DEFAULTTONEAREST);
            }

            if (monitor == IntPtr.Zero && Win32Native.GetCursorPos(out Win32Native.POINT cursorPt))
            {
                monitor = Win32Native.MonitorFromPoint(cursorPt, Win32Native.MONITOR_DEFAULTTONEAREST);
            }

            if (monitor != IntPtr.Zero)
            {
                var info = new Win32Native.MONITORINFO
                {
                    cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFO>()
                };
                if (Win32Native.GetMonitorInfoW(monitor, ref info) &&
                    info.rcWork.Width > 0 &&
                    info.rcWork.Height > 0)
                {
                    workArea = info.rcWork;
                    return true;
                }
            }
        }
        catch
        {
            // Ignore monitor query failures on headless sessions.
        }

        return false;
    }

    private static Win32Native.RECT AdjustMaximizedRectForAutoHideTaskbar(
        Win32Native.RECT monitorRect,
        Win32Native.RECT workRect)
    {
        // Auto-hide taskbars leave rcWork == rcMonitor; inset the taskbar edge by 2px so hovering the edge
        // reveals the auto-hide taskbar instead of treating the maximized borderless window as exclusive fullscreen.
        if (workRect.Left != monitorRect.Left ||
            workRect.Top != monitorRect.Top ||
            workRect.Right != monitorRect.Right ||
            workRect.Bottom != monitorRect.Bottom)
        {
            return workRect;
        }

        if (!PlatformInfo.IsWindows)
            return workRect;

        try
        {
            var stateData = new Win32Native.APPBARDATA
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.APPBARDATA>()
            };
            ulong state = Win32Native.SHAppBarMessage(Win32Native.ABM_GETSTATE, ref stateData).ToUInt64();
            if ((state & Win32Native.ABS_AUTOHIDE) == 0)
                return workRect;

            var posData = new Win32Native.APPBARDATA
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.APPBARDATA>()
            };
            if (Win32Native.SHAppBarMessage(Win32Native.ABM_GETTASKBARPOS, ref posData) == UIntPtr.Zero)
                return workRect;

            Win32Native.RECT tb = posData.rc;
            bool sameMonitor =
                tb.Right >= monitorRect.Left &&
                tb.Left <= monitorRect.Right &&
                tb.Bottom >= monitorRect.Top &&
                tb.Top <= monitorRect.Bottom;

            if (!sameMonitor)
                sameMonitor = HasSecondaryTaskbarOnMonitor(monitorRect);

            if (!sameMonitor)
                return workRect;

            const int autoHideInsetPx = 2;
            switch (posData.uEdge)
            {
                case Win32Native.ABE_LEFT:
                    workRect.Left += autoHideInsetPx;
                    break;
                case Win32Native.ABE_TOP:
                    workRect.Top += autoHideInsetPx;
                    break;
                case Win32Native.ABE_RIGHT:
                    workRect.Right -= autoHideInsetPx;
                    break;
                case Win32Native.ABE_BOTTOM:
                default:
                    workRect.Bottom -= autoHideInsetPx;
                    break;
            }
        }
        catch
        {
            // Ignore shell query failures in restricted or headless sessions.
        }

        return workRect;
    }

    private static bool HasSecondaryTaskbarOnMonitor(Win32Native.RECT monitorRect)
    {
        IntPtr secondary = IntPtr.Zero;
        for (int i = 0; i < 16; i++)
        {
            secondary = Win32Native.FindWindowExW(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null);
            if (secondary == IntPtr.Zero)
                break;

            if (Win32Native.GetWindowRect(secondary, out Win32Native.RECT trayRc) &&
                trayRc.Right >= monitorRect.Left &&
                trayRc.Left <= monitorRect.Right &&
                trayRc.Bottom >= monitorRect.Top &&
                trayRc.Top <= monitorRect.Bottom)
            {
                return true;
            }
        }

        return false;
    }

    private void HandlePointerButtonDown(IntPtr hWnd, MacPointerButton button, IntPtr lParam, bool isDoubleClick)
    {
        int buttonBit = GetButtonMask(button);
        if (_pressedButtonMask == 0)
        {
            Win32Native.SetCapture(hWnd);
            _hasPointerCapture = true;
        }
        _pressedButtonMask |= buttonBit;

        MacPoint pos = ExtractClientDipPoint(lParam);
        int clickCount = ResolveClickCount(button, pos, isDoubleClick);
        PointerPressed?.Invoke(new MacPointerEventArgs(pos, button, Win32Native.GetCurrentKeyModifiers(), clickCount));
    }

    private void HandlePointerButtonUp(MacPointerButton button, IntPtr lParam)
    {
        int buttonBit = GetButtonMask(button);
        bool hadCapture = _pressedButtonMask != 0 || _hasPointerCapture;
        _pressedButtonMask &= ~buttonBit;
        if (hadCapture && _pressedButtonMask == 0)
        {
            _hasPointerCapture = false;
            _releasingCaptureInternally = true;
            try
            {
                Win32Native.ReleaseCapture();
            }
            finally
            {
                _releasingCaptureInternally = false;
            }
        }

        MacPoint pos = ExtractClientDipPoint(lParam);
        PointerReleased?.Invoke(new MacPointerEventArgs(pos, button, Win32Native.GetCurrentKeyModifiers(), 1));
    }

    private MacPointerButton ResolveActivePointerButton(IntPtr wParam)
    {
        int mk = unchecked((int)(wParam.ToInt64() & 0xFFFFL));
        if ((mk & Win32Native.MK_LBUTTON) != 0)
            return MacPointerButton.Left;
        if ((mk & Win32Native.MK_RBUTTON) != 0)
            return MacPointerButton.Right;
        if ((mk & Win32Native.MK_MBUTTON) != 0)
            return MacPointerButton.Middle;

        if ((_pressedButtonMask & (1 << 0)) != 0)
            return MacPointerButton.Left;
        if ((_pressedButtonMask & (1 << 1)) != 0)
            return MacPointerButton.Right;
        if ((_pressedButtonMask & (1 << 2)) != 0)
            return MacPointerButton.Middle;

        return MacPointerButton.None;
    }

    private int ResolveClickCount(MacPointerButton button, MacPoint pos, bool isDoubleClick)
    {
        long nowMs = _clickWatch.ElapsedMilliseconds;
        int clickCount;

        if (isDoubleClick)
        {
            clickCount = 2;
        }
        else
        {
            uint maxIntervalMs = Win32Native.GetDoubleClickTime();
            if (maxIntervalMs == 0 || maxIntervalMs > 2000)
                maxIntervalMs = 500;

            float maxDx = Math.Max(4f, Win32Native.GetSystemMetrics(Win32Native.SM_CXDOUBLECLK) / (2f * _dpiScale));
            float maxDy = Math.Max(4f, Win32Native.GetSystemMetrics(Win32Native.SM_CYDOUBLECLK) / (2f * _dpiScale));

            long elapsedMs = nowMs - _lastClickTimeMs;
            bool withinChain = _lastClickButton == button &&
                               _lastClickCount >= 2 &&
                               elapsedMs >= 0 &&
                               elapsedMs <= maxIntervalMs &&
                               Math.Abs(pos.X - _lastClickPos.X) <= maxDx &&
                               Math.Abs(pos.Y - _lastClickPos.Y) <= maxDy;

            clickCount = withinChain ? _lastClickCount + 1 : 1;
        }

        _lastClickButton = button;
        _lastClickCount = clickCount;
        _lastClickTimeMs = nowMs;
        _lastClickPos = pos;
        return clickCount;
    }

    private static int GetButtonMask(MacPointerButton button) => button switch
    {
        MacPointerButton.Left => 1 << 0,
        MacPointerButton.Right => 1 << 1,
        MacPointerButton.Middle => 1 << 2,
        _ => 0
    };

    private MacPoint ExtractClientDipPoint(IntPtr lParam)
    {
        int x = Win32Native.SignedLowWord(lParam);
        int y = Win32Native.SignedHighWord(lParam);
        return new MacPoint(x / _dpiScale, y / _dpiScale);
    }

    private void EnsureMouseTracking(IntPtr hWnd)
    {
        if (_trackingMouse)
            return;

        var tme = new Win32Native.TRACKMOUSEEVENT
        {
            cbSize = (uint)Marshal.SizeOf<Win32Native.TRACKMOUSEEVENT>(),
            dwFlags = Win32Native.TME_LEAVE,
            hwndTrack = hWnd,
            dwHoverTime = 0
        };
        if (Win32Native.TrackMouseEvent(ref tme))
            _trackingMouse = true;
    }

    private void EnsureNcMouseTracking(IntPtr hWnd)
    {
        if (_trackingNcMouse)
            return;

        var tme = new Win32Native.TRACKMOUSEEVENT
        {
            cbSize = (uint)Marshal.SizeOf<Win32Native.TRACKMOUSEEVENT>(),
            dwFlags = Win32Native.TME_LEAVE | Win32Native.TME_NONCLIENT,
            hwndTrack = hWnd,
            dwHoverTime = 0
        };
        if (Win32Native.TrackMouseEvent(ref tme))
            _trackingNcMouse = true;
    }

    private void ApplyWin32ImePosition(bool force = false)
    {
        // Re-entrancy guard: imm32.dll synchronously dispatches WM_IME_NOTIFY during
        // ImmSetCompositionWindow / ImmSetCandidateWindow / ImmSetCompositionFontW; never re-enter on the same stack.
        if (_isApplyingImePosition || _disposed || _hwnd == IntPtr.Zero || !_hasImeCaretRect)
            return;

        float scale = NormalizeDpiScale(_dpiScale);
        Win32Native.RECT phys = Win32ImeHelper.ComputePhysicalCaretRect(_imeCaretRectDip, scale);
        if (!force &&
            _hasLastAppliedImeRect &&
            Math.Abs(_lastAppliedImeDpiScale - scale) < 0.001f &&
            _lastAppliedImeRect.Left == phys.Left &&
            _lastAppliedImeRect.Top == phys.Top &&
            _lastAppliedImeRect.Right == phys.Right &&
            _lastAppliedImeRect.Bottom == phys.Bottom)
        {
            return;
        }

        _isApplyingImePosition = true;
        try
        {
            IntPtr hImc = Win32Native.ImmGetContext(_hwnd);
            if (hImc == IntPtr.Zero)
                return;

            try
            {
                var compForm = new Win32Native.COMPOSITIONFORM
                {
                    dwStyle = Win32Native.CFS_POINT,
                    ptCurrentPos = new Win32Native.POINT { X = phys.Left, Y = phys.Top },
                    rcArea = phys
                };
                Win32Native.ImmSetCompositionWindow(hImc, ref compForm);

                var candForm = new Win32Native.CANDIDATEFORM
                {
                    dwIndex = 0,
                    dwStyle = Win32Native.CFS_EXCLUDE,
                    ptCurrentPos = new Win32Native.POINT { X = phys.Left, Y = phys.Bottom },
                    rcArea = phys
                };
                if (!Win32Native.ImmSetCandidateWindow(hImc, ref candForm))
                {
                    candForm.dwStyle = Win32Native.CFS_CANDIDATEPOS;
                    Win32Native.ImmSetCandidateWindow(hImc, ref candForm);
                }

                int fontHeightPx = MathHelper.Clamp(
                    phys.Height > 4 ? phys.Height : (int)Math.Round(14f * scale),
                    8,
                    128);
                var logFont = new Win32Native.LOGFONTW
                {
                    lfHeight = -fontHeightPx,
                    lfWeight = LogFontWeightNormal,
                    lfCharSet = LogFontDefaultCharSet,
                    lfQuality = LogFontClearTypeQuality,
                    lfFaceName = "Segoe UI"
                };
                Win32Native.ImmSetCompositionFontW(hImc, ref logFont);

                _lastAppliedImeRect = phys;
                _lastAppliedImeDpiScale = scale;
                _hasLastAppliedImeRect = true;
            }
            finally
            {
                Win32Native.ImmReleaseContext(_hwnd, hImc);
            }
        }
        catch
        {
            // Ignore when IME / imm32 is disabled or unavailable.
        }
        finally
        {
            _isApplyingImePosition = false;
        }
    }

    private bool HandleImeRequest(IntPtr hWnd, IntPtr wParam, IntPtr lParam, out IntPtr result)
    {
        result = IntPtr.Zero;
        int requestCmd = unchecked((int)wParam.ToInt64());
        if (requestCmd != Win32Native.IMR_QUERYCHARPOSITION || lParam == IntPtr.Zero)
            return false;

        try
        {
            var charPos = Marshal.PtrToStructure<Win32Native.IMECHARPOSITION>(lParam);
            if (charPos.dwSize == 0u)
                charPos.dwSize = (uint)Marshal.SizeOf<Win32Native.IMECHARPOSITION>();

            float scale = NormalizeDpiScale(_dpiScale);
            Win32Native.RECT caretClient = Win32ImeHelper.ComputePhysicalCaretRect(_imeCaretRectDip, scale);

            var screenPt = new Win32Native.POINT
            {
                X = caretClient.Left,
                Y = caretClient.Top
            };
            Win32Native.ClientToScreen(hWnd, ref screenPt);

            int lineHeightPx = Math.Max(
                1,
                caretClient.Height > 1 ? caretClient.Height : (int)Math.Round(18f * scale));

            Win32Native.RECT docScreenRect;
            if (Win32Native.GetClientRect(hWnd, out Win32Native.RECT clientRc))
            {
                var docTopLeft = new Win32Native.POINT { X = clientRc.Left, Y = clientRc.Top };
                var docBottomRight = new Win32Native.POINT { X = clientRc.Right, Y = clientRc.Bottom };
                Win32Native.ClientToScreen(hWnd, ref docTopLeft);
                Win32Native.ClientToScreen(hWnd, ref docBottomRight);
                docScreenRect = new Win32Native.RECT
                {
                    Left = docTopLeft.X,
                    Top = docTopLeft.Y,
                    Right = Math.Max(docTopLeft.X, docBottomRight.X),
                    Bottom = Math.Max(docTopLeft.Y, docBottomRight.Y)
                };
            }
            else
            {
                docScreenRect = new Win32Native.RECT
                {
                    Left = screenPt.X,
                    Top = screenPt.Y,
                    Right = screenPt.X + Math.Max(1, _pixelWidth),
                    Bottom = screenPt.Y + Math.Max(lineHeightPx, _pixelHeight)
                };
            }

            charPos.pt = screenPt;
            charPos.cLineHeight = (uint)lineHeightPx;
            charPos.rcDocument = docScreenRect;
            Marshal.StructureToPtr<Win32Native.IMECHARPOSITION>(charPos, lParam, false);
            result = new IntPtr(1);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void CancelActiveImeCompositionOnFocusLoss(IntPtr hWnd)
    {
        if (!_imeCompositionActive)
            return;

        try
        {
            IntPtr hImc = Win32Native.ImmGetContext(hWnd);
            if (hImc != IntPtr.Zero)
            {
                try
                {
                    Win32Native.ImmNotifyIME(
                        hImc,
                        Win32Native.NI_COMPOSITIONSTR,
                        Win32Native.CPS_CANCEL,
                        0);
                }
                finally
                {
                    Win32Native.ImmReleaseContext(hWnd, hImc);
                }
            }
        }
        catch
        {
            // Ignore when IME / imm32 is disabled or unavailable.
        }

        if (_imeCompositionActive)
        {
            _imeCompositionActive = false;
            ImeComposition?.Invoke(new MacImeCompositionEventArgs(string.Empty, 0, isActive: false, isCommitted: false));
        }
    }

    private bool HandleImeComposition(IntPtr hWnd, IntPtr lParam)
    {
        long flags = lParam.ToInt64();
        if (flags == 0)
        {
            _imeCompositionActive = false;
            ImeComposition?.Invoke(new MacImeCompositionEventArgs(string.Empty, 0, isActive: false, isCommitted: false));
            return true;
        }

        bool handledResult = false;
        bool handledComp = false;

        try
        {
            IntPtr hImc = Win32Native.ImmGetContext(hWnd);
            if (hImc == IntPtr.Zero)
                return false;

            try
            {
                if ((flags & Win32Native.GCS_RESULTSTR) != 0)
                {
                    string resultText = ReadImeCompositionString(hImc, Win32Native.GCS_RESULTSTR);
                    handledResult = true;
                    if ((flags & Win32Native.GCS_COMPSTR) == 0)
                        _imeCompositionActive = false;
                    if (!string.IsNullOrEmpty(resultText))
                    {
                        var committedArgs = new MacImeCompositionEventArgs(
                            resultText,
                            resultText.Length,
                            isActive: false,
                            isCommitted: true);
                        ImeComposition?.Invoke(committedArgs);
                        if (!committedArgs.Handled)
                            TextInput?.Invoke(new MacTextInputEventArgs(resultText));
                    }
                }

                bool hasCompFlags = (flags & Win32Native.GCS_COMPSTR) != 0 ||
                                    (!handledResult && (flags & (Win32Native.GCS_COMPATTR | Win32Native.GCS_COMPCLAUSE)) != 0);
                if (hasCompFlags)
                {
                    string compText = ReadImeCompositionString(hImc, Win32Native.GCS_COMPSTR);
                    int cursorPos = compText.Length;
                    if ((flags & Win32Native.GCS_CURSORPOS) != 0)
                    {
                        int rawCursor = Win32Native.ImmGetCompositionStringW(hImc, Win32Native.GCS_CURSORPOS, null, 0);
                        if (rawCursor >= 0)
                            cursorPos = Math.Min(rawCursor, compText.Length);
                    }

                    byte[]? compAttr = compText.Length > 0
                        ? ReadImeCompositionBytes(hImc, Win32Native.GCS_COMPATTR)
                        : null;
                    int[]? compClause = compText.Length > 0
                        ? ReadImeCompositionClauses(hImc)
                        : null;
                    IReadOnlyList<MacImeClauseSpan> clauses = ParseImeCompositionClauses(compText, compAttr, compClause);

                    handledComp = true;
                    _imeCompositionActive = compText.Length > 0;
                    ImeComposition?.Invoke(new MacImeCompositionEventArgs(
                        compText,
                        cursorPos,
                        isActive: compText.Length > 0,
                        isCommitted: false)
                    {
                        Clauses = clauses
                    });
                }
            }
            finally
            {
                Win32Native.ImmReleaseContext(hWnd, hImc);
            }

            if (handledComp)
                ApplyWin32ImePosition(force: true);
        }
        catch
        {
            // Ignore transient imm32 query failures.
        }

        return handledResult || handledComp;
    }

    private static string ReadImeCompositionString(IntPtr hImc, uint index)
    {
        int byteCount = Win32Native.ImmGetCompositionStringW(hImc, index, null, 0);
        if (byteCount <= 0)
            return string.Empty;

        byte[] buffer = new byte[byteCount];
        int copied = Win32Native.ImmGetCompositionStringW(hImc, index, buffer, (uint)byteCount);
        if (copied <= 0)
            return string.Empty;

        int validBytes = Math.Min(copied, buffer.Length) & ~1;
        return validBytes > 0 ? Encoding.Unicode.GetString(buffer, 0, validBytes) : string.Empty;
    }

    private static byte[]? ReadImeCompositionBytes(IntPtr hImc, uint index)
    {
        int byteCount = Win32Native.ImmGetCompositionStringW(hImc, index, null, 0);
        if (byteCount <= 0)
            return null;

        byte[] buffer = new byte[byteCount];
        int copied = Win32Native.ImmGetCompositionStringW(hImc, index, buffer, (uint)byteCount);
        if (copied <= 0)
            return null;

        int validBytes = Math.Min(copied, buffer.Length);
        if (validBytes == buffer.Length)
            return buffer;

        byte[] trimmed = new byte[validBytes];
        Buffer.BlockCopy(buffer, 0, trimmed, 0, validBytes);
        return trimmed;
    }

    private static int[]? ReadImeCompositionClauses(IntPtr hImc)
    {
        byte[]? raw = ReadImeCompositionBytes(hImc, Win32Native.GCS_COMPCLAUSE);
        if (raw == null || raw.Length < sizeof(int) * 2)
            return null;

        int count = raw.Length / sizeof(int);
        int[] clauses = new int[count];
        for (int i = 0; i < count; i++)
        {
            int offset = i * sizeof(int);
            clauses[i] = raw[offset] |
                         (raw[offset + 1] << 8) |
                         (raw[offset + 2] << 16) |
                         (raw[offset + 3] << 24);
        }

        return clauses;
    }

    private bool TryPlayAnimatedMinimize()
    {
        if (_minimizeEffect == MacWindowMinimizeEffect.None ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled ||
            _isPlayingTransition ||
            !_isShown ||
            _disposed ||
            _isClosed ||
            _hwnd == IntPtr.Zero ||
            _windowState == MacWindowState.Minimized ||
            Win32Native.IsIconic(_hwnd))
        {
            return false;
        }

        if (!Win32Native.TryGetVisibleWindowScreenRect(_hwnd, _windowOptions.BorderlessCustomChrome, out MacRect windowScreenRect) ||
            windowScreenRect.Width <= 0f ||
            windowScreenRect.Height <= 0f)
        {
            return false;
        }

        SKImage? snapshot = CaptureWindowSnapshot();
        if (snapshot == null)
            return false;

        ReplaceMinimizedSnapshot(snapshot);
        _preMinimizeScreenRect = windowScreenRect;
        _wasMaximizedBeforeMinimize = Win32Native.IsZoomed(_hwnd);

        Win32Native.QueryTaskbarEdgeAndTarget(
            _hwnd,
            windowScreenRect,
            _preMinimizeTaskbarRect,
            _preMinimizeDockEdge,
            out MacDockEdge edge,
            out MacRect dockTargetRect);
        _preMinimizeTaskbarRect = dockTargetRect;
        _preMinimizeDockEdge = edge;

        _isPlayingTransition = true;
        bool minimizedRealWindow = false;
        try
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, true);
            Win32GenieAnimator.PlayMinimize(
                snapshot,
                windowScreenRect,
                dockTargetRect,
                edge,
                _minimizeEffect,
                _minimizeEffectDurationMs,
                onFirstFrameShown: () =>
                {
                    if (!_disposed && _hwnd != IntPtr.Zero)
                    {
                        Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWMINNOACTIVE);
                        minimizedRealWindow = true;
                    }
                },
                meshCols: _meshColumns,
                meshRows: _meshRows,
                sourceHwnd: _hwnd);

            if (!minimizedRealWindow && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWMINNOACTIVE);
            }
        }
        finally
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, false);
            _isPlayingTransition = false;
        }

        return true;
    }

    private bool TryPlayAnimatedRestore()
    {
        if (_minimizeEffect == MacWindowMinimizeEffect.None ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled ||
            _isPlayingTransition ||
            _disposed ||
            _isClosed ||
            _hwnd == IntPtr.Zero ||
            (_windowState != MacWindowState.Minimized && !Win32Native.IsIconic(_hwnd)) ||
            _minimizedSnapshot == null ||
            _preMinimizeScreenRect.Width <= 0f ||
            _preMinimizeScreenRect.Height <= 0f)
        {
            return false;
        }

        Win32Native.QueryTaskbarEdgeAndTarget(
            _hwnd,
            _preMinimizeScreenRect,
            _preMinimizeTaskbarRect,
            _preMinimizeDockEdge,
            out MacDockEdge edge,
            out MacRect dockTargetRect);

        int restoreShowCmd = _wasMaximizedBeforeMinimize
            ? Win32Native.SW_SHOWMAXIMIZED
            : Win32Native.SW_RESTORE;

        _isPlayingTransition = true;
        bool restoredRealWindow = false;
        try
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, true);
            Win32GenieAnimator.PlayRestore(
                _minimizedSnapshot,
                _preMinimizeScreenRect,
                dockTargetRect,
                edge,
                _minimizeEffect,
                _minimizeEffectDurationMs,
                onCompleted: () =>
                {
                    if (!_disposed && _hwnd != IntPtr.Zero)
                    {
                        bool cloaked = Win32Native.TrySetWindowCloaked(_hwnd, true);
                        try
                        {
                            Win32Native.ShowWindow(_hwnd, restoreShowCmd);
                            Win32Native.SetForegroundWindow(_hwnd);
                            restoredRealWindow = true;
                            RenderNow();
                        }
                        finally
                        {
                            if (cloaked && _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd))
                                Win32Native.TrySetWindowCloaked(_hwnd, false);
                        }
                    }
                },
                meshCols: _meshColumns,
                meshRows: _meshRows,
                sourceHwnd: _hwnd);

            if (!restoredRealWindow && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(_hwnd, restoreShowCmd);
                Win32Native.SetForegroundWindow(_hwnd);
            }
        }
        finally
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, false);
            _isPlayingTransition = false;
            _wasMaximizedBeforeMinimize = false;
            ReplaceMinimizedSnapshot(null);
            Invalidate();
        }

        return true;
    }

    private bool TryPlayAnimatedMaximizeToggle(bool targetMaximized)
    {
        if (!_windowOptions.Resizable ||
            _maximizeEffect == MacWindowMaximizeEffect.None ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled ||
            _isPlayingTransition ||
            !_isShown ||
            _disposed ||
            _isClosed ||
            _hwnd == IntPtr.Zero ||
            _windowState == MacWindowState.Minimized ||
            Win32Native.IsIconic(_hwnd))
        {
            return false;
        }

        if (targetMaximized == Win32Native.IsZoomed(_hwnd))
            return false;

        if (!Win32Native.TryGetVisibleWindowScreenRect(_hwnd, _windowOptions.BorderlessCustomChrome, out MacRect fromRect) ||
            fromRect.Width <= 0f ||
            fromRect.Height <= 0f)
        {
            return false;
        }

        MacRect toRect;

        if (targetMaximized)
        {
            _preMaximizeScreenRect = fromRect;
            if (!TryGetMonitorWorkAreaRect(_hwnd, out toRect) ||
                toRect.Width <= 0f ||
                toRect.Height <= 0f)
            {
                return false;
            }
        }
        else
        {
            if (_preMaximizeScreenRect.Width > 0f && _preMaximizeScreenRect.Height > 0f)
            {
                toRect = _preMaximizeScreenRect;
            }
            else
            {
                TryGetMonitorWorkAreaRect(_hwnd, out MacRect workRect);
                toRect = ComputeFallbackNormalScreenRect(workRect);
            }

            if (toRect.Width <= 0f || toRect.Height <= 0f)
                return false;
        }

        using SKImage? fromSnap = CaptureWindowSnapshot();
        if (fromSnap == null)
            return false;

        using SKImage? toSnap = CaptureWindowSnapshotAtSize(
            (int)Math.Round(toRect.Width),
            (int)Math.Round(toRect.Height),
            roundedCorners: !targetMaximized);

        _isPlayingTransition = true;
        bool cloakedForTransition = false;
        bool hiddenForTransition = false;

        try
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, true);
            Win32GenieAnimator.PlayMaximizeTransition(
                fromSnap,
                toSnap,
                fromRect,
                toRect,
                _maximizeEffect,
                _maximizeEffectDurationMs,
                isMaximizing: targetMaximized,
                normalCornerRadius: 10f * _dpiScale,
                onFirstFrameShown: () =>
                {
                    if (!_disposed && _hwnd != IntPtr.Zero)
                    {
                        if (Win32Native.TrySetWindowCloaked(_hwnd, true))
                        {
                            cloakedForTransition = true;
                        }
                        else
                        {
                            Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
                            hiddenForTransition = true;
                        }
                    }
                },
                onCompleted: () =>
                {
                    if (!_disposed && _hwnd != IntPtr.Zero)
                    {
                        Win32Native.ShowWindow(
                            _hwnd,
                            targetMaximized ? Win32Native.SW_SHOWMAXIMIZED : Win32Native.SW_RESTORE);
                        UpdateClientMetrics();
                        if (!_presenterDisposed)
                            _presenter?.Resize(_pixelWidth, _pixelHeight);
                        Resized?.Invoke(ClientSize);
                        RenderNow();

                        if (cloakedForTransition)
                        {
                            Win32Native.TrySetWindowCloaked(_hwnd, false);
                            cloakedForTransition = false;
                        }

                        if (hiddenForTransition)
                        {
                            Win32Native.SetForegroundWindow(_hwnd);
                            hiddenForTransition = false;
                        }
                    }
                },
                sourceHwnd: _hwnd);
        }
        finally
        {
            if ((cloakedForTransition || hiddenForTransition) && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(
                    _hwnd,
                    targetMaximized ? Win32Native.SW_SHOWMAXIMIZED : Win32Native.SW_RESTORE);
                UpdateClientMetrics();
                if (!_presenterDisposed)
                    _presenter?.Resize(_pixelWidth, _pixelHeight);
                Resized?.Invoke(ClientSize);
                RenderNow();

                if (cloakedForTransition && Win32Native.IsWindow(_hwnd))
                    Win32Native.TrySetWindowCloaked(_hwnd, false);
                if (hiddenForTransition)
                    Win32Native.SetForegroundWindow(_hwnd);
            }
            else if (cloakedForTransition && _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd))
            {
                Win32Native.TrySetWindowCloaked(_hwnd, false);
            }

            if (_hwnd != IntPtr.Zero)
                Win32Native.SetDwmTransitionsDisabled(_hwnd, false);
            _isPlayingTransition = false;
            Invalidate();
        }

        return true;
    }

    private static bool TryGetMonitorWorkAreaRect(IntPtr hwnd, out MacRect workRect)
    {
        workRect = MacRect.Empty;
        if (hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return false;

        try
        {
            IntPtr monitor = Win32Native.MonitorFromWindow(hwnd, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                return false;

            var monitorInfo = new Win32Native.MONITORINFO
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFO>()
            };

            if (Win32Native.GetMonitorInfoW(monitor, ref monitorInfo) &&
                monitorInfo.rcWork.Width > 0 &&
                monitorInfo.rcWork.Height > 0)
            {
                Win32Native.RECT effectiveWork = AdjustMaximizedRectForAutoHideTaskbar(monitorInfo.rcMonitor, monitorInfo.rcWork);
                workRect = new MacRect(
                    effectiveWork.Left,
                    effectiveWork.Top,
                    effectiveWork.Width,
                    effectiveWork.Height);
                return true;
            }
        }
        catch
        {
            // Ignore monitor query failures on headless sessions.
        }

        return false;
    }

    private MacRect ComputeFallbackNormalScreenRect(MacRect referenceArea)
    {
        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        float w = Math.Max(160f, (float)Math.Round(_windowOptions.Width * scale));
        float h = Math.Max(120f, (float)Math.Round(_windowOptions.Height * scale));

        if (referenceArea.Width > 0f && referenceArea.Height > 0f)
        {
            w = Math.Min(w, referenceArea.Width);
            h = Math.Min(h, referenceArea.Height);
            float x = referenceArea.X + (referenceArea.Width - w) * 0.5f;
            float y = referenceArea.Y + (referenceArea.Height - h) * 0.5f;
            return new MacRect((float)Math.Round(x), (float)Math.Round(y), w, h);
        }

        int screenW = Win32Native.GetSystemMetrics(Win32Native.SM_CXSCREEN);
        int screenH = Win32Native.GetSystemMetrics(Win32Native.SM_CYSCREEN);
        if (screenW <= 0) screenW = 1920;
        if (screenH <= 0) screenH = 1080;

        float sx = Math.Max(0f, (screenW - w) * 0.5f);
        float sy = Math.Max(0f, (screenH - h) * 0.5f);
        return new MacRect((float)Math.Round(sx), (float)Math.Round(sy), w, h);
    }

    private void ReplaceMinimizedSnapshot(SKImage? nextSnapshot)
    {
        if (ReferenceEquals(_minimizedSnapshot, nextSnapshot))
            return;

        _minimizedSnapshot?.Dispose();
        _minimizedSnapshot = nextSnapshot;
    }

    private void HandleDropFiles(IntPtr hDrop)
    {
        if (hDrop == IntPtr.Zero)
            return;

        try
        {
            MacPoint dipPos = MacPoint.Zero;
            if (Win32Native.DragQueryPoint(hDrop, out Win32Native.POINT pt))
                dipPos = new MacPoint(pt.X / _dpiScale, pt.Y / _dpiScale);

            uint fileCount = Win32Native.DragQueryFileW(hDrop, 0xFFFFFFFFu, null, 0);
            if (fileCount == 0)
                return;

            uint safeCount = Math.Min(fileCount, 4096u);
            var files = new List<string>((int)safeCount);
            for (uint i = 0; i < safeCount; i++)
            {
                uint charLen = Win32Native.DragQueryFileW(hDrop, i, null, 0);
                if (charLen == 0)
                    continue;

                char[] buffer = new char[charLen + 1];
                uint copied = Win32Native.DragQueryFileW(hDrop, i, buffer, (uint)buffer.Length);
                if (copied > 0)
                    files.Add(new string(buffer, 0, (int)copied));
            }

            if (files.Count > 0)
            {
                FilesDropped?.Invoke(new MacFileDropEventArgs(dipPos, files, Win32Native.GetCurrentKeyModifiers()));
            }
        }
        catch
        {
            // Ignore transient shell drag-and-drop query failures.
        }
        finally
        {
            try
            {
                Win32Native.DragFinish(hDrop);
            }
            catch
            {
                // Ignore cleanup errors.
            }
        }
    }

    private static SKBitmap? DecodeIconBitmap(MacImageSource icon)
    {
        if (icon.IsRawBgra && icon.BgraPixels != null && icon.PixelWidth > 0 && icon.PixelHeight > 0)
        {
            var info = new SKImageInfo(icon.PixelWidth, icon.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            var bitmap = new SKBitmap(info);
            int expectedBytes = Math.Min(icon.BgraPixels.Length, info.BytesSize);
            if (expectedBytes > 0)
                Marshal.Copy(icon.BgraPixels, 0, bitmap.GetPixels(), expectedBytes);
            return bitmap;
        }

        if (icon.IsEncoded && icon.EncodedBytes != null && icon.EncodedBytes.Length > 0)
            return SKBitmap.Decode(icon.EncodedBytes);

        return null;
    }

    private static unsafe IntPtr CreateHIconFromBitmap(SKBitmap source, int width, int height)
    {
        // Skia can only rasterize into Premul/Opaque targets (drawing into an Unpremul bitmap produces a blank canvas).
        var premulInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(premulInfo);
        if (surface == null)
            return IntPtr.Zero;

        using (SKImage sourceImage = SKImage.FromBitmap(source))
        {
            SKCanvas canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(
                sourceImage,
                new SKRect(0f, 0f, width, height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            canvas.Flush();
        }

        surface.Flush();

        IntPtr hColor = IntPtr.Zero;
        IntPtr hMask = IntPtr.Zero;

        try
        {
            int rowBytes = checked(width * 4);
            var bmi = new Win32Native.BITMAPINFO
            {
                bmiHeader = new Win32Native.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<Win32Native.BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Native.BI_RGB,
                    biSizeImage = unchecked((uint)(rowBytes * height))
                }
            };

            hColor = Win32Native.CreateDIBSection(
                IntPtr.Zero,
                ref bmi,
                Win32Native.DIB_RGB_COLORS,
                out IntPtr dibBits,
                IntPtr.Zero,
                0);

            if (hColor == IntPtr.Zero || dibBits == IntPtr.Zero)
                return IntPtr.Zero;

            // Convert scaled Premul pixels to straight (Unpremul) 32bpp BGRA directly into the DIB section
            // expected by Windows CreateIconIndirect, falling back to Premul if conversion is unavailable.
            var unpremulInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            if (!surface.ReadPixels(unpremulInfo, dibBits, rowBytes, 0, 0) &&
                !surface.ReadPixels(premulInfo, dibBits, rowBytes, 0, 0))
            {
                return IntPtr.Zero;
            }

            // Provide a strictly zero-initialized 1bpp AND mask (16-bit word-aligned scanlines per Win32 CreateBitmap)
            // instead of IntPtr.Zero so uninitialized kernel memory never punches holes in the icon.
            int maskStrideBytes = ((width + 15) / 16) * 2;
            byte[] maskBytes = new byte[checked(maskStrideBytes * height)];
            fixed (byte* maskPtr = maskBytes)
            {
                hMask = Win32Native.CreateBitmap(width, height, 1, 1, (IntPtr)maskPtr);
            }

            if (hMask == IntPtr.Zero)
                return IntPtr.Zero;

            var iconInfo = new Win32Native.ICONINFO
            {
                fIcon = true,
                xHotspot = 0,
                yHotspot = 0,
                hbmMask = hMask,
                hbmColor = hColor
            };

            return Win32Native.CreateIconIndirect(ref iconInfo);
        }
        finally
        {
            if (hColor != IntPtr.Zero)
                Win32Native.DeleteObject(hColor);
            if (hMask != IntPtr.Zero)
                Win32Native.DeleteObject(hMask);
        }
    }

    private void DestroyOwnedIcons()
    {
        DestroyOwnedWindowIcons();
        DestroyOwnedOverlayIcon();
    }

    private void DestroyOwnedWindowIcons()
    {
        if (_bigIconHandle != IntPtr.Zero)
        {
            IntPtr hBig = _bigIconHandle;
            _bigIconHandle = IntPtr.Zero;
            Win32Native.DestroyIcon(hBig);
        }

        if (_smallIconHandle != IntPtr.Zero)
        {
            IntPtr hSmall = _smallIconHandle;
            _smallIconHandle = IntPtr.Zero;
            Win32Native.DestroyIcon(hSmall);
        }
    }

    private void DestroyOwnedOverlayIcon()
    {
        if (_overlayIconHandle != IntPtr.Zero)
        {
            IntPtr hOverlay = _overlayIconHandle;
            _overlayIconHandle = IntPtr.Zero;
            Win32Native.DestroyIcon(hOverlay);
        }
    }

    private IntPtr EnsureTaskbarList3()
    {
        if (_taskbarList3Ptr != IntPtr.Zero)
            return _taskbarList3Ptr;

        if (_taskbarList3InitAttempted)
            return IntPtr.Zero;

        _taskbarList3InitAttempted = true;

        Guid clsid = ClsidTaskbarList;
        Guid iid = IidTaskbarList3;
        int hr = Win32Native.CoCreateInstance(ref clsid, IntPtr.Zero, Win32Native.CLSCTX_INPROC_SERVER, ref iid, out IntPtr ppv);

        if (hr == CoENotInitialized)
        {
            int initHr = Win32Native.CoInitializeEx(IntPtr.Zero, Win32Native.COINIT_APARTMENTTHREADED);
            if (initHr == 0 || initHr == 1)
                _comInitializedForTaskbar = true;

            hr = Win32Native.CoCreateInstance(ref clsid, IntPtr.Zero, Win32Native.CLSCTX_INPROC_SERVER, ref iid, out ppv);
        }

        if (hr < 0 || ppv == IntPtr.Zero)
            return IntPtr.Zero;

        int initResult = InvokeTaskbarHrInit(ppv);
        if (initResult < 0)
        {
            InvokeComRelease(ppv);
            return IntPtr.Zero;
        }

        _taskbarList3Ptr = ppv;
        return _taskbarList3Ptr;
    }

    private void ReleaseTaskbarList3PointerOnly()
    {
        if (Environment.CurrentManagedThreadId != _uiThreadId)
            return;

        if (_taskbarList3Ptr != IntPtr.Zero)
        {
            IntPtr ptr = _taskbarList3Ptr;
            _taskbarList3Ptr = IntPtr.Zero;
            try
            {
                InvokeComRelease(ptr);
            }
            catch
            {
                // Ignore COM release errors during shutdown or Explorer restart.
            }
        }
    }

    private void ReleaseTaskbarList3()
    {
        if (Environment.CurrentManagedThreadId != _uiThreadId)
            return;

        ReleaseTaskbarList3PointerOnly();

        if (_comInitializedForTaskbar)
        {
            _comInitializedForTaskbar = false;
            try
            {
                Win32Native.CoUninitialize();
            }
            catch
            {
                // Ignore COM teardown errors during shutdown.
            }
        }
    }

#if NET8_0_OR_GREATER
    private static unsafe uint InvokeComRelease(IntPtr comPtr)
    {
        IntPtr* vtable = *(IntPtr**)comPtr;
        if (vtable == null || vtable[2] == IntPtr.Zero)
            return 0u;

        return ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtable[2])(comPtr);
    }

    private static unsafe int InvokeTaskbarHrInit(IntPtr comPtr)
    {
        IntPtr* vtable = *(IntPtr**)comPtr;
        if (vtable == null || vtable[3] == IntPtr.Zero)
            return Win32Native.E_POINTER;

        return ((delegate* unmanaged[Stdcall]<IntPtr, int>)vtable[3])(comPtr);
    }

    private static unsafe int InvokeTaskbarSetProgressValue(IntPtr comPtr, IntPtr hwnd, ulong completed, ulong total)
    {
        IntPtr* vtable = *(IntPtr**)comPtr;
        if (vtable == null || vtable[9] == IntPtr.Zero)
            return Win32Native.E_POINTER;

        return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, ulong, ulong, int>)vtable[9])(comPtr, hwnd, completed, total);
    }

    private static unsafe int InvokeTaskbarSetProgressState(IntPtr comPtr, IntPtr hwnd, uint tbpFlags)
    {
        IntPtr* vtable = *(IntPtr**)comPtr;
        if (vtable == null || vtable[10] == IntPtr.Zero)
            return Win32Native.E_POINTER;

        return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int>)vtable[10])(comPtr, hwnd, tbpFlags);
    }

    private static unsafe int InvokeTaskbarSetOverlayIcon(IntPtr comPtr, IntPtr hwnd, IntPtr hIcon, string? description)
    {
        IntPtr* vtable = *(IntPtr**)comPtr;
        if (vtable == null || vtable[18] == IntPtr.Zero)
            return Win32Native.E_POINTER;

        fixed (char* descPtr = description)
        {
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, char*, int>)vtable[18])(
                comPtr,
                hwnd,
                hIcon,
                descPtr);
        }
    }
#else
    private static uint InvokeComRelease(IntPtr comPtr) =>
        GetComVtableDelegate<ComReleaseDelegate>(comPtr, 2)(comPtr);

    private static int InvokeTaskbarHrInit(IntPtr comPtr) =>
        GetComVtableDelegate<TaskbarHrInitDelegate>(comPtr, 3)(comPtr);

    private static int InvokeTaskbarSetProgressValue(IntPtr comPtr, IntPtr hwnd, ulong completed, ulong total) =>
        GetComVtableDelegate<TaskbarSetProgressValueDelegate>(comPtr, 9)(comPtr, hwnd, completed, total);

    private static int InvokeTaskbarSetProgressState(IntPtr comPtr, IntPtr hwnd, uint tbpFlags) =>
        GetComVtableDelegate<TaskbarSetProgressStateDelegate>(comPtr, 10)(comPtr, hwnd, tbpFlags);

    private static int InvokeTaskbarSetOverlayIcon(IntPtr comPtr, IntPtr hwnd, IntPtr hIcon, string? description) =>
        GetComVtableDelegate<TaskbarSetOverlayIconDelegate>(comPtr, 18)(comPtr, hwnd, hIcon, description);

    private static T GetComVtableDelegate<T>(IntPtr comPtr, int slotIndex) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comPtr);
        IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slotIndex * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
    }
#endif

    private static uint RegisterTaskbarButtonCreatedMessage()
    {
        if (!PlatformInfo.IsWindows)
            return 0u;

        try
        {
            return Win32Native.RegisterWindowMessageW("TaskbarButtonCreated");
        }
        catch
        {
            return 0u;
        }
    }

    private static float QueryWindowDpiScale(IntPtr hwnd)
    {
        if (!PlatformInfo.IsWindows)
            return 1f;

        if (hwnd != IntPtr.Zero)
        {
            try
            {
                uint windowDpi = Win32Native.GetDpiForWindow(hwnd);
                if (windowDpi >= 72u && windowDpi <= 960u)
                    return windowDpi / 96f;
            }
            catch
            {
                // Fall back to Windows 8.1+ GetDpiForMonitor when GetDpiForWindow is unavailable.
            }

            try
            {
                IntPtr hMonitor = Win32Native.MonitorFromWindow(hwnd, Win32Native.MONITOR_DEFAULTTONEAREST);
                uint monitorDpi = Win32Native.TryGetDpiForMonitor(hMonitor);
                if (monitorDpi >= 72u && monitorDpi <= 960u)
                    return monitorDpi / 96f;
            }
            catch
            {
                // Fall through to Win32Native.QueryDpiScaleForWindow (GDI LOGPIXELSX fallback).
            }
        }

        return Win32Native.QueryDpiScaleForWindow(hwnd);
    }

    private static int GetSystemWheelScrollLines()
    {
        int cached = Volatile.Read(ref s_cachedWheelScrollLines);
        if (cached != int.MinValue)
            return cached;

        int resolved = DefaultWheelScrollLines;
        if (PlatformInfo.IsWindows)
        {
            try
            {
                if (Win32Native.SystemParametersInfoW(Win32Native.SPI_GETWHEELSCROLLLINES, 0u, out uint lines, 0u))
                {
                    resolved = lines == WheelPageScroll
                        ? unchecked((int)WheelPageScroll)
                        : (lines == 0u ? DefaultWheelScrollLines : (int)Math.Min(lines, 100u));
                }
            }
            catch
            {
                resolved = DefaultWheelScrollLines;
            }
        }

        Volatile.Write(ref s_cachedWheelScrollLines, resolved);
        return resolved;
    }

    private static int GetSystemWheelScrollChars()
    {
        int cached = Volatile.Read(ref s_cachedWheelScrollChars);
        if (cached != int.MinValue)
            return cached;

        int resolved = DefaultWheelScrollLines;
        if (PlatformInfo.IsWindows)
        {
            try
            {
                if (Win32Native.SystemParametersInfoW(Win32Native.SPI_GETWHEELSCROLLCHARS, 0u, out uint chars, 0u))
                {
                    resolved = chars == WheelPageScroll
                        ? unchecked((int)WheelPageScroll)
                        : (chars == 0u ? DefaultWheelScrollLines : (int)Math.Min(chars, 100u));
                }
            }
            catch
            {
                resolved = DefaultWheelScrollLines;
            }
        }

        Volatile.Write(ref s_cachedWheelScrollChars, resolved);
        return resolved;
    }

    private void ApplyLayeredAndClickThroughStyles()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        bool needsOpacity = _windowOpacity < 0.999f;
        bool needsLayered = needsOpacity || _clickThrough;
        uint ex = unchecked((uint)Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE).ToInt64());
        uint nextEx = ex;

        if (needsLayered)
            nextEx |= Win32Native.WS_EX_LAYERED;
        else
            nextEx &= ~Win32Native.WS_EX_LAYERED;

        if (_clickThrough)
            nextEx |= Win32Native.WS_EX_TRANSPARENT;
        else
            nextEx &= ~Win32Native.WS_EX_TRANSPARENT;

        if (nextEx != ex)
            Win32Native.SetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE, StyleUIntToIntPtr(nextEx));

        if (needsLayered)
        {
            byte alpha = (byte)MathHelper.Clamp((int)Math.Round(_windowOpacity * 255f), 0, 255);
            Win32Native.SetLayeredWindowAttributes(_hwnd, 0, alpha, Win32Native.LWA_ALPHA);
        }
        else if (nextEx != ex)
        {
            Win32Native.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOZORDER |
                Win32Native.SWP_NOACTIVATE | Win32Native.SWP_FRAMECHANGED);
            Invalidate();
        }
    }

    private static float SanitizeOpacity(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return 1f;
        return MathHelper.Clamp(value, 0f, 1f);
    }

    private static float NormalizeDpiScale(float dpiScale) =>
        dpiScale > 0f && !float.IsNaN(dpiScale) && !float.IsInfinity(dpiScale)
            ? dpiScale
            : 1f;

    private static void EnsurePlatformPixelGeometryDetectorRegistered()
    {
        if (PlatformInfo.IsWindows)
            SkiaSurfaceHost.PlatformPixelGeometryDetector ??= DetectWindowsPixelGeometry;
    }

    private static void NotifyInitialDpiScale(float dpiScale)
    {
        float normalized = NormalizeDpiScale(dpiScale);
        float previous = Interlocked.Exchange(ref s_lastNotifiedDpiScale, normalized);
        if (Math.Abs(normalized - previous) >= 0.05f)
        {
            MacConfig.NotifyDpiScaleChanged(previous, normalized);
        }
    }

    private static SKPixelGeometry DetectWindowsPixelGeometry()
    {
        int cached = Volatile.Read(ref s_cachedPixelGeometry);
        if (cached >= 0)
            return (SKPixelGeometry)cached;

        SKPixelGeometry detected = QueryWindowsPixelGeometryCore();
        Volatile.Write(ref s_cachedPixelGeometry, (int)detected);
        return detected;
    }

    private static SKPixelGeometry QueryWindowsPixelGeometryCore()
    {
        if (!PlatformInfo.IsWindows)
            return SKPixelGeometry.Unknown;

        try
        {
            if (!Win32Native.SystemParametersInfoW(SpiGetFontSmoothing, 0u, out uint fontSmoothing, 0u) ||
                fontSmoothing == 0u)
            {
                return SKPixelGeometry.Unknown;
            }

            if (!Win32Native.SystemParametersInfoW(SpiGetFontSmoothingType, 0u, out uint smoothingType, 0u) ||
                smoothingType != FeFontSmoothingClearType)
            {
                return SKPixelGeometry.Unknown;
            }

            if (Win32Native.SystemParametersInfoW(SpiGetFontSmoothingOrientation, 0u, out uint orientation, 0u))
            {
                if (orientation == FeFontSmoothingOrientationBgr)
                    return SKPixelGeometry.BgrHorizontal;

                if (orientation == FeFontSmoothingOrientationRgb)
                    return SKPixelGeometry.RgbHorizontal;
            }

            return SKPixelGeometry.RgbHorizontal;
        }
        catch
        {
            // Never crash on headless sessions, older Windows builds, or restricted environments.
            return SKPixelGeometry.Unknown;
        }
    }

    private static IntPtr StyleUIntToIntPtr(uint value) =>
        IntPtr.Size == 4 ? new IntPtr(unchecked((int)value)) : new IntPtr((long)value);

    private static Win32Native.RECT QueryFullMonitorRect(IntPtr hwnd)
    {
        try
        {
            IntPtr monitor = Win32Native.MonitorFromWindow(hwnd, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                var info = new Win32Native.MONITORINFO
                {
                    cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFO>()
                };
                if (Win32Native.GetMonitorInfoW(monitor, ref info) &&
                    info.rcMonitor.Width > 0 &&
                    info.rcMonitor.Height > 0)
                {
                    return info.rcMonitor;
                }
            }
        }
        catch
        {
            // Fall through to primary screen metrics.
        }

        int screenW = Math.Max(1, Win32Native.GetSystemMetrics(Win32Native.SM_CXSCREEN));
        int screenH = Math.Max(1, Win32Native.GetSystemMetrics(Win32Native.SM_CYSCREEN));
        return new Win32Native.RECT { Left = 0, Top = 0, Right = screenW, Bottom = screenH };
    }

    private void RevokeOleDropTarget()
    {
        Win32OleDropTarget? target = _oleDropTarget;
        if (target == null)
            return;

        _oleDropTarget = null;
        target.Dispose();
    }

    private void HandleOleDragEnter(MacDragEventArgs args)
    {
        OsDragEntered?.Invoke(args);
        if (!args.Handled &&
            args.Effects == MacDragDropEffects.None &&
            FilesDropped != null &&
            args.Data.Files is { Count: > 0 })
        {
            args.Effects = ResolveFallbackFileDropEffect(args.AllowedEffects);
        }
    }

    private void HandleOleDragOver(MacDragEventArgs args)
    {
        OsDragOver?.Invoke(args);
        if (!args.Handled &&
            args.Effects == MacDragDropEffects.None &&
            FilesDropped != null &&
            args.Data.Files is { Count: > 0 })
        {
            args.Effects = ResolveFallbackFileDropEffect(args.AllowedEffects);
        }
    }

    private void HandleOleDragLeave()
    {
        OsDragLeft?.Invoke();
    }

    private void HandleOleDrop(MacDragEventArgs args)
    {
        OsDropped?.Invoke(args);
        if (!args.Handled &&
            FilesDropped != null &&
            args.Data.Files is { Count: > 0 })
        {
            FilesDropped?.Invoke(new MacFileDropEventArgs(args.Position, args.Data.Files, args.Modifiers));
            if (args.Effects == MacDragDropEffects.None)
                args.Effects = ResolveFallbackFileDropEffect(args.AllowedEffects);
        }
    }

    private static MacDragDropEffects ResolveFallbackFileDropEffect(MacDragDropEffects allowed)
    {
        if ((allowed & MacDragDropEffects.Copy) != 0)
            return MacDragDropEffects.Copy;
        if ((allowed & MacDragDropEffects.Move) != 0)
            return MacDragDropEffects.Move;
        if ((allowed & MacDragDropEffects.Link) != 0)
            return MacDragDropEffects.Link;
        return MacDragDropEffects.None;
    }

    private bool IsOwnedPopupHandle(IntPtr candidateHwnd)
    {
        lock (_activePopupsLock)
        {
            for (int i = 0; i < _activePopups.Count; i++)
            {
                if (_activePopups[i].NativeHandle == candidateHwnd)
                    return true;
            }
        }

        return false;
    }

    private void DismissActivePopups()
    {
        Win32OsPopupWindow[] snapshot;
        lock (_activePopupsLock)
        {
            if (_activePopups.Count == 0)
                return;
            snapshot = _activePopups.ToArray();
        }

        for (int i = 0; i < snapshot.Length; i++)
            snapshot[i].RequestDismissFromOwner();
    }

    private void SyncActivePopupsTopMost()
    {
        Win32OsPopupWindow[] snapshot;
        lock (_activePopupsLock)
        {
            if (_activePopups.Count == 0)
                return;
            snapshot = _activePopups.ToArray();
        }

        for (int i = 0; i < snapshot.Length; i++)
            snapshot[i].SyncTopMostWithOwner(forceRaiseIfTopMost: true);
    }

    private void DisposeActivePopups()
    {
        Win32OsPopupWindow[] snapshot;
        lock (_activePopupsLock)
        {
            if (_activePopups.Count == 0)
                return;
            snapshot = _activePopups.ToArray();
            _activePopups.Clear();
        }

        for (int i = 0; i < snapshot.Length; i++)
        {
            try
            {
                snapshot[i].Dispose();
            }
            catch
            {
                // Ignore popup teardown errors during owner destruction.
            }
        }
    }
}

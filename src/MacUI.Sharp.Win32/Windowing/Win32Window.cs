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
}

/// <summary>
/// Native Win32 desktop window implementing borderless macOS-style custom chrome,
/// Per-Monitor V2 DPI scaling, hardware/software presentation, and full pointer/keyboard routing.
/// </summary>
public sealed class Win32Window : IPlatformWindow, IPerformanceWindowCapability, IDirtyRectPresentCapability
{
    private const float DefaultResizeBorderDip = 6f;
    private const int ScMaximize = 0xF030;
    private const int CoENotInitialized = unchecked((int)0x800401F0);
    private static readonly Guid ClsidTaskbarList = new("56FDF344-FD6D-11d0-958A-006097C9A090");
    private static readonly Guid IidTaskbarList3 = new("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ComReleaseDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int TaskbarHrInitDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int TaskbarSetProgressValueDelegate(IntPtr self, IntPtr hwnd, ulong ullCompleted, ulong ullTotal);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int TaskbarSetProgressStateDelegate(IntPtr self, IntPtr hwnd, uint tbpFlags);

    private readonly MacWindowOptions _windowOptions;
    private readonly MacPlatformOptions _platformOptions;
    private readonly string _className;
    private readonly IntPtr _hInstance;
    private readonly Win32Native.WndProcDelegate _wndProcDelegate;
    private readonly ISurfacePresenter _presenter;
    private readonly Stopwatch _clickWatch = Stopwatch.StartNew();

    private IntPtr _hwnd;
    private int _pixelWidth;
    private int _pixelHeight;
    private float _dpiScale = 1f;
    private MacWindowState _windowState = MacWindowState.Normal;
    private bool _isActive = true;
    private string _title;
    private IntPtr _currentCursorHandle;
    private bool _trackingMouse;
    private bool _needsRender = true;
    private bool _isRendering;
    private bool _isCapturingSnapshot;
    private long _lastRenderTimestampTicks;
    private MacPerformanceMode _performanceMode;
    private MacFrameRateLimitMode _frameRateMode;
    private int _targetFps;
    private bool _isShown;
    private bool _isClosed;
    private bool _disposed;
    private bool _inSizeMove;
    private bool _ownerDisabledByModal;
    private char _pendingHighSurrogate;
    private int _pressedButtonMask;
    private MacPointerButton _lastClickButton = MacPointerButton.None;
    private int _lastClickCount;
    private long _lastClickTimeMs;
    private MacPoint _lastClickPos;
    private MacRect _imeCaretRectDip = new(0f, 0f, 1f, 20f);
    private bool _hasImeCaretRect;
    private bool _isApplyingImePosition;
    private bool _hasLastAppliedImeRect;
    private Win32Native.RECT _lastAppliedImeRect;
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
    private IntPtr _taskbarList3Ptr;
    private bool _taskbarList3InitAttempted;
    private bool _comInitializedForTaskbar;
    private Win32AccessibilityProvider? _uiaProvider;

    internal Win32Window(MacWindowOptions windowOptions, MacPlatformOptions platformOptions)
    {
        _windowOptions = windowOptions ?? throw new ArgumentNullException(nameof(windowOptions));
        _platformOptions = platformOptions ?? new MacPlatformOptions();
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
        _className = $"MacUISharpWin32_{Guid.NewGuid():N}";
        _wndProcDelegate = WndProc;
        _currentCursorHandle = Win32Native.LoadCursorW(IntPtr.Zero, new IntPtr(Win32Native.IDC_ARROW));

        RegisterWindowClass();

        uint style = Win32Native.WS_OVERLAPPED | Win32Native.WS_CAPTION | Win32Native.WS_SYSMENU |
                     Win32Native.WS_MINIMIZEBOX | Win32Native.WS_CLIPCHILDREN | Win32Native.WS_CLIPSIBLINGS;

        if (_windowOptions.Resizable)
            style |= Win32Native.WS_THICKFRAME | Win32Native.WS_MAXIMIZEBOX;

        // Estimate initial DPI before creation so initial window size matches physical screen DPI.
        _dpiScale = _platformOptions.EnablePerMonitorDpi ? Win32Native.QueryDpiScaleForWindow(IntPtr.Zero) : 1f;
        int initialW = Math.Max(1, (int)Math.Round(_windowOptions.Width * _dpiScale));
        int initialH = Math.Max(1, (int)Math.Round(_windowOptions.Height * _dpiScale));

        int x = 100;
        int y = 100;
        if (_windowOptions.StartCentered)
        {
            int screenW = Win32Native.GetSystemMetrics(Win32Native.SM_CXSCREEN);
            int screenH = Win32Native.GetSystemMetrics(Win32Native.SM_CYSCREEN);
            x = Math.Max(0, (screenW - initialW) / 2);
            y = Math.Max(0, (screenH - initialH) / 2);
        }

        IntPtr ownerHandle = _windowOptions.OwnerHandle != IntPtr.Zero && Win32Native.IsWindow(_windowOptions.OwnerHandle)
            ? _windowOptions.OwnerHandle
            : IntPtr.Zero;
        uint exStyle = ownerHandle != IntPtr.Zero ? 0u : Win32Native.WS_EX_APPWINDOW;

        _hwnd = Win32Native.CreateWindowExW(
            exStyle,
            _className,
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

        if (_hwnd == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            Win32Native.UnregisterClassW(_className, _hInstance);
            throw new Win32Exception(err, $"CreateWindowExW failed (Win32 error {err}).");
        }

        Clipboard = new Win32Clipboard(_hwnd);
        NativeChildHost = new Win32NativeChildHost(_hwnd);

        try
        {
            Win32Native.DragAcceptFiles(_hwnd, true);
        }
        catch
        {
            // Ignore shell drag-and-drop registration failures in restricted sessions.
        }

        _dpiScale = _platformOptions.EnablePerMonitorDpi ? Win32Native.QueryDpiScaleForWindow(_hwnd) : 1f;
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

        if (_windowOptions.Backdrop != MacWindowBackdropType.None)
            SetBackdrop(_windowOptions.Backdrop);

        if (_windowOptions.Icon != null)
            SetWindowIcon(_windowOptions.Icon);

        UpdateClientMetrics();

        var (presenter, diagnostics) = Win32PresenterFactory.CreatePresenter(
            _hwnd,
            Math.Max(1, _pixelWidth),
            Math.Max(1, _pixelHeight),
            _platformOptions,
            preferDirectComposition: _windowOptions.Backdrop != MacWindowBackdropType.None);

        _presenter = presenter;
        BackendDiagnostics = diagnostics;

        if (_presenter is IRetainedSurfaceCapability retained)
        {
            retained.ApplyPerformanceMode(_performanceMode);
            ApplyResolvedVSync(retained);
        }
    }

    public IntPtr NativeHandle => _hwnd;

    public MacSize ClientSize => new(_pixelWidth / _dpiScale, _pixelHeight / _dpiScale);

    public float DpiScale => _dpiScale;

    public bool SupportsPerPixelTransparency => _backdrop != MacWindowBackdropType.None;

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

    public RenderBackendType ActiveBackend => _presenter.BackendType;

    public string RendererDescription => _presenter.RendererDescription;

    public BackendSelectionResult BackendDiagnostics { get; }

    public IMacClipboard Clipboard { get; }

    public IMacNativeChildHost? NativeChildHost { get; }

    public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

    public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }

    public Func<bool>? HasPendingRenderCallback { get; set; }

    public bool SupportsPreservedBackBuffer =>
        !_isCapturingSnapshot &&
        (_presenter is IRetainedSurfaceCapability cap
            ? cap.SupportsPreservedBackBuffer
            : ActiveBackend == RenderBackendType.Software);

    public bool IsRetainedGpuLayerActive =>
        !_disposed && _presenter is IRetainedSurfaceCapability cap && cap.IsRetainedGpuLayerActive;

    public long GpuResourceCacheBytes =>
        !_disposed && _presenter is IRetainedSurfaceCapability cap ? cap.GpuResourceCacheBytes : 0L;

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
    internal long LastRenderTimestampTicks => _lastRenderTimestampTicks;
    internal bool CanRender => !_disposed && !_isClosed && _isShown && _hwnd != IntPtr.Zero &&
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
        if (_disposed || _isClosed)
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
        if (_disposed || _isClosed)
            return;

        if (_presenter is IRetainedSurfaceCapability cap)
        {
            ApplyResolvedVSync(cap);
        }
    }

    public void PurgeIdleResources()
    {
        if (_disposed || _isClosed)
            return;

        if (_presenter is IRetainedSurfaceCapability cap)
            cap.PurgeIdleResources();
    }

    public void SetFrameDirtyRect(MacRect? dirtyDipRect)
    {
        if (_disposed || _isClosed)
            return;

        if (_presenter is IDirtyRectPresentCapability dirtyPresent)
            dirtyPresent.SetFrameDirtyRect(dirtyDipRect);
    }

    private void ApplyResolvedVSync(IRetainedSurfaceCapability cap)
    {
        int displayHz = Win32Native.QueryPrimaryMonitorRefreshRate();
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
        if (_disposed || _hwnd == IntPtr.Zero)
            return;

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
                        Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
                        hiddenForPreview = true;
                    }
                },
                onCompleted: () =>
                {
                    if (!_disposed && _hwnd != IntPtr.Zero && hiddenForPreview)
                    {
                        Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOW);
                        Win32Native.SetForegroundWindow(_hwnd);
                        hiddenForPreview = false;
                        RenderNow();
                    }
                },
                pauseMs: 120,
                meshCols: _meshColumns,
                meshRows: _meshRows,
                sourceHwnd: _hwnd);
        }
        finally
        {
            if (hiddenForPreview && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOW);
                Win32Native.SetForegroundWindow(_hwnd);
            }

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
        bool hiddenForPreview = false;

        try
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, true);

            Action onFirstFrameShown = () =>
            {
                if (!_disposed && _hwnd != IntPtr.Zero)
                {
                    Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
                    hiddenForPreview = true;
                }
            };

            Action onCompleted = () =>
            {
                if (!_disposed && _hwnd != IntPtr.Zero && hiddenForPreview)
                {
                    Win32Native.ShowWindow(
                        _hwnd,
                        currentlyMaximized ? Win32Native.SW_SHOWMAXIMIZED : Win32Native.SW_SHOW);
                    Win32Native.SetForegroundWindow(_hwnd);
                    hiddenForPreview = false;
                    RenderNow();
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
            if (hiddenForPreview && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(
                    _hwnd,
                    currentlyMaximized ? Win32Native.SW_SHOWMAXIMIZED : Win32Native.SW_SHOW);
                Win32Native.SetForegroundWindow(_hwnd);
                RenderNow();
            }

            Win32Native.SetDwmTransitionsDisabled(_hwnd, false);
            _isPlayingTransition = false;
            Invalidate();
        }
    }

    public void ToggleMaximize()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !_windowOptions.Resizable)
            return;

        bool isMax = Win32Native.IsZoomed(_hwnd);
        if (_maximizeEffect == MacWindowMaximizeEffect.None ||
            MacConfig.ReduceMotion ||
            !MacConfig.AnimationEnabled ||
            _isPlayingTransition ||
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
            Win32Native.ApplyDwmWindowChrome(_hwnd, _isDarkTitleBarHint, _windowOptions.BorderlessCustomChrome, _backdrop);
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
            DestroyOwnedIcons();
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
    /// and updates DWM client frame margins accordingly.
    /// </summary>
    public void SetBackdrop(MacWindowBackdropType backdrop)
    {
        _backdrop = backdrop;
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        Win32Native.ApplyDwmBackdrop(_hwnd, backdrop);
        Invalidate();
    }

    /// <summary>
    /// Updates the Windows shell taskbar button progress state and normalized value (<c>0.0..1.0</c>)
    /// using the <c>ITaskbarList3</c> COM vtable interface. Safely ignored in headless or non-Explorer sessions.
    /// </summary>
    public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0)
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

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

                var setValue = GetComVtableDelegate<TaskbarSetProgressValueDelegate>(taskbarPtr, 9);
                setValue(taskbarPtr, _hwnd, completed, 10000UL);
            }

            var setState = GetComVtableDelegate<TaskbarSetProgressStateDelegate>(taskbarPtr, 10);
            setState(taskbarPtr, _hwnd, tbpFlags);
        }
        catch
        {
            // Ignore COM / Explorer shell errors in headless or minimal Windows sessions.
        }
    }

    internal void RenderNow(bool fromWmPaint = false)
    {
        if (_disposed || _isClosed || !_isShown || _hwnd == IntPtr.Zero)
            return;

        if (_windowState == MacWindowState.Minimized || _pixelWidth <= 0 || _pixelHeight <= 0)
            return;

        _needsRender = false;
        IMacCanvas? canvas = _presenter.BeginFrame(_pixelWidth, _pixelHeight, _dpiScale);
        if (canvas == null)
        {
            _lastRenderTimestampTicks = Stopwatch.GetTimestamp();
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
            _presenter.EndFrame();
            _lastRenderTimestampTicks = Stopwatch.GetTimestamp();
            if (!fromWmPaint && !_disposed && _hwnd != IntPtr.Zero)
                Win32Native.ValidateRect(_hwnd, IntPtr.Zero);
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
        SKImage? gpuCaptured = _presenter switch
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
        if (_disposed)
            return;

        _disposed = true;
        RestoreModalOwner();
        ReplaceMinimizedSnapshot(null);
        ReleaseTaskbarList3();
        _uiaProvider = null;
        _presenter.Dispose();

        if (_hwnd != IntPtr.Zero)
        {
            IntPtr hwnd = _hwnd;
            _hwnd = IntPtr.Zero;
            Win32Native.DestroyWindow(hwnd);
        }

        DestroyOwnedIcons();
        Win32Native.UnregisterClassW(_className, _hInstance);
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

    private void RegisterWindowClass()
    {
        var wndClass = new Win32Native.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf(typeof(Win32Native.WNDCLASSEXW)),
            style = Win32Native.CS_HREDRAW | Win32Native.CS_VREDRAW | Win32Native.CS_DBLCLKS | Win32Native.CS_OWNDC,
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = _hInstance,
            hCursor = _currentCursorHandle,
            hbrBackground = IntPtr.Zero,
            lpszClassName = _className
        };

        ushort atom = Win32Native.RegisterClassExW(ref wndClass);
        if (atom == 0)
        {
            int err = Marshal.GetLastWin32Error();
            throw new Win32Exception(err, $"RegisterClassExW failed (Win32 error {err}).");
        }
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
        switch (msg)
        {
            case Win32Native.WM_NCCALCSIZE:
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
                                cbSize = (uint)Marshal.SizeOf(typeof(Win32Native.MONITORINFO))
                            };
                            if (Win32Native.GetMonitorInfoW(monitor, ref monitorInfo))
                            {
                                ncParams.rgrc0 = monitorInfo.rcWork;
                                Marshal.StructureToPtr(ncParams, lParam, false);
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

            case Win32Native.WM_GETMINMAXINFO:
                HandleGetMinMaxInfo(lParam);
                return IntPtr.Zero;

            case Win32Native.WM_ERASEBKGND:
                return new IntPtr(1);

            case Win32Native.WM_PAINT:
            {
                Win32Native.BeginPaint(hWnd, out var ps);
                try
                {
                    if (_presenter is Win32SoftwarePresenter swPresenter)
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
                    if (TryPlayAnimatedMinimize())
                        return IntPtr.Zero;
                }
                else if (command == ScMaximize)
                {
                    if (TryPlayAnimatedMaximizeToggle(targetMaximized: true))
                        return IntPtr.Zero;
                }
                else if (command == Win32Native.SC_RESTORE)
                {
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
                    Win32Native.SIZE_MAXIMIZED => MacWindowState.Maximized,
                    _ => MacWindowState.Normal
                };

                if (sizeType == Win32Native.SIZE_MINIMIZED)
                {
                    if (prevState != MacWindowState.Minimized)
                        PurgeIdleResources();
                    return IntPtr.Zero;
                }

                int newW = Math.Max(1, Win32Native.LowWord(lParam) & 0xFFFF);
                int newH = Math.Max(1, Win32Native.HighWord(lParam) & 0xFFFF);
                if (newW > 0 && newH > 0)
                {
                    if (!_isPlayingTransition)
                        ReplaceMinimizedSnapshot(null);

                    _pixelWidth = newW;
                    _pixelHeight = newH;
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

                int newDpi = Win32Native.LowWord(wParam) & 0xFFFF;
                if (newDpi >= 72 && newDpi <= 960)
                {
                    _dpiScale = newDpi / 96f;
                    var suggested = Marshal.PtrToStructure<Win32Native.RECT>(lParam);
                    Win32Native.SetWindowPos(
                        hWnd,
                        IntPtr.Zero,
                        suggested.Left,
                        suggested.Top,
                        suggested.Width,
                        suggested.Height,
                        Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);

                    UpdateClientMetrics();
                    _presenter?.Resize(_pixelWidth, _pixelHeight);
                    ApplyWin32ImePosition(force: true);
                    DpiChanged?.Invoke(_dpiScale);
                    Resized?.Invoke(ClientSize);
                    Invalidate();
                }
                return IntPtr.Zero;
            }

            case Win32Native.WM_ACTIVATE:
            {
                bool active = (Win32Native.LowWord(wParam) & 0xFFFF) != 0;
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
                int hitTest = Win32Native.LowWord(lParam) & 0xFFFF;
                if (hitTest == Win32Native.HTCLIENT && _currentCursorHandle != IntPtr.Zero)
                {
                    Win32Native.SetCursor(_currentCursorHandle);
                    return new IntPtr(1);
                }
                break;
            }

            case Win32Native.WM_MOUSEMOVE:
            {
                EnsureMouseTracking(hWnd);
                MacPoint pos = ExtractClientDipPoint(lParam);
                PointerMoved?.Invoke(new MacPointerEventArgs(pos, MacPointerButton.None, Win32Native.GetCurrentKeyModifiers()));
                return IntPtr.Zero;
            }

            case Win32Native.WM_MOUSELEAVE:
                _trackingMouse = false;
                PointerExited?.Invoke();
                return IntPtr.Zero;

            case Win32Native.WM_CAPTURECHANGED:
            case Win32Native.WM_CANCELMODE:
            case Win32Native.WM_KILLFOCUS:
                _pressedButtonMask = 0;
                break;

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
                float wheelSteps = Win32Native.SignedHighWord(wParam) / (float)Win32Native.WHEEL_DELTA;
                // Win32 WM_MOUSEHWHEEL reports positive deltas when tilting right; MacUI.Sharp uses negative DeltaX to scroll right (matching X11 Button 7 and MacDataGrid).
                float dx = msg == Win32Native.WM_MOUSEHWHEEL ? (wheelSteps == 0f ? 0f : -wheelSteps) : 0f;
                float dy = msg == Win32Native.WM_MOUSEWHEEL ? wheelSteps : 0f;
                var pos = new MacPoint(pt.X / _dpiScale, pt.Y / _dpiScale);
                ScrollWheel?.Invoke(new MacScrollEventArgs(pos, dx, dy, Win32Native.GetCurrentKeyModifiers()));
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
                long masked = lParam.ToInt64() & ~Win32Native.ISC_SHOWUICOMPOSITIONWINDOW;
                IntPtr nextLParam = IntPtr.Size == 4
                    ? new IntPtr(unchecked((int)masked))
                    : new IntPtr(masked);
                return Win32Native.DefWindowProcW(hWnd, msg, wParam, nextLParam);
            }

            case Win32Native.WM_IME_NOTIFY:
            {
                int notifyCmd = unchecked((int)wParam.ToInt64());
                if (Win32ImeHelper.ShouldUpdateImePositionOnNotify(notifyCmd))
                    ApplyWin32ImePosition(force: true);
                break;
            }

            case Win32Native.WM_IME_STARTCOMPOSITION:
            {
                ApplyWin32ImePosition(force: true);
                ImeComposition?.Invoke(new MacImeCompositionEventArgs(string.Empty, 0, isActive: true, isCommitted: false));
                return IntPtr.Zero;
            }

            case Win32Native.WM_IME_COMPOSITION:
            {
                if (HandleImeComposition(hWnd, lParam))
                    return IntPtr.Zero;
                break;
            }

            case Win32Native.WM_IME_ENDCOMPOSITION:
            {
                ImeComposition?.Invoke(new MacImeCompositionEventArgs(string.Empty, 0, isActive: false, isCommitted: false));
                return IntPtr.Zero;
            }

            case Win32Native.WM_DROPFILES:
            {
                HandleDropFiles(wParam);
                return IntPtr.Zero;
            }

            case Win32Native.WM_SETTINGCHANGE:
            {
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
                return IntPtr.Zero;

            case Win32Native.WM_CLOSE:
            {
                var closingArgs = new MacWindowClosingEventArgs(MacWindowCloseReason.User);
                Closing?.Invoke(closingArgs);
                if (closingArgs.Cancel)
                    return IntPtr.Zero;

                RestoreModalOwner();
                Win32Native.DestroyWindow(hWnd);
                return IntPtr.Zero;
            }

            case Win32Native.WM_DESTROY:
                RestoreModalOwner();
                if (!_isClosed)
                {
                    _isClosed = true;
                    _hwnd = IntPtr.Zero;
                    Closed?.Invoke();
                }
                return IntPtr.Zero;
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
            if (!_windowOptions.Resizable && result >= MacHitTestResult.ResizeLeft)
                result = MacHitTestResult.Client;
            if (Win32Native.IsZoomed(hWnd) && result >= MacHitTestResult.ResizeLeft)
                result = MacHitTestResult.Client;
            return new IntPtr(Win32Native.MapHitTestResult(result));
        }

        MacSize size = ClientSize;
        if (_windowOptions.Resizable && !Win32Native.IsZoomed(hWnd))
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

    private void HandleGetMinMaxInfo(IntPtr lParam)
    {
        var mmi = Marshal.PtrToStructure<Win32Native.MINMAXINFO>(lParam);
        mmi.ptMinTrackSize.X = Math.Max(160, (int)Math.Round(_windowOptions.MinWidth * _dpiScale));
        mmi.ptMinTrackSize.Y = Math.Max(120, (int)Math.Round(_windowOptions.MinHeight * _dpiScale));
        Marshal.StructureToPtr(mmi, lParam, false);
    }

    private void HandlePointerButtonDown(IntPtr hWnd, MacPointerButton button, IntPtr lParam, bool isDoubleClick)
    {
        int buttonBit = GetButtonMask(button);
        if (_pressedButtonMask == 0)
            Win32Native.SetCapture(hWnd);
        _pressedButtonMask |= buttonBit;

        MacPoint pos = ExtractClientDipPoint(lParam);
        int clickCount = ResolveClickCount(button, pos, isDoubleClick);
        PointerPressed?.Invoke(new MacPointerEventArgs(pos, button, Win32Native.GetCurrentKeyModifiers(), clickCount));
    }

    private void HandlePointerButtonUp(MacPointerButton button, IntPtr lParam)
    {
        int buttonBit = GetButtonMask(button);
        bool hadCapture = _pressedButtonMask != 0;
        _pressedButtonMask &= ~buttonBit;
        if (hadCapture && _pressedButtonMask == 0)
            Win32Native.ReleaseCapture();

        MacPoint pos = ExtractClientDipPoint(lParam);
        PointerReleased?.Invoke(new MacPointerEventArgs(pos, button, Win32Native.GetCurrentKeyModifiers(), 1));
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
            cbSize = (uint)Marshal.SizeOf(typeof(Win32Native.TRACKMOUSEEVENT)),
            dwFlags = Win32Native.TME_LEAVE,
            hwndTrack = hWnd,
            dwHoverTime = 0
        };
        if (Win32Native.TrackMouseEvent(ref tme))
            _trackingMouse = true;
    }

    private void ApplyWin32ImePosition(bool force = false)
    {
        // Re-entrancy guard: imm32.dll synchronously dispatches WM_IME_NOTIFY during
        // ImmSetCompositionWindow / ImmSetCandidateWindow; never re-enter on the same stack.
        if (_isApplyingImePosition || _disposed || _hwnd == IntPtr.Zero || !_hasImeCaretRect)
            return;

        Win32Native.RECT phys = Win32ImeHelper.ComputePhysicalCaretRect(_imeCaretRectDip, _dpiScale);
        if (!force &&
            _hasLastAppliedImeRect &&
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
                    ptCurrentPos = new Win32Native.POINT { X = phys.Left, Y = phys.Bottom },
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

                _lastAppliedImeRect = phys;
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

    private bool HandleImeComposition(IntPtr hWnd, IntPtr lParam)
    {
        long flags = lParam.ToInt64();
        if (flags == 0)
        {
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

                if ((flags & Win32Native.GCS_COMPSTR) != 0)
                {
                    string compText = ReadImeCompositionString(hImc, Win32Native.GCS_COMPSTR);
                    int cursorPos = compText.Length;
                    if ((flags & Win32Native.GCS_CURSORPOS) != 0)
                    {
                        int rawCursor = Win32Native.ImmGetCompositionStringW(hImc, Win32Native.GCS_CURSORPOS, null, 0);
                        if (rawCursor >= 0)
                            cursorPos = Math.Min(rawCursor, compText.Length);
                    }

                    handledComp = true;
                    ImeComposition?.Invoke(new MacImeCompositionEventArgs(
                        compText,
                        cursorPos,
                        isActive: compText.Length > 0,
                        isCommitted: false));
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
                        Win32Native.ShowWindow(_hwnd, restoreShowCmd);
                        Win32Native.SetForegroundWindow(_hwnd);
                        restoredRealWindow = true;
                        RenderNow();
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
                        Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
                        hiddenForTransition = true;
                    }
                },
                onCompleted: () =>
                {
                    if (!_disposed && _hwnd != IntPtr.Zero)
                    {
                        Win32Native.ShowWindow(
                            _hwnd,
                            targetMaximized ? Win32Native.SW_SHOWMAXIMIZED : Win32Native.SW_RESTORE);
                        Win32Native.SetForegroundWindow(_hwnd);
                        UpdateClientMetrics();
                        _presenter?.Resize(_pixelWidth, _pixelHeight);
                        Resized?.Invoke(ClientSize);
                        RenderNow();
                        hiddenForTransition = false;
                    }
                },
                sourceHwnd: _hwnd);
        }
        finally
        {
            if (hiddenForTransition && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(
                    _hwnd,
                    targetMaximized ? Win32Native.SW_SHOWMAXIMIZED : Win32Native.SW_RESTORE);
                Win32Native.SetForegroundWindow(_hwnd);
                UpdateClientMetrics();
                _presenter?.Resize(_pixelWidth, _pixelHeight);
                Resized?.Invoke(ClientSize);
                RenderNow();
            }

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
                cbSize = (uint)Marshal.SizeOf(typeof(Win32Native.MONITORINFO))
            };

            if (Win32Native.GetMonitorInfoW(monitor, ref monitorInfo) &&
                monitorInfo.rcWork.Width > 0 &&
                monitorInfo.rcWork.Height > 0)
            {
                workRect = new MacRect(
                    monitorInfo.rcWork.Left,
                    monitorInfo.rcWork.Top,
                    monitorInfo.rcWork.Width,
                    monitorInfo.rcWork.Height);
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
        var targetInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var resized = new SKBitmap(targetInfo);
        using (var canvas = new SKCanvas(resized))
        using (SKImage sourceImage = SKImage.FromBitmap(source))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(
                sourceImage,
                new SKRect(0f, 0f, width, height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            canvas.Flush();
        }

        IntPtr hColor = IntPtr.Zero;
        IntPtr hMask = IntPtr.Zero;

        try
        {
            var bmi = new Win32Native.BITMAPINFO
            {
                bmiHeader = new Win32Native.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf(typeof(Win32Native.BITMAPINFOHEADER)),
                    biWidth = width,
                    biHeight = -height,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Native.BI_RGB,
                    biSizeImage = (uint)(width * height * 4)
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

            long byteCount = (long)width * height * 4;
            Buffer.MemoryCopy(resized.GetPixels().ToPointer(), dibBits.ToPointer(), byteCount, byteCount);

            hMask = Win32Native.CreateBitmap(width, height, 1, 1, IntPtr.Zero);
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

        var hrInit = GetComVtableDelegate<TaskbarHrInitDelegate>(ppv, 3);
        int initResult = hrInit(ppv);
        if (initResult < 0)
        {
            var release = GetComVtableDelegate<ComReleaseDelegate>(ppv, 2);
            release(ppv);
            return IntPtr.Zero;
        }

        _taskbarList3Ptr = ppv;
        return _taskbarList3Ptr;
    }

    private void ReleaseTaskbarList3()
    {
        if (_taskbarList3Ptr != IntPtr.Zero)
        {
            IntPtr ptr = _taskbarList3Ptr;
            _taskbarList3Ptr = IntPtr.Zero;
            try
            {
                var release = GetComVtableDelegate<ComReleaseDelegate>(ptr, 2);
                release(ptr);
            }
            catch
            {
                // Ignore COM release errors during shutdown.
            }
        }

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

    private static T GetComVtableDelegate<T>(IntPtr comPtr, int slotIndex) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comPtr);
        IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slotIndex * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
    }
}

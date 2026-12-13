using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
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
}

/// <summary>
/// Native Win32 desktop window implementing borderless macOS-style custom chrome,
/// Per-Monitor V2 DPI scaling, hardware/software presentation, and full pointer/keyboard routing.
/// </summary>
public sealed class Win32Window : IPlatformWindow
{
    private const float DefaultResizeBorderDip = 6f;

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
    private bool _isShown;
    private bool _isClosed;
    private bool _disposed;
    private char _pendingHighSurrogate;
    private int _pressedButtonMask;
    private MacPointerButton _lastClickButton = MacPointerButton.None;
    private int _lastClickCount;
    private long _lastClickTimeMs;
    private MacPoint _lastClickPos;
    private MacRect _imeCaretRectDip = new(0f, 0f, 1f, 20f);
    private bool _hasImeCaretRect;
    private MacWindowMinimizeEffect _minimizeEffect;
    private int _minimizeEffectDurationMs;
    private readonly int _meshColumns;
    private readonly int _meshRows;
    private bool _isPlayingTransition;
    private SKImage? _minimizedSnapshot;
    private MacRect _preMinimizeScreenRect;

    internal Win32Window(MacWindowOptions windowOptions, MacPlatformOptions platformOptions)
    {
        _windowOptions = windowOptions ?? throw new ArgumentNullException(nameof(windowOptions));
        _platformOptions = platformOptions ?? new MacPlatformOptions();
        _title = windowOptions.Title ?? "MacUI.Sharp";

        MacWindowTransitionOptions transitions = _windowOptions.TransitionOptions ?? new MacWindowTransitionOptions();
        _minimizeEffect = transitions.MinimizeEffect;
        _minimizeEffectDurationMs = MathHelper.Clamp(transitions.DurationMs > 0 ? transitions.DurationMs : 360, 60, 3000);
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

        _hwnd = Win32Native.CreateWindowExW(
            Win32Native.WS_EX_APPWINDOW,
            _className,
            _title,
            style,
            x,
            y,
            initialW,
            initialH,
            IntPtr.Zero,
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

        _dpiScale = _platformOptions.EnablePerMonitorDpi ? Win32Native.QueryDpiScaleForWindow(_hwnd) : 1f;
        if (_windowOptions.BorderlessCustomChrome)
        {
            Win32Native.ApplyDwmWindowChrome(_hwnd, darkMode: false, roundedCorners: true);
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

        UpdateClientMetrics();

        var (presenter, diagnostics) = Win32PresenterFactory.CreatePresenter(
            _hwnd,
            Math.Max(1, _pixelWidth),
            Math.Max(1, _pixelHeight),
            _platformOptions);

        _presenter = presenter;
        BackendDiagnostics = diagnostics;
    }

    public IntPtr NativeHandle => _hwnd;

    public MacSize ClientSize => new(_pixelWidth / _dpiScale, _pixelHeight / _dpiScale);

    public float DpiScale => _dpiScale;

    public bool SupportsPerPixelTransparency => false;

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

    public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }

    public Func<bool>? HasPendingRenderCallback { get; set; }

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

    internal bool IsClosed => _isClosed || _disposed;
    internal bool NeedsRender => _needsRender;
    internal bool RenderOnDemand => _platformOptions.RenderOnDemand;
    internal bool CanRender => !_disposed && !_isClosed && _isShown && _hwnd != IntPtr.Zero &&
                               _windowState != MacWindowState.Minimized && _pixelWidth > 0 && _pixelHeight > 0;
    internal bool ShouldRenderFrame => CanRender && (_needsRender || (HasPendingRenderCallback?.Invoke() ?? false));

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
    public event Action? Closed;

    public void Show()
    {
        if (_disposed || _hwnd == IntPtr.Zero)
            return;

        _isShown = true;
        Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOW);
        Win32Native.UpdateWindow(_hwnd);
        Invalidate();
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

        if (!Win32Native.GetWindowRect(_hwnd, out Win32Native.RECT winRc) ||
            winRc.Width <= 0 ||
            winRc.Height <= 0)
        {
            return;
        }

        using SKImage? snapshot = CaptureWindowSnapshot();
        if (snapshot == null)
            return;

        var windowScreenRect = new MacRect(winRc.Left, winRc.Top, winRc.Width, winRc.Height);
        Win32Native.QueryTaskbarEdgeAndTarget(_hwnd, windowScreenRect, out MacDockEdge edge, out MacRect dockTargetRect);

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
                meshRows: _meshRows);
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

    public void ToggleMaximize()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !_windowOptions.Resizable)
            return;

        bool isMax = Win32Native.IsZoomed(_hwnd);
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
        if (!_disposed && _hwnd != IntPtr.Zero)
            Win32Native.ApplyDwmWindowChrome(_hwnd, isDark, _windowOptions.BorderlessCustomChrome);
    }

    internal void RenderNow()
    {
        if (_disposed || _isClosed || !_isShown || _hwnd == IntPtr.Zero)
            return;

        if (_windowState == MacWindowState.Minimized || _pixelWidth <= 0 || _pixelHeight <= 0)
            return;

        _needsRender = false;
        IMacCanvas? canvas = _presenter.BeginFrame(_pixelWidth, _pixelHeight, _dpiScale);
        if (canvas == null)
            return;

        try
        {
            RenderFrame?.Invoke(canvas, ClientSize, _dpiScale);
        }
        finally
        {
            _presenter.EndFrame();
        }
    }

    internal SKImage? CaptureWindowSnapshot()
    {
        if (_disposed || _isClosed || _pixelWidth <= 0 || _pixelHeight <= 0)
            return null;

        var info = new SKImageInfo(_pixelWidth, _pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(info);
        if (surface == null)
            return null;

        surface.Canvas.Clear(SKColors.Transparent);
        using (var canvas = new SkiaMacCanvas(surface.Canvas))
        {
            canvas.Save();
            if (_dpiScale > 0f && Math.Abs(_dpiScale - 1f) > 0.001f)
                canvas.Scale(_dpiScale, _dpiScale);

            try
            {
                if (_windowOptions.BorderlessCustomChrome && _windowState == MacWindowState.Normal)
                {
                    canvas.ClipRoundRect(
                        new MacRect(0f, 0f, ClientSize.Width, ClientSize.Height),
                        new MacCornerRadius(8f),
                        squircle: true);
                }

                RenderFrame?.Invoke(canvas, ClientSize, _dpiScale);
            }
            finally
            {
                canvas.Restore();
            }
        }

        surface.Flush();
        return surface.Snapshot();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ReplaceMinimizedSnapshot(null);
        _presenter.Dispose();

        if (_hwnd != IntPtr.Zero)
        {
            IntPtr hwnd = _hwnd;
            _hwnd = IntPtr.Zero;
            Win32Native.DestroyWindow(hwnd);
        }

        Win32Native.UnregisterClassW(_className, _hInstance);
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
                    RenderNow();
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
                else if (command == Win32Native.SC_RESTORE)
                {
                    if (TryPlayAnimatedRestore())
                        return IntPtr.Zero;
                }
                break;
            }

            case Win32Native.WM_SIZE:
            {
                int sizeType = wParam.ToInt32();
                _windowState = sizeType switch
                {
                    Win32Native.SIZE_MINIMIZED => MacWindowState.Minimized,
                    Win32Native.SIZE_MAXIMIZED => MacWindowState.Maximized,
                    _ => MacWindowState.Normal
                };

                int newW = Math.Max(1, Win32Native.LowWord(lParam) & 0xFFFF);
                int newH = Math.Max(1, Win32Native.HighWord(lParam) & 0xFFFF);
                if (sizeType != Win32Native.SIZE_MINIMIZED && newW > 0 && newH > 0)
                {
                    if (!_isPlayingTransition)
                        ReplaceMinimizedSnapshot(null);

                    _pixelWidth = newW;
                    _pixelHeight = newH;
                    _presenter?.Resize(_pixelWidth, _pixelHeight);
                    Resized?.Invoke(ClientSize);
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
                    ApplyWin32ImePosition();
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
                ApplyWin32ImePosition();
                break;
            }

            case Win32Native.WM_IME_STARTCOMPOSITION:
            {
                ApplyWin32ImePosition();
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

            case Win32Native.WM_MACUI_WAKE:
                return IntPtr.Zero;

            case Win32Native.WM_CLOSE:
                Win32Native.DestroyWindow(hWnd);
                return IntPtr.Zero;

            case Win32Native.WM_DESTROY:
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

    private void ApplyWin32ImePosition()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !_hasImeCaretRect)
            return;

        try
        {
            IntPtr hImc = Win32Native.ImmGetContext(_hwnd);
            if (hImc == IntPtr.Zero)
                return;

            try
            {
                Win32Native.RECT phys = Win32ImeHelper.ComputePhysicalCaretRect(_imeCaretRectDip, _dpiScale);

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
                        if (!committedArgs.Handled && ImeComposition == null)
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

                    ApplyWin32ImePosition();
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

        if (!Win32Native.GetWindowRect(_hwnd, out Win32Native.RECT winRc) ||
            winRc.Width <= 0 ||
            winRc.Height <= 0)
        {
            return false;
        }

        SKImage? snapshot = CaptureWindowSnapshot();
        if (snapshot == null)
            return false;

        var windowScreenRect = new MacRect(winRc.Left, winRc.Top, winRc.Width, winRc.Height);
        ReplaceMinimizedSnapshot(snapshot);
        _preMinimizeScreenRect = windowScreenRect;

        Win32Native.QueryTaskbarEdgeAndTarget(_hwnd, windowScreenRect, out MacDockEdge edge, out MacRect dockTargetRect);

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
                meshRows: _meshRows);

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

        Win32Native.QueryTaskbarEdgeAndTarget(_hwnd, _preMinimizeScreenRect, out MacDockEdge edge, out MacRect dockTargetRect);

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
                        Win32Native.ShowWindow(_hwnd, Win32Native.SW_RESTORE);
                        Win32Native.SetForegroundWindow(_hwnd);
                        restoredRealWindow = true;
                        RenderNow();
                    }
                },
                meshCols: _meshColumns,
                meshRows: _meshRows);

            if (!restoredRealWindow && !_disposed && _hwnd != IntPtr.Zero)
            {
                Win32Native.ShowWindow(_hwnd, Win32Native.SW_RESTORE);
                Win32Native.SetForegroundWindow(_hwnd);
            }
        }
        finally
        {
            Win32Native.SetDwmTransitionsDisabled(_hwnd, false);
            _isPlayingTransition = false;
            ReplaceMinimizedSnapshot(null);
            Invalidate();
        }

        return true;
    }

    private void ReplaceMinimizedSnapshot(SKImage? nextSnapshot)
    {
        if (ReferenceEquals(_minimizedSnapshot, nextSnapshot))
            return;

        _minimizedSnapshot?.Dispose();
        _minimizedSnapshot = nextSnapshot;
    }
}

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Borderless Win32 OS-level floating popup window (<c>WS_POPUP</c> + <c>WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED</c>)
/// rendering premultiplied Skia BGRA surfaces via <c>UpdateLayeredWindow</c> (<c>ULW_ALPHA</c>) so Liquid Glass menus,
/// dropdowns, and tooltips cast real soft shadows and extend seamlessly outside compact owner windows.
/// </summary>
internal sealed class Win32OsPopupWindow : IOsPopupWindow
{
    private const int MaxPopupPixelDimension = 8192;
    private const int MaxConsecutiveRenderPasses = 3;
    private const string SharedWindowClassName = "MacUISharpWin32OsPopupWindow";

    private static readonly object s_classLock = new();
    private static readonly ConcurrentDictionary<IntPtr, Win32OsPopupWindow> s_livePopups = new();
    private static readonly Win32Native.WndProcDelegate s_sharedWndProc = SharedWndProc;
    private static bool s_classRegistered;
    private static IntPtr s_registeredHInstance;

    [ThreadStatic]
    private static Win32OsPopupWindow? s_creatingPopup;

    private readonly IntPtr _ownerHwnd;
    private readonly Func<float> _dpiScaleProvider;
    private readonly Func<MacPerformanceMode> _performanceModeProvider;
    private readonly Action<Win32OsPopupWindow>? _onDisposed;
    private readonly bool _enablePerMonitorDpi;
    private readonly IntPtr _hInstance;
    private readonly int _uiThreadId;
    private readonly object _pinSync = new();
    private readonly Win32Native.WndProcDelegate _wndProcDelegate;
    private readonly IntPtr _arrowCursorHandle;

    private GCHandle _wndProcPin;
    private bool _wndProcPinAllocated;
    private IntPtr _hwnd;
    private volatile bool _wmDestroySeen;
    private int _wndProcDepth;
    private int _disposedFlag;

    private MacRect _boundsRelativeToOwner;
    private int _screenX;
    private int _screenY;
    private int _pixelWidth;
    private int _pixelHeight;
    private float _dpiScale = 1f;

    private IntPtr _memDc;
    private IntPtr _hBitmap;
    private IntPtr _oldBitmap;
    private SKSurface? _dibSurface;
    private int _dibWidth;
    private int _dibHeight;

    private bool _isVisible;
    private bool _trackingMouse;
    private int _pressedButtonMask;
    private bool _hasPointerCapture;
    private bool _releasingCaptureInternally;
    private bool _isRendering;
    private bool _inDpiChanged;
    private int _dpiChangesInCurrentRender;
    private volatile bool _needsRender;
    private volatile bool _disposed;

    internal Win32OsPopupWindow(
        IntPtr ownerHwnd,
        Func<float> dpiScaleProvider,
        Func<MacPerformanceMode> performanceModeProvider,
        MacRect dipBoundsRelativeToOwner,
        Action<Win32OsPopupWindow>? onDisposed = null,
        bool enablePerMonitorDpi = true)
    {
        _ownerHwnd = ownerHwnd;
        _dpiScaleProvider = dpiScaleProvider ?? (() => 1f);
        _performanceModeProvider = performanceModeProvider ?? (() => MacPerformanceMode.Balanced);
        _onDisposed = onDisposed;
        _enablePerMonitorDpi = enablePerMonitorDpi;
        _boundsRelativeToOwner = SanitizeBounds(dipBoundsRelativeToOwner);
        _hInstance = Win32Native.GetModuleHandleW(null);
        _uiThreadId = Environment.CurrentManagedThreadId;
        _wndProcDelegate = WndProc;
        _arrowCursorHandle = Win32Native.LoadCursorW(IntPtr.Zero, new IntPtr(Win32Native.IDC_ARROW));

        ComputePhysicalGeometry();

        if (PlatformInfo.IsWindows)
        {
            CreatePopupWindow();
        }
    }

    internal IntPtr NativeHandle => _hwnd;

    public MacRect BoundsRelativeToOwner => _boundsRelativeToOwner;

    public bool IsVisible => _isVisible && !_disposed && _hwnd != IntPtr.Zero;

    public event Action<IMacCanvas, MacSize, float>? RenderFrame;
    public event Action<MacPointerEventArgs>? PointerMoved;
    public event Action<MacPointerEventArgs>? PointerPressed;
    public event Action<MacPointerEventArgs>? PointerReleased;
    public event Action<MacScrollEventArgs>? ScrollWheel;
    public event Action? PointerExited;
    public event Action? DismissRequested;

    public void UpdateBounds(MacRect dipBoundsRelativeToOwner)
    {
        if (_disposed)
            return;

        _boundsRelativeToOwner = SanitizeBounds(dipBoundsRelativeToOwner);
        ComputePhysicalGeometry();

        if (_hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (_isVisible)
        {
            SyncTopMostWithOwner(forceRaiseIfTopMost: false);
            if (_isRendering)
                _needsRender = true;
            else
                RenderAndPresent();
        }
        else
        {
            IntPtr insertAfter = ResolveDesiredZOrderInsertAfter(forceRaiseIfTopMost: false, out bool changeZOrder);
            uint flags = Win32Native.SWP_NOACTIVATE | (changeZOrder ? 0u : Win32Native.SWP_NOZORDER);
            Win32Native.SetWindowPos(
                _hwnd,
                insertAfter,
                _screenX,
                _screenY,
                _pixelWidth,
                _pixelHeight,
                flags);
        }
    }

    public void Show()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        ComputePhysicalGeometry();
        _isVisible = true;
        _needsRender = false;
        SyncTopMostWithOwner(forceRaiseIfTopMost: true);

        // Upload premultiplied alpha frame BEFORE showing the layered popup to guarantee zero flicker.
        RenderAndPresent();

        Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
    }

    public void Hide()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        ReleasePointerCaptureInternal();
        _isVisible = false;
        _trackingMouse = false;
        Win32Native.ShowWindow(_hwnd, Win32Native.SW_HIDE);
    }

    public void Invalidate()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (!_isVisible)
        {
            _needsRender = true;
            return;
        }

        if (Environment.CurrentManagedThreadId != _uiThreadId)
        {
            _needsRender = true;
            IntPtr hwnd = _hwnd;
            if (hwnd != IntPtr.Zero)
                Win32Native.PostMessageW(hwnd, Win32Native.WM_MACUI_WAKE, IntPtr.Zero, IntPtr.Zero);
            return;
        }

        if (_isRendering)
        {
            _needsRender = true;
            return;
        }

        RenderAndPresent();
    }

    internal void RequestDismissFromOwner()
    {
        if (_disposed || !_isVisible)
            return;

        DismissRequested?.Invoke();
    }

    internal void SyncTopMostWithOwner(bool forceRaiseIfTopMost = false)
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        IntPtr insertAfter = ResolveDesiredZOrderInsertAfter(forceRaiseIfTopMost, out bool changeZOrder);
        if (!changeZOrder)
            return;

        Win32Native.SetWindowPos(
            _hwnd,
            insertAfter,
            0,
            0,
            0,
            0,
            Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE);
    }

    private IntPtr ResolveDesiredZOrderInsertAfter(bool forceRaiseIfTopMost, out bool changeZOrder)
    {
        changeZOrder = false;
        if (_hwnd == IntPtr.Zero || _ownerHwnd == IntPtr.Zero || !Win32Native.IsWindow(_ownerHwnd))
            return IntPtr.Zero;

        long ownerExStyle = Win32Native.GetWindowLongPtr(_ownerHwnd, Win32Native.GWL_EXSTYLE).ToInt64();
        bool ownerIsTopMost = (ownerExStyle & Win32Native.WS_EX_TOPMOST) != 0;

        long popupExStyle = Win32Native.GetWindowLongPtr(_hwnd, Win32Native.GWL_EXSTYLE).ToInt64();
        bool popupIsTopMost = (popupExStyle & Win32Native.WS_EX_TOPMOST) != 0;

        if (ownerIsTopMost == popupIsTopMost && !(forceRaiseIfTopMost && ownerIsTopMost))
            return IntPtr.Zero;

        changeZOrder = true;
        return ownerIsTopMost ? Win32Native.HWND_TOPMOST : Win32Native.HWND_NOTOPMOST;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        _disposed = true;
        _isVisible = false;
        _trackingMouse = false;

        try
        {
            _onDisposed?.Invoke(this);
        }
        catch
        {
            // Ignore owner bookkeeping errors during teardown.
        }

        bool onUiThread = Environment.CurrentManagedThreadId == _uiThreadId;
        if (onUiThread)
        {
            ReleasePointerCaptureInternal();
            if (!_isRendering)
                ReleaseDibResources();
        }

        IntPtr hwndToDestroy = _hwnd;
        if (hwndToDestroy != IntPtr.Zero)
        {
            try
            {
                if (_wmDestroySeen || !Win32Native.IsWindow(hwndToDestroy))
                {
                    _wmDestroySeen = true;
                    _hwnd = IntPtr.Zero;
                    s_livePopups.TryRemove(hwndToDestroy, out _);
                    if (!_isRendering)
                        ReleaseDibResources();
                }
                else if (Win32Native.DestroyWindow(hwndToDestroy))
                {
                    _wmDestroySeen = true;
                    _hwnd = IntPtr.Zero;
                    s_livePopups.TryRemove(hwndToDestroy, out _);
                }
                else
                {
                    // DestroyWindow returns false when called off the owning UI thread.
                    // Keep _hwnd intact and _wndProcPin alive; post WM_CLOSE so teardown executes
                    // safely on the UI thread and frees _wndProcPin inside WM_NCDESTROY.
                    Win32Native.PostMessageW(hwndToDestroy, Win32Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch
            {
                // Keep WndProc delegate pinned if DestroyWindow failed unexpectedly.
            }
        }
        else
        {
            _wmDestroySeen = true;
            if (!_isRendering)
                ReleaseDibResources();
        }

        if (_wmDestroySeen && Volatile.Read(ref _wndProcDepth) == 0)
            FinalizePinTeardown();
    }

    private static bool EnsureWindowClassRegistered(IntPtr hInstance)
    {
        lock (s_classLock)
        {
            if (s_classRegistered && s_registeredHInstance == hInstance)
                return true;

            var wndClass = new Win32Native.WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.WNDCLASSEXW>(),
                style = Win32Native.CS_DBLCLKS,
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
                    return false;
            }

            s_classRegistered = true;
            s_registeredHInstance = hInstance;
            return true;
        }
    }

    private static IntPtr SharedWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (!s_livePopups.TryGetValue(hWnd, out Win32OsPopupWindow? popup))
        {
            Win32OsPopupWindow? creating = s_creatingPopup;
            if (creating != null && (creating._hwnd == IntPtr.Zero || creating._hwnd == hWnd))
            {
                creating._hwnd = hWnd;
                s_livePopups[hWnd] = creating;
                popup = creating;
            }
        }

        if (popup != null)
            return popup.WndProc(hWnd, msg, wParam, lParam);

        return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void CreatePopupWindow()
    {
        _wndProcPin = GCHandle.Alloc(_wndProcDelegate);
        _wndProcPinAllocated = true;

        if (!EnsureWindowClassRegistered(_hInstance))
        {
            _wmDestroySeen = true;
            FinalizePinTeardown();
            return;
        }

        uint exStyle = Win32Native.WS_EX_TOOLWINDOW |
                       Win32Native.WS_EX_NOACTIVATE |
                       Win32Native.WS_EX_LAYERED;

        IntPtr validOwner = _ownerHwnd != IntPtr.Zero && Win32Native.IsWindow(_ownerHwnd)
            ? _ownerHwnd
            : IntPtr.Zero;

        if (validOwner != IntPtr.Zero)
        {
            long ownerExStyle = Win32Native.GetWindowLongPtr(validOwner, Win32Native.GWL_EXSTYLE).ToInt64();
            if ((ownerExStyle & Win32Native.WS_EX_TOPMOST) != 0)
                exStyle |= Win32Native.WS_EX_TOPMOST;
        }

        Win32OsPopupWindow? prevCreating = s_creatingPopup;
        s_creatingPopup = this;
        IntPtr createdHwnd;
        try
        {
            createdHwnd = Win32Native.CreateWindowExW(
                exStyle,
                SharedWindowClassName,
                string.Empty,
                Win32Native.WS_POPUP,
                _screenX,
                _screenY,
                _pixelWidth,
                _pixelHeight,
                validOwner,
                IntPtr.Zero,
                _hInstance,
                IntPtr.Zero);
        }
        finally
        {
            s_creatingPopup = prevCreating;
        }

        if (createdHwnd == IntPtr.Zero)
        {
            if (_hwnd != IntPtr.Zero)
            {
                s_livePopups.TryRemove(_hwnd, out _);
                _hwnd = IntPtr.Zero;
            }
            _wmDestroySeen = true;
            FinalizePinTeardown();
            return;
        }

        _hwnd = createdHwnd;
        s_livePopups[_hwnd] = this;

        if (_enablePerMonitorDpi)
        {
            float windowScale = Win32Native.QueryDpiScaleForWindow(_hwnd);
            if (!float.IsNaN(windowScale) && !float.IsInfinity(windowScale) && windowScale > 0f &&
                Math.Abs(windowScale - _dpiScale) > 0.001f)
            {
                _dpiScale = windowScale;
                _pixelWidth = MathHelper.Clamp((int)Math.Round(_boundsRelativeToOwner.Width * _dpiScale), 1, MaxPopupPixelDimension);
                _pixelHeight = MathHelper.Clamp((int)Math.Round(_boundsRelativeToOwner.Height * _dpiScale), 1, MaxPopupPixelDimension);
                Win32Native.SetWindowPos(
                    _hwnd,
                    IntPtr.Zero,
                    _screenX,
                    _screenY,
                    _pixelWidth,
                    _pixelHeight,
                    Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
            }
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

    private float ResolveOwnerDpiScale()
    {
        float scale = _dpiScaleProvider();
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
            scale = _ownerHwnd != IntPtr.Zero ? Win32Native.QueryDpiScaleForWindow(_ownerHwnd) : 1f;
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
            scale = 1f;
        return scale;
    }

    private void ComputePhysicalGeometry()
    {
        float ownerScale = ResolveOwnerDpiScale();
        float popupScale = ownerScale;
        if (_enablePerMonitorDpi && PlatformInfo.IsWindows && _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd))
        {
            float windowScale = Win32Native.QueryDpiScaleForWindow(_hwnd);
            if (!float.IsNaN(windowScale) && !float.IsInfinity(windowScale) && windowScale > 0f)
                popupScale = windowScale;
        }

        _dpiScale = popupScale;

        var origin = new Win32Native.POINT { X = 0, Y = 0 };
        if (PlatformInfo.IsWindows && _ownerHwnd != IntPtr.Zero && Win32Native.IsWindow(_ownerHwnd))
        {
            Win32Native.ClientToScreen(_ownerHwnd, ref origin);
        }

        _screenX = origin.X + (int)Math.Round(_boundsRelativeToOwner.X * ownerScale);
        _screenY = origin.Y + (int)Math.Round(_boundsRelativeToOwner.Y * ownerScale);
        _pixelWidth = MathHelper.Clamp((int)Math.Round(_boundsRelativeToOwner.Width * _dpiScale), 1, MaxPopupPixelDimension);
        _pixelHeight = MathHelper.Clamp((int)Math.Round(_boundsRelativeToOwner.Height * _dpiScale), 1, MaxPopupPixelDimension);
    }

    private void HandleDpiChanged(IntPtr hWnd, float newScale, IntPtr suggestedRectPtr)
    {
        if (_isRendering)
        {
            _dpiChangesInCurrentRender++;
            if (_dpiChangesInCurrentRender > 1)
                return;
        }

        _dpiScale = newScale;

        float ownerScale = ResolveOwnerDpiScale();
        if (PlatformInfo.IsWindows && _ownerHwnd != IntPtr.Zero && Win32Native.IsWindow(_ownerHwnd))
        {
            var origin = new Win32Native.POINT { X = 0, Y = 0 };
            Win32Native.ClientToScreen(_ownerHwnd, ref origin);
            _screenX = origin.X + (int)Math.Round(_boundsRelativeToOwner.X * ownerScale);
            _screenY = origin.Y + (int)Math.Round(_boundsRelativeToOwner.Y * ownerScale);
        }
        else if (suggestedRectPtr != IntPtr.Zero)
        {
            var suggested = Marshal.PtrToStructure<Win32Native.RECT>(suggestedRectPtr);
            _screenX = suggested.Left;
            _screenY = suggested.Top;
        }

        _pixelWidth = MathHelper.Clamp((int)Math.Round(_boundsRelativeToOwner.Width * _dpiScale), 1, MaxPopupPixelDimension);
        _pixelHeight = MathHelper.Clamp((int)Math.Round(_boundsRelativeToOwner.Height * _dpiScale), 1, MaxPopupPixelDimension);

        if (_isVisible)
        {
            if (_isRendering)
            {
                _needsRender = true;
            }
            else if (!RenderAndPresent())
            {
                Win32Native.SetWindowPos(
                    hWnd,
                    IntPtr.Zero,
                    _screenX,
                    _screenY,
                    _pixelWidth,
                    _pixelHeight,
                    Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
            }
        }
        else
        {
            Win32Native.SetWindowPos(
                hWnd,
                IntPtr.Zero,
                _screenX,
                _screenY,
                _pixelWidth,
                _pixelHeight,
                Win32Native.SWP_NOZORDER | Win32Native.SWP_NOACTIVATE);
            _needsRender = true;
        }
    }

    private bool EnsureDibResources(int pixelWidth, int pixelHeight)
    {
        if (_dibSurface != null && _dibWidth == pixelWidth && _dibHeight == pixelHeight)
            return true;

        ReleaseDibResources();

        _memDc = Win32Native.CreateCompatibleDC(IntPtr.Zero);
        if (_memDc == IntPtr.Zero)
        {
            ReleaseDibResources();
            return false;
        }

        int rowBytes = checked(pixelWidth * 4);
        var bmi = new Win32Native.BITMAPINFO
        {
            bmiHeader = new Win32Native.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<Win32Native.BITMAPINFOHEADER>(),
                biWidth = pixelWidth,
                biHeight = -pixelHeight, // Negative height = top-down premultiplied BGRA32 DIB
                biPlanes = 1,
                biBitCount = 32,
                biCompression = Win32Native.BI_RGB,
                biSizeImage = unchecked((uint)(rowBytes * pixelHeight))
            }
        };

        _hBitmap = Win32Native.CreateDIBSection(
            _memDc,
            ref bmi,
            Win32Native.DIB_RGB_COLORS,
            out IntPtr dibBits,
            IntPtr.Zero,
            0);

        if (_hBitmap == IntPtr.Zero || dibBits == IntPtr.Zero)
        {
            ReleaseDibResources();
            return false;
        }

        _oldBitmap = Win32Native.SelectObject(_memDc, _hBitmap);
        if (_oldBitmap == IntPtr.Zero)
        {
            ReleaseDibResources();
            return false;
        }

        var surfaceInfo = new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        _dibSurface = SKSurface.Create(surfaceInfo, dibBits, rowBytes);
        if (_dibSurface == null)
        {
            ReleaseDibResources();
            return false;
        }

        _dibWidth = pixelWidth;
        _dibHeight = pixelHeight;
        return true;
    }

    private void ReleaseDibResources()
    {
        _dibSurface?.Dispose();
        _dibSurface = null;
        _dibWidth = 0;
        _dibHeight = 0;

        if (_memDc != IntPtr.Zero && _oldBitmap != IntPtr.Zero)
        {
            Win32Native.SelectObject(_memDc, _oldBitmap);
            _oldBitmap = IntPtr.Zero;
        }

        if (_hBitmap != IntPtr.Zero)
        {
            Win32Native.DeleteObject(_hBitmap);
            _hBitmap = IntPtr.Zero;
        }

        if (_memDc != IntPtr.Zero)
        {
            Win32Native.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
    }

    private bool RenderAndPresent()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return false;

        if (_isRendering)
        {
            _needsRender = true;
            return false;
        }

        _isRendering = true;
        _dpiChangesInCurrentRender = 0;
        bool presented = false;
        bool shouldPostWake = false;
        try
        {
            for (int pass = 0; pass < MaxConsecutiveRenderPasses; pass++)
            {
                if (_disposed || !_isVisible || _hwnd == IntPtr.Zero)
                    break;

                _needsRender = false;

                if (!EnsureDibResources(_pixelWidth, _pixelHeight) || _dibSurface == null || _memDc == IntPtr.Zero)
                    break;

                SKCanvas skCanvas = _dibSurface.Canvas;
                skCanvas.Clear(SKColors.Transparent);
                skCanvas.Save();
                try
                {
                    if (Math.Abs(_dpiScale - 1f) > 0.001f)
                        skCanvas.Scale(_dpiScale, _dpiScale);

                    using (SkiaFontCache.SuppressLcdSubpixel())
                    using (var canvas = new SkiaMacCanvas(skCanvas) { PerformanceMode = _performanceModeProvider() })
                    {
                        var logicalSize = new MacSize(_boundsRelativeToOwner.Width, _boundsRelativeToOwner.Height);
                        RenderFrame?.Invoke(canvas, logicalSize, _dpiScale);
                    }
                }
                finally
                {
                    skCanvas.Restore();
                }

                if (_disposed || _dibSurface == null || _memDc == IntPtr.Zero || _hwnd == IntPtr.Zero)
                    break;

                _dibSurface.Flush();

                var dstPoint = new Win32Native.POINT { X = _screenX, Y = _screenY };
                var dstSize = new Win32Native.SIZE { cx = _pixelWidth, cy = _pixelHeight };
                var srcPoint = new Win32Native.POINT { X = 0, Y = 0 };
                var blend = new Win32Native.BLENDFUNCTION
                {
                    BlendOp = Win32Native.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = Win32Native.AC_SRC_ALPHA
                };

                presented = Win32Native.UpdateLayeredWindow(
                    _hwnd,
                    IntPtr.Zero,
                    ref dstPoint,
                    ref dstSize,
                    _memDc,
                    ref srcPoint,
                    0,
                    ref blend,
                    Win32Native.ULW_ALPHA);

                if (!_needsRender)
                    break;

                if (pass == MaxConsecutiveRenderPasses - 1)
                    shouldPostWake = true;
            }
        }
        finally
        {
            _isRendering = false;
            _dpiChangesInCurrentRender = 0;
            if (_disposed)
            {
                ReleaseDibResources();
            }
            else if ((shouldPostWake || _needsRender) && _isVisible && _hwnd != IntPtr.Zero)
            {
                _needsRender = true;
                Win32Native.PostMessageW(_hwnd, Win32Native.WM_MACUI_WAKE, IntPtr.Zero, IntPtr.Zero);
            }
        }

        return presented;
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        Interlocked.Increment(ref _wndProcDepth);
        try
        {
            switch (msg)
            {
                case Win32Native.WM_MOUSEACTIVATE:
                    return new IntPtr(Win32Native.MA_NOACTIVATE);

                case Win32Native.WM_ERASEBKGND:
                    return new IntPtr(1);

                case Win32Native.WM_SETCURSOR:
                {
                    int hitTest = Win32Native.LowWord(lParam);
                    if (hitTest == Win32Native.HTCLIENT && _arrowCursorHandle != IntPtr.Zero)
                    {
                        Win32Native.SetCursor(_arrowCursorHandle);
                        return new IntPtr(1);
                    }
                    break;
                }

                case Win32Native.WM_MOUSEMOVE:
                {
                    EnsureMouseTracking(hWnd);
                    MacPoint pos = ExtractClientDipPoint(lParam);
                    MacPointerButton button = ResolveActiveButton(wParam);
                    PointerMoved?.Invoke(new MacPointerEventArgs(pos, button, Win32Native.GetCurrentKeyModifiers()));
                    return IntPtr.Zero;
                }

                case Win32Native.WM_MOUSELEAVE:
                    _trackingMouse = false;
                    PointerExited?.Invoke();
                    return IntPtr.Zero;

                case Win32Native.WM_CAPTURECHANGED:
                {
                    if (lParam == hWnd)
                        break;

                    bool lostExternally = !_releasingCaptureInternally &&
                                          (_pressedButtonMask != 0 || _hasPointerCapture);
                    _pressedButtonMask = 0;
                    _hasPointerCapture = false;
                    if (lostExternally)
                        _trackingMouse = false;
                    return IntPtr.Zero;
                }

                case Win32Native.WM_LBUTTONDOWN:
                    HandlePointerButtonDown(hWnd, MacPointerButton.Left, lParam, clickCount: 1);
                    return IntPtr.Zero;

                case Win32Native.WM_LBUTTONDBLCLK:
                    HandlePointerButtonDown(hWnd, MacPointerButton.Left, lParam, clickCount: 2);
                    return IntPtr.Zero;

                case Win32Native.WM_LBUTTONUP:
                    HandlePointerButtonUp(MacPointerButton.Left, lParam);
                    return IntPtr.Zero;

                case Win32Native.WM_RBUTTONDOWN:
                    HandlePointerButtonDown(hWnd, MacPointerButton.Right, lParam, clickCount: 1);
                    return IntPtr.Zero;

                case Win32Native.WM_RBUTTONDBLCLK:
                    HandlePointerButtonDown(hWnd, MacPointerButton.Right, lParam, clickCount: 2);
                    return IntPtr.Zero;

                case Win32Native.WM_RBUTTONUP:
                    HandlePointerButtonUp(MacPointerButton.Right, lParam);
                    return IntPtr.Zero;

                case Win32Native.WM_MBUTTONDOWN:
                    HandlePointerButtonDown(hWnd, MacPointerButton.Middle, lParam, clickCount: 1);
                    return IntPtr.Zero;

                case Win32Native.WM_MBUTTONDBLCLK:
                    HandlePointerButtonDown(hWnd, MacPointerButton.Middle, lParam, clickCount: 2);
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
                    float dx = msg == Win32Native.WM_MOUSEHWHEEL ? (wheelSteps == 0f ? 0f : -wheelSteps) : 0f;
                    float dy = msg == Win32Native.WM_MOUSEWHEEL ? wheelSteps : 0f;
                    var pos = new MacPoint(pt.X / _dpiScale, pt.Y / _dpiScale);
                    ScrollWheel?.Invoke(new MacScrollEventArgs(pos, dx, dy, Win32Native.GetCurrentKeyModifiers()));
                    return IntPtr.Zero;
                }

                case Win32Native.WM_CANCELMODE:
                    ReleasePointerCaptureInternal();
                    if (_isVisible && !_disposed)
                        DismissRequested?.Invoke();
                    return IntPtr.Zero;

                case Win32Native.WM_ACTIVATE:
                {
                    bool active = Win32Native.LowWord(wParam) != 0;
                    if (!active && _isVisible && !_disposed)
                        DismissRequested?.Invoke();
                    return IntPtr.Zero;
                }

                case Win32Native.WM_ACTIVATEAPP:
                {
                    if (wParam == IntPtr.Zero && _isVisible && !_disposed)
                        DismissRequested?.Invoke();
                    return IntPtr.Zero;
                }

                case Win32Native.WM_DPICHANGED:
                {
                    if (!_enablePerMonitorDpi || _disposed || _inDpiChanged)
                        return IntPtr.Zero;

                    int newDpi = Win32Native.LowWord(wParam);
                    if (newDpi >= 72 && newDpi <= 960)
                    {
                        _inDpiChanged = true;
                        try
                        {
                            HandleDpiChanged(hWnd, newDpi / 96f, lParam);
                        }
                        finally
                        {
                            _inDpiChanged = false;
                        }
                    }
                    return IntPtr.Zero;
                }

                case Win32Native.WM_MACUI_WAKE:
                    if (_needsRender && _isVisible && !_disposed)
                        RenderAndPresent();
                    return IntPtr.Zero;

                case Win32Native.WM_CLOSE:
                    ReleasePointerCaptureInternal();
                    Win32Native.DestroyWindow(hWnd);
                    return IntPtr.Zero;

                case Win32Native.WM_DESTROY:
                    _isVisible = false;
                    _trackingMouse = false;
                    ReleasePointerCaptureInternal();
                    return IntPtr.Zero;

                case Win32Native.WM_NCDESTROY:
                    _wmDestroySeen = true;
                    _isVisible = false;
                    _trackingMouse = false;
                    _pressedButtonMask = 0;
                    _hasPointerCapture = false;
                    _hwnd = IntPtr.Zero;
                    s_livePopups.TryRemove(hWnd, out _);
                    if (!_isRendering)
                        ReleaseDibResources();
                    return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
            }

            return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
        }
        finally
        {
            if (Interlocked.Decrement(ref _wndProcDepth) == 0 && (_disposed || _wmDestroySeen))
                FinalizePinTeardown();
            GC.KeepAlive(_wndProcDelegate);
        }
    }

    private void HandlePointerButtonDown(IntPtr hWnd, MacPointerButton button, IntPtr lParam, int clickCount)
    {
        int buttonBit = GetButtonMask(button);
        if (_pressedButtonMask == 0)
        {
            Win32Native.SetCapture(hWnd);
            _hasPointerCapture = true;
        }
        _pressedButtonMask |= buttonBit;

        PointerPressed?.Invoke(new MacPointerEventArgs(
            ExtractClientDipPoint(lParam),
            button,
            Win32Native.GetCurrentKeyModifiers(),
            clickCount));
    }

    private void HandlePointerButtonUp(MacPointerButton button, IntPtr lParam)
    {
        int buttonBit = GetButtonMask(button);
        bool hadCapture = _pressedButtonMask != 0 || _hasPointerCapture;
        _pressedButtonMask &= ~buttonBit;
        if (hadCapture && _pressedButtonMask == 0)
        {
            ReleasePointerCaptureInternal();
        }

        PointerReleased?.Invoke(new MacPointerEventArgs(
            ExtractClientDipPoint(lParam),
            button,
            Win32Native.GetCurrentKeyModifiers(),
            clickCount: 1));
    }

    private void ReleasePointerCaptureInternal()
    {
        if (!_hasPointerCapture && _pressedButtonMask == 0)
            return;

        _pressedButtonMask = 0;
        bool hadCapture = _hasPointerCapture;
        _hasPointerCapture = false;
        if (!hadCapture)
            return;

        _releasingCaptureInternally = true;
        try
        {
            if (_hwnd != IntPtr.Zero && Win32Native.GetCapture() == _hwnd)
                Win32Native.ReleaseCapture();
        }
        finally
        {
            _releasingCaptureInternally = false;
        }
    }

    private static int GetButtonMask(MacPointerButton button) => button switch
    {
        MacPointerButton.Left => 1 << 0,
        MacPointerButton.Right => 1 << 1,
        MacPointerButton.Middle => 1 << 2,
        _ => 0
    };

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

    private MacPoint ExtractClientDipPoint(IntPtr lParam)
    {
        int x = Win32Native.SignedLowWord(lParam);
        int y = Win32Native.SignedHighWord(lParam);
        return new MacPoint(x / _dpiScale, y / _dpiScale);
    }

    private MacPointerButton ResolveActiveButton(IntPtr wParam)
    {
        int mk = Win32Native.LowWord(wParam);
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

    private static MacRect SanitizeBounds(MacRect rect)
    {
        float x = float.IsNaN(rect.X) || float.IsInfinity(rect.X) ? 0f : rect.X;
        float y = float.IsNaN(rect.Y) || float.IsInfinity(rect.Y) ? 0f : rect.Y;
        float w = float.IsNaN(rect.Width) || float.IsInfinity(rect.Width) || rect.Width <= 0f ? 1f : rect.Width;
        float h = float.IsNaN(rect.Height) || float.IsInfinity(rect.Height) || rect.Height <= 0f ? 1f : rect.Height;
        return new MacRect(x, y, w, h);
    }
}

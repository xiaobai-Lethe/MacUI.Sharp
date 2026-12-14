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

    private readonly IntPtr _ownerHwnd;
    private readonly Func<float> _dpiScaleProvider;
    private readonly Func<MacPerformanceMode> _performanceModeProvider;
    private readonly Action<Win32OsPopupWindow>? _onDisposed;
    private readonly IntPtr _hInstance;
    private readonly string _className;
    private readonly Win32Native.WndProcDelegate _wndProcDelegate;
    private readonly IntPtr _arrowCursorHandle;

    private GCHandle _wndProcPin;
    private bool _wndProcPinAllocated;
    private bool _classRegistered;
    private IntPtr _hwnd;
    private bool _wmDestroySeen;
    private int _wndProcDepth;

    private MacRect _boundsRelativeToOwner;
    private int _screenX;
    private int _screenY;
    private int _pixelWidth;
    private int _pixelHeight;
    private float _dpiScale = 1f;

    private IntPtr _screenDc;
    private IntPtr _memDc;
    private IntPtr _hBitmap;
    private IntPtr _oldBitmap;
    private SKSurface? _dibSurface;
    private int _dibWidth;
    private int _dibHeight;

    private bool _isVisible;
    private bool _trackingMouse;
    private bool _isRendering;
    private bool _needsRender;
    private bool _disposed;

    internal Win32OsPopupWindow(
        IntPtr ownerHwnd,
        Func<float> dpiScaleProvider,
        Func<MacPerformanceMode> performanceModeProvider,
        MacRect dipBoundsRelativeToOwner,
        Action<Win32OsPopupWindow>? onDisposed = null)
    {
        _ownerHwnd = ownerHwnd;
        _dpiScaleProvider = dpiScaleProvider ?? (() => 1f);
        _performanceModeProvider = performanceModeProvider ?? (() => MacPerformanceMode.Balanced);
        _onDisposed = onDisposed;
        _boundsRelativeToOwner = SanitizeBounds(dipBoundsRelativeToOwner);
        _hInstance = Win32Native.GetModuleHandleW(null);
        _className = $"MacUISharpPopup_{Guid.NewGuid():N}";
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
            RenderAndPresent();
        }
        else
        {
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

    public void Show()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        ComputePhysicalGeometry();
        _isVisible = true;
        _needsRender = false;

        // Upload premultiplied alpha frame BEFORE showing the layered popup to guarantee zero flicker.
        RenderAndPresent();

        Win32Native.ShowWindow(_hwnd, Win32Native.SW_SHOWNOACTIVATE);
    }

    public void Hide()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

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

        if (_isRendering)
        {
            _needsRender = true;
            Win32Native.PostMessageW(_hwnd, Win32Native.WM_MACUI_WAKE, IntPtr.Zero, IntPtr.Zero);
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

    public void Dispose()
    {
        if (_disposed)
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

        ReleaseDibResources();

        if (_hwnd != IntPtr.Zero)
        {
            IntPtr hwndToDestroy = _hwnd;
            _hwnd = IntPtr.Zero;
            try
            {
                if (Win32Native.IsWindow(hwndToDestroy))
                {
                    if (Win32Native.DestroyWindow(hwndToDestroy))
                        _wmDestroySeen = true;
                }
                else
                {
                    _wmDestroySeen = true;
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
        }

        if (_wndProcDepth == 0)
            FinalizeClassAndPinTeardown();
    }

    private void CreatePopupWindow()
    {
        _wndProcPin = GCHandle.Alloc(_wndProcDelegate);
        _wndProcPinAllocated = true;

        var wndClass = new Win32Native.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Native.WNDCLASSEXW>(),
            style = Win32Native.CS_DBLCLKS,
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = _hInstance,
            hCursor = _arrowCursorHandle,
            hbrBackground = IntPtr.Zero,
            lpszClassName = _className
        };

        ushort atom = Win32Native.RegisterClassExW(ref wndClass);
        if (atom == 0)
        {
            FinalizeClassAndPinTeardown();
            return;
        }

        _classRegistered = true;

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

        _hwnd = Win32Native.CreateWindowExW(
            exStyle,
            _className,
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

        if (_hwnd == IntPtr.Zero)
        {
            _wmDestroySeen = true;
            FinalizeClassAndPinTeardown();
        }
    }

    private void FinalizeClassAndPinTeardown()
    {
        bool windowGone = _wmDestroySeen || (_hwnd == IntPtr.Zero);
        if (!windowGone && _hwnd != IntPtr.Zero)
            windowGone = !Win32Native.IsWindow(_hwnd);

        if (!windowGone)
            return;

        if (_classRegistered)
        {
            _classRegistered = false;
            try
            {
                Win32Native.UnregisterClassW(_className, _hInstance);
            }
            catch
            {
                // Ignore class cleanup failures during shutdown.
            }
        }

        if (_wndProcPinAllocated)
        {
            _wndProcPinAllocated = false;
            if (_wndProcPin.IsAllocated)
                _wndProcPin.Free();
        }
    }

    private void ComputePhysicalGeometry()
    {
        float scale = _dpiScaleProvider();
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
            scale = _ownerHwnd != IntPtr.Zero ? Win32Native.QueryDpiScaleForWindow(_ownerHwnd) : 1f;
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
            scale = 1f;

        _dpiScale = scale;

        var origin = new Win32Native.POINT { X = 0, Y = 0 };
        if (PlatformInfo.IsWindows && _ownerHwnd != IntPtr.Zero && Win32Native.IsWindow(_ownerHwnd))
        {
            Win32Native.ClientToScreen(_ownerHwnd, ref origin);
        }

        _screenX = origin.X + (int)Math.Round(_boundsRelativeToOwner.X * _dpiScale);
        _screenY = origin.Y + (int)Math.Round(_boundsRelativeToOwner.Y * _dpiScale);
        _pixelWidth = MathHelper.Clamp((int)Math.Round(_boundsRelativeToOwner.Width * _dpiScale), 1, MaxPopupPixelDimension);
        _pixelHeight = MathHelper.Clamp((int)Math.Round(_boundsRelativeToOwner.Height * _dpiScale), 1, MaxPopupPixelDimension);
    }

    private bool EnsureDibResources(int pixelWidth, int pixelHeight)
    {
        if (_dibSurface != null && _dibWidth == pixelWidth && _dibHeight == pixelHeight)
            return true;

        ReleaseDibResources();

        _screenDc = Win32Native.GetDC(IntPtr.Zero);
        if (_screenDc == IntPtr.Zero)
            return false;

        _memDc = Win32Native.CreateCompatibleDC(_screenDc);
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
            _screenDc,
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

        if (_screenDc != IntPtr.Zero)
        {
            Win32Native.ReleaseDC(IntPtr.Zero, _screenDc);
            _screenDc = IntPtr.Zero;
        }
    }

    private void RenderAndPresent()
    {
        if (_disposed || _hwnd == IntPtr.Zero || !PlatformInfo.IsWindows)
            return;

        if (_isRendering)
        {
            _needsRender = true;
            return;
        }

        if (!EnsureDibResources(_pixelWidth, _pixelHeight) || _dibSurface == null)
            return;

        _isRendering = true;
        _needsRender = false;
        try
        {
            SKCanvas skCanvas = _dibSurface.Canvas;
            skCanvas.Clear(SKColors.Transparent);
            skCanvas.Save();
            if (Math.Abs(_dpiScale - 1f) > 0.001f)
                skCanvas.Scale(_dpiScale, _dpiScale);

            using (SkiaFontCache.SuppressLcdSubpixel())
            using (var canvas = new SkiaMacCanvas(skCanvas) { PerformanceMode = _performanceModeProvider() })
            {
                var logicalSize = new MacSize(_boundsRelativeToOwner.Width, _boundsRelativeToOwner.Height);
                RenderFrame?.Invoke(canvas, logicalSize, _dpiScale);
            }

            skCanvas.Restore();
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

            Win32Native.UpdateLayeredWindow(
                _hwnd,
                _screenDc,
                ref dstPoint,
                ref dstSize,
                _memDc,
                ref srcPoint,
                0,
                ref blend,
                Win32Native.ULW_ALPHA);
        }
        finally
        {
            _isRendering = false;
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        _wndProcDepth++;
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
                    int hitTest = Win32Native.LowWord(lParam) & 0xFFFF;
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

                case Win32Native.WM_LBUTTONDOWN:
                    PointerPressed?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Left,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 1));
                    return IntPtr.Zero;

                case Win32Native.WM_LBUTTONDBLCLK:
                    PointerPressed?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Left,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 2));
                    return IntPtr.Zero;

                case Win32Native.WM_LBUTTONUP:
                    PointerReleased?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Left,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 1));
                    return IntPtr.Zero;

                case Win32Native.WM_RBUTTONDOWN:
                    PointerPressed?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Right,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 1));
                    return IntPtr.Zero;

                case Win32Native.WM_RBUTTONDBLCLK:
                    PointerPressed?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Right,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 2));
                    return IntPtr.Zero;

                case Win32Native.WM_RBUTTONUP:
                    PointerReleased?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Right,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 1));
                    return IntPtr.Zero;

                case Win32Native.WM_MBUTTONDOWN:
                    PointerPressed?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Middle,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 1));
                    return IntPtr.Zero;

                case Win32Native.WM_MBUTTONDBLCLK:
                    PointerPressed?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Middle,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 2));
                    return IntPtr.Zero;

                case Win32Native.WM_MBUTTONUP:
                    PointerReleased?.Invoke(new MacPointerEventArgs(
                        ExtractClientDipPoint(lParam),
                        MacPointerButton.Middle,
                        Win32Native.GetCurrentKeyModifiers(),
                        clickCount: 1));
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
                    if (_isVisible && !_disposed)
                        DismissRequested?.Invoke();
                    return IntPtr.Zero;

                case Win32Native.WM_ACTIVATE:
                {
                    bool active = (Win32Native.LowWord(wParam) & 0xFFFF) != 0;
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

                case Win32Native.WM_MACUI_WAKE:
                    if (_needsRender && _isVisible && !_disposed)
                        RenderAndPresent();
                    return IntPtr.Zero;

                case Win32Native.WM_DESTROY:
                    _wmDestroySeen = true;
                    _isVisible = false;
                    _hwnd = IntPtr.Zero;
                    return IntPtr.Zero;
            }

            return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
        }
        finally
        {
            _wndProcDepth--;
            if (_disposed && _wndProcDepth == 0)
                FinalizeClassAndPinTeardown();
            GC.KeepAlive(_wndProcDelegate);
        }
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

    private MacPoint ExtractClientDipPoint(IntPtr lParam)
    {
        int x = Win32Native.SignedLowWord(lParam);
        int y = Win32Native.SignedHighWord(lParam);
        return new MacPoint(x / _dpiScale, y / _dpiScale);
    }

    private static MacPointerButton ResolveActiveButton(IntPtr wParam)
    {
        int mk = unchecked((int)(wParam.ToInt64() & 0xFFFFL));
        if ((mk & Win32Native.MK_LBUTTON) != 0)
            return MacPointerButton.Left;
        if ((mk & Win32Native.MK_RBUTTON) != 0)
            return MacPointerButton.Right;
        if ((mk & Win32Native.MK_MBUTTON) != 0)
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

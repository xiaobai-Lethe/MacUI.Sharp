using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Borderless 32-bit ARGB X11 <c>override_redirect</c> OS top-level popup window implementing
/// <see cref="IOsPopupWindow"/> for menus, dropdowns, and tooltips rendered outside the owner window's bounds.
/// Software-rasterizes Skia premultiplied BGRA via <c>XCreateImage</c>/<c>XPutImage</c> with
/// <see cref="SKPixelGeometry.Unknown"/> and <see cref="SkiaFontCache.SuppressLcdSubpixel"/> to keep
/// translucent rounded edges free of subpixel color fringing.
/// </summary>
internal sealed class X11OsPopupWindow : IOsPopupWindow
{
    private const long DoubleClickThresholdMs = 400;
    private const float DoubleClickMaxDistancePx = 4f;
    private const int MaxPopupDimensionPx = 8192;
    private const int MaxReentrantRenderPasses = 2;

    private static readonly object s_popupsLock = new();
    private static readonly Dictionary<IntPtr, X11OsPopupWindow> s_activePopups = new();

    private readonly int _uiThreadId;
    private readonly object _renderSync = new();
    private readonly IntPtr _display;
    private readonly int _screen;
    private readonly IntPtr _rootWindow;
    private readonly IntPtr _ownerWindow;
    private readonly Func<float> _dpiScaleProvider;
    private readonly Func<MacPerformanceMode> _performanceModeProvider;
    private readonly Action<X11OsPopupWindow>? _onDisposed;
    private readonly IntPtr _visual;
    private readonly uint _depth;
    private readonly bool _has32BitArgb;

    private IntPtr _colormap;
    private IntPtr _gc;
    private IntPtr _popupWindow;
    private MacRect _boundsRelativeToOwner;
    private int _pixelWidth;
    private int _pixelHeight;
    private IntPtr _nativePixelBuffer;
    private int _nativeBufferCapacity;
    private IntPtr _cachedXImage;
    private SKSurface? _surface;
    private bool _isDirectBuffer;
    private volatile bool _isVisible;
    private volatile bool _needsRender;
    private volatile bool _isRendering;
    private int _renderQueued;
    private int _nativeUseDepth;
    private bool _nativeResourcesDisposed;
    private int _disposeRequested;
    private volatile bool _disposed;

    private uint _pressedButtonMask;
    private bool _hasLastClick;
    private long _lastClickTimeMs;
    private uint _lastClickButton;
    private int _lastClickCount;
    private MacPoint _lastClickPos;

    public X11OsPopupWindow(
        IntPtr display,
        int screen,
        IntPtr rootWindow,
        IntPtr ownerWindow,
        Func<float> dpiScaleProvider,
        Func<MacPerformanceMode> performanceModeProvider,
        MacRect dipBoundsRelativeToOwner,
        Action<X11OsPopupWindow>? onDisposed = null)
    {
        if (display == IntPtr.Zero)
            throw new ArgumentException("X11 display handle is null.", nameof(display));
        if (rootWindow == IntPtr.Zero)
            throw new ArgumentException("X11 root window handle is null.", nameof(rootWindow));

        _uiThreadId = Environment.CurrentManagedThreadId;
        _display = display;
        _screen = screen;
        _rootWindow = rootWindow;
        _ownerWindow = ownerWindow;
        _dpiScaleProvider = dpiScaleProvider ?? (() => 1f);
        _performanceModeProvider = performanceModeProvider ?? (() => MacPerformanceMode.Balanced);
        _onDisposed = onDisposed;
        _boundsRelativeToOwner = SanitizeBounds(dipBoundsRelativeToOwner);

        float scale = GetSafeDpiScale();
        ComputeTargetScreenGeometry(_boundsRelativeToOwner, scale, out int screenX, out int screenY, out _pixelWidth, out _pixelHeight);

        X11Native.XVisualInfo visualInfo;
        _has32BitArgb = X11Native.XMatchVisualInfo(_display, _screen, 32, X11Native.TrueColor, out visualInfo) != 0;
        if (_has32BitArgb)
        {
            _visual = visualInfo.visual;
            _depth = 32u;
        }
        else
        {
            int defaultDepth = X11Native.XDefaultDepth(_display, _screen);
            _visual = X11Native.XDefaultVisual(_display, _screen);
            _depth = (uint)(defaultDepth > 0 ? defaultDepth : 24);
        }

        _colormap = X11Native.XCreateColormap(_display, _rootWindow, _visual, X11Native.AllocNone);

        var attrs = new X11Native.XSetWindowAttributes
        {
            colormap = _colormap,
            background_pixel = IntPtr.Zero,
            border_pixel = IntPtr.Zero,
            override_redirect = 1,
            save_under = 1,
            event_mask = new IntPtr(
                X11Native.ExposureMask |
                X11Native.StructureNotifyMask |
                X11Native.ButtonPressMask |
                X11Native.ButtonReleaseMask |
                X11Native.PointerMotionMask |
                X11Native.EnterWindowMask |
                X11Native.LeaveWindowMask |
                X11Native.FocusChangeMask |
                X11Native.KeyPressMask)
        };

        ulong valueMask =
            X11Native.CWColormap |
            X11Native.CWBackPixel |
            X11Native.CWBorderPixel |
            X11Native.CWOverrideRedirect |
            X11Native.CWSaveUnder |
            X11Native.CWEventMask;

        _popupWindow = X11Native.XCreateWindow(
            _display,
            _rootWindow,
            screenX,
            screenY,
            (uint)_pixelWidth,
            (uint)_pixelHeight,
            0,
            (int)_depth,
            (uint)X11Native.InputOutput,
            _visual,
            new UIntPtr(valueMask),
            ref attrs);

        if (_popupWindow == IntPtr.Zero)
        {
            if (_colormap != IntPtr.Zero)
                X11Native.XFreeColormap(_display, _colormap);
            throw new InvalidOperationException("XCreateWindow failed to create X11 OS popup window.");
        }

        ApplyPopupWindowTypeHint();
        if (_ownerWindow != IntPtr.Zero)
        {
            try
            {
                X11Native.XSetTransientForHint(_display, _popupWindow, _ownerWindow);
            }
            catch
            {
                // Ignore transient-for errors on minimal window managers.
            }
        }

        _gc = X11Native.XCreateGC(_display, _popupWindow, UIntPtr.Zero, IntPtr.Zero);
        RebuildSurfaceAndXImage(_pixelWidth, _pixelHeight);

        lock (s_popupsLock)
        {
            s_activePopups[_popupWindow] = this;
        }

        X11Native.XFlush(_display);
    }

    internal IntPtr NativeHandle => _popupWindow;

    /// <inheritdoc />
    public MacRect BoundsRelativeToOwner => _boundsRelativeToOwner;

    /// <inheritdoc />
    public bool IsVisible => _isVisible && !_disposed && _popupWindow != IntPtr.Zero;

    /// <inheritdoc />
    public event Action<IMacCanvas, MacSize, float>? RenderFrame;

    /// <inheritdoc />
    public event Action<MacPointerEventArgs>? PointerMoved;

    /// <inheritdoc />
    public event Action<MacPointerEventArgs>? PointerPressed;

    /// <inheritdoc />
    public event Action<MacPointerEventArgs>? PointerReleased;

    /// <inheritdoc />
    public event Action<MacScrollEventArgs>? ScrollWheel;

    /// <inheritdoc />
    public event Action? PointerExited;

    /// <inheritdoc />
    public event Action? DismissRequested;

    /// <summary>
    /// Routes an X11 event received on the shared display connection to the matching active
    /// <see cref="X11OsPopupWindow"/>, returning <see langword="true"/> when handled.
    /// </summary>
    internal static bool TryDispatchEvent(ref X11Native.XEvent ev)
    {
        IntPtr targetWindow = ev.AnyEvent.window;
        if (targetWindow == IntPtr.Zero)
            return false;

        X11OsPopupWindow? popup;
        lock (s_popupsLock)
        {
            if (!s_activePopups.TryGetValue(targetWindow, out popup))
                return false;
        }

        popup.ProcessEvent(ref ev);
        return true;
    }

    /// <summary>
    /// Renders all visible <see cref="X11OsPopupWindow"/> instances that currently have pending invalidations.
    /// </summary>
    internal static void RenderDirtyPopups()
    {
        X11OsPopupWindow[] snapshot;
        lock (s_popupsLock)
        {
            if (s_activePopups.Count == 0)
                return;

            snapshot = new X11OsPopupWindow[s_activePopups.Count];
            int index = 0;
            foreach (X11OsPopupWindow popup in s_activePopups.Values)
            {
                snapshot[index++] = popup;
            }
        }

        for (int i = 0; i < snapshot.Length; i++)
        {
            X11OsPopupWindow popup = snapshot[i];
            if (popup._needsRender && popup.IsVisible)
                popup.RenderNow();
        }
    }

    /// <inheritdoc />
    public void UpdateBounds(MacRect dipBoundsRelativeToOwner)
    {
        if (!TryEnterNativeUse())
            return;

        bool shouldInvalidate = false;
        try
        {
            if (_popupWindow == IntPtr.Zero)
                return;

            _boundsRelativeToOwner = SanitizeBounds(dipBoundsRelativeToOwner);
            float scale = GetSafeDpiScale();
            ComputeTargetScreenGeometry(_boundsRelativeToOwner, scale, out int screenX, out int screenY, out int nextW, out int nextH);

            bool sizeChanged = nextW != _pixelWidth || nextH != _pixelHeight;
            if (sizeChanged)
            {
                RebuildSurfaceAndXImage(nextW, nextH);
            }

            X11Native.XMoveResizeWindow(_display, _popupWindow, screenX, screenY, (uint)_pixelWidth, (uint)_pixelHeight);
            X11Native.XFlush(_display);

            shouldInvalidate = _isVisible && !_disposed;
        }
        finally
        {
            ExitNativeUse();
        }

        if (shouldInvalidate)
            Invalidate();
    }

    /// <inheritdoc />
    public void Show()
    {
        if (!TryEnterNativeUse())
            return;

        bool hasPendingFollowUp = false;
        try
        {
            if (_popupWindow == IntPtr.Zero)
                return;

            float scale = GetSafeDpiScale();
            ComputeTargetScreenGeometry(_boundsRelativeToOwner, scale, out int screenX, out int screenY, out int nextW, out int nextH);

            if (nextW != _pixelWidth || nextH != _pixelHeight)
                RebuildSurfaceAndXImage(nextW, nextH);

            X11Native.XMoveResizeWindow(_display, _popupWindow, screenX, screenY, (uint)_pixelWidth, (uint)_pixelHeight);

            bool wasVisible = _isVisible;
            _isVisible = true;
            _needsRender = false;
            Interlocked.Exchange(ref _renderQueued, 0);

            if (!wasVisible)
            {
                RenderBufferOnly();

                if (_disposed || !_isVisible || _popupWindow == IntPtr.Zero)
                    return;

                IntPtr bgPixmap = IntPtr.Zero;
                if (_has32BitArgb && _gc != IntPtr.Zero && _cachedXImage != IntPtr.Zero)
                {
                    try
                    {
                        bgPixmap = X11Native.XCreatePixmap(_display, _popupWindow, (uint)_pixelWidth, (uint)_pixelHeight, _depth);
                        if (bgPixmap != IntPtr.Zero)
                        {
                            X11Native.XPutImage(_display, bgPixmap, _gc, _cachedXImage, 0, 0, 0, 0, (uint)_pixelWidth, (uint)_pixelHeight);
                            X11Native.XSetWindowBackgroundPixmap(_display, _popupWindow, bgPixmap);
                        }
                    }
                    catch
                    {
                        if (bgPixmap != IntPtr.Zero)
                        {
                            try { X11Native.XFreePixmap(_display, bgPixmap); } catch { }
                            bgPixmap = IntPtr.Zero;
                        }
                    }
                }

                X11Native.XMapRaised(_display, _popupWindow);
                PresentBufferToWindow();

                if (bgPixmap != IntPtr.Zero)
                {
                    try
                    {
                        X11Native.XSetWindowBackgroundPixmap(_display, _popupWindow, IntPtr.Zero);
                        X11Native.XFreePixmap(_display, bgPixmap);
                    }
                    catch
                    {
                        // Ignore non-fatal background pixmap cleanup errors.
                    }
                }

                X11Native.XFlush(_display);
                hasPendingFollowUp = _needsRender && !_disposed && _isVisible && _popupWindow != IntPtr.Zero;
            }
            else
            {
                X11Native.XRaiseWindow(_display, _popupWindow);
                RenderNow();
            }
        }
        finally
        {
            ExitNativeUse();
        }

        if (hasPendingFollowUp)
            QueueDeferredRender();
    }

    /// <inheritdoc />
    public void Hide()
    {
        if (!TryEnterNativeUse())
            return;

        try
        {
            if (_popupWindow == IntPtr.Zero || !_isVisible)
                return;

            _isVisible = false;
            _needsRender = false;
            _pressedButtonMask = 0;
            Interlocked.Exchange(ref _renderQueued, 0);

            X11Native.XUnmapWindow(_display, _popupWindow);
            X11Native.XFlush(_display);
        }
        finally
        {
            ExitNativeUse();
        }
    }

    /// <inheritdoc />
    public void Invalidate()
    {
        if (_disposed || !_isVisible || _popupWindow == IntPtr.Zero)
            return;

        _needsRender = true;
        if (_isRendering)
            return;

        if (!QueueDeferredRender() && Environment.CurrentManagedThreadId == _uiThreadId)
            RenderIfNeeded();
    }

    internal void SyncPositionWithOwner()
    {
        if (!TryEnterNativeUse())
            return;

        try
        {
            if (!_isVisible || _popupWindow == IntPtr.Zero)
                return;

            float scale = GetSafeDpiScale();
            ComputeTargetScreenGeometry(_boundsRelativeToOwner, scale, out int screenX, out int screenY, out int nextW, out int nextH);
            if (nextW != _pixelWidth || nextH != _pixelHeight)
            {
                RebuildSurfaceAndXImage(nextW, nextH);
                X11Native.XMoveResizeWindow(_display, _popupWindow, screenX, screenY, (uint)_pixelWidth, (uint)_pixelHeight);
                RenderNow();
            }
            else
            {
                X11Native.XMoveWindow(_display, _popupWindow, screenX, screenY);
                X11Native.XFlush(_display);
            }
        }
        finally
        {
            ExitNativeUse();
        }
    }

    internal void RequestDismissFromOwner()
    {
        if (_disposed || !_isVisible)
            return;

        _pressedButtonMask = 0;
        DismissRequested?.Invoke();
    }

    internal void ProcessEvent(ref X11Native.XEvent ev)
    {
        if (!TryEnterNativeUse())
            return;

        try
        {
            float scale = GetSafeDpiScale();
            switch (ev.type)
            {
                case X11Native.Expose:
                    if (ev.ExposeEvent.count == 0 && _isVisible)
                        RenderNow();
                    break;

                case X11Native.MotionNotify:
                {
                    var pos = new MacPoint(ev.MotionEvent.x / scale, ev.MotionEvent.y / scale);
                    uint liveButtons = ev.MotionEvent.state &
                        (X11Native.Button1Mask | X11Native.Button2Mask | X11Native.Button3Mask);
                    uint effectiveMask = liveButtons != 0 ? liveButtons : _pressedButtonMask;
                    MacPointerButton btn = ResolvePointerButtonFromMask(effectiveMask);
                    PointerMoved?.Invoke(new MacPointerEventArgs(pos, btn, X11Native.MapModifiers(ev.MotionEvent.state)));
                    break;
                }

                case X11Native.ButtonPress:
                {
                    var pos = new MacPoint(ev.ButtonEvent.x / scale, ev.ButtonEvent.y / scale);
                    MacKeyModifiers mods = X11Native.MapModifiers(ev.ButtonEvent.state);
                    uint button = ev.ButtonEvent.button;

                    if (button == 4 || button == 5 || button == 6 || button == 7)
                    {
                        float dx = button == 6 ? 1f : button == 7 ? -1f : 0f;
                        float dy = button == 4 ? 1f : button == 5 ? -1f : 0f;
                        ScrollWheel?.Invoke(new MacScrollEventArgs(pos, dx, dy, mods));
                        break;
                    }

                    UpdatePressedButtonMask(button, isPressed: true);
                    MacPointerButton macBtn = MapMouseButton(button);
                    if (macBtn != MacPointerButton.None)
                    {
                        int clickCount = ResolveClickCount(button, pos, ev.ButtonEvent.time.ToInt64());
                        PointerPressed?.Invoke(new MacPointerEventArgs(pos, macBtn, mods, clickCount));
                    }
                    break;
                }

                case X11Native.ButtonRelease:
                {
                    UpdatePressedButtonMask(ev.ButtonEvent.button, isPressed: false);
                    MacPointerButton macBtn = MapMouseButton(ev.ButtonEvent.button);
                    if (macBtn != MacPointerButton.None)
                    {
                        var pos = new MacPoint(ev.ButtonEvent.x / scale, ev.ButtonEvent.y / scale);
                        PointerReleased?.Invoke(new MacPointerEventArgs(
                            pos,
                            macBtn,
                            X11Native.MapModifiers(ev.ButtonEvent.state),
                            1));
                    }
                    break;
                }

                case X11Native.LeaveNotify:
                    PointerExited?.Invoke();
                    break;

                case X11Native.FocusOut:
                    _pressedButtonMask = 0;
                    DismissRequested?.Invoke();
                    break;

                case X11Native.KeyPress:
                {
                    var keyEvent = ev.KeyEvent;
                    ulong keysym = unchecked((ulong)X11Native.XLookupKeysym(ref keyEvent, 0).ToInt64());
                    if (keysym == X11Native.XK_Escape)
                        DismissRequested?.Invoke();
                    break;
                }

                case X11Native.DestroyNotify:
                    UnregisterActivePopup();
                    _popupWindow = IntPtr.Zero;
                    _isVisible = false;
                    DismissRequested?.Invoke();
                    break;
            }
        }
        finally
        {
            ExitNativeUse();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        bool firstDispose = Interlocked.Exchange(ref _disposeRequested, 1) == 0;
        if (firstDispose)
        {
            lock (_renderSync)
            {
                _disposed = true;
                _isVisible = false;
                _needsRender = false;
            }

            Interlocked.Exchange(ref _renderQueued, 0);
            UnregisterActivePopup();
        }

        try
        {
            if (Environment.CurrentManagedThreadId == _uiThreadId)
            {
                ReleaseNativeResourcesSafely();
            }
            else if (firstDispose)
            {
                if (!TryPostToUiThread(ReleaseNativeResourcesSafely))
                {
                    // No active UI dispatcher/host; release only if no in-flight UI operation holds native memory.
                    ReleaseNativeResourcesSafely();
                }
            }
        }
        finally
        {
            if (firstDispose)
                _onDisposed?.Invoke(this);
        }
    }

    private bool TryEnterNativeUse()
    {
        lock (_renderSync)
        {
            if (_disposed || _nativeResourcesDisposed)
                return false;

            _nativeUseDepth++;
            return true;
        }
    }

    private void ExitNativeUse()
    {
        bool shouldFinalizeNative = false;
        lock (_renderSync)
        {
            if (_nativeUseDepth > 0)
                _nativeUseDepth--;

            if (_nativeUseDepth == 0 &&
                _disposed &&
                !_nativeResourcesDisposed &&
                Environment.CurrentManagedThreadId == _uiThreadId)
            {
                shouldFinalizeNative = true;
            }
        }

        if (shouldFinalizeNative)
            ReleaseNativeResourcesSafely();
    }

    private void ReleaseNativeResourcesSafely()
    {
        lock (_renderSync)
        {
            if (_nativeResourcesDisposed || _nativeUseDepth > 0)
                return;

            _nativeResourcesDisposed = true;

            try
            {
                _surface?.Dispose();
                _surface = null;

                ReleaseCachedXImage();

                if (_nativePixelBuffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(_nativePixelBuffer);
                    _nativePixelBuffer = IntPtr.Zero;
                    _nativeBufferCapacity = 0;
                }

                if (_gc != IntPtr.Zero && PlatformInfo.IsLinux && _display != IntPtr.Zero)
                {
                    X11Native.XFreeGC(_display, _gc);
                    _gc = IntPtr.Zero;
                }

                if (_popupWindow != IntPtr.Zero && PlatformInfo.IsLinux && _display != IntPtr.Zero)
                {
                    X11Native.XUnmapWindow(_display, _popupWindow);
                    X11Native.XDestroyWindow(_display, _popupWindow);
                    _popupWindow = IntPtr.Zero;
                }

                if (_colormap != IntPtr.Zero && PlatformInfo.IsLinux && _display != IntPtr.Zero)
                {
                    X11Native.XFreeColormap(_display, _colormap);
                    _colormap = IntPtr.Zero;
                }

                if (PlatformInfo.IsLinux && _display != IntPtr.Zero)
                    X11Native.XFlush(_display);
            }
            catch
            {
                // Ignore non-fatal X11 teardown errors during shutdown.
            }
        }
    }

    private bool QueueDeferredRender()
    {
        if (_disposed || !_isVisible || _popupWindow == IntPtr.Zero)
            return false;

        if (Interlocked.CompareExchange(ref _renderQueued, 1, 0) != 0)
            return true;

        if (TryPostToUiThread(RenderIfNeeded))
            return true;

        Interlocked.Exchange(ref _renderQueued, 0);
        return false;
    }

    private static bool TryPostToUiThread(Action action)
    {
        if (MacDispatcher.IsBound)
        {
            try
            {
                MacDispatcher.Post(action);
                return true;
            }
            catch
            {
                // Fall through to host or dirty-popup tick.
            }
        }

        LinuxPlatformHost? activeHost = LinuxPlatformHost.ActiveHost;
        if (activeHost != null)
        {
            try
            {
                activeHost.PostToUiThread(action);
                return true;
            }
            catch
            {
                // No active host queue available.
            }
        }

        return false;
    }

    private void RenderIfNeeded()
    {
        Interlocked.Exchange(ref _renderQueued, 0);
        if (_disposed || !_isVisible || !_needsRender)
            return;

        RenderNow();
    }

    private void RenderNow()
    {
        if (_isRendering || !TryEnterNativeUse())
            return;

        try
        {
            if (!_isVisible || _popupWindow == IntPtr.Zero)
                return;

            for (int pass = 0; pass < MaxReentrantRenderPasses; pass++)
            {
                if (_disposed || !_isVisible || _popupWindow == IntPtr.Zero)
                    break;

                _needsRender = false;
                RenderBufferOnly();

                if (_disposed || !_isVisible || _popupWindow == IntPtr.Zero)
                    break;

                PresentBufferToWindow();
                X11Native.XFlush(_display);

                if (!_needsRender)
                    break;
            }
        }
        finally
        {
            bool hasPendingRender = _needsRender && !_disposed && _isVisible && _popupWindow != IntPtr.Zero;
            ExitNativeUse();

            // If RenderFrame() called Invalidate() again after exhausting bounded passes,
            // keep _needsRender set for RenderDirtyPopups() and schedule a deferred UI tick.
            if (hasPendingRender)
                QueueDeferredRender();
        }
    }

    private void RenderBufferOnly()
    {
        if (_disposed || _surface == null || _pixelWidth <= 0 || _pixelHeight <= 0)
            return;

        _isRendering = true;
        try
        {
            float scale = GetSafeDpiScale();
            var dipSize = new MacSize(_pixelWidth / scale, _pixelHeight / scale);

            _surface.Canvas.Clear(SKColors.Transparent);
            using (SkiaFontCache.SuppressLcdSubpixel())
            using (var canvas = new SkiaMacCanvas(_surface.Canvas) { PerformanceMode = _performanceModeProvider() })
            {
                canvas.Save();
                if (Math.Abs(scale - 1f) > 0.001f)
                    canvas.Scale(scale, scale);

                try
                {
                    RenderFrame?.Invoke(canvas, dipSize, scale);
                }
                finally
                {
                    canvas.Restore();
                }
            }

            if (_disposed || _surface == null)
                return;

            _surface.Flush();

            if (!_isDirectBuffer && _nativePixelBuffer != IntPtr.Zero)
            {
                var dstInfo = new SKImageInfo(_pixelWidth, _pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
                _surface.ReadPixels(dstInfo, _nativePixelBuffer, _pixelWidth * 4, 0, 0);
            }
        }
        finally
        {
            _isRendering = false;
        }
    }

    private void PresentBufferToWindow()
    {
        if (_disposed ||
            !PlatformInfo.IsLinux ||
            _display == IntPtr.Zero ||
            _popupWindow == IntPtr.Zero ||
            _gc == IntPtr.Zero ||
            _cachedXImage == IntPtr.Zero ||
            _pixelWidth <= 0 ||
            _pixelHeight <= 0)
        {
            return;
        }

        X11Native.XPutImage(
            _display,
            _popupWindow,
            _gc,
            _cachedXImage,
            0,
            0,
            0,
            0,
            (uint)_pixelWidth,
            (uint)_pixelHeight);
    }

    private void RebuildSurfaceAndXImage(int width, int height)
    {
        int safeW = Math.Max(1, Math.Min(width, MaxPopupDimensionPx));
        int safeH = Math.Max(1, Math.Min(height, MaxPopupDimensionPx));
        int rowBytes = checked(safeW * 4);
        int requiredBytes = checked(rowBytes * safeH);

        IntPtr oldBuffer = _nativePixelBuffer;
        bool needNewBuffer = requiredBytes > _nativeBufferCapacity || oldBuffer == IntPtr.Zero;
        IntPtr targetBuffer = needNewBuffer ? Marshal.AllocHGlobal(requiredBytes) : oldBuffer;
        bool adoptedNewBuffer = false;

        try
        {
            ReleaseCachedXImage();

            _surface?.Dispose();
            _surface = null;

            var info = new SKImageInfo(safeW, safeH, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var props = new SKSurfaceProperties(SKPixelGeometry.Unknown);
            SKSurface? directSurface = SKSurface.Create(info, targetBuffer, rowBytes, props)
                ?? SKSurface.Create(info, targetBuffer, rowBytes);

            if (directSurface != null)
            {
                _surface = directSurface;
                _isDirectBuffer = true;
            }
            else
            {
                _surface = SKSurface.Create(info, props) ?? SKSurface.Create(info);
                _isDirectBuffer = false;
            }

            if (needNewBuffer)
            {
                _nativePixelBuffer = targetBuffer;
                _nativeBufferCapacity = requiredBytes;
                adoptedNewBuffer = true;
            }

            _pixelWidth = safeW;
            _pixelHeight = safeH;

            if (PlatformInfo.IsLinux && _display != IntPtr.Zero && _nativePixelBuffer != IntPtr.Zero)
            {
                _cachedXImage = X11Native.XCreateImage(
                    _display,
                    _visual,
                    _depth,
                    X11Native.ZPixmap,
                    0,
                    _nativePixelBuffer,
                    (uint)_pixelWidth,
                    (uint)_pixelHeight,
                    32,
                    rowBytes);
            }
        }
        catch
        {
            if (needNewBuffer && !adoptedNewBuffer && targetBuffer != IntPtr.Zero)
                Marshal.FreeHGlobal(targetBuffer);
            throw;
        }
        finally
        {
            if (needNewBuffer && adoptedNewBuffer && oldBuffer != IntPtr.Zero)
                Marshal.FreeHGlobal(oldBuffer);
        }
    }

    private void ReleaseCachedXImage()
    {
        if (_cachedXImage != IntPtr.Zero)
        {
            // Free only the XImage header struct; _nativePixelBuffer remains owned by this popup.
            X11Native.XFree(_cachedXImage);
            _cachedXImage = IntPtr.Zero;
        }
    }

    private void ApplyPopupWindowTypeHint()
    {
        if (!PlatformInfo.IsLinux || _display == IntPtr.Zero || _popupWindow == IntPtr.Zero)
            return;

        try
        {
            IntPtr windowTypeAtom = X11Native.XInternAtom(_display, "_NET_WM_WINDOW_TYPE", false);
            IntPtr popupMenuAtom = X11Native.XInternAtom(_display, "_NET_WM_WINDOW_TYPE_POPUP_MENU", false);
            if (windowTypeAtom == IntPtr.Zero || popupMenuAtom == IntPtr.Zero)
                return;

            IntPtr mem = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                Marshal.WriteIntPtr(mem, popupMenuAtom);
                X11Native.XChangeProperty(
                    _display,
                    _popupWindow,
                    windowTypeAtom,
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
            // Ignore non-fatal EWMH window-type hint errors on minimal window managers.
        }
    }

    private void ComputeTargetScreenGeometry(
        MacRect dipBoundsRelativeToOwner,
        float dpiScale,
        out int screenX,
        out int screenY,
        out int pixelWidth,
        out int pixelHeight)
    {
        int ownerRootX = 0;
        int ownerRootY = 0;

        if (_ownerWindow != IntPtr.Zero && PlatformInfo.IsLinux)
        {
            try
            {
                if (X11Native.XTranslateCoordinates(_display, _ownerWindow, _rootWindow, 0, 0, out int tx, out int ty, out _))
                {
                    ownerRootX = tx;
                    ownerRootY = ty;
                }
                else if (X11Native.XGetWindowAttributes(_display, _ownerWindow, out X11Native.XWindowAttributes attrs) != 0)
                {
                    ownerRootX = attrs.x;
                    ownerRootY = attrs.y;
                }
            }
            catch
            {
                // Keep (0, 0) fallback if owner translation fails.
            }
        }

        screenX = ownerRootX + (int)Math.Round(dipBoundsRelativeToOwner.X * dpiScale);
        screenY = ownerRootY + (int)Math.Round(dipBoundsRelativeToOwner.Y * dpiScale);
        pixelWidth = Math.Max(1, Math.Min(MaxPopupDimensionPx, (int)Math.Round(dipBoundsRelativeToOwner.Width * dpiScale)));
        pixelHeight = Math.Max(1, Math.Min(MaxPopupDimensionPx, (int)Math.Round(dipBoundsRelativeToOwner.Height * dpiScale)));
    }

    private float GetSafeDpiScale()
    {
        float scale = _dpiScaleProvider();
        return float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f ? 1f : scale;
    }

    private static MacRect SanitizeBounds(MacRect rect)
    {
        float x = float.IsNaN(rect.X) || float.IsInfinity(rect.X) ? 0f : rect.X;
        float y = float.IsNaN(rect.Y) || float.IsInfinity(rect.Y) ? 0f : rect.Y;
        float w = float.IsNaN(rect.Width) || float.IsInfinity(rect.Width) || rect.Width < 1f ? 1f : rect.Width;
        float h = float.IsNaN(rect.Height) || float.IsInfinity(rect.Height) || rect.Height < 1f ? 1f : rect.Height;
        return new MacRect(x, y, w, h);
    }

    private void UnregisterActivePopup()
    {
        IntPtr handle = _popupWindow;
        if (handle == IntPtr.Zero)
            return;

        lock (s_popupsLock)
        {
            if (s_activePopups.TryGetValue(handle, out X11OsPopupWindow? existing) && ReferenceEquals(existing, this))
                s_activePopups.Remove(handle);
        }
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
            clickCount = _lastClickCount >= 3 ? 1 : _lastClickCount + 1;
        else
            clickCount = 1;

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
}

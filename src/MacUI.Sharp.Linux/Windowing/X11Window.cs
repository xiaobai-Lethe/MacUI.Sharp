using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux X11 desktop window supporting 32-bit ARGB TrueColor visuals, borderless CSD chrome,
/// <c>_NET_WM_MOVERESIZE</c> drag/resize, DPI scaling, and GPU/CPU presentation.
/// </summary>
public sealed class X11Window : IPlatformWindow
{
    private const float DefaultResizeBorderDip = 6f;
    private const long DoubleClickThresholdMs = 400;
    private const float DoubleClickMaxDistancePx = 4f;
    private const int X11MapNotify = 19;

    private readonly IntPtr _display;
    private readonly int _screen;
    private readonly IntPtr _rootWindow;
    private readonly MacWindowOptions _windowOptions;
    private readonly MacPlatformOptions _platformOptions;
    private readonly IntPtr _colormap;
    private readonly IntPtr _visualInfoPtr;
    private readonly bool _has32BitArgb;
    private readonly ISurfacePresenter _presenter;
    private readonly X11Clipboard _clipboard;

    private readonly IntPtr _wmDeleteWindowAtom;
    private readonly IntPtr _netWmStateAtom;
    private readonly IntPtr _netWmStateMaxHorzAtom;
    private readonly IntPtr _netWmStateMaxVertAtom;
    private readonly IntPtr _netWmMoveResizeAtom;

    private IntPtr _window;
    private IntPtr _currentCursor;
    private IntPtr _xim;
    private IntPtr _xic;
    private MacRect _imeCaretRectDip;
    private int _imeSpotX;
    private int _imeSpotY;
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
    private bool _hasLastClick;
    private long _lastClickTimeMs;
    private uint _lastClickButton;
    private int _lastClickCount;
    private MacPoint _lastClickPos;
    private MacWindowMinimizeEffect _minimizeEffect;
    private int _minimizeEffectDurationMs;
    private readonly int _meshColumns;
    private readonly int _meshRows;
    private bool _isPlayingTransition;
    private SKImage? _minimizedSnapshot;
    private MacRect _preMinimizeScreenRect;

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
        _meshColumns = MathHelper.Clamp(transitions.MeshColumns > 0 ? transitions.MeshColumns : 24, 4, 128);
        _meshRows = MathHelper.Clamp(transitions.MeshRows > 0 ? transitions.MeshRows : 32, 4, 128);

        _screen = X11Native.XDefaultScreen(_display);
        _rootWindow = X11Native.XRootWindow(_display, _screen);
        _dpiScale = _platformOptions.EnablePerMonitorDpi ? X11Native.QueryDpiScale(_display) : 1f;

        _pixelWidth = Math.Max(1, (int)Math.Round(_windowOptions.Width * _dpiScale));
        _pixelHeight = Math.Max(1, (int)Math.Round(_windowOptions.Height * _dpiScale));

        X11Native.XVisualInfo visualInfo;
        _has32BitArgb = X11Native.XMatchVisualInfo(_display, _screen, 32, X11Native.TrueColor, out visualInfo) != 0;
        if (!_has32BitArgb)
        {
            int defaultDepth = X11Native.XDefaultDepth(_display, _screen);
            if (X11Native.XMatchVisualInfo(_display, _screen, defaultDepth, X11Native.TrueColor, out visualInfo) == 0)
            {
                visualInfo = new X11Native.XVisualInfo
                {
                    visual = X11Native.XDefaultVisual(_display, _screen),
                    screen = _screen,
                    depth = defaultDepth,
                    c_class = X11Native.TrueColor
                };
            }
        }

        _visualInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(X11Native.XVisualInfo)));
        Marshal.StructureToPtr(visualInfo, _visualInfoPtr, false);

        _colormap = X11Native.XCreateColormap(_display, _rootWindow, visualInfo.visual, X11Native.AllocNone);

        var attrs = new X11Native.XSetWindowAttributes
        {
            colormap = _colormap,
            border_pixel = IntPtr.Zero,
            background_pixel = IntPtr.Zero,
            event_mask = new IntPtr(
                X11Native.ExposureMask |
                X11Native.StructureNotifyMask |
                X11Native.KeyPressMask |
                X11Native.KeyReleaseMask |
                X11Native.ButtonPressMask |
                X11Native.ButtonReleaseMask |
                X11Native.PointerMotionMask |
                X11Native.EnterWindowMask |
                X11Native.LeaveWindowMask |
                X11Native.FocusChangeMask)
        };

        int x = 100;
        int y = 100;
        if (_windowOptions.StartCentered)
        {
            int screenW = X11Native.XDisplayWidth(_display, _screen);
            int screenH = X11Native.XDisplayHeight(_display, _screen);
            x = Math.Max(0, (screenW - _pixelWidth) / 2);
            y = Math.Max(0, (screenH - _pixelHeight) / 2);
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

        X11Native.XStoreName(_display, _window, _title);

        _wmDeleteWindowAtom = X11Native.XInternAtom(_display, "WM_DELETE_WINDOW", false);
        _netWmStateAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE", false);
        _netWmStateMaxHorzAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_MAXIMIZED_HORZ", false);
        _netWmStateMaxVertAtom = X11Native.XInternAtom(_display, "_NET_WM_STATE_MAXIMIZED_VERT", false);
        _netWmMoveResizeAtom = X11Native.XInternAtom(_display, "_NET_WM_MOVERESIZE", false);

        if (_wmDeleteWindowAtom != IntPtr.Zero)
            X11Native.XSetWMProtocols(_display, _window, new[] { _wmDeleteWindowAtom }, 1);

        ApplySizeHints();

        if (_windowOptions.BorderlessCustomChrome)
            ApplyBorderlessMotifHints();

        if (_windowOptions.StartCentered)
            X11Native.XMoveWindow(_display, _window, x, y);

        InitializeXim();

        X11Native.XFlush(_display);

        var (presenter, diagnostics) = X11PresenterFactory.CreatePresenter(
            _display,
            _window,
            _visualInfoPtr,
            _pixelWidth,
            _pixelHeight,
            _platformOptions);

        _presenter = presenter;
        BackendDiagnostics = diagnostics;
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
                X11Native.XStoreName(_display, _window, _title);
                X11Native.XFlush(_display);
            }
        }
    }

    public RenderBackendType ActiveBackend => _presenter.BackendType;

    public string RendererDescription => _presenter.RendererDescription;

    public BackendSelectionResult BackendDiagnostics { get; }

    public IMacClipboard Clipboard => _clipboard;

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
    internal bool CanRender => !_disposed && !_isClosed && _isShown && _window != IntPtr.Zero && _pixelWidth > 0 && _pixelHeight > 0;
    internal bool ShouldRenderFrame => CanRender && (_needsRender || (HasPendingRenderCallback?.Invoke() ?? false));
    internal MacRect ImeCaretRectDip => _imeCaretRectDip;
    internal (int X, int Y) ImeSpotPixel => (_imeSpotX, _imeSpotY);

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
        if (_disposed || _window == IntPtr.Zero)
            return;

        _isShown = true;
        X11Native.XMapWindow(_display, _window);
        X11Native.XFlush(_display);
        Invalidate();
    }

    public void Close()
    {
        if (_disposed || _isClosed)
            return;

        _isClosed = true;
        if (_window != IntPtr.Zero)
        {
            X11Native.XUnmapWindow(_display, _window);
            X11Native.XFlush(_display);
        }

        Closed?.Invoke();
    }

    public void Minimize()
    {
        if (_disposed || _window == IntPtr.Zero)
            return;

        if (_minimizeEffect != MacWindowMinimizeEffect.None &&
            !_isPlayingTransition &&
            _isShown &&
            _windowState != MacWindowState.Minimized)
        {
            SKImage? snapshot = CaptureWindowSnapshot();
            if (snapshot != null)
            {
                MacRect windowScreenRect = GetWindowScreenRect();
                int screenW = X11Native.XDisplayWidth(_display, _screen);
                int screenH = X11Native.XDisplayHeight(_display, _screen);
                MacRect dockTargetRect = X11GenieAnimator.ComputeDefaultDockTarget(
                    windowScreenRect,
                    screenW,
                    screenH,
                    _dpiScale,
                    out MacDockEdge edge);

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
                        meshRows: _meshRows);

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

                return;
            }
        }

        _windowState = MacWindowState.Minimized;
        X11Native.XIconifyWindow(_display, _window, _screen);
        X11Native.XFlush(_display);
    }

    public void PlayMinimizeEffectPreview()
    {
        if (_disposed ||
            _isClosed ||
            !_isShown ||
            _window == IntPtr.Zero ||
            _isPlayingTransition ||
            _windowState == MacWindowState.Minimized)
        {
            return;
        }

        using SKImage? snapshot = CaptureWindowSnapshot();
        if (snapshot == null)
            return;

        MacRect windowScreenRect = GetWindowScreenRect();
        int screenW = X11Native.XDisplayWidth(_display, _screen);
        int screenH = X11Native.XDisplayHeight(_display, _screen);
        MacRect dockTargetRect = X11GenieAnimator.ComputeDefaultDockTarget(
            windowScreenRect,
            screenW,
            screenH,
            _dpiScale,
            out MacDockEdge edge);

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
                meshRows: _meshRows);
        }
        finally
        {
            _isPlayingTransition = false;
            Invalidate();
        }
    }

    public void ToggleMaximize()
    {
        if (_disposed || _window == IntPtr.Zero || !_windowOptions.Resizable)
            return;

        if (_netWmStateAtom == IntPtr.Zero)
            return;

        bool becomingMax = _windowState != MacWindowState.Maximized;
        _windowState = becomingMax ? MacWindowState.Maximized : MacWindowState.Normal;

        var ev = new X11Native.XEvent();
        ev.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = _display,
            window = _window,
            message_type = _netWmStateAtom,
            format = 32,
            ptr1 = new IntPtr(X11Native._NET_WM_STATE_TOGGLE),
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

    public void BeginWindowDrag()
    {
        BeginMoveResize(X11Native._NET_WM_MOVERESIZE_MOVE);
    }

    public void SetCursor(MacCursorType cursor)
    {
        if (_disposed || _window == IntPtr.Zero)
            return;

        IntPtr nextCursor = X11Native.XCreateFontCursor(_display, X11Native.MapCursorShape(cursor));
        if (nextCursor == IntPtr.Zero)
            return;

        X11Native.XDefineCursor(_display, _window, nextCursor);
        X11Native.XFlush(_display);

        if (_currentCursor != IntPtr.Zero)
            X11Native.XFreeCursor(_display, _currentCursor);

        _currentCursor = nextCursor;
    }

    public void Invalidate()
    {
        _needsRender = true;
    }

    public void SetImeCaretRect(MacRect dipRect)
    {
        _imeCaretRectDip = dipRect;
        UpdateImeSpotCoordinates();
    }

    internal void RenderNow()
    {
        if (_disposed || _isClosed || !_isShown || _window == IntPtr.Zero)
            return;

        if (_pixelWidth <= 0 || _pixelHeight <= 0)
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

    internal void ProcessEvent(ref X11Native.XEvent ev)
    {
        switch (ev.type)
        {
            case X11Native.Expose:
                if (ev.ExposeEvent.count == 0)
                    Invalidate();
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
                break;
            }

            case X11MapNotify:
                if (_windowState == MacWindowState.Minimized)
                {
                    _windowState = MacWindowState.Normal;
                    TryPlayAnimatedRestore();
                    Invalidate();
                }
                break;

            case X11Native.FocusIn:
                if (_xic != IntPtr.Zero)
                {
                    try { X11Native.XSetICFocus(_xic); } catch { }
                }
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
                break;

            case X11Native.FocusOut:
                if (_xic != IntPtr.Zero)
                {
                    try { X11Native.XUnsetICFocus(_xic); } catch { }
                }
                if (_isActive)
                {
                    _isActive = false;
                    ActivationChanged?.Invoke(false);
                    Invalidate();
                }
                break;

            case X11Native.LeaveNotify:
                PointerExited?.Invoke();
                break;

            case X11Native.MotionNotify:
            {
                var pos = new MacPoint(ev.MotionEvent.x / _dpiScale, ev.MotionEvent.y / _dpiScale);
                PointerMoved?.Invoke(new MacPointerEventArgs(
                    pos,
                    MacPointerButton.None,
                    X11Native.MapModifiers(ev.MotionEvent.state)));
                break;
            }

            case X11Native.ButtonPress:
            {
                var pos = new MacPoint(ev.ButtonEvent.x / _dpiScale, ev.ButtonEvent.y / _dpiScale);
                MacKeyModifiers mods = X11Native.MapModifiers(ev.ButtonEvent.state);
                uint button = ev.ButtonEvent.button;

                if (button == 4 || button == 5 || button == 6 || button == 7)
                {
                    float dx = button == 6 ? 1f : button == 7 ? -1f : 0f;
                    float dy = button == 4 ? 1f : button == 5 ? -1f : 0f;
                    ScrollWheel?.Invoke(new MacScrollEventArgs(pos, dx, dy, mods));
                    break;
                }

                if (button == 1 && _windowOptions.BorderlessCustomChrome)
                {
                    MacHitTestResult hit = EvaluateHitTest(pos);
                    int moveResizeDir = X11Native.MapHitTestToMoveResizeDirection(hit);
                    if (moveResizeDir >= 0)
                    {
                        BeginMoveResize(moveResizeDir, ev.ButtonEvent.x_root, ev.ButtonEvent.y_root);
                        break;
                    }
                }

                long timeMs = ev.ButtonEvent.time.ToInt64();
                int clickCount = ResolveClickCount(button, pos, timeMs);

                MacPointerButton macBtn = MapMouseButton(button);
                if (macBtn != MacPointerButton.None)
                    PointerPressed?.Invoke(new MacPointerEventArgs(pos, macBtn, mods, clickCount));
                break;
            }

            case X11Native.ButtonRelease:
            {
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
                            if (!imeArgs.Handled && ImeComposition == null)
                                TextInput?.Invoke(new MacTextInputEventArgs(committedText));
                        }
                    }
                    break;
                }

                if (keysym == 0)
                    keysym = unchecked((ulong)X11Native.XLookupKeysym(ref keyEvent, 0).ToInt64());

                MacKey key = X11Native.MapKeySym(keysym);
                var keyArgs = new MacKeyEventArgs(key, mods, false);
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
                ulong keysym = unchecked((ulong)X11Native.XLookupKeysym(ref keyEvent, 0).ToInt64());
                MacKey key = X11Native.MapKeySym(keysym);
                KeyUp?.Invoke(new MacKeyEventArgs(key, X11Native.MapModifiers(keyEvent.state), false));
                break;
            }

            case X11Native.SelectionRequest:
                _clipboard.HandleSelectionRequest(ref ev.SelectionRequestEvent);
                break;

            case X11Native.SelectionClear:
                _clipboard.HandleSelectionClear(ref ev.SelectionClearEvent);
                break;

            case X11Native.ClientMessage:
                if (ev.ClientMessageEvent.ptr1 == _wmDeleteWindowAtom)
                    Close();
                break;

            case X11Native.DestroyNotify:
                if (!_isClosed)
                {
                    _isClosed = true;
                    _window = IntPtr.Zero;
                    Closed?.Invoke();
                }
                break;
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
        DisposeNativeResources();
    }

    private void DisposeNativeResources()
    {
        _clipboard?.ReleaseSelectionIfOwned();

        if (_xic != IntPtr.Zero)
        {
            try { X11Native.XDestroyIC(_xic); } catch { }
            _xic = IntPtr.Zero;
        }

        if (_xim != IntPtr.Zero)
        {
            try { X11Native.XCloseIM(_xim); } catch { }
            _xim = IntPtr.Zero;
        }

        if (_currentCursor != IntPtr.Zero)
        {
            X11Native.XFreeCursor(_display, _currentCursor);
            _currentCursor = IntPtr.Zero;
        }

        if (_window != IntPtr.Zero)
        {
            X11Native.XDestroyWindow(_display, _window);
            _window = IntPtr.Zero;
        }

        if (_colormap != IntPtr.Zero)
            X11Native.XFreeColormap(_display, _colormap);

        if (_visualInfoPtr != IntPtr.Zero)
            Marshal.FreeHGlobal(_visualInfoPtr);

        X11Native.XFlush(_display);
    }

    private void ApplyBorderlessMotifHints()
    {
        IntPtr motifAtom = X11Native.XInternAtom(_display, "_MOTIF_WM_HINTS", false);
        if (motifAtom == IntPtr.Zero)
            return;

        var hints = new X11Native.MotifWmHints
        {
            flags = new IntPtr(2), // MWM_HINTS_DECORATIONS
            decorations = IntPtr.Zero
        };

        int size = Marshal.SizeOf(typeof(X11Native.MotifWmHints));
        IntPtr mem = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(hints, mem, false);
            X11Native.XChangeProperty(_display, _window, motifAtom, motifAtom, 32, X11Native.PropModeReplace, mem, 5);
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }

    private void ApplySizeHints()
    {
        var hints = new X11Native.XSizeHints
        {
            flags = new IntPtr(_windowOptions.Resizable ? X11Native.PMinSize : (X11Native.PMinSize | X11Native.PMaxSize)),
            min_width = Math.Max(160, (int)Math.Round(_windowOptions.MinWidth * _dpiScale)),
            min_height = Math.Max(120, (int)Math.Round(_windowOptions.MinHeight * _dpiScale)),
            max_width = _pixelWidth,
            max_height = _pixelHeight
        };

        X11Native.XSetWMNormalHints(_display, _window, ref hints);
    }

    private void BeginMoveResize(int direction, int? rootX = null, int? rootY = null)
    {
        if (_disposed || _window == IntPtr.Zero || _netWmMoveResizeAtom == IntPtr.Zero)
            return;

        int rx = rootX ?? 0;
        int ry = rootY ?? 0;
        if (!rootX.HasValue || !rootY.HasValue)
        {
            X11Native.XQueryPointer(_display, _rootWindow, out _, out _, out rx, out ry, out _, out _, out _);
        }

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

    internal void NotifyDpiScale(float dpiScale)
    {
        if (dpiScale > 0.25f && Math.Abs(_dpiScale - dpiScale) > 0.01f)
        {
            _dpiScale = dpiScale;
            UpdateImeSpotCoordinates();
            DpiChanged?.Invoke(_dpiScale);
            Resized?.Invoke(ClientSize);
            Invalidate();
        }
    }

    private void InitializeXim()
    {
        try
        {
            X11Native.XSetLocaleModifiers(string.Empty);
            _xim = X11Native.XOpenIM(_display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (_xim == IntPtr.Zero)
                return;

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
            }
        }
        catch
        {
            _xic = IntPtr.Zero;
            _xim = IntPtr.Zero;
        }
    }

    private void UpdateImeSpotCoordinates()
    {
        float scale = _dpiScale > 0f ? _dpiScale : 1f;
        _imeSpotX = Math.Max(0, (int)Math.Round(_imeCaretRectDip.X * scale));
        _imeSpotY = Math.Max(0, (int)Math.Round(_imeCaretRectDip.Bottom * scale));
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

    private void TryPlayAnimatedRestore()
    {
        if (_minimizeEffect == MacWindowMinimizeEffect.None ||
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

        int screenW = X11Native.XDisplayWidth(_display, _screen);
        int screenH = X11Native.XDisplayHeight(_display, _screen);
        MacRect dockTargetRect = X11GenieAnimator.ComputeDefaultDockTarget(
            _preMinimizeScreenRect,
            screenW,
            screenH,
            _dpiScale,
            out MacDockEdge edge);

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
                meshRows: _meshRows);
        }
        finally
        {
            _isPlayingTransition = false;
            ReplaceMinimizedSnapshot(null);
        }
    }

    private void ReplaceMinimizedSnapshot(SKImage? nextSnapshot)
    {
        if (ReferenceEquals(_minimizedSnapshot, nextSnapshot))
            return;

        _minimizedSnapshot?.Dispose();
        _minimizedSnapshot = nextSnapshot;
    }
}

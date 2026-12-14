using System.Diagnostics;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux Wayland borderless OS top-level popup window implementing <see cref="IOsPopupWindow"/>
/// via <c>xdg_popup</c>, <c>xdg_positioner</c>, and double-buffered premultiplied ARGB8888 <c>wl_shm</c>.
/// Supports both live Wayland compositor sessions and a clean offline/headless Skia mode when
/// <c>wlDisplay</c> is <see cref="IntPtr.Zero"/> (or when running on non-Linux hosts) for deterministic
/// offscreen rendering, coordinate clamping, and event-dispatch unit testing.
/// </summary>
public sealed class WaylandOsPopupWindow : IOsPopupWindow
{
    private const int MaxPopupDimensionDip = 8192;
    private const int MaxPopupDimensionPx = 8192;
    private const int InitialShmSlotCount = 2;
    private const int MaxShmSlotCount = 3;
    private const int MaxReentrantRenderPasses = 2;
    private const long DoubleClickMaxDelayMs = 400;
    private const float DoubleClickMaxDistanceDip = 5f;

    private const uint PointerButtonMaskLeft = 1u << 0;
    private const uint PointerButtonMaskRight = 1u << 1;
    private const uint PointerButtonMaskMiddle = 1u << 2;

    private static readonly object s_popupsLock = new();
    private static readonly Dictionary<IntPtr, WaylandOsPopupWindow> s_activePopups = new();

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XdgSurfaceConfigureDelegate(IntPtr data, IntPtr xdgSurface, uint serial);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XdgPopupConfigureDelegate(IntPtr data, IntPtr xdgPopup, int x, int y, int width, int height);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XdgPopupDoneDelegate(IntPtr data, IntPtr xdgPopup);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XdgPopupRepositionedDelegate(IntPtr data, IntPtr xdgPopup, uint token);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void BufferReleaseDelegate(IntPtr data, IntPtr buffer);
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
        public WaylandOsPopupWindow? Owner;
        public GCHandle SlotHandle;
#else
        public IntPtr ListenerTable;
        public GCHandle ReleaseDelegateHandle;
#endif
        public volatile bool Busy;
    }

    private readonly int _uiThreadId;
    private readonly object _sync = new();
    private readonly IntPtr _wlDisplay;
    private readonly IntPtr _wlCompositor;
    private readonly uint _wlCompositorVersion;
    private readonly IntPtr _wlShm;
    private readonly IntPtr _xdgWmBase;
    private readonly IntPtr _parentXdgSurface;
    private readonly IntPtr _wlSeat;
    private readonly bool _grabSeat;
    private readonly Func<float> _dpiScaleProvider;
    private readonly Func<MacPerformanceMode> _performanceModeProvider;
    private readonly Func<MacSize>? _ownerViewportSizeProvider;
    private readonly Action<WaylandOsPopupWindow>? _onDisposed;
    private readonly List<ShmSlot> _shmSlots = new(MaxShmSlotCount);

#if NET8_0_OR_GREATER
    private GCHandle _selfHandle;
#else
    private readonly List<GCHandle> _surfacePinnedHandles = new();
    private readonly List<IntPtr> _surfaceListenerTables = new();
    private readonly List<GCHandle> _deferredFreeHandles = new();
    private readonly List<IntPtr> _deferredFreeTables = new();
#endif

    private SkiaSurfaceHost? _surfaceHost;
    private IntPtr _wlSurface;
    private IntPtr _xdgSurface;
    private IntPtr _xdgPopup;
    private uint _lastInputSerial;
    private uint _repositionToken;

    private MacRect _boundsRelativeToOwner;
    private int _pixelWidth;
    private int _pixelHeight;
    private int _bufferScale = 1;
    private float _dpiScale = 1f;

    private bool _xdgConfigured;
    private bool _hasPendingPopupConfigure;
    private int _pendingConfigureX;
    private int _pendingConfigureY;
    private int _pendingConfigureWidth;
    private int _pendingConfigureHeight;
    private bool _shmPresentDeferred;

    private bool _hasPointerFocus;
    private bool _hasKeyboardFocus;
    private uint _pressedButtonMask;
    private MacPointerButton _primaryPressedButton = MacPointerButton.None;
    private MacPoint _lastPointerPos;
    private long _lastClickTickMs;
    private MacPointerButton _lastClickButton = MacPointerButton.None;
    private MacPoint _lastClickPos;
    private int _clickCount;
    private float _pendingScrollX;
    private float _pendingScrollY;
    private bool _hasPendingScroll;
    private bool _hasDiscreteScrollX;
    private bool _hasDiscreteScrollY;

    private volatile bool _isVisible;
    private volatile bool _needsRender;
    private volatile bool _isRendering;
    private int _renderQueued;
    private int _inNativeCallbackDepth;
    private int _disposeRequested;
    private volatile bool _disposed;
    private long _renderedFrameCount;

    /// <summary>
    /// Initializes a new <see cref="WaylandOsPopupWindow"/> bound to live native Wayland protocol objects
    /// when <paramref name="wlDisplay"/> and its companion handles are non-zero on Linux, or operating in
    /// clean offline/headless Skia mode when <paramref name="wlDisplay"/> is <see cref="IntPtr.Zero"/>.
    /// </summary>
    public WaylandOsPopupWindow(
        IntPtr wlDisplay,
        IntPtr wlCompositor,
        IntPtr wlShm,
        IntPtr xdgWmBase,
        IntPtr parentXdgSurface,
        IntPtr wlSeat,
        uint lastInputSerial,
        MacRect dipBoundsRelativeToOwner,
        Func<float>? dpiScaleProvider = null,
        Func<MacPerformanceMode>? performanceModeProvider = null,
        Action<WaylandOsPopupWindow>? onDisposed = null,
        uint wlCompositorVersion = 4u,
        Func<MacSize>? ownerViewportSizeProvider = null,
        bool grabSeat = true)
    {
        _uiThreadId = Environment.CurrentManagedThreadId;
        _wlDisplay = wlDisplay;
        _wlCompositor = wlCompositor;
        _wlCompositorVersion = wlCompositorVersion == 0u ? 1u : wlCompositorVersion;
        _wlShm = wlShm;
        _xdgWmBase = xdgWmBase;
        _parentXdgSurface = parentXdgSurface;
        _wlSeat = wlSeat;
        _lastInputSerial = lastInputSerial;
        _grabSeat = grabSeat;
        _dpiScaleProvider = dpiScaleProvider ?? (() => 1f);
        _performanceModeProvider = performanceModeProvider ?? (() => MacPerformanceMode.Balanced);
        _ownerViewportSizeProvider = ownerViewportSizeProvider;
        _onDisposed = onDisposed;

        _boundsRelativeToOwner = ResolveEffectiveBounds(dipBoundsRelativeToOwner);
        RecomputeSurfaceMetrics(_boundsRelativeToOwner);
        EnsureSoftwareSurfaceHost(_pixelWidth, _pixelHeight);

        if (IsLiveWaylandMode)
        {
            for (int i = 0; i < InitialShmSlotCount; i++)
                _shmSlots.Add(new ShmSlot());
        }
    }

    /// <summary>
    /// Initializes a new offline/headless <see cref="WaylandOsPopupWindow"/> backed by a premultiplied
    /// ARGB8888 software <see cref="SkiaSurfaceHost"/> for deterministic unit testing and offscreen inspection.
    /// </summary>
    public WaylandOsPopupWindow(
        MacRect dipBoundsRelativeToOwner,
        float dpiScale = 1f,
        MacSize? ownerViewportSize = null,
        MacPerformanceMode performanceMode = MacPerformanceMode.Balanced,
        Action<WaylandOsPopupWindow>? onDisposed = null)
        : this(
            wlDisplay: IntPtr.Zero,
            wlCompositor: IntPtr.Zero,
            wlShm: IntPtr.Zero,
            xdgWmBase: IntPtr.Zero,
            parentXdgSurface: IntPtr.Zero,
            wlSeat: IntPtr.Zero,
            lastInputSerial: 0u,
            dipBoundsRelativeToOwner: dipBoundsRelativeToOwner,
            dpiScaleProvider: () => dpiScale,
            performanceModeProvider: () => performanceMode,
            onDisposed: onDisposed,
            wlCompositorVersion: 4u,
            ownerViewportSizeProvider: ownerViewportSize.HasValue ? () => ownerViewportSize.Value : null,
            grabSeat: false)
    {
    }

    /// <summary>
    /// Gets a value indicating whether this popup window is connected to a live Linux Wayland compositor
    /// (<c>wl_display</c>, <c>wl_compositor</c>, <c>wl_shm</c>, <c>xdg_wm_base</c>, and parent <c>xdg_surface</c>).
    /// </summary>
    public bool IsLiveWaylandMode =>
        PlatformInfo.IsLinux &&
        _wlDisplay != IntPtr.Zero &&
        _wlCompositor != IntPtr.Zero &&
        _wlShm != IntPtr.Zero &&
        _xdgWmBase != IntPtr.Zero &&
        _parentXdgSurface != IntPtr.Zero;

    /// <summary>Gets the native <c>wl_surface</c> handle while this popup is shown in live Wayland mode.</summary>
    internal IntPtr WlSurfaceHandle => _wlSurface;

    /// <summary>Gets the native <c>xdg_surface</c> handle while this popup is shown in live Wayland mode.</summary>
    internal IntPtr XdgSurfaceHandle => _xdgSurface;

    /// <summary>Gets the native <c>xdg_popup</c> handle while this popup is shown in live Wayland mode.</summary>
    internal IntPtr XdgPopupHandle => _xdgPopup;

    /// <summary>Gets a value indicating whether the compositor pointer currently targets this popup surface.</summary>
    internal bool HasPointerFocus => _hasPointerFocus;

    /// <summary>Gets a value indicating whether keyboard focus currently targets this popup surface.</summary>
    internal bool HasKeyboardFocus => _hasKeyboardFocus;

    /// <inheritdoc />
    public MacRect BoundsRelativeToOwner => _boundsRelativeToOwner;

    /// <inheritdoc />
    public bool IsVisible => _isVisible && !_disposed && (!IsLiveWaylandMode || _wlSurface != IntPtr.Zero);

    /// <summary>Gets a value indicating whether this popup has completed its initial <c>xdg_surface::configure</c> handshake.</summary>
    public bool IsXdgConfigured => _xdgConfigured;

    /// <summary>Gets a value indicating whether this popup has been disposed.</summary>
    public bool IsDisposed => _disposed;

    /// <summary>Gets the current backing surface width in physical pixels.</summary>
    public int PixelWidth => _pixelWidth;

    /// <summary>Gets the current backing surface height in physical pixels.</summary>
    public int PixelHeight => _pixelHeight;

    /// <summary>Gets the active DPI scale factor applied to this popup surface.</summary>
    public float DpiScale => _dpiScale;

    /// <summary>Gets the integer Wayland <c>wl_surface::set_buffer_scale</c> factor.</summary>
    public int BufferScale => _bufferScale;

    /// <summary>Gets the total number of frames rendered into this popup's backing <see cref="SkiaSurfaceHost"/>.</summary>
    public long RenderedFrameCount => Interlocked.Read(ref _renderedFrameCount);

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
    /// Clamps a desired popup rectangle in logical DIP coordinates cleanly inside <paramref name="viewportSize"/>
    /// with optional edge <paramref name="margin"/> via <see cref="WaylandProtocolExtensions.ComputeClampedPopupRect"/>,
    /// flipping, sliding, and resizing when the popup exceeds viewport bounds.
    /// </summary>
    public static MacRect ClampBoundsToViewport(MacRect desiredBounds, MacSize viewportSize, float margin = 0f)
    {
        MacRect sanitized = SanitizeBounds(desiredBounds);
        if (float.IsNaN(viewportSize.Width) || float.IsInfinity(viewportSize.Width) || viewportSize.Width <= 0f ||
            float.IsNaN(viewportSize.Height) || float.IsInfinity(viewportSize.Height) || viewportSize.Height <= 0f)
        {
            return sanitized;
        }

        float safeMargin = (float.IsNaN(margin) || float.IsInfinity(margin) || margin <= 0f)
            ? 0f
            : Math.Min(margin, Math.Min(viewportSize.Width, viewportSize.Height) * 0.25f);

        if (safeMargin <= 0f)
            return WaylandProtocolExtensions.ComputeClampedPopupRect(sanitized, viewportSize);

        float availW = Math.Max(1f, viewportSize.Width - (2f * safeMargin));
        float availH = Math.Max(1f, viewportSize.Height - (2f * safeMargin));
        var shifted = new MacRect(sanitized.X - safeMargin, sanitized.Y - safeMargin, sanitized.Width, sanitized.Height);
        MacRect clamped = WaylandProtocolExtensions.ComputeClampedPopupRect(shifted, new MacSize(availW, availH));
        return new MacRect(clamped.X + safeMargin, clamped.Y + safeMargin, clamped.Width, clamped.Height);
    }

    /// <summary>
    /// Looks up an active live <see cref="WaylandOsPopupWindow"/> by its native <c>wl_surface</c> proxy handle.
    /// </summary>
    internal static WaylandOsPopupWindow? TryFindBySurface(IntPtr wlSurface)
    {
        if (wlSurface == IntPtr.Zero)
            return null;

        lock (s_popupsLock)
        {
            return s_activePopups.TryGetValue(wlSurface, out WaylandOsPopupWindow? popup) ? popup : null;
        }
    }

    /// <summary>
    /// Flushes pending invalidations for all currently visible live <see cref="WaylandOsPopupWindow"/> instances.
    /// </summary>
    internal static void RenderDirtyPopups()
    {
        WaylandOsPopupWindow[] snapshot;
        lock (s_popupsLock)
        {
            if (s_activePopups.Count == 0)
                return;

            snapshot = new WaylandOsPopupWindow[s_activePopups.Count];
            int index = 0;
            foreach (WaylandOsPopupWindow popup in s_activePopups.Values)
            {
                snapshot[index++] = popup;
            }
        }

        for (int i = 0; i < snapshot.Length; i++)
        {
            snapshot[i].RenderDirtyIfNeeded();
        }
    }

    /// <inheritdoc />
    public void UpdateBounds(MacRect dipBoundsRelativeToOwner)
    {
        if (_disposed)
            return;

        MacRect nextBounds = ResolveEffectiveBounds(dipBoundsRelativeToOwner);
        MacRect previousBounds = _boundsRelativeToOwner;
        int prevW = _pixelWidth;
        int prevH = _pixelHeight;

        _boundsRelativeToOwner = nextBounds;
        RecomputeSurfaceMetrics(_boundsRelativeToOwner);
        EnsureSoftwareSurfaceHost(_pixelWidth, _pixelHeight);

        bool geometryChanged =
            Math.Abs(nextBounds.X - previousBounds.X) > 0.5f ||
            Math.Abs(nextBounds.Y - previousBounds.Y) > 0.5f ||
            Math.Abs(nextBounds.Width - previousBounds.Width) > 0.5f ||
            Math.Abs(nextBounds.Height - previousBounds.Height) > 0.5f ||
            _pixelWidth != prevW ||
            _pixelHeight != prevH;

        if (IsLiveWaylandMode && _isVisible && !_disposed && geometryChanged)
        {
            ApplyLiveBoundsUpdate();
        }

        if (_isVisible && !_disposed)
            Invalidate();
    }

    /// <summary>
    /// Updates the popup's owner-relative bounds and presents the popup window.
    /// </summary>
    public void Show(MacRect boundsRelativeToOwner)
    {
        if (_disposed)
            return;

        _boundsRelativeToOwner = ResolveEffectiveBounds(boundsRelativeToOwner);
        RecomputeSurfaceMetrics(_boundsRelativeToOwner);
        EnsureSoftwareSurfaceHost(_pixelWidth, _pixelHeight);

        if (IsLiveWaylandMode && _isVisible && _wlSurface != IntPtr.Zero)
        {
            ApplyLiveBoundsUpdate();
            Invalidate();
            return;
        }

        Show();
    }

    /// <inheritdoc />
    public void Show()
    {
        if (_disposed)
            return;

        RecomputeSurfaceMetrics(_boundsRelativeToOwner);
        EnsureSoftwareSurfaceHost(_pixelWidth, _pixelHeight);

        bool wasVisible = _isVisible;
        _isVisible = true;
        _needsRender = true;
        Interlocked.Exchange(ref _renderQueued, 0);

        if (IsLiveWaylandMode)
        {
            if (_wlSurface == IntPtr.Zero || _xdgSurface == IntPtr.Zero || _xdgPopup == IntPtr.Zero)
            {
                if (!CreateAndCommitLivePopup())
                {
                    _isVisible = false;
                    return;
                }
            }
            else if (!wasVisible)
            {
                FlushWaylandDisplay();
            }

            if (_xdgConfigured && _isVisible && !_disposed)
                RenderNow();
        }
        else
        {
            RenderNow();
        }
    }

    /// <inheritdoc />
    public void Hide()
    {
        if (_disposed)
            return;

        _isVisible = false;
        _needsRender = false;
        _shmPresentDeferred = false;
        _hasPointerFocus = false;
        _hasKeyboardFocus = false;
        ClearPressedButtons();
        ClearPendingScroll();
        Interlocked.Exchange(ref _renderQueued, 0);

        if (IsLiveWaylandMode)
        {
            DestroyLiveSurfaceObjects();
            FlushWaylandDisplay();
        }
    }

    /// <inheritdoc />
    public void Invalidate()
    {
        if (_disposed || !_isVisible)
            return;

        _needsRender = true;
        if (_isRendering)
            return;

        if (!QueueDeferredRender() && Environment.CurrentManagedThreadId == _uiThreadId)
            RenderIfNeeded();
    }

    /// <summary>
    /// Renders the popup immediately into its premultiplied ARGB8888 <see cref="SkiaSurfaceHost"/>
    /// (with LCD subpixel AA suppressed) and presents to <c>wl_shm</c> when live and configured.
    /// </summary>
    public void RenderNow()
    {
        if (_disposed || !_isVisible || _isRendering || _pixelWidth <= 0 || _pixelHeight <= 0)
            return;

        if (IsLiveWaylandMode && (!_xdgConfigured || _wlSurface == IntPtr.Zero))
        {
            // Never attach a wl_buffer prior to xdg_surface::configure + ack_configure.
            _needsRender = true;
            return;
        }

        _isRendering = true;
        try
        {
            for (int pass = 0; pass < MaxReentrantRenderPasses; pass++)
            {
                if (_disposed || !_isVisible)
                    break;

                if (IsLiveWaylandMode && (!_xdgConfigured || _wlSurface == IntPtr.Zero))
                    break;

                _needsRender = false;
                RenderSoftwareSurfacePass();

                if (_disposed || !_isVisible)
                    break;

                if (IsLiveWaylandMode && _xdgConfigured && _wlSurface != IntPtr.Zero)
                    PresentShmFrame();

                if (!_needsRender)
                    break;
            }
        }
        finally
        {
            _isRendering = false;
        }

        if (_needsRender && !_disposed && _isVisible)
            QueueDeferredRender();
    }

    /// <summary>
    /// Copies the latest rendered popup frame pixels in tightly-packed premultiplied BGRA8888 format.
    /// </summary>
    public byte[] CopyLastFrameBgra()
    {
        lock (_sync)
        {
            if (_disposed || _surfaceHost == null)
                return Array.Empty<byte>();

            return _surfaceHost.CopyPixelsBgra();
        }
    }

    /// <summary>
    /// Dispatches a pointer motion event directly into <see cref="PointerMoved"/>.
    /// </summary>
    public void DispatchPointerMoved(MacPointerEventArgs args)
    {
        if (!_disposed && args != null)
            PointerMoved?.Invoke(args);
    }

    /// <summary>
    /// Dispatches a pointer press event directly into <see cref="PointerPressed"/>.
    /// </summary>
    public void DispatchPointerPressed(MacPointerEventArgs args)
    {
        if (!_disposed && args != null)
            PointerPressed?.Invoke(args);
    }

    /// <summary>
    /// Dispatches a pointer release event directly into <see cref="PointerReleased"/>.
    /// </summary>
    public void DispatchPointerReleased(MacPointerEventArgs args)
    {
        if (!_disposed && args != null)
            PointerReleased?.Invoke(args);
    }

    /// <summary>
    /// Dispatches a pointer exit notification directly into <see cref="PointerExited"/>.
    /// </summary>
    public void DispatchPointerExited()
    {
        if (!_disposed)
            PointerExited?.Invoke();
    }

    /// <summary>
    /// Dispatches a scroll-wheel event directly into <see cref="ScrollWheel"/>.
    /// </summary>
    public void DispatchScrollWheel(MacScrollEventArgs args)
    {
        if (!_disposed && args != null)
            ScrollWheel?.Invoke(args);
    }

    /// <summary>
    /// Dispatches a key press to this popup window, raising <see cref="DismissRequested"/> on <see cref="MacKey.Escape"/>.
    /// </summary>
    public void DispatchKeyDown(MacKey key, MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        if (_disposed || !_isVisible)
            return;

        if (key == MacKey.Escape)
        {
            ClearPressedButtons();
            DismissRequested?.Invoke();
        }
    }

    /// <summary>
    /// Simulates or handles a Wayland <c>xdg_popup::configure</c> + <c>xdg_surface::configure</c> sequence
    /// updating the popup's compositor-constrained bounds relative to its owner.
    /// </summary>
    public void DispatchCompositorConfigure(int x, int y, int width, int height)
    {
        if (_disposed)
            return;

        int safeW = width > 0 ? Math.Min(MaxPopupDimensionDip, width) : Math.Max(1, (int)Math.Round(_boundsRelativeToOwner.Width));
        int safeH = height > 0 ? Math.Min(MaxPopupDimensionDip, height) : Math.Max(1, (int)Math.Round(_boundsRelativeToOwner.Height));

        _boundsRelativeToOwner = new MacRect(x, y, safeW, safeH);
        RecomputeSurfaceMetrics(_boundsRelativeToOwner);
        EnsureSoftwareSurfaceHost(_pixelWidth, _pixelHeight);
        _xdgConfigured = true;

        if (_isVisible && !_disposed)
            RenderNow();
    }

    /// <summary>
    /// Handles or simulates a compositor <c>xdg_popup::popup_done</c> dismissal event:
    /// hides the popup, tears down live popup objects, and raises <see cref="DismissRequested"/>.
    /// </summary>
    public void DispatchPopupDone()
    {
        if (_disposed)
            return;

        bool wasVisible = _isVisible;
        _isVisible = false;
        _needsRender = false;
        _shmPresentDeferred = false;
        _hasPointerFocus = false;
        _hasKeyboardFocus = false;
        ClearPressedButtons();
        ClearPendingScroll();
        Interlocked.Exchange(ref _renderQueued, 0);

        if (IsLiveWaylandMode)
        {
            DestroyLiveSurfaceObjects();
            FlushWaylandDisplay();
        }

        if (wasVisible && !_disposed)
            DismissRequested?.Invoke();
    }

    // -------------------------------------------------------------------------
    // Internal WaylandWindow Event Forwarding & Lifecycle Hooks
    // -------------------------------------------------------------------------

    internal void UpdateInputSerial(uint serial)
    {
        if (serial != 0u)
            _lastInputSerial = serial;
    }

    internal void RequestDismissFromOwner()
    {
        if (_disposed || !_isVisible)
            return;

        ClearPressedButtons();
        DismissRequested?.Invoke();
    }

    internal void RenderDirtyIfNeeded()
    {
        if (_needsRender && _isVisible && !_disposed)
            RenderNow();
    }

    internal void OnWaylandPointerEnter(float dipX, float dipY, MacKeyModifiers modifiers)
    {
        if (_disposed || !_isVisible)
            return;

        _hasPointerFocus = true;
        _lastPointerPos = new MacPoint(dipX, dipY);
        DispatchPointerMoved(new MacPointerEventArgs(_lastPointerPos, ResolveActivePointerButton(), modifiers));
    }

    internal void OnWaylandPointerLeave()
    {
        if (_disposed)
            return;

        bool hadFocus = _hasPointerFocus;
        _hasPointerFocus = false;
        ClearPressedButtons();
        ClearPendingScroll();

        if (hadFocus && _isVisible)
            DispatchPointerExited();
    }

    internal void OnWaylandPointerMotion(float dipX, float dipY, MacKeyModifiers modifiers)
    {
        if (_disposed || !_isVisible)
            return;

        _hasPointerFocus = true;
        _lastPointerPos = new MacPoint(dipX, dipY);
        DispatchPointerMoved(new MacPointerEventArgs(_lastPointerPos, ResolveActivePointerButton(), modifiers));
    }

    internal void OnWaylandPointerButton(uint evdevButton, uint state, uint serial, MacKeyModifiers modifiers)
    {
        if (_disposed || !_isVisible)
            return;

        MacPointerButton macButton = evdevButton switch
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
            if (serial != 0u)
                _lastInputSerial = serial;

            long nowMs = Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
            float dx = _lastPointerPos.X - _lastClickPos.X;
            float dy = _lastPointerPos.Y - _lastClickPos.Y;
            bool withinDoubleClick =
                _lastClickButton == macButton &&
                (nowMs - _lastClickTickMs) <= DoubleClickMaxDelayMs &&
                (dx * dx + dy * dy) <= (DoubleClickMaxDistanceDip * DoubleClickMaxDistanceDip);

            _clickCount = withinDoubleClick ? (_clickCount >= 3 ? 1 : _clickCount + 1) : 1;
            _lastClickTickMs = nowMs;
            _lastClickButton = macButton;
            _lastClickPos = _lastPointerPos;

            UpdatePressedButton(macButton, isPressed: true);
            DispatchPointerPressed(new MacPointerEventArgs(_lastPointerPos, macButton, modifiers, _clickCount));
        }
        else if (state == WaylandNative.WL_POINTER_BUTTON_STATE_RELEASED)
        {
            UpdatePressedButton(macButton, isPressed: false);
            DispatchPointerReleased(new MacPointerEventArgs(_lastPointerPos, macButton, modifiers, 1));
        }
    }

    internal void OnWaylandPointerAxis(uint axis, int wlFixedValue, uint seatVersion, MacKeyModifiers modifiers)
    {
        if (_disposed || !_isVisible)
            return;

        float steps = -WaylandProtocolExtensions.WlFixedToFloat(wlFixedValue) / 10f;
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

        if (seatVersion < 5u)
            FlushPendingScroll(modifiers);
    }

    internal void OnWaylandPointerAxisDiscrete(uint axis, int discrete)
    {
        if (_disposed || !_isVisible || discrete == 0)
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

    internal void OnWaylandPointerFrame(MacKeyModifiers modifiers)
    {
        if (_disposed || !_isVisible)
            return;

        FlushPendingScroll(modifiers);
    }

    internal void OnWaylandKeyboardEnter()
    {
        if (!_disposed && _isVisible)
            _hasKeyboardFocus = true;
    }

    internal void OnWaylandKeyboardLeave()
    {
        _hasKeyboardFocus = false;
    }

    internal void OnWaylandKeyboardKey(uint evdevKeyCode, uint state, MacKeyModifiers modifiers)
    {
        if (_disposed || !_isVisible)
            return;

        if (state == WaylandNative.WL_KEYBOARD_KEY_STATE_PRESSED)
        {
            MacKey key = WaylandNative.MapEvdevKeyCode(evdevKeyCode);
            DispatchKeyDown(key, modifiers);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
            return;

        _disposed = true;
        _isVisible = false;
        _needsRender = false;
        _shmPresentDeferred = false;
        _hasPointerFocus = false;
        _hasKeyboardFocus = false;
        ClearPressedButtons();
        ClearPendingScroll();
        Interlocked.Exchange(ref _renderQueued, 0);

        try
        {
            // 1. Dispose Skia software surface host.
            lock (_sync)
            {
                _surfaceHost?.Dispose();
                _surfaceHost = null;
            }

            // 2. Destroy live xdg_popup -> xdg_surface -> wl_surface in strict reverse dependency order.
            DestroyLiveSurfaceObjects();

            // 3. Destroy wl_buffer -> wl_shm_pool, free buffer slot GCHandles, and unmap + close SHM fds.
            for (int i = 0; i < _shmSlots.Count; i++)
                DestroyShmSlot(_shmSlots[i]);
            _shmSlots.Clear();

            // 4. Flush pending Wayland destruction requests.
            if (PlatformInfo.IsLinux && _wlDisplay != IntPtr.Zero)
            {
                try { WaylandNative.wl_display_flush(_wlDisplay); } catch { }
            }

            // 5. Release listener tables and self GCHandle once outside any active native callback frame.
            ReleaseDeferredHandlesIfSafe();
        }
        finally
        {
            try
            {
                _onDisposed?.Invoke(this);
            }
            catch
            {
                // Ignore owner bookkeeping faults during teardown.
            }
        }
    }

    // -------------------------------------------------------------------------
    // Live Native Wayland xdg_popup + xdg_positioner + wl_shm Implementation
    // -------------------------------------------------------------------------

    private bool CreateAndCommitLivePopup()
    {
        if (!IsLiveWaylandMode || _disposed)
            return false;

        DestroyLiveSurfaceObjects();

        IntPtr wlSurface = IntPtr.Zero;
        IntPtr xdgSurface = IntPtr.Zero;
        IntPtr xdgPositioner = IntPtr.Zero;
        IntPtr xdgPopup = IntPtr.Zero;

        try
        {
            wlSurface = WaylandNative.CompositorCreateSurface(_wlCompositor);
            if (wlSurface == IntPtr.Zero)
                return false;

            if (_wlCompositorVersion >= 3u && _bufferScale > 1)
                WaylandNative.SurfaceSetBufferScale(wlSurface, _bufferScale);

            xdgSurface = WaylandNative.XdgWmBaseGetXdgSurface(_xdgWmBase, wlSurface);
            if (xdgSurface == IntPtr.Zero)
            {
                WaylandNative.SurfaceDestroy(wlSurface);
                return false;
            }

            AttachXdgSurfaceListener(xdgSurface);

            int anchorX = (int)Math.Round(_boundsRelativeToOwner.X);
            int anchorY = (int)Math.Round(_boundsRelativeToOwner.Y);
            int logicalW = ComputeLogicalDimension(_boundsRelativeToOwner.Width);
            int logicalH = ComputeLogicalDimension(_boundsRelativeToOwner.Height);

            xdgPositioner = CreateConfiguredPositioner(anchorX, anchorY, logicalW, logicalH);
            if (xdgPositioner == IntPtr.Zero)
            {
                WaylandNative.XdgSurfaceDestroy(xdgSurface);
                WaylandNative.SurfaceDestroy(wlSurface);
                return false;
            }

            xdgPopup = WaylandNative.XdgSurfaceGetPopup(xdgSurface, _parentXdgSurface, xdgPositioner);
            WaylandNative.XdgPositionerDestroy(xdgPositioner);
            xdgPositioner = IntPtr.Zero;

            if (xdgPopup == IntPtr.Zero)
            {
                WaylandNative.XdgSurfaceDestroy(xdgSurface);
                WaylandNative.SurfaceDestroy(wlSurface);
                return false;
            }

            AttachXdgPopupListener(xdgPopup);

            _wlSurface = wlSurface;
            _xdgSurface = xdgSurface;
            _xdgPopup = xdgPopup;
            _xdgConfigured = false;
            _hasPendingPopupConfigure = false;
            RegisterActivePopup(wlSurface);

            // Grab must occur before the initial wl_surface::commit per xdg-shell specification.
            if (_grabSeat && _wlSeat != IntPtr.Zero && _lastInputSerial != 0u)
            {
                WaylandNative.XdgPopupGrab(_xdgPopup, _wlSeat, _lastInputSerial);
            }

            WaylandNative.XdgSurfaceSetWindowGeometry(_xdgSurface, 0, 0, logicalW, logicalH);

            // Mandatory initial empty commit (no buffer attached) requests xdg_popup::configure + xdg_surface::configure.
            WaylandNative.SurfaceCommit(_wlSurface);
            WaylandNative.wl_display_roundtrip(_wlDisplay);
            return !_disposed && _wlSurface != IntPtr.Zero;
        }
        catch
        {
            if (xdgPositioner != IntPtr.Zero)
                try { WaylandNative.XdgPositionerDestroy(xdgPositioner); } catch { }

            if (_wlSurface != IntPtr.Zero || _xdgSurface != IntPtr.Zero || _xdgPopup != IntPtr.Zero)
            {
                DestroyLiveSurfaceObjects();
            }
            else
            {
                if (xdgPopup != IntPtr.Zero) try { WaylandNative.XdgPopupDestroy(xdgPopup); } catch { }
                if (xdgSurface != IntPtr.Zero) try { WaylandNative.XdgSurfaceDestroy(xdgSurface); } catch { }
                if (wlSurface != IntPtr.Zero) try { WaylandNative.SurfaceDestroy(wlSurface); } catch { }
            }

            return false;
        }
    }

    private IntPtr CreateConfiguredPositioner(int anchorX, int anchorY, int logicalWidth, int logicalHeight)
    {
        IntPtr positioner = WaylandNative.XdgWmBaseCreatePositioner(_xdgWmBase);
        if (positioner == IntPtr.Zero)
            return IntPtr.Zero;

        WaylandNative.XdgPositionerSetSize(positioner, Math.Max(1, logicalWidth), Math.Max(1, logicalHeight));
        WaylandNative.XdgPositionerSetAnchorRect(positioner, anchorX, anchorY, 1, 1);
        WaylandNative.XdgPositionerSetAnchor(positioner, WaylandProtocolExtensions.XdgAnchorTopLeft);
        WaylandNative.XdgPositionerSetGravity(positioner, WaylandProtocolExtensions.XdgGravityBottomRight);
        WaylandNative.XdgPositionerSetConstraintAdjustment(positioner, WaylandProtocolExtensions.XdgConstraintDefault);
        return positioner;
    }

    private void ApplyLiveBoundsUpdate()
    {
        if (!IsLiveWaylandMode || _disposed || !_isVisible)
            return;

        if (_xdgPopup == IntPtr.Zero || _xdgSurface == IntPtr.Zero || _wlSurface == IntPtr.Zero)
        {
            CreateAndCommitLivePopup();
            return;
        }

        int anchorX = (int)Math.Round(_boundsRelativeToOwner.X);
        int anchorY = (int)Math.Round(_boundsRelativeToOwner.Y);
        int logicalW = ComputeLogicalDimension(_boundsRelativeToOwner.Width);
        int logicalH = ComputeLogicalDimension(_boundsRelativeToOwner.Height);

        try
        {
            if (CanUseXdgPopupReposition(_xdgPopup))
            {
                IntPtr positioner = CreateConfiguredPositioner(anchorX, anchorY, logicalW, logicalH);
                if (positioner != IntPtr.Zero)
                {
                    try
                    {
                        uint token = ++_repositionToken;
                        WaylandNative.XdgPopupReposition(_xdgPopup, positioner, token);
                    }
                    finally
                    {
                        WaylandNative.XdgPositionerDestroy(positioner);
                    }

                    WaylandNative.XdgSurfaceSetWindowGeometry(_xdgSurface, 0, 0, logicalW, logicalH);
                    FlushWaylandDisplay();
                    return;
                }
            }

            // On xdg_popup v1/v2 (without reposition), recreate the popup with a fresh xdg_positioner.
            if (CreateAndCommitLivePopup() && _xdgConfigured && _isVisible && !_disposed)
                RenderNow();
        }
        catch
        {
            // Ignore transient Wayland protocol errors during popup relocation.
        }
    }

    private void DestroyLiveSurfaceObjects()
    {
        IntPtr surface = _wlSurface;
        IntPtr xdgSurface = _xdgSurface;
        IntPtr xdgPopup = _xdgPopup;

        _wlSurface = IntPtr.Zero;
        _xdgSurface = IntPtr.Zero;
        _xdgPopup = IntPtr.Zero;
        _xdgConfigured = false;
        _hasPendingPopupConfigure = false;

        if (surface != IntPtr.Zero)
            UnregisterActivePopup(surface);

        if (PlatformInfo.IsLinux && _wlDisplay != IntPtr.Zero)
        {
            if (xdgPopup != IntPtr.Zero)
                try { WaylandNative.XdgPopupDestroy(xdgPopup); } catch { }

            if (xdgSurface != IntPtr.Zero)
                try { WaylandNative.XdgSurfaceDestroy(xdgSurface); } catch { }

            if (surface != IntPtr.Zero)
                try { WaylandNative.SurfaceDestroy(surface); } catch { }
        }

#if !NET8_0_OR_GREATER
        RetireSurfaceDelegatesAndTables();
#endif
    }

    private void RenderSoftwareSurfacePass()
    {
        lock (_sync)
        {
            if (_disposed || _pixelWidth <= 0 || _pixelHeight <= 0)
                return;

            EnsureSoftwareSurfaceHost(_pixelWidth, _pixelHeight);
            SkiaSurfaceHost? host = _surfaceHost;
            if (host == null)
                return;

            float scale = _dpiScale > 0f ? _dpiScale : 1f;
            var dipSize = new MacSize(_pixelWidth / scale, _pixelHeight / scale);

            host.ApplyPerformanceMode(_performanceModeProvider());
            host.DrawSurface.Canvas.Clear(SKColors.Transparent);

            SkiaMacCanvas canvas = host.BorrowCanvas();
            canvas.Save();
            if (Math.Abs(scale - 1f) > 0.001f)
                canvas.Scale(scale, scale);

            try
            {
                using (SkiaFontCache.SuppressLcdSubpixel())
                {
                    RenderFrame?.Invoke(canvas, dipSize, scale);
                }
            }
            finally
            {
                canvas.Restore();
            }

            if (_disposed || _surfaceHost == null)
                return;

            host.Flush();
            Interlocked.Increment(ref _renderedFrameCount);
        }
    }

    private void PresentShmFrame()
    {
        if (!IsLiveWaylandMode || _disposed || !_isVisible || !_xdgConfigured || _wlSurface == IntPtr.Zero)
            return;

        int targetW = AlignToBufferScale(_pixelWidth, _bufferScale);
        int targetH = AlignToBufferScale(_pixelHeight, _bufferScale);
        ShmSlot? slot = AcquireAvailableShmSlot(targetW, targetH);
        if (slot == null || slot.MappedPtr == IntPtr.Zero || slot.WlBuffer == IntPtr.Zero)
        {
            _shmPresentDeferred = true;
            return;
        }

        _shmPresentDeferred = false;

        bool copiedPixels;
        lock (_sync)
        {
            if (_disposed || !_isVisible || !_xdgConfigured || _wlSurface == IntPtr.Zero || _surfaceHost == null)
                return;

            if (_surfaceHost.PixelWidth != slot.Width || _surfaceHost.PixelHeight != slot.Height)
            {
                Invalidate();
                return;
            }

            copiedPixels = _surfaceHost.ReadPixelsTo(slot.MappedPtr, slot.Stride);
        }

        if (!copiedPixels)
            return;

        try
        {
            slot.Busy = true;

            WaylandNative.SurfaceAttach(_wlSurface, slot.WlBuffer, 0, 0);
            if (_wlCompositorVersion >= 3u)
                WaylandNative.SurfaceSetBufferScale(_wlSurface, Math.Max(1, _bufferScale));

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

        if (IsLiveWaylandMode)
        {
            try
            {
                WaylandNative.wl_display_flush(_wlDisplay);
                WaylandNative.wl_display_dispatch_pending(_wlDisplay);
            }
            catch
            {
            }

            idle = TryAcquireIdleShmSlot(width, height);
            if (idle != null)
                return idle;
        }

        if (_shmSlots.Count < MaxShmSlotCount)
        {
            var extraSlot = new ShmSlot();
            if (EnsureShmSlotReady(extraSlot, width, height))
            {
                _shmSlots.Add(extraSlot);
                return extraSlot;
            }

            DestroyShmSlot(extraSlot);
        }

        if (IsLiveWaylandMode)
        {
            try
            {
                WaylandNative.wl_display_roundtrip(_wlDisplay);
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
        if (!IsLiveWaylandMode || width <= 0 || height <= 0)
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
                try
                {
                    slot.Busy = false;
                    if (!_disposed && _shmPresentDeferred)
                    {
                        _shmPresentDeferred = false;
                        Invalidate();
                    }
                }
                catch
                {
                }
            };
            slot.ReleaseDelegateHandle = GCHandle.Alloc(releaseCallback, GCHandleType.Normal);
            slot.ListenerTable = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(
                slot.ListenerTable,
                0,
                Marshal.GetFunctionPointerForDelegate<BufferReleaseDelegate>(releaseCallback));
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
                if (buffer != IntPtr.Zero) try { WaylandNative.BufferDestroy(buffer); } catch { }
                if (pool != IntPtr.Zero) try { WaylandNative.ShmPoolDestroy(pool); } catch { }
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

        if (slot.ReleaseDelegateHandle.IsAllocated)
        {
            slot.ReleaseDelegateHandle.Free();
            slot.ReleaseDelegateHandle = default;
        }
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

    // -------------------------------------------------------------------------
    // Wayland Compositor Event Callbacks
    // -------------------------------------------------------------------------

    private void OnXdgPopupConfigure(IntPtr xdgPopup, int x, int y, int width, int height)
    {
        if (_disposed || xdgPopup == IntPtr.Zero || xdgPopup != _xdgPopup)
            return;

        _pendingConfigureX = x;
        _pendingConfigureY = y;
        _pendingConfigureWidth = width;
        _pendingConfigureHeight = height;
        _hasPendingPopupConfigure = true;
    }

    private void OnXdgPopupDone(IntPtr xdgPopup)
    {
        if (_disposed || (xdgPopup != IntPtr.Zero && _xdgPopup != IntPtr.Zero && xdgPopup != _xdgPopup))
            return;

        DispatchPopupDone();
    }

    private void OnXdgPopupRepositioned(IntPtr xdgPopup, uint token)
    {
        if (_disposed || xdgPopup == IntPtr.Zero || xdgPopup != _xdgPopup)
            return;

        // Compositor follows repositioned with xdg_popup::configure + xdg_surface::configure.
        _repositionToken = token;
    }

    private void OnXdgSurfaceConfigure(IntPtr xdgSurface, uint serial)
    {
        if (_disposed || xdgSurface == IntPtr.Zero || xdgSurface != _xdgSurface)
            return;

        try
        {
            WaylandNative.XdgSurfaceAckConfigure(xdgSurface, serial);
            _xdgConfigured = true;

            if (_hasPendingPopupConfigure)
            {
                _hasPendingPopupConfigure = false;
                int logicalW = _pendingConfigureWidth > 0
                    ? Math.Min(MaxPopupDimensionDip, _pendingConfigureWidth)
                    : ComputeLogicalDimension(_boundsRelativeToOwner.Width);
                int logicalH = _pendingConfigureHeight > 0
                    ? Math.Min(MaxPopupDimensionDip, _pendingConfigureHeight)
                    : ComputeLogicalDimension(_boundsRelativeToOwner.Height);

                _boundsRelativeToOwner = new MacRect(_pendingConfigureX, _pendingConfigureY, logicalW, logicalH);
                RecomputeSurfaceMetrics(_boundsRelativeToOwner);
                EnsureSoftwareSurfaceHost(_pixelWidth, _pixelHeight);
                WaylandNative.XdgSurfaceSetWindowGeometry(xdgSurface, 0, 0, logicalW, logicalH);
            }

            if (_isVisible && !_disposed)
                RenderNow();
            else
                FlushWaylandDisplay();
        }
        catch
        {
            // Ignore transient Wayland protocol errors during configure handling.
        }
    }

    // -------------------------------------------------------------------------
    // NativeAOT [UnmanagedCallersOnly] vs net48 Pinned Delegate Listener Wiring
    // -------------------------------------------------------------------------

#if NET8_0_OR_GREATER
    private IntPtr GetSelfUserData()
    {
        if (!_selfHandle.IsAllocated)
            _selfHandle = GCHandle.Alloc(this, GCHandleType.Normal);

        return GCHandle.ToIntPtr(_selfHandle);
    }

    private void AttachXdgSurfaceListener(IntPtr xdgSurface)
    {
        if (xdgSurface != IntPtr.Zero)
            WaylandNative.wl_proxy_add_listener(xdgSurface, NativeListenerTables.Instance.XdgSurface, GetSelfUserData());
    }

    private void AttachXdgPopupListener(IntPtr xdgPopup)
    {
        if (xdgPopup != IntPtr.Zero)
            WaylandNative.wl_proxy_add_listener(xdgPopup, NativeListenerTables.Instance.XdgPopup, GetSelfUserData());
    }

    private static WaylandOsPopupWindow? TryGetPopupFromData(IntPtr data)
    {
        if (data == IntPtr.Zero)
            return null;

        GCHandle handle = GCHandle.FromIntPtr(data);
        return handle.IsAllocated ? handle.Target as WaylandOsPopupWindow : null;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnXdgSurfaceConfigure(IntPtr data, IntPtr xdgSurface, uint serial)
    {
        WaylandOsPopupWindow? popup = null;
        try
        {
            popup = TryGetPopupFromData(data);
            if (popup == null || !popup.TryEnterNativeCallback())
                return;

            try
            {
                popup.OnXdgSurfaceConfigure(xdgSurface, serial);
            }
            finally
            {
                popup.ExitNativeCallback();
            }
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnXdgPopupConfigure(IntPtr data, IntPtr xdgPopup, int x, int y, int width, int height)
    {
        WaylandOsPopupWindow? popup = null;
        try
        {
            popup = TryGetPopupFromData(data);
            if (popup == null || !popup.TryEnterNativeCallback())
                return;

            try
            {
                popup.OnXdgPopupConfigure(xdgPopup, x, y, width, height);
            }
            finally
            {
                popup.ExitNativeCallback();
            }
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnXdgPopupDone(IntPtr data, IntPtr xdgPopup)
    {
        WaylandOsPopupWindow? popup = null;
        try
        {
            popup = TryGetPopupFromData(data);
            if (popup == null || !popup.TryEnterNativeCallback())
                return;

            try
            {
                popup.OnXdgPopupDone(xdgPopup);
            }
            finally
            {
                popup.ExitNativeCallback();
            }
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnXdgPopupRepositioned(IntPtr data, IntPtr xdgPopup, uint token)
    {
        WaylandOsPopupWindow? popup = null;
        try
        {
            popup = TryGetPopupFromData(data);
            if (popup == null || !popup.TryEnterNativeCallback())
                return;

            try
            {
                popup.OnXdgPopupRepositioned(xdgPopup, token);
            }
            finally
            {
                popup.ExitNativeCallback();
            }
        }
        catch
        {
        }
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
            WaylandOsPopupWindow? owner = slot.Owner;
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

    private sealed class NativeListenerTables
    {
        private static readonly object s_lock = new();
        private static NativeListenerTables? s_instance;

        public readonly IntPtr XdgSurface;
        public readonly IntPtr XdgPopup;
        public readonly IntPtr Buffer;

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
            XdgSurface = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnXdgSurfaceConfigure);

            // Include all 3 xdg_popup events (configure, popup_done, repositioned) for both v2 and v3+ compatibility.
            XdgPopup = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, int, int, void>)&NativeOnXdgPopupConfigure,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnXdgPopupDone,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnXdgPopupRepositioned);

            Buffer = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnBufferRelease);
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
    private void AttachXdgSurfaceListener(IntPtr xdgSurface)
    {
        if (xdgSurface == IntPtr.Zero)
            return;

        XdgSurfaceConfigureDelegate onConfigure = (_, s, serial) =>
        {
            try
            {
                if (!TryEnterNativeCallback())
                    return;
                try { OnXdgSurfaceConfigure(s, serial); }
                finally { ExitNativeCallback(); }
            }
            catch
            {
            }
        };

        IntPtr fnPtr = PinSurfaceCallback(
            onConfigure,
            Marshal.GetFunctionPointerForDelegate<XdgSurfaceConfigureDelegate>(onConfigure));
        AttachSurfaceListenerTable(xdgSurface, fnPtr);
    }

    private void AttachXdgPopupListener(IntPtr xdgPopup)
    {
        if (xdgPopup == IntPtr.Zero)
            return;

        XdgPopupConfigureDelegate onConfigure = (_, p, x, y, w, h) =>
        {
            try
            {
                if (!TryEnterNativeCallback())
                    return;
                try { OnXdgPopupConfigure(p, x, y, w, h); }
                finally { ExitNativeCallback(); }
            }
            catch
            {
            }
        };

        XdgPopupDoneDelegate onDone = (_, p) =>
        {
            try
            {
                if (!TryEnterNativeCallback())
                    return;
                try { OnXdgPopupDone(p); }
                finally { ExitNativeCallback(); }
            }
            catch
            {
            }
        };

        XdgPopupRepositionedDelegate onRepositioned = (_, p, token) =>
        {
            try
            {
                if (!TryEnterNativeCallback())
                    return;
                try { OnXdgPopupRepositioned(p, token); }
                finally { ExitNativeCallback(); }
            }
            catch
            {
            }
        };

        AttachSurfaceListenerTable(
            xdgPopup,
            PinSurfaceCallback(onConfigure, Marshal.GetFunctionPointerForDelegate<XdgPopupConfigureDelegate>(onConfigure)),
            PinSurfaceCallback(onDone, Marshal.GetFunctionPointerForDelegate<XdgPopupDoneDelegate>(onDone)),
            PinSurfaceCallback(onRepositioned, Marshal.GetFunctionPointerForDelegate<XdgPopupRepositionedDelegate>(onRepositioned)));
    }

    private IntPtr PinSurfaceCallback(Delegate callback, IntPtr fnPtr)
    {
        _surfacePinnedHandles.Add(GCHandle.Alloc(callback, GCHandleType.Normal));
        return fnPtr;
    }

    private void AttachSurfaceListenerTable(IntPtr proxy, params IntPtr[] entries)
    {
        if (proxy == IntPtr.Zero || entries == null || entries.Length == 0)
            return;

        IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * entries.Length);
        _surfaceListenerTables.Add(table);
        for (int i = 0; i < entries.Length; i++)
            Marshal.WriteIntPtr(table, i * IntPtr.Size, entries[i]);

        WaylandNative.wl_proxy_add_listener(proxy, table, IntPtr.Zero);
    }

    private void RetireSurfaceDelegatesAndTables()
    {
        lock (_sync)
        {
            if (_inNativeCallbackDepth > 0)
            {
                for (int i = 0; i < _surfaceListenerTables.Count; i++)
                    _deferredFreeTables.Add(_surfaceListenerTables[i]);
                _surfaceListenerTables.Clear();

                for (int i = 0; i < _surfacePinnedHandles.Count; i++)
                    _deferredFreeHandles.Add(_surfacePinnedHandles[i]);
                _surfacePinnedHandles.Clear();
                return;
            }

            FreeTableList(_surfaceListenerTables);
            FreeHandleList(_surfacePinnedHandles);
            FreeTableList(_deferredFreeTables);
            FreeHandleList(_deferredFreeHandles);
        }
    }

    private static void FreeTableList(List<IntPtr> tables)
    {
        for (int i = 0; i < tables.Count; i++)
        {
            IntPtr ptr = tables[i];
            if (ptr != IntPtr.Zero)
                Marshal.FreeHGlobal(ptr);
        }
        tables.Clear();
    }

    private static void FreeHandleList(List<GCHandle> handles)
    {
        for (int i = 0; i < handles.Count; i++)
        {
            GCHandle handle = handles[i];
            if (handle.IsAllocated)
                handle.Free();
        }
        handles.Clear();
    }
#endif

    private bool TryEnterNativeCallback()
    {
        lock (_sync)
        {
            if (_disposed)
                return false;

            _inNativeCallbackDepth++;
            return true;
        }
    }

    private void ExitNativeCallback()
    {
        bool shouldReleaseDeferred = false;
        lock (_sync)
        {
            if (_inNativeCallbackDepth > 0)
                _inNativeCallbackDepth--;

            if (_inNativeCallbackDepth == 0)
                shouldReleaseDeferred = true;
        }

        if (shouldReleaseDeferred)
            ReleaseDeferredHandlesIfSafe();
    }

    private void ReleaseDeferredHandlesIfSafe()
    {
        lock (_sync)
        {
            if (_inNativeCallbackDepth > 0)
                return;

#if NET8_0_OR_GREATER
            if (_disposed && _selfHandle.IsAllocated)
            {
                _selfHandle.Free();
                _selfHandle = default;
            }
#else
            FreeTableList(_deferredFreeTables);
            FreeHandleList(_deferredFreeHandles);
            if (_disposed)
            {
                FreeTableList(_surfaceListenerTables);
                FreeHandleList(_surfacePinnedHandles);
            }
#endif
        }
    }

    // -------------------------------------------------------------------------
    // xdg_popup Capability Query
    // -------------------------------------------------------------------------

    private static unsafe bool CanUseXdgPopupReposition(IntPtr xdgPopup)
    {
        if (xdgPopup == IntPtr.Zero)
            return false;

        IntPtr ifacePtr = WaylandNative.ProtocolInterfaces.XdgPopup;
        if (ifacePtr == IntPtr.Zero)
            return false;

        WaylandNative.wl_interface iface = *(WaylandNative.wl_interface*)ifacePtr;
        if (iface.method_count < 3)
            return false;

        try
        {
            return WaylandNative.wl_proxy_get_version(xdgPopup) >= 3u;
        }
        catch
        {
            return false;
        }
    }

    // -------------------------------------------------------------------------
    // Geometry, Surface Host, Scheduling, and Input Bookkeeping Helpers
    // -------------------------------------------------------------------------

    private void EnsureSoftwareSurfaceHost(int pixelWidth, int pixelHeight)
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            int safeW = MathHelper.Clamp(pixelWidth, 1, MaxPopupDimensionPx);
            int safeH = MathHelper.Clamp(pixelHeight, 1, MaxPopupDimensionPx);

            if (_surfaceHost == null)
            {
                _surfaceHost = SkiaSurfaceHost.CreateSoftware(safeW, safeH, requiresPerPixelAlpha: true);
                _surfaceHost.ApplyPerformanceMode(_performanceModeProvider());
            }
            else if (_surfaceHost.PixelWidth != safeW || _surfaceHost.PixelHeight != safeH)
            {
                _surfaceHost.Resize(safeW, safeH, 0);
            }
        }
    }

    private MacRect ResolveEffectiveBounds(MacRect dipBoundsRelativeToOwner)
    {
        MacRect sanitized = SanitizeBounds(dipBoundsRelativeToOwner);
        if (!IsLiveWaylandMode && _ownerViewportSizeProvider != null)
        {
            try
            {
                MacSize viewport = _ownerViewportSizeProvider();
                if (viewport.Width > 0f && viewport.Height > 0f)
                    return ClampBoundsToViewport(sanitized, viewport);
            }
            catch
            {
                // Fall back to sanitized bounds if viewport provider fails.
            }
        }

        return sanitized;
    }

    private void RecomputeSurfaceMetrics(MacRect dipBounds)
    {
        float rawScale = GetSafeDpiScale();
        int logicalW = ComputeLogicalDimension(dipBounds.Width);
        int logicalH = ComputeLogicalDimension(dipBounds.Height);

        if (IsLiveWaylandMode)
        {
            _bufferScale = ComputeBufferScale(rawScale, _wlCompositorVersion, isLiveWayland: true);
            _dpiScale = _bufferScale;
            int maxLogical = Math.Max(1, MaxPopupDimensionPx / _bufferScale);
            int clampedLogicalW = MathHelper.Clamp(logicalW, 1, maxLogical);
            int clampedLogicalH = MathHelper.Clamp(logicalH, 1, maxLogical);
            _pixelWidth = clampedLogicalW * _bufferScale;
            _pixelHeight = clampedLogicalH * _bufferScale;
        }
        else
        {
            _dpiScale = MathHelper.Clamp(rawScale, 0.5f, 4.0f);
            _bufferScale = ComputeBufferScale(_dpiScale, _wlCompositorVersion, isLiveWayland: false);
            _pixelWidth = MathHelper.Clamp((int)Math.Round(dipBounds.Width * _dpiScale), 1, MaxPopupDimensionPx);
            _pixelHeight = MathHelper.Clamp((int)Math.Round(dipBounds.Height * _dpiScale), 1, MaxPopupDimensionPx);
        }
    }

    private float GetSafeDpiScale()
    {
        try
        {
            float scale = _dpiScaleProvider();
            return float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f ? 1f : scale;
        }
        catch
        {
            return 1f;
        }
    }

    private static int ComputeBufferScale(float dpiScale, uint compositorVersion, bool isLiveWayland)
    {
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 1f)
            return 1;

        if (isLiveWayland && compositorVersion < 3u)
            return 1;

        return MathHelper.Clamp((int)Math.Ceiling(dpiScale - 0.001f), 1, 4);
    }

    private static int AlignToBufferScale(int pixels, int bufferScale)
    {
        int scale = Math.Max(1, bufferScale);
        int clamped = MathHelper.Clamp(pixels, scale, MaxPopupDimensionPx);
        int remainder = clamped % scale;
        if (remainder == 0)
            return clamped;

        int roundedUp = clamped + (scale - remainder);
        return roundedUp <= MaxPopupDimensionPx ? roundedUp : (clamped - remainder);
    }

    private static int ComputeLogicalDimension(float dipDimension)
    {
        if (float.IsNaN(dipDimension) || float.IsInfinity(dipDimension) || dipDimension < 1f)
            return 1;

        return MathHelper.Clamp((int)Math.Round(dipDimension), 1, MaxPopupDimensionDip);
    }

    private static MacRect SanitizeBounds(MacRect rect)
    {
        float x = float.IsNaN(rect.X) || float.IsInfinity(rect.X) ? 0f : rect.X;
        float y = float.IsNaN(rect.Y) || float.IsInfinity(rect.Y) ? 0f : rect.Y;
        float w = float.IsNaN(rect.Width) || float.IsInfinity(rect.Width) || rect.Width < 1f
            ? 1f
            : Math.Min(rect.Width, MaxPopupDimensionDip);
        float h = float.IsNaN(rect.Height) || float.IsInfinity(rect.Height) || rect.Height < 1f
            ? 1f
            : Math.Min(rect.Height, MaxPopupDimensionDip);
        return new MacRect(x, y, w, h);
    }

    private bool QueueDeferredRender()
    {
        if (_disposed || !_isVisible)
            return false;

        if (Interlocked.CompareExchange(ref _renderQueued, 1, 0) != 0)
            return true;

        if (TryPostToUiThread(RenderIfNeeded))
            return true;

        Interlocked.Exchange(ref _renderQueued, 0);
        return false;
    }

    private void RenderIfNeeded()
    {
        Interlocked.Exchange(ref _renderQueued, 0);
        if (_disposed || !_isVisible || !_needsRender)
            return;

        RenderNow();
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
                // Fall through to host queue or direct render.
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

    private void FlushWaylandDisplay()
    {
        if (!IsLiveWaylandMode || _disposed)
            return;

        try
        {
            WaylandNative.wl_display_flush(_wlDisplay);
        }
        catch
        {
            // Ignore Wayland socket errors during teardown.
        }
    }

    private void RegisterActivePopup(IntPtr wlSurface)
    {
        if (wlSurface == IntPtr.Zero)
            return;

        lock (s_popupsLock)
        {
            s_activePopups[wlSurface] = this;
        }
    }

    private void UnregisterActivePopup(IntPtr wlSurface)
    {
        if (wlSurface == IntPtr.Zero)
            return;

        lock (s_popupsLock)
        {
            if (s_activePopups.TryGetValue(wlSurface, out WaylandOsPopupWindow? existing) &&
                ReferenceEquals(existing, this))
            {
                s_activePopups.Remove(wlSurface);
            }
        }
    }

    private void UpdatePressedButton(MacPointerButton button, bool isPressed)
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
            _pressedButtonMask |= bit;
            _primaryPressedButton = button;
        }
        else
        {
            _pressedButtonMask &= ~bit;
            if (_primaryPressedButton == button)
                _primaryPressedButton = ResolveButtonFromMask(_pressedButtonMask);
        }
    }

    private void ClearPressedButtons()
    {
        _pressedButtonMask = 0u;
        _primaryPressedButton = MacPointerButton.None;
    }

    private MacPointerButton ResolveActivePointerButton()
    {
        if (_primaryPressedButton != MacPointerButton.None)
            return _primaryPressedButton;

        return ResolveButtonFromMask(_pressedButtonMask);
    }

    private static MacPointerButton ResolveButtonFromMask(uint mask)
    {
        if ((mask & PointerButtonMaskLeft) != 0u)
            return MacPointerButton.Left;
        if ((mask & PointerButtonMaskRight) != 0u)
            return MacPointerButton.Right;
        if ((mask & PointerButtonMaskMiddle) != 0u)
            return MacPointerButton.Middle;

        return MacPointerButton.None;
    }

    private void ClearPendingScroll()
    {
        _pendingScrollX = 0f;
        _pendingScrollY = 0f;
        _hasPendingScroll = false;
        _hasDiscreteScrollX = false;
        _hasDiscreteScrollY = false;
    }

    private void FlushPendingScroll(MacKeyModifiers modifiers)
    {
        if (!_hasPendingScroll)
            return;

        float dx = _pendingScrollX;
        float dy = _pendingScrollY;
        ClearPendingScroll();

        if (Math.Abs(dx) > 0.0001f || Math.Abs(dy) > 0.0001f)
            DispatchScrollWheel(new MacScrollEventArgs(_lastPointerPos, dx, dy, modifiers));
    }
}

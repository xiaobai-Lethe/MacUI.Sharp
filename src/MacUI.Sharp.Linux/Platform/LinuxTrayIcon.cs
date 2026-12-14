using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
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
/// Native Linux desktop system tray / notification area adapter implementing <see cref="IMacTrayIconBackend"/>.
/// Docks directly into X11 system trays via <c>_NET_SYSTEM_TRAY_S{n}</c> XEmbed (painting custom
/// <see cref="MacImageSource"/> icons or a MacUI badge via Skia + <c>XPutImage</c> with left/double-click
/// and right-click context menu support on a dedicated lightweight X11 thread), detects D-Bus
/// <c>org.kde.StatusNotifierWatcher</c> hosts, forwards desktop notifications to <c>notify-send</c>,
/// and honestly reports <see cref="IsSupported"/> as <see langword="false"/> on headless or non-Linux systems.
/// </summary>
public sealed class LinuxTrayIcon : IMacTrayIconBackend
{
    private const string LibC = "libc";
    private const int DefaultIconSize = 24;
    private const int MinIconSize = 16;
    private const int MaxIconSize = 64;
    private const int SystemTrayRequestDock = 0;
    private const int XEmbedVersion = 0;
    private const int XEmbedMapped = 1;
    private const ulong CWOverrideRedirect = 1UL << 9;
    private const long DoubleClickMaxDelayMs = 400;
    private const int TrayPollIntervalMs = 50;
    private const int SupportProbeCacheMs = 2000;
    private const int DbusProbeTimeoutMs = 350;
    private const int StdoutDrainGraceMs = 200;

    [DllImport(LibC, EntryPoint = "poll", SetLastError = true)]
    private static unsafe extern int PollNative(X11Native.PollFd* fds, UIntPtr nfds, int timeout);

    [DllImport(X11Native.LibX11, EntryPoint = "XRaiseWindow")]
    private static extern int XRaiseWindow(IntPtr display, IntPtr window);

    private static readonly object s_probeSync = new();
    private static bool s_notifySendProbed;
    private static string? s_notifySendPath;
    private static string? s_dbusSendPath;
    private static string? s_gdbusPath;
    private static long s_supportCacheTimestampTicks;
    private static bool s_supportCacheValue;
    private static bool s_supportCacheInitialized;
    private static volatile bool s_pollUnavailable;

    private readonly object _sync = new();
    private readonly IntPtr _ownerWindowHandle;
    private readonly List<MacTrayMenuItem> _menuItems = new();

    private string _tooltip = string.Empty;
    private MacImageSource? _icon;
    private bool _isVisible;
    private bool _disposed;
    private volatile bool _isDocked;
    private volatile bool _stopRequested;
    private volatile bool _tooltipDirty;
    private volatile bool _iconDirty;
    private volatile bool _menuDirty;
    private Thread? _trayThread;
    private int _trayThreadManagedId;

    public LinuxTrayIcon(IntPtr ownerWindowHandle = default)
    {
        _ownerWindowHandle = ownerWindowHandle;
    }

    /// <summary>
    /// Dynamically detects whether a real Linux graphical system tray host
    /// (X11 <c>_NET_SYSTEM_TRAY_S{n}</c> manager or D-Bus <c>org.kde.StatusNotifierWatcher</c>)
    /// is running in the current session. Always returns <see langword="false"/> in headless
    /// or non-Linux environments so apps never hide their main window to a non-existent tray.
    /// </summary>
    public bool IsSupported
    {
        get
        {
            if (_disposed || !PlatformInfo.IsLinux || !HasLinuxDesktopSession())
                return false;

            if (_isDocked)
                return true;

            return ProbeSystemTrayAvailability();
        }
    }

    public bool IsVisible => _isVisible && !_disposed;

    /// <summary>
    /// Gets a value indicating whether the X11 <c>_NET_SYSTEM_TRAY</c> XEmbed icon window is actively docked.
    /// </summary>
    public bool IsDocked => _isDocked && !_disposed;

    public IntPtr OwnerWindowHandle => _ownerWindowHandle;

    public string Tooltip
    {
        get
        {
            lock (_sync)
                return _tooltip;
        }
    }

    public IReadOnlyList<MacTrayMenuItem> MenuItems
    {
        get
        {
            lock (_sync)
                return _menuItems.ToArray();
        }
    }

    /// <summary>
    /// Gets or sets the optional custom icon rendered into the Linux tray window.
    /// When <see langword="null"/>, a built-in MacUI badge is painted.
    /// </summary>
    public MacImageSource? Icon
    {
        get
        {
            lock (_sync)
                return _icon;
        }
        set => SetIcon(value);
    }

    public string? LastNotificationTitle { get; private set; }

    public string? LastNotificationMessage { get; private set; }

    public bool IsNotifySendAvailable => PlatformInfo.IsLinux && !string.IsNullOrEmpty(ResolveNotifySendPath());

    public event Action? Clicked;
    public event Action? DoubleClicked;

    public void SetIcon(MacImageSource? icon)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _icon = icon;
            _iconDirty = true;
        }
    }

    public void Show(string tooltip, IReadOnlyList<MacTrayMenuItem> menuItems)
    {
        if (_disposed)
            return;

        bool shouldStartThread;
        lock (_sync)
        {
            _tooltip = tooltip ?? string.Empty;
            CopyMenuItemsLocked(menuItems);
            _isVisible = true;
            _tooltipDirty = true;
            _iconDirty = true;
            _menuDirty = true;
            shouldStartThread = PlatformInfo.IsLinux && HasX11Display() && _trayThread == null;
            if (shouldStartThread)
            {
                _stopRequested = false;
                var thread = new Thread(RunX11TrayThread)
                {
                    IsBackground = true,
                    Name = "MacUI.LinuxTrayIcon"
                };
                _trayThread = thread;
                thread.Start();
            }
        }
    }

    public void UpdateTooltip(string tooltip)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _tooltip = tooltip ?? string.Empty;
            _tooltipDirty = true;
        }
    }

    public void UpdateMenu(IReadOnlyList<MacTrayMenuItem> menuItems)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            CopyMenuItemsLocked(menuItems);
            _menuDirty = true;
        }
    }

    public void ShowNotification(string title, string message)
    {
        if (_disposed)
            return;

        string safeTitle = title ?? string.Empty;
        string safeMessage = message ?? string.Empty;
        LastNotificationTitle = safeTitle;
        LastNotificationMessage = safeMessage;

        if (!PlatformInfo.IsLinux || !HasLinuxDesktopSession())
            return;

        string? notifySend = ResolveNotifySendPath();
        if (string.IsNullOrEmpty(notifySend))
            return;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = notifySend!,
                UseShellExecute = false,
                CreateNoWindow = true
            };

#if NET5_0_OR_GREATER
            startInfo.ArgumentList.Add("--");
            startInfo.ArgumentList.Add(safeTitle);
            startInfo.ArgumentList.Add(safeMessage);
#else
            startInfo.Arguments = $"-- {QuoteArgument(safeTitle)} {QuoteArgument(safeMessage)}";
#endif

            Process? proc = Process.Start(startInfo);
            proc?.Dispose();
        }
        catch
        {
            // Never fail if notify-send or the desktop notification daemon is unavailable.
        }
    }

    public void Hide()
    {
        Thread? threadToJoin;
        lock (_sync)
        {
            _isVisible = false;
            _stopRequested = true;
            threadToJoin = _trayThread;
            _trayThread = null;
        }

        if (threadToJoin != null && Environment.CurrentManagedThreadId != _trayThreadManagedId)
        {
            try { threadToJoin.Join(500); } catch { }
        }

        _isDocked = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Hide();

        lock (_sync)
        {
            _menuItems.Clear();
            _icon = null;
        }

        Clicked = null;
        DoubleClicked = null;
    }

    internal void RaiseClicked()
    {
        if (!_disposed)
            Clicked?.Invoke();
    }

    internal void RaiseDoubleClicked()
    {
        if (!_disposed)
            DoubleClicked?.Invoke();
    }

    // -------------------------------------------------------------------------
    // Dedicated X11 _NET_SYSTEM_TRAY_S{screen} XEmbed Thread & Context Menu
    // -------------------------------------------------------------------------

    private void RunX11TrayThread()
    {
        _trayThreadManagedId = Environment.CurrentManagedThreadId;

        IntPtr display = IntPtr.Zero;
        IntPtr trayWindow = IntPtr.Zero;
        IntPtr colormap = IntPtr.Zero;
        IntPtr gc = IntPtr.Zero;
        IntPtr iconPixels = IntPtr.Zero;
        IntPtr popupWindow = IntPtr.Zero;
        IntPtr popupGc = IntPtr.Zero;
        IntPtr popupPixels = IntPtr.Zero;
        int popupWidth = 0;
        int popupHeight = 0;
        int popupHoveredIndex = -1;
        MacTrayMenuItem[] popupSnapshot = Array.Empty<MacTrayMenuItem>();

        try
        {
            X11Native.XInitThreads();
            display = X11Native.XOpenDisplay(null);
            if (display == IntPtr.Zero)
                return;

            int screen = X11Native.XDefaultScreen(display);
            IntPtr root = X11Native.XRootWindow(display, screen);
            IntPtr traySelectionAtom = X11Native.XInternAtom(display, $"_NET_SYSTEM_TRAY_S{screen}", false);
            IntPtr trayManager = traySelectionAtom != IntPtr.Zero
                ? X11Native.XGetSelectionOwner(display, traySelectionAtom)
                : IntPtr.Zero;

            if (trayManager == IntPtr.Zero)
                return;

            IntPtr visual = X11Native.XDefaultVisual(display, screen);
            int depth = X11Native.XDefaultDepth(display, screen);
            if (X11Native.XMatchVisualInfo(display, screen, 32, X11Native.TrueColor, out X11Native.XVisualInfo vinfo) != 0 &&
                vinfo.visual != IntPtr.Zero)
            {
                visual = vinfo.visual;
                depth = vinfo.depth;
                colormap = X11Native.XCreateColormap(display, root, visual, X11Native.AllocNone);
            }

            int iconW = DefaultIconSize;
            int iconH = DefaultIconSize;

            var attrs = new X11Native.XSetWindowAttributes
            {
                background_pixel = IntPtr.Zero,
                border_pixel = IntPtr.Zero,
                colormap = colormap,
                event_mask = new IntPtr(
                    X11Native.ExposureMask |
                    X11Native.ButtonPressMask |
                    X11Native.StructureNotifyMask |
                    X11Native.PropertyChangeMask)
            };

            ulong mask = X11Native.CWBackPixel | X11Native.CWBorderPixel | X11Native.CWEventMask;
            if (colormap != IntPtr.Zero)
                mask |= X11Native.CWColormap;

            trayWindow = X11Native.XCreateWindow(
                display,
                root,
                0,
                0,
                (uint)iconW,
                (uint)iconH,
                0u,
                depth,
                (uint)X11Native.InputOutput,
                visual,
                new UIntPtr(mask),
                ref attrs);

            if (trayWindow == IntPtr.Zero)
                return;

            // Publish _XEMBED_INFO = [XEMBED_VERSION (0), XEMBED_MAPPED (1)] so the tray manager maps our icon.
            IntPtr xembedInfoAtom = X11Native.XInternAtom(display, "_XEMBED_INFO", false);
            if (xembedInfoAtom != IntPtr.Zero)
            {
                IntPtr[] xembedInfo = { new IntPtr(XEmbedVersion), new IntPtr(XEmbedMapped) };
                IntPtr infoMem = Marshal.AllocHGlobal(IntPtr.Size * 2);
                try
                {
                    Marshal.Copy(xembedInfo, 0, infoMem, 2);
                    X11Native.XChangeProperty(
                        display,
                        trayWindow,
                        xembedInfoAtom,
                        xembedInfoAtom,
                        32,
                        X11Native.PropModeReplace,
                        infoMem,
                        2);
                }
                finally
                {
                    Marshal.FreeHGlobal(infoMem);
                }
            }

            IntPtr netWmNameAtom = X11Native.XInternAtom(display, "_NET_WM_NAME", false);
            IntPtr utf8StringAtom = X11Native.XInternAtom(display, "UTF8_STRING", false);
            ApplyTrayTooltipX11(display, trayWindow, netWmNameAtom, utf8StringAtom, Tooltip);
            _tooltipDirty = false;

            // Request docking into the active X11 system tray manager.
            IntPtr trayOpcodeAtom = X11Native.XInternAtom(display, "_NET_SYSTEM_TRAY_OPCODE", false);
            if (trayOpcodeAtom == IntPtr.Zero)
                return;

            var dockMsg = new X11Native.XEvent();
            dockMsg.ClientMessageEvent = new X11Native.XClientMessageEvent
            {
                type = X11Native.ClientMessage,
                display = display,
                window = trayManager,
                message_type = trayOpcodeAtom,
                format = 32,
                ptr1 = new IntPtr(X11Native.CurrentTime),
                ptr2 = new IntPtr(SystemTrayRequestDock),
                ptr3 = trayWindow,
                ptr4 = IntPtr.Zero,
                ptr5 = IntPtr.Zero
            };

            X11Native.XSendEvent(display, trayManager, false, IntPtr.Zero, ref dockMsg);
            X11Native.XFlush(display);

            gc = X11Native.XCreateGC(display, trayWindow, UIntPtr.Zero, IntPtr.Zero);
            if (gc == IntPtr.Zero)
                return;

            _isDocked = true;
            PaintTrayIconX11(display, trayWindow, gc, visual, depth, iconW, iconH, ref iconPixels);
            _iconDirty = false;

            long lastLeftClickMs = 0;
            int displayFd = X11Native.XConnectionNumber(display);

            while (!_stopRequested && !_disposed)
            {
                while (!_stopRequested && !_disposed && X11Native.XPending(display) > 0)
                {
                    X11Native.XNextEvent(display, out X11Native.XEvent ev);

                    if (popupWindow != IntPtr.Zero && ev.AnyEvent.window == popupWindow)
                    {
                        HandlePopupEvent(
                            display,
                            visual,
                            depth,
                            ref popupWindow,
                            ref popupGc,
                            ref popupPixels,
                            popupWidth,
                            popupHeight,
                            ref popupHoveredIndex,
                            popupSnapshot,
                            ref ev);
                        continue;
                    }

                    switch (ev.type)
                    {
                        case X11Native.Expose:
                            if (ev.ExposeEvent.count == 0)
                                PaintTrayIconX11(display, trayWindow, gc, visual, depth, iconW, iconH, ref iconPixels);
                            break;

                        case X11Native.ConfigureNotify:
                        {
                            int newW = MathHelper.Clamp(ev.ConfigureEvent.width, MinIconSize, MaxIconSize);
                            int newH = MathHelper.Clamp(ev.ConfigureEvent.height, MinIconSize, MaxIconSize);
                            if (newW != iconW || newH != iconH)
                            {
                                iconW = newW;
                                iconH = newH;
                                PaintTrayIconX11(display, trayWindow, gc, visual, depth, iconW, iconH, ref iconPixels);
                            }
                            break;
                        }

                        case X11Native.ButtonPress:
                        {
                            uint button = ev.ButtonEvent.button;
                            if (button == 1u)
                            {
                                ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
                                long nowMs = Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
                                bool isDouble = lastLeftClickMs > 0 && (nowMs - lastLeftClickMs) <= DoubleClickMaxDelayMs;
                                lastLeftClickMs = isDouble ? 0 : nowMs;

                                if (isDouble)
                                    DispatchCallbackToUiThread(RaiseDoubleClicked);
                                else
                                    DispatchCallbackToUiThread(RaiseClicked);
                            }
                            else if (button == 3u)
                            {
                                MacTrayMenuItem[] items = SnapshotMenuItems();
                                if (items.Length > 0)
                                {
                                    OpenOrReplacePopupMenu(
                                        display,
                                        screen,
                                        root,
                                        visual,
                                        depth,
                                        colormap,
                                        ev.ButtonEvent.x_root,
                                        ev.ButtonEvent.y_root,
                                        items,
                                        ref popupWindow,
                                        ref popupGc,
                                        ref popupPixels,
                                        out popupWidth,
                                        out popupHeight,
                                        out popupHoveredIndex,
                                        out popupSnapshot);
                                }
                                else
                                {
                                    DispatchCallbackToUiThread(RaiseClicked);
                                }
                            }
                            break;
                        }

                        case X11Native.DestroyNotify:
                            if (ev.AnyEvent.window == trayWindow)
                            {
                                trayWindow = IntPtr.Zero;
                                return;
                            }
                            break;
                    }
                }

                if (_stopRequested || _disposed)
                    break;

                if (_tooltipDirty)
                {
                    _tooltipDirty = false;
                    ApplyTrayTooltipX11(display, trayWindow, netWmNameAtom, utf8StringAtom, Tooltip);
                }

                if (_iconDirty)
                {
                    _iconDirty = false;
                    PaintTrayIconX11(display, trayWindow, gc, visual, depth, iconW, iconH, ref iconPixels);
                }

                if (_menuDirty)
                {
                    _menuDirty = false;
                    if (popupWindow != IntPtr.Zero)
                        ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
                }

                WaitForX11Fd(displayFd, TrayPollIntervalMs);
            }
        }
        catch
        {
            // Never crash background tray thread on disconnected/minimal X11 servers.
        }
        finally
        {
            _isDocked = false;

            if (display != IntPtr.Zero)
            {
                ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);

                if (gc != IntPtr.Zero)
                    try { X11Native.XFreeGC(display, gc); } catch { }

                if (trayWindow != IntPtr.Zero)
                    try { X11Native.XDestroyWindow(display, trayWindow); } catch { }

                if (colormap != IntPtr.Zero)
                    try { X11Native.XFreeColormap(display, colormap); } catch { }

                try { X11Native.XFlush(display); } catch { }
                try { X11Native.XCloseDisplay(display); } catch { }
            }

            if (iconPixels != IntPtr.Zero)
                Marshal.FreeHGlobal(iconPixels);

            lock (_sync)
            {
                if (ReferenceEquals(_trayThread, Thread.CurrentThread))
                    _trayThread = null;
            }
        }
    }

    private void PaintTrayIconX11(
        IntPtr display,
        IntPtr window,
        IntPtr gc,
        IntPtr visual,
        int depth,
        int width,
        int height,
        ref IntPtr pixelBuffer)
    {
        int safeW = MathHelper.Clamp(width, MinIconSize, MaxIconSize);
        int safeH = MathHelper.Clamp(height, MinIconSize, MaxIconSize);
        int stride = safeW * 4;
        int byteCount = stride * safeH;

        var info = new SKImageInfo(safeW, safeH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(info);
        if (surface == null)
            return;

        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        MacImageSource? customIcon = Icon;
        bool drewCustom = false;
        if (customIcon != null)
        {
            using SKImage? decoded = DecodeMacImageSource(customIcon);
            if (decoded != null)
            {
                var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
                using var imgPaint = new SKPaint { IsAntialias = true };
                canvas.DrawImage(decoded, new SKRect(1f, 1f, safeW - 1f, safeH - 1f), sampling, imgPaint);
                drewCustom = true;
            }
        }

        if (!drewCustom)
            DrawDefaultMacUiTrayBadge(canvas, safeW, safeH);

        surface.Flush();

        if (pixelBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(pixelBuffer);
            pixelBuffer = IntPtr.Zero;
        }

        pixelBuffer = Marshal.AllocHGlobal(byteCount);
        if (!surface.ReadPixels(info, pixelBuffer, stride, 0, 0))
            return;

        IntPtr xImage = X11Native.XCreateImage(
            display,
            visual,
            (uint)(depth > 0 ? depth : 24),
            X11Native.ZPixmap,
            0,
            pixelBuffer,
            (uint)safeW,
            (uint)safeH,
            32,
            stride);

        if (xImage != IntPtr.Zero)
        {
            try
            {
                X11Native.XPutImage(display, window, gc, xImage, 0, 0, 0, 0, (uint)safeW, (uint)safeH);
                X11Native.XFlush(display);
            }
            finally
            {
                // Free only the XImage header; pixelBuffer remains owned by this tray thread.
                X11Native.XFree(xImage);
            }
        }
    }

    private static void DrawDefaultMacUiTrayBadge(SKCanvas canvas, int width, int height)
    {
        float margin = Math.Max(1f, width * 0.08f);
        var rect = new SKRect(margin, margin, width - margin, height - margin);
        float radius = Math.Max(3f, rect.Width * 0.24f);

        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(rect.Left, rect.Top),
            new SKPoint(rect.Right, rect.Bottom),
            new[] { new SKColor(0x0A, 0x84, 0xFF), new SKColor(0x00, 0x55, 0xD4) },
            null,
            SKShaderTileMode.Clamp);

        using var bgPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Shader = shader
        };
        canvas.DrawRoundRect(rect, radius, radius, bgPaint);

        using var borderPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            Color = new SKColor(0xFF, 0xFF, 0xFF, 0x55)
        };
        canvas.DrawRoundRect(rect, radius, radius, borderPaint);

        using var font = new SKFont(SKTypeface.Default, Math.Max(10f, rect.Height * 0.62f))
        {
            Edging = SKFontEdging.Antialias
        };
        using var textPaint = new SKPaint
        {
            IsAntialias = true,
            Color = SKColors.White,
            Style = SKPaintStyle.Fill
        };
        float baselineY = rect.MidY - (font.Metrics.Ascent + font.Metrics.Descent) * 0.5f;
        canvas.DrawText("M", rect.MidX, baselineY, SKTextAlign.Center, font, textPaint);
    }

    private static SKImage? DecodeMacImageSource(MacImageSource source)
    {
        try
        {
            if (source.IsRawBgra && source.BgraPixels != null && source.PixelWidth > 0 && source.PixelHeight > 0)
            {
                var info = new SKImageInfo(source.PixelWidth, source.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
                using SKData? data = SKData.CreateCopy(source.BgraPixels);
                if (data != null)
                    return SKImage.FromPixels(info, data, info.RowBytes);
            }

            if (source.IsEncoded && source.EncodedBytes != null && source.EncodedBytes.Length > 0)
            {
                using SKData? data = SKData.CreateCopy(source.EncodedBytes);
                if (data != null)
                    return SKImage.FromEncodedData(data);
            }
        }
        catch
        {
        }

        return null;
    }

    private void OpenOrReplacePopupMenu(
        IntPtr display,
        int screen,
        IntPtr root,
        IntPtr visual,
        int depth,
        IntPtr colormap,
        int rootX,
        int rootY,
        MacTrayMenuItem[] items,
        ref IntPtr popupWindow,
        ref IntPtr popupGc,
        ref IntPtr popupPixels,
        out int popupWidth,
        out int popupHeight,
        out int hoveredIndex,
        out MacTrayMenuItem[] snapshot)
    {
        ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
        snapshot = items;
        hoveredIndex = -1;

        const int itemHeight = 28;
        const int sepHeight = 9;
        const int padV = 6;
        popupWidth = 196;
        int totalH = padV * 2;
        for (int i = 0; i < items.Length; i++)
            totalH += items[i].IsSeparator ? sepHeight : itemHeight;
        popupHeight = Math.Max(36, totalH);

        int screenW = Math.Max(popupWidth, X11Native.XDisplayWidth(display, screen));
        int screenH = Math.Max(popupHeight, X11Native.XDisplayHeight(display, screen));
        int px = MathHelper.Clamp(rootX, 4, Math.Max(4, screenW - popupWidth - 4));
        int py = rootY + popupHeight + 8 <= screenH
            ? rootY + 4
            : Math.Max(4, rootY - popupHeight - 4);

        var attrs = new X11Native.XSetWindowAttributes
        {
            background_pixel = IntPtr.Zero,
            border_pixel = IntPtr.Zero,
            colormap = colormap,
            override_redirect = 1,
            event_mask = new IntPtr(
                X11Native.ExposureMask |
                X11Native.ButtonPressMask |
                X11Native.PointerMotionMask |
                X11Native.LeaveWindowMask |
                X11Native.KeyPressMask)
        };

        ulong mask = X11Native.CWBackPixel | X11Native.CWBorderPixel | X11Native.CWEventMask | CWOverrideRedirect;
        if (colormap != IntPtr.Zero)
            mask |= X11Native.CWColormap;

        popupWindow = X11Native.XCreateWindow(
            display,
            root,
            px,
            py,
            (uint)popupWidth,
            (uint)popupHeight,
            0u,
            depth,
            (uint)X11Native.InputOutput,
            visual,
            new UIntPtr(mask),
            ref attrs);

        if (popupWindow == IntPtr.Zero)
            return;

        popupGc = X11Native.XCreateGC(display, popupWindow, UIntPtr.Zero, IntPtr.Zero);
        if (popupGc == IntPtr.Zero)
        {
            ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
            return;
        }

        X11Native.XMapWindow(display, popupWindow);
        XRaiseWindow(display, popupWindow);
        PaintPopupMenuX11(display, popupWindow, popupGc, visual, depth, popupWidth, popupHeight, items, hoveredIndex, ref popupPixels);
    }

    private void HandlePopupEvent(
        IntPtr display,
        IntPtr visual,
        int depth,
        ref IntPtr popupWindow,
        ref IntPtr popupGc,
        ref IntPtr popupPixels,
        int popupWidth,
        int popupHeight,
        ref int hoveredIndex,
        MacTrayMenuItem[] items,
        ref X11Native.XEvent ev)
    {
        switch (ev.type)
        {
            case X11Native.Expose:
                if (ev.ExposeEvent.count == 0)
                    PaintPopupMenuX11(display, popupWindow, popupGc, visual, depth, popupWidth, popupHeight, items, hoveredIndex, ref popupPixels);
                break;

            case X11Native.MotionNotify:
            {
                int idx = HitTestPopupItem(items, ev.MotionEvent.y);
                if (idx != hoveredIndex)
                {
                    hoveredIndex = idx;
                    PaintPopupMenuX11(display, popupWindow, popupGc, visual, depth, popupWidth, popupHeight, items, hoveredIndex, ref popupPixels);
                }
                break;
            }

            case X11Native.ButtonPress:
            {
                int idx = HitTestPopupItem(items, ev.ButtonEvent.y);
                ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
                if (idx >= 0 && idx < items.Length)
                {
                    MacTrayMenuItem chosen = items[idx];
                    if (!chosen.IsSeparator && chosen.IsEnabled && chosen.OnClick != null)
                        DispatchCallbackToUiThread(chosen.OnClick);
                }
                break;
            }

            case X11Native.LeaveNotify:
            case X11Native.KeyPress:
                ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
                break;
        }
    }

    private static int HitTestPopupItem(MacTrayMenuItem[] items, int y)
    {
        int cursorY = 6;
        for (int i = 0; i < items.Length; i++)
        {
            int h = items[i].IsSeparator ? 9 : 28;
            if (y >= cursorY && y < cursorY + h)
                return items[i].IsSeparator || !items[i].IsEnabled ? -1 : i;
            cursorY += h;
        }
        return -1;
    }

    private static void PaintPopupMenuX11(
        IntPtr display,
        IntPtr window,
        IntPtr gc,
        IntPtr visual,
        int depth,
        int width,
        int height,
        MacTrayMenuItem[] items,
        int hoveredIndex,
        ref IntPtr pixelBuffer)
    {
        int stride = width * 4;
        int byteCount = stride * height;
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(info);
        if (surface == null)
            return;

        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        var outer = new SKRect(0.5f, 0.5f, width - 0.5f, height - 0.5f);
        using var bgPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x26, 0x26, 0x2B, 0xF5), Style = SKPaintStyle.Fill };
        using var borderPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0xFF, 0xFF, 0xFF, 0x30), Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
        canvas.DrawRoundRect(outer, 8f, 8f, bgPaint);
        canvas.DrawRoundRect(outer, 8f, 8f, borderPaint);

        using var hoverPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x0A, 0x84, 0xFF, 0xE8), Style = SKPaintStyle.Fill };
        using var sepPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0xFF, 0xFF, 0xFF, 0x26), StrokeWidth = 1f };
        using var font = new SKFont(SKTypeface.Default, 13f) { Edging = SKFontEdging.Antialias };
        using var textPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };

        float y = 6f;
        for (int i = 0; i < items.Length; i++)
        {
            MacTrayMenuItem item = items[i];
            if (item.IsSeparator)
            {
                float midY = y + 4.5f;
                canvas.DrawLine(10f, midY, width - 10f, midY, sepPaint);
                y += 9f;
                continue;
            }

            if (i == hoveredIndex && item.IsEnabled)
                canvas.DrawRoundRect(new SKRect(5f, y + 1f, width - 5f, y + 27f), 5f, 5f, hoverPaint);

            textPaint.Color = !item.IsEnabled
                ? new SKColor(0x98, 0x98, 0xA0)
                : SKColors.White;

            string label = item.IsChecked ? "\u2713 " + item.Title : item.Title;
            float baselineY = y + 14f - (font.Metrics.Ascent + font.Metrics.Descent) * 0.5f;
            canvas.DrawText(label, 12f, baselineY, SKTextAlign.Left, font, textPaint);
            y += 28f;
        }

        surface.Flush();

        if (pixelBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(pixelBuffer);
            pixelBuffer = IntPtr.Zero;
        }

        pixelBuffer = Marshal.AllocHGlobal(byteCount);
        if (!surface.ReadPixels(info, pixelBuffer, stride, 0, 0))
            return;

        IntPtr xImage = X11Native.XCreateImage(
            display,
            visual,
            (uint)(depth > 0 ? depth : 24),
            X11Native.ZPixmap,
            0,
            pixelBuffer,
            (uint)width,
            (uint)height,
            32,
            stride);

        if (xImage != IntPtr.Zero)
        {
            try
            {
                X11Native.XPutImage(display, window, gc, xImage, 0, 0, 0, 0, (uint)width, (uint)height);
                X11Native.XFlush(display);
            }
            finally
            {
                X11Native.XFree(xImage);
            }
        }
    }

    private static void ClosePopupWindow(IntPtr display, ref IntPtr popupWindow, ref IntPtr popupGc, ref IntPtr popupPixels)
    {
        if (popupGc != IntPtr.Zero)
        {
            try { X11Native.XFreeGC(display, popupGc); } catch { }
            popupGc = IntPtr.Zero;
        }

        if (popupWindow != IntPtr.Zero)
        {
            try { X11Native.XDestroyWindow(display, popupWindow); X11Native.XFlush(display); } catch { }
            popupWindow = IntPtr.Zero;
        }

        if (popupPixels != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(popupPixels);
            popupPixels = IntPtr.Zero;
        }
    }

    private static void ApplyTrayTooltipX11(IntPtr display, IntPtr window, IntPtr netWmNameAtom, IntPtr utf8StringAtom, string tooltip)
    {
        try
        {
            string safe = tooltip ?? string.Empty;
            X11Native.XStoreName(display, window, safe);
            X11Native.TrySetUtf8Property(display, window, netWmNameAtom, utf8StringAtom, safe);
            X11Native.XFlush(display);
        }
        catch
        {
        }
    }

    private static void WaitForX11Fd(int fd, int timeoutMs)
    {
        if (s_pollUnavailable || fd < 0)
        {
            Thread.Sleep(Math.Min(timeoutMs, 25));
            return;
        }

        try
        {
            unsafe
            {
                X11Native.PollFd pfd = new()
                {
                    fd = fd,
                    events = X11Native.POLLIN,
                    revents = 0
                };
                PollNative(&pfd, new UIntPtr(1u), timeoutMs);
            }
        }
        catch (DllNotFoundException)
        {
            s_pollUnavailable = true;
            Thread.Sleep(Math.Min(timeoutMs, 25));
        }
        catch (EntryPointNotFoundException)
        {
            s_pollUnavailable = true;
            Thread.Sleep(Math.Min(timeoutMs, 25));
        }
        catch
        {
            Thread.Sleep(Math.Min(timeoutMs, 25));
        }
    }

    private static void DispatchCallbackToUiThread(Action callback)
    {
        if (callback == null)
            return;

        void InvokeSafe()
        {
            try { callback(); } catch { }
        }

        if (MacDispatcher.IsBound)
        {
            try
            {
                MacDispatcher.Post(InvokeSafe);
                return;
            }
            catch
            {
            }
        }

        LinuxPlatformHost? activeHost = LinuxPlatformHost.ActiveHost;
        if (activeHost != null)
        {
            try
            {
                activeHost.PostToUiThread(InvokeSafe);
                return;
            }
            catch
            {
            }
        }

        InvokeSafe();
    }

    // -------------------------------------------------------------------------
    // Dynamic Runtime Detection: _NET_SYSTEM_TRAY_S{n} + D-Bus StatusNotifierWatcher
    // -------------------------------------------------------------------------

    private static bool ProbeSystemTrayAvailability()
    {
        long nowTicks = Stopwatch.GetTimestamp();
        lock (s_probeSync)
        {
            if (s_supportCacheInitialized)
            {
                double elapsedMs = (nowTicks - s_supportCacheTimestampTicks) * 1000.0 / Stopwatch.Frequency;
                if (elapsedMs >= 0.0 && elapsedMs < SupportProbeCacheMs)
                    return s_supportCacheValue;
            }
        }

        bool supported = HasActiveX11SystemTrayManager() || HasStatusNotifierWatcherDbusService();

        lock (s_probeSync)
        {
            s_supportCacheValue = supported;
            s_supportCacheTimestampTicks = Stopwatch.GetTimestamp();
            s_supportCacheInitialized = true;
            return supported;
        }
    }

    private static bool HasActiveX11SystemTrayManager()
    {
        if (!PlatformInfo.IsLinux || !HasX11Display())
            return false;

        IntPtr display = IntPtr.Zero;
        try
        {
            X11Native.XInitThreads();
            display = X11Native.XOpenDisplay(null);
            if (display == IntPtr.Zero)
                return false;

            int screen = X11Native.XDefaultScreen(display);
            IntPtr atom = X11Native.XInternAtom(display, $"_NET_SYSTEM_TRAY_S{screen}", true);
            if (atom == IntPtr.Zero)
                return false;

            return X11Native.XGetSelectionOwner(display, atom) != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (display != IntPtr.Zero)
            {
                try { X11Native.XCloseDisplay(display); } catch { }
            }
        }
    }

    private static bool HasStatusNotifierWatcherDbusService()
    {
        if (!PlatformInfo.IsLinux || !HasLinuxDesktopSession())
            return false;

        EnsureToolsProbed();

        if (!string.IsNullOrEmpty(s_gdbusPath))
        {
            string? output = TryRunShortCommand(
                s_gdbusPath!,
                new[]
                {
                    "call",
                    "--session",
                    "--dest", "org.freedesktop.DBus",
                    "--object-path", "/org/freedesktop/DBus",
                    "--method", "org.freedesktop.DBus.NameHasOwner",
                    "org.kde.StatusNotifierWatcher"
                },
                DbusProbeTimeoutMs);

            if (!string.IsNullOrEmpty(output) &&
                output!.IndexOf("true", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        if (!string.IsNullOrEmpty(s_dbusSendPath))
        {
            string? output = TryRunShortCommand(
                s_dbusSendPath!,
                new[]
                {
                    "--session",
                    "--print-reply",
                    "--dest=org.freedesktop.DBus",
                    "/org/freedesktop/DBus",
                    "org.freedesktop.DBus.NameHasOwner",
                    "string:org.kde.StatusNotifierWatcher"
                },
                DbusProbeTimeoutMs);

            if (!string.IsNullOrEmpty(output) &&
                output!.IndexOf("boolean true", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static string? TryRunShortCommand(string executablePath, IReadOnlyList<string> args, int timeoutMs)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };

#if NET5_0_OR_GREATER
            for (int i = 0; i < args.Count; i++)
                startInfo.ArgumentList.Add(args[i]);
#else
            var joined = new StringBuilder();
            for (int i = 0; i < args.Count; i++)
            {
                if (i > 0) joined.Append(' ');
                joined.Append(LinuxFileDialogProvider.EscapeProcessArgument(args[i]));
            }
            startInfo.Arguments = joined.ToString();
#endif

            using Process? proc = Process.Start(startInfo);
            if (proc == null)
                return null;

            var stdoutLock = new object();
            var stdoutBuilder = new StringBuilder();
            int completedDisposed = 0;
            using var stdoutCompleted = new ManualResetEventSlim(false);

            try
            {
                proc.OutputDataReceived += (_, e) =>
                {
                    if (e.Data == null)
                    {
                        if (Volatile.Read(ref completedDisposed) == 0)
                        {
                            try { stdoutCompleted.Set(); } catch (ObjectDisposedException) { }
                        }
                        return;
                    }

                    lock (stdoutLock)
                    {
                        if (stdoutBuilder.Length > 0)
                            stdoutBuilder.Append('\n');
                        stdoutBuilder.Append(e.Data);
                    }
                };
                proc.ErrorDataReceived += (_, _) => { };

                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(); } catch { }
                    try { proc.CancelOutputRead(); } catch { }
                    try { proc.CancelErrorRead(); } catch { }
                    return null;
                }

                stdoutCompleted.Wait(StdoutDrainGraceMs);
                if (proc.ExitCode != 0)
                    return null;

                lock (stdoutLock)
                    return stdoutBuilder.ToString();
            }
            finally
            {
                Volatile.Write(ref completedDisposed, 1);
            }
        }
        catch
        {
            return null;
        }
    }

    private MacTrayMenuItem[] SnapshotMenuItems()
    {
        lock (_sync)
            return _menuItems.ToArray();
    }

    private void CopyMenuItemsLocked(IReadOnlyList<MacTrayMenuItem>? menuItems)
    {
        _menuItems.Clear();
        if (menuItems == null)
            return;

        for (int i = 0; i < menuItems.Count; i++)
            _menuItems.Add(menuItems[i]);
    }

    private static bool HasX11Display()
    {
        return PlatformInfo.IsLinux && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));
    }

    private static bool HasLinuxDesktopSession()
    {
        if (!PlatformInfo.IsLinux)
            return false;

        string? display = Environment.GetEnvironmentVariable("DISPLAY");
        string? wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
        return !string.IsNullOrWhiteSpace(display) || !string.IsNullOrWhiteSpace(wayland);
    }

    private static string? ResolveNotifySendPath()
    {
        EnsureToolsProbed();
        return s_notifySendPath;
    }

    private static void EnsureToolsProbed()
    {
        if (!PlatformInfo.IsLinux)
            return;

        lock (s_probeSync)
        {
            if (s_notifySendProbed)
                return;

            s_notifySendProbed = true;
            s_notifySendPath = LinuxFileDialogProvider.FindExecutableInPath("notify-send");
            s_dbusSendPath = LinuxFileDialogProvider.FindExecutableInPath("dbus-send");
            s_gdbusPath = LinuxFileDialogProvider.FindExecutableInPath("gdbus");
        }
    }

#if !NET5_0_OR_GREATER
    private static string QuoteArgument(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "\"\"";

        var sb = new StringBuilder(value.Length + 4);
        sb.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            if (ch == '\\' || ch == '"')
                sb.Append('\\');
            sb.Append(ch);
        }
        sb.Append('"');
        return sb.ToString();
    }
#endif
}

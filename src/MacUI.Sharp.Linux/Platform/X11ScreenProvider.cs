using System.Globalization;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Multi-monitor display discovery provider for Linux X11 implementing <see cref="IMacScreenProvider"/>.
/// Queries XRandR 1.5 monitors (<see cref="X11Native.TryQueryMonitors(IntPtr, IntPtr, out MacRect[], out string[], out int)"/>),
/// EWMH <c>_NET_WORKAREA</c>, X11 DPI scaling (<see cref="X11Native.QueryDpiScale"/>), and display refresh rate
/// (<see cref="X11Native.QueryDisplayRefreshRate"/>).
/// </summary>
internal sealed class X11ScreenProvider : IMacScreenProvider
{
    [DllImport(X11Native.LibXrandr, EntryPoint = "XRRQueryExtension")]
    private static extern int XRRQueryExtension(IntPtr display, out int eventBase, out int errorBase);

    [DllImport(X11Native.LibXrandr, EntryPoint = "XRRQueryVersion")]
    private static extern int XRRQueryVersion(IntPtr display, out int majorVersion, out int minorVersion);

    private static volatile bool s_xrandrUnavailable;

    private readonly Func<IntPtr>? _displayAccessor;

    public X11ScreenProvider(Func<IntPtr>? displayAccessor = null)
    {
        _displayAccessor = displayAccessor;
    }

    /// <inheritdoc />
    public IReadOnlyList<MacScreenInfo> GetAllScreens()
    {
        if (!PlatformInfo.IsLinux)
            return Array.Empty<MacScreenInfo>();

        IntPtr display = AcquireDisplay(out bool ownsDisplay);
        if (display == IntPtr.Zero)
            return Array.Empty<MacScreenInfo>();

        try
        {
            return QueryScreensCore(display);
        }
        catch
        {
            return Array.Empty<MacScreenInfo>();
        }
        finally
        {
            ReleaseDisplay(display, ownsDisplay);
        }
    }

    /// <inheritdoc />
    public MacScreenInfo? GetScreenFromWindow(IntPtr nativeHandle)
    {
        if (!PlatformInfo.IsLinux || nativeHandle == IntPtr.Zero)
            return null;

        IntPtr display = AcquireDisplay(out bool ownsDisplay);
        if (display == IntPtr.Zero)
            return null;

        try
        {
            IReadOnlyList<MacScreenInfo> screens = QueryScreensCore(display);
            if (screens.Count == 0)
                return null;

            int screen = X11Native.XDefaultScreen(display);
            IntPtr root = X11Native.XRootWindow(display, screen);
            if (root == IntPtr.Zero)
                return SelectPrimaryOrFirst(screens);

            if (X11Native.XGetWindowAttributes(display, nativeHandle, out X11Native.XWindowAttributes attrs) == 0)
                return SelectPrimaryOrFirst(screens);

            int winX = attrs.x;
            int winY = attrs.y;
            if (X11Native.XTranslateCoordinates(display, nativeHandle, root, 0, 0, out int rootX, out int rootY, out _))
            {
                winX = rootX;
                winY = rootY;
            }

            int winW = Math.Max(1, attrs.width);
            int winH = Math.Max(1, attrs.height);
            var windowRect = new MacRect(winX, winY, winW, winH);

            MacScreenInfo? bestOverlapScreen = null;
            double bestOverlapArea = 0.0;

            for (int i = 0; i < screens.Count; i++)
            {
                MacRect overlap = screens[i].Bounds.Intersect(windowRect);
                if (!overlap.IsEmpty)
                {
                    double area = (double)overlap.Width * overlap.Height;
                    if (area > bestOverlapArea)
                    {
                        bestOverlapArea = area;
                        bestOverlapScreen = screens[i];
                    }
                }
            }

            if (bestOverlapScreen != null)
                return bestOverlapScreen;

            return FindScreenForPoint(screens, windowRect.Center);
        }
        catch
        {
            return null;
        }
        finally
        {
            ReleaseDisplay(display, ownsDisplay);
        }
    }

    /// <inheritdoc />
    public MacScreenInfo? GetScreenFromPoint(MacPoint screenPoint)
    {
        if (!PlatformInfo.IsLinux)
            return null;

        IReadOnlyList<MacScreenInfo> screens = GetAllScreens();
        if (screens.Count == 0)
            return null;

        return FindScreenForPoint(screens, screenPoint);
    }

    private IntPtr AcquireDisplay(out bool ownsDisplay)
    {
        ownsDisplay = false;
        IntPtr borrowed = IntPtr.Zero;
        if (_displayAccessor != null)
        {
            try
            {
                borrowed = _displayAccessor();
            }
            catch
            {
                borrowed = IntPtr.Zero;
            }
        }

        if (borrowed != IntPtr.Zero)
            return borrowed;

        try
        {
            LinuxPlatformHost.EnsureXInitThreads();
            IntPtr opened = X11Native.XOpenDisplay(null);
            if (opened != IntPtr.Zero)
            {
                ownsDisplay = true;
                return opened;
            }
        }
        catch
        {
            // Headless or DISPLAY unavailable.
        }

        return IntPtr.Zero;
    }

    private static void ReleaseDisplay(IntPtr display, bool ownsDisplay)
    {
        if (ownsDisplay && display != IntPtr.Zero)
        {
            try
            {
                X11Native.XCloseDisplay(display);
            }
            catch
            {
                // Ignore X11 teardown errors.
            }
        }
    }

    private static IReadOnlyList<MacScreenInfo> QueryScreensCore(IntPtr display)
    {
        int defaultScreen = X11Native.XDefaultScreen(display);
        IntPtr rootWindow = X11Native.XRootWindow(display, defaultScreen);
        int displayW = Math.Max(1, X11Native.XDisplayWidth(display, defaultScreen));
        int displayH = Math.Max(1, X11Native.XDisplayHeight(display, defaultScreen));

        float dpiScale = X11Native.QueryDpiScale(display);
        int refreshHz = X11Native.QueryDisplayRefreshRate(display);
        bool hasNetWorkarea = TryQueryNetWorkarea(display, rootWindow, displayW, displayH, out MacRect netWorkarea);

        if (rootWindow != IntPtr.Zero &&
            SupportsXrandr15(display) &&
            X11Native.TryQueryMonitors(display, rootWindow, out MacRect[] monitors, out string[] names, out int primaryIndex) &&
            monitors.Length > 0)
        {
            var result = new MacScreenInfo[monitors.Length];
            int resolvedPrimary = primaryIndex >= 0 && primaryIndex < monitors.Length ? primaryIndex : 0;

            for (int i = 0; i < monitors.Length; i++)
            {
                MacRect bounds = monitors[i];
                MacRect workArea = bounds;
                if (hasNetWorkarea)
                {
                    MacRect intersected = bounds.Intersect(netWorkarea);
                    if (!intersected.IsEmpty &&
                        intersected.Width >= bounds.Width * 0.5f &&
                        intersected.Height >= bounds.Height * 0.5f)
                    {
                        workArea = intersected;
                    }
                }

                string deviceName = i < names.Length && !string.IsNullOrWhiteSpace(names[i])
                    ? names[i]
                    : "Display " + (i + 1).ToString(CultureInfo.InvariantCulture);

                result[i] = new MacScreenInfo(
                    deviceName,
                    bounds,
                    workArea,
                    dpiScale,
                    refreshHz,
                    isPrimary: i == resolvedPrimary);
            }

            return result;
        }

        var fallbackBounds = new MacRect(0f, 0f, displayW, displayH);
        MacRect fallbackWorkArea = hasNetWorkarea ? netWorkarea : fallbackBounds;
        return new[]
        {
            new MacScreenInfo(
                "Display 1",
                fallbackBounds,
                fallbackWorkArea,
                dpiScale,
                refreshHz,
                isPrimary: true)
        };
    }

    private static bool SupportsXrandr15(IntPtr display)
    {
        if (!PlatformInfo.IsLinux || s_xrandrUnavailable || display == IntPtr.Zero)
            return false;

        try
        {
            if (XRRQueryExtension(display, out _, out _) == 0)
                return false;

            if (XRRQueryVersion(display, out int major, out int minor) == 0)
                return false;

            return major > 1 || (major == 1 && minor >= 5);
        }
        catch (DllNotFoundException)
        {
            s_xrandrUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_xrandrUnavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryQueryNetWorkarea(
        IntPtr display,
        IntPtr rootWindow,
        int screenW,
        int screenH,
        out MacRect workarea)
    {
        workarea = MacRect.Empty;
        if (display == IntPtr.Zero || rootWindow == IntPtr.Zero)
            return false;

        try
        {
            IntPtr netWorkareaAtom = X11Native.XInternAtom(display, "_NET_WORKAREA", true);
            if (netWorkareaAtom == IntPtr.Zero)
                return false;

            int status = X11Native.XGetWindowProperty(
                display,
                rootWindow,
                netWorkareaAtom,
                IntPtr.Zero,
                new IntPtr(4),
                false,
                new IntPtr(X11Native.XA_CARDINAL),
                out _,
                out int actualFormat,
                out IntPtr nitems,
                out _,
                out IntPtr propData);

            if (status != 0 || propData == IntPtr.Zero)
                return false;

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
        catch
        {
            // Fall back to full monitor/display bounds when _NET_WORKAREA is unavailable.
        }

        return false;
    }

    private static MacScreenInfo FindScreenForPoint(IReadOnlyList<MacScreenInfo> screens, MacPoint point)
    {
        for (int i = 0; i < screens.Count; i++)
        {
            MacRect b = screens[i].Bounds;
            if (point.X >= b.Left && point.X < b.Right && point.Y >= b.Top && point.Y < b.Bottom)
                return screens[i];
        }

        int closestIndex = 0;
        double closestDistSq = double.MaxValue;
        for (int i = 0; i < screens.Count; i++)
        {
            MacRect b = screens[i].Bounds;
            double dx = point.X - b.CenterX;
            double dy = point.Y - b.CenterY;
            double distSq = (dx * dx) + (dy * dy);
            if (distSq < closestDistSq)
            {
                closestDistSq = distSq;
                closestIndex = i;
            }
        }

        return screens[closestIndex];
    }

    private static MacScreenInfo SelectPrimaryOrFirst(IReadOnlyList<MacScreenInfo> screens)
    {
        for (int i = 0; i < screens.Count; i++)
        {
            if (screens[i].IsPrimary)
                return screens[i];
        }

        return screens[0];
    }
}

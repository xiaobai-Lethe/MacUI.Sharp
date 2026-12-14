using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Multi-monitor display discovery provider for Linux X11 implementing <see cref="IMacScreenProvider"/>.
/// Queries XRandR 1.5 monitors (<see cref="X11Native.TryQueryMonitors(IntPtr, IntPtr, out MacRect[], out string[], out int)"/>),
/// per-output XRandR active CRTC mode refresh rates (<see cref="X11Native.XRRGetScreenResourcesCurrent"/> and
/// <see cref="ComputeModeRefreshRateHz"/>), EWMH <c>_NET_WORKAREA</c>, X11 DPI scaling
/// (<see cref="X11Native.QueryDpiScale"/>), and fallback display refresh rate (<see cref="X11Native.QueryDisplayRefreshRate"/>).
/// </summary>
public sealed class X11ScreenProvider : IMacScreenProvider
{
    private const int DefaultRefreshRateHz = 60;
    private const int MinRefreshRateHz = 24;
    private const int MaxRefreshRateHz = 1000;
    private const int MaxXrandrOutputCount = 64;
    private const int MaxXrandrModeCount = 4096;
    private const int MaxOutputNameBytes = 256;

    private static volatile bool s_xrandrResourcesUnavailable;

    private readonly Func<IntPtr>? _displayAccessor;

    /// <summary>
    /// Raised when an XRandR screen/output/CRTC configuration change or monitor hotplug is signalled via
    /// <see cref="NotifyMonitorsChanged"/>.
    /// </summary>
    public static event Action? ScreensChanged;

    /// <summary>
    /// Initializes a new <see cref="X11ScreenProvider"/> using an optional borrowed X11 <c>Display*</c> accessor.
    /// </summary>
    public X11ScreenProvider(Func<IntPtr>? displayAccessor = null)
    {
        _displayAccessor = displayAccessor;
    }

    /// <summary>
    /// Notifies listeners subscribed to <see cref="ScreensChanged"/> that X11 monitor topology,
    /// geometry, or active refresh rates have changed (for example upon receiving XRandR <c>RRScreenChangeNotify</c>).
    /// </summary>
    public static void NotifyMonitorsChanged()
    {
        Action? handler = ScreensChanged;
        if (handler == null)
            return;

        Delegate[] subscribers = handler.GetInvocationList();
        for (int i = 0; i < subscribers.Length; i++)
        {
            try
            {
                ((Action)subscribers[i])();
            }
            catch
            {
                // Isolate subscriber exceptions so X11 event dispatch never breaks on monitor hotplugs.
            }
        }
    }

    /// <summary>
    /// Computes the rounded refresh rate in Hz from XRandR <see cref="X11Native.XRRModeInfo"/> pixel clock,
    /// horizontal/vertical scan totals, and mode flags (<see cref="X11Native.RR_DoubleScan"/> /
    /// <see cref="X11Native.RR_Interlace"/>). Returns <c>60</c> for zero, non-finite, or out-of-range inputs,
    /// and clamps valid computed refresh rates cleanly to <c>[24 .. 1000]</c> Hz.
    /// </summary>
    public static int ComputeModeRefreshRateHz(ulong dotClock, ushort hTotal, ushort vTotal, uint modeFlags)
    {
        if (dotClock == 0UL || hTotal == 0 || vTotal == 0)
            return DefaultRefreshRateHz;

        double vTotalEff = vTotal;
        if ((modeFlags & X11Native.RR_DoubleScan) != 0u)
            vTotalEff *= 2.0;
        if ((modeFlags & X11Native.RR_Interlace) != 0u)
            vTotalEff /= 2.0;

        double totalPixelsPerFrame = hTotal * vTotalEff;
        if (double.IsNaN(totalPixelsPerFrame) || double.IsInfinity(totalPixelsPerFrame) || totalPixelsPerFrame <= 0.0)
            return DefaultRefreshRateHz;

        double hz = dotClock / totalPixelsPerFrame;
        if (double.IsNaN(hz) || double.IsInfinity(hz) || hz <= 0.5 || hz > 10000.0)
            return DefaultRefreshRateHz;

        int rounded = (int)Math.Round(hz);
        return MathHelper.Clamp(rounded, MinRefreshRateHz, MaxRefreshRateHz);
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

        if (float.IsNaN(screenPoint.X) || float.IsInfinity(screenPoint.X) ||
            float.IsNaN(screenPoint.Y) || float.IsInfinity(screenPoint.Y))
        {
            return SelectPrimaryOrFirst(screens);
        }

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
        int fallbackRefreshHz = X11Native.QueryDisplayRefreshRate(display);
        bool hasNetWorkarea = TryQueryNetWorkarea(display, rootWindow, displayW, displayH, out MacRect netWorkarea);

        if (rootWindow != IntPtr.Zero &&
            SupportsXrandr15(display) &&
            X11Native.TryQueryMonitors(display, rootWindow, out MacRect[] monitors, out string[] names, out int primaryIndex) &&
            monitors.Length > 0)
        {
            Dictionary<string, int>? outputRefreshRates = QueryOutputRefreshRates(display, rootWindow);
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

                int monitorRefreshHz = fallbackRefreshHz;
                if (outputRefreshRates != null &&
                    outputRefreshRates.TryGetValue(deviceName.Trim(), out int perOutputHz) &&
                    perOutputHz > 0)
                {
                    monitorRefreshHz = perOutputHz;
                }

                result[i] = new MacScreenInfo(
                    deviceName,
                    bounds,
                    workArea,
                    dpiScale,
                    monitorRefreshHz,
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
                fallbackRefreshHz,
                isPrimary: true)
        };
    }

    private static Dictionary<string, int>? QueryOutputRefreshRates(IntPtr display, IntPtr rootWindow)
    {
        if (!PlatformInfo.IsLinux || s_xrandrResourcesUnavailable || display == IntPtr.Zero || rootWindow == IntPtr.Zero)
            return null;

        IntPtr resourcesPtr = IntPtr.Zero;
        try
        {
            resourcesPtr = X11Native.XRRGetScreenResourcesCurrent(display, rootWindow);
            if (resourcesPtr == IntPtr.Zero)
                return null;

            X11Native.XRRScreenResources resources = Marshal.PtrToStructure<X11Native.XRRScreenResources>(resourcesPtr);
            if (resources.noutput <= 0 || resources.outputs == IntPtr.Zero ||
                resources.nmode <= 0 || resources.modes == IntPtr.Zero)
            {
                return null;
            }

            int modeCount = Math.Min(resources.nmode, MaxXrandrModeCount);
            int modeStride = Marshal.SizeOf<X11Native.XRRModeInfo>();
            var modeRefreshRates = new Dictionary<IntPtr, int>(modeCount);

            for (int m = 0; m < modeCount; m++)
            {
                IntPtr modePtr = IntPtr.Add(resources.modes, m * modeStride);
                X11Native.XRRModeInfo mode = Marshal.PtrToStructure<X11Native.XRRModeInfo>(modePtr);
                if (mode.id == IntPtr.Zero)
                    continue;

                ulong dotClock = mode.dotClock.ToUInt64();
                if (dotClock == 0UL ||
                    mode.hTotal == 0u || mode.hTotal > ushort.MaxValue ||
                    mode.vTotal == 0u || mode.vTotal > ushort.MaxValue)
                {
                    continue;
                }

                uint modeFlags = unchecked((uint)mode.modeFlags.ToUInt64());
                modeRefreshRates[mode.id] = ComputeModeRefreshRateHz(
                    dotClock,
                    (ushort)mode.hTotal,
                    (ushort)mode.vTotal,
                    modeFlags);
            }

            if (modeRefreshRates.Count == 0)
                return null;

            int outputCount = Math.Min(resources.noutput, MaxXrandrOutputCount);
            var outputRefreshRates = new Dictionary<string, int>(outputCount, StringComparer.OrdinalIgnoreCase);
            var crtcRefreshRates = new Dictionary<IntPtr, int>(outputCount);

            for (int o = 0; o < outputCount; o++)
            {
                IntPtr outputId = Marshal.ReadIntPtr(resources.outputs, o * IntPtr.Size);
                if (outputId == IntPtr.Zero)
                    continue;

                IntPtr outputInfoPtr = IntPtr.Zero;
                try
                {
                    outputInfoPtr = X11Native.XRRGetOutputInfo(display, resourcesPtr, outputId);
                    if (outputInfoPtr == IntPtr.Zero)
                        continue;

                    X11Native.XRROutputInfo outputInfo = Marshal.PtrToStructure<X11Native.XRROutputInfo>(outputInfoPtr);
                    if (outputInfo.crtc == IntPtr.Zero || outputInfo.connection == X11Native.RR_Disconnected)
                        continue;

                    string? outputName = ReadOutputName(outputInfo.name, outputInfo.nameLen);
                    if (string.IsNullOrWhiteSpace(outputName))
                        continue;

                    IntPtr crtcId = outputInfo.crtc;
                    if (!crtcRefreshRates.TryGetValue(crtcId, out int crtcHz))
                    {
                        crtcHz = 0;
                        IntPtr crtcInfoPtr = IntPtr.Zero;
                        try
                        {
                            crtcInfoPtr = X11Native.XRRGetCrtcInfo(display, resourcesPtr, crtcId);
                            if (crtcInfoPtr != IntPtr.Zero)
                            {
                                X11Native.XRRCrtcInfo crtcInfo = Marshal.PtrToStructure<X11Native.XRRCrtcInfo>(crtcInfoPtr);
                                if (crtcInfo.mode != IntPtr.Zero &&
                                    modeRefreshRates.TryGetValue(crtcInfo.mode, out int resolvedHz))
                                {
                                    crtcHz = resolvedHz;
                                }
                            }
                        }
                        finally
                        {
                            if (crtcInfoPtr != IntPtr.Zero)
                            {
                                try { X11Native.XRRFreeCrtcInfo(crtcInfoPtr); } catch { }
                            }
                        }

                        crtcRefreshRates[crtcId] = crtcHz;
                    }

                    if (crtcHz > 0)
                        outputRefreshRates[outputName!] = crtcHz;
                }
                finally
                {
                    if (outputInfoPtr != IntPtr.Zero)
                    {
                        try { X11Native.XRRFreeOutputInfo(outputInfoPtr); } catch { }
                    }
                }
            }

            return outputRefreshRates.Count > 0 ? outputRefreshRates : null;
        }
        catch (DllNotFoundException)
        {
            s_xrandrResourcesUnavailable = true;
            return null;
        }
        catch (EntryPointNotFoundException)
        {
            s_xrandrResourcesUnavailable = true;
            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (resourcesPtr != IntPtr.Zero)
            {
                try { X11Native.XRRFreeScreenResources(resourcesPtr); } catch { }
            }
        }
    }

    private static string? ReadOutputName(IntPtr namePtr, int nameLen)
    {
        if (namePtr == IntPtr.Zero)
            return null;

        if (nameLen > 0)
        {
            int safeLen = Math.Min(nameLen, MaxOutputNameBytes);
            byte[] buffer = new byte[safeLen];
            Marshal.Copy(namePtr, buffer, 0, safeLen);

            int actualLen = 0;
            while (actualLen < safeLen && buffer[actualLen] != 0)
                actualLen++;

            if (actualLen <= 0)
                return null;

            string decoded = Encoding.UTF8.GetString(buffer, 0, actualLen).Trim();
            return decoded.Length > 0 ? decoded : null;
        }

        string? fallback = Marshal.PtrToStringAnsi(namePtr);
        return string.IsNullOrWhiteSpace(fallback) ? null : fallback!.Trim();
    }

    private static bool SupportsXrandr15(IntPtr display) =>
        PlatformInfo.IsLinux && display != IntPtr.Zero && X11Native.SupportsRandRMonitors(display);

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

#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows multi-monitor discovery provider implementing <see cref="IMacScreenProvider"/>
/// via <c>EnumDisplayMonitors</c>, <c>GetMonitorInfoW(MONITORINFOEXW)</c>,
/// <see cref="Win32Native.TryGetDpiForMonitor(IntPtr)"/> (<c>shcore!GetDpiForMonitor</c>),
/// and <c>EnumDisplaySettingsExW</c>.
/// </summary>
public sealed partial class Win32ScreenProvider : IMacScreenProvider
{
    private const uint MinValidDpi = 48u;
    private const uint MaxValidDpi = 960u;
    private const float StandardDpi = 96f;
    private const int DefaultRefreshRateHz = 60;

#if NET8_0_OR_GREATER
    [LibraryImport(Win32Native.User32, EntryPoint = "EnumDisplayMonitors", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayMonitorsNative(
        IntPtr hdc,
        IntPtr lprcClip,
        IntPtr lpfnEnum,
        IntPtr dwData);

    [LibraryImport(Win32Native.User32)]
    private static partial uint GetDpiForSystem();
#else
    [DllImport(Win32Native.User32, ExactSpelling = true)]
    private static extern uint GetDpiForSystem();
#endif

    [DllImport(Win32Native.User32, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsExW(
        string? lpszDeviceName,
        int iModeNum,
        ref Win32Native.DEVMODEW lpDevMode,
        uint dwFlags);

    public Win32ScreenProvider()
    {
    }

    /// <summary>
    /// Normalizes a raw Windows monitor DPI value into a display scale factor relative to 96 DPI.
    /// Values in <c>[48 .. 960]</c> (<c>0.5x .. 10.0x</c>) return <c>rawDpi / 96f</c>;
    /// zero or out-of-range values fall back safely to <c>1f</c>.
    /// </summary>
    public static float NormalizeMonitorDpiScale(uint rawDpi) =>
        rawDpi >= MinValidDpi && rawDpi <= MaxValidDpi ? rawDpi / StandardDpi : 1f;

    /// <inheritdoc />
    public IReadOnlyList<MacScreenInfo> GetAllScreens()
    {
        if (!PlatformInfo.IsWindows)
            return Array.Empty<MacScreenInfo>();

        var screens = new List<MacScreenInfo>();
        try
        {
            EnumerateMonitors(screens);
        }
        catch
        {
            // Fall through to primary fallback below on restricted or headless environments.
        }

        if (screens.Count == 0)
        {
            try
            {
                IntPtr primaryMonitor = Win32Native.MonitorFromPoint(
                    new Win32Native.POINT { X = 0, Y = 0 },
                    Win32Native.MONITOR_DEFAULTTONEAREST);
                if (primaryMonitor != IntPtr.Zero &&
                    TryBuildScreenInfo(primaryMonitor, out MacScreenInfo? fallbackPrimary) &&
                    fallbackPrimary != null)
                {
                    screens.Add(fallbackPrimary);
                }
            }
            catch
            {
                // Let MacScreen.AllScreens supply its headless default.
            }
        }

        return screens;
    }

    /// <inheritdoc />
    public MacScreenInfo? GetScreenFromWindow(IntPtr nativeHandle)
    {
        if (!PlatformInfo.IsWindows || nativeHandle == IntPtr.Zero)
            return null;

        try
        {
            IntPtr hMonitor = Win32Native.MonitorFromWindow(nativeHandle, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (hMonitor != IntPtr.Zero &&
                TryBuildScreenInfo(hMonitor, out MacScreenInfo? info) &&
                info != null)
            {
                return info;
            }
        }
        catch
        {
            // Fall through to null so MacScreen can apply its safe primary fallback.
        }

        return null;
    }

    /// <inheritdoc />
    public MacScreenInfo? GetScreenFromPoint(MacPoint screenPoint)
    {
        if (!PlatformInfo.IsWindows ||
            float.IsNaN(screenPoint.X) || float.IsInfinity(screenPoint.X) ||
            float.IsNaN(screenPoint.Y) || float.IsInfinity(screenPoint.Y))
        {
            return null;
        }

        try
        {
            var pt = new Win32Native.POINT
            {
                X = ClampToInt32(screenPoint.X),
                Y = ClampToInt32(screenPoint.Y)
            };
            IntPtr hMonitor = Win32Native.MonitorFromPoint(pt, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (hMonitor != IntPtr.Zero &&
                TryBuildScreenInfo(hMonitor, out MacScreenInfo? info) &&
                info != null)
            {
                return info;
            }
        }
        catch
        {
            // Fall through to nearest-distance lookup over enumerated screens.
        }

        IReadOnlyList<MacScreenInfo> screens = GetAllScreens();
        return FindNearestScreenForPoint(screens, screenPoint);
    }

#if NET8_0_OR_GREATER
    private static unsafe void EnumerateMonitors(List<MacScreenInfo> screens)
    {
        GCHandle handle = GCHandle.Alloc(screens, GCHandleType.Normal);
        try
        {
            delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, int> callback =
                &EnumDisplayMonitorsCallbackNative;
            EnumDisplayMonitorsNative(
                IntPtr.Zero,
                IntPtr.Zero,
                (IntPtr)callback,
                GCHandle.ToIntPtr(handle));
        }
        finally
        {
            if (handle.IsAllocated)
                handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int EnumDisplayMonitorsCallbackNative(
        IntPtr hMonitor,
        IntPtr hdcMonitor,
        IntPtr lprcMonitor,
        IntPtr dwData)
    {
        try
        {
            if (dwData != IntPtr.Zero)
            {
                GCHandle handle = GCHandle.FromIntPtr(dwData);
                if (handle.IsAllocated &&
                    handle.Target is List<MacScreenInfo> screens &&
                    TryBuildScreenInfo(hMonitor, out MacScreenInfo? screen) &&
                    screen != null)
                {
                    screens.Add(screen);
                }
            }
        }
        catch
        {
            // Never let managed exceptions cross an [UnmanagedCallersOnly] boundary.
        }

        return 1;
    }
#else
    private static void EnumerateMonitors(List<MacScreenInfo> screens)
    {
        Win32Native.MonitorEnumProc callback = (IntPtr hMonitor, IntPtr _, ref Win32Native.RECT _, IntPtr _) =>
        {
            if (TryBuildScreenInfo(hMonitor, out MacScreenInfo? screen) && screen != null)
                screens.Add(screen);
            return true;
        };

        Win32Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
    }
#endif

    private static bool TryBuildScreenInfo(IntPtr hMonitor, out MacScreenInfo? screen)
    {
        screen = null;
        if (hMonitor == IntPtr.Zero)
            return false;

        try
        {
            var info = new Win32Native.MONITORINFOEXW
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFOEXW>()
            };

            if (!Win32Native.GetMonitorInfoW(hMonitor, ref info) ||
                info.rcMonitor.Width <= 0 ||
                info.rcMonitor.Height <= 0)
            {
                return false;
            }

            string deviceName = string.IsNullOrWhiteSpace(info.szDevice)
                ? "Display"
                : info.szDevice!.Trim();
            bool isPrimary = (info.dwFlags & Win32Native.MONITORINFOF_PRIMARY) != 0;

            var bounds = new MacRect(
                info.rcMonitor.Left,
                info.rcMonitor.Top,
                Math.Max(0, info.rcMonitor.Width),
                Math.Max(0, info.rcMonitor.Height));
            var workingArea = info.rcWork.Width > 0 && info.rcWork.Height > 0
                ? new MacRect(
                    info.rcWork.Left,
                    info.rcWork.Top,
                    info.rcWork.Width,
                    info.rcWork.Height)
                : bounds;

            float dpiScale = QueryMonitorDpiScale(hMonitor);
            int refreshHz = QueryMonitorRefreshRateHz(info.szDevice);

            screen = new MacScreenInfo(deviceName, bounds, workingArea, dpiScale, refreshHz, isPrimary);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static float QueryMonitorDpiScale(IntPtr hMonitor)
    {
        if (hMonitor != IntPtr.Zero)
        {
            uint monitorDpi = Win32Native.TryGetDpiForMonitor(hMonitor);
            if (monitorDpi >= MinValidDpi && monitorDpi <= MaxValidDpi)
                return NormalizeMonitorDpiScale(monitorDpi);
        }

        try
        {
            uint systemDpi = GetDpiForSystem();
            if (systemDpi >= MinValidDpi && systemDpi <= MaxValidDpi)
                return NormalizeMonitorDpiScale(systemDpi);
        }
        catch
        {
            // Pre-Windows 10 1607 build without user32!GetDpiForSystem.
        }

        try
        {
            IntPtr hdc = Win32Native.GetDC(IntPtr.Zero);
            if (hdc != IntPtr.Zero)
            {
                try
                {
                    int gdiDpi = Win32Native.GetDeviceCaps(hdc, Win32Native.LOGPIXELSX);
                    if (gdiDpi >= (int)MinValidDpi && gdiDpi <= (int)MaxValidDpi)
                        return NormalizeMonitorDpiScale((uint)gdiDpi);
                }
                finally
                {
                    Win32Native.ReleaseDC(IntPtr.Zero, hdc);
                }
            }
        }
        catch
        {
            // Headless or restricted environment without desktop DC.
        }

        return 1f;
    }

    private static int QueryMonitorRefreshRateHz(string? deviceName)
    {
        string? queryDevice = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName!.Trim();

        try
        {
            var devMode = new Win32Native.DEVMODEW
            {
                dmSize = (ushort)Marshal.SizeOf<Win32Native.DEVMODEW>()
            };

            if (EnumDisplaySettingsExW(queryDevice, Win32Native.ENUM_CURRENT_SETTINGS, ref devMode, 0u))
                return NormalizeRefreshRateHz(devMode.dmDisplayFrequency);
        }
        catch
        {
            // Fall through to EnumDisplaySettingsW / default 60 Hz on unsupported drivers.
        }

        try
        {
            var devMode = new Win32Native.DEVMODEW
            {
                dmSize = (ushort)Marshal.SizeOf<Win32Native.DEVMODEW>()
            };

            if (Win32Native.EnumDisplaySettingsW(queryDevice, Win32Native.ENUM_CURRENT_SETTINGS, ref devMode))
                return NormalizeRefreshRateHz(devMode.dmDisplayFrequency);
        }
        catch
        {
            // Fall back to safe 60 Hz default on headless or unsupported display drivers.
        }

        return DefaultRefreshRateHz;
    }

    private static int NormalizeRefreshRateHz(uint rawFrequency) =>
        rawFrequency > 1u
            ? MathHelper.Clamp((int)Math.Min(rawFrequency, 1000u), 24, 1000)
            : DefaultRefreshRateHz;

    private static int ClampToInt32(float value)
    {
        double rounded = Math.Round(value);
        if (rounded <= int.MinValue)
            return int.MinValue;
        if (rounded >= int.MaxValue)
            return int.MaxValue;
        return (int)rounded;
    }

    private static MacScreenInfo? FindNearestScreenForPoint(IReadOnlyList<MacScreenInfo> screens, MacPoint point)
    {
        if (screens == null || screens.Count == 0)
            return null;

        int primaryIndex = 0;
        for (int i = 0; i < screens.Count; i++)
        {
            MacScreenInfo candidate = screens[i];
            if (candidate.IsPrimary)
                primaryIndex = i;

            MacRect b = candidate.Bounds;
            if (point.X >= b.Left && point.X < b.Right && point.Y >= b.Top && point.Y < b.Bottom)
                return candidate;
        }

        int closestIndex = primaryIndex;
        double closestEdgeDistSq = double.MaxValue;
        double closestCenterDistSq = double.MaxValue;

        for (int i = 0; i < screens.Count; i++)
        {
            MacRect b = screens[i].Bounds;
            double clampedX = Math.Max(b.Left, Math.Min(point.X, b.Right));
            double clampedY = Math.Max(b.Top, Math.Min(point.Y, b.Bottom));
            double edgeDx = point.X - clampedX;
            double edgeDy = point.Y - clampedY;
            double edgeDistSq = (edgeDx * edgeDx) + (edgeDy * edgeDy);

            double centerDx = point.X - b.CenterX;
            double centerDy = point.Y - b.CenterY;
            double centerDistSq = (centerDx * centerDx) + (centerDy * centerDy);

            if (edgeDistSq < closestEdgeDistSq ||
                (Math.Abs(edgeDistSq - closestEdgeDistSq) <= 1e-6 && centerDistSq < closestCenterDistSq))
            {
                closestEdgeDistSq = edgeDistSq;
                closestCenterDistSq = centerDistSq;
                closestIndex = i;
            }
        }

        return screens[closestIndex];
    }
}

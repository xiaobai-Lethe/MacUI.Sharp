using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows multi-monitor discovery provider implementing <see cref="IMacScreenProvider"/>
/// via <c>EnumDisplayMonitors</c>, <c>GetMonitorInfoW(MONITORINFOEXW)</c>, <c>shcore!GetDpiForMonitor</c>,
/// and <c>EnumDisplaySettingsW</c>.
/// </summary>
internal sealed class Win32ScreenProvider : IMacScreenProvider
{
    public Win32ScreenProvider()
    {
    }

    public IReadOnlyList<MacScreenInfo> GetAllScreens()
    {
        if (!PlatformInfo.IsWindows)
            return Array.Empty<MacScreenInfo>();

        var screens = new List<MacScreenInfo>();
        try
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

    public MacScreenInfo? GetScreenFromWindow(IntPtr nativeHandle)
    {
        if (!PlatformInfo.IsWindows || nativeHandle == IntPtr.Zero)
            return null;

        try
        {
            IntPtr hMonitor = Win32Native.MonitorFromWindow(nativeHandle, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero)
                return null;

            return TryBuildScreenInfo(hMonitor, out MacScreenInfo? info) ? info : null;
        }
        catch
        {
            return null;
        }
    }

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
                X = (int)Math.Round(screenPoint.X),
                Y = (int)Math.Round(screenPoint.Y)
            };
            IntPtr hMonitor = Win32Native.MonitorFromPoint(pt, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero)
                return null;

            return TryBuildScreenInfo(hMonitor, out MacScreenInfo? info) ? info : null;
        }
        catch
        {
            return null;
        }
    }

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
            var workingArea = new MacRect(
                info.rcWork.Left,
                info.rcWork.Top,
                Math.Max(0, info.rcWork.Width),
                Math.Max(0, info.rcWork.Height));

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
        try
        {
            if (Win32Native.GetDpiForMonitor(hMonitor, Win32Native.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 &&
                dpiX >= 72 &&
                dpiX <= 960)
            {
                return dpiX / 96f;
            }
        }
        catch
        {
            // Older Windows build without shcore!GetDpiForMonitor.
        }

        return Win32Native.QueryDpiScaleForWindow(IntPtr.Zero);
    }

    private static int QueryMonitorRefreshRateHz(string? deviceName)
    {
        try
        {
            var devMode = new Win32Native.DEVMODEW
            {
                dmSize = (ushort)Marshal.SizeOf<Win32Native.DEVMODEW>()
            };

            string? queryDevice = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName!.Trim();
            if (Win32Native.EnumDisplaySettingsW(queryDevice, Win32Native.ENUM_CURRENT_SETTINGS, ref devMode) &&
                devMode.dmDisplayFrequency > 1)
            {
                return MathHelper.Clamp((int)devMode.dmDisplayFrequency, 30, 1000);
            }
        }
        catch
        {
            // Fall back to primary monitor refresh rate on unsupported display drivers.
        }

        return Win32Native.QueryPrimaryMonitorRefreshRate();
    }
}

using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows system appearance provider that reads
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme</c>
/// via <c>advapi32.dll!RegGetValueW</c>, monitors live updates via <c>RegNotifyChangeKeyValue</c>,
/// and probes Windows High Contrast (<c>SPI_GETHIGHCONTRAST</c>) and DWM accent colorization
/// (<c>DwmGetColorizationColor</c>).
/// </summary>
public sealed class Win32SystemThemeProvider : IMacSystemThemeProvider
{
    public const string PersonalizeRegistrySubKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public const string AppsUseLightThemeValueName = "AppsUseLightTheme";

    private readonly object _sync = new();
    private WatchSession? _activeSession;
    private volatile bool _disposed;

    /// <summary>
    /// Interprets the Windows <c>AppsUseLightTheme</c> registry DWORD value (<c>0</c> = Dark, non-zero = Light).
    /// </summary>
    public static MacThemeMode InterpretAppsUseLightThemeValue(int registryValue) =>
        registryValue == 0 ? MacThemeMode.Dark : MacThemeMode.Light;

    /// <summary>
    /// Queries the current Windows user application appearance mode without allocating registry handles
    /// or requiring external NuGet packages. Falls back to <see cref="MacThemeMode.Light"/> on non-Windows
    /// or minimal/headless environments.
    /// </summary>
    public static MacThemeMode DetectCurrentSystemThemeMode()
    {
        if (!PlatformInfo.IsWindows)
            return MacThemeMode.Light;

        try
        {
            uint dataSize = sizeof(int);
            int status = Win32Native.RegGetValueW(
                Win32Native.HKEY_CURRENT_USER,
                PersonalizeRegistrySubKey,
                AppsUseLightThemeValueName,
                Win32Native.RRF_RT_REG_DWORD,
                out _,
                out int value,
                ref dataSize);

            if (status == Win32Native.ERROR_SUCCESS)
                return InterpretAppsUseLightThemeValue(value);
        }
        catch
        {
            // Registry unavailable or restricted environment; fall back to Light.
        }

        return MacThemeMode.Light;
    }

    /// <inheritdoc />
    public MacThemeMode DetectSystemThemeMode() => DetectCurrentSystemThemeMode();

    /// <summary>
    /// Queries whether Windows High Contrast mode is currently enabled via
    /// <c>user32.dll!SystemParametersInfoW(SPI_GETHIGHCONTRAST, ...)</c>.
    /// Safely returns <see langword="false"/> on non-Windows platforms or when the query fails.
    /// </summary>
    public bool IsHighContrastEnabled() => DetectHighContrastEnabled();

    /// <summary>
    /// Queries whether Windows High Contrast mode is currently enabled via
    /// <c>user32.dll!SystemParametersInfoW(SPI_GETHIGHCONTRAST, ...)</c>.
    /// Safely returns <see langword="false"/> on non-Windows platforms or when the query fails.
    /// </summary>
    public static bool DetectHighContrastEnabled()
    {
        if (!PlatformInfo.IsWindows)
            return false;

        try
        {
            uint structSize = (uint)Marshal.SizeOf<Win32Native.HIGHCONTRASTW>();
            var highContrast = new Win32Native.HIGHCONTRASTW
            {
                cbSize = structSize,
                dwFlags = 0u,
                lpszDefaultScheme = IntPtr.Zero
            };

            if (Win32Native.SystemParametersInfoW(
                    Win32Native.SPI_GETHIGHCONTRAST,
                    structSize,
                    ref highContrast,
                    0u))
            {
                return (highContrast.dwFlags & Win32Native.HCF_HIGHCONTRASTON) != 0u;
            }
        }
        catch
        {
            // Headless session, restricted environment, or unsupported platform; fall back cleanly.
        }

        return false;
    }

    /// <summary>
    /// Queries the current Windows DWM accent color via <c>dwmapi.dll!DwmGetColorizationColor</c>,
    /// converting the returned <c>0xAARRGGBB</c> colorization value into an opaque
    /// <see cref="MacColor"/> (<c>A = 255</c>). Returns <see langword="null"/> on non-Windows
    /// platforms or when DWM colorization cannot be queried.
    /// </summary>
    public MacColor? QuerySystemAccentColor() => DetectCurrentSystemAccentColor();

    /// <summary>
    /// Queries the current Windows DWM accent color via <c>dwmapi.dll!DwmGetColorizationColor</c>,
    /// converting the returned <c>0xAARRGGBB</c> colorization value into an opaque
    /// <see cref="MacColor"/> (<c>A = 255</c>). Returns <see langword="null"/> on non-Windows
    /// platforms or when DWM colorization cannot be queried.
    /// </summary>
    public static MacColor? DetectCurrentSystemAccentColor()
    {
        if (!PlatformInfo.IsWindows)
            return null;

        try
        {
            int hr = Win32Native.DwmGetColorizationColor(out uint colorization, out _);
            if (hr == Win32Native.S_OK)
            {
                byte r = (byte)((colorization >> 16) & 0xFFu);
                byte g = (byte)((colorization >> 8) & 0xFFu);
                byte b = (byte)(colorization & 0xFFu);
                return MacColor.FromArgb(255, r, g, b);
            }
        }
        catch
        {
            // DWM unavailable, headless session, or restricted environment.
        }

        return null;
    }

    /// <summary>
    /// Maps a Windows DWM RGB accent color to the nearest Apple <see cref="MacAccentColor"/>
    /// (<see cref="MacAccentColor.Blue"/>, <see cref="MacAccentColor.Purple"/>,
    /// <see cref="MacAccentColor.Pink"/>, <see cref="MacAccentColor.Red"/>,
    /// <see cref="MacAccentColor.Orange"/>, <see cref="MacAccentColor.Yellow"/>,
    /// <see cref="MacAccentColor.Green"/>, or <see cref="MacAccentColor.Graphite"/>)
    /// using perceptual HSL saturation, chroma, and hue classification.
    /// </summary>
    public static MacAccentColor MapWindowsAccentToMacAccent(MacColor rgb)
    {
        double r = rgb.R / 255.0;
        double g = rgb.G / 255.0;
        double b = rgb.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        double lightness = (max + min) * 0.5;

        // Achromatic / near-neutral grays, near-black, and near-white map cleanly to Graphite.
        if (delta < 0.08 || lightness < 0.08 || lightness > 0.94)
            return MacAccentColor.Graphite;

        double denom = 1.0 - Math.Abs(2.0 * lightness - 1.0);
        double saturation = denom > 1e-6 ? delta / denom : 0.0;
        if (saturation < 0.15)
            return MacAccentColor.Graphite;

        double hue;
        if (max == r)
        {
            hue = 60.0 * ((g - b) / delta);
            if (hue < 0.0)
                hue += 360.0;
        }
        else if (max == g)
        {
            hue = 60.0 * (((b - r) / delta) + 2.0);
        }
        else
        {
            hue = 60.0 * (((r - g) / delta) + 4.0);
        }

        if (hue < 15.0 || hue >= 352.0)
            return MacAccentColor.Red;

        if (hue < 42.0)
            return MacAccentColor.Orange;

        if (hue < 72.0)
            return MacAccentColor.Yellow;

        if (hue < 175.0)
            return MacAccentColor.Green;

        if (hue < 255.0)
            return MacAccentColor.Blue;

        if (hue < 310.0)
            return MacAccentColor.Purple;

        return MacAccentColor.Pink;
    }

    /// <inheritdoc />
    public void StartWatching(Action<MacThemeMode> onThemeChanged)
    {
        if (onThemeChanged == null)
            throw new ArgumentNullException(nameof(onThemeChanged));

        while (true)
        {
            WatchSession? previousSession;
            lock (_sync)
            {
                if (_disposed)
                    return;

                previousSession = DetachActiveSessionLocked();
                if (previousSession == null)
                {
                    if (!PlatformInfo.IsWindows)
                        return;

                    WatchSession? newSession = null;
                    try
                    {
                        IntPtr stopEvent = Win32Native.CreateEventW(
                            IntPtr.Zero,
                            bManualReset: true,
                            bInitialState: false,
                            lpName: null);
                        if (stopEvent == IntPtr.Zero)
                            return;

                        newSession = new WatchSession(stopEvent);
                        var thread = new Thread(() => WatchLoop(onThemeChanged, newSession))
                        {
                            IsBackground = true,
                            Name = "MacUI.Sharp.Win32.SystemThemeWatcher"
                        };

                        newSession.Thread = thread;
                        _activeSession = newSession;
                        thread.Start();
                        return;
                    }
                    catch
                    {
                        if (newSession != null)
                        {
                            if (ReferenceEquals(_activeSession, newSession))
                                _activeSession = null;

                            // Thread never started, so this caller still owns stopEvent.
                            newSession.CloseStopEventFromOwner();
                        }

                        return;
                    }
                }
            }

            // Release _sync BEFORE signaling and joining the previous watcher thread
            // so callbacks re-entering StopWatching/StartWatching/Dispose can never deadlock.
            SignalAndJoinSession(previousSession);
        }
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        WatchSession? session;
        lock (_sync)
        {
            session = DetachActiveSessionLocked();
        }

        SignalAndJoinSession(session);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        WatchSession? session;
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            session = DetachActiveSessionLocked();
        }

        SignalAndJoinSession(session);
    }

    private WatchSession? DetachActiveSessionLocked()
    {
        WatchSession? session = _activeSession;
        _activeSession = null;
        if (session != null)
            session.StopRequested = true;
        return session;
    }

    private static void SignalAndJoinSession(WatchSession? session)
    {
        if (session == null)
            return;

        // Signal stopEvent WITHOUT closing it — WatchLoop exclusively owns stopEvent and closes it
        // in its finally block after WaitForMultipleObjects exits, preventing invalid-handle races.
        session.SignalStop();

        Thread? thread = session.Thread;
        if (thread != null && thread.IsAlive && Thread.CurrentThread != thread)
        {
            try
            {
                thread.Join(500);
            }
            catch
            {
                // Best-effort join on background watcher thread.
            }
        }
    }

    private void WatchLoop(Action<MacThemeMode> onThemeChanged, WatchSession session)
    {
        IntPtr hKey = IntPtr.Zero;
        IntPtr regEvent = IntPtr.Zero;

        try
        {
            int openStatus = Win32Native.RegOpenKeyExW(
                Win32Native.HKEY_CURRENT_USER,
                PersonalizeRegistrySubKey,
                0,
                Win32Native.KEY_READ | Win32Native.KEY_NOTIFY,
                out hKey);

            if (openStatus != Win32Native.ERROR_SUCCESS || hKey == IntPtr.Zero)
                return;

            regEvent = Win32Native.CreateEventW(IntPtr.Zero, bManualReset: false, bInitialState: false, lpName: null);
            if (regEvent == IntPtr.Zero)
                return;

            MacThemeMode lastMode = DetectCurrentSystemThemeMode();
            var handles = new[] { session.StopEvent, regEvent };

            while (!session.StopRequested && !_disposed)
            {
                int notifyStatus = Win32Native.RegNotifyChangeKeyValue(
                    hKey,
                    bWatchSubtree: false,
                    dwNotifyFilter: Win32Native.REG_NOTIFY_CHANGE_LAST_SET,
                    hEvent: regEvent,
                    fAsynchronous: true);

                if (notifyStatus != Win32Native.ERROR_SUCCESS)
                    break;

                uint waitResult = Win32Native.WaitForMultipleObjects(
                    (uint)handles.Length,
                    handles,
                    bWaitAll: false,
                    dwMilliseconds: Win32Native.INFINITE);

                // Handle index 0 is stopEvent -> exit promptly.
                if (waitResult == Win32Native.WAIT_OBJECT_0 || session.StopRequested || _disposed)
                    break;

                // Handle index 1 is regEvent -> inspect updated theme value.
                if (waitResult == Win32Native.WAIT_OBJECT_0 + 1)
                {
                    MacThemeMode currentMode = DetectCurrentSystemThemeMode();
                    if (currentMode != lastMode)
                    {
                        lastMode = currentMode;
                        try
                        {
                            onThemeChanged(currentMode);
                        }
                        catch
                        {
                            // Keep watcher resilient against subscriber exceptions.
                        }
                    }
                }
                else
                {
                    break;
                }
            }
        }
        catch
        {
            // Ignore registry notification errors on restricted/headless Windows sessions.
        }
        finally
        {
            // All native handles are strictly owned and closed by the watcher thread after exiting the wait loop.
            if (regEvent != IntPtr.Zero)
            {
                try
                {
                    Win32Native.CloseHandle(regEvent);
                }
                catch
                {
                    // Ignore handle teardown errors.
                }
            }

            if (hKey != IntPtr.Zero)
            {
                try
                {
                    Win32Native.RegCloseKey(hKey);
                }
                catch
                {
                    // Ignore registry key teardown errors.
                }
            }

            session.CloseStopEventFromOwner();
        }
    }

    private sealed class WatchSession
    {
        private readonly object _handleLock = new();
        private IntPtr _stopEvent;
        private bool _closed;

        public WatchSession(IntPtr stopEvent)
        {
            _stopEvent = stopEvent;
        }

        public IntPtr StopEvent => _stopEvent;
        public volatile bool StopRequested;
        public Thread? Thread;

        public void SignalStop()
        {
            StopRequested = true;
            lock (_handleLock)
            {
                if (_closed || _stopEvent == IntPtr.Zero)
                    return;

                try
                {
                    Win32Native.SetEvent(_stopEvent);
                }
                catch
                {
                    // Ignore handle signaling errors during teardown.
                }
            }
        }

        public void CloseStopEventFromOwner()
        {
            IntPtr handleToClose;
            lock (_handleLock)
            {
                if (_closed)
                    return;

                _closed = true;
                handleToClose = _stopEvent;
                _stopEvent = IntPtr.Zero;
            }

            if (handleToClose != IntPtr.Zero)
            {
                try
                {
                    Win32Native.CloseHandle(handleToClose);
                }
                catch
                {
                    // Ignore handle cleanup failures.
                }
            }
        }
    }
}

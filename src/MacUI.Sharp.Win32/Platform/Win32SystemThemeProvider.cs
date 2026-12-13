using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows system appearance (Light / Dark mode) provider that reads
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme</c>
/// via <c>advapi32.dll!RegGetValueW</c> and monitors live updates via <c>RegNotifyChangeKeyValue</c>.
/// </summary>
public sealed class Win32SystemThemeProvider : IMacSystemThemeProvider
{
    public const string PersonalizeRegistrySubKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public const string AppsUseLightThemeValueName = "AppsUseLightTheme";

    private readonly object _sync = new();
    private Thread? _watchThread;
    private IntPtr _stopEvent;
    private volatile bool _watching;
    private bool _disposed;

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

    /// <inheritdoc />
    public void StartWatching(Action<MacThemeMode> onThemeChanged)
    {
        if (onThemeChanged == null)
            throw new ArgumentNullException(nameof(onThemeChanged));

        lock (_sync)
        {
            if (_disposed)
                return;

            StopWatchingLocked();

            if (!PlatformInfo.IsWindows)
                return;

            IntPtr stopEvent = IntPtr.Zero;
            try
            {
                stopEvent = Win32Native.CreateEventW(IntPtr.Zero, bManualReset: true, bInitialState: false, lpName: null);
                if (stopEvent == IntPtr.Zero)
                    return;

                _stopEvent = stopEvent;
                _watching = true;

                var thread = new Thread(() => WatchLoop(onThemeChanged, stopEvent))
                {
                    IsBackground = true,
                    Name = "MacUI.Sharp.Win32.SystemThemeWatcher"
                };

                _watchThread = thread;
                thread.Start();
            }
            catch
            {
                _watching = false;
                if (stopEvent != IntPtr.Zero)
                {
                    Win32Native.CloseHandle(stopEvent);
                    if (_stopEvent == stopEvent)
                        _stopEvent = IntPtr.Zero;
                }
            }
        }
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        lock (_sync)
        {
            StopWatchingLocked();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            StopWatchingLocked();
        }
    }

    private void StopWatchingLocked()
    {
        _watching = false;

        IntPtr stopEvent = _stopEvent;
        Thread? thread = _watchThread;
        _watchThread = null;

        if (stopEvent != IntPtr.Zero)
        {
            try
            {
                Win32Native.SetEvent(stopEvent);
            }
            catch
            {
                // Ignore handle signaling errors during teardown.
            }
        }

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

        if (stopEvent != IntPtr.Zero)
        {
            _stopEvent = IntPtr.Zero;
            try
            {
                Win32Native.CloseHandle(stopEvent);
            }
            catch
            {
                // Ignore handle cleanup failures.
            }
        }
    }

    private void WatchLoop(Action<MacThemeMode> onThemeChanged, IntPtr stopEvent)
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
            var handles = new[] { stopEvent, regEvent };

            while (_watching && !_disposed)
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
                if (waitResult == Win32Native.WAIT_OBJECT_0 || !_watching || _disposed)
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
            if (regEvent != IntPtr.Zero)
                Win32Native.CloseHandle(regEvent);
            if (hKey != IntPtr.Zero)
                Win32Native.RegCloseKey(hKey);
        }
    }
}

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux system appearance provider implementing <see cref="IMacSystemThemeProvider"/>.
/// Detects dark mode via <c>GTK_THEME</c>, XDG Desktop Portal (<c>dbus-send</c>
/// <c>org.freedesktop.portal.Settings</c> <c>color-scheme</c>), and <c>gsettings</c>
/// (<c>org.gnome.desktop.interface</c>), using a single process-wide ref-counted watcher
/// that marshals <c>SystemThemeChanged</c> notifications onto the UI thread and reads
/// subprocess stdout asynchronously before <see cref="Process.WaitForExit(int)"/>.
/// </summary>
public sealed class LinuxSystemThemeProvider : IMacSystemThemeProvider
{
    private const int DefaultCommandTimeoutMs = 500;
    private const int DefaultPollIntervalMs = 5000;
    private const int StdoutDrainGraceMs = 250;

    private static readonly object s_toolProbeSync = new();
    private static bool s_toolsProbed;
    private static string? s_dbusSendPath;
    private static string? s_gsettingsPath;

    private readonly object _sync = new();
    private readonly int _pollIntervalMs;
    private readonly int _commandTimeoutMs;

    private WatchSubscription? _subscription;
    private bool _disposed;

    public LinuxSystemThemeProvider(int pollIntervalMs = DefaultPollIntervalMs, int commandTimeoutMs = DefaultCommandTimeoutMs)
    {
        _pollIntervalMs = pollIntervalMs < 250 ? 250 : pollIntervalMs;
        _commandTimeoutMs = commandTimeoutMs < 100 ? 100 : commandTimeoutMs;
    }

    /// <summary>
    /// Gets the number of active subscribers attached to the process-wide shared theme watcher.
    /// </summary>
    public static int ActiveSubscriberCount => SharedThemeWatcher.ActiveCount;

    /// <summary>
    /// Gets a value indicating whether this provider is currently watching for system theme changes.
    /// </summary>
    public bool IsWatching
    {
        get
        {
            lock (_sync)
                return _subscription != null && _subscription.IsActive && !_disposed;
        }
    }

    /// <inheritdoc />
    public MacThemeMode DetectSystemThemeMode()
    {
        return DetectSystemThemeModeCore(_commandTimeoutMs);
    }

    /// <inheritdoc />
    public void StartWatching(Action<MacThemeMode> onThemeChanged)
    {
        if (onThemeChanged == null)
            throw new ArgumentNullException(nameof(onThemeChanged));

        WatchSubscription? previous;
        WatchSubscription next;

        lock (_sync)
        {
            if (_disposed)
                return;

            previous = _subscription;
            if (previous != null)
                previous.IsActive = false;

            next = new WatchSubscription(onThemeChanged, _pollIntervalMs, _commandTimeoutMs);
            _subscription = next;
        }

        if (previous != null)
            SharedThemeWatcher.Unregister(previous);

        SharedThemeWatcher.Register(next);
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        WatchSubscription? previous;
        lock (_sync)
        {
            previous = _subscription;
            _subscription = null;
            if (previous != null)
                previous.IsActive = false;
        }

        if (previous != null)
            SharedThemeWatcher.Unregister(previous);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        WatchSubscription? previous;
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            previous = _subscription;
            _subscription = null;
            if (previous != null)
                previous.IsActive = false;
        }

        if (previous != null)
            SharedThemeWatcher.Unregister(previous);
    }

    /// <summary>
    /// Parses a <c>GTK_THEME</c> environment variable or <c>gtk-theme</c> string (such as <c>Adwaita:dark</c>
    /// or <c>Breeze-Dark</c>) into a <see cref="MacThemeMode"/>, returning <see langword="null"/> if indeterminate.
    /// </summary>
    public static MacThemeMode? ParseGtkThemeMode(string? gtkTheme)
    {
        if (string.IsNullOrWhiteSpace(gtkTheme))
            return null;

        string normalized = gtkTheme!.Trim().Trim('\'', '"');
        if (normalized.Length == 0)
            return null;

        if (normalized.EndsWith(":dark", StringComparison.OrdinalIgnoreCase) ||
            normalized.EndsWith("-dark", StringComparison.OrdinalIgnoreCase) ||
            normalized.EndsWith("_dark", StringComparison.OrdinalIgnoreCase) ||
            normalized.IndexOf("-dark-", StringComparison.OrdinalIgnoreCase) >= 0 ||
            normalized.IndexOf(":dark:", StringComparison.OrdinalIgnoreCase) >= 0 ||
            string.Equals(normalized, "dark", StringComparison.OrdinalIgnoreCase))
        {
            return MacThemeMode.Dark;
        }

        if (normalized.EndsWith(":light", StringComparison.OrdinalIgnoreCase) ||
            normalized.EndsWith("-light", StringComparison.OrdinalIgnoreCase) ||
            normalized.EndsWith("_light", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "light", StringComparison.OrdinalIgnoreCase))
        {
            return MacThemeMode.Light;
        }

        return null;
    }

    /// <summary>
    /// Parses output from <c>gsettings get org.gnome.desktop.interface color-scheme</c>.
    /// </summary>
    public static MacThemeMode? ParseGSettingsColorScheme(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;

        string normalized = output!.Trim().Trim('\'', '"');
        if (normalized.IndexOf("prefer-dark", StringComparison.OrdinalIgnoreCase) >= 0)
            return MacThemeMode.Dark;

        if (normalized.IndexOf("prefer-light", StringComparison.OrdinalIgnoreCase) >= 0)
            return MacThemeMode.Light;

        return null;
    }

    /// <summary>
    /// Parses <c>dbus-send</c> reply output from <c>org.freedesktop.portal.Settings.Read</c>
    /// for <c>org.freedesktop.appearance</c> / <c>color-scheme</c> (<c>uint32 1</c> = Dark, <c>uint32 2</c> = Light).
    /// </summary>
    public static MacThemeMode? ParseDbusPortalColorScheme(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;

        int idx = output!.IndexOf("uint32", StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
            return null;

        string after = output.Substring(idx + "uint32".Length).Trim();
        int end = 0;
        while (end < after.Length && char.IsDigit(after[end]))
            end++;

        if (end == 0)
            return null;

        string token = after.Substring(0, end);
        if (!uint.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint code))
            return null;

        return code switch
        {
            1u => MacThemeMode.Dark,
            2u => MacThemeMode.Light,
            _ => null
        };
    }

    private static MacThemeMode DetectSystemThemeModeCore(int commandTimeoutMs)
    {
        // 1. Fast path: explicit GTK_THEME environment variable (works across GTK / GNOME / XFCE / Sway / Hyprland).
        string? gtkThemeEnv = Environment.GetEnvironmentVariable("GTK_THEME");
        MacThemeMode? envMode = ParseGtkThemeMode(gtkThemeEnv);
        if (envMode.HasValue)
            return envMode.Value;

        if (!PlatformInfo.IsLinux)
            return MacThemeMode.Light;

        EnsureToolsProbed();

        // 2. XDG Desktop Portal via dbus-send (modern desktop-agnostic standard on GNOME, KDE, wlroots).
        string? dbusPath = s_dbusSendPath;
        if (!string.IsNullOrEmpty(dbusPath))
        {
            string? portalOut = TryRunCommand(
                dbusPath!,
                new[]
                {
                    "--session",
                    "--print-reply",
                    "--dest=org.freedesktop.portal.Desktop",
                    "/org/freedesktop/portal/desktop",
                    "org.freedesktop.portal.Settings.Read",
                    "string:org.freedesktop.appearance",
                    "string:color-scheme"
                },
                commandTimeoutMs);

            MacThemeMode? portalMode = ParseDbusPortalColorScheme(portalOut);
            if (portalMode.HasValue)
                return portalMode.Value;
        }

        // 3. GNOME / GTK gsettings color-scheme & gtk-theme fallback.
        string? gsettingsPath = s_gsettingsPath;
        if (!string.IsNullOrEmpty(gsettingsPath))
        {
            string? schemeOut = TryRunCommand(
                gsettingsPath!,
                new[] { "get", "org.gnome.desktop.interface", "color-scheme" },
                commandTimeoutMs);

            MacThemeMode? gsettingsMode = ParseGSettingsColorScheme(schemeOut);
            if (gsettingsMode.HasValue)
                return gsettingsMode.Value;

            string? themeOut = TryRunCommand(
                gsettingsPath!,
                new[] { "get", "org.gnome.desktop.interface", "gtk-theme" },
                commandTimeoutMs);

            MacThemeMode? gtkThemeMode = ParseGtkThemeMode(themeOut);
            if (gtkThemeMode.HasValue)
                return gtkThemeMode.Value;
        }

        return MacThemeMode.Light;
    }

    private static void EnsureToolsProbed()
    {
        if (s_toolsProbed || !PlatformInfo.IsLinux)
            return;

        lock (s_toolProbeSync)
        {
            if (s_toolsProbed)
                return;

            s_dbusSendPath = LinuxFileDialogProvider.FindExecutableInPath("dbus-send");
            s_gsettingsPath = LinuxFileDialogProvider.FindExecutableInPath("gsettings");
            s_toolsProbed = true;
        }
    }

    private static string? TryRunCommand(string fileName, IReadOnlyList<string> args, int timeoutMs)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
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
            var sb = new StringBuilder();
            for (int i = 0; i < args.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(LinuxFileDialogProvider.EscapeProcessArgument(args[i]));
            }
            startInfo.Arguments = sb.ToString();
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
                // Read BOTH stdout and stderr asynchronously BEFORE WaitForExit(timeoutMs) so a hung
                // dbus-send / gsettings child can never deadlock ReadToEnd() past timeoutMs.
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

    private sealed class WatchSubscription
    {
        public WatchSubscription(Action<MacThemeMode> callback, int pollIntervalMs, int commandTimeoutMs)
        {
            Callback = callback;
            PollIntervalMs = pollIntervalMs;
            CommandTimeoutMs = commandTimeoutMs;
            IsActive = true;
        }

        public Action<MacThemeMode> Callback { get; }
        public int PollIntervalMs { get; }
        public int CommandTimeoutMs { get; }
        public volatile bool IsActive;
    }

    /// <summary>
    /// Process-wide ref-counted theme watcher ensuring multiple open windows share a single
    /// polling timer instead of spawning subprocesses per window, and marshaling notifications
    /// cleanly onto the UI thread.
    /// </summary>
    private static class SharedThemeWatcher
    {
        private static readonly object s_sync = new();
        private static readonly List<WatchSubscription> s_subscriptions = new();

        private static Timer? s_timer;
        private static int s_activeIntervalMs;
        private static bool s_hasBaseline;
        private static MacThemeMode s_lastKnownMode = MacThemeMode.Light;
        private static int s_pollInProgress;

        public static int ActiveCount
        {
            get
            {
                lock (s_sync)
                    return s_subscriptions.Count;
            }
        }

        public static void Register(WatchSubscription subscription)
        {
            bool needsBaseline;
            lock (s_sync)
            {
                if (!subscription.IsActive)
                    return;

                needsBaseline = !s_hasBaseline;
            }

            MacThemeMode initialMode = needsBaseline
                ? DetectSystemThemeModeCore(subscription.CommandTimeoutMs)
                : MacThemeMode.Light;

            lock (s_sync)
            {
                if (!subscription.IsActive)
                    return;

                if (!s_hasBaseline)
                {
                    s_lastKnownMode = initialMode;
                    s_hasBaseline = true;
                }

                if (!s_subscriptions.Contains(subscription))
                    s_subscriptions.Add(subscription);

                UpdateTimerLocked();
            }
        }

        public static void Unregister(WatchSubscription subscription)
        {
            subscription.IsActive = false;
            lock (s_sync)
            {
                s_subscriptions.Remove(subscription);
                UpdateTimerLocked();
            }
        }

        private static void UpdateTimerLocked()
        {
            if (s_subscriptions.Count == 0)
            {
                if (s_timer != null)
                {
                    s_timer.Dispose();
                    s_timer = null;
                }

                s_activeIntervalMs = 0;
                s_hasBaseline = false;
                return;
            }

            int minIntervalMs = int.MaxValue;
            for (int i = 0; i < s_subscriptions.Count; i++)
            {
                int interval = s_subscriptions[i].PollIntervalMs;
                if (interval < minIntervalMs)
                    minIntervalMs = interval;
            }

            if (minIntervalMs < 250)
                minIntervalMs = 250;

            if (s_timer == null)
            {
                s_activeIntervalMs = minIntervalMs;
                s_timer = new Timer(OnSharedPollTimerTick, null, minIntervalMs, minIntervalMs);
            }
            else if (minIntervalMs != s_activeIntervalMs)
            {
                s_activeIntervalMs = minIntervalMs;
                try
                {
                    s_timer.Change(minIntervalMs, minIntervalMs);
                }
                catch (ObjectDisposedException)
                {
                    s_timer = new Timer(OnSharedPollTimerTick, null, minIntervalMs, minIntervalMs);
                }
            }
        }

        private static void OnSharedPollTimerTick(object? state)
        {
            if (Interlocked.Exchange(ref s_pollInProgress, 1) != 0)
                return;

            try
            {
                MacThemeMode previous;
                int commandTimeoutMs = DefaultCommandTimeoutMs;

                lock (s_sync)
                {
                    if (s_subscriptions.Count == 0)
                        return;

                    previous = s_lastKnownMode;
                    for (int i = 0; i < s_subscriptions.Count; i++)
                    {
                        int timeout = s_subscriptions[i].CommandTimeoutMs;
                        if (timeout > commandTimeoutMs)
                            commandTimeoutMs = timeout;
                    }
                }

                MacThemeMode current = DetectSystemThemeModeCore(commandTimeoutMs);
                if (current == previous)
                    return;

                WatchSubscription[] snapshot;
                lock (s_sync)
                {
                    if (s_subscriptions.Count == 0)
                        return;

                    s_lastKnownMode = current;
                    snapshot = s_subscriptions.ToArray();
                }

                for (int i = 0; i < snapshot.Length; i++)
                {
                    WatchSubscription sub = snapshot[i];
                    if (sub.IsActive)
                        DispatchToUiThread(sub, current);
                }
            }
            finally
            {
                Interlocked.Exchange(ref s_pollInProgress, 0);
            }
        }

        private static void DispatchToUiThread(WatchSubscription sub, MacThemeMode mode)
        {
            void InvokeSafe()
            {
                if (!sub.IsActive)
                    return;

                try
                {
                    sub.Callback(mode);
                }
                catch
                {
                    // Never propagate listener exceptions onto UI or ThreadPool threads.
                }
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
                    // Fall through if dispatcher was unbound concurrently.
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
    }
}

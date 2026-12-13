using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux system appearance provider implementing <see cref="IMacSystemThemeProvider"/>.
/// Detects dark mode via <c>GTK_THEME</c>, <c>gsettings get org.gnome.desktop.interface color-scheme</c>,
/// and XDG Desktop Portal (<c>dbus-send</c> <c>org.freedesktop.portal.Settings</c> <c>color-scheme</c>),
/// with bounded timeouts and safe fallback to <see cref="MacThemeMode.Light"/>.
/// </summary>
public sealed class LinuxSystemThemeProvider : IMacSystemThemeProvider
{
    private const int DefaultCommandTimeoutMs = 500;
    private const int DefaultPollIntervalMs = 2000;

    private readonly object _sync = new();
    private readonly int _pollIntervalMs;
    private readonly int _commandTimeoutMs;

    private Timer? _watchTimer;
    private Action<MacThemeMode>? _onThemeChanged;
    private MacThemeMode _lastKnownMode = MacThemeMode.Light;
    private int _pollInProgress;
    private bool _disposed;

    public LinuxSystemThemeProvider(int pollIntervalMs = DefaultPollIntervalMs, int commandTimeoutMs = DefaultCommandTimeoutMs)
    {
        _pollIntervalMs = pollIntervalMs < 250 ? 250 : pollIntervalMs;
        _commandTimeoutMs = commandTimeoutMs < 100 ? 100 : commandTimeoutMs;
    }

    /// <summary>
    /// Gets a value indicating whether this provider is currently watching for system theme changes.
    /// </summary>
    public bool IsWatching
    {
        get
        {
            lock (_sync)
                return _watchTimer != null && !_disposed;
        }
    }

    /// <inheritdoc />
    public MacThemeMode DetectSystemThemeMode()
    {
        // 1. Fast path: explicit GTK_THEME environment variable (works across GTK / GNOME / XFCE / Sway / Hyprland).
        string? gtkThemeEnv = Environment.GetEnvironmentVariable("GTK_THEME");
        MacThemeMode? envMode = ParseGtkThemeMode(gtkThemeEnv);
        if (envMode.HasValue)
            return envMode.Value;

        if (!PlatformInfo.IsLinux)
            return MacThemeMode.Light;

        // 2. XDG Desktop Portal via dbus-send (modern desktop-agnostic standard on GNOME, KDE, wlroots).
        string? dbusPath = LinuxFileDialogProvider.FindExecutableInPath("dbus-send");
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
                _commandTimeoutMs);

            MacThemeMode? portalMode = ParseDbusPortalColorScheme(portalOut);
            if (portalMode.HasValue)
                return portalMode.Value;
        }

        // 3. GNOME / GTK gsettings color-scheme & gtk-theme fallback.
        string? gsettingsPath = LinuxFileDialogProvider.FindExecutableInPath("gsettings");
        if (!string.IsNullOrEmpty(gsettingsPath))
        {
            string? schemeOut = TryRunCommand(
                gsettingsPath!,
                new[] { "get", "org.gnome.desktop.interface", "color-scheme" },
                _commandTimeoutMs);

            MacThemeMode? gsettingsMode = ParseGSettingsColorScheme(schemeOut);
            if (gsettingsMode.HasValue)
                return gsettingsMode.Value;

            string? themeOut = TryRunCommand(
                gsettingsPath!,
                new[] { "get", "org.gnome.desktop.interface", "gtk-theme" },
                _commandTimeoutMs);

            MacThemeMode? gtkThemeMode = ParseGtkThemeMode(themeOut);
            if (gtkThemeMode.HasValue)
                return gtkThemeMode.Value;
        }

        return MacThemeMode.Light;
    }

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
            _onThemeChanged = onThemeChanged;
            _lastKnownMode = DetectSystemThemeMode();
            _watchTimer = new Timer(OnPollTimerTick, null, _pollIntervalMs, _pollIntervalMs);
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

    private void OnPollTimerTick(object? state)
    {
        if (Interlocked.Exchange(ref _pollInProgress, 1) != 0)
            return;

        try
        {
            Action<MacThemeMode>? callback;
            MacThemeMode previous;
            lock (_sync)
            {
                if (_disposed || _watchTimer == null || _onThemeChanged == null)
                    return;

                callback = _onThemeChanged;
                previous = _lastKnownMode;
            }

            MacThemeMode current = DetectSystemThemeMode();
            if (current == previous)
                return;

            lock (_sync)
            {
                if (_disposed || _watchTimer == null)
                    return;

                _lastKnownMode = current;
                callback = _onThemeChanged;
            }

            try
            {
                callback?.Invoke(current);
            }
            catch
            {
                // Never propagate listener exceptions onto ThreadPool timer threads.
            }
        }
        finally
        {
            Interlocked.Exchange(ref _pollInProgress, 0);
        }
    }

    private void StopWatchingLocked()
    {
        if (_watchTimer != null)
        {
            _watchTimer.Dispose();
            _watchTimer = null;
        }

        _onThemeChanged = null;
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

            proc.ErrorDataReceived += (_, _) => { };
            proc.BeginErrorReadLine();

            string output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(timeoutMs))
            {
                try { proc.Kill(); } catch { }
                return null;
            }

            return proc.ExitCode == 0 ? output : null;
        }
        catch
        {
            return null;
        }
    }
}

using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux system appearance provider implementing <see cref="IMacSystemThemeProvider"/>.
/// Detects dark/light mode across XDG Desktop Portal (<c>org.freedesktop.portal.Settings</c>
/// <c>color-scheme</c>), GNOME <c>gsettings</c> (<c>org.gnome.desktop.interface</c>),
/// KDE Plasma <c>kdeglobals</c> (<c>[Colors:Window]</c> Rec.709 luminance and <c>[General]</c>
/// <c>ColorScheme</c>), and <c>GTK_THEME</c>. Uses a single process-wide ref-counted watcher
/// with live D-Bus <c>SettingChanged</c> push notifications via <c>dbus-monitor</c> and seamless
/// 2.5-second fallback polling, marshaling <c>SystemThemeChanged</c> notifications onto the UI
/// thread and reading subprocess stdout asynchronously before <see cref="Process.WaitForExit(int)"/>.
/// </summary>
public sealed class LinuxSystemThemeProvider : IMacSystemThemeProvider
{
    private const int DefaultCommandTimeoutMs = 500;
    private const int DefaultPollIntervalMs = 2500;
    private const int StdoutDrainGraceMs = 250;
    private const int ProcessStopWaitMs = 500;
    private const int WatcherThreadJoinTimeoutMs = 500;
    private const int MaxKdeGlobalsChars = 512 * 1024;

    private const string DbusPortalDestination = "org.freedesktop.portal.Desktop";
    private const string DbusPortalObjectPath = "/org/freedesktop/portal/desktop";
    private const string DbusPortalSettingsInterface = "org.freedesktop.portal.Settings";
    private const string DbusPortalAppearanceNamespace = "org.freedesktop.appearance";
    private const string DbusPortalColorSchemeKey = "color-scheme";
    private const string DbusMonitorMatchRule =
        "type='signal',interface='org.freedesktop.portal.Settings',member='SettingChanged'";

    private static readonly object s_toolProbeSync = new();
    private static bool s_toolsProbed;
    private static string? s_dbusSendPath;
    private static string? s_dbusMonitorPath;
    private static string? s_gdbusPath;
    private static string? s_gsettingsPath;

    private static readonly object s_kdeCacheSync = new();
    private static bool s_kdeCacheInitialized;
    private static string? s_kdeCachedPath;
    private static bool s_kdeCachedExists;
    private static long s_kdeCachedLastWriteUtcTicks;
    private static long s_kdeCachedLength;
    private static MacThemeMode? s_kdeCachedMode;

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
    /// Interprets an XDG Desktop Portal (<c>org.freedesktop.appearance</c> / <c>color-scheme</c>)
    /// <see cref="uint"/> value according to the Freedesktop Appearance specification:
    /// <c>1</c> = <see cref="MacThemeMode.Dark"/> (prefer-dark),
    /// <c>2</c> = <see cref="MacThemeMode.Light"/> (prefer-light),
    /// <c>0</c> or unknown = <see langword="null"/> (no preference; fall through to DE-specific checks).
    /// </summary>
    public static MacThemeMode? InterpretPortalColorScheme(uint portalValue) => portalValue switch
    {
        1u => MacThemeMode.Dark,
        2u => MacThemeMode.Light,
        _ => null
    };

    /// <summary>
    /// Parses KDE Plasma <c>kdeglobals</c> INI content to infer dark or light appearance.
    /// Prioritizes <c>[Colors:Window]</c> <c>BackgroundNormal=R,G,B</c> via Rec.709 luminance
    /// (<c>0.2126*R + 0.7152*G + 0.0722*B</c>; <c>&lt; 128</c> = <see cref="MacThemeMode.Dark"/>,
    /// <c>&gt;= 128</c> = <see cref="MacThemeMode.Light"/>), falling back to <c>[General]</c>
    /// <c>ColorScheme</c> (case-insensitive <c>Dark</c> / <c>Light</c> heuristic) when
    /// <c>BackgroundNormal</c> is absent or malformed.
    /// Safely handles comments (<c>#</c>, <c>;</c>), whitespace, UTF-8 BOM, and malformed lines without throwing.
    /// </summary>
    public static MacThemeMode? ParseKdeGlobalsThemeMode(string? kdeGlobalsContent)
    {
        if (string.IsNullOrWhiteSpace(kdeGlobalsContent))
            return null;

        MacThemeMode? windowBackgroundMode = null;
        MacThemeMode? generalColorSchemeMode = null;
        string currentSection = string.Empty;
        bool isFirstLine = true;

        using var reader = new StringReader(kdeGlobalsContent!);
        string? rawLine;
        while ((rawLine = reader.ReadLine()) != null)
        {
            if (isFirstLine)
            {
                isFirstLine = false;
                rawLine = rawLine.TrimStart('\uFEFF');
            }

            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                continue;

            if (line[0] == '[')
            {
                int closeBracket = line.IndexOf(']');
                if (closeBracket > 1)
                {
                    string trailing = line.Substring(closeBracket + 1).Trim();
                    if (trailing.Length == 0 || trailing[0] == '#' || trailing[0] == ';')
                        currentSection = line.Substring(1, closeBracket - 1).Trim();
                    else
                        currentSection = string.Empty;
                }
                else
                {
                    currentSection = string.Empty;
                }

                continue;
            }

            int eq = line.IndexOf('=');
            if (eq <= 0)
                continue;

            string key = line.Substring(0, eq).Trim();
            if (key.Length == 0)
                continue;

            string value = StripIniInlineComment(line.Substring(eq + 1)).Trim();
            if (value.Length == 0)
                continue;

            if (string.Equals(currentSection, "Colors:Window", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(key, "BackgroundNormal", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseKdeRgbBackgroundLuminance(value, out double luminance))
                    windowBackgroundMode = luminance < 128.0 ? MacThemeMode.Dark : MacThemeMode.Light;
            }
            else if (string.Equals(currentSection, "General", StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(key, "ColorScheme", StringComparison.OrdinalIgnoreCase))
            {
                string unquoted = value.Trim('\'', '"').Trim();
                if (unquoted.IndexOf("dark", StringComparison.OrdinalIgnoreCase) >= 0)
                    generalColorSchemeMode = MacThemeMode.Dark;
                else if (unquoted.IndexOf("light", StringComparison.OrdinalIgnoreCase) >= 0)
                    generalColorSchemeMode = MacThemeMode.Light;
            }
        }

        return windowBackgroundMode ?? generalColorSchemeMode;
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
    /// Parses <c>dbus-send</c> or <c>gdbus</c> reply output from <c>org.freedesktop.portal.Settings.Read</c>
    /// for <c>org.freedesktop.appearance</c> / <c>color-scheme</c> (<c>uint32 1</c> = Dark, <c>uint32 2</c> = Light).
    /// </summary>
    public static MacThemeMode? ParseDbusPortalColorScheme(string? output)
    {
        if (!TryExtractDbusUint32(output, out uint code))
            return null;

        return InterpretPortalColorScheme(code);
    }

    /// <summary>
    /// Parses captured <c>dbus-monitor</c> stdout lines for an <c>org.freedesktop.portal.Settings.SettingChanged</c>
    /// signal targeting <c>org.freedesktop.appearance</c> / <c>color-scheme</c>.
    /// Returns the interpreted <see cref="MacThemeMode"/> for the most recent matching signal,
    /// or <see langword="null"/> if none matched or the value was <c>0</c> (no preference).
    /// </summary>
    public static MacThemeMode? ParseDbusMonitorSettingChanged(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;

        var parser = new DbusMonitorSignalParser();
        MacThemeMode? lastMode = null;

        using var reader = new StringReader(output!);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (parser.FeedLine(line, out uint portalValue))
                lastMode = InterpretPortalColorScheme(portalValue);
        }

        return lastMode;
    }

    internal static string? ResolveKdeGlobalsPath(string? xdgConfigHome, string? home)
    {
        if (!string.IsNullOrWhiteSpace(xdgConfigHome))
        {
            string trimmedXdg = xdgConfigHome!.Trim();
            if (Path.IsPathRooted(trimmedXdg))
                return Path.Combine(trimmedXdg, "kdeglobals");
        }

        if (!string.IsNullOrWhiteSpace(home))
            return Path.Combine(home!.Trim(), ".config", "kdeglobals");

        return null;
    }

    private static string StripIniInlineComment(string rawValue)
    {
        for (int i = 0; i < rawValue.Length; i++)
        {
            char c = rawValue[i];
            if (c == '#' || c == ';')
                return rawValue.Substring(0, i);
        }

        return rawValue;
    }

    private static bool TryParseKdeRgbBackgroundLuminance(string value, out double luminance)
    {
        luminance = 0.0;
        string[] parts = value.Split(',');
        if (parts.Length != 3 && parts.Length != 4)
            return false;

        if (!byte.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out byte r) ||
            !byte.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out byte g) ||
            !byte.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out byte b))
        {
            return false;
        }

        if (parts.Length == 4 &&
            !byte.TryParse(parts[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }

        luminance = (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
        return true;
    }

    private static bool TryExtractDbusUint32(string? text, out uint value)
    {
        value = 0u;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string s = text!;
        int searchFrom = 0;
        while (searchFrom < s.Length)
        {
            int idx = s.IndexOf("uint32", searchFrom, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
                return false;

            int afterKeyword = idx + 6;
            bool validPrefix = idx == 0 || (!char.IsLetterOrDigit(s[idx - 1]) && s[idx - 1] != '_');
            bool validSuffix = afterKeyword < s.Length && char.IsWhiteSpace(s[afterKeyword]);
            if (validPrefix && validSuffix)
            {
                int pos = afterKeyword;
                while (pos < s.Length && char.IsWhiteSpace(s[pos]))
                    pos++;

                int start = pos;
                while (pos < s.Length && char.IsDigit(s[pos]))
                    pos++;

                if (pos > start)
                {
                    string token = s.Substring(start, pos - start);
                    if (uint.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                        return true;
                }
            }

            searchFrom = afterKeyword;
        }

        return false;
    }

    private static MacThemeMode DetectSystemThemeModeCore(int commandTimeoutMs)
    {
        if (PlatformInfo.IsLinux)
        {
            EnsureToolsProbed();

            // 1. XDG Desktop Portal org.freedesktop.portal.Settings.Read("org.freedesktop.appearance", "color-scheme")
            //    (1 = Dark, 2 = Light, 0 = no preference -> fall through to DE-specific checks).
            string? portalOut = null;
            string? dbusSendPath = s_dbusSendPath;
            if (!string.IsNullOrEmpty(dbusSendPath))
            {
                portalOut = TryRunCommand(
                    dbusSendPath!,
                    new[]
                    {
                        "--session",
                        "--print-reply",
                        "--dest=" + DbusPortalDestination,
                        DbusPortalObjectPath,
                        DbusPortalSettingsInterface + ".Read",
                        "string:" + DbusPortalAppearanceNamespace,
                        "string:" + DbusPortalColorSchemeKey
                    },
                    commandTimeoutMs);
            }
            else if (!string.IsNullOrEmpty(s_gdbusPath))
            {
                portalOut = TryRunCommand(
                    s_gdbusPath!,
                    new[]
                    {
                        "call",
                        "--session",
                        "--dest", DbusPortalDestination,
                        "--object-path", DbusPortalObjectPath,
                        "--method", DbusPortalSettingsInterface + ".Read",
                        DbusPortalAppearanceNamespace,
                        DbusPortalColorSchemeKey
                    },
                    commandTimeoutMs);
            }

            MacThemeMode? portalMode = ParseDbusPortalColorScheme(portalOut);
            if (portalMode.HasValue)
                return portalMode.Value;

            // 2. GNOME / GTK gsettings color-scheme & gtk-theme fallback.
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

            // 3. KDE Plasma ~/.config/kdeglobals (respecting XDG_CONFIG_HOME / HOME).
            MacThemeMode? kdeMode = TryDetectKdeGlobalsThemeMode();
            if (kdeMode.HasValue)
                return kdeMode.Value;
        }

        // 4. GTK_THEME environment variable (:dark / :light suffix) -> default Light.
        string? gtkThemeEnv = Environment.GetEnvironmentVariable("GTK_THEME");
        MacThemeMode? envMode = ParseGtkThemeMode(gtkThemeEnv);
        if (envMode.HasValue)
            return envMode.Value;

        return MacThemeMode.Light;
    }

    private static string? GetCurrentKdeGlobalsPath()
    {
        string? xdgConfigHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        string? home = Environment.GetEnvironmentVariable("HOME");
        if (string.IsNullOrWhiteSpace(home))
        {
            try
            {
                home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            catch
            {
                home = null;
            }
        }

        return ResolveKdeGlobalsPath(xdgConfigHome, home);
    }

    private static MacThemeMode? TryDetectKdeGlobalsThemeMode()
    {
        string? path = GetCurrentKdeGlobalsPath();
        if (string.IsNullOrEmpty(path))
            return null;

        try
        {
            var info = new FileInfo(path!);
            bool exists = info.Exists;
            long lastWriteTicks = exists ? info.LastWriteTimeUtc.Ticks : 0L;
            long length = exists ? info.Length : 0L;

            lock (s_kdeCacheSync)
            {
                if (s_kdeCacheInitialized &&
                    string.Equals(s_kdeCachedPath, path, StringComparison.Ordinal) &&
                    s_kdeCachedExists == exists &&
                    s_kdeCachedLastWriteUtcTicks == lastWriteTicks &&
                    s_kdeCachedLength == length)
                {
                    return s_kdeCachedMode;
                }
            }

            MacThemeMode? parsed = null;
            if (exists)
            {
                string? content = TryReadTextFileBounded(path!, MaxKdeGlobalsChars);
                parsed = ParseKdeGlobalsThemeMode(content);
            }

            lock (s_kdeCacheSync)
            {
                s_kdeCachedPath = path;
                s_kdeCachedExists = exists;
                s_kdeCachedLastWriteUtcTicks = lastWriteTicks;
                s_kdeCachedLength = length;
                s_kdeCachedMode = parsed;
                s_kdeCacheInitialized = true;
            }

            return parsed;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryReadTextFileBounded(string path, int maxChars)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

            var sb = new StringBuilder();
            var buffer = new char[4096];
            int remaining = maxChars;
            while (remaining > 0)
            {
                int toRead = remaining < buffer.Length ? remaining : buffer.Length;
                int read = reader.Read(buffer, 0, toRead);
                if (read <= 0)
                    break;

                sb.Append(buffer, 0, read);
                remaining -= read;
            }

            return sb.ToString();
        }
        catch
        {
            return null;
        }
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
            s_dbusMonitorPath = LinuxFileDialogProvider.FindExecutableInPath("dbus-monitor");
            s_gdbusPath = LinuxFileDialogProvider.FindExecutableInPath("gdbus");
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
                // dbus-send / gdbus / gsettings child can never deadlock ReadToEnd() past timeoutMs.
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

    private struct DbusMonitorSignalParser
    {
        private bool _inSettingChanged;
        private bool _sawAppearanceNamespace;
        private bool _sawColorSchemeKey;

        public bool FeedLine(string? line, out uint portalColorSchemeValue)
        {
            portalColorSchemeValue = 0u;
            if (string.IsNullOrWhiteSpace(line))
                return false;

            string raw = line!;
            string trimmed = raw.Trim();

            // Start of an org.freedesktop.portal.Settings.SettingChanged signal block.
            if (trimmed.IndexOf(DbusPortalSettingsInterface, StringComparison.Ordinal) >= 0 &&
                trimmed.IndexOf("member=SettingChanged", StringComparison.Ordinal) >= 0)
            {
                _inSettingChanged = true;
                _sawAppearanceNamespace = false;
                _sawColorSchemeKey = false;
                return false;
            }

            // Any other non-indented D-Bus header ends the previous signal block.
            if (!char.IsWhiteSpace(raw[0]))
            {
                Reset();
                return false;
            }

            if (!_inSettingChanged)
                return false;

            if (!_sawAppearanceNamespace)
            {
                if (trimmed.IndexOf("\"" + DbusPortalAppearanceNamespace + "\"", StringComparison.Ordinal) >= 0)
                    _sawAppearanceNamespace = true;
                else if (trimmed.StartsWith("string ", StringComparison.Ordinal))
                    Reset();

                return false;
            }

            if (!_sawColorSchemeKey)
            {
                if (trimmed.IndexOf("\"" + DbusPortalColorSchemeKey + "\"", StringComparison.Ordinal) >= 0)
                    _sawColorSchemeKey = true;
                else if (trimmed.StartsWith("string ", StringComparison.Ordinal))
                    Reset();

                return false;
            }

            if (TryExtractDbusUint32(trimmed, out uint code))
            {
                Reset();
                portalColorSchemeValue = code;
                return true;
            }

            return false;
        }

        private void Reset()
        {
            _inSettingChanged = false;
            _sawAppearanceNamespace = false;
            _sawColorSchemeKey = false;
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
    /// live D-Bus <c>SettingChanged</c> listener (with automatic 2.5s polling fallback) instead of
    /// spawning subprocesses per window, and marshaling notifications cleanly onto the UI thread.
    /// </summary>
    private static class SharedThemeWatcher
    {
        private static readonly object s_sync = new();
        private static readonly List<WatchSubscription> s_subscriptions = new();

        private static WatcherSession? s_watcherSession;
        private static bool s_hasBaseline;
        private static MacThemeMode s_lastKnownMode = MacThemeMode.Light;

        static SharedThemeWatcher()
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => ShutdownAll();
        }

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

                if (s_watcherSession == null)
                {
                    var session = new WatcherSession();
                    s_watcherSession = session;
                    session.Start();
                }
            }
        }

        public static void Unregister(WatchSubscription subscription)
        {
            subscription.IsActive = false;
            WatcherSession? sessionToStop = null;

            lock (s_sync)
            {
                s_subscriptions.Remove(subscription);
                if (s_subscriptions.Count == 0)
                {
                    sessionToStop = s_watcherSession;
                    s_watcherSession = null;
                    s_hasBaseline = false;
                }
            }

            sessionToStop?.Stop();
        }

        private static void ShutdownAll()
        {
            WatcherSession? sessionToStop;
            lock (s_sync)
            {
                for (int i = 0; i < s_subscriptions.Count; i++)
                    s_subscriptions[i].IsActive = false;

                s_subscriptions.Clear();
                sessionToStop = s_watcherSession;
                s_watcherSession = null;
                s_hasBaseline = false;
            }

            sessionToStop?.Stop();
        }

        private static int GetEffectivePollIntervalMs()
        {
            lock (s_sync)
            {
                if (s_subscriptions.Count == 0)
                    return DefaultPollIntervalMs;

                int minIntervalMs = int.MaxValue;
                for (int i = 0; i < s_subscriptions.Count; i++)
                {
                    int interval = s_subscriptions[i].PollIntervalMs;
                    if (interval < minIntervalMs)
                        minIntervalMs = interval;
                }

                return minIntervalMs < 250 ? 250 : minIntervalMs;
            }
        }

        private static int GetEffectiveCommandTimeoutMs()
        {
            lock (s_sync)
            {
                int maxTimeoutMs = DefaultCommandTimeoutMs;
                for (int i = 0; i < s_subscriptions.Count; i++)
                {
                    int timeout = s_subscriptions[i].CommandTimeoutMs;
                    if (timeout > maxTimeoutMs)
                        maxTimeoutMs = timeout;
                }

                return maxTimeoutMs;
            }
        }

        private static void NotifyIfChanged(WatcherSession source, MacThemeMode current)
        {
            WatchSubscription[] snapshot;
            lock (s_sync)
            {
                if (!ReferenceEquals(s_watcherSession, source) || s_subscriptions.Count == 0)
                    return;

                if (s_hasBaseline && current == s_lastKnownMode)
                    return;

                s_lastKnownMode = current;
                s_hasBaseline = true;
                snapshot = s_subscriptions.ToArray();
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                WatchSubscription sub = snapshot[i];
                if (sub.IsActive)
                    DispatchToUiThread(sub, current);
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
                    // Never propagate listener exceptions onto UI or background threads.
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

        private sealed class WatcherSession
        {
            private readonly object _processSync = new();
            private readonly ManualResetEventSlim _stopEvent = new(false);
            private volatile bool _stopped;
            private volatile Thread? _thread;
            private Process? _dbusProcess;

            public void Start()
            {
                var thread = new Thread(Run)
                {
                    IsBackground = true,
                    Name = "MacUI.LinuxThemeWatcher"
                };
                _thread = thread;
                thread.Start();
            }

            public void Stop()
            {
                lock (_processSync)
                {
                    if (_stopped)
                        return;

                    _stopped = true;
                    if (_dbusProcess != null)
                        TryKillProcess(_dbusProcess);
                }

                try
                {
                    _stopEvent.Set();
                }
                catch (ObjectDisposedException)
                {
                }

                Thread? thread = _thread;
                if (thread != null && !ReferenceEquals(Thread.CurrentThread, thread))
                {
                    try
                    {
                        thread.Join(WatcherThreadJoinTimeoutMs);
                    }
                    catch
                    {
                    }
                }
            }

            private void Run()
            {
                try
                {
                    // 1. Primary path on Linux: zero-CPU blocking live push watcher via dbus-monitor
                    //    for org.freedesktop.portal.Settings.SettingChanged signals.
                    if (!_stopped && PlatformInfo.IsLinux)
                    {
                        EnsureToolsProbed();
                        string? dbusMonitorPath = s_dbusMonitorPath;
                        if (!string.IsNullOrEmpty(dbusMonitorPath))
                            RunDbusMonitorLoop(dbusMonitorPath!);
                    }

                    // 2. Seamless fallback when dbus-monitor is unavailable or exits:
                    //    clean periodic polling (default 2.5s) checking Portal / gsettings / kdeglobals mtime.
                    if (!_stopped)
                        RunFallbackPollingLoop();
                }
                catch
                {
                    // Never allow background watcher faults to terminate the host application.
                }
                finally
                {
                    try
                    {
                        _stopEvent.Dispose();
                    }
                    catch
                    {
                    }
                }
            }

            private void RunDbusMonitorLoop(string dbusMonitorPath)
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = dbusMonitorPath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8
                };

#if NET5_0_OR_GREATER
                startInfo.ArgumentList.Add("--session");
                startInfo.ArgumentList.Add(DbusMonitorMatchRule);
#else
                startInfo.Arguments = "--session " + LinuxFileDialogProvider.EscapeProcessArgument(DbusMonitorMatchRule);
#endif

                lock (_processSync)
                {
                    if (_stopped)
                        return;
                }

                Process? proc;
                try
                {
                    proc = Process.Start(startInfo);
                }
                catch
                {
                    return;
                }

                if (proc == null)
                    return;

                bool stopRequestedBeforeAttach = false;
                lock (_processSync)
                {
                    if (_stopped)
                        stopRequestedBeforeAttach = true;
                    else
                        _dbusProcess = proc;
                }

                if (stopRequestedBeforeAttach)
                {
                    TryKillAndReapProcess(proc);
                    try { proc.Dispose(); } catch { }
                    return;
                }

                try
                {
                    // Drain stderr asynchronously so dbus-monitor never blocks on a full stderr pipe.
                    proc.ErrorDataReceived += (_, _) => { };
                    proc.BeginErrorReadLine();

                    var parser = new DbusMonitorSignalParser();
                    StreamReader stdout = proc.StandardOutput;

                    while (!_stopped)
                    {
                        string? line;
                        try
                        {
                            line = stdout.ReadLine();
                        }
                        catch
                        {
                            break;
                        }

                        if (line == null)
                            break;

                        if (parser.FeedLine(line, out uint portalValue))
                        {
                            if (_stopped)
                                break;

                            MacThemeMode? directMode = InterpretPortalColorScheme(portalValue);
                            MacThemeMode resolved = directMode ?? DetectSystemThemeModeCore(GetEffectiveCommandTimeoutMs());
                            if (_stopped)
                                break;

                            NotifyIfChanged(this, resolved);
                        }
                    }
                }
                catch
                {
                    // Fall through seamlessly to periodic polling if dbus-monitor errors or exits.
                }
                finally
                {
                    lock (_processSync)
                    {
                        if (ReferenceEquals(_dbusProcess, proc))
                            _dbusProcess = null;
                    }

                    try { proc.CancelErrorRead(); } catch { }
                    TryKillAndReapProcess(proc);
                    try { proc.Dispose(); } catch { }
                }
            }

            private void RunFallbackPollingLoop()
            {
                while (!_stopped)
                {
                    int intervalMs = GetEffectivePollIntervalMs();
                    bool stopped;
                    try
                    {
                        stopped = _stopEvent.Wait(intervalMs);
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }

                    if (stopped || _stopped)
                        break;

                    int commandTimeoutMs = GetEffectiveCommandTimeoutMs();
                    MacThemeMode current = DetectSystemThemeModeCore(commandTimeoutMs);
                    if (_stopped)
                        break;

                    NotifyIfChanged(this, current);
                }
            }

            private static void TryKillProcess(Process proc)
            {
                try
                {
                    if (!proc.HasExited)
                        proc.Kill();
                }
                catch
                {
                }
            }

            private static void TryKillAndReapProcess(Process proc)
            {
                TryKillProcess(proc);

                try
                {
                    proc.WaitForExit(ProcessStopWaitMs);
                }
                catch
                {
                }
            }
        }
    }
}

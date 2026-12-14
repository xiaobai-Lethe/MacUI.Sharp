using System.Diagnostics;
using System.IO;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Linux desktop system tray / notification area adapter implementing <see cref="IMacTrayIconBackend"/>.
/// Tracks tray visibility, tooltip, and menu state safely across headless and minimal sessions,
/// and forwards desktop toast notifications to <c>notify-send</c> when available on a graphical Linux desktop.
/// Honestly reports <see cref="IsSupported"/> as <see langword="false"/> until native <c>StatusNotifierItem</c>
/// (D-Bus) or XEmbed <c>_NET_SYSTEM_TRAY</c> registration is implemented, preventing apps from hiding their
/// main window to a non-existent tray icon.
/// </summary>
public sealed class LinuxTrayIcon : IMacTrayIconBackend
{
    private static readonly object s_probeSync = new();
    private static bool s_notifySendProbed;
    private static string? s_notifySendPath;

    private readonly object _sync = new();
    private readonly IntPtr _ownerWindowHandle;
    private readonly List<MacTrayMenuItem> _menuItems = new();

    private string _tooltip = string.Empty;
    private bool _isVisible;
    private bool _disposed;

    public LinuxTrayIcon(IntPtr ownerWindowHandle = default)
    {
        _ownerWindowHandle = ownerWindowHandle;
    }

    /// <summary>
    /// Gets a value indicating whether a native Linux desktop tray icon is supported.
    /// Returns <see langword="false"/> because native <c>StatusNotifierItem</c> (D-Bus) and
    /// XEmbed <c>_NET_SYSTEM_TRAY</c> icon registration are not yet implemented.
    /// </summary>
    public bool IsSupported => false;

    public bool IsVisible => _isVisible && !_disposed;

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

    public string? LastNotificationTitle { get; private set; }

    public string? LastNotificationMessage { get; private set; }

    public bool IsNotifySendAvailable => PlatformInfo.IsLinux && !string.IsNullOrEmpty(ResolveNotifySendPath());

    public event Action? Clicked;
    public event Action? DoubleClicked;

    public void Show(string tooltip, IReadOnlyList<MacTrayMenuItem> menuItems)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _tooltip = tooltip ?? string.Empty;
            CopyMenuItemsLocked(menuItems);
            _isVisible = true;
        }
    }

    public void UpdateTooltip(string tooltip)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _tooltip = tooltip ?? string.Empty;
        }
    }

    public void UpdateMenu(IReadOnlyList<MacTrayMenuItem> menuItems)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            CopyMenuItemsLocked(menuItems);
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
        lock (_sync)
        {
            _isVisible = false;
        }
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

    private void CopyMenuItemsLocked(IReadOnlyList<MacTrayMenuItem>? menuItems)
    {
        _menuItems.Clear();
        if (menuItems == null)
            return;

        for (int i = 0; i < menuItems.Count; i++)
            _menuItems.Add(menuItems[i]);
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
        if (!PlatformInfo.IsLinux)
            return null;

        lock (s_probeSync)
        {
            if (s_notifySendProbed)
                return s_notifySendPath;

            s_notifySendProbed = true;
            try
            {
                string? pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrWhiteSpace(pathEnv))
                {
                    string[] directories = pathEnv!.Split(Path.PathSeparator);
                    for (int i = 0; i < directories.Length; i++)
                    {
                        string dir = directories[i].Trim();
                        if (dir.Length == 0)
                            continue;

                        string candidate = Path.Combine(dir, "notify-send");
                        if (File.Exists(candidate))
                        {
                            s_notifySendPath = candidate;
                            return s_notifySendPath;
                        }
                    }
                }
            }
            catch
            {
                s_notifySendPath = null;
            }

            return s_notifySendPath;
        }
    }

#if !NET5_0_OR_GREATER
    private static string QuoteArgument(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "\"\"";

        var sb = new System.Text.StringBuilder(value.Length + 4);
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

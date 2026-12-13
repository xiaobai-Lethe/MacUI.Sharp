namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Declarative menu item for a desktop system tray / menu bar status icon.
/// </summary>
public sealed class MacTrayMenuItem
{
    public MacTrayMenuItem(string title, Action? onClick = null, bool isEnabled = true, bool isChecked = false)
    {
        Title = title ?? string.Empty;
        OnClick = onClick;
        IsEnabled = isEnabled;
        IsChecked = isChecked;
    }

    public string Title { get; set; }
    public Action? OnClick { get; set; }
    public bool IsEnabled { get; set; } = true;
    public bool IsChecked { get; set; }
    public bool IsSeparator { get; private set; }

    public static MacTrayMenuItem Separator()
    {
        return new MacTrayMenuItem(string.Empty) { IsSeparator = true };
    }
}

/// <summary>
/// Low-level platform backend contract for native OS system tray / notification area icons.
/// Implemented by <c>Win32TrayIcon</c> (Shell_NotifyIconW) and <c>LinuxTrayIcon</c>.
/// </summary>
public interface IMacTrayIconBackend : IDisposable
{
    bool IsSupported { get; }
    bool IsVisible { get; }

    void Show(string tooltip, IReadOnlyList<MacTrayMenuItem> menuItems);
    void UpdateTooltip(string tooltip);
    void UpdateMenu(IReadOnlyList<MacTrayMenuItem> menuItems);
    void ShowNotification(string title, string message);
    void Hide();

    event Action? Clicked;
    event Action? DoubleClicked;
}

/// <summary>
/// Cross-platform desktop system tray / status icon controller supporting Win32 <c>Shell_NotifyIconW</c>,
/// Linux notification area adapters, and safe headless fallback in unit tests or unsupported environments.
/// </summary>
public sealed class MacTrayIcon : IDisposable
{
    private readonly List<MacTrayMenuItem> _menuItems = new();
    private IMacTrayIconBackend? _backend;
    private string _tooltip = "MacUI.Sharp";
    private bool _isVisible;
    private bool _disposed;

    /// <summary>
    /// Registered by platform hosts (<c>Win32PlatformHost</c> / <c>LinuxPlatformHost</c>) to create native tray backends.
    /// </summary>
    public static Func<IntPtr, IMacTrayIconBackend?>? PlatformBackendFactory { get; set; }

    public event Action? Clicked;
    public event Action? DoubleClicked;
    public event Action<string, string>? NotificationSent;

    public MacTrayIcon(IntPtr ownerWindowHandle = default, IMacTrayIconBackend? customBackend = null)
    {
        _backend = customBackend ?? TryCreatePlatformBackend(ownerWindowHandle) ?? new HeadlessTrayIconBackend();
        _backend.Clicked += OnBackendClicked;
        _backend.DoubleClicked += OnBackendDoubleClicked;
    }

    public bool IsNativeSupported => _backend?.IsSupported ?? false;

    public bool IsVisible => _isVisible && !_disposed;

    public string Tooltip
    {
        get => _tooltip;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_tooltip, next, StringComparison.Ordinal))
                return;

            _tooltip = next;
            if (_isVisible && !_disposed)
                _backend?.UpdateTooltip(_tooltip);
        }
    }

    public IReadOnlyList<MacTrayMenuItem> MenuItems => _menuItems;

    public MacTrayIcon AddMenuItem(MacTrayMenuItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        _menuItems.Add(item);
        SyncMenu();
        return this;
    }

    public MacTrayIcon AddMenuItem(string title, Action? onClick = null, bool isEnabled = true, bool isChecked = false)
    {
        return AddMenuItem(new MacTrayMenuItem(title, onClick, isEnabled, isChecked));
    }

    public MacTrayIcon AddSeparator()
    {
        return AddMenuItem(MacTrayMenuItem.Separator());
    }

    public void ClearMenuItems()
    {
        _menuItems.Clear();
        SyncMenu();
    }

    public void Show()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(MacTrayIcon));

        _isVisible = true;
        _backend?.Show(_tooltip, _menuItems);
    }

    public void Hide()
    {
        if (_disposed || !_isVisible)
            return;

        _isVisible = false;
        _backend?.Hide();
    }

    public void ShowNotification(string title, string message)
    {
        if (_disposed)
            return;

        string safeTitle = title ?? string.Empty;
        string safeMessage = message ?? string.Empty;
        _backend?.ShowNotification(safeTitle, safeMessage);
        NotificationSent?.Invoke(safeTitle, safeMessage);
    }

    /// <summary>
    /// Programmatically invokes the menu item at <paramref name="index"/> (useful for testing or automation).
    /// </summary>
    public bool TriggerMenuItem(int index)
    {
        if (_disposed || index < 0 || index >= _menuItems.Count)
            return false;

        MacTrayMenuItem item = _menuItems[index];
        if (item.IsSeparator || !item.IsEnabled)
            return false;

        item.OnClick?.Invoke();
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _isVisible = false;
        if (_backend != null)
        {
            _backend.Clicked -= OnBackendClicked;
            _backend.DoubleClicked -= OnBackendDoubleClicked;
            _backend.Dispose();
            _backend = null;
        }
    }

    private void SyncMenu()
    {
        if (_isVisible && !_disposed)
            _backend?.UpdateMenu(_menuItems);
    }

    private void OnBackendClicked() => Clicked?.Invoke();
    private void OnBackendDoubleClicked() => DoubleClicked?.Invoke();

    private static IMacTrayIconBackend? TryCreatePlatformBackend(IntPtr ownerHandle)
    {
        try
        {
            return PlatformBackendFactory?.Invoke(ownerHandle);
        }
        catch
        {
            return null;
        }
    }

    private sealed class HeadlessTrayIconBackend : IMacTrayIconBackend
    {
        public bool IsSupported => false;
        public bool IsVisible { get; private set; }

        public event Action? Clicked { add { } remove { } }
        public event Action? DoubleClicked { add { } remove { } }

        public void Show(string tooltip, IReadOnlyList<MacTrayMenuItem> menuItems) => IsVisible = true;
        public void UpdateTooltip(string tooltip) { }
        public void UpdateMenu(IReadOnlyList<MacTrayMenuItem> menuItems) { }
        public void ShowNotification(string title, string message) { }
        public void Hide() => IsVisible = false;

        public void Dispose()
        {
            IsVisible = false;
        }
    }
}

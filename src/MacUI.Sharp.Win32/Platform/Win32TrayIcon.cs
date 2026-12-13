using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows system tray (notification area) backend built on <c>Shell_NotifyIconW</c>,
/// a dedicated <c>HWND_MESSAGE</c> callback window, and native Win32 popup context menus.
/// </summary>
public sealed class Win32TrayIcon : IMacTrayIconBackend
{
    private const int MaxTipLength = 127;
    private const int MaxInfoLength = 255;
    private const int MaxInfoTitleLength = 63;

    private static int s_nextIconId = 1;

    private readonly object _sync = new();
    private readonly IntPtr _ownerWindowHandle;
    private readonly uint _iconId;
    private readonly List<MacTrayMenuItem> _menuItems = new();

    private Win32Native.WndProcDelegate? _wndProcDelegate;
    private IntPtr _hInstance;
    private string? _className;
    private IntPtr _messageHwnd;
    private IntPtr _iconHandle;
    private string _tooltip = string.Empty;
    private bool _iconAdded;
    private bool _isVisible;
    private bool _disposed;

    public Win32TrayIcon(IntPtr ownerWindowHandle = default)
    {
        _ownerWindowHandle = ownerWindowHandle;
        _iconId = unchecked((uint)Interlocked.Increment(ref s_nextIconId));
    }

    public bool IsSupported => PlatformInfo.IsWindows;

    public bool IsVisible => _isVisible && !_disposed;

    public IntPtr OwnerWindowHandle => _ownerWindowHandle;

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

        if (!PlatformInfo.IsWindows)
            return;

        try
        {
            if (!EnsureMessageWindow())
                return;

            if (_iconHandle == IntPtr.Zero)
                _iconHandle = Win32Native.LoadIconW(IntPtr.Zero, new IntPtr(Win32Native.IDI_APPLICATION));

            Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(
                Win32Native.NIF_MESSAGE | Win32Native.NIF_ICON | Win32Native.NIF_TIP);
            nid.szTip = Truncate(_tooltip, MaxTipLength);

            uint message = _iconAdded ? Win32Native.NIM_MODIFY : Win32Native.NIM_ADD;
            if (Win32Native.Shell_NotifyIconW(message, ref nid))
                _iconAdded = true;
        }
        catch
        {
            // Ignore shell notification failures in headless or non-interactive Windows sessions.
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

        if (!PlatformInfo.IsWindows || !_iconAdded || _messageHwnd == IntPtr.Zero)
            return;

        try
        {
            Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(Win32Native.NIF_TIP);
            nid.szTip = Truncate(_tooltip, MaxTipLength);
            Win32Native.Shell_NotifyIconW(Win32Native.NIM_MODIFY, ref nid);
        }
        catch
        {
            // Ignore transient shell notification failures.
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
        if (_disposed || !PlatformInfo.IsWindows || !_iconAdded || _messageHwnd == IntPtr.Zero)
            return;

        try
        {
            Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(Win32Native.NIF_INFO);
            nid.szInfoTitle = Truncate(title, MaxInfoTitleLength);
            nid.szInfo = Truncate(message, MaxInfoLength);
            nid.dwInfoFlags = Win32Native.NIIF_INFO;
            Win32Native.Shell_NotifyIconW(Win32Native.NIM_MODIFY, ref nid);
        }
        catch
        {
            // Ignore shell balloon toast failures.
        }
    }

    public void Hide()
    {
        _isVisible = false;

        if (!PlatformInfo.IsWindows || !_iconAdded || _messageHwnd == IntPtr.Zero)
        {
            _iconAdded = false;
            return;
        }

        try
        {
            Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(0);
            Win32Native.Shell_NotifyIconW(Win32Native.NIM_DELETE, ref nid);
        }
        catch
        {
            // Ignore shell teardown errors.
        }
        finally
        {
            _iconAdded = false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Hide();

        if (PlatformInfo.IsWindows)
        {
            try
            {
                if (_messageHwnd != IntPtr.Zero)
                {
                    IntPtr hwnd = _messageHwnd;
                    _messageHwnd = IntPtr.Zero;
                    Win32Native.DestroyWindow(hwnd);
                }

                if (_className != null && _hInstance != IntPtr.Zero)
                {
                    Win32Native.UnregisterClassW(_className, _hInstance);
                    _className = null;
                }
            }
            catch
            {
                // Ignore window teardown errors during shutdown.
            }
        }

        _wndProcDelegate = null;
        Clicked = null;
        DoubleClicked = null;
    }

    private void CopyMenuItemsLocked(IReadOnlyList<MacTrayMenuItem>? menuItems)
    {
        _menuItems.Clear();
        if (menuItems == null)
            return;

        for (int i = 0; i < menuItems.Count; i++)
            _menuItems.Add(menuItems[i]);
    }

    private bool EnsureMessageWindow()
    {
        if (_messageHwnd != IntPtr.Zero)
            return true;

        _hInstance = Win32Native.GetModuleHandleW(null);
        _className = $"MacUISharpTray_{Guid.NewGuid():N}";
        _wndProcDelegate = TrayWndProc;

        var wndClass = new Win32Native.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf(typeof(Win32Native.WNDCLASSEXW)),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = _hInstance,
            lpszClassName = _className
        };

        if (Win32Native.RegisterClassExW(ref wndClass) == 0)
        {
            _className = null;
            return false;
        }

        _messageHwnd = Win32Native.CreateWindowExW(
            0,
            _className,
            string.Empty,
            0,
            0,
            0,
            0,
            0,
            Win32Native.HWND_MESSAGE,
            IntPtr.Zero,
            _hInstance,
            IntPtr.Zero);

        if (_messageHwnd == IntPtr.Zero)
        {
            Win32Native.UnregisterClassW(_className, _hInstance);
            _className = null;
            return false;
        }

        return true;
    }

    private Win32Native.NOTIFYICONDATAW CreateNotifyIconData(uint flags)
    {
        return new Win32Native.NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf(typeof(Win32Native.NOTIFYICONDATAW)),
            hWnd = _messageHwnd,
            uID = _iconId,
            uFlags = flags,
            uCallbackMessage = Win32Native.WM_MACUI_TRAY,
            hIcon = _iconHandle,
            szTip = string.Empty,
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };
    }

    private IntPtr TrayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == Win32Native.WM_MACUI_TRAY)
        {
            uint mouseMsg = unchecked((uint)(lParam.ToInt64() & 0xFFFF));
            switch (mouseMsg)
            {
                case Win32Native.WM_LBUTTONUP:
                    Clicked?.Invoke();
                    return IntPtr.Zero;

                case Win32Native.WM_LBUTTONDBLCLK:
                    DoubleClicked?.Invoke();
                    return IntPtr.Zero;

                case Win32Native.WM_RBUTTONUP:
                case Win32Native.WM_CONTEXTMENU:
                    ShowNativeContextMenu();
                    return IntPtr.Zero;
            }
        }

        return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void ShowNativeContextMenu()
    {
        if (_disposed || _messageHwnd == IntPtr.Zero)
            return;

        MacTrayMenuItem[] snapshot;
        lock (_sync)
        {
            if (_menuItems.Count == 0)
                return;
            snapshot = _menuItems.ToArray();
        }

        IntPtr hMenu = Win32Native.CreatePopupMenu();
        if (hMenu == IntPtr.Zero)
            return;

        int selectedCommand = 0;
        try
        {
            for (int i = 0; i < snapshot.Length; i++)
            {
                MacTrayMenuItem item = snapshot[i];
                if (item.IsSeparator)
                {
                    Win32Native.AppendMenuW(hMenu, Win32Native.MF_SEPARATOR, UIntPtr.Zero, null);
                }
                else
                {
                    uint flags = Win32Native.MF_STRING;
                    if (!item.IsEnabled)
                        flags |= Win32Native.MF_GRAYED;
                    if (item.IsChecked)
                        flags |= Win32Native.MF_CHECKED;

                    Win32Native.AppendMenuW(hMenu, flags, new UIntPtr((uint)(i + 1)), item.Title);
                }
            }

            if (Win32Native.GetCursorPos(out Win32Native.POINT pt))
            {
                Win32Native.SetForegroundWindow(_messageHwnd);
                selectedCommand = Win32Native.TrackPopupMenuEx(
                    hMenu,
                    Win32Native.TPM_LEFTALIGN | Win32Native.TPM_BOTTOMALIGN |
                    Win32Native.TPM_RIGHTBUTTON | Win32Native.TPM_RETURNCMD | Win32Native.TPM_NONOTIFY,
                    pt.X,
                    pt.Y,
                    _messageHwnd,
                    IntPtr.Zero);
                Win32Native.PostMessageW(_messageHwnd, 0, IntPtr.Zero, IntPtr.Zero);
            }
        }
        finally
        {
            Win32Native.DestroyMenu(hMenu);
        }

        if (selectedCommand > 0 && selectedCommand <= snapshot.Length)
        {
            MacTrayMenuItem chosen = snapshot[selectedCommand - 1];
            if (!chosen.IsSeparator && chosen.IsEnabled)
                chosen.OnClick?.Invoke();
        }
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value!.Length <= maxLength ? value : value.Substring(0, maxLength);
    }
}

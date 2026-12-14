using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows system tray (notification area) backend built on <c>Shell_NotifyIconW</c>
/// (<c>NOTIFYICON_VERSION_4</c>), a hidden top-level <c>WS_POPUP</c> callback window
/// (receiving <c>TaskbarCreated</c> and display/DPI change notifications), DPI-aware <c>HICON</c>
/// sizing, UI-thread affinity marshaling, and work-area-clamped native Win32 popup context menus.
/// </summary>
public sealed class Win32TrayIcon : IMacTrayIconBackend
{
    private const int MaxTipLength = 127;
    private const int MaxInfoLength = 255;
    private const int MaxInfoTitleLength = 63;
    private const uint WmNull = 0x0000;
    private const uint WmNcDestroy = 0x0082;
    private const uint WmGetIcon = 0x007F;
    private const uint WmTrayInvoke = Win32Native.WM_APP + 0x44;
    private const uint NifShowTip = 0x00000080;
    private const uint ImageIcon = 1;
    private const uint LrLoadFromFile = 0x00000010;
    private const uint LrDefaultSize = 0x00000040;
    private const string SharedWindowClassName = "MacUISharp_TrayMessageWindow";
    private const int ErrorClassAlreadyExists = 1410;

    private static int s_nextIconId = 1;
    private static readonly object SharedClassLock = new();
    private static readonly Win32Native.WndProcDelegate SharedWndProc = SharedTrayWndProc;
    private static IntPtr s_sharedClassInstance;
    private static bool s_sharedClassRegistered;

    // Keeps per-HWND instance WndProc delegates pinned and routable from SharedTrayWndProc
    // until DestroyWindow succeeds or WM_NCDESTROY arrives.
    private static readonly ConcurrentDictionary<IntPtr, Win32Native.WndProcDelegate> LiveWndProcs = new();

    [DllImport(Win32Native.Kernel32)]
    private static extern uint GetCurrentThreadId();

    [DllImport(Win32Native.User32, ExactSpelling = true)]
    private static extern uint GetDpiForSystem();

    [DllImport(Win32Native.User32, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(
        IntPtr hInst,
        string name,
        uint type,
        int cx,
        int cy,
        uint fuLoad);

    private readonly object _sync = new();
    private readonly ConcurrentQueue<Action> _pendingActions = new();
    private readonly IntPtr _ownerWindowHandle;
    private readonly uint _iconId;
    private readonly int _creatorThreadId;
    private readonly List<MacTrayMenuItem> _menuItems = new();

    private IntPtr _messageHwnd;
    private volatile uint _windowThreadId;
    private uint _wmTaskbarCreated;
    private IntPtr _iconHandle;
    private bool _ownsIconHandle;
    private uint _appliedIconDpi;
    private MacImageSource? _customIconSource;
    private string? _customIconFilePath;
    private string _tooltip = string.Empty;
    private long _menuVersion;
    private bool _iconAdded;
    private bool _notifyIconVersion4;
    private bool _contextMenuOpen;
    private volatile bool _isVisible;
    private int _disposedFlag;
    private volatile bool _disposed;

    public Win32TrayIcon(IntPtr ownerWindowHandle = default)
    {
        _ownerWindowHandle = ownerWindowHandle;
        _iconId = unchecked((uint)Interlocked.Increment(ref s_nextIconId));
        _creatorThreadId = Thread.CurrentThread.ManagedThreadId;
    }

    public bool IsSupported => PlatformInfo.IsWindows;

    public bool IsVisible => _isVisible && !_disposed;

    public IntPtr OwnerWindowHandle => _ownerWindowHandle;

    public event Action? Clicked;
    public event Action? DoubleClicked;

    /// <summary>
    /// Sets a custom tray icon from a <see cref="MacImageSource"/> (raw BGRA or encoded PNG/JPEG/WebP),
    /// or passes <see langword="null"/> to restore the default application icon.
    /// </summary>
    public void SetIcon(MacImageSource? icon)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _customIconSource = icon;
            _customIconFilePath = null;
        }

        if (!PlatformInfo.IsWindows)
            return;

        DispatchToOwnerThread(ApplyCurrentIconOnOwnerThread);
    }

    /// <summary>
    /// Sets a custom tray icon from a local <c>.ico</c>, <c>.png</c>, <c>.jpg</c>, or <c>.bmp</c> file path,
    /// or passes <see langword="null"/>/empty to restore the default application icon.
    /// </summary>
    public void SetIconFromFile(string? iconFilePath)
    {
        if (_disposed)
            return;

        string? normalized = string.IsNullOrWhiteSpace(iconFilePath) ? null : iconFilePath!.Trim();
        lock (_sync)
        {
            _customIconFilePath = normalized;
            _customIconSource = null;
        }

        if (!PlatformInfo.IsWindows)
            return;

        DispatchToOwnerThread(ApplyCurrentIconOnOwnerThread);
    }

    public void Show(string tooltip, IReadOnlyList<MacTrayMenuItem> menuItems)
    {
        if (_disposed)
            return;

        MacTrayMenuItem[] menuSnapshot = CloneMenuItems(menuItems);
        string safeTooltip = tooltip ?? string.Empty;

        lock (_sync)
        {
            _tooltip = safeTooltip;
            Interlocked.Increment(ref _menuVersion);
            CopyMenuItemsLocked(menuSnapshot);
            _isVisible = true;
        }

        if (!PlatformInfo.IsWindows)
            return;

        DispatchToOwnerThread(() =>
        {
            if (_disposed || !_isVisible)
                return;

            AddOrUpdateNotifyIconOnOwnerThread();
        });
    }

    public void UpdateTooltip(string tooltip)
    {
        if (_disposed)
            return;

        string safeTooltip = tooltip ?? string.Empty;
        lock (_sync)
        {
            _tooltip = safeTooltip;
        }

        if (!PlatformInfo.IsWindows)
            return;

        DispatchToOwnerThread(() =>
        {
            IntPtr hwnd;
            IntPtr iconHandle;
            string currentTip;
            lock (_sync)
            {
                if (_disposed || !_iconAdded || _messageHwnd == IntPtr.Zero)
                    return;

                hwnd = _messageHwnd;
                iconHandle = _iconHandle;
                currentTip = _tooltip;
            }

            try
            {
                Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(
                    hwnd,
                    iconHandle,
                    Win32Native.NIF_TIP | NifShowTip);
                nid.szTip = Truncate(currentTip, MaxTipLength);
                if (!Win32Native.Shell_NotifyIconW(Win32Native.NIM_MODIFY, ref nid))
                {
                    nid.uFlags = Win32Native.NIF_TIP;
                    Win32Native.Shell_NotifyIconW(Win32Native.NIM_MODIFY, ref nid);
                }
            }
            catch
            {
                // Ignore transient shell notification failures.
            }
        });
    }

    public void UpdateMenu(IReadOnlyList<MacTrayMenuItem> menuItems)
    {
        if (_disposed)
            return;

        MacTrayMenuItem[] snapshot = CloneMenuItems(menuItems);
        long version = Interlocked.Increment(ref _menuVersion);
        if (!PlatformInfo.IsWindows || IsOnOwnerThread())
        {
            lock (_sync)
            {
                if (Interlocked.Read(ref _menuVersion) == version)
                    CopyMenuItemsLocked(snapshot);
            }
            return;
        }

        // Update managed snapshot immediately if no active UI host/window exists yet;
        // otherwise marshal onto the owner/UI thread to preserve strict thread affinity.
        bool marshaled = TryDispatchCrossThread(() =>
        {
            if (_disposed)
                return;

            lock (_sync)
            {
                if (Interlocked.Read(ref _menuVersion) == version)
                    CopyMenuItemsLocked(snapshot);
            }
        });

        if (!marshaled)
        {
            lock (_sync)
            {
                if (Interlocked.Read(ref _menuVersion) == version)
                    CopyMenuItemsLocked(snapshot);
            }
        }
    }

    public void ShowNotification(string title, string message)
    {
        if (_disposed || !PlatformInfo.IsWindows)
            return;

        string safeTitle = title ?? string.Empty;
        string safeMessage = message ?? string.Empty;

        DispatchToOwnerThread(() =>
        {
            IntPtr hwnd;
            IntPtr iconHandle;
            lock (_sync)
            {
                if (_disposed || !_iconAdded || _messageHwnd == IntPtr.Zero)
                    return;

                hwnd = _messageHwnd;
                iconHandle = _iconHandle;
            }

            try
            {
                Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(hwnd, iconHandle, Win32Native.NIF_INFO);
                nid.szInfoTitle = Truncate(safeTitle, MaxInfoTitleLength);
                nid.szInfo = Truncate(safeMessage, MaxInfoLength);
                nid.dwInfoFlags = Win32Native.NIIF_INFO;
                Win32Native.Shell_NotifyIconW(Win32Native.NIM_MODIFY, ref nid);
            }
            catch
            {
                // Ignore shell balloon toast failures.
            }
        });
    }

    public void Hide()
    {
        _isVisible = false;

        if (!PlatformInfo.IsWindows)
            return;

        DispatchToOwnerThread(HideOnOwnerThread);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        _disposed = true;
        _isVisible = false;
        Clicked = null;
        DoubleClicked = null;

        if (!PlatformInfo.IsWindows)
            return;

        if (IsOnOwnerThread())
        {
            DisposeNativeResourcesOnOwnerThread();
        }
        else
        {
            // Marshal HWND destruction onto the creator/UI thread. If no message loop dispatch
            // occurred, fall back to off-thread icon removal plus posting WM_CLOSE to the HWND
            // so the owning UI thread destroys it and removes its LiveWndProcs entry on WM_NCDESTROY.
            if (!TryDispatchCrossThread(DisposeNativeResourcesOnOwnerThread))
                DisposeNativeResourcesFallbackOffThread();
        }
    }

    private bool IsOnOwnerThread()
    {
        if (!PlatformInfo.IsWindows)
            return true;

        uint winThreadId = _windowThreadId;
        if (winThreadId != 0u)
            return GetCurrentThreadId() == winThreadId;

        int activeUiThreadId = Win32PlatformHost.ActiveUiManagedThreadId;
        if (activeUiThreadId != 0)
            return Thread.CurrentThread.ManagedThreadId == activeUiThreadId;

        return Thread.CurrentThread.ManagedThreadId == _creatorThreadId;
    }

    private void DispatchToOwnerThread(Action action)
    {
        if (IsOnOwnerThread())
        {
            DrainPendingActions();
            action();
            return;
        }

        TryDispatchCrossThread(action);
    }

    private IntPtr GetMessageHwnd()
    {
        lock (_sync)
            return _messageHwnd;
    }

    private void ClearDestroyedWindowState(IntPtr hwnd)
    {
        lock (_sync)
        {
            if (_messageHwnd == hwnd)
            {
                _messageHwnd = IntPtr.Zero;
                _windowThreadId = 0u;
                _iconAdded = false;
                _notifyIconVersion4 = false;
            }
        }

        LiveWndProcs.TryRemove(hwnd, out _);
    }

    private bool TryDispatchCrossThread(Action action)
    {
        IntPtr hwnd = GetMessageHwnd();
        if (hwnd == IntPtr.Zero && Win32PlatformHost.ActiveUiManagedThreadId == 0 && !MacDispatcher.IsBound)
            return false;

        _pendingActions.Enqueue(action);

        if (hwnd != IntPtr.Zero && Win32Native.PostMessageW(hwnd, WmTrayInvoke, IntPtr.Zero, IntPtr.Zero))
            return true;

        if (Win32PlatformHost.TryPostToActiveUiThread(DrainPendingActions))
            return true;

        if (MacDispatcher.IsBound)
        {
            MacDispatcher.Post(DrainPendingActions);
            return true;
        }

        return false;
    }

    private void DrainPendingActions()
    {
        if (PlatformInfo.IsWindows)
        {
            uint winThreadId = _windowThreadId;
            if (winThreadId != 0u && GetCurrentThreadId() != winThreadId)
            {
                IntPtr hwnd = GetMessageHwnd();
                if (hwnd != IntPtr.Zero)
                {
                    uint wakeMsg = _disposed ? Win32Native.WM_CLOSE : WmTrayInvoke;
                    Win32Native.PostMessageW(hwnd, wakeMsg, IntPtr.Zero, IntPtr.Zero);
                }

                return;
            }
        }

        while (_pendingActions.TryDequeue(out Action? action))
        {
            try
            {
                action();
            }
            catch
            {
                // Keep tray queue resilient during shutdown or headless sessions.
            }
        }
    }

    private void AddOrUpdateNotifyIconOnOwnerThread()
    {
        try
        {
            if (!EnsureMessageWindow())
                return;

            EnsureIconHandleOnOwnerThread();

            IntPtr hwnd;
            IntPtr iconHandle;
            string currentTip;
            bool alreadyAdded;
            lock (_sync)
            {
                if (_disposed || _messageHwnd == IntPtr.Zero)
                    return;

                hwnd = _messageHwnd;
                iconHandle = _iconHandle;
                currentTip = _tooltip;
                alreadyAdded = _iconAdded;
            }

            Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(
                hwnd,
                iconHandle,
                Win32Native.NIF_MESSAGE | Win32Native.NIF_ICON | Win32Native.NIF_TIP | NifShowTip);
            nid.szTip = Truncate(currentTip, MaxTipLength);

            uint message = alreadyAdded ? Win32Native.NIM_MODIFY : Win32Native.NIM_ADD;
            bool shellAccepted = Win32Native.Shell_NotifyIconW(message, ref nid);
            if (!shellAccepted)
            {
                // Retry without NIF_SHOWTIP on minimal/legacy shells.
                nid.uFlags &= ~NifShowTip;
                shellAccepted = Win32Native.Shell_NotifyIconW(message, ref nid);
            }

            if (shellAccepted)
            {
                bool shouldRollbackDelete = false;
                lock (_sync)
                {
                    if (_disposed || _messageHwnd != hwnd)
                    {
                        _iconAdded = false;
                        _notifyIconVersion4 = false;
                        shouldRollbackDelete = true;
                    }
                    else
                    {
                        _iconAdded = true;
                    }
                }

                if (shouldRollbackDelete)
                {
                    Win32Native.NOTIFYICONDATAW deleteNid = CreateNotifyIconData(hwnd, IntPtr.Zero, 0);
                    Win32Native.Shell_NotifyIconW(Win32Native.NIM_DELETE, ref deleteNid);
                }
                else if (!alreadyAdded)
                {
                    // Switch notification icon to NOTIFYICON_VERSION_4 immediately after NIM_ADD
                    // (including after TaskbarCreated re-registration when explorer.exe restarts).
                    nid.uFlags = 0;
                    nid.uTimeoutOrVersion = Win32Native.NOTIFYICON_VERSION_4;
                    bool version4Applied = Win32Native.Shell_NotifyIconW(Win32Native.NIM_SETVERSION, ref nid);
                    lock (_sync)
                    {
                        if (!_disposed && _iconAdded && _messageHwnd == hwnd)
                            _notifyIconVersion4 = version4Applied;
                    }
                }
            }
        }
        catch
        {
            // Ignore shell notification failures in headless or non-interactive Windows sessions.
        }
    }

    private void HideOnOwnerThread()
    {
        RemoveNotifyIconIfAdded();
    }

    private void RemoveNotifyIconIfAdded()
    {
        IntPtr hwnd;
        bool wasAdded;
        lock (_sync)
        {
            hwnd = _messageHwnd;
            wasAdded = _iconAdded;
            _iconAdded = false;
            _notifyIconVersion4 = false;
        }

        if (!wasAdded || hwnd == IntPtr.Zero)
            return;

        try
        {
            Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(hwnd, IntPtr.Zero, 0);
            Win32Native.Shell_NotifyIconW(Win32Native.NIM_DELETE, ref nid);
        }
        catch
        {
            // Ignore shell teardown errors.
        }
    }

    private void DisposeNativeResourcesOnOwnerThread()
    {
        RemoveNotifyIconIfAdded();

        try
        {
            IntPtr hwnd = GetMessageHwnd();
            if (hwnd != IntPtr.Zero)
            {
                if (Win32Native.DestroyWindow(hwnd) || !Win32Native.IsWindow(hwnd))
                {
                    ClearDestroyedWindowState(hwnd);
                }
                else
                {
                    // DestroyWindow failed (e.g. thread affinity mismatch); ask the owning thread
                    // to destroy the HWND via WM_CLOSE so WM_NCDESTROY removes LiveWndProcs cleanly.
                    Win32Native.PostMessageW(hwnd, Win32Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
            }
        }
        catch
        {
            // Ignore window teardown errors during shutdown.
        }

        DestroyOwnedIcon();
    }

    private void DisposeNativeResourcesFallbackOffThread()
    {
        // Off-thread teardown when cross-thread dispatch did not run:
        // 1. Guarded Shell_NotifyIconW(NIM_DELETE) is safe to invoke off-thread.
        // 2. Win32 DestroyWindow fails across threads, so post WM_CLOSE to _messageHwnd
        //    so the owning UI thread destroys the message window and removes its LiveWndProcs
        //    entry on WM_NCDESTROY instead of permanently leaking both.
        RemoveNotifyIconIfAdded();

        IntPtr hwnd = GetMessageHwnd();
        if (hwnd != IntPtr.Zero)
        {
            try
            {
                if (!Win32Native.IsWindow(hwnd))
                {
                    ClearDestroyedWindowState(hwnd);
                }
                else
                {
                    Win32Native.PostMessageW(hwnd, Win32Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch
            {
                // Ignore window teardown errors during shutdown.
            }
        }

        DestroyOwnedIcon();
    }

    private void ApplyCurrentIconOnOwnerThread()
    {
        if (_disposed)
            return;

        uint targetDpi = QueryTargetTrayDpi();
        IntPtr newHandle = ResolveDesiredIconHandle(targetDpi, out bool ownsNewHandle);
        ReplaceIconHandleOnOwnerThread(newHandle, ownsNewHandle, targetDpi);
    }

    private void RefreshIconIfDpiChangedOnOwnerThread()
    {
        if (_disposed || !PlatformInfo.IsWindows)
            return;

        uint currentDpi = QueryTargetTrayDpi();
        lock (_sync)
        {
            if (_disposed || (_iconHandle != IntPtr.Zero && _appliedIconDpi == currentDpi))
                return;
        }

        IntPtr newHandle = ResolveDesiredIconHandle(currentDpi, out bool ownsNewHandle);
        ReplaceIconHandleOnOwnerThread(newHandle, ownsNewHandle, currentDpi);
    }

    private void EnsureIconHandleOnOwnerThread()
    {
        uint targetDpi = QueryTargetTrayDpi();
        bool needsRefresh = false;
        lock (_sync)
        {
            if (_disposed)
                return;

            if (_iconHandle != IntPtr.Zero)
            {
                if (_appliedIconDpi == targetDpi)
                    return;

                needsRefresh = true;
            }
        }

        IntPtr handle = ResolveDesiredIconHandle(targetDpi, out bool ownsHandle);
        if (needsRefresh)
        {
            ReplaceIconHandleOnOwnerThread(handle, ownsHandle, targetDpi);
            return;
        }

        bool discardNew = false;
        lock (_sync)
        {
            if (_disposed || _iconHandle != IntPtr.Zero)
            {
                discardNew = true;
            }
            else
            {
                _iconHandle = handle;
                _ownsIconHandle = ownsHandle;
                _appliedIconDpi = targetDpi;
            }
        }

        if (discardNew && ownsHandle && handle != IntPtr.Zero)
        {
            try
            {
                Win32Native.DestroyIcon(handle);
            }
            catch
            {
                // Ignore icon teardown errors.
            }
        }
    }

    private uint QueryTargetTrayDpi()
    {
        if (!PlatformInfo.IsWindows)
            return 96u;

        // 1. Prefer the exact monitor hosting the Windows notification area (main taskbar).
        try
        {
            var abd = new Win32Native.APPBARDATA
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.APPBARDATA>()
            };
            if (Win32Native.SHAppBarMessage(Win32Native.ABM_GETTASKBARPOS, ref abd) != UIntPtr.Zero &&
                abd.rc.Width > 0 &&
                abd.rc.Height > 0)
            {
                var taskbarCenter = new Win32Native.POINT
                {
                    X = abd.rc.Left + abd.rc.Width / 2,
                    Y = abd.rc.Top + abd.rc.Height / 2
                };
                IntPtr taskbarMonitor = Win32Native.MonitorFromPoint(
                    taskbarCenter,
                    Win32Native.MONITOR_DEFAULTTONEAREST);
                uint taskbarDpi = Win32Native.TryGetDpiForMonitor(taskbarMonitor);
                if (taskbarDpi >= 72u && taskbarDpi <= 960u)
                    return taskbarDpi;
            }
        }
        catch
        {
            // Fall through to primary monitor / owner window / system DPI queries.
        }

        // 2. Query primary monitor DPI via MonitorFromPoint((0, 0)) + TryGetDpiForMonitor.
        try
        {
            IntPtr primaryMonitor = Win32Native.MonitorFromPoint(
                new Win32Native.POINT { X = 0, Y = 0 },
                Win32Native.MONITOR_DEFAULTTONEAREST);
            uint primaryDpi = Win32Native.TryGetDpiForMonitor(primaryMonitor);
            if (primaryDpi >= 72u && primaryDpi <= 960u)
                return primaryDpi;
        }
        catch
        {
            // Fall through to owner window / system DPI queries.
        }

        // 3. Query owner window monitor DPI if an owner HWND exists.
        if (_ownerWindowHandle != IntPtr.Zero && Win32Native.IsWindow(_ownerWindowHandle))
        {
            try
            {
                IntPtr ownerMonitor = Win32Native.MonitorFromWindow(
                    _ownerWindowHandle,
                    Win32Native.MONITOR_DEFAULTTONEAREST);
                uint ownerDpi = Win32Native.TryGetDpiForMonitor(ownerMonitor);
                if (ownerDpi >= 72u && ownerDpi <= 960u)
                    return ownerDpi;
            }
            catch
            {
                // Fall through to GetDpiForSystem.
            }
        }

        // 4. Windows 10 1607+ system DPI.
        try
        {
            uint systemDpi = GetDpiForSystem();
            if (systemDpi >= 72u && systemDpi <= 960u)
                return systemDpi;
        }
        catch
        {
            // Pre-Windows 10 1607 or headless session.
        }

        // 5. GDI LOGPIXELSX fallback via QueryDpiScaleForWindow(IntPtr.Zero).
        float fallbackScale = Win32Native.QueryDpiScaleForWindow(IntPtr.Zero);
        if (IsFinite(fallbackScale) && fallbackScale > 0f)
        {
            uint gdiDpi = (uint)Math.Round(fallbackScale * 96f);
            if (gdiDpi >= 72u && gdiDpi <= 960u)
                return gdiDpi;
        }

        return 96u;
    }

    private static (int Width, int Height) ResolveTrayIconPixelSize(uint dpi)
    {
        uint safeDpi = dpi >= 72u && dpi <= 960u ? dpi : 96u;
        int fallbackPx = MathHelper.Clamp((int)Math.Round(16.0 * safeDpi / 96.0), 16, 256);
        int iconW = Win32Native.TryGetSystemMetricsForDpi(Win32Native.SM_CXSMICON, safeDpi, fallbackPx);
        int iconH = Win32Native.TryGetSystemMetricsForDpi(Win32Native.SM_CYSMICON, safeDpi, fallbackPx);
        return (MathHelper.Clamp(iconW, 16, 256), MathHelper.Clamp(iconH, 16, 256));
    }

    private IntPtr ResolveDesiredIconHandle(uint targetDpi, out bool ownsHandle)
    {
        ownsHandle = false;

        MacImageSource? customSource;
        string? customPath;
        lock (_sync)
        {
            customSource = _customIconSource;
            customPath = _customIconFilePath;
        }

        (int iconW, int iconH) = ResolveTrayIconPixelSize(targetDpi);

        if (customSource != null)
        {
            IntPtr hIcon = TryCreateHIconFromImageSource(customSource, iconW, iconH);
            if (hIcon != IntPtr.Zero)
            {
                ownsHandle = true;
                return hIcon;
            }
        }

        if (!string.IsNullOrEmpty(customPath))
        {
            IntPtr hIcon = TryCreateHIconFromFile(customPath!, iconW, iconH);
            if (hIcon != IntPtr.Zero)
            {
                ownsHandle = true;
                return hIcon;
            }
        }

        if (_ownerWindowHandle != IntPtr.Zero && Win32Native.IsWindow(_ownerWindowHandle))
        {
            try
            {
                IntPtr ownerIcon = Win32Native.SendMessageW(
                    _ownerWindowHandle,
                    WmGetIcon,
                    new IntPtr(Win32Native.ICON_SMALL),
                    IntPtr.Zero);
                if (ownerIcon == IntPtr.Zero)
                {
                    ownerIcon = Win32Native.SendMessageW(
                        _ownerWindowHandle,
                        WmGetIcon,
                        new IntPtr(Win32Native.ICON_BIG),
                        IntPtr.Zero);
                }

                if (ownerIcon != IntPtr.Zero)
                {
                    ownsHandle = false;
                    return ownerIcon;
                }
            }
            catch
            {
                // Fall back to default application icon.
            }
        }

        ownsHandle = false;
        return Win32Native.LoadIconW(IntPtr.Zero, new IntPtr(Win32Native.IDI_APPLICATION));
    }

    private void ReplaceIconHandleOnOwnerThread(IntPtr newHandle, bool ownsNewHandle, uint appliedDpi)
    {
        IntPtr oldHandle = IntPtr.Zero;
        bool oldOwns = false;
        IntPtr hwnd = IntPtr.Zero;
        bool iconAdded = false;
        bool discardNew = false;

        lock (_sync)
        {
            if (_disposed)
            {
                discardNew = true;
            }
            else
            {
                oldHandle = _iconHandle;
                oldOwns = _ownsIconHandle;
                _iconHandle = newHandle;
                _ownsIconHandle = ownsNewHandle;
                _appliedIconDpi = appliedDpi;
                hwnd = _messageHwnd;
                iconAdded = _iconAdded;
            }
        }

        if (discardNew)
        {
            if (ownsNewHandle && newHandle != IntPtr.Zero)
            {
                try
                {
                    Win32Native.DestroyIcon(newHandle);
                }
                catch
                {
                    // Ignore icon teardown errors.
                }
            }

            return;
        }

        if (iconAdded && hwnd != IntPtr.Zero && newHandle != IntPtr.Zero)
        {
            try
            {
                Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(hwnd, newHandle, Win32Native.NIF_ICON);
                Win32Native.Shell_NotifyIconW(Win32Native.NIM_MODIFY, ref nid);
            }
            catch
            {
                // Ignore shell icon update errors.
            }
        }

        if (oldOwns && oldHandle != IntPtr.Zero && oldHandle != newHandle)
        {
            try
            {
                Win32Native.DestroyIcon(oldHandle);
            }
            catch
            {
                // Ignore icon teardown errors.
            }
        }
    }

    private void DestroyOwnedIcon()
    {
        IntPtr handle;
        bool owns;
        lock (_sync)
        {
            handle = _iconHandle;
            owns = _ownsIconHandle;
            _iconHandle = IntPtr.Zero;
            _ownsIconHandle = false;
            _appliedIconDpi = 0u;
        }

        if (owns && handle != IntPtr.Zero)
        {
            try
            {
                Win32Native.DestroyIcon(handle);
            }
            catch
            {
                // Ignore icon teardown errors.
            }
        }
    }

    private static IntPtr TryCreateHIconFromFile(string path, int width, int height)
    {
        try
        {
            if (!File.Exists(path))
                return IntPtr.Zero;

            if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            {
                IntPtr loaded = LoadImageW(IntPtr.Zero, path, ImageIcon, width, height, LrLoadFromFile);
                if (loaded == IntPtr.Zero)
                    loaded = LoadImageW(IntPtr.Zero, path, ImageIcon, 0, 0, LrLoadFromFile | LrDefaultSize);
                if (loaded != IntPtr.Zero)
                    return loaded;
            }

            MacImageSource image = MacImageSource.FromFile(path);
            return TryCreateHIconFromImageSource(image, width, height);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static IntPtr TryCreateHIconFromImageSource(MacImageSource icon, int width, int height)
    {
        try
        {
            using SKBitmap? decoded = DecodeIconBitmap(icon);
            if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0)
                return IntPtr.Zero;

            return CreateHIconFromBitmap(decoded, width, height);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static SKBitmap? DecodeIconBitmap(MacImageSource icon)
    {
        if (icon.IsRawBgra && icon.BgraPixels != null && icon.PixelWidth > 0 && icon.PixelHeight > 0)
        {
            var info = new SKImageInfo(icon.PixelWidth, icon.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            var bitmap = new SKBitmap(info);
            IntPtr dstPtr = bitmap.GetPixels();
            if (dstPtr == IntPtr.Zero)
            {
                bitmap.Dispose();
                return null;
            }

            int expectedBytes = Math.Min(icon.BgraPixels.Length, info.BytesSize);
            if (expectedBytes > 0)
                Marshal.Copy(icon.BgraPixels, 0, dstPtr, expectedBytes);
            return bitmap;
        }

        if (icon.IsEncoded && icon.EncodedBytes != null && icon.EncodedBytes.Length > 0)
            return SKBitmap.Decode(icon.EncodedBytes);

        return null;
    }

    private static unsafe IntPtr CreateHIconFromBitmap(SKBitmap source, int width, int height)
    {
        if (source == null || source.Width <= 0 || source.Height <= 0 || width <= 0 || height <= 0)
            return IntPtr.Zero;

        // Skia can only rasterize into Premul/Opaque targets (drawing into an Unpremul bitmap produces a blank canvas).
        var premulInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(premulInfo);
        if (surface == null)
            return IntPtr.Zero;

        using (SKImage? sourceImage = SKImage.FromBitmap(source))
        {
            if (sourceImage == null)
                return IntPtr.Zero;

            float scale = Math.Min((float)width / source.Width, (float)height / source.Height);
            float destW = Math.Max(1f, source.Width * scale);
            float destH = Math.Max(1f, source.Height * scale);
            float destX = (width - destW) * 0.5f;
            float destY = (height - destH) * 0.5f;

            SKCanvas canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(
                sourceImage,
                new SKRect(destX, destY, destX + destW, destY + destH),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            canvas.Flush();
        }

        surface.Flush();

        IntPtr hColor = IntPtr.Zero;
        IntPtr hMask = IntPtr.Zero;

        try
        {
            int rowBytes = checked(width * 4);
            var bmi = new Win32Native.BITMAPINFO
            {
                bmiHeader = new Win32Native.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<Win32Native.BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Native.BI_RGB,
                    biSizeImage = unchecked((uint)(rowBytes * height))
                }
            };

            hColor = Win32Native.CreateDIBSection(
                IntPtr.Zero,
                ref bmi,
                Win32Native.DIB_RGB_COLORS,
                out IntPtr dibBits,
                IntPtr.Zero,
                0);

            if (hColor == IntPtr.Zero || dibBits == IntPtr.Zero)
                return IntPtr.Zero;

            // Convert scaled Premul pixels to straight (Unpremul) 32bpp BGRA directly into the DIB section
            // expected by Windows CreateIconIndirect, falling back to Premul if conversion is unavailable.
            var unpremulInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            if (!surface.ReadPixels(unpremulInfo, dibBits, rowBytes, 0, 0) &&
                !surface.ReadPixels(premulInfo, dibBits, rowBytes, 0, 0))
            {
                return IntPtr.Zero;
            }

            // Provide a strictly zero-initialized 1bpp AND mask (16-bit word-aligned scanlines per Win32 CreateBitmap)
            // instead of IntPtr.Zero so uninitialized kernel memory never punches holes in the tray icon.
            int maskStrideBytes = ((width + 15) / 16) * 2;
            byte[] maskBytes = new byte[checked(maskStrideBytes * height)];
            fixed (byte* maskPtr = maskBytes)
            {
                hMask = Win32Native.CreateBitmap(width, height, 1, 1, (IntPtr)maskPtr);
            }

            if (hMask == IntPtr.Zero)
                return IntPtr.Zero;

            var iconInfo = new Win32Native.ICONINFO
            {
                fIcon = true,
                xHotspot = 0,
                yHotspot = 0,
                hbmMask = hMask,
                hbmColor = hColor
            };

            return Win32Native.CreateIconIndirect(ref iconInfo);
        }
        finally
        {
            if (hColor != IntPtr.Zero)
                Win32Native.DeleteObject(hColor);
            if (hMask != IntPtr.Zero)
                Win32Native.DeleteObject(hMask);
        }
    }

    private static MacTrayMenuItem[] CloneMenuItems(IReadOnlyList<MacTrayMenuItem>? menuItems)
    {
        if (menuItems == null || menuItems.Count == 0)
            return Array.Empty<MacTrayMenuItem>();

        var copy = new MacTrayMenuItem[menuItems.Count];
        for (int i = 0; i < menuItems.Count; i++)
            copy[i] = menuItems[i];
        return copy;
    }

    private void CopyMenuItemsLocked(IReadOnlyList<MacTrayMenuItem>? menuItems)
    {
        _menuItems.Clear();
        if (menuItems == null)
            return;

        for (int i = 0; i < menuItems.Count; i++)
            _menuItems.Add(menuItems[i]);
    }

    private static bool EnsureSharedWindowClassRegistered(out IntPtr hInstance)
    {
        hInstance = Win32Native.GetModuleHandleW(null);
        lock (SharedClassLock)
        {
            if (s_sharedClassRegistered && s_sharedClassInstance == hInstance)
                return true;

            var wndClass = new Win32Native.WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<Win32Native.WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate<Win32Native.WndProcDelegate>(SharedWndProc),
                hInstance = hInstance,
                lpszClassName = SharedWindowClassName
            };

            ushort atom = Win32Native.RegisterClassExW(ref wndClass);
            if (atom == 0 && Marshal.GetLastWin32Error() != ErrorClassAlreadyExists)
                return false;

            s_sharedClassInstance = hInstance;
            s_sharedClassRegistered = true;
            return true;
        }
    }

    private static IntPtr SharedTrayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (LiveWndProcs.TryGetValue(hWnd, out Win32Native.WndProcDelegate? instanceWndProc))
            return instanceWndProc(hWnd, msg, wParam, lParam);

        return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private bool EnsureMessageWindow()
    {
        lock (_sync)
        {
            if (_disposed)
                return false;

            if (_messageHwnd != IntPtr.Zero)
                return true;
        }

        if (_wmTaskbarCreated == 0)
            _wmTaskbarCreated = Win32Native.RegisterWindowMessageW("TaskbarCreated");

        if (!EnsureSharedWindowClassRegistered(out IntPtr hInstance))
            return false;

        // Create a hidden top-level WS_POPUP window (0x0, never shown, NOT HWND_MESSAGE)
        // so Windows delivers broadcast messages like "TaskbarCreated" when explorer.exe restarts.
        IntPtr hwnd = Win32Native.CreateWindowExW(
            Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_NOACTIVATE,
            SharedWindowClassName,
            string.Empty,
            Win32Native.WS_POPUP,
            0,
            0,
            0,
            0,
            IntPtr.Zero,
            IntPtr.Zero,
            hInstance,
            IntPtr.Zero);

        if (hwnd == IntPtr.Zero)
            return false;

        uint threadId = GetCurrentThreadId();
        Win32Native.WndProcDelegate instanceProc = TrayWndProc;
        bool disposedDuringCreate = false;

        lock (_sync)
        {
            if (_disposed || _messageHwnd != IntPtr.Zero)
            {
                disposedDuringCreate = true;
            }
            else
            {
                LiveWndProcs[hwnd] = instanceProc;
                _messageHwnd = hwnd;
                _windowThreadId = threadId;
            }
        }

        if (disposedDuringCreate)
        {
            Win32Native.DestroyWindow(hwnd);
            return false;
        }

        return true;
    }

    private Win32Native.NOTIFYICONDATAW CreateNotifyIconData(IntPtr hwnd, IntPtr iconHandle, uint flags)
    {
        return new Win32Native.NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Native.NOTIFYICONDATAW>(),
            hWnd = hwnd,
            uID = _iconId,
            uFlags = flags,
            uCallbackMessage = Win32Native.WM_MACUI_TRAY,
            hIcon = iconHandle,
            szTip = string.Empty,
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };
    }

    private IntPtr TrayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WmTrayInvoke)
        {
            DrainPendingActions();
            return IntPtr.Zero;
        }

        if (msg == Win32Native.WM_CLOSE)
        {
            if (_disposed)
            {
                RemoveNotifyIconIfAdded();
                DestroyOwnedIcon();
                if (!Win32Native.DestroyWindow(hWnd) && !Win32Native.IsWindow(hWnd))
                    ClearDestroyedWindowState(hWnd);
                return IntPtr.Zero;
            }
        }

        if (_wmTaskbarCreated != 0 && msg == _wmTaskbarCreated)
        {
            bool shouldReAdd = false;
            lock (_sync)
            {
                if (!_disposed && _isVisible)
                {
                    // explorer.exe restarted and recreated the notification area; force NIM_ADD + NIM_SETVERSION.
                    _iconAdded = false;
                    _notifyIconVersion4 = false;
                    shouldReAdd = true;
                }
            }

            if (shouldReAdd)
                AddOrUpdateNotifyIconOnOwnerThread();

            return IntPtr.Zero;
        }

        if (msg == Win32Native.WM_DPICHANGED || msg == Win32Native.WM_DISPLAYCHANGE)
        {
            if (!_disposed && _isVisible)
                RefreshIconIfDpiChangedOnOwnerThread();
        }

        if (msg == Win32Native.WM_MACUI_TRAY)
        {
            uint notification = unchecked((uint)(lParam.ToInt64() & 0xFFFF));
            bool isVersion4;
            lock (_sync)
                isVersion4 = _notifyIconVersion4;

            switch (notification)
            {
                case Win32Native.NIN_SELECT:
                case Win32Native.NIN_KEYSELECT:
                    Clicked?.Invoke();
                    return IntPtr.Zero;

                case Win32Native.WM_LBUTTONUP:
                    // In NOTIFYICON_VERSION_4, Windows Shell sends NIN_SELECT immediately after
                    // WM_LBUTTONUP on single-click (and suppresses NIN_SELECT on double-click release).
                    // Only fire Clicked here under pre-v4 fallback to prevent double invocation.
                    if (!isVersion4)
                        Clicked?.Invoke();
                    return IntPtr.Zero;

                case Win32Native.WM_LBUTTONDBLCLK:
                    DoubleClicked?.Invoke();
                    return IntPtr.Zero;

                case Win32Native.WM_CONTEXTMENU:
                    ShowNativeContextMenu(ResolveContextMenuAnchorPoint(wParam, isVersion4));
                    return IntPtr.Zero;

                case Win32Native.WM_RBUTTONUP:
                    // In NOTIFYICON_VERSION_4, Windows Shell follows WM_RBUTTONUP with WM_CONTEXTMENU
                    // (including keyboard Shift+F10 / Apps key with accurate icon anchor coordinates).
                    // Only open here under pre-v4 fallback so the menu never opens twice.
                    if (!isVersion4)
                        ShowNativeContextMenu(ResolveContextMenuAnchorPoint(wParam, isVersion4: false));
                    return IntPtr.Zero;
            }
        }

        if (msg == WmNcDestroy)
        {
            IntPtr result = Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
            ClearDestroyedWindowState(hWnd);
            return result;
        }

        return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    /// <summary>
    /// Computes a clamped top-left screen-pixel origin for a tray context menu of size
    /// <paramref name="estimatedMenuPx"/> anchored near <paramref name="cursorPx"/> so the menu
    /// stays strictly inside <paramref name="monitorWorkAreaPx"/> without clipping off taskbar
    /// or monitor edges.
    /// </summary>
    public static MacPoint ComputeClampedTrayMenuPoint(
        MacPoint cursorPx,
        MacRect monitorWorkAreaPx,
        MacSize estimatedMenuPx)
    {
        float cursorX = IsFinite(cursorPx.X) ? cursorPx.X : 0f;
        float cursorY = IsFinite(cursorPx.Y) ? cursorPx.Y : 0f;

        if (!IsFinite(monitorWorkAreaPx.X) || !IsFinite(monitorWorkAreaPx.Y) ||
            !IsFinite(monitorWorkAreaPx.Width) || !IsFinite(monitorWorkAreaPx.Height) ||
            monitorWorkAreaPx.Width <= 0f || monitorWorkAreaPx.Height <= 0f)
        {
            return new MacPoint(cursorX, cursorY);
        }

        float menuW = IsFinite(estimatedMenuPx.Width) && estimatedMenuPx.Width > 0f ? estimatedMenuPx.Width : 0f;
        float menuH = IsFinite(estimatedMenuPx.Height) && estimatedMenuPx.Height > 0f ? estimatedMenuPx.Height : 0f;

        float minX = monitorWorkAreaPx.Left;
        float maxX = Math.Max(minX, monitorWorkAreaPx.Right - menuW);
        float clampedX = MathHelper.Clamp(cursorX, minX, maxX);

        float minY = monitorWorkAreaPx.Top;
        float maxY = Math.Max(minY, monitorWorkAreaPx.Bottom - menuH);
        float clampedY = MathHelper.Clamp(cursorY, minY, maxY);

        return new MacPoint(clampedX, clampedY);
    }

    private static MacPoint? ResolveContextMenuAnchorPoint(IntPtr wParam, bool isVersion4)
    {
        if (isVersion4 && wParam != IntPtr.Zero)
        {
            int x = Win32Native.SignedLowWord(wParam);
            int y = Win32Native.SignedHighWord(wParam);
            return new MacPoint(x, y);
        }

        return null;
    }

    private static bool TryResolveContextMenuAnchor(MacPoint? preferredAnchorPx, out MacPoint anchorPx)
    {
        if (preferredAnchorPx.HasValue &&
            IsFinite(preferredAnchorPx.Value.X) &&
            IsFinite(preferredAnchorPx.Value.Y))
        {
            anchorPx = preferredAnchorPx.Value;
            return true;
        }

        if (Win32Native.GetCursorPos(out Win32Native.POINT pt))
        {
            anchorPx = new MacPoint(pt.X, pt.Y);
            return true;
        }

        anchorPx = MacPoint.Zero;
        return false;
    }

    private static MacRect QueryMonitorWorkAreaAtPoint(MacPoint anchorPx, out uint monitorDpi)
    {
        monitorDpi = 96u;
        try
        {
            var pt = new Win32Native.POINT
            {
                X = (int)Math.Round(anchorPx.X),
                Y = (int)Math.Round(anchorPx.Y)
            };
            IntPtr hMonitor = Win32Native.MonitorFromPoint(pt, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (hMonitor != IntPtr.Zero)
            {
                uint dpi = Win32Native.TryGetDpiForMonitor(hMonitor);
                if (dpi >= 72u && dpi <= 960u)
                    monitorDpi = dpi;

                var info = new Win32Native.MONITORINFO
                {
                    cbSize = (uint)Marshal.SizeOf<Win32Native.MONITORINFO>()
                };
                if (Win32Native.GetMonitorInfoW(hMonitor, ref info) &&
                    info.rcWork.Width > 0 &&
                    info.rcWork.Height > 0)
                {
                    return new MacRect(
                        info.rcWork.Left,
                        info.rcWork.Top,
                        info.rcWork.Width,
                        info.rcWork.Height);
                }
            }

            int screenW = Win32Native.GetSystemMetrics(Win32Native.SM_CXSCREEN);
            int screenH = Win32Native.GetSystemMetrics(Win32Native.SM_CYSCREEN);
            if (screenW > 0 && screenH > 0)
                return new MacRect(0f, 0f, screenW, screenH);
        }
        catch
        {
            // Fall through to empty work area so ComputeClampedTrayMenuPoint preserves anchorPx.
        }

        return MacRect.Empty;
    }

    private static MacSize EstimateNativeMenuSize(MacTrayMenuItem[] items, float dpiScale)
    {
        float safeScale = IsFinite(dpiScale) && dpiScale > 0f ? MathHelper.Clamp(dpiScale, 0.75f, 4f) : 1f;
        float maxWidthDip = 140f;
        float heightDip = 8f;

        for (int i = 0; i < items.Length; i++)
        {
            MacTrayMenuItem item = items[i];
            if (item.IsSeparator)
            {
                heightDip += 9f;
            }
            else
            {
                heightDip += 24f;
                int titleLen = string.IsNullOrEmpty(item.Title) ? 0 : item.Title.Length;
                float itemWidthDip = MathHelper.Clamp(56f + titleLen * 8f, 140f, 420f);
                if (itemWidthDip > maxWidthDip)
                    maxWidthDip = itemWidthDip;
            }
        }

        return new MacSize(maxWidthDip * safeScale, heightDip * safeScale);
    }

    private void ShowNativeContextMenu(MacPoint? preferredAnchorPx = null)
    {
        IntPtr hwnd = GetMessageHwnd();
        if (_disposed || hwnd == IntPtr.Zero || _contextMenuOpen)
            return;

        MacTrayMenuItem[] snapshot;
        lock (_sync)
        {
            if (_menuItems.Count == 0)
                return;
            snapshot = _menuItems.ToArray();
        }

        if (!TryResolveContextMenuAnchor(preferredAnchorPx, out MacPoint anchorPx))
            return;

        IntPtr hMenu = Win32Native.CreatePopupMenu();
        if (hMenu == IntPtr.Zero)
            return;

        int selectedCommand = 0;
        _contextMenuOpen = true;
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

            MacRect workAreaPx = QueryMonitorWorkAreaAtPoint(anchorPx, out uint monitorDpi);
            float dpiScale = monitorDpi >= 72u && monitorDpi <= 960u ? monitorDpi / 96f : 1f;
            MacSize estimatedMenuPx = EstimateNativeMenuSize(snapshot, dpiScale);
            MacPoint clampedTopLeft = ComputeClampedTrayMenuPoint(anchorPx, workAreaPx, estimatedMenuPx);

            bool nearBottomTaskbar =
                !workAreaPx.IsEmpty &&
                anchorPx.Y + estimatedMenuPx.Height > workAreaPx.Bottom;

            uint trackFlags =
                Win32Native.TPM_RIGHTBUTTON |
                Win32Native.TPM_LEFTALIGN |
                Win32Native.TPM_RETURNCMD |
                Win32Native.TPM_NONOTIFY;

            int trackX = (int)Math.Round(clampedTopLeft.X);
            int trackY;
            if (nearBottomTaskbar)
            {
                trackFlags |= Win32Native.TPM_BOTTOMALIGN;
                float clampedBottomY = MathHelper.Clamp(
                    clampedTopLeft.Y + estimatedMenuPx.Height,
                    workAreaPx.Top,
                    workAreaPx.Bottom);
                trackY = (int)Math.Round(clampedBottomY);
            }
            else
            {
                trackY = (int)Math.Round(clampedTopLeft.Y);
            }

            // Per MSDN TrackPopupMenuEx remarks for notification-area icons:
            // call SetForegroundWindow before tracking and post WM_NULL afterwards
            // so outside clicks dismiss reliably and subsequent invocations succeed.
            Win32Native.SetForegroundWindow(hwnd);
            selectedCommand = Win32Native.TrackPopupMenuEx(
                hMenu,
                trackFlags,
                trackX,
                trackY,
                hwnd,
                IntPtr.Zero);
            Win32Native.PostMessageW(hwnd, WmNull, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            _contextMenuOpen = false;
            Win32Native.DestroyMenu(hMenu);
        }

        if (selectedCommand > 0 && selectedCommand <= snapshot.Length)
        {
            MacTrayMenuItem chosen = snapshot[selectedCommand - 1];
            if (!chosen.IsSeparator && chosen.IsEnabled)
                chosen.OnClick?.Invoke();
        }
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value!.Length <= maxLength ? value : value.Substring(0, maxLength);
    }
}

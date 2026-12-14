using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows system tray (notification area) backend built on <c>Shell_NotifyIconW</c>,
/// a hidden top-level <c>WS_POPUP</c> callback window (receiving <c>TaskbarCreated</c> broadcasts),
/// custom <c>HICON</c> conversion, UI-thread affinity marshaling, and native Win32 popup context menus.
/// </summary>
public sealed class Win32TrayIcon : IMacTrayIconBackend
{
    private const int MaxTipLength = 127;
    private const int MaxInfoLength = 255;
    private const int MaxInfoTitleLength = 63;
    private const uint WmNcDestroy = 0x0082;
    private const uint WmGetIcon = 0x007F;
    private const uint WmTrayInvoke = Win32Native.WM_APP + 0x44;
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

    [DllImport(Win32Native.User32, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string lpString);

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
    private MacImageSource? _customIconSource;
    private string? _customIconFilePath;
    private string _tooltip = string.Empty;
    private long _menuVersion;
    private bool _iconAdded;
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
                Win32Native.NOTIFYICONDATAW nid = CreateNotifyIconData(hwnd, iconHandle, Win32Native.NIF_TIP);
                nid.szTip = Truncate(currentTip, MaxTipLength);
                Win32Native.Shell_NotifyIconW(Win32Native.NIM_MODIFY, ref nid);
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
                Win32Native.NIF_MESSAGE | Win32Native.NIF_ICON | Win32Native.NIF_TIP);
            nid.szTip = Truncate(currentTip, MaxTipLength);

            uint message = alreadyAdded ? Win32Native.NIM_MODIFY : Win32Native.NIM_ADD;
            if (Win32Native.Shell_NotifyIconW(message, ref nid))
            {
                bool shouldRollbackDelete = false;
                lock (_sync)
                {
                    if (_disposed || _messageHwnd != hwnd)
                    {
                        _iconAdded = false;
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

        IntPtr newHandle = ResolveDesiredIconHandle(out bool ownsNewHandle);
        ReplaceIconHandleOnOwnerThread(newHandle, ownsNewHandle);
    }

    private void EnsureIconHandleOnOwnerThread()
    {
        lock (_sync)
        {
            if (_disposed || _iconHandle != IntPtr.Zero)
                return;
        }

        IntPtr handle = ResolveDesiredIconHandle(out bool ownsHandle);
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

    private IntPtr ResolveDesiredIconHandle(out bool ownsHandle)
    {
        ownsHandle = false;

        MacImageSource? customSource;
        string? customPath;
        lock (_sync)
        {
            customSource = _customIconSource;
            customPath = _customIconFilePath;
        }

        int iconW = Math.Max(16, Win32Native.GetSystemMetrics(Win32Native.SM_CXSMICON));
        int iconH = Math.Max(16, Win32Native.GetSystemMetrics(Win32Native.SM_CYSMICON));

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

    private void ReplaceIconHandleOnOwnerThread(IntPtr newHandle, bool ownsNewHandle)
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
            int expectedBytes = Math.Min(icon.BgraPixels.Length, info.BytesSize);
            if (expectedBytes > 0)
                Marshal.Copy(icon.BgraPixels, 0, bitmap.GetPixels(), expectedBytes);
            return bitmap;
        }

        if (icon.IsEncoded && icon.EncodedBytes != null && icon.EncodedBytes.Length > 0)
            return SKBitmap.Decode(icon.EncodedBytes);

        return null;
    }

    private static unsafe IntPtr CreateHIconFromBitmap(SKBitmap source, int width, int height)
    {
        // Skia can only rasterize into Premul/Opaque targets (drawing into an Unpremul bitmap produces a blank canvas).
        var premulInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(premulInfo);
        if (surface == null)
            return IntPtr.Zero;

        using (SKImage sourceImage = SKImage.FromBitmap(source))
        {
            SKCanvas canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(
                sourceImage,
                new SKRect(0f, 0f, width, height),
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
            _wmTaskbarCreated = RegisterWindowMessageW("TaskbarCreated");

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
                    // explorer.exe restarted and recreated the notification area; force NIM_ADD.
                    _iconAdded = false;
                    shouldReAdd = true;
                }
            }

            if (shouldReAdd)
                AddOrUpdateNotifyIconOnOwnerThread();

            return IntPtr.Zero;
        }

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

        if (msg == WmNcDestroy)
        {
            IntPtr result = Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
            ClearDestroyedWindowState(hWnd);
            return result;
        }

        return Win32Native.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void ShowNativeContextMenu()
    {
        IntPtr hwnd = GetMessageHwnd();
        if (_disposed || hwnd == IntPtr.Zero)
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
                Win32Native.SetForegroundWindow(hwnd);
                selectedCommand = Win32Native.TrackPopupMenuEx(
                    hMenu,
                    Win32Native.TPM_LEFTALIGN | Win32Native.TPM_BOTTOMALIGN |
                    Win32Native.TPM_RIGHTBUTTON | Win32Native.TPM_RETURNCMD | Win32Native.TPM_NONOTIFY,
                    pt.X,
                    pt.Y,
                    hwnd,
                    IntPtr.Zero);
                Win32Native.PostMessageW(hwnd, 0, IntPtr.Zero, IntPtr.Zero);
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

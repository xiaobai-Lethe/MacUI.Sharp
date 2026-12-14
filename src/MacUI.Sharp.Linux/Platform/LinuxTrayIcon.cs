using System.Diagnostics;
using System.Globalization;
using System.IO;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Identifies the active or detected Linux desktop system tray protocol backend.
/// </summary>
public enum LinuxTrayBackendKind
{
    /// <summary>No native Linux system tray host is currently available or active.</summary>
    None = 0,

    /// <summary>Freedesktop / KDE D-Bus <c>org.kde.StatusNotifierItem</c> with <c>com.canonical.dbusmenu</c>.</summary>
    StatusNotifierItem = 1,

    /// <summary>Legacy X11 <c>_NET_SYSTEM_TRAY_S{n}</c> XEmbed system tray.</summary>
    XEmbed = 2
}

/// <summary>
/// Native Linux desktop system tray / notification area adapter implementing <see cref="IMacTrayIconBackend"/>.
/// Prefers the modern Freedesktop/KDE D-Bus <c>org.kde.StatusNotifierItem</c> (SNI) protocol with
/// <c>com.canonical.dbusmenu</c> menus via dynamic <c>libdbus-1.so.3</c> P/Invokes (supporting both native
/// Wayland and X11 desktops such as KDE Plasma, GNOME AppIndicator, Waybar, XFCE, and LXQt), automatically
/// falls back to X11 <c>_NET_SYSTEM_TRAY_S{n}</c> XEmbed (Skia + <c>XPutImage</c> icon &amp; context menu),
/// forwards desktop notifications to <c>notify-send</c>, and honestly reports <see cref="IsSupported"/> as
/// <see langword="true"/> only when either <c>org.kde.StatusNotifierWatcher</c> is owned on the session D-Bus
/// or an X11 <c>_NET_SYSTEM_TRAY_S{n}</c> selection owner is present.
/// </summary>
public sealed class LinuxTrayIcon : IMacTrayIconBackend
{
    private const string LibC = "libc";
    private const int DefaultIconSize = 24;
    private const int SniHiDpiIconSize = 48;
    private const int MinIconSize = 16;
    private const int MaxIconSize = 64;
    private const int SystemTrayRequestDock = 0;
    private const int XEmbedVersion = 0;
    private const int XEmbedMapped = 1;
    private const ulong CWOverrideRedirect = 1UL << 9;
    private const long DoubleClickMaxDelayMs = 400;
    private const int TrayPollIntervalMs = 50;
    private const int DbusDispatchTimeoutMs = 100;
    private const int DbusRegisterTimeoutMs = 1500;
    private const int SupportProbeCacheMs = 2000;

    // D-Bus StatusNotifierItem & DBusMenu protocol identifiers
    private const string DefaultSniObjectPath = "/StatusNotifierItem";
    private const string DefaultDbusMenuObjectPath = "/MenuBar";
    private const string SniWatcherServiceName = "org.kde.StatusNotifierWatcher";
    private const string SniWatcherObjectPath = "/StatusNotifierWatcher";
    private const string SniWatcherInterfaceName = "org.kde.StatusNotifierWatcher";
    private const string SniInterfaceName = "org.kde.StatusNotifierItem";
    private const string DbusMenuInterfaceName = "com.canonical.dbusmenu";
    private const string DbusPropertiesInterfaceName = "org.freedesktop.DBus.Properties";
    private const string DbusIntrospectableInterfaceName = "org.freedesktop.DBus.Introspectable";
    private const string DbusPeerInterfaceName = "org.freedesktop.DBus.Peer";
    private const string DbusDaemonInterfaceName = "org.freedesktop.DBus";
    private const string DbusErrorUnknownProperty = "org.freedesktop.DBus.Error.UnknownProperty";
    private const string DbusErrorPropertyReadOnly = "org.freedesktop.DBus.Error.PropertyReadOnly";
    private const string DbusErrorInvalidArgs = "org.freedesktop.DBus.Error.InvalidArgs";
    private const string WatcherOwnerChangedMatchRule =
        "type='signal',sender='org.freedesktop.DBus',interface='org.freedesktop.DBus',member='NameOwnerChanged',arg0='org.kde.StatusNotifierWatcher'";

    // libdbus-1 constants (dbus-shared.h / dbus-protocol.h)
    private const int DBusBusSession = 0;
    private const int DBusHandlerResultHandled = 0;
    private const int DBusHandlerResultNotYetHandled = 1;
    private const int DBusMessageTypeMethodCall = 1;
    private const int DBusMessageTypeError = 3;
    private const int DBusMessageTypeSignal = 4;
    private const uint DBusNameFlagDoNotQueue = 0x4u;
    private const int DBusRequestNameReplyPrimaryOwner = 1;
    private const int DBusRequestNameReplyAlreadyOwner = 4;

    private const int DBusTypeByte = 'y';
    private const int DBusTypeBoolean = 'b';
    private const int DBusTypeInt32 = 'i';
    private const int DBusTypeUInt32 = 'u';
    private const int DBusTypeString = 's';
    private const int DBusTypeObjectPath = 'o';
    private const int DBusTypeArray = 'a';
    private const int DBusTypeVariant = 'v';
    private const int DBusTypeStruct = 'r';
    private const int DBusTypeDictEntry = 'e';

    private const string SniIntrospectionXml =
        "<!DOCTYPE node PUBLIC \"-//freedesktop//DTD D-BUS Object Introspection 1.0//EN\" " +
        "\"http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd\">\n" +
        "<node>\n" +
        "  <interface name=\"org.kde.StatusNotifierItem\">\n" +
        "    <property name=\"Category\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"Id\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"Title\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"Status\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"WindowId\" type=\"u\" access=\"read\"/>\n" +
        "    <property name=\"IconName\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"IconPixmap\" type=\"a(iiay)\" access=\"read\"/>\n" +
        "    <property name=\"OverlayIconName\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"OverlayIconPixmap\" type=\"a(iiay)\" access=\"read\"/>\n" +
        "    <property name=\"AttentionIconName\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"AttentionIconPixmap\" type=\"a(iiay)\" access=\"read\"/>\n" +
        "    <property name=\"AttentionMovieName\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"ToolTip\" type=\"(sa(iiay)ss)\" access=\"read\"/>\n" +
        "    <property name=\"ItemIsMenu\" type=\"b\" access=\"read\"/>\n" +
        "    <property name=\"Menu\" type=\"o\" access=\"read\"/>\n" +
        "    <property name=\"IconThemePath\" type=\"s\" access=\"read\"/>\n" +
        "    <method name=\"ContextMenu\">\n" +
        "      <arg name=\"x\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"y\" type=\"i\" direction=\"in\"/>\n" +
        "    </method>\n" +
        "    <method name=\"Activate\">\n" +
        "      <arg name=\"x\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"y\" type=\"i\" direction=\"in\"/>\n" +
        "    </method>\n" +
        "    <method name=\"SecondaryActivate\">\n" +
        "      <arg name=\"x\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"y\" type=\"i\" direction=\"in\"/>\n" +
        "    </method>\n" +
        "    <method name=\"Scroll\">\n" +
        "      <arg name=\"delta\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"orientation\" type=\"s\" direction=\"in\"/>\n" +
        "    </method>\n" +
        "    <signal name=\"NewTitle\"/>\n" +
        "    <signal name=\"NewIcon\"/>\n" +
        "    <signal name=\"NewAttentionIcon\"/>\n" +
        "    <signal name=\"NewOverlayIcon\"/>\n" +
        "    <signal name=\"NewToolTip\"/>\n" +
        "    <signal name=\"NewStatus\">\n" +
        "      <arg name=\"status\" type=\"s\"/>\n" +
        "    </signal>\n" +
        "  </interface>\n" +
        "  <interface name=\"org.freedesktop.DBus.Properties\">\n" +
        "    <method name=\"Get\">\n" +
        "      <arg name=\"interface\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"property\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"value\" type=\"v\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <method name=\"GetAll\">\n" +
        "      <arg name=\"interface\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"properties\" type=\"a{sv}\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <method name=\"Set\">\n" +
        "      <arg name=\"interface\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"property\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"value\" type=\"v\" direction=\"in\"/>\n" +
        "    </method>\n" +
        "  </interface>\n" +
        "  <interface name=\"org.freedesktop.DBus.Introspectable\">\n" +
        "    <method name=\"Introspect\">\n" +
        "      <arg name=\"xml\" type=\"s\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "  </interface>\n" +
        "</node>\n";

    private const string DbusMenuIntrospectionXml =
        "<!DOCTYPE node PUBLIC \"-//freedesktop//DTD D-BUS Object Introspection 1.0//EN\" " +
        "\"http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd\">\n" +
        "<node>\n" +
        "  <interface name=\"com.canonical.dbusmenu\">\n" +
        "    <property name=\"Version\" type=\"u\" access=\"read\"/>\n" +
        "    <property name=\"TextDirection\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"Status\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"IconThemePath\" type=\"as\" access=\"read\"/>\n" +
        "    <method name=\"GetLayout\">\n" +
        "      <arg name=\"parentId\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"recursionDepth\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"propertyNames\" type=\"as\" direction=\"in\"/>\n" +
        "      <arg name=\"revision\" type=\"u\" direction=\"out\"/>\n" +
        "      <arg name=\"layout\" type=\"(ia{sv}av)\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <method name=\"GetGroupProperties\">\n" +
        "      <arg name=\"ids\" type=\"ai\" direction=\"in\"/>\n" +
        "      <arg name=\"propertyNames\" type=\"as\" direction=\"in\"/>\n" +
        "      <arg name=\"properties\" type=\"a(ia{sv})\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <method name=\"GetProperty\">\n" +
        "      <arg name=\"id\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"name\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"value\" type=\"v\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <method name=\"Event\">\n" +
        "      <arg name=\"id\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"eventId\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"data\" type=\"v\" direction=\"in\"/>\n" +
        "      <arg name=\"timestamp\" type=\"u\" direction=\"in\"/>\n" +
        "    </method>\n" +
        "    <method name=\"EventGroup\">\n" +
        "      <arg name=\"events\" type=\"a(isvu)\" direction=\"in\"/>\n" +
        "      <arg name=\"idErrors\" type=\"ai\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <method name=\"AboutToShow\">\n" +
        "      <arg name=\"id\" type=\"i\" direction=\"in\"/>\n" +
        "      <arg name=\"needUpdate\" type=\"b\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <method name=\"AboutToShowGroup\">\n" +
        "      <arg name=\"ids\" type=\"ai\" direction=\"in\"/>\n" +
        "      <arg name=\"updatesNeeded\" type=\"ai\" direction=\"out\"/>\n" +
        "      <arg name=\"idErrors\" type=\"ai\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <signal name=\"ItemsPropertiesUpdated\">\n" +
        "      <arg name=\"updatedProps\" type=\"a(ia{sv})\"/>\n" +
        "      <arg name=\"removedProps\" type=\"a(ias)\"/>\n" +
        "    </signal>\n" +
        "    <signal name=\"LayoutUpdated\">\n" +
        "      <arg name=\"revision\" type=\"u\"/>\n" +
        "      <arg name=\"parent\" type=\"i\"/>\n" +
        "    </signal>\n" +
        "    <signal name=\"ItemActivationRequested\">\n" +
        "      <arg name=\"id\" type=\"i\"/>\n" +
        "      <arg name=\"timestamp\" type=\"u\"/>\n" +
        "    </signal>\n" +
        "  </interface>\n" +
        "  <interface name=\"org.freedesktop.DBus.Properties\">\n" +
        "    <method name=\"Get\">\n" +
        "      <arg name=\"interface\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"property\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"value\" type=\"v\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "    <method name=\"GetAll\">\n" +
        "      <arg name=\"interface\" type=\"s\" direction=\"in\"/>\n" +
        "      <arg name=\"properties\" type=\"a{sv}\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "  </interface>\n" +
        "  <interface name=\"org.freedesktop.DBus.Introspectable\">\n" +
        "    <method name=\"Introspect\">\n" +
        "      <arg name=\"xml\" type=\"s\" direction=\"out\"/>\n" +
        "    </method>\n" +
        "  </interface>\n" +
        "</node>\n";

    [DllImport(LibC, EntryPoint = "poll", SetLastError = true)]
    private static unsafe extern int PollNative(X11Native.PollFd* fds, UIntPtr nfds, int timeout);

    [DllImport(X11Native.LibX11, EntryPoint = "XRaiseWindow")]
    private static extern int XRaiseWindow(IntPtr display, IntPtr window);

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DBusHandleMessageDelegate(IntPtr connection, IntPtr message, IntPtr userData);
#endif

    private static readonly object s_probeSync = new();
    private static int s_nextInstanceId;
    private static bool s_notifySendProbed;
    private static string? s_notifySendPath;
    private static long s_supportCacheTimestampTicks;
    private static LinuxTrayBackendKind s_supportCacheBackend;
    private static bool s_supportCacheInitialized;
    private static volatile bool s_pollUnavailable;
    private static volatile bool s_dbusUnavailable;
    private static volatile bool s_dbusThreadsInitialized;

    private readonly object _sync = new();
    private readonly IntPtr _ownerWindowHandle;
    private readonly int _instanceId;
    private readonly string _sniItemId;
    private readonly string _sniObjectPath;
    private readonly string _dbusMenuObjectPath;
    private readonly List<MacTrayMenuItem> _menuItems = new();

    private string _tooltip = string.Empty;
    private MacImageSource? _icon;
    private bool _isVisible;
    private bool _disposed;
    private int _activeBackend;
    private int _menuRevision = 1;
    private volatile bool _isDocked;
    private volatile bool _stopRequested;
    private volatile bool _tooltipDirty;
    private volatile bool _iconDirty;
    private volatile bool _menuDirty;
    private volatile bool _sniReRegisterPending;
    private volatile SniPixmapFrame[]? _cachedSniIconFrames;
    private Thread? _trayThread;
    private int _trayThreadManagedId;

    public LinuxTrayIcon(IntPtr ownerWindowHandle = default)
    {
        _ownerWindowHandle = ownerWindowHandle;
        _instanceId = Interlocked.Increment(ref s_nextInstanceId);
        int pid = GetCurrentProcessId();
        _sniItemId = string.Format(CultureInfo.InvariantCulture, "macui-sharp-{0}-{1}", pid, _instanceId);
        _sniObjectPath = BuildSniObjectPath(_instanceId);
        _dbusMenuObjectPath = BuildDbusMenuObjectPath(_instanceId);
    }

    // -------------------------------------------------------------------------
    // Pure Testable SNI Encoding & Backend Selection Helpers (Windows & Linux)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Converts Skia/MacUI premultiplied BGRA8888 (<c>B, G, R, A</c>) pixel bytes into the big-endian
    /// network-byte-order ARGB32 (<c>A, R, G, B</c>) pixel buffer required by Freedesktop/KDE
    /// <c>org.kde.StatusNotifierItem</c> <c>IconPixmap</c> (<c>(iiay)</c>) properties.
    /// </summary>
    public static byte[] EncodeBgraToSniArgb32NetworkOrder(byte[] bgraPixels, int width, int height)
    {
        if (bgraPixels == null || width <= 0 || height <= 0)
            return Array.Empty<byte>();

        long expectedByteCountLong = (long)width * (long)height * 4L;
        if (expectedByteCountLong <= 0L || expectedByteCountLong > int.MaxValue)
            return Array.Empty<byte>();

        int expectedByteCount = (int)expectedByteCountLong;
        if (bgraPixels.Length < expectedByteCount)
            return Array.Empty<byte>();

        byte[] argb = new byte[expectedByteCount];
        for (int i = 0; i < expectedByteCount; i += 4)
        {
            argb[i] = bgraPixels[i + 3];     // A
            argb[i + 1] = bgraPixels[i + 2]; // R
            argb[i + 2] = bgraPixels[i + 1]; // G
            argb[i + 3] = bgraPixels[i];     // B
        }

        return argb;
    }

    /// <summary>
    /// Builds the D-Bus object path for a <c>org.kde.StatusNotifierItem</c> tray icon instance.
    /// Returns the canonical <c>/StatusNotifierItem</c> path for primary instances (<paramref name="instanceId"/> &lt;= 1)
    /// and <c>/org/macuisharp/StatusNotifierItem/{id}</c> for secondary instances.
    /// </summary>
    public static string BuildSniObjectPath(int instanceId)
    {
        return instanceId <= 1
            ? DefaultSniObjectPath
            : string.Format(CultureInfo.InvariantCulture, "/org/macuisharp/StatusNotifierItem/{0}", instanceId);
    }

    /// <summary>
    /// Builds the canonical D-Bus object path (<c>/MenuBar</c>) for the <c>com.canonical.dbusmenu</c>
    /// menu associated with a Linux tray icon instance.
    /// </summary>
    public static string BuildDbusMenuObjectPath(int instanceId)
    {
        _ = instanceId;
        return DefaultDbusMenuObjectPath;
    }

    /// <summary>
    /// Selects the highest-priority Linux system tray backend given live availability signals for
    /// D-Bus <c>org.kde.StatusNotifierWatcher</c> and X11 <c>_NET_SYSTEM_TRAY_S{n}</c> XEmbed.
    /// Prefers <see cref="LinuxTrayBackendKind.StatusNotifierItem"/> over <see cref="LinuxTrayBackendKind.XEmbed"/>,
    /// returning <see cref="LinuxTrayBackendKind.None"/> when neither host is available.
    /// </summary>
    public static LinuxTrayBackendKind DetectAvailableTrayBackend(bool hasDbusWatcher, bool hasXEmbedTrayOwner)
    {
        if (hasDbusWatcher)
            return LinuxTrayBackendKind.StatusNotifierItem;

        if (hasXEmbedTrayOwner)
            return LinuxTrayBackendKind.XEmbed;

        return LinuxTrayBackendKind.None;
    }

    // -------------------------------------------------------------------------
    // Public IMacTrayIconBackend Surface
    // -------------------------------------------------------------------------

    /// <summary>
    /// Dynamically detects whether a real Linux system tray host is available in the current session:
    /// either <c>org.kde.StatusNotifierWatcher</c> on the D-Bus session bus (KDE Plasma, GNOME AppIndicator,
    /// Waybar, XFCE, LXQt on Wayland or X11) or an active X11 <c>_NET_SYSTEM_TRAY_S{n}</c> XEmbed selection owner.
    /// Honestly returns <see langword="false"/> on Windows, headless CI, or desktops without a tray host.
    /// </summary>
    public bool IsSupported
    {
        get
        {
            if (_disposed || !PlatformInfo.IsLinux)
                return false;

            if (_isDocked && ActiveBackend != LinuxTrayBackendKind.None)
                return true;

            return ProbeAvailableTrayBackend() != LinuxTrayBackendKind.None;
        }
    }

    /// <summary>
    /// Gets the currently active native Linux tray backend (<see cref="LinuxTrayBackendKind.StatusNotifierItem"/>,
    /// <see cref="LinuxTrayBackendKind.XEmbed"/>, or <see cref="LinuxTrayBackendKind.None"/>).
    /// </summary>
    public LinuxTrayBackendKind ActiveBackend
    {
        get => (LinuxTrayBackendKind)Volatile.Read(ref _activeBackend);
        private set => Volatile.Write(ref _activeBackend, (int)value);
    }

    public bool IsVisible => _isVisible && !_disposed;

    /// <summary>
    /// Gets a value indicating whether the tray icon is actively registered with a D-Bus
    /// <c>StatusNotifierWatcher</c> or docked into an X11 <c>_NET_SYSTEM_TRAY</c> XEmbed host.
    /// </summary>
    public bool IsDocked => _isDocked && !_disposed;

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

    /// <summary>
    /// Gets or sets the optional custom icon rendered for the Linux tray icon.
    /// When <see langword="null"/>, a built-in MacUI badge is painted.
    /// </summary>
    public MacImageSource? Icon
    {
        get
        {
            lock (_sync)
                return _icon;
        }
        set => SetIcon(value);
    }

    public string? LastNotificationTitle { get; private set; }

    public string? LastNotificationMessage { get; private set; }

    public bool IsNotifySendAvailable => PlatformInfo.IsLinux && !string.IsNullOrEmpty(ResolveNotifySendPath());

    public event Action? Clicked;
    public event Action? DoubleClicked;

    public void SetIcon(MacImageSource? icon)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _icon = icon;
            _cachedSniIconFrames = null;
            _iconDirty = true;
        }
    }

    public void Show(string tooltip, IReadOnlyList<MacTrayMenuItem> menuItems)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _tooltip = tooltip ?? string.Empty;
            CopyMenuItemsLocked(menuItems);
            _isVisible = true;
            _tooltipDirty = true;
            _iconDirty = true;
            _menuDirty = true;

            bool canRunLinuxTray = PlatformInfo.IsLinux &&
                                   (HasDbusSessionCandidate() || HasX11Display());
            if (canRunLinuxTray && _trayThread == null)
            {
                _stopRequested = false;
                var thread = new Thread(RunLinuxTrayThread)
                {
                    IsBackground = true,
                    Name = "MacUI.LinuxTrayIcon"
                };
                _trayThread = thread;
                thread.Start();
            }
        }
    }

    public void UpdateTooltip(string tooltip)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _tooltip = tooltip ?? string.Empty;
            _tooltipDirty = true;
        }
    }

    public void UpdateMenu(IReadOnlyList<MacTrayMenuItem> menuItems)
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            CopyMenuItemsLocked(menuItems);
            _menuDirty = true;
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
        Thread? threadToJoin;
        lock (_sync)
        {
            _isVisible = false;
            _stopRequested = true;
            threadToJoin = _trayThread;
            _trayThread = null;
        }

        if (threadToJoin != null && Environment.CurrentManagedThreadId != _trayThreadManagedId)
        {
            try { threadToJoin.Join(500); } catch { }
        }

        _isDocked = false;
        ActiveBackend = LinuxTrayBackendKind.None;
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
            _icon = null;
            _cachedSniIconFrames = null;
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

    // -------------------------------------------------------------------------
    // Unified Background Tray Thread: D-Bus SNI Primary + X11 XEmbed Fallback
    // -------------------------------------------------------------------------

    private void RunLinuxTrayThread()
    {
        _trayThreadManagedId = Environment.CurrentManagedThreadId;

        try
        {
            bool shouldTryXEmbedFallback = true;

            if (HasDbusSessionCandidate() && HasActiveDbusStatusNotifierWatcher())
            {
                bool sniRanSuccessfully = RunDbusStatusNotifierLoop();
                shouldTryXEmbedFallback = !sniRanSuccessfully;
            }

            if (shouldTryXEmbedFallback && !_stopRequested && !_disposed && HasX11Display())
            {
                RunX11TrayLoop();
            }
        }
        catch
        {
            // Never crash background tray thread on disconnected/minimal Linux sessions.
        }
        finally
        {
            _isDocked = false;
            ActiveBackend = LinuxTrayBackendKind.None;

            lock (_sync)
            {
                if (ReferenceEquals(_trayThread, Thread.CurrentThread))
                    _trayThread = null;
            }
        }
    }

    // -------------------------------------------------------------------------
    // D-Bus StatusNotifierItem (SNI) + com.canonical.dbusmenu Backend
    // -------------------------------------------------------------------------

    private unsafe bool RunDbusStatusNotifierLoop()
    {
        if (!PlatformInfo.IsLinux || s_dbusUnavailable)
            return false;

        EnsureDbusThreadsInitialized();
        if (s_dbusUnavailable)
            return false;

        IntPtr connection = IntPtr.Zero;
        GCHandle selfHandle = default;
#if !NET8_0_OR_GREATER
        GCHandle objectDelegateHandle = default;
        GCHandle filterDelegateHandle = default;
#endif
        IntPtr filterFnPtr = IntPtr.Zero;
        bool filterAdded = false;
        bool defaultSniPathRegistered = false;
        bool customSniPathRegistered = false;
        bool menuPathRegistered = false;
        string? acquiredBusName = null;
        bool busNameOwned = false;
        bool enteredActiveLoop = false;

        try
        {
            DBusError err = default;
            DBusNative.dbus_error_init(ref err);
            try
            {
                connection = DBusNative.dbus_bus_get_private(DBusBusSession, ref err);
                if (connection == IntPtr.Zero || DBusNative.dbus_error_is_set(ref err) != 0)
                    return false;
            }
            finally
            {
                DBusNative.dbus_error_free(ref err);
            }

            // Never allow libdbus to call _exit(1) if the session bus restarts or disconnects.
            DBusNative.dbus_connection_set_exit_on_disconnect(connection, 0);

            if (!CheckDbusNameHasOwner(connection, SniWatcherServiceName))
                return false;

            string candidateBusName = string.Format(
                CultureInfo.InvariantCulture,
                "org.kde.StatusNotifierItem-{0}-{1}",
                GetCurrentProcessId(),
                _instanceId);

            if (TryRequestDbusWellKnownName(connection, candidateBusName))
            {
                acquiredBusName = candidateBusName;
                busNameOwned = true;
            }
            else
            {
                IntPtr uniqueNamePtr = DBusNative.dbus_bus_get_unique_name(connection);
                acquiredBusName = PtrToUtf8String(uniqueNamePtr);
                if (string.IsNullOrEmpty(acquiredBusName))
                    return false;
            }

            selfHandle = GCHandle.Alloc(this);
            IntPtr selfPtr = GCHandle.ToIntPtr(selfHandle);

            IntPtr objectMsgFnPtr;
#if NET8_0_OR_GREATER
            objectMsgFnPtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&NativeDbusObjectMessageHandler;
            filterFnPtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&NativeDbusFilterHandler;
#else
            DBusHandleMessageDelegate objectDelegate = HandleDbusObjectMessageNative;
            DBusHandleMessageDelegate filterDelegate = HandleDbusFilterMessageNative;
            objectDelegateHandle = GCHandle.Alloc(objectDelegate);
            filterDelegateHandle = GCHandle.Alloc(filterDelegate);
            objectMsgFnPtr = Marshal.GetFunctionPointerForDelegate(objectDelegate);
            filterFnPtr = Marshal.GetFunctionPointerForDelegate(filterDelegate);
#endif

            var vtable = new DBusObjectPathVTable
            {
                UnregisterFunction = IntPtr.Zero,
                MessageFunction = objectMsgFnPtr,
                Pad1 = IntPtr.Zero,
                Pad2 = IntPtr.Zero,
                Pad3 = IntPtr.Zero,
                Pad4 = IntPtr.Zero
            };

            defaultSniPathRegistered = RegisterDbusObjectPath(connection, DefaultSniObjectPath, ref vtable, selfPtr);
            if (!defaultSniPathRegistered)
                return false;

            if (!string.Equals(_sniObjectPath, DefaultSniObjectPath, StringComparison.Ordinal))
            {
                customSniPathRegistered = RegisterDbusObjectPath(connection, _sniObjectPath, ref vtable, selfPtr);
            }

            menuPathRegistered = RegisterDbusObjectPath(connection, _dbusMenuObjectPath, ref vtable, selfPtr);
            if (!menuPathRegistered)
                return false;

            if (DBusNative.dbus_connection_add_filter(connection, filterFnPtr, selfPtr, IntPtr.Zero) != 0)
            {
                filterAdded = true;
                AddDbusMatchRule(connection, WatcherOwnerChangedMatchRule);
            }

            // Pre-build initial icon frames before registering so watcher GetAll("IconPixmap") replies immediately.
            _cachedSniIconFrames = RenderSniIconFrames();
            _iconDirty = false;
            _tooltipDirty = false;
            _menuDirty = false;
            _sniReRegisterPending = false;

            if (!RegisterWithStatusNotifierWatcher(connection, acquiredBusName, () => _stopRequested || _disposed))
                return false;

            ActiveBackend = LinuxTrayBackendKind.StatusNotifierItem;
            _isDocked = true;
            enteredActiveLoop = true;

            while (!_stopRequested && !_disposed)
            {
                int stillConnected = DBusNative.dbus_connection_read_write_dispatch(connection, DbusDispatchTimeoutMs);
                if (stillConnected == 0)
                    break;

                if (_stopRequested || _disposed)
                    break;

                bool needsFlush = false;

                if (_sniReRegisterPending)
                {
                    _sniReRegisterPending = false;
                    if (RegisterWithStatusNotifierWatcher(connection, acquiredBusName, () => _stopRequested || _disposed))
                        needsFlush = true;
                }

                if (_iconDirty)
                {
                    _iconDirty = false;
                    _cachedSniIconFrames = RenderSniIconFrames();
                    if (EmitSniEmptySignal(connection, DefaultSniObjectPath, "NewIcon"))
                        needsFlush = true;
                    if (customSniPathRegistered && EmitSniEmptySignal(connection, _sniObjectPath, "NewIcon"))
                        needsFlush = true;
                }

                if (_tooltipDirty)
                {
                    _tooltipDirty = false;
                    if (EmitSniEmptySignal(connection, DefaultSniObjectPath, "NewTitle"))
                        needsFlush = true;
                    if (EmitSniEmptySignal(connection, DefaultSniObjectPath, "NewToolTip"))
                        needsFlush = true;
                    if (customSniPathRegistered)
                    {
                        if (EmitSniEmptySignal(connection, _sniObjectPath, "NewTitle"))
                            needsFlush = true;
                        if (EmitSniEmptySignal(connection, _sniObjectPath, "NewToolTip"))
                            needsFlush = true;
                    }
                }

                if (_menuDirty)
                {
                    _menuDirty = false;
                    uint revision = unchecked((uint)Interlocked.Increment(ref _menuRevision));
                    if (EmitDbusMenuLayoutUpdatedSignal(connection, _dbusMenuObjectPath, revision, 0))
                        needsFlush = true;
                }

                if (needsFlush)
                    DBusNative.dbus_connection_flush(connection);
            }

            return enteredActiveLoop;
        }
        catch (DllNotFoundException)
        {
            s_dbusUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_dbusUnavailable = true;
            return false;
        }
        catch
        {
            return enteredActiveLoop;
        }
        finally
        {
            _isDocked = false;
            ActiveBackend = LinuxTrayBackendKind.None;

            if (connection != IntPtr.Zero)
            {
                if (menuPathRegistered)
                    try { UnregisterDbusObjectPath(connection, _dbusMenuObjectPath); } catch { }

                if (customSniPathRegistered)
                    try { UnregisterDbusObjectPath(connection, _sniObjectPath); } catch { }

                if (defaultSniPathRegistered)
                    try { UnregisterDbusObjectPath(connection, DefaultSniObjectPath); } catch { }

                if (filterAdded && filterFnPtr != IntPtr.Zero && selfHandle.IsAllocated)
                    try { DBusNative.dbus_connection_remove_filter(connection, filterFnPtr, GCHandle.ToIntPtr(selfHandle)); } catch { }

                if (busNameOwned && !string.IsNullOrEmpty(acquiredBusName))
                    try { ReleaseDbusWellKnownName(connection, acquiredBusName!); } catch { }

                try { DBusNative.dbus_connection_close(connection); } catch { }
                try { DBusNative.dbus_connection_unref(connection); } catch { }
            }

            if (selfHandle.IsAllocated)
                selfHandle.Free();

#if !NET8_0_OR_GREATER
            if (objectDelegateHandle.IsAllocated)
                objectDelegateHandle.Free();

            if (filterDelegateHandle.IsAllocated)
                filterDelegateHandle.Free();
#endif
        }
    }

    private unsafe int HandleDbusFilterMessage(IntPtr connection, IntPtr message)
    {
        _ = connection;
        if (message == IntPtr.Zero || _disposed || _stopRequested)
            return DBusHandlerResultNotYetHandled;

        if (DBusNative.dbus_message_get_type(message) != DBusMessageTypeSignal)
            return DBusHandlerResultNotYetHandled;

        string iface = PtrToUtf8String(DBusNative.dbus_message_get_interface(message));
        string member = PtrToUtf8String(DBusNative.dbus_message_get_member(message));
        if (!string.Equals(iface, DbusDaemonInterfaceName, StringComparison.Ordinal) ||
            !string.Equals(member, "NameOwnerChanged", StringComparison.Ordinal))
        {
            return DBusHandlerResultNotYetHandled;
        }

        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0 &&
            TryReadDbusString(ref iter, out string serviceName) &&
            string.Equals(serviceName, SniWatcherServiceName, StringComparison.Ordinal) &&
            DBusNative.dbus_message_iter_next(ref iter) != 0 &&
            TryReadDbusString(ref iter, out _) &&
            DBusNative.dbus_message_iter_next(ref iter) != 0 &&
            TryReadDbusString(ref iter, out string newOwner) &&
            !string.IsNullOrEmpty(newOwner))
        {
            _sniReRegisterPending = true;
        }

        return DBusHandlerResultNotYetHandled;
    }

    private unsafe int HandleDbusObjectMessage(IntPtr connection, IntPtr message)
    {
        if (connection == IntPtr.Zero || message == IntPtr.Zero || _disposed)
            return DBusHandlerResultNotYetHandled;

        if (DBusNative.dbus_message_get_type(message) != DBusMessageTypeMethodCall)
            return DBusHandlerResultNotYetHandled;

        string path = PtrToUtf8String(DBusNative.dbus_message_get_path(message));
        string iface = PtrToUtf8String(DBusNative.dbus_message_get_interface(message));
        string member = PtrToUtf8String(DBusNative.dbus_message_get_member(message));

        if (string.Equals(path, _dbusMenuObjectPath, StringComparison.Ordinal))
            return HandleDbusMenuMethodCall(connection, message, iface, member);

        if (string.Equals(path, DefaultSniObjectPath, StringComparison.Ordinal) ||
            string.Equals(path, _sniObjectPath, StringComparison.Ordinal))
        {
            return HandleSniMethodCall(connection, message, iface, member);
        }

        return DBusHandlerResultNotYetHandled;
    }

    private unsafe int HandleSniMethodCall(IntPtr connection, IntPtr message, string iface, string member)
    {
        bool noIface = string.IsNullOrEmpty(iface);

        // org.freedesktop.DBus.Introspectable
        if ((noIface || string.Equals(iface, DbusIntrospectableInterfaceName, StringComparison.Ordinal)) &&
            string.Equals(member, "Introspect", StringComparison.Ordinal))
        {
            SendDbusStringReply(connection, message, SniIntrospectionXml);
            return DBusHandlerResultHandled;
        }

        // org.freedesktop.DBus.Peer
        if (string.Equals(iface, DbusPeerInterfaceName, StringComparison.Ordinal) &&
            string.Equals(member, "Ping", StringComparison.Ordinal))
        {
            SendDbusEmptyReply(connection, message);
            return DBusHandlerResultHandled;
        }

        // org.freedesktop.DBus.Properties
        if (noIface || string.Equals(iface, DbusPropertiesInterfaceName, StringComparison.Ordinal))
        {
            if (string.Equals(member, "Get", StringComparison.Ordinal))
            {
                HandleSniPropertyGet(connection, message);
                return DBusHandlerResultHandled;
            }

            if (string.Equals(member, "GetAll", StringComparison.Ordinal))
            {
                HandleSniPropertyGetAll(connection, message);
                return DBusHandlerResultHandled;
            }

            if (string.Equals(member, "Set", StringComparison.Ordinal))
            {
                SendDbusErrorReply(connection, message, DbusErrorPropertyReadOnly, "StatusNotifierItem properties are read-only.");
                return DBusHandlerResultHandled;
            }
        }

        // org.kde.StatusNotifierItem methods
        if (noIface || string.Equals(iface, SniInterfaceName, StringComparison.Ordinal))
        {
            if (string.Equals(member, "Activate", StringComparison.Ordinal) ||
                string.Equals(member, "SecondaryActivate", StringComparison.Ordinal))
            {
                SendDbusEmptyReply(connection, message);
                DispatchCallbackToUiThread(RaiseClicked);
                return DBusHandlerResultHandled;
            }

            if (string.Equals(member, "ContextMenu", StringComparison.Ordinal) ||
                string.Equals(member, "Scroll", StringComparison.Ordinal) ||
                string.Equals(member, "ProvideXdgActivationToken", StringComparison.Ordinal))
            {
                SendDbusEmptyReply(connection, message);
                return DBusHandlerResultHandled;
            }
        }

        return DBusHandlerResultNotYetHandled;
    }

    private unsafe void HandleSniPropertyGet(IntPtr connection, IntPtr message)
    {
        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) == 0 ||
            !TryReadDbusString(ref iter, out string requestedIface) ||
            DBusNative.dbus_message_iter_next(ref iter) == 0 ||
            !TryReadDbusString(ref iter, out string propertyName))
        {
            SendDbusErrorReply(connection, message, DbusErrorInvalidArgs, "Expected (ss) arguments for Properties.Get.");
            return;
        }

        if (!string.IsNullOrEmpty(requestedIface) &&
            !string.Equals(requestedIface, SniInterfaceName, StringComparison.Ordinal))
        {
            SendDbusErrorReply(connection, message, DbusErrorInvalidArgs, "Unknown interface for StatusNotifierItem.");
            return;
        }

        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);
            if (!TryAppendSniPropertyVariant(ref replyIter, propertyName))
            {
                SendDbusErrorReply(connection, message, DbusErrorUnknownProperty, "Unknown StatusNotifierItem property.");
                return;
            }

            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void HandleSniPropertyGetAll(IntPtr connection, IntPtr message)
    {
        string requestedIface = string.Empty;
        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0)
            TryReadDbusString(ref iter, out requestedIface);

        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);

            if (OpenDbusContainer(ref replyIter, DBusTypeArray, "{sv}", out DBusMessageIter dictIter))
            {
                if (string.IsNullOrEmpty(requestedIface) ||
                    string.Equals(requestedIface, SniInterfaceName, StringComparison.Ordinal))
                {
                    AppendSniPropertyDictEntry(ref dictIter, "Category");
                    AppendSniPropertyDictEntry(ref dictIter, "Id");
                    AppendSniPropertyDictEntry(ref dictIter, "Title");
                    AppendSniPropertyDictEntry(ref dictIter, "Status");
                    AppendSniPropertyDictEntry(ref dictIter, "WindowId");
                    AppendSniPropertyDictEntry(ref dictIter, "IconName");
                    AppendSniPropertyDictEntry(ref dictIter, "IconPixmap");
                    AppendSniPropertyDictEntry(ref dictIter, "OverlayIconName");
                    AppendSniPropertyDictEntry(ref dictIter, "OverlayIconPixmap");
                    AppendSniPropertyDictEntry(ref dictIter, "AttentionIconName");
                    AppendSniPropertyDictEntry(ref dictIter, "AttentionIconPixmap");
                    AppendSniPropertyDictEntry(ref dictIter, "AttentionMovieName");
                    AppendSniPropertyDictEntry(ref dictIter, "ToolTip");
                    AppendSniPropertyDictEntry(ref dictIter, "ItemIsMenu");
                    AppendSniPropertyDictEntry(ref dictIter, "Menu");
                    AppendSniPropertyDictEntry(ref dictIter, "IconThemePath");
                }

                CloseDbusContainer(ref replyIter, ref dictIter);
            }

            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void AppendSniPropertyDictEntry(ref DBusMessageIter dictIter, string propertyName)
    {
        if (!OpenDbusContainer(ref dictIter, DBusTypeDictEntry, null, out DBusMessageIter entryIter))
            return;

        AppendDbusString(ref entryIter, propertyName, DBusTypeString);
        TryAppendSniPropertyVariant(ref entryIter, propertyName);
        CloseDbusContainer(ref dictIter, ref entryIter);
    }

    private unsafe bool TryAppendSniPropertyVariant(ref DBusMessageIter parentIter, string propertyName)
    {
        switch (propertyName)
        {
            case "Category":
                return AppendDbusVariantString(ref parentIter, "ApplicationStatus", DBusTypeString);

            case "Id":
                return AppendDbusVariantString(ref parentIter, _sniItemId, DBusTypeString);

            case "Title":
                return AppendDbusVariantString(ref parentIter, ResolveSniTitle(), DBusTypeString);

            case "Status":
                return AppendDbusVariantString(ref parentIter, "Active", DBusTypeString);

            case "WindowId":
                return AppendDbusVariantUInt32(ref parentIter, unchecked((uint)_ownerWindowHandle.ToInt64()));

            case "IconName":
            case "OverlayIconName":
            case "AttentionIconName":
            case "AttentionMovieName":
            case "IconThemePath":
                return AppendDbusVariantString(ref parentIter, string.Empty, DBusTypeString);

            case "IconPixmap":
            {
                if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, "a(iiay)", out DBusMessageIter varIter))
                    return false;

                SniPixmapFrame[] frames = GetOrBuildSniIconFrames();
                AppendSniIconPixmapArray(ref varIter, frames);
                return CloseDbusContainer(ref parentIter, ref varIter);
            }

            case "OverlayIconPixmap":
            case "AttentionIconPixmap":
            {
                if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, "a(iiay)", out DBusMessageIter varIter))
                    return false;

                AppendSniIconPixmapArray(ref varIter, Array.Empty<SniPixmapFrame>());
                return CloseDbusContainer(ref parentIter, ref varIter);
            }

            case "ToolTip":
            {
                if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, "(sa(iiay)ss)", out DBusMessageIter varIter))
                    return false;

                if (OpenDbusContainer(ref varIter, DBusTypeStruct, null, out DBusMessageIter structIter))
                {
                    AppendDbusString(ref structIter, string.Empty, DBusTypeString);
                    AppendSniIconPixmapArray(ref structIter, Array.Empty<SniPixmapFrame>());
                    AppendDbusString(ref structIter, ResolveSniTitle(), DBusTypeString);
                    AppendDbusString(ref structIter, string.Empty, DBusTypeString);
                    CloseDbusContainer(ref varIter, ref structIter);
                }

                return CloseDbusContainer(ref parentIter, ref varIter);
            }

            case "ItemIsMenu":
                return AppendDbusVariantBoolean(ref parentIter, false);

            case "Menu":
                return AppendDbusVariantString(ref parentIter, _dbusMenuObjectPath, DBusTypeObjectPath);

            default:
                return false;
        }
    }

    private unsafe int HandleDbusMenuMethodCall(IntPtr connection, IntPtr message, string iface, string member)
    {
        bool noIface = string.IsNullOrEmpty(iface);

        // org.freedesktop.DBus.Introspectable
        if ((noIface || string.Equals(iface, DbusIntrospectableInterfaceName, StringComparison.Ordinal)) &&
            string.Equals(member, "Introspect", StringComparison.Ordinal))
        {
            SendDbusStringReply(connection, message, DbusMenuIntrospectionXml);
            return DBusHandlerResultHandled;
        }

        // org.freedesktop.DBus.Peer
        if (string.Equals(iface, DbusPeerInterfaceName, StringComparison.Ordinal) &&
            string.Equals(member, "Ping", StringComparison.Ordinal))
        {
            SendDbusEmptyReply(connection, message);
            return DBusHandlerResultHandled;
        }

        // org.freedesktop.DBus.Properties
        if (noIface || string.Equals(iface, DbusPropertiesInterfaceName, StringComparison.Ordinal))
        {
            if (string.Equals(member, "Get", StringComparison.Ordinal))
            {
                HandleDbusMenuPropertyGet(connection, message);
                return DBusHandlerResultHandled;
            }

            if (string.Equals(member, "GetAll", StringComparison.Ordinal))
            {
                HandleDbusMenuPropertyGetAll(connection, message);
                return DBusHandlerResultHandled;
            }

            if (string.Equals(member, "Set", StringComparison.Ordinal))
            {
                SendDbusErrorReply(connection, message, DbusErrorPropertyReadOnly, "DBusMenu properties are read-only.");
                return DBusHandlerResultHandled;
            }
        }

        // com.canonical.dbusmenu
        if (noIface || string.Equals(iface, DbusMenuInterfaceName, StringComparison.Ordinal))
        {
            switch (member)
            {
                case "GetLayout":
                    HandleDbusMenuGetLayout(connection, message);
                    return DBusHandlerResultHandled;

                case "GetGroupProperties":
                    HandleDbusMenuGetGroupProperties(connection, message);
                    return DBusHandlerResultHandled;

                case "GetProperty":
                    HandleDbusMenuGetProperty(connection, message);
                    return DBusHandlerResultHandled;

                case "Event":
                    HandleDbusMenuEvent(connection, message);
                    return DBusHandlerResultHandled;

                case "EventGroup":
                    HandleDbusMenuEventGroup(connection, message);
                    return DBusHandlerResultHandled;

                case "AboutToShow":
                    HandleDbusMenuAboutToShow(connection, message);
                    return DBusHandlerResultHandled;

                case "AboutToShowGroup":
                    HandleDbusMenuAboutToShowGroup(connection, message);
                    return DBusHandlerResultHandled;
            }
        }

        return DBusHandlerResultNotYetHandled;
    }

    private unsafe void HandleDbusMenuPropertyGet(IntPtr connection, IntPtr message)
    {
        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) == 0 ||
            !TryReadDbusString(ref iter, out string requestedIface) ||
            DBusNative.dbus_message_iter_next(ref iter) == 0 ||
            !TryReadDbusString(ref iter, out string propertyName))
        {
            SendDbusErrorReply(connection, message, DbusErrorInvalidArgs, "Expected (ss) arguments for Properties.Get.");
            return;
        }

        if (!string.IsNullOrEmpty(requestedIface) &&
            !string.Equals(requestedIface, DbusMenuInterfaceName, StringComparison.Ordinal))
        {
            SendDbusErrorReply(connection, message, DbusErrorInvalidArgs, "Unknown interface for DBusMenu.");
            return;
        }

        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);
            if (!TryAppendDbusMenuInterfacePropertyVariant(ref replyIter, propertyName))
            {
                SendDbusErrorReply(connection, message, DbusErrorUnknownProperty, "Unknown DBusMenu property.");
                return;
            }

            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void HandleDbusMenuPropertyGetAll(IntPtr connection, IntPtr message)
    {
        string requestedIface = string.Empty;
        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0)
            TryReadDbusString(ref iter, out requestedIface);

        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);

            if (OpenDbusContainer(ref replyIter, DBusTypeArray, "{sv}", out DBusMessageIter dictIter))
            {
                if (string.IsNullOrEmpty(requestedIface) ||
                    string.Equals(requestedIface, DbusMenuInterfaceName, StringComparison.Ordinal))
                {
                    AppendDbusMenuInterfacePropertyDictEntry(ref dictIter, "Version");
                    AppendDbusMenuInterfacePropertyDictEntry(ref dictIter, "TextDirection");
                    AppendDbusMenuInterfacePropertyDictEntry(ref dictIter, "Status");
                    AppendDbusMenuInterfacePropertyDictEntry(ref dictIter, "IconThemePath");
                }

                CloseDbusContainer(ref replyIter, ref dictIter);
            }

            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void AppendDbusMenuInterfacePropertyDictEntry(ref DBusMessageIter dictIter, string propertyName)
    {
        if (!OpenDbusContainer(ref dictIter, DBusTypeDictEntry, null, out DBusMessageIter entryIter))
            return;

        AppendDbusString(ref entryIter, propertyName, DBusTypeString);
        TryAppendDbusMenuInterfacePropertyVariant(ref entryIter, propertyName);
        CloseDbusContainer(ref dictIter, ref entryIter);
    }

    private static unsafe bool TryAppendDbusMenuInterfacePropertyVariant(ref DBusMessageIter parentIter, string propertyName)
    {
        switch (propertyName)
        {
            case "Version":
                return AppendDbusVariantUInt32(ref parentIter, 3u);

            case "TextDirection":
                return AppendDbusVariantString(ref parentIter, "ltr", DBusTypeString);

            case "Status":
                return AppendDbusVariantString(ref parentIter, "normal", DBusTypeString);

            case "IconThemePath":
            {
                if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, "as", out DBusMessageIter varIter))
                    return false;

                if (OpenDbusContainer(ref varIter, DBusTypeArray, "s", out DBusMessageIter arrIter))
                    CloseDbusContainer(ref varIter, ref arrIter);

                return CloseDbusContainer(ref parentIter, ref varIter);
            }

            default:
                return false;
        }
    }

    private unsafe void HandleDbusMenuGetLayout(IntPtr connection, IntPtr message)
    {
        int parentId = 0;
        int recursionDepth = -1;

        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0)
        {
            TryReadDbusInt32(ref iter, out parentId);
            if (DBusNative.dbus_message_iter_next(ref iter) != 0)
                TryReadDbusInt32(ref iter, out recursionDepth);
        }

        MacTrayMenuItem[] items = SnapshotMenuItems();
        uint revision = unchecked((uint)Volatile.Read(ref _menuRevision));
        bool includeChildren = parentId == 0 && recursionDepth != 0;

        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);
            AppendDbusUInt32(ref replyIter, revision);
            AppendDbusMenuLayoutNode(ref replyIter, parentId, items, includeChildren);
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void HandleDbusMenuGetGroupProperties(IntPtr connection, IntPtr message)
    {
        var requestedIds = new List<int>();
        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0 &&
            DBusNative.dbus_message_iter_get_arg_type(ref iter) == DBusTypeArray)
        {
            DBusMessageIter arrIter = default;
            DBusNative.dbus_message_iter_recurse(ref iter, ref arrIter);
            while (DBusNative.dbus_message_iter_get_arg_type(ref arrIter) == DBusTypeInt32)
            {
                int id = 0;
                DBusNative.dbus_message_iter_get_basic(ref arrIter, &id);
                requestedIds.Add(id);
                DBusNative.dbus_message_iter_next(ref arrIter);
            }
        }

        MacTrayMenuItem[] items = SnapshotMenuItems();
        if (requestedIds.Count == 0)
        {
            requestedIds.Add(0);
            for (int i = 0; i < items.Length; i++)
                requestedIds.Add(i + 1);
        }

        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);

            if (OpenDbusContainer(ref replyIter, DBusTypeArray, "(ia{sv})", out DBusMessageIter arrayIter))
            {
                for (int i = 0; i < requestedIds.Count; i++)
                {
                    int id = requestedIds[i];
                    if (OpenDbusContainer(ref arrayIter, DBusTypeStruct, null, out DBusMessageIter structIter))
                    {
                        AppendDbusInt32(ref structIter, id);
                        AppendDbusMenuNodeProperties(ref structIter, id, items);
                        CloseDbusContainer(ref arrayIter, ref structIter);
                    }
                }

                CloseDbusContainer(ref replyIter, ref arrayIter);
            }

            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void HandleDbusMenuGetProperty(IntPtr connection, IntPtr message)
    {
        int itemId = 0;
        string propName = string.Empty;

        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0)
        {
            TryReadDbusInt32(ref iter, out itemId);
            if (DBusNative.dbus_message_iter_next(ref iter) != 0)
                TryReadDbusString(ref iter, out propName);
        }

        MacTrayMenuItem[] items = SnapshotMenuItems();
        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);
            AppendDbusMenuSingleItemPropertyVariant(ref replyIter, itemId, propName, items);
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void HandleDbusMenuEvent(IntPtr connection, IntPtr message)
    {
        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0 &&
            TryReadDbusInt32(ref iter, out int itemId) &&
            DBusNative.dbus_message_iter_next(ref iter) != 0 &&
            TryReadDbusString(ref iter, out string eventId) &&
            string.Equals(eventId, "clicked", StringComparison.Ordinal))
        {
            InvokeTrayMenuItemById(itemId);
        }

        SendDbusEmptyReply(connection, message);
    }

    private unsafe void HandleDbusMenuEventGroup(IntPtr connection, IntPtr message)
    {
        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0 &&
            DBusNative.dbus_message_iter_get_arg_type(ref iter) == DBusTypeArray)
        {
            DBusMessageIter arrIter = default;
            DBusNative.dbus_message_iter_recurse(ref iter, ref arrIter);
            while (DBusNative.dbus_message_iter_get_arg_type(ref arrIter) == DBusTypeStruct)
            {
                DBusMessageIter structIter = default;
                DBusNative.dbus_message_iter_recurse(ref arrIter, ref structIter);
                if (TryReadDbusInt32(ref structIter, out int itemId) &&
                    DBusNative.dbus_message_iter_next(ref structIter) != 0 &&
                    TryReadDbusString(ref structIter, out string eventId) &&
                    string.Equals(eventId, "clicked", StringComparison.Ordinal))
                {
                    InvokeTrayMenuItemById(itemId);
                }

                DBusNative.dbus_message_iter_next(ref arrIter);
            }
        }

        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);
            if (OpenDbusContainer(ref replyIter, DBusTypeArray, "i", out DBusMessageIter errArrIter))
                CloseDbusContainer(ref replyIter, ref errArrIter);
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void HandleDbusMenuAboutToShow(IntPtr connection, IntPtr message)
    {
        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);
            AppendDbusBoolean(ref replyIter, _menuDirty);
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void HandleDbusMenuAboutToShowGroup(IntPtr connection, IntPtr message)
    {
        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);
            if (OpenDbusContainer(ref replyIter, DBusTypeArray, "i", out DBusMessageIter updatesIter))
                CloseDbusContainer(ref replyIter, ref updatesIter);
            if (OpenDbusContainer(ref replyIter, DBusTypeArray, "i", out DBusMessageIter errorsIter))
                CloseDbusContainer(ref replyIter, ref errorsIter);
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private void InvokeTrayMenuItemById(int itemId)
    {
        int index = itemId - 1;
        MacTrayMenuItem[] items = SnapshotMenuItems();
        if (index < 0 || index >= items.Length)
            return;

        MacTrayMenuItem chosen = items[index];
        if (!chosen.IsSeparator && chosen.IsEnabled && chosen.OnClick != null)
            DispatchCallbackToUiThread(chosen.OnClick);
    }

    private static unsafe void AppendDbusMenuLayoutNode(
        ref DBusMessageIter parentIter,
        int nodeId,
        MacTrayMenuItem[] items,
        bool includeChildren)
    {
        if (!OpenDbusContainer(ref parentIter, DBusTypeStruct, null, out DBusMessageIter nodeIter))
            return;

        AppendDbusInt32(ref nodeIter, nodeId);
        AppendDbusMenuNodeProperties(ref nodeIter, nodeId, items);

        if (OpenDbusContainer(ref nodeIter, DBusTypeArray, "v", out DBusMessageIter childrenIter))
        {
            if (nodeId == 0 && includeChildren)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    if (OpenDbusContainer(ref childrenIter, DBusTypeVariant, "(ia{sv}av)", out DBusMessageIter childVarIter))
                    {
                        AppendDbusMenuLayoutNode(ref childVarIter, i + 1, items, includeChildren: false);
                        CloseDbusContainer(ref childrenIter, ref childVarIter);
                    }
                }
            }

            CloseDbusContainer(ref nodeIter, ref childrenIter);
        }

        CloseDbusContainer(ref parentIter, ref nodeIter);
    }

    private static unsafe void AppendDbusMenuNodeProperties(ref DBusMessageIter parentIter, int nodeId, MacTrayMenuItem[] items)
    {
        if (!OpenDbusContainer(ref parentIter, DBusTypeArray, "{sv}", out DBusMessageIter dictIter))
            return;

        if (nodeId == 0)
        {
            if (items.Length > 0)
                AppendDbusDictEntryString(ref dictIter, "children-display", "submenu");
        }
        else
        {
            int idx = nodeId - 1;
            if (idx >= 0 && idx < items.Length)
            {
                MacTrayMenuItem item = items[idx];
                if (item.IsSeparator)
                {
                    AppendDbusDictEntryString(ref dictIter, "type", "separator");
                    AppendDbusDictEntryBoolean(ref dictIter, "visible", true);
                }
                else
                {
                    AppendDbusDictEntryString(ref dictIter, "type", "standard");
                    AppendDbusDictEntryString(ref dictIter, "label", EscapeDbusMenuLabel(item.Title));
                    AppendDbusDictEntryBoolean(ref dictIter, "enabled", item.IsEnabled);
                    AppendDbusDictEntryBoolean(ref dictIter, "visible", true);
                    if (item.IsChecked)
                    {
                        AppendDbusDictEntryString(ref dictIter, "toggle-type", "checkmark");
                        AppendDbusDictEntryInt32(ref dictIter, "toggle-state", 1);
                    }
                }
            }
        }

        CloseDbusContainer(ref parentIter, ref dictIter);
    }

    private static unsafe void AppendDbusMenuSingleItemPropertyVariant(
        ref DBusMessageIter parentIter,
        int itemId,
        string propName,
        MacTrayMenuItem[] items)
    {
        if (itemId == 0)
        {
            if (string.Equals(propName, "children-display", StringComparison.Ordinal))
            {
                AppendDbusVariantString(ref parentIter, items.Length > 0 ? "submenu" : string.Empty, DBusTypeString);
                return;
            }

            AppendDbusVariantString(ref parentIter, string.Empty, DBusTypeString);
            return;
        }

        int idx = itemId - 1;
        if (idx < 0 || idx >= items.Length)
        {
            AppendDbusVariantString(ref parentIter, string.Empty, DBusTypeString);
            return;
        }

        MacTrayMenuItem item = items[idx];
        switch (propName)
        {
            case "type":
                AppendDbusVariantString(ref parentIter, item.IsSeparator ? "separator" : "standard", DBusTypeString);
                break;

            case "label":
                AppendDbusVariantString(ref parentIter, item.IsSeparator ? string.Empty : EscapeDbusMenuLabel(item.Title), DBusTypeString);
                break;

            case "enabled":
                AppendDbusVariantBoolean(ref parentIter, !item.IsSeparator && item.IsEnabled);
                break;

            case "visible":
                AppendDbusVariantBoolean(ref parentIter, true);
                break;

            case "toggle-type":
                AppendDbusVariantString(ref parentIter, !item.IsSeparator && item.IsChecked ? "checkmark" : string.Empty, DBusTypeString);
                break;

            case "toggle-state":
                AppendDbusVariantInt32(ref parentIter, !item.IsSeparator && item.IsChecked ? 1 : -1);
                break;

            default:
                AppendDbusVariantString(ref parentIter, string.Empty, DBusTypeString);
                break;
        }
    }

    private static string EscapeDbusMenuLabel(string? title)
    {
        if (string.IsNullOrEmpty(title))
            return string.Empty;

        return title!.Replace("_", "__");
    }

    private string ResolveSniTitle()
    {
        string tooltip = Tooltip;
        return string.IsNullOrWhiteSpace(tooltip) ? "MacUI.Sharp" : tooltip;
    }

    private SniPixmapFrame[] GetOrBuildSniIconFrames()
    {
        SniPixmapFrame[]? cached = _cachedSniIconFrames;
        if (cached != null && !_iconDirty)
            return cached;

        SniPixmapFrame[] rendered = RenderSniIconFrames();
        _cachedSniIconFrames = rendered;
        return rendered;
    }

    private SniPixmapFrame[] RenderSniIconFrames()
    {
        var frames = new List<SniPixmapFrame>(2);

        byte[]? bgra24 = RenderTrayIconBgraPixels(DefaultIconSize, DefaultIconSize, unpremultiplyForSni: true);
        if (bgra24 != null && bgra24.Length > 0)
        {
            byte[] argb24 = EncodeBgraToSniArgb32NetworkOrder(bgra24, DefaultIconSize, DefaultIconSize);
            if (argb24.Length > 0)
                frames.Add(new SniPixmapFrame(DefaultIconSize, DefaultIconSize, argb24));
        }

        byte[]? bgra48 = RenderTrayIconBgraPixels(SniHiDpiIconSize, SniHiDpiIconSize, unpremultiplyForSni: true);
        if (bgra48 != null && bgra48.Length > 0)
        {
            byte[] argb48 = EncodeBgraToSniArgb32NetworkOrder(bgra48, SniHiDpiIconSize, SniHiDpiIconSize);
            if (argb48.Length > 0)
                frames.Add(new SniPixmapFrame(SniHiDpiIconSize, SniHiDpiIconSize, argb48));
        }

        return frames.ToArray();
    }

    private byte[]? RenderTrayIconBgraPixels(int width, int height, bool unpremultiplyForSni)
    {
        int safeW = MathHelper.Clamp(width, MinIconSize, MaxIconSize);
        int safeH = MathHelper.Clamp(height, MinIconSize, MaxIconSize);
        int stride = safeW * 4;
        int byteCount = stride * safeH;

        try
        {
            var renderInfo = new SKImageInfo(safeW, safeH, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKSurface? surface = SKSurface.Create(renderInfo);
            if (surface == null)
                return null;

            SKCanvas canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            MacImageSource? customIcon = Icon;
            bool drewCustom = false;
            if (customIcon != null)
            {
                using SKImage? decoded = DecodeMacImageSource(customIcon);
                if (decoded != null)
                {
                    var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
                    using var imgPaint = new SKPaint { IsAntialias = true };
                    canvas.DrawImage(decoded, new SKRect(1f, 1f, safeW - 1f, safeH - 1f), sampling, imgPaint);
                    drewCustom = true;
                }
            }

            if (!drewCustom)
                DrawDefaultMacUiTrayBadge(canvas, safeW, safeH);

            surface.Flush();

            byte[] pixels = new byte[byteCount];
            unsafe
            {
                fixed (byte* pPixels = pixels)
                {
                    if (unpremultiplyForSni)
                    {
                        var straightInfo = new SKImageInfo(safeW, safeH, SKColorType.Bgra8888, SKAlphaType.Unpremul);
                        if (surface.ReadPixels(straightInfo, (IntPtr)pPixels, stride, 0, 0))
                            return pixels;
                    }

                    if (surface.ReadPixels(renderInfo, (IntPtr)pPixels, stride, 0, 0))
                        return pixels;
                }
            }
        }
        catch
        {
        }

        return null;
    }

    // -------------------------------------------------------------------------
    // NativeAOT [UnmanagedCallersOnly] (NET8+) & Pinned Delegate (net48) Trampolines
    // -------------------------------------------------------------------------

#if NET8_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int NativeDbusObjectMessageHandler(IntPtr connection, IntPtr message, IntPtr userData)
    {
        try
        {
            if (userData == IntPtr.Zero)
                return DBusHandlerResultNotYetHandled;

            GCHandle handle = GCHandle.FromIntPtr(userData);
            if (handle.IsAllocated && handle.Target is LinuxTrayIcon self)
                return self.HandleDbusObjectMessage(connection, message);
        }
        catch
        {
        }

        return DBusHandlerResultNotYetHandled;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int NativeDbusFilterHandler(IntPtr connection, IntPtr message, IntPtr userData)
    {
        try
        {
            if (userData == IntPtr.Zero)
                return DBusHandlerResultNotYetHandled;

            GCHandle handle = GCHandle.FromIntPtr(userData);
            if (handle.IsAllocated && handle.Target is LinuxTrayIcon self)
                return self.HandleDbusFilterMessage(connection, message);
        }
        catch
        {
        }

        return DBusHandlerResultNotYetHandled;
    }
#else
    private int HandleDbusObjectMessageNative(IntPtr connection, IntPtr message, IntPtr userData)
    {
        _ = userData;
        try
        {
            return HandleDbusObjectMessage(connection, message);
        }
        catch
        {
            return DBusHandlerResultNotYetHandled;
        }
    }

    private int HandleDbusFilterMessageNative(IntPtr connection, IntPtr message, IntPtr userData)
    {
        _ = userData;
        try
        {
            return HandleDbusFilterMessage(connection, message);
        }
        catch
        {
            return DBusHandlerResultNotYetHandled;
        }
    }
#endif

    // -------------------------------------------------------------------------
    // Low-Level libdbus-1.so.3 Message & Iterator Helpers
    // -------------------------------------------------------------------------

    private static void EnsureDbusThreadsInitialized()
    {
        if (s_dbusThreadsInitialized || s_dbusUnavailable || !PlatformInfo.IsLinux)
            return;

        try
        {
            DBusNative.dbus_threads_init_default();
            s_dbusThreadsInitialized = true;
        }
        catch (DllNotFoundException)
        {
            s_dbusUnavailable = true;
        }
        catch (EntryPointNotFoundException)
        {
            s_dbusUnavailable = true;
        }
        catch
        {
        }
    }

    private static unsafe bool CheckDbusNameHasOwner(IntPtr connection, string serviceName)
    {
        byte[] nameUtf8 = ToNullTerminatedUtf8(serviceName);
        DBusError err = default;
        DBusNative.dbus_error_init(ref err);
        try
        {
            fixed (byte* pName = nameUtf8)
            {
                int hasOwner = DBusNative.dbus_bus_name_has_owner(connection, pName, ref err);
                return hasOwner != 0 && DBusNative.dbus_error_is_set(ref err) == 0;
            }
        }
        finally
        {
            DBusNative.dbus_error_free(ref err);
        }
    }

    private static unsafe bool TryRequestDbusWellKnownName(IntPtr connection, string busName)
    {
        byte[] nameUtf8 = ToNullTerminatedUtf8(busName);
        DBusError err = default;
        DBusNative.dbus_error_init(ref err);
        try
        {
            fixed (byte* pName = nameUtf8)
            {
                int reply = DBusNative.dbus_bus_request_name(connection, pName, DBusNameFlagDoNotQueue, ref err);
                if (DBusNative.dbus_error_is_set(ref err) != 0)
                    return false;

                return reply == DBusRequestNameReplyPrimaryOwner || reply == DBusRequestNameReplyAlreadyOwner;
            }
        }
        finally
        {
            DBusNative.dbus_error_free(ref err);
        }
    }

    private static unsafe void ReleaseDbusWellKnownName(IntPtr connection, string busName)
    {
        byte[] nameUtf8 = ToNullTerminatedUtf8(busName);
        DBusError err = default;
        DBusNative.dbus_error_init(ref err);
        try
        {
            fixed (byte* pName = nameUtf8)
            {
                DBusNative.dbus_bus_release_name(connection, pName, ref err);
            }
        }
        finally
        {
            DBusNative.dbus_error_free(ref err);
        }
    }

    private static unsafe void AddDbusMatchRule(IntPtr connection, string rule)
    {
        byte[] ruleUtf8 = ToNullTerminatedUtf8(rule);
        DBusError err = default;
        DBusNative.dbus_error_init(ref err);
        try
        {
            fixed (byte* pRule = ruleUtf8)
            {
                DBusNative.dbus_bus_add_match(connection, pRule, ref err);
            }
        }
        finally
        {
            DBusNative.dbus_error_free(ref err);
        }
    }

    private static unsafe bool RegisterDbusObjectPath(
        IntPtr connection,
        string objectPath,
        ref DBusObjectPathVTable vtable,
        IntPtr userData)
    {
        byte[] pathUtf8 = ToNullTerminatedUtf8(objectPath);
        fixed (byte* pPath = pathUtf8)
        {
            return DBusNative.dbus_connection_register_object_path(connection, pPath, ref vtable, userData) != 0;
        }
    }

    private static unsafe void UnregisterDbusObjectPath(IntPtr connection, string objectPath)
    {
        byte[] pathUtf8 = ToNullTerminatedUtf8(objectPath);
        fixed (byte* pPath = pathUtf8)
        {
            DBusNative.dbus_connection_unregister_object_path(connection, pPath);
        }
    }

    private static unsafe bool RegisterWithStatusNotifierWatcher(
        IntPtr connection,
        string serviceName,
        Func<bool> shouldCancel)
    {
        byte[] destUtf8 = ToNullTerminatedUtf8(SniWatcherServiceName);
        byte[] pathUtf8 = ToNullTerminatedUtf8(SniWatcherObjectPath);
        byte[] ifaceUtf8 = ToNullTerminatedUtf8(SniWatcherInterfaceName);
        byte[] methodUtf8 = ToNullTerminatedUtf8("RegisterStatusNotifierItem");

        IntPtr msg = IntPtr.Zero;
        IntPtr pending = IntPtr.Zero;
        IntPtr reply = IntPtr.Zero;

        try
        {
            fixed (byte* pDest = destUtf8)
            fixed (byte* pPath = pathUtf8)
            fixed (byte* pIface = ifaceUtf8)
            fixed (byte* pMethod = methodUtf8)
            {
                msg = DBusNative.dbus_message_new_method_call(pDest, pPath, pIface, pMethod);
            }

            if (msg == IntPtr.Zero)
                return false;

            DBusMessageIter iter = default;
            DBusNative.dbus_message_iter_init_append(msg, ref iter);
            if (!AppendDbusString(ref iter, serviceName, DBusTypeString))
                return false;

            // Use async pending call + dispatch pumping so watchers that synchronously query
            // Introspect or Properties.GetAll before replying never deadlock against our thread.
            if (DBusNative.dbus_connection_send_with_reply(connection, msg, out pending, DbusRegisterTimeoutMs) == 0 ||
                pending == IntPtr.Zero)
            {
                return false;
            }

            DBusNative.dbus_connection_flush(connection);

            long startTicks = Stopwatch.GetTimestamp();
            while (DBusNative.dbus_pending_call_get_completed(pending) == 0)
            {
                if (shouldCancel())
                    return false;

                double elapsedMs = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
                if (elapsedMs >= DbusRegisterTimeoutMs)
                    return false;

                if (DBusNative.dbus_connection_read_write_dispatch(connection, 25) == 0)
                    return false;
            }

            reply = DBusNative.dbus_pending_call_steal_reply(pending);
            return reply != IntPtr.Zero && DBusNative.dbus_message_get_type(reply) != DBusMessageTypeError;
        }
        finally
        {
            if (reply != IntPtr.Zero)
                DBusNative.dbus_message_unref(reply);

            if (pending != IntPtr.Zero)
            {
                if (DBusNative.dbus_pending_call_get_completed(pending) == 0)
                    DBusNative.dbus_pending_call_cancel(pending);
                DBusNative.dbus_pending_call_unref(pending);
            }

            if (msg != IntPtr.Zero)
                DBusNative.dbus_message_unref(msg);
        }
    }

    private static unsafe bool EmitSniEmptySignal(IntPtr connection, string objectPath, string signalName)
    {
        byte[] pathUtf8 = ToNullTerminatedUtf8(objectPath);
        byte[] ifaceUtf8 = ToNullTerminatedUtf8(SniInterfaceName);
        byte[] nameUtf8 = ToNullTerminatedUtf8(signalName);

        IntPtr signal;
        fixed (byte* pPath = pathUtf8)
        fixed (byte* pIface = ifaceUtf8)
        fixed (byte* pName = nameUtf8)
        {
            signal = DBusNative.dbus_message_new_signal(pPath, pIface, pName);
        }

        if (signal == IntPtr.Zero)
            return false;

        try
        {
            return DBusNative.dbus_connection_send(connection, signal, IntPtr.Zero) != 0;
        }
        finally
        {
            DBusNative.dbus_message_unref(signal);
        }
    }

    private static unsafe bool EmitDbusMenuLayoutUpdatedSignal(IntPtr connection, string objectPath, uint revision, int parentId)
    {
        byte[] pathUtf8 = ToNullTerminatedUtf8(objectPath);
        byte[] ifaceUtf8 = ToNullTerminatedUtf8(DbusMenuInterfaceName);
        byte[] nameUtf8 = ToNullTerminatedUtf8("LayoutUpdated");

        IntPtr signal;
        fixed (byte* pPath = pathUtf8)
        fixed (byte* pIface = ifaceUtf8)
        fixed (byte* pName = nameUtf8)
        {
            signal = DBusNative.dbus_message_new_signal(pPath, pIface, pName);
        }

        if (signal == IntPtr.Zero)
            return false;

        try
        {
            DBusMessageIter iter = default;
            DBusNative.dbus_message_iter_init_append(signal, ref iter);
            AppendDbusUInt32(ref iter, revision);
            AppendDbusInt32(ref iter, parentId);
            return DBusNative.dbus_connection_send(connection, signal, IntPtr.Zero) != 0;
        }
        finally
        {
            DBusNative.dbus_message_unref(signal);
        }
    }

    private static unsafe void SendAndFlushDbusMessage(IntPtr connection, IntPtr message)
    {
        DBusNative.dbus_connection_send(connection, message, IntPtr.Zero);
        DBusNative.dbus_connection_flush(connection);
    }

    private static unsafe void SendDbusEmptyReply(IntPtr connection, IntPtr request)
    {
        if (DBusNative.dbus_message_get_no_reply(request) != 0)
            return;

        IntPtr reply = DBusNative.dbus_message_new_method_return(request);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private static unsafe void SendDbusStringReply(IntPtr connection, IntPtr request, string value)
    {
        if (DBusNative.dbus_message_get_no_reply(request) != 0)
            return;

        IntPtr reply = DBusNative.dbus_message_new_method_return(request);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter iter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref iter);
            AppendDbusString(ref iter, value, DBusTypeString);
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private static unsafe void SendDbusErrorReply(IntPtr connection, IntPtr request, string errorName, string errorMessage)
    {
        if (DBusNative.dbus_message_get_no_reply(request) != 0)
            return;

        byte[] nameUtf8 = ToNullTerminatedUtf8(errorName);
        byte[] msgUtf8 = ToNullTerminatedUtf8(errorMessage);
        IntPtr reply;
        fixed (byte* pName = nameUtf8)
        fixed (byte* pMsg = msgUtf8)
        {
            reply = DBusNative.dbus_message_new_error(request, pName, pMsg);
        }

        if (reply == IntPtr.Zero)
            return;

        try
        {
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private static unsafe bool OpenDbusContainer(
        ref DBusMessageIter parentIter,
        int containerType,
        string? containedSignature,
        out DBusMessageIter subIter)
    {
        subIter = default;
        if (containedSignature == null)
            return DBusNative.dbus_message_iter_open_container(ref parentIter, containerType, null, ref subIter) != 0;

        byte[] sigUtf8 = ToNullTerminatedUtf8(containedSignature);
        fixed (byte* pSig = sigUtf8)
        {
            return DBusNative.dbus_message_iter_open_container(ref parentIter, containerType, pSig, ref subIter) != 0;
        }
    }

    private static unsafe bool CloseDbusContainer(ref DBusMessageIter parentIter, ref DBusMessageIter subIter)
    {
        return DBusNative.dbus_message_iter_close_container(ref parentIter, ref subIter) != 0;
    }

    private static unsafe bool AppendDbusString(ref DBusMessageIter iter, string? value, int dbusType)
    {
        byte[] utf8 = ToNullTerminatedUtf8(value);
        fixed (byte* pUtf8 = utf8)
        {
            byte* strPtr = pUtf8;
            return DBusNative.dbus_message_iter_append_basic(ref iter, dbusType, &strPtr) != 0;
        }
    }

    private static unsafe bool AppendDbusBoolean(ref DBusMessageIter iter, bool value)
    {
        uint raw = value ? 1u : 0u;
        return DBusNative.dbus_message_iter_append_basic(ref iter, DBusTypeBoolean, &raw) != 0;
    }

    private static unsafe bool AppendDbusInt32(ref DBusMessageIter iter, int value)
    {
        int raw = value;
        return DBusNative.dbus_message_iter_append_basic(ref iter, DBusTypeInt32, &raw) != 0;
    }

    private static unsafe bool AppendDbusUInt32(ref DBusMessageIter iter, uint value)
    {
        uint raw = value;
        return DBusNative.dbus_message_iter_append_basic(ref iter, DBusTypeUInt32, &raw) != 0;
    }

    private static unsafe bool AppendDbusVariantString(ref DBusMessageIter parentIter, string? value, int dbusType)
    {
        string sig = dbusType == DBusTypeObjectPath ? "o" : "s";
        if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, sig, out DBusMessageIter varIter))
            return false;

        bool ok = AppendDbusString(ref varIter, value, dbusType);
        return CloseDbusContainer(ref parentIter, ref varIter) && ok;
    }

    private static unsafe bool AppendDbusVariantBoolean(ref DBusMessageIter parentIter, bool value)
    {
        if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, "b", out DBusMessageIter varIter))
            return false;

        bool ok = AppendDbusBoolean(ref varIter, value);
        return CloseDbusContainer(ref parentIter, ref varIter) && ok;
    }

    private static unsafe bool AppendDbusVariantInt32(ref DBusMessageIter parentIter, int value)
    {
        if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, "i", out DBusMessageIter varIter))
            return false;

        bool ok = AppendDbusInt32(ref varIter, value);
        return CloseDbusContainer(ref parentIter, ref varIter) && ok;
    }

    private static unsafe bool AppendDbusVariantUInt32(ref DBusMessageIter parentIter, uint value)
    {
        if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, "u", out DBusMessageIter varIter))
            return false;

        bool ok = AppendDbusUInt32(ref varIter, value);
        return CloseDbusContainer(ref parentIter, ref varIter) && ok;
    }

    private static unsafe void AppendDbusDictEntryString(ref DBusMessageIter dictIter, string key, string value)
    {
        if (!OpenDbusContainer(ref dictIter, DBusTypeDictEntry, null, out DBusMessageIter entryIter))
            return;

        AppendDbusString(ref entryIter, key, DBusTypeString);
        AppendDbusVariantString(ref entryIter, value, DBusTypeString);
        CloseDbusContainer(ref dictIter, ref entryIter);
    }

    private static unsafe void AppendDbusDictEntryBoolean(ref DBusMessageIter dictIter, string key, bool value)
    {
        if (!OpenDbusContainer(ref dictIter, DBusTypeDictEntry, null, out DBusMessageIter entryIter))
            return;

        AppendDbusString(ref entryIter, key, DBusTypeString);
        AppendDbusVariantBoolean(ref entryIter, value);
        CloseDbusContainer(ref dictIter, ref entryIter);
    }

    private static unsafe void AppendDbusDictEntryInt32(ref DBusMessageIter dictIter, string key, int value)
    {
        if (!OpenDbusContainer(ref dictIter, DBusTypeDictEntry, null, out DBusMessageIter entryIter))
            return;

        AppendDbusString(ref entryIter, key, DBusTypeString);
        AppendDbusVariantInt32(ref entryIter, value);
        CloseDbusContainer(ref dictIter, ref entryIter);
    }

    private static unsafe bool AppendSniIconPixmapArray(ref DBusMessageIter parentIter, SniPixmapFrame[] frames)
    {
        if (!OpenDbusContainer(ref parentIter, DBusTypeArray, "(iiay)", out DBusMessageIter arrayIter))
            return false;

        for (int i = 0; i < frames.Length; i++)
        {
            SniPixmapFrame frame = frames[i];
            if (frame.Width <= 0 || frame.Height <= 0 || frame.Argb32NetworkOrder.Length == 0)
                continue;

            if (!OpenDbusContainer(ref arrayIter, DBusTypeStruct, null, out DBusMessageIter structIter))
                continue;

            AppendDbusInt32(ref structIter, frame.Width);
            AppendDbusInt32(ref structIter, frame.Height);

            if (OpenDbusContainer(ref structIter, DBusTypeArray, "y", out DBusMessageIter bytesIter))
            {
                fixed (byte* pBytes = frame.Argb32NetworkOrder)
                {
                    byte* arrPtr = pBytes;
                    DBusNative.dbus_message_iter_append_fixed_array(
                        ref bytesIter,
                        DBusTypeByte,
                        &arrPtr,
                        frame.Argb32NetworkOrder.Length);
                }

                CloseDbusContainer(ref structIter, ref bytesIter);
            }

            CloseDbusContainer(ref arrayIter, ref structIter);
        }

        return CloseDbusContainer(ref parentIter, ref arrayIter);
    }

    private static unsafe bool TryReadDbusString(ref DBusMessageIter iter, out string value)
    {
        int argType = DBusNative.dbus_message_iter_get_arg_type(ref iter);
        if (argType != DBusTypeString && argType != DBusTypeObjectPath)
        {
            value = string.Empty;
            return false;
        }

        IntPtr strPtr = IntPtr.Zero;
        DBusNative.dbus_message_iter_get_basic(ref iter, &strPtr);
        value = PtrToUtf8String(strPtr);
        return true;
    }

    private static unsafe bool TryReadDbusInt32(ref DBusMessageIter iter, out int value)
    {
        if (DBusNative.dbus_message_iter_get_arg_type(ref iter) != DBusTypeInt32)
        {
            value = 0;
            return false;
        }

        int raw = 0;
        DBusNative.dbus_message_iter_get_basic(ref iter, &raw);
        value = raw;
        return true;
    }

    private static byte[] ToNullTerminatedUtf8(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return new byte[] { 0 };

        int byteCount = Encoding.UTF8.GetByteCount(value!);
        byte[] bytes = new byte[byteCount + 1];
        Encoding.UTF8.GetBytes(value!, 0, value!.Length, bytes, 0);
        bytes[byteCount] = 0;
        return bytes;
    }

    private static unsafe string PtrToUtf8String(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return string.Empty;

        byte* p = (byte*)ptr;
        int len = 0;
        while (p[len] != 0)
            len++;

        if (len == 0)
            return string.Empty;

#if NET8_0_OR_GREATER
        return Encoding.UTF8.GetString(p, len);
#else
        byte[] buf = new byte[len];
        Marshal.Copy(ptr, buf, 0, len);
        return Encoding.UTF8.GetString(buf);
#endif
    }

    // -------------------------------------------------------------------------
    // Dedicated X11 _NET_SYSTEM_TRAY_S{screen} XEmbed Fallback Loop & Menu
    // -------------------------------------------------------------------------

    private void RunX11TrayLoop()
    {
        IntPtr display = IntPtr.Zero;
        IntPtr trayWindow = IntPtr.Zero;
        IntPtr colormap = IntPtr.Zero;
        IntPtr gc = IntPtr.Zero;
        IntPtr iconPixels = IntPtr.Zero;
        IntPtr popupWindow = IntPtr.Zero;
        IntPtr popupGc = IntPtr.Zero;
        IntPtr popupPixels = IntPtr.Zero;
        int popupWidth = 0;
        int popupHeight = 0;
        int popupHoveredIndex = -1;
        MacTrayMenuItem[] popupSnapshot = Array.Empty<MacTrayMenuItem>();

        try
        {
            LinuxPlatformHost.EnsureXInitThreads();
            display = X11Native.XOpenDisplay(null);
            if (display == IntPtr.Zero)
                return;

            int screen = X11Native.XDefaultScreen(display);
            IntPtr root = X11Native.XRootWindow(display, screen);
            IntPtr traySelectionAtom = X11Native.XInternAtom(display, $"_NET_SYSTEM_TRAY_S{screen}", false);
            IntPtr trayManager = traySelectionAtom != IntPtr.Zero
                ? X11Native.XGetSelectionOwner(display, traySelectionAtom)
                : IntPtr.Zero;

            if (trayManager == IntPtr.Zero)
                return;

            IntPtr visual = X11Native.XDefaultVisual(display, screen);
            int depth = X11Native.XDefaultDepth(display, screen);
            if (X11Native.XMatchVisualInfo(display, screen, 32, X11Native.TrueColor, out X11Native.XVisualInfo vinfo) != 0 &&
                vinfo.visual != IntPtr.Zero)
            {
                visual = vinfo.visual;
                depth = vinfo.depth;
                colormap = X11Native.XCreateColormap(display, root, visual, X11Native.AllocNone);
            }

            int iconW = DefaultIconSize;
            int iconH = DefaultIconSize;

            var attrs = new X11Native.XSetWindowAttributes
            {
                background_pixel = IntPtr.Zero,
                border_pixel = IntPtr.Zero,
                colormap = colormap,
                event_mask = new IntPtr(
                    X11Native.ExposureMask |
                    X11Native.ButtonPressMask |
                    X11Native.StructureNotifyMask |
                    X11Native.PropertyChangeMask)
            };

            ulong mask = X11Native.CWBackPixel | X11Native.CWBorderPixel | X11Native.CWEventMask;
            if (colormap != IntPtr.Zero)
                mask |= X11Native.CWColormap;

            trayWindow = X11Native.XCreateWindow(
                display,
                root,
                0,
                0,
                (uint)iconW,
                (uint)iconH,
                0u,
                depth,
                (uint)X11Native.InputOutput,
                visual,
                new UIntPtr(mask),
                ref attrs);

            if (trayWindow == IntPtr.Zero)
                return;

            // Publish _XEMBED_INFO = [XEMBED_VERSION (0), XEMBED_MAPPED (1)] so the tray manager maps our icon.
            IntPtr xembedInfoAtom = X11Native.XInternAtom(display, "_XEMBED_INFO", false);
            if (xembedInfoAtom != IntPtr.Zero)
            {
                IntPtr[] xembedInfo = { new IntPtr(XEmbedVersion), new IntPtr(XEmbedMapped) };
                IntPtr infoMem = Marshal.AllocHGlobal(IntPtr.Size * 2);
                try
                {
                    Marshal.Copy(xembedInfo, 0, infoMem, 2);
                    X11Native.XChangeProperty(
                        display,
                        trayWindow,
                        xembedInfoAtom,
                        xembedInfoAtom,
                        32,
                        X11Native.PropModeReplace,
                        infoMem,
                        2);
                }
                finally
                {
                    Marshal.FreeHGlobal(infoMem);
                }
            }

            IntPtr netWmNameAtom = X11Native.XInternAtom(display, "_NET_WM_NAME", false);
            IntPtr utf8StringAtom = X11Native.XInternAtom(display, "UTF8_STRING", false);
            ApplyTrayTooltipX11(display, trayWindow, netWmNameAtom, utf8StringAtom, Tooltip);
            _tooltipDirty = false;

            // Request docking into the active X11 system tray manager.
            IntPtr trayOpcodeAtom = X11Native.XInternAtom(display, "_NET_SYSTEM_TRAY_OPCODE", false);
            if (trayOpcodeAtom == IntPtr.Zero)
                return;

            var dockMsg = new X11Native.XEvent();
            dockMsg.ClientMessageEvent = new X11Native.XClientMessageEvent
            {
                type = X11Native.ClientMessage,
                display = display,
                window = trayManager,
                message_type = trayOpcodeAtom,
                format = 32,
                ptr1 = new IntPtr(X11Native.CurrentTime),
                ptr2 = new IntPtr(SystemTrayRequestDock),
                ptr3 = trayWindow,
                ptr4 = IntPtr.Zero,
                ptr5 = IntPtr.Zero
            };

            X11Native.XSendEvent(display, trayManager, false, IntPtr.Zero, ref dockMsg);
            X11Native.XFlush(display);

            gc = X11Native.XCreateGC(display, trayWindow, UIntPtr.Zero, IntPtr.Zero);
            if (gc == IntPtr.Zero)
                return;

            ActiveBackend = LinuxTrayBackendKind.XEmbed;
            _isDocked = true;
            PaintTrayIconX11(display, trayWindow, gc, visual, depth, iconW, iconH, ref iconPixels);
            _iconDirty = false;

            long lastLeftClickMs = 0;
            int displayFd = X11Native.XConnectionNumber(display);

            while (!_stopRequested && !_disposed)
            {
                while (!_stopRequested && !_disposed && X11Native.XPending(display) > 0)
                {
                    X11Native.XNextEvent(display, out X11Native.XEvent ev);

                    if (popupWindow != IntPtr.Zero && ev.AnyEvent.window == popupWindow)
                    {
                        HandlePopupEvent(
                            display,
                            visual,
                            depth,
                            ref popupWindow,
                            ref popupGc,
                            ref popupPixels,
                            popupWidth,
                            popupHeight,
                            ref popupHoveredIndex,
                            popupSnapshot,
                            ref ev);
                        continue;
                    }

                    switch (ev.type)
                    {
                        case X11Native.Expose:
                            if (ev.ExposeEvent.count == 0)
                                PaintTrayIconX11(display, trayWindow, gc, visual, depth, iconW, iconH, ref iconPixels);
                            break;

                        case X11Native.ConfigureNotify:
                        {
                            int newW = MathHelper.Clamp(ev.ConfigureEvent.width, MinIconSize, MaxIconSize);
                            int newH = MathHelper.Clamp(ev.ConfigureEvent.height, MinIconSize, MaxIconSize);
                            if (newW != iconW || newH != iconH)
                            {
                                iconW = newW;
                                iconH = newH;
                                PaintTrayIconX11(display, trayWindow, gc, visual, depth, iconW, iconH, ref iconPixels);
                            }
                            break;
                        }

                        case X11Native.ButtonPress:
                        {
                            uint button = ev.ButtonEvent.button;
                            if (button == 1u)
                            {
                                ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
                                long nowMs = Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
                                bool isDouble = lastLeftClickMs > 0 && (nowMs - lastLeftClickMs) <= DoubleClickMaxDelayMs;
                                lastLeftClickMs = isDouble ? 0 : nowMs;

                                if (isDouble)
                                    DispatchCallbackToUiThread(RaiseDoubleClicked);
                                else
                                    DispatchCallbackToUiThread(RaiseClicked);
                            }
                            else if (button == 3u)
                            {
                                MacTrayMenuItem[] items = SnapshotMenuItems();
                                if (items.Length > 0)
                                {
                                    OpenOrReplacePopupMenu(
                                        display,
                                        screen,
                                        root,
                                        visual,
                                        depth,
                                        colormap,
                                        ev.ButtonEvent.x_root,
                                        ev.ButtonEvent.y_root,
                                        items,
                                        ref popupWindow,
                                        ref popupGc,
                                        ref popupPixels,
                                        out popupWidth,
                                        out popupHeight,
                                        out popupHoveredIndex,
                                        out popupSnapshot);
                                }
                                else
                                {
                                    DispatchCallbackToUiThread(RaiseClicked);
                                }
                            }
                            break;
                        }

                        case X11Native.DestroyNotify:
                            if (ev.AnyEvent.window == trayWindow)
                            {
                                trayWindow = IntPtr.Zero;
                                return;
                            }
                            break;
                    }
                }

                if (_stopRequested || _disposed)
                    break;

                if (_tooltipDirty)
                {
                    _tooltipDirty = false;
                    ApplyTrayTooltipX11(display, trayWindow, netWmNameAtom, utf8StringAtom, Tooltip);
                }

                if (_iconDirty)
                {
                    _iconDirty = false;
                    PaintTrayIconX11(display, trayWindow, gc, visual, depth, iconW, iconH, ref iconPixels);
                }

                if (_menuDirty)
                {
                    _menuDirty = false;
                    if (popupWindow != IntPtr.Zero)
                        ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
                }

                WaitForX11Fd(displayFd, TrayPollIntervalMs);
            }
        }
        catch
        {
            // Never crash background tray thread on disconnected/minimal X11 servers.
        }
        finally
        {
            _isDocked = false;
            ActiveBackend = LinuxTrayBackendKind.None;

            if (display != IntPtr.Zero)
            {
                ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);

                if (gc != IntPtr.Zero)
                    try { X11Native.XFreeGC(display, gc); } catch { }

                if (trayWindow != IntPtr.Zero)
                    try { X11Native.XDestroyWindow(display, trayWindow); } catch { }

                if (colormap != IntPtr.Zero)
                    try { X11Native.XFreeColormap(display, colormap); } catch { }

                try { X11Native.XFlush(display); } catch { }
                try { X11Native.XCloseDisplay(display); } catch { }
            }

            if (iconPixels != IntPtr.Zero)
                Marshal.FreeHGlobal(iconPixels);
        }
    }

    private void PaintTrayIconX11(
        IntPtr display,
        IntPtr window,
        IntPtr gc,
        IntPtr visual,
        int depth,
        int width,
        int height,
        ref IntPtr pixelBuffer)
    {
        int safeW = MathHelper.Clamp(width, MinIconSize, MaxIconSize);
        int safeH = MathHelper.Clamp(height, MinIconSize, MaxIconSize);
        int stride = safeW * 4;

        byte[]? rendered = RenderTrayIconBgraPixels(safeW, safeH, unpremultiplyForSni: false);
        if (rendered == null || rendered.Length < stride * safeH)
            return;

        if (pixelBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(pixelBuffer);
            pixelBuffer = IntPtr.Zero;
        }

        pixelBuffer = Marshal.AllocHGlobal(stride * safeH);
        Marshal.Copy(rendered, 0, pixelBuffer, stride * safeH);

        IntPtr xImage = X11Native.XCreateImage(
            display,
            visual,
            (uint)(depth > 0 ? depth : 24),
            X11Native.ZPixmap,
            0,
            pixelBuffer,
            (uint)safeW,
            (uint)safeH,
            32,
            stride);

        if (xImage != IntPtr.Zero)
        {
            try
            {
                X11Native.XPutImage(display, window, gc, xImage, 0, 0, 0, 0, (uint)safeW, (uint)safeH);
                X11Native.XFlush(display);
            }
            finally
            {
                // Free only the XImage header; pixelBuffer remains owned by this tray thread.
                X11Native.XFree(xImage);
            }
        }
    }

    private static void DrawDefaultMacUiTrayBadge(SKCanvas canvas, int width, int height)
    {
        float margin = Math.Max(1f, width * 0.08f);
        var rect = new SKRect(margin, margin, width - margin, height - margin);
        float radius = Math.Max(3f, rect.Width * 0.24f);

        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(rect.Left, rect.Top),
            new SKPoint(rect.Right, rect.Bottom),
            new[] { new SKColor(0x0A, 0x84, 0xFF), new SKColor(0x00, 0x55, 0xD4) },
            null,
            SKShaderTileMode.Clamp);

        using var bgPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Shader = shader
        };
        canvas.DrawRoundRect(rect, radius, radius, bgPaint);

        using var borderPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            Color = new SKColor(0xFF, 0xFF, 0xFF, 0x55)
        };
        canvas.DrawRoundRect(rect, radius, radius, borderPaint);

        using var font = new SKFont(SKTypeface.Default, Math.Max(10f, rect.Height * 0.62f))
        {
            Edging = SKFontEdging.Antialias
        };
        using var textPaint = new SKPaint
        {
            IsAntialias = true,
            Color = SKColors.White,
            Style = SKPaintStyle.Fill
        };
        float baselineY = rect.MidY - (font.Metrics.Ascent + font.Metrics.Descent) * 0.5f;
        canvas.DrawText("M", rect.MidX, baselineY, SKTextAlign.Center, font, textPaint);
    }

    private static SKImage? DecodeMacImageSource(MacImageSource source)
    {
        try
        {
            if (source.IsRawBgra && source.BgraPixels != null && source.PixelWidth > 0 && source.PixelHeight > 0)
            {
                var info = new SKImageInfo(source.PixelWidth, source.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
                using SKData? data = SKData.CreateCopy(source.BgraPixels);
                if (data != null)
                    return SKImage.FromPixels(info, data, info.RowBytes);
            }

            if (source.IsEncoded && source.EncodedBytes != null && source.EncodedBytes.Length > 0)
            {
                using SKData? data = SKData.CreateCopy(source.EncodedBytes);
                if (data != null)
                    return SKImage.FromEncodedData(data);
            }
        }
        catch
        {
        }

        return null;
    }

    private void OpenOrReplacePopupMenu(
        IntPtr display,
        int screen,
        IntPtr root,
        IntPtr visual,
        int depth,
        IntPtr colormap,
        int rootX,
        int rootY,
        MacTrayMenuItem[] items,
        ref IntPtr popupWindow,
        ref IntPtr popupGc,
        ref IntPtr popupPixels,
        out int popupWidth,
        out int popupHeight,
        out int hoveredIndex,
        out MacTrayMenuItem[] snapshot)
    {
        ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
        snapshot = items;
        hoveredIndex = -1;

        const int itemHeight = 28;
        const int sepHeight = 9;
        const int padV = 6;
        popupWidth = 196;
        int totalH = padV * 2;
        for (int i = 0; i < items.Length; i++)
            totalH += items[i].IsSeparator ? sepHeight : itemHeight;
        popupHeight = Math.Max(36, totalH);

        int screenW = Math.Max(popupWidth, X11Native.XDisplayWidth(display, screen));
        int screenH = Math.Max(popupHeight, X11Native.XDisplayHeight(display, screen));
        int px = MathHelper.Clamp(rootX, 4, Math.Max(4, screenW - popupWidth - 4));
        int py = rootY + popupHeight + 8 <= screenH
            ? rootY + 4
            : Math.Max(4, rootY - popupHeight - 4);

        var attrs = new X11Native.XSetWindowAttributes
        {
            background_pixel = IntPtr.Zero,
            border_pixel = IntPtr.Zero,
            colormap = colormap,
            override_redirect = 1,
            event_mask = new IntPtr(
                X11Native.ExposureMask |
                X11Native.ButtonPressMask |
                X11Native.PointerMotionMask |
                X11Native.LeaveWindowMask |
                X11Native.KeyPressMask)
        };

        ulong mask = X11Native.CWBackPixel | X11Native.CWBorderPixel | X11Native.CWEventMask | CWOverrideRedirect;
        if (colormap != IntPtr.Zero)
            mask |= X11Native.CWColormap;

        popupWindow = X11Native.XCreateWindow(
            display,
            root,
            px,
            py,
            (uint)popupWidth,
            (uint)popupHeight,
            0u,
            depth,
            (uint)X11Native.InputOutput,
            visual,
            new UIntPtr(mask),
            ref attrs);

        if (popupWindow == IntPtr.Zero)
            return;

        popupGc = X11Native.XCreateGC(display, popupWindow, UIntPtr.Zero, IntPtr.Zero);
        if (popupGc == IntPtr.Zero)
        {
            ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
            return;
        }

        X11Native.XMapWindow(display, popupWindow);
        XRaiseWindow(display, popupWindow);
        PaintPopupMenuX11(display, popupWindow, popupGc, visual, depth, popupWidth, popupHeight, items, hoveredIndex, ref popupPixels);
    }

    private void HandlePopupEvent(
        IntPtr display,
        IntPtr visual,
        int depth,
        ref IntPtr popupWindow,
        ref IntPtr popupGc,
        ref IntPtr popupPixels,
        int popupWidth,
        int popupHeight,
        ref int hoveredIndex,
        MacTrayMenuItem[] items,
        ref X11Native.XEvent ev)
    {
        switch (ev.type)
        {
            case X11Native.Expose:
                if (ev.ExposeEvent.count == 0)
                    PaintPopupMenuX11(display, popupWindow, popupGc, visual, depth, popupWidth, popupHeight, items, hoveredIndex, ref popupPixels);
                break;

            case X11Native.MotionNotify:
            {
                int idx = HitTestPopupItem(items, ev.MotionEvent.y);
                if (idx != hoveredIndex)
                {
                    hoveredIndex = idx;
                    PaintPopupMenuX11(display, popupWindow, popupGc, visual, depth, popupWidth, popupHeight, items, hoveredIndex, ref popupPixels);
                }
                break;
            }

            case X11Native.ButtonPress:
            {
                int idx = HitTestPopupItem(items, ev.ButtonEvent.y);
                ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
                if (idx >= 0 && idx < items.Length)
                {
                    MacTrayMenuItem chosen = items[idx];
                    if (!chosen.IsSeparator && chosen.IsEnabled && chosen.OnClick != null)
                        DispatchCallbackToUiThread(chosen.OnClick);
                }
                break;
            }

            case X11Native.LeaveNotify:
            case X11Native.KeyPress:
                ClosePopupWindow(display, ref popupWindow, ref popupGc, ref popupPixels);
                break;
        }
    }

    private static int HitTestPopupItem(MacTrayMenuItem[] items, int y)
    {
        int cursorY = 6;
        for (int i = 0; i < items.Length; i++)
        {
            int h = items[i].IsSeparator ? 9 : 28;
            if (y >= cursorY && y < cursorY + h)
                return items[i].IsSeparator || !items[i].IsEnabled ? -1 : i;
            cursorY += h;
        }
        return -1;
    }

    private static void PaintPopupMenuX11(
        IntPtr display,
        IntPtr window,
        IntPtr gc,
        IntPtr visual,
        int depth,
        int width,
        int height,
        MacTrayMenuItem[] items,
        int hoveredIndex,
        ref IntPtr pixelBuffer)
    {
        int stride = width * 4;
        int byteCount = stride * height;
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(info);
        if (surface == null)
            return;

        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        var outer = new SKRect(0.5f, 0.5f, width - 0.5f, height - 0.5f);
        using var bgPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x26, 0x26, 0x2B, 0xF5), Style = SKPaintStyle.Fill };
        using var borderPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0xFF, 0xFF, 0xFF, 0x30), Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
        canvas.DrawRoundRect(outer, 8f, 8f, bgPaint);
        canvas.DrawRoundRect(outer, 8f, 8f, borderPaint);

        using var hoverPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x0A, 0x84, 0xFF, 0xE8), Style = SKPaintStyle.Fill };
        using var sepPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0xFF, 0xFF, 0xFF, 0x26), StrokeWidth = 1f };
        using var font = new SKFont(SKTypeface.Default, 13f) { Edging = SKFontEdging.Antialias };
        using var textPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };

        float y = 6f;
        for (int i = 0; i < items.Length; i++)
        {
            MacTrayMenuItem item = items[i];
            if (item.IsSeparator)
            {
                float midY = y + 4.5f;
                canvas.DrawLine(10f, midY, width - 10f, midY, sepPaint);
                y += 9f;
                continue;
            }

            if (i == hoveredIndex && item.IsEnabled)
                canvas.DrawRoundRect(new SKRect(5f, y + 1f, width - 5f, y + 27f), 5f, 5f, hoverPaint);

            textPaint.Color = !item.IsEnabled
                ? new SKColor(0x98, 0x98, 0xA0)
                : SKColors.White;

            string label = item.IsChecked ? "\u2713 " + item.Title : item.Title;
            float baselineY = y + 14f - (font.Metrics.Ascent + font.Metrics.Descent) * 0.5f;
            canvas.DrawText(label, 12f, baselineY, SKTextAlign.Left, font, textPaint);
            y += 28f;
        }

        surface.Flush();

        if (pixelBuffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(pixelBuffer);
            pixelBuffer = IntPtr.Zero;
        }

        pixelBuffer = Marshal.AllocHGlobal(byteCount);
        if (!surface.ReadPixels(info, pixelBuffer, stride, 0, 0))
            return;

        IntPtr xImage = X11Native.XCreateImage(
            display,
            visual,
            (uint)(depth > 0 ? depth : 24),
            X11Native.ZPixmap,
            0,
            pixelBuffer,
            (uint)width,
            (uint)height,
            32,
            stride);

        if (xImage != IntPtr.Zero)
        {
            try
            {
                X11Native.XPutImage(display, window, gc, xImage, 0, 0, 0, 0, (uint)width, (uint)height);
                X11Native.XFlush(display);
            }
            finally
            {
                X11Native.XFree(xImage);
            }
        }
    }

    private static void ClosePopupWindow(IntPtr display, ref IntPtr popupWindow, ref IntPtr popupGc, ref IntPtr popupPixels)
    {
        if (popupGc != IntPtr.Zero)
        {
            try { X11Native.XFreeGC(display, popupGc); } catch { }
            popupGc = IntPtr.Zero;
        }

        if (popupWindow != IntPtr.Zero)
        {
            try { X11Native.XDestroyWindow(display, popupWindow); X11Native.XFlush(display); } catch { }
            popupWindow = IntPtr.Zero;
        }

        if (popupPixels != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(popupPixels);
            popupPixels = IntPtr.Zero;
        }
    }

    private static void ApplyTrayTooltipX11(IntPtr display, IntPtr window, IntPtr netWmNameAtom, IntPtr utf8StringAtom, string tooltip)
    {
        try
        {
            string safe = tooltip ?? string.Empty;
            X11Native.XStoreName(display, window, safe);
            X11Native.TrySetUtf8Property(display, window, netWmNameAtom, utf8StringAtom, safe);
            X11Native.XFlush(display);
        }
        catch
        {
        }
    }

    private static void WaitForX11Fd(int fd, int timeoutMs)
    {
        if (s_pollUnavailable || fd < 0)
        {
            Thread.Sleep(Math.Min(timeoutMs, 25));
            return;
        }

        try
        {
            unsafe
            {
                X11Native.PollFd pfd = new()
                {
                    fd = fd,
                    events = X11Native.POLLIN,
                    revents = 0
                };
                PollNative(&pfd, new UIntPtr(1u), timeoutMs);
            }
        }
        catch (DllNotFoundException)
        {
            s_pollUnavailable = true;
            Thread.Sleep(Math.Min(timeoutMs, 25));
        }
        catch (EntryPointNotFoundException)
        {
            s_pollUnavailable = true;
            Thread.Sleep(Math.Min(timeoutMs, 25));
        }
        catch
        {
            Thread.Sleep(Math.Min(timeoutMs, 25));
        }
    }

    private static void DispatchCallbackToUiThread(Action callback)
    {
        if (callback == null)
            return;

        void InvokeSafe()
        {
            try { callback(); } catch { }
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

    // -------------------------------------------------------------------------
    // Dynamic Runtime Detection: D-Bus StatusNotifierWatcher & X11 XEmbed
    // -------------------------------------------------------------------------

    private static LinuxTrayBackendKind ProbeAvailableTrayBackend()
    {
        if (!PlatformInfo.IsLinux)
            return LinuxTrayBackendKind.None;

        long nowTicks = Stopwatch.GetTimestamp();
        lock (s_probeSync)
        {
            if (s_supportCacheInitialized)
            {
                double elapsedMs = (nowTicks - s_supportCacheTimestampTicks) * 1000.0 / Stopwatch.Frequency;
                if (elapsedMs >= 0.0 && elapsedMs < SupportProbeCacheMs)
                    return s_supportCacheBackend;
            }
        }

        // Honest tray host probe:
        // 1. Check session D-Bus for an active org.kde.StatusNotifierWatcher owner (Wayland & X11).
        // 2. Otherwise check X11 _NET_SYSTEM_TRAY_S{screen} selection owner (legacy XEmbed fallback).
        bool hasDbusWatcher = HasActiveDbusStatusNotifierWatcher();
        bool hasXEmbedOwner = !hasDbusWatcher && HasActiveX11SystemTrayManager();
        LinuxTrayBackendKind detected = DetectAvailableTrayBackend(hasDbusWatcher, hasXEmbedOwner);

        lock (s_probeSync)
        {
            s_supportCacheBackend = detected;
            s_supportCacheTimestampTicks = Stopwatch.GetTimestamp();
            s_supportCacheInitialized = true;
            return detected;
        }
    }

    private static unsafe bool HasActiveDbusStatusNotifierWatcher()
    {
        if (!PlatformInfo.IsLinux || s_dbusUnavailable || !HasDbusSessionCandidate())
            return false;

        EnsureDbusThreadsInitialized();
        if (s_dbusUnavailable)
            return false;

        IntPtr connection = IntPtr.Zero;
        DBusError err = default;
        bool errInitialized = false;
        try
        {
            DBusNative.dbus_error_init(ref err);
            errInitialized = true;
            connection = DBusNative.dbus_bus_get_private(DBusBusSession, ref err);
            if (connection == IntPtr.Zero || DBusNative.dbus_error_is_set(ref err) != 0)
                return false;

            DBusNative.dbus_connection_set_exit_on_disconnect(connection, 0);
            return CheckDbusNameHasOwner(connection, SniWatcherServiceName);
        }
        catch (DllNotFoundException)
        {
            s_dbusUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_dbusUnavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (errInitialized)
                try { DBusNative.dbus_error_free(ref err); } catch { }

            if (connection != IntPtr.Zero)
            {
                try { DBusNative.dbus_connection_close(connection); } catch { }
                try { DBusNative.dbus_connection_unref(connection); } catch { }
            }
        }
    }

    private static bool HasActiveX11SystemTrayManager()
    {
        if (!PlatformInfo.IsLinux || !HasX11Display())
            return false;

        IntPtr display = IntPtr.Zero;
        try
        {
            LinuxPlatformHost.EnsureXInitThreads();
            display = X11Native.XOpenDisplay(null);
            if (display == IntPtr.Zero)
                return false;

            int screen = X11Native.XDefaultScreen(display);
            IntPtr atom = X11Native.XInternAtom(display, $"_NET_SYSTEM_TRAY_S{screen}", true);
            if (atom == IntPtr.Zero)
                return false;

            return X11Native.XGetSelectionOwner(display, atom) != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (display != IntPtr.Zero)
            {
                try { X11Native.XCloseDisplay(display); } catch { }
            }
        }
    }

    private MacTrayMenuItem[] SnapshotMenuItems()
    {
        lock (_sync)
            return _menuItems.ToArray();
    }

    private void CopyMenuItemsLocked(IReadOnlyList<MacTrayMenuItem>? menuItems)
    {
        _menuItems.Clear();
        if (menuItems == null)
            return;

        for (int i = 0; i < menuItems.Count; i++)
            _menuItems.Add(menuItems[i]);
    }

    private static bool HasDbusSessionCandidate()
    {
        if (!PlatformInfo.IsLinux)
            return false;

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")))
            return true;

        return HasLinuxDesktopSession();
    }

    private static bool HasX11Display()
    {
        return PlatformInfo.IsLinux && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));
    }

    private static bool HasLinuxDesktopSession()
    {
        if (!PlatformInfo.IsLinux)
            return false;

        string? display = Environment.GetEnvironmentVariable("DISPLAY");
        string? wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
        return !string.IsNullOrWhiteSpace(display) || !string.IsNullOrWhiteSpace(wayland);
    }

    private static int GetCurrentProcessId()
    {
#if NET8_0_OR_GREATER
        return Environment.ProcessId;
#else
        try
        {
            using Process current = Process.GetCurrentProcess();
            return current.Id;
        }
        catch
        {
            return 0;
        }
#endif
    }

    private static string? ResolveNotifySendPath()
    {
        EnsureToolsProbed();
        return s_notifySendPath;
    }

    private static void EnsureToolsProbed()
    {
        if (!PlatformInfo.IsLinux)
            return;

        lock (s_probeSync)
        {
            if (s_notifySendProbed)
                return;

            s_notifySendProbed = true;
            s_notifySendPath = LinuxFileDialogProvider.FindExecutableInPath("notify-send");
        }
    }

#if !NET5_0_OR_GREATER
    private static string QuoteArgument(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "\"\"";

        var sb = new StringBuilder(value.Length + 4);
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

    // -------------------------------------------------------------------------
    // Native libdbus-1.so.3 Interop Types & P/Invokes (5-TFM & NativeAOT Safe)
    // -------------------------------------------------------------------------

    private readonly struct SniPixmapFrame
    {
        public readonly int Width;
        public readonly int Height;
        public readonly byte[] Argb32NetworkOrder;

        public SniPixmapFrame(int width, int height, byte[] argb32NetworkOrder)
        {
            Width = width;
            Height = height;
            Argb32NetworkOrder = argb32NetworkOrder;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DBusError
    {
        public IntPtr Name;
        public IntPtr Message;
        public uint Dummies;
        public IntPtr Padding1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DBusMessageIter
    {
        public IntPtr Dummy1;
        public IntPtr Dummy2;
        public uint Dummy3;
        public int Dummy4;
        public int Dummy5;
        public int Dummy6;
        public int Dummy7;
        public int Dummy8;
        public int Dummy9;
        public int Dummy10;
        public int Dummy11;
        public int Pad1;
        public IntPtr Pad2;
        public IntPtr Pad3;
        public IntPtr Pad4;
        public IntPtr Pad5;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DBusObjectPathVTable
    {
        public IntPtr UnregisterFunction;
        public IntPtr MessageFunction;
        public IntPtr Pad1;
        public IntPtr Pad2;
        public IntPtr Pad3;
        public IntPtr Pad4;
    }

    private static unsafe class DBusNative
    {
        private const string LibDbus = "libdbus-1.so.3";

        [DllImport(LibDbus, EntryPoint = "dbus_threads_init_default", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_threads_init_default();

        [DllImport(LibDbus, EntryPoint = "dbus_error_init", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_error_init(ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_error_free", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_error_free(ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_error_is_set", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_error_is_set(ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_bus_get_private", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_bus_get_private(int type, ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_bus_name_has_owner", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_bus_name_has_owner(IntPtr connection, byte* name, ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_bus_request_name", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_bus_request_name(IntPtr connection, byte* name, uint flags, ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_bus_release_name", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_bus_release_name(IntPtr connection, byte* name, ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_bus_get_unique_name", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_bus_get_unique_name(IntPtr connection);

        [DllImport(LibDbus, EntryPoint = "dbus_bus_add_match", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_bus_add_match(IntPtr connection, byte* rule, ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_set_exit_on_disconnect", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_connection_set_exit_on_disconnect(IntPtr connection, int exitOnDisconnect);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_register_object_path", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_register_object_path(
            IntPtr connection,
            byte* path,
            ref DBusObjectPathVTable vtable,
            IntPtr userData);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_unregister_object_path", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_unregister_object_path(IntPtr connection, byte* path);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_add_filter", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_add_filter(
            IntPtr connection,
            IntPtr function,
            IntPtr userData,
            IntPtr freeDataFunction);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_remove_filter", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_connection_remove_filter(
            IntPtr connection,
            IntPtr function,
            IntPtr userData);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_read_write_dispatch", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_read_write_dispatch(IntPtr connection, int timeoutMilliseconds);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_send", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_send(IntPtr connection, IntPtr message, IntPtr clientSerial);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_send_with_reply", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_send_with_reply(
            IntPtr connection,
            IntPtr message,
            out IntPtr pendingReturn,
            int timeoutMilliseconds);

        [DllImport(LibDbus, EntryPoint = "dbus_pending_call_get_completed", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_pending_call_get_completed(IntPtr pending);

        [DllImport(LibDbus, EntryPoint = "dbus_pending_call_steal_reply", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_pending_call_steal_reply(IntPtr pending);

        [DllImport(LibDbus, EntryPoint = "dbus_pending_call_cancel", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_pending_call_cancel(IntPtr pending);

        [DllImport(LibDbus, EntryPoint = "dbus_pending_call_unref", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_pending_call_unref(IntPtr pending);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_flush", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_connection_flush(IntPtr connection);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_close", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_connection_close(IntPtr connection);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_unref", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_connection_unref(IntPtr connection);

        [DllImport(LibDbus, EntryPoint = "dbus_message_new_method_call", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_message_new_method_call(byte* destination, byte* path, byte* iface, byte* method);

        [DllImport(LibDbus, EntryPoint = "dbus_message_new_method_return", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_message_new_method_return(IntPtr methodCall);

        [DllImport(LibDbus, EntryPoint = "dbus_message_new_error", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_message_new_error(IntPtr replyTo, byte* errorName, byte* errorMessage);

        [DllImport(LibDbus, EntryPoint = "dbus_message_new_signal", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_message_new_signal(byte* path, byte* iface, byte* name);

        [DllImport(LibDbus, EntryPoint = "dbus_message_unref", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_message_unref(IntPtr message);

        [DllImport(LibDbus, EntryPoint = "dbus_message_get_type", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_get_type(IntPtr message);

        [DllImport(LibDbus, EntryPoint = "dbus_message_get_path", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_message_get_path(IntPtr message);

        [DllImport(LibDbus, EntryPoint = "dbus_message_get_interface", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_message_get_interface(IntPtr message);

        [DllImport(LibDbus, EntryPoint = "dbus_message_get_member", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_message_get_member(IntPtr message);

        [DllImport(LibDbus, EntryPoint = "dbus_message_get_no_reply", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_get_no_reply(IntPtr message);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_init", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_init(IntPtr message, ref DBusMessageIter iter);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_get_arg_type", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_get_arg_type(ref DBusMessageIter iter);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_next", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_next(ref DBusMessageIter iter);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_recurse", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_message_iter_recurse(ref DBusMessageIter iter, ref DBusMessageIter sub);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_get_basic", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_message_iter_get_basic(ref DBusMessageIter iter, void* value);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_init_append", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_message_iter_init_append(IntPtr message, ref DBusMessageIter iter);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_append_basic", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_append_basic(ref DBusMessageIter iter, int type, void* value);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_append_fixed_array", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_append_fixed_array(ref DBusMessageIter iter, int elementType, void* value, int nElements);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_open_container", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_open_container(ref DBusMessageIter iter, int type, byte* containedSignature, ref DBusMessageIter sub);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_close_container", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_close_container(ref DBusMessageIter iter, ref DBusMessageIter sub);
    }
}

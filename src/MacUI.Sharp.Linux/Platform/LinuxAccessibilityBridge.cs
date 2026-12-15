using System.Globalization;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Immutable AT-SPI2 structured projection of a <see cref="MacAccessibilityNode"/> for Linux screen readers
/// (Orca / AT-SPI2 D-Bus registry) and automated accessibility tree inspection.
/// </summary>
public sealed class AtSpiAccessibleNode
{
    private static readonly string[] DefaultSupportedInterfaces =
    {
        LinuxAccessibilityBridge.AtSpiAccessibleInterface,
        LinuxAccessibilityBridge.AtSpiComponentInterface
    };

    public AtSpiAccessibleNode(
        int runtimeId,
        string objectPath,
        string name,
        string atSpiRole,
        MacAccessibilityRole sourceRole,
        MacRect bounds,
        string? value,
        string? description,
        IReadOnlyList<string> states,
        IReadOnlyList<AtSpiAccessibleNode> children,
        IReadOnlyList<string>? supportedInterfaces = null,
        bool isSelected = false,
        bool? isExpanded = null,
        int rowCount = 0,
        int columnCount = 0,
        string? automationId = null,
        string? liveRegionPoliteness = null)
    {
        RuntimeId = runtimeId;
        ObjectPath = objectPath ?? string.Empty;
        Name = name ?? string.Empty;
        AtSpiRole = atSpiRole ?? "unknown";
        SourceRole = sourceRole;
        Bounds = bounds;
        Value = value;
        Description = description;
        States = states ?? Array.Empty<string>();
        Children = children ?? Array.Empty<AtSpiAccessibleNode>();
        SupportedInterfaces = supportedInterfaces != null && supportedInterfaces.Count > 0
            ? supportedInterfaces
            : DefaultSupportedInterfaces;
        IsSelected = isSelected;
        IsExpanded = isExpanded;
        RowCount = rowCount > 0 ? rowCount : 0;
        ColumnCount = columnCount > 0 ? columnCount : 0;
        AutomationId = automationId;
        LiveRegionPoliteness = liveRegionPoliteness;
    }

    public int RuntimeId { get; }
    public string ObjectPath { get; }
    public string Name { get; }
    public string AtSpiRole { get; }
    public MacAccessibilityRole SourceRole { get; }
    public MacRect Bounds { get; }
    public string? Value { get; }
    public string? Description { get; }
    public IReadOnlyList<string> States { get; }
    public IReadOnlyList<AtSpiAccessibleNode> Children { get; }
    public IReadOnlyList<string> SupportedInterfaces { get; }
    public bool IsSelected { get; }
    public bool? IsExpanded { get; }
    public int RowCount { get; }
    public int ColumnCount { get; }
    public string? AutomationId { get; }
    public string? LiveRegionPoliteness { get; }
}

/// <summary>
/// Immutable diagnostic record of an AT-SPI2 D-Bus signal emitted by <see cref="LinuxAccessibilityBridge"/>.
/// Captured deterministically both offline and when connected to a live Linux AT-SPI2 bus.
/// </summary>
public sealed class AtSpiSignalRecord
{
    public AtSpiSignalRecord(
        string interfaceName,
        string memberName,
        string detail,
        int detail1,
        int detail2,
        string objectPath,
        string? payload,
        DateTime timestampUtc)
    {
        InterfaceName = interfaceName ?? string.Empty;
        MemberName = memberName ?? string.Empty;
        Detail = detail ?? string.Empty;
        Detail1 = detail1;
        Detail2 = detail2;
        ObjectPath = objectPath ?? string.Empty;
        Payload = payload;
        TimestampUtc = timestampUtc;
    }

    public string InterfaceName { get; }
    public string MemberName { get; }
    public string Detail { get; }
    public int Detail1 { get; }
    public int Detail2 { get; }
    public string ObjectPath { get; }
    public string? Payload { get; }
    public DateTime TimestampUtc { get; }
}

/// <summary>
/// Linux AT-SPI2 accessibility bridge translating <see cref="IMacAccessibilityProvider"/> snapshots
/// into AT-SPI2 roles, interfaces, state sets, D-Bus object paths, action/pattern delegations,
/// and live <c>libdbus-1.so.3</c> AT-SPI2 signal emissions.
/// </summary>
public sealed class LinuxAccessibilityBridge : IDisposable
{
    public const string DefaultObjectPathPrefix = "/org/a11y/atspi/accessible";
    public const string DefaultApplicationRootPath = "/org/a11y/atspi/accessible/root";
    public const int MaxRecentSignals = 64;

    // Canonical AT-SPI2 D-Bus interface names
    public const string AtSpiAccessibleInterface = "org.a11y.atspi.Accessible";
    public const string AtSpiApplicationInterface = "org.a11y.atspi.Application";
    public const string AtSpiComponentInterface = "org.a11y.atspi.Component";
    public const string AtSpiActionInterface = "org.a11y.atspi.Action";
    public const string AtSpiTextInterface = "org.a11y.atspi.Text";
    public const string AtSpiEditableTextInterface = "org.a11y.atspi.EditableText";
    public const string AtSpiValueInterface = "org.a11y.atspi.Value";
    public const string AtSpiSelectionInterface = "org.a11y.atspi.Selection";
    public const string AtSpiTableInterface = "org.a11y.atspi.Table";
    public const string AtSpiTableCellInterface = "org.a11y.atspi.TableCell";
    public const string AtSpiDocumentInterface = "org.a11y.atspi.Document";
    public const string AtSpiImageInterface = "org.a11y.atspi.Image";
    public const string AtSpiEventObjectInterface = "org.a11y.atspi.Event.Object";
    public const string AtSpiEventFocusInterface = "org.a11y.atspi.Event.Focus";

    // AT-SPI2 bus discovery & registry constants
    private const string AtSpiBusServiceName = "org.a11y.Bus";
    private const string AtSpiBusObjectPath = "/org/a11y/bus";
    private const string AtSpiBusInterfaceName = "org.a11y.Bus";
    private const string AtSpiRegistryServiceName = "org.a11y.atspi.Registry";
    private const string AtSpiSocketInterfaceName = "org.a11y.atspi.Socket";
    private const string DbusPropertiesInterfaceName = "org.freedesktop.DBus.Properties";
    private const string DbusIntrospectableInterfaceName = "org.freedesktop.DBus.Introspectable";
    private const string DbusPeerInterfaceName = "org.freedesktop.DBus.Peer";
    private const string DbusErrorUnknownProperty = "org.freedesktop.DBus.Error.UnknownProperty";
    private const string DbusErrorInvalidArgs = "org.freedesktop.DBus.Error.InvalidArgs";

    // libdbus-1 constants (dbus-shared.h / dbus-protocol.h)
    private const int DBusBusSession = 0;
    private const int DBusHandlerResultHandled = 0;
    private const int DBusHandlerResultNotYetHandled = 1;
    private const int DBusMessageTypeMethodCall = 1;
    private const int DBusMessageTypeError = 3;
    private const int DBusTypeInt32 = 'i';
    private const int DBusTypeUInt32 = 'u';
    private const int DBusTypeString = 's';
    private const int DBusTypeObjectPath = 'o';
    private const int DBusTypeArray = 'a';
    private const int DBusTypeVariant = 'v';
    private const int DBusTypeStruct = 'r';
    private const int DBusTypeDictEntry = 'e';
    private const int DbusCallTimeoutMs = 1000;
    private const uint AtSpiRoleApplicationId = 75u;

    private const string AtSpiRootIntrospectionXml =
        "<!DOCTYPE node PUBLIC \"-//freedesktop//DTD D-BUS Object Introspection 1.0//EN\" " +
        "\"http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd\">\n" +
        "<node>\n" +
        "  <interface name=\"org.a11y.atspi.Accessible\">\n" +
        "    <property name=\"Name\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"Description\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"ChildCount\" type=\"i\" access=\"read\"/>\n" +
        "    <property name=\"Locale\" type=\"s\" access=\"read\"/>\n" +
        "    <method name=\"GetRole\"><arg name=\"role\" type=\"u\" direction=\"out\"/></method>\n" +
        "    <method name=\"GetRoleName\"><arg name=\"name\" type=\"s\" direction=\"out\"/></method>\n" +
        "    <method name=\"GetLocalizedRoleName\"><arg name=\"name\" type=\"s\" direction=\"out\"/></method>\n" +
        "    <method name=\"GetInterfaces\"><arg name=\"interfaces\" type=\"as\" direction=\"out\"/></method>\n" +
        "    <method name=\"GetState\"><arg name=\"states\" type=\"au\" direction=\"out\"/></method>\n" +
        "    <method name=\"GetAttributes\"><arg name=\"attributes\" type=\"a{ss}\" direction=\"out\"/></method>\n" +
        "  </interface>\n" +
        "  <interface name=\"org.a11y.atspi.Application\">\n" +
        "    <property name=\"ToolkitName\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"Version\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"AtspiVersion\" type=\"s\" access=\"read\"/>\n" +
        "    <property name=\"Id\" type=\"i\" access=\"readwrite\"/>\n" +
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
        "    <method name=\"Introspect\"><arg name=\"xml\" type=\"s\" direction=\"out\"/></method>\n" +
        "  </interface>\n" +
        "</node>\n";

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DBusHandleMessageDelegate(IntPtr connection, IntPtr message, IntPtr userData);
#endif

    private static volatile bool s_dbusUnavailable;
    private static volatile bool s_dbusThreadsInitialized;

    private readonly IntPtr _windowHandle;
    private readonly object _providerSync = new();
    private readonly object _busSync = new();
    private readonly object _signalSync = new();
    private readonly Queue<AtSpiSignalRecord> _recentSignals = new(MaxRecentSignals);

    private IMacAccessibilityProvider? _provider;
    private IntPtr _dbusConnection;
    private GCHandle _selfHandle;
#if !NET8_0_OR_GREATER
    private GCHandle _objectDelegateHandle;
#endif
    private bool _vtableRegistered;
    private string _applicationName = "MacUI.Sharp";
    private int _applicationId;
    private string? _registeredBusName;
    private string? _registeredObjectPath;
    private string? _lastBusError;
    private volatile bool _disposed;

    public LinuxAccessibilityBridge(IntPtr windowHandle = default)
    {
        _windowHandle = windowHandle;
    }

    /// <summary>
    /// Gets the native Linux window handle associated with this accessibility bridge.
    /// </summary>
    public IntPtr WindowHandle => _windowHandle;

    /// <summary>
    /// Gets or sets the live <see cref="IMacAccessibilityProvider"/> exposed to AT-SPI2 consumers.
    /// When the provider also implements <see cref="IMacAccessibilityPatternProvider"/>, this bridge
    /// automatically subscribes to <see cref="IMacAccessibilityPatternProvider.AccessibilityEventRaised"/>
    /// and translates events into AT-SPI2 signals.
    /// </summary>
    public IMacAccessibilityProvider? Provider
    {
        get
        {
            lock (_providerSync)
                return _provider;
        }
        set
        {
            IMacAccessibilityPatternProvider? previousPatternProvider;
            IMacAccessibilityPatternProvider? nextPatternProvider;

            lock (_providerSync)
            {
                if (ReferenceEquals(_provider, value))
                    return;

                previousPatternProvider = _provider as IMacAccessibilityPatternProvider;
                _provider = _disposed ? null : value;
                nextPatternProvider = _provider as IMacAccessibilityPatternProvider;
            }

            if (previousPatternProvider != null)
                previousPatternProvider.AccessibilityEventRaised -= OnProviderAccessibilityEventRaised;

            if (nextPatternProvider != null)
                nextPatternProvider.AccessibilityEventRaised += OnProviderAccessibilityEventRaised;
        }
    }

    /// <summary>
    /// Gets a value indicating whether an AT-SPI2 or D-Bus session bus address is present in the Linux environment.
    /// </summary>
    public static bool IsAtSpiBusAvailable
    {
        get
        {
            if (!PlatformInfo.IsLinux)
                return false;

            string? atSpiBus = Environment.GetEnvironmentVariable("AT_SPI_BUS_ADDRESS");
            if (!string.IsNullOrWhiteSpace(atSpiBus))
                return true;

            string? dbusAddr = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
            return !string.IsNullOrWhiteSpace(dbusAddr);
        }
    }

    /// <summary>
    /// Gets a value indicating whether this bridge currently holds an active <c>libdbus-1.so.3</c>
    /// connection registered with the Linux AT-SPI2 accessibility bus.
    /// </summary>
    public bool IsBusConnected
    {
        get
        {
            lock (_busSync)
                return !_disposed && _dbusConnection != IntPtr.Zero;
        }
    }

    /// <summary>
    /// Gets the unique D-Bus bus name assigned on the AT-SPI2 accessibility bus when connected.
    /// </summary>
    public string? RegisteredBusName
    {
        get
        {
            lock (_busSync)
                return _registeredBusName;
        }
    }

    /// <summary>
    /// Gets the registered AT-SPI2 application root D-Bus object path when connected.
    /// </summary>
    public string? RegisteredObjectPath
    {
        get
        {
            lock (_busSync)
                return _registeredObjectPath;
        }
    }

    /// <summary>
    /// Gets a descriptive diagnostic message for the most recent AT-SPI2 D-Bus connection or signal error, if any.
    /// </summary>
    public string? LastBusError
    {
        get
        {
            lock (_busSync)
                return _lastBusError;
        }
    }

    /// <summary>
    /// Gets a snapshot of the most recent AT-SPI2 signals recorded by this bridge (bounded to the latest 64 entries).
    /// </summary>
    public IReadOnlyList<AtSpiSignalRecord> RecentEmittedSignals
    {
        get
        {
            lock (_signalSync)
                return _recentSignals.Count == 0 ? Array.Empty<AtSpiSignalRecord>() : _recentSignals.ToArray();
        }
    }

    /// <summary>
    /// Clears all buffered records from <see cref="RecentEmittedSignals"/>.
    /// </summary>
    public void ClearEmittedSignals()
    {
        lock (_signalSync)
            _recentSignals.Clear();
    }

    /// <summary>
    /// Builds a structured AT-SPI2 snapshot of the currently attached <see cref="Provider"/>.
    /// </summary>
    public AtSpiAccessibleNode? BuildSnapshot() => ProjectTree(Provider);

    /// <summary>
    /// Hit-tests the attached <see cref="Provider"/> at the given DIP coordinate and projects the matched node.
    /// </summary>
    public AtSpiAccessibleNode? HitTest(MacPoint dipPoint)
    {
        IMacAccessibilityProvider? provider = Provider;
        if (provider == null)
            return null;

        MacAccessibilityNode? node = provider.HitTestAccessibilityNode(dipPoint);
        return node != null ? ProjectNode(node) : null;
    }

    /// <summary>
    /// Queries the currently focused node from the attached <see cref="Provider"/> and projects it into AT-SPI2 format.
    /// </summary>
    public AtSpiAccessibleNode? GetFocusedNode()
    {
        IMacAccessibilityProvider? provider = Provider;
        if (provider == null)
            return null;

        MacAccessibilityNode? node = provider.GetFocusedAccessibilityNode();
        return node != null ? ProjectNode(node) : null;
    }

    /// <summary>
    /// Exports a structured AT-SPI2 tree summary for the currently attached <see cref="Provider"/>.
    /// </summary>
    public string ExportSummary() => ExportAtSpiTreeSummary(Provider);

    // -------------------------------------------------------------------------
    // AT-SPI2 Action & Pattern Delegation Helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Invokes the default AT-SPI2 <c>org.a11y.atspi.Action</c> on the specified control node via
    /// <see cref="IMacAccessibilityActionProvider.InvokeAccessibilityNode"/>.
    /// </summary>
    public bool InvokeAction(int runtimeId)
    {
        if (_disposed)
            return false;

        return Provider is IMacAccessibilityActionProvider actionProvider &&
               actionProvider.InvokeAccessibilityNode(runtimeId);
    }

    /// <summary>
    /// Toggles the specified control node via <see cref="IMacAccessibilityActionProvider.ToggleAccessibilityNode"/>.
    /// </summary>
    public bool ToggleAction(int runtimeId)
    {
        if (_disposed)
            return false;

        return Provider is IMacAccessibilityActionProvider actionProvider &&
               actionProvider.ToggleAccessibilityNode(runtimeId);
    }

    /// <summary>
    /// Moves keyboard focus to the specified control node via <see cref="IMacAccessibilityActionProvider.FocusAccessibilityNode"/>.
    /// </summary>
    public bool FocusNode(int runtimeId)
    {
        if (_disposed)
            return false;

        return Provider is IMacAccessibilityActionProvider actionProvider &&
               actionProvider.FocusAccessibilityNode(runtimeId);
    }

    /// <summary>
    /// Updates the editable text/value of the specified control node via <see cref="IMacAccessibilityActionProvider.SetAccessibilityNodeValue"/>.
    /// </summary>
    public bool SetValue(int runtimeId, string value)
    {
        if (_disposed)
            return false;

        return Provider is IMacAccessibilityActionProvider actionProvider &&
               actionProvider.SetAccessibilityNodeValue(runtimeId, value ?? string.Empty);
    }

    /// <summary>
    /// Selects an item via AT-SPI2 <c>org.a11y.atspi.Selection</c> delegation to
    /// <see cref="IMacAccessibilityPatternProvider.TrySelectItem"/>.
    /// </summary>
    public bool SelectItem(int runtimeId)
    {
        if (_disposed)
            return false;

        return Provider is IMacAccessibilityPatternProvider patternProvider &&
               patternProvider.TrySelectItem(runtimeId);
    }

    /// <summary>
    /// Expands or collapses a node via delegation to <see cref="IMacAccessibilityPatternProvider.TryExpandCollapse"/>.
    /// </summary>
    public bool SetExpanded(int runtimeId, bool expanded)
    {
        if (_disposed)
            return false;

        return Provider is IMacAccessibilityPatternProvider patternProvider &&
               patternProvider.TryExpandCollapse(runtimeId, expanded);
    }

    /// <summary>
    /// Scrolls a scrollable container node via delegation to <see cref="IMacAccessibilityPatternProvider.TryScroll"/>.
    /// </summary>
    public bool ScrollNode(int runtimeId, double? horizontalPercent, double? verticalPercent)
    {
        if (_disposed)
            return false;

        return Provider is IMacAccessibilityPatternProvider patternProvider &&
               patternProvider.TryScroll(runtimeId, horizontalPercent, verticalPercent);
    }

    /// <summary>
    /// Queries a table/grid cell via AT-SPI2 <c>org.a11y.atspi.Table</c> delegation to
    /// <see cref="IMacAccessibilityPatternProvider.TryGetGridCell"/> and projects it as an <see cref="AtSpiAccessibleNode"/>.
    /// </summary>
    public AtSpiAccessibleNode? GetTableCell(int gridRuntimeId, int row, int column)
    {
        if (_disposed)
            return null;

        if (Provider is not IMacAccessibilityPatternProvider patternProvider)
            return null;

        MacAccessibilityNode? cell = patternProvider.TryGetGridCell(gridRuntimeId, row, column);
        return cell != null ? ProjectNode(cell) : null;
    }

    /// <summary>
    /// Queries text content and selection range via AT-SPI2 <c>org.a11y.atspi.Text</c> delegation to
    /// <see cref="IMacAccessibilityPatternProvider.TryGetTextRange"/>.
    /// </summary>
    public bool TryGetTextRange(int runtimeId, out string text, out int selectionStart, out int selectionLength)
    {
        if (!_disposed && Provider is IMacAccessibilityPatternProvider patternProvider)
            return patternProvider.TryGetTextRange(runtimeId, out text, out selectionStart, out selectionLength);

        text = string.Empty;
        selectionStart = 0;
        selectionLength = 0;
        return false;
    }

    // -------------------------------------------------------------------------
    // AT-SPI2 Signal Emitters (Offline Ring Buffer + Live libdbus-1 Dispatch)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Emits an AT-SPI2 focus state-change signal (<c>org.a11y.atspi.Event.Object::StateChanged</c>,
    /// detail <c>"focused"</c>) for the given runtime identifier.
    /// </summary>
    public AtSpiSignalRecord EmitFocusEvent(int runtimeId, bool isFocused = true, string? nodeName = null)
    {
        return EmitSignalCore(
            AtSpiEventObjectInterface,
            "StateChanged",
            "focused",
            isFocused ? 1 : 0,
            0,
            FormatObjectPath(runtimeId),
            nodeName);
    }

    /// <summary>
    /// Emits an AT-SPI2 <c>org.a11y.atspi.Event.Object::StateChanged</c> signal for the specified state name.
    /// </summary>
    public AtSpiSignalRecord EmitStateChangedEvent(
        int runtimeId,
        string stateName,
        bool stateValue,
        string? payload = null)
    {
        string safeState = string.IsNullOrWhiteSpace(stateName) ? "unknown" : stateName.Trim();
        return EmitSignalCore(
            AtSpiEventObjectInterface,
            "StateChanged",
            safeState,
            stateValue ? 1 : 0,
            0,
            FormatObjectPath(runtimeId),
            payload);
    }

    /// <summary>
    /// Emits an AT-SPI2 <c>org.a11y.atspi.Event.Object::PropertyChange</c> signal (for example,
    /// <c>"accessible-name"</c>, <c>"accessible-description"</c>, or <c>"accessible-value"</c>).
    /// </summary>
    public AtSpiSignalRecord EmitPropertyChangedEvent(
        int runtimeId,
        string propertyName,
        string? newValue = null)
    {
        string safeProperty = string.IsNullOrWhiteSpace(propertyName) ? "accessible-name" : propertyName.Trim();
        return EmitSignalCore(
            AtSpiEventObjectInterface,
            "PropertyChange",
            safeProperty,
            0,
            0,
            FormatObjectPath(runtimeId),
            newValue);
    }

    /// <summary>
    /// Emits an AT-SPI2 <c>org.a11y.atspi.Event.Object::ChildrenChanged</c> signal (<c>"add"</c> or <c>"remove"</c>).
    /// </summary>
    public AtSpiSignalRecord EmitChildrenChangedEvent(
        int runtimeId,
        bool added,
        int childIndex,
        int childRuntimeId = 0,
        string? childName = null)
    {
        return EmitSignalCore(
            AtSpiEventObjectInterface,
            "ChildrenChanged",
            added ? "add" : "remove",
            childIndex,
            childRuntimeId,
            FormatObjectPath(runtimeId),
            childName);
    }

    /// <summary>
    /// Emits an AT-SPI2 <c>org.a11y.atspi.Event.Object::TextChanged</c> signal (<c>"insert"</c> or <c>"delete"</c>).
    /// </summary>
    public AtSpiSignalRecord EmitTextChangedEvent(
        int runtimeId,
        bool inserted,
        int offset,
        int length,
        string? text = null)
    {
        return EmitSignalCore(
            AtSpiEventObjectInterface,
            "TextChanged",
            inserted ? "insert" : "delete",
            offset,
            length,
            FormatObjectPath(runtimeId),
            text);
    }

    // -------------------------------------------------------------------------
    // Dynamic libdbus-1.so.3 AT-SPI2 Bus Connection Management (Safe Offline)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Attempts to connect to the Linux AT-SPI2 D-Bus accessibility bus via <c>libdbus-1.so.3</c>,
    /// resolving the bus address from <c>AT_SPI_BUS_ADDRESS</c> or <c>org.a11y.Bus.GetAddress</c>
    /// on the session bus, registering an application root object path vtable, and embedding the
    /// root into <c>org.a11y.atspi.Registry</c> (best-effort). Never throws on Windows or headless Linux.
    /// </summary>
    public unsafe bool TryConnectToAtSpiBus(string applicationName = "MacUI.Sharp")
    {
        string safeAppName = string.IsNullOrWhiteSpace(applicationName) ? "MacUI.Sharp" : applicationName.Trim();

        lock (_busSync)
        {
            if (_disposed)
            {
                _lastBusError = "LinuxAccessibilityBridge has been disposed.";
                return false;
            }

            if (!PlatformInfo.IsLinux)
            {
                _lastBusError = "AT-SPI2 D-Bus is only available on Linux.";
                return false;
            }

            if (_dbusConnection != IntPtr.Zero)
            {
                try
                {
                    if (DBusNative.dbus_connection_get_is_connected(_dbusConnection) != 0)
                    {
                        _applicationName = safeAppName;
                        return true;
                    }
                }
                catch
                {
                }

                DisconnectLocked();
            }

            if (s_dbusUnavailable)
            {
                _lastBusError = "libdbus-1.so.3 is unavailable on this Linux host.";
                return false;
            }

            EnsureDbusThreadsInitialized();
            if (s_dbusUnavailable)
            {
                _lastBusError = "libdbus-1.so.3 could not be loaded on this Linux host.";
                return false;
            }

            if (!TryResolveAtSpiBusAddress(out string? busAddress, out string? resolveError) ||
                string.IsNullOrWhiteSpace(busAddress))
            {
                _lastBusError = resolveError ?? "Unable to resolve Linux AT-SPI2 accessibility bus address.";
                return false;
            }

            IntPtr connection = IntPtr.Zero;
            GCHandle selfHandle = default;
#if !NET8_0_OR_GREATER
            GCHandle objectDelegateHandle = default;
#endif
            bool vtableRegistered = false;

            try
            {
                DBusError err = default;
                DBusNative.dbus_error_init(ref err);
                try
                {
                    byte[] addrUtf8 = ToNullTerminatedUtf8(busAddress);
                    fixed (byte* pAddr = addrUtf8)
                    {
                        connection = DBusNative.dbus_connection_open_private(pAddr, ref err);
                    }

                    if (connection == IntPtr.Zero || DBusNative.dbus_error_is_set(ref err) != 0)
                    {
                        _lastBusError = ExtractDbusErrorMessage(ref err, "dbus_connection_open_private failed for AT-SPI2 bus.");
                        return false;
                    }
                }
                finally
                {
                    DBusNative.dbus_error_free(ref err);
                }

                // Prevent libdbus from calling _exit(1) if the accessibility bus daemon restarts.
                DBusNative.dbus_connection_set_exit_on_disconnect(connection, 0);

                DBusNative.dbus_error_init(ref err);
                try
                {
                    if (DBusNative.dbus_bus_register(connection, ref err) == 0 ||
                        DBusNative.dbus_error_is_set(ref err) != 0)
                    {
                        _lastBusError = ExtractDbusErrorMessage(ref err, "dbus_bus_register failed on AT-SPI2 bus.");
                        return false;
                    }
                }
                finally
                {
                    DBusNative.dbus_error_free(ref err);
                }

                string uniqueName = PtrToUtf8String(DBusNative.dbus_bus_get_unique_name(connection));
                if (string.IsNullOrEmpty(uniqueName))
                {
                    _lastBusError = "AT-SPI2 bus registration succeeded without returning a unique bus name.";
                    return false;
                }

                selfHandle = GCHandle.Alloc(this);
                IntPtr selfPtr = GCHandle.ToIntPtr(selfHandle);

                IntPtr objectMsgFnPtr;
#if NET8_0_OR_GREATER
                objectMsgFnPtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&NativeAtSpiObjectMessageHandler;
#else
                DBusHandleMessageDelegate objectDelegate = HandleAtSpiObjectMessageNative;
                objectDelegateHandle = GCHandle.Alloc(objectDelegate);
                objectMsgFnPtr = Marshal.GetFunctionPointerForDelegate(objectDelegate);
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

                vtableRegistered = RegisterDbusObjectPath(connection, DefaultApplicationRootPath, ref vtable, selfPtr);
                if (!vtableRegistered)
                {
                    _lastBusError = "Failed to register AT-SPI2 application root D-Bus object path vtable.";
                    return false;
                }

                _applicationName = safeAppName;
                _dbusConnection = connection;
                _selfHandle = selfHandle;
#if !NET8_0_OR_GREATER
                _objectDelegateHandle = objectDelegateHandle;
#endif
                _vtableRegistered = true;
                _registeredBusName = uniqueName;
                _registeredObjectPath = DefaultApplicationRootPath;
                _lastBusError = null;

                // Ownership transferred to instance fields; prevent finally cleanup from closing live resources.
                connection = IntPtr.Zero;
                selfHandle = default;
#if !NET8_0_OR_GREATER
                objectDelegateHandle = default;
#endif
                vtableRegistered = false;

                // Best-effort registration with org.a11y.atspi.Registry Socket.Embed.
                TryEmbedInAtSpiRegistry(_dbusConnection, uniqueName, DefaultApplicationRootPath);
                return true;
            }
            catch (DllNotFoundException ex)
            {
                s_dbusUnavailable = true;
                _lastBusError = "libdbus-1.so.3 not found: " + ex.Message;
                return false;
            }
            catch (EntryPointNotFoundException ex)
            {
                s_dbusUnavailable = true;
                _lastBusError = "libdbus-1.so.3 entry point missing: " + ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                _lastBusError = "AT-SPI2 D-Bus connection failed: " + ex.Message;
                return false;
            }
            finally
            {
                if (connection != IntPtr.Zero)
                {
                    if (vtableRegistered)
                        try { UnregisterDbusObjectPath(connection, DefaultApplicationRootPath); } catch { }
                    try { DBusNative.dbus_connection_close(connection); } catch { }
                    try { DBusNative.dbus_connection_unref(connection); } catch { }
                }

                if (selfHandle.IsAllocated)
                    selfHandle.Free();

#if !NET8_0_OR_GREATER
                if (objectDelegateHandle.IsAllocated)
                    objectDelegateHandle.Free();
#endif
            }
        }
    }

    /// <summary>
    /// Cleanly unregisters the AT-SPI2 object path and closes any active <c>libdbus-1.so.3</c> bus connection.
    /// Safe to invoke repeatedly or when disconnected.
    /// </summary>
    public void Disconnect()
    {
        lock (_busSync)
            DisconnectLocked();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Provider = null;
        Disconnect();
    }

    // -------------------------------------------------------------------------
    // Canonical AT-SPI2 Role, Interface, State & Tree Projection
    // -------------------------------------------------------------------------

    /// <summary>
    /// Maps all 39 <see cref="MacAccessibilityRole"/> values (<c>0..38</c>) to their official AT-SPI2 role names.
    /// </summary>
    public static string MapRole(MacAccessibilityRole role) => role switch
    {
        MacAccessibilityRole.Window => "frame",
        MacAccessibilityRole.Pane => "panel",
        MacAccessibilityRole.Button => "push-button",
        MacAccessibilityRole.CheckBox => "check-box",
        MacAccessibilityRole.RadioButton => "radio-button",
        MacAccessibilityRole.ToggleSwitch => "toggle-button",
        MacAccessibilityRole.TextBox => "text",
        MacAccessibilityRole.Text => "label",
        MacAccessibilityRole.Slider => "slider",
        MacAccessibilityRole.ProgressBar => "progress-bar",
        MacAccessibilityRole.List => "list",
        MacAccessibilityRole.ListItem => "list-item",
        MacAccessibilityRole.Tree => "tree",
        MacAccessibilityRole.TreeItem => "tree-item",
        MacAccessibilityRole.Tab => "page-tab-list",
        MacAccessibilityRole.TabItem => "page-tab",
        MacAccessibilityRole.Menu => "menu",
        MacAccessibilityRole.MenuItem => "menu-item",
        MacAccessibilityRole.ComboBox => "combo-box",
        MacAccessibilityRole.Dialog => "dialog",
        MacAccessibilityRole.ScrollBar => "scroll-bar",
        MacAccessibilityRole.Toolbar => "tool-bar",
        MacAccessibilityRole.Group => "grouping",
        MacAccessibilityRole.Image => "image",
        MacAccessibilityRole.Link => "link",
        MacAccessibilityRole.Custom => "unknown",
        MacAccessibilityRole.DataGrid => "table",
        MacAccessibilityRole.DataItem => "table cell",
        MacAccessibilityRole.Header => "header",
        MacAccessibilityRole.HeaderItem => "table column header",
        MacAccessibilityRole.MenuBar => "menu bar",
        MacAccessibilityRole.StatusBar => "status bar",
        MacAccessibilityRole.Tooltip => "tool tip",
        MacAccessibilityRole.Separator => "separator",
        MacAccessibilityRole.Calendar => "calendar",
        MacAccessibilityRole.Document => "document frame",
        MacAccessibilityRole.Spinner => "spin button",
        MacAccessibilityRole.TitleBar => "title bar",
        MacAccessibilityRole.Chart => "chart",
        _ => "unknown"
    };

    /// <summary>
    /// Maps a <see cref="MacAccessibilityRole"/> to its canonical AT-SPI2 role name.
    /// Alias of <see cref="MapRole(MacAccessibilityRole)"/>.
    /// </summary>
    public static string MapAtSpiRole(MacAccessibilityRole role) => MapRole(role);

    /// <summary>
    /// Computes the AT-SPI2 D-Bus interfaces supported by a <see cref="MacAccessibilityNode"/>
    /// based on its semantic role and interactive capabilities.
    /// </summary>
    public static IReadOnlyList<string> BuildAtSpiInterfaces(MacAccessibilityNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));

        var interfaces = new List<string>(8)
        {
            AtSpiAccessibleInterface,
            AtSpiComponentInterface
        };

        bool supportsAction = node.Role switch
        {
            MacAccessibilityRole.Button => true,
            MacAccessibilityRole.CheckBox => true,
            MacAccessibilityRole.RadioButton => true,
            MacAccessibilityRole.ToggleSwitch => true,
            MacAccessibilityRole.MenuItem => true,
            MacAccessibilityRole.Link => true,
            MacAccessibilityRole.TabItem => true,
            MacAccessibilityRole.ListItem => true,
            MacAccessibilityRole.TreeItem => true,
            MacAccessibilityRole.ComboBox => true,
            MacAccessibilityRole.DataItem => true,
            MacAccessibilityRole.HeaderItem => true,
            MacAccessibilityRole.Calendar => true,
            MacAccessibilityRole.Spinner => true,
            _ => node.IsChecked.HasValue || node.IsExpanded.HasValue
        };
        if (supportsAction)
            interfaces.Add(AtSpiActionInterface);

        bool supportsText = node.Role switch
        {
            MacAccessibilityRole.TextBox => true,
            MacAccessibilityRole.Text => true,
            MacAccessibilityRole.Document => true,
            MacAccessibilityRole.Tooltip => true,
            MacAccessibilityRole.StatusBar => true,
            MacAccessibilityRole.Link => true,
            MacAccessibilityRole.Spinner => true,
            MacAccessibilityRole.ComboBox => true,
            MacAccessibilityRole.TitleBar => true,
            MacAccessibilityRole.Header => true,
            MacAccessibilityRole.HeaderItem => true,
            MacAccessibilityRole.DataItem => true,
            _ => false
        };
        if (supportsText)
            interfaces.Add(AtSpiTextInterface);

        bool supportsEditableText = !node.IsReadOnly &&
            (node.Role == MacAccessibilityRole.TextBox ||
             node.Role == MacAccessibilityRole.Spinner ||
             (node.Role == MacAccessibilityRole.Document && node.IsFocusable));
        if (supportsEditableText)
            interfaces.Add(AtSpiEditableTextInterface);

        bool supportsValue = node.Role == MacAccessibilityRole.Slider ||
            node.Role == MacAccessibilityRole.ProgressBar ||
            node.Role == MacAccessibilityRole.ScrollBar ||
            node.Role == MacAccessibilityRole.Spinner;
        if (supportsValue)
            interfaces.Add(AtSpiValueInterface);

        bool supportsSelection = node.CanSelectMultiple || node.Role switch
        {
            MacAccessibilityRole.List => true,
            MacAccessibilityRole.Tree => true,
            MacAccessibilityRole.Tab => true,
            MacAccessibilityRole.ComboBox => true,
            MacAccessibilityRole.Menu => true,
            MacAccessibilityRole.MenuBar => true,
            MacAccessibilityRole.DataGrid => true,
            MacAccessibilityRole.Calendar => true,
            _ => false
        };
        if (supportsSelection)
            interfaces.Add(AtSpiSelectionInterface);

        bool supportsTable = node.Role == MacAccessibilityRole.DataGrid ||
            node.Role == MacAccessibilityRole.Calendar ||
            node.RowCount > 0 ||
            node.ColumnCount > 0;
        if (supportsTable)
            interfaces.Add(AtSpiTableInterface);

        if (node.Role == MacAccessibilityRole.DataItem || node.RowIndex >= 0 || node.ColumnIndex >= 0)
            interfaces.Add(AtSpiTableCellInterface);

        if (node.Role == MacAccessibilityRole.Document)
            interfaces.Add(AtSpiDocumentInterface);

        if (node.Role == MacAccessibilityRole.Image || node.Role == MacAccessibilityRole.Chart)
            interfaces.Add(AtSpiImageInterface);

        return interfaces;
    }

    /// <summary>
    /// Computes the AT-SPI2 state set strings for a <see cref="MacAccessibilityNode"/>.
    /// </summary>
    public static IReadOnlyList<string> BuildAtSpiStates(MacAccessibilityNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));

        var states = new List<string>(14)
        {
            "visible",
            "showing"
        };

        if (node.IsEnabled)
        {
            states.Add("enabled");
            states.Add("sensitive");
        }

        if (node.IsFocusable)
            states.Add("focusable");

        if (node.IsFocused)
            states.Add("focused");

        if (node.IsChecked.HasValue)
        {
            states.Add("checkable");
            if (node.IsChecked.Value)
                states.Add("checked");
        }

        bool isSelectableRole = node.Role == MacAccessibilityRole.ListItem ||
            node.Role == MacAccessibilityRole.TreeItem ||
            node.Role == MacAccessibilityRole.TabItem ||
            node.Role == MacAccessibilityRole.DataItem ||
            node.Role == MacAccessibilityRole.MenuItem ||
            node.Role == MacAccessibilityRole.RadioButton;
        if (isSelectableRole || node.IsSelected)
            states.Add("selectable");

        if (node.IsSelected)
            states.Add("selected");

        if (node.CanSelectMultiple)
            states.Add("multi-selectable");

        if (node.IsExpanded.HasValue)
        {
            states.Add("expandable");
            states.Add(node.IsExpanded.Value ? "expanded" : "collapsed");
        }

        bool isEditableTextRole = node.Role == MacAccessibilityRole.TextBox ||
            node.Role == MacAccessibilityRole.Spinner ||
            (node.Role == MacAccessibilityRole.Document && node.IsFocusable);
        if (node.IsReadOnly)
        {
            states.Add("read-only");
        }
        else if (isEditableTextRole)
        {
            states.Add("editable");
        }

        if (node.Role == MacAccessibilityRole.TextBox)
        {
            bool isMultiLine = node.IsVerticallyScrollable ||
                (node.Value != null && (node.Value.IndexOf('\n') >= 0 || node.Value.IndexOf('\r') >= 0)) ||
                node.Bounds.Height >= 60f;
            states.Add(isMultiLine ? "multi-line" : "single-line");
        }
        else if (node.Role == MacAccessibilityRole.Document)
        {
            states.Add("multi-line");
        }
        else if (node.Role == MacAccessibilityRole.Spinner)
        {
            states.Add("single-line");
        }

        return states;
    }

    /// <summary>
    /// Recursively projects a <see cref="MacAccessibilityNode"/> into an <see cref="AtSpiAccessibleNode"/>.
    /// </summary>
    public static AtSpiAccessibleNode ProjectNode(
        MacAccessibilityNode node,
        string objectPathPrefix = DefaultObjectPathPrefix)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));

        string safePrefix = NormalizeObjectPathPrefix(objectPathPrefix);
        string objectPath = FormatObjectPath(node.RuntimeId, safePrefix);

        IReadOnlyList<MacAccessibilityNode> sourceChildren = node.Children;
        AtSpiAccessibleNode[] projectedChildren;
        if (sourceChildren.Count == 0)
        {
            projectedChildren = Array.Empty<AtSpiAccessibleNode>();
        }
        else
        {
            projectedChildren = new AtSpiAccessibleNode[sourceChildren.Count];
            for (int i = 0; i < sourceChildren.Count; i++)
                projectedChildren[i] = ProjectNode(sourceChildren[i], safePrefix);
        }

        return new AtSpiAccessibleNode(
            node.RuntimeId,
            objectPath,
            node.Name,
            MapRole(node.Role),
            node.Role,
            node.Bounds,
            node.Value,
            node.HelpText,
            BuildAtSpiStates(node),
            projectedChildren,
            supportedInterfaces: BuildAtSpiInterfaces(node),
            isSelected: node.IsSelected,
            isExpanded: node.IsExpanded,
            rowCount: node.RowCount,
            columnCount: node.ColumnCount,
            automationId: node.AutomationId,
            liveRegionPoliteness: node.LiveRegionPoliteness);
    }

    /// <summary>
    /// Projects the full accessibility tree exposed by <paramref name="provider"/> into AT-SPI2 nodes.
    /// </summary>
    public static AtSpiAccessibleNode? ProjectTree(IMacAccessibilityProvider? provider)
    {
        if (provider == null)
            return null;

        MacAccessibilityNode? root = provider.BuildAccessibilityTree();
        return root != null ? ProjectNode(root) : null;
    }

    /// <summary>
    /// Exports a deterministic, human- and machine-readable AT-SPI2 tree summary string for Linux
    /// screen-reader diagnostics and automated accessibility verification.
    /// </summary>
    public static string ExportAtSpiTreeSummary(IMacAccessibilityProvider? provider)
    {
        AtSpiAccessibleNode? root = ProjectTree(provider);
        if (root == null)
            return string.Empty;

        var sb = new StringBuilder();
        AppendNodeSummary(sb, root, depth: 0);
        return sb.ToString();
    }

    // -------------------------------------------------------------------------
    // Internal Event Translation & Signal Recording / D-Bus Dispatch
    // -------------------------------------------------------------------------

    private void OnProviderAccessibilityEventRaised(MacAccessibilityEventArgs args)
    {
        if (args == null || _disposed)
            return;

        switch (args.Kind)
        {
            case MacAccessibilityEventKind.FocusChanged:
                EmitFocusEvent(args.RuntimeId, isFocused: true, nodeName: args.Name);
                break;

            case MacAccessibilityEventKind.NameChanged:
                EmitPropertyChangedEvent(args.RuntimeId, "accessible-name", args.NewValue ?? args.Name);
                break;

            case MacAccessibilityEventKind.ValueChanged:
                if (args.Role == MacAccessibilityRole.TextBox || args.Role == MacAccessibilityRole.Document)
                {
                    string text = args.NewValue ?? string.Empty;
                    EmitTextChangedEvent(args.RuntimeId, inserted: true, offset: 0, length: text.Length, text: text);
                }
                else
                {
                    EmitPropertyChangedEvent(args.RuntimeId, "accessible-value", args.NewValue);
                }
                break;

            case MacAccessibilityEventKind.SelectionChanged:
                if (args.Node != null &&
                    (args.Role == MacAccessibilityRole.ListItem ||
                     args.Role == MacAccessibilityRole.TreeItem ||
                     args.Role == MacAccessibilityRole.TabItem ||
                     args.Role == MacAccessibilityRole.DataItem ||
                     args.Role == MacAccessibilityRole.RadioButton))
                {
                    EmitStateChangedEvent(args.RuntimeId, "selected", args.Node.IsSelected, args.NewValue ?? args.Name);
                }
                else
                {
                    EmitSignalCore(
                        AtSpiEventObjectInterface,
                        "SelectionChanged",
                        string.Empty,
                        0,
                        0,
                        FormatObjectPath(args.RuntimeId),
                        args.NewValue ?? args.Name);
                }
                break;

            case MacAccessibilityEventKind.ExpandCollapseChanged:
            {
                bool expanded = args.Node?.IsExpanded ??
                    (string.Equals(args.NewValue, "true", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(args.NewValue, "expanded", StringComparison.OrdinalIgnoreCase));
                EmitStateChangedEvent(args.RuntimeId, "expanded", expanded, args.NewValue ?? args.Name);
                break;
            }

            case MacAccessibilityEventKind.ToggleStateChanged:
            {
                bool isChecked = args.Node?.IsChecked ??
                    (string.Equals(args.NewValue, "true", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(args.NewValue, "checked", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(args.NewValue, "on", StringComparison.OrdinalIgnoreCase));
                EmitStateChangedEvent(args.RuntimeId, "checked", isChecked, args.NewValue ?? args.Name);
                break;
            }

            case MacAccessibilityEventKind.StructureChanged:
            {
                bool added = !string.Equals(args.NewValue, "remove", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(args.NewValue, "removed", StringComparison.OrdinalIgnoreCase);
                EmitChildrenChangedEvent(
                    args.RuntimeId,
                    added: added,
                    childIndex: 0,
                    childRuntimeId: args.Node?.RuntimeId ?? 0,
                    childName: args.NewValue ?? args.Name);
                break;
            }

            case MacAccessibilityEventKind.LiveRegionChanged:
            {
                string politeness = string.IsNullOrWhiteSpace(args.Node?.LiveRegionPoliteness)
                    ? "polite"
                    : args.Node!.LiveRegionPoliteness!.Trim();
                int priority = string.Equals(politeness, "assertive", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                EmitSignalCore(
                    AtSpiEventObjectInterface,
                    "Announcement",
                    politeness,
                    priority,
                    0,
                    FormatObjectPath(args.RuntimeId),
                    args.NewValue ?? args.Name);
                break;
            }
        }
    }

    private AtSpiSignalRecord EmitSignalCore(
        string interfaceName,
        string memberName,
        string detail,
        int detail1,
        int detail2,
        string objectPath,
        string? payload)
    {
        var record = new AtSpiSignalRecord(
            interfaceName,
            memberName,
            detail,
            detail1,
            detail2,
            objectPath,
            payload,
            DateTime.UtcNow);

        lock (_signalSync)
        {
            while (_recentSignals.Count >= MaxRecentSignals)
                _recentSignals.Dequeue();
            _recentSignals.Enqueue(record);
        }

        if (PlatformInfo.IsLinux && !_disposed)
            TryDispatchDbusSignal(record);

        return record;
    }

    private unsafe void TryDispatchDbusSignal(AtSpiSignalRecord record)
    {
        lock (_busSync)
        {
            if (_disposed || _dbusConnection == IntPtr.Zero || s_dbusUnavailable)
                return;

            try
            {
                if (DBusNative.dbus_connection_get_is_connected(_dbusConnection) == 0)
                {
                    _lastBusError = "AT-SPI2 D-Bus connection lost.";
                    DisconnectLocked();
                    return;
                }

                SendAtSpiSignalOnConnection(_dbusConnection, record);

                // For focus gains, also emit legacy org.a11y.atspi.Event.Focus::Focus for older screen readers.
                if (string.Equals(record.InterfaceName, AtSpiEventObjectInterface, StringComparison.Ordinal) &&
                    string.Equals(record.MemberName, "StateChanged", StringComparison.Ordinal) &&
                    string.Equals(record.Detail, "focused", StringComparison.Ordinal) &&
                    record.Detail1 != 0)
                {
                    var legacyFocus = new AtSpiSignalRecord(
                        AtSpiEventFocusInterface,
                        "Focus",
                        string.Empty,
                        0,
                        0,
                        record.ObjectPath,
                        record.Payload,
                        record.TimestampUtc);
                    SendAtSpiSignalOnConnection(_dbusConnection, legacyFocus);
                }

                DBusNative.dbus_connection_flush(_dbusConnection);
            }
            catch (DllNotFoundException ex)
            {
                s_dbusUnavailable = true;
                _lastBusError = "libdbus-1.so.3 unavailable while sending signal: " + ex.Message;
            }
            catch (EntryPointNotFoundException ex)
            {
                s_dbusUnavailable = true;
                _lastBusError = "libdbus-1.so.3 entry point missing while sending signal: " + ex.Message;
            }
            catch (Exception ex)
            {
                _lastBusError = "Failed to emit AT-SPI2 D-Bus signal: " + ex.Message;
            }
        }
    }

    private static unsafe void SendAtSpiSignalOnConnection(IntPtr connection, AtSpiSignalRecord record)
    {
        string safePath = string.IsNullOrWhiteSpace(record.ObjectPath) || record.ObjectPath[0] != '/'
            ? DefaultApplicationRootPath
            : record.ObjectPath;

        byte[] pathUtf8 = ToNullTerminatedUtf8(safePath);
        byte[] ifaceUtf8 = ToNullTerminatedUtf8(record.InterfaceName);
        byte[] memberUtf8 = ToNullTerminatedUtf8(record.MemberName);

        IntPtr signal;
        fixed (byte* pPath = pathUtf8)
        fixed (byte* pIface = ifaceUtf8)
        fixed (byte* pMember = memberUtf8)
        {
            signal = DBusNative.dbus_message_new_signal(pPath, pIface, pMember);
        }

        if (signal == IntPtr.Zero)
            return;

        try
        {
            // Canonical AT-SPI2 event signal payload signature: (siiva{sv})
            DBusMessageIter iter = default;
            DBusNative.dbus_message_iter_init_append(signal, ref iter);
            AppendDbusString(ref iter, record.Detail, DBusTypeString);
            AppendDbusInt32(ref iter, record.Detail1);
            AppendDbusInt32(ref iter, record.Detail2);
            AppendDbusVariantString(ref iter, record.Payload ?? string.Empty, DBusTypeString);

            if (OpenDbusContainer(ref iter, DBusTypeArray, "{sv}", out DBusMessageIter propsIter))
                CloseDbusContainer(ref iter, ref propsIter);

            DBusNative.dbus_connection_send(connection, signal, IntPtr.Zero);
        }
        finally
        {
            DBusNative.dbus_message_unref(signal);
        }
    }

    private void DisconnectLocked()
    {
        IntPtr connection = _dbusConnection;
        bool vtableRegistered = _vtableRegistered;
        GCHandle selfHandle = _selfHandle;
#if !NET8_0_OR_GREATER
        GCHandle objectDelegateHandle = _objectDelegateHandle;
        _objectDelegateHandle = default;
#endif

        _dbusConnection = IntPtr.Zero;
        _vtableRegistered = false;
        _selfHandle = default;
        _registeredBusName = null;
        _registeredObjectPath = null;

        if (connection != IntPtr.Zero)
        {
            if (vtableRegistered)
                try { UnregisterDbusObjectPath(connection, DefaultApplicationRootPath); } catch { }
            try { DBusNative.dbus_connection_close(connection); } catch { }
            try { DBusNative.dbus_connection_unref(connection); } catch { }
        }

        if (selfHandle.IsAllocated)
            selfHandle.Free();

#if !NET8_0_OR_GREATER
        if (objectDelegateHandle.IsAllocated)
            objectDelegateHandle.Free();
#endif
    }

    // -------------------------------------------------------------------------
    // AT-SPI2 Bus Discovery, Registry Socket.Embed & Root VTable Handler
    // -------------------------------------------------------------------------

    private static unsafe bool TryResolveAtSpiBusAddress(out string? busAddress, out string? error)
    {
        busAddress = null;
        error = null;

        string? directEnv = Environment.GetEnvironmentVariable("AT_SPI_BUS_ADDRESS");
        if (!string.IsNullOrWhiteSpace(directEnv))
        {
            busAddress = directEnv!.Trim();
            return true;
        }

        string? sessionEnv = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        if (string.IsNullOrWhiteSpace(sessionEnv))
        {
            error = "Neither AT_SPI_BUS_ADDRESS nor DBUS_SESSION_BUS_ADDRESS is set in the environment.";
            return false;
        }

        IntPtr sessionConn = IntPtr.Zero;
        IntPtr msg = IntPtr.Zero;
        IntPtr reply = IntPtr.Zero;
        DBusError err = default;
        bool errInit = false;

        try
        {
            DBusNative.dbus_error_init(ref err);
            errInit = true;

            sessionConn = DBusNative.dbus_bus_get_private(DBusBusSession, ref err);
            if (sessionConn == IntPtr.Zero || DBusNative.dbus_error_is_set(ref err) != 0)
            {
                error = ExtractDbusErrorMessage(ref err, "Failed to open private D-Bus session connection for org.a11y.Bus.");
                return false;
            }

            DBusNative.dbus_connection_set_exit_on_disconnect(sessionConn, 0);
            DBusNative.dbus_error_free(ref err);
            DBusNative.dbus_error_init(ref err);

            byte[] destUtf8 = ToNullTerminatedUtf8(AtSpiBusServiceName);
            byte[] pathUtf8 = ToNullTerminatedUtf8(AtSpiBusObjectPath);
            byte[] ifaceUtf8 = ToNullTerminatedUtf8(AtSpiBusInterfaceName);
            byte[] methodUtf8 = ToNullTerminatedUtf8("GetAddress");

            fixed (byte* pDest = destUtf8)
            fixed (byte* pPath = pathUtf8)
            fixed (byte* pIface = ifaceUtf8)
            fixed (byte* pMethod = methodUtf8)
            {
                msg = DBusNative.dbus_message_new_method_call(pDest, pPath, pIface, pMethod);
            }

            if (msg == IntPtr.Zero)
            {
                error = "Failed to allocate org.a11y.Bus.GetAddress D-Bus method call.";
                return false;
            }

            reply = DBusNative.dbus_connection_send_with_reply_and_block(sessionConn, msg, DbusCallTimeoutMs, ref err);
            if (reply == IntPtr.Zero || DBusNative.dbus_error_is_set(ref err) != 0)
            {
                error = ExtractDbusErrorMessage(ref err, "org.a11y.Bus.GetAddress call failed.");
                return false;
            }

            if (DBusNative.dbus_message_get_type(reply) == DBusMessageTypeError)
            {
                error = "org.a11y.Bus.GetAddress returned a D-Bus error reply.";
                return false;
            }

            DBusMessageIter iter = default;
            if (DBusNative.dbus_message_iter_init(reply, ref iter) != 0 &&
                TryReadDbusString(ref iter, out string resolved) &&
                !string.IsNullOrWhiteSpace(resolved))
            {
                busAddress = resolved.Trim();
                return true;
            }

            error = "org.a11y.Bus.GetAddress returned an empty accessibility bus address.";
            return false;
        }
        finally
        {
            if (errInit)
                try { DBusNative.dbus_error_free(ref err); } catch { }
            if (reply != IntPtr.Zero)
                try { DBusNative.dbus_message_unref(reply); } catch { }
            if (msg != IntPtr.Zero)
                try { DBusNative.dbus_message_unref(msg); } catch { }
            if (sessionConn != IntPtr.Zero)
            {
                try { DBusNative.dbus_connection_close(sessionConn); } catch { }
                try { DBusNative.dbus_connection_unref(sessionConn); } catch { }
            }
        }
    }

    private static unsafe void TryEmbedInAtSpiRegistry(IntPtr connection, string uniqueBusName, string rootObjectPath)
    {
        IntPtr msg = IntPtr.Zero;
        IntPtr reply = IntPtr.Zero;
        DBusError err = default;
        bool errInit = false;

        try
        {
            DBusNative.dbus_error_init(ref err);
            errInit = true;

            byte[] destUtf8 = ToNullTerminatedUtf8(AtSpiRegistryServiceName);
            byte[] pathUtf8 = ToNullTerminatedUtf8(DefaultApplicationRootPath);
            byte[] ifaceUtf8 = ToNullTerminatedUtf8(AtSpiSocketInterfaceName);
            byte[] methodUtf8 = ToNullTerminatedUtf8("Embed");

            fixed (byte* pDest = destUtf8)
            fixed (byte* pPath = pathUtf8)
            fixed (byte* pIface = ifaceUtf8)
            fixed (byte* pMethod = methodUtf8)
            {
                msg = DBusNative.dbus_message_new_method_call(pDest, pPath, pIface, pMethod);
            }

            if (msg == IntPtr.Zero)
                return;

            DBusMessageIter iter = default;
            DBusNative.dbus_message_iter_init_append(msg, ref iter);
            if (!OpenDbusContainer(ref iter, DBusTypeStruct, null, out DBusMessageIter plugIter))
                return;

            AppendDbusString(ref plugIter, uniqueBusName, DBusTypeString);
            AppendDbusString(ref plugIter, rootObjectPath, DBusTypeObjectPath);
            CloseDbusContainer(ref iter, ref plugIter);

            reply = DBusNative.dbus_connection_send_with_reply_and_block(connection, msg, DbusCallTimeoutMs, ref err);
        }
        catch
        {
            // Registry embedding is best-effort; signal emission stays operational on the bus.
        }
        finally
        {
            if (errInit)
                try { DBusNative.dbus_error_free(ref err); } catch { }
            if (reply != IntPtr.Zero)
                try { DBusNative.dbus_message_unref(reply); } catch { }
            if (msg != IntPtr.Zero)
                try { DBusNative.dbus_message_unref(msg); } catch { }
        }
    }

    private unsafe int HandleAtSpiObjectMessage(IntPtr connection, IntPtr message)
    {
        if (connection == IntPtr.Zero || message == IntPtr.Zero || _disposed)
            return DBusHandlerResultNotYetHandled;

        if (DBusNative.dbus_message_get_type(message) != DBusMessageTypeMethodCall)
            return DBusHandlerResultNotYetHandled;

        string iface = PtrToUtf8String(DBusNative.dbus_message_get_interface(message));
        string member = PtrToUtf8String(DBusNative.dbus_message_get_member(message));
        bool noIface = string.IsNullOrEmpty(iface);

        if ((noIface || string.Equals(iface, DbusIntrospectableInterfaceName, StringComparison.Ordinal)) &&
            string.Equals(member, "Introspect", StringComparison.Ordinal))
        {
            SendDbusStringReply(connection, message, AtSpiRootIntrospectionXml);
            return DBusHandlerResultHandled;
        }

        if (string.Equals(iface, DbusPeerInterfaceName, StringComparison.Ordinal) &&
            string.Equals(member, "Ping", StringComparison.Ordinal))
        {
            SendDbusEmptyReply(connection, message);
            return DBusHandlerResultHandled;
        }

        if (noIface || string.Equals(iface, DbusPropertiesInterfaceName, StringComparison.Ordinal))
        {
            if (string.Equals(member, "Get", StringComparison.Ordinal))
            {
                HandleAtSpiPropertyGet(connection, message);
                return DBusHandlerResultHandled;
            }

            if (string.Equals(member, "GetAll", StringComparison.Ordinal))
            {
                HandleAtSpiPropertyGetAll(connection, message);
                return DBusHandlerResultHandled;
            }

            if (string.Equals(member, "Set", StringComparison.Ordinal))
            {
                HandleAtSpiPropertySet(connection, message);
                return DBusHandlerResultHandled;
            }
        }

        if (noIface || string.Equals(iface, AtSpiAccessibleInterface, StringComparison.Ordinal))
        {
            switch (member)
            {
                case "GetRole":
                    SendDbusUInt32Reply(connection, message, AtSpiRoleApplicationId);
                    return DBusHandlerResultHandled;

                case "GetRoleName":
                case "GetLocalizedRoleName":
                    SendDbusStringReply(connection, message, "application");
                    return DBusHandlerResultHandled;

                case "GetInterfaces":
                    SendDbusStringArrayReply(connection, message, new[] { AtSpiAccessibleInterface, AtSpiApplicationInterface });
                    return DBusHandlerResultHandled;

                case "GetState":
                    SendDbusUInt32ArrayReply(connection, message, new[] { 0u, 0u });
                    return DBusHandlerResultHandled;

                case "GetAttributes":
                    SendDbusEmptyStringDictReply(connection, message);
                    return DBusHandlerResultHandled;
            }
        }

        return DBusHandlerResultNotYetHandled;
    }

    private unsafe void HandleAtSpiPropertyGet(IntPtr connection, IntPtr message)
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

        IntPtr reply = DBusNative.dbus_message_new_method_return(message);
        if (reply == IntPtr.Zero)
            return;

        try
        {
            DBusMessageIter replyIter = default;
            DBusNative.dbus_message_iter_init_append(reply, ref replyIter);
            if (!TryAppendRootPropertyVariant(ref replyIter, requestedIface, propertyName))
            {
                SendDbusErrorReply(connection, message, DbusErrorUnknownProperty, "Unknown AT-SPI2 root property.");
                return;
            }

            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private unsafe void HandleAtSpiPropertyGetAll(IntPtr connection, IntPtr message)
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
                    string.Equals(requestedIface, AtSpiAccessibleInterface, StringComparison.Ordinal))
                {
                    AppendRootPropertyDictEntry(ref dictIter, AtSpiAccessibleInterface, "Name");
                    AppendRootPropertyDictEntry(ref dictIter, AtSpiAccessibleInterface, "Description");
                    AppendRootPropertyDictEntry(ref dictIter, AtSpiAccessibleInterface, "ChildCount");
                    AppendRootPropertyDictEntry(ref dictIter, AtSpiAccessibleInterface, "Locale");
                }

                if (string.IsNullOrEmpty(requestedIface) ||
                    string.Equals(requestedIface, AtSpiApplicationInterface, StringComparison.Ordinal))
                {
                    AppendRootPropertyDictEntry(ref dictIter, AtSpiApplicationInterface, "ToolkitName");
                    AppendRootPropertyDictEntry(ref dictIter, AtSpiApplicationInterface, "Version");
                    AppendRootPropertyDictEntry(ref dictIter, AtSpiApplicationInterface, "AtspiVersion");
                    AppendRootPropertyDictEntry(ref dictIter, AtSpiApplicationInterface, "Id");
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

    private unsafe void HandleAtSpiPropertySet(IntPtr connection, IntPtr message)
    {
        DBusMessageIter iter = default;
        if (DBusNative.dbus_message_iter_init(message, ref iter) != 0 &&
            TryReadDbusString(ref iter, out string requestedIface) &&
            DBusNative.dbus_message_iter_next(ref iter) != 0 &&
            TryReadDbusString(ref iter, out string propertyName) &&
            string.Equals(requestedIface, AtSpiApplicationInterface, StringComparison.Ordinal) &&
            string.Equals(propertyName, "Id", StringComparison.Ordinal) &&
            DBusNative.dbus_message_iter_next(ref iter) != 0 &&
            DBusNative.dbus_message_iter_get_arg_type(ref iter) == DBusTypeVariant)
        {
            DBusMessageIter varIter = default;
            DBusNative.dbus_message_iter_recurse(ref iter, ref varIter);
            if (DBusNative.dbus_message_iter_get_arg_type(ref varIter) == DBusTypeInt32)
            {
                int nextId = 0;
                DBusNative.dbus_message_iter_get_basic(ref varIter, &nextId);
                _applicationId = nextId;
            }
        }

        SendDbusEmptyReply(connection, message);
    }

    private unsafe void AppendRootPropertyDictEntry(ref DBusMessageIter dictIter, string ifaceName, string propertyName)
    {
        if (!OpenDbusContainer(ref dictIter, DBusTypeDictEntry, null, out DBusMessageIter entryIter))
            return;

        AppendDbusString(ref entryIter, propertyName, DBusTypeString);
        TryAppendRootPropertyVariant(ref entryIter, ifaceName, propertyName);
        CloseDbusContainer(ref dictIter, ref entryIter);
    }

    private unsafe bool TryAppendRootPropertyVariant(ref DBusMessageIter parentIter, string ifaceName, string propertyName)
    {
        if (string.IsNullOrEmpty(ifaceName) || string.Equals(ifaceName, AtSpiAccessibleInterface, StringComparison.Ordinal))
        {
            switch (propertyName)
            {
                case "Name":
                    return AppendDbusVariantString(ref parentIter, _applicationName, DBusTypeString);
                case "Description":
                    return AppendDbusVariantString(ref parentIter, "MacUI.Sharp Application", DBusTypeString);
                case "ChildCount":
                    return AppendDbusVariantInt32(ref parentIter, Provider != null ? 1 : 0);
                case "Locale":
                    return AppendDbusVariantString(ref parentIter, CultureInfo.CurrentUICulture.Name, DBusTypeString);
            }
        }

        if (string.IsNullOrEmpty(ifaceName) || string.Equals(ifaceName, AtSpiApplicationInterface, StringComparison.Ordinal))
        {
            switch (propertyName)
            {
                case "ToolkitName":
                    return AppendDbusVariantString(ref parentIter, "MacUI.Sharp", DBusTypeString);
                case "Version":
                    return AppendDbusVariantString(ref parentIter, "0.8.0-rc.4", DBusTypeString);
                case "AtspiVersion":
                    return AppendDbusVariantString(ref parentIter, "2.1", DBusTypeString);
                case "Id":
                    return AppendDbusVariantInt32(ref parentIter, _applicationId);
            }
        }

        return false;
    }

    // -------------------------------------------------------------------------
    // NativeAOT [UnmanagedCallersOnly] (NET8+) & Pinned Delegate (net48)
    // -------------------------------------------------------------------------

#if NET8_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int NativeAtSpiObjectMessageHandler(IntPtr connection, IntPtr message, IntPtr userData)
    {
        try
        {
            if (userData == IntPtr.Zero)
                return DBusHandlerResultNotYetHandled;

            GCHandle handle = GCHandle.FromIntPtr(userData);
            if (handle.IsAllocated && handle.Target is LinuxAccessibilityBridge self)
                return self.HandleAtSpiObjectMessage(connection, message);
        }
        catch
        {
        }

        return DBusHandlerResultNotYetHandled;
    }
#else
    private int HandleAtSpiObjectMessageNative(IntPtr connection, IntPtr message, IntPtr userData)
    {
        _ = userData;
        try
        {
            return HandleAtSpiObjectMessage(connection, message);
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

    private static unsafe void SendDbusUInt32Reply(IntPtr connection, IntPtr request, uint value)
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
            AppendDbusUInt32(ref iter, value);
            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private static unsafe void SendDbusStringArrayReply(IntPtr connection, IntPtr request, string[] values)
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
            if (OpenDbusContainer(ref iter, DBusTypeArray, "s", out DBusMessageIter arrIter))
            {
                for (int i = 0; i < values.Length; i++)
                    AppendDbusString(ref arrIter, values[i], DBusTypeString);
                CloseDbusContainer(ref iter, ref arrIter);
            }

            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private static unsafe void SendDbusUInt32ArrayReply(IntPtr connection, IntPtr request, uint[] values)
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
            if (OpenDbusContainer(ref iter, DBusTypeArray, "u", out DBusMessageIter arrIter))
            {
                for (int i = 0; i < values.Length; i++)
                    AppendDbusUInt32(ref arrIter, values[i]);
                CloseDbusContainer(ref iter, ref arrIter);
            }

            SendAndFlushDbusMessage(connection, reply);
        }
        finally
        {
            DBusNative.dbus_message_unref(reply);
        }
    }

    private static unsafe void SendDbusEmptyStringDictReply(IntPtr connection, IntPtr request)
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
            if (OpenDbusContainer(ref iter, DBusTypeArray, "{ss}", out DBusMessageIter dictIter))
                CloseDbusContainer(ref iter, ref dictIter);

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

    private static unsafe bool AppendDbusVariantInt32(ref DBusMessageIter parentIter, int value)
    {
        if (!OpenDbusContainer(ref parentIter, DBusTypeVariant, "i", out DBusMessageIter varIter))
            return false;

        bool ok = AppendDbusInt32(ref varIter, value);
        return CloseDbusContainer(ref parentIter, ref varIter) && ok;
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

    private static string ExtractDbusErrorMessage(ref DBusError err, string fallback)
    {
        string name = PtrToUtf8String(err.Name);
        string msg = PtrToUtf8String(err.Message);
        if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(msg))
            return string.Format(CultureInfo.InvariantCulture, "{0}: {1}", name, msg);
        if (!string.IsNullOrWhiteSpace(msg))
            return msg;
        if (!string.IsNullOrWhiteSpace(name))
            return name;
        return fallback;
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
    // Summary & Object Path Formatting Helpers
    // -------------------------------------------------------------------------

    private static string NormalizeObjectPathPrefix(string? objectPathPrefix)
    {
        if (string.IsNullOrWhiteSpace(objectPathPrefix))
            return DefaultObjectPathPrefix;

        string trimmed = objectPathPrefix!.Trim().TrimEnd('/');
        if (trimmed.Length == 0)
            return string.Empty;

        return trimmed[0] == '/' ? trimmed : "/" + trimmed;
    }

    private static string FormatObjectPath(int runtimeId, string objectPathPrefix = DefaultObjectPathPrefix)
    {
        string safePrefix = NormalizeObjectPathPrefix(objectPathPrefix);
        string idSegment = runtimeId >= 0
            ? runtimeId.ToString(CultureInfo.InvariantCulture)
            : "n" + (-(long)runtimeId).ToString(CultureInfo.InvariantCulture);

        return string.Format(CultureInfo.InvariantCulture, "{0}/{1}", safePrefix, idSegment);
    }

    private static void AppendNodeSummary(StringBuilder sb, AtSpiAccessibleNode node, int depth)
    {
        if (sb.Length > 0)
            sb.Append('\n');

        sb.Append(' ', depth * 2);
        sb.Append('[');
        sb.Append(node.AtSpiRole);
        sb.Append("] \"");
        sb.Append(EscapeQuoted(node.Name));
        sb.Append("\" id=");
        sb.Append(node.RuntimeId.ToString(CultureInfo.InvariantCulture));
        sb.Append(" path=");
        sb.Append(node.ObjectPath);
        sb.Append(string.Format(
            CultureInfo.InvariantCulture,
            " bounds=({0:0.##},{1:0.##},{2:0.##},{3:0.##})",
            node.Bounds.X,
            node.Bounds.Y,
            node.Bounds.Width,
            node.Bounds.Height));

        if (node.States.Count > 0)
        {
            sb.Append(" states=[");
            for (int i = 0; i < node.States.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(node.States[i]);
            }
            sb.Append(']');
        }

        if (!string.IsNullOrEmpty(node.Value))
        {
            sb.Append(" value=\"");
            sb.Append(EscapeQuoted(node.Value!));
            sb.Append('"');
        }

        if (!string.IsNullOrEmpty(node.Description))
        {
            sb.Append(" desc=\"");
            sb.Append(EscapeQuoted(node.Description!));
            sb.Append('"');
        }

        if (!string.IsNullOrEmpty(node.AutomationId))
        {
            sb.Append(" automationId=\"");
            sb.Append(EscapeQuoted(node.AutomationId!));
            sb.Append('"');
        }

        if (!string.IsNullOrEmpty(node.LiveRegionPoliteness))
        {
            sb.Append(" live=\"");
            sb.Append(EscapeQuoted(node.LiveRegionPoliteness!));
            sb.Append('"');
        }

        if (node.RowCount > 0 || node.ColumnCount > 0)
        {
            sb.Append(string.Format(
                CultureInfo.InvariantCulture,
                " grid={0}x{1}",
                node.RowCount,
                node.ColumnCount));
        }

        for (int i = 0; i < node.Children.Count; i++)
            AppendNodeSummary(sb, node.Children[i], depth + 1);
    }

    private static string EscapeQuoted(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
    }

    // -------------------------------------------------------------------------
    // Native libdbus-1.so.3 Interop Types & P/Invokes (5-TFM & NativeAOT Safe)
    // -------------------------------------------------------------------------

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

        [DllImport(LibDbus, EntryPoint = "dbus_connection_open_private", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_connection_open_private(byte* address, ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_bus_register", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_bus_register(IntPtr connection, ref DBusError error);

        [DllImport(LibDbus, EntryPoint = "dbus_bus_get_unique_name", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_bus_get_unique_name(IntPtr connection);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_set_exit_on_disconnect", CallingConvention = CallingConvention.Cdecl)]
        public static extern void dbus_connection_set_exit_on_disconnect(IntPtr connection, int exitOnDisconnect);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_get_is_connected", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_get_is_connected(IntPtr connection);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_register_object_path", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_register_object_path(
            IntPtr connection,
            byte* path,
            ref DBusObjectPathVTable vtable,
            IntPtr userData);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_unregister_object_path", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_unregister_object_path(IntPtr connection, byte* path);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_send", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_connection_send(IntPtr connection, IntPtr message, IntPtr clientSerial);

        [DllImport(LibDbus, EntryPoint = "dbus_connection_send_with_reply_and_block", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr dbus_connection_send_with_reply_and_block(
            IntPtr connection,
            IntPtr message,
            int timeoutMilliseconds,
            ref DBusError error);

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

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_open_container", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_open_container(ref DBusMessageIter iter, int type, byte* containedSignature, ref DBusMessageIter sub);

        [DllImport(LibDbus, EntryPoint = "dbus_message_iter_close_container", CallingConvention = CallingConvention.Cdecl)]
        public static extern int dbus_message_iter_close_container(ref DBusMessageIter iter, ref DBusMessageIter sub);
    }
}

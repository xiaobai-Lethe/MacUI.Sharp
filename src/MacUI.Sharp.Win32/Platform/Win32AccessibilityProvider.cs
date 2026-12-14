using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Windows UI Automation provider option flags (<c>UIAutomationCore.h</c>).
/// </summary>
[Flags]
[ComVisible(true)]
public enum UiaProviderOptions
{
    ClientSideProvider = 0x0001,
    ServerSideProvider = 0x0002,
    NonClientAreaProvider = 0x0004,
    OverrideProvider = 0x0008,
    ProviderOwnsSetFocus = 0x0010,
    UseComThreading = 0x0020
}

/// <summary>
/// Windows UI Automation fragment tree navigation directions (<c>UIAutomationCore.h</c>).
/// </summary>
[ComVisible(true)]
public enum UiaNavigateDirection
{
    Parent = 0,
    NextSibling = 1,
    PreviousSibling = 2,
    FirstChild = 3,
    LastChild = 4
}

/// <summary>
/// Windows UI Automation toggle state values (<c>UIAutomationCore.h</c>).
/// </summary>
[ComVisible(true)]
public enum UiaToggleState
{
    Off = 0,
    On = 1,
    Indeterminate = 2
}

/// <summary>
/// Windows UI Automation bounding rectangle structure in physical screen coordinates (<c>UIAutomationCore.h</c>).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
[ComVisible(true)]
public struct UiaRect
{
    public double left;
    public double top;
    public double width;
    public double height;

    public UiaRect(double left, double top, double width, double height)
    {
        this.left = left;
        this.top = top;
        this.width = width;
        this.height = height;
    }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IRawElementProviderSimple</c>.
/// </summary>
[ComImport]
[ComVisible(true)]
[Guid("D6DD68D1-86FD-4332-8666-9ABEDEA2D24C")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IRawElementProviderSimple
{
    UiaProviderOptions ProviderOptions { get; }

    [return: MarshalAs(UnmanagedType.IUnknown)]
    object? GetPatternProvider(int patternId);

    object? GetPropertyValue(int propertyId);

    IRawElementProviderSimple? HostRawElementProvider { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IRawElementProviderFragment</c>.
/// </summary>
[ComImport]
[ComVisible(true)]
[Guid("F7063DA8-8359-439C-9297-BBC5299A7D87")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IRawElementProviderFragment
{
    IRawElementProviderFragment? Navigate(UiaNavigateDirection direction);

    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_I4)]
    int[]? GetRuntimeId();

    UiaRect BoundingRectangle { get; }

    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_UNKNOWN)]
    object[]? GetEmbeddedFragmentRoots();

    void SetFocus();

    IRawElementProviderFragmentRoot? FragmentRoot { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IRawElementProviderFragmentRoot</c>.
/// </summary>
[ComImport]
[ComVisible(true)]
[Guid("620CE2A5-AB8F-40A9-86CB-DE3C75599B58")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IRawElementProviderFragmentRoot
{
    IRawElementProviderFragment? ElementProviderFromPoint(double x, double y);

    IRawElementProviderFragment? GetFocus();
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IInvokeProvider</c> (<c>UIA_InvokePatternId = 10000</c>).
/// </summary>
[ComImport]
[ComVisible(true)]
[Guid("54FCB24B-E18E-47A2-B4D3-ECCBE77599A2")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IInvokeProvider
{
    void Invoke();
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IToggleProvider</c> (<c>UIA_TogglePatternId = 10015</c>).
/// </summary>
[ComImport]
[ComVisible(true)]
[Guid("56D00BD0-C4F4-433C-A836-1A52A57E0892")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IToggleProvider
{
    void Toggle();

    UiaToggleState ToggleState { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IValueProvider</c> (<c>UIA_ValuePatternId = 10002</c>).
/// </summary>
[ComImport]
[ComVisible(true)]
[Guid("C7935180-6FB3-4201-B174-7DF73ADBF64A")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IValueProvider
{
    void SetValue([MarshalAs(UnmanagedType.LPWStr)] string value);

    string Value { [return: MarshalAs(UnmanagedType.BStr)] get; }

    bool IsReadOnly { [return: MarshalAs(UnmanagedType.Bool)] get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IRangeValueProvider</c> (<c>UIA_RangeValuePatternId = 10003</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
[ComImport]
[ComVisible(true)]
[Guid("36DC7AEF-33E6-4691-AFE1-2BE7274B3D33")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IRangeValueProvider
{
    void SetValue(double value);

    double Value { get; }

    bool IsReadOnly { [return: MarshalAs(UnmanagedType.Bool)] get; }

    double Maximum { get; }

    double Minimum { get; }

    double LargeChange { get; }

    double SmallChange { get; }
}

/// <summary>
/// COM-visible Windows UI Automation root provider bridging <see cref="IMacAccessibilityProvider"/>
/// snapshots and <see cref="IMacAccessibilityActionProvider"/> control actions to screen readers
/// (Windows Narrator, NVDA, Inspect) via <c>WM_GETOBJECT</c> and <c>uiautomationcore.dll</c>.
/// </summary>
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
public sealed class Win32AccessibilityProvider :
    IRawElementProviderSimple,
    IRawElementProviderFragment,
    IRawElementProviderFragmentRoot
{
    /// <summary>
    /// Standard <c>WM_GETOBJECT</c> <c>lParam</c> identifier requesting the root UI Automation provider.
    /// </summary>
    public const int UiaRootObjectId = -25;

    // UIA Pattern IDs (UIAutomationClient.h)
    public const int UiaInvokePatternId = 10000;
    public const int UiaValuePatternId = 10002;
    public const int UiaRangeValuePatternId = 10003;
    public const int UiaTogglePatternId = 10015;

    // UIA Property IDs (UIAutomationClient.h)
    public const int UiaRuntimeIdPropertyId = 30000;
    public const int UiaBoundingRectanglePropertyId = 30001;
    public const int UiaControlTypePropertyId = 30003;
    public const int UiaNamePropertyId = 30005;
    public const int UiaHasKeyboardFocusPropertyId = 30008;
    public const int UiaIsKeyboardFocusablePropertyId = 30009;
    public const int UiaIsEnabledPropertyId = 30010;
    public const int UiaHelpTextPropertyId = 30013;
    public const int UiaIsControlElementPropertyId = 30016;
    public const int UiaIsContentElementPropertyId = 30017;
    public const int UiaValueValuePropertyId = 30045;
    public const int UiaValueIsReadOnlyPropertyId = 30046;
    public const int UiaRangeValueValuePropertyId = 30047;
    public const int UiaRangeValueIsReadOnlyPropertyId = 30048;
    public const int UiaRangeValueMinimumPropertyId = 30049;
    public const int UiaRangeValueMaximumPropertyId = 30050;
    public const int UiaRangeValueLargeChangePropertyId = 30051;
    public const int UiaRangeValueSmallChangePropertyId = 30052;
    public const int UiaToggleToggleStatePropertyId = 30086;

    // UIA ControlType IDs (UIAutomationClient.h)
    public const int UiaButtonControlTypeId = 50000;
    public const int UiaCheckBoxControlTypeId = 50002;
    public const int UiaComboBoxControlTypeId = 50003;
    public const int UiaEditControlTypeId = 50004;
    public const int UiaHyperlinkControlTypeId = 50005;
    public const int UiaImageControlTypeId = 50006;
    public const int UiaListItemControlTypeId = 50007;
    public const int UiaListControlTypeId = 50008;
    public const int UiaMenuControlTypeId = 50009;
    public const int UiaMenuItemControlTypeId = 50011;
    public const int UiaProgressBarControlTypeId = 50012;
    public const int UiaRadioButtonControlTypeId = 50013;
    public const int UiaScrollBarControlTypeId = 50014;
    public const int UiaSliderControlTypeId = 50015;
    public const int UiaTabControlTypeId = 50018;
    public const int UiaTabItemControlTypeId = 50019;
    public const int UiaTextControlTypeId = 50020;
    public const int UiaToolBarControlTypeId = 50021;
    public const int UiaTreeControlTypeId = 50023;
    public const int UiaTreeItemControlTypeId = 50024;
    public const int UiaCustomControlTypeId = 50025;
    public const int UiaGroupControlTypeId = 50026;
    public const int UiaWindowControlTypeId = 50032;
    public const int UiaPaneControlTypeId = 50033;

    // AppendRuntimeId sentinel used by UI Automation for non-HWND fragments
    internal const int UiaAppendRuntimeId = 3;

    private readonly IntPtr _hwnd;
    private volatile Func<IMacAccessibilityProvider?>? _providerAccessor;
    private volatile Func<float>? _dpiScaleAccessor;
    private int _disconnectedFlag;
    private volatile bool _disconnected;

    public Win32AccessibilityProvider(
        IntPtr hwnd,
        IMacAccessibilityProvider provider,
        float dpiScale = 1f)
        : this(hwnd, () => provider, () => dpiScale)
    {
        if (provider == null)
            throw new ArgumentNullException(nameof(provider));
    }

    public Win32AccessibilityProvider(
        IntPtr hwnd,
        Func<IMacAccessibilityProvider?> providerAccessor,
        Func<float>? dpiScaleAccessor = null)
    {
        _hwnd = hwnd;
        _providerAccessor = providerAccessor ?? throw new ArgumentNullException(nameof(providerAccessor));
        _dpiScaleAccessor = dpiScaleAccessor ?? (() => 1f);
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="Disconnect"/> has been invoked during window teardown.
    /// </summary>
    public bool IsDisconnected => _disconnected;

    [DllImport(Win32Native.UiAutomationCore)]
    private static extern IntPtr UiaReturnRawElementProvider(
        IntPtr hwnd,
        IntPtr wParam,
        IntPtr lParam,
        [MarshalAs(UnmanagedType.Interface)] IRawElementProviderSimple? el);

    [DllImport(Win32Native.UiAutomationCore)]
    private static extern int UiaHostProviderFromHwnd(
        IntPtr hwnd,
        [MarshalAs(UnmanagedType.Interface)] out IRawElementProviderSimple? ppProvider);

    [DllImport(Win32Native.UiAutomationCore)]
    private static extern int UiaDisconnectProvider(
        [MarshalAs(UnmanagedType.Interface)] IRawElementProviderSimple? pProvider);

    /// <summary>
    /// Maps a semantic <see cref="MacAccessibilityRole"/> to the corresponding Windows UI Automation
    /// <c>UIA_*ControlTypeId</c> constant (<c>50000..50033</c>).
    /// </summary>
    public static int MapAccessibilityRoleToUiaControlType(MacAccessibilityRole role) => role switch
    {
        MacAccessibilityRole.Window => UiaWindowControlTypeId,
        MacAccessibilityRole.Pane => UiaPaneControlTypeId,
        MacAccessibilityRole.Button => UiaButtonControlTypeId,
        MacAccessibilityRole.CheckBox => UiaCheckBoxControlTypeId,
        MacAccessibilityRole.RadioButton => UiaRadioButtonControlTypeId,
        MacAccessibilityRole.ToggleSwitch => UiaCheckBoxControlTypeId,
        MacAccessibilityRole.TextBox => UiaEditControlTypeId,
        MacAccessibilityRole.Text => UiaTextControlTypeId,
        MacAccessibilityRole.Slider => UiaSliderControlTypeId,
        MacAccessibilityRole.ProgressBar => UiaProgressBarControlTypeId,
        MacAccessibilityRole.List => UiaListControlTypeId,
        MacAccessibilityRole.ListItem => UiaListItemControlTypeId,
        MacAccessibilityRole.Tree => UiaTreeControlTypeId,
        MacAccessibilityRole.TreeItem => UiaTreeItemControlTypeId,
        MacAccessibilityRole.Tab => UiaTabControlTypeId,
        MacAccessibilityRole.TabItem => UiaTabItemControlTypeId,
        MacAccessibilityRole.Menu => UiaMenuControlTypeId,
        MacAccessibilityRole.MenuItem => UiaMenuItemControlTypeId,
        MacAccessibilityRole.ComboBox => UiaComboBoxControlTypeId,
        MacAccessibilityRole.Dialog => UiaWindowControlTypeId,
        MacAccessibilityRole.ScrollBar => UiaScrollBarControlTypeId,
        MacAccessibilityRole.Toolbar => UiaToolBarControlTypeId,
        MacAccessibilityRole.Group => UiaGroupControlTypeId,
        MacAccessibilityRole.Image => UiaImageControlTypeId,
        MacAccessibilityRole.Link => UiaHyperlinkControlTypeId,
        _ => UiaCustomControlTypeId
    };

    /// <summary>
    /// Safely invokes <c>uiautomationcore.dll!UiaReturnRawElementProvider</c> in response to <c>WM_GETOBJECT</c>.
    /// </summary>
    public static IntPtr ReturnRawElementProvider(
        IntPtr hwnd,
        IntPtr wParam,
        IntPtr lParam,
        IRawElementProviderSimple? provider)
    {
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero || provider == null)
            return IntPtr.Zero;

        try
        {
            return UiaReturnRawElementProvider(hwnd, wParam, lParam, provider);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Disconnects this provider from the hosting window and releases captured callbacks cleanly
    /// so lingering COM screen-reader references cannot access disposed window or visual tree state.
    /// </summary>
    public void Disconnect()
    {
        if (Interlocked.Exchange(ref _disconnectedFlag, 1) != 0)
            return;

        _disconnected = true;
        _providerAccessor = null;
        _dpiScaleAccessor = null;

        if (PlatformInfo.IsWindows && _hwnd != IntPtr.Zero)
        {
            try
            {
                UiaDisconnectProvider(this);
            }
            catch
            {
                // Older Windows builds or headless sessions without UiaDisconnectProvider.
            }
        }
    }

    /// <inheritdoc />
    public UiaProviderOptions ProviderOptions =>
        UiaProviderOptions.ServerSideProvider | UiaProviderOptions.UseComThreading;

    /// <inheritdoc />
    public object? GetPatternProvider(int patternId) => null;

    /// <inheritdoc />
    public object? GetPropertyValue(int propertyId)
    {
        if (_disconnected)
            return null;

        MacAccessibilityNode? rootNode = TryGetRootNode();
        if (rootNode == null)
            return null;

        return ResolvePropertyValue(rootNode, propertyId);
    }

    /// <inheritdoc />
    public IRawElementProviderSimple? HostRawElementProvider
    {
        get
        {
            if (_disconnected || !PlatformInfo.IsWindows || _hwnd == IntPtr.Zero)
                return null;

            try
            {
                int hr = UiaHostProviderFromHwnd(_hwnd, out IRawElementProviderSimple? host);
                return hr == 0 ? host : null;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <inheritdoc />
    public IRawElementProviderFragment? Navigate(UiaNavigateDirection direction)
    {
        if (_disconnected)
            return null;

        MacAccessibilityNode? root = TryGetRootNode();
        if (root == null || root.Children.Count == 0)
            return null;

        return direction switch
        {
            UiaNavigateDirection.FirstChild => new Win32AccessibilityNodeProvider(this, this, root, 0),
            UiaNavigateDirection.LastChild => new Win32AccessibilityNodeProvider(this, this, root, root.Children.Count - 1),
            _ => null
        };
    }

    /// <inheritdoc />
    public int[]? GetRuntimeId()
    {
        if (_disconnected)
            return null;

        // Returning null for an HWND root instructs UI Automation to synthesize the standard HWND runtime ID.
        if (_hwnd != IntPtr.Zero)
            return null;

        MacAccessibilityNode? root = TryGetRootNode();
        return root != null ? new[] { UiaAppendRuntimeId, root.RuntimeId } : null;
    }

    /// <inheritdoc />
    public UiaRect BoundingRectangle
    {
        get
        {
            if (_disconnected)
                return default;

            MacAccessibilityNode? root = TryGetRootNode();
            return root != null ? ComputeScreenRect(root.Bounds) : default;
        }
    }

    /// <inheritdoc />
    public object[]? GetEmbeddedFragmentRoots() => null;

    /// <inheritdoc />
    public void SetFocus()
    {
        if (_disconnected)
            return;

        MacAccessibilityNode? root = TryGetRootNode();
        if (root != null)
            ExecuteFocusNode(root.RuntimeId);
    }

    /// <inheritdoc />
    public IRawElementProviderFragmentRoot? FragmentRoot => _disconnected ? null : this;

    /// <inheritdoc />
    public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y)
    {
        IMacAccessibilityProvider? source = TryGetProvider();
        if (source == null)
            return null;

        MacPoint dipPoint = ScreenToClientDip(x, y);
        MacAccessibilityNode? hit = source.HitTestAccessibilityNode(dipPoint);
        if (hit == null)
            return this;

        MacAccessibilityNode? root = source.BuildAccessibilityTree();
        if (root != null && root.RuntimeId == hit.RuntimeId)
            return this;

        return FindFragmentForNode(this, root, hit.RuntimeId) ?? new Win32AccessibilityNodeProvider(this, this, hit);
    }

    /// <inheritdoc />
    public IRawElementProviderFragment? GetFocus()
    {
        IMacAccessibilityProvider? source = TryGetProvider();
        if (source == null)
            return null;

        MacAccessibilityNode? focused = source.GetFocusedAccessibilityNode();
        if (focused == null)
            return null;

        MacAccessibilityNode? root = source.BuildAccessibilityTree();
        if (root != null && root.RuntimeId == focused.RuntimeId)
            return this;

        return FindFragmentForNode(this, root, focused.RuntimeId) ?? new Win32AccessibilityNodeProvider(this, this, focused);
    }

    internal static bool SupportsInvokePattern(MacAccessibilityNode node) => node.Role switch
    {
        MacAccessibilityRole.Button => true,
        MacAccessibilityRole.Link => true,
        MacAccessibilityRole.MenuItem => true,
        MacAccessibilityRole.TabItem => true,
        MacAccessibilityRole.ListItem => true,
        MacAccessibilityRole.TreeItem => true,
        _ => false
    };

    internal static bool SupportsTogglePattern(MacAccessibilityNode node) =>
        node.Role == MacAccessibilityRole.CheckBox ||
        node.Role == MacAccessibilityRole.ToggleSwitch ||
        node.Role == MacAccessibilityRole.RadioButton ||
        node.IsChecked.HasValue;

    internal static bool SupportsValuePattern(MacAccessibilityNode node) =>
        node.Role == MacAccessibilityRole.TextBox ||
        node.Role == MacAccessibilityRole.ComboBox;

    internal static bool SupportsRangeValuePattern(MacAccessibilityNode node) =>
        node.Role == MacAccessibilityRole.Slider ||
        node.Role == MacAccessibilityRole.ProgressBar ||
        node.Role == MacAccessibilityRole.ScrollBar;

    internal object? ResolvePropertyValue(MacAccessibilityNode node, int propertyId)
    {
        if (_disconnected)
            return null;

        switch (propertyId)
        {
            case UiaNamePropertyId:
                return node.Name;

            case UiaControlTypePropertyId:
                return MapAccessibilityRoleToUiaControlType(node.Role);

            case UiaIsEnabledPropertyId:
                return node.IsEnabled;

            case UiaBoundingRectanglePropertyId:
            {
                UiaRect rect = ComputeScreenRect(node.Bounds);
                return new[] { rect.left, rect.top, rect.width, rect.height };
            }

            case UiaValueValuePropertyId:
                return node.Value;

            case UiaValueIsReadOnlyPropertyId:
                return SupportsValuePattern(node) ? !node.IsEnabled : (object?)null;

            case UiaRangeValueValuePropertyId:
                if (SupportsRangeValuePattern(node))
                {
                    GetNodeRangeValues(node, out double val, out _, out _, out _, out _);
                    return val;
                }
                return null;

            case UiaRangeValueIsReadOnlyPropertyId:
                return SupportsRangeValuePattern(node)
                    ? (!node.IsEnabled || node.Role == MacAccessibilityRole.ProgressBar)
                    : (object?)null;

            case UiaRangeValueMinimumPropertyId:
                if (SupportsRangeValuePattern(node))
                {
                    GetNodeRangeValues(node, out _, out double min, out _, out _, out _);
                    return min;
                }
                return null;

            case UiaRangeValueMaximumPropertyId:
                if (SupportsRangeValuePattern(node))
                {
                    GetNodeRangeValues(node, out _, out _, out double max, out _, out _);
                    return max;
                }
                return null;

            case UiaRangeValueLargeChangePropertyId:
                if (SupportsRangeValuePattern(node))
                {
                    GetNodeRangeValues(node, out _, out _, out _, out double largeChange, out _);
                    return largeChange;
                }
                return null;

            case UiaRangeValueSmallChangePropertyId:
                if (SupportsRangeValuePattern(node))
                {
                    GetNodeRangeValues(node, out _, out _, out _, out _, out double smallChange);
                    return smallChange;
                }
                return null;

            case UiaHelpTextPropertyId:
                return node.HelpText;

            case UiaHasKeyboardFocusPropertyId:
                return node.IsFocused;

            case UiaIsKeyboardFocusablePropertyId:
                return node.IsFocusable;

            case UiaIsControlElementPropertyId:
            case UiaIsContentElementPropertyId:
                return true;

            case UiaToggleToggleStatePropertyId:
                return node.IsChecked.HasValue ? (node.IsChecked.Value ? 1 : 0) : null;

            default:
                return null;
        }
    }

    internal MacAccessibilityNode? TryFindLiveNode(int runtimeId)
    {
        if (_disconnected)
            return null;

        MacAccessibilityNode? root = TryGetRootNode();
        return FindNodeByRuntimeId(root, runtimeId);
    }

    internal void ExecuteFocusNode(int runtimeId)
    {
        ExecuteActionOnUiThread(actions => actions.FocusAccessibilityNode(runtimeId));
    }

    internal void ExecuteInvokeNode(int runtimeId)
    {
        ExecuteActionOnUiThread(actions => actions.InvokeAccessibilityNode(runtimeId));
    }

    internal void ExecuteToggleNode(int runtimeId)
    {
        ExecuteActionOnUiThread(actions => actions.ToggleAccessibilityNode(runtimeId));
    }

    internal void ExecuteSetNodeValue(int runtimeId, string value)
    {
        string safeValue = value ?? string.Empty;
        ExecuteActionOnUiThread(actions => actions.SetAccessibilityNodeValue(runtimeId, safeValue));
    }

    internal void ExecuteSetNodeRangeValue(int runtimeId, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return;

        ExecuteActionOnUiThread(actions => actions.SetAccessibilityNodeRangeValue(runtimeId, value));
    }

    internal void GetNodeRangeValues(
        MacAccessibilityNode node,
        out double value,
        out double minimum,
        out double maximum,
        out double largeChange,
        out double smallChange)
    {
        value = 0.0;
        minimum = 0.0;
        maximum = 100.0;

        bool resolvedFromProvider = false;
        if (!_disconnected)
        {
            IMacAccessibilityActionProvider? actions = TryGetProvider() as IMacAccessibilityActionProvider;
            if (actions != null && MacDispatcher.CheckAccess())
            {
                try
                {
                    if (actions.TryGetAccessibilityNodeRange(node.RuntimeId, out double v, out double min, out double max))
                    {
                        value = SanitizeFiniteDouble(v, 0.0);
                        minimum = SanitizeFiniteDouble(min, 0.0);
                        maximum = SanitizeFiniteDouble(max, Math.Max(minimum, value));
                        if (maximum < minimum)
                            maximum = minimum;
                        resolvedFromProvider = true;
                    }
                }
                catch
                {
                    // Fall back to snapshot node.Value parsing.
                }
            }
        }

        if (!resolvedFromProvider)
        {
            if (!string.IsNullOrWhiteSpace(node.Value) &&
                double.TryParse(node.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                !double.IsNaN(parsed) &&
                !double.IsInfinity(parsed))
            {
                value = parsed;
                if (parsed > maximum)
                    maximum = parsed;
                if (parsed < minimum)
                    minimum = parsed;
            }
        }

        double span = Math.Max(0.0, maximum - minimum);
        smallChange = span > 0.0 ? Math.Max(0.01, span / 100.0) : 1.0;
        largeChange = span > 0.0 ? Math.Max(0.1, span / 10.0) : 10.0;
    }

    internal UiaRect ComputeScreenRect(MacRect dipBounds)
    {
        float scale = GetSafeDpiScale();
        int originX = 0;
        int originY = 0;

        if (!_disconnected && PlatformInfo.IsWindows && _hwnd != IntPtr.Zero)
        {
            try
            {
                var pt = new Win32Native.POINT { X = 0, Y = 0 };
                if (Win32Native.ClientToScreen(_hwnd, ref pt))
                {
                    originX = pt.X;
                    originY = pt.Y;
                }
            }
            catch
            {
                // Ignore in headless/non-interactive sessions.
            }
        }

        double left = originX + SafeFinite(dipBounds.X) * scale;
        double top = originY + SafeFinite(dipBounds.Y) * scale;
        double width = Math.Max(0.0, SafeFinite(dipBounds.Width) * scale);
        double height = Math.Max(0.0, SafeFinite(dipBounds.Height) * scale);
        return new UiaRect(left, top, width, height);
    }

    private void ExecuteActionOnUiThread(Action<IMacAccessibilityActionProvider> action)
    {
        if (_disconnected)
            return;

        if (MacDispatcher.CheckAccess())
        {
            InvokeActionSafely(action);
            return;
        }

        // Marshal off-thread COM/client calls onto the UI thread without blocking/deadlocking.
        MacDispatcher.Post(() => InvokeActionSafely(action));
    }

    private void InvokeActionSafely(Action<IMacAccessibilityActionProvider> action)
    {
        if (_disconnected)
            return;

        if (TryGetProvider() is not IMacAccessibilityActionProvider actionProvider)
            return;

        try
        {
            action(actionProvider);
        }
        catch
        {
            // Protect UIA COM host from unhandled control action exceptions.
        }
    }

    private IMacAccessibilityProvider? TryGetProvider()
    {
        if (_disconnected)
            return null;

        Func<IMacAccessibilityProvider?>? accessor = _providerAccessor;
        if (accessor == null)
            return null;

        try
        {
            return accessor();
        }
        catch
        {
            return null;
        }
    }

    private MacPoint ScreenToClientDip(double screenX, double screenY)
    {
        float scale = GetSafeDpiScale();
        int px = (int)Math.Round(screenX);
        int py = (int)Math.Round(screenY);

        if (!_disconnected && PlatformInfo.IsWindows && _hwnd != IntPtr.Zero)
        {
            try
            {
                var pt = new Win32Native.POINT { X = px, Y = py };
                if (Win32Native.ScreenToClient(_hwnd, ref pt))
                {
                    px = pt.X;
                    py = pt.Y;
                }
            }
            catch
            {
                // Fall back to direct screen coordinates.
            }
        }

        return new MacPoint(px / scale, py / scale);
    }

    private MacAccessibilityNode? TryGetRootNode()
    {
        IMacAccessibilityProvider? provider = TryGetProvider();
        if (provider == null)
            return null;

        try
        {
            return provider.BuildAccessibilityTree();
        }
        catch
        {
            return null;
        }
    }

    private static MacAccessibilityNode? FindNodeByRuntimeId(MacAccessibilityNode? current, int targetRuntimeId)
    {
        if (current == null)
            return null;

        if (current.RuntimeId == targetRuntimeId)
            return current;

        for (int i = 0; i < current.Children.Count; i++)
        {
            MacAccessibilityNode? found = FindNodeByRuntimeId(current.Children[i], targetRuntimeId);
            if (found != null)
                return found;
        }

        return null;
    }

    private IRawElementProviderFragment? FindFragmentForNode(
        IRawElementProviderFragment parentFragment,
        MacAccessibilityNode? parent,
        int targetRuntimeId)
    {
        if (parent == null)
            return null;

        for (int i = 0; i < parent.Children.Count; i++)
        {
            MacAccessibilityNode child = parent.Children[i];
            var childFragment = new Win32AccessibilityNodeProvider(this, parentFragment, parent, i);
            if (child.RuntimeId == targetRuntimeId)
                return childFragment;

            IRawElementProviderFragment? nested = FindFragmentForNode(childFragment, child, targetRuntimeId);
            if (nested != null)
                return nested;
        }

        return null;
    }

    private float GetSafeDpiScale()
    {
        Func<float>? accessor = _dpiScaleAccessor;
        if (accessor == null)
            return 1f;

        try
        {
            float scale = accessor();
            return float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f ? 1f : scale;
        }
        catch
        {
            return 1f;
        }
    }

    private static double SafeFinite(float value) =>
        float.IsNaN(value) || float.IsInfinity(value) ? 0.0 : value;

    private static double SanitizeFiniteDouble(double value, double fallback) =>
        double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
}

/// <summary>
/// Child UI Automation fragment node wrapping a single <see cref="MacAccessibilityNode"/>
/// within a <see cref="Win32AccessibilityProvider"/> hierarchy and implementing standard
/// UIA Invoke, Toggle, Value, and RangeValue control patterns.
/// </summary>
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class Win32AccessibilityNodeProvider :
    IRawElementProviderSimple,
    IRawElementProviderFragment,
    IInvokeProvider,
    IToggleProvider,
    IValueProvider,
    IRangeValueProvider
{
    private readonly Win32AccessibilityProvider _root;
    private readonly IRawElementProviderFragment _parentFragment;
    private readonly MacAccessibilityNode? _parentNode;
    private readonly int _siblingIndex;
    private readonly MacAccessibilityNode _node;

    public Win32AccessibilityNodeProvider(
        Win32AccessibilityProvider root,
        IRawElementProviderFragment parentFragment,
        MacAccessibilityNode parentNode,
        int siblingIndex)
    {
        _root = root;
        _parentFragment = parentFragment;
        _parentNode = parentNode;
        _siblingIndex = siblingIndex;
        _node = parentNode.Children[siblingIndex];
    }

    public Win32AccessibilityNodeProvider(
        Win32AccessibilityProvider root,
        IRawElementProviderFragment parentFragment,
        MacAccessibilityNode standaloneNode)
    {
        _root = root;
        _parentFragment = parentFragment;
        _parentNode = null;
        _siblingIndex = -1;
        _node = standaloneNode;
    }

    public UiaProviderOptions ProviderOptions =>
        UiaProviderOptions.ServerSideProvider | UiaProviderOptions.UseComThreading;

    public object? GetPatternProvider(int patternId)
    {
        if (_root.IsDisconnected)
            return null;

        MacAccessibilityNode liveNode = GetLiveNode();
        return patternId switch
        {
            Win32AccessibilityProvider.UiaInvokePatternId =>
                Win32AccessibilityProvider.SupportsInvokePattern(liveNode) ? this : null,
            Win32AccessibilityProvider.UiaTogglePatternId =>
                Win32AccessibilityProvider.SupportsTogglePattern(liveNode) ? this : null,
            Win32AccessibilityProvider.UiaValuePatternId =>
                Win32AccessibilityProvider.SupportsValuePattern(liveNode) ? this : null,
            Win32AccessibilityProvider.UiaRangeValuePatternId =>
                Win32AccessibilityProvider.SupportsRangeValuePattern(liveNode) ? this : null,
            _ => null
        };
    }

    public object? GetPropertyValue(int propertyId) =>
        _root.IsDisconnected ? null : _root.ResolvePropertyValue(GetLiveNode(), propertyId);

    public IRawElementProviderSimple? HostRawElementProvider => null;

    public IRawElementProviderFragment? Navigate(UiaNavigateDirection direction)
    {
        if (_root.IsDisconnected)
            return null;

        switch (direction)
        {
            case UiaNavigateDirection.Parent:
                return _parentFragment;

            case UiaNavigateDirection.NextSibling:
                if (_parentNode != null && _siblingIndex >= 0 && _siblingIndex + 1 < _parentNode.Children.Count)
                    return new Win32AccessibilityNodeProvider(_root, _parentFragment, _parentNode, _siblingIndex + 1);
                return null;

            case UiaNavigateDirection.PreviousSibling:
                if (_parentNode != null && _siblingIndex > 0)
                    return new Win32AccessibilityNodeProvider(_root, _parentFragment, _parentNode, _siblingIndex - 1);
                return null;

            case UiaNavigateDirection.FirstChild:
                if (_node.Children.Count > 0)
                    return new Win32AccessibilityNodeProvider(_root, this, _node, 0);
                return null;

            case UiaNavigateDirection.LastChild:
                if (_node.Children.Count > 0)
                    return new Win32AccessibilityNodeProvider(_root, this, _node, _node.Children.Count - 1);
                return null;

            default:
                return null;
        }
    }

    public int[] GetRuntimeId() => new[] { Win32AccessibilityProvider.UiaAppendRuntimeId, _node.RuntimeId };

    public UiaRect BoundingRectangle =>
        _root.IsDisconnected ? default : _root.ComputeScreenRect(GetLiveNode().Bounds);

    public object[]? GetEmbeddedFragmentRoots() => null;

    public void SetFocus()
    {
        if (_root.IsDisconnected)
            return;

        _root.ExecuteFocusNode(_node.RuntimeId);
    }

    public IRawElementProviderFragmentRoot? FragmentRoot => _root.IsDisconnected ? null : _root;

    // -------------------------------------------------------------------------
    // IInvokeProvider (UIA_InvokePatternId = 10000)
    // -------------------------------------------------------------------------

    void IInvokeProvider.Invoke()
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        _root.ExecuteInvokeNode(liveNode.RuntimeId);
    }

    // -------------------------------------------------------------------------
    // IToggleProvider (UIA_TogglePatternId = 10015)
    // -------------------------------------------------------------------------

    void IToggleProvider.Toggle()
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        _root.ExecuteToggleNode(liveNode.RuntimeId);
    }

    UiaToggleState IToggleProvider.ToggleState
    {
        get
        {
            if (_root.IsDisconnected)
                return UiaToggleState.Off;

            MacAccessibilityNode liveNode = GetLiveNode();
            if (!liveNode.IsChecked.HasValue)
                return UiaToggleState.Indeterminate;

            return liveNode.IsChecked.Value ? UiaToggleState.On : UiaToggleState.Off;
        }
    }

    // -------------------------------------------------------------------------
    // IValueProvider (UIA_ValuePatternId = 10002)
    // -------------------------------------------------------------------------

    void IValueProvider.SetValue(string value)
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        _root.ExecuteSetNodeValue(liveNode.RuntimeId, value ?? string.Empty);
    }

    string IValueProvider.Value =>
        _root.IsDisconnected ? string.Empty : (GetLiveNode().Value ?? string.Empty);

    bool IValueProvider.IsReadOnly =>
        _root.IsDisconnected || !GetLiveNode().IsEnabled;

    // -------------------------------------------------------------------------
    // IRangeValueProvider (UIA_RangeValuePatternId = 10003)
    // -------------------------------------------------------------------------

    void IRangeValueProvider.SetValue(double value)
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled || liveNode.Role == MacAccessibilityRole.ProgressBar)
            return;

        _root.ExecuteSetNodeRangeValue(liveNode.RuntimeId, value);
    }

    double IRangeValueProvider.Value
    {
        get
        {
            if (_root.IsDisconnected)
                return 0.0;

            _root.GetNodeRangeValues(GetLiveNode(), out double val, out _, out _, out _, out _);
            return val;
        }
    }

    bool IRangeValueProvider.IsReadOnly
    {
        get
        {
            if (_root.IsDisconnected)
                return true;

            MacAccessibilityNode liveNode = GetLiveNode();
            return !liveNode.IsEnabled || liveNode.Role == MacAccessibilityRole.ProgressBar;
        }
    }

    double IRangeValueProvider.Maximum
    {
        get
        {
            if (_root.IsDisconnected)
                return 100.0;

            _root.GetNodeRangeValues(GetLiveNode(), out _, out _, out double max, out _, out _);
            return max;
        }
    }

    double IRangeValueProvider.Minimum
    {
        get
        {
            if (_root.IsDisconnected)
                return 0.0;

            _root.GetNodeRangeValues(GetLiveNode(), out _, out double min, out _, out _, out _);
            return min;
        }
    }

    double IRangeValueProvider.LargeChange
    {
        get
        {
            if (_root.IsDisconnected)
                return 10.0;

            _root.GetNodeRangeValues(GetLiveNode(), out _, out _, out _, out double largeChange, out _);
            return largeChange;
        }
    }

    double IRangeValueProvider.SmallChange
    {
        get
        {
            if (_root.IsDisconnected)
                return 1.0;

            _root.GetNodeRangeValues(GetLiveNode(), out _, out _, out _, out _, out double smallChange);
            return smallChange;
        }
    }

    private MacAccessibilityNode GetLiveNode() =>
        _root.TryFindLiveNode(_node.RuntimeId) ?? _node;
}

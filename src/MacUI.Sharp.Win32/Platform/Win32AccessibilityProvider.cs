using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
#if NET8_0_OR_GREATER
using System.Collections;
using System.Runtime.CompilerServices;
#endif
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Windows UI Automation provider option flags (<c>UIAutomationCore.h</c>).
/// </summary>
[Flags]
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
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
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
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
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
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
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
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
/// Exposed via built-in COM on .NET Framework 4.8 and via NativeAOT-safe <c>ComWrappers</c> vtables on .NET 8+.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("D6DD68D1-86FD-4332-8666-9ABEDEA2D24C")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IRawElementProviderSimple
{
    UiaProviderOptions ProviderOptions { get; }

#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.IUnknown)]
#endif
    object? GetPatternProvider(int patternId);

    object? GetPropertyValue(int propertyId);

    IRawElementProviderSimple? HostRawElementProvider { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IRawElementProviderFragment</c>.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("F7063DA8-8359-439C-9297-BBC5299A7D87")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IRawElementProviderFragment
{
    IRawElementProviderFragment? Navigate(UiaNavigateDirection direction);

#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_I4)]
#endif
    int[]? GetRuntimeId();

    UiaRect BoundingRectangle { get; }

#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_UNKNOWN)]
#endif
    object[]? GetEmbeddedFragmentRoots();

    void SetFocus();

    IRawElementProviderFragmentRoot? FragmentRoot { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IRawElementProviderFragmentRoot</c>.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("620CE2A5-AB8F-40A9-86CB-DE3C75599B58")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IRawElementProviderFragmentRoot
{
    IRawElementProviderFragment? ElementProviderFromPoint(double x, double y);

    IRawElementProviderFragment? GetFocus();
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IInvokeProvider</c> (<c>UIA_InvokePatternId = 10000</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("54FCB24B-E18E-47A2-B4D3-ECCBE77599A2")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IInvokeProvider
{
    void Invoke();
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IToggleProvider</c> (<c>UIA_TogglePatternId = 10015</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("56D00BD0-C4F4-433C-A836-1A52A57E0892")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IToggleProvider
{
    void Toggle();

    UiaToggleState ToggleState { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IValueProvider</c> (<c>UIA_ValuePatternId = 10002</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("C7935180-6FB3-4201-B174-7DF73ADBF64A")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IValueProvider
{
#if !NET8_0_OR_GREATER
    void SetValue([MarshalAs(UnmanagedType.LPWStr)] string value);

    string Value { [return: MarshalAs(UnmanagedType.BStr)] get; }

    bool IsReadOnly { [return: MarshalAs(UnmanagedType.Bool)] get; }
#else
    void SetValue(string value);

    string Value { get; }

    bool IsReadOnly { get; }
#endif
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IRangeValueProvider</c> (<c>UIA_RangeValuePatternId = 10003</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("36DC7AEF-33E6-4691-AFE1-2BE7274B3D33")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IRangeValueProvider
{
    void SetValue(double value);

    double Value { get; }

#if !NET8_0_OR_GREATER
    bool IsReadOnly { [return: MarshalAs(UnmanagedType.Bool)] get; }
#else
    bool IsReadOnly { get; }
#endif

    double Maximum { get; }

    double Minimum { get; }

    double LargeChange { get; }

    double SmallChange { get; }
}

/// <summary>
/// Windows UI Automation root provider bridging <see cref="IMacAccessibilityProvider"/>
/// snapshots and <see cref="IMacAccessibilityActionProvider"/> control actions to screen readers
/// (Windows Narrator, NVDA, Inspect) via <c>WM_GETOBJECT</c> and <c>uiautomationcore.dll</c>.
/// Uses built-in COM on .NET Framework 4.8 and NativeAOT-safe <c>ComWrappers</c> manual vtables on .NET 8+.
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
#endif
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
#if NET8_0_OR_GREATER
    private volatile bool _comExposed;
#endif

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

#if NET8_0_OR_GREATER
    internal IntPtr Hwnd => _hwnd;

    internal void MarkComExposed() => _comExposed = true;

    [DllImport(Win32Native.UiAutomationCore, EntryPoint = "UiaReturnRawElementProvider")]
    private static extern IntPtr UiaReturnRawElementProviderNative(
        IntPtr hwnd,
        IntPtr wParam,
        IntPtr lParam,
        IntPtr el);

    [DllImport(Win32Native.UiAutomationCore, EntryPoint = "UiaHostProviderFromHwnd")]
    private static extern int UiaHostProviderFromHwndNative(
        IntPtr hwnd,
        out IntPtr ppProvider);

    [DllImport(Win32Native.UiAutomationCore, EntryPoint = "UiaDisconnectProvider")]
    private static extern int UiaDisconnectProviderNative(IntPtr pProvider);

    internal static int TryGetNativeHostProvider(IntPtr hwnd, out IntPtr hostPtr)
    {
        hostPtr = IntPtr.Zero;
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero)
            return 0;

        try
        {
            return UiaHostProviderFromHwndNative(hwnd, out hostPtr);
        }
        catch
        {
            hostPtr = IntPtr.Zero;
            return 0;
        }
    }
#else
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
#endif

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
#if NET8_0_OR_GREATER
            if (provider is Win32AccessibilityProvider rootProvider)
                rootProvider.MarkComExposed();

            IntPtr nativePtr = Win32UiaComWrappers.GetComInterfacePointer(
                provider,
                Win32UiaComWrappers.IidRawElementProviderSimple);
            if (nativePtr == IntPtr.Zero)
                return IntPtr.Zero;

            try
            {
                return UiaReturnRawElementProviderNative(hwnd, wParam, lParam, nativePtr);
            }
            finally
            {
                Marshal.Release(nativePtr);
            }
#else
            return UiaReturnRawElementProvider(hwnd, wParam, lParam, provider);
#endif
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
#if NET8_0_OR_GREATER
                if (_comExposed)
                {
                    IntPtr nativePtr = Win32UiaComWrappers.GetComInterfacePointer(
                        this,
                        Win32UiaComWrappers.IidRawElementProviderSimple);
                    if (nativePtr != IntPtr.Zero)
                    {
                        try
                        {
                            UiaDisconnectProviderNative(nativePtr);
                        }
                        finally
                        {
                            Marshal.Release(nativePtr);
                        }
                    }
                }
#else
                UiaDisconnectProvider(this);
#endif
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
#if NET8_0_OR_GREATER
                int hr = UiaHostProviderFromHwndNative(_hwnd, out IntPtr hostPtr);
                return hr == 0 && hostPtr != IntPtr.Zero
                    ? new NativeRawElementProviderProxy(hostPtr)
                    : null;
#else
                int hr = UiaHostProviderFromHwnd(_hwnd, out IRawElementProviderSimple? host);
                return hr == 0 ? host : null;
#endif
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
#if !NET8_0_OR_GREATER
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
#endif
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

#if NET8_0_OR_GREATER
/// <summary>
/// Lightweight NativeAOT-safe managed proxy around an unmanaged <c>IRawElementProviderSimple*</c>
/// obtained from <c>UiaHostProviderFromHwnd</c>.
/// </summary>
internal sealed class NativeRawElementProviderProxy : IRawElementProviderSimple
{
    private IntPtr _comPtr;

    public NativeRawElementProviderProxy(IntPtr comPtr)
    {
        _comPtr = comPtr;
    }

    ~NativeRawElementProviderProxy()
    {
        IntPtr ptr = Interlocked.Exchange(ref _comPtr, IntPtr.Zero);
        if (ptr != IntPtr.Zero)
        {
            try
            {
                Marshal.Release(ptr);
            }
            catch
            {
                // Ignore COM release errors during GC finalization.
            }
        }
    }

    public unsafe UiaProviderOptions ProviderOptions
    {
        get
        {
            IntPtr ptr = _comPtr;
            if (ptr == IntPtr.Zero)
                return UiaProviderOptions.ServerSideProvider;

            try
            {
                IntPtr vtable = *(IntPtr*)ptr;
                var getOptions = (delegate* unmanaged[Stdcall]<IntPtr, int*, int>)(*((IntPtr*)vtable + 3));
                int options = 0;
                int hr = getOptions(ptr, &options);
                GC.KeepAlive(this);
                return hr == 0 ? (UiaProviderOptions)options : UiaProviderOptions.ServerSideProvider;
            }
            catch
            {
                return UiaProviderOptions.ServerSideProvider;
            }
        }
    }

    public object? GetPatternProvider(int patternId) => null;

    public object? GetPropertyValue(int propertyId) => null;

    public IRawElementProviderSimple? HostRawElementProvider => null;
}

/// <summary>
/// NativeAOT-compatible, zero-reflection <see cref="ComWrappers"/> implementation exposing
/// <see cref="Win32AccessibilityProvider"/> and <see cref="Win32AccessibilityNodeProvider"/>
/// over manual <c>UIAutomationCore.idl</c>-compliant COM vtables without built-in COM marshalling.
/// </summary>
internal sealed class Win32UiaComWrappers : ComWrappers
{
    private const string OleAut32 = "oleaut32.dll";
    private const int SOk = 0;
    private const int EFail = unchecked((int)0x80004005);
    private const int EPointer = unchecked((int)0x80004003);

    private const ushort VtEmpty = 0;
    private const ushort VtI4 = 3;
    private const ushort VtR8 = 5;
    private const ushort VtBstr = 8;
    private const ushort VtBool = 11;
    private const ushort VtArray = 0x2000;

    internal static readonly Guid IidRawElementProviderSimple = new("D6DD68D1-86FD-4332-8666-9ABEDEA2D24C");
    internal static readonly Guid IidRawElementProviderFragment = new("F7063DA8-8359-439C-9297-BBC5299A7D87");
    internal static readonly Guid IidRawElementProviderFragmentRoot = new("620CE2A5-AB8F-40A9-86CB-DE3C75599B58");
    internal static readonly Guid IidInvokeProvider = new("54FCB24B-E18E-47A2-B4D3-ECCBE77599A2");
    internal static readonly Guid IidToggleProvider = new("56D00BD0-C4F4-433C-A836-1A52A57E0892");
    internal static readonly Guid IidValueProvider = new("C7935180-6FB3-4201-B174-7DF73ADBF64A");
    internal static readonly Guid IidRangeValueProvider = new("36DC7AEF-33E6-4691-AFE1-2BE7274B3D33");

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeVariant
    {
        public ushort vt;
        public ushort wReserved1;
        public ushort wReserved2;
        public ushort wReserved3;
        public IntPtr data1;
        public IntPtr data2;
    }

    [DllImport(OleAut32)]
    private static extern IntPtr SafeArrayCreateVector(ushort vt, int lLbound, uint cElements);

    [DllImport(OleAut32)]
    private static extern int SafeArrayAccessData(IntPtr psa, out IntPtr ppvData);

    [DllImport(OleAut32)]
    private static extern int SafeArrayUnaccessData(IntPtr psa);

    [DllImport(OleAut32)]
    private static extern int SafeArrayDestroy(IntPtr psa);

    private static readonly Win32UiaComWrappers Instance = new();
    private static readonly unsafe ComInterfaceEntry* s_rootEntries;
    private static readonly unsafe ComInterfaceEntry* s_nodeEntries;
    private static readonly unsafe ComInterfaceEntry* s_simpleOnlyEntries;
    private const int RootEntryCount = 3;
    private const int NodeEntryCount = 6;

    static unsafe Win32UiaComWrappers()
    {
        GetIUnknownImpl(out IntPtr fpQueryInterface, out IntPtr fpAddRef, out IntPtr fpRelease);

        // IRawElementProviderSimple (7 slots)
        IntPtr* simpleVtable = AllocateVtable(7, fpQueryInterface, fpAddRef, fpRelease);
        simpleVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Simple_GetProviderOptions;
        simpleVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, IntPtr*, int>)&Simple_GetPatternProvider;
        simpleVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, NativeVariant*, int>)&Simple_GetPropertyValue;
        simpleVtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Simple_GetHostRawElementProvider;

        // IRawElementProviderFragment (9 slots)
        IntPtr* fragmentVtable = AllocateVtable(9, fpQueryInterface, fpAddRef, fpRelease);
        fragmentVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, IntPtr*, int>)&Fragment_Navigate;
        fragmentVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Fragment_GetRuntimeId;
        fragmentVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, UiaRect*, int>)&Fragment_GetBoundingRectangle;
        fragmentVtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Fragment_GetEmbeddedFragmentRoots;
        fragmentVtable[7] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&Fragment_SetFocus;
        fragmentVtable[8] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Fragment_GetFragmentRoot;

        // IRawElementProviderFragmentRoot (5 slots)
        IntPtr* fragmentRootVtable = AllocateVtable(5, fpQueryInterface, fpAddRef, fpRelease);
        fragmentRootVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double, double, IntPtr*, int>)&FragmentRoot_ElementProviderFromPoint;
        fragmentRootVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&FragmentRoot_GetFocus;

        // IInvokeProvider (4 slots)
        IntPtr* invokeVtable = AllocateVtable(4, fpQueryInterface, fpAddRef, fpRelease);
        invokeVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&Invoke_Invoke;

        // IToggleProvider (5 slots)
        IntPtr* toggleVtable = AllocateVtable(5, fpQueryInterface, fpAddRef, fpRelease);
        toggleVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&Toggle_Toggle;
        toggleVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Toggle_GetToggleState;

        // IValueProvider (6 slots)
        IntPtr* valueVtable = AllocateVtable(6, fpQueryInterface, fpAddRef, fpRelease);
        valueVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr, int>)&Value_SetValue;
        valueVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Value_GetValue;
        valueVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Value_GetIsReadOnly;

        // IRangeValueProvider (10 slots)
        IntPtr* rangeValueVtable = AllocateVtable(10, fpQueryInterface, fpAddRef, fpRelease);
        rangeValueVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double, int>)&RangeValue_SetValue;
        rangeValueVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&RangeValue_GetValue;
        rangeValueVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&RangeValue_GetIsReadOnly;
        rangeValueVtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&RangeValue_GetMaximum;
        rangeValueVtable[7] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&RangeValue_GetMinimum;
        rangeValueVtable[8] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&RangeValue_GetLargeChange;
        rangeValueVtable[9] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&RangeValue_GetSmallChange;

        s_rootEntries = (ComInterfaceEntry*)RuntimeHelpers.AllocateTypeAssociatedMemory(
            typeof(Win32UiaComWrappers),
            sizeof(ComInterfaceEntry) * RootEntryCount);
        s_rootEntries[0] = new ComInterfaceEntry { IID = IidRawElementProviderSimple, Vtable = (IntPtr)simpleVtable };
        s_rootEntries[1] = new ComInterfaceEntry { IID = IidRawElementProviderFragment, Vtable = (IntPtr)fragmentVtable };
        s_rootEntries[2] = new ComInterfaceEntry { IID = IidRawElementProviderFragmentRoot, Vtable = (IntPtr)fragmentRootVtable };

        s_nodeEntries = (ComInterfaceEntry*)RuntimeHelpers.AllocateTypeAssociatedMemory(
            typeof(Win32UiaComWrappers),
            sizeof(ComInterfaceEntry) * NodeEntryCount);
        s_nodeEntries[0] = new ComInterfaceEntry { IID = IidRawElementProviderSimple, Vtable = (IntPtr)simpleVtable };
        s_nodeEntries[1] = new ComInterfaceEntry { IID = IidRawElementProviderFragment, Vtable = (IntPtr)fragmentVtable };
        s_nodeEntries[2] = new ComInterfaceEntry { IID = IidInvokeProvider, Vtable = (IntPtr)invokeVtable };
        s_nodeEntries[3] = new ComInterfaceEntry { IID = IidToggleProvider, Vtable = (IntPtr)toggleVtable };
        s_nodeEntries[4] = new ComInterfaceEntry { IID = IidValueProvider, Vtable = (IntPtr)valueVtable };
        s_nodeEntries[5] = new ComInterfaceEntry { IID = IidRangeValueProvider, Vtable = (IntPtr)rangeValueVtable };

        s_simpleOnlyEntries = (ComInterfaceEntry*)RuntimeHelpers.AllocateTypeAssociatedMemory(
            typeof(Win32UiaComWrappers),
            sizeof(ComInterfaceEntry));
        s_simpleOnlyEntries[0] = new ComInterfaceEntry { IID = IidRawElementProviderSimple, Vtable = (IntPtr)simpleVtable };
    }

    private static unsafe IntPtr* AllocateVtable(int slotCount, IntPtr fpQueryInterface, IntPtr fpAddRef, IntPtr fpRelease)
    {
        IntPtr* vtable = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(
            typeof(Win32UiaComWrappers),
            IntPtr.Size * slotCount);
        vtable[0] = fpQueryInterface;
        vtable[1] = fpAddRef;
        vtable[2] = fpRelease;
        return vtable;
    }

    internal static IntPtr GetComInterfacePointer(object instance, Guid iid)
    {
        IntPtr unk = Instance.GetOrCreateComInterfaceForObject(instance, CreateComInterfaceFlags.None);
        if (unk == IntPtr.Zero)
            return IntPtr.Zero;

        try
        {
            Guid targetIid = iid;
            int hr = Marshal.QueryInterface(unk, in targetIid, out IntPtr ifacePtr);
            return hr == SOk ? ifacePtr : IntPtr.Zero;
        }
        finally
        {
            Marshal.Release(unk);
        }
    }

    internal static IntPtr GetIUnknownPointer(object instance) =>
        Instance.GetOrCreateComInterfaceForObject(instance, CreateComInterfaceFlags.None);

    protected override unsafe ComInterfaceEntry* ComputeVtables(
        object obj,
        CreateComInterfaceFlags flags,
        out int count)
    {
        if (obj is Win32AccessibilityProvider)
        {
            count = RootEntryCount;
            return s_rootEntries;
        }

        if (obj is Win32AccessibilityNodeProvider)
        {
            count = NodeEntryCount;
            return s_nodeEntries;
        }

        if (obj is IRawElementProviderSimple)
        {
            count = 1;
            return s_simpleOnlyEntries;
        }

        count = 0;
        return null;
    }

    protected override object CreateObject(IntPtr externalComObject, CreateObjectFlags flags)
    {
        if (externalComObject != IntPtr.Zero)
            Marshal.AddRef(externalComObject);
        return new NativeRawElementProviderProxy(externalComObject);
    }

    protected override void ReleaseObjects(IEnumerable objects)
    {
    }

    private static unsafe T? TryGetManaged<T>(void* thisPtr) where T : class =>
        thisPtr != null ? ComInterfaceDispatch.GetInstance<object>((ComInterfaceDispatch*)thisPtr) as T : null;

    private static int ExceptionToHResult(Exception ex) =>
        ex.HResult != 0 ? ex.HResult : EFail;

    private static unsafe void WriteVariant(object? value, NativeVariant* destination)
    {
        *destination = default;
        if (value == null)
        {
            destination->vt = VtEmpty;
            return;
        }

        switch (value)
        {
            case string s:
                destination->vt = VtBstr;
                destination->data1 = Marshal.StringToBSTR(s);
                return;

            case int i:
                destination->vt = VtI4;
                *(int*)&destination->data1 = i;
                return;

            case bool b:
                destination->vt = VtBool;
                *(short*)&destination->data1 = b ? (short)-1 : (short)0;
                return;

            case double d:
                destination->vt = VtR8;
                *(double*)&destination->data1 = d;
                return;

            case float f:
                destination->vt = VtR8;
                *(double*)&destination->data1 = f;
                return;

            case double[] doubles:
            {
                IntPtr psa = CreateDoubleSafeArray(doubles);
                if (psa != IntPtr.Zero)
                {
                    destination->vt = VtArray | VtR8;
                    destination->data1 = psa;
                }
                return;
            }

            case int[] ints:
            {
                IntPtr psa = CreateIntSafeArray(ints);
                if (psa != IntPtr.Zero)
                {
                    destination->vt = VtArray | VtI4;
                    destination->data1 = psa;
                }
                return;
            }
        }
    }

    private static IntPtr CreateIntSafeArray(int[] values)
    {
        IntPtr psa = SafeArrayCreateVector(VtI4, 0, (uint)values.Length);
        if (psa == IntPtr.Zero)
            return IntPtr.Zero;

        if (values.Length > 0)
        {
            if (SafeArrayAccessData(psa, out IntPtr pvData) != SOk)
            {
                SafeArrayDestroy(psa);
                return IntPtr.Zero;
            }

            try
            {
                Marshal.Copy(values, 0, pvData, values.Length);
            }
            finally
            {
                SafeArrayUnaccessData(psa);
            }
        }

        return psa;
    }

    private static IntPtr CreateDoubleSafeArray(double[] values)
    {
        IntPtr psa = SafeArrayCreateVector(VtR8, 0, (uint)values.Length);
        if (psa == IntPtr.Zero)
            return IntPtr.Zero;

        if (values.Length > 0)
        {
            if (SafeArrayAccessData(psa, out IntPtr pvData) != SOk)
            {
                SafeArrayDestroy(psa);
                return IntPtr.Zero;
            }

            try
            {
                Marshal.Copy(values, 0, pvData, values.Length);
            }
            finally
            {
                SafeArrayUnaccessData(psa);
            }
        }

        return psa;
    }

    // -------------------------------------------------------------------------
    // IRawElementProviderSimple callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Simple_GetProviderOptions(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IRawElementProviderSimple? target = TryGetManaged<IRawElementProviderSimple>(thisPtr);
            *pRetVal = target != null ? (int)target.ProviderOptions : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Simple_GetPatternProvider(void* thisPtr, int patternId, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IRawElementProviderSimple? target = TryGetManaged<IRawElementProviderSimple>(thisPtr);
            object? pattern = target?.GetPatternProvider(patternId);
            if (pattern != null)
                *pRetVal = GetIUnknownPointer(pattern);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Simple_GetPropertyValue(void* thisPtr, int propertyId, NativeVariant* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = default;
        try
        {
            IRawElementProviderSimple? target = TryGetManaged<IRawElementProviderSimple>(thisPtr);
            object? value = target?.GetPropertyValue(propertyId);
            WriteVariant(value, pRetVal);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = default;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Simple_GetHostRawElementProvider(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IRawElementProviderSimple? target = TryGetManaged<IRawElementProviderSimple>(thisPtr);
            if (target is Win32AccessibilityProvider root && !root.IsDisconnected && root.Hwnd != IntPtr.Zero)
            {
                int hr = Win32AccessibilityProvider.TryGetNativeHostProvider(root.Hwnd, out IntPtr hostPtr);
                if (hr == SOk)
                    *pRetVal = hostPtr;
            }
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IRawElementProviderFragment callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Fragment_Navigate(void* thisPtr, int direction, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IRawElementProviderFragment? target = TryGetManaged<IRawElementProviderFragment>(thisPtr);
            IRawElementProviderFragment? navigated = target?.Navigate((UiaNavigateDirection)direction);
            if (navigated != null)
                *pRetVal = GetComInterfacePointer(navigated, IidRawElementProviderFragment);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Fragment_GetRuntimeId(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IRawElementProviderFragment? target = TryGetManaged<IRawElementProviderFragment>(thisPtr);
            int[]? runtimeId = target?.GetRuntimeId();
            if (runtimeId != null && runtimeId.Length > 0)
                *pRetVal = CreateIntSafeArray(runtimeId);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Fragment_GetBoundingRectangle(void* thisPtr, UiaRect* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = default;
        try
        {
            IRawElementProviderFragment? target = TryGetManaged<IRawElementProviderFragment>(thisPtr);
            if (target != null)
                *pRetVal = target.BoundingRectangle;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = default;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Fragment_GetEmbeddedFragmentRoots(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        return SOk;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Fragment_SetFocus(void* thisPtr)
    {
        try
        {
            IRawElementProviderFragment? target = TryGetManaged<IRawElementProviderFragment>(thisPtr);
            target?.SetFocus();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Fragment_GetFragmentRoot(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IRawElementProviderFragment? target = TryGetManaged<IRawElementProviderFragment>(thisPtr);
            IRawElementProviderFragmentRoot? root = target?.FragmentRoot;
            if (root != null)
                *pRetVal = GetComInterfacePointer(root, IidRawElementProviderFragmentRoot);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IRawElementProviderFragmentRoot callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int FragmentRoot_ElementProviderFromPoint(void* thisPtr, double x, double y, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IRawElementProviderFragmentRoot? target = TryGetManaged<IRawElementProviderFragmentRoot>(thisPtr);
            IRawElementProviderFragment? hit = target?.ElementProviderFromPoint(x, y);
            if (hit != null)
                *pRetVal = GetComInterfacePointer(hit, IidRawElementProviderFragment);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int FragmentRoot_GetFocus(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IRawElementProviderFragmentRoot? target = TryGetManaged<IRawElementProviderFragmentRoot>(thisPtr);
            IRawElementProviderFragment? focused = target?.GetFocus();
            if (focused != null)
                *pRetVal = GetComInterfacePointer(focused, IidRawElementProviderFragment);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IInvokeProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Invoke_Invoke(void* thisPtr)
    {
        try
        {
            IInvokeProvider? target = TryGetManaged<IInvokeProvider>(thisPtr);
            target?.Invoke();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IToggleProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Toggle_Toggle(void* thisPtr)
    {
        try
        {
            IToggleProvider? target = TryGetManaged<IToggleProvider>(thisPtr);
            target?.Toggle();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Toggle_GetToggleState(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IToggleProvider? target = TryGetManaged<IToggleProvider>(thisPtr);
            *pRetVal = target != null ? (int)target.ToggleState : (int)UiaToggleState.Off;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = (int)UiaToggleState.Off;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IValueProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Value_SetValue(void* thisPtr, IntPtr valuePtr)
    {
        try
        {
            IValueProvider? target = TryGetManaged<IValueProvider>(thisPtr);
            string value = valuePtr != IntPtr.Zero ? (Marshal.PtrToStringUni(valuePtr) ?? string.Empty) : string.Empty;
            target?.SetValue(value);
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Value_GetValue(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IValueProvider? target = TryGetManaged<IValueProvider>(thisPtr);
            string value = target?.Value ?? string.Empty;
            *pRetVal = Marshal.StringToBSTR(value);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Value_GetIsReadOnly(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IValueProvider? target = TryGetManaged<IValueProvider>(thisPtr);
            *pRetVal = (target == null || target.IsReadOnly) ? 1 : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 1;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IRangeValueProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int RangeValue_SetValue(void* thisPtr, double value)
    {
        try
        {
            IRangeValueProvider? target = TryGetManaged<IRangeValueProvider>(thisPtr);
            target?.SetValue(value);
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int RangeValue_GetValue(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IRangeValueProvider? target = TryGetManaged<IRangeValueProvider>(thisPtr);
            *pRetVal = target != null ? target.Value : 0.0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0.0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int RangeValue_GetIsReadOnly(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IRangeValueProvider? target = TryGetManaged<IRangeValueProvider>(thisPtr);
            *pRetVal = (target == null || target.IsReadOnly) ? 1 : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 1;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int RangeValue_GetMaximum(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IRangeValueProvider? target = TryGetManaged<IRangeValueProvider>(thisPtr);
            *pRetVal = target != null ? target.Maximum : 100.0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 100.0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int RangeValue_GetMinimum(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IRangeValueProvider? target = TryGetManaged<IRangeValueProvider>(thisPtr);
            *pRetVal = target != null ? target.Minimum : 0.0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0.0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int RangeValue_GetLargeChange(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IRangeValueProvider? target = TryGetManaged<IRangeValueProvider>(thisPtr);
            *pRetVal = target != null ? target.LargeChange : 10.0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 10.0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int RangeValue_GetSmallChange(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IRangeValueProvider? target = TryGetManaged<IRangeValueProvider>(thisPtr);
            *pRetVal = target != null ? target.SmallChange : 1.0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 1.0;
            return ExceptionToHResult(ex);
        }
    }
}
#endif

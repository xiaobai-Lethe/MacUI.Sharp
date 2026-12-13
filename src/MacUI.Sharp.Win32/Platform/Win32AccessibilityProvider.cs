using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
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
/// COM-visible Windows UI Automation root provider bridging <see cref="IMacAccessibilityProvider"/>
/// snapshots to screen readers (Windows Narrator, NVDA, Inspect) via <c>WM_GETOBJECT</c> and
/// <c>uiautomationcore.dll!UiaReturnRawElementProvider</c>.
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
    private readonly Func<IMacAccessibilityProvider?> _providerAccessor;
    private readonly Func<float> _dpiScaleAccessor;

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

    /// <inheritdoc />
    public UiaProviderOptions ProviderOptions =>
        UiaProviderOptions.ServerSideProvider | UiaProviderOptions.UseComThreading;

    /// <inheritdoc />
    public object? GetPatternProvider(int patternId) => null;

    /// <inheritdoc />
    public object? GetPropertyValue(int propertyId)
    {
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
            if (!PlatformInfo.IsWindows || _hwnd == IntPtr.Zero)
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
            MacAccessibilityNode? root = TryGetRootNode();
            return root != null ? ComputeScreenRect(root.Bounds) : default;
        }
    }

    /// <inheritdoc />
    public object[]? GetEmbeddedFragmentRoots() => null;

    /// <inheritdoc />
    public void SetFocus()
    {
    }

    /// <inheritdoc />
    public IRawElementProviderFragmentRoot? FragmentRoot => this;

    /// <inheritdoc />
    public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y)
    {
        IMacAccessibilityProvider? source = _providerAccessor();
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
        IMacAccessibilityProvider? source = _providerAccessor();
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

    internal object? ResolvePropertyValue(MacAccessibilityNode node, int propertyId)
    {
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

    internal UiaRect ComputeScreenRect(MacRect dipBounds)
    {
        float scale = GetSafeDpiScale();
        int originX = 0;
        int originY = 0;

        if (PlatformInfo.IsWindows && _hwnd != IntPtr.Zero)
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

    private MacPoint ScreenToClientDip(double screenX, double screenY)
    {
        float scale = GetSafeDpiScale();
        int px = (int)Math.Round(screenX);
        int py = (int)Math.Round(screenY);

        if (PlatformInfo.IsWindows && _hwnd != IntPtr.Zero)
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
        try
        {
            return _providerAccessor()?.BuildAccessibilityTree();
        }
        catch
        {
            return null;
        }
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
        float scale = _dpiScaleAccessor();
        return float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f ? 1f : scale;
    }

    private static double SafeFinite(float value) =>
        float.IsNaN(value) || float.IsInfinity(value) ? 0.0 : value;
}

/// <summary>
/// Child UI Automation fragment node wrapping a single <see cref="MacAccessibilityNode"/>
/// within a <see cref="Win32AccessibilityProvider"/> hierarchy.
/// </summary>
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class Win32AccessibilityNodeProvider :
    IRawElementProviderSimple,
    IRawElementProviderFragment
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

    public object? GetPatternProvider(int patternId) => null;

    public object? GetPropertyValue(int propertyId) => _root.ResolvePropertyValue(_node, propertyId);

    public IRawElementProviderSimple? HostRawElementProvider => null;

    public IRawElementProviderFragment? Navigate(UiaNavigateDirection direction)
    {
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

    public UiaRect BoundingRectangle => _root.ComputeScreenRect(_node.Bounds);

    public object[]? GetEmbeddedFragmentRoots() => null;

    public void SetFocus()
    {
    }

    public IRawElementProviderFragmentRoot? FragmentRoot => _root;
}

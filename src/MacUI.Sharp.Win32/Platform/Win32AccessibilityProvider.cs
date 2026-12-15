using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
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
/// Windows UI Automation expand/collapse state values (<c>UIAutomationCore.h</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
public enum UiaExpandCollapseState
{
    Collapsed = 0,
    Expanded = 1,
    PartiallyExpanded = 2,
    LeafNode = 3
}

/// <summary>
/// Windows UI Automation scroll step amounts (<c>UIAutomationCore.h</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
public enum UiaScrollAmount
{
    LargeDecrement = 0,
    SmallDecrement = 1,
    NoAmount = 2,
    LargeIncrement = 3,
    SmallIncrement = 4
}

/// <summary>
/// Windows UI Automation supported text selection modes (<c>UIAutomationCore.h</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
public enum UiaSupportedTextSelection
{
    None = 0,
    Single = 1,
    Multiple = 2
}

/// <summary>
/// Windows UI Automation text navigation units (<c>UIAutomationCore.h</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
public enum UiaTextUnit
{
    Character = 0,
    Format = 1,
    Word = 2,
    Line = 3,
    Paragraph = 4,
    Page = 5,
    Document = 6
}

/// <summary>
/// Windows UI Automation text range endpoint selectors (<c>UIAutomationCore.h</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
public enum UiaTextPatternRangeEndpoint
{
    Start = 0,
    End = 1
}

/// <summary>
/// Windows UI Automation tree structure change categories (<c>UIAutomationCore.h</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
public enum UiaStructureChangeType
{
    ChildAdded = 0,
    ChildRemoved = 1,
    ChildrenInvalidated = 2,
    ChildrenBulkAdded = 3,
    ChildrenBulkRemoved = 4,
    ChildrenReordered = 5
}

/// <summary>
/// Windows UI Automation live region notification politeness values (<c>AutomationLiveSetting</c> in <c>UIAutomationCore.h</c>).
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
public enum UiaLiveSetting
{
    Off = 0,
    Polite = 1,
    Assertive = 2
}

/// <summary>
/// Windows UI Automation point structure in physical screen coordinates (<c>UIAutomationCore.h</c>).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
#if !NET8_0_OR_GREATER
[ComVisible(true)]
#endif
public struct UiaPoint
{
    public double x;
    public double y;

    public UiaPoint(double x, double y)
    {
        this.x = x;
        this.y = y;
    }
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
/// Standard Windows UI Automation COM interface <c>ISelectionProvider</c> (<c>UIA_SelectionPatternId = 10001</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("FB8B03AF-3BDF-48D4-BD36-1A65793BE168")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface ISelectionProvider
{
#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_UNKNOWN)]
#endif
    IRawElementProviderSimple[] GetSelection();

#if !NET8_0_OR_GREATER
    bool CanSelectMultiple { [return: MarshalAs(UnmanagedType.Bool)] get; }

    bool IsSelectionRequired { [return: MarshalAs(UnmanagedType.Bool)] get; }
#else
    bool CanSelectMultiple { get; }

    bool IsSelectionRequired { get; }
#endif
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>ISelectionItemProvider</c> (<c>UIA_SelectionItemPatternId = 10010</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("2ACAD808-B2D4-452D-A407-91FF1AD167B2")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface ISelectionItemProvider
{
    void Select();

    void AddToSelection();

    void RemoveFromSelection();

#if !NET8_0_OR_GREATER
    bool IsSelected { [return: MarshalAs(UnmanagedType.Bool)] get; }
#else
    bool IsSelected { get; }
#endif

    IRawElementProviderSimple? SelectionContainer { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IExpandCollapseProvider</c> (<c>UIA_ExpandCollapsePatternId = 10005</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("D847D3A5-CAB0-4A98-8C32-ECB45C59AD24")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IExpandCollapseProvider
{
    void Expand();

    void Collapse();

    UiaExpandCollapseState ExpandCollapseState { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IScrollProvider</c> (<c>UIA_ScrollPatternId = 10004</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("B38B8077-1FC3-42A5-8CAE-D40C2215055A")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IScrollProvider
{
    void Scroll(UiaScrollAmount horizontalAmount, UiaScrollAmount verticalAmount);

    void SetScrollPercent(double horizontalPercent, double verticalPercent);

    double HorizontalScrollPercent { get; }

    double VerticalScrollPercent { get; }

    double HorizontalViewSize { get; }

    double VerticalViewSize { get; }

#if !NET8_0_OR_GREATER
    bool HorizontallyScrollable { [return: MarshalAs(UnmanagedType.Bool)] get; }

    bool VerticallyScrollable { [return: MarshalAs(UnmanagedType.Bool)] get; }
#else
    bool HorizontallyScrollable { get; }

    bool VerticallyScrollable { get; }
#endif
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IGridProvider</c> (<c>UIA_GridPatternId = 10006</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("B17D6187-0907-464B-A168-0EF17A1572B1")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IGridProvider
{
    IRawElementProviderSimple? GetItem(int row, int column);

    int RowCount { get; }

    int ColumnCount { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>IGridItemProvider</c> (<c>UIA_GridItemPatternId = 10007</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("D02541F1-FB81-4D64-AE32-F520F8A6DBD1")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface IGridItemProvider
{
    int Row { get; }

    int Column { get; }

    int RowSpan { get; }

    int ColumnSpan { get; }

    IRawElementProviderSimple? ContainingGrid { get; }
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>ITextRangeProvider</c>.
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("5347AD7B-C355-46F8-AFF5-909033582F63")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface ITextRangeProvider
{
    ITextRangeProvider Clone();

#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.Bool)]
#endif
    bool Compare(ITextRangeProvider? range);

    int CompareEndpoints(
        UiaTextPatternRangeEndpoint endpoint,
        ITextRangeProvider targetRange,
        UiaTextPatternRangeEndpoint targetEndpoint);

    void ExpandToEnclosingUnit(UiaTextUnit unit);

#if !NET8_0_OR_GREATER
    ITextRangeProvider? FindAttribute(
        int attributeId,
        object? value,
        [MarshalAs(UnmanagedType.Bool)] bool backward);

    ITextRangeProvider? FindText(
        [MarshalAs(UnmanagedType.BStr)] string text,
        [MarshalAs(UnmanagedType.Bool)] bool backward,
        [MarshalAs(UnmanagedType.Bool)] bool ignoreCase);
#else
    ITextRangeProvider? FindAttribute(int attributeId, object? value, bool backward);

    ITextRangeProvider? FindText(string text, bool backward, bool ignoreCase);
#endif

    object? GetAttributeValue(int attributeId);

#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_R8)]
#endif
    double[] GetBoundingRectangles();

    IRawElementProviderSimple? GetEnclosingElement();

#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.BStr)]
#endif
    string GetText(int maxLength);

    int Move(UiaTextUnit unit, int count);

    int MoveEndpointByUnit(UiaTextPatternRangeEndpoint endpoint, UiaTextUnit unit, int count);

    void MoveEndpointByRange(
        UiaTextPatternRangeEndpoint endpoint,
        ITextRangeProvider targetRange,
        UiaTextPatternRangeEndpoint targetEndpoint);

    void Select();

    void AddToSelection();

    void RemoveFromSelection();

#if !NET8_0_OR_GREATER
    void ScrollIntoView([MarshalAs(UnmanagedType.Bool)] bool alignToTop);

    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_UNKNOWN)]
#else
    void ScrollIntoView(bool alignToTop);
#endif
    IRawElementProviderSimple[] GetChildren();
}

/// <summary>
/// Standard Windows UI Automation COM interface <c>ITextProvider</c> (<c>UIA_TextPatternId = 10014</c>).
/// Vtable member ordering matches <c>UIAutomationCore.idl</c> exactly.
/// </summary>
#if !NET8_0_OR_GREATER
[ComImport]
[ComVisible(true)]
[Guid("3589C92C-63F3-4367-99BB-ADA653B77CF2")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
#endif
public interface ITextProvider
{
#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_UNKNOWN)]
#endif
    ITextRangeProvider[] GetSelection();

#if !NET8_0_OR_GREATER
    [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_UNKNOWN)]
#endif
    ITextRangeProvider[] GetVisibleRanges();

    ITextRangeProvider? RangeFromChild(IRawElementProviderSimple childElement);

    ITextRangeProvider? RangeFromPoint(UiaPoint screenLocation);

    ITextRangeProvider DocumentRange { get; }

    UiaSupportedTextSelection SupportedTextSelection { get; }
}

/// <summary>
/// Windows UI Automation root provider bridging <see cref="IMacAccessibilityProvider"/> snapshots,
/// <see cref="IMacAccessibilityActionProvider"/> actions, and <see cref="IMacAccessibilityPatternProvider"/>
/// deep control patterns &amp; live events to screen readers (Windows Narrator, NVDA, Inspect)
/// via <c>WM_GETOBJECT</c> and <c>uiautomationcore.dll</c>.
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

    /// <summary>
    /// Sentinel returned by <see cref="IScrollProvider.HorizontalScrollPercent"/> and
    /// <see cref="IScrollProvider.VerticalScrollPercent"/> when an axis is not scrollable (<c>UIA_ScrollPatternNoScroll</c>).
    /// </summary>
    public const double UiaScrollPatternNoScroll = -1.0;

    // UIA Pattern IDs (UIAutomationClient.h)
    public const int UiaInvokePatternId = 10000;
    public const int UiaSelectionPatternId = 10001;
    public const int UiaValuePatternId = 10002;
    public const int UiaRangeValuePatternId = 10003;
    public const int UiaScrollPatternId = 10004;
    public const int UiaExpandCollapsePatternId = 10005;
    public const int UiaGridPatternId = 10006;
    public const int UiaGridItemPatternId = 10007;
    public const int UiaSelectionItemPatternId = 10010;
    public const int UiaTextPatternId = 10014;
    public const int UiaTogglePatternId = 10015;

    // UIA Event IDs (UIAutomationClient.h)
    public const int UiaToolTipOpenedEventId = 20000;
    public const int UiaToolTipClosedEventId = 20001;
    public const int UiaStructureChangedEventId = 20002;
    public const int UiaMenuOpenedEventId = 20003;
    public const int UiaAutomationPropertyChangedEventId = 20004;
    public const int UiaAutomationFocusChangedEventId = 20005;
    public const int UiaInvokedEventId = 20009;
    public const int UiaSelectionItemElementAddedToSelectionEventId = 20010;
    public const int UiaSelectionItemElementRemovedFromSelectionEventId = 20011;
    public const int UiaSelectionItemElementSelectedEventId = 20012;
    public const int UiaSelectionInvalidatedEventId = 20013;
    public const int UiaTextTextSelectionChangedEventId = 20014;
    public const int UiaTextTextChangedEventId = 20015;
    public const int UiaLiveRegionChangedEventId = 20024;

    // UIA Property IDs (UIAutomationClient.h)
    public const int UiaRuntimeIdPropertyId = 30000;
    public const int UiaBoundingRectanglePropertyId = 30001;
    public const int UiaControlTypePropertyId = 30003;
    public const int UiaNamePropertyId = 30005;
    public const int UiaHasKeyboardFocusPropertyId = 30008;
    public const int UiaIsKeyboardFocusablePropertyId = 30009;
    public const int UiaIsEnabledPropertyId = 30010;
    public const int UiaAutomationIdPropertyId = 30011;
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
    public const int UiaScrollHorizontalScrollPercentPropertyId = 30053;
    public const int UiaScrollHorizontalViewSizePropertyId = 30054;
    public const int UiaScrollVerticalScrollPercentPropertyId = 30055;
    public const int UiaScrollVerticalViewSizePropertyId = 30056;
    public const int UiaScrollHorizontallyScrollablePropertyId = 30057;
    public const int UiaScrollVerticallyScrollablePropertyId = 30058;
    public const int UiaSelectionCanSelectMultiplePropertyId = 30060;
    public const int UiaSelectionIsSelectionRequiredPropertyId = 30061;
    public const int UiaGridRowCountPropertyId = 30062;
    public const int UiaGridColumnCountPropertyId = 30063;
    public const int UiaGridItemRowPropertyId = 30064;
    public const int UiaGridItemColumnPropertyId = 30065;
    public const int UiaGridItemRowSpanPropertyId = 30066;
    public const int UiaGridItemColumnSpanPropertyId = 30067;
    public const int UiaExpandCollapseExpandCollapseStatePropertyId = 30070;
    public const int UiaSelectionItemIsSelectedPropertyId = 30079;
    public const int UiaToggleToggleStatePropertyId = 30086;
    public const int UiaLiveSettingPropertyId = 30135;

    // UIA Text Attribute IDs (UIAutomationClient.h)
    public const int UiaTextIsReadOnlyAttributeId = 40015;

    // UIA ControlType IDs (UIAutomationClient.h)
    public const int UiaButtonControlTypeId = 50000;
    public const int UiaCalendarControlTypeId = 50001;
    public const int UiaCheckBoxControlTypeId = 50002;
    public const int UiaComboBoxControlTypeId = 50003;
    public const int UiaEditControlTypeId = 50004;
    public const int UiaHyperlinkControlTypeId = 50005;
    public const int UiaImageControlTypeId = 50006;
    public const int UiaListItemControlTypeId = 50007;
    public const int UiaListControlTypeId = 50008;
    public const int UiaMenuControlTypeId = 50009;
    public const int UiaMenuBarControlTypeId = 50010;
    public const int UiaMenuItemControlTypeId = 50011;
    public const int UiaProgressBarControlTypeId = 50012;
    public const int UiaRadioButtonControlTypeId = 50013;
    public const int UiaScrollBarControlTypeId = 50014;
    public const int UiaSliderControlTypeId = 50015;
    public const int UiaSpinnerControlTypeId = 50016;
    public const int UiaStatusBarControlTypeId = 50017;
    public const int UiaTabControlTypeId = 50018;
    public const int UiaTabItemControlTypeId = 50019;
    public const int UiaTextControlTypeId = 50020;
    public const int UiaToolBarControlTypeId = 50021;
    public const int UiaToolTipControlTypeId = 50022;
    public const int UiaTreeControlTypeId = 50023;
    public const int UiaTreeItemControlTypeId = 50024;
    public const int UiaCustomControlTypeId = 50025;
    public const int UiaGroupControlTypeId = 50026;
    public const int UiaDataGridControlTypeId = 50028;
    public const int UiaDataItemControlTypeId = 50029;
    public const int UiaDocumentControlTypeId = 50030;
    public const int UiaWindowControlTypeId = 50032;
    public const int UiaPaneControlTypeId = 50033;
    public const int UiaHeaderControlTypeId = 50034;
    public const int UiaHeaderItemControlTypeId = 50035;
    public const int UiaTitleBarControlTypeId = 50037;
    public const int UiaSeparatorControlTypeId = 50038;

    // AppendRuntimeId sentinel used by UI Automation for non-HWND fragments
    internal const int UiaAppendRuntimeId = 3;

    private readonly IntPtr _hwnd;
    private readonly object _subscriptionSync = new();
    private readonly object _snapshotCacheSync = new();

    private volatile Func<IMacAccessibilityProvider?>? _providerAccessor;
    private volatile Func<float>? _dpiScaleAccessor;
    private volatile IMacAccessibilityProvider? _trackedProvider;
    private IMacAccessibilityPatternProvider? _subscribedPatternProvider;

    private MacAccessibilityNode? _cachedRootNode;
    private IMacAccessibilityProvider? _cachedSnapshotProvider;
    private long _cachedRootTimestampTicks;

    private int _snapshotCacheTtlMs = 16;
    private int _uiThreadMarshalTimeoutMs = 100;
    private int _snapshotBuildCount;
    private int _raisedEventCount;
    private int _nativeRaisedEventCount;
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

        SyncPatternProviderSubscription(TryInvokeAccessorUnsafe());
    }

    /// <summary>
    /// Gets or sets the attached <see cref="IMacAccessibilityProvider"/>.
    /// Automatically subscribes to <see cref="IMacAccessibilityPatternProvider.AccessibilityEventRaised"/>
    /// when attached or swapped and unsubscribes from any previously attached provider.
    /// </summary>
    public IMacAccessibilityProvider? Provider
    {
        get => TryGetProvider();
        set
        {
            if (_disconnected)
                return;

            _providerAccessor = value != null ? () => value : null;
            SyncPatternProviderSubscription(value);
            InvalidateSnapshotCache();
        }
    }

    /// <summary>
    /// Gets or sets the short-lived accessibility tree snapshot cache time-to-live in milliseconds.
    /// Defaults to <c>16</c> ms so burst UIA tree walks reuse a single snapshot. Set to <c>0</c> to disable caching.
    /// </summary>
    public int SnapshotCacheTtlMs
    {
        get => Volatile.Read(ref _snapshotCacheTtlMs);
        set => Volatile.Write(ref _snapshotCacheTtlMs, Math.Max(0, value));
    }

    /// <summary>
    /// Gets or sets the maximum timeout in milliseconds when marshaling off-UI-thread UIA calls
    /// onto a bound <see cref="MacDispatcher"/> UI thread before falling back gracefully to avoid MTA deadlocks.
    /// </summary>
    public int UiThreadMarshalTimeoutMs
    {
        get => Volatile.Read(ref _uiThreadMarshalTimeoutMs);
        set => Volatile.Write(ref _uiThreadMarshalTimeoutMs, Math.Max(0, value));
    }

    /// <summary>
    /// Gets the total number of accessibility tree snapshots built from the attached provider.
    /// </summary>
    public int SnapshotBuildCount => Volatile.Read(ref _snapshotBuildCount);

    /// <summary>
    /// Gets the total number of live accessibility events bridged by this provider.
    /// </summary>
    public int RaisedEventCount => Volatile.Read(ref _raisedEventCount);

    /// <summary>
    /// Gets the number of live accessibility events dispatched into native <c>uiautomationcore.dll</c>
    /// while at least one UI Automation client was actively listening.
    /// </summary>
    public int NativeRaisedEventCount => Volatile.Read(ref _nativeRaisedEventCount);

    /// <summary>
    /// Gets a value indicating whether <see cref="Disconnect"/> has been invoked during window teardown.
    /// </summary>
    public bool IsDisconnected => _disconnected;

    /// <summary>
    /// Immediately invalidates any cached accessibility tree snapshot so subsequent UIA queries rebuild from live state.
    /// </summary>
    public void InvalidateSnapshotCache()
    {
        lock (_snapshotCacheSync)
        {
            _cachedRootNode = null;
            _cachedSnapshotProvider = null;
            _cachedRootTimestampTicks = 0;
        }
    }

    [DllImport(Win32Native.UiAutomationCore, EntryPoint = "UiaClientsAreListening")]
    private static extern int UiaClientsAreListeningNative();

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

    [DllImport(Win32Native.UiAutomationCore, EntryPoint = "UiaRaiseAutomationEvent")]
    private static extern int UiaRaiseAutomationEventNative(
        IntPtr pProvider,
        int id);

    [DllImport(Win32Native.UiAutomationCore, EntryPoint = "UiaRaiseAutomationPropertyChangedEvent")]
    private static extern int UiaRaiseAutomationPropertyChangedEventNative(
        IntPtr pProvider,
        int id,
        Win32UiaComWrappers.NativeVariant oldValue,
        Win32UiaComWrappers.NativeVariant newValue);

    [DllImport(Win32Native.UiAutomationCore, EntryPoint = "UiaRaiseStructureChangedEvent")]
    private static extern unsafe int UiaRaiseStructureChangedEventNative(
        IntPtr pProvider,
        UiaStructureChangeType structureChangeType,
        int* pRuntimeId,
        int cRuntimeIdLen);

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

    [DllImport(Win32Native.UiAutomationCore)]
    private static extern int UiaRaiseAutomationEvent(
        [MarshalAs(UnmanagedType.Interface)] IRawElementProviderSimple? pProvider,
        int id);

    [DllImport(Win32Native.UiAutomationCore)]
    private static extern int UiaRaiseAutomationPropertyChangedEvent(
        [MarshalAs(UnmanagedType.Interface)] IRawElementProviderSimple? pProvider,
        int id,
        [MarshalAs(UnmanagedType.Struct)] object? oldValue,
        [MarshalAs(UnmanagedType.Struct)] object? newValue);

    [DllImport(Win32Native.UiAutomationCore)]
    private static extern int UiaRaiseStructureChangedEvent(
        [MarshalAs(UnmanagedType.Interface)] IRawElementProviderSimple? pProvider,
        UiaStructureChangeType structureChangeType,
        int[]? pRuntimeId,
        int cRuntimeIdLen);
#endif

    /// <summary>
    /// Fast guard checking whether Windows UI Automation currently has at least one active assistive client listening.
    /// Always returns <see langword="false"/> on non-Windows platforms or when <c>uiautomationcore.dll</c> is unavailable.
    /// </summary>
    public static bool AreClientsListening()
    {
        if (!PlatformInfo.IsWindows)
            return false;

        try
        {
            return UiaClientsAreListeningNative() != 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Maps a semantic <see cref="MacAccessibilityRole"/> (<c>0..38</c>) to the corresponding
    /// Windows UI Automation <c>UIA_*ControlTypeId</c> constant (<c>50000..50038</c>).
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
        MacAccessibilityRole.Custom => UiaCustomControlTypeId,
        MacAccessibilityRole.DataGrid => UiaDataGridControlTypeId,
        MacAccessibilityRole.DataItem => UiaDataItemControlTypeId,
        MacAccessibilityRole.Header => UiaHeaderControlTypeId,
        MacAccessibilityRole.HeaderItem => UiaHeaderItemControlTypeId,
        MacAccessibilityRole.MenuBar => UiaMenuBarControlTypeId,
        MacAccessibilityRole.StatusBar => UiaStatusBarControlTypeId,
        MacAccessibilityRole.Tooltip => UiaToolTipControlTypeId,
        MacAccessibilityRole.Separator => UiaSeparatorControlTypeId,
        MacAccessibilityRole.Calendar => UiaCalendarControlTypeId,
        MacAccessibilityRole.Document => UiaDocumentControlTypeId,
        MacAccessibilityRole.Spinner => UiaSpinnerControlTypeId,
        MacAccessibilityRole.TitleBar => UiaTitleBarControlTypeId,
        MacAccessibilityRole.Chart => UiaImageControlTypeId,
        _ => UiaCustomControlTypeId
    };

    /// <summary>
    /// Maps a live-region politeness hint (<c>"polite"</c>, <c>"assertive"</c>, or <c>"off"</c>)
    /// to the Windows UI Automation <see cref="UiaLiveSetting"/> enum value.
    /// </summary>
    public static UiaLiveSetting MapLiveRegionPoliteness(string? politeness)
    {
        if (string.IsNullOrWhiteSpace(politeness))
            return UiaLiveSetting.Off;

        string trimmed = politeness!.Trim();
        if (string.Equals(trimmed, "assertive", StringComparison.OrdinalIgnoreCase))
            return UiaLiveSetting.Assertive;

        if (string.Equals(trimmed, "polite", StringComparison.OrdinalIgnoreCase))
            return UiaLiveSetting.Polite;

        return UiaLiveSetting.Off;
    }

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
    /// Raises a UI Automation focus-changed event (<c>UIA_AutomationFocusChangedEventId = 20005</c>),
    /// guarded by <c>PlatformInfo.IsWindows &amp;&amp; UiaClientsAreListening()</c>.
    /// </summary>
    public void RaiseFocusChanged(int runtimeId = 0, MacAccessibilityNode? node = null)
    {
        if (_disconnected)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        IRawElementProviderSimple target = ResolveEventTargetProvider(runtimeId, node);
        if (TryRaiseNativeAutomationEvent(target, UiaAutomationFocusChangedEventId))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    /// <summary>
    /// Raises a UI Automation focus-changed event for the explicit fragment provider,
    /// guarded by <c>PlatformInfo.IsWindows &amp;&amp; UiaClientsAreListening()</c>.
    /// </summary>
    public void RaiseFocusChanged(IRawElementProviderSimple provider)
    {
        if (_disconnected || provider == null)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        if (TryRaiseNativeAutomationEvent(provider, UiaAutomationFocusChangedEventId))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    /// <summary>
    /// Raises a UI Automation property-changed event (<c>UiaRaiseAutomationPropertyChangedEvent</c>),
    /// guarded by <c>PlatformInfo.IsWindows &amp;&amp; UiaClientsAreListening()</c>.
    /// </summary>
    public void RaisePropertyChanged(
        int runtimeId,
        int propertyId,
        object? oldValue = null,
        object? newValue = null,
        MacAccessibilityNode? node = null)
    {
        if (_disconnected)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        IRawElementProviderSimple target = ResolveEventTargetProvider(runtimeId, node);
        if (TryRaiseNativePropertyChangedEvent(target, propertyId, oldValue, newValue))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    /// <summary>
    /// Raises a UI Automation property-changed event for the explicit fragment provider,
    /// guarded by <c>PlatformInfo.IsWindows &amp;&amp; UiaClientsAreListening()</c>.
    /// </summary>
    public void RaisePropertyChanged(
        IRawElementProviderSimple provider,
        int propertyId,
        object? oldValue = null,
        object? newValue = null)
    {
        if (_disconnected || provider == null)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        if (TryRaiseNativePropertyChangedEvent(provider, propertyId, oldValue, newValue))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    /// <summary>
    /// Raises a UI Automation tree structure-changed event (<c>UiaRaiseStructureChangedEvent</c>),
    /// guarded by <c>PlatformInfo.IsWindows &amp;&amp; UiaClientsAreListening()</c>.
    /// </summary>
    public void RaiseStructureChanged(
        int runtimeId = 0,
        UiaStructureChangeType changeType = UiaStructureChangeType.ChildrenInvalidated,
        MacAccessibilityNode? node = null)
    {
        if (_disconnected)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        IRawElementProviderSimple target = ResolveEventTargetProvider(runtimeId, node);
        int[]? idArray = runtimeId > 0 ? new[] { UiaAppendRuntimeId, runtimeId } : null;
        if (TryRaiseNativeStructureChangedEvent(target, changeType, idArray))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    /// <summary>
    /// Raises a UI Automation tree structure-changed event for the explicit fragment provider,
    /// guarded by <c>PlatformInfo.IsWindows &amp;&amp; UiaClientsAreListening()</c>.
    /// </summary>
    public void RaiseStructureChanged(
        IRawElementProviderSimple provider,
        UiaStructureChangeType changeType = UiaStructureChangeType.ChildrenInvalidated,
        int[]? runtimeId = null)
    {
        if (_disconnected || provider == null)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        if (TryRaiseNativeStructureChangedEvent(provider, changeType, runtimeId))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    /// <summary>
    /// Raises a UI Automation live-region changed event (<c>UIA_LiveRegionChangedEventId = 20024</c>),
    /// guarded by <c>PlatformInfo.IsWindows &amp;&amp; UiaClientsAreListening()</c>.
    /// </summary>
    public void RaiseLiveRegionChanged(int runtimeId = 0, MacAccessibilityNode? node = null)
    {
        if (_disconnected)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        IRawElementProviderSimple target = ResolveEventTargetProvider(runtimeId, node);
        if (TryRaiseNativeAutomationEvent(target, UiaLiveRegionChangedEventId))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    /// <summary>
    /// Raises a UI Automation live-region changed event for the explicit fragment provider,
    /// guarded by <c>PlatformInfo.IsWindows &amp;&amp; UiaClientsAreListening()</c>.
    /// </summary>
    public void RaiseLiveRegionChanged(IRawElementProviderSimple provider)
    {
        if (_disconnected || provider == null)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        if (TryRaiseNativeAutomationEvent(provider, UiaLiveRegionChangedEventId))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    /// <summary>
    /// Disconnects this provider from the hosting window, unsubscribes live accessibility events,
    /// clears cached snapshots, and releases captured callbacks cleanly so lingering COM screen-reader
    /// references cannot access disposed window or visual tree state.
    /// </summary>
    public void Disconnect()
    {
        if (Interlocked.Exchange(ref _disconnectedFlag, 1) != 0)
            return;

        _disconnected = true;
        _providerAccessor = null;
        _dpiScaleAccessor = null;

        DetachPatternProviderSubscription();
        InvalidateSnapshotCache();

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
    public object? GetPatternProvider(int patternId)
    {
        if (_disconnected)
            return null;

        MacAccessibilityNode? rootNode = TryGetRootNode();
        if (rootNode == null || !SupportsPattern(rootNode, patternId))
            return null;

        return new Win32AccessibilityNodeProvider(this, this, rootNode);
    }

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
        if (!TryInvokeOnUiThreadWithTimeout(() => source.HitTestAccessibilityNode(dipPoint), out MacAccessibilityNode? hit))
            return this;

        if (hit == null)
            return this;

        MacAccessibilityNode? root = TryGetRootNode();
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

        if (!TryInvokeOnUiThreadWithTimeout(() => source.GetFocusedAccessibilityNode(), out MacAccessibilityNode? focused) ||
            focused == null)
        {
            return null;
        }

        MacAccessibilityNode? root = TryGetRootNode();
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
        MacAccessibilityRole.DataItem => true,
        MacAccessibilityRole.HeaderItem => true,
        _ => false
    };

    internal static bool SupportsTogglePattern(MacAccessibilityNode node) =>
        node.Role == MacAccessibilityRole.CheckBox ||
        node.Role == MacAccessibilityRole.ToggleSwitch ||
        node.Role == MacAccessibilityRole.RadioButton ||
        node.IsChecked.HasValue;

    internal static bool SupportsValuePattern(MacAccessibilityNode node) =>
        node.Role == MacAccessibilityRole.TextBox ||
        node.Role == MacAccessibilityRole.ComboBox ||
        node.Role == MacAccessibilityRole.Spinner ||
        node.Role == MacAccessibilityRole.Document;

    internal static bool SupportsRangeValuePattern(MacAccessibilityNode node) =>
        node.Role == MacAccessibilityRole.Slider ||
        node.Role == MacAccessibilityRole.ProgressBar ||
        node.Role == MacAccessibilityRole.ScrollBar ||
        node.Role == MacAccessibilityRole.Spinner;

    internal static bool SupportsSelectionPattern(MacAccessibilityNode node)
    {
        if (node.CanSelectMultiple || IsSelectionContainerRole(node.Role))
            return true;

        for (int i = 0; i < node.Children.Count; i++)
        {
            if (node.Children[i].IsSelected)
                return true;
        }

        return false;
    }

    internal static bool SupportsSelectionItemPattern(MacAccessibilityNode node) =>
        node.IsSelected ||
        node.Role == MacAccessibilityRole.ListItem ||
        node.Role == MacAccessibilityRole.TreeItem ||
        node.Role == MacAccessibilityRole.TabItem ||
        node.Role == MacAccessibilityRole.DataItem ||
        node.Role == MacAccessibilityRole.RadioButton;

    internal static bool SupportsExpandCollapsePattern(MacAccessibilityNode node) =>
        node.IsExpanded.HasValue ||
        node.Role == MacAccessibilityRole.ComboBox ||
        node.Role == MacAccessibilityRole.TreeItem ||
        (node.Role == MacAccessibilityRole.MenuItem && node.Children.Count > 0);

    internal static bool SupportsScrollPattern(MacAccessibilityNode node) =>
        node.IsHorizontallyScrollable ||
        node.IsVerticallyScrollable ||
        node.ScrollPercentX.HasValue ||
        node.ScrollPercentY.HasValue;

    internal static bool SupportsGridPattern(MacAccessibilityNode node) =>
        node.Role == MacAccessibilityRole.DataGrid ||
        node.RowCount > 0 ||
        node.ColumnCount > 0;

    internal static bool SupportsGridItemPattern(MacAccessibilityNode node) =>
        node.RowIndex >= 0 ||
        node.ColumnIndex >= 0 ||
        node.Role == MacAccessibilityRole.DataItem;

    internal static bool SupportsTextPattern(MacAccessibilityNode node) =>
        node.Role == MacAccessibilityRole.TextBox ||
        node.Role == MacAccessibilityRole.Document ||
        node.Role == MacAccessibilityRole.Text;

    internal static bool SupportsPattern(MacAccessibilityNode node, int patternId) => patternId switch
    {
        UiaInvokePatternId => SupportsInvokePattern(node),
        UiaTogglePatternId => SupportsTogglePattern(node),
        UiaValuePatternId => SupportsValuePattern(node),
        UiaRangeValuePatternId => SupportsRangeValuePattern(node),
        UiaSelectionPatternId => SupportsSelectionPattern(node),
        UiaSelectionItemPatternId => SupportsSelectionItemPattern(node),
        UiaExpandCollapsePatternId => SupportsExpandCollapsePattern(node),
        UiaScrollPatternId => SupportsScrollPattern(node),
        UiaGridPatternId => SupportsGridPattern(node),
        UiaGridItemPatternId => SupportsGridItemPattern(node),
        UiaTextPatternId => SupportsTextPattern(node),
        _ => false
    };

    internal static bool IsSelectionContainerRole(MacAccessibilityRole role) => role switch
    {
        MacAccessibilityRole.List => true,
        MacAccessibilityRole.Tree => true,
        MacAccessibilityRole.Tab => true,
        MacAccessibilityRole.DataGrid => true,
        MacAccessibilityRole.ComboBox => true,
        MacAccessibilityRole.Calendar => true,
        _ => false
    };

    internal static bool ResolveIsSelected(MacAccessibilityNode node) =>
        node.IsSelected || (node.Role == MacAccessibilityRole.RadioButton && node.IsChecked == true);

    internal static UiaExpandCollapseState ResolveExpandCollapseState(MacAccessibilityNode node)
    {
        if (node.IsExpanded.HasValue)
            return node.IsExpanded.Value ? UiaExpandCollapseState.Expanded : UiaExpandCollapseState.Collapsed;

        if (node.Role == MacAccessibilityRole.ComboBox)
            return node.Children.Count > 0 ? UiaExpandCollapseState.Expanded : UiaExpandCollapseState.Collapsed;

        return UiaExpandCollapseState.LeafNode;
    }

    internal static double GetHorizontalScrollPercent(MacAccessibilityNode node)
    {
        if (!node.IsHorizontallyScrollable && !node.ScrollPercentX.HasValue)
            return UiaScrollPatternNoScroll;

        return ClampDouble(SanitizeFiniteDouble(node.ScrollPercentX ?? 0.0, 0.0), 0.0, 100.0);
    }

    internal static double GetVerticalScrollPercent(MacAccessibilityNode node)
    {
        if (!node.IsVerticallyScrollable && !node.ScrollPercentY.HasValue)
            return UiaScrollPatternNoScroll;

        return ClampDouble(SanitizeFiniteDouble(node.ScrollPercentY ?? 0.0, 0.0), 0.0, 100.0);
    }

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

            case UiaAutomationIdPropertyId:
                return node.AutomationId is { Length: > 0 } automationId ? automationId : null;

            case UiaBoundingRectanglePropertyId:
            {
                UiaRect rect = ComputeScreenRect(node.Bounds);
                return new[] { rect.left, rect.top, rect.width, rect.height };
            }

            case UiaValueValuePropertyId:
                return node.Value;

            case UiaValueIsReadOnlyPropertyId:
                return SupportsValuePattern(node) ? (!node.IsEnabled || node.IsReadOnly) : (object?)null;

            case UiaRangeValueValuePropertyId:
                if (SupportsRangeValuePattern(node))
                {
                    GetNodeRangeValues(node, out double val, out _, out _, out _, out _);
                    return val;
                }
                return null;

            case UiaRangeValueIsReadOnlyPropertyId:
                return SupportsRangeValuePattern(node)
                    ? (!node.IsEnabled || node.IsReadOnly || node.Role == MacAccessibilityRole.ProgressBar)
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

            case UiaScrollHorizontalScrollPercentPropertyId:
                return SupportsScrollPattern(node) ? GetHorizontalScrollPercent(node) : (object?)null;

            case UiaScrollHorizontalViewSizePropertyId:
                return SupportsScrollPattern(node) ? (node.IsHorizontallyScrollable ? 50.0 : 100.0) : (object?)null;

            case UiaScrollVerticalScrollPercentPropertyId:
                return SupportsScrollPattern(node) ? GetVerticalScrollPercent(node) : (object?)null;

            case UiaScrollVerticalViewSizePropertyId:
                return SupportsScrollPattern(node) ? (node.IsVerticallyScrollable ? 50.0 : 100.0) : (object?)null;

            case UiaScrollHorizontallyScrollablePropertyId:
                return SupportsScrollPattern(node) ? node.IsHorizontallyScrollable : (object?)null;

            case UiaScrollVerticallyScrollablePropertyId:
                return SupportsScrollPattern(node) ? node.IsVerticallyScrollable : (object?)null;

            case UiaSelectionCanSelectMultiplePropertyId:
                return SupportsSelectionPattern(node) ? node.CanSelectMultiple : (object?)null;

            case UiaSelectionIsSelectionRequiredPropertyId:
                return SupportsSelectionPattern(node) ? (node.Role == MacAccessibilityRole.Tab) : (object?)null;

            case UiaSelectionItemIsSelectedPropertyId:
                return SupportsSelectionItemPattern(node) ? ResolveIsSelected(node) : (object?)null;

            case UiaExpandCollapseExpandCollapseStatePropertyId:
                return SupportsExpandCollapsePattern(node) ? (int)ResolveExpandCollapseState(node) : (object?)null;

            case UiaGridRowCountPropertyId:
                return SupportsGridPattern(node) ? Math.Max(0, node.RowCount) : (object?)null;

            case UiaGridColumnCountPropertyId:
                return SupportsGridPattern(node) ? Math.Max(0, node.ColumnCount) : (object?)null;

            case UiaGridItemRowPropertyId:
                return SupportsGridItemPattern(node) ? Math.Max(0, node.RowIndex) : (object?)null;

            case UiaGridItemColumnPropertyId:
                return SupportsGridItemPattern(node) ? Math.Max(0, node.ColumnIndex) : (object?)null;

            case UiaGridItemRowSpanPropertyId:
                return SupportsGridItemPattern(node) ? 1 : (object?)null;

            case UiaGridItemColumnSpanPropertyId:
                return SupportsGridItemPattern(node) ? 1 : (object?)null;

            case UiaHelpTextPropertyId:
                return node.HelpText;

            case UiaHasKeyboardFocusPropertyId:
                return node.IsFocused;

            case UiaIsKeyboardFocusablePropertyId:
                return node.IsFocusable;

            case UiaIsControlElementPropertyId:
                return true;

            case UiaIsContentElementPropertyId:
                return node.Role != MacAccessibilityRole.Separator;

            case UiaToggleToggleStatePropertyId:
                return node.IsChecked.HasValue ? (node.IsChecked.Value ? 1 : 0) : null;

            case UiaLiveSettingPropertyId:
                return (int)MapLiveRegionPoliteness(node.LiveRegionPoliteness);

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

    internal MacAccessibilityNode? TryGetLiveRootNode() => TryGetRootNode();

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

    internal void ExecuteSelectNode(int runtimeId)
    {
        ExecuteProviderOperationOnUiThread(provider =>
        {
            if (provider is IMacAccessibilityPatternProvider pattern && pattern.TrySelectItem(runtimeId))
                return;

            if (provider is IMacAccessibilityActionProvider actions)
            {
                if (!actions.InvokeAccessibilityNode(runtimeId))
                    actions.ToggleAccessibilityNode(runtimeId);
            }
        });
    }

    internal void ExecuteExpandCollapseNode(int runtimeId, bool expand)
    {
        ExecuteProviderOperationOnUiThread(provider =>
        {
            if (provider is IMacAccessibilityPatternProvider pattern && pattern.TryExpandCollapse(runtimeId, expand))
                return;

            if (provider is IMacAccessibilityActionProvider actions)
            {
                if (!actions.ToggleAccessibilityNode(runtimeId))
                    actions.InvokeAccessibilityNode(runtimeId);
            }
        });
    }

    internal void ExecuteScrollNode(int runtimeId, double? horizontalPercent, double? verticalPercent)
    {
        if (!horizontalPercent.HasValue && !verticalPercent.HasValue)
            return;

        double? clampedH = horizontalPercent.HasValue
            ? ClampDouble(SanitizeFiniteDouble(horizontalPercent.Value, 0.0), 0.0, 100.0)
            : null;
        double? clampedV = verticalPercent.HasValue
            ? ClampDouble(SanitizeFiniteDouble(verticalPercent.Value, 0.0), 0.0, 100.0)
            : null;

        ExecuteProviderOperationOnUiThread(provider =>
        {
            if (provider is IMacAccessibilityPatternProvider pattern)
                pattern.TryScroll(runtimeId, clampedH, clampedV);
        });
    }

    internal IRawElementProviderSimple? ResolveGridCellFragment(
        IRawElementProviderFragment gridFragment,
        MacAccessibilityNode gridNode,
        int row,
        int column)
    {
        if (_disconnected || row < 0 || column < 0)
            return null;

        IMacAccessibilityProvider? source = TryGetProvider();
        if (source is IMacAccessibilityPatternProvider pattern)
        {
            if (TryInvokeOnUiThreadWithTimeout(
                    () => pattern.TryGetGridCell(gridNode.RuntimeId, row, column),
                    out MacAccessibilityNode? cellNode) &&
                cellNode != null)
            {
                MacAccessibilityNode? root = TryGetRootNode();
                IRawElementProviderFragment? located = FindFragmentForNode(this, root, cellNode.RuntimeId);
                if (located is IRawElementProviderSimple locatedSimple)
                    return locatedSimple;

                return new Win32AccessibilityNodeProvider(this, gridFragment, cellNode);
            }
        }

        // Fallback: search snapshot children/descendants for a matching (RowIndex, ColumnIndex) cell.
        return FindGridCellFragmentInSubtree(gridFragment, gridNode, row, column);
    }

    internal void ResolveTextRange(
        MacAccessibilityNode node,
        out string text,
        out int selectionStart,
        out int selectionLength)
    {
        text = node.Value ?? (node.Role == MacAccessibilityRole.Text ? node.Name : string.Empty);
        selectionStart = 0;
        selectionLength = 0;

        if (!_disconnected && TryGetProvider() is IMacAccessibilityPatternProvider pattern)
        {
            if (TryInvokeOnUiThreadWithTimeout(
                    () =>
                    {
                        if (pattern.TryGetTextRange(node.RuntimeId, out string t, out int s, out int l))
                            return (Succeeded: true, Text: t ?? string.Empty, Start: s, Length: l);

                        return (Succeeded: false, Text: string.Empty, Start: 0, Length: 0);
                    },
                    out var result) &&
                result.Succeeded)
            {
                text = result.Text;
                selectionStart = ClampInt(result.Start, 0, text.Length);
                selectionLength = ClampInt(result.Length, 0, text.Length - selectionStart);
                return;
            }
        }

        selectionStart = ClampInt(selectionStart, 0, text.Length);
        selectionLength = ClampInt(selectionLength, 0, text.Length - selectionStart);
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
            if (TryGetProvider() is IMacAccessibilityActionProvider actions)
            {
                if (TryInvokeOnUiThreadWithTimeout(
                        () =>
                        {
                            if (actions.TryGetAccessibilityNodeRange(node.RuntimeId, out double v, out double min, out double max))
                                return (Succeeded: true, Value: v, Min: min, Max: max);

                            return (Succeeded: false, Value: 0.0, Min: 0.0, Max: 0.0);
                        },
                        out var rangeResult) &&
                    rangeResult.Succeeded)
                {
                    value = SanitizeFiniteDouble(rangeResult.Value, 0.0);
                    minimum = SanitizeFiniteDouble(rangeResult.Min, 0.0);
                    maximum = SanitizeFiniteDouble(rangeResult.Max, Math.Max(minimum, value));
                    if (maximum < minimum)
                        maximum = minimum;
                    resolvedFromProvider = true;
                }
            }
        }

        if (!resolvedFromProvider)
        {
            if (node.Value is { Length: > 0 } rawValue &&
                !string.IsNullOrWhiteSpace(rawValue) &&
                double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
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

    private void OnProviderAccessibilityEventRaised(MacAccessibilityEventArgs args)
    {
        if (_disconnected || args == null)
            return;

        switch (args.Kind)
        {
            case MacAccessibilityEventKind.FocusChanged:
                RaiseFocusChanged(args.RuntimeId, args.Node);
                break;

            case MacAccessibilityEventKind.NameChanged:
                RaisePropertyChanged(args.RuntimeId, UiaNamePropertyId, args.OldValue, args.NewValue, args.Node);
                break;

            case MacAccessibilityEventKind.ValueChanged:
                RaisePropertyChanged(args.RuntimeId, UiaValueValuePropertyId, args.OldValue, args.NewValue, args.Node);
                break;

            case MacAccessibilityEventKind.SelectionChanged:
            {
                int eventId = IsSelectionContainerRole(args.Role)
                    ? UiaSelectionInvalidatedEventId
                    : UiaSelectionItemElementSelectedEventId;
                RaiseAutomationEventForNode(args.RuntimeId, eventId, args.Node);
                break;
            }

            case MacAccessibilityEventKind.ExpandCollapseChanged:
                RaisePropertyChanged(
                    args.RuntimeId,
                    UiaExpandCollapseExpandCollapseStatePropertyId,
                    ParseExpandCollapseStateValue(args.OldValue),
                    ParseExpandCollapseStateValue(args.NewValue),
                    args.Node);
                break;

            case MacAccessibilityEventKind.ToggleStateChanged:
                RaisePropertyChanged(
                    args.RuntimeId,
                    UiaToggleToggleStatePropertyId,
                    ParseToggleStateValue(args.OldValue),
                    ParseToggleStateValue(args.NewValue),
                    args.Node);
                break;

            case MacAccessibilityEventKind.StructureChanged:
                RaiseStructureChanged(args.RuntimeId, UiaStructureChangeType.ChildrenInvalidated, args.Node);
                break;

            case MacAccessibilityEventKind.LiveRegionChanged:
                RaiseLiveRegionChanged(args.RuntimeId, args.Node);
                break;

            default:
                InvalidateSnapshotCache();
                Interlocked.Increment(ref _raisedEventCount);
                break;
        }
    }

    private void RaiseAutomationEventForNode(int runtimeId, int eventId, MacAccessibilityNode? node)
    {
        if (_disconnected)
            return;

        InvalidateSnapshotCache();
        Interlocked.Increment(ref _raisedEventCount);

        if (!PlatformInfo.IsWindows || !AreClientsListening())
            return;

        IRawElementProviderSimple target = ResolveEventTargetProvider(runtimeId, node);
        if (TryRaiseNativeAutomationEvent(target, eventId))
            Interlocked.Increment(ref _nativeRaisedEventCount);
    }

    private IRawElementProviderSimple ResolveEventTargetProvider(int runtimeId, MacAccessibilityNode? node)
    {
        if (runtimeId > 0)
        {
            MacAccessibilityNode? root = TryGetRootNode();
            if (root != null)
            {
                if (root.RuntimeId == runtimeId)
                    return this;

                if (FindFragmentForNode(this, root, runtimeId) is IRawElementProviderSimple found)
                    return found;
            }
        }

        if (node != null)
            return new Win32AccessibilityNodeProvider(this, this, node);

        return this;
    }

    private bool TryRaiseNativeAutomationEvent(IRawElementProviderSimple target, int eventId)
    {
        if (!PlatformInfo.IsWindows || target == null)
            return false;

        try
        {
#if NET8_0_OR_GREATER
            if (ReferenceEquals(target, this))
                MarkComExposed();

            IntPtr nativePtr = Win32UiaComWrappers.GetComInterfacePointer(
                target,
                Win32UiaComWrappers.IidRawElementProviderSimple);
            if (nativePtr == IntPtr.Zero)
                return false;

            try
            {
                return UiaRaiseAutomationEventNative(nativePtr, eventId) == 0;
            }
            finally
            {
                Marshal.Release(nativePtr);
            }
#else
            return UiaRaiseAutomationEvent(target, eventId) == 0;
#endif
        }
        catch
        {
            return false;
        }
    }

    private bool TryRaiseNativePropertyChangedEvent(
        IRawElementProviderSimple target,
        int propertyId,
        object? oldValue,
        object? newValue)
    {
        if (!PlatformInfo.IsWindows || target == null)
            return false;

        try
        {
#if NET8_0_OR_GREATER
            if (ReferenceEquals(target, this))
                MarkComExposed();

            IntPtr nativePtr = Win32UiaComWrappers.GetComInterfacePointer(
                target,
                Win32UiaComWrappers.IidRawElementProviderSimple);
            if (nativePtr == IntPtr.Zero)
                return false;

            Win32UiaComWrappers.NativeVariant oldVar = default;
            Win32UiaComWrappers.NativeVariant newVar = default;
            try
            {
                unsafe
                {
                    Win32UiaComWrappers.WriteVariant(oldValue, &oldVar);
                    Win32UiaComWrappers.WriteVariant(newValue, &newVar);
                }

                return UiaRaiseAutomationPropertyChangedEventNative(nativePtr, propertyId, oldVar, newVar) == 0;
            }
            finally
            {
                Win32UiaComWrappers.ClearVariant(ref oldVar);
                Win32UiaComWrappers.ClearVariant(ref newVar);
                Marshal.Release(nativePtr);
            }
#else
            return UiaRaiseAutomationPropertyChangedEvent(target, propertyId, oldValue, newValue) == 0;
#endif
        }
        catch
        {
            return false;
        }
    }

    private bool TryRaiseNativeStructureChangedEvent(
        IRawElementProviderSimple target,
        UiaStructureChangeType changeType,
        int[]? runtimeId)
    {
        if (!PlatformInfo.IsWindows || target == null)
            return false;

        try
        {
#if NET8_0_OR_GREATER
            if (ReferenceEquals(target, this))
                MarkComExposed();

            IntPtr nativePtr = Win32UiaComWrappers.GetComInterfacePointer(
                target,
                Win32UiaComWrappers.IidRawElementProviderSimple);
            if (nativePtr == IntPtr.Zero)
                return false;

            try
            {
                unsafe
                {
                    if (runtimeId != null && runtimeId.Length > 0)
                    {
                        fixed (int* pIds = runtimeId)
                        {
                            return UiaRaiseStructureChangedEventNative(nativePtr, changeType, pIds, runtimeId.Length) == 0;
                        }
                    }

                    return UiaRaiseStructureChangedEventNative(nativePtr, changeType, null, 0) == 0;
                }
            }
            finally
            {
                Marshal.Release(nativePtr);
            }
#else
            int length = runtimeId != null ? runtimeId.Length : 0;
            return UiaRaiseStructureChangedEvent(target, changeType, length > 0 ? runtimeId : null, length) == 0;
#endif
        }
        catch
        {
            return false;
        }
    }

    private void ExecuteActionOnUiThread(Action<IMacAccessibilityActionProvider> action)
    {
        ExecuteProviderOperationOnUiThread(provider =>
        {
            if (provider is IMacAccessibilityActionProvider actionProvider)
                action(actionProvider);
        });
    }

    private void ExecuteProviderOperationOnUiThread(Action<IMacAccessibilityProvider> operation)
    {
        if (_disconnected)
            return;

        if (!MacDispatcher.IsBound || MacDispatcher.CheckAccess())
        {
            InvokeProviderOperationSafely(operation);
            return;
        }

        // Marshal off-thread COM/MTA UIA calls onto the bound UI thread with a bounded timeout
        // so UIA client threads never deadlock if the UI thread is busy or tearing down.
        int timeoutMs = UiThreadMarshalTimeoutMs;
        if (timeoutMs <= 0)
        {
            InvalidateSnapshotCache();
            MacDispatcher.Post(() => InvokeProviderOperationSafely(operation));
            return;
        }

        try
        {
            Task dispatchTask = MacDispatcher.InvokeAsync(() => InvokeProviderOperationSafely(operation));
            dispatchTask.Wait(timeoutMs);
        }
        catch
        {
            // Protect UIA COM host from unhandled dispatcher cancellation/fault exceptions.
        }
        finally
        {
            InvalidateSnapshotCache();
        }
    }

    private void InvokeProviderOperationSafely(Action<IMacAccessibilityProvider> operation)
    {
        if (_disconnected)
            return;

        IMacAccessibilityProvider? provider = TryGetProvider();
        if (provider == null)
            return;

        try
        {
            operation(provider);
        }
        catch
        {
            // Protect UIA COM host from unhandled control action exceptions.
        }
        finally
        {
            InvalidateSnapshotCache();
        }
    }

    private bool TryInvokeOnUiThreadWithTimeout<T>(Func<T> func, out T result)
    {
        result = default!;
        if (_disconnected)
            return false;

        if (!MacDispatcher.IsBound || MacDispatcher.CheckAccess())
        {
            try
            {
                result = func();
                return true;
            }
            catch
            {
                result = default!;
                return false;
            }
        }

        int timeoutMs = UiThreadMarshalTimeoutMs;
        if (timeoutMs <= 0)
            return false;

        try
        {
            Task<T> task = MacDispatcher.InvokeAsync(func);
            if (task.Wait(timeoutMs) && task.Status == TaskStatus.RanToCompletion)
            {
                result = task.Result;
                return true;
            }
        }
        catch
        {
            // Timeout, host shutdown cancellation, or control exception: degrade gracefully.
        }

        result = default!;
        return false;
    }

    private IMacAccessibilityProvider? TryInvokeAccessorUnsafe()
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

    private IMacAccessibilityProvider? TryGetProvider()
    {
        IMacAccessibilityProvider? resolved = TryInvokeAccessorUnsafe();
        if (!ReferenceEquals(resolved, _trackedProvider))
            SyncPatternProviderSubscription(resolved);

        return resolved;
    }

    private void SyncPatternProviderSubscription(IMacAccessibilityProvider? current)
    {
        if (ReferenceEquals(current, _trackedProvider) && !_disconnected)
            return;

        IMacAccessibilityPatternProvider? oldPattern;
        IMacAccessibilityPatternProvider? newPattern;

        lock (_subscriptionSync)
        {
            if (_disconnected)
            {
                oldPattern = _subscribedPatternProvider;
                _trackedProvider = null;
                _subscribedPatternProvider = null;
                newPattern = null;
            }
            else
            {
                if (ReferenceEquals(current, _trackedProvider))
                    return;

                oldPattern = _subscribedPatternProvider;
                _trackedProvider = current;
                newPattern = current as IMacAccessibilityPatternProvider;
                _subscribedPatternProvider = newPattern;
            }
        }

        if (oldPattern != null)
        {
            try
            {
                oldPattern.AccessibilityEventRaised -= OnProviderAccessibilityEventRaised;
            }
            catch
            {
                // Ignore teardown unsubscription errors.
            }
        }

        if (newPattern != null)
        {
            try
            {
                newPattern.AccessibilityEventRaised += OnProviderAccessibilityEventRaised;
            }
            catch
            {
                // Ignore subscription errors.
            }
        }
    }

    private void DetachPatternProviderSubscription()
    {
        IMacAccessibilityPatternProvider? oldPattern;
        lock (_subscriptionSync)
        {
            oldPattern = _subscribedPatternProvider;
            _trackedProvider = null;
            _subscribedPatternProvider = null;
        }

        if (oldPattern != null)
        {
            try
            {
                oldPattern.AccessibilityEventRaised -= OnProviderAccessibilityEventRaised;
            }
            catch
            {
                // Ignore teardown unsubscription errors.
            }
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

        int ttlMs = SnapshotCacheTtlMs;
        MacAccessibilityNode? staleFallback = null;

        if (ttlMs > 0)
        {
            long nowTicks = Stopwatch.GetTimestamp();
            lock (_snapshotCacheSync)
            {
                if (_cachedRootNode != null && ReferenceEquals(_cachedSnapshotProvider, provider))
                {
                    staleFallback = _cachedRootNode;
                    if (_cachedRootTimestampTicks != 0)
                    {
                        double elapsedMs = (nowTicks - _cachedRootTimestampTicks) * 1000.0 / Stopwatch.Frequency;
                        if (elapsedMs >= 0.0 && elapsedMs < ttlMs)
                            return _cachedRootNode;
                    }
                }
            }
        }

        if (!TryInvokeOnUiThreadWithTimeout(() => provider.BuildAccessibilityTree(), out MacAccessibilityNode? built))
            return staleFallback;

        if (built != null)
        {
            Interlocked.Increment(ref _snapshotBuildCount);
            if (ttlMs > 0 && !_disconnected)
            {
                long builtTicks = Stopwatch.GetTimestamp();
                lock (_snapshotCacheSync)
                {
                    if (!_disconnected)
                    {
                        _cachedRootNode = built;
                        _cachedSnapshotProvider = provider;
                        _cachedRootTimestampTicks = builtTicks;
                    }
                }
            }
        }

        return built;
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

    private IRawElementProviderSimple? FindGridCellFragmentInSubtree(
        IRawElementProviderFragment parentFragment,
        MacAccessibilityNode parent,
        int row,
        int column)
    {
        for (int i = 0; i < parent.Children.Count; i++)
        {
            MacAccessibilityNode child = parent.Children[i];
            var childFragment = new Win32AccessibilityNodeProvider(this, parentFragment, parent, i);

            if (child.RowIndex == row &&
                (child.ColumnIndex == column || (column == 0 && child.ColumnIndex < 0)))
            {
                return childFragment;
            }

            if (child.Children.Count > 0 && child.Role != MacAccessibilityRole.DataGrid)
            {
                IRawElementProviderSimple? nested = FindGridCellFragmentInSubtree(childFragment, child, row, column);
                if (nested != null)
                    return nested;
            }
        }

        return null;
    }

    private static object? ParseExpandCollapseStateValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string trimmed = value!.Trim();
        if (string.Equals(trimmed, "Expanded", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "1", StringComparison.Ordinal))
        {
            return (int)UiaExpandCollapseState.Expanded;
        }

        if (string.Equals(trimmed, "Collapsed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "0", StringComparison.Ordinal))
        {
            return (int)UiaExpandCollapseState.Collapsed;
        }

        if (string.Equals(trimmed, "PartiallyExpanded", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "2", StringComparison.Ordinal))
        {
            return (int)UiaExpandCollapseState.PartiallyExpanded;
        }

        if (string.Equals(trimmed, "LeafNode", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "3", StringComparison.Ordinal))
        {
            return (int)UiaExpandCollapseState.LeafNode;
        }

        return null;
    }

    private static object? ParseToggleStateValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string trimmed = value!.Trim();
        if (string.Equals(trimmed, "On", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "checked", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "1", StringComparison.Ordinal))
        {
            return (int)UiaToggleState.On;
        }

        if (string.Equals(trimmed, "Off", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "unchecked", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "0", StringComparison.Ordinal))
        {
            return (int)UiaToggleState.Off;
        }

        if (string.Equals(trimmed, "Indeterminate", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "2", StringComparison.Ordinal))
        {
            return (int)UiaToggleState.Indeterminate;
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

    internal static double SafeFinite(float value) =>
        float.IsNaN(value) || float.IsInfinity(value) ? 0.0 : value;

    internal static double SanitizeFiniteDouble(double value, double fallback) =>
        double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;

    internal static double ClampDouble(double value, double min, double max) =>
        value < min ? min : (value > max ? max : value);

    internal static int ClampInt(int value, int min, int max) =>
        value < min ? min : (value > max ? max : value);
}

/// <summary>
/// Child UI Automation fragment node wrapping a single <see cref="MacAccessibilityNode"/>
/// within a <see cref="Win32AccessibilityProvider"/> hierarchy and implementing standard
/// UIA Invoke, Toggle, Value, RangeValue, Selection, SelectionItem, ExpandCollapse,
/// Scroll, Grid, GridItem, and Text control patterns.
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
    IRangeValueProvider,
    ISelectionProvider,
    ISelectionItemProvider,
    IExpandCollapseProvider,
    IScrollProvider,
    IGridProvider,
    IGridItemProvider,
    ITextProvider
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

    internal IRawElementProviderFragment ParentFragment => _parentFragment;

    internal MacAccessibilityNode CurrentLiveNode => GetLiveNode();

    internal bool IsNodeReadOnly => _root.IsDisconnected || GetLiveNode().IsReadOnly;

    public UiaProviderOptions ProviderOptions =>
        UiaProviderOptions.ServerSideProvider | UiaProviderOptions.UseComThreading;

    public object? GetPatternProvider(int patternId)
    {
        if (_root.IsDisconnected)
            return null;

        MacAccessibilityNode liveNode = GetLiveNode();
        return Win32AccessibilityProvider.SupportsPattern(liveNode, patternId) ? this : null;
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
            {
                MacAccessibilityNode live = GetLiveNode();
                if (live.Children.Count > 0)
                    return new Win32AccessibilityNodeProvider(_root, this, live, 0);
                return null;
            }

            case UiaNavigateDirection.LastChild:
            {
                MacAccessibilityNode live = GetLiveNode();
                if (live.Children.Count > 0)
                    return new Win32AccessibilityNodeProvider(_root, this, live, live.Children.Count - 1);
                return null;
            }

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
        if (!liveNode.IsEnabled || liveNode.IsReadOnly)
            return;

        _root.ExecuteSetNodeValue(liveNode.RuntimeId, value ?? string.Empty);
    }

    string IValueProvider.Value =>
        _root.IsDisconnected ? string.Empty : (GetLiveNode().Value ?? string.Empty);

    bool IValueProvider.IsReadOnly
    {
        get
        {
            if (_root.IsDisconnected)
                return true;

            MacAccessibilityNode liveNode = GetLiveNode();
            return !liveNode.IsEnabled || liveNode.IsReadOnly;
        }
    }

    // -------------------------------------------------------------------------
    // IRangeValueProvider (UIA_RangeValuePatternId = 10003)
    // -------------------------------------------------------------------------

    void IRangeValueProvider.SetValue(double value)
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled || liveNode.IsReadOnly || liveNode.Role == MacAccessibilityRole.ProgressBar)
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
            return !liveNode.IsEnabled || liveNode.IsReadOnly || liveNode.Role == MacAccessibilityRole.ProgressBar;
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

    // -------------------------------------------------------------------------
    // ISelectionProvider (UIA_SelectionPatternId = 10001)
    // -------------------------------------------------------------------------

    IRawElementProviderSimple[] ISelectionProvider.GetSelection()
    {
        if (_root.IsDisconnected)
            return Array.Empty<IRawElementProviderSimple>();

        MacAccessibilityNode liveNode = GetLiveNode();
        if (liveNode.Children.Count == 0)
            return Array.Empty<IRawElementProviderSimple>();

        var selected = new List<IRawElementProviderSimple>();
        CollectSelectedFragments(this, liveNode, selected);
        return selected.Count > 0 ? selected.ToArray() : Array.Empty<IRawElementProviderSimple>();
    }

    bool ISelectionProvider.CanSelectMultiple =>
        !_root.IsDisconnected && GetLiveNode().CanSelectMultiple;

    bool ISelectionProvider.IsSelectionRequired =>
        !_root.IsDisconnected && GetLiveNode().Role == MacAccessibilityRole.Tab;

    // -------------------------------------------------------------------------
    // ISelectionItemProvider (UIA_SelectionItemPatternId = 10010)
    // -------------------------------------------------------------------------

    void ISelectionItemProvider.Select()
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        _root.ExecuteSelectNode(liveNode.RuntimeId);
    }

    void ISelectionItemProvider.AddToSelection()
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        _root.ExecuteSelectNode(liveNode.RuntimeId);
    }

    void ISelectionItemProvider.RemoveFromSelection()
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled || !Win32AccessibilityProvider.ResolveIsSelected(liveNode))
            return;

        IRawElementProviderSimple? container = FindAncestorSelectionContainer();
        if (container is ISelectionProvider selection && selection.CanSelectMultiple)
            _root.ExecuteSelectNode(liveNode.RuntimeId);
    }

    bool ISelectionItemProvider.IsSelected =>
        !_root.IsDisconnected && Win32AccessibilityProvider.ResolveIsSelected(GetLiveNode());

    IRawElementProviderSimple? ISelectionItemProvider.SelectionContainer =>
        _root.IsDisconnected ? null : FindAncestorSelectionContainer();

    // -------------------------------------------------------------------------
    // IExpandCollapseProvider (UIA_ExpandCollapsePatternId = 10005)
    // -------------------------------------------------------------------------

    void IExpandCollapseProvider.Expand()
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        _root.ExecuteExpandCollapseNode(liveNode.RuntimeId, expand: true);
    }

    void IExpandCollapseProvider.Collapse()
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        _root.ExecuteExpandCollapseNode(liveNode.RuntimeId, expand: false);
    }

    UiaExpandCollapseState IExpandCollapseProvider.ExpandCollapseState =>
        _root.IsDisconnected
            ? UiaExpandCollapseState.LeafNode
            : Win32AccessibilityProvider.ResolveExpandCollapseState(GetLiveNode());

    // -------------------------------------------------------------------------
    // IScrollProvider (UIA_ScrollPatternId = 10004)
    // -------------------------------------------------------------------------

    void IScrollProvider.Scroll(UiaScrollAmount horizontalAmount, UiaScrollAmount verticalAmount)
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        double? targetH = ComputeTargetScrollPercent(
            liveNode.IsHorizontallyScrollable || liveNode.ScrollPercentX.HasValue,
            Win32AccessibilityProvider.GetHorizontalScrollPercent(liveNode),
            horizontalAmount);

        double? targetV = ComputeTargetScrollPercent(
            liveNode.IsVerticallyScrollable || liveNode.ScrollPercentY.HasValue,
            Win32AccessibilityProvider.GetVerticalScrollPercent(liveNode),
            verticalAmount);

        if (targetH.HasValue || targetV.HasValue)
            _root.ExecuteScrollNode(liveNode.RuntimeId, targetH, targetV);
    }

    void IScrollProvider.SetScrollPercent(double horizontalPercent, double verticalPercent)
    {
        if (_root.IsDisconnected)
            return;

        MacAccessibilityNode liveNode = GetLiveNode();
        if (!liveNode.IsEnabled)
            return;

        double? targetH = (horizontalPercent < 0.0 || double.IsNaN(horizontalPercent) || double.IsInfinity(horizontalPercent))
            ? null
            : Win32AccessibilityProvider.ClampDouble(horizontalPercent, 0.0, 100.0);

        double? targetV = (verticalPercent < 0.0 || double.IsNaN(verticalPercent) || double.IsInfinity(verticalPercent))
            ? null
            : Win32AccessibilityProvider.ClampDouble(verticalPercent, 0.0, 100.0);

        if (targetH.HasValue || targetV.HasValue)
            _root.ExecuteScrollNode(liveNode.RuntimeId, targetH, targetV);
    }

    double IScrollProvider.HorizontalScrollPercent =>
        _root.IsDisconnected
            ? Win32AccessibilityProvider.UiaScrollPatternNoScroll
            : Win32AccessibilityProvider.GetHorizontalScrollPercent(GetLiveNode());

    double IScrollProvider.VerticalScrollPercent =>
        _root.IsDisconnected
            ? Win32AccessibilityProvider.UiaScrollPatternNoScroll
            : Win32AccessibilityProvider.GetVerticalScrollPercent(GetLiveNode());

    double IScrollProvider.HorizontalViewSize =>
        !_root.IsDisconnected && GetLiveNode().IsHorizontallyScrollable ? 50.0 : 100.0;

    double IScrollProvider.VerticalViewSize =>
        !_root.IsDisconnected && GetLiveNode().IsVerticallyScrollable ? 50.0 : 100.0;

    bool IScrollProvider.HorizontallyScrollable =>
        !_root.IsDisconnected && GetLiveNode().IsHorizontallyScrollable;

    bool IScrollProvider.VerticallyScrollable =>
        !_root.IsDisconnected && GetLiveNode().IsVerticallyScrollable;

    // -------------------------------------------------------------------------
    // IGridProvider (UIA_GridPatternId = 10006)
    // -------------------------------------------------------------------------

    IRawElementProviderSimple? IGridProvider.GetItem(int row, int column)
    {
        if (_root.IsDisconnected || row < 0 || column < 0)
            return null;

        return _root.ResolveGridCellFragment(this, GetLiveNode(), row, column);
    }

    int IGridProvider.RowCount =>
        _root.IsDisconnected ? 0 : Math.Max(0, GetLiveNode().RowCount);

    int IGridProvider.ColumnCount =>
        _root.IsDisconnected ? 0 : Math.Max(0, GetLiveNode().ColumnCount);

    // -------------------------------------------------------------------------
    // IGridItemProvider (UIA_GridItemPatternId = 10007)
    // -------------------------------------------------------------------------

    int IGridItemProvider.Row =>
        _root.IsDisconnected ? 0 : Math.Max(0, GetLiveNode().RowIndex);

    int IGridItemProvider.Column =>
        _root.IsDisconnected ? 0 : Math.Max(0, GetLiveNode().ColumnIndex);

    int IGridItemProvider.RowSpan => 1;

    int IGridItemProvider.ColumnSpan => 1;

    IRawElementProviderSimple? IGridItemProvider.ContainingGrid =>
        _root.IsDisconnected ? null : FindAncestorGridContainer();

    // -------------------------------------------------------------------------
    // ITextProvider (UIA_TextPatternId = 10014)
    // -------------------------------------------------------------------------

    ITextRangeProvider[] ITextProvider.GetSelection()
    {
        if (_root.IsDisconnected)
            return Array.Empty<ITextRangeProvider>();

        MacAccessibilityNode liveNode = GetLiveNode();
        _root.ResolveTextRange(liveNode, out string text, out int selStart, out int selLength);
        return new ITextRangeProvider[]
        {
            new Win32AccessibilityTextRangeProvider(_root, this, liveNode.RuntimeId, text, selStart, selStart + selLength)
        };
    }

    ITextRangeProvider[] ITextProvider.GetVisibleRanges()
    {
        if (_root.IsDisconnected)
            return Array.Empty<ITextRangeProvider>();

        return new ITextRangeProvider[] { CreateDocumentTextRange() };
    }

    ITextRangeProvider? ITextProvider.RangeFromChild(IRawElementProviderSimple childElement) =>
        _root.IsDisconnected ? null : CreateDocumentTextRange();

    ITextRangeProvider? ITextProvider.RangeFromPoint(UiaPoint screenLocation) =>
        _root.IsDisconnected ? null : CreateDocumentTextRange();

    ITextRangeProvider ITextProvider.DocumentRange => CreateDocumentTextRange();

    UiaSupportedTextSelection ITextProvider.SupportedTextSelection =>
        _root.IsDisconnected ? UiaSupportedTextSelection.None : UiaSupportedTextSelection.Single;

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private Win32AccessibilityTextRangeProvider CreateDocumentTextRange()
    {
        if (_root.IsDisconnected)
            return new Win32AccessibilityTextRangeProvider(_root, this, _node.RuntimeId, string.Empty, 0, 0);

        MacAccessibilityNode liveNode = GetLiveNode();
        _root.ResolveTextRange(liveNode, out string text, out _, out _);
        return new Win32AccessibilityTextRangeProvider(_root, this, liveNode.RuntimeId, text, 0, text.Length);
    }

    private void CollectSelectedFragments(
        IRawElementProviderFragment parentFragment,
        MacAccessibilityNode parentNode,
        List<IRawElementProviderSimple> results)
    {
        for (int i = 0; i < parentNode.Children.Count; i++)
        {
            MacAccessibilityNode child = parentNode.Children[i];
            var childFragment = new Win32AccessibilityNodeProvider(_root, parentFragment, parentNode, i);

            if (Win32AccessibilityProvider.ResolveIsSelected(child))
                results.Add(childFragment);

            if (child.Children.Count > 0 && !Win32AccessibilityProvider.IsSelectionContainerRole(child.Role))
                CollectSelectedFragments(childFragment, child, results);
        }
    }

    private IRawElementProviderSimple? FindAncestorSelectionContainer()
    {
        IRawElementProviderFragment? cursor = _parentFragment;
        int depth = 0;
        while (cursor != null && depth++ < 64)
        {
            if (cursor is Win32AccessibilityNodeProvider nodeParent)
            {
                if (Win32AccessibilityProvider.SupportsSelectionPattern(nodeParent.CurrentLiveNode))
                    return nodeParent;

                cursor = nodeParent.ParentFragment;
                continue;
            }

            if (ReferenceEquals(cursor, _root))
            {
                MacAccessibilityNode? rootNode = _root.TryGetLiveRootNode();
                if (rootNode != null && Win32AccessibilityProvider.SupportsSelectionPattern(rootNode))
                    return _root;
            }

            break;
        }

        return null;
    }

    private IRawElementProviderSimple? FindAncestorGridContainer()
    {
        IRawElementProviderFragment? cursor = _parentFragment;
        int depth = 0;
        while (cursor != null && depth++ < 64)
        {
            if (cursor is Win32AccessibilityNodeProvider nodeParent)
            {
                if (Win32AccessibilityProvider.SupportsGridPattern(nodeParent.CurrentLiveNode))
                    return nodeParent;

                cursor = nodeParent.ParentFragment;
                continue;
            }

            if (ReferenceEquals(cursor, _root))
            {
                MacAccessibilityNode? rootNode = _root.TryGetLiveRootNode();
                if (rootNode != null && Win32AccessibilityProvider.SupportsGridPattern(rootNode))
                    return _root;
            }

            break;
        }

        return null;
    }

    private static double? ComputeTargetScrollPercent(bool scrollable, double currentPercent, UiaScrollAmount amount)
    {
        if (!scrollable || amount == UiaScrollAmount.NoAmount)
            return null;

        double basePercent = currentPercent < 0.0 ? 0.0 : currentPercent;
        double delta = amount switch
        {
            UiaScrollAmount.SmallDecrement => -10.0,
            UiaScrollAmount.LargeDecrement => -25.0,
            UiaScrollAmount.SmallIncrement => 10.0,
            UiaScrollAmount.LargeIncrement => 25.0,
            _ => 0.0
        };

        return Win32AccessibilityProvider.ClampDouble(basePercent + delta, 0.0, 100.0);
    }

    private MacAccessibilityNode GetLiveNode() =>
        _root.TryFindLiveNode(_node.RuntimeId) ?? _node;
}

/// <summary>
/// UI Automation text range provider (<see cref="ITextRangeProvider"/>) backing <see cref="ITextProvider"/>
/// for text inputs, read-only labels, and document views across both .NET Framework 4.8 COM and .NET 8+ <c>ComWrappers</c>.
/// </summary>
#if !NET8_0_OR_GREATER
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
#endif
internal sealed class Win32AccessibilityTextRangeProvider : ITextRangeProvider
{
    private readonly Win32AccessibilityProvider _root;
    private readonly Win32AccessibilityNodeProvider _owner;
    private readonly int _runtimeId;
    private readonly string _text;
    private int _start;
    private int _end;

    public Win32AccessibilityTextRangeProvider(
        Win32AccessibilityProvider root,
        Win32AccessibilityNodeProvider owner,
        int runtimeId,
        string text,
        int start,
        int end)
    {
        _root = root;
        _owner = owner;
        _runtimeId = runtimeId;
        _text = text ?? string.Empty;
        _start = Win32AccessibilityProvider.ClampInt(start, 0, _text.Length);
        _end = Win32AccessibilityProvider.ClampInt(end, _start, _text.Length);
    }

    public ITextRangeProvider Clone() =>
        new Win32AccessibilityTextRangeProvider(_root, _owner, _runtimeId, _text, _start, _end);

    public bool Compare(ITextRangeProvider? range) =>
        range is Win32AccessibilityTextRangeProvider other &&
        other._runtimeId == _runtimeId &&
        other._start == _start &&
        other._end == _end;

    public int CompareEndpoints(
        UiaTextPatternRangeEndpoint endpoint,
        ITextRangeProvider targetRange,
        UiaTextPatternRangeEndpoint targetEndpoint)
    {
        if (targetRange is not Win32AccessibilityTextRangeProvider other)
            return 0;

        int posA = endpoint == UiaTextPatternRangeEndpoint.Start ? _start : _end;
        int posB = targetEndpoint == UiaTextPatternRangeEndpoint.Start ? other._start : other._end;
        return posA - posB;
    }

    public void ExpandToEnclosingUnit(UiaTextUnit unit)
    {
        int len = _text.Length;
        if (len == 0)
        {
            _start = 0;
            _end = 0;
            return;
        }

        switch (unit)
        {
            case UiaTextUnit.Character:
                if (_start >= len)
                    _start = len - 1;
                _end = Math.Min(len, _start + 1);
                break;

            case UiaTextUnit.Word:
            {
                int anchor = Math.Min(_start, len - 1);
                bool wordChar = IsWordChar(_text[anchor]);
                int s = anchor;
                while (s > 0 && IsWordChar(_text[s - 1]) == wordChar)
                    s--;
                int e = anchor + 1;
                while (e < len && IsWordChar(_text[e]) == wordChar)
                    e++;
                _start = s;
                _end = e;
                break;
            }

            case UiaTextUnit.Line:
            case UiaTextUnit.Paragraph:
            {
                int anchor = Math.Min(_start, len - 1);
                int s = anchor;
                while (s > 0 && _text[s - 1] != '\n')
                    s--;
                int e = anchor;
                while (e < len && _text[e] != '\n')
                    e++;
                if (e < len && _text[e] == '\n')
                    e++;
                _start = s;
                _end = e;
                break;
            }

            case UiaTextUnit.Format:
            case UiaTextUnit.Page:
            case UiaTextUnit.Document:
            default:
                _start = 0;
                _end = len;
                break;
        }
    }

    public ITextRangeProvider? FindAttribute(int attributeId, object? value, bool backward) => null;

    public ITextRangeProvider? FindText(string text, bool backward, bool ignoreCase)
    {
        if (string.IsNullOrEmpty(text) || _end <= _start)
            return null;

        StringComparison comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string slice = _text.Substring(_start, _end - _start);
        int idx = backward
            ? slice.LastIndexOf(text, comparison)
            : slice.IndexOf(text, comparison);

        if (idx < 0)
            return null;

        return new Win32AccessibilityTextRangeProvider(
            _root,
            _owner,
            _runtimeId,
            _text,
            _start + idx,
            _start + idx + text.Length);
    }

    public object? GetAttributeValue(int attributeId)
    {
        if (attributeId == Win32AccessibilityProvider.UiaTextIsReadOnlyAttributeId)
            return _owner.IsNodeReadOnly;

        return null;
    }

    public double[] GetBoundingRectangles()
    {
        if (_root.IsDisconnected)
            return Array.Empty<double>();

        UiaRect rect = _owner.BoundingRectangle;
        if (rect.width <= 0.0 && rect.height <= 0.0)
            return Array.Empty<double>();

        return new[] { rect.left, rect.top, rect.width, rect.height };
    }

    public IRawElementProviderSimple? GetEnclosingElement() => _root.IsDisconnected ? null : _owner;

    public string GetText(int maxLength)
    {
        int length = _end - _start;
        if (length <= 0 || maxLength == 0)
            return string.Empty;

        if (maxLength > 0 && maxLength < length)
            length = maxLength;

        return _text.Substring(_start, length);
    }

    public int Move(UiaTextUnit unit, int count)
    {
        if (count == 0 || _text.Length == 0)
            return 0;

        int moved = MoveIndexByUnit(_start, unit, count, out int nextIndex);
        _start = nextIndex;
        _end = nextIndex;
        return moved;
    }

    public int MoveEndpointByUnit(UiaTextPatternRangeEndpoint endpoint, UiaTextUnit unit, int count)
    {
        if (count == 0)
            return 0;

        int origin = endpoint == UiaTextPatternRangeEndpoint.Start ? _start : _end;
        int moved = MoveIndexByUnit(origin, unit, count, out int nextIndex);

        if (endpoint == UiaTextPatternRangeEndpoint.Start)
        {
            _start = nextIndex;
            if (_end < _start)
                _end = _start;
        }
        else
        {
            _end = nextIndex;
            if (_start > _end)
                _start = _end;
        }

        return moved;
    }

    public void MoveEndpointByRange(
        UiaTextPatternRangeEndpoint endpoint,
        ITextRangeProvider targetRange,
        UiaTextPatternRangeEndpoint targetEndpoint)
    {
        if (targetRange is not Win32AccessibilityTextRangeProvider other)
            return;

        int targetPos = targetEndpoint == UiaTextPatternRangeEndpoint.Start ? other._start : other._end;
        targetPos = Win32AccessibilityProvider.ClampInt(targetPos, 0, _text.Length);

        if (endpoint == UiaTextPatternRangeEndpoint.Start)
        {
            _start = targetPos;
            if (_end < _start)
                _end = _start;
        }
        else
        {
            _end = targetPos;
            if (_start > _end)
                _start = _end;
        }
    }

    public void Select()
    {
        if (!_root.IsDisconnected)
            _root.ExecuteFocusNode(_runtimeId);
    }

    public void AddToSelection()
    {
    }

    public void RemoveFromSelection()
    {
    }

    public void ScrollIntoView(bool alignToTop)
    {
    }

    public IRawElementProviderSimple[] GetChildren() => Array.Empty<IRawElementProviderSimple>();

    private int MoveIndexByUnit(int index, UiaTextUnit unit, int count, out int nextIndex)
    {
        int len = _text.Length;
        nextIndex = Win32AccessibilityProvider.ClampInt(index, 0, len);
        if (count == 0 || len == 0)
            return 0;

        switch (unit)
        {
            case UiaTextUnit.Character:
            {
                int target = Win32AccessibilityProvider.ClampInt(nextIndex + count, 0, len);
                int moved = target - nextIndex;
                nextIndex = target;
                return moved;
            }

            case UiaTextUnit.Document:
            case UiaTextUnit.Page:
            case UiaTextUnit.Format:
            {
                if (count > 0 && nextIndex < len)
                {
                    nextIndex = len;
                    return 1;
                }

                if (count < 0 && nextIndex > 0)
                {
                    nextIndex = 0;
                    return -1;
                }

                return 0;
            }

            case UiaTextUnit.Line:
            case UiaTextUnit.Paragraph:
            {
                int remaining = count == int.MinValue ? int.MaxValue : Math.Abs(count);
                int direction = count > 0 ? 1 : -1;
                int moved = 0;

                for (int step = 0; step < remaining; step++)
                {
                    if (direction > 0)
                    {
                        if (nextIndex >= len)
                            break;

                        int nl = _text.IndexOf('\n', nextIndex);
                        nextIndex = nl >= 0 ? Math.Min(len, nl + 1) : len;
                        moved++;
                    }
                    else
                    {
                        if (nextIndex <= 0)
                            break;

                        int nl = nextIndex >= 2 ? _text.LastIndexOf('\n', nextIndex - 2) : -1;
                        nextIndex = nl >= 0 ? nl + 1 : 0;
                        moved--;
                    }
                }

                return moved;
            }

            case UiaTextUnit.Word:
            default:
            {
                int remaining = count == int.MinValue ? int.MaxValue : Math.Abs(count);
                int direction = count > 0 ? 1 : -1;
                int moved = 0;

                for (int step = 0; step < remaining; step++)
                {
                    if (direction > 0)
                    {
                        if (nextIndex >= len)
                            break;

                        while (nextIndex < len && IsWordChar(_text[nextIndex]))
                            nextIndex++;
                        while (nextIndex < len && !IsWordChar(_text[nextIndex]))
                            nextIndex++;
                        moved++;
                    }
                    else
                    {
                        if (nextIndex <= 0)
                            break;

                        while (nextIndex > 0 && !IsWordChar(_text[nextIndex - 1]))
                            nextIndex--;
                        while (nextIndex > 0 && IsWordChar(_text[nextIndex - 1]))
                            nextIndex--;
                        moved--;
                    }
                }

                return moved;
            }
        }
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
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
/// <see cref="Win32AccessibilityProvider"/>, <see cref="Win32AccessibilityNodeProvider"/>,
/// and <see cref="Win32AccessibilityTextRangeProvider"/> over manual <c>UIAutomationCore.idl</c>-compliant
/// COM vtables without built-in COM marshalling.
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
    private const ushort VtUnknown = 13;
    private const ushort VtArray = 0x2000;

    internal static readonly Guid IidRawElementProviderSimple = new("D6DD68D1-86FD-4332-8666-9ABEDEA2D24C");
    internal static readonly Guid IidRawElementProviderFragment = new("F7063DA8-8359-439C-9297-BBC5299A7D87");
    internal static readonly Guid IidRawElementProviderFragmentRoot = new("620CE2A5-AB8F-40A9-86CB-DE3C75599B58");
    internal static readonly Guid IidInvokeProvider = new("54FCB24B-E18E-47A2-B4D3-ECCBE77599A2");
    internal static readonly Guid IidToggleProvider = new("56D00BD0-C4F4-433C-A836-1A52A57E0892");
    internal static readonly Guid IidValueProvider = new("C7935180-6FB3-4201-B174-7DF73ADBF64A");
    internal static readonly Guid IidRangeValueProvider = new("36DC7AEF-33E6-4691-AFE1-2BE7274B3D33");
    internal static readonly Guid IidSelectionProvider = new("FB8B03AF-3BDF-48D4-BD36-1A65793BE168");
    internal static readonly Guid IidSelectionItemProvider = new("2ACAD808-B2D4-452D-A407-91FF1AD167B2");
    internal static readonly Guid IidExpandCollapseProvider = new("D847D3A5-CAB0-4A98-8C32-ECB45C59AD24");
    internal static readonly Guid IidScrollProvider = new("B38B8077-1FC3-42A5-8CAE-D40C2215055A");
    internal static readonly Guid IidGridProvider = new("B17D6187-0907-464B-A168-0EF17A1572B1");
    internal static readonly Guid IidGridItemProvider = new("D02541F1-FB81-4D64-AE32-F520F8A6DBD1");
    internal static readonly Guid IidTextProvider = new("3589C92C-63F3-4367-99BB-ADA653B77CF2");
    internal static readonly Guid IidTextRangeProvider = new("5347AD7B-C355-46F8-AFF5-909033582F63");

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeVariant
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

    [DllImport(OleAut32)]
    private static extern int VariantClear(ref NativeVariant pvarg);

    private static readonly Win32UiaComWrappers Instance = new();
    private static readonly unsafe ComInterfaceEntry* s_rootEntries;
    private static readonly unsafe ComInterfaceEntry* s_nodeEntries;
    private static readonly unsafe ComInterfaceEntry* s_textRangeEntries;
    private static readonly unsafe ComInterfaceEntry* s_simpleOnlyEntries;
    private const int RootEntryCount = 3;
    private const int NodeEntryCount = 13;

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

        // ISelectionProvider (6 slots)
        IntPtr* selectionVtable = AllocateVtable(6, fpQueryInterface, fpAddRef, fpRelease);
        selectionVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Selection_GetSelection;
        selectionVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Selection_GetCanSelectMultiple;
        selectionVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Selection_GetIsSelectionRequired;

        // ISelectionItemProvider (8 slots)
        IntPtr* selectionItemVtable = AllocateVtable(8, fpQueryInterface, fpAddRef, fpRelease);
        selectionItemVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&SelectionItem_Select;
        selectionItemVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&SelectionItem_AddToSelection;
        selectionItemVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&SelectionItem_RemoveFromSelection;
        selectionItemVtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&SelectionItem_GetIsSelected;
        selectionItemVtable[7] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&SelectionItem_GetSelectionContainer;

        // IExpandCollapseProvider (6 slots)
        IntPtr* expandCollapseVtable = AllocateVtable(6, fpQueryInterface, fpAddRef, fpRelease);
        expandCollapseVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&ExpandCollapse_Expand;
        expandCollapseVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&ExpandCollapse_Collapse;
        expandCollapseVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&ExpandCollapse_GetExpandCollapseState;

        // IScrollProvider (11 slots)
        IntPtr* scrollVtable = AllocateVtable(11, fpQueryInterface, fpAddRef, fpRelease);
        scrollVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, int, int>)&Scroll_Scroll;
        scrollVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double, double, int>)&Scroll_SetScrollPercent;
        scrollVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&Scroll_GetHorizontalScrollPercent;
        scrollVtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&Scroll_GetVerticalScrollPercent;
        scrollVtable[7] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&Scroll_GetHorizontalViewSize;
        scrollVtable[8] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, double*, int>)&Scroll_GetVerticalViewSize;
        scrollVtable[9] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Scroll_GetHorizontallyScrollable;
        scrollVtable[10] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Scroll_GetVerticallyScrollable;

        // IGridProvider (6 slots)
        IntPtr* gridVtable = AllocateVtable(6, fpQueryInterface, fpAddRef, fpRelease);
        gridVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, int, IntPtr*, int>)&Grid_GetItem;
        gridVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Grid_GetRowCount;
        gridVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Grid_GetColumnCount;

        // IGridItemProvider (8 slots)
        IntPtr* gridItemVtable = AllocateVtable(8, fpQueryInterface, fpAddRef, fpRelease);
        gridItemVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&GridItem_GetRow;
        gridItemVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&GridItem_GetColumn;
        gridItemVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&GridItem_GetRowSpan;
        gridItemVtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&GridItem_GetColumnSpan;
        gridItemVtable[7] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&GridItem_GetContainingGrid;

        // ITextProvider (9 slots)
        IntPtr* textVtable = AllocateVtable(9, fpQueryInterface, fpAddRef, fpRelease);
        textVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Text_GetSelection;
        textVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Text_GetVisibleRanges;
        textVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr, IntPtr*, int>)&Text_RangeFromChild;
        textVtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, UiaPoint, IntPtr*, int>)&Text_RangeFromPoint;
        textVtable[7] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&Text_GetDocumentRange;
        textVtable[8] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int*, int>)&Text_GetSupportedTextSelection;

        // ITextRangeProvider (21 slots)
        IntPtr* textRangeVtable = AllocateVtable(21, fpQueryInterface, fpAddRef, fpRelease);
        textRangeVtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&TextRange_Clone;
        textRangeVtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr, int*, int>)&TextRange_Compare;
        textRangeVtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, IntPtr, int, int*, int>)&TextRange_CompareEndpoints;
        textRangeVtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, int>)&TextRange_ExpandToEnclosingUnit;
        textRangeVtable[7] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, NativeVariant, int, IntPtr*, int>)&TextRange_FindAttribute;
        textRangeVtable[8] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr, int, int, IntPtr*, int>)&TextRange_FindText;
        textRangeVtable[9] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, NativeVariant*, int>)&TextRange_GetAttributeValue;
        textRangeVtable[10] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&TextRange_GetBoundingRectangles;
        textRangeVtable[11] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&TextRange_GetEnclosingElement;
        textRangeVtable[12] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, IntPtr*, int>)&TextRange_GetText;
        textRangeVtable[13] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, int, int*, int>)&TextRange_Move;
        textRangeVtable[14] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, int, int, int*, int>)&TextRange_MoveEndpointByUnit;
        textRangeVtable[15] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, IntPtr, int, int>)&TextRange_MoveEndpointByRange;
        textRangeVtable[16] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&TextRange_Select;
        textRangeVtable[17] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&TextRange_AddToSelection;
        textRangeVtable[18] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int>)&TextRange_RemoveFromSelection;
        textRangeVtable[19] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, int, int>)&TextRange_ScrollIntoView;
        textRangeVtable[20] = (IntPtr)(delegate* unmanaged[Stdcall]<void*, IntPtr*, int>)&TextRange_GetChildren;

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
        s_nodeEntries[6] = new ComInterfaceEntry { IID = IidSelectionProvider, Vtable = (IntPtr)selectionVtable };
        s_nodeEntries[7] = new ComInterfaceEntry { IID = IidSelectionItemProvider, Vtable = (IntPtr)selectionItemVtable };
        s_nodeEntries[8] = new ComInterfaceEntry { IID = IidExpandCollapseProvider, Vtable = (IntPtr)expandCollapseVtable };
        s_nodeEntries[9] = new ComInterfaceEntry { IID = IidScrollProvider, Vtable = (IntPtr)scrollVtable };
        s_nodeEntries[10] = new ComInterfaceEntry { IID = IidGridProvider, Vtable = (IntPtr)gridVtable };
        s_nodeEntries[11] = new ComInterfaceEntry { IID = IidGridItemProvider, Vtable = (IntPtr)gridItemVtable };
        s_nodeEntries[12] = new ComInterfaceEntry { IID = IidTextProvider, Vtable = (IntPtr)textVtable };

        s_textRangeEntries = (ComInterfaceEntry*)RuntimeHelpers.AllocateTypeAssociatedMemory(
            typeof(Win32UiaComWrappers),
            sizeof(ComInterfaceEntry));
        s_textRangeEntries[0] = new ComInterfaceEntry { IID = IidTextRangeProvider, Vtable = (IntPtr)textRangeVtable };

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

    internal static void ClearVariant(ref NativeVariant variant)
    {
        if (variant.vt == VtEmpty)
            return;

        try
        {
            VariantClear(ref variant);
        }
        catch
        {
            variant = default;
        }
    }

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

        if (obj is Win32AccessibilityTextRangeProvider)
        {
            count = 1;
            return s_textRangeEntries;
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

    private static T? TryUnwrapComObject<T>(IntPtr comPtr) where T : class
    {
        if (comPtr == IntPtr.Zero)
            return null;

        try
        {
            return Instance.GetOrCreateObjectForComInstance(comPtr, CreateObjectFlags.Unwrap) as T;
        }
        catch
        {
            return null;
        }
    }

    private static int ExceptionToHResult(Exception ex) =>
        ex.HResult != 0 ? ex.HResult : EFail;

    internal static unsafe void WriteVariant(object? value, NativeVariant* destination)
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

    private static unsafe object? ReadVariant(in NativeVariant variant)
    {
        NativeVariant copy = variant;
        switch (copy.vt)
        {
            case VtEmpty:
                return null;

            case VtI4:
                return *(int*)&copy.data1;

            case VtBool:
                return *(short*)&copy.data1 != 0;

            case VtR8:
                return *(double*)&copy.data1;

            case VtBstr:
                return copy.data1 != IntPtr.Zero ? Marshal.PtrToStringBSTR(copy.data1) : string.Empty;

            default:
                return null;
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

    private static unsafe IntPtr CreateComInterfaceSafeArray<T>(T[]? items, Guid iid) where T : class
    {
        uint length = items != null ? (uint)items.Length : 0u;
        IntPtr psa = SafeArrayCreateVector(VtUnknown, 0, length);
        if (psa == IntPtr.Zero)
            return IntPtr.Zero;

        if (length > 0 && items != null)
        {
            if (SafeArrayAccessData(psa, out IntPtr pvData) != SOk)
            {
                SafeArrayDestroy(psa);
                return IntPtr.Zero;
            }

            try
            {
                IntPtr* slots = (IntPtr*)pvData;
                for (int i = 0; i < items.Length; i++)
                {
                    T? item = items[i];
                    slots[i] = item != null ? GetComInterfacePointer(item, iid) : IntPtr.Zero;
                }
            }
            catch
            {
                SafeArrayUnaccessData(psa);
                SafeArrayDestroy(psa);
                throw;
            }

            SafeArrayUnaccessData(psa);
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

    // -------------------------------------------------------------------------
    // ISelectionProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Selection_GetSelection(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ISelectionProvider? target = TryGetManaged<ISelectionProvider>(thisPtr);
            IRawElementProviderSimple[] items = target?.GetSelection() ?? Array.Empty<IRawElementProviderSimple>();
            *pRetVal = CreateComInterfaceSafeArray(items, IidRawElementProviderSimple);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Selection_GetCanSelectMultiple(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            ISelectionProvider? target = TryGetManaged<ISelectionProvider>(thisPtr);
            *pRetVal = target != null && target.CanSelectMultiple ? 1 : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Selection_GetIsSelectionRequired(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            ISelectionProvider? target = TryGetManaged<ISelectionProvider>(thisPtr);
            *pRetVal = target != null && target.IsSelectionRequired ? 1 : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // ISelectionItemProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int SelectionItem_Select(void* thisPtr)
    {
        try
        {
            ISelectionItemProvider? target = TryGetManaged<ISelectionItemProvider>(thisPtr);
            target?.Select();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int SelectionItem_AddToSelection(void* thisPtr)
    {
        try
        {
            ISelectionItemProvider? target = TryGetManaged<ISelectionItemProvider>(thisPtr);
            target?.AddToSelection();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int SelectionItem_RemoveFromSelection(void* thisPtr)
    {
        try
        {
            ISelectionItemProvider? target = TryGetManaged<ISelectionItemProvider>(thisPtr);
            target?.RemoveFromSelection();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int SelectionItem_GetIsSelected(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            ISelectionItemProvider? target = TryGetManaged<ISelectionItemProvider>(thisPtr);
            *pRetVal = target != null && target.IsSelected ? 1 : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int SelectionItem_GetSelectionContainer(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ISelectionItemProvider? target = TryGetManaged<ISelectionItemProvider>(thisPtr);
            IRawElementProviderSimple? container = target?.SelectionContainer;
            if (container != null)
                *pRetVal = GetComInterfacePointer(container, IidRawElementProviderSimple);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IExpandCollapseProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int ExpandCollapse_Expand(void* thisPtr)
    {
        try
        {
            IExpandCollapseProvider? target = TryGetManaged<IExpandCollapseProvider>(thisPtr);
            target?.Expand();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int ExpandCollapse_Collapse(void* thisPtr)
    {
        try
        {
            IExpandCollapseProvider? target = TryGetManaged<IExpandCollapseProvider>(thisPtr);
            target?.Collapse();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int ExpandCollapse_GetExpandCollapseState(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IExpandCollapseProvider? target = TryGetManaged<IExpandCollapseProvider>(thisPtr);
            *pRetVal = target != null ? (int)target.ExpandCollapseState : (int)UiaExpandCollapseState.LeafNode;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = (int)UiaExpandCollapseState.LeafNode;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IScrollProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Scroll_Scroll(void* thisPtr, int horizontalAmount, int verticalAmount)
    {
        try
        {
            IScrollProvider? target = TryGetManaged<IScrollProvider>(thisPtr);
            target?.Scroll((UiaScrollAmount)horizontalAmount, (UiaScrollAmount)verticalAmount);
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Scroll_SetScrollPercent(void* thisPtr, double horizontalPercent, double verticalPercent)
    {
        try
        {
            IScrollProvider? target = TryGetManaged<IScrollProvider>(thisPtr);
            target?.SetScrollPercent(horizontalPercent, verticalPercent);
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Scroll_GetHorizontalScrollPercent(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IScrollProvider? target = TryGetManaged<IScrollProvider>(thisPtr);
            *pRetVal = target != null ? target.HorizontalScrollPercent : Win32AccessibilityProvider.UiaScrollPatternNoScroll;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = Win32AccessibilityProvider.UiaScrollPatternNoScroll;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Scroll_GetVerticalScrollPercent(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IScrollProvider? target = TryGetManaged<IScrollProvider>(thisPtr);
            *pRetVal = target != null ? target.VerticalScrollPercent : Win32AccessibilityProvider.UiaScrollPatternNoScroll;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = Win32AccessibilityProvider.UiaScrollPatternNoScroll;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Scroll_GetHorizontalViewSize(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IScrollProvider? target = TryGetManaged<IScrollProvider>(thisPtr);
            *pRetVal = target != null ? target.HorizontalViewSize : 100.0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 100.0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Scroll_GetVerticalViewSize(void* thisPtr, double* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IScrollProvider? target = TryGetManaged<IScrollProvider>(thisPtr);
            *pRetVal = target != null ? target.VerticalViewSize : 100.0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 100.0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Scroll_GetHorizontallyScrollable(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IScrollProvider? target = TryGetManaged<IScrollProvider>(thisPtr);
            *pRetVal = target != null && target.HorizontallyScrollable ? 1 : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Scroll_GetVerticallyScrollable(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IScrollProvider? target = TryGetManaged<IScrollProvider>(thisPtr);
            *pRetVal = target != null && target.VerticallyScrollable ? 1 : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IGridProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Grid_GetItem(void* thisPtr, int row, int column, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IGridProvider? target = TryGetManaged<IGridProvider>(thisPtr);
            IRawElementProviderSimple? item = target?.GetItem(row, column);
            if (item != null)
                *pRetVal = GetComInterfacePointer(item, IidRawElementProviderSimple);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Grid_GetRowCount(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IGridProvider? target = TryGetManaged<IGridProvider>(thisPtr);
            *pRetVal = target != null ? target.RowCount : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Grid_GetColumnCount(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IGridProvider? target = TryGetManaged<IGridProvider>(thisPtr);
            *pRetVal = target != null ? target.ColumnCount : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // IGridItemProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int GridItem_GetRow(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IGridItemProvider? target = TryGetManaged<IGridItemProvider>(thisPtr);
            *pRetVal = target != null ? target.Row : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int GridItem_GetColumn(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IGridItemProvider? target = TryGetManaged<IGridItemProvider>(thisPtr);
            *pRetVal = target != null ? target.Column : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int GridItem_GetRowSpan(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IGridItemProvider? target = TryGetManaged<IGridItemProvider>(thisPtr);
            *pRetVal = target != null ? target.RowSpan : 1;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 1;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int GridItem_GetColumnSpan(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            IGridItemProvider? target = TryGetManaged<IGridItemProvider>(thisPtr);
            *pRetVal = target != null ? target.ColumnSpan : 1;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 1;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int GridItem_GetContainingGrid(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            IGridItemProvider? target = TryGetManaged<IGridItemProvider>(thisPtr);
            IRawElementProviderSimple? grid = target?.ContainingGrid;
            if (grid != null)
                *pRetVal = GetComInterfacePointer(grid, IidRawElementProviderSimple);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // ITextProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Text_GetSelection(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextProvider? target = TryGetManaged<ITextProvider>(thisPtr);
            ITextRangeProvider[] ranges = target?.GetSelection() ?? Array.Empty<ITextRangeProvider>();
            *pRetVal = CreateComInterfaceSafeArray(ranges, IidTextRangeProvider);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Text_GetVisibleRanges(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextProvider? target = TryGetManaged<ITextProvider>(thisPtr);
            ITextRangeProvider[] ranges = target?.GetVisibleRanges() ?? Array.Empty<ITextRangeProvider>();
            *pRetVal = CreateComInterfaceSafeArray(ranges, IidTextRangeProvider);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Text_RangeFromChild(void* thisPtr, IntPtr childElementPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextProvider? target = TryGetManaged<ITextProvider>(thisPtr);
            IRawElementProviderSimple? child = TryUnwrapComObject<IRawElementProviderSimple>(childElementPtr);
            ITextRangeProvider? range = target != null && child != null
                ? target.RangeFromChild(child)
                : target?.DocumentRange;
            if (range != null)
                *pRetVal = GetComInterfacePointer(range, IidTextRangeProvider);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Text_RangeFromPoint(void* thisPtr, UiaPoint point, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextProvider? target = TryGetManaged<ITextProvider>(thisPtr);
            ITextRangeProvider? range = target?.RangeFromPoint(point);
            if (range != null)
                *pRetVal = GetComInterfacePointer(range, IidTextRangeProvider);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Text_GetDocumentRange(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextProvider? target = TryGetManaged<ITextProvider>(thisPtr);
            ITextRangeProvider? range = target?.DocumentRange;
            if (range != null)
                *pRetVal = GetComInterfacePointer(range, IidTextRangeProvider);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int Text_GetSupportedTextSelection(void* thisPtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            ITextProvider? target = TryGetManaged<ITextProvider>(thisPtr);
            *pRetVal = target != null ? (int)target.SupportedTextSelection : (int)UiaSupportedTextSelection.None;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = (int)UiaSupportedTextSelection.None;
            return ExceptionToHResult(ex);
        }
    }

    // -------------------------------------------------------------------------
    // ITextRangeProvider callbacks
    // -------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_Clone(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            ITextRangeProvider? clone = target?.Clone();
            if (clone != null)
                *pRetVal = GetComInterfacePointer(clone, IidTextRangeProvider);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_Compare(void* thisPtr, IntPtr rangePtr, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            ITextRangeProvider? other = TryUnwrapComObject<ITextRangeProvider>(rangePtr);
            *pRetVal = target != null && target.Compare(other) ? 1 : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_CompareEndpoints(
        void* thisPtr,
        int endpoint,
        IntPtr targetRangePtr,
        int targetEndpoint,
        int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            ITextRangeProvider? other = TryUnwrapComObject<ITextRangeProvider>(targetRangePtr);
            *pRetVal = target != null && other != null
                ? target.CompareEndpoints((UiaTextPatternRangeEndpoint)endpoint, other, (UiaTextPatternRangeEndpoint)targetEndpoint)
                : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_ExpandToEnclosingUnit(void* thisPtr, int unit)
    {
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            target?.ExpandToEnclosingUnit((UiaTextUnit)unit);
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_FindAttribute(
        void* thisPtr,
        int attributeId,
        NativeVariant val,
        int backward,
        IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            ITextRangeProvider? found = target?.FindAttribute(attributeId, ReadVariant(in val), backward != 0);
            if (found != null)
                *pRetVal = GetComInterfacePointer(found, IidTextRangeProvider);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_FindText(
        void* thisPtr,
        IntPtr textBstr,
        int backward,
        int ignoreCase,
        IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            string text = textBstr != IntPtr.Zero ? Marshal.PtrToStringBSTR(textBstr) : string.Empty;
            ITextRangeProvider? found = target?.FindText(text, backward != 0, ignoreCase != 0);
            if (found != null)
                *pRetVal = GetComInterfacePointer(found, IidTextRangeProvider);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_GetAttributeValue(void* thisPtr, int attributeId, NativeVariant* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = default;
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            object? value = target?.GetAttributeValue(attributeId);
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
    private static unsafe int TextRange_GetBoundingRectangles(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            double[] rects = target?.GetBoundingRectangles() ?? Array.Empty<double>();
            *pRetVal = CreateDoubleSafeArray(rects);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_GetEnclosingElement(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            IRawElementProviderSimple? enclosing = target?.GetEnclosingElement();
            if (enclosing != null)
                *pRetVal = GetComInterfacePointer(enclosing, IidRawElementProviderSimple);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_GetText(void* thisPtr, int maxLength, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            string text = target?.GetText(maxLength) ?? string.Empty;
            *pRetVal = Marshal.StringToBSTR(text);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_Move(void* thisPtr, int unit, int count, int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            *pRetVal = target != null ? target.Move((UiaTextUnit)unit, count) : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_MoveEndpointByUnit(
        void* thisPtr,
        int endpoint,
        int unit,
        int count,
        int* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            *pRetVal = target != null
                ? target.MoveEndpointByUnit((UiaTextPatternRangeEndpoint)endpoint, (UiaTextUnit)unit, count)
                : 0;
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = 0;
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_MoveEndpointByRange(
        void* thisPtr,
        int endpoint,
        IntPtr targetRangePtr,
        int targetEndpoint)
    {
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            ITextRangeProvider? other = TryUnwrapComObject<ITextRangeProvider>(targetRangePtr);
            if (target != null && other != null)
                target.MoveEndpointByRange((UiaTextPatternRangeEndpoint)endpoint, other, (UiaTextPatternRangeEndpoint)targetEndpoint);
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_Select(void* thisPtr)
    {
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            target?.Select();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_AddToSelection(void* thisPtr)
    {
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            target?.AddToSelection();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_RemoveFromSelection(void* thisPtr)
    {
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            target?.RemoveFromSelection();
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_ScrollIntoView(void* thisPtr, int alignToTop)
    {
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            target?.ScrollIntoView(alignToTop != 0);
            return SOk;
        }
        catch (Exception ex)
        {
            return ExceptionToHResult(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int TextRange_GetChildren(void* thisPtr, IntPtr* pRetVal)
    {
        if (pRetVal == null)
            return EPointer;

        *pRetVal = IntPtr.Zero;
        try
        {
            ITextRangeProvider? target = TryGetManaged<ITextRangeProvider>(thisPtr);
            IRawElementProviderSimple[] children = target?.GetChildren() ?? Array.Empty<IRawElementProviderSimple>();
            *pRetVal = CreateComInterfaceSafeArray(children, IidRawElementProviderSimple);
            return SOk;
        }
        catch (Exception ex)
        {
            *pRetVal = IntPtr.Zero;
            return ExceptionToHResult(ex);
        }
    }
}
#endif

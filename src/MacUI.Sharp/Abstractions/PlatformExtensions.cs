using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Abstractions;

/// <summary>
/// OS-level translucent window backdrop material (for example Windows 11 Mica/Acrylic or Linux compositor blur/backdrop effects).
/// </summary>
public enum MacWindowBackdropType
{
    /// <summary>No translucent backdrop effect; uses a standard opaque window surface.</summary>
    None = 0,

    /// <summary>Windows 11 Mica material sampling the desktop wallpaper with subtle ambient tinting.</summary>
    Mica = 1,

    /// <summary>Windows 11 Mica Alt variant with stronger contrast designed for tabbed chrome.</summary>
    MicaAlt = 2,

    /// <summary>Translucent frosted-glass Acrylic or compositor blur material revealing content behind the window.</summary>
    Acrylic = 3,

    /// <summary>Tabbed-window backdrop variant suitable for browser-style or multi-tabbed windows.</summary>
    Tabbed = 4
}

/// <summary>
/// Taskbar / dock progress indicator state reported to the host desktop shell.
/// </summary>
public enum MacTaskbarProgressState
{
    /// <summary>No progress indicator is displayed.</summary>
    None = 0,

    /// <summary>Pulsing indeterminate progress animation indicating ongoing work of unknown duration.</summary>
    Indeterminate = 1,

    /// <summary>Standard determinate progress bar.</summary>
    Normal = 2,

    /// <summary>Error progress state indicating a failed or blocked operation.</summary>
    Error = 3,

    /// <summary>Paused progress state indicating a temporarily suspended operation.</summary>
    Paused = 4
}

/// <summary>
/// Describes why a window closing event was raised.
/// </summary>
public enum MacWindowCloseReason
{
    /// <summary>The user initiated closing the window (for example via the close button or Alt+F4).</summary>
    User = 0,

    /// <summary>Application code explicitly requested that the window close.</summary>
    Programmatic = 1,

    /// <summary>The host application or desktop session is shutting down.</summary>
    ApplicationShutdown = 2
}

/// <summary>
/// Cancellable event payload raised right before a native window closes (e.g. clicking the red close button or Alt+F4).
/// Set <see cref="Cancel"/> to <see langword="true"/> to prevent closing (e.g. to prompt for unsaved changes).
/// </summary>
public sealed class MacWindowClosingEventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacWindowClosingEventArgs"/>.
    /// </summary>
    /// <param name="reason">Reason the window closing event was raised.</param>
    public MacWindowClosingEventArgs(MacWindowCloseReason reason = MacWindowCloseReason.User)
    {
        Reason = reason;
    }

    /// <summary>
    /// Gets the reason the window closing event was raised.
    /// </summary>
    public MacWindowCloseReason Reason { get; }

    /// <summary>
    /// Gets or sets a value indicating whether closing the window should be cancelled.
    /// </summary>
    public bool Cancel { get; set; }
}

/// <summary>
/// Event payload raised when one or more files/folders are dragged from the OS shell and dropped onto a window.
/// </summary>
public sealed class MacFileDropEventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacFileDropEventArgs"/>.
    /// </summary>
    /// <param name="position">Drop coordinates in window device-independent pixels (DIP).</param>
    /// <param name="files">Dropped file or directory paths supplied by the OS shell.</param>
    /// <param name="modifiers">Keyboard modifier flags active when the drop occurred.</param>
    public MacFileDropEventArgs(
        MacPoint position,
        IReadOnlyList<string> files,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        Position = position;
        Files = files ?? Array.Empty<string>();
        Modifiers = modifiers;
    }

    /// <summary>
    /// Gets the drop coordinates in window device-independent pixels (DIP).
    /// </summary>
    public MacPoint Position { get; }

    /// <summary>
    /// Gets the list of dropped file or directory paths.
    /// </summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>
    /// Gets the keyboard modifier flags active when the drop occurred.
    /// </summary>
    public MacKeyModifiers Modifiers { get; }

    /// <summary>
    /// Gets or sets a value indicating whether a handler consumed the file drop event.
    /// </summary>
    public bool Handled { get; set; }
}

/// <summary>
/// File extension filter entry for OS native open/save file dialogs.
/// </summary>
public sealed class MacFileDialogFilter
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacFileDialogFilter"/>.
    /// </summary>
    /// <param name="name">Human-readable filter display name (defaults to <c>"All Files"</c> when null or whitespace).</param>
    /// <param name="extensions">Allowed file extensions without leading dots, or <c>"*"</c> when omitted or empty.</param>
    public MacFileDialogFilter(string name, params string[] extensions)
    {
        Name = string.IsNullOrWhiteSpace(name) ? "All Files" : name;
        Extensions = extensions != null && extensions.Length > 0 ? extensions : new[] { "*" };
    }

    /// <summary>
    /// Gets the display name shown in the native file dialog filter dropdown.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the allowed file extensions for this filter entry.
    /// </summary>
    public IReadOnlyList<string> Extensions { get; }
}

/// <summary>
/// Options for opening one or more files via the native OS file picker.
/// </summary>
public sealed class MacOpenFileOptions
{
    /// <summary>
    /// Gets or sets the optional dialog window title.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the optional initial directory displayed when the dialog opens.
    /// </summary>
    public string? InitialDirectory { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may select multiple files.
    /// </summary>
    public bool AllowMultiple { get; set; }

    /// <summary>
    /// Gets or sets the list of file extension filters presented in the dialog.
    /// </summary>
    public IReadOnlyList<MacFileDialogFilter> Filters { get; set; } = Array.Empty<MacFileDialogFilter>();

    /// <summary>
    /// Gets or sets the optional native owner window handle (such as a Win32 HWND or X11 Window) for modal parenting.
    /// </summary>
    public IntPtr OwnerHandle { get; set; }
}

/// <summary>
/// Options for choosing a save destination path via the native OS save dialog.
/// </summary>
public sealed class MacSaveFileOptions
{
    /// <summary>
    /// Gets or sets the optional dialog window title.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the optional initial directory displayed when the dialog opens.
    /// </summary>
    public string? InitialDirectory { get; set; }

    /// <summary>
    /// Gets or sets the optional pre-populated file name suggested to the user.
    /// </summary>
    public string? SuggestedFileName { get; set; }

    /// <summary>
    /// Gets or sets the optional default file extension appended when the user omits one.
    /// </summary>
    public string? DefaultExtension { get; set; }

    /// <summary>
    /// Gets or sets the list of file extension filters presented in the dialog.
    /// </summary>
    public IReadOnlyList<MacFileDialogFilter> Filters { get; set; } = Array.Empty<MacFileDialogFilter>();

    /// <summary>
    /// Gets or sets the optional native owner window handle (such as a Win32 HWND or X11 Window) for modal parenting.
    /// </summary>
    public IntPtr OwnerHandle { get; set; }
}

/// <summary>
/// Options for selecting a directory via the native OS folder picker.
/// </summary>
public sealed class MacFolderPickerOptions
{
    /// <summary>
    /// Gets or sets the optional dialog window title.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the optional initial directory displayed when the dialog opens.
    /// </summary>
    public string? InitialDirectory { get; set; }

    /// <summary>
    /// Gets or sets the optional native owner window handle (such as a Win32 HWND or X11 Window) for modal parenting.
    /// </summary>
    public IntPtr OwnerHandle { get; set; }
}

/// <summary>
/// Result returned by a native OS file or folder picker dialog.
/// </summary>
public sealed class MacFileDialogResult
{
    /// <summary>
    /// Gets a shared cancelled dialog result with <see cref="Confirmed"/> set to <see langword="false"/> and no paths.
    /// </summary>
    public static MacFileDialogResult Cancelled { get; } = new(false, Array.Empty<string>());

    /// <summary>
    /// Initializes a new instance of <see cref="MacFileDialogResult"/>.
    /// </summary>
    /// <param name="confirmed"><see langword="true"/> if the user confirmed a selection; <see langword="false"/> if cancelled.</param>
    /// <param name="paths">Selected file or directory paths returned by the dialog.</param>
    public MacFileDialogResult(bool confirmed, IReadOnlyList<string> paths)
    {
        Confirmed = confirmed;
        Paths = paths ?? Array.Empty<string>();
    }

    /// <summary>
    /// Gets a value indicating whether the user confirmed the dialog rather than cancelling it.
    /// </summary>
    public bool Confirmed { get; }

    /// <summary>
    /// Gets the selected file or directory paths, or an empty list when cancelled.
    /// </summary>
    public IReadOnlyList<string> Paths { get; }

    /// <summary>
    /// Gets the first selected path from <see cref="Paths"/>, or <see langword="null"/> when empty.
    /// </summary>
    public string? FirstPath => Paths.Count > 0 ? Paths[0] : null;
}

/// <summary>
/// Platform-native file and folder dialog provider implemented by Windows (Win32) and Linux (X11 / Wayland) hosts.
/// </summary>
public interface IMacFileDialogProvider
{
    /// <summary>
    /// Displays a native OS open-file dialog using the supplied <paramref name="options"/>.
    /// </summary>
    /// <param name="options">Configuration options for the open-file dialog.</param>
    /// <returns>The dialog selection result, or <see cref="MacFileDialogResult.Cancelled"/> if dismissed.</returns>
    MacFileDialogResult ShowOpenFileDialog(MacOpenFileOptions options);

    /// <summary>
    /// Displays a native OS save-file dialog using the supplied <paramref name="options"/>.
    /// </summary>
    /// <param name="options">Configuration options for the save-file dialog.</param>
    /// <returns>The chosen save destination result, or <see cref="MacFileDialogResult.Cancelled"/> if dismissed.</returns>
    MacFileDialogResult ShowSaveFileDialog(MacSaveFileOptions options);

    /// <summary>
    /// Displays a native OS folder picker dialog using the supplied <paramref name="options"/>.
    /// </summary>
    /// <param name="options">Configuration options for the folder picker dialog.</param>
    /// <returns>The chosen directory result, or <see cref="MacFileDialogResult.Cancelled"/> if dismissed.</returns>
    MacFileDialogResult ShowFolderPickerDialog(MacFolderPickerOptions options);
}

/// <summary>
/// Platform-native OS appearance watcher reporting system Light/Dark mode changes.
/// </summary>
public interface IMacSystemThemeProvider : IDisposable
{
    /// <summary>
    /// Queries the host operating system's current Light or Dark appearance mode.
    /// </summary>
    /// <returns>The detected system <see cref="MacThemeMode"/>.</returns>
    MacThemeMode DetectSystemThemeMode();

    /// <summary>
    /// Starts monitoring OS appearance settings and invokes <paramref name="onThemeChanged"/> whenever Light/Dark mode changes.
    /// </summary>
    /// <param name="onThemeChanged">Callback invoked with the updated <see cref="MacThemeMode"/>.</param>
    void StartWatching(Action<MacThemeMode> onThemeChanged);

    /// <summary>
    /// Stops monitoring OS appearance settings and detaches any platform listeners.
    /// </summary>
    void StopWatching();
}

/// <summary>
/// Platform-native host allowing native child handles (such as Win32 HWND / WebView2 / X11 Window / Wayland subsurface)
/// to be embedded inside a <c>MacNativeControlHost</c> element.
/// </summary>
public interface IMacNativeChildHost
{
    /// <summary>
    /// Attaches an existing native child window handle to this host window.
    /// </summary>
    /// <param name="childHandle">Platform-specific native child handle to attach.</param>
    /// <returns><see langword="true"/> if the handle was attached successfully; otherwise <see langword="false"/>.</returns>
    bool AttachChildHandle(IntPtr childHandle);

    /// <summary>
    /// Updates the physical pixel bounds and visibility of an attached native child handle.
    /// </summary>
    /// <param name="childHandle">Attached native child handle to update.</param>
    /// <param name="physicalPixelBounds">Target bounding rectangle in physical host pixels.</param>
    /// <param name="visible"><see langword="true"/> to show the native child; <see langword="false"/> to hide it.</param>
    void UpdateChildBounds(IntPtr childHandle, MacRect physicalPixelBounds, bool visible);

    /// <summary>
    /// Detaches a previously attached native child window handle from this host window.
    /// </summary>
    /// <param name="childHandle">Native child handle to detach.</param>
    void DetachChildHandle(IntPtr childHandle);
}

/// <summary>
/// Semantic accessibility role exposed to screen readers (Windows UI Automation, Linux AT-SPI2).
/// </summary>
public enum MacAccessibilityRole
{
    /// <summary>Top-level application or child window container.</summary>
    Window = 0,

    /// <summary>Generic layout container or visual pane.</summary>
    Pane = 1,

    /// <summary>Clickable command button.</summary>
    Button = 2,

    /// <summary>Checkable boolean or tri-state box control.</summary>
    CheckBox = 3,

    /// <summary>Mutually exclusive radio option button.</summary>
    RadioButton = 4,

    /// <summary>Binary on/off toggle switch control.</summary>
    ToggleSwitch = 5,

    /// <summary>Editable text input field.</summary>
    TextBox = 6,

    /// <summary>Static non-editable text label.</summary>
    Text = 7,

    /// <summary>Draggable continuous or stepped range slider.</summary>
    Slider = 8,

    /// <summary>Determinate or indeterminate progress indicator.</summary>
    ProgressBar = 9,

    /// <summary>Selectable list container.</summary>
    List = 10,

    /// <summary>Individual item within a list container.</summary>
    ListItem = 11,

    /// <summary>Hierarchical tree view container.</summary>
    Tree = 12,

    /// <summary>Expandable or leaf node within a tree container.</summary>
    TreeItem = 13,

    /// <summary>Tab strip or tab container organizing multiple pages.</summary>
    Tab = 14,

    /// <summary>Individual selectable tab header item.</summary>
    TabItem = 15,

    /// <summary>Popup or dropdown menu container.</summary>
    Menu = 16,

    /// <summary>Selectable command entry inside a menu.</summary>
    MenuItem = 17,

    /// <summary>Dropdown combo box or picker control.</summary>
    ComboBox = 18,

    /// <summary>Modal or non-modal dialog window or sheet.</summary>
    Dialog = 19,

    /// <summary>Horizontal or vertical scroll bar control.</summary>
    ScrollBar = 20,

    /// <summary>Toolbar grouping action controls.</summary>
    Toolbar = 21,

    /// <summary>Logical grouping container such as a card or fieldset.</summary>
    Group = 22,

    /// <summary>Graphic, icon, or raster/vector image element.</summary>
    Image = 23,

    /// <summary>Navigable hyperlink control.</summary>
    Link = 24,

    /// <summary>Custom control role not covered by standard built-in roles.</summary>
    Custom = 25,

    /// <summary>Tabular data grid or multi-column table container.</summary>
    DataGrid = 26,

    /// <summary>Row or cell item within a data grid or table.</summary>
    DataItem = 27,

    /// <summary>Column or section header bar container.</summary>
    Header = 28,

    /// <summary>Individual column header item inside a header container.</summary>
    HeaderItem = 29,

    /// <summary>Top-level horizontal menu bar container.</summary>
    MenuBar = 30,

    /// <summary>Window status bar displaying contextual status indicators.</summary>
    StatusBar = 31,

    /// <summary>Transient informational tooltip popup.</summary>
    Tooltip = 32,

    /// <summary>Visual divider separating adjacent content or menu sections.</summary>
    Separator = 33,

    /// <summary>Interactive calendar or date-selection control.</summary>
    Calendar = 34,

    /// <summary>Rich or multi-line document viewing/editing surface.</summary>
    Document = 35,

    /// <summary>Numeric stepper or indeterminate activity spinner control.</summary>
    Spinner = 36,

    /// <summary>Window title bar chrome region.</summary>
    TitleBar = 37,

    /// <summary>Data visualization chart or graph control.</summary>
    Chart = 38
}

/// <summary>
/// Immutable accessibility snapshot node describing a single control in the live visual tree.
/// </summary>
public sealed class MacAccessibilityNode
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacAccessibilityNode"/>.
    /// </summary>
    /// <param name="runtimeId">Stable per-window runtime identifier uniquely identifying this node.</param>
    /// <param name="name">Accessible display name announced by screen readers.</param>
    /// <param name="role">Semantic accessibility role of the control.</param>
    /// <param name="bounds">Control bounds in window device-independent pixels (DIP).</param>
    /// <param name="value">Optional textual representation of the control's current value.</param>
    /// <param name="helpText">Optional descriptive hint or tooltip text.</param>
    /// <param name="isEnabled">Whether the control is enabled for interaction.</param>
    /// <param name="isFocused">Whether the control currently holds keyboard focus.</param>
    /// <param name="isFocusable">Whether the control can receive keyboard focus.</param>
    /// <param name="isChecked">Optional toggle/check state (<see langword="true"/>, <see langword="false"/>, or <see langword="null"/> when not toggleable).</param>
    /// <param name="children">Optional child accessibility nodes nested under this node.</param>
    public MacAccessibilityNode(
        int runtimeId,
        string name,
        MacAccessibilityRole role,
        MacRect bounds,
        string? value = null,
        string? helpText = null,
        bool isEnabled = true,
        bool isFocused = false,
        bool isFocusable = false,
        bool? isChecked = null,
        IReadOnlyList<MacAccessibilityNode>? children = null)
    {
        RuntimeId = runtimeId;
        Name = name ?? string.Empty;
        Role = role;
        Bounds = bounds;
        Value = value;
        HelpText = helpText;
        IsEnabled = isEnabled;
        IsFocused = isFocused;
        IsFocusable = isFocusable;
        IsChecked = isChecked;
        Children = children ?? Array.Empty<MacAccessibilityNode>();
    }

    /// <summary>
    /// Gets the per-window runtime identifier uniquely identifying this accessibility node.
    /// </summary>
    public int RuntimeId { get; }

    /// <summary>
    /// Gets the accessible display name announced by assistive technologies.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the semantic accessibility role of this node.
    /// </summary>
    public MacAccessibilityRole Role { get; }

    /// <summary>
    /// Gets the node bounding rectangle in window device-independent pixels (DIP).
    /// </summary>
    public MacRect Bounds { get; }

    /// <summary>
    /// Gets the optional textual value exposed by this control.
    /// </summary>
    public string? Value { get; }

    /// <summary>
    /// Gets the optional descriptive help or tooltip text exposed by this control.
    /// </summary>
    public string? HelpText { get; }

    /// <summary>
    /// Gets a value indicating whether the control is enabled for user interaction.
    /// </summary>
    public bool IsEnabled { get; }

    /// <summary>
    /// Gets a value indicating whether the control currently holds keyboard focus.
    /// </summary>
    public bool IsFocused { get; }

    /// <summary>
    /// Gets a value indicating whether the control can receive keyboard focus.
    /// </summary>
    public bool IsFocusable { get; }

    /// <summary>
    /// Gets the optional toggle/check state (<see langword="true"/> when checked, <see langword="false"/> when unchecked,
    /// or <see langword="null"/> when not toggleable).
    /// </summary>
    public bool? IsChecked { get; }

    /// <summary>
    /// Gets the immutable list of child accessibility nodes under this node.
    /// </summary>
    public IReadOnlyList<MacAccessibilityNode> Children { get; }

    /// <summary>
    /// Gets whether this item or control is currently selected within its selection container.
    /// </summary>
    public bool IsSelected { get; init; }

    /// <summary>
    /// Gets whether this selection container supports selecting multiple items concurrently.
    /// </summary>
    public bool CanSelectMultiple { get; init; }

    /// <summary>
    /// Gets the expansion state for expandable controls (<see langword="true"/> when expanded,
    /// <see langword="false"/> when collapsed, or <see langword="null"/> when not expandable).
    /// </summary>
    public bool? IsExpanded { get; init; }

    /// <summary>
    /// Gets the total number of rows exposed by a grid, table, or multi-column container.
    /// </summary>
    public int RowCount { get; init; }

    /// <summary>
    /// Gets the total number of columns exposed by a grid, table, or multi-column container.
    /// </summary>
    public int ColumnCount { get; init; }

    /// <summary>
    /// Gets the zero-based row index of this item within its parent container, or <c>-1</c> when not applicable.
    /// </summary>
    public int RowIndex { get; init; } = -1;

    /// <summary>
    /// Gets the zero-based column index of this cell or header item within its parent container, or <c>-1</c> when not applicable.
    /// </summary>
    public int ColumnIndex { get; init; } = -1;

    /// <summary>
    /// Gets the current horizontal scroll percentage in <c>[0..100]</c>, or <see langword="null"/> when not horizontally scrollable.
    /// </summary>
    public double? ScrollPercentX { get; init; }

    /// <summary>
    /// Gets the current vertical scroll percentage in <c>[0..100]</c>, or <see langword="null"/> when not vertically scrollable.
    /// </summary>
    public double? ScrollPercentY { get; init; }

    /// <summary>
    /// Gets whether this control can currently scroll horizontally.
    /// </summary>
    public bool IsHorizontallyScrollable { get; init; }

    /// <summary>
    /// Gets whether this control can currently scroll vertically.
    /// </summary>
    public bool IsVerticallyScrollable { get; init; }

    /// <summary>
    /// Gets whether this control's value or text content is read-only.
    /// </summary>
    public bool IsReadOnly { get; init; }

    /// <summary>
    /// Gets the optional stable automation identifier used by assistive technologies and UI test harnesses.
    /// </summary>
    public string? AutomationId { get; init; }

    /// <summary>
    /// Gets the optional live-region politeness hint (for example <c>"polite"</c> or <c>"assertive"</c>)
    /// controlling how screen readers announce dynamic changes.
    /// </summary>
    public string? LiveRegionPoliteness { get; init; }
}

/// <summary>
/// Provider interface bridging a <c>MacWindowRoot</c> accessibility tree into OS screen-reader frameworks.
/// </summary>
public interface IMacAccessibilityProvider
{
    /// <summary>
    /// Builds a fresh immutable snapshot of the live accessibility tree rooted at the window.
    /// </summary>
    /// <returns>The root <see cref="MacAccessibilityNode"/> of the current visual tree.</returns>
    MacAccessibilityNode BuildAccessibilityTree();

    /// <summary>
    /// Finds the deepest accessible node intersecting <paramref name="dipPoint"/>.
    /// </summary>
    /// <param name="dipPoint">Hit-test point in window device-independent pixels (DIP).</param>
    /// <returns>The matching <see cref="MacAccessibilityNode"/>, or <see langword="null"/> if none matched.</returns>
    MacAccessibilityNode? HitTestAccessibilityNode(MacPoint dipPoint);

    /// <summary>
    /// Gets the accessibility node snapshot corresponding to the currently keyboard-focused control.
    /// </summary>
    /// <returns>The focused <see cref="MacAccessibilityNode"/>, or <see langword="null"/> if no element is focused.</returns>
    MacAccessibilityNode? GetFocusedAccessibilityNode();
}

/// <summary>
/// Single decoded animation frame for multi-frame GIF / APNG / animated WebP playback.
/// </summary>
public sealed class MacAnimatedImageFrame
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacAnimatedImageFrame"/>.
    /// </summary>
    /// <param name="bgraPixels">Premultiplied 32-bit BGRA pixel buffer for the frame.</param>
    /// <param name="width">Frame width in pixels (clamped to at least 1).</param>
    /// <param name="height">Frame height in pixels (clamped to at least 1).</param>
    /// <param name="durationMs">Display duration for this frame in milliseconds (clamped to at least 16).</param>
    public MacAnimatedImageFrame(byte[] bgraPixels, int width, int height, int durationMs)
    {
        BgraPixels = bgraPixels ?? throw new ArgumentNullException(nameof(bgraPixels));
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        DurationMs = Math.Max(16, durationMs);
    }

    /// <summary>
    /// Gets the 32-bit BGRA pixel buffer for this frame.
    /// </summary>
    public byte[] BgraPixels { get; }

    /// <summary>
    /// Gets the frame width in pixels.
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// Gets the frame height in pixels.
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// Gets the frame display duration in milliseconds.
    /// </summary>
    public int DurationMs { get; }
}

/// <summary>
/// Decoded animated image container holding all frames and loop metadata.
/// </summary>
public sealed class MacAnimatedImageData
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacAnimatedImageData"/>.
    /// </summary>
    /// <param name="frames">Ordered sequence of decoded animation frames.</param>
    /// <param name="repetitionCount">Number of playback repetitions (<c>0</c> or negative typically denotes infinite looping).</param>
    public MacAnimatedImageData(IReadOnlyList<MacAnimatedImageFrame> frames, int repetitionCount = 0)
    {
        Frames = frames ?? throw new ArgumentNullException(nameof(frames));
        RepetitionCount = repetitionCount;
    }

    /// <summary>
    /// Gets the ordered list of decoded animation frames.
    /// </summary>
    public IReadOnlyList<MacAnimatedImageFrame> Frames { get; }

    /// <summary>
    /// Gets the requested repetition count for animation playback.
    /// </summary>
    public int RepetitionCount { get; }

    /// <summary>
    /// Gets the total number of frames in <see cref="Frames"/>.
    /// </summary>
    public int FrameCount => Frames.Count;
}

/// <summary>
/// Backend-pluggable animated image decoder (implemented in <c>MacUI.Sharp.Skia</c> via <c>SKCodec</c>).
/// </summary>
public interface IMacAnimatedImageDecoder
{
    /// <summary>
    /// Attempts to decode an encoded multi-frame image payload into an in-memory <see cref="MacAnimatedImageData"/> container.
    /// </summary>
    /// <param name="encodedBytes">Raw encoded image bytes (for example GIF, APNG, or animated WebP).</param>
    /// <param name="animatedData">Receives the decoded animated image data when decoding succeeds; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="encodedBytes"/> was decoded as an animated image; otherwise <see langword="false"/>.</returns>
    bool TryDecode(byte[] encodedBytes, out MacAnimatedImageData? animatedData);
}

/// <summary>
/// Frame-on-demand streaming animated image session (GIF / APNG / animated WebP)
/// that decodes into a single reusable BGRA buffer instead of buffering all frames in memory.
/// </summary>
public interface IMacStreamingAnimatedImage : IDisposable
{
    /// <summary>
    /// Gets the total number of frames in the animated image.
    /// </summary>
    int FrameCount { get; }

    /// <summary>
    /// Gets the decoded image width in pixels.
    /// </summary>
    int Width { get; }

    /// <summary>
    /// Gets the decoded image height in pixels.
    /// </summary>
    int Height { get; }

    /// <summary>
    /// Gets the loop repetition count reported by the image codec.
    /// </summary>
    int RepetitionCount { get; }

    /// <summary>
    /// Returns the display duration in milliseconds for the frame at <paramref name="frameIndex"/>.
    /// </summary>
    /// <param name="frameIndex">Zero-based frame index.</param>
    /// <returns>Frame duration in milliseconds.</returns>
    int GetFrameDurationMs(int frameIndex);

    /// <summary>
    /// Decodes the specified frame and copies its 32-bit BGRA pixels into <paramref name="destinationBgraBuffer"/>.
    /// </summary>
    /// <param name="frameIndex">Zero-based frame index to decode.</param>
    /// <param name="destinationBgraBuffer">Caller-owned destination buffer of at least <c>Width * Height * 4</c> bytes.</param>
    /// <returns><see langword="true"/> if the frame was decoded and copied successfully; otherwise <see langword="false"/>.</returns>
    bool TryCopyFrameBgra(int frameIndex, byte[] destinationBgraBuffer);
}

/// <summary>
/// Backend-pluggable streaming animated image decoder (implemented in <c>MacUI.Sharp.Skia</c>).
/// </summary>
public interface IMacStreamingAnimatedImageDecoder
{
    /// <summary>
    /// Attempts to open an encoded multi-frame image as an on-demand <see cref="IMacStreamingAnimatedImage"/> session.
    /// </summary>
    /// <param name="encodedBytes">Raw encoded image bytes (for example GIF, APNG, or animated WebP).</param>
    /// <param name="streamingImage">Receives the opened streaming session when successful; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if a streaming animated image session was opened; otherwise <see langword="false"/>.</returns>
    bool TryOpen(byte[] encodedBytes, out IMacStreamingAnimatedImage? streamingImage);
}

/// <summary>
/// Result of HarfBuzz / complex-script shaping analysis for a text line.
/// </summary>
public sealed class MacTextShapingResult
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacTextShapingResult"/>.
    /// </summary>
    /// <param name="advanceWidth">Total horizontal advance width of the shaped text in device-independent pixels (DIP).</param>
    /// <param name="glyphCount">Number of shaped glyphs produced.</param>
    /// <param name="containsRtl">Whether the text contains right-to-left script runs.</param>
    /// <param name="hasComplexEmoji">Whether the text contains multi-codepoint or ZWJ emoji sequences.</param>
    /// <param name="hasLigatures">Whether shaping produced typographic ligatures.</param>
    /// <param name="usedHarfBuzz">Whether shaping was executed through the HarfBuzz shaper.</param>
    public MacTextShapingResult(
        float advanceWidth,
        int glyphCount,
        bool containsRtl,
        bool hasComplexEmoji,
        bool hasLigatures,
        bool usedHarfBuzz)
    {
        AdvanceWidth = advanceWidth;
        GlyphCount = glyphCount;
        ContainsRtl = containsRtl;
        HasComplexEmoji = hasComplexEmoji;
        HasLigatures = hasLigatures;
        UsedHarfBuzz = usedHarfBuzz;
    }

    /// <summary>
    /// Gets the total horizontal advance width of the shaped text in device-independent pixels (DIP).
    /// </summary>
    public float AdvanceWidth { get; }

    /// <summary>
    /// Gets the number of shaped glyphs produced.
    /// </summary>
    public int GlyphCount { get; }

    /// <summary>
    /// Gets a value indicating whether the shaped text contains right-to-left script runs.
    /// </summary>
    public bool ContainsRtl { get; }

    /// <summary>
    /// Gets a value indicating whether the shaped text contains complex emoji sequences.
    /// </summary>
    public bool HasComplexEmoji { get; }

    /// <summary>
    /// Gets a value indicating whether shaping produced typographic ligatures.
    /// </summary>
    public bool HasLigatures { get; }

    /// <summary>
    /// Gets a value indicating whether the HarfBuzz shaper was invoked to produce this result.
    /// </summary>
    public bool UsedHarfBuzz { get; }
}

/// <summary>
/// Complex-script text shaper contract (implemented in <c>MacUI.Sharp.Skia</c> via <c>SkiaSharp.HarfBuzz</c>).
/// </summary>
public interface IMacTextShaper
{
    /// <summary>
    /// Determines whether <paramref name="text"/> requires complex-script shaping (such as RTL, combining marks, or ZWJ emoji).
    /// </summary>
    /// <param name="text">Input text string to inspect.</param>
    /// <returns><see langword="true"/> if complex shaping is required; otherwise <see langword="false"/>.</returns>
    bool RequiresComplexShaping(string text);

    /// <summary>
    /// Shapes <paramref name="text"/> using the font and typographic settings specified in <paramref name="style"/>.
    /// </summary>
    /// <param name="text">Input text string to shape.</param>
    /// <param name="style">Text styling attributes applied during shaping.</param>
    /// <returns>Shaping metrics and script analysis encapsulated in a <see cref="MacTextShapingResult"/>.</returns>
    MacTextShapingResult Shape(string text, MacTextStyle style);
}

/// <summary>
/// Optional capability implemented by native platform windows to notify <see cref="Controls.MacWindowRoot"/>
/// when OS pointer capture or window focus is forcefully revoked (e.g., Alt+Tab, <c>WM_CAPTURECHANGED</c>,
/// <c>WM_CANCELMODE</c>, or X11 <c>FocusOut</c>).
/// </summary>
public interface IPointerCaptureLossCapability
{
    /// <summary>
    /// Raised when the host operating system revokes pointer capture or cancels an active pointer grab.
    /// </summary>
    event Action? PointerCaptureLost;
}

/// <summary>
/// Optional capability implemented by native platform windows so <see cref="Controls.MacWindowRoot"/>
/// can report whether the currently focused control renders inline IME pre-edit composition text.
/// When <see langword="false"/>, the OS keeps its native composition popup visible so CJK input stays visible.
/// </summary>
public interface IImeCompositionCapability
{
    /// <summary>
    /// Gets or sets a callback queried by the native window to determine whether the focused control renders
    /// inline IME pre-edit composition text.
    /// </summary>
    Func<bool>? SupportsInlineImeCompositionProvider { get; set; }
}

/// <summary>
/// Optional action extension implemented alongside <see cref="IMacAccessibilityProvider"/> so OS screen readers
/// (such as Windows UI Automation Invoke/Toggle/Value/RangeValue patterns and SetFocus) can act on live controls.
/// </summary>
public interface IMacAccessibilityActionProvider
{
    /// <summary>
    /// Moves keyboard focus to the control identified by <paramref name="runtimeId"/>.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target accessibility node.</param>
    /// <returns><see langword="true"/> if focus was moved successfully; otherwise <see langword="false"/>.</returns>
    bool FocusAccessibilityNode(int runtimeId);

    /// <summary>
    /// Invokes the default action (such as clicking a button) on the control identified by <paramref name="runtimeId"/>.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target accessibility node.</param>
    /// <returns><see langword="true"/> if the control was invoked; otherwise <see langword="false"/>.</returns>
    bool InvokeAccessibilityNode(int runtimeId);

    /// <summary>
    /// Toggles the checked or switched state of the control identified by <paramref name="runtimeId"/>.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target accessibility node.</param>
    /// <returns><see langword="true"/> if the control state was toggled; otherwise <see langword="false"/>.</returns>
    bool ToggleAccessibilityNode(int runtimeId);

    /// <summary>
    /// Sets the textual value of an editable control identified by <paramref name="runtimeId"/>.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target accessibility node.</param>
    /// <param name="value">New textual value to assign.</param>
    /// <returns><see langword="true"/> if the value was updated; otherwise <see langword="false"/>.</returns>
    bool SetAccessibilityNodeValue(int runtimeId, string value);

    /// <summary>
    /// Retrieves the current value and numeric bounds of a range-based control (such as a slider or progress bar).
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target accessibility node.</param>
    /// <param name="value">Receives the current numeric value.</param>
    /// <param name="min">Receives the minimum allowed value.</param>
    /// <param name="max">Receives the maximum allowed value.</param>
    /// <returns><see langword="true"/> if the target node exposes a numeric range; otherwise <see langword="false"/>.</returns>
    bool TryGetAccessibilityNodeRange(int runtimeId, out double value, out double min, out double max);

    /// <summary>
    /// Updates the numeric value of a range-based control identified by <paramref name="runtimeId"/>.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target accessibility node.</param>
    /// <param name="value">Target numeric value to apply.</param>
    /// <returns><see langword="true"/> if the range value was updated; otherwise <see langword="false"/>.</returns>
    bool SetAccessibilityNodeRangeValue(int runtimeId, double value);
}

/// <summary>
/// Categorizes live accessibility state, focus, selection, and tree structure change notifications
/// emitted to OS screen readers (Windows UI Automation and Linux AT-SPI2).
/// </summary>
public enum MacAccessibilityEventKind
{
    /// <summary>Keyboard focus moved to a different control.</summary>
    FocusChanged = 0,

    /// <summary>An element's accessible display name changed.</summary>
    NameChanged = 1,

    /// <summary>An element's textual or numeric value changed.</summary>
    ValueChanged = 2,

    /// <summary>The active selection within a container or item changed.</summary>
    SelectionChanged = 3,

    /// <summary>An expandable element toggled between expanded and collapsed states.</summary>
    ExpandCollapseChanged = 4,

    /// <summary>A checkable or switchable element changed its toggle state.</summary>
    ToggleStateChanged = 5,

    /// <summary>The accessibility visual tree added, removed, or reordered child nodes.</summary>
    StructureChanged = 6,

    /// <summary>A live region updated dynamic content to be announced to assistive technologies.</summary>
    LiveRegionChanged = 7
}

/// <summary>
/// Immutable event payload describing a live accessibility notification raised by an
/// <see cref="IMacAccessibilityPatternProvider"/> implementation.
/// </summary>
public sealed class MacAccessibilityEventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacAccessibilityEventArgs"/>.
    /// </summary>
    /// <param name="kind">Category of accessibility change being reported.</param>
    /// <param name="runtimeId">Runtime identifier of the affected accessibility node.</param>
    /// <param name="role">Semantic role of the affected node.</param>
    /// <param name="name">Optional accessible display name associated with the event.</param>
    /// <param name="oldValue">Optional previous property value before the change.</param>
    /// <param name="newValue">Optional updated property value after the change.</param>
    /// <param name="node">Optional accessibility node snapshot for the affected element.</param>
    public MacAccessibilityEventArgs(
        MacAccessibilityEventKind kind,
        int runtimeId,
        MacAccessibilityRole role,
        string? name = null,
        string? oldValue = null,
        string? newValue = null,
        MacAccessibilityNode? node = null)
    {
        Kind = kind;
        RuntimeId = runtimeId;
        Role = role;
        Name = name;
        OldValue = oldValue;
        NewValue = newValue;
        Node = node;
    }

    /// <summary>
    /// Gets the category of accessibility notification represented by this event.
    /// </summary>
    public MacAccessibilityEventKind Kind { get; }

    /// <summary>
    /// Gets the runtime identifier of the affected accessibility node.
    /// </summary>
    public int RuntimeId { get; }

    /// <summary>
    /// Gets the semantic accessibility role of the affected node.
    /// </summary>
    public MacAccessibilityRole Role { get; }

    /// <summary>
    /// Gets the optional accessible display name associated with this notification.
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// Gets the optional previous value before the state transition.
    /// </summary>
    public string? OldValue { get; }

    /// <summary>
    /// Gets the optional updated value after the state transition.
    /// </summary>
    public string? NewValue { get; }

    /// <summary>
    /// Gets the optional accessibility node snapshot for the affected control.
    /// </summary>
    public MacAccessibilityNode? Node { get; }
}

/// <summary>
/// Extended accessibility pattern provider implemented alongside <see cref="IMacAccessibilityProvider"/>
/// and <see cref="IMacAccessibilityActionProvider"/> so OS screen readers can drive Selection,
/// ExpandCollapse, Scroll, Grid/Table cell queries, Text range inspection, and live event subscriptions.
/// </summary>
public interface IMacAccessibilityPatternProvider
{
    /// <summary>
    /// Raised whenever a live accessibility focus, state, selection, live-region, or tree structure event occurs.
    /// </summary>
    event Action<MacAccessibilityEventArgs>? AccessibilityEventRaised;

    /// <summary>
    /// Attempts to select the item identified by <paramref name="runtimeId"/> within its selection container.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the item node to select.</param>
    /// <returns><see langword="true"/> if the item was selected; otherwise <see langword="false"/>.</returns>
    bool TrySelectItem(int runtimeId);

    /// <summary>
    /// Attempts to expand or collapse the expandable node identified by <paramref name="runtimeId"/>.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target expandable node.</param>
    /// <param name="expand"><see langword="true"/> to expand; <see langword="false"/> to collapse.</param>
    /// <returns><see langword="true"/> if the expand/collapse state was updated; otherwise <see langword="false"/>.</returns>
    bool TryExpandCollapse(int runtimeId, bool expand);

    /// <summary>
    /// Attempts to scroll the scrollable container identified by <paramref name="runtimeId"/> to the requested percentages.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target scrollable container.</param>
    /// <param name="horizontalPercent">Optional target horizontal scroll percentage in <c>[0..100]</c>, or <see langword="null"/> to leave unchanged.</param>
    /// <param name="verticalPercent">Optional target vertical scroll percentage in <c>[0..100]</c>, or <see langword="null"/> to leave unchanged.</param>
    /// <returns><see langword="true"/> if scrolling was applied; otherwise <see langword="false"/>.</returns>
    bool TryScroll(int runtimeId, double? horizontalPercent, double? verticalPercent);

    /// <summary>
    /// Retrieves the accessibility node for a specific cell inside a grid or table control.
    /// </summary>
    /// <param name="gridRuntimeId">Runtime identifier of the grid or table container node.</param>
    /// <param name="row">Zero-based row index of the cell.</param>
    /// <param name="column">Zero-based column index of the cell.</param>
    /// <returns>The matching cell <see cref="MacAccessibilityNode"/>, or <see langword="null"/> if out of range or unsupported.</returns>
    MacAccessibilityNode? TryGetGridCell(int gridRuntimeId, int row, int column);

    /// <summary>
    /// Retrieves the full text content and current caret/selection span for a text-bearing control.
    /// </summary>
    /// <param name="runtimeId">Runtime identifier of the target text control.</param>
    /// <param name="text">Receives the control's text content when available.</param>
    /// <param name="selectionStart">Receives the zero-based character index where selection begins.</param>
    /// <param name="selectionLength">Receives the length of the active text selection in characters.</param>
    /// <returns><see langword="true"/> if the target node exposes a text range; otherwise <see langword="false"/>.</returns>
    bool TryGetTextRange(int runtimeId, out string text, out int selectionStart, out int selectionLength);
}

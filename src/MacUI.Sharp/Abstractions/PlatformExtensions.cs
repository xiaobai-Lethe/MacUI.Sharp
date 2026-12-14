using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Abstractions;

/// <summary>
/// OS-level translucent window backdrop material (e.g. Windows 11 Mica/Acrylic, macOS NSVisualEffectView vibrancy).
/// </summary>
public enum MacWindowBackdropType
{
    None = 0,
    Mica = 1,
    MicaAlt = 2,
    Acrylic = 3,
    Tabbed = 4
}

/// <summary>
/// Taskbar / dock progress indicator state reported to the host desktop shell.
/// </summary>
public enum MacTaskbarProgressState
{
    None = 0,
    Indeterminate = 1,
    Normal = 2,
    Error = 3,
    Paused = 4
}

/// <summary>
/// Describes why a window closing event was raised.
/// </summary>
public enum MacWindowCloseReason
{
    User = 0,
    Programmatic = 1,
    ApplicationShutdown = 2
}

/// <summary>
/// Cancellable event payload raised right before a native window closes (e.g. clicking the red close button or Alt+F4).
/// Set <see cref="Cancel"/> to <see langword="true"/> to prevent closing (e.g. to prompt for unsaved changes).
/// </summary>
public sealed class MacWindowClosingEventArgs
{
    public MacWindowClosingEventArgs(MacWindowCloseReason reason = MacWindowCloseReason.User)
    {
        Reason = reason;
    }

    public MacWindowCloseReason Reason { get; }
    public bool Cancel { get; set; }
}

/// <summary>
/// Event payload raised when one or more files/folders are dragged from the OS shell and dropped onto a window.
/// </summary>
public sealed class MacFileDropEventArgs
{
    public MacFileDropEventArgs(
        MacPoint position,
        IReadOnlyList<string> files,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        Position = position;
        Files = files ?? Array.Empty<string>();
        Modifiers = modifiers;
    }

    public MacPoint Position { get; }
    public IReadOnlyList<string> Files { get; }
    public MacKeyModifiers Modifiers { get; }
    public bool Handled { get; set; }
}

/// <summary>
/// File extension filter entry for OS native open/save file dialogs.
/// </summary>
public sealed class MacFileDialogFilter
{
    public MacFileDialogFilter(string name, params string[] extensions)
    {
        Name = string.IsNullOrWhiteSpace(name) ? "All Files" : name;
        Extensions = extensions != null && extensions.Length > 0 ? extensions : new[] { "*" };
    }

    public string Name { get; }
    public IReadOnlyList<string> Extensions { get; }
}

/// <summary>
/// Options for opening one or more files via the native OS file picker.
/// </summary>
public sealed class MacOpenFileOptions
{
    public string? Title { get; set; }
    public string? InitialDirectory { get; set; }
    public bool AllowMultiple { get; set; }
    public IReadOnlyList<MacFileDialogFilter> Filters { get; set; } = Array.Empty<MacFileDialogFilter>();
    public IntPtr OwnerHandle { get; set; }
}

/// <summary>
/// Options for choosing a save destination path via the native OS save dialog.
/// </summary>
public sealed class MacSaveFileOptions
{
    public string? Title { get; set; }
    public string? InitialDirectory { get; set; }
    public string? SuggestedFileName { get; set; }
    public string? DefaultExtension { get; set; }
    public IReadOnlyList<MacFileDialogFilter> Filters { get; set; } = Array.Empty<MacFileDialogFilter>();
    public IntPtr OwnerHandle { get; set; }
}

/// <summary>
/// Options for selecting a directory via the native OS folder picker.
/// </summary>
public sealed class MacFolderPickerOptions
{
    public string? Title { get; set; }
    public string? InitialDirectory { get; set; }
    public IntPtr OwnerHandle { get; set; }
}

/// <summary>
/// Result returned by a native OS file or folder picker dialog.
/// </summary>
public sealed class MacFileDialogResult
{
    public static MacFileDialogResult Cancelled { get; } = new(false, Array.Empty<string>());

    public MacFileDialogResult(bool confirmed, IReadOnlyList<string> paths)
    {
        Confirmed = confirmed;
        Paths = paths ?? Array.Empty<string>();
    }

    public bool Confirmed { get; }
    public IReadOnlyList<string> Paths { get; }
    public string? FirstPath => Paths.Count > 0 ? Paths[0] : null;
}

/// <summary>
/// Platform-native file and folder dialog provider implemented by Win32, Linux, and macOS hosts.
/// </summary>
public interface IMacFileDialogProvider
{
    MacFileDialogResult ShowOpenFileDialog(MacOpenFileOptions options);
    MacFileDialogResult ShowSaveFileDialog(MacSaveFileOptions options);
    MacFileDialogResult ShowFolderPickerDialog(MacFolderPickerOptions options);
}

/// <summary>
/// Platform-native OS appearance watcher reporting system Light/Dark mode changes.
/// </summary>
public interface IMacSystemThemeProvider : IDisposable
{
    MacThemeMode DetectSystemThemeMode();
    void StartWatching(Action<MacThemeMode> onThemeChanged);
    void StopWatching();
}

/// <summary>
/// Platform-native host allowing native child handles (such as Win32 HWND / WebView2 / X11 Window / macOS NSView)
/// to be embedded inside a <c>MacNativeControlHost</c> element.
/// </summary>
public interface IMacNativeChildHost
{
    bool AttachChildHandle(IntPtr childHandle);
    void UpdateChildBounds(IntPtr childHandle, MacRect physicalPixelBounds, bool visible);
    void DetachChildHandle(IntPtr childHandle);
}

/// <summary>
/// Semantic accessibility role exposed to screen readers (Windows UI Automation, Linux AT-SPI2, macOS VoiceOver).
/// </summary>
public enum MacAccessibilityRole
{
    Window = 0,
    Pane = 1,
    Button = 2,
    CheckBox = 3,
    RadioButton = 4,
    ToggleSwitch = 5,
    TextBox = 6,
    Text = 7,
    Slider = 8,
    ProgressBar = 9,
    List = 10,
    ListItem = 11,
    Tree = 12,
    TreeItem = 13,
    Tab = 14,
    TabItem = 15,
    Menu = 16,
    MenuItem = 17,
    ComboBox = 18,
    Dialog = 19,
    ScrollBar = 20,
    Toolbar = 21,
    Group = 22,
    Image = 23,
    Link = 24,
    Custom = 25
}

/// <summary>
/// Immutable accessibility snapshot node describing a single control in the live visual tree.
/// </summary>
public sealed class MacAccessibilityNode
{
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

    public int RuntimeId { get; }
    public string Name { get; }
    public MacAccessibilityRole Role { get; }
    public MacRect Bounds { get; }
    public string? Value { get; }
    public string? HelpText { get; }
    public bool IsEnabled { get; }
    public bool IsFocused { get; }
    public bool IsFocusable { get; }
    public bool? IsChecked { get; }
    public IReadOnlyList<MacAccessibilityNode> Children { get; }
}

/// <summary>
/// Provider interface bridging a <c>MacWindowRoot</c> accessibility tree into OS screen-reader frameworks.
/// </summary>
public interface IMacAccessibilityProvider
{
    MacAccessibilityNode BuildAccessibilityTree();
    MacAccessibilityNode? HitTestAccessibilityNode(MacPoint dipPoint);
    MacAccessibilityNode? GetFocusedAccessibilityNode();
}

/// <summary>
/// Single decoded animation frame for multi-frame GIF / APNG / animated WebP playback.
/// </summary>
public sealed class MacAnimatedImageFrame
{
    public MacAnimatedImageFrame(byte[] bgraPixels, int width, int height, int durationMs)
    {
        BgraPixels = bgraPixels ?? throw new ArgumentNullException(nameof(bgraPixels));
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        DurationMs = Math.Max(16, durationMs);
    }

    public byte[] BgraPixels { get; }
    public int Width { get; }
    public int Height { get; }
    public int DurationMs { get; }
}

/// <summary>
/// Decoded animated image container holding all frames and loop metadata.
/// </summary>
public sealed class MacAnimatedImageData
{
    public MacAnimatedImageData(IReadOnlyList<MacAnimatedImageFrame> frames, int repetitionCount = 0)
    {
        Frames = frames ?? throw new ArgumentNullException(nameof(frames));
        RepetitionCount = repetitionCount;
    }

    public IReadOnlyList<MacAnimatedImageFrame> Frames { get; }
    public int RepetitionCount { get; }
    public int FrameCount => Frames.Count;
}

/// <summary>
/// Backend-pluggable animated image decoder (implemented in <c>MacUI.Sharp.Skia</c> via <c>SKCodec</c>).
/// </summary>
public interface IMacAnimatedImageDecoder
{
    bool TryDecode(byte[] encodedBytes, out MacAnimatedImageData? animatedData);
}

/// <summary>
/// Frame-on-demand streaming animated image session (GIF / APNG / animated WebP)
/// that decodes into a single reusable BGRA buffer instead of buffering all frames in memory.
/// </summary>
public interface IMacStreamingAnimatedImage : IDisposable
{
    int FrameCount { get; }
    int Width { get; }
    int Height { get; }
    int RepetitionCount { get; }
    int GetFrameDurationMs(int frameIndex);
    bool TryCopyFrameBgra(int frameIndex, byte[] destinationBgraBuffer);
}

/// <summary>
/// Backend-pluggable streaming animated image decoder (implemented in <c>MacUI.Sharp.Skia</c>).
/// </summary>
public interface IMacStreamingAnimatedImageDecoder
{
    bool TryOpen(byte[] encodedBytes, out IMacStreamingAnimatedImage? streamingImage);
}

/// <summary>
/// Result of HarfBuzz / complex-script shaping analysis for a text line.
/// </summary>
public sealed class MacTextShapingResult
{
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

    public float AdvanceWidth { get; }
    public int GlyphCount { get; }
    public bool ContainsRtl { get; }
    public bool HasComplexEmoji { get; }
    public bool HasLigatures { get; }
    public bool UsedHarfBuzz { get; }
}

/// <summary>
/// Complex-script text shaper contract (implemented in <c>MacUI.Sharp.Skia</c> via <c>SkiaSharp.HarfBuzz</c>).
/// </summary>
public interface IMacTextShaper
{
    bool RequiresComplexShaping(string text);
    MacTextShapingResult Shape(string text, MacTextStyle style);
}

/// <summary>
/// Optional capability implemented by native platform windows to notify <see cref="Controls.MacWindowRoot"/>
/// when OS pointer capture or window focus is forcefully revoked (e.g., Alt+Tab, <c>WM_CAPTURECHANGED</c>,
/// <c>WM_CANCELMODE</c>, or X11 <c>FocusOut</c>).
/// </summary>
public interface IPointerCaptureLossCapability
{
    event Action? PointerCaptureLost;
}

/// <summary>
/// Optional capability implemented by native platform windows so <see cref="Controls.MacWindowRoot"/>
/// can report whether the currently focused control renders inline IME pre-edit composition text.
/// When <see langword="false"/>, the OS keeps its native composition popup visible so CJK input stays visible.
/// </summary>
public interface IImeCompositionCapability
{
    Func<bool>? SupportsInlineImeCompositionProvider { get; set; }
}

/// <summary>
/// Optional action extension implemented alongside <see cref="IMacAccessibilityProvider"/> so OS screen readers
/// (such as Windows UI Automation Invoke/Toggle/Value/RangeValue patterns and SetFocus) can act on live controls.
/// </summary>
public interface IMacAccessibilityActionProvider
{
    bool FocusAccessibilityNode(int runtimeId);
    bool InvokeAccessibilityNode(int runtimeId);
    bool ToggleAccessibilityNode(int runtimeId);
    bool SetAccessibilityNodeValue(int runtimeId, string value);
    bool TryGetAccessibilityNodeRange(int runtimeId, out double value, out double min, out double max);
    bool SetAccessibilityNodeRangeValue(int runtimeId, double value);
}

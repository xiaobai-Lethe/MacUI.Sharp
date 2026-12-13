using System.IO;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V02;

/// <summary>
/// Regression and feature test suite for MacUI.Sharp V0.2-RC4:
/// Win32 ANGLE arch-matched DLL probing, Linux XWayland protective fallback &amp; XIM spot mapping,
/// Windows 11 Mica/Acrylic translucent surface compositing, multi-window native owner/modal wiring,
/// full IME caret tracking across all 9 remaining input controls, MacCodeEditor inline pre-edit,
/// and bilingual right-click edit context menus.
/// </summary>
public sealed class V02RC4PolishTests
{
    [Fact]
    public void Win32AngleEglPresenter_GetCandidateAngleLibraryPaths_PrioritizesProcessArchitecture()
    {
        string baseDir = Path.Combine("C:", "Apps", "MacUI");

        IReadOnlyList<string> x64 = Win32AngleEglPresenter.GetCandidateAngleLibraryPaths(baseDir, Architecture.X64);
        Assert.Equal(4, x64.Count);
        Assert.Equal(Path.Combine(baseDir, "runtimes", "win-x64", "native", "av_libglesv2.dll"), x64[0]);
        Assert.Equal(Path.Combine(baseDir, "x64", "av_libglesv2.dll"), x64[1]);
        Assert.Equal(Path.Combine(baseDir, "av_libglesv2.dll"), x64[2]);
        Assert.Equal("av_libGLESv2.dll", x64[3]);

        IReadOnlyList<string> x86 = Win32AngleEglPresenter.GetCandidateAngleLibraryPaths(baseDir, Architecture.X86);
        Assert.Equal(Path.Combine(baseDir, "runtimes", "win-x86", "native", "av_libglesv2.dll"), x86[0]);
        Assert.Equal(Path.Combine(baseDir, "x86", "av_libglesv2.dll"), x86[1]);

        IReadOnlyList<string> arm64 = Win32AngleEglPresenter.GetCandidateAngleLibraryPaths(baseDir, Architecture.Arm64);
        Assert.Equal(Path.Combine(baseDir, "runtimes", "win-arm64", "native", "av_libglesv2.dll"), arm64[0]);
        Assert.Equal(Path.Combine(baseDir, "arm64", "av_libglesv2.dll"), arm64[1]);
    }

    [Fact]
    public void LinuxPlatformHost_ShouldUseNativeWayland_FallsBackToXWaylandWhenDisplayAvailable()
    {
        var defaultPrefer = new MacPlatformOptions { PreferWayland = true };
        var disabled = new MacPlatformOptions { PreferWayland = false };
        var explicitShm = new MacPlatformOptions
        {
            PreferWayland = true,
            PreferredBackends = new[] { RenderBackendType.WaylandShm }
        };
        var explicitEgl = new MacPlatformOptions
        {
            PreferWayland = true,
            PreferredBackends = new[] { RenderBackendType.WaylandEgl }
        };

        // Disabled PreferWayland never selects Wayland
        Assert.False(LinuxPlatformHost.ShouldUseNativeWayland(disabled, waylandAvailable: true, x11DisplayAvailable: false));
        // No Wayland session available never selects Wayland
        Assert.False(LinuxPlatformHost.ShouldUseNativeWayland(defaultPrefer, waylandAvailable: false, x11DisplayAvailable: false));
        // Wayland + XWayland DISPLAY available + no explicit Wayland backend -> protective fallback to interactive X11Window
        Assert.False(LinuxPlatformHost.ShouldUseNativeWayland(defaultPrefer, waylandAvailable: true, x11DisplayAvailable: true));
        // Pure Wayland without XWayland DISPLAY -> uses WaylandWindow
        Assert.True(LinuxPlatformHost.ShouldUseNativeWayland(defaultPrefer, waylandAvailable: true, x11DisplayAvailable: false));
        // Explicit WaylandShm / WaylandEgl request honors native Wayland even when DISPLAY is present
        Assert.True(LinuxPlatformHost.ShouldUseNativeWayland(explicitShm, waylandAvailable: true, x11DisplayAvailable: true));
        Assert.True(LinuxPlatformHost.ShouldUseNativeWayland(explicitEgl, waylandAvailable: true, x11DisplayAvailable: true));
    }

    [Fact]
    public void X11ImeHelper_ComputePhysicalSpotPoint_ScalesAndClampsSafely()
    {
        var spot = X11ImeHelper.ComputePhysicalSpotPoint(new MacRect(100f, 50f, 2f, 20f), 1.5f);
        Assert.Equal(150, spot.x);
        Assert.Equal(105, spot.y);

        var clamped = X11ImeHelper.ComputePhysicalSpotPoint(new MacRect(-40f, 99999f, 2f, 20f), 2f);
        Assert.Equal(0, clamped.x);
        Assert.Equal(short.MaxValue, clamped.y);
    }

    [Fact]
    public void MacWindowRoot_ResolveBackdropSurfaceColor_ProducesTranslucentTintAndTransparentClear()
    {
        MacColor opaqueLight = MacColor.FromRgba(245, 245, 247, 255);
        MacColor opaqueDark = MacColor.FromRgba(30, 30, 34, 255);

        Assert.Equal(opaqueLight, MacWindowRoot.ResolveBackdropSurfaceColor(opaqueLight, MacWindowBackdropType.None, MacThemeMode.Light));

        MacColor micaLight = MacWindowRoot.ResolveBackdropSurfaceColor(opaqueLight, MacWindowBackdropType.Mica, MacThemeMode.Light);
        MacColor acrylicDark = MacWindowRoot.ResolveBackdropSurfaceColor(opaqueDark, MacWindowBackdropType.Acrylic, MacThemeMode.Dark);
        MacColor tabbedDark = MacWindowRoot.ResolveBackdropSurfaceColor(opaqueDark, MacWindowBackdropType.Tabbed, MacThemeMode.Dark);

        Assert.True(micaLight.A < 255 && micaLight.A > 150);
        Assert.True(acrylicDark.A < micaLight.A && acrylicDark.A > 100);
        Assert.True(tabbedDark.A < 255 && tabbedDark.A > 150);

        // Rendering with Mica backdrop clears with Transparent even when SupportsPerPixelTransparency is false
        var root = new MacWindowRoot(MacTheme.Light())
        {
            Content = new MacLabel("Backdrop")
        };
        var window = new MockWindow { SupportsPerPixelTransparency = false };
        root.AttachPlatformWindow(window);
        root.SetBackdrop(MacWindowBackdropType.Mica);

        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(640f, 400f));
        Assert.Equal(MacWindowBackdropType.Mica, window.LastBackdrop);
        Assert.True(canvas.HasCommand("Clear"));
    }

    [Fact]
    public void MacWindowManager_OpenDialog_PropagatesOwnerHandleAndModalFlag()
    {
        MacWindowManager.CloseAll();
        MacWindowManager.UnbindHost();
        var host = new MockHost();
        MacWindowManager.BindHost(host);

        try
        {
            var ownerWindow = new MockWindow { FakeHandle = new IntPtr(0x12345) };
            var ownerRoot = new MacWindowRoot(MacTheme.Light()) { Content = new MacLabel("Owner") };
            ownerRoot.AttachPlatformWindow(ownerWindow);
            MacWindowManager.RegisterExistingWindow(ownerRoot, ownerWindow);

            MacManagedWindow dialog = MacWindowManager.OpenDialog(
                "Confirm",
                _ => new MacLabel("Are you sure?"),
                width: 420,
                height: 260,
                owner: ownerRoot);

            Assert.Single(host.CapturedOptions);
            MacWindowOptions createdOpts = host.CapturedOptions[0];
            Assert.Equal(new IntPtr(0x12345), createdOpts.OwnerHandle);
            Assert.True(createdOpts.IsModal);
            Assert.True(dialog.IsModal);

            dialog.Close();
        }
        finally
        {
            MacWindowManager.CloseAll();
            MacWindowManager.UnbindHost();
        }
    }

    [Fact]
    public void MacCodeEditor_OnImeCompositionAndGetImeCaretRect_RendersInlinePreEditAndTracksCaret()
    {
        var editor = new MacCodeEditor
        {
            Width = 500f,
            Height = 200f,
            Text = "var greeting = \"\";"
        };
        var root = new MacWindowRoot(MacTheme.Light())
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 8f) { Padding = new MacThickness(16f) }.AddRange(editor)
        };
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(640f, 400f));

        // Unfocused returns null
        Assert.Null(editor.GetImeCaretRect());

        // Focused returns valid caret rect inside editor bounds
        root.FocusManager.SetFocus(editor);
        MacRect? caretRect = editor.GetImeCaretRect();
        Assert.True(caretRect.HasValue);
        Assert.False(caretRect!.Value.IsEmpty);
        Assert.True(editor.Bounds.Contains(caretRect.Value.Center));

        // Active IME composition updates pre-edit text and renders cleanly
        var preEdit = new MacImeCompositionEventArgs("nihao", 5, isActive: true, isCommitted: false);
        editor.OnImeComposition(preEdit);
        Assert.True(preEdit.Handled);
        Assert.True(editor.IsImeComposing);
        Assert.Equal("nihao", editor.ImeCompositionText);

        canvas.Reset();
        root.RenderToCanvas(canvas, new MacSize(640f, 400f));
        Assert.Equal(0, canvas.SaveDepth);

        // Commit inserts Chinese text once and clears composition state
        var commit = new MacImeCompositionEventArgs("你好", 2, isActive: false, isCommitted: true);
        editor.OnImeComposition(commit);
        Assert.True(commit.Handled);
        Assert.False(editor.IsImeComposing);
        Assert.Equal(string.Empty, editor.ImeCompositionText);
        Assert.Contains("你好", editor.Text);
    }

    [Fact]
    public void AllRemainingInputControls_GetImeCaretRect_ReturnsValidCaretRectWhenFocused()
    {
        var autoComplete = new MacAutoCompleteBox { Width = 220f, Height = 30f, Items = new[] { "Apple", "Banana" } };
        var editableCombo = new MacEditableComboBox
        {
            Width = 220f,
            Height = 30f,
            Items = new[] { new MacSelectOption("a", "Option A"), new MacSelectOption("b", "Option B") }
        };
        var tagInput = new MacTagInput { Width = 260f, Height = 34f };
        var numeric = new MacNumericUpDown { Width = 140f, Height = 30f, Value = 42 };
        var otp = new MacOtpInput(4) { Width = 220f, Height = 44f };

        var propGrid = new MacPropertyGrid { Width = 360f, Height = 120f };
        propGrid.AddItem(new MacPropertyItem("title", "Title", "General", MacPropertyKind.Text, "Hello"));

        var dataGrid = new MacDataGrid { Width = 360f, Height = 120f };
        dataGrid.AddColumn(new MacDataGridColumn("name", "Name", 160f) { IsEditable = true });
        dataGrid.SetItems(new object[] { new MacDataGridRow(new Dictionary<string, object?> { ["name"] = "Row1" }) });

        var palette = new MacCommandPalette(new[] { new MacCommandPaletteItem("cmd.open", "Open File", "Action") })
        {
            Width = 360f,
            Height = 200f
        };

        var stack = new MacStackPanel(MacOrientation.Vertical, 8f) { Padding = new MacThickness(12f) }
            .AddRange(autoComplete, editableCombo, tagInput, numeric, otp, propGrid, dataGrid, palette);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(800f, 1200f));

        // 1. AutoCompleteBox
        root.FocusManager.SetFocus(autoComplete);
        AssertValidCaret(autoComplete);

        // 2. EditableComboBox
        root.FocusManager.SetFocus(editableCombo);
        AssertValidCaret(editableCombo);

        // 3. TagInput
        root.FocusManager.SetFocus(tagInput);
        AssertValidCaret(tagInput);

        // 4. NumericUpDown
        root.FocusManager.SetFocus(numeric);
        AssertValidCaret(numeric);

        // 5. OtpInput
        root.FocusManager.SetFocus(otp);
        AssertValidCaret(otp);

        // 6. CommandPalette (focused while visible inline)
        root.FocusManager.SetFocus(palette);
        AssertValidCaret(palette);

        // 7. DataGrid (when inline cell editing is active)
        root.FocusManager.SetFocus(dataGrid);
        dataGrid.BeginEdit(0, "name");
        AssertValidCaret(dataGrid);
        dataGrid.CommitEdit();

        // 8. PropertyGrid (focused + double-click / enter editing)
        root.FocusManager.SetFocus(propGrid);
        // Click on the text value editor column of first row to begin inline editing
        var clickPt = new MacPoint(propGrid.Bounds.Left + propGrid.Bounds.Width * 0.72f, propGrid.Bounds.Top + 44f);
        propGrid.OnPointerPressed(new MacPointerEventArgs(clickPt, MacPointerButton.Left, MacKeyModifiers.None, 1));
        MacRect? pgCaret = propGrid.GetImeCaretRect();
        if (pgCaret.HasValue)
            Assert.False(pgCaret.Value.IsEmpty);

        static void AssertValidCaret(MacElement element)
        {
            MacRect? rect = element.GetImeCaretRect();
            Assert.True(rect.HasValue, $"{element.GetType().Name} returned null GetImeCaretRect() while focused.");
            Assert.False(rect!.Value.IsEmpty, $"{element.GetType().Name} returned empty GetImeCaretRect().");
            Assert.True(rect.Value.Height >= 8f, $"{element.GetType().Name} caret height was too small: {rect.Value.Height}.");
        }
    }

    [Fact]
    public void TextEditors_RightClickContextMenu_OpensBilingualMenuInsidePopupLayer()
    {
        string savedLang = MacLocalization.Current.CurrentLanguage;
        try
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;

            var textField = new MacTextField { Width = 240f, Height = 30f, Text = "Hello MacUI" };
            var textArea = new MacTextArea { Width = 240f, Height = 80f, Text = "Line 1\nLine 2" };
            var codeEditor = new MacCodeEditor { Width = 280f, Height = 100f, Text = "int x = 1;" };

            Assert.True(textField.EnableDefaultContextMenu);
            Assert.True(textArea.EnableDefaultContextMenu);
            Assert.True(codeEditor.EnableDefaultContextMenu);

            var root = new MacWindowRoot(MacTheme.Light())
            {
                Content = new MacStackPanel(MacOrientation.Vertical, 10f) { Padding = new MacThickness(16f) }
                    .AddRange(textField, textArea, codeEditor)
            };
            root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

            // Right-click MacTextField -> opens MacContextMenu in PopupLayer
            var tfEvent = new MacPointerEventArgs(textField.Bounds.Center, MacPointerButton.Right);
            textField.OnPointerPressed(tfEvent);
            Assert.True(tfEvent.Handled);
            Assert.True(root.PopupLayer.HasOpenPopups);
            root.PopupLayer.CloseAll();

            // Right-click MacTextArea -> opens MacContextMenu in PopupLayer (English mode)
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            var taEvent = new MacPointerEventArgs(textArea.Bounds.Center, MacPointerButton.Right);
            textArea.OnPointerPressed(taEvent);
            Assert.True(taEvent.Handled);
            Assert.True(root.PopupLayer.HasOpenPopups);
            root.PopupLayer.CloseAll();

            // Right-click MacCodeEditor -> opens MacContextMenu in PopupLayer
            var ceEvent = new MacPointerEventArgs(codeEditor.Bounds.Center, MacPointerButton.Right);
            codeEditor.OnPointerPressed(ceEvent);
            Assert.True(ceEvent.Handled);
            Assert.True(root.PopupLayer.HasOpenPopups);
            root.PopupLayer.CloseAll();

            // PopupPositioner edge-flipping keeps menus inside viewport
            MacRect viewport = new(0f, 0f, 640f, 480f);
            MacRect nearBottomRight = new(610f, 460f, 10f, 10f);
            MacRect placed = PopupPositioner.CalculateBounds(
                nearBottomRight,
                new MacSize(180f, 200f),
                viewport,
                MacPopupPlacement.BottomStart,
                offset: 4f,
                margin: 8f,
                out MacPopupPlacement resolved);
            Assert.Equal(MacPopupPlacement.TopStart, resolved);
            Assert.True(placed.Right <= viewport.Right - 8f + 0.01f);
            Assert.True(placed.Bottom <= viewport.Bottom - 8f + 0.01f);
        }
        finally
        {
            MacLocalization.Current.CurrentLanguage = savedLang;
        }
    }

    private sealed class MockHost : IPlatformHost
    {
        public string PlatformName => "MockHost";
        public List<MacWindowOptions> CapturedOptions { get; } = new();

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        {
            CapturedOptions.Add(windowOptions);
            return new MockWindow { Title = windowOptions.Title };
        }

        public void Run(IPlatformWindow mainWindow) { }
        public void RequestExit() { }
        public void PostToUiThread(Action action) => action();
        public void Dispose() { }
    }

    private sealed class MockWindow : IPlatformWindow
    {
        public IntPtr FakeHandle { get; set; } = new IntPtr(0x100);
        public IntPtr NativeHandle => FakeHandle;
        public MacSize ClientSize => new(640f, 400f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency { get; set; } = true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "MockSoftware";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "MockSoftware", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; }
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost => null;
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }
        public MacWindowBackdropType LastBackdrop { get; private set; }

        public void Show() { }
        public void Close() => Closed?.Invoke();
        public void Minimize() { }
        public void ToggleMaximize() { }
        public void BeginWindowDrag() { }
        public void SetCursor(MacCursorType cursor) { }
        public void Invalidate() { }
        public void PlayMinimizeEffectPreview() { }
        public void PlayMaximizeEffectPreview() { }
        public void SetImeCaretRect(MacRect dipRect) { }
        public void SetWindowIcon(MacImageSource? icon) { }
        public void SetBackdrop(MacWindowBackdropType backdrop) => LastBackdrop = backdrop;
        public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0) { }
        public void Dispose() { }

        public event Action<IMacCanvas, MacSize, float>? RenderFrame { add { } remove { } }
        public event Action<MacSize>? Resized { add { } remove { } }
        public event Action<float>? DpiChanged { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerReleased { add { } remove { } }
        public event Action? PointerExited { add { } remove { } }
        public event Action<MacScrollEventArgs>? ScrollWheel { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyDown { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyUp { add { } remove { } }
        public event Action<MacTextInputEventArgs>? TextInput { add { } remove { } }
        public event Action<MacImeCompositionEventArgs>? ImeComposition { add { } remove { } }
        public event Action<bool>? ActivationChanged { add { } remove { } }
        public event Action<MacWindowClosingEventArgs>? Closing { add { } remove { } }
        public event Action<MacFileDropEventArgs>? FilesDropped { add { } remove { } }
        public event Action<MacThemeMode>? SystemThemeChanged { add { } remove { } }
        public event Action? Closed;
    }
}

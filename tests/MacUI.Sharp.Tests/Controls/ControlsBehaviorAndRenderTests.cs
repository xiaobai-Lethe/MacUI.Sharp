using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Controls;

public sealed class ControlsBehaviorAndRenderTests
{
    private static RecordingCanvas LayoutAndRender(MacElement element, float width = 400f, float height = 120f, MacTheme? theme = null)
    {
        if (theme != null)
            element.LocalTheme = theme;

        element.Measure(new MacSize(width, height));
        element.Arrange(new MacRect(0f, 0f, width, height));

        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    [Fact]
    public void MacTrafficLights_ActiveInactiveHoverAndClicks_BehaveAndRenderAuthentically()
    {
        var lights = new MacTrafficLights();
        int closed = 0, minimized = 0, maximized = 0;
        lights.CloseClicked += () => closed++;
        lights.MinimizeClicked += () => minimized++;
        lights.MaximizeClicked += () => maximized++;

        lights.Measure(new MacSize(100f, 40f));
        lights.Arrange(new MacRect(10f, 10f, 52f, 16f));

        // Active unhovered: 3 colored circles + 3 specular dots, no glyph lines
        var activeCanvas = new RecordingCanvas();
        lights.Render(activeCanvas);
        Assert.Equal(0, activeCanvas.SaveDepth);
        Assert.Equal(6, activeCanvas.CountCommands("DrawEllipse"));
        Assert.Equal(0, activeCanvas.CountCommands("DrawLine"));

        // Inactive unhovered: 3 dimmed circles, no specular dots, no glyph lines
        lights.IsWindowActive = false;
        var inactiveCanvas = new RecordingCanvas();
        lights.Render(inactiveCanvas);
        Assert.Equal(3, inactiveCanvas.CountCommands("DrawEllipse"));
        Assert.Equal(0, inactiveCanvas.CountCommands("DrawLine"));

        // Hover over traffic lights group reveals ×, −, + glyph lines (5 lines total)
        var router = new PointerRouter();
        var closePt = new MacPoint(16f, 18f);
        var minPt = new MacPoint(36f, 18f);
        var maxPt = new MacPoint(56f, 18f);

        router.RouteMove(lights, new MacPointerEventArgs(closePt));
        var hoveredCanvas = new RecordingCanvas();
        lights.Render(hoveredCanvas);
        Assert.Equal(5, hoveredCanvas.CountCommands("DrawLine"));

        // Click Close, Minimize, Maximize
        router.RoutePress(lights, new MacPointerEventArgs(closePt, MacPointerButton.Left));
        router.RouteRelease(lights, new MacPointerEventArgs(closePt, MacPointerButton.Left));
        router.RoutePress(lights, new MacPointerEventArgs(minPt, MacPointerButton.Left));
        router.RouteRelease(lights, new MacPointerEventArgs(minPt, MacPointerButton.Left));
        router.RoutePress(lights, new MacPointerEventArgs(maxPt, MacPointerButton.Left));
        router.RouteRelease(lights, new MacPointerEventArgs(maxPt, MacPointerButton.Left));

        Assert.Equal(1, closed);
        Assert.Equal(1, minimized);
        Assert.Equal(1, maximized);
    }

    [Fact]
    public void MacTitleBarAndToolbar_RenderTitleSubtitleAndSupportCaptionHitTest()
    {
        var toolbar = new MacToolbar()
            .AddItem(new MacPushButton("Run", MacButtonVariant.Glass, ControlSize.Small))
            .AddDivider()
            .AddSpacer();

        var titleBar = new MacTitleBar
        {
            Title = "MacUI Studio",
            Subtitle = "Liquid Glass Preview",
            TrailingContent = toolbar
        };

        RecordingCanvas canvas = LayoutAndRender(titleBar, 800f, 52f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawText"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "MacUI Studio");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Liquid Glass Preview");

        // Empty title area is draggable caption; traffic lights are NOT draggable caption
        Assert.True(titleBar.IsPointInDraggableCaption(new MacPoint(400f, 26f)));
        Assert.False(titleBar.IsPointInDraggableCaption(new MacPoint(30f, 26f)));
    }

    [Fact]
    public void MacSidebar_SelectsItemsAndEmitsBackdropBlur()
    {
        var sidebar = new MacSidebar()
            .AddItem(new MacSidebarItem("home", "Overview", MacIconGlyph.Overview, Badge: "3", Section: "Workspace"))
            .AddItem(new MacSidebarItem("prefs", "Settings", MacIconGlyph.Settings, Section: "System"));

        string? selectedId = null;
        sidebar.SelectionChanged += item => selectedId = item.Id;

        Assert.Equal("home", sidebar.SelectedId);

        RecordingCanvas canvas = LayoutAndRender(sidebar, 228f, 400f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Overview");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Settings");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "3");

        Assert.True(sidebar.Select("prefs"));
        Assert.Equal("prefs", sidebar.SelectedId);
        Assert.Equal("prefs", selectedId);
    }

    [Theory]
    [InlineData(MacButtonVariant.Primary)]
    [InlineData(MacButtonVariant.Secondary)]
    [InlineData(MacButtonVariant.Destructive)]
    [InlineData(MacButtonVariant.Borderless)]
    [InlineData(MacButtonVariant.Glass)]
    public void MacPushButton_AllVariants_RenderAndRespondToClickAndKeyboard(MacButtonVariant variant)
    {
        var button = new MacPushButton("Apply", variant)
        {
            Icon = MacIconGlyph.Sparkles
        };

        int clicks = 0;
        button.Clicked += () => clicks++;

        MacTheme glassTheme = MacTheme.Light(MacVisualStyle.LiquidGlass);
        RecordingCanvas canvas = LayoutAndRender(button, 140f, 32f, glassTheme);

        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Apply");
        Assert.True(canvas.HasCommand("DrawPath"));
        if (variant == MacButtonVariant.Glass || variant == MacButtonVariant.Secondary)
            Assert.True(canvas.HasCommand("DrawBackdropBlur"));

        var center = button.Bounds.Center;
        button.OnPointerPressed(new MacPointerEventArgs(center, MacPointerButton.Left));
        button.OnPointerReleased(new MacPointerEventArgs(center, MacPointerButton.Left));
        Assert.Equal(1, clicks);

        button.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        button.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(3, clicks);

        button.IsEnabled = false;
        button.Click();
        Assert.Equal(3, clicks);
    }

    [Fact]
    public void MacSwitch_TogglesAndAnimatesSpringKnobToTarget()
    {
        var sw = new MacSwitch(isOn: false, label: "Dark Mode");
        bool? lastValue = null;
        sw.Toggled += v => lastValue = v;

        Assert.False(sw.IsOn);
        Assert.Equal(0.0, sw.KnobProgress, precision: 3);

        RecordingCanvas canvasOff = LayoutAndRender(sw, 180f, 32f, MacTheme.Light());
        Assert.True(canvasOff.HasCommand("DrawRoundRect"));
        Assert.Contains(canvasOff.Records, r => r.Command == "DrawText" && r.Detail == "Dark Mode");

        // Click to toggle ON
        var pos = sw.Bounds.Center;
        sw.OnPointerPressed(new MacPointerEventArgs(pos, MacPointerButton.Left));
        sw.OnPointerReleased(new MacPointerEventArgs(pos, MacPointerButton.Left));

        Assert.True(sw.IsOn);
        Assert.Equal(true, lastValue);

        // Step RK4 spring animation until settled at 1.0
        for (int i = 0; i < 180; i++)
            sw.OnAnimationTick(1.0 / 60.0);

        Assert.InRange(sw.KnobProgress, 0.99, 1.01);

        // Keyboard toggle back OFF and snap
        sw.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.False(sw.IsOn);
        sw.SnapAnimation();
        Assert.Equal(0.0, sw.KnobProgress, precision: 4);
    }

    [Fact]
    public void MacCheckBox_HandlesIndeterminateAndCheckedToggling()
    {
        var cb = new MacCheckBox("Enable Sync") { IsIndeterminate = true };
        var observed = new List<bool>();
        cb.CheckedChanged += v => observed.Add(v);

        RecordingCanvas indeterminateCanvas = LayoutAndRender(cb, 180f, 28f, MacTheme.Light());
        Assert.True(indeterminateCanvas.HasCommand("DrawLine")); // indeterminate dash

        // Toggling from indeterminate transitions cleanly to checked
        cb.Toggle();
        Assert.True(cb.IsChecked);
        Assert.False(cb.IsIndeterminate);
        Assert.Equal(new[] { true }, observed);

        RecordingCanvas checkedCanvas = LayoutAndRender(cb, 180f, 28f, MacTheme.Light());
        Assert.True(checkedCanvas.HasCommand("DrawPath")); // checkmark path

        // Click unchecks
        var pos = cb.Bounds.Center;
        cb.OnPointerPressed(new MacPointerEventArgs(pos, MacPointerButton.Left));
        cb.OnPointerReleased(new MacPointerEventArgs(pos, MacPointerButton.Left));
        Assert.False(cb.IsChecked);
        Assert.Equal(new[] { true, false }, observed);
    }

    [Fact]
    public void MacRadioButton_EnforcesMutualExclusionWithinGroup()
    {
        var panel = new MacStackPanel(MacOrientation.Vertical, spacing: 6f);
        var r1 = new MacRadioButton("Classic", groupName: "style", isSelected: true);
        var r2 = new MacRadioButton("Liquid Glass", groupName: "style", isSelected: false);
        var r3 = new MacRadioButton("Other Group", groupName: "other", isSelected: true);
        panel.AddRange(r1, r2, r3);

        RecordingCanvas canvas = LayoutAndRender(panel, 220f, 120f, MacTheme.Dark());
        Assert.True(canvas.HasCommand("DrawEllipse"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Liquid Glass");

        bool r1Deselected = false;
        r1.SelectedChanged += sel => { if (!sel) r1Deselected = true; };

        r2.Select();
        Assert.True(r2.IsSelected);
        Assert.False(r1.IsSelected);
        Assert.True(r1Deselected);
        Assert.True(r3.IsSelected); // unaffected different group
    }

    [Fact]
    public void MacSegmentedControl_SelectsSegmentsByPointerAndKeyboardWithSpringSlide()
    {
        var seg = new MacSegmentedControl("Day", "Week", "Month");
        int lastIndex = -1;
        seg.SelectedIndexChanged += idx => lastIndex = idx;

        RecordingCanvas canvas = LayoutAndRender(seg, 240f, 30f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Day");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Month");

        // Click third segment (Month)
        seg.OnPointerPressed(new MacPointerEventArgs(new MacPoint(210f, 15f), MacPointerButton.Left));
        Assert.Equal(2, seg.SelectedIndex);
        Assert.Equal(2, lastIndex);

        for (int i = 0; i < 180; i++)
            seg.OnAnimationTick(1.0 / 60.0);
        Assert.InRange(seg.AnimatedThumbIndex, 1.98, 2.02);

        // Keyboard navigation
        seg.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, seg.SelectedIndex);
        seg.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0, seg.SelectedIndex);
        seg.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(2, seg.SelectedIndex);
    }

    [Fact]
    public void MacSlider_DragsClampsAndRespondsToKeyboard()
    {
        var slider = new MacSlider(minimum: 0d, maximum: 100d, value: 25d)
        {
            ShowTicks = true,
            TickCount = 5
        };

        double lastVal = -1;
        slider.ValueChanged += v => lastVal = v;

        RecordingCanvas canvas = LayoutAndRender(slider, 220f, 36f, MacTheme.Light());
        Assert.True(canvas.HasCommand("DrawRoundRect"));
        Assert.True(canvas.HasCommand("DrawEllipse"));
        Assert.Equal(5, canvas.CountCommands("DrawLine")); // 5 ticks

        // Drag far right -> clamps to 100
        slider.OnPointerPressed(new MacPointerEventArgs(new MacPoint(110f, 18f), MacPointerButton.Left));
        slider.OnPointerMoved(new MacPointerEventArgs(new MacPoint(500f, 18f), MacPointerButton.Left));
        Assert.Equal(100d, slider.Value, precision: 2);
        Assert.Equal(100d, lastVal, precision: 2);

        // Drag far left -> clamps to 0
        slider.OnPointerMoved(new MacPointerEventArgs(new MacPoint(-100f, 18f), MacPointerButton.Left));
        Assert.Equal(0d, slider.Value, precision: 2);
        slider.OnPointerReleased(new MacPointerEventArgs(new MacPoint(-100f, 18f), MacPointerButton.Left));

        // Keyboard tick step (+25) & End/Home
        slider.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(25d, slider.Value, precision: 2);
        slider.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(100d, slider.Value, precision: 2);
        slider.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0d, slider.Value, precision: 2);
    }

    [Fact]
    public void MacTextField_HandlesTypingCaretMovementBackspaceDeleteAndSubmit()
    {
        var field = new MacTextField("Enter name") { MaxLength = 12 };
        string? submittedText = null;
        var changes = new List<string>();
        field.TextChanged += t => changes.Add(t);
        field.Submitted += t => submittedText = t;

        var focus = new FocusManager();
        Assert.True(focus.SetFocus(field));

        // Type "Hello"
        field.OnTextInput(new MacTextInputEventArgs("Hello"));
        Assert.Equal("Hello", field.Text);
        Assert.Equal(5, field.CaretIndex);

        // Move left twice, insert "!"
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(3, field.CaretIndex);
        field.OnTextInput(new MacTextInputEventArgs("!"));
        Assert.Equal("Hel!lo", field.Text);

        // Backspace removes '!'
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal("Hello", field.Text);

        // Home + Delete removes 'H'
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0, field.CaretIndex);
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Delete));
        Assert.Equal("ello", field.Text);

        // End + Enter submits
        field.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(4, field.CaretIndex);
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal("ello", submittedText);

        RecordingCanvas canvas = LayoutAndRender(field, 240f, 30f, MacTheme.Light());
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "ello");
        Assert.True(canvas.HasCommand("DrawLine")); // caret drawn

        // Password masking renders bullets
        field.IsPassword = true;
        RecordingCanvas pwCanvas = LayoutAndRender(field, 240f, 30f, MacTheme.Light());
        Assert.Contains(pwCanvas.Records, r => r.Command == "DrawText" && r.Detail == "\u2022\u2022\u2022\u2022");
    }

    [Fact]
    public void MacSearchField_ClickingClearButtonClearsTextAndResetsCaret()
    {
        var search = new MacSearchField("Search") { Text = "Liquid Glass" };
        search.CaretIndex = search.Text.Length;

        RecordingCanvas canvas = LayoutAndRender(search, 220f, 28f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawPath"));    // magnifying glass
        Assert.True(canvas.HasCommand("DrawEllipse")); // clear pill button

        // Click trailing clear button (Bounds.Right - 14.5, CenterY)
        var clearPoint = new MacPoint(search.Bounds.Right - 14f, search.Bounds.CenterY);
        search.OnPointerPressed(new MacPointerEventArgs(clearPoint, MacPointerButton.Left));

        Assert.Equal(string.Empty, search.Text);
        Assert.Equal(0, search.CaretIndex);
    }

    [Fact]
    public void MacCardAndGlassPanel_EmitBackdropBlurAppropriately()
    {
        var card = new MacCard("Storage", "Macintosh HD")
        {
            Content = new MacLabel("256 GB Available")
        };

        RecordingCanvas classicCanvas = LayoutAndRender(card, 320f, 140f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.False(classicCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(classicCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Storage");
        Assert.Contains(classicCanvas.Records, r => r.Command == "DrawText" && r.Detail == "256 GB Available");

        RecordingCanvas glassCanvas = LayoutAndRender(card, 320f, 140f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(glassCanvas.HasCommand("DrawBackdropBlur"));

        var glassPanel = new MacGlassPanel("Vibrancy")
        {
            Content = new MacLabel("Always frosted")
        };
        RecordingCanvas panelCanvas = LayoutAndRender(glassPanel, 300f, 120f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.True(panelCanvas.HasCommand("DrawBackdropBlur"));
    }

    [Fact]
    public void ProgressAndCapacityIndicators_RenderDeterminateIndeterminateAndThresholds()
    {
        var bar = new MacProgressBar(value: 60d, maximum: 100d);
        RecordingCanvas detCanvas = LayoutAndRender(bar, 200f, 10f, MacTheme.Light());
        Assert.True(detCanvas.CountCommands("DrawRoundRect") >= 2);

        bar.IsIndeterminate = true;
        bar.OnAnimationTick(0.25);
        RecordingCanvas indetCanvas = LayoutAndRender(bar, 200f, 10f, MacTheme.Light());
        Assert.True(indetCanvas.HasCommand("ClipRoundRect"));
        Assert.Equal(0, indetCanvas.SaveDepth);

        var ring = new MacProgressRing(diameter: 20f, isAnimating: true);
        ring.OnAnimationTick(0.25);
        RecordingCanvas ringCanvas = LayoutAndRender(ring, 24f, 24f, MacTheme.Dark());
        Assert.Equal(12, ringCanvas.CountCommands("DrawLine")); // 12 spokes

        var cap = new MacCapacityIndicator(value: 40d, maximum: 100d, isSegmented: true) { SegmentCount = 10 };
        MacTheme theme = MacTheme.Light();
        Assert.Equal(MacSystemColors.SystemGreen.Resolve(false), cap.ResolveStateColor(theme));

        cap.Value = 75d;
        Assert.Equal(MacSystemColors.SystemYellow.Resolve(false), cap.ResolveStateColor(theme));

        cap.Value = 95d;
        Assert.Equal(MacSystemColors.SystemRed.Resolve(false), cap.ResolveStateColor(theme));

        RecordingCanvas segCapCanvas = LayoutAndRender(cap, 200f, 16f, theme);
        Assert.Equal(10, segCapCanvas.CountCommands("DrawRoundRect"));

        // Inverted battery thresholds: low = red, high = green
        cap.InvertThresholds = true;
        cap.IsSegmented = false;
        cap.Value = 5d;
        Assert.Equal(MacSystemColors.SystemRed.Resolve(false), cap.ResolveStateColor(theme));
        cap.Value = 85d;
        Assert.Equal(MacSystemColors.SystemGreen.Resolve(false), cap.ResolveStateColor(theme));
        RecordingCanvas contCapCanvas = LayoutAndRender(cap, 200f, 16f, theme);
        Assert.True(contCapCanvas.CountCommands("DrawRoundRect") >= 2);
    }

    [Fact]
    public void MacTabView_SwitchesActiveTabVisibilityAndRaisesEvent()
    {
        var page1 = new MacLabel("General Page");
        var page2 = new MacLabel("Network Page");

        var tabView = new MacTabView()
            .AddTab("general", "General", page1)
            .AddTab("network", "Network", page2);

        MacTabItem? selectedTab = null;
        tabView.SelectedTabChanged += t => selectedTab = t;

        Assert.Equal(0, tabView.SelectedIndex);
        Assert.True(page1.IsVisible);
        Assert.False(page2.IsVisible);

        RecordingCanvas firstCanvas = LayoutAndRender(tabView, 360f, 160f, MacTheme.Light());
        Assert.Contains(firstCanvas.Records, r => r.Command == "DrawText" && r.Detail == "General Page");
        Assert.DoesNotContain(firstCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Network Page");

        Assert.True(tabView.SelectTab("network"));
        Assert.Equal(1, tabView.SelectedIndex);
        Assert.Equal("network", selectedTab?.Id);
        Assert.False(page1.IsVisible);
        Assert.True(page2.IsVisible);

        RecordingCanvas secondCanvas = LayoutAndRender(tabView, 360f, 160f, MacTheme.Light());
        Assert.Contains(secondCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Network Page");
    }

    [Fact]
    public void MacListView_SupportsPointerAndKeyboardSelectionAndRendersMetadata()
    {
        var list = new MacListView()
            .AddItem(new MacListItem("a", "Documents", "24 items", "1.2 GB", MacIconGlyph.Folder))
            .AddItem(new MacListItem("b", "Downloads", "12 items", "450 MB", MacIconGlyph.Folder))
            .AddItem(new MacListItem("c", "Projects", "8 items", "3.8 GB", MacIconGlyph.Layers));

        MacListItem? chosen = null;
        list.SelectionChanged += item => chosen = item;

        RecordingCanvas canvas = LayoutAndRender(list, 320f, 180f, MacTheme.Light());
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Documents");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "450 MB");

        // Click second row (effective row height 46 because Subtitle is present; Padding=6)
        list.OnPointerPressed(new MacPointerEventArgs(new MacPoint(100f, 6f + 46f + 20f), MacPointerButton.Left));
        Assert.Equal(1, list.SelectedIndex);
        Assert.Equal("b", chosen?.Id);

        // Keyboard navigation
        list.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Equal(2, list.SelectedIndex);
        list.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.Equal(1, list.SelectedIndex);
        list.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0, list.SelectedIndex);
        list.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(2, list.SelectedIndex);
    }

    [Fact]
    public void MacAlertDialogAndSheet_WorkAsModalOverlaysInsideMacWindowRoot()
    {
        var root = new MacWindowRoot(MacTheme.Dark(MacVisualStyle.LiquidGlass));
        var bgButton = new MacPushButton("Background Action", MacButtonVariant.Primary);
        root.Content = bgButton;

        // 1. AlertDialog overlay
        var alert = new MacAlertDialog(
            title: "Delete Workspace?",
            message: "This cannot be undone.",
            primaryButtonText: "Keep",
            secondaryButtonText: "Cancel",
            destructiveButtonText: "Delete",
            icon: MacIconGlyph.Warning);

        bool destructiveFired = false;
        alert.DestructiveClicked += () => destructiveFired = true;

        root.ShowOverlay(alert);
        Assert.Same(alert, root.ActiveOverlay);

        var alertCanvas = new RecordingCanvas();
        root.RenderToCanvas(alertCanvas, new MacSize(900f, 600f));
        Assert.Equal(0, alertCanvas.SaveDepth);
        Assert.True(alertCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(alertCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Delete Workspace?");

        // Underlying content is isolated from HitTest while modal overlay is open
        MacElement? bgHit = root.HitTest(new MacPoint(5f, 5f));
        Assert.Same(root, bgHit);

        // Clicking destructive button fires callback and auto-dismisses overlay on MacWindowRoot
        alert.DestructiveButton!.Click();
        Assert.True(destructiveFired);
        Assert.Null(root.ActiveOverlay);

        // 2. Sheet overlay + Escape dismiss
        var sheet = new MacSheet("Export Settings", "Choose format")
        {
            Content = new MacLabel("PNG 2x Retina"),
            Footer = new MacPushButton("Done", MacButtonVariant.Primary)
        };
        root.ShowOverlay(sheet);
        Assert.Same(sheet, root.ActiveOverlay);

        var sheetCanvas = new RecordingCanvas();
        root.RenderToCanvas(sheetCanvas, new MacSize(900f, 600f));
        Assert.Equal(0, sheetCanvas.SaveDepth);
        Assert.True(sheetCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(sheetCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Export Settings");

        sheet.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.Null(root.ActiveOverlay);
    }

    [Fact]
    public void MacTooltip_RendersTextShortcutAndBackdropBlur()
    {
        var tooltip = new MacTooltip("Toggle Appearance", shortcut: "\u2318T");
        RecordingCanvas canvas = LayoutAndRender(tooltip, 200f, 30f, MacTheme.Dark(MacVisualStyle.LiquidGlass));

        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Toggle Appearance");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "\u2318T");
    }

    [Fact]
    public void MacScrollBar_SupportsTrackClickThumbDragAndAutoHideAnimation()
    {
        var bar = new MacScrollBar
        {
            ViewportSize = 200f,
            ExtentSize = 1000f,
            AutoHide = true
        };

        float lastOffset = -1f;
        bar.OffsetChanged += v => lastOffset = v;

        Assert.True(bar.CanScroll);
        Assert.Equal(800f, bar.MaxOffset, precision: 2);

        RecordingCanvas canvas = LayoutAndRender(bar, 10f, 200f, MacTheme.Light());
        Assert.True(canvas.HasCommand("DrawRoundRect"));

        // Click near bottom of track jumps offset downward and begins drag
        bar.OnPointerPressed(new MacPointerEventArgs(new MacPoint(5f, 180f), MacPointerButton.Left));
        Assert.True(bar.IsDragging);
        Assert.True(bar.Offset > 400f);
        Assert.Equal(bar.Offset, lastOffset, precision: 2);

        // Dragging back up decreases offset cleanly within bounds
        bar.OnPointerMoved(new MacPointerEventArgs(new MacPoint(5f, 20f), MacPointerButton.Left));
        Assert.True(bar.Offset < 200f);

        bar.OnPointerReleased(new MacPointerEventArgs(new MacPoint(5f, 20f), MacPointerButton.Left));
        Assert.False(bar.IsDragging);

        // Animation tick fades overlay gently after idle delay without errors
        for (int i = 0; i < 60; i++)
            bar.OnAnimationTick(0.05);

        RecordingCanvas fadedCanvas = LayoutAndRender(bar, 10f, 200f, MacTheme.Dark());
        Assert.Equal(0, fadedCanvas.SaveDepth);
    }
}

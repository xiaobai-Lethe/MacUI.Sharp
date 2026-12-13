using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave1;

public sealed class ButtonFamilyTests
{
    private static RecordingCanvas LayoutAndRender(MacElement element, float width = 180f, float height = 40f, MacTheme? theme = null)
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

    // -------------------------------------------------------------------------
    // 1. MacIconButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacIconButton_HandlesPointerKeyboardDisabledAndRendersSafely()
    {
        var btn = new MacIconButton(MacIconGlyph.Settings, ControlSize.Regular, isCircular: true, showBackground: true, tooltipText: "Preferences");
        int clicks = 0;
        btn.Clicked += () => clicks++;

        RecordingCanvas glassCanvas = LayoutAndRender(btn, 36f, 36f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(glassCanvas.HasCommand("DrawPath"));
        Assert.True(glassCanvas.HasCommand("DrawBackdropBlur"));

        MacPoint center = btn.Bounds.Center;
        btn.OnPointerPressed(new MacPointerEventArgs(center, MacPointerButton.Left));
        btn.OnPointerReleased(new MacPointerEventArgs(center, MacPointerButton.Left));
        Assert.Equal(1, clicks);

        btn.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        btn.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(3, clicks);

        btn.IsEnabled = false;
        btn.Click();
        Assert.Equal(3, clicks);

        // Squircle non-background mode
        btn.IsEnabled = true;
        btn.IsCircular = false;
        btn.ShowBackground = false;
        RecordingCanvas flatCanvas = LayoutAndRender(btn, 32f, 32f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.True(flatCanvas.HasCommand("DrawPath"));
    }

    // -------------------------------------------------------------------------
    // 2. MacBackButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacBackButton_RendersChevronAndOptionalLabelAndFiresClicked()
    {
        var iconOnly = new MacBackButton();
        int backClicks = 0;
        iconOnly.Clicked += () => backClicks++;

        RecordingCanvas iconCanvas = LayoutAndRender(iconOnly, 32f, 32f, MacTheme.Light());
        Assert.True(iconCanvas.HasCommand("DrawPath"));

        var labeled = new MacBackButton("Settings", ControlSize.Regular) { ShowBackground = true };
        labeled.Clicked += () => backClicks++;

        RecordingCanvas labelCanvas = LayoutAndRender(labeled, 120f, 32f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(labelCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(labelCanvas.HasCommand("DrawPath"));
        Assert.Contains(labelCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Settings");

        labeled.OnPointerPressed(new MacPointerEventArgs(labeled.Bounds.Center, MacPointerButton.Left));
        labeled.OnPointerReleased(new MacPointerEventArgs(labeled.Bounds.Center, MacPointerButton.Left));
        labeled.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(2, backClicks);
    }

    // -------------------------------------------------------------------------
    // 3. MacHelpButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacHelpButton_RendersCircularBezelQuestionMarkAndRespondsToInput()
    {
        var help = new MacHelpButton(ControlSize.Regular);
        int clicks = 0;
        help.Clicked += () => clicks++;

        RecordingCanvas classicCanvas = LayoutAndRender(help, 28f, 28f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.True(classicCanvas.HasCommand("DrawEllipse"));
        Assert.Contains(classicCanvas.Records, r => r.Command == "DrawText" && r.Detail == "?");

        RecordingCanvas glassCanvas = LayoutAndRender(help, 28f, 28f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(glassCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(glassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "?");

        help.OnPointerPressed(new MacPointerEventArgs(help.Bounds.Center, MacPointerButton.Left));
        help.OnPointerReleased(new MacPointerEventArgs(help.Bounds.Center, MacPointerButton.Left));
        help.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.Equal(2, clicks);
    }

    // -------------------------------------------------------------------------
    // 4. MacDisclosureButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDisclosureButton_TogglesAnimatesSpringRotationAndSupportsKeyboard()
    {
        var disclosure = new MacDisclosureButton(isExpanded: false, showCircularBezel: false);
        var history = new List<bool>();
        disclosure.ExpandedChanged += v => history.Add(v);

        Assert.False(disclosure.IsExpanded);
        Assert.Equal(0.0, disclosure.RotationProgress, precision: 3);

        RecordingCanvas triangleCanvas = LayoutAndRender(disclosure, 24f, 24f, MacTheme.Light());
        Assert.True(triangleCanvas.HasCommand("Rotate"));
        Assert.True(triangleCanvas.HasCommand("DrawPath"));

        // Pointer click expands
        disclosure.OnPointerPressed(new MacPointerEventArgs(disclosure.Bounds.Center, MacPointerButton.Left));
        disclosure.OnPointerReleased(new MacPointerEventArgs(disclosure.Bounds.Center, MacPointerButton.Left));
        Assert.True(disclosure.IsExpanded);
        Assert.Equal(new[] { true }, history);

        for (int i = 0; i < 180; i++)
            disclosure.OnAnimationTick(1.0 / 60.0);
        Assert.InRange(disclosure.RotationProgress, 0.99, 1.01);

        // Keyboard Left collapses, Right expands, SnapAnimation jumps
        disclosure.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.False(disclosure.IsExpanded);
        disclosure.SnapAnimation();
        Assert.Equal(0.0, disclosure.RotationProgress, precision: 4);

        disclosure.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.True(disclosure.IsExpanded);

        // Circular bezel mode
        disclosure.ShowCircularBezel = true;
        RecordingCanvas circularCanvas = LayoutAndRender(disclosure, 28f, 28f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(circularCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(circularCanvas.HasCommand("Rotate"));
    }

    // -------------------------------------------------------------------------
    // 5. MacToggleButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacToggleButton_TogglesCheckedStateByPointerAndKeyboard()
    {
        var toggle = new MacToggleButton("Bold", MacIconGlyph.Sparkles, isChecked: false);
        var observed = new List<bool>();
        toggle.CheckedChanged += v => observed.Add(v);

        RecordingCanvas uncheckedCanvas = LayoutAndRender(toggle, 110f, 30f, MacTheme.Light());
        Assert.Contains(uncheckedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Bold");

        toggle.OnPointerPressed(new MacPointerEventArgs(toggle.Bounds.Center, MacPointerButton.Left));
        toggle.OnPointerReleased(new MacPointerEventArgs(toggle.Bounds.Center, MacPointerButton.Left));
        Assert.True(toggle.IsChecked);

        RecordingCanvas checkedCanvas = LayoutAndRender(toggle, 110f, 30f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(checkedCanvas.HasCommand("DrawRoundRect"));

        toggle.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.False(toggle.IsChecked);
        Assert.Equal(new[] { true, false }, observed);
    }

    // -------------------------------------------------------------------------
    // 6. MacToggleButtonGroup
    // -------------------------------------------------------------------------

    [Fact]
    public void MacToggleButtonGroup_SupportsSingleAndMultiSelectionPointerAndKeyboard()
    {
        var group = new MacToggleButtonGroup(allowMultipleSelection: false)
            .AddOption("left", "Left")
            .AddOption("center", "Center")
            .AddOption("right", "Right");

        group.SelectedId = "left";
        IReadOnlyList<string>? lastSelection = null;
        group.SelectionChanged += sel => lastSelection = sel;

        RecordingCanvas canvas = LayoutAndRender(group, 240f, 30f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Left");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Center");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Right");

        // Click rightmost option ("right")
        MacPoint rightPt = new(215f, 15f);
        group.OnPointerPressed(new MacPointerEventArgs(rightPt, MacPointerButton.Left));
        group.OnPointerReleased(new MacPointerEventArgs(rightPt, MacPointerButton.Left));
        Assert.Equal("right", group.SelectedId);
        Assert.NotNull(lastSelection);
        Assert.Equal(new[] { "right" }, lastSelection);

        // Keyboard Left moves selection to center
        group.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal("center", group.SelectedId);

        // Enable multi-selection and toggle left on alongside center
        group.AllowMultipleSelection = true;
        group.ToggleOption("left");
        Assert.Equal(new[] { "left", "center" }, group.SelectedIds);

        // Switching back to single-selection trims down to first selected
        group.AllowMultipleSelection = false;
        Assert.Single(group.SelectedIds);
        Assert.Equal("left", group.SelectedId);
    }

    // -------------------------------------------------------------------------
    // 7. MacRepeatButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacRepeatButton_FiresImmediatelyAndRepeatsWhileHeld()
    {
        var repeat = new MacRepeatButton("Hold +", MacIconGlyph.Plus, initialDelayMs: 200, repeatIntervalMs: 50);
        int clicks = 0;
        repeat.Clicked += () => clicks++;

        RecordingCanvas canvas = LayoutAndRender(repeat, 120f, 30f, MacTheme.Light());
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Hold +");

        MacPoint center = repeat.Bounds.Center;
        repeat.OnPointerPressed(new MacPointerEventArgs(center, MacPointerButton.Left));
        Assert.Equal(1, clicks); // immediate click on press
        Assert.True(repeat.IsRepeating);

        // 150ms < 200ms initial delay => no repeat yet
        repeat.OnAnimationTick(0.15);
        Assert.Equal(1, clicks);

        // +150ms => total 300ms => initial delay (200ms) + 2 intervals (50ms * 2) => +3 clicks (total 4)
        repeat.OnAnimationTick(0.15);
        Assert.Equal(4, clicks);

        // Moving pointer outside pauses repeats
        repeat.OnPointerMoved(new MacPointerEventArgs(new MacPoint(500f, 500f), MacPointerButton.Left));
        repeat.OnAnimationTick(0.20);
        Assert.Equal(4, clicks);

        // Releasing stops repeat loop
        repeat.OnPointerReleased(new MacPointerEventArgs(center, MacPointerButton.Left));
        Assert.False(repeat.IsRepeating);
        repeat.OnAnimationTick(0.50);
        Assert.Equal(4, clicks);

        // Keyboard activation fires once
        repeat.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(5, clicks);
    }

    // -------------------------------------------------------------------------
    // 8. MacSplitButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSplitButton_SeparatesPrimaryAndDropDownZonesAndHandlesKeyboard()
    {
        var split = new MacSplitButton("Build", MacIconGlyph.Sparkles, MacButtonVariant.Primary);
        int primaryClicks = 0;
        int dropClicks = 0;
        split.PrimaryClicked += () => primaryClicks++;
        split.DropDownClicked += () => dropClicks++;

        RecordingCanvas canvas = LayoutAndRender(split, 140f, 30f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Build");
        Assert.True(canvas.HasCommand("DrawLine")); // zone hairline divider

        MacPoint primaryPt = split.GetPrimaryZoneBounds().Center;
        MacPoint dropPt = split.GetDropDownZoneBounds().Center;

        split.OnPointerPressed(new MacPointerEventArgs(primaryPt, MacPointerButton.Left));
        split.OnPointerReleased(new MacPointerEventArgs(primaryPt, MacPointerButton.Left));
        Assert.Equal(1, primaryClicks);
        Assert.Equal(0, dropClicks);

        split.OnPointerPressed(new MacPointerEventArgs(dropPt, MacPointerButton.Left));
        split.OnPointerReleased(new MacPointerEventArgs(dropPt, MacPointerButton.Left));
        Assert.Equal(1, primaryClicks);
        Assert.Equal(1, dropClicks);
        Assert.True(split.IsDropDownOpen);

        // Escape closes open dropdown state; Enter triggers primary; Down triggers dropdown
        split.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.False(split.IsDropDownOpen);
        split.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(2, primaryClicks);
        split.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Equal(2, dropClicks);
        Assert.True(split.IsDropDownOpen);
    }

    // -------------------------------------------------------------------------
    // 9. MacDropDownButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDropDownButton_TogglesOpenStateAndRendersChevron()
    {
        var drop = new MacDropDownButton("Export", MacIconGlyph.Layers, ControlSize.Regular, showChevron: true);
        int clicks = 0;
        var openEvents = new List<bool>();
        drop.Clicked += () => clicks++;
        drop.OpenChanged += open => openEvents.Add(open);

        RecordingCanvas canvas = LayoutAndRender(drop, 140f, 30f, MacTheme.Light());
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Export");
        Assert.True(canvas.HasCommand("DrawPath")); // icon + chevron

        drop.OnPointerPressed(new MacPointerEventArgs(drop.Bounds.Center, MacPointerButton.Left));
        drop.OnPointerReleased(new MacPointerEventArgs(drop.Bounds.Center, MacPointerButton.Left));
        Assert.True(drop.IsOpen);
        Assert.Equal(1, clicks);

        drop.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.False(drop.IsOpen);
        Assert.Equal(new[] { true, false }, openEvents);
    }

    // -------------------------------------------------------------------------
    // 10. MacHyperlinkButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacHyperlinkButton_NavigatesMarksVisitedAndDrawsHoverUnderline()
    {
        var link = new MacHyperlinkButton("Apple HIG", "https://developer.apple.com/design/", showUnderlineOnHover: true);
        string? navigatedUri = null;
        link.Navigated += uri => navigatedUri = uri;

        // Unhovered: no underline line
        RecordingCanvas idleCanvas = LayoutAndRender(link, 160f, 26f, MacTheme.Light());
        Assert.Contains(idleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Apple HIG");
        Assert.Equal(0, idleCanvas.CountCommands("DrawLine"));

        // Hovered via PointerRouter: draws underline
        var router = new PointerRouter();
        router.RouteMove(link, new MacPointerEventArgs(link.Bounds.Center));
        Assert.True(link.IsHovered);
        var hoverCanvas = new RecordingCanvas();
        link.Render(hoverCanvas);
        Assert.Equal(0, hoverCanvas.SaveDepth);
        Assert.Equal(1, hoverCanvas.CountCommands("DrawLine"));

        // Click fires Navigated and marks visited
        router.RoutePress(link, new MacPointerEventArgs(link.Bounds.Center, MacPointerButton.Left));
        router.RouteRelease(link, new MacPointerEventArgs(link.Bounds.Center, MacPointerButton.Left));
        Assert.True(link.IsVisited);
        Assert.Equal("https://developer.apple.com/design/", navigatedUri);
    }

    // -------------------------------------------------------------------------
    // 11. MacFloatButton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacFloatButton_RendersGlassOrAccentPillWithBadgeAndRespondsToClick()
    {
        var fab = new MacFloatButton(MacIconGlyph.Plus, label: "Compose", diameter: 44f, useAccent: false)
        {
            BadgeText = "5"
        };
        int clicks = 0;
        fab.Clicked += () => clicks++;

        RecordingCanvas glassCanvas = LayoutAndRender(fab, 150f, 44f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(glassCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(glassCanvas.CountCommands("DrawShadow") >= 2);
        Assert.Contains(glassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Compose");
        Assert.Contains(glassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "5");

        fab.UseAccent = true;
        RecordingCanvas accentCanvas = LayoutAndRender(fab, 150f, 44f, MacTheme.Dark());
        Assert.True(accentCanvas.HasCommand("DrawRoundRect"));

        fab.OnPointerPressed(new MacPointerEventArgs(fab.Bounds.Center, MacPointerButton.Left));
        fab.OnPointerReleased(new MacPointerEventArgs(fab.Bounds.Center, MacPointerButton.Left));
        fab.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.Equal(2, clicks);
    }

    // -------------------------------------------------------------------------
    // 12. MacStepper
    // -------------------------------------------------------------------------

    [Fact]
    public void MacStepper_IncrementsDecrementsWrapsRepeatsAndRespondsToWheelAndKeys()
    {
        var stepper = new MacStepper(value: 5.0, minimum: 0.0, maximum: 10.0, step: 2.0);
        double lastValue = -1.0;
        stepper.ValueChanged += v => lastValue = v;

        RecordingCanvas canvas = LayoutAndRender(stepper, 20f, 30f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.True(canvas.HasCommand("DrawLine")); // midpoint divider
        Assert.True(canvas.CountCommands("DrawPath") >= 2); // up + down chevrons

        // Click top half increments (+2 -> 7)
        MacPoint topPt = new(stepper.Bounds.CenterX, stepper.Bounds.Top + 4f);
        stepper.OnPointerPressed(new MacPointerEventArgs(topPt, MacPointerButton.Left));
        Assert.Equal(7.0, stepper.Value, precision: 3);
        Assert.Equal(7.0, lastValue, precision: 3);

        // Hold repeat past 400ms initial delay + 80ms interval => increments again to 9 then clamps to 10
        stepper.OnAnimationTick(0.50);
        Assert.Equal(10.0, stepper.Value, precision: 3);
        stepper.OnPointerReleased(new MacPointerEventArgs(topPt, MacPointerButton.Left));

        // Click bottom half decrements (-2 -> 8)
        MacPoint bottomPt = new(stepper.Bounds.CenterX, stepper.Bounds.Bottom - 4f);
        stepper.OnPointerPressed(new MacPointerEventArgs(bottomPt, MacPointerButton.Left));
        stepper.OnPointerReleased(new MacPointerEventArgs(bottomPt, MacPointerButton.Left));
        Assert.Equal(8.0, stepper.Value, precision: 3);

        // WrapAround: decrement at min wraps to max, increment at max wraps to min
        stepper.WrapAround = true;
        stepper.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0.0, stepper.Value, precision: 3);
        stepper.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Equal(10.0, stepper.Value, precision: 3);
        stepper.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.Equal(0.0, stepper.Value, precision: 3);

        // Scroll wheel up increments
        stepper.OnScrollWheel(new MacScrollEventArgs(stepper.Bounds.Center, deltaX: 0f, deltaY: 1f));
        Assert.Equal(2.0, stepper.Value, precision: 3);
    }
}

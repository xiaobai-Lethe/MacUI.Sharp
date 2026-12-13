using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave2;

public sealed class NotificationsAndDrawerTests
{
    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 960f,
        float height = 640f,
        MacTheme? theme = null)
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

    private static void StepTicks(MacElement element, int count, double dt = 1.0 / 60.0)
    {
        for (int i = 0; i < count; i++)
            element.OnAnimationTick(dt);
    }

    // -------------------------------------------------------------------------
    // 1. MacToastManager
    // -------------------------------------------------------------------------

    [Fact]
    public void MacToastManager_ShowQueueMaxVisibleAndAutoExpire_WorkDeterministically()
    {
        var manager = new MacToastManager
        {
            MaxVisible = 2,
            TopOffset = 16f,
            Spacing = 8f
        };

        var dismissedIds = new List<string>();
        manager.ToastDismissed += item => dismissedIds.Add(item.Id);

        MacToastItem first = manager.Show("Sync started", MacAlertSeverity.Info, durationSeconds: 2.0);
        MacToastItem second = manager.Success("Saved workspace", durationSeconds: 1.0);
        Assert.Equal(2, manager.Items.Count);
        Assert.False(first.IsDismissing);
        Assert.False(second.IsDismissing);

        // Adding a 3rd toast exceeds MaxVisible == 2 -> oldest active toast begins dismissing immediately
        MacToastItem third = manager.Warning("Low disk space", durationSeconds: 1.5);
        Assert.True(first.IsDismissing);
        Assert.False(second.IsDismissing);
        Assert.False(third.IsDismissing);
        Assert.Contains(first.Id, dismissedIds);

        // Step spring animations to enter active toasts & settle dismissing first toast
        StepTicks(manager, 60); // 1.0 second elapsed
        Assert.DoesNotContain(first, manager.Items);
        Assert.True(second.IsDismissing || !manager.Items.Contains(second));
        Assert.InRange(third.EnterProgress.Value, 0.85, 1.15);

        // Render active warning toast and verify capsule chrome + balanced SaveDepth
        RecordingCanvas canvas = LayoutAndRender(manager, 800f, 600f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.True(canvas.HasCommand("DrawShadow"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Low disk space");

        // Advance time past third toast's remaining lifetime + spring exit settle
        StepTicks(manager, 150);
        Assert.Empty(manager.Items);
        Assert.Equal(3, dismissedIds.Count);
    }

    [Fact]
    public void MacToastManager_AllSeveritiesRenderAndSupportPassThroughHitTestAndClickDismiss()
    {
        var manager = new MacToastManager { MaxVisible = 4 };
        MacToastItem info = manager.Show("Info pill", MacAlertSeverity.Info, durationSeconds: 10.0);
        MacToastItem success = manager.Success("Success pill", durationSeconds: 10.0);
        MacToastItem warning = manager.Warning("Warning pill", durationSeconds: 10.0);
        MacToastItem error = manager.Error("Error pill", durationSeconds: 10.0);

        StepTicks(manager, 45);
        RecordingCanvas canvas = LayoutAndRender(manager, 800f, 600f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Info pill");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Success pill");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Warning pill");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Error pill");
        Assert.True(canvas.HasCommand("DrawEllipse"));
        Assert.True(canvas.HasCommand("DrawPath"));

        // Pass-through HitTest outside capsules returns null so underlying UI remains clickable
        Assert.Null(manager.HitTest(new MacPoint(10f, 580f)));

        // Topmost newest capsule sits at top-center (X=400, Y=16..52)
        MacPoint topPillCenter = new(400f, 34f);
        Assert.Same(manager, manager.HitTest(topPillCenter));

        // Hovering pauses auto-expire countdown for the hovered toast
        manager.OnPointerMoved(new MacPointerEventArgs(topPillCenter));
        double beforeHoverTick = error.RemainingSeconds;
        manager.OnAnimationTick(0.5);
        Assert.Equal(beforeHoverTick, error.RemainingSeconds, precision: 3);

        // Clicking the capsule initiates dismissal
        manager.OnPointerPressed(new MacPointerEventArgs(topPillCenter, MacPointerButton.Left));
        manager.OnPointerReleased(new MacPointerEventArgs(topPillCenter, MacPointerButton.Left));
        Assert.True(error.IsDismissing);

        // Explicit Dismiss(id) and Clear()
        Assert.True(manager.Dismiss(warning.Id));
        Assert.True(warning.IsDismissing);
        Assert.False(manager.Dismiss("non-existent-id"));

        manager.Clear();
        Assert.Empty(manager.Items);
        Assert.True(info.IsDismissing || !manager.Items.Contains(info));
        Assert.True(success.IsDismissing || !manager.Items.Contains(success));
    }

    // -------------------------------------------------------------------------
    // 2. MacNotificationCenter
    // -------------------------------------------------------------------------

    [Fact]
    public void MacNotificationCenter_ShowSpringSlideActionAndDismiss_WorkEndToEnd()
    {
        var center = new MacNotificationCenter
        {
            CardWidth = 340f,
            TopOffset = 14f,
            RightOffset = 14f,
            MaxVisible = 3
        };

        int actionInvoked = 0;
        int itemDismissCallback = 0;
        var dismissedList = new List<string>();
        center.NotificationDismissed += n => dismissedList.Add(n.Id);

        var custom = new MacNotificationItem(
            title: "Build Succeeded",
            message: "MacUI.Sharp compiled cleanly across all 5 target frameworks.",
            severity: MacAlertSeverity.Success,
            appName: "Xcode",
            timestampText: "now",
            actionText: "Open Logs",
            onAction: () => actionInvoked++,
            onDismiss: () => itemDismissCallback++,
            durationSeconds: 4.0);

        center.Show(custom);
        Assert.Single(center.Items);
        Assert.Equal(0.0, custom.SlideProgress.Value, precision: 3);

        // Step spring slide-in animation
        StepTicks(center, 60); // 1.0s
        Assert.InRange(custom.SlideProgress.Value, 0.90, 1.05);

        RecordingCanvas canvas = LayoutAndRender(center, 960f, 640f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.True(canvas.HasCommand("DrawShadow"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Xcode");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Build Succeeded");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Open Logs");

        // Pass-through HitTest outside top-right notification card returns null
        Assert.Null(center.HitTest(new MacPoint(40f, 500f)));

        // Find rendered Action button bounds from RecordingCanvas and click it
        DrawRecord actionRecord = canvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Open Logs");
        MacPoint actionPt = actionRecord.Bounds.Center;
        Assert.Same(center, center.HitTest(actionPt));

        center.OnPointerMoved(new MacPointerEventArgs(actionPt));
        center.OnPointerPressed(new MacPointerEventArgs(actionPt, MacPointerButton.Left));
        center.OnPointerReleased(new MacPointerEventArgs(actionPt, MacPointerButton.Left));

        Assert.Equal(1, actionInvoked);
        Assert.Equal(1, itemDismissCallback);
        Assert.True(custom.IsDismissing);
        Assert.Contains(custom.Id, dismissedList);

        // Step spring exit to completion
        StepTicks(center, 90);
        Assert.Empty(center.Items);
    }

    [Fact]
    public void MacNotificationCenter_HoverClosePillAutoExpireOverflowAndClear_BehaveAccurately()
    {
        var center = new MacNotificationCenter { MaxVisible = 2 };

        MacNotificationItem n1 = center.Show("First", "First message", MacAlertSeverity.Info, durationSeconds: 2.0);
        MacNotificationItem n2 = center.Show("Second", "Second message", MacAlertSeverity.Warning, durationSeconds: 2.0);
        MacNotificationItem n3 = center.Show("Third", "Third message", MacAlertSeverity.Error, durationSeconds: 2.0);

        // Overflow trims oldest (n1)
        Assert.True(n1.IsDismissing);
        Assert.False(n2.IsDismissing);
        Assert.False(n3.IsDismissing);

        StepTicks(center, 60);
        RecordingCanvas beforeHover = LayoutAndRender(center, 960f, 640f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(beforeHover.Records, r => r.Command == "DrawText" && r.Detail == "Third");

        // Hover inside newest card (top-right: X = 960 - 14 - 340 = 606..946, Y = 14..)
        MacPoint cardPt = new(780f, 45f);
        center.OnPointerMoved(new MacPointerEventArgs(cardPt));
        RecordingCanvas hoveredCanvas = LayoutAndRender(center, 960f, 640f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(hoveredCanvas.CountCommands("DrawEllipse") > beforeHover.CountCommands("DrawEllipse"));

        // Click top-left overlapping close pill of the hovered card (centered around cardLeft - 7 + 11, cardTop - 7 + 11)
        MacPoint closePillCenter = new(606f - 7f + 11f, 14f - 7f + 11f);
        center.OnPointerMoved(new MacPointerEventArgs(closePillCenter));
        center.OnPointerPressed(new MacPointerEventArgs(closePillCenter, MacPointerButton.Left));
        center.OnPointerReleased(new MacPointerEventArgs(closePillCenter, MacPointerButton.Left));
        Assert.True(n3.IsDismissing);

        // Clear removes all remaining notifications cleanly
        center.Clear();
        Assert.Empty(center.Items);
    }

    // -------------------------------------------------------------------------
    // 3. MacDrawer
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(MacDrawerPlacement.Right)]
    [InlineData(MacDrawerPlacement.Left)]
    [InlineData(MacDrawerPlacement.Top)]
    [InlineData(MacDrawerPlacement.Bottom)]
    public void MacDrawer_AllFourPlacements_AnimateOpenRenderAndCloseSafely(MacDrawerPlacement placement)
    {
        var contentLabel = new MacLabel("Inspector Body");
        var footerButton = new MacPushButton("Apply", MacButtonVariant.Primary);
        var drawer = new MacDrawer("Inspector", "Configure visual properties", placement)
        {
            DrawerSize = 320f,
            Content = contentLabel,
            Footer = footerButton
        };

        var openHistory = new List<bool>();
        drawer.OpenChanged += open => openHistory.Add(open);

        Assert.False(drawer.IsOpen);
        Assert.Equal(0.0, drawer.SlideProgress.Value, precision: 3);

        // Closed drawer draws no visual primitives (only balanced Save/ClipRect/Restore) and does not intercept pointer hits
        RecordingCanvas closedCanvas = LayoutAndRender(drawer, 900f, 600f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.False(closedCanvas.HasCommand("DrawBackdropBlur"));
        Assert.False(closedCanvas.HasCommand("DrawRect"));
        Assert.False(closedCanvas.HasCommand("DrawShadow"));
        Assert.False(closedCanvas.HasCommand("DrawText"));
        Assert.Null(drawer.HitTest(new MacPoint(450f, 300f)));

        // Open triggers spring animation toward 1.0
        drawer.Open();
        Assert.True(drawer.IsOpen);
        Assert.Equal(new[] { true }, openHistory);

        StepTicks(drawer, 90); // 1.5s -> settled open
        Assert.InRange(drawer.SlideProgress.Value, 0.98, 1.02);

        RecordingCanvas openCanvas = LayoutAndRender(drawer, 900f, 600f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(openCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(openCanvas.HasCommand("DrawShadow"));
        Assert.True(openCanvas.HasCommand("ClipRoundRect"));
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Inspector");
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Configure visual properties");
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Inspector Body");
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Apply");

        // Verify panel anchored on the expected edge
        DrawRecord blurRec = openCanvas.Records.First(r => r.Command == "DrawBackdropBlur");
        switch (placement)
        {
            case MacDrawerPlacement.Right:
                Assert.InRange(blurRec.Bounds.Right, 898f, 902f);
                Assert.InRange(blurRec.Bounds.Width, 318f, 322f);
                break;
            case MacDrawerPlacement.Left:
                Assert.InRange(blurRec.Bounds.Left, -2f, 2f);
                Assert.InRange(blurRec.Bounds.Width, 318f, 322f);
                break;
            case MacDrawerPlacement.Top:
                Assert.InRange(blurRec.Bounds.Top, -2f, 2f);
                Assert.InRange(blurRec.Bounds.Height, 318f, 322f);
                break;
            case MacDrawerPlacement.Bottom:
                Assert.InRange(blurRec.Bounds.Bottom, 598f, 602f);
                Assert.InRange(blurRec.Bounds.Height, 318f, 322f);
                break;
        }

        // Close animates spring back to 0.0
        drawer.Close();
        Assert.False(drawer.IsOpen);
        Assert.Equal(new[] { true, false }, openHistory);
        StepTicks(drawer, 90);
        Assert.InRange(drawer.SlideProgress.Value, -0.02, 0.02);
    }

    [Fact]
    public void MacDrawer_SupportsBackdropClickEscapeAndCloseButtonDismissal()
    {
        var drawer = new MacDrawer("Settings", placement: MacDrawerPlacement.Right)
        {
            DrawerSize = 300f,
            ShowBackdrop = true,
            CloseOnBackdropClick = true
        };

        drawer.Open();
        StepTicks(drawer, 90);
        LayoutAndRender(drawer, 900f, 600f, MacTheme.Dark());

        // Clicking on backdrop (left side, outside 600..900 right drawer) dismisses drawer
        var backdropClick = new MacPointerEventArgs(new MacPoint(150f, 300f), MacPointerButton.Left);
        drawer.OnPointerPressed(backdropClick);
        Assert.True(backdropClick.Handled);
        Assert.False(drawer.IsOpen);

        // When CloseOnBackdropClick is false, backdrop click still blocks underlying UI but does not close
        drawer.CloseOnBackdropClick = false;
        drawer.Open();
        StepTicks(drawer, 90);
        LayoutAndRender(drawer, 900f, 600f, MacTheme.Dark());

        var blockedClick = new MacPointerEventArgs(new MacPoint(150f, 300f), MacPointerButton.Left);
        drawer.OnPointerPressed(blockedClick);
        Assert.True(blockedClick.Handled);
        Assert.True(drawer.IsOpen);

        // Escape key dismisses drawer
        var esc = new MacKeyEventArgs(MacKey.Escape);
        drawer.OnKeyDown(esc);
        Assert.True(esc.Handled);
        Assert.False(drawer.IsOpen);
    }

    // -------------------------------------------------------------------------
    // 4. MacTourOverlay
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTourOverlay_StartNextPreviousFinishSkipAndSpotlightCutout_WorkEndToEnd()
    {
        var tour = new MacTourOverlay
        {
            SpotlightPadding = 6f,
            SpotlightCornerRadius = 10f
        };

        var stepEvents = new List<int>();
        int completedCount = 0;
        int skippedCount = 0;
        tour.StepChanged += idx => stepEvents.Add(idx);
        tour.Completed += () => completedCount++;
        tour.Skipped += () => skippedCount++;

        var steps = new[]
        {
            new MacTourStep("Sidebar Navigation", "Browse workspaces and smart filters here.", new MacRect(20f, 80f, 180f, 220f), MacPopupPlacement.RightStart),
            new MacTourStep("Quick Search", "Press Cmd+K at any time to jump anywhere.", new MacRect(320f, 140f, 240f, 40f), MacPopupPlacement.BottomCenter),
            new MacTourStep("Publish Changes", "Deploy builds with a single click.", new MacRect(720f, 20f, 120f, 34f), MacPopupPlacement.BottomEnd)
        };

        // Inactive tour renders nothing
        RecordingCanvas idleCanvas = LayoutAndRender(tour, 960f, 640f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Empty(idleCanvas.Records);
        Assert.False(tour.IsActive);

        // Start walkthrough at step 0
        tour.Start(steps);
        Assert.True(tour.IsActive);
        Assert.Equal(0, tour.CurrentStepIndex);
        Assert.Equal("Sidebar Navigation", tour.CurrentStep?.Title);
        Assert.False(tour.BackButton.IsVisible);
        Assert.True(tour.NextButton.IsVisible);
        Assert.Equal("Next", tour.NextButton.Text);
        Assert.Equal(new[] { 0 }, stepEvents);

        // Verify 4-rect spotlight scrim cutout leaves target interior unobstructed
        RecordingCanvas step0Canvas = LayoutAndRender(tour, 960f, 640f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(step0Canvas.HasCommand("DrawBackdropBlur"));
        Assert.True(step0Canvas.HasCommand("DrawShadow"));
        Assert.Contains(step0Canvas.Records, r => r.Command == "DrawText" && r.Detail == "1 / 3");
        Assert.Contains(step0Canvas.Records, r => r.Command == "DrawText" && r.Detail == "Sidebar Navigation");

        // All 4 scrim bands must be drawn via DrawRect and NONE may cover the cutout center
        var scrimRects = step0Canvas.Records.Where(r => r.Command == "DrawRect").ToList();
        Assert.Equal(4, scrimRects.Count);
        MacPoint spotlightCenter = steps[0].TargetBounds.Center;
        foreach (DrawRecord scrim in scrimRects)
        {
            Assert.False(scrim.Bounds.Contains(spotlightCenter), $"Scrim band {scrim.Bounds} must not cover spotlight center {spotlightCenter}.");
        }

        // Advance to step 1 (via Next and verify Back button appears)
        tour.Next();
        Assert.Equal(1, tour.CurrentStepIndex);
        Assert.True(tour.BackButton.IsVisible);
        Assert.Equal("Next", tour.NextButton.Text);

        // Step spotlight spring animation & pulse phase
        StepTicks(tour, 60);
        RecordingCanvas step1Canvas = LayoutAndRender(tour, 960f, 640f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(step1Canvas.Records, r => r.Command == "DrawText" && r.Detail == "2 / 3");
        Assert.Contains(step1Canvas.Records, r => r.Command == "DrawText" && r.Detail == "Quick Search");

        // Keyboard Left moves back to step 0; Right moves forward to step 1; Enter moves to final step 2
        tour.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(0, tour.CurrentStepIndex);
        tour.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(1, tour.CurrentStepIndex);
        tour.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(2, tour.CurrentStepIndex);
        Assert.Equal("Done", tour.NextButton.Text);

        // Next on final step completes the tour
        tour.Next();
        Assert.False(tour.IsActive);
        Assert.Equal(-1, tour.CurrentStepIndex);
        Assert.Equal(1, completedCount);
        Assert.Equal(0, skippedCount);

        // Restart and test Escape -> Skip
        tour.Start(steps);
        Assert.True(tour.IsActive);
        var escArgs = new MacKeyEventArgs(MacKey.Escape);
        tour.OnKeyDown(escArgs);
        Assert.True(escArgs.Handled);
        Assert.False(tour.IsActive);
        Assert.Equal(1, skippedCount);
    }
}

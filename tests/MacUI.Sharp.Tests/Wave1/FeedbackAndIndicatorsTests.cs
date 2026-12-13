using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave1;

public sealed class FeedbackAndIndicatorsTests
{
    private static RecordingCanvas LayoutAndRender(MacElement element, float width = 360f, float height = 120f, MacTheme? theme = null)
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
    // 1. MacBadge
    // -------------------------------------------------------------------------

    [Fact]
    public void MacBadge_HandlesTextCountOverflowDotAndWrappedContent()
    {
        var countBadge = new MacBadge(120, MacBadgeVariant.Danger) { OverflowCount = 99 };
        Assert.True(countBadge.IsBadgeVisible);
        Assert.Equal("99+", countBadge.DisplayText);

        RecordingCanvas overflowCanvas = LayoutAndRender(countBadge, 80f, 30f, MacTheme.Light());
        Assert.Contains(overflowCanvas.Records, r => r.Command == "DrawText" && r.Detail == "99+");

        // Zero hides unless ShowZero is true
        countBadge.Count = 0;
        Assert.False(countBadge.IsBadgeVisible);
        countBadge.ShowZero = true;
        Assert.True(countBadge.IsBadgeVisible);
        Assert.Equal("0", countBadge.DisplayText);

        // Dot mode draws ellipse
        var dotBadge = new MacBadge { Variant = MacBadgeVariant.Dot };
        RecordingCanvas dotCanvas = LayoutAndRender(dotBadge, 24f, 24f, MacTheme.Dark());
        Assert.True(dotCanvas.HasCommand("DrawEllipse"));

        // Wrapped content overlays badge on top of child
        var wrapped = new MacBadge("NEW", MacBadgeVariant.Accent)
        {
            Content = new MacPushButton("Inbox", MacButtonVariant.Secondary)
        };
        RecordingCanvas wrappedCanvas = LayoutAndRender(wrapped, 120f, 36f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(wrappedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Inbox");
        Assert.Contains(wrappedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "NEW");
    }

    // -------------------------------------------------------------------------
    // 2. MacAvatar
    // -------------------------------------------------------------------------

    [Fact]
    public void MacAvatar_DerivesInitialsDeterministicColorsStatusAndPhotoRendering()
    {
        var avatar = new MacAvatar("Ada Lovelace", size: 40f, status: MacAvatarStatus.Online);
        Assert.Equal("AL", avatar.ResolvedInitials);

        MacTheme light = MacTheme.Light();
        Assert.Equal(avatar.ResolveBackdropColor(light), new MacAvatar("Ada Lovelace").ResolveBackdropColor(light));

        RecordingCanvas monogramCanvas = LayoutAndRender(avatar, 48f, 48f, light);
        Assert.Contains(monogramCanvas.Records, r => r.Command == "DrawText" && r.Detail == "AL");
        Assert.True(monogramCanvas.CountCommands("DrawEllipse") >= 3); // avatar + status cutout ring + status dot

        // Explicit initials override
        avatar.Initials = "mac";
        Assert.Equal("MA", avatar.ResolvedInitials);

        // Photo mode calls DrawImage with clip radius
        avatar.ImageSource = MacImageSource.CreateGradientBitmap(32, 32, MacColor.FromHex("#007AFF"), MacColor.FromHex("#34C759"), "avatar-img");
        avatar.IsCircular = false;
        RecordingCanvas photoCanvas = LayoutAndRender(avatar, 48f, 48f, MacTheme.Dark());
        Assert.True(photoCanvas.HasCommand("DrawImage"));

        // Empty name & no photo draws silhouette path
        var anonymous = new MacAvatar(displayName: null, size: 36f);
        RecordingCanvas anonCanvas = LayoutAndRender(anonymous, 40f, 40f, light);
        Assert.True(anonCanvas.HasCommand("DrawPath"));
    }

    // -------------------------------------------------------------------------
    // 3. MacAvatarGroup
    // -------------------------------------------------------------------------

    [Fact]
    public void MacAvatarGroup_OverlapsVisibleAvatarsAndRendersOverflowPill()
    {
        var group = new MacAvatarGroup(
            new MacAvatar("Alice Chen"),
            new MacAvatar("Bob Smith"),
            new MacAvatar("Carol Wu"),
            new MacAvatar("David Park"),
            new MacAvatar("Eve Lin"))
        {
            MaxVisible = 3,
            AvatarSize = 32f,
            Overlap = 10f
        };

        Assert.Equal(2, group.OverflowCount);

        RecordingCanvas canvas = LayoutAndRender(group, 220f, 44f, MacTheme.Light());
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "AC");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "BS");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "CW");
        Assert.DoesNotContain(canvas.Records, r => r.Command == "DrawText" && r.Detail == "DP");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "+2");

        // Second avatar overlaps first avatar horizontally
        Assert.True(group.Avatars[1].Bounds.X < group.Avatars[0].Bounds.Right);

        group.ClearAvatars();
        Assert.Equal(0, group.OverflowCount);
    }

    // -------------------------------------------------------------------------
    // 4. MacTag
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTag_SupportsSelectionClickCloseButtonAndKeyboard()
    {
        var tag = new MacTag("Liquid Glass", MacTagColor.Blue, isClosable: true, icon: MacIconGlyph.Sparkles);
        int clicked = 0;
        int closed = 0;
        tag.Clicked += () => clicked++;
        tag.Closed += () => closed++;

        RecordingCanvas canvas = LayoutAndRender(tag, 160f, 28f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Liquid Glass");
        Assert.True(canvas.CountCommands("DrawPath") >= 2); // leading icon + close X glyph

        // Click body triggers Clicked
        MacPoint bodyPt = new(tag.Bounds.X + 36f, tag.Bounds.CenterY);
        tag.OnPointerPressed(new MacPointerEventArgs(bodyPt, MacPointerButton.Left));
        tag.OnPointerReleased(new MacPointerEventArgs(bodyPt, MacPointerButton.Left));
        Assert.Equal(1, clicked);
        Assert.Equal(0, closed);

        // Click trailing close button triggers Closed
        MacPoint closePt = new(tag.Bounds.Right - 10f, tag.Bounds.CenterY);
        tag.OnPointerPressed(new MacPointerEventArgs(closePt, MacPointerButton.Left));
        tag.OnPointerReleased(new MacPointerEventArgs(closePt, MacPointerButton.Left));
        Assert.Equal(1, closed);

        // Keyboard Enter triggers Clicked; Delete triggers Closed
        tag.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        tag.OnKeyDown(new MacKeyEventArgs(MacKey.Delete));
        Assert.Equal(2, clicked);
        Assert.Equal(2, closed);

        // Selected state renders cleanly
        tag.IsSelected = true;
        RecordingCanvas selectedCanvas = LayoutAndRender(tag, 160f, 28f, MacTheme.Dark());
        Assert.True(selectedCanvas.HasCommand("DrawShadow"));
    }

    // -------------------------------------------------------------------------
    // 5. MacAlertBanner
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(MacAlertSeverity.Info)]
    [InlineData(MacAlertSeverity.Success)]
    [InlineData(MacAlertSeverity.Warning)]
    [InlineData(MacAlertSeverity.Error)]
    public void MacAlertBanner_AllSeverities_RenderAndFireActionAndCloseEvents(MacAlertSeverity severity)
    {
        var banner = new MacAlertBanner(
            title: "System Notice",
            message: "Background sync finished smoothly.",
            severity: severity,
            isClosable: true,
            actionText: "Details");

        int actionClicks = 0;
        int closedCount = 0;
        banner.ActionClicked += () => actionClicks++;
        banner.Closed += () => closedCount++;

        RecordingCanvas glassCanvas = LayoutAndRender(banner, 480f, 72f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(glassCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(glassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "System Notice");
        Assert.Contains(glassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Details");

        RecordingCanvas classicCanvas = LayoutAndRender(banner, 480f, 72f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.False(classicCanvas.HasCommand("DrawBackdropBlur"));

        Assert.NotNull(banner.ActionButton);
        banner.ActionButton!.Click();
        Assert.Equal(1, actionClicks);

        // Click close button near top-right inner padding
        MacPoint closePt = new(banner.Bounds.Right - 14f - 10f, banner.Bounds.CenterY);
        banner.OnPointerPressed(new MacPointerEventArgs(closePt, MacPointerButton.Left));
        banner.OnPointerReleased(new MacPointerEventArgs(closePt, MacPointerButton.Left));
        Assert.Equal(1, closedCount);
    }

    // -------------------------------------------------------------------------
    // 6. MacEmptyState
    // -------------------------------------------------------------------------

    [Fact]
    public void MacEmptyState_RendersEmblemCopyAndFiresActionClicked()
    {
        var empty = new MacEmptyState(
            title: "No Documents",
            description: "Create a new document to get started.",
            icon: MacIconGlyph.Folder,
            actionText: "New Document");

        int actions = 0;
        empty.ActionClicked += () => actions++;

        RecordingCanvas canvas = LayoutAndRender(empty, 400f, 240f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.True(canvas.HasCommand("DrawPath"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "No Documents");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "New Document");

        Assert.NotNull(empty.ActionButton);
        empty.ActionButton!.Click();
        Assert.Equal(1, actions);
    }

    // -------------------------------------------------------------------------
    // 7. MacResultView
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(MacAlertSeverity.Success)]
    [InlineData(MacAlertSeverity.Info)]
    [InlineData(MacAlertSeverity.Warning)]
    [InlineData(MacAlertSeverity.Error)]
    public void MacResultView_RendersAllSeveritiesAndWiresPrimaryAndSecondaryActions(MacAlertSeverity severity)
    {
        var result = new MacResultView(
            severity: severity,
            title: "Operation Complete",
            subtitle: "All artifacts were verified.",
            primaryActionText: "Done",
            secondaryActionText: "View Logs");

        int primary = 0;
        int secondary = 0;
        result.PrimaryClicked += () => primary++;
        result.SecondaryClicked += () => secondary++;

        RecordingCanvas canvas = LayoutAndRender(result, 420f, 300f, MacTheme.Dark());
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Operation Complete");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Done");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "View Logs");

        Assert.NotNull(result.PrimaryButton);
        Assert.NotNull(result.SecondaryButton);
        result.PrimaryButton!.Click();
        result.SecondaryButton!.Click();
        Assert.Equal(1, primary);
        Assert.Equal(1, secondary);
    }

    // -------------------------------------------------------------------------
    // 8. MacSkeleton
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSkeleton_RendersAllShapesAndAdvancesShimmerPhaseWithBalancedClipStack()
    {
        var rectSkel = new MacSkeleton(MacSkeletonShape.RoundedRect);
        double initialPhase = rectSkel.ShimmerPhase;
        rectSkel.OnAnimationTick(0.25);
        Assert.True(rectSkel.ShimmerPhase > initialPhase);

        RecordingCanvas rectCanvas = LayoutAndRender(rectSkel, 220f, 64f, MacTheme.Light());
        Assert.True(rectCanvas.HasCommand("ClipRoundRect"));
        Assert.True(rectCanvas.HasCommand("DrawRoundRect"));

        var circleSkel = new MacSkeleton(MacSkeletonShape.Circle) { Width = 44f, Height = 44f };
        RecordingCanvas circleCanvas = LayoutAndRender(circleSkel, 44f, 44f, MacTheme.Dark());
        Assert.True(circleCanvas.HasCommand("ClipRoundRect"));

        var linesSkel = new MacSkeleton(MacSkeletonShape.TextLines, lineCount: 4);
        RecordingCanvas linesCanvas = LayoutAndRender(linesSkel, 240f, 100f, MacTheme.Light());
        Assert.Equal(4, linesCanvas.CountCommands("DrawRoundRect"));
        Assert.Equal(4, linesCanvas.CountCommands("ClipRoundRect"));

        // Disabled animation keeps phase static
        linesSkel.IsAnimated = false;
        double frozen = linesSkel.ShimmerPhase;
        linesSkel.OnAnimationTick(0.5);
        Assert.Equal(frozen, linesSkel.ShimmerPhase, precision: 6);
    }

    // -------------------------------------------------------------------------
    // 9. MacRatingIndicator
    // -------------------------------------------------------------------------

    [Fact]
    public void MacRatingIndicator_HandlesHalfStarsHoverPreviewPointerDragKeyboardAndReadOnly()
    {
        var rating = new MacRatingIndicator(value: 3.5, maxRating: 5, allowHalfStars: true)
        {
            StarSize = 20f,
            StarSpacing = 4f
        };

        double lastVal = -1;
        rating.ValueChanged += v => lastVal = v;

        // 3.5 stars uses ClipRect for the 4th half star with SaveDepth == 0
        RecordingCanvas halfCanvas = LayoutAndRender(rating, 140f, 28f, MacTheme.Light());
        Assert.True(halfCanvas.HasCommand("ClipRect"));
        Assert.True(halfCanvas.CountCommands("DrawPath") >= 9); // 5 empty + 3 full + 1 half

        // Hover over 2nd star left half => preview 1.5
        float secondStarLeftX = 24f + 4f; // index 1 starts at 24
        rating.OnPointerMoved(new MacPointerEventArgs(new MacPoint(secondStarLeftX, 14f)));
        Assert.Equal(1.5, rating.HoverPreviewValue!.Value, precision: 2);

        // Press & release commits 1.5
        rating.OnPointerPressed(new MacPointerEventArgs(new MacPoint(secondStarLeftX, 14f), MacPointerButton.Left));
        rating.OnPointerReleased(new MacPointerEventArgs(new MacPoint(secondStarLeftX, 14f), MacPointerButton.Left));
        Assert.Equal(1.5, rating.Value, precision: 2);
        Assert.Equal(1.5, lastVal, precision: 2);

        // Keyboard Right adds +0.5, D5 sets 5, Home sets 0
        rating.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(2.0, rating.Value, precision: 2);
        rating.OnKeyDown(new MacKeyEventArgs(MacKey.D5));
        Assert.Equal(5.0, rating.Value, precision: 2);
        rating.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0.0, rating.Value, precision: 2);

        // ReadOnly ignores input
        rating.IsReadOnly = true;
        rating.OnKeyDown(new MacKeyEventArgs(MacKey.D4));
        Assert.Equal(0.0, rating.Value, precision: 2);
    }

    // -------------------------------------------------------------------------
    // 10. MacRelevanceIndicator
    // -------------------------------------------------------------------------

    [Fact]
    public void MacRelevanceIndicator_ClampsValueAndRendersExactBarCount()
    {
        var rel = new MacRelevanceIndicator(value: 0.65, barCount: 12);
        Assert.Equal(0.65, rel.Value, precision: 3);

        rel.Value = 2.5;
        Assert.Equal(1.0, rel.Value, precision: 3);
        rel.Value = -1.0;
        Assert.Equal(0.0, rel.Value, precision: 3);
        rel.Value = 0.5;

        RecordingCanvas canvas = LayoutAndRender(rel, 120f, 16f, MacTheme.Light());
        Assert.Equal(12, canvas.CountCommands("DrawRoundRect"));
    }

    // -------------------------------------------------------------------------
    // 11. MacRangeSlider
    // -------------------------------------------------------------------------

    [Fact]
    public void MacRangeSlider_EnforcesNonCrossingSeparationPointerDragAndKeyboard()
    {
        var slider = new MacRangeSlider(minimum: 0, maximum: 100, lowerValue: 20, upperValue: 80)
        {
            MinimumSeparation = 10
        };

        var rangeEvents = new List<(double Low, double High)>();
        slider.RangeChanged += (lo, hi) => rangeEvents.Add((lo, hi));

        RecordingCanvas canvas = LayoutAndRender(slider, 240f, 32f, MacTheme.Light());
        Assert.True(canvas.CountCommands("DrawRoundRect") >= 2); // track + active span
        Assert.Equal(2, canvas.CountCommands("DrawEllipse"));    // lower + upper thumbs

        // LowerValue cannot cross UpperValue - MinimumSeparation
        slider.LowerValue = 95;
        Assert.Equal(70.0, slider.LowerValue, precision: 2);

        // Atomic SetRange fires exactly one event
        int beforeAtomic = rangeEvents.Count;
        slider.SetRange(25, 75);
        Assert.Equal(beforeAtomic + 1, rangeEvents.Count);
        Assert.Equal((25.0, 75.0), rangeEvents[rangeEvents.Count - 1]);

        // Pointer drag near lower thumb moves lower thumb toward minimum
        slider.OnPointerPressed(new MacPointerEventArgs(new MacPoint(40f, 16f), MacPointerButton.Left));
        slider.OnPointerMoved(new MacPointerEventArgs(new MacPoint(0f, 16f), MacPointerButton.Left));
        slider.OnPointerReleased(new MacPointerEventArgs(new MacPoint(0f, 16f), MacPointerButton.Left));
        Assert.Equal(0.0, slider.LowerValue, precision: 2);

        // Keyboard Right moves focused (Lower) thumb +5; Shift+Left moves other (Upper) thumb -5
        slider.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(5.0, slider.LowerValue, precision: 2);
        slider.OnKeyDown(new MacKeyEventArgs(MacKey.Left, MacKeyModifiers.Shift));
        Assert.Equal(70.0, slider.UpperValue, precision: 2);
    }

    // -------------------------------------------------------------------------
    // 12. MacBatteryIndicator
    // -------------------------------------------------------------------------

    [Fact]
    public void MacBatteryIndicator_ResolvesSemanticColorsAndRendersBoltAndPercentage()
    {
        MacTheme theme = MacTheme.Light();
        var battery = new MacBatteryIndicator(level: 85, isCharging: false, showPercentage: true);

        Assert.Equal(MacSystemColors.SystemGreen.Resolve(false), battery.ResolveFillColor(theme));

        RecordingCanvas pctCanvas = LayoutAndRender(battery, 100f, 22f, theme);
        Assert.Contains(pctCanvas.Records, r => r.Command == "DrawText" && r.Detail == "85%");
        Assert.False(pctCanvas.HasCommand("DrawPath"));

        battery.Level = 30;
        Assert.Equal(MacSystemColors.SystemOrange.Resolve(false), battery.ResolveFillColor(theme));

        battery.Level = 15;
        Assert.Equal(MacSystemColors.SystemRed.Resolve(false), battery.ResolveFillColor(theme));

        battery.IsCharging = true;
        Assert.Equal(MacSystemColors.SystemGreen.Resolve(false), battery.ResolveFillColor(theme));
        RecordingCanvas chargingCanvas = LayoutAndRender(battery, 100f, 22f, MacTheme.Dark());
        Assert.True(chargingCanvas.HasCommand("DrawPath")); // lightning bolt

        battery.IsLowPowerMode = true;
        Assert.Equal(MacSystemColors.SystemYellow.Resolve(false), battery.ResolveFillColor(theme));
    }

    // -------------------------------------------------------------------------
    // 13. MacSignalIndicator
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSignalIndicator_RendersBarsAndWifiArcsAndClampsStrength()
    {
        var bars = new MacSignalIndicator(strength: 3, maxBars: 4, style: MacSignalStyle.Bars);
        bars.Strength = 99;
        Assert.Equal(4, bars.Strength);
        bars.Strength = -5;
        Assert.Equal(0, bars.Strength);
        bars.Strength = 3;

        RecordingCanvas barsCanvas = LayoutAndRender(bars, 30f, 18f, MacTheme.Light());
        Assert.Equal(4, barsCanvas.CountCommands("DrawRoundRect"));

        var wifi = new MacSignalIndicator(strength: 4, maxBars: 4, style: MacSignalStyle.WifiArcs);
        RecordingCanvas wifiCanvas = LayoutAndRender(wifi, 24f, 18f, MacTheme.Dark());
        Assert.Equal(1, wifiCanvas.CountCommands("DrawEllipse")); // origin dot
        Assert.Equal(3, wifiCanvas.CountCommands("DrawPath"));    // 3 concentric arcs
    }
}

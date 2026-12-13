using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave3;

public sealed class NavigationAndCollapseTests
{
    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 640f,
        float height = 360f,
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
    // 1. MacBreadcrumb
    // -------------------------------------------------------------------------

    [Fact]
    public void MacBreadcrumb_CollapsesOverflowEllipsisExpandsAndNavigatesAncestors()
    {
        var breadcrumb = new MacBreadcrumb
        {
            MaxVisibleItems = 4,
            ShowRootIcon = true,
            ShowBackground = true
        };

        breadcrumb
            .AddItem("root", "Macintosh HD", MacIconGlyph.Folder)
            .AddItem("users", "Users")
            .AddItem("dev", "developer")
            .AddItem("projects", "Projects")
            .AddItem("macui", "MacUI.Sharp")
            .AddItem("controls", "Controls")
            .AddItem("nav", "Navigation");

        Assert.Equal(7, breadcrumb.Items.Count);
        Assert.Equal("Navigation", breadcrumb.CurrentItem?.Title);
        Assert.True(breadcrumb.HasOverflow);

        // Collapsed render shows root + "…" + trailing (MaxVisibleItems - 1 = 3) segments
        RecordingCanvas collapsedCanvas = LayoutAndRender(
            breadcrumb,
            680f,
            34f,
            MacTheme.Light(MacVisualStyle.LiquidGlass));

        Assert.True(collapsedCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Macintosh HD");
        Assert.Contains(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "\u2026");
        Assert.Contains(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "MacUI.Sharp");
        Assert.Contains(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Controls");
        Assert.Contains(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Navigation");
        Assert.DoesNotContain(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Users");
        Assert.DoesNotContain(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "developer");

        // Clicking the "…" overflow pill expands all middle segments cleanly
        DrawRecord ellipsisRecord = collapsedCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "\u2026");
        MacPoint ellipsisPt = ellipsisRecord.Bounds.Center;
        breadcrumb.OnPointerMoved(new MacPointerEventArgs(ellipsisPt));
        breadcrumb.OnPointerPressed(new MacPointerEventArgs(ellipsisPt, MacPointerButton.Left));
        breadcrumb.OnPointerReleased(new MacPointerEventArgs(ellipsisPt, MacPointerButton.Left));

        Assert.False(breadcrumb.HasOverflow);
        RecordingCanvas expandedCanvas = LayoutAndRender(
            breadcrumb,
            820f,
            34f,
            MacTheme.Dark(MacVisualStyle.Classic));

        Assert.Contains(expandedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Users");
        Assert.Contains(expandedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "developer");
        Assert.Contains(expandedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Projects");
        Assert.DoesNotContain(expandedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "\u2026");

        // Navigating to an ancestor truncates descendants and raises ItemClicked
        var clickedEvents = new List<(string Id, int Index)>();
        breadcrumb.ItemClicked += (item, idx) => clickedEvents.Add((item.Id, idx));

        breadcrumb.NavigateTo(2);
        Assert.Equal(3, breadcrumb.Items.Count);
        Assert.Equal("developer", breadcrumb.CurrentItem?.Title);
        Assert.Single(clickedEvents);
        Assert.Equal(("dev", 2), clickedEvents[0]);

        // Navigating to the current leaf is a no-op
        breadcrumb.NavigateTo(2);
        Assert.Single(clickedEvents);

        // When AutoNavigateOnClick is false, clicking an ancestor fires ItemClicked without truncating
        breadcrumb.AutoNavigateOnClick = false;
        RecordingCanvas postTruncateCanvas = LayoutAndRender(breadcrumb, 520f, 34f, MacTheme.Light());
        DrawRecord rootText = postTruncateCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Macintosh HD");
        MacPoint rootPt = rootText.Bounds.Center;
        breadcrumb.OnPointerPressed(new MacPointerEventArgs(rootPt, MacPointerButton.Left));
        breadcrumb.OnPointerReleased(new MacPointerEventArgs(rootPt, MacPointerButton.Left));

        Assert.Equal(3, breadcrumb.Items.Count);
        Assert.Equal(2, clickedEvents.Count);
        Assert.Equal(("root", 0), clickedEvents[1]);

        // Re-enable AutoNavigateOnClick and verify keyboard navigation:
        // Focus is currently on index 0 ("root") from the click above -> Right moves to index 1 ("users") -> Enter truncates to 2 items;
        // after layout/render updates segments, Left focuses index 0 ("root") -> Enter truncates to 1 item.
        breadcrumb.AutoNavigateOnClick = true;
        breadcrumb.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        breadcrumb.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(2, breadcrumb.Items.Count);
        Assert.Equal("users", breadcrumb.CurrentItem?.Id);

        LayoutAndRender(breadcrumb, 520f, 34f, MacTheme.Light());
        breadcrumb.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        breadcrumb.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Single(breadcrumb.Items);
        Assert.Equal("root", breadcrumb.CurrentItem?.Id);
    }

    // -------------------------------------------------------------------------
    // 2. MacPagination
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPagination_CalculatesTotalPagesClampsBoundariesRendersSmartEllipsisAndCompactMode()
    {
        var pager = new MacPagination(totalItems: 128, pageSize: 10, currentPage: 1)
        {
            MaxVisibleButtons = 7,
            ShowTotalText = true
        };

        var visitedPages = new List<int>();
        pager.PageChanged += p => visitedPages.Add(p);

        Assert.Equal(13, pager.TotalPages);
        Assert.Equal(1, pager.CurrentPage);
        Assert.Equal("1\u201310 of 128", pager.SummaryText);

        // Boundary clamping on lower bound does not fire PageChanged
        pager.PreviousPage();
        pager.GoToPage(0);
        pager.GoToPage(-10);
        Assert.Equal(1, pager.CurrentPage);
        Assert.Empty(visitedPages);

        // Near start (page 1 of 13): single trailing ellipsis before last page "13"
        RecordingCanvas startCanvas = LayoutAndRender(pager, 620f, 36f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Equal(1, startCanvas.Records.Count(r => r.Command == "DrawText" && r.Detail == "\u2026"));
        Assert.Contains(startCanvas.Records, r => r.Command == "DrawText" && r.Detail == "1");
        Assert.Contains(startCanvas.Records, r => r.Command == "DrawText" && r.Detail == "5");
        Assert.Contains(startCanvas.Records, r => r.Command == "DrawText" && r.Detail == "13");
        Assert.Contains(startCanvas.Records, r => r.Command == "DrawText" && r.Detail == "1\u201310 of 128");

        // Middle page (page 7 of 13): symmetric double ellipsis ("1 ... 6 7 8 ... 13")
        pager.GoToPage(7);
        Assert.Equal(7, pager.CurrentPage);
        Assert.Equal("61\u201370 of 128", pager.SummaryText);

        RecordingCanvas middleCanvas = LayoutAndRender(pager, 620f, 36f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Equal(2, middleCanvas.Records.Count(r => r.Command == "DrawText" && r.Detail == "\u2026"));
        Assert.Contains(middleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "1");
        Assert.Contains(middleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "6");
        Assert.Contains(middleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "7");
        Assert.Contains(middleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "8");
        Assert.Contains(middleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "13");

        // Clicking a page pill ("8") navigates directly to page 8
        DrawRecord page8 = middleCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "8");
        pager.OnPointerPressed(new MacPointerEventArgs(page8.Bounds.Center, MacPointerButton.Left));
        pager.OnPointerReleased(new MacPointerEventArgs(page8.Bounds.Center, MacPointerButton.Left));
        Assert.Equal(8, pager.CurrentPage);

        // NextPage / PreviousPage and upper boundary clamping
        pager.NextPage();
        Assert.Equal(9, pager.CurrentPage);
        pager.PreviousPage();
        Assert.Equal(8, pager.CurrentPage);

        pager.GoToPage(999);
        Assert.Equal(13, pager.CurrentPage);
        Assert.Equal("121\u2013128 of 128", pager.SummaryText);
        int eventsAtMax = visitedPages.Count;
        pager.NextPage();
        Assert.Equal(13, pager.CurrentPage);
        Assert.Equal(eventsAtMax, visitedPages.Count);

        // End of range (page 13 of 13): single leading ellipsis after page "1"
        RecordingCanvas endCanvas = LayoutAndRender(pager, 620f, 36f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Equal(1, endCanvas.Records.Count(r => r.Command == "DrawText" && r.Detail == "\u2026"));
        Assert.Contains(endCanvas.Records, r => r.Command == "DrawText" && r.Detail == "1");
        Assert.Contains(endCanvas.Records, r => r.Command == "DrawText" && r.Detail == "13");

        // Keyboard Home / Right / Left / End
        pager.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(1, pager.CurrentPage);
        pager.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(2, pager.CurrentPage);
        pager.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, pager.CurrentPage);
        pager.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(13, pager.CurrentPage);

        // CompactMode renders compact fraction readout ("13 / 13") cleanly
        pager.CompactMode = true;
        RecordingCanvas compactCanvas = LayoutAndRender(pager, 380f, 36f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.Contains(compactCanvas.Records, r => r.Command == "DrawText" && r.Detail == "13 / 13");

        // Zero items edge case
        pager.TotalItems = 0;
        Assert.Equal(1, pager.TotalPages);
        Assert.Equal("0 items", pager.SummaryText);
        LayoutAndRender(pager, 320f, 36f, MacTheme.Light());
    }

    // -------------------------------------------------------------------------
    // 3. MacSteps
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(MacOrientation.Horizontal)]
    [InlineData(MacOrientation.Vertical)]
    public void MacSteps_TransitionsStatusesRendersBothOrientationsAndSupportsClickableNavigation(MacOrientation orientation)
    {
        var steps = new MacSteps(orientation, clickable: true)
            .AddStep("Account", "Create your Apple ID")
            .AddStep("Verification", "Confirm email address", MacIconGlyph.Sparkles)
            .AddStep("Preferences", "Choose appearance & theme")
            .AddStep("Complete", "Ready to start");

        var currentEvents = new List<int>();
        var clickedEvents = new List<int>();
        steps.CurrentChanged += i => currentEvents.Add(i);
        steps.StepClicked += i => clickedEvents.Add(i);

        // Initial state: first step Active, remaining Waiting
        Assert.Equal(0, steps.CurrentIndex);
        Assert.Equal(MacStepStatus.Active, steps.Items[0].Status);
        Assert.Equal(MacStepStatus.Waiting, steps.Items[1].Status);
        Assert.Equal(MacStepStatus.Waiting, steps.Items[2].Status);
        Assert.Equal(MacStepStatus.Waiting, steps.Items[3].Status);

        // Next() marks previous step Completed and activates next
        steps.Next();
        Assert.Equal(1, steps.CurrentIndex);
        Assert.Equal(MacStepStatus.Completed, steps.Items[0].Status);
        Assert.Equal(MacStepStatus.Active, steps.Items[1].Status);
        Assert.Equal(MacStepStatus.Waiting, steps.Items[2].Status);

        // Advance to step 2 and mark error on step 2
        steps.Next();
        Assert.Equal(2, steps.CurrentIndex);
        steps.MarkError(2);
        Assert.Equal(MacStepStatus.Completed, steps.Items[0].Status);
        Assert.Equal(MacStepStatus.Completed, steps.Items[1].Status);
        Assert.Equal(MacStepStatus.Error, steps.Items[2].Status);
        Assert.Equal(MacStepStatus.Waiting, steps.Items[3].Status);

        // Render with Completed, Error, and Waiting states present simultaneously
        float w = orientation == MacOrientation.Horizontal ? 680f : 320f;
        float h = orientation == MacOrientation.Horizontal ? 120f : 340f;
        RecordingCanvas lightCanvas = LayoutAndRender(steps, w, h, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Account");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Verification");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Preferences");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Complete");
        Assert.True(lightCanvas.CountCommands("DrawLine") >= 3); // connecting rails
        Assert.True(lightCanvas.CountCommands("DrawEllipse") >= 4); // medallions

        // Previous() restores step 1 to Active and step 2 to Waiting
        steps.Previous();
        Assert.Equal(1, steps.CurrentIndex);
        Assert.Equal(MacStepStatus.Completed, steps.Items[0].Status);
        Assert.Equal(MacStepStatus.Active, steps.Items[1].Status);
        Assert.Equal(MacStepStatus.Waiting, steps.Items[2].Status);

        // Clickable step selection via pointer click on "Complete" step
        DrawRecord completeText = lightCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Complete");
        MacPoint targetPt = completeText.Bounds.Center;
        steps.OnPointerMoved(new MacPointerEventArgs(targetPt));
        steps.OnPointerPressed(new MacPointerEventArgs(targetPt, MacPointerButton.Left));
        steps.OnPointerReleased(new MacPointerEventArgs(targetPt, MacPointerButton.Left));

        Assert.Equal(3, steps.CurrentIndex);
        Assert.Equal(new[] { 3 }, clickedEvents);
        Assert.Equal(MacStepStatus.Completed, steps.Items[2].Status);
        Assert.Equal(MacStepStatus.Active, steps.Items[3].Status);

        // Next at last step does not overflow; keyboard Home jumps to 0
        steps.Next();
        Assert.Equal(3, steps.CurrentIndex);
        steps.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0, steps.CurrentIndex);

        // Dark mode balanced render
        LayoutAndRender(steps, w, h, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(currentEvents.Count >= 4);
    }

    // -------------------------------------------------------------------------
    // 4. MacPageHeader
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPageHeader_RaisesBackClickedAndRendersTitleSubtitleBadgeTrailingAndLargeTitle()
    {
        var badge = new MacLabel("Beta") { Width = 44f, Height = 20f };
        var trailingBtn = new MacPushButton("Reset Defaults", MacButtonVariant.Secondary);
        var header = new MacPageHeader(
            title: "Appearance",
            subtitle: "Customize Liquid Glass materials and accent tint",
            showBackButton: true,
            backLabel: "Settings")
        {
            BadgeContent = badge,
            TrailingContent = trailingBtn,
            ShowBottomDivider = true
        };

        int backClicks = 0;
        header.BackClicked += () => backClicks++;

        RecordingCanvas canvas = LayoutAndRender(header, 720f, 84f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Appearance");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Customize Liquid Glass materials and accent tint");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Settings");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Beta");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Reset Defaults");
        Assert.True(canvas.HasCommand("DrawLine")); // bottom hairline divider

        // Clicking composed MacBackButton raises BackClicked
        MacPoint backCenter = header.BackButton.Bounds.Center;
        header.BackButton.OnPointerPressed(new MacPointerEventArgs(backCenter, MacPointerButton.Left));
        header.BackButton.OnPointerReleased(new MacPointerEventArgs(backCenter, MacPointerButton.Left));
        Assert.Equal(1, backClicks);

        // Switch to LargeTitle, hide back button & divider, and render in Dark mode
        header.UseLargeTitle = true;
        header.ShowBackButton = false;
        header.ShowBottomDivider = false;
        RecordingCanvas darkCanvas = LayoutAndRender(header, 720f, 92f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(darkCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Appearance");
        Assert.DoesNotContain(darkCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Settings");
    }

    // -------------------------------------------------------------------------
    // 5. MacCollapse (Independent + Accordion + RK4 Spring)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCollapse_SupportsIndependentExpandAccordionMutualExclusionAndSpringProgression()
    {
        var collapse = new MacCollapse(accordion: false, bordered: true)
            .AddItem("general", "General", new MacLabel("General preferences body"), subtitle: "Language and startup", expanded: true, icon: MacIconGlyph.Settings)
            .AddItem("display", "Displays", new MacLabel("Display resolution and P3 gamut"), expanded: false, icon: MacIconGlyph.Overview)
            .AddItem("privacy", "Privacy & Security", new MacLabel("Permissions and FileVault"), expanded: false, icon: MacIconGlyph.Sparkles);

        var events = new List<(string Id, bool Expanded)>();
        collapse.ItemExpandedChanged += (id, expanded) => events.Add((id, expanded));

        MacCollapseItem general = collapse.Items[0];
        MacCollapseItem display = collapse.Items[1];
        MacCollapseItem privacy = collapse.Items[2];

        Assert.True(general.IsExpanded);
        Assert.False(display.IsExpanded);
        Assert.Equal(1.0, general.ExpandSpring.Value, precision: 3);
        Assert.Equal(0.0, display.ExpandSpring.Value, precision: 3);

        // Independent mode: expanding "display" keeps "general" expanded
        collapse.Expand("display");
        Assert.True(general.IsExpanded);
        Assert.True(display.IsExpanded);
        Assert.Single(events);
        Assert.Equal(("display", true), events[0]);

        // Verify RK4 spring smoothly advances from 0 -> intermediate -> settled ~1.0
        Assert.False(display.ExpandSpring.IsSettled);
        StepTicks(collapse, 5);
        double midProgress = display.ExpandSpring.Value;
        Assert.InRange(midProgress, 0.05, 0.99);

        // Render mid-animation and verify balanced SaveDepth == 0 plus Rotate (chevron) & ClipRect
        MacSize midSize = collapse.Measure(new MacSize(460f, float.PositiveInfinity));
        RecordingCanvas midCanvas = LayoutAndRender(
            collapse,
            460f,
            Math.Max(220f, midSize.Height),
            MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(midCanvas.HasCommand("Rotate"));
        Assert.True(midCanvas.HasCommand("ClipRect"));
        Assert.True(midCanvas.HasCommand("ClipRoundRect"));
        Assert.Contains(midCanvas.Records, r => r.Command == "DrawText" && r.Detail == "General preferences body");
        Assert.Contains(midCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Display resolution and P3 gamut");

        // Step to full settlement
        StepTicks(collapse, 90);
        Assert.InRange(display.ExpandSpring.Value, 0.98, 1.02);

        // Enabling Accordion = true automatically collapses secondary expanded items ("display")
        collapse.Accordion = true;
        Assert.True(general.IsExpanded);
        Assert.False(display.IsExpanded);
        Assert.Contains(("display", false), events);

        // Expanding "privacy" in Accordion mode mutually excludes "general"
        collapse.Expand("privacy");
        Assert.False(general.IsExpanded);
        Assert.False(display.IsExpanded);
        Assert.True(privacy.IsExpanded);
        Assert.Contains(("general", false), events);
        Assert.Contains(("privacy", true), events);

        // Step springs so "general" settles to ~0.0 and "privacy" settles to ~1.0
        StepTicks(collapse, 90);
        Assert.InRange(general.ExpandSpring.Value, -0.02, 0.02);
        Assert.InRange(privacy.ExpandSpring.Value, 0.98, 1.02);

        MacSize settledSize = collapse.Measure(new MacSize(460f, float.PositiveInfinity));
        RecordingCanvas settledCanvas = LayoutAndRender(
            collapse,
            460f,
            Math.Max(200f, settledSize.Height),
            MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(settledCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Permissions and FileVault");
        Assert.DoesNotContain(settledCanvas.Records, r => r.Command == "DrawText" && r.Detail == "General preferences body");

        // Pointer click on "Displays" header switches active accordion item to "display"
        DrawRecord displayHeader = settledCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Displays");
        MacPoint headerPt = displayHeader.Bounds.Center;
        collapse.OnPointerMoved(new MacPointerEventArgs(headerPt));
        collapse.OnPointerPressed(new MacPointerEventArgs(headerPt, MacPointerButton.Left));
        collapse.OnPointerReleased(new MacPointerEventArgs(headerPt, MacPointerButton.Left));
        Assert.True(display.IsExpanded);
        Assert.False(privacy.IsExpanded);

        // Borderless + CollapseAll renders safely
        collapse.CollapseAll();
        collapse.SnapAnimations();
        Assert.False(display.IsExpanded);
        collapse.Bordered = false;
        LayoutAndRender(collapse, 460f, 180f, MacTheme.Light(MacVisualStyle.Classic));
    }
}

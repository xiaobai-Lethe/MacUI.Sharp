using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave3;

public sealed class ShowcaseAndMarkdownTests
{
    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 560f,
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
    // 1. MacDescriptions (Multi-Column + ColumnSpan)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDescriptions_RendersMultiColumnColSpanBorderedAndBorderlessGrids()
    {
        var descriptions = new MacDescriptions("Hardware Overview", columns: 3, bordered: true)
            .AddItem("Chip", "Apple M4 Max")
            .AddItem("Memory", "64 GB Unified")
            .AddItem("Status", "Verified", valueColor: MacSystemColors.SystemGreen.Light)
            .AddItem("Serial Number", "C02MACUISHARP001", colSpan: 2)
            .AddItem("Architecture", "arm64")
            .AddItem("Notes", "Full-width spanned hardware summary", colSpan: 3);

        Assert.Equal(6, descriptions.Items.Count);
        Assert.Equal(3, descriptions.Columns);

        MacSize measured = descriptions.Measure(new MacSize(600f, float.PositiveInfinity));
        RecordingCanvas lightCanvas = LayoutAndRender(
            descriptions,
            600f,
            Math.Max(220f, measured.Height),
            MacTheme.Light(MacVisualStyle.LiquidGlass));

        Assert.True(lightCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(lightCanvas.HasCommand("ClipRoundRect"));
        Assert.True(lightCanvas.HasCommand("DrawLine"));
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Hardware Overview");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Apple M4 Max");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "C02MACUISHARP001");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Full-width spanned hardware summary");

        // ColumnSpan 3 ("Notes") spans significantly wider than a single-column cell ("Chip")
        DrawRecord chipValue = lightCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Apple M4 Max");
        DrawRecord notesValue = lightCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Full-width spanned hardware summary");
        Assert.True(notesValue.Bounds.Width > chipValue.Bounds.Width * 2.0f);

        // Custom semantic ValueColor propagates to rendered text
        DrawRecord statusValue = lightCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Verified");
        Assert.True(statusValue.Color.HasValue);
        Assert.True(statusValue.Color!.Value.G > statusValue.Color.Value.R);

        // Single-column borderless System Settings row mode in Dark Classic renders safely
        descriptions.Columns = 1;
        descriptions.Bordered = false;
        MacSize singleColMeasured = descriptions.Measure(new MacSize(480f, float.PositiveInfinity));
        LayoutAndRender(descriptions, 480f, Math.Max(260f, singleColMeasured.Height), MacTheme.Dark(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 2. MacStatistic (Formatting, SetValue RK4 Spring, Trend Colors)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacStatistic_FormatsValuesAnimatesSpringTransitionsAndRendersTrendColors()
    {
        var stat = new MacStatistic(
            title: "Monthly Revenue",
            value: 12500.5,
            prefix: "$",
            suffix: " USD")
        {
            DecimalPlaces = 2,
            TrendText = "+14.8%",
            TrendDirection = MacTrendDirection.Up,
            Icon = MacIconGlyph.Sparkles
        };

        Assert.Equal("$12,500.50 USD", stat.FormattedValue);
        Assert.True(stat.AnimatedValue.IsSettled);

        // Animated SetValue smoothly steps via RK4 spring physics
        stat.SetValue(25000.0, animate: true);
        Assert.Equal(25000.0, stat.Value, precision: 3);
        Assert.False(stat.AnimatedValue.IsSettled);

        StepTicks(stat, 6);
        Assert.InRange(stat.AnimatedValue.Value, 12501.0, 24999.0);

        StepTicks(stat, 120);
        Assert.InRange(stat.AnimatedValue.Value, 24999.0, 25001.0);
        Assert.Equal("$25,000.00 USD", stat.FormattedValue);

        // TrendDirection.Up renders semantic Apple green foreground
        RecordingCanvas upCanvas = LayoutAndRender(stat, 260f, 120f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(upCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Monthly Revenue");
        Assert.Contains(upCanvas.Records, r => r.Command == "DrawText" && r.Detail == "$25,000.00 USD");

        DrawRecord upTrendText = upCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "+14.8%");
        Assert.True(upTrendText.Color.HasValue);
        Assert.True(upTrendText.Color!.Value.G > upTrendText.Color.Value.R);
        Assert.True(upTrendText.Color.Value.G > upTrendText.Color.Value.B);

        // TrendDirection.Down renders semantic Apple red foreground
        stat.TrendDirection = MacTrendDirection.Down;
        stat.TrendText = "-3.2%";
        RecordingCanvas downCanvas = LayoutAndRender(stat, 260f, 120f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        DrawRecord downTrendText = downCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "-3.2%");
        Assert.True(downTrendText.Color.HasValue);
        Assert.True(downTrendText.Color!.Value.R > downTrendText.Color.Value.G);
        Assert.True(downTrendText.Color.Value.R > downTrendText.Color.Value.B);

        // Non-animated SetValue snaps immediately and TrendDirection.None renders neutrally
        stat.SetValue(99.9, animate: false);
        Assert.Equal("$99.90 USD", stat.FormattedValue);
        stat.TrendDirection = MacTrendDirection.None;
        stat.TrendText = "Unchanged";
        LayoutAndRender(stat, 260f, 120f, MacTheme.Light(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 3. MacTimeline (Left / Right / Alternate)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(MacTimelineMode.Left)]
    [InlineData(MacTimelineMode.Right)]
    [InlineData(MacTimelineMode.Alternate)]
    public void MacTimeline_RendersLeftRightAndAlternateRailAlignmentsCleanly(MacTimelineMode mode)
    {
        var timeline = new MacTimeline(mode)
            .AddItem("Build Started", "Compiling .NET 4.8 and .NET 8-11 targets", "09:41:00", MacSystemColors.SystemBlue.Light, MacIconGlyph.Sparkles)
            .AddItem("Tests Passed", "All unit tests green across 5 TFMs", "09:41:42", MacSystemColors.SystemGreen.Light, MacIconGlyph.Check)
            .AddItem("Release Tagged", "Published macOS Liquid Glass package", "09:42:15", MacSystemColors.SystemPurple.Light);

        Assert.Equal(3, timeline.Items.Count);
        Assert.Equal(mode, timeline.Mode);

        MacSize measured = timeline.Measure(new MacSize(500f, float.PositiveInfinity));
        RecordingCanvas canvas = LayoutAndRender(
            timeline,
            500f,
            Math.Max(220f, measured.Height),
            MacTheme.Light(MacVisualStyle.LiquidGlass));

        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Build Started");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Tests Passed");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Release Tagged");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "09:41:00");
        Assert.True(canvas.CountCommands("DrawLine") >= 2);     // connecting vertical rail segments
        Assert.True(canvas.CountCommands("DrawEllipse") >= 5);  // medallions & luminous dots

        // Verify horizontal spatial alignment matches mode
        DrawRecord firstTitle = canvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Build Started");
        DrawRecord secondTitle = canvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Tests Passed");

        if (mode == MacTimelineMode.Left)
        {
            Assert.True(firstTitle.Bounds.X > 30f);
            Assert.True(secondTitle.Bounds.X > 30f);
        }
        else if (mode == MacTimelineMode.Right)
        {
            Assert.True(firstTitle.Bounds.Right < 470f);
            Assert.True(secondTitle.Bounds.Right < 470f);
        }
        else // Alternate: index 0 on right of center (250), index 1 on left of center (250)
        {
            Assert.True(firstTitle.Bounds.X > 250f);
            Assert.True(secondTitle.Bounds.Right < 250f);
        }

        // Dark mode render stays balanced
        LayoutAndRender(timeline, 500f, Math.Max(220f, measured.Height), MacTheme.Dark(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 4. MacPipsPager & MacCarousel (Navigation, Wrap, Sync, AutoPlay Tick)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPipsPager_And_MacCarousel_NavigateSyncPipsAndAdvanceAutoPlayViaOnAnimationTick()
    {
        // Standalone MacPipsPager checks (Horizontal & Vertical, windowing, RK4 spring)
        var standalonePips = new MacPipsPager(pageCount: 6, selectedIndex: 0, orientation: MacOrientation.Horizontal)
        {
            MaxVisiblePips = 4
        };
        var pipEvents = new List<int>();
        standalonePips.SelectedIndexChanged += idx => pipEvents.Add(idx);

        standalonePips.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(1, standalonePips.SelectedIndex);
        standalonePips.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(5, standalonePips.SelectedIndex);
        StepTicks(standalonePips, 60);
        Assert.InRange(standalonePips.ActiveProgress, 4.9, 5.1);

        LayoutAndRender(standalonePips, 140f, 28f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        standalonePips.Orientation = MacOrientation.Vertical;
        LayoutAndRender(standalonePips, 28f, 140f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.Equal(new[] { 1, 5 }, pipEvents);

        // MacCarousel with 3 slides
        var carousel = new MacCarousel
        {
            ShowArrows = true,
            ShowPips = true,
            AutoPlay = false,
            AutoPlayIntervalSeconds = 1.0
        };
        carousel
            .AddSlide(new MacLabel("Slide One"))
            .AddSlide(new MacLabel("Slide Two"))
            .AddSlide(new MacLabel("Slide Three"));

        var slideEvents = new List<int>();
        carousel.SelectedIndexChanged += idx => slideEvents.Add(idx);

        Assert.Equal(3, carousel.Slides.Count);
        Assert.Equal(0, carousel.SelectedIndex);
        Assert.Equal(3, carousel.PipsPager.PageCount);
        Assert.Equal(0, carousel.PipsPager.SelectedIndex);

        // Next() wraps cleanly from 2 -> 0; Previous() wraps from 0 -> 2; GoTo() jumps directly
        carousel.Next();
        Assert.Equal(1, carousel.SelectedIndex);
        Assert.Equal(1, carousel.PipsPager.SelectedIndex);

        carousel.Next();
        Assert.Equal(2, carousel.SelectedIndex);

        carousel.Next();
        Assert.Equal(0, carousel.SelectedIndex);

        carousel.Previous();
        Assert.Equal(2, carousel.SelectedIndex);

        carousel.GoTo(1);
        Assert.Equal(1, carousel.SelectedIndex);

        // Step slide spring animation and render with balanced SaveDepth == 0
        StepTicks(carousel, 90);
        Assert.InRange(carousel.SlideProgress.Value, 0.98, 1.02);

        RecordingCanvas carouselCanvas = LayoutAndRender(carousel, 480f, 240f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(carouselCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(carouselCanvas.HasCommand("ClipRoundRect"));
        Assert.Contains(carouselCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Slide Two");

        // AutoPlay advances via OnAnimationTick when elapsed reaches AutoPlayIntervalSeconds
        carousel.AutoPlay = true;
        carousel.OnAnimationTick(0.5);
        Assert.Equal(1, carousel.SelectedIndex); // not yet 1.0s

        carousel.OnAnimationTick(0.6); // cumulative 1.1s >= 1.0s -> advances 1 -> 2
        Assert.Equal(2, carousel.SelectedIndex);
        Assert.Equal(2, carousel.PipsPager.SelectedIndex);

        carousel.OnAnimationTick(1.05); // wraps 2 -> 0
        Assert.Equal(0, carousel.SelectedIndex);

        // Dark mode render stays balanced
        carousel.SnapAnimation();
        LayoutAndRender(carousel, 480f, 240f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.True(slideEvents.Count >= 6);
    }

    // -------------------------------------------------------------------------
    // 5. MacMarkdownParser & MacMarkdownView
    // -------------------------------------------------------------------------

    [Fact]
    public void MacMarkdownParser_And_MacMarkdownView_ParseRenderAllConstructsAndScrollCleanly()
    {
        const string SampleMarkdown = """
            # MacUI.Sharp Design System

            ## Overview

            ### Key Capabilities

            Build **photorealistic** *macOS* apps with `LiquidGlass` and read [Apple HIG](https://developer.apple.com).

            ```csharp
            var root = new MacWindowRoot();
            Console.WriteLine("Liquid Glass");
            ```

            > Design is not just what it looks like. Design is how it works.

            - Authentic Squircle Geometry
            - RK4 Spring Physics

            1. Measure
            2. Arrange

            ---

            | Control | Wave |
            | --- | --- |
            | MacCalendar | Wave 3 |
            | MacMarkdownView | Wave 3 |
            """;

        // 1. Structural block parsing assertions
        IReadOnlyList<MacMarkdownBlock> blocks = MacMarkdownParser.Parse(SampleMarkdown);
        Assert.Equal(10, blocks.Count);
        Assert.Equal(MacMarkdownBlockKind.Heading1, blocks[0].Kind);
        Assert.Equal("MacUI.Sharp Design System", blocks[0].Text);
        Assert.Equal(MacMarkdownBlockKind.Heading2, blocks[1].Kind);
        Assert.Equal("Overview", blocks[1].Text);
        Assert.Equal(MacMarkdownBlockKind.Heading3, blocks[2].Kind);
        Assert.Equal("Key Capabilities", blocks[2].Text);
        Assert.Equal(MacMarkdownBlockKind.Paragraph, blocks[3].Kind);
        Assert.Equal(MacMarkdownBlockKind.CodeBlock, blocks[4].Kind);
        Assert.Equal("csharp", blocks[4].Language);
        Assert.True(blocks[4].Text.IndexOf("MacWindowRoot", StringComparison.Ordinal) >= 0);
        Assert.Equal(MacMarkdownBlockKind.BlockQuote, blocks[5].Kind);
        Assert.Equal(MacMarkdownBlockKind.BulletList, blocks[6].Kind);
        Assert.Equal(2, blocks[6].Items?.Count);
        Assert.Equal(MacMarkdownBlockKind.NumberedList, blocks[7].Kind);
        Assert.Equal(2, blocks[7].Items?.Count);
        Assert.Equal(MacMarkdownBlockKind.HorizontalRule, blocks[8].Kind);
        Assert.Equal(MacMarkdownBlockKind.Table, blocks[9].Kind);
        Assert.Equal(3, blocks[9].TableRows?.Count);
        Assert.Equal("MacMarkdownView", blocks[9].TableRows![2][0]);

        // 2. Inline span parsing assertions
        IReadOnlyList<MacMarkdownInlineSpan> inlines = MacMarkdownParser.ParseInlines(blocks[3].Text);
        Assert.Contains(inlines, s => s.Kind == MacMarkdownInlineKind.Bold && s.Text == "photorealistic");
        Assert.Contains(inlines, s => s.Kind == MacMarkdownInlineKind.Italic && s.Text == "macOS");
        Assert.Contains(inlines, s => s.Kind == MacMarkdownInlineKind.Code && s.Text == "LiquidGlass");
        Assert.Contains(inlines, s => s.Kind == MacMarkdownInlineKind.Link && s.Text == "Apple HIG" && s.Url == "https://developer.apple.com");

        // 3. Full document rendering in Light LiquidGlass & Dark Classic (SaveDepth == 0)
        var view = new MacMarkdownView(SampleMarkdown);
        Assert.Equal(10, view.Blocks.Count);

        RecordingCanvas fullCanvas = LayoutAndRender(view, 560f, 1500f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(fullCanvas.Records, r => r.Command == "DrawText" && r.Detail == "CSHARP");
        Assert.Contains(fullCanvas.Records, r => r.Command == "DrawText" && r.Detail == "var");
        Assert.Contains(fullCanvas.Records, r => r.Command == "DrawText" && r.Detail == "MacWindowRoot");
        Assert.Contains(fullCanvas.Records, r => r.Command == "DrawText" && r.Detail == "1.");
        Assert.Contains(fullCanvas.Records, r => r.Command == "DrawText" && r.Detail == "2.");
        Assert.Contains(fullCanvas.Records, r => r.Command == "DrawText" && r.Detail != null && r.Detail.IndexOf("MacMarkdownView", StringComparison.Ordinal) >= 0);

        LayoutAndRender(view, 560f, 1500f, MacTheme.Dark(MacVisualStyle.Classic));

        // 4. Constrained viewport scrolling via wheel, ScrollTo, and keyboard Home/End
        RecordingCanvas topViewport = LayoutAndRender(view, 520f, 220f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(view.MaxScrollOffsetY > 50f);
        Assert.Equal(0f, view.ScrollOffsetY);
        Assert.True(topViewport.HasCommand("ClipRect"));

        // Wheel scroll downward (negative DeltaY increases ScrollOffsetY)
        var wheelDown = new MacScrollEventArgs(new MacPoint(200f, 100f), deltaX: 0f, deltaY: -2f);
        view.OnScrollWheel(wheelDown);
        Assert.True(wheelDown.Handled);
        Assert.True(view.ScrollOffsetY > 0f);

        // Scroll to bottom and verify table content renders with SaveDepth == 0
        view.ScrollTo(view.MaxScrollOffsetY);
        Assert.Equal(view.MaxScrollOffsetY, view.ScrollOffsetY, precision: 2);
        RecordingCanvas bottomViewport = LayoutAndRender(view, 520f, 220f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(bottomViewport.Records, r => r.Command == "DrawText" && r.Detail != null && r.Detail.IndexOf("MacMarkdownView", StringComparison.Ordinal) >= 0);

        // Keyboard Home / End
        view.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0f, view.ScrollOffsetY);
        view.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(view.MaxScrollOffsetY, view.ScrollOffsetY, precision: 2);
    }
}

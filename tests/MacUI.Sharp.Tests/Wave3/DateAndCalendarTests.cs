using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave3;

public sealed class DateAndCalendarTests
{
    private static MacWindowRoot HostInWindow(
        MacElement content,
        float width = 920f,
        float height = 640f,
        MacTheme? theme = null)
    {
        var root = new MacWindowRoot(theme ?? MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = content
        };
        root.Measure(new MacSize(width, height));
        root.Arrange(new MacRect(0f, 0f, width, height));
        return root;
    }

    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 300f,
        float height = 300f,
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

    private static RecordingCanvas RenderRootBalanced(MacWindowRoot root)
    {
        var canvas = new RecordingCanvas();
        root.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    // -------------------------------------------------------------------------
    // 1. MacCalendar: Leap Year Accuracy (Feb 29 2024 vs Feb 28 2026)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCalendar_LeapYearFeb2024VsNonLeapFeb2026_RendersAccurateDayGrids()
    {
        var calendar = new MacCalendar
        {
            FirstDayOfWeek = DayOfWeek.Sunday,
            DisplayMonth = new DateTime(2024, 2, 1)
        };

        // 2024 is a leap year: Feb 29 is valid and rendered
        calendar.SelectDate(new DateTime(2024, 2, 29));
        Assert.Equal(new DateTime(2024, 2, 29), calendar.SelectedDate);

        RecordingCanvas leapCanvas = LayoutAndRender(calendar, 280f, 290f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(leapCanvas.Records, r => r.Command == "DrawText" && r.Detail == "February 2024");
        Assert.Contains(leapCanvas.Records, r => r.Command == "DrawText" && r.Detail == "29");

        // 2026 is not a leap year and Feb 1, 2026 is a Sunday:
        // cells 0..27 are Feb 1..28 and cells 28..41 are Mar 1..14, so "29" must not appear anywhere in the matrix.
        calendar.DisplayMonth = new DateTime(2026, 2, 1);
        calendar.SelectDate(new DateTime(2026, 2, 28));
        Assert.Equal(new DateTime(2026, 2, 28), calendar.SelectedDate);

        RecordingCanvas nonLeapCanvas = LayoutAndRender(calendar, 280f, 290f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(nonLeapCanvas.Records, r => r.Command == "DrawText" && r.Detail == "February 2026");
        Assert.Contains(nonLeapCanvas.Records, r => r.Command == "DrawText" && r.Detail == "28");
        Assert.DoesNotContain(nonLeapCanvas.Records, r => r.Command == "DrawText" && r.Detail == "29");

        // Monday-first weekday configuration also renders cleanly
        calendar.FirstDayOfWeek = DayOfWeek.Monday;
        LayoutAndRender(calendar, 280f, 290f, MacTheme.Light(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 2. MacCalendar: Month / Year / Decade View Mode Cycling & Drill-Down
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCalendar_CyclesMonthYearDecadeViewsAndDrillsDownCleanly()
    {
        var calendar = new MacCalendar
        {
            DisplayMonth = new DateTime(2025, 6, 1)
        };

        Assert.Equal(MacCalendarViewMode.Month, calendar.ViewMode);
        RecordingCanvas monthCanvas = LayoutAndRender(calendar, 280f, 290f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        DrawRecord monthTitle = monthCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "June 2025");

        // Clicking header title cycles Month -> Year
        calendar.OnPointerPressed(new MacPointerEventArgs(monthTitle.Bounds.Center, MacPointerButton.Left));
        calendar.OnPointerReleased(new MacPointerEventArgs(monthTitle.Bounds.Center, MacPointerButton.Left));
        Assert.Equal(MacCalendarViewMode.Year, calendar.ViewMode);

        // NextPage / PreviousPage in Year mode step by +/- 1 year
        calendar.NextPage();
        Assert.Equal(2026, calendar.DisplayMonth.Year);
        calendar.PreviousPage();
        Assert.Equal(2025, calendar.DisplayMonth.Year);

        RecordingCanvas yearCanvas = LayoutAndRender(calendar, 280f, 290f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        DrawRecord yearTitle = yearCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "2025");
        Assert.Contains(yearCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Jan");
        Assert.Contains(yearCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Dec");

        // Clicking header title cycles Year -> Decade
        calendar.OnPointerPressed(new MacPointerEventArgs(yearTitle.Bounds.Center, MacPointerButton.Left));
        calendar.OnPointerReleased(new MacPointerEventArgs(yearTitle.Bounds.Center, MacPointerButton.Left));
        Assert.Equal(MacCalendarViewMode.Decade, calendar.ViewMode);

        // NextPage / PreviousPage in Decade mode step by +/- 10 years
        calendar.NextPage();
        Assert.Equal(2035, calendar.DisplayMonth.Year);
        calendar.PreviousPage();
        Assert.Equal(2025, calendar.DisplayMonth.Year);

        RecordingCanvas decadeCanvas = LayoutAndRender(calendar, 280f, 290f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(decadeCanvas.Records, r => r.Command == "DrawText" && r.Detail == "2020 \u2013 2029");
        DrawRecord year2024Cell = decadeCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "2024");

        // Clicking "2024" in Decade view drills down into Year view for 2024
        calendar.OnPointerPressed(new MacPointerEventArgs(year2024Cell.Bounds.Center, MacPointerButton.Left));
        calendar.OnPointerReleased(new MacPointerEventArgs(year2024Cell.Bounds.Center, MacPointerButton.Left));
        Assert.Equal(MacCalendarViewMode.Year, calendar.ViewMode);
        Assert.Equal(2024, calendar.DisplayMonth.Year);

        // Clicking "Feb" in Year view drills down into Month view for February 2024
        RecordingCanvas year2024Canvas = LayoutAndRender(calendar, 280f, 290f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        DrawRecord febCell = year2024Canvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Feb");
        calendar.OnPointerPressed(new MacPointerEventArgs(febCell.Bounds.Center, MacPointerButton.Left));
        calendar.OnPointerReleased(new MacPointerEventArgs(febCell.Bounds.Center, MacPointerButton.Left));

        Assert.Equal(MacCalendarViewMode.Month, calendar.ViewMode);
        Assert.Equal(new DateTime(2024, 2, 1), calendar.DisplayMonth);
    }

    // -------------------------------------------------------------------------
    // 3. MacCalendar: Min/Max & IsDateDisabled Guards, GoToToday, Range Mode
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCalendar_EnforcesDisabledGuardsGoToTodayAndTwoClickRangeSelection()
    {
        var calendar = new MacCalendar
        {
            DisplayMonth = new DateTime(2025, 3, 1),
            MinDate = new DateTime(2025, 3, 5),
            MaxDate = new DateTime(2025, 3, 25),
            IsDateDisabled = d => d.DayOfWeek == DayOfWeek.Sunday
        };

        int selectedEvents = 0;
        calendar.SelectedDateChanged += _ => selectedEvents++;

        // Out-of-bounds and predicate-blackout dates are blocked
        Assert.True(calendar.IsDayDisabled(new DateTime(2025, 3, 4)));
        Assert.True(calendar.IsDayDisabled(new DateTime(2025, 3, 26)));
        Assert.True(calendar.IsDayDisabled(new DateTime(2025, 3, 9))); // Sunday
        Assert.False(calendar.IsDayDisabled(new DateTime(2025, 3, 10))); // Monday

        calendar.SelectDate(new DateTime(2025, 3, 4));
        calendar.SelectDate(new DateTime(2025, 3, 26));
        calendar.SelectDate(new DateTime(2025, 3, 9));
        Assert.Null(calendar.SelectedDate);
        Assert.Equal(0, selectedEvents);

        calendar.SelectDate(new DateTime(2025, 3, 10));
        Assert.Equal(new DateTime(2025, 3, 10), calendar.SelectedDate);
        Assert.Equal(1, selectedEvents);

        // Clear restrictions, move to another decade, and verify GoToToday()
        calendar.MinDate = null;
        calendar.MaxDate = null;
        calendar.IsDateDisabled = null;
        calendar.DisplayMonth = new DateTime(2015, 1, 1);
        calendar.ViewMode = MacCalendarViewMode.Decade;

        calendar.GoToToday();
        DateTime today = DateTime.Today;
        Assert.Equal(MacCalendarViewMode.Month, calendar.ViewMode);
        Assert.Equal(new DateTime(today.Year, today.Month, 1), calendar.DisplayMonth);
        Assert.Equal(today, calendar.SelectedDate);

        // Two-click inclusive range selection with automatic start/end ordering
        var rangeSnapshots = new List<(DateTime? Start, DateTime? End)>();
        calendar.RangeChanged += (s, e) => rangeSnapshots.Add((s, e));
        calendar.EnableRangeSelection = true;

        calendar.SelectDate(new DateTime(2025, 5, 20));
        Assert.Equal(new DateTime(2025, 5, 20), calendar.RangeStart);
        Assert.Null(calendar.RangeEnd);

        // Selecting an earlier date automatically swaps so RangeStart <= RangeEnd
        calendar.SelectDate(new DateTime(2025, 5, 12));
        Assert.Equal(new DateTime(2025, 5, 12), calendar.RangeStart);
        Assert.Equal(new DateTime(2025, 5, 20), calendar.RangeEnd);

        RecordingCanvas rangeCanvas = LayoutAndRender(calendar, 280f, 290f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(rangeCanvas.Records, r => r.Command == "DrawText" && r.Detail == "May 2025");

        // Third click begins a fresh range
        calendar.SelectDate(new DateTime(2025, 5, 25));
        Assert.Equal(new DateTime(2025, 5, 25), calendar.RangeStart);
        Assert.Null(calendar.RangeEnd);
        Assert.Equal(3, rangeSnapshots.Count);
    }

    // -------------------------------------------------------------------------
    // 4. MacDatePicker: Styles, Day Clamping, Stepping & MacPopupLayer
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDatePicker_ClampsShorterMonthsStepsSegmentsRendersAllStylesAndManagesPopupLayer()
    {
        var picker = new MacDatePicker(
            selectedDate: new DateTime(2026, 1, 31),
            style: MacDatePickerStyle.Combined);

        var dateHistory = new List<DateTime>();
        var openHistory = new List<bool>();
        picker.SelectedDateChanged += d => dateHistory.Add(d);
        picker.CalendarOpenChanged += open => openHistory.Add(open);

        // Jan 31, 2026 -> Month +1 clamps cleanly to Feb 28, 2026
        picker.ActiveSegment = 1;
        picker.IncrementActiveSegment();
        Assert.Equal(new DateTime(2026, 2, 28), picker.SelectedDate);
        Assert.Equal("2026-02-28", picker.FormattedDate);

        // Leap year Jan 31, 2024 -> Month +1 clamps to Feb 29, 2024; Year +1 clamps to Feb 28, 2025
        picker.SelectedDate = new DateTime(2024, 1, 31);
        picker.ActiveSegment = 1;
        picker.IncrementActiveSegment();
        Assert.Equal(new DateTime(2024, 2, 29), picker.SelectedDate);

        picker.ActiveSegment = 0;
        picker.IncrementActiveSegment();
        Assert.Equal(new DateTime(2025, 2, 28), picker.SelectedDate);

        // Day segment increment & decrement
        picker.ActiveSegment = 2;
        picker.IncrementActiveSegment();
        Assert.Equal(new DateTime(2025, 3, 1), picker.SelectedDate);
        picker.DecrementActiveSegment();
        Assert.Equal(new DateTime(2025, 2, 28), picker.SelectedDate);

        // Keyboard segment navigation & Up/Down stepping
        picker.OnKeyDown(new MacKeyEventArgs(MacKey.Left));  // segment 1 (Month)
        Assert.Equal(1, picker.ActiveSegment);
        picker.OnKeyDown(new MacKeyEventArgs(MacKey.Up));    // March 28, 2025
        Assert.Equal(new DateTime(2025, 3, 28), picker.SelectedDate);

        // MinDate / MaxDate bounds clamp existing & stepped dates
        picker.MinDate = new DateTime(2025, 3, 10);
        picker.MaxDate = new DateTime(2025, 3, 20);
        Assert.Equal(new DateTime(2025, 3, 20), picker.SelectedDate);
        picker.ActiveSegment = 2;
        picker.IncrementActiveSegment();
        Assert.Equal(new DateTime(2025, 3, 20), picker.SelectedDate);

        // Render all three styles (TextualStepper, Graphical, Combined) with SaveDepth == 0
        picker.Style = MacDatePickerStyle.TextualStepper;
        RecordingCanvas textualCanvas = LayoutAndRender(picker, 190f, 30f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(textualCanvas.Records, r => r.Command == "DrawText" && r.Detail == "2025");

        picker.Style = MacDatePickerStyle.Graphical;
        RecordingCanvas graphicalCanvas = LayoutAndRender(picker, 280f, 290f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(graphicalCanvas.Records, r => r.Command == "DrawText" && r.Detail == "March 2025");

        // Combined style opening frosted calendar popover via MacPopupLayer
        picker.Style = MacDatePickerStyle.Combined;
        MacWindowRoot root = HostInWindow(picker);
        picker.OpenCalendar();
        Assert.True(picker.IsCalendarOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);

        RecordingCanvas openRootCanvas = RenderRootBalanced(root);
        Assert.True(openRootCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(openRootCanvas.Records, r => r.Command == "DrawText" && r.Detail == "March 2025");

        // Escape on PopupLayer closes calendar cleanly
        var esc = new MacKeyEventArgs(MacKey.Escape);
        root.PopupLayer.OnKeyDown(esc);
        Assert.True(esc.Handled);
        Assert.False(picker.IsCalendarOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.Equal(new[] { true, false }, openHistory);
        Assert.True(dateHistory.Count >= 5);
    }

    // -------------------------------------------------------------------------
    // 5. MacDateRangePicker: Dual-Month Popup, SetRange & Clear
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDateRangePicker_SetsNormalizesClearsRangeAndRendersDualMonthPopup()
    {
        var rangePicker = new MacDateRangePicker
        {
            PlaceholderStart = "Start date",
            PlaceholderEnd = "End date"
        };

        var rangeEvents = new List<(DateTime? Start, DateTime? End)>();
        var openEvents = new List<bool>();
        rangePicker.RangeChanged += (s, e) => rangeEvents.Add((s, e));
        rangePicker.OpenChanged += open => openEvents.Add(open);

        MacWindowRoot root = HostInWindow(rangePicker, 960f, 680f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        // Initial placeholder state
        RecordingCanvas emptyCanvas = RenderRootBalanced(root);
        Assert.Contains(emptyCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Start date");
        Assert.Contains(emptyCanvas.Records, r => r.Command == "DrawText" && r.Detail == "End date");

        // SetRange with reversed arguments normalizes StartDate <= EndDate
        rangePicker.SetRange(new DateTime(2025, 8, 22), new DateTime(2025, 8, 10));
        Assert.Equal(new DateTime(2025, 8, 10), rangePicker.StartDate);
        Assert.Equal(new DateTime(2025, 8, 22), rangePicker.EndDate);
        Assert.Single(rangeEvents);
        Assert.Equal((new DateTime(2025, 8, 10), new DateTime(2025, 8, 22)), rangeEvents[0]);

        // Open dual-month frosted popup in MacPopupLayer
        rangePicker.OpenDropDown();
        Assert.True(rangePicker.IsOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);

        RecordingCanvas popupCanvas = RenderRootBalanced(root);
        Assert.True(popupCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(popupCanvas.Records, r => r.Command == "DrawText" && r.Detail == "August 2025");
        Assert.Contains(popupCanvas.Records, r => r.Command == "DrawText" && r.Detail == "September 2025");
        Assert.Contains(popupCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Today");
        Assert.Contains(popupCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Clear");
        Assert.Contains(popupCanvas.Records, r => r.Command == "DrawText" && r.Detail != null && r.Detail.IndexOf("13 days", StringComparison.Ordinal) >= 0);

        // Dark mode dual-month render stays balanced
        rangePicker.LocalTheme = MacTheme.Dark(MacVisualStyle.LiquidGlass);
        RenderRootBalanced(root);

        // Clear() resets both dates and fires RangeChanged(null, null)
        rangePicker.Clear();
        Assert.Null(rangePicker.StartDate);
        Assert.Null(rangePicker.EndDate);
        Assert.Equal(2, rangeEvents.Count);
        Assert.Equal((null, null), rangeEvents[1]);

        // CloseDropDown() removes popup cleanly from MacPopupLayer
        rangePicker.CloseDropDown();
        Assert.False(rangePicker.IsOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.Equal(new[] { true, false }, openEvents);
    }
}

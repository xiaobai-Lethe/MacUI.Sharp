using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Active navigation granularity displayed by <see cref="MacCalendar"/>.
/// </summary>
public enum MacCalendarViewMode
{
    /// <summary>
    /// Standard 7-column, 6-row day grid for a single month.
    /// </summary>
    Month = 0,

    /// <summary>
    /// 3x4 grid of the 12 months within the displayed year.
    /// </summary>
    Year = 1,

    /// <summary>
    /// 3x4 grid spanning a 10-year decade (plus leading/trailing boundary years).
    /// </summary>
    Decade = 2
}

/// <summary>
/// Authentic Apple macOS Sequoia &amp; Liquid Glass graphical calendar control featuring
/// Month, Year, and Decade drill-down navigation, Today pill, single-date and continuous-capsule
/// date range selection, disabled/bounded dates, full leap-year Gregorian accuracy, and
/// complete keyboard arrow navigation.
/// </summary>
public sealed class MacCalendar : MacElement
{
    private const float DefaultWidth = 268f;
    private const float DefaultHeight = 282f;
    private const float HeaderHeight = 32f;
    private const float WeekdayRowHeight = 22f;
    private const float HeaderGap = 6f;
    private const float NavButtonSize = 24f;
    private const float NavButtonGap = 3f;
    private const int MonthRows = 6;
    private const int MonthCols = 7;
    private const int TotalDayCells = MonthRows * MonthCols;

    private enum CalendarHitKind
    {
        None = 0,
        TitleButton = 1,
        TodayButton = 2,
        PrevButton = 3,
        NextButton = 4,
        GridCell = 5
    }

    private readonly struct CalendarLayout
    {
        public CalendarLayout(
            MacRect content,
            MacRect header,
            MacRect titleButton,
            MacRect todayButton,
            MacRect prevButton,
            MacRect nextButton,
            MacRect weekdayRow,
            float separatorY,
            MacRect grid)
        {
            Content = content;
            Header = header;
            TitleButton = titleButton;
            TodayButton = todayButton;
            PrevButton = prevButton;
            NextButton = nextButton;
            WeekdayRow = weekdayRow;
            SeparatorY = separatorY;
            Grid = grid;
        }

        public MacRect Content { get; }
        public MacRect Header { get; }
        public MacRect TitleButton { get; }
        public MacRect TodayButton { get; }
        public MacRect PrevButton { get; }
        public MacRect NextButton { get; }
        public MacRect WeekdayRow { get; }
        public float SeparatorY { get; }
        public MacRect Grid { get; }
    }

    private DateTime _displayMonth;
    private DateTime? _selectedDate;
    private DateTime? _rangeStart;
    private DateTime? _rangeEnd;
    private bool _enableRangeSelection;
    private DateTime? _minDate;
    private DateTime? _maxDate;
    private Func<DateTime, bool>? _isDateDisabled;
    private MacCalendarViewMode _viewMode = MacCalendarViewMode.Month;
    private DayOfWeek _firstDayOfWeek = DayOfWeek.Sunday;

    private DateTime _focusedDate;
    private CalendarHitKind _hoveredKind = CalendarHitKind.None;
    private int _hoveredCellIndex = -1;
    private DateTime? _hoveredDate;
    private CalendarHitKind _pressedKind = CalendarHitKind.None;
    private int _pressedCellIndex = -1;

    private DateTime? _externalHoverDate;
    private bool _suppressCardChrome;
    private bool _showTodayButton = true;
    private bool _showPrevButton = true;
    private bool _showNextButton = true;
    private bool _syncDisplayMonthOnSelect = true;
    private bool _hideOutOfMonthRangeBand;

    /// <summary>
    /// Raised whenever <see cref="SelectedDate"/> changes.
    /// </summary>
    public event Action<DateTime?>? SelectedDateChanged;

    /// <summary>
    /// Raised whenever <see cref="RangeStart"/> or <see cref="RangeEnd"/> changes.
    /// </summary>
    public event Action<DateTime?, DateTime?>? RangeChanged;

    /// <summary>
    /// Raised whenever <see cref="DisplayMonth"/> navigates to a different month or year.
    /// </summary>
    public event Action<DateTime>? DisplayMonthChanged;

    internal event Action<DateTime?>? HoveredDateChanged;
    internal event Action<DateTime>? DateActivated;

    public MacCalendar()
    {
        DateTime today = MacDateChrome.NormalizeDate(DateTime.Today);
        _displayMonth = MacDateChrome.FirstOfMonth(today);
        _focusedDate = today;
        Padding = new MacThickness(12f, 11f, 12f, 11f);
        MinWidth = 224f;
        MinHeight = 236f;
        IsFocusable = true;
        Cursor = MacCursorType.Arrow;
    }

    /// <summary>
    /// First day of the month currently displayed by the calendar.
    /// </summary>
    public DateTime DisplayMonth
    {
        get => _displayMonth;
        set
        {
            DateTime first = MacDateChrome.FirstOfMonth(value);
            if (first == _displayMonth)
                return;

            _displayMonth = first;
            if (!MacDateChrome.IsSameMonth(_focusedDate, _displayMonth))
            {
                int day = Math.Min(_focusedDate.Day, DateTime.DaysInMonth(_displayMonth.Year, _displayMonth.Month));
                _focusedDate = new DateTime(_displayMonth.Year, _displayMonth.Month, day);
            }

            InvalidateVisual();
            DisplayMonthChanged?.Invoke(_displayMonth);
        }
    }

    /// <summary>
    /// Currently selected single date (normalized to date-only), or <see langword="null"/> when none is selected.
    /// </summary>
    public DateTime? SelectedDate
    {
        get => _selectedDate;
        set
        {
            DateTime? normalized = value.HasValue ? MacDateChrome.NormalizeDate(value.Value) : null;
            if (normalized.HasValue && IsDayDisabled(normalized.Value))
                return;

            if (MacDateChrome.IsSameDay(_selectedDate, normalized))
                return;

            _selectedDate = normalized;
            if (normalized.HasValue)
            {
                _focusedDate = normalized.Value;
                if (_syncDisplayMonthOnSelect)
                {
                    DateTime targetMonth = MacDateChrome.FirstOfMonth(normalized.Value);
                    if (targetMonth != _displayMonth)
                    {
                        _displayMonth = targetMonth;
                        DisplayMonthChanged?.Invoke(_displayMonth);
                    }
                }
            }

            InvalidateVisual();
            SelectedDateChanged?.Invoke(_selectedDate);
        }
    }

    /// <summary>
    /// Inclusive start date of the highlighted date range when <see cref="EnableRangeSelection"/> is enabled.
    /// </summary>
    public DateTime? RangeStart
    {
        get => _rangeStart;
        set
        {
            DateTime? normalized = value.HasValue ? MacDateChrome.NormalizeDate(value.Value) : null;
            if (MacDateChrome.IsSameDay(_rangeStart, normalized))
                return;

            _rangeStart = normalized;
            if (_rangeStart.HasValue && _rangeEnd.HasValue && _rangeStart.Value > _rangeEnd.Value)
            {
                DateTime tmp = _rangeStart.Value;
                _rangeStart = _rangeEnd.Value;
                _rangeEnd = tmp;
            }

            InvalidateVisual();
            RangeChanged?.Invoke(_rangeStart, _rangeEnd);
        }
    }

    /// <summary>
    /// Inclusive end date of the highlighted date range when <see cref="EnableRangeSelection"/> is enabled.
    /// </summary>
    public DateTime? RangeEnd
    {
        get => _rangeEnd;
        set
        {
            DateTime? normalized = value.HasValue ? MacDateChrome.NormalizeDate(value.Value) : null;
            if (MacDateChrome.IsSameDay(_rangeEnd, normalized))
                return;

            _rangeEnd = normalized;
            if (_rangeStart.HasValue && _rangeEnd.HasValue && _rangeStart.Value > _rangeEnd.Value)
            {
                DateTime tmp = _rangeStart.Value;
                _rangeStart = _rangeEnd.Value;
                _rangeEnd = tmp;
            }

            InvalidateVisual();
            RangeChanged?.Invoke(_rangeStart, _rangeEnd);
        }
    }

    /// <summary>
    /// Enables two-click inclusive range selection with continuous translucent accent capsule highlighting.
    /// </summary>
    public bool EnableRangeSelection
    {
        get => _enableRangeSelection;
        set
        {
            if (_enableRangeSelection == value)
                return;
            _enableRangeSelection = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional minimum selectable date (inclusive). Days earlier than this date are muted and non-interactive.
    /// </summary>
    public DateTime? MinDate
    {
        get => _minDate;
        set
        {
            DateTime? normalized = value.HasValue ? MacDateChrome.NormalizeDate(value.Value) : null;
            if (MacDateChrome.IsSameDay(_minDate, normalized))
                return;
            _minDate = normalized;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional maximum selectable date (inclusive). Days later than this date are muted and non-interactive.
    /// </summary>
    public DateTime? MaxDate
    {
        get => _maxDate;
        set
        {
            DateTime? normalized = value.HasValue ? MacDateChrome.NormalizeDate(value.Value) : null;
            if (MacDateChrome.IsSameDay(_maxDate, normalized))
                return;
            _maxDate = normalized;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional predicate returning <see langword="true"/> for custom blackout/disabled dates.
    /// </summary>
    public Func<DateTime, bool>? IsDateDisabled
    {
        get => _isDateDisabled;
        set
        {
            _isDateDisabled = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Active calendar view granularity (<see cref="MacCalendarViewMode.Month"/>,
    /// <see cref="MacCalendarViewMode.Year"/>, or <see cref="MacCalendarViewMode.Decade"/>).
    /// </summary>
    public MacCalendarViewMode ViewMode
    {
        get => _viewMode;
        set
        {
            if (_viewMode == value)
                return;
            _viewMode = value;
            _hoveredKind = CalendarHitKind.None;
            _hoveredCellIndex = -1;
            SetHoveredDate(null);
            InvalidateVisual();
        }
    }

    /// <summary>
    /// First day displayed in the leftmost column of the weekday header and day matrix.
    /// Defaults to <see cref="DayOfWeek.Sunday"/>.
    /// </summary>
    public DayOfWeek FirstDayOfWeek
    {
        get => _firstDayOfWeek;
        set
        {
            if (_firstDayOfWeek == value)
                return;
            _firstDayOfWeek = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Currently focused keyboard navigation date within the calendar.
    /// </summary>
    public DateTime FocusedDate => _focusedDate;

    internal bool SuppressCardChrome
    {
        get => _suppressCardChrome;
        set
        {
            if (_suppressCardChrome == value) return;
            _suppressCardChrome = value;
            InvalidateVisual();
        }
    }

    internal bool ShowTodayButton
    {
        get => _showTodayButton;
        set
        {
            if (_showTodayButton == value) return;
            _showTodayButton = value;
            InvalidateVisual();
        }
    }

    internal bool ShowPrevButton
    {
        get => _showPrevButton;
        set
        {
            if (_showPrevButton == value) return;
            _showPrevButton = value;
            InvalidateVisual();
        }
    }

    internal bool ShowNextButton
    {
        get => _showNextButton;
        set
        {
            if (_showNextButton == value) return;
            _showNextButton = value;
            InvalidateVisual();
        }
    }

    internal bool SyncDisplayMonthOnSelect
    {
        get => _syncDisplayMonthOnSelect;
        set => _syncDisplayMonthOnSelect = value;
    }

    internal bool HideOutOfMonthRangeBand
    {
        get => _hideOutOfMonthRangeBand;
        set
        {
            if (_hideOutOfMonthRangeBand == value) return;
            _hideOutOfMonthRangeBand = value;
            InvalidateVisual();
        }
    }

    internal DateTime? ExternalHoverDate
    {
        get => _externalHoverDate;
        set
        {
            DateTime? normalized = value.HasValue ? MacDateChrome.NormalizeDate(value.Value) : null;
            if (MacDateChrome.IsSameDay(_externalHoverDate, normalized))
                return;
            _externalHoverDate = normalized;
            InvalidateVisual();
        }
    }

    internal void SetDisplayMonthSilent(DateTime month)
    {
        DateTime first = MacDateChrome.FirstOfMonth(month);
        if (first == _displayMonth)
            return;

        _displayMonth = first;
        if (!MacDateChrome.IsSameMonth(_focusedDate, _displayMonth))
        {
            int day = Math.Min(_focusedDate.Day, DateTime.DaysInMonth(_displayMonth.Year, _displayMonth.Month));
            _focusedDate = new DateTime(_displayMonth.Year, _displayMonth.Month, day);
        }
        InvalidateVisual();
    }

    internal void SetRangeSilent(DateTime? start, DateTime? end)
    {
        DateTime? ns = start.HasValue ? MacDateChrome.NormalizeDate(start.Value) : null;
        DateTime? ne = end.HasValue ? MacDateChrome.NormalizeDate(end.Value) : null;
        if (ns.HasValue && ne.HasValue && ns.Value > ne.Value)
        {
            DateTime tmp = ns.Value;
            ns = ne.Value;
            ne = tmp;
        }

        if (MacDateChrome.IsSameDay(_rangeStart, ns) && MacDateChrome.IsSameDay(_rangeEnd, ne))
            return;

        _rangeStart = ns;
        _rangeEnd = ne;
        InvalidateVisual();
    }

    internal void SetSelectedDateSilent(DateTime? date)
    {
        DateTime? nd = date.HasValue ? MacDateChrome.NormalizeDate(date.Value) : null;
        if (MacDateChrome.IsSameDay(_selectedDate, nd))
            return;
        _selectedDate = nd;
        if (nd.HasValue)
            _focusedDate = nd.Value;
        InvalidateVisual();
    }

    /// <summary>
    /// Selects <paramref name="date"/> if it is within [<see cref="MinDate"/>, <see cref="MaxDate"/>]
    /// and not excluded by <see cref="IsDateDisabled"/>. Supports both single-date and range selection modes.
    /// </summary>
    public void SelectDate(DateTime date)
    {
        DateTime normalized = MacDateChrome.NormalizeDate(date);
        if (IsDayDisabled(normalized))
            return;

        _focusedDate = normalized;
        if (_syncDisplayMonthOnSelect)
        {
            DateTime targetMonth = MacDateChrome.FirstOfMonth(normalized);
            if (targetMonth != _displayMonth)
            {
                _displayMonth = targetMonth;
                DisplayMonthChanged?.Invoke(_displayMonth);
            }
        }

        if (!_enableRangeSelection)
        {
            bool changed = !MacDateChrome.IsSameDay(_selectedDate, normalized);
            _selectedDate = normalized;
            InvalidateVisual();

            if (changed)
                SelectedDateChanged?.Invoke(_selectedDate);
            DateActivated?.Invoke(normalized);
            return;
        }

        // Two-click inclusive range selection state machine
        DateTime? nextStart;
        DateTime? nextEnd;

        if (!_rangeStart.HasValue || _rangeEnd.HasValue)
        {
            nextStart = normalized;
            nextEnd = null;
        }
        else if (normalized < _rangeStart.Value)
        {
            nextStart = normalized;
            nextEnd = _rangeStart.Value;
        }
        else
        {
            nextStart = _rangeStart.Value;
            nextEnd = normalized;
        }

        bool rangeChanged = !MacDateChrome.IsSameDay(_rangeStart, nextStart) ||
                            !MacDateChrome.IsSameDay(_rangeEnd, nextEnd);
        bool selectedChanged = !MacDateChrome.IsSameDay(_selectedDate, normalized);

        _rangeStart = nextStart;
        _rangeEnd = nextEnd;
        _selectedDate = normalized;

        InvalidateVisual();

        if (selectedChanged)
            SelectedDateChanged?.Invoke(_selectedDate);
        if (rangeChanged)
            RangeChanged?.Invoke(_rangeStart, _rangeEnd);
        DateActivated?.Invoke(normalized);
    }

    /// <summary>
    /// Advances the calendar by one page according to <see cref="ViewMode"/>
    /// (+1 month in Month mode, +1 year in Year mode, +10 years in Decade mode).
    /// </summary>
    public void NextPage()
    {
        DateTime next = _viewMode switch
        {
            MacCalendarViewMode.Year => MacDateChrome.SafeAddYears(_displayMonth, 1),
            MacCalendarViewMode.Decade => MacDateChrome.SafeAddYears(_displayMonth, 10),
            _ => MacDateChrome.SafeAddMonths(_displayMonth, 1)
        };
        DisplayMonth = MacDateChrome.FirstOfMonth(next);
    }

    /// <summary>
    /// Moves the calendar back by one page according to <see cref="ViewMode"/>
    /// (-1 month in Month mode, -1 year in Year mode, -10 years in Decade mode).
    /// </summary>
    public void PreviousPage()
    {
        DateTime prev = _viewMode switch
        {
            MacCalendarViewMode.Year => MacDateChrome.SafeAddYears(_displayMonth, -1),
            MacCalendarViewMode.Decade => MacDateChrome.SafeAddYears(_displayMonth, -10),
            _ => MacDateChrome.SafeAddMonths(_displayMonth, -1)
        };
        DisplayMonth = MacDateChrome.FirstOfMonth(prev);
    }

    /// <summary>
    /// Navigates directly to the current system month in <see cref="MacCalendarViewMode.Month"/> view
    /// and selects <see cref="DateTime.Today"/> when enabled.
    /// </summary>
    public void GoToToday()
    {
        DateTime today = MacDateChrome.NormalizeDate(DateTime.Today);
        _viewMode = MacCalendarViewMode.Month;
        _focusedDate = today;
        DisplayMonth = MacDateChrome.FirstOfMonth(today);

        if (!IsDayDisabled(today))
        {
            SelectDate(today);
        }
        else
        {
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Evaluates whether <paramref name="date"/> is disabled by <see cref="MinDate"/>,
    /// <see cref="MaxDate"/>, or <see cref="IsDateDisabled"/>.
    /// </summary>
    public bool IsDayDisabled(DateTime date)
    {
        DateTime normalized = MacDateChrome.NormalizeDate(date);
        if (!MacDateChrome.IsWithinBounds(normalized, _minDate, _maxDate))
            return true;

        return _isDateDisabled != null && _isDateDisabled(normalized);
    }

    private bool IsMonthDisabled(int year, int month)
    {
        DateTime first = new DateTime(year, month, 1);
        DateTime last = new DateTime(year, month, DateTime.DaysInMonth(year, month));

        if (_minDate.HasValue && last < _minDate.Value)
            return true;
        if (_maxDate.HasValue && first > _maxDate.Value)
            return true;

        return false;
    }

    private bool IsYearDisabled(int year)
    {
        if (year < 1 || year > 9999)
            return true;
        if (_minDate.HasValue && year < _minDate.Value.Year)
            return true;
        if (_maxDate.HasValue && year > _maxDate.Value.Year)
            return true;

        return false;
    }

    private DateTime? GetCellDate(int cellIndex)
    {
        if (cellIndex < 0 || cellIndex >= TotalDayCells)
            return null;

        int offset = ((int)_displayMonth.DayOfWeek - (int)_firstDayOfWeek + 7) % 7;
        int delta = cellIndex - offset;

        if (_displayMonth.Year == 1 && _displayMonth.Month == 1 && delta < 0)
            return null;
        if (_displayMonth.Year == 9999 && _displayMonth.Month == 12 && delta >= 31)
            return null;

        return _displayMonth.AddDays(delta);
    }

    private int GetDecadeStartYear() => (_displayMonth.Year / 10) * 10;

    private string BuildHeaderTitle()
    {
        switch (_viewMode)
        {
            case MacCalendarViewMode.Year:
                return MacDateChrome.FormatYearHeader(_displayMonth.Year);

            case MacCalendarViewMode.Decade:
            {
                int start = GetDecadeStartYear();
                int displayStart = Math.Max(1, start);
                int displayEnd = Math.Min(9999, start + 9);
                return $"{displayStart} \u2013 {displayEnd}";
            }

            default:
                return MacDateChrome.FormatMonthYearHeader(_displayMonth);
        }
    }

    private CalendarLayout ComputeLayout(MacRect bounds)
    {
        MacRect content = bounds.Deflate(Padding);
        if (content.IsEmpty)
        {
            return new CalendarLayout(
                MacRect.Empty, MacRect.Empty, MacRect.Empty, MacRect.Empty,
                MacRect.Empty, MacRect.Empty, MacRect.Empty, 0f, MacRect.Empty);
        }

        MacRect header = new(content.X, content.Y, content.Width, Math.Min(HeaderHeight, content.Height));

        float rightCursor = header.Right;
        float navY = header.Y + (header.Height - NavButtonSize) * 0.5f;

        MacRect nextBtn = MacRect.Empty;
        if (_showNextButton)
        {
            nextBtn = new MacRect(rightCursor - NavButtonSize, navY, NavButtonSize, NavButtonSize);
            rightCursor = nextBtn.Left - NavButtonGap;
        }

        MacRect prevBtn = MacRect.Empty;
        if (_showPrevButton)
        {
            prevBtn = new MacRect(rightCursor - NavButtonSize, navY, NavButtonSize, NavButtonSize);
            rightCursor = prevBtn.Left - 6f;
        }

        MacTheme theme = EffectiveTheme;
        MacRect todayBtn = MacRect.Empty;
        if (_showTodayButton)
        {
            const float todayH = 22f;
            string todayText = MacDateChrome.GetTodayLabel();
            MacTextStyle todayMeasureStyle = theme.Typography.Subheadline with { FontSize = 11f, Weight = MacFontWeight.Medium };
            float todayW = Math.Max(46f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(todayText, todayMeasureStyle)) + 16f);
            float todayY = header.Y + (header.Height - todayH) * 0.5f;
            todayBtn = new MacRect(rightCursor - todayW, todayY, todayW, todayH);
            rightCursor = todayBtn.Left - 6f;
        }

        float titleAvailW = Math.Max(40f, rightCursor - header.X);
        MacTextStyle titleStyle = theme.Typography.Headline with { FontSize = 13.5f, Weight = MacFontWeight.SemiBold };
        float measuredTitle = MacTextMetrics.MeasureSingleLineWidth(BuildHeaderTitle(), titleStyle) + 18f;
        float titleW = Math.Min(titleAvailW, Math.Max(74f, measuredTitle));
        float titleH = 26f;
        MacRect titleBtn = new(header.X, header.Y + (header.Height - titleH) * 0.5f, titleW, titleH);

        float afterHeaderY = header.Bottom + HeaderGap;
        MacRect weekdayRow = MacRect.Empty;
        float sepY = afterHeaderY;
        float gridTop = afterHeaderY;

        if (_viewMode == MacCalendarViewMode.Month)
        {
            weekdayRow = new MacRect(content.X, afterHeaderY, content.Width, WeekdayRowHeight);
            sepY = weekdayRow.Bottom + 2f;
            gridTop = sepY + 4f;
        }
        else
        {
            sepY = afterHeaderY;
            gridTop = sepY + 8f;
        }

        MacRect grid = new(content.X, gridTop, content.Width, Math.Max(0f, content.Bottom - gridTop));
        return new CalendarLayout(content, header, titleBtn, todayBtn, prevBtn, nextBtn, weekdayRow, sepY, grid);
    }

    private MacRect GetGridCellRect(MacRect grid, int index, int rows, int cols)
    {
        if (grid.IsEmpty || rows <= 0 || cols <= 0)
            return MacRect.Empty;

        int row = index / cols;
        int col = index % cols;
        float cellW = grid.Width / cols;
        float cellH = grid.Height / rows;
        return new MacRect(grid.X + col * cellW, grid.Y + row * cellH, cellW, cellH);
    }

    private (CalendarHitKind Kind, int CellIndex, DateTime? CellDate) HitTestInteractive(MacPoint point)
    {
        if (Bounds.IsEmpty || !Bounds.Contains(point))
            return (CalendarHitKind.None, -1, null);

        CalendarLayout layout = ComputeLayout(Bounds);

        if (!layout.TitleButton.IsEmpty && layout.TitleButton.Contains(point))
            return (CalendarHitKind.TitleButton, -1, null);
        if (!layout.TodayButton.IsEmpty && layout.TodayButton.Contains(point))
            return (CalendarHitKind.TodayButton, -1, null);
        if (!layout.PrevButton.IsEmpty && layout.PrevButton.Contains(point))
            return (CalendarHitKind.PrevButton, -1, null);
        if (!layout.NextButton.IsEmpty && layout.NextButton.Contains(point))
            return (CalendarHitKind.NextButton, -1, null);

        if (!layout.Grid.IsEmpty && layout.Grid.Contains(point))
        {
            int rows = _viewMode == MacCalendarViewMode.Month ? MonthRows : 4;
            int cols = _viewMode == MacCalendarViewMode.Month ? MonthCols : 3;

            int col = MathHelper.Clamp((int)((point.X - layout.Grid.X) / (layout.Grid.Width / cols)), 0, cols - 1);
            int row = MathHelper.Clamp((int)((point.Y - layout.Grid.Y) / (layout.Grid.Height / rows)), 0, rows - 1);
            int idx = row * cols + col;

            if (_viewMode == MacCalendarViewMode.Month)
            {
                DateTime? cellDate = GetCellDate(idx);
                if (cellDate.HasValue && !IsDayDisabled(cellDate.Value))
                    return (CalendarHitKind.GridCell, idx, cellDate);
                return (CalendarHitKind.None, -1, null);
            }

            if (_viewMode == MacCalendarViewMode.Year)
            {
                int month = idx + 1;
                if (!IsMonthDisabled(_displayMonth.Year, month))
                    return (CalendarHitKind.GridCell, idx, null);
                return (CalendarHitKind.None, -1, null);
            }

            // Decade view: 12 cells from decadeStart - 1 .. decadeStart + 10
            int year = GetDecadeStartYear() - 1 + idx;
            if (!IsYearDisabled(year))
                return (CalendarHitKind.GridCell, idx, null);
        }

        return (CalendarHitKind.None, -1, null);
    }

    private void SetHoveredDate(DateTime? date)
    {
        if (MacDateChrome.IsSameDay(_hoveredDate, date))
            return;

        _hoveredDate = date;
        HoveredDateChanged?.Invoke(_hoveredDate);
    }

    private void CycleViewMode()
    {
        ViewMode = _viewMode switch
        {
            MacCalendarViewMode.Month => MacCalendarViewMode.Year,
            MacCalendarViewMode.Year => MacCalendarViewMode.Decade,
            _ => MacCalendarViewMode.Month
        };
    }

    private void ActivateGridCell(int cellIndex)
    {
        if (_viewMode == MacCalendarViewMode.Month)
        {
            DateTime? cellDate = GetCellDate(cellIndex);
            if (cellDate.HasValue && !IsDayDisabled(cellDate.Value))
            {
                SelectDate(cellDate.Value);
            }
            return;
        }

        if (_viewMode == MacCalendarViewMode.Year)
        {
            int month = MathHelper.Clamp(cellIndex + 1, 1, 12);
            if (!IsMonthDisabled(_displayMonth.Year, month))
            {
                _viewMode = MacCalendarViewMode.Month;
                DisplayMonth = new DateTime(_displayMonth.Year, month, 1);
                InvalidateVisual();
            }
            return;
        }

        // Decade mode -> drill down into Year mode
        int year = GetDecadeStartYear() - 1 + cellIndex;
        if (!IsYearDisabled(year))
        {
            _viewMode = MacCalendarViewMode.Year;
            DisplayMonth = new DateTime(year, _displayMonth.Month, 1);
            InvalidateVisual();
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        (CalendarHitKind kind, int cellIdx, DateTime? cellDate) = HitTestInteractive(e.Position);
        bool changed = kind != _hoveredKind || cellIdx != _hoveredCellIndex;

        _hoveredKind = kind;
        _hoveredCellIndex = cellIdx;
        SetHoveredDate(cellDate);
        Cursor = kind != CalendarHitKind.None ? MacCursorType.Hand : MacCursorType.Arrow;

        if (changed)
            InvalidateVisual();
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        bool hadHover = _hoveredKind != CalendarHitKind.None || _hoveredCellIndex >= 0 || _hoveredDate.HasValue;
        _hoveredKind = CalendarHitKind.None;
        _hoveredCellIndex = -1;
        SetHoveredDate(null);
        Cursor = MacCursorType.Arrow;

        if (hadHover)
            InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        (CalendarHitKind kind, int cellIdx, DateTime? cellDate) = HitTestInteractive(e.Position);
        _hoveredKind = kind;
        _hoveredCellIndex = cellIdx;
        SetHoveredDate(cellDate);

        if (kind == CalendarHitKind.None)
        {
            e.Handled = true;
            return;
        }

        _pressedKind = kind;
        _pressedCellIndex = cellIdx;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedKind == CalendarHitKind.None)
            return;

        CalendarHitKind pressedKind = _pressedKind;
        int pressedCell = _pressedCellIndex;
        _pressedKind = CalendarHitKind.None;
        _pressedCellIndex = -1;
        e.Handled = true;

        (CalendarHitKind currentKind, int currentCell, _) = HitTestInteractive(e.Position);
        if (IsEnabled && currentKind == pressedKind && currentCell == pressedCell)
        {
            switch (pressedKind)
            {
                case CalendarHitKind.TitleButton:
                    CycleViewMode();
                    break;

                case CalendarHitKind.TodayButton:
                    GoToToday();
                    break;

                case CalendarHitKind.PrevButton:
                    PreviousPage();
                    break;

                case CalendarHitKind.NextButton:
                    NextPage();
                    break;

                case CalendarHitKind.GridCell:
                    ActivateGridCell(pressedCell);
                    break;
            }
        }

        InvalidateVisual();
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f)
            return;

        if (e.DeltaY > 0f)
            PreviousPage();
        else
            NextPage();

        e.Handled = true;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || e == null)
            return;

        bool shift = (e.Modifiers & MacKeyModifiers.Shift) != 0;

        if (_viewMode == MacCalendarViewMode.Month)
        {
            switch (e.Key)
            {
                case MacKey.Left:
                    MoveFocusedDate(MacDateChrome.SafeAddDays(_focusedDate, -1));
                    e.Handled = true;
                    break;

                case MacKey.Right:
                    MoveFocusedDate(MacDateChrome.SafeAddDays(_focusedDate, 1));
                    e.Handled = true;
                    break;

                case MacKey.Up:
                    MoveFocusedDate(MacDateChrome.SafeAddDays(_focusedDate, -7));
                    e.Handled = true;
                    break;

                case MacKey.Down:
                    MoveFocusedDate(MacDateChrome.SafeAddDays(_focusedDate, 7));
                    e.Handled = true;
                    break;

                case MacKey.PageUp:
                    MoveFocusedDate(shift
                        ? MacDateChrome.SafeAddYears(_focusedDate, -1)
                        : MacDateChrome.SafeAddMonths(_focusedDate, -1));
                    e.Handled = true;
                    break;

                case MacKey.PageDown:
                    MoveFocusedDate(shift
                        ? MacDateChrome.SafeAddYears(_focusedDate, 1)
                        : MacDateChrome.SafeAddMonths(_focusedDate, 1));
                    e.Handled = true;
                    break;

                case MacKey.Home:
                    MoveFocusedDate(new DateTime(_displayMonth.Year, _displayMonth.Month, 1));
                    e.Handled = true;
                    break;

                case MacKey.End:
                    MoveFocusedDate(new DateTime(
                        _displayMonth.Year,
                        _displayMonth.Month,
                        DateTime.DaysInMonth(_displayMonth.Year, _displayMonth.Month)));
                    e.Handled = true;
                    break;

                case MacKey.Enter:
                case MacKey.Space:
                    SelectDate(_focusedDate);
                    e.Handled = true;
                    break;

                case MacKey.T:
                    GoToToday();
                    e.Handled = true;
                    break;
            }
            return;
        }

        if (_viewMode == MacCalendarViewMode.Year)
        {
            switch (e.Key)
            {
                case MacKey.Left:
                    DisplayMonth = MacDateChrome.FirstOfMonth(MacDateChrome.SafeAddMonths(_displayMonth, -1));
                    e.Handled = true;
                    break;

                case MacKey.Right:
                    DisplayMonth = MacDateChrome.FirstOfMonth(MacDateChrome.SafeAddMonths(_displayMonth, 1));
                    e.Handled = true;
                    break;

                case MacKey.Up:
                    DisplayMonth = MacDateChrome.FirstOfMonth(MacDateChrome.SafeAddMonths(_displayMonth, -3));
                    e.Handled = true;
                    break;

                case MacKey.Down:
                    DisplayMonth = MacDateChrome.FirstOfMonth(MacDateChrome.SafeAddMonths(_displayMonth, 3));
                    e.Handled = true;
                    break;

                case MacKey.PageUp:
                    PreviousPage();
                    e.Handled = true;
                    break;

                case MacKey.PageDown:
                    NextPage();
                    e.Handled = true;
                    break;

                case MacKey.Enter:
                case MacKey.Space:
                    if (!IsMonthDisabled(_displayMonth.Year, _displayMonth.Month))
                        ViewMode = MacCalendarViewMode.Month;
                    e.Handled = true;
                    break;

                case MacKey.Escape:
                    ViewMode = MacCalendarViewMode.Month;
                    e.Handled = true;
                    break;
            }
            return;
        }

        // Decade view keyboard navigation
        switch (e.Key)
        {
            case MacKey.Left:
                DisplayMonth = MacDateChrome.FirstOfMonth(MacDateChrome.SafeAddYears(_displayMonth, -1));
                e.Handled = true;
                break;

            case MacKey.Right:
                DisplayMonth = MacDateChrome.FirstOfMonth(MacDateChrome.SafeAddYears(_displayMonth, 1));
                e.Handled = true;
                break;

            case MacKey.Up:
                DisplayMonth = MacDateChrome.FirstOfMonth(MacDateChrome.SafeAddYears(_displayMonth, -3));
                e.Handled = true;
                break;

            case MacKey.Down:
                DisplayMonth = MacDateChrome.FirstOfMonth(MacDateChrome.SafeAddYears(_displayMonth, 3));
                e.Handled = true;
                break;

            case MacKey.PageUp:
                PreviousPage();
                e.Handled = true;
                break;

            case MacKey.PageDown:
                NextPage();
                e.Handled = true;
                break;

            case MacKey.Enter:
            case MacKey.Space:
                if (!IsYearDisabled(_displayMonth.Year))
                    ViewMode = MacCalendarViewMode.Year;
                e.Handled = true;
                break;

            case MacKey.Escape:
                ViewMode = MacCalendarViewMode.Year;
                e.Handled = true;
                break;
        }
    }

    private void MoveFocusedDate(DateTime target)
    {
        DateTime normalized = MacDateChrome.NormalizeDate(target);
        _focusedDate = normalized;
        DateTime targetMonth = MacDateChrome.FirstOfMonth(normalized);
        if (targetMonth != _displayMonth)
        {
            _displayMonth = targetMonth;
            DisplayMonthChanged?.Invoke(_displayMonth);
        }
        InvalidateVisual();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? DefaultWidth : Math.Min(availableSize.Width, DefaultWidth);
        float h = float.IsInfinity(availableSize.Height) ? DefaultHeight : Math.Min(availableSize.Height, DefaultHeight);
        return new MacSize(Math.Max(MinWidth, w), Math.Max(MinHeight, h));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;

        if (!_suppressCardChrome)
        {
            MacDateChrome.DrawCalendarCardSurface(
                canvas,
                Bounds,
                theme,
                IsFocused,
                IsEnabled,
                ApplyElementOpacity);
        }

        CalendarLayout layout = ComputeLayout(Bounds);
        if (layout.Content.IsEmpty)
            return;

        RenderHeader(canvas, layout, theme);

        switch (_viewMode)
        {
            case MacCalendarViewMode.Year:
                RenderYearGrid(canvas, layout, theme);
                break;

            case MacCalendarViewMode.Decade:
                RenderDecadeGrid(canvas, layout, theme);
                break;

            default:
                RenderWeekdayHeader(canvas, layout, theme);
                RenderMonthGrid(canvas, layout, theme);
                break;
        }
    }

    private void RenderHeader(IMacCanvas canvas, CalendarLayout layout, MacTheme theme)
    {
        // 1. Month / Year / Decade interactive title button
        bool titleHovered = _hoveredKind == CalendarHitKind.TitleButton;
        bool titlePressed = _pressedKind == CalendarHitKind.TitleButton;
        float titleRadius = theme.IsLiquidGlass ? 7f : 5.5f;

        MacButtonChrome.DrawSoftHoverPill(
            canvas,
            layout.TitleButton,
            new MacCornerRadius(titleRadius),
            theme,
            titleHovered,
            titlePressed,
            ApplyElementOpacity,
            squircle: true);

        string title = BuildHeaderTitle();
        MacTextStyle titleStyle = theme.Typography.GetStyle(
            MacTypographyRole.Headline,
            ApplyElementOpacity(titleHovered || titlePressed ? theme.AccentColor : theme.LabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 13.5f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        MacRect titleTextRect = new(
            layout.TitleButton.X + 6f,
            layout.TitleButton.Y,
            Math.Max(0f, layout.TitleButton.Width - 18f),
            layout.TitleButton.Height);
        canvas.DrawText(title, titleTextRect, titleStyle);

        // Subtle disclosure chevron next to the title hinting view-mode drill-down
        MacRect titleChevRect = new(
            layout.TitleButton.Right - 14f,
            layout.TitleButton.CenterY - 5f,
            10f,
            10f);
        MacChevronDirection titleChevDir = _viewMode == MacCalendarViewMode.Decade
            ? MacChevronDirection.Up
            : MacChevronDirection.Down;
        MacButtonChrome.DrawChevron(
            canvas,
            titleChevRect,
            titleChevDir,
            ApplyElementOpacity(titleHovered ? theme.AccentColor : theme.SecondaryLabelColor),
            1.35f);

        // 2. Today pill button
        if (!layout.TodayButton.IsEmpty)
        {
            bool todayHovered = _hoveredKind == CalendarHitKind.TodayButton;
            bool todayPressed = _pressedKind == CalendarHitKind.TodayButton;
            MacCornerRadius pillCorner = new(layout.TodayButton.Height * 0.5f);

            MacColor pillFill = todayPressed
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.34 : 0.22)
                : todayHovered
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                    : theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.08)
                        : MacColor.FromRgba(0, 0, 0, 0.05);

            MacColor pillBorder = todayHovered || todayPressed
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.48 : 0.35)
                : theme.BorderLow;

            canvas.DrawRoundRect(
                layout.TodayButton,
                pillCorner,
                new MacSolidBrush(ApplyElementOpacity(pillFill)),
                stroke: ApplyElementOpacity(pillBorder),
                strokeWidth: 0.75f,
                squircle: false);

            MacTextStyle todayStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(todayHovered || todayPressed ? theme.AccentColor : theme.LabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 11f,
                Weight = MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };

            canvas.DrawText(MacDateChrome.GetTodayLabel(), layout.TodayButton, todayStyle);
        }

        // 3. Prev / Next chevron navigation buttons
        if (!layout.PrevButton.IsEmpty)
        {
            DrawNavChevronButton(
                canvas,
                layout.PrevButton,
                MacChevronDirection.Left,
                theme,
                _hoveredKind == CalendarHitKind.PrevButton,
                _pressedKind == CalendarHitKind.PrevButton);
        }

        if (!layout.NextButton.IsEmpty)
        {
            DrawNavChevronButton(
                canvas,
                layout.NextButton,
                MacChevronDirection.Right,
                theme,
                _hoveredKind == CalendarHitKind.NextButton,
                _pressedKind == CalendarHitKind.NextButton);
        }
    }

    private void DrawNavChevronButton(
        IMacCanvas canvas,
        MacRect rect,
        MacChevronDirection direction,
        MacTheme theme,
        bool isHovered,
        bool isPressed)
    {
        float radius = theme.IsLiquidGlass ? rect.Height * 0.5f : 6f;
        MacButtonChrome.DrawSoftHoverPill(
            canvas,
            rect,
            new MacCornerRadius(radius),
            theme,
            isHovered,
            isPressed,
            ApplyElementOpacity,
            squircle: !theme.IsLiquidGlass);

        MacColor chevColor = isPressed
            ? theme.AccentColor
            : isHovered
                ? theme.LabelColor
                : theme.SecondaryLabelColor;

        MacButtonChrome.DrawChevron(
            canvas,
            rect.Deflate(4f),
            direction,
            ApplyElementOpacity(chevColor),
            1.65f);
    }

    private void RenderWeekdayHeader(IMacCanvas canvas, CalendarLayout layout, MacTheme theme)
    {
        if (layout.WeekdayRow.IsEmpty)
            return;

        float colW = layout.WeekdayRow.Width / MonthCols;
        MacTextStyle weekdayStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(theme.SecondaryLabelColor.MultiplyOpacity(0.84)),
            MacTextAlignment.Center) with
        {
            FontSize = 10.5f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        int firstDow = (int)_firstDayOfWeek;
        for (int col = 0; col < MonthCols; col++)
        {
            string label = MacDateChrome.GetShortWeekdayLabel((firstDow + col) % 7);
            MacRect colRect = new(
                layout.WeekdayRow.X + col * colW,
                layout.WeekdayRow.Y,
                colW,
                layout.WeekdayRow.Height);
            canvas.DrawText(label, colRect, weekdayStyle);
        }

        canvas.DrawLine(
            new MacPoint(layout.Content.Left + 2f, layout.SeparatorY),
            new MacPoint(layout.Content.Right - 2f, layout.SeparatorY),
            ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.65)),
            0.85f,
            roundCap: false);
    }

    private void RenderMonthGrid(IMacCanvas canvas, CalendarLayout layout, MacTheme theme)
    {
        if (layout.Grid.IsEmpty)
            return;

        DateTime today = MacDateChrome.NormalizeDate(DateTime.Today);
        float cellW = layout.Grid.Width / MonthCols;
        float cellH = layout.Grid.Height / MonthRows;
        float circleDiameter = Math.Max(18f, Math.Min(cellW - 4f, cellH - 3f));
        float capsuleRadius = circleDiameter * 0.5f;

        // Compute effective range window (confirmed range OR live hover preview while choosing end date)
        DateTime? effStart = null;
        DateTime? effEnd = null;
        bool isPreviewRange = false;

        if (_enableRangeSelection && _rangeStart.HasValue)
        {
            if (_rangeEnd.HasValue)
            {
                effStart = _rangeStart.Value;
                effEnd = _rangeEnd.Value;
            }
            else
            {
                DateTime? probe = _hoveredDate ?? _externalHoverDate;
                if (probe.HasValue && !IsDayDisabled(probe.Value))
                {
                    if (probe.Value < _rangeStart.Value)
                    {
                        effStart = probe.Value;
                        effEnd = _rangeStart.Value;
                    }
                    else
                    {
                        effStart = _rangeStart.Value;
                        effEnd = probe.Value;
                    }
                    isPreviewRange = true;
                }
                else
                {
                    effStart = _rangeStart.Value;
                    effEnd = _rangeStart.Value;
                }
            }
        }

        MacColor rangeFillColor = isPreviewRange
            ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.18 : 0.11)
            : theme.AccentColor.WithOpacity(theme.IsDark ? 0.26 : 0.155);

        for (int i = 0; i < TotalDayCells; i++)
        {
            DateTime? maybeDate = GetCellDate(i);
            if (!maybeDate.HasValue)
                continue;

            DateTime date = maybeDate.Value;
            int row = i / MonthCols;
            int col = i % MonthCols;
            MacRect cellRect = new(layout.Grid.X + col * cellW, layout.Grid.Y + row * cellH, cellW, cellH);

            bool inMonth = date.Year == _displayMonth.Year && date.Month == _displayMonth.Month;
            bool isDisabled = IsDayDisabled(date);
            bool isToday = MacDateChrome.IsSameDay(date, today);
            bool isHovered = _hoveredKind == CalendarHitKind.GridCell && _hoveredCellIndex == i && !isDisabled;
            bool isPressed = _pressedKind == CalendarHitKind.GridCell && _pressedCellIndex == i && !isDisabled;
            bool isKeyboardFocused = IsFocused && IsEnabled && MacDateChrome.IsSameDay(date, _focusedDate);

            bool isRangeStart = _enableRangeSelection && MacDateChrome.IsSameDay(date, effStart);
            bool isRangeEnd = _enableRangeSelection && MacDateChrome.IsSameDay(date, effEnd);
            bool isConfirmedEndpoint = _enableRangeSelection &&
                (MacDateChrome.IsSameDay(date, _rangeStart) || MacDateChrome.IsSameDay(date, _rangeEnd));
            bool inEffectiveRange = _enableRangeSelection &&
                effStart.HasValue &&
                effEnd.HasValue &&
                date >= effStart.Value &&
                date <= effEnd.Value;
            bool showRangeHere = inEffectiveRange && (!_hideOutOfMonthRangeBand || inMonth);

            bool isSelectedCircle = _enableRangeSelection
                ? (isConfirmedEndpoint && (!_hideOutOfMonthRangeBand || inMonth))
                : MacDateChrome.IsSameDay(date, _selectedDate);

            float circleX = cellRect.X + (cellRect.Width - circleDiameter) * 0.5f;
            float circleY = cellRect.Y + (cellRect.Height - circleDiameter) * 0.5f;
            MacRect circleRect = new(circleX, circleY, circleDiameter, circleDiameter);

            // 1. Continuous translucent accent capsule pill spanning [RangeStart .. RangeEnd]
            if (showRangeHere && effStart.HasValue && effEnd.HasValue && effStart.Value != effEnd.Value)
            {
                bool roundLeft = isRangeStart || col == 0 || (_hideOutOfMonthRangeBand && date.Day == 1);
                bool roundRight = isRangeEnd || col == MonthCols - 1 ||
                    (_hideOutOfMonthRangeBand && date.Day == DateTime.DaysInMonth(date.Year, date.Month));

                float bandLeft = isRangeStart ? circleRect.X : cellRect.X - 0.35f;
                float bandRight = isRangeEnd ? circleRect.Right : cellRect.Right + 0.35f;

                if (bandRight > bandLeft)
                {
                    MacRect bandRect = new(bandLeft, circleRect.Y, bandRight - bandLeft, circleRect.Height);
                    MacCornerRadius bandCorner = new(
                        roundLeft ? capsuleRadius : 0f,
                        roundRight ? capsuleRadius : 0f,
                        roundRight ? capsuleRadius : 0f,
                        roundLeft ? capsuleRadius : 0f);

                    canvas.DrawRoundRect(
                        bandRect,
                        bandCorner,
                        new MacSolidBrush(ApplyElementOpacity(rangeFillColor)),
                        squircle: false);
                }
            }

            // 2. Hover soft circle behind non-selected enabled day
            if (!isSelectedCircle && (isHovered || isPressed))
            {
                MacColor hoverFill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.18 : 0.11)
                    : MacColor.FromRgba(0, 0, 0, isPressed ? 0.12 : 0.065);

                canvas.DrawEllipse(circleRect, new MacSolidBrush(ApplyElementOpacity(hoverFill)));
            }

            // 3. Selected date / Range endpoint solid accent circle
            if (isSelectedCircle)
            {
                MacColor topFill = isPressed ? theme.AccentDark : (isHovered ? theme.AccentLight.Lighten(4) : theme.AccentLight);
                MacColor bottomFill = isPressed ? theme.AccentDark2 : theme.AccentColor;

                if (theme.IsLiquidGlass)
                {
                    MacBoxShadow glow = new(
                        0f,
                        1.5f,
                        5f,
                        0f,
                        ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.40 : 0.28)));
                    canvas.DrawShadow(circleRect, new MacCornerRadius(capsuleRadius), glow, squircle: false);
                }

                canvas.DrawEllipse(
                    circleRect,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(topFill), ApplyElementOpacity(bottomFill)));

                if (isToday)
                {
                    canvas.DrawEllipse(
                        circleRect.Deflate(1.5f),
                        fill: null,
                        stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.55)),
                        strokeWidth: 1f);
                }
            }
            else if (isToday)
            {
                // 4. Subtle ring on Today
                MacColor ringColor = inMonth
                    ? theme.AccentColor.WithOpacity(isDisabled ? 0.35 : 0.78)
                    : theme.AccentColor.WithOpacity(0.38);

                canvas.DrawEllipse(
                    circleRect.Deflate(0.75f),
                    fill: null,
                    stroke: ApplyElementOpacity(ringColor),
                    strokeWidth: 1.35f);
            }

            // 5. Keyboard focus ring on active cell
            if (isKeyboardFocused)
            {
                canvas.DrawEllipse(
                    circleRect.Inflate(1.6f, 1.6f),
                    fill: null,
                    stroke: ApplyElementOpacity(theme.FocusRingColor),
                    strokeWidth: 2f);
            }

            // 6. Day numeral typography
            MacColor textColor;
            MacFontWeight weight = MacFontWeight.Regular;

            if (isSelectedCircle)
            {
                textColor = theme.AccentForegroundColor;
                weight = MacFontWeight.SemiBold;
            }
            else if (isDisabled)
            {
                textColor = theme.QuaternaryLabelColor.MultiplyOpacity(0.65);
            }
            else if (!inMonth)
            {
                textColor = theme.TertiaryLabelColor;
            }
            else if (isToday)
            {
                textColor = theme.AccentColor;
                weight = MacFontWeight.SemiBold;
            }
            else if (showRangeHere)
            {
                textColor = theme.IsDark ? theme.AccentLight.Lighten(24) : theme.AccentDark2;
                weight = MacFontWeight.Medium;
            }
            else
            {
                textColor = theme.LabelColor;
            }

            MacTextStyle dayStyle = theme.Typography.GetStyle(
                MacTypographyRole.Callout,
                ApplyElementOpacity(textColor),
                MacTextAlignment.Center) with
            {
                FontSize = 12f,
                Weight = weight,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };

            canvas.DrawText(date.Day.ToString(CultureInfo.InvariantCulture), circleRect, dayStyle);
        }
    }

    private void RenderYearGrid(IMacCanvas canvas, CalendarLayout layout, MacTheme theme)
    {
        if (layout.Grid.IsEmpty)
            return;

        canvas.DrawLine(
            new MacPoint(layout.Content.Left + 2f, layout.SeparatorY),
            new MacPoint(layout.Content.Right - 2f, layout.SeparatorY),
            ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.65)),
            0.85f,
            roundCap: false);

        DateTime today = DateTime.Today;
        int year = _displayMonth.Year;

        for (int i = 0; i < 12; i++)
        {
            int month = i + 1;
            MacRect cell = GetGridCellRect(layout.Grid, i, rows: 4, cols: 3).Deflate(4f);
            if (cell.IsEmpty)
                continue;

            bool isDisabled = IsMonthDisabled(year, month);
            bool isSelected = _selectedDate.HasValue && _selectedDate.Value.Year == year && _selectedDate.Value.Month == month;
            bool isDisplayed = _displayMonth.Month == month;
            bool isCurrentTodayMonth = today.Year == year && today.Month == month;
            bool isHovered = _hoveredKind == CalendarHitKind.GridCell && _hoveredCellIndex == i && !isDisabled;
            bool isPressed = _pressedKind == CalendarHitKind.GridCell && _pressedCellIndex == i && !isDisabled;

            DrawPickerTile(
                canvas,
                cell,
                MacDateChrome.GetMonthShortName(month),
                theme,
                isSelected,
                isDisplayed,
                isCurrentTodayMonth,
                isMuted: false,
                isDisabled,
                isHovered,
                isPressed);
        }
    }

    private void RenderDecadeGrid(IMacCanvas canvas, CalendarLayout layout, MacTheme theme)
    {
        if (layout.Grid.IsEmpty)
            return;

        canvas.DrawLine(
            new MacPoint(layout.Content.Left + 2f, layout.SeparatorY),
            new MacPoint(layout.Content.Right - 2f, layout.SeparatorY),
            ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.65)),
            0.85f,
            roundCap: false);

        int todayYear = DateTime.Today.Year;
        int decadeStart = GetDecadeStartYear();

        for (int i = 0; i < 12; i++)
        {
            int year = decadeStart - 1 + i;
            if (year < 1 || year > 9999)
                continue;

            MacRect cell = GetGridCellRect(layout.Grid, i, rows: 4, cols: 3).Deflate(4f);
            if (cell.IsEmpty)
                continue;

            bool inDecade = year >= decadeStart && year <= decadeStart + 9;
            bool isDisabled = IsYearDisabled(year);
            bool isSelected = _selectedDate.HasValue && _selectedDate.Value.Year == year;
            bool isDisplayed = _displayMonth.Year == year;
            bool isTodayYear = todayYear == year;
            bool isHovered = _hoveredKind == CalendarHitKind.GridCell && _hoveredCellIndex == i && !isDisabled;
            bool isPressed = _pressedKind == CalendarHitKind.GridCell && _pressedCellIndex == i && !isDisabled;

            DrawPickerTile(
                canvas,
                cell,
                year.ToString(CultureInfo.InvariantCulture),
                theme,
                isSelected,
                isDisplayed,
                isTodayYear,
                isMuted: !inDecade,
                isDisabled,
                isHovered,
                isPressed);
        }
    }

    private void DrawPickerTile(
        IMacCanvas canvas,
        MacRect rect,
        string label,
        MacTheme theme,
        bool isSelected,
        bool isDisplayed,
        bool isToday,
        bool isMuted,
        bool isDisabled,
        bool isHovered,
        bool isPressed)
    {
        float radius = theme.IsLiquidGlass ? 9f : 7f;
        MacCornerRadius corner = new(radius);

        if (isSelected)
        {
            MacColor top = isPressed ? theme.AccentDark : theme.AccentLight;
            MacColor bottom = isPressed ? theme.AccentDark2 : theme.AccentColor;
            canvas.DrawRoundRect(
                rect,
                corner,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                squircle: true);
        }
        else if (isHovered || isPressed)
        {
            MacButtonChrome.DrawSoftHoverPill(
                canvas,
                rect,
                corner,
                theme,
                isHovered,
                isPressed,
                ApplyElementOpacity,
                squircle: true);
        }
        else if (isDisplayed && IsFocused)
        {
            canvas.DrawRoundRect(
                rect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.16 : 0.10))),
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 1.5f,
                squircle: true);
        }

        if (!isSelected && isToday)
        {
            canvas.DrawRoundRect(
                rect.Deflate(0.75f),
                new MacCornerRadius(Math.Max(2f, radius - 0.75f)),
                fill: null,
                stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(isDisabled ? 0.35 : 0.75)),
                strokeWidth: 1.25f,
                squircle: true);
        }

        MacColor fg;
        MacFontWeight weight = MacFontWeight.Medium;
        if (isSelected)
        {
            fg = theme.AccentForegroundColor;
            weight = MacFontWeight.SemiBold;
        }
        else if (isDisabled)
        {
            fg = theme.QuaternaryLabelColor.MultiplyOpacity(0.65);
        }
        else if (isToday)
        {
            fg = theme.AccentColor;
            weight = MacFontWeight.SemiBold;
        }
        else if (isMuted)
        {
            fg = theme.TertiaryLabelColor;
        }
        else
        {
            fg = theme.LabelColor;
        }

        MacTextStyle tileStyle = theme.Typography.GetStyle(
            MacTypographyRole.Body,
            ApplyElementOpacity(fg),
            MacTextAlignment.Center) with
        {
            FontSize = 12.5f,
            Weight = weight,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        canvas.DrawText(label, rect, tileStyle);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Calendar;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Calendar";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        if (_enableRangeSelection && (_rangeStart.HasValue || _rangeEnd.HasValue))
        {
            if (_rangeStart.HasValue && _rangeEnd.HasValue)
            {
                return string.Concat(
                    _rangeStart.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    " - ",
                    _rangeEnd.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }

            DateTime bound = _rangeStart ?? _rangeEnd!.Value;
            return bound.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return _selectedDate.HasValue
            ? _selectedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;
    }
}

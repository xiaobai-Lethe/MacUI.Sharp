using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Presentation style for <see cref="MacDatePicker"/> modeled after Apple macOS <c>NSDatePicker</c>
/// and <c>macos_ui</c> <c>MacosDatePicker</c>.
/// </summary>
public enum MacDatePickerStyle
{
    /// <summary>
    /// Compact recessed segmented <c>YYYY / MM / DD</c> date field paired with an embedded <see cref="MacStepper"/>.
    /// </summary>
    TextualStepper = 0,

    /// <summary>
    /// Full inline graphical <see cref="MacCalendar"/> displayed directly in layout flow.
    /// </summary>
    Graphical = 1,

    /// <summary>
    /// Segmented <c>YYYY / MM / DD</c> field with embedded <see cref="MacStepper"/> and a trailing
    /// calendar trigger button that opens a frosted <see cref="MacCalendar"/> popover via <see cref="MacPopupLayer"/>.
    /// </summary>
    Combined = 2
}

/// <summary>
/// Authentic Apple macOS date picker (<c>NSDatePicker</c> / <c>macos_ui</c> <c>MacosDatePicker</c> /
/// Avalonia <c>CalendarDatePicker</c>) offering segmented Year/Month/Day editing with accent selection highlight,
/// embedded <see cref="MacStepper"/>, leap-year-safe day clamping, inline graphical mode, and a frosted
/// <see cref="MacCalendar"/> popup hosted in <see cref="MacPopupLayer"/>.
/// </summary>
public sealed class MacDatePicker : MacElement, IMacValidatable
{
    private const float StepperGap = 4f;
    private const float PillHorizontalPadding = 7f;
    private const float SegmentHorizontalPad = 4.5f;
    private const float SeparatorGap = 2f;

    private readonly struct SegmentBox
    {
        public SegmentBox(int segmentId, string text, MacRect rect)
        {
            SegmentId = segmentId;
            Text = text;
            Rect = rect;
        }

        public int SegmentId { get; }
        public string Text { get; }
        public MacRect Rect { get; }
    }

    private readonly struct TextualLayout
    {
        public TextualLayout(
            MacRect pillRect,
            MacRect calendarButtonRect,
            float dividerX,
            SegmentBox[] segments,
            MacRect[] separatorRects,
            string separatorText)
        {
            PillRect = pillRect;
            CalendarButtonRect = calendarButtonRect;
            DividerX = dividerX;
            Segments = segments;
            SeparatorRects = separatorRects;
            SeparatorText = separatorText;
        }

        public MacRect PillRect { get; }
        public MacRect CalendarButtonRect { get; }
        public float DividerX { get; }
        public SegmentBox[] Segments { get; }
        public MacRect[] SeparatorRects { get; }
        public string SeparatorText { get; }
    }

    private readonly MacStepper _stepper;
    private MacCalendar? _inlineCalendar;
    private MacDatePickerPopupHost? _popupHost;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    private DateTime _selectedDate;
    private DateTime? _minDate;
    private DateTime? _maxDate;
    private MacDatePickerStyle _style = MacDatePickerStyle.Combined;
    private string _dateFormat = "yyyy-MM-dd";
    private int _activeSegment;
    private bool _isCalendarOpen;
    private ControlSize _controlSize = ControlSize.Regular;
    private MacValidationResult? _validation;

    private string _digitBuffer = string.Empty;
    private int _hoveredSegment = -1;
    private bool _calendarButtonHovered;
    private bool _calendarButtonPressed;
    private bool _forwardedPressToStepper;
    private bool _syncingStepper;
    private bool _syncingCalendar;

    /// <summary>
    /// Raised whenever <see cref="SelectedDate"/> changes.
    /// </summary>
    public event Action<DateTime>? SelectedDateChanged;

    /// <summary>
    /// Raised whenever the frosted calendar popover opens or closes.
    /// </summary>
    public event Action<bool>? CalendarOpenChanged;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacDatePicker(
        DateTime? selectedDate = null,
        MacDatePickerStyle style = MacDatePickerStyle.Combined,
        ControlSize controlSize = ControlSize.Regular)
    {
        _selectedDate = MacDateChrome.NormalizeDate(selectedDate ?? DateTime.Today);
        _style = style;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Arrow;

        _stepper = new MacStepper(0.0, -10.0, 10.0, 1.0, controlSize)
        {
            IsFocusable = false
        };
        _stepper.ValueChanged += OnStepperValueChanged;
        AddChild(_stepper);

        ApplyStyleVisibility();
        SyncStepperBounds();
    }

    /// <summary>
    /// Embedded <see cref="MacStepper"/> used in <see cref="MacDatePickerStyle.TextualStepper"/>
    /// and <see cref="MacDatePickerStyle.Combined"/> modes.
    /// </summary>
    public MacStepper Stepper => _stepper;

    /// <summary>
    /// Currently selected date (normalized to date-only and clamped to [<see cref="MinDate"/>, <see cref="MaxDate"/>]).
    /// </summary>
    public DateTime SelectedDate
    {
        get => _selectedDate;
        set => SetSelectedDateInternal(value, raiseEvent: true);
    }

    /// <summary>
    /// Optional minimum selectable date (inclusive).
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
            DateTime clamped = MacDateChrome.ClampDate(_selectedDate, _minDate, _maxDate);
            bool changed = clamped != _selectedDate;
            _selectedDate = clamped;

            SyncCalendarsFromSelf();
            SyncStepperBounds();
            InvalidateVisual();

            if (changed)
                SelectedDateChanged?.Invoke(_selectedDate);
        }
    }

    /// <summary>
    /// Optional maximum selectable date (inclusive).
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
            DateTime clamped = MacDateChrome.ClampDate(_selectedDate, _minDate, _maxDate);
            bool changed = clamped != _selectedDate;
            _selectedDate = clamped;

            SyncCalendarsFromSelf();
            SyncStepperBounds();
            InvalidateVisual();

            if (changed)
                SelectedDateChanged?.Invoke(_selectedDate);
        }
    }

    /// <summary>
    /// Visual presentation mode (<see cref="MacDatePickerStyle.TextualStepper"/>,
    /// <see cref="MacDatePickerStyle.Graphical"/>, or <see cref="MacDatePickerStyle.Combined"/>).
    /// </summary>
    public MacDatePickerStyle Style
    {
        get => _style;
        set
        {
            if (_style == value)
                return;

            _style = value;
            if (_style != MacDatePickerStyle.Combined && _isCalendarOpen)
                CloseCalendar();

            ApplyStyleVisibility();
            SyncCalendarsFromSelf();
            SyncStepperBounds();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Display format pattern controlling segment ordering and separator (defaults to <c>"yyyy-MM-dd"</c>).
    /// </summary>
    public string DateFormat
    {
        get => _dateFormat;
        set
        {
            string next = string.IsNullOrWhiteSpace(value) ? "yyyy-MM-dd" : value!;
            if (string.Equals(_dateFormat, next, StringComparison.Ordinal))
                return;
            _dateFormat = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Currently focused/active date segment index: <c>0</c> = Year, <c>1</c> = Month, <c>2</c> = Day.
    /// </summary>
    public int ActiveSegment
    {
        get => _activeSegment;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, 2);
            if (_activeSegment == clamped)
                return;

            CommitDigitBuffer();
            _activeSegment = clamped;
            SyncStepperBounds();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Indicates whether the frosted <see cref="MacCalendar"/> popover is currently open.
    /// </summary>
    public bool IsCalendarOpen
    {
        get => _isCalendarOpen;
        set
        {
            if (value)
                OpenCalendar();
            else
                CloseCalendar();
        }
    }

    /// <summary>
    /// Apple HIG control size scale (<see cref="ControlSize.Mini"/> through <see cref="ControlSize.Large"/>).
    /// </summary>
    public ControlSize ControlSize
    {
        get => _controlSize;
        set
        {
            if (_controlSize == value)
                return;

            _controlSize = value;
            _stepper.ControlSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Selected date formatted according to <see cref="DateFormat"/>.
    /// </summary>
    public string FormattedDate => MacDateChrome.FormatDateSafe(_selectedDate, _dateFormat);

    /// <summary>
    /// Optional synchronous validation delegate evaluated by <see cref="Validate"/> against <see cref="SelectedDate"/>.
    /// </summary>
    public Func<DateTime, MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Explicit validation outcome attached to this date picker, or <see langword="null"/> when unset.
    /// </summary>
    public MacValidationResult? Validation
    {
        get => _validation;
        set
        {
            if (Equals(_validation, value))
                return;

            MacValidationResult previousState = ValidationState;
            _validation = value;
            InvalidateVisual();

            MacValidationResult nextState = ValidationState;
            if (!Equals(previousState, nextState))
                ValidationStateChanged?.Invoke(nextState);
        }
    }

    /// <inheritdoc />
    public MacValidationResult ValidationState
    {
        get => _validation ?? MacValidationResult.Success;
        set => Validation = value ?? MacValidationResult.Success;
    }

    /// <summary>
    /// Optional validation message associated with <see cref="ValidationState"/>.
    /// </summary>
    public string? ValidationMessage => _validation?.Message;

    /// <inheritdoc />
    public MacValidationResult Validate()
    {
        Func<DateTime, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_selectedDate) ?? MacValidationResult.Success;
        }
        return ValidationState;
    }

    /// <summary>
    /// Clears any active validation state back to <see cref="MacValidationResult.Success"/>.
    /// </summary>
    public void ClearValidation()
    {
        Validation = null;
    }

    /// <summary>
    /// Applies a validation outcome built from <paramref name="severity"/> and an optional <paramref name="message"/>.
    /// </summary>
    public void SetValidation(MacValidationSeverity severity, string? message = null)
    {
        Validation = severity switch
        {
            MacValidationSeverity.None => MacValidationResult.Success,
            MacValidationSeverity.Info => new MacValidationResult(true, MacValidationSeverity.Info, message),
            MacValidationSeverity.Warning => new MacValidationResult(true, MacValidationSeverity.Warning, message),
            MacValidationSeverity.Error => new MacValidationResult(false, MacValidationSeverity.Error, message),
            _ => MacValidationResult.Success
        };
    }

    private bool TryGetValidationAccentColor(MacTheme theme, out MacColor color)
    {
        if (_validation != null)
        {
            if (!_validation.IsValid || _validation.Severity == MacValidationSeverity.Error)
            {
                color = MacInputHelpers.ResolveValidationErrorColor(theme);
                return true;
            }

            if (_validation.Severity == MacValidationSeverity.Warning)
            {
                color = MacSystemColors.SystemOrange.Resolve(theme.IsDark);
                return true;
            }
        }

        color = default;
        return false;
    }

    /// <summary>
    /// Increments the currently active segment (0=Year, 1=Month, 2=Day), safely clamping
    /// day-of-month across shorter months and leap years (e.g. Jan 31 -&gt; Feb 28/29) and
    /// clamping to [<see cref="MinDate"/>, <see cref="MaxDate"/>].
    /// </summary>
    public void IncrementActiveSegment()
    {
        if (!IsEnabled)
            return;

        CommitDigitBuffer();
        StepSegment(+1);
    }

    /// <summary>
    /// Decrements the currently active segment (0=Year, 1=Month, 2=Day), safely clamping
    /// day-of-month across shorter months and leap years and clamping to [<see cref="MinDate"/>, <see cref="MaxDate"/>].
    /// </summary>
    public void DecrementActiveSegment()
    {
        if (!IsEnabled)
            return;

        CommitDigitBuffer();
        StepSegment(-1);
    }

    /// <summary>
    /// Opens the frosted <see cref="MacCalendar"/> popover anchored to this picker via <see cref="MacPopupLayer"/>.
    /// </summary>
    public void OpenCalendar()
    {
        if (!IsEnabled || _isCalendarOpen || _style == MacDatePickerStyle.Graphical)
            return;

        CommitDigitBuffer();
        _isCalendarOpen = true;
        AttachPopupToLayerIfReady();
        InvalidateVisual();
        CalendarOpenChanged?.Invoke(true);
    }

    /// <summary>
    /// Closes the frosted <see cref="MacCalendar"/> popover if currently open.
    /// </summary>
    public void CloseCalendar()
    {
        if (!_isCalendarOpen)
            return;

        _isCalendarOpen = false;
        DetachFocusHook();

        MacPopupEntry? entry = _popupEntry;
        MacWindowRoot? root = _attachedRoot ?? MacWindowRoot.FindFor(this);
        _popupEntry = null;
        _attachedRoot = null;

        if (entry != null && root != null && entry.IsOpen)
        {
            root.PopupLayer.Close(entry);
        }

        InvalidateVisual();
        CalendarOpenChanged?.Invoke(false);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        CloseCalendar();
        base.OnDetachedFromVisualTree();
    }

    private void StepSegment(int delta)
    {
        DateTime candidate = ComputeSteppedDate(_selectedDate, _activeSegment, delta);
        DateTime clamped = MacDateChrome.ClampDate(candidate, _minDate, _maxDate);
        SetSelectedDateInternal(clamped, raiseEvent: true);
    }

    private static DateTime ComputeSteppedDate(DateTime current, int segment, int delta)
    {
        switch (segment)
        {
            case 0: // Year (clamps Feb 29 -> Feb 28 in non-leap years)
                return MacDateChrome.SafeAddYears(current, delta);

            case 1: // Month (clamps Jan 31 -> Feb 28/29, Mar 31 -> Apr 30, etc.)
                return MacDateChrome.SafeAddMonths(current, delta);

            default: // Day
                return MacDateChrome.SafeAddDays(current, delta);
        }
    }

    private bool CanStepActiveSegment(int delta)
    {
        DateTime candidate = ComputeSteppedDate(_selectedDate, _activeSegment, delta);
        DateTime clamped = MacDateChrome.ClampDate(candidate, _minDate, _maxDate);
        return clamped != _selectedDate;
    }

    private void SetSelectedDateInternal(DateTime value, bool raiseEvent)
    {
        DateTime clamped = MacDateChrome.ClampDate(value, _minDate, _maxDate);
        bool changed = clamped != _selectedDate;
        _selectedDate = clamped;

        SyncCalendarsFromSelf();
        SyncStepperBounds();
        InvalidateVisual();

        if (changed && raiseEvent)
            SelectedDateChanged?.Invoke(_selectedDate);
    }

    private void ApplyStyleVisibility()
    {
        bool graphical = _style == MacDatePickerStyle.Graphical;
        _stepper.IsVisible = !graphical;

        if (graphical)
        {
            EnsureInlineCalendar();
            _inlineCalendar!.IsVisible = true;
            IsFocusable = false;
        }
        else
        {
            if (_inlineCalendar != null)
                _inlineCalendar.IsVisible = false;
            IsFocusable = true;
        }
    }

    private void EnsureInlineCalendar()
    {
        if (_inlineCalendar != null)
            return;

        _inlineCalendar = new MacCalendar
        {
            SelectedDate = _selectedDate,
            DisplayMonth = MacDateChrome.FirstOfMonth(_selectedDate),
            MinDate = _minDate,
            MaxDate = _maxDate
        };
        _inlineCalendar.SelectedDateChanged += OnInlineCalendarSelectedDateChanged;
        AddChild(_inlineCalendar);
    }

    private void OnInlineCalendarSelectedDateChanged(DateTime? date)
    {
        if (_syncingCalendar || !date.HasValue)
            return;

        SetSelectedDateInternal(date.Value, raiseEvent: true);
    }

    private void SyncCalendarsFromSelf()
    {
        _syncingCalendar = true;
        try
        {
            if (_inlineCalendar != null)
            {
                _inlineCalendar.MinDate = _minDate;
                _inlineCalendar.MaxDate = _maxDate;
                _inlineCalendar.SetSelectedDateSilent(_selectedDate);
                _inlineCalendar.SetDisplayMonthSilent(_selectedDate);
            }

            if (_popupHost != null)
            {
                _popupHost.Calendar.MinDate = _minDate;
                _popupHost.Calendar.MaxDate = _maxDate;
                _popupHost.Calendar.SetSelectedDateSilent(_selectedDate);
                _popupHost.Calendar.SetDisplayMonthSilent(_selectedDate);
                _popupHost.Calendar.ViewMode = MacCalendarViewMode.Month;
            }
        }
        finally
        {
            _syncingCalendar = false;
        }
    }

    private void SyncStepperBounds()
    {
        _syncingStepper = true;
        try
        {
            _stepper.Minimum = CanStepActiveSegment(-1) ? -10.0 : 0.0;
            _stepper.Maximum = CanStepActiveSegment(+1) ? 10.0 : 0.0;
            _stepper.Step = 1.0;
            _stepper.Value = 0.0;
        }
        finally
        {
            _syncingStepper = false;
        }
    }

    private void OnStepperValueChanged(double stepperValue)
    {
        if (_syncingStepper)
            return;

        if (stepperValue > 0.5)
            IncrementActiveSegment();
        else if (stepperValue < -0.5)
            DecrementActiveSegment();

        SyncStepperBounds();
    }

    private void AttachPopupToLayerIfReady()
    {
        if (!_isCalendarOpen || _popupEntry != null)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        EnsurePopupHost();
        SyncCalendarsFromSelf();
        _popupHost!.LocalTheme = LocalTheme;

        _attachedRoot = root;
        _focusChangedHandler = (_, next) =>
        {
            if (next != null &&
                !ReferenceEquals(next, this) &&
                !MacDateChrome.IsDescendantOf(next, _popupHost))
            {
                CloseCalendar();
            }
        };
        root.FocusManager.FocusChanged += _focusChangedHandler;

        _popupEntry = root.PopupLayer.Open(
            _popupHost,
            Bounds,
            MacPopupPlacement.BottomStart,
            offset: 5f,
            lightDismiss: true,
            closeOnEscape: true,
            onClosed: OnPopupClosedFromLayer);
    }

    private void EnsurePopupHost()
    {
        if (_popupHost != null)
            return;

        _popupHost = new MacDatePickerPopupHost();
        _popupHost.Calendar.DateActivated += date =>
        {
            SetSelectedDateInternal(date, raiseEvent: true);
            CloseCalendar();
            MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
        };
    }

    private void OnPopupClosedFromLayer()
    {
        if (!_isCalendarOpen)
            return;

        _isCalendarOpen = false;
        _popupEntry = null;
        DetachFocusHook();
        _attachedRoot = null;
        InvalidateVisual();
        CalendarOpenChanged?.Invoke(false);
    }

    private void DetachFocusHook()
    {
        if (_attachedRoot != null && _focusChangedHandler != null)
        {
            _attachedRoot.FocusManager.FocusChanged -= _focusChangedHandler;
        }
        _focusChangedHandler = null;
    }

    private void CommitDigitBuffer()
    {
        if (_digitBuffer.Length == 0)
            return;

        string buffer = _digitBuffer;
        _digitBuffer = string.Empty;

        if (!int.TryParse(buffer, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
            return;

        int year = _selectedDate.Year;
        int month = _selectedDate.Month;
        int day = _selectedDate.Day;

        switch (_activeSegment)
        {
            case 0:
                year = MathHelper.Clamp(parsed, 1, 9999);
                day = Math.Min(day, DateTime.DaysInMonth(year, month));
                break;

            case 1:
                month = MathHelper.Clamp(parsed, 1, 12);
                day = Math.Min(day, DateTime.DaysInMonth(year, month));
                break;

            default:
                day = MathHelper.Clamp(parsed, 1, DateTime.DaysInMonth(year, month));
                break;
        }

        SetSelectedDateInternal(new DateTime(year, month, day), raiseEvent: true);
    }

    private void HandleDigitInput(char digit)
    {
        int maxDigits = _activeSegment == 0 ? 4 : 2;
        if (_digitBuffer.Length >= maxDigits)
            _digitBuffer = string.Empty;

        _digitBuffer += digit;

        if (!int.TryParse(_digitBuffer, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
            return;

        if (_activeSegment == 0)
        {
            if (_digitBuffer.Length == 4)
            {
                int year = MathHelper.Clamp(parsed, 1, 9999);
                int day = Math.Min(_selectedDate.Day, DateTime.DaysInMonth(year, _selectedDate.Month));
                _digitBuffer = string.Empty;
                SetSelectedDateInternal(new DateTime(year, _selectedDate.Month, day), raiseEvent: true);
                AdvanceVisualSegment(+1);
            }
            else
            {
                InvalidateVisual();
            }
            return;
        }

        if (_activeSegment == 1)
        {
            if (_digitBuffer.Length == 1)
            {
                if (parsed >= 2 && parsed <= 9)
                {
                    int day = Math.Min(_selectedDate.Day, DateTime.DaysInMonth(_selectedDate.Year, parsed));
                    _digitBuffer = string.Empty;
                    SetSelectedDateInternal(new DateTime(_selectedDate.Year, parsed, day), raiseEvent: true);
                    AdvanceVisualSegment(+1);
                }
                else
                {
                    InvalidateVisual();
                }
            }
            else
            {
                int month = MathHelper.Clamp(parsed, 1, 12);
                int day = Math.Min(_selectedDate.Day, DateTime.DaysInMonth(_selectedDate.Year, month));
                _digitBuffer = string.Empty;
                SetSelectedDateInternal(new DateTime(_selectedDate.Year, month, day), raiseEvent: true);
                AdvanceVisualSegment(+1);
            }
            return;
        }

        // Day segment
        int maxDay = DateTime.DaysInMonth(_selectedDate.Year, _selectedDate.Month);
        if (_digitBuffer.Length == 1)
        {
            if (parsed >= 4 && parsed <= 9)
            {
                int day = MathHelper.Clamp(parsed, 1, maxDay);
                _digitBuffer = string.Empty;
                SetSelectedDateInternal(new DateTime(_selectedDate.Year, _selectedDate.Month, day), raiseEvent: true);
            }
            else
            {
                InvalidateVisual();
            }
        }
        else
        {
            int day = MathHelper.Clamp(parsed, 1, maxDay);
            _digitBuffer = string.Empty;
            SetSelectedDateInternal(new DateTime(_selectedDate.Year, _selectedDate.Month, day), raiseEvent: true);
        }
    }

    private void AdvanceVisualSegment(int delta)
    {
        MacDateChrome.ParseDateFormatLayout(_dateFormat, out int[] order, out _);
        int visualIndex = 0;
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i] == _activeSegment)
            {
                visualIndex = i;
                break;
            }
        }

        int nextVisual = MathHelper.Clamp(visualIndex + delta, 0, order.Length - 1);
        ActiveSegment = order[nextVisual];
    }

    private string GetSegmentDisplayText(int segmentId)
    {
        if (_digitBuffer.Length > 0 && segmentId == _activeSegment)
        {
            return segmentId == 0
                ? _digitBuffer.PadLeft(4, '0')
                : _digitBuffer.PadLeft(2, '0');
        }

        return segmentId switch
        {
            0 => _selectedDate.Year.ToString("D4", CultureInfo.InvariantCulture),
            1 => _selectedDate.Month.ToString("D2", CultureInfo.InvariantCulture),
            _ => _selectedDate.Day.ToString("D2", CultureInfo.InvariantCulture)
        };
    }

    private float GetControlHeight() =>
        _controlSize switch
        {
            ControlSize.Mini => 20f,
            ControlSize.Small => 24f,
            ControlSize.Regular => 28f,
            ControlSize.Large => 34f,
            _ => 28f
        };

    private MacTextStyle BuildSegmentTextStyle(MacTheme theme, MacColor color, bool bold) =>
        theme.Typography.GetStyle(MacTypographyRole.Body, color, MacTextAlignment.Center) with
        {
            FontSize = ControlSizeMetrics.GetFontSize(_controlSize),
            Weight = bold ? MacFontWeight.SemiBold : MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private TextualLayout ComputeTextualLayout(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        MacTheme theme = EffectiveTheme;
        float stepperW = _stepper.IsVisible
            ? (_stepper.DesiredSize.Width > 0f ? _stepper.DesiredSize.Width : _stepper.Measure(new MacSize(40f, inner.Height)).Width)
            : 0f;
        float pillW = Math.Max(0f, inner.Width - (stepperW > 0f ? stepperW + StepperGap : 0f));
        MacRect pillRect = new(inner.X, inner.Y, pillW, inner.Height);

        bool showCalendarBtn = _style == MacDatePickerStyle.Combined;
        float calBtnW = showCalendarBtn ? Math.Max(22f, pillRect.Height - 2f) : 0f;
        MacRect calBtnRect = showCalendarBtn
            ? new MacRect(pillRect.Right - calBtnW - 1f, pillRect.Y + 1f, calBtnW, Math.Max(0f, pillRect.Height - 2f))
            : MacRect.Empty;
        float dividerX = showCalendarBtn ? calBtnRect.Left - 0.5f : pillRect.Right;

        MacDateChrome.ParseDateFormatLayout(_dateFormat, out int[] order, out string sep);
        MacTextStyle measureStyle = BuildSegmentTextStyle(theme, theme.LabelColor, bold: true);

        float yearW = Math.Max(34f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth("8888", measureStyle)) + SegmentHorizontalPad * 2f);
        float twoDigitW = Math.Max(20f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth("88", measureStyle)) + SegmentHorizontalPad * 2f);
        float sepW = Math.Max(8f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(sep, measureStyle)) + SeparatorGap * 2f);

        float segHeight = Math.Max(14f, pillRect.Height - 6f);
        float segY = pillRect.Y + (pillRect.Height - segHeight) * 0.5f;
        float cursorX = pillRect.X + PillHorizontalPadding;
        float maxRight = Math.Max(cursorX, dividerX - 4f);

        var segments = new SegmentBox[3];
        var sepRects = new MacRect[2];

        for (int i = 0; i < 3; i++)
        {
            int segId = order[i];
            float w = segId == 0 ? yearW : twoDigitW;
            float clampedW = Math.Max(0f, Math.Min(w, maxRight - cursorX));
            segments[i] = new SegmentBox(segId, GetSegmentDisplayText(segId), new MacRect(cursorX, segY, clampedW, segHeight));
            cursorX += clampedW;

            if (i < 2)
            {
                float sw = Math.Max(0f, Math.Min(sepW, maxRight - cursorX));
                sepRects[i] = new MacRect(cursorX, pillRect.Y, sw, pillRect.Height);
                cursorX += sw;
            }
        }

        return new TextualLayout(pillRect, calBtnRect, dividerX, segments, sepRects, sep);
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_style == MacDatePickerStyle.Graphical)
            return;

        if (_forwardedPressToStepper)
        {
            _stepper.OnPointerMoved(e);
            return;
        }

        if (!IsEnabled || Bounds.IsEmpty)
            return;

        TextualLayout layout = ComputeTextualLayout(Bounds);
        int hoveredSeg = -1;
        for (int i = 0; i < layout.Segments.Length; i++)
        {
            if (layout.Segments[i].Rect.Contains(e.Position))
            {
                hoveredSeg = layout.Segments[i].SegmentId;
                break;
            }
        }

        bool calHovered = !layout.CalendarButtonRect.IsEmpty && layout.CalendarButtonRect.Contains(e.Position);
        bool changed = hoveredSeg != _hoveredSegment || calHovered != _calendarButtonHovered;

        _hoveredSegment = hoveredSeg;
        _calendarButtonHovered = calHovered;
        Cursor = (calHovered || hoveredSeg >= 0) ? MacCursorType.Hand : MacCursorType.Arrow;

        if (changed)
            InvalidateVisual();
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredSegment >= 0 || _calendarButtonHovered)
        {
            _hoveredSegment = -1;
            _calendarButtonHovered = false;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || _style == MacDatePickerStyle.Graphical)
            return;

        if (_stepper.IsVisible && !_stepper.Bounds.IsEmpty && _stepper.Bounds.Contains(e.Position))
        {
            _forwardedPressToStepper = true;
            _stepper.OnPointerPressed(e);
            return;
        }

        TextualLayout layout = ComputeTextualLayout(Bounds);

        if (!layout.CalendarButtonRect.IsEmpty && layout.CalendarButtonRect.Contains(e.Position))
        {
            _calendarButtonPressed = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        for (int i = 0; i < layout.Segments.Length; i++)
        {
            if (layout.Segments[i].Rect.Contains(e.Position))
            {
                ActiveSegment = layout.Segments[i].SegmentId;
                e.Handled = true;
                InvalidateVisual();
                return;
            }
        }

        if (layout.PillRect.Contains(e.Position))
        {
            // Clicked on separator or pill padding: select nearest segment cleanly
            int nearestSeg = layout.Segments[0].SegmentId;
            float bestDist = float.MaxValue;
            for (int i = 0; i < layout.Segments.Length; i++)
            {
                float dist = Math.Abs(e.Position.X - layout.Segments[i].Rect.CenterX);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    nearestSeg = layout.Segments[i].SegmentId;
                }
            }
            ActiveSegment = nearestSeg;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_forwardedPressToStepper)
        {
            _forwardedPressToStepper = false;
            _stepper.OnPointerReleased(e);
            return;
        }

        if (_calendarButtonPressed)
        {
            _calendarButtonPressed = false;
            e.Handled = true;

            TextualLayout layout = ComputeTextualLayout(Bounds);
            if (IsEnabled && !layout.CalendarButtonRect.IsEmpty && layout.CalendarButtonRect.Contains(e.Position))
            {
                if (_isCalendarOpen)
                    CloseCalendar();
                else
                    OpenCalendar();
            }

            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _calendarButtonPressed || _forwardedPressToStepper;
        if (_forwardedPressToStepper)
        {
            _forwardedPressToStepper = false;
            _stepper.OnPointerCaptureLost();
            _stepper.OnPointerReleased(new MacPointerEventArgs(new MacPoint(-1f, -1f), MacPointerButton.Left));
        }

        _calendarButtonPressed = false;
        if (changed)
            InvalidateVisual();
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || _style == MacDatePickerStyle.Graphical || Math.Abs(e.DeltaY) < 0.001f)
            return;

        if (_hoveredSegment >= 0)
            ActiveSegment = _hoveredSegment;

        if (e.DeltaY > 0f)
            IncrementActiveSegment();
        else
            DecrementActiveSegment();

        e.Handled = true;
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || _style == MacDatePickerStyle.Graphical || string.IsNullOrEmpty(e.Text))
            return;

        for (int i = 0; i < e.Text.Length; i++)
        {
            char c = e.Text[i];
            if (c >= '0' && c <= '9')
            {
                HandleDigitInput(c);
                e.Handled = true;
            }
            else if (c == '/' || c == '-' || c == '.')
            {
                CommitDigitBuffer();
                AdvanceVisualSegment(+1);
                e.Handled = true;
            }
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _style == MacDatePickerStyle.Graphical || e == null)
            return;

        switch (e.Key)
        {
            case MacKey.Up:
                IncrementActiveSegment();
                e.Handled = true;
                break;

            case MacKey.Down:
                if ((e.Modifiers & MacKeyModifiers.Alt) != 0 && _style == MacDatePickerStyle.Combined && !_isCalendarOpen)
                {
                    OpenCalendar();
                }
                else
                {
                    DecrementActiveSegment();
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                CommitDigitBuffer();
                AdvanceVisualSegment(-1);
                e.Handled = true;
                break;

            case MacKey.Right:
                CommitDigitBuffer();
                AdvanceVisualSegment(+1);
                e.Handled = true;
                break;

            case MacKey.Backspace:
                if (_digitBuffer.Length > 0)
                {
                    _digitBuffer = _digitBuffer.Substring(0, _digitBuffer.Length - 1);
                    InvalidateVisual();
                }
                e.Handled = true;
                break;

            case MacKey.Enter:
                if (_digitBuffer.Length > 0)
                {
                    CommitDigitBuffer();
                }
                else if (_style == MacDatePickerStyle.Combined)
                {
                    if (_isCalendarOpen)
                        CloseCalendar();
                    else
                        OpenCalendar();
                }
                e.Handled = true;
                break;

            case MacKey.Space:
                if (_style == MacDatePickerStyle.Combined)
                {
                    if (_isCalendarOpen)
                        CloseCalendar();
                    else
                        OpenCalendar();
                    e.Handled = true;
                }
                break;

            case MacKey.Escape:
                if (_isCalendarOpen)
                {
                    CloseCalendar();
                    e.Handled = true;
                }
                else if (_digitBuffer.Length > 0)
                {
                    _digitBuffer = string.Empty;
                    InvalidateVisual();
                    e.Handled = true;
                }
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused)
        {
            CommitDigitBuffer();
        }
        InvalidateVisual();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        if (_style == MacDatePickerStyle.Graphical)
        {
            EnsureInlineCalendar();
            return _inlineCalendar!.Measure(availableSize);
        }

        MacTheme theme = EffectiveTheme;
        float h = GetControlHeight();
        MacSize stepperSize = _stepper.Measure(new MacSize(40f, h));

        MacDateChrome.ParseDateFormatLayout(_dateFormat, out _, out string sep);
        MacTextStyle style = BuildSegmentTextStyle(theme, theme.LabelColor, bold: true);

        float yearW = Math.Max(34f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth("8888", style)) + SegmentHorizontalPad * 2f);
        float twoW = Math.Max(20f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth("88", style)) + SegmentHorizontalPad * 2f);
        float sepW = Math.Max(8f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(sep, style)) + SeparatorGap * 2f);
        float calW = _style == MacDatePickerStyle.Combined ? Math.Max(24f, h) : 0f;

        float pillW = PillHorizontalPadding * 2f + yearW + twoW * 2f + sepW * 2f + calW + 4f;
        float desiredW = pillW + StepperGap + stepperSize.Width;
        float finalW = float.IsInfinity(availableSize.Width)
            ? desiredW
            : Math.Min(availableSize.Width, Math.Max(130f, desiredW));

        return new MacSize(finalW + Padding.Horizontal, Math.Max(h, stepperSize.Height) + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        if (_style == MacDatePickerStyle.Graphical)
        {
            EnsureInlineCalendar();
            _inlineCalendar!.Arrange(bounds);
            return;
        }

        MacRect inner = bounds.Deflate(Padding);
        MacSize stepperSize = _stepper.DesiredSize;
        if (stepperSize.IsEmpty)
            stepperSize = _stepper.Measure(new MacSize(40f, inner.Height));

        float stepperW = Math.Min(stepperSize.Width, Math.Max(0f, inner.Width * 0.35f));
        float stepperH = Math.Min(stepperSize.Height, inner.Height);
        float stepperX = inner.Right - stepperW;
        float stepperY = inner.Y + (inner.Height - stepperH) * 0.5f;
        _stepper.Arrange(new MacRect(stepperX, stepperY, stepperW, stepperH));

        if (_isCalendarOpen)
        {
            if (_popupEntry == null)
            {
                AttachPopupToLayerIfReady();
            }
            else
            {
                _popupEntry.Anchor = bounds;
                _attachedRoot?.PopupLayer.RepositionAll();
            }
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty || _style == MacDatePickerStyle.Graphical)
            return;

        MacTheme theme = EffectiveTheme;
        TextualLayout layout = ComputeTextualLayout(Bounds);
        if (layout.PillRect.IsEmpty)
            return;

        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);
        bool focusedOrOpen = IsFocused || _isCalendarOpen;
        bool hasValidationAccent = TryGetValidationAccentColor(theme, out MacColor validationColor);

        // 1. Recessed macOS input well + focus halo
        if (hasValidationAccent && focusedOrOpen && IsEnabled && ShowFocusRing)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                layout.PillRect,
                radius,
                ApplyElementOpacity(validationColor.WithOpacity(theme.IsDark ? 0.42 : 0.32)),
                squircle: true);
        }

        MacSelectorChrome.DrawInputWell(
            canvas,
            layout.PillRect,
            radius,
            theme,
            focusedOrOpen && !hasValidationAccent,
            IsEnabled,
            ApplyElementOpacity,
            IsHovered);

        if (hasValidationAccent)
        {
            canvas.DrawRoundRect(
                layout.PillRect,
                new MacCornerRadius(radius),
                fill: null,
                stroke: ApplyElementOpacity(validationColor.WithOpacity(focusedOrOpen ? 0.95 : 0.85)),
                strokeWidth: focusedOrOpen ? 1.25f : 1.15f,
                squircle: true);
        }

        // 2. Year / Month / Day segments with macOS accent selection pill
        for (int i = 0; i < layout.Segments.Length; i++)
        {
            SegmentBox seg = layout.Segments[i];
            if (seg.Rect.IsEmpty)
                continue;

            bool isActive = seg.SegmentId == _activeSegment;
            bool isSegHovered = seg.SegmentId == _hoveredSegment && IsEnabled;
            float segRadius = theme.IsLiquidGlass ? 5.5f : 4f;
            MacCornerRadius segCorner = new(segRadius);

            MacColor textColor;
            if (isActive && focusedOrOpen && IsEnabled)
            {
                canvas.DrawRoundRect(
                    seg.Rect,
                    segCorner,
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentSelection)),
                    squircle: true);
                textColor = theme.AccentForegroundColor;
            }
            else if (isActive)
            {
                MacColor inactiveFill = theme.AccentSelection.WithOpacity(theme.IsDark ? 0.24 : 0.16);
                canvas.DrawRoundRect(
                    seg.Rect,
                    segCorner,
                    new MacSolidBrush(ApplyElementOpacity(inactiveFill)),
                    squircle: true);
                textColor = theme.LabelColor;
            }
            else if (isSegHovered)
            {
                MacColor hoverFill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.09)
                    : MacColor.FromRgba(0, 0, 0, 0.055);
                canvas.DrawRoundRect(
                    seg.Rect,
                    segCorner,
                    new MacSolidBrush(ApplyElementOpacity(hoverFill)),
                    squircle: true);
                textColor = theme.LabelColor;
            }
            else
            {
                textColor = theme.LabelColor;
            }

            MacTextStyle segStyle = BuildSegmentTextStyle(theme, ApplyElementOpacity(textColor), bold: isActive && focusedOrOpen);
            canvas.DrawText(seg.Text, seg.Rect, segStyle);
        }

        // 3. Muted segment separators
        MacTextStyle sepStyle = theme.Typography.GetStyle(
            MacTypographyRole.Body,
            ApplyElementOpacity(theme.TertiaryLabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = ControlSizeMetrics.GetFontSize(_controlSize),
            Weight = MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        for (int i = 0; i < layout.SeparatorRects.Length; i++)
        {
            if (!layout.SeparatorRects[i].IsEmpty)
                canvas.DrawText(layout.SeparatorText, layout.SeparatorRects[i], sepStyle);
        }

        // 4. Calendar icon trigger button in Combined mode
        if (_style == MacDatePickerStyle.Combined && !layout.CalendarButtonRect.IsEmpty)
        {
            canvas.DrawLine(
                new MacPoint(layout.DividerX, layout.PillRect.Top + 4f),
                new MacPoint(layout.DividerX, layout.PillRect.Bottom - 4f),
                ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.75)),
                0.85f,
                roundCap: false);

            MacRect btnInner = layout.CalendarButtonRect.Deflate(2f);
            float btnRadius = Math.Max(3f, radius - 2f);

            if (_isCalendarOpen || _calendarButtonHovered || _calendarButtonPressed)
            {
                MacColor btnFill = _isCalendarOpen || _calendarButtonPressed
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                    : theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.09)
                        : MacColor.FromRgba(0, 0, 0, 0.055);

                canvas.DrawRoundRect(
                    btnInner,
                    new MacCornerRadius(btnRadius),
                    new MacSolidBrush(ApplyElementOpacity(btnFill)),
                    squircle: true);
            }

            float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
            MacRect iconRect = new(
                layout.CalendarButtonRect.CenterX - iconSize * 0.5f,
                layout.CalendarButtonRect.CenterY - iconSize * 0.5f,
                iconSize,
                iconSize);

            MacColor iconColor = _isCalendarOpen || _calendarButtonPressed
                ? theme.AccentColor
                : _calendarButtonHovered
                    ? theme.LabelColor
                    : theme.SecondaryLabelColor;

            MacDateChrome.DrawCalendarGlyph(
                canvas,
                iconRect,
                ApplyElementOpacity(iconColor),
                _controlSize == ControlSize.Mini ? 1.25f : 1.45f);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ComboBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Date Picker";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => FormattedDate;

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isCalendarOpen;

    /// <summary>
    /// Internal frosted glass popover shell hosting a <see cref="MacCalendar"/> inside <see cref="MacPopupLayer"/>.
    /// </summary>
    private sealed class MacDatePickerPopupHost : MacElement
    {
        public MacCalendar Calendar { get; }

        public MacDatePickerPopupHost()
        {
            Padding = new MacThickness(4f);
            IsFocusable = false;
            Calendar = new MacCalendar
            {
                SuppressCardChrome = true
            };
            AddChild(Calendar);
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            MacSize inner = Calendar.Measure(availableSize.Deflate(Padding));
            return inner.Inflate(Padding);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            Calendar.Arrange(bounds.Deflate(Padding));
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacDateChrome.DrawPopupSurface(canvas, Bounds, EffectiveTheme, ApplyElementOpacity);
        }

        /// <inheritdoc />
        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

        /// <inheritdoc />
        public override string GetAccessibilityName() =>
            !string.IsNullOrWhiteSpace(AccessibilityName)
                ? AccessibilityName!
                : (!string.IsNullOrWhiteSpace(Name) ? Name! : "Date Picker Popup");
    }
}

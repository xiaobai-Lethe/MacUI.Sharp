using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS Sequoia &amp; Liquid Glass combined date-and-time picker featuring a recessed
/// trigger well with an inline clear (<c>×</c>) pill, validation chrome (<see cref="IMacValidatable"/>),
/// keyboard minute stepping, and a frosted <see cref="MacPopupLayer"/> popover pairing a full
/// <see cref="MacCalendar"/> with interactive Hour / Minute / optional Second steppers, an optional
/// 12-hour <c>AM</c>/<c>PM</c> toggle, and quick <c>Now</c> / <c>Clear</c> / <c>Done</c> footer actions.
/// </summary>
public class MacDateTimePicker : MacElement, IMacValidatable
{
    private const string DefaultFormat = "yyyy-MM-dd HH:mm";
    private const string DefaultFormatWithSeconds = "yyyy-MM-dd HH:mm:ss";
    private const string Default12HourFormat = "yyyy-MM-dd hh:mm tt";
    private const string Default12HourFormatWithSeconds = "yyyy-MM-dd hh:mm:ss tt";

    private static readonly TimeSpan DefaultTimeOfDay = new(9, 0, 0);

    private readonly struct TriggerLayout
    {
        public TriggerLayout(
            MacRect textRect,
            MacRect clearRect,
            MacRect calendarRect,
            float dividerX)
        {
            TextRect = textRect;
            ClearRect = clearRect;
            CalendarRect = calendarRect;
            DividerX = dividerX;
        }

        public MacRect TextRect { get; }
        public MacRect ClearRect { get; }
        public MacRect CalendarRect { get; }
        public float DividerX { get; }
    }

    private DateTime? _selectedDateTime;
    private DateTime? _minDateTime;
    private DateTime? _maxDateTime;
    private string _format = DefaultFormat;
    private bool _use24HourFormat = true;
    private bool _showSeconds;
    private bool _isClearable = true;
    private bool _isReadOnly;
    private string? _placeholder;
    private bool _isOpen;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private MacValidationResult? _validation;

    private bool _clearHovered;
    private bool _clearPressed;
    private bool _calendarHovered;
    private bool _triggerPressed;

    private MacDateTimePopupHost? _popupHost;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    /// <summary>
    /// Raised whenever <see cref="SelectedDateTime"/> changes.
    /// </summary>
    public event Action<DateTime?>? SelectedDateTimeChanged;

    /// <summary>
    /// Raised whenever the combined calendar-and-time popover opens or closes.
    /// </summary>
    public event Action<bool>? OpenChanged;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes (<see cref="IMacValidatable"/>).
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    /// <summary>
    /// Raised whenever the validation outcome changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationChanged;

    /// <summary>
    /// Initializes a new <see cref="MacDateTimePicker"/> with no initial selection and regular sizing.
    /// </summary>
    public MacDateTimePicker()
        : this(selectedDateTime: null, controlSize: Theme.ControlSize.Regular)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacDateTimePicker"/> with an optional initial date-time value and control size.
    /// </summary>
    public MacDateTimePicker(
        DateTime? selectedDateTime,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;

        if (selectedDateTime.HasValue)
        {
            _selectedDateTime = ClampDateTime(selectedDateTime.Value, _minDateTime, _maxDateTime);
        }
    }

    /// <summary>
    /// Currently selected date and time, or <see langword="null"/> when empty.
    /// Non-null values are automatically clamped to [<see cref="MinDateTime"/>, <see cref="MaxDateTime"/>].
    /// </summary>
    public DateTime? SelectedDateTime
    {
        get => _selectedDateTime;
        set => SetSelectedDateTimeInternal(value, raiseEvent: true);
    }

    /// <summary>
    /// Optional minimum selectable date and time (inclusive).
    /// </summary>
    public DateTime? MinDateTime
    {
        get => _minDateTime;
        set
        {
            if (Nullable.Equals(_minDateTime, value))
                return;

            _minDateTime = value;
            if (_selectedDateTime.HasValue)
            {
                DateTime clamped = ClampDateTime(_selectedDateTime.Value, _minDateTime, _maxDateTime);
                if (clamped != _selectedDateTime.Value)
                {
                    SetSelectedDateTimeInternal(clamped, raiseEvent: true);
                    return;
                }
            }

            SyncPopupHostState();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional maximum selectable date and time (inclusive).
    /// </summary>
    public DateTime? MaxDateTime
    {
        get => _maxDateTime;
        set
        {
            if (Nullable.Equals(_maxDateTime, value))
                return;

            _maxDateTime = value;
            if (_selectedDateTime.HasValue)
            {
                DateTime clamped = ClampDateTime(_selectedDateTime.Value, _minDateTime, _maxDateTime);
                if (clamped != _selectedDateTime.Value)
                {
                    SetSelectedDateTimeInternal(clamped, raiseEvent: true);
                    return;
                }
            }

            SyncPopupHostState();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Display format pattern used to format <see cref="SelectedDateTime"/> (defaults to <c>"yyyy-MM-dd HH:mm"</c>).
    /// When left at the default pattern and <see cref="ShowSeconds"/> is <see langword="true"/>, formats as
    /// <c>"yyyy-MM-dd HH:mm:ss"</c> (or 12-hour <c>"yyyy-MM-dd hh:mm[:ss] tt"</c> when <see cref="Use24HourFormat"/> is <see langword="false"/>).
    /// </summary>
    public string Format
    {
        get => _format;
        set
        {
            string next = string.IsNullOrWhiteSpace(value) ? DefaultFormat : value!;
            if (string.Equals(_format, next, StringComparison.Ordinal))
                return;

            _format = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/> (default), displays 24-hour time (<c>00</c>–<c>23</c>);
    /// when <see langword="false"/>, displays 12-hour time (<c>01</c>–<c>12</c>) with an <c>AM</c>/<c>PM</c> toggle in the popup.
    /// </summary>
    public bool Use24HourFormat
    {
        get => _use24HourFormat;
        set
        {
            if (_use24HourFormat == value)
                return;

            _use24HourFormat = value;
            SyncPopupHostState();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, displays and allows stepping seconds (<c>00</c>–<c>59</c>) in both the trigger field and popup.
    /// Defaults to <see langword="false"/>.
    /// </summary>
    public bool ShowSeconds
    {
        get => _showSeconds;
        set
        {
            if (_showSeconds == value)
                return;

            _showSeconds = value;
            SyncPopupHostState();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/> (default), shows an inline trailing clear (<c>×</c>) pill button in the trigger field
    /// and a clear action in the popup whenever a value is selected and the control is editable.
    /// </summary>
    public bool IsClearable
    {
        get => _isClearable;
        set
        {
            if (_isClearable == value)
                return;

            _isClearable = value;
            if (!IsClearButtonVisible)
            {
                _clearHovered = false;
                _clearPressed = false;
            }
            SyncPopupHostState();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, blocks user popup opening, clearing, and keyboard editing while still allowing focus and value display.
    /// </summary>
    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (_isReadOnly == value)
                return;

            _isReadOnly = value;
            if (_isReadOnly)
            {
                Close();
                ResetInteractionStates();
            }

            Cursor = _isReadOnly ? MacCursorType.Arrow : MacCursorType.Hand;
            SyncPopupHostState();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional placeholder string shown when <see cref="SelectedDateTime"/> is <see langword="null"/>.
    /// When <see langword="null"/>, a localized default prompt is displayed.
    /// </summary>
    public string? Placeholder
    {
        get => _placeholder;
        set
        {
            if (string.Equals(_placeholder, value, StringComparison.Ordinal))
                return;

            _placeholder = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether the combined calendar-and-time popover is currently open.
    /// </summary>
    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (value)
                Open();
            else
                Close();
        }
    }

    /// <summary>
    /// Apple HIG control sizing scale (<see cref="MacUI.Sharp.Theme.ControlSize.Mini"/> through <see cref="MacUI.Sharp.Theme.ControlSize.Large"/>).
    /// </summary>
    public Theme.ControlSize ControlSize
    {
        get => _controlSize;
        set
        {
            if (_controlSize == value)
                return;

            _controlSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Formatted representation of <see cref="SelectedDateTime"/> according to <see cref="Format"/>,
    /// <see cref="ShowSeconds"/>, and <see cref="Use24HourFormat"/>, or an empty string when unset.
    /// </summary>
    public string DisplayText =>
        _selectedDateTime.HasValue
            ? FormatDateTimeSafe(_selectedDateTime.Value, ResolveEffectiveFormat())
            : string.Empty;

    /// <summary>
    /// Bounding rectangle of the inline trailing clear (<c>×</c>) pill button in element coordinates,
    /// or <see cref="MacRect.Empty"/> when not currently visible.
    /// </summary>
    public MacRect ClearButtonBounds => ComputeTriggerLayout(GetFieldRowRect()).ClearRect;

    /// <summary>
    /// Optional synchronous validation delegate invoked whenever <see cref="SelectedDateTime"/> changes
    /// or <see cref="Validate"/> is called explicitly.
    /// </summary>
    public Func<DateTime?, MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Current validation result attached to this picker, or <see langword="null"/> when unvalidated.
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
            InvalidateMeasure();
            InvalidateVisual();

            MacValidationResult nextState = ValidationState;
            if (!Equals(previousState, nextState))
                RaiseValidationChanged(nextState);
        }
    }

    /// <inheritdoc />
    public MacValidationResult ValidationState
    {
        get => _validation ?? MacValidationResult.Success;
        set => Validation = value ?? MacValidationResult.Success;
    }

    /// <summary>
    /// Current validation message, or <see langword="null"/> when none is set.
    /// </summary>
    public string? ValidationMessage => _validation?.Message;

    /// <inheritdoc />
    public MacValidationResult Validate()
    {
        Func<DateTime?, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_selectedDateTime) ?? MacValidationResult.Success;
        }

        return ValidationState;
    }

    /// <summary>
    /// Clears any active validation state and restores <see cref="ValidationState"/> to <see cref="MacValidationResult.Success"/>.
    /// </summary>
    public void ClearValidation()
    {
        Validation = null;
    }

    /// <summary>
    /// Assigns a validation outcome directly from <paramref name="severity"/> and an optional <paramref name="message"/>.
    /// </summary>
    public void SetValidation(MacValidationSeverity severity, string? message = null)
    {
        Validation = severity switch
        {
            MacValidationSeverity.None => string.IsNullOrEmpty(message)
                ? MacValidationResult.Success
                : new MacValidationResult(true, MacValidationSeverity.None, message),
            MacValidationSeverity.Info => new MacValidationResult(true, MacValidationSeverity.Info, message),
            MacValidationSeverity.Warning => new MacValidationResult(true, MacValidationSeverity.Warning, message),
            MacValidationSeverity.Error => new MacValidationResult(false, MacValidationSeverity.Error, message),
            _ => MacValidationResult.Success
        };
    }

    /// <summary>
    /// Assigns a <see cref="MacValidationResult"/> directly (treating <see langword="null"/> as <see cref="MacValidationResult.Success"/>).
    /// </summary>
    public void SetValidation(MacValidationResult? result)
    {
        Validation = result ?? MacValidationResult.Success;
    }

    /// <summary>
    /// Opens the combined <see cref="MacCalendar"/> and time-stepper popover via <see cref="MacPopupLayer"/>.
    /// </summary>
    public void Open()
    {
        if (!IsEnabled || _isReadOnly || _isOpen)
            return;

        _isOpen = true;
        AttachPopupToLayerIfReady();
        InvalidateVisual();
        OpenChanged?.Invoke(true);
    }

    /// <summary>
    /// Closes the combined calendar-and-time popover if currently open.
    /// </summary>
    public void Close()
    {
        if (!_isOpen)
            return;

        _isOpen = false;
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
        OpenChanged?.Invoke(false);
    }

    /// <summary>
    /// Clears <see cref="SelectedDateTime"/> to <see langword="null"/> when enabled and editable.
    /// </summary>
    public void Clear()
    {
        if (!IsEnabled || _isReadOnly)
            return;

        SetSelectedDateTimeInternal(null, raiseEvent: true);
    }

    /// <summary>
    /// Selects the current local date and time (<see cref="DateTime.Now"/>), clamped to
    /// [<see cref="MinDateTime"/>, <see cref="MaxDateTime"/>], when enabled and editable.
    /// </summary>
    public void SelectNow()
    {
        if (!IsEnabled || _isReadOnly)
            return;

        SetSelectedDateTimeInternal(DateTime.Now, raiseEvent: true);
    }

    private bool IsClearButtonVisible =>
        _isClearable && _selectedDateTime.HasValue && IsEnabled && !_isReadOnly;

    private bool HasValidationError =>
        _validation != null && (!_validation.IsValid || _validation.Severity == MacValidationSeverity.Error);

    private bool HasValidationWarning =>
        _validation != null && _validation.IsValid && _validation.Severity == MacValidationSeverity.Warning;

    private bool HasValidationInfo =>
        _validation != null && _validation.IsValid && _validation.Severity == MacValidationSeverity.Info;

    private bool HasValidationCaption =>
        _validation != null &&
        (!_validation.IsValid || _validation.Severity != MacValidationSeverity.None) &&
        !string.IsNullOrWhiteSpace(_validation.Message);

    private void RaiseValidationChanged(MacValidationResult nextState)
    {
        ValidationStateChanged?.Invoke(nextState);
        ValidationChanged?.Invoke(nextState);
    }

    private void SetSelectedDateTimeInternal(DateTime? value, bool raiseEvent)
    {
        DateTime? clamped = value.HasValue
            ? ClampDateTime(value.Value, _minDateTime, _maxDateTime)
            : null;

        bool changed = !Nullable.Equals(_selectedDateTime, clamped);
        _selectedDateTime = clamped;

        if (!IsClearButtonVisible)
        {
            _clearHovered = false;
            _clearPressed = false;
        }

        SyncPopupHostState();
        InvalidateVisual();

        if (changed && raiseEvent)
        {
            SelectedDateTimeChanged?.Invoke(_selectedDateTime);
            if (Validator != null)
            {
                Validate();
            }
        }
    }

    internal void ApplyCalendarDateSelection(DateTime date)
    {
        if (!IsEnabled || _isReadOnly)
            return;

        TimeSpan time = _selectedDateTime.HasValue
            ? _selectedDateTime.Value.TimeOfDay
            : DefaultTimeOfDay;
        DateTimeKind kind = _selectedDateTime.HasValue
            ? _selectedDateTime.Value.Kind
            : DateTimeKind.Unspecified;

        DateTime candidate = new DateTime(
            date.Year,
            date.Month,
            date.Day,
            time.Hours,
            time.Minutes,
            time.Seconds,
            kind);

        SetSelectedDateTimeInternal(candidate, raiseEvent: true);
    }

    internal void AdjustTimePart(int hourDelta, int minuteDelta, int secondDelta)
    {
        if (!IsEnabled || _isReadOnly)
            return;

        DateTime baseDt = _selectedDateTime ?? CreateDefaultBaseDateTime();
        int hour = ((baseDt.Hour + hourDelta) % 24 + 24) % 24;
        int minute = ((baseDt.Minute + minuteDelta) % 60 + 60) % 60;
        int second = ((baseDt.Second + secondDelta) % 60 + 60) % 60;

        DateTime candidate = new DateTime(
            baseDt.Year,
            baseDt.Month,
            baseDt.Day,
            hour,
            minute,
            second,
            baseDt.Kind);

        SetSelectedDateTimeInternal(candidate, raiseEvent: true);
    }

    internal void SetMeridiem(bool isPm)
    {
        if (!IsEnabled || _isReadOnly)
            return;

        DateTime baseDt = _selectedDateTime ?? CreateDefaultBaseDateTime();
        int hour = baseDt.Hour;
        if (isPm && hour < 12)
            hour += 12;
        else if (!isPm && hour >= 12)
            hour -= 12;

        DateTime candidate = new DateTime(
            baseDt.Year,
            baseDt.Month,
            baseDt.Day,
            hour,
            baseDt.Minute,
            baseDt.Second,
            baseDt.Kind);

        SetSelectedDateTimeInternal(candidate, raiseEvent: true);
    }

    private void AdjustMinutesBy(int deltaMinutes)
    {
        if (!IsEnabled || _isReadOnly)
            return;

        DateTime baseDt = _selectedDateTime ?? CreateDefaultBaseDateTime();
        DateTime candidate = SafeAddMinutes(baseDt, deltaMinutes);
        SetSelectedDateTimeInternal(candidate, raiseEvent: true);
    }

    private DateTime CreateDefaultBaseDateTime()
    {
        DateTime today = DateTime.Today;
        DateTime candidate = new DateTime(
            today.Year,
            today.Month,
            today.Day,
            DefaultTimeOfDay.Hours,
            DefaultTimeOfDay.Minutes,
            DefaultTimeOfDay.Seconds);
        return ClampDateTime(candidate, _minDateTime, _maxDateTime);
    }

    private static DateTime SafeAddMinutes(DateTime value, int deltaMinutes)
    {
        long deltaTicks = (long)deltaMinutes * TimeSpan.TicksPerMinute;
        long targetTicks = value.Ticks + deltaTicks;

        if (targetTicks < DateTime.MinValue.Ticks)
            return DateTime.MinValue;
        if (targetTicks > DateTime.MaxValue.Ticks)
            return DateTime.MaxValue;

        return new DateTime(targetTicks, value.Kind);
    }

    private static DateTime ClampDateTime(DateTime value, DateTime? minDateTime, DateTime? maxDateTime)
    {
        DateTime? min = minDateTime;
        DateTime? max = maxDateTime;

        if (min.HasValue && max.HasValue && min.Value > max.Value)
        {
            DateTime tmp = min.Value;
            min = max.Value;
            max = tmp;
        }

        if (min.HasValue && value < min.Value)
            value = min.Value;
        if (max.HasValue && value > max.Value)
            value = max.Value;

        return value;
    }

    private string ResolveEffectiveFormat()
    {
        if (string.Equals(_format, DefaultFormat, StringComparison.Ordinal))
        {
            if (_use24HourFormat)
                return _showSeconds ? DefaultFormatWithSeconds : DefaultFormat;
            return _showSeconds ? Default12HourFormatWithSeconds : Default12HourFormat;
        }

        return _format;
    }

    private string FormatDateTimeSafe(DateTime value, string format)
    {
        string fmt = string.IsNullOrWhiteSpace(format) ? DefaultFormat : format;
        try
        {
            return value.ToString(fmt, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            string fallback = _showSeconds ? DefaultFormatWithSeconds : DefaultFormat;
            return value.ToString(fallback, CultureInfo.InvariantCulture);
        }
    }

    private string ResolveEffectivePlaceholder()
    {
        if (!string.IsNullOrEmpty(_placeholder))
            return _placeholder!;

        return MacLocalization.Current.Get(
            "datetime.placeholder",
            MacLocalization.Current.IsChinese ? "选择日期和时间" : "Select date & time");
    }

    private void AttachPopupToLayerIfReady()
    {
        if (!_isOpen || _popupEntry != null)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        EnsurePopupHost();
        SyncPopupHostState(anchorCalendarToSelection: true);
        _popupHost!.LocalTheme = LocalTheme;

        _attachedRoot = root;
        _focusChangedHandler = (_, next) =>
        {
            if (next != null &&
                !ReferenceEquals(next, this) &&
                !MacDateChrome.IsDescendantOf(next, _popupHost))
            {
                Close();
            }
        };
        root.FocusManager.FocusChanged += _focusChangedHandler;

        _popupEntry = root.PopupLayer.Open(
            _popupHost,
            this,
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

        _popupHost = new MacDateTimePopupHost(this);
    }

    private void SyncPopupHostState(bool anchorCalendarToSelection = false)
    {
        if (_popupHost == null)
            return;

        _popupHost.SyncFromOwner(
            _selectedDateTime,
            _minDateTime,
            _maxDateTime,
            _use24HourFormat,
            _showSeconds,
            _isClearable && !_isReadOnly,
            anchorCalendarToSelection);
    }

    private void OnPopupClosedFromLayer()
    {
        if (!_isOpen)
            return;

        _isOpen = false;
        _popupEntry = null;
        DetachFocusHook();
        _attachedRoot = null;
        InvalidateVisual();
        OpenChanged?.Invoke(false);
    }

    private void DetachFocusHook()
    {
        if (_attachedRoot != null && _focusChangedHandler != null)
        {
            _attachedRoot.FocusManager.FocusChanged -= _focusChangedHandler;
        }
        _focusChangedHandler = null;
    }

    private void ResetInteractionStates()
    {
        _clearHovered = false;
        _clearPressed = false;
        _calendarHovered = false;
        _triggerPressed = false;
    }

    private float GetControlHeight() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 20f,
            Theme.ControlSize.Small => 24f,
            Theme.ControlSize.Regular => 28f,
            Theme.ControlSize.Large => 34f,
            _ => 28f
        };

    private float GetHorizontalPadding() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 7f,
            Theme.ControlSize.Small => 8f,
            Theme.ControlSize.Regular => 9f,
            Theme.ControlSize.Large => 10f,
            _ => 9f
        };

    private float GetClearPillSize() =>
        _controlSize switch
        {
            Theme.ControlSize.Mini => 12f,
            Theme.ControlSize.Small => 14f,
            Theme.ControlSize.Regular => 15f,
            Theme.ControlSize.Large => 16f,
            _ => 15f
        };

    private MacRect GetFieldRowRect()
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return MacRect.Empty;

        if (!HasValidationCaption)
            return inner;

        float rowH = GetControlHeight();
        if (inner.Height > rowH + 4f)
            return new MacRect(inner.X, inner.Y, inner.Width, rowH);

        return inner;
    }

    private TriggerLayout ComputeTriggerLayout(MacRect fieldRect)
    {
        if (fieldRect.IsEmpty)
            return new TriggerLayout(MacRect.Empty, MacRect.Empty, MacRect.Empty, 0f);

        float calBtnW = Math.Max(22f, fieldRect.Height - 2f);
        MacRect calRect = new(
            fieldRect.Right - calBtnW - 1f,
            fieldRect.Y + 1f,
            calBtnW,
            Math.Max(0f, fieldRect.Height - 2f));
        float dividerX = calRect.Left - 0.5f;

        float rightEdge = dividerX - 4f;
        MacRect clearRect = MacRect.Empty;
        if (IsClearButtonVisible)
        {
            float clearSize = Math.Min(GetClearPillSize(), Math.Max(10f, fieldRect.Height - 6f));
            float clearX = rightEdge - clearSize - 1f;
            if (clearX > fieldRect.X + 12f)
            {
                clearRect = new MacRect(
                    clearX,
                    fieldRect.Y + (fieldRect.Height - clearSize) * 0.5f,
                    clearSize,
                    clearSize);
                rightEdge = clearRect.Left - 5f;
            }
        }

        float leftEdge = fieldRect.X + GetHorizontalPadding();
        float textW = Math.Max(0f, rightEdge - leftEdge);
        MacRect textRect = new(leftEdge, fieldRect.Y, textW, fieldRect.Height);

        return new TriggerLayout(textRect, clearRect, calRect, dividerX);
    }

    private MacColor ResolveValidationBorderColor(MacTheme theme)
    {
        if (HasValidationError)
            return MacInputHelpers.ResolveValidationErrorColor(theme);
        if (HasValidationWarning)
            return MacSystemColors.SystemOrange.Resolve(theme.IsDark);
        return MacSystemColors.SystemBlue.Resolve(theme.IsDark);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ComboBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_placeholder))
            return _placeholder!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;

        return MacLocalization.Current.Get(
            "datetime.accessibleName",
            MacLocalization.Current.IsChinese ? "日期和时间选择器" : "Date and time picker");
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => DisplayText;

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        if (_isOpen && _popupEntry == null)
        {
            AttachPopupToLayerIfReady();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        Close();
        ResetInteractionStates();
        base.OnDetachedFromVisualTree();
    }

    /// <inheritdoc />
    protected override void OnEffectiveVisibilityChanged(bool isEffectivelyVisible)
    {
        base.OnEffectiveVisibilityChanged(isEffectivelyVisible);
        if (!isEffectivelyVisible && _isOpen)
        {
            Close();
        }
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_clearPressed || _triggerPressed)
        {
            _clearPressed = false;
            _triggerPressed = false;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled || Bounds.IsEmpty)
            return;

        MacRect fieldRect = GetFieldRowRect();
        TriggerLayout layout = ComputeTriggerLayout(fieldRect);
        bool clearHover = !layout.ClearRect.IsEmpty && layout.ClearRect.Inflate(2f, 2f).Contains(e.Position);
        bool calHover = !clearHover && !_isReadOnly && !layout.CalendarRect.IsEmpty && layout.CalendarRect.Contains(e.Position);

        MacCursorType nextCursor = _isReadOnly
            ? MacCursorType.Arrow
            : (clearHover || calHover || fieldRect.Contains(e.Position) ? MacCursorType.Hand : MacCursorType.Arrow);

        if (clearHover != _clearHovered || calHover != _calendarHovered || Cursor != nextCursor)
        {
            _clearHovered = clearHover;
            _calendarHovered = calHover;
            Cursor = nextCursor;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_clearHovered || _calendarHovered)
        {
            _clearHovered = false;
            _calendarHovered = false;
            Cursor = _isReadOnly ? MacCursorType.Arrow : MacCursorType.Hand;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || _isReadOnly || Bounds.IsEmpty)
            return;

        MacRect fieldRect = GetFieldRowRect();
        TriggerLayout layout = ComputeTriggerLayout(fieldRect);

        if (!layout.ClearRect.IsEmpty && layout.ClearRect.Inflate(2f, 2f).Contains(e.Position))
        {
            _clearPressed = true;
            _triggerPressed = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (fieldRect.Contains(e.Position))
        {
            _triggerPressed = true;
            _clearPressed = false;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_clearPressed && !_triggerPressed)
            return;

        bool wasClear = _clearPressed;
        bool wasTrigger = _triggerPressed;
        _clearPressed = false;
        _triggerPressed = false;
        e.Handled = true;

        MacRect fieldRect = GetFieldRowRect();
        TriggerLayout layout = ComputeTriggerLayout(fieldRect);

        if (wasClear && IsEnabled && !_isReadOnly && !layout.ClearRect.IsEmpty && layout.ClearRect.Inflate(2f, 2f).Contains(e.Position))
        {
            Clear();
            return;
        }

        if (wasTrigger && IsEnabled && !_isReadOnly && fieldRect.Contains(e.Position))
        {
            if (_isOpen)
                Close();
            else
                Open();
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || _isReadOnly || _isOpen || !IsFocused || Math.Abs(e.DeltaY) < 0.001f)
            return;

        AdjustMinutesBy(e.DeltaY > 0f ? +1 : -1);
        e.Handled = true;
    }

    /// <inheritdoc />
    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (e.Key == MacKey.Escape)
        {
            if (_isOpen)
            {
                Close();
                e.Handled = true;
            }
            return;
        }

        if (_isReadOnly)
            return;

        switch (e.Key)
        {
            case MacKey.Space:
            case MacKey.Enter:
                if (_isOpen)
                    Close();
                else
                    Open();
                e.Handled = true;
                break;

            case MacKey.Up:
                if (!_isOpen)
                {
                    AdjustMinutesBy(+1);
                    e.Handled = true;
                }
                break;

            case MacKey.Down:
                if (!_isOpen)
                {
                    bool altDown = (e.Modifiers & MacKeyModifiers.Alt) != 0;
                    if (altDown || !_selectedDateTime.HasValue)
                        Open();
                    else
                        AdjustMinutesBy(-1);
                    e.Handled = true;
                }
                break;

            case MacKey.Delete:
            case MacKey.Backspace:
                if (_isClearable && _selectedDateTime.HasValue)
                {
                    Clear();
                    e.Handled = true;
                }
                break;
        }
    }

    /// <inheritdoc />
    public override void OnFocusChanged(bool isFocused)
    {
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float rowH = GetControlHeight();
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacTextStyle measureStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Medium
        };

        string sampleValue = FormatDateTimeSafe(new DateTime(2026, 12, 28, 23, 59, 59), ResolveEffectiveFormat());
        float sampleW = MacTextMetrics.MeasureSingleLineWidth(sampleValue, measureStyle);
        float placeholderW = MacTextMetrics.MeasureSingleLineWidth(ResolveEffectivePlaceholder(), measureStyle);
        float textW = Math.Max(sampleW, placeholderW);

        float clearAllowance = _isClearable ? (GetClearPillSize() + 6f) : 0f;
        float calBtnW = Math.Max(22f, rowH - 2f);
        float desiredW = GetHorizontalPadding() + textW + clearAllowance + calBtnW + 14f;
        float minW = (_showSeconds || !_use24HourFormat) ? 196f : 172f;
        desiredW = Math.Max(minW, desiredW);

        float finalW = float.IsInfinity(availableSize.Width)
            ? desiredW
            : Math.Min(availableSize.Width, desiredW);

        float totalH = rowH;
        if (HasValidationCaption)
            totalH += MacInputHelpers.ValidationCaptionGap + MacInputHelpers.ValidationCaptionHeight;

        return new MacSize(finalW + Padding.Horizontal, totalH + Padding.Vertical);
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);

        if (_isOpen)
        {
            if (_popupEntry == null)
            {
                AttachPopupToLayerIfReady();
            }
            else if (_attachedRoot != null)
            {
                _popupEntry.Anchor = _attachedRoot.PopupLayer.ResolveAnchorBounds(this);
                _attachedRoot.PopupLayer.RepositionAll();
            }
        }
    }

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect fieldRect = GetFieldRowRect();
        if (fieldRect.IsEmpty)
            return;

        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);
        MacCornerRadius corner = new(radius);
        bool focusedOrOpen = IsFocused || _isOpen;
        bool hasValidationVisual = HasValidationError || HasValidationWarning || HasValidationInfo;

        // 1. Recessed Apple macOS input well + focus halo + validation border
        if (hasValidationVisual || _isReadOnly)
        {
            MacColor valColor = hasValidationVisual ? ResolveValidationBorderColor(theme) : theme.AccentColor;

            if (focusedOrOpen && IsEnabled && ShowFocusRing)
            {
                MacColor haloColor = hasValidationVisual
                    ? valColor.WithOpacity(theme.IsDark ? 0.42 : 0.30)
                    : theme.FocusRingColor;

                MacButtonChrome.DrawFocusRing(
                    canvas,
                    fieldRect,
                    radius,
                    ApplyElementOpacity(haloColor),
                    squircle: true);
            }

            MacColor surfaceColor = _isReadOnly
                ? (theme.IsDark ? theme.InputBackground.Lighten(3) : theme.InputBackground.Darken(2))
                : theme.InputBackground;

            MacColor borderColor = hasValidationVisual
                ? valColor.WithOpacity(focusedOrOpen ? 0.95 : 0.85)
                : focusedOrOpen && IsEnabled
                    ? theme.AccentColor.WithOpacity(0.84)
                    : IsHovered && IsEnabled
                        ? theme.BorderHigh
                        : theme.BorderMid;

            float strokeWidth = hasValidationVisual
                ? (focusedOrOpen ? 1.25f : 1.15f)
                : (focusedOrOpen && IsEnabled ? 1.15f : 0.9f);

            canvas.DrawRoundRect(
                fieldRect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(surfaceColor)),
                stroke: ApplyElementOpacity(borderColor),
                strokeWidth: strokeWidth,
                squircle: true);

            canvas.DrawShadow(fieldRect, corner, theme.ControlRecessedShadow, squircle: true);
        }
        else
        {
            MacSelectorChrome.DrawInputWell(
                canvas,
                fieldRect,
                radius,
                theme,
                focusedOrOpen,
                IsEnabled,
                ApplyElementOpacity,
                IsHovered);
        }

        TriggerLayout layout = ComputeTriggerLayout(fieldRect);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);

        // 2. Formatted date-time text or placeholder clipped cleanly inside the field well
        if (!layout.TextRect.IsEmpty)
        {
            bool hasValue = _selectedDateTime.HasValue;
            string textToDraw = hasValue ? DisplayText : ResolveEffectivePlaceholder();
            MacColor textColor = hasValue ? theme.LabelColor : theme.TertiaryLabelColor;

            MacTextStyle textStyle = theme.Typography.GetStyle(
                MacTypographyRole.Body,
                ApplyElementOpacity(textColor),
                MacTextAlignment.Start) with
            {
                FontSize = fontSize,
                Weight = hasValue ? MacFontWeight.Medium : MacFontWeight.Regular,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.Save();
            try
            {
                canvas.ClipRect(layout.TextRect);
                canvas.DrawText(textToDraw, layout.TextRect, textStyle);
            }
            finally
            {
                canvas.Restore();
            }
        }

        // 3. Inline trailing clear (x) pill button
        if (!layout.ClearRect.IsEmpty)
        {
            MacSelectorChrome.DrawClearPill(
                canvas,
                layout.ClearRect,
                theme,
                _clearHovered || _clearPressed,
                ApplyElementOpacity);
        }

        // 4. Vertical hairline divider + calendar-clock trigger button
        if (!layout.CalendarRect.IsEmpty)
        {
            canvas.DrawLine(
                new MacPoint(layout.DividerX, fieldRect.Top + 4f),
                new MacPoint(layout.DividerX, fieldRect.Bottom - 4f),
                ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.75)),
                0.85f,
                roundCap: false);

            MacRect btnInner = layout.CalendarRect.Deflate(2f);
            float btnRadius = Math.Max(3f, radius - 2f);

            if ((_isOpen || _calendarHovered || _triggerPressed) && IsEnabled && !_isReadOnly)
            {
                MacColor btnFill = _isOpen || _triggerPressed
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
                layout.CalendarRect.CenterX - iconSize * 0.5f,
                layout.CalendarRect.CenterY - iconSize * 0.5f,
                iconSize,
                iconSize);

            MacColor iconColor = _isOpen || _triggerPressed
                ? theme.AccentColor
                : _calendarHovered && !_isReadOnly
                    ? theme.LabelColor
                    : theme.SecondaryLabelColor;

            DrawDateTimeTriggerGlyph(
                canvas,
                iconRect,
                theme,
                ApplyElementOpacity(iconColor),
                _controlSize == Theme.ControlSize.Mini ? 1.25f : 1.4f);
        }

        // 5. Validation caption below field when non-empty message is active
        if (HasValidationCaption)
        {
            float captionY = fieldRect.Bottom + MacInputHelpers.ValidationCaptionGap;
            float captionH = Math.Max(MacInputHelpers.ValidationCaptionHeight, Bounds.Bottom - Padding.Bottom - captionY);
            MacRect captionRect = new(fieldRect.X + 2f, captionY, Math.Max(0f, fieldRect.Width - 4f), captionH);

            if (HasValidationError)
            {
                MacInputHelpers.DrawValidationCaption(canvas, captionRect, _validation!.Message!, theme, ApplyElementOpacity);
            }
            else
            {
                MacColor captionColor = ApplyElementOpacity(ResolveValidationBorderColor(theme));
                MacTextStyle captionStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Caption1,
                    captionColor,
                    MacTextAlignment.Start) with
                {
                    FontSize = 11f,
                    Weight = MacFontWeight.Medium,
                    VerticalAlignment = MacVerticalAlignment.Top,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(_validation!.Message!, captionRect, captionStyle);
            }
        }
    }

    private void DrawDateTimeTriggerGlyph(
        IMacCanvas canvas,
        MacRect iconRect,
        MacTheme theme,
        MacColor strokeColor,
        float strokeWidth)
    {
        if (iconRect.IsEmpty)
            return;

        MacDateChrome.DrawCalendarGlyph(canvas, iconRect, strokeColor, strokeWidth);

        // Draw subtle miniature clock badge in lower-right corner at Small/Regular/Large sizes
        float iconSize = Math.Min(iconRect.Width, iconRect.Height);
        if (iconSize < 12f)
            return;

        float badgeD = Math.Max(6.2f, iconSize * 0.48f);
        float badgeR = badgeD * 0.5f;
        float bx = iconRect.Right - badgeD + 1.1f;
        float by = iconRect.Bottom - badgeD + 1.1f;
        MacRect badgeRect = new(bx, by, badgeD, badgeD);

        canvas.DrawEllipse(
            badgeRect.Inflate(0.6f, 0.6f),
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)));
        canvas.DrawEllipse(
            badgeRect,
            fill: null,
            stroke: strokeColor,
            strokeWidth: 1.05f);

        float cx = badgeRect.CenterX;
        float cy = badgeRect.CenterY;
        MacPoint center = new(cx, cy);
        canvas.DrawLine(
            center,
            new MacPoint(cx, cy - badgeR * 0.52f),
            strokeColor,
            1.0f,
            roundCap: true);
        canvas.DrawLine(
            center,
            new MacPoint(cx + badgeR * 0.45f, cy + badgeR * 0.15f),
            strokeColor,
            1.0f,
            roundCap: true);
    }

    /// <summary>
    /// Internal frosted glass popover shell combining a real <see cref="MacCalendar"/> with
    /// macOS Hour / Minute / optional Second steppers, an optional AM/PM segmented toggle,
    /// and a bottom footer hosting <c>Now</c> / <c>Clear</c> / <c>Done</c> pill buttons.
    /// </summary>
    private sealed class MacDateTimePopupHost : MacElement
    {
        private const float ColumnGap = 13f;
        private const float FooterHeight = 32f;
        private const float FooterGap = 6f;
        private const float TimePaneWidthTwoCol = 128f;
        private const float TimePaneWidthThreeCol = 166f;
        private const float UnitColWidth = 38f;
        private const float ColonSlotWidth = 10f;
        private const float StepBtnHeight = 24f;
        private const float ValueBoxHeight = 34f;
        private const float StepGap = 5f;
        private const float UnitLabelHeight = 14f;
        private const float AmPmHeight = 26f;

        private enum PopupPart
        {
            None = 0,
            HourUp = 1,
            HourDown = 2,
            MinuteUp = 3,
            MinuteDown = 4,
            SecondUp = 5,
            SecondDown = 6,
            AmButton = 7,
            PmButton = 8,
            NowButton = 9,
            ClearButton = 10,
            DoneButton = 11
        }

        private readonly struct TimeColumnLayout
        {
            public TimeColumnLayout(
                MacRect timePaneRect,
                MacRect headerRect,
                MacRect hourColRect,
                MacRect hourUpRect,
                MacRect hourValueRect,
                MacRect hourDownRect,
                MacRect hourLabelRect,
                MacRect colon1Rect,
                MacRect minuteColRect,
                MacRect minuteUpRect,
                MacRect minuteValueRect,
                MacRect minuteDownRect,
                MacRect minuteLabelRect,
                MacRect colon2Rect,
                MacRect secondColRect,
                MacRect secondUpRect,
                MacRect secondValueRect,
                MacRect secondDownRect,
                MacRect secondLabelRect,
                MacRect amPmTrackRect,
                MacRect amRect,
                MacRect pmRect,
                MacRect nowRect,
                MacRect clearRect,
                MacRect doneRect)
            {
                TimePaneRect = timePaneRect;
                HeaderRect = headerRect;
                HourColRect = hourColRect;
                HourUpRect = hourUpRect;
                HourValueRect = hourValueRect;
                HourDownRect = hourDownRect;
                HourLabelRect = hourLabelRect;
                Colon1Rect = colon1Rect;
                MinuteColRect = minuteColRect;
                MinuteUpRect = minuteUpRect;
                MinuteValueRect = minuteValueRect;
                MinuteDownRect = minuteDownRect;
                MinuteLabelRect = minuteLabelRect;
                Colon2Rect = colon2Rect;
                SecondColRect = secondColRect;
                SecondUpRect = secondUpRect;
                SecondValueRect = secondValueRect;
                SecondDownRect = secondDownRect;
                SecondLabelRect = secondLabelRect;
                AmPmTrackRect = amPmTrackRect;
                AmRect = amRect;
                PmRect = pmRect;
                NowRect = nowRect;
                ClearRect = clearRect;
                DoneRect = doneRect;
            }

            public MacRect TimePaneRect { get; }
            public MacRect HeaderRect { get; }
            public MacRect HourColRect { get; }
            public MacRect HourUpRect { get; }
            public MacRect HourValueRect { get; }
            public MacRect HourDownRect { get; }
            public MacRect HourLabelRect { get; }
            public MacRect Colon1Rect { get; }
            public MacRect MinuteColRect { get; }
            public MacRect MinuteUpRect { get; }
            public MacRect MinuteValueRect { get; }
            public MacRect MinuteDownRect { get; }
            public MacRect MinuteLabelRect { get; }
            public MacRect Colon2Rect { get; }
            public MacRect SecondColRect { get; }
            public MacRect SecondUpRect { get; }
            public MacRect SecondValueRect { get; }
            public MacRect SecondDownRect { get; }
            public MacRect SecondLabelRect { get; }
            public MacRect AmPmTrackRect { get; }
            public MacRect AmRect { get; }
            public MacRect PmRect { get; }
            public MacRect NowRect { get; }
            public MacRect ClearRect { get; }
            public MacRect DoneRect { get; }
        }

        private readonly MacDateTimePicker _owner;
        private readonly MacCalendar _calendar;

        private DateTime? _selectedDateTime;
        private bool _use24Hour = true;
        private bool _showSeconds;
        private bool _allowClear = true;
        private bool _syncingCalendar;

        private PopupPart _hoveredPart = PopupPart.None;
        private PopupPart _pressedPart = PopupPart.None;

        public MacDateTimePopupHost(MacDateTimePicker owner)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Padding = new MacThickness(6f, 6f, 6f, 8f);
            IsFocusable = false;

            _calendar = new MacCalendar
            {
                SuppressCardChrome = true,
                ShowTodayButton = true
            };
            _calendar.DateActivated += OnCalendarDateActivated;
            AddChild(_calendar);
        }

        public MacCalendar Calendar => _calendar;

        public void SyncFromOwner(
            DateTime? selectedDateTime,
            DateTime? minDateTime,
            DateTime? maxDateTime,
            bool use24Hour,
            bool showSeconds,
            bool allowClear,
            bool anchorCalendarToSelection)
        {
            bool layoutChanged = _use24Hour != use24Hour || _showSeconds != showSeconds || _allowClear != allowClear;

            _selectedDateTime = selectedDateTime;
            _use24Hour = use24Hour;
            _showSeconds = showSeconds;
            _allowClear = allowClear;

            _syncingCalendar = true;
            try
            {
                _calendar.MinDate = minDateTime.HasValue ? MacDateChrome.NormalizeDate(minDateTime.Value) : null;
                _calendar.MaxDate = maxDateTime.HasValue ? MacDateChrome.NormalizeDate(maxDateTime.Value) : null;
                _calendar.SetSelectedDateSilent(selectedDateTime);

                if (anchorCalendarToSelection)
                {
                    _calendar.ViewMode = MacCalendarViewMode.Month;
                    _calendar.SetDisplayMonthSilent(selectedDateTime ?? DateTime.Today);
                }
                else if (selectedDateTime.HasValue)
                {
                    _calendar.SetDisplayMonthSilent(selectedDateTime.Value);
                }
            }
            finally
            {
                _syncingCalendar = false;
            }

            if (layoutChanged)
                InvalidateMeasure();

            InvalidateVisual();
        }

        private void OnCalendarDateActivated(DateTime date)
        {
            if (_syncingCalendar)
                return;

            _owner.ApplyCalendarDateSelection(date);
        }

        private float GetTimePaneWidth() =>
            _showSeconds ? TimePaneWidthThreeCol : TimePaneWidthTwoCol;

        private TimeSpan GetDisplayTime() =>
            _selectedDateTime.HasValue ? _selectedDateTime.Value.TimeOfDay : DefaultTimeOfDay;

        private string GetNowLabel() =>
            MacLocalization.Current.Get("datetime.now", MacLocalization.Current.IsChinese ? "此刻" : "Now");

        private string GetDoneLabel() =>
            MacLocalization.Current.Get("common.done", MacLocalization.Current.IsChinese ? "完成" : "Done");

        private string GetTimeHeaderLabel() =>
            MacLocalization.Current.Get("datetime.time", MacLocalization.Current.IsChinese ? "时间" : "Time");

        private TimeColumnLayout ComputeLayout(MacRect bounds)
        {
            MacRect inner = bounds.Deflate(Padding);
            float bodyH = Math.Max(0f, inner.Height - FooterHeight - FooterGap);
            float timePaneW = Math.Min(GetTimePaneWidth(), Math.Max(0f, inner.Width));
            float calW = Math.Max(0f, inner.Width - timePaneW - ColumnGap);
            MacRect timePane = new(inner.X + calW + ColumnGap, inner.Y, timePaneW, bodyH);

            MacRect headerRect = new(timePane.X + 8f, timePane.Y + 11f, Math.Max(0f, timePane.Width - 16f), 26f);

            int colCount = _showSeconds ? 3 : 2;
            float totalColsW = colCount * UnitColWidth + (colCount - 1) * ColonSlotWidth;
            float stepperBlockH = StepBtnHeight + StepGap + ValueBoxHeight + StepGap + StepBtnHeight + 4f + UnitLabelHeight;
            float amPmBlockH = _use24Hour ? 0f : (14f + AmPmHeight);
            float combinedH = stepperBlockH + amPmBlockH;

            float contentTop = headerRect.Bottom + 8f;
            float availableV = Math.Max(0f, timePane.Bottom - contentTop - 8f);
            float startY = contentTop + Math.Max(0f, (availableV - combinedH) * 0.5f);
            float startX = timePane.X + (timePane.Width - totalColsW) * 0.5f;

            void ComputeUnitColumn(
                float x,
                out MacRect colRect,
                out MacRect upRect,
                out MacRect valRect,
                out MacRect downRect,
                out MacRect lblRect)
            {
                colRect = new MacRect(x, startY, UnitColWidth, stepperBlockH);
                upRect = new MacRect(x + 3f, startY, UnitColWidth - 6f, StepBtnHeight);
                valRect = new MacRect(x, upRect.Bottom + StepGap, UnitColWidth, ValueBoxHeight);
                downRect = new MacRect(x + 3f, valRect.Bottom + StepGap, UnitColWidth - 6f, StepBtnHeight);
                lblRect = new MacRect(x, downRect.Bottom + 4f, UnitColWidth, UnitLabelHeight);
            }

            ComputeUnitColumn(startX, out MacRect hCol, out MacRect hUp, out MacRect hVal, out MacRect hDown, out MacRect hLbl);
            MacRect colon1 = new(hCol.Right, hVal.Y, ColonSlotWidth, hVal.Height);

            float minX = colon1.Right;
            ComputeUnitColumn(minX, out MacRect mCol, out MacRect mUp, out MacRect mVal, out MacRect mDown, out MacRect mLbl);

            MacRect colon2 = MacRect.Empty;
            MacRect sCol = MacRect.Empty;
            MacRect sUp = MacRect.Empty;
            MacRect sVal = MacRect.Empty;
            MacRect sDown = MacRect.Empty;
            MacRect sLbl = MacRect.Empty;

            if (_showSeconds)
            {
                colon2 = new MacRect(mCol.Right, mVal.Y, ColonSlotWidth, mVal.Height);
                ComputeUnitColumn(colon2.Right, out sCol, out sUp, out sVal, out sDown, out sLbl);
            }

            MacRect amPmTrack = MacRect.Empty;
            MacRect amRect = MacRect.Empty;
            MacRect pmRect = MacRect.Empty;
            if (!_use24Hour)
            {
                float trackW = Math.Min(108f, Math.Max(72f, timePane.Width - 20f));
                float trackX = timePane.X + (timePane.Width - trackW) * 0.5f;
                float trackY = hLbl.Bottom + 14f;
                amPmTrack = new MacRect(trackX, trackY, trackW, AmPmHeight);
                float halfW = (trackW - 4f) * 0.5f;
                amRect = new MacRect(trackX + 2f, trackY + 2f, halfW, AmPmHeight - 4f);
                pmRect = new MacRect(amRect.Right, trackY + 2f, halfW, AmPmHeight - 4f);
            }

            // Footer buttons: left "Now", right "Clear" (optional) + "Done"
            MacRect footerRect = new(inner.X + 8f, inner.Bottom - FooterHeight, Math.Max(0f, inner.Width - 16f), FooterHeight);
            const float pillH = 22f;
            float pillY = footerRect.Y + (footerRect.Height - pillH) * 0.5f;
            MacTextStyle pillMeasureStyle = EffectiveTheme.Typography.Subheadline with
            {
                FontSize = 11f,
                Weight = MacFontWeight.Medium
            };

            string nowLabel = GetNowLabel();
            float nowW = Math.Max(50f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(nowLabel, pillMeasureStyle)) + 18f);
            MacRect nowRect = new(footerRect.X, pillY, nowW, pillH);

            string doneLabel = GetDoneLabel();
            float doneW = Math.Max(54f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(doneLabel, pillMeasureStyle)) + 20f);
            MacRect doneRect = new(footerRect.Right - doneW, pillY, doneW, pillH);

            MacRect clearRect = MacRect.Empty;
            if (_allowClear && _selectedDateTime.HasValue)
            {
                string clearLabel = MacDateChrome.GetClearLabel();
                float clearW = Math.Max(50f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(clearLabel, pillMeasureStyle)) + 18f);
                clearRect = new MacRect(doneRect.Left - 6f - clearW, pillY, clearW, pillH);
            }

            return new TimeColumnLayout(
                timePane,
                headerRect,
                hCol, hUp, hVal, hDown, hLbl,
                colon1,
                mCol, mUp, mVal, mDown, mLbl,
                colon2,
                sCol, sUp, sVal, sDown, sLbl,
                amPmTrack, amRect, pmRect,
                nowRect, clearRect, doneRect);
        }

        private PopupPart HitTestPart(MacPoint point, TimeColumnLayout layout)
        {
            if (layout.HourUpRect.Contains(point)) return PopupPart.HourUp;
            if (layout.HourDownRect.Contains(point)) return PopupPart.HourDown;
            if (layout.MinuteUpRect.Contains(point)) return PopupPart.MinuteUp;
            if (layout.MinuteDownRect.Contains(point)) return PopupPart.MinuteDown;
            if (_showSeconds && layout.SecondUpRect.Contains(point)) return PopupPart.SecondUp;
            if (_showSeconds && layout.SecondDownRect.Contains(point)) return PopupPart.SecondDown;
            if (!_use24Hour && layout.AmRect.Contains(point)) return PopupPart.AmButton;
            if (!_use24Hour && layout.PmRect.Contains(point)) return PopupPart.PmButton;
            if (layout.NowRect.Contains(point)) return PopupPart.NowButton;
            if (!layout.ClearRect.IsEmpty && layout.ClearRect.Contains(point)) return PopupPart.ClearButton;
            if (layout.DoneRect.Contains(point)) return PopupPart.DoneButton;
            return PopupPart.None;
        }

        private void ExecutePart(PopupPart part)
        {
            switch (part)
            {
                case PopupPart.HourUp:
                    _owner.AdjustTimePart(+1, 0, 0);
                    break;
                case PopupPart.HourDown:
                    _owner.AdjustTimePart(-1, 0, 0);
                    break;
                case PopupPart.MinuteUp:
                    _owner.AdjustTimePart(0, +1, 0);
                    break;
                case PopupPart.MinuteDown:
                    _owner.AdjustTimePart(0, -1, 0);
                    break;
                case PopupPart.SecondUp:
                    _owner.AdjustTimePart(0, 0, +1);
                    break;
                case PopupPart.SecondDown:
                    _owner.AdjustTimePart(0, 0, -1);
                    break;
                case PopupPart.AmButton:
                    _owner.SetMeridiem(isPm: false);
                    break;
                case PopupPart.PmButton:
                    _owner.SetMeridiem(isPm: true);
                    break;
                case PopupPart.NowButton:
                    _owner.SelectNow();
                    break;
                case PopupPart.ClearButton:
                    _owner.Clear();
                    break;
                case PopupPart.DoneButton:
                    _owner.Close();
                    MacWindowRoot.FindFor(_owner)?.FocusManager.SetFocus(_owner);
                    break;
            }
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            if (Bounds.IsEmpty)
                return;

            TimeColumnLayout layout = ComputeLayout(Bounds);
            PopupPart hit = HitTestPart(e.Position, layout);
            if (hit != _hoveredPart)
            {
                _hoveredPart = hit;
                Cursor = hit != PopupPart.None ? MacCursorType.Hand : MacCursorType.Arrow;
                InvalidateVisual();
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            if (_hoveredPart != PopupPart.None)
            {
                _hoveredPart = PopupPart.None;
                Cursor = MacCursorType.Arrow;
                InvalidateVisual();
            }
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || Bounds.IsEmpty)
                return;

            TimeColumnLayout layout = ComputeLayout(Bounds);
            _pressedPart = HitTestPart(e.Position, layout);
            e.Handled = true;
            InvalidateVisual();
        }

        public override void OnPointerReleased(MacPointerEventArgs e)
        {
            if (_pressedPart == PopupPart.None)
                return;

            PopupPart releasedFrom = _pressedPart;
            _pressedPart = PopupPart.None;
            e.Handled = true;

            if (!Bounds.IsEmpty)
            {
                TimeColumnLayout layout = ComputeLayout(Bounds);
                if (HitTestPart(e.Position, layout) == releasedFrom)
                {
                    ExecutePart(releasedFrom);
                }
            }

            InvalidateVisual();
        }

        public override void OnPointerCaptureLost()
        {
            base.OnPointerCaptureLost();
            if (_pressedPart != PopupPart.None)
            {
                _pressedPart = PopupPart.None;
                InvalidateVisual();
            }
        }

        public override void OnScrollWheel(MacScrollEventArgs e)
        {
            if (Bounds.IsEmpty || Math.Abs(e.DeltaY) < 0.001f)
                return;

            TimeColumnLayout layout = ComputeLayout(Bounds);
            int delta = e.DeltaY > 0f ? +1 : -1;

            if (layout.HourColRect.Contains(e.Position))
            {
                _owner.AdjustTimePart(delta, 0, 0);
                e.Handled = true;
            }
            else if (layout.MinuteColRect.Contains(e.Position))
            {
                _owner.AdjustTimePart(0, delta, 0);
                e.Handled = true;
            }
            else if (_showSeconds && layout.SecondColRect.Contains(e.Position))
            {
                _owner.AdjustTimePart(0, 0, delta);
                e.Handled = true;
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float timePaneW = GetTimePaneWidth();
            MacSize calAvail = new(
                float.IsInfinity(availableSize.Width)
                    ? float.PositiveInfinity
                    : Math.Max(0f, availableSize.Width - Padding.Horizontal - ColumnGap - timePaneW),
                float.IsInfinity(availableSize.Height)
                    ? float.PositiveInfinity
                    : Math.Max(0f, availableSize.Height - Padding.Vertical - FooterHeight - FooterGap));

            MacSize calSize = _calendar.Measure(calAvail);
            float bodyH = Math.Max(calSize.Height, 252f);
            float totalW = calSize.Width + ColumnGap + timePaneW + Padding.Horizontal;
            float totalH = bodyH + FooterGap + FooterHeight + Padding.Vertical;
            return new MacSize(totalW, totalH);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            MacRect inner = bounds.Deflate(Padding);
            float bodyH = Math.Max(0f, inner.Height - FooterHeight - FooterGap);
            float timePaneW = Math.Min(GetTimePaneWidth(), Math.Max(0f, inner.Width));
            float calW = Math.Max(0f, inner.Width - timePaneW - ColumnGap);

            _calendar.Arrange(new MacRect(inner.X, inner.Y, calW, bodyH));
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacDateChrome.DrawPopupSurface(canvas, Bounds, theme, ApplyElementOpacity);

            MacRect inner = Bounds.Deflate(Padding);
            float bodyH = Math.Max(0f, inner.Height - FooterHeight - FooterGap);
            TimeColumnLayout layout = ComputeLayout(Bounds);

            // 1. Vertical separator between calendar and time column
            float sepX = layout.TimePaneRect.Left - ColumnGap * 0.5f;
            canvas.DrawLine(
                new MacPoint(sepX, inner.Top + 10f),
                new MacPoint(sepX, inner.Top + bodyH - 8f),
                ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.75)),
                0.85f,
                roundCap: false);

            // 2. Time pane header ("Time" / "时间") + live summary preview
            TimeSpan time = GetDisplayTime();
            int displayHour = _use24Hour
                ? time.Hours
                : (time.Hours % 12 == 0 ? 12 : time.Hours % 12);
            bool isPm = time.Hours >= 12;

            MacTextStyle headerStyle = theme.Typography.GetStyle(
                MacTypographyRole.Headline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 12.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(GetTimeHeaderLabel(), layout.HeaderRect, headerStyle);

            // Subtle hairline beneath Time header aligned visually with calendar header divider
            float headerRuleY = layout.HeaderRect.Bottom + 4f;
            canvas.DrawLine(
                new MacPoint(layout.TimePaneRect.Left + 10f, headerRuleY),
                new MacPoint(layout.TimePaneRect.Right - 10f, headerRuleY),
                ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.65)),
                0.75f,
                roundCap: false);

            // 3. Hour / Minute / optional Second stepper columns
            bool isChinese = MacLocalization.Current.IsChinese;
            DrawUnitStepperColumn(
                canvas,
                theme,
                displayHour.ToString("D2", CultureInfo.InvariantCulture),
                isChinese ? "时" : "HR",
                layout.HourUpRect,
                layout.HourValueRect,
                layout.HourDownRect,
                layout.HourLabelRect,
                PopupPart.HourUp,
                PopupPart.HourDown);

            DrawColonSeparator(canvas, theme, layout.Colon1Rect);

            DrawUnitStepperColumn(
                canvas,
                theme,
                time.Minutes.ToString("D2", CultureInfo.InvariantCulture),
                isChinese ? "分" : "MIN",
                layout.MinuteUpRect,
                layout.MinuteValueRect,
                layout.MinuteDownRect,
                layout.MinuteLabelRect,
                PopupPart.MinuteUp,
                PopupPart.MinuteDown);

            if (_showSeconds)
            {
                DrawColonSeparator(canvas, theme, layout.Colon2Rect);
                DrawUnitStepperColumn(
                    canvas,
                    theme,
                    time.Seconds.ToString("D2", CultureInfo.InvariantCulture),
                    isChinese ? "秒" : "SEC",
                    layout.SecondUpRect,
                    layout.SecondValueRect,
                    layout.SecondDownRect,
                    layout.SecondLabelRect,
                    PopupPart.SecondUp,
                    PopupPart.SecondDown);
            }

            // 4. Optional AM/PM segmented toggle in 12-hour mode
            if (!_use24Hour && !layout.AmPmTrackRect.IsEmpty)
            {
                DrawAmPmToggle(canvas, theme, layout.AmPmTrackRect, layout.AmRect, layout.PmRect, isPm);
            }

            // 5. Horizontal hairline separator above footer
            float footerSepY = inner.Top + bodyH + FooterGap * 0.5f;
            canvas.DrawLine(
                new MacPoint(inner.Left + 8f, footerSepY),
                new MacPoint(inner.Right - 8f, footerSepY),
                ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.75)),
                0.85f,
                roundCap: false);

            // 6. Footer action pills ("Now", optional "Clear", "Done")
            DrawFooterPill(
                canvas,
                layout.NowRect,
                GetNowLabel(),
                theme,
                _hoveredPart == PopupPart.NowButton,
                _pressedPart == PopupPart.NowButton,
                isPrimary: false,
                isAccentHint: true);

            if (!layout.ClearRect.IsEmpty)
            {
                DrawFooterPill(
                    canvas,
                    layout.ClearRect,
                    MacDateChrome.GetClearLabel(),
                    theme,
                    _hoveredPart == PopupPart.ClearButton,
                    _pressedPart == PopupPart.ClearButton,
                    isPrimary: false,
                    isAccentHint: false);
            }

            DrawFooterPill(
                canvas,
                layout.DoneRect,
                GetDoneLabel(),
                theme,
                _hoveredPart == PopupPart.DoneButton,
                _pressedPart == PopupPart.DoneButton,
                isPrimary: true,
                isAccentHint: false);
        }

        private void DrawUnitStepperColumn(
            IMacCanvas canvas,
            MacTheme theme,
            string valueText,
            string unitLabel,
            MacRect upRect,
            MacRect valueRect,
            MacRect downRect,
            MacRect labelRect,
            PopupPart upPart,
            PopupPart downPart)
        {
            DrawStepButton(canvas, theme, upRect, isUp: true, _hoveredPart == upPart, _pressedPart == upPart);

            // Recessed numeric capsule
            float boxRadius = theme.IsLiquidGlass ? 8f : 6f;
            MacColor boxFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.08)
                : MacColor.FromRgba(0, 0, 0, 0.045);

            canvas.DrawRoundRect(
                valueRect,
                new MacCornerRadius(boxRadius),
                new MacSolidBrush(ApplyElementOpacity(boxFill)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.8f,
                squircle: true);

            MacTextStyle valStyle = theme.Typography.GetStyle(
                MacTypographyRole.Headline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 15f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(valueText, valueRect, valStyle);

            DrawStepButton(canvas, theme, downRect, isUp: false, _hoveredPart == downPart, _pressedPart == downPart);

            MacTextStyle unitStyle = theme.Typography.GetStyle(
                MacTypographyRole.Caption2,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 10f,
                Weight = MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(unitLabel, labelRect, unitStyle);
        }

        private void DrawStepButton(
            IMacCanvas canvas,
            MacTheme theme,
            MacRect rect,
            bool isUp,
            bool isHovered,
            bool isPressed)
        {
            float r = theme.IsLiquidGlass ? 7f : 5f;
            if (isPressed || isHovered)
            {
                MacColor fill = isPressed
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.30 : 0.18)
                    : (theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.11)
                        : MacColor.FromRgba(0, 0, 0, 0.065));

                canvas.DrawRoundRect(
                    rect,
                    new MacCornerRadius(r),
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    squircle: true);
            }

            MacColor chevronColor = isPressed
                ? theme.AccentColor
                : isHovered
                    ? theme.LabelColor
                    : theme.SecondaryLabelColor;

            float cx = rect.CenterX;
            float cy = rect.CenterY;
            float halfW = 4.2f;
            float halfH = 2.4f;

            var path = new MacVectorPath();
            if (isUp)
            {
                path.MoveTo(cx - halfW, cy + halfH);
                path.LineTo(cx, cy - halfH);
                path.LineTo(cx + halfW, cy + halfH);
            }
            else
            {
                path.MoveTo(cx - halfW, cy - halfH);
                path.LineTo(cx, cy + halfH);
                path.LineTo(cx + halfW, cy - halfH);
            }

            canvas.DrawPath(path, fill: null, stroke: ApplyElementOpacity(chevronColor), strokeWidth: 1.55f, roundCap: true);
        }

        private void DrawColonSeparator(IMacCanvas canvas, MacTheme theme, MacRect rect)
        {
            if (rect.IsEmpty)
                return;

            MacTextStyle colonStyle = theme.Typography.GetStyle(
                MacTypographyRole.Headline,
                ApplyElementOpacity(theme.TertiaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 15f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(":", rect, colonStyle);
        }

        private void DrawAmPmToggle(
            IMacCanvas canvas,
            MacTheme theme,
            MacRect trackRect,
            MacRect amRect,
            MacRect pmRect,
            bool isPm)
        {
            float trackRadius = trackRect.Height * 0.5f;
            MacColor trackFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.09)
                : MacColor.FromRgba(0, 0, 0, 0.06);

            canvas.DrawRoundRect(
                trackRect,
                new MacCornerRadius(trackRadius),
                new MacSolidBrush(ApplyElementOpacity(trackFill)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.75f,
                squircle: false);

            MacRect activeRect = isPm ? pmRect : amRect;
            canvas.DrawRoundRect(
                activeRect,
                new MacCornerRadius(activeRect.Height * 0.5f),
                new MacSolidBrush(ApplyElementOpacity(theme.AccentColor)),
                squircle: false);

            DrawMeridiemHalf(canvas, theme, amRect, "AM", !isPm, _hoveredPart == PopupPart.AmButton);
            DrawMeridiemHalf(canvas, theme, pmRect, "PM", isPm, _hoveredPart == PopupPart.PmButton);
        }

        private void DrawMeridiemHalf(
            IMacCanvas canvas,
            MacTheme theme,
            MacRect rect,
            string label,
            bool isActive,
            bool isHovered)
        {
            if (!isActive && isHovered)
            {
                MacColor hoverFill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.08)
                    : MacColor.FromRgba(0, 0, 0, 0.05);
                canvas.DrawRoundRect(
                    rect,
                    new MacCornerRadius(rect.Height * 0.5f),
                    new MacSolidBrush(ApplyElementOpacity(hoverFill)),
                    squircle: false);
            }

            MacColor fg = isActive
                ? theme.AccentForegroundColor
                : (isHovered ? theme.LabelColor : theme.SecondaryLabelColor);

            MacTextStyle style = theme.Typography.GetStyle(
                MacTypographyRole.Caption1,
                ApplyElementOpacity(fg),
                MacTextAlignment.Center) with
            {
                FontSize = 11f,
                Weight = isActive ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(label, rect, style);
        }

        private void DrawFooterPill(
            IMacCanvas canvas,
            MacRect rect,
            string text,
            MacTheme theme,
            bool isHovered,
            bool isPressed,
            bool isPrimary,
            bool isAccentHint)
        {
            if (rect.IsEmpty)
                return;

            MacCornerRadius corner = new(rect.Height * 0.5f);
            MacBrush fillBrush;
            MacColor border;
            MacColor fg;

            if (isPrimary)
            {
                MacColor top = isPressed ? theme.AccentDark : (isHovered ? theme.AccentHover : theme.AccentLight);
                MacColor bottom = isPressed ? theme.AccentDark2 : theme.AccentColor;
                fillBrush = MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom));
                border = theme.AccentDark2.WithOpacity(0.45);
                fg = theme.AccentForegroundColor;
            }
            else if (isAccentHint)
            {
                MacColor fill = isPressed
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.34 : 0.22)
                    : isHovered
                        ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                        : theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.08)
                            : MacColor.FromRgba(0, 0, 0, 0.05);
                fillBrush = new MacSolidBrush(ApplyElementOpacity(fill));
                border = isHovered || isPressed
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.48 : 0.35)
                    : theme.BorderLow;
                fg = isHovered || isPressed ? theme.AccentColor : theme.LabelColor;
            }
            else
            {
                MacColor fill = isPressed
                    ? theme.ControlPressedBackground
                    : isHovered
                        ? theme.ControlHoverBackground
                        : MacColor.Transparent;
                fillBrush = new MacSolidBrush(ApplyElementOpacity(fill));
                border = isHovered || isPressed ? theme.BorderMid : theme.BorderLow;
                fg = isHovered || isPressed ? theme.LabelColor : theme.SecondaryLabelColor;
            }

            canvas.DrawRoundRect(
                rect,
                corner,
                fillBrush,
                stroke: ApplyElementOpacity(border),
                strokeWidth: 0.75f,
                squircle: false);

            MacTextStyle textStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(fg),
                MacTextAlignment.Center) with
            {
                FontSize = 11f,
                Weight = isPrimary ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(text, rect, textStyle);
        }
    }
}

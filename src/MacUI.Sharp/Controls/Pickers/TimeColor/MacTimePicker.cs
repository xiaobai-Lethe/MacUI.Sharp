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
/// Presentation style for <see cref="MacTimePicker"/>.
/// </summary>
public enum MacTimePickerStyle
{
    /// <summary>
    /// Recessed macOS segmented textual time field paired with a trailing <see cref="MacStepper"/>.
    /// </summary>
    TextualStepper = 0,

    /// <summary>
    /// Inline photorealistic Apple macOS interactive analog clock dial.
    /// </summary>
    GraphicalClock = 1,

    /// <summary>
    /// Recessed segmented textual time field with an embedded <see cref="MacStepper"/> and a clock toggle
    /// button that opens an interactive analog clock inside a frosted <see cref="MacPopupLayer"/> popover.
    /// </summary>
    Combined = 2
}

/// <summary>
/// Authentic Apple macOS Sequoia &amp; Liquid Glass time picker supporting segmented textual entry with
/// embedded <see cref="MacStepper"/>, direct digit typing, keyboard stepping, and a photorealistic
/// interactive analog clock dial rendered inline or inside a frosted <see cref="MacPopupLayer"/> popover.
/// </summary>
public sealed class MacTimePicker : MacElement, IMacValidatable
{
    private const int SecondsPerDay = 86400;
    private const float StepperGap = 4f;
    private const float FieldHorizontalPadding = 7f;
    private const float ClockButtonWidth = 22f;
    private const float DefaultGraphicalSize = 148f;
    private const float MinGraphicalSize = 84f;

    private static readonly TimeSpan DefaultInitialTime = new(9, 41, 0);

    private readonly MacStepper _stepper;
    private readonly MacAnalogClockFace _inlineClock;

    private TimeSpan _selectedTime;
    private bool _use24HourFormat = true;
    private bool _showSeconds;
    private MacTimePickerStyle _style = MacTimePickerStyle.Combined;
    private int _activeSegment;
    private bool _isClockOpen;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private MacValidationResult? _validation;

    private int _hoveredSegment = -1;
    private bool _isClockButtonHovered;
    private bool _isClockButtonPressed;
    private bool _forwardedPressToStepper;
    private bool _forwardedPressToClock;
    private bool _syncingStepper;

    private int _pendingDigit = -1;
    private char _suppressNextTextInputChar = '\0';

    private MacPopover? _clockPopover;
    private MacClockPopoverBody? _popoverBody;

    /// <summary>
    /// Raised whenever <see cref="SelectedTime"/> changes.
    /// </summary>
    public event Action<TimeSpan>? SelectedTimeChanged;

    /// <summary>
    /// Raised whenever the floating clock popover opens or closes.
    /// </summary>
    public event Action<bool>? ClockOpenChanged;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacTimePicker()
        : this(initialTime: null, style: MacTimePickerStyle.Combined, controlSize: Theme.ControlSize.Regular)
    {
    }

    public MacTimePicker(
        TimeSpan? initialTime,
        MacTimePickerStyle style = MacTimePickerStyle.Combined,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _selectedTime = NormalizeTime(initialTime ?? DefaultInitialTime);
        _style = style;
        _controlSize = controlSize;

        IsFocusable = true;
        Cursor = MacCursorType.Arrow;

        _stepper = new MacStepper(
            value: 0.0,
            minimum: -1_000_000.0,
            maximum: 1_000_000.0,
            step: 1.0,
            controlSize: _controlSize)
        {
            WrapAround = true,
            IsFocusable = false
        };
        _stepper.ValueChanged += OnStepperValueChanged;
        AddChild(_stepper);

        _inlineClock = new MacAnalogClockFace(this, isPopupInstance: false)
        {
            IsFocusable = false
        };
        AddChild(_inlineClock);

        SyncChildVisibility();
    }

    /// <summary>
    /// Currently selected time-of-day normalized within <c>[00:00:00, 23:59:59]</c>.
    /// </summary>
    public TimeSpan SelectedTime
    {
        get => _selectedTime;
        set
        {
            TimeSpan normalized = NormalizeTime(value);
            if (_selectedTime == normalized)
                return;

            _selectedTime = normalized;
            _pendingDigit = -1;
            SyncClockVisuals();
            InvalidateVisual();
            SelectedTimeChanged?.Invoke(_selectedTime);
        }
    }

    /// <summary>
    /// When <see langword="true"/>, displays 24-hour time (<c>00:00</c>–<c>23:59</c>);
    /// when <see langword="false"/>, displays 12-hour time with an interactive <c>AM</c>/<c>PM</c> segment.
    /// </summary>
    public bool Use24HourFormat
    {
        get => _use24HourFormat;
        set
        {
            if (_use24HourFormat == value)
                return;

            _use24HourFormat = value;
            _pendingDigit = -1;
            if (_use24HourFormat && _activeSegment == 3)
            {
                _activeSegment = _showSeconds ? 2 : 1;
            }

            SyncClockVisuals();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, includes the seconds segment (<c>SS</c>) in textual display and navigation.
    /// </summary>
    public bool ShowSeconds
    {
        get => _showSeconds;
        set
        {
            if (_showSeconds == value)
                return;

            _showSeconds = value;
            _pendingDigit = -1;
            if (!_showSeconds && _activeSegment == 2)
            {
                _activeSegment = 1;
            }

            SyncClockVisuals();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Visual presentation mode (<see cref="MacTimePickerStyle.TextualStepper"/>,
    /// <see cref="MacTimePickerStyle.GraphicalClock"/>, or <see cref="MacTimePickerStyle.Combined"/>).
    /// </summary>
    public MacTimePickerStyle Style
    {
        get => _style;
        set
        {
            if (_style == value)
                return;

            _style = value;
            if (_style == MacTimePickerStyle.GraphicalClock && _isClockOpen)
            {
                CloseClock();
            }

            SyncChildVisibility();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Currently targeted time segment (<c>0</c>=Hour, <c>1</c>=Minute, <c>2</c>=Second, <c>3</c>=AM/PM).
    /// </summary>
    public int ActiveSegment
    {
        get => _activeSegment;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, 3);
            if (_activeSegment == clamped)
                return;

            _activeSegment = clamped;
            _pendingDigit = -1;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Indicates whether the floating analog clock popover is currently open.
    /// </summary>
    public bool IsClockOpen
    {
        get => _isClockOpen;
        set
        {
            if (value)
                OpenClock();
            else
                CloseClock();
        }
    }

    /// <summary>
    /// Apple HIG sizing scale for the textual field and embedded stepper.
    /// </summary>
    public Theme.ControlSize ControlSize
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
    /// Embedded vertical <see cref="MacStepper"/> driving the active time segment.
    /// </summary>
    public MacStepper Stepper => _stepper;

    /// <summary>
    /// Optional synchronous validation delegate evaluated by <see cref="Validate"/> against <see cref="SelectedTime"/>.
    /// </summary>
    public Func<TimeSpan, MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Explicit validation outcome attached to this time picker, or <see langword="null"/> when unset.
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
        Func<TimeSpan, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_selectedTime) ?? MacValidationResult.Success;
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
    /// Sets <see cref="SelectedTime"/> from hour, minute, and optional second components, wrapping cleanly modulo 24 hours.
    /// </summary>
    public void SetTime(int hours, int minutes, int seconds = 0)
    {
        long totalSeconds = (long)hours * 3600L + (long)minutes * 60L + seconds;
        long wrapped = ((totalSeconds % SecondsPerDay) + SecondsPerDay) % SecondsPerDay;
        SelectedTime = TimeSpan.FromSeconds(wrapped);
    }

    /// <summary>
    /// Increments the active time segment (<c>0</c>=Hour, <c>1</c>=Minute, <c>2</c>=Second, <c>3</c>=AM/PM) with clean wrap-around.
    /// </summary>
    public void IncrementActiveSegment()
    {
        if (!IsEnabled)
            return;

        _pendingDigit = -1;
        int h = _selectedTime.Hours;
        int m = _selectedTime.Minutes;
        int s = _selectedTime.Seconds;

        switch (_activeSegment)
        {
            case 0:
                h = (h + 1) % 24;
                break;

            case 1:
                m = (m + 1) % 60;
                break;

            case 2:
                s = (s + 1) % 60;
                break;

            case 3:
                h = (h + 12) % 24;
                break;
        }

        SelectedTime = new TimeSpan(h, m, s);
    }

    /// <summary>
    /// Decrements the active time segment (<c>0</c>=Hour, <c>1</c>=Minute, <c>2</c>=Second, <c>3</c>=AM/PM) with clean wrap-around.
    /// </summary>
    public void DecrementActiveSegment()
    {
        if (!IsEnabled)
            return;

        _pendingDigit = -1;
        int h = _selectedTime.Hours;
        int m = _selectedTime.Minutes;
        int s = _selectedTime.Seconds;

        switch (_activeSegment)
        {
            case 0:
                h = (h + 23) % 24;
                break;

            case 1:
                m = (m + 59) % 60;
                break;

            case 2:
                s = (s + 59) % 60;
                break;

            case 3:
                h = (h + 12) % 24;
                break;
        }

        SelectedTime = new TimeSpan(h, m, s);
    }

    /// <summary>
    /// Opens the interactive analog clock popover via <see cref="MacPopupLayer"/>.
    /// </summary>
    public void OpenClock()
    {
        if (!IsEnabled || _isClockOpen)
            return;

        _isClockOpen = true;
        EnsureClockPopover();
        AttachClockPopoverIfReady();
        InvalidateVisual();
        ClockOpenChanged?.Invoke(true);
    }

    /// <summary>
    /// Closes the floating analog clock popover if open.
    /// </summary>
    public void CloseClock()
    {
        if (!_isClockOpen)
            return;

        _isClockOpen = false;
        if (_clockPopover != null && _clockPopover.IsOpen)
        {
            _clockPopover.Close();
        }

        InvalidateVisual();
        ClockOpenChanged?.Invoke(false);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        CloseClock();
        base.OnDetachedFromVisualTree();
    }

    /// <inheritdoc />
    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_forwardedPressToStepper)
        {
            _stepper.OnPointerMoved(e);
            return;
        }

        if (_forwardedPressToClock)
        {
            _inlineClock.OnPointerMoved(e);
            return;
        }

        if (_style == MacTimePickerStyle.GraphicalClock)
            return;

        int nextHoverSeg = -1;
        bool nextClockHover = false;

        if (IsEnabled)
        {
            MacRect clockBtn = GetClockButtonRect();
            if (!clockBtn.IsEmpty && clockBtn.Contains(e.Position))
            {
                nextClockHover = true;
            }
            else
            {
                nextHoverSeg = HitTestSegment(e.Position);
            }
        }

        if (_hoveredSegment != nextHoverSeg || _isClockButtonHovered != nextClockHover)
        {
            _hoveredSegment = nextHoverSeg;
            _isClockButtonHovered = nextClockHover;
            Cursor = nextClockHover || nextHoverSeg >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredSegment != -1 || _isClockButtonHovered)
        {
            _hoveredSegment = -1;
            _isClockButtonHovered = false;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _suppressNextTextInputChar = '\0';

        if (_style == MacTimePickerStyle.GraphicalClock)
        {
            _forwardedPressToClock = true;
            _inlineClock.OnPointerPressed(e);
            return;
        }

        if (_stepper.IsVisible && !_stepper.Bounds.IsEmpty && _stepper.Bounds.Contains(e.Position))
        {
            _forwardedPressToStepper = true;
            _stepper.OnPointerPressed(e);
            return;
        }

        MacRect clockBtn = GetClockButtonRect();
        if (!clockBtn.IsEmpty && clockBtn.Contains(e.Position))
        {
            _isClockButtonPressed = true;
            e.Handled = true;
            if (_isClockOpen)
                CloseClock();
            else
                OpenClock();
            InvalidateVisual();
            return;
        }

        int seg = HitTestSegment(e.Position);
        if (seg >= 0)
        {
            _activeSegment = seg;
            _pendingDigit = -1;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        MacRect fieldRect = GetFieldRect();
        if (!fieldRect.IsEmpty && fieldRect.Contains(e.Position))
        {
            // Clicking inside the field outside a specific segment snaps to nearest visible segment
            int nearest = FindNearestSegment(e.Position.X);
            if (nearest >= 0)
            {
                _activeSegment = nearest;
                _pendingDigit = -1;
            }
            e.Handled = true;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_forwardedPressToStepper)
        {
            _forwardedPressToStepper = false;
            _stepper.OnPointerReleased(e);
            return;
        }

        if (_forwardedPressToClock)
        {
            _forwardedPressToClock = false;
            _inlineClock.OnPointerReleased(e);
            return;
        }

        if (_isClockButtonPressed)
        {
            _isClockButtonPressed = false;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _isClockButtonPressed || _forwardedPressToStepper || _forwardedPressToClock;
        if (_forwardedPressToStepper)
        {
            _forwardedPressToStepper = false;
            _stepper.OnPointerCaptureLost();
            _stepper.OnPointerReleased(new MacPointerEventArgs(new MacPoint(-1f, -1f), MacPointerButton.Left));
        }

        if (_forwardedPressToClock)
        {
            _forwardedPressToClock = false;
            _inlineClock.OnPointerCaptureLost();
        }

        _isClockButtonPressed = false;
        if (changed)
            InvalidateVisual();
    }

    /// <inheritdoc />
    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f)
            return;

        if (e.DeltaY > 0f)
            IncrementActiveSegment();
        else
            DecrementActiveSegment();

        e.Handled = true;
    }

    /// <inheritdoc />
    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        _suppressNextTextInputChar = '\0';

        if (e.Key >= MacKey.D0 && e.Key <= MacKey.D9)
        {
            int digit = (int)e.Key - (int)MacKey.D0;
            _suppressNextTextInputChar = (char)('0' + digit);
            HandleDigitInput(digit);
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case MacKey.Up:
                IncrementActiveSegment();
                e.Handled = true;
                break;

            case MacKey.Down:
                if ((e.Modifiers & MacKeyModifiers.Alt) != 0 && _style == MacTimePickerStyle.Combined && !_isClockOpen)
                {
                    _pendingDigit = -1;
                    OpenClock();
                }
                else
                {
                    DecrementActiveSegment();
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                MoveActiveSegment(-1);
                e.Handled = true;
                break;

            case MacKey.Right:
                MoveActiveSegment(1);
                e.Handled = true;
                break;

            case MacKey.A:
                if (!_use24HourFormat)
                {
                    _suppressNextTextInputChar = 'a';
                    SetMeridiem(isPm: false);
                    e.Handled = true;
                }
                break;

            case MacKey.P:
                if (!_use24HourFormat)
                {
                    _suppressNextTextInputChar = 'p';
                    SetMeridiem(isPm: true);
                    e.Handled = true;
                }
                break;

            case MacKey.Enter:
                _pendingDigit = -1;
                if (_style == MacTimePickerStyle.Combined)
                {
                    if (_isClockOpen) CloseClock();
                    else OpenClock();
                    e.Handled = true;
                }
                break;

            case MacKey.Space:
                if (_activeSegment == 3 && !_use24HourFormat)
                {
                    IncrementActiveSegment();
                    e.Handled = true;
                }
                else if (_style == MacTimePickerStyle.Combined)
                {
                    if (_isClockOpen) CloseClock();
                    else OpenClock();
                    e.Handled = true;
                }
                break;

            case MacKey.Escape:
                if (_isClockOpen)
                {
                    CloseClock();
                    e.Handled = true;
                }
                else
                {
                    _pendingDigit = -1;
                }
                break;

            case MacKey.Backspace:
                _pendingDigit = -1;
                if (_activeSegment == 0)
                    SelectedTime = new TimeSpan(0, _selectedTime.Minutes, _selectedTime.Seconds);
                else if (_activeSegment == 1)
                    SelectedTime = new TimeSpan(_selectedTime.Hours, 0, _selectedTime.Seconds);
                else if (_activeSegment == 2)
                    SelectedTime = new TimeSpan(_selectedTime.Hours, _selectedTime.Minutes, 0);
                e.Handled = true;
                break;
        }
    }

    /// <inheritdoc />
    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        string text = e.Text;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            if (_suppressNextTextInputChar != '\0' &&
                char.ToLowerInvariant(c) == char.ToLowerInvariant(_suppressNextTextInputChar))
            {
                _suppressNextTextInputChar = '\0';
                e.Handled = true;
                continue;
            }

            _suppressNextTextInputChar = '\0';

            if (c >= '0' && c <= '9')
            {
                HandleDigitInput(c - '0');
                e.Handled = true;
            }
            else if (c == ':')
            {
                MoveActiveSegment(1);
                e.Handled = true;
            }
            else if (!_use24HourFormat && (c == 'a' || c == 'A'))
            {
                SetMeridiem(isPm: false);
                e.Handled = true;
            }
            else if (!_use24HourFormat && (c == 'p' || c == 'P'))
            {
                SetMeridiem(isPm: true);
                e.Handled = true;
            }
        }
    }

    /// <inheritdoc />
    public override void OnFocusChanged(bool isFocused)
    {
        _pendingDigit = -1;
        _suppressNextTextInputChar = '\0';
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        if (_style == MacTimePickerStyle.GraphicalClock)
        {
            float target = DefaultGraphicalSize;
            if (!float.IsInfinity(availableSize.Width) && availableSize.Width > 0f)
                target = Math.Min(target, availableSize.Width);
            if (!float.IsInfinity(availableSize.Height) && availableSize.Height > 0f)
                target = Math.Min(target, availableSize.Height);
            target = Math.Max(MinGraphicalSize, target);

            _inlineClock.Measure(new MacSize(target, target));
            return new MacSize(target + Padding.Horizontal, target + Padding.Vertical);
        }

        float rowH = MacSelectorChrome.GetSelectorHeight(_controlSize);
        MacSize stepperSize = _stepper.Measure(new MacSize(40f, rowH));
        float totalH = Math.Max(rowH, stepperSize.Height);

        MacTheme theme = EffectiveTheme;
        MacTextStyle textStyle = BuildSegmentTextStyle(theme, theme.LabelColor);
        float twoDigitW = Math.Max(20f, MacTextMetrics.MeasureSingleLineWidth("00", textStyle) + 8f);
        float colonW = Math.Max(6f, MacTextMetrics.MeasureSingleLineWidth(":", textStyle) + 2f);
        float amPmW = _use24HourFormat ? 0f : Math.Max(26f, MacTextMetrics.MeasureSingleLineWidth("PM", textStyle) + 10f);

        float segmentsW = twoDigitW + colonW + twoDigitW;
        if (_showSeconds)
            segmentsW += colonW + twoDigitW;
        if (!_use24HourFormat)
            segmentsW += 4f + amPmW;

        float clockBtnSpace = _style == MacTimePickerStyle.Combined ? (ClockButtonWidth + 4f) : 0f;
        float fieldW = FieldHorizontalPadding * 2f + segmentsW + clockBtnSpace;
        float desiredW = fieldW + StepperGap + stepperSize.Width;

        float finalW = float.IsInfinity(availableSize.Width)
            ? desiredW
            : Math.Max(desiredW, availableSize.Width);

        return new MacSize(finalW + Padding.Horizontal, totalH + Padding.Vertical);
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);

        if (_style == MacTimePickerStyle.GraphicalClock)
        {
            float side = Math.Max(0f, Math.Min(inner.Width, inner.Height));
            float cx = inner.X + (inner.Width - side) * 0.5f;
            float cy = inner.Y + (inner.Height - side) * 0.5f;
            _inlineClock.Arrange(new MacRect(cx, cy, side, side));
            return;
        }

        MacSize stepperSize = _stepper.DesiredSize;
        if (stepperSize.IsEmpty)
            stepperSize = _stepper.Measure(new MacSize(40f, inner.Height));

        float stepperW = Math.Min(stepperSize.Width, Math.Max(0f, inner.Width * 0.35f));
        float stepperH = Math.Min(stepperSize.Height, inner.Height);
        float stepperX = inner.Right - stepperW;
        float stepperY = inner.Y + (inner.Height - stepperH) * 0.5f;
        _stepper.Arrange(new MacRect(stepperX, stepperY, stepperW, stepperH));

        if (_isClockOpen)
        {
            if (_clockPopover != null && _clockPopover.IsOpen)
            {
                _clockPopover.Anchor = GetFieldRect();
            }
            else
            {
                AttachClockPopoverIfReady();
            }
        }
    }

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        if (_style == MacTimePickerStyle.GraphicalClock)
        {
            MacTheme dialTheme = EffectiveTheme;
            bool hasDialValidation = TryGetValidationAccentColor(dialTheme, out MacColor dialValidationColor);
            if ((IsFocused && IsEnabled && ShowFocusRing) || hasDialValidation)
            {
                MacRect clockBounds = _inlineClock.Bounds.IsEmpty ? Bounds.Deflate(Padding) : _inlineClock.Bounds;
                float side = Math.Min(clockBounds.Width, clockBounds.Height);
                MacRect ringRect = new(
                    clockBounds.CenterX - side * 0.5f,
                    clockBounds.CenterY - side * 0.5f,
                    side,
                    side);
                if (IsFocused && IsEnabled && ShowFocusRing)
                {
                    MacColor ringColor = hasDialValidation
                        ? dialValidationColor.WithOpacity(dialTheme.IsDark ? 0.42 : 0.32)
                        : dialTheme.FocusRingColor;
                    canvas.DrawEllipse(
                        ringRect.Inflate(3f, 3f),
                        fill: null,
                        stroke: ApplyElementOpacity(ringColor),
                        strokeWidth: 3f);
                }

                if (hasDialValidation)
                {
                    canvas.DrawEllipse(
                        ringRect.Inflate(1f, 1f),
                        fill: null,
                        stroke: ApplyElementOpacity(dialValidationColor.WithOpacity(IsFocused ? 0.95 : 0.85)),
                        strokeWidth: 1.25f);
                }
            }
            return;
        }

        MacTheme theme = EffectiveTheme;
        MacRect fieldRect = GetFieldRect();
        if (fieldRect.IsEmpty)
            return;

        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);
        bool focusedOrOpen = IsFocused || _isClockOpen;
        bool hasValidationAccent = TryGetValidationAccentColor(theme, out MacColor validationColor);

        // 1. Recessed Apple macOS input well + focus halo
        if (hasValidationAccent && focusedOrOpen && IsEnabled && ShowFocusRing)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                fieldRect,
                radius,
                ApplyElementOpacity(validationColor.WithOpacity(theme.IsDark ? 0.42 : 0.32)),
                squircle: true);
        }

        MacSelectorChrome.DrawInputWell(
            canvas,
            fieldRect,
            radius,
            theme,
            focusedOrOpen && !hasValidationAccent,
            IsEnabled,
            ApplyElementOpacity,
            isHovered: IsHovered);

        if (hasValidationAccent)
        {
            canvas.DrawRoundRect(
                fieldRect,
                new MacCornerRadius(radius),
                fill: null,
                stroke: ApplyElementOpacity(validationColor.WithOpacity(focusedOrOpen ? 0.95 : 0.85)),
                strokeWidth: focusedOrOpen ? 1.25f : 1.15f,
                squircle: true);
        }

        // 2. Segmented HH : MM (: SS) [AM/PM] pills
        SegmentLayout[] layout = ComputeSegmentLayouts(fieldRect, theme);
        MacTextStyle baseTextStyle = BuildSegmentTextStyle(theme, theme.LabelColor);
        MacTextStyle colonStyle = baseTextStyle with
        {
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Center
        };

        MacRect clockBtnRect = GetClockButtonRect();
        float clipRight = clockBtnRect.IsEmpty ? fieldRect.Right - 2f : Math.Max(fieldRect.Left, clockBtnRect.Left - 2f);
        MacRect segmentsClip = new(fieldRect.Left + 2f, fieldRect.Top + 1f, Math.Max(0f, clipRight - (fieldRect.Left + 2f)), Math.Max(0f, fieldRect.Height - 2f));

        canvas.Save();
        try
        {
            canvas.ClipRect(segmentsClip);
            for (int i = 0; i < layout.Length; i++)
            {
                SegmentLayout seg = layout[i];

                if (seg.IsSeparator)
                {
                    canvas.DrawText(":", seg.Rect, colonStyle);
                    continue;
                }

                bool isActive = seg.SegmentId == _activeSegment;
                bool isHover = seg.SegmentId == _hoveredSegment;

                if (isActive && IsEnabled)
                {
                    MacColor pillFill = IsFocused || _isClockOpen
                        ? theme.AccentColor
                        : (theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.14)
                            : MacColor.FromRgba(0, 0, 0, 0.08));

                    canvas.DrawRoundRect(
                        seg.Rect,
                        new MacCornerRadius(4f),
                        new MacSolidBrush(ApplyElementOpacity(pillFill)),
                        squircle: false);
                }
                else if (isHover && IsEnabled)
                {
                    MacColor hoverFill = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.08)
                        : MacColor.FromRgba(0, 0, 0, 0.05);

                    canvas.DrawRoundRect(
                        seg.Rect,
                        new MacCornerRadius(4f),
                        new MacSolidBrush(ApplyElementOpacity(hoverFill)),
                        squircle: false);
                }

                MacColor fg = isActive && (IsFocused || _isClockOpen) && IsEnabled
                    ? theme.AccentForegroundColor
                    : theme.LabelColor;

                MacTextStyle segStyle = baseTextStyle with
                {
                    Color = ApplyElementOpacity(fg),
                    Weight = seg.SegmentId == 3 ? MacFontWeight.Medium : MacFontWeight.Regular,
                    FontSize = seg.SegmentId == 3 ? Math.Max(9.5f, baseTextStyle.FontSize - 1f) : baseTextStyle.FontSize,
                    Alignment = MacTextAlignment.Center,
                    Trimming = MacTextTrimming.None
                };

                canvas.DrawText(seg.Text, seg.Rect, segStyle);
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 3. Combined mode: sleek embedded analog clock toggle trigger
        if (_style == MacTimePickerStyle.Combined && !clockBtnRect.IsEmpty)
        {
            DrawClockTriggerButton(canvas, clockBtnRect, theme);
        }
    }

    private void DrawClockTriggerButton(IMacCanvas canvas, MacRect btnRect, MacTheme theme)
    {
        float btnRadius = Math.Min(5f, btnRect.Height * 0.3f);
        MacCornerRadius corner = new(btnRadius);

        if (_isClockOpen || _isClockButtonPressed)
        {
            MacColor activeFill = theme.AccentColor.WithOpacity(theme.IsDark ? 0.28 : 0.16);
            canvas.DrawRoundRect(btnRect, corner, new MacSolidBrush(ApplyElementOpacity(activeFill)), squircle: false);
        }
        else if (_isClockButtonHovered && IsEnabled)
        {
            MacColor hoverFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.10)
                : MacColor.FromRgba(0, 0, 0, 0.06);
            canvas.DrawRoundRect(btnRect, corner, new MacSolidBrush(ApplyElementOpacity(hoverFill)), squircle: false);
        }

        // Miniature vector clock icon with live hour & minute hands!
        float iconDia = Math.Min(13.5f, Math.Min(btnRect.Width, btnRect.Height) - 5f);
        if (iconDia < 6f)
            return;

        float cx = btnRect.CenterX;
        float cy = btnRect.CenterY;
        float r = iconDia * 0.5f;

        MacColor iconColor = _isClockOpen && IsEnabled
            ? theme.AccentColor
            : (_isClockButtonHovered && IsEnabled ? theme.LabelColor : theme.SecondaryLabelColor);
        MacColor strokeColor = ApplyElementOpacity(iconColor);

        canvas.DrawEllipse(
            new MacRect(cx - r, cy - r, iconDia, iconDia),
            fill: null,
            stroke: strokeColor,
            strokeWidth: 1.25f);

        double hourRad = (((_selectedTime.Hours % 12) + _selectedTime.Minutes / 60.0) * 30.0 - 90.0) * Math.PI / 180.0;
        double minRad = (_selectedTime.Minutes * 6.0 - 90.0) * Math.PI / 180.0;

        MacPoint center = new(cx, cy);
        canvas.DrawLine(
            center,
            new MacPoint(cx + (float)Math.Cos(hourRad) * (r * 0.48f), cy + (float)Math.Sin(hourRad) * (r * 0.48f)),
            strokeColor,
            strokeWidth: 1.35f,
            roundCap: true);
        canvas.DrawLine(
            center,
            new MacPoint(cx + (float)Math.Cos(minRad) * (r * 0.68f), cy + (float)Math.Sin(minRad) * (r * 0.68f)),
            strokeColor,
            strokeWidth: 1.15f,
            roundCap: true);
    }

    private void OnStepperValueChanged(double newValue)
    {
        if (_syncingStepper)
            return;

        bool incremented = newValue > 0.0;

        _syncingStepper = true;
        try
        {
            _stepper.Value = 0.0;
        }
        finally
        {
            _syncingStepper = false;
        }

        if (incremented)
            IncrementActiveSegment();
        else
            DecrementActiveSegment();
    }

    private void SyncChildVisibility()
    {
        bool graphical = _style == MacTimePickerStyle.GraphicalClock;
        _stepper.IsVisible = !graphical;
        _inlineClock.IsVisible = graphical;
    }

    private void SyncClockVisuals()
    {
        _inlineClock.InvalidateVisual();
        _popoverBody?.InvalidateVisual();
    }

    private void EnsureClockPopover()
    {
        if (_clockPopover != null)
            return;

        _popoverBody = new MacClockPopoverBody(this);
        _clockPopover = new MacPopover(title: null, content: _popoverBody)
        {
            Placement = MacPopupPlacement.BottomCenter,
            ShowArrow = true,
            Padding = new MacThickness(12f),
            Offset = 5f,
            LightDismiss = true,
            CloseOnEscape = true
        };
        _clockPopover.Closed += OnClockPopoverClosedFromLayer;
    }

    private void AttachClockPopoverIfReady()
    {
        if (!_isClockOpen || _clockPopover == null || _clockPopover.IsOpen)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        _clockPopover.LocalTheme = LocalTheme;
        MacRect anchor = GetFieldRect();
        if (anchor.IsEmpty)
            anchor = Bounds;

        _clockPopover.Open(root.PopupLayer, anchor);
    }

    private void OnClockPopoverClosedFromLayer()
    {
        if (!_isClockOpen)
            return;

        _isClockOpen = false;
        InvalidateVisual();
        ClockOpenChanged?.Invoke(false);
    }

    private void HandleDigitInput(int digit)
    {
        if (digit < 0 || digit > 9)
            return;

        int seg = _activeSegment;
        if (seg == 3)
            return;

        int h = _selectedTime.Hours;
        int m = _selectedTime.Minutes;
        int s = _selectedTime.Seconds;

        if (seg == 0)
        {
            if (_use24HourFormat)
            {
                if (_pendingDigit < 0)
                {
                    if (digit <= 2)
                    {
                        _pendingDigit = digit;
                        ApplyTimeFromInteractiveInput(new TimeSpan(digit, m, s));
                    }
                    else
                    {
                        _pendingDigit = -1;
                        ApplyTimeFromInteractiveInput(new TimeSpan(digit, m, s));
                        MoveActiveSegment(1);
                    }
                }
                else
                {
                    int combined = _pendingDigit * 10 + digit;
                    if (combined <= 23)
                    {
                        _pendingDigit = -1;
                        ApplyTimeFromInteractiveInput(new TimeSpan(combined, m, s));
                        MoveActiveSegment(1);
                    }
                    else if (digit <= 2)
                    {
                        _pendingDigit = digit;
                        ApplyTimeFromInteractiveInput(new TimeSpan(digit, m, s));
                    }
                    else
                    {
                        _pendingDigit = -1;
                        ApplyTimeFromInteractiveInput(new TimeSpan(digit, m, s));
                        MoveActiveSegment(1);
                    }
                }
            }
            else
            {
                bool isPm = h >= 12;
                if (_pendingDigit < 0)
                {
                    if (digit == 0)
                    {
                        _pendingDigit = 0;
                    }
                    else if (digit == 1)
                    {
                        _pendingDigit = 1;
                        ApplyTimeFromInteractiveInput(new TimeSpan(To24Hour(1, isPm), m, s));
                    }
                    else
                    {
                        _pendingDigit = -1;
                        ApplyTimeFromInteractiveInput(new TimeSpan(To24Hour(digit, isPm), m, s));
                        MoveActiveSegment(1);
                    }
                }
                else
                {
                    int combined = _pendingDigit * 10 + digit;
                    if (combined >= 1 && combined <= 12)
                    {
                        _pendingDigit = -1;
                        ApplyTimeFromInteractiveInput(new TimeSpan(To24Hour(combined, isPm), m, s));
                        MoveActiveSegment(1);
                    }
                    else if (digit == 0)
                    {
                        _pendingDigit = 0;
                    }
                    else if (digit == 1)
                    {
                        _pendingDigit = 1;
                        ApplyTimeFromInteractiveInput(new TimeSpan(To24Hour(1, isPm), m, s));
                    }
                    else
                    {
                        _pendingDigit = -1;
                        ApplyTimeFromInteractiveInput(new TimeSpan(To24Hour(digit, isPm), m, s));
                        MoveActiveSegment(1);
                    }
                }
            }
        }
        else if (seg == 1 || seg == 2)
        {
            if (_pendingDigit < 0)
            {
                if (digit <= 5)
                {
                    _pendingDigit = digit;
                    ApplyTimeFromInteractiveInput(seg == 1 ? new TimeSpan(h, digit, s) : new TimeSpan(h, m, digit));
                }
                else
                {
                    _pendingDigit = -1;
                    ApplyTimeFromInteractiveInput(seg == 1 ? new TimeSpan(h, digit, s) : new TimeSpan(h, m, digit));
                    AdvanceToNextSegmentIfAny();
                }
            }
            else
            {
                int combined = _pendingDigit * 10 + digit;
                _pendingDigit = -1;
                int clamped = MathHelper.Clamp(combined, 0, 59);
                ApplyTimeFromInteractiveInput(seg == 1 ? new TimeSpan(h, clamped, s) : new TimeSpan(h, m, clamped));
                AdvanceToNextSegmentIfAny();
            }
        }
    }

    private void ApplyTimeFromInteractiveInput(TimeSpan next)
    {
        TimeSpan normalized = NormalizeTime(next);
        if (_selectedTime == normalized)
        {
            InvalidateVisual();
            return;
        }

        _selectedTime = normalized;
        SyncClockVisuals();
        InvalidateVisual();
        SelectedTimeChanged?.Invoke(_selectedTime);
    }

    internal void SetTimeFromClockDial(int hours, int minutes, int seconds)
    {
        _pendingDigit = -1;
        TimeSpan normalized = NormalizeTime(new TimeSpan(0, hours, minutes, seconds));
        if (_selectedTime == normalized)
            return;

        _selectedTime = normalized;
        SyncClockVisuals();
        InvalidateVisual();
        SelectedTimeChanged?.Invoke(_selectedTime);
    }

    internal void ToggleMeridiemFromClock()
    {
        if (!IsEnabled)
            return;

        int h = (_selectedTime.Hours + 12) % 24;
        SetTimeFromClockDial(h, _selectedTime.Minutes, _selectedTime.Seconds);
    }

    private void SetMeridiem(bool isPm)
    {
        int h12 = _selectedTime.Hours % 12;
        int nextH = isPm ? h12 + 12 : h12;
        SelectedTime = new TimeSpan(nextH, _selectedTime.Minutes, _selectedTime.Seconds);
    }

    private void MoveActiveSegment(int delta)
    {
        int[] visible = GetVisibleSegmentIds();
        if (visible.Length == 0)
            return;

        int currentIdx = 0;
        for (int i = 0; i < visible.Length; i++)
        {
            if (visible[i] == _activeSegment)
            {
                currentIdx = i;
                break;
            }
        }

        int nextIdx = (currentIdx + delta + visible.Length) % visible.Length;
        _activeSegment = visible[nextIdx];
        _pendingDigit = -1;
        InvalidateVisual();
    }

    private void AdvanceToNextSegmentIfAny()
    {
        int[] visible = GetVisibleSegmentIds();
        for (int i = 0; i < visible.Length - 1; i++)
        {
            if (visible[i] == _activeSegment)
            {
                _activeSegment = visible[i + 1];
                InvalidateVisual();
                return;
            }
        }
    }

    private int[] GetVisibleSegmentIds()
    {
        if (_showSeconds && !_use24HourFormat) return new[] { 0, 1, 2, 3 };
        if (_showSeconds) return new[] { 0, 1, 2 };
        if (!_use24HourFormat) return new[] { 0, 1, 3 };
        return new[] { 0, 1 };
    }

    private MacRect GetFieldRect()
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty || _style == MacTimePickerStyle.GraphicalClock)
            return MacRect.Empty;

        float stepperW = _stepper.Bounds.IsEmpty ? 16f : _stepper.Bounds.Width;
        float fieldW = Math.Max(0f, inner.Width - stepperW - StepperGap);
        return new MacRect(inner.X, inner.Y, fieldW, inner.Height);
    }

    private MacRect GetClockButtonRect()
    {
        if (_style != MacTimePickerStyle.Combined)
            return MacRect.Empty;

        MacRect fieldRect = GetFieldRect();
        if (fieldRect.IsEmpty || fieldRect.Width < ClockButtonWidth + 16f)
            return MacRect.Empty;

        float btnSize = Math.Min(ClockButtonWidth, Math.Max(14f, fieldRect.Height - 4f));
        float x = fieldRect.Right - btnSize - 3f;
        float y = fieldRect.Y + (fieldRect.Height - btnSize) * 0.5f;
        return new MacRect(x, y, btnSize, btnSize);
    }

    private int HitTestSegment(MacPoint point)
    {
        MacRect fieldRect = GetFieldRect();
        if (fieldRect.IsEmpty || !fieldRect.Contains(point))
            return -1;

        SegmentLayout[] segments = ComputeSegmentLayouts(fieldRect, EffectiveTheme);
        for (int i = 0; i < segments.Length; i++)
        {
            if (!segments[i].IsSeparator && segments[i].Rect.Inflate(1.5f, 2f).Contains(point))
                return segments[i].SegmentId;
        }

        return -1;
    }

    private int FindNearestSegment(float x)
    {
        MacRect fieldRect = GetFieldRect();
        if (fieldRect.IsEmpty)
            return -1;

        SegmentLayout[] segments = ComputeSegmentLayouts(fieldRect, EffectiveTheme);
        int nearest = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i].IsSeparator)
                continue;

            float dist = Math.Abs(x - segments[i].Rect.CenterX);
            if (dist < bestDist)
            {
                bestDist = dist;
                nearest = segments[i].SegmentId;
            }
        }

        return nearest;
    }

    private SegmentLayout[] ComputeSegmentLayouts(MacRect fieldRect, MacTheme theme)
    {
        MacTextStyle style = BuildSegmentTextStyle(theme, theme.LabelColor);
        float pillH = Math.Max(14f, fieldRect.Height - 6f);
        float pillY = fieldRect.Y + (fieldRect.Height - pillH) * 0.5f;

        float twoDigitW = Math.Max(20f, MacTextMetrics.MeasureSingleLineWidth("00", style) + 8f);
        float colonW = Math.Max(6f, MacTextMetrics.MeasureSingleLineWidth(":", style) + 2f);
        float amPmW = Math.Max(26f, MacTextMetrics.MeasureSingleLineWidth("PM", style) + 8f);

        int displayHour = _use24HourFormat ? _selectedTime.Hours : To12Hour(_selectedTime.Hours);
        string hourText = displayHour.ToString("00", CultureInfo.InvariantCulture);
        string minText = _selectedTime.Minutes.ToString("00", CultureInfo.InvariantCulture);
        string secText = _selectedTime.Seconds.ToString("00", CultureInfo.InvariantCulture);
        string meridiemText = _selectedTime.Hours >= 12 ? "PM" : "AM";

        var items = new List<SegmentLayout>(6);
        float x = fieldRect.X + FieldHorizontalPadding;

        items.Add(new SegmentLayout(0, false, hourText, new MacRect(x, pillY, twoDigitW, pillH)));
        x += twoDigitW;

        items.Add(new SegmentLayout(-1, true, ":", new MacRect(x, pillY, colonW, pillH)));
        x += colonW;

        items.Add(new SegmentLayout(1, false, minText, new MacRect(x, pillY, twoDigitW, pillH)));
        x += twoDigitW;

        if (_showSeconds)
        {
            items.Add(new SegmentLayout(-1, true, ":", new MacRect(x, pillY, colonW, pillH)));
            x += colonW;

            items.Add(new SegmentLayout(2, false, secText, new MacRect(x, pillY, twoDigitW, pillH)));
            x += twoDigitW;
        }

        if (!_use24HourFormat)
        {
            x += 4f;
            items.Add(new SegmentLayout(3, false, meridiemText, new MacRect(x, pillY, amPmW, pillH)));
        }

        return items.ToArray();
    }

    private MacTextStyle BuildSegmentTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = ControlSizeMetrics.GetFontSize(_controlSize),
            Color = color,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private static TimeSpan NormalizeTime(TimeSpan raw)
    {
        long wholeSeconds = (long)Math.Floor(raw.TotalSeconds);
        long wrapped = ((wholeSeconds % SecondsPerDay) + SecondsPerDay) % SecondsPerDay;
        return TimeSpan.FromSeconds(wrapped);
    }

    private static int To12Hour(int hour24)
    {
        int h = hour24 % 12;
        return h == 0 ? 12 : h;
    }

    private static int To24Hour(int hour12, bool isPm)
    {
        int clamped = MathHelper.Clamp(hour12, 1, 12);
        if (clamped == 12)
            return isPm ? 12 : 0;
        return isPm ? clamped + 12 : clamped;
    }

    internal string FormatDigitalReadout()
    {
        int h = _use24HourFormat ? _selectedTime.Hours : To12Hour(_selectedTime.Hours);
        string hStr = h.ToString("00", CultureInfo.InvariantCulture);
        string mStr = _selectedTime.Minutes.ToString("00", CultureInfo.InvariantCulture);
        string baseStr = _showSeconds
            ? string.Concat(hStr, ":", mStr, ":", _selectedTime.Seconds.ToString("00", CultureInfo.InvariantCulture))
            : string.Concat(hStr, ":", mStr);

        return _use24HourFormat
            ? baseStr
            : string.Concat(baseStr, _selectedTime.Hours >= 12 ? " PM" : " AM");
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
        return "Time Picker";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => FormatDigitalReadout();

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isClockOpen;

    private readonly struct SegmentLayout
    {
        public SegmentLayout(int segmentId, bool isSeparator, string text, MacRect rect)
        {
            SegmentId = segmentId;
            IsSeparator = isSeparator;
            Text = text;
            Rect = rect;
        }

        public int SegmentId { get; }
        public bool IsSeparator { get; }
        public string Text { get; }
        public MacRect Rect { get; }
    }

    /// <summary>
    /// Frosted popover body displaying the photorealistic interactive analog clock dial
    /// alongside a crisp live digital readout and optional AM/PM switcher.
    /// </summary>
    private sealed class MacClockPopoverBody : MacElement
    {
        private const float ClockDiameter = 152f;
        private const float ReadoutHeight = 26f;
        private const float VerticalGap = 10f;

        private readonly MacTimePicker _owner;
        private readonly MacAnalogClockFace _clockFace;
        private MacRect _meridiemButtonRect = MacRect.Empty;
        private bool _meridiemHovered;

        public MacClockPopoverBody(MacTimePicker owner)
        {
            _owner = owner;
            _clockFace = new MacAnalogClockFace(owner, isPopupInstance: true);
            AddChild(_clockFace);
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            _clockFace.Measure(new MacSize(ClockDiameter, ClockDiameter));
            return new MacSize(ClockDiameter, ClockDiameter + VerticalGap + ReadoutHeight);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            float dial = Math.Min(ClockDiameter, Math.Min(bounds.Width, Math.Max(0f, bounds.Height - VerticalGap - ReadoutHeight)));
            float dialX = bounds.X + (bounds.Width - dial) * 0.5f;
            _clockFace.Arrange(new MacRect(dialX, bounds.Y, dial, dial));

            if (!_owner.Use24HourFormat)
            {
                float pillW = 42f;
                float pillH = 22f;
                float rowY = bounds.Y + dial + VerticalGap + (ReadoutHeight - pillH) * 0.5f;
                _meridiemButtonRect = new MacRect(bounds.Right - pillW, rowY, pillW, pillH);
            }
            else
            {
                _meridiemButtonRect = MacRect.Empty;
            }
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            bool hovered = !_meridiemButtonRect.IsEmpty && _meridiemButtonRect.Contains(e.Position);
            if (_meridiemHovered != hovered)
            {
                _meridiemHovered = hovered;
                Cursor = hovered ? MacCursorType.Hand : MacCursorType.Arrow;
                InvalidateVisual();
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            if (_meridiemHovered)
            {
                _meridiemHovered = false;
                Cursor = MacCursorType.Arrow;
                InvalidateVisual();
            }
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || !_owner.IsEnabled)
                return;

            if (!_meridiemButtonRect.IsEmpty && _meridiemButtonRect.Contains(e.Position))
            {
                _owner.ToggleMeridiemFromClock();
                e.Handled = true;
                InvalidateVisual();
            }
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            float rowTop = _clockFace.Bounds.Bottom + VerticalGap;
            float readoutW = _meridiemButtonRect.IsEmpty
                ? Bounds.Width
                : Math.Max(0f, _meridiemButtonRect.Left - Bounds.X - 6f);

            MacRect readoutRect = new(Bounds.X, rowTop, readoutW, ReadoutHeight);
            MacCornerRadius pillCorner = new(6f);

            MacColor chipFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.08)
                : MacColor.FromRgba(0, 0, 0, 0.05);

            canvas.DrawRoundRect(
                readoutRect,
                pillCorner,
                new MacSolidBrush(ApplyElementOpacity(chipFill)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.75f,
                squircle: true);

            MacTextStyle digitalStyle = theme.Typography.Headline with
            {
                FontSize = 13f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(theme.LabelColor),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };

            canvas.DrawText(_owner.FormatDigitalReadout(), readoutRect, digitalStyle);

            if (!_meridiemButtonRect.IsEmpty)
            {
                bool isPm = _owner.SelectedTime.Hours >= 12;
                MacColor btnFill = _meridiemHovered
                    ? theme.AccentLight
                    : theme.AccentColor;

                canvas.DrawRoundRect(
                    _meridiemButtonRect,
                    new MacCornerRadius(5.5f),
                    new MacSolidBrush(ApplyElementOpacity(btnFill)),
                    stroke: ApplyElementOpacity(theme.AccentDark.WithOpacity(0.45)),
                    strokeWidth: 0.75f,
                    squircle: true);

                MacTextStyle amPmStyle = theme.Typography.Caption1 with
                {
                    FontSize = 11f,
                    Weight = MacFontWeight.SemiBold,
                    Color = ApplyElementOpacity(theme.AccentForegroundColor),
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(isPm ? "PM" : "AM", _meridiemButtonRect, amPmStyle);
            }
        }

        /// <inheritdoc />
        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

        /// <inheritdoc />
        public override string GetAccessibilityName() =>
            !string.IsNullOrWhiteSpace(AccessibilityName)
                ? AccessibilityName!
                : (!string.IsNullOrWhiteSpace(Name) ? Name! : "Time Picker Popup");
    }

    /// <summary>
    /// Photorealistic Apple macOS analog clock dial featuring 12 major hour ticks, 48 minute ticks,
    /// crisp SF Pro numerals 12/3/6/9, shadowed hour and minute hands, accent second hand,
    /// layered center pin cap, and smooth pointer drag angle-to-time conversion.
    /// </summary>
    private sealed class MacAnalogClockFace : MacElement
    {
        private enum ClockDragHand
        {
            None = 0,
            Hour = 1,
            Minute = 2
        }

        private readonly MacTimePicker _owner;
        private readonly bool _isPopupInstance;

        private ClockDragHand _dragHand = ClockDragHand.None;
        private int _lastDragMinute;
        private int _lastDragHour12;
        private bool _meridiemChipHovered;

        public MacAnalogClockFace(MacTimePicker owner, bool isPopupInstance)
        {
            _owner = owner;
            _isPopupInstance = isPopupInstance;
            Cursor = MacCursorType.Hand;
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            if (_dragHand != ClockDragHand.None && _owner.IsEnabled)
            {
                UpdateTimeFromPointer(e.Position, _dragHand, isDragMove: true);
                e.Handled = true;
                return;
            }

            if (!_owner.Use24HourFormat && !_isPopupInstance)
            {
                MacRect chip = GetInlineMeridiemChipRect();
                bool hovered = !chip.IsEmpty && chip.Contains(e.Position);
                if (_meridiemChipHovered != hovered)
                {
                    _meridiemChipHovered = hovered;
                    InvalidateVisual();
                }
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            if (_meridiemChipHovered)
            {
                _meridiemChipHovered = false;
                InvalidateVisual();
            }
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || !_owner.IsEnabled || Bounds.IsEmpty)
                return;

            // In inline GraphicalClock 12-hour mode, clicking the AM/PM chip toggles meridiem
            if (!_owner.Use24HourFormat && !_isPopupInstance)
            {
                MacRect chip = GetInlineMeridiemChipRect();
                if (!chip.IsEmpty && chip.Contains(e.Position))
                {
                    _owner.ToggleMeridiemFromClock();
                    e.Handled = true;
                    InvalidateVisual();
                    return;
                }
            }

            float radius = GetDialRadius();
            if (radius <= 4f)
                return;

            float cx = Bounds.CenterX;
            float cy = Bounds.CenterY;
            float dx = e.Position.X - cx;
            float dy = e.Position.Y - cy;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dist > radius * 1.08f)
                return;

            double clickAngle = ComputeClockDegrees(dx, dy);
            TimeSpan current = _owner.SelectedTime;
            double hourAngle = ((current.Hours % 12) + current.Minutes / 60.0) * 30.0;
            double minuteAngle = current.Minutes * 6.0;

            double hourDiff = AngularDistanceDegrees(clickAngle, hourAngle);
            double minDiff = AngularDistanceDegrees(clickAngle, minuteAngle);

            // Grab the closer hand if clicked near a hand; otherwise inner ring drags Hour, outer ring drags Minute
            if (dist < radius * 0.56f && hourDiff <= minDiff + 14.0)
            {
                _dragHand = ClockDragHand.Hour;
            }
            else if (dist < radius * 0.48f)
            {
                _dragHand = ClockDragHand.Hour;
            }
            else if (hourDiff < 12.0 && dist < radius * 0.64f && hourDiff < minDiff)
            {
                _dragHand = ClockDragHand.Hour;
            }
            else
            {
                _dragHand = ClockDragHand.Minute;
            }

            _lastDragMinute = current.Minutes;
            _lastDragHour12 = current.Hours % 12;

            UpdateTimeFromPointer(e.Position, _dragHand, isDragMove: false);
            e.Handled = true;
        }

        public override void OnPointerReleased(MacPointerEventArgs e)
        {
            if (_dragHand != ClockDragHand.None)
            {
                _dragHand = ClockDragHand.None;
                e.Handled = true;
                InvalidateVisual();
            }
        }

        public override void OnPointerCaptureLost()
        {
            base.OnPointerCaptureLost();
            if (_dragHand != ClockDragHand.None)
            {
                _dragHand = ClockDragHand.None;
                InvalidateVisual();
            }
        }

        private void UpdateTimeFromPointer(MacPoint position, ClockDragHand hand, bool isDragMove)
        {
            float cx = Bounds.CenterX;
            float cy = Bounds.CenterY;
            float dx = position.X - cx;
            float dy = position.Y - cy;

            if (Math.Abs(dx) < 0.001f && Math.Abs(dy) < 0.001f)
                return;

            double angleDeg = ComputeClockDegrees(dx, dy);
            TimeSpan current = _owner.SelectedTime;

            if (hand == ClockDragHand.Minute)
            {
                int newMinute = ((int)Math.Round(angleDeg / 6.0)) % 60;
                int newHour = current.Hours;

                // Continuous rollover across the 12 o'clock boundary only during drag rotation
                if (isDragMove)
                {
                    if (_lastDragMinute >= 45 && newMinute <= 15)
                    {
                        newHour = (newHour + 1) % 24;
                    }
                    else if (_lastDragMinute <= 15 && newMinute >= 45)
                    {
                        newHour = (newHour + 23) % 24;
                    }
                }

                _lastDragMinute = newMinute;
                _owner.ActiveSegment = 1;
                _owner.SetTimeFromClockDial(newHour, newMinute, current.Seconds);
            }
            else if (hand == ClockDragHand.Hour)
            {
                int newHour12 = ((int)Math.Round(angleDeg / 30.0)) % 12;
                bool isPm = current.Hours >= 12;

                // Continuous AM/PM flip when rotating hour hand across 12 o'clock during drag
                if (isDragMove &&
                    ((_lastDragHour12 >= 10 && newHour12 <= 1) ||
                     (_lastDragHour12 <= 1 && newHour12 >= 10)))
                {
                    isPm = !isPm;
                }

                _lastDragHour12 = newHour12;
                int newHour24 = isPm ? (newHour12 + 12) : newHour12;
                _owner.ActiveSegment = 0;
                _owner.SetTimeFromClockDial(newHour24, current.Minutes, current.Seconds);
            }
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            float diameter = Math.Min(Bounds.Width, Bounds.Height);
            if (diameter < 24f)
                return;

            float radius = diameter * 0.5f;
            float cx = Bounds.CenterX;
            float cy = Bounds.CenterY;
            MacRect outerCircle = new(cx - radius, cy - radius, diameter, diameter);
            MacCornerRadius circleCorner = new(radius);

            // 1. Soft outer elevation shadow
            canvas.DrawShadow(
                outerCircle,
                circleCorner,
                new MacBoxShadow(0f, 3f, 10f, 0f, ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.42 : 0.16))),
                squircle: false);

            // 2. Outer metallic / Liquid Glass bezel ring
            if (theme.IsLiquidGlass)
            {
                MacBackdropBlurStyle dialGlass = new(
                    BlurRadius: 20f,
                    TintColor: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(44, 48, 58, 0.72)
                        : MacColor.FromRgba(255, 255, 255, 0.80)),
                    SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.28)
                        : MacColor.FromRgba(255, 255, 255, 0.92)),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.016f,
                    TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.34 : 0.94)));

                canvas.DrawBackdropBlur(outerCircle, circleCorner, dialGlass, squircle: false);
                canvas.DrawEllipse(outerCircle, fill: null, stroke: ApplyElementOpacity(theme.BorderMid), strokeWidth: 0.9f);
            }
            else
            {
                MacColor bezelTop = theme.IsDark ? MacColor.FromHex("#3A3A3E") : MacColor.FromHex("#FFFFFF");
                MacColor bezelBottom = theme.IsDark ? MacColor.FromHex("#242428") : MacColor.FromHex("#E2E3E8");

                canvas.DrawEllipse(
                    outerCircle,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(bezelTop), ApplyElementOpacity(bezelBottom)),
                    stroke: ApplyElementOpacity(theme.BorderMid),
                    strokeWidth: 1f);
            }

            // 3. Inner dial face disc with subtle top-lit shading
            float bezelThickness = Math.Max(3f, diameter * 0.036f);
            float faceRadius = Math.Max(8f, radius - bezelThickness);
            MacRect faceCircle = new(cx - faceRadius, cy - faceRadius, faceRadius * 2f, faceRadius * 2f);

            MacColor faceTop = theme.IsDark ? MacColor.FromHex("#222226") : MacColor.FromHex("#FFFFFF");
            MacColor faceBottom = theme.IsDark ? MacColor.FromHex("#19191D") : MacColor.FromHex("#F4F5F8");

            canvas.DrawEllipse(
                faceCircle,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(faceTop), ApplyElementOpacity(faceBottom)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.75f);

            // Subtle upper specular arc hint
            canvas.DrawEllipse(
                faceCircle.Deflate(1f),
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.07 : 0.65)),
                strokeWidth: 0.75f);

            // 4. 60 perimeter ticks (12 hour ticks + 48 minute ticks)
            float outerTickR = faceRadius * 0.91f;
            MacColor majorTickColor = ApplyElementOpacity(theme.LabelColor.MultiplyOpacity(0.76));
            MacColor cardinalTickColor = ApplyElementOpacity(theme.LabelColor.MultiplyOpacity(0.92));
            MacColor minorTickColor = ApplyElementOpacity(theme.TertiaryLabelColor);

            for (int i = 0; i < 60; i++)
            {
                bool isHour = (i % 5) == 0;
                bool isCardinal = (i % 15) == 0;
                double rad = (i * 6.0 - 90.0) * Math.PI / 180.0;
                float cos = (float)Math.Cos(rad);
                float sin = (float)Math.Sin(rad);

                float innerR = isCardinal
                    ? faceRadius * 0.78f
                    : isHour
                        ? faceRadius * 0.81f
                        : faceRadius * 0.865f;

                float strokeW = isCardinal ? 1.85f : isHour ? 1.4f : 0.75f;
                MacColor tickColor = isCardinal ? cardinalTickColor : isHour ? majorTickColor : minorTickColor;

                canvas.DrawLine(
                    new MacPoint(cx + cos * innerR, cy + sin * innerR),
                    new MacPoint(cx + cos * outerTickR, cy + sin * outerTickR),
                    tickColor,
                    strokeW,
                    roundCap: true);
            }

            // 5. Crisp Apple SF Pro numerals 12 / 3 / 6 / 9
            float numeralR = faceRadius * 0.625f;
            float numeralFontSize = MathHelper.Clamp(diameter * 0.088f, 9f, 15f);
            MacTextStyle numeralStyle = theme.Typography.Caption2 with
            {
                FontSize = numeralFontSize,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(theme.LabelColor.MultiplyOpacity(0.86)),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };

            DrawDialNumeral(canvas, "12", cx, cy - numeralR, numeralFontSize, numeralStyle);
            DrawDialNumeral(canvas, "3", cx + numeralR, cy, numeralFontSize, numeralStyle);
            DrawDialNumeral(canvas, "6", cx, cy + numeralR, numeralFontSize, numeralStyle);
            DrawDialNumeral(canvas, "9", cx - numeralR, cy, numeralFontSize, numeralStyle);

            // Optional inline AM/PM toggle badge in lower dial half when 12-hour mode
            if (!_owner.Use24HourFormat && !_isPopupInstance)
            {
                MacRect chip = GetInlineMeridiemChipRect();
                if (!chip.IsEmpty)
                {
                    MacColor chipBg = _meridiemChipHovered
                        ? theme.AccentColor.WithOpacity(0.18)
                        : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.05));
                    canvas.DrawRoundRect(
                        chip,
                        new MacCornerRadius(4f),
                        new MacSolidBrush(ApplyElementOpacity(chipBg)),
                        stroke: ApplyElementOpacity(theme.BorderLow),
                        strokeWidth: 0.65f,
                        squircle: false);

                    MacTextStyle chipStyle = theme.Typography.Caption2 with
                    {
                        FontSize = MathHelper.Clamp(diameter * 0.062f, 8f, 10.5f),
                        Weight = MacFontWeight.SemiBold,
                        Color = ApplyElementOpacity(_meridiemChipHovered ? theme.AccentColor : theme.SecondaryLabelColor),
                        Alignment = MacTextAlignment.Center,
                        VerticalAlignment = MacVerticalAlignment.Center
                    };
                    canvas.DrawText(_owner.SelectedTime.Hours >= 12 ? "PM" : "AM", chip, chipStyle);
                }
            }

            // 6. Photorealistic Clock Hands (Hour, Minute, Accent Second)
            TimeSpan time = _owner.SelectedTime;
            double hourAngleRad = (((time.Hours % 12) + time.Minutes / 60.0 + time.Seconds / 3600.0) * 30.0 - 90.0) * Math.PI / 180.0;
            double minuteAngleRad = ((time.Minutes + time.Seconds / 60.0) * 6.0 - 90.0) * Math.PI / 180.0;
            double secondAngleRad = (time.Seconds * 6.0 - 90.0) * Math.PI / 180.0;

            MacColor handShadow = ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.42 : 0.16));
            MacColor primaryHandColor = ApplyElementOpacity(theme.LabelColor);
            MacColor hourHandColor = _dragHand == ClockDragHand.Hour
                ? ApplyElementOpacity(theme.AccentColor)
                : primaryHandColor;
            MacColor minuteHandColor = _dragHand == ClockDragHand.Minute
                ? ApplyElementOpacity(theme.AccentColor)
                : primaryHandColor;

            // Hour hand
            DrawClockHand(
                canvas,
                cx,
                cy,
                hourAngleRad,
                length: faceRadius * 0.50f,
                tail: faceRadius * 0.10f,
                thickness: MathHelper.Clamp(diameter * 0.025f, 2.4f, 4.2f),
                color: hourHandColor,
                shadowColor: handShadow);

            // Minute hand
            DrawClockHand(
                canvas,
                cx,
                cy,
                minuteAngleRad,
                length: faceRadius * 0.72f,
                tail: faceRadius * 0.13f,
                thickness: MathHelper.Clamp(diameter * 0.017f, 1.7f, 2.9f),
                color: minuteHandColor,
                shadowColor: handShadow);

            // Accent second hand
            DrawClockHand(
                canvas,
                cx,
                cy,
                secondAngleRad,
                length: faceRadius * 0.79f,
                tail: faceRadius * 0.19f,
                thickness: MathHelper.Clamp(diameter * 0.009f, 1.0f, 1.5f),
                color: ApplyElementOpacity(theme.AccentColor),
                shadowColor: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.25 : 0.10)));

            // 7. Layered metallic center pin cap + accent jewel + specular glint
            float outerPinDia = MathHelper.Clamp(diameter * 0.056f, 6.5f, 9.5f);
            float innerPinDia = outerPinDia * 0.58f;
            float glintDia = Math.Max(1.4f, innerPinDia * 0.34f);

            canvas.DrawEllipse(
                new MacRect(cx - outerPinDia * 0.5f, cy - outerPinDia * 0.5f, outerPinDia, outerPinDia),
                new MacSolidBrush(primaryHandColor),
                stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.20) : MacColor.FromRgba(0, 0, 0, 0.16)),
                strokeWidth: 0.75f);

            canvas.DrawEllipse(
                new MacRect(cx - innerPinDia * 0.5f, cy - innerPinDia * 0.5f, innerPinDia, innerPinDia),
                new MacSolidBrush(ApplyElementOpacity(theme.AccentColor)));

            canvas.DrawEllipse(
                new MacRect(cx - glintDia * 0.65f, cy - glintDia * 0.65f, glintDia, glintDia),
                new MacSolidBrush(ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.72))));
        }

        private static void DrawClockHand(
            IMacCanvas canvas,
            float cx,
            float cy,
            double angleRad,
            float length,
            float tail,
            float thickness,
            MacColor color,
            MacColor shadowColor)
        {
            float cos = (float)Math.Cos(angleRad);
            float sin = (float)Math.Sin(angleRad);

            MacPoint start = new(cx - cos * tail, cy - sin * tail);
            MacPoint end = new(cx + cos * length, cy + sin * length);

            // Soft elevation drop shadow beneath the hand
            canvas.DrawLine(
                start.Offset(0f, 1.1f),
                end.Offset(0f, 1.1f),
                shadowColor,
                thickness + 0.35f,
                roundCap: true);

            // Crisp primary hand stroke
            canvas.DrawLine(start, end, color, thickness, roundCap: true);
        }

        private static void DrawDialNumeral(
            IMacCanvas canvas,
            string text,
            float centerX,
            float centerY,
            float fontSize,
            MacTextStyle style)
        {
            float boxW = fontSize * 2.1f;
            float boxH = fontSize * 1.4f;
            MacRect rect = new(centerX - boxW * 0.5f, centerY - boxH * 0.5f, boxW, boxH);
            canvas.DrawText(text, rect, style);
        }

        private MacRect GetInlineMeridiemChipRect()
        {
            float diameter = Math.Min(Bounds.Width, Bounds.Height);
            if (diameter < 96f)
                return MacRect.Empty;

            float faceRadius = diameter * 0.5f - Math.Max(3f, diameter * 0.036f);
            float chipW = MathHelper.Clamp(diameter * 0.21f, 22f, 32f);
            float chipH = MathHelper.Clamp(diameter * 0.115f, 13f, 18f);
            float cy = Bounds.CenterY + faceRadius * 0.31f;
            return new MacRect(Bounds.CenterX - chipW * 0.5f, cy - chipH * 0.5f, chipW, chipH);
        }

        private float GetDialRadius() => Math.Min(Bounds.Width, Bounds.Height) * 0.5f;

        private static double ComputeClockDegrees(float dx, float dy)
        {
            // 0° at 12 o'clock (0, -1), increasing clockwise through 3 (90°), 6 (180°), 9 (270°)
            double rad = Math.Atan2(dx, -dy);
            double deg = rad * (180.0 / Math.PI);
            if (deg < 0.0)
                deg += 360.0;
            return deg;
        }

        private static double AngularDistanceDegrees(double a, double b)
        {
            double diff = Math.Abs(a - b) % 360.0;
            return diff > 180.0 ? 360.0 - diff : diff;
        }

        /// <inheritdoc />
        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

        /// <inheritdoc />
        public override string GetAccessibilityName() =>
            !string.IsNullOrWhiteSpace(AccessibilityName)
                ? AccessibilityName!
                : (!string.IsNullOrWhiteSpace(Name) ? Name! : "Analog Clock");

        /// <inheritdoc />
        public override string? GetAccessibilityValue() => _owner.FormatDigitalReadout();
    }
}

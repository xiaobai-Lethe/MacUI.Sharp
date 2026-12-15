using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS recessed dual-date range picker displaying
/// <c>YYYY-MM-DD  →  YYYY-MM-DD</c> with a native clear pill and calendar icon trigger
/// that opens a frosted dual-month <see cref="MacCalendar"/> popover via <see cref="MacPopupLayer"/>
/// with linked consecutive months and synchronized continuous range highlighting.
/// </summary>
public sealed class MacDateRangePicker : MacElement, IMacValidatable
{
    private const float HorizontalPadding = 9f;
    private const float ClearPillSize = 15f;
    private const float ArrowSlotWidth = 22f;

    private readonly struct PillLayout
    {
        public PillLayout(
            MacRect startRect,
            MacRect arrowRect,
            MacRect endRect,
            MacRect clearRect,
            MacRect calendarRect)
        {
            StartRect = startRect;
            ArrowRect = arrowRect;
            EndRect = endRect;
            ClearRect = clearRect;
            CalendarRect = calendarRect;
        }

        public MacRect StartRect { get; }
        public MacRect ArrowRect { get; }
        public MacRect EndRect { get; }
        public MacRect ClearRect { get; }
        public MacRect CalendarRect { get; }
    }

    private DateTime? _startDate;
    private DateTime? _endDate;
    private DateTime? _minDate;
    private DateTime? _maxDate;
    private string? _placeholderStart;
    private string? _placeholderEnd;
    private string _dateFormat = "yyyy-MM-dd";
    private ControlSize _controlSize = ControlSize.Regular;
    private DayOfWeek _firstDayOfWeek = DayOfWeek.Sunday;
    private Func<DateTime, bool>? _isDateDisabled;
    private bool _isOpen;
    private MacValidationResult? _validation;

    private bool _clearHovered;
    private bool _clearPressed;
    private bool _pillPressed;
    private bool _calendarHovered;
    private bool _syncingFromPopup;

    private MacDateRangePopupHost? _popupHost;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    /// <summary>
    /// Raised whenever <see cref="StartDate"/> or <see cref="EndDate"/> changes.
    /// </summary>
    public event Action<DateTime?, DateTime?>? RangeChanged;

    /// <summary>
    /// Raised whenever the dual-month calendar dropdown opens or closes.
    /// </summary>
    public event Action<bool>? OpenChanged;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacDateRangePicker(
        DateTime? startDate = null,
        DateTime? endDate = null,
        ControlSize controlSize = ControlSize.Regular)
    {
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;

        if (startDate.HasValue || endDate.HasValue)
        {
            ApplyRangeInternal(startDate, endDate, raiseEvent: false);
        }
    }

    /// <summary>
    /// Inclusive start date of the selected range, or <see langword="null"/> if unset.
    /// </summary>
    public DateTime? StartDate
    {
        get => _startDate;
        set => SetRange(value, _endDate);
    }

    /// <summary>
    /// Inclusive end date of the selected range, or <see langword="null"/> if unset.
    /// </summary>
    public DateTime? EndDate
    {
        get => _endDate;
        set => SetRange(_startDate, value);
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
            ReclampExistingRange();
            SyncPopupHostState();
            InvalidateVisual();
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
            ReclampExistingRange();
            SyncPopupHostState();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Placeholder text rendered when <see cref="StartDate"/> is <see langword="null"/>.
    /// Resolves dynamically from <see cref="MacLocalization.Current"/> unless explicitly overridden.
    /// </summary>
    public string PlaceholderStart
    {
        get => _placeholderStart ?? MacLocalization.Current.Get("calendar.startDatePlaceholder", "Start date");
        set
        {
            if (string.Equals(_placeholderStart, value, StringComparison.Ordinal))
                return;
            _placeholderStart = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Placeholder text rendered when <see cref="EndDate"/> is <see langword="null"/>.
    /// Resolves dynamically from <see cref="MacLocalization.Current"/> unless explicitly overridden.
    /// </summary>
    public string PlaceholderEnd
    {
        get => _placeholderEnd ?? MacLocalization.Current.Get("calendar.endDatePlaceholder", "End date");
        set
        {
            if (string.Equals(_placeholderEnd, value, StringComparison.Ordinal))
                return;
            _placeholderEnd = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Display format pattern used to format <see cref="StartDate"/> and <see cref="EndDate"/>
    /// (defaults to <c>"yyyy-MM-dd"</c>).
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
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// First day of the week displayed by both linked calendars in the dropdown.
    /// </summary>
    public DayOfWeek FirstDayOfWeek
    {
        get => _firstDayOfWeek;
        set
        {
            if (_firstDayOfWeek == value)
                return;
            _firstDayOfWeek = value;
            SyncPopupHostState();
        }
    }

    /// <summary>
    /// Optional predicate returning <see langword="true"/> for disabled blackout dates.
    /// </summary>
    public Func<DateTime, bool>? IsDateDisabled
    {
        get => _isDateDisabled;
        set
        {
            _isDateDisabled = value;
            SyncPopupHostState();
        }
    }

    /// <summary>
    /// Indicates whether the frosted dual-month calendar dropdown is currently open.
    /// </summary>
    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (value)
                OpenDropDown();
            else
                CloseDropDown();
        }
    }

    /// <summary>
    /// Optional synchronous validation delegate evaluated by <see cref="Validate"/> against <see cref="StartDate"/> and <see cref="EndDate"/>.
    /// </summary>
    public Func<DateTime?, DateTime?, MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Explicit validation outcome attached to this range picker, or <see langword="null"/> when unset.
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
        Func<DateTime?, DateTime?, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_startDate, _endDate) ?? MacValidationResult.Success;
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
    /// Atomically assigns <see cref="StartDate"/> and <see cref="EndDate"/>, clamping both into
    /// [<see cref="MinDate"/>, <see cref="MaxDate"/>] and normalizing ordering so <c>StartDate &lt;= EndDate</c>.
    /// </summary>
    public void SetRange(DateTime? start, DateTime? end)
    {
        ApplyRangeInternal(start, end, raiseEvent: true);
    }

    /// <summary>
    /// Clears both <see cref="StartDate"/> and <see cref="EndDate"/> to <see langword="null"/>.
    /// </summary>
    public void Clear()
    {
        ApplyRangeInternal(null, null, raiseEvent: true);
    }

    /// <summary>
    /// Opens the frosted dual-month <see cref="MacCalendar"/> dropdown via <see cref="MacPopupLayer"/>.
    /// </summary>
    public void OpenDropDown()
    {
        if (!IsEnabled || _isOpen)
            return;

        _isOpen = true;
        AttachPopupToLayerIfReady();
        InvalidateVisual();
        OpenChanged?.Invoke(true);
    }

    /// <summary>
    /// Closes the dual-month calendar dropdown if currently open.
    /// </summary>
    public void CloseDropDown()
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

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        CloseDropDown();
        base.OnDetachedFromVisualTree();
    }

    private void ApplyRangeInternal(DateTime? start, DateTime? end, bool raiseEvent)
    {
        DateTime? ns = start.HasValue ? MacDateChrome.ClampDate(start.Value, _minDate, _maxDate) : null;
        DateTime? ne = end.HasValue ? MacDateChrome.ClampDate(end.Value, _minDate, _maxDate) : null;

        if (ns.HasValue && ne.HasValue && ns.Value > ne.Value)
        {
            DateTime tmp = ns.Value;
            ns = ne.Value;
            ne = tmp;
        }

        bool changed = !MacDateChrome.IsSameDay(_startDate, ns) || !MacDateChrome.IsSameDay(_endDate, ne);
        _startDate = ns;
        _endDate = ne;

        if (!_syncingFromPopup)
            SyncPopupHostState();

        InvalidateVisual();

        if (changed && raiseEvent)
            RangeChanged?.Invoke(_startDate, _endDate);
    }

    private void ReclampExistingRange()
    {
        if (!_startDate.HasValue && !_endDate.HasValue)
            return;

        ApplyRangeInternal(_startDate, _endDate, raiseEvent: true);
    }

    private void AttachPopupToLayerIfReady()
    {
        if (!_isOpen || _popupEntry != null)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        EnsurePopupHost();
        SyncPopupHostState(anchorToSelection: true);
        _popupHost!.LocalTheme = LocalTheme;

        _attachedRoot = root;
        _focusChangedHandler = (_, next) =>
        {
            if (next != null &&
                !ReferenceEquals(next, this) &&
                !MacDateChrome.IsDescendantOf(next, _popupHost))
            {
                CloseDropDown();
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

        _popupHost = new MacDateRangePopupHost();
        _popupHost.RangeSelected += (start, end, completed) =>
        {
            _syncingFromPopup = true;
            try
            {
                ApplyRangeInternal(start, end, raiseEvent: true);
            }
            finally
            {
                _syncingFromPopup = false;
            }

            if (completed)
            {
                CloseDropDown();
                MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
            }
        };
        _popupHost.ClearRequested += () =>
        {
            Clear();
        };
    }

    private void SyncPopupHostState(bool anchorToSelection = false)
    {
        if (_popupHost == null)
            return;

        _popupHost.SyncFromOwner(
            _startDate,
            _endDate,
            _minDate,
            _maxDate,
            _firstDayOfWeek,
            _isDateDisabled,
            _dateFormat,
            anchorToSelection);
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

    private bool HasSelection => _startDate.HasValue || _endDate.HasValue;

    private float GetControlHeight() =>
        _controlSize switch
        {
            ControlSize.Mini => 20f,
            ControlSize.Small => 24f,
            ControlSize.Regular => 28f,
            ControlSize.Large => 34f,
            _ => 28f
        };

    private PillLayout ComputePillLayout(MacRect bounds)
    {
        if (bounds.IsEmpty)
        {
            return new PillLayout(MacRect.Empty, MacRect.Empty, MacRect.Empty, MacRect.Empty, MacRect.Empty);
        }

        float calBtnW = Math.Max(22f, bounds.Height - 2f);
        MacRect calRect = new(
            bounds.Right - calBtnW - 2f,
            bounds.Y + 1f,
            calBtnW,
            Math.Max(0f, bounds.Height - 2f));

        float rightEdge = calRect.Left - 2f;
        MacRect clearRect = MacRect.Empty;
        if (HasSelection && IsEnabled)
        {
            float clearSize = Math.Min(ClearPillSize, Math.Max(11f, bounds.Height - 10f));
            clearRect = new MacRect(
                rightEdge - clearSize - 2f,
                bounds.Y + (bounds.Height - clearSize) * 0.5f,
                clearSize,
                clearSize);
            rightEdge = clearRect.Left - 5f;
        }

        float leftEdge = bounds.X + HorizontalPadding;
        float textAreaW = Math.Max(0f, rightEdge - leftEdge);
        float arrowW = Math.Min(ArrowSlotWidth, textAreaW * 0.25f);
        float halfW = Math.Max(0f, (textAreaW - arrowW) * 0.5f);

        MacRect startRect = new(leftEdge, bounds.Y, halfW, bounds.Height);
        MacRect arrowRect = new(startRect.Right, bounds.Y, arrowW, bounds.Height);
        MacRect endRect = new(arrowRect.Right, bounds.Y, halfW, bounds.Height);

        return new PillLayout(startRect, arrowRect, endRect, clearRect, calRect);
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled || Bounds.IsEmpty)
            return;

        PillLayout layout = ComputePillLayout(Bounds);
        bool clearHover = !layout.ClearRect.IsEmpty && layout.ClearRect.Inflate(2f, 2f).Contains(e.Position);
        bool calHover = !clearHover && layout.CalendarRect.Contains(e.Position);

        if (clearHover != _clearHovered || calHover != _calendarHovered)
        {
            _clearHovered = clearHover;
            _calendarHovered = calHover;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_clearHovered || _calendarHovered)
        {
            _clearHovered = false;
            _calendarHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || Bounds.IsEmpty)
            return;

        PillLayout layout = ComputePillLayout(Bounds);
        if (!layout.ClearRect.IsEmpty && layout.ClearRect.Inflate(2f, 2f).Contains(e.Position))
        {
            _clearPressed = true;
            _pillPressed = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (Bounds.Contains(e.Position))
        {
            _pillPressed = true;
            _clearPressed = false;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_clearPressed && !_pillPressed)
            return;

        bool wasClear = _clearPressed;
        bool wasPill = _pillPressed;
        _clearPressed = false;
        _pillPressed = false;
        e.Handled = true;

        PillLayout layout = ComputePillLayout(Bounds);
        if (wasClear && IsEnabled && !layout.ClearRect.IsEmpty && layout.ClearRect.Inflate(2f, 2f).Contains(e.Position))
        {
            Clear();
            return;
        }

        if (wasPill && IsEnabled && Bounds.Contains(e.Position))
        {
            if (_isOpen)
                CloseDropDown();
            else
                OpenDropDown();
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_clearPressed || _pillPressed)
        {
            _clearPressed = false;
            _pillPressed = false;
            InvalidateVisual();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || e == null)
            return;

        switch (e.Key)
        {
            case MacKey.Space:
            case MacKey.Enter:
                if (_isOpen)
                    CloseDropDown();
                else
                    OpenDropDown();
                e.Handled = true;
                break;

            case MacKey.Down:
                if (!_isOpen)
                {
                    OpenDropDown();
                    e.Handled = true;
                }
                break;

            case MacKey.Escape:
                if (_isOpen)
                {
                    CloseDropDown();
                    e.Handled = true;
                }
                break;

            case MacKey.Delete:
            case MacKey.Backspace:
                if (HasSelection)
                {
                    Clear();
                    e.Handled = true;
                }
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float h = GetControlHeight();
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacTextStyle style = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Medium
        };

        string sampleDate = MacDateChrome.FormatDateSafe(new DateTime(2026, 12, 28), _dateFormat);
        float startW = Math.Max(
            MacTextMetrics.MeasureSingleLineWidth(sampleDate, style),
            MacTextMetrics.MeasureSingleLineWidth(PlaceholderStart, style));
        float endW = Math.Max(
            MacTextMetrics.MeasureSingleLineWidth(sampleDate, style),
            MacTextMetrics.MeasureSingleLineWidth(PlaceholderEnd, style));

        float halfW = Math.Max(startW, endW) + 8f;
        float desiredW = HorizontalPadding + halfW * 2f + ArrowSlotWidth + ClearPillSize + Math.Max(24f, h) + 14f;
        float finalW = float.IsInfinity(availableSize.Width)
            ? Math.Max(236f, desiredW)
            : Math.Min(availableSize.Width, Math.Max(190f, desiredW));

        return new MacSize(finalW + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        if (_isOpen)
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
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);
        bool focusedOrOpen = IsFocused || _isOpen;
        bool hasValidationAccent = TryGetValidationAccentColor(theme, out MacColor validationColor);

        // 1. Recessed macOS dual-date pill well + focus ring
        if (hasValidationAccent && focusedOrOpen && IsEnabled && ShowFocusRing)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(validationColor.WithOpacity(theme.IsDark ? 0.42 : 0.32)),
                squircle: true);
        }

        MacSelectorChrome.DrawInputWell(
            canvas,
            Bounds,
            radius,
            theme,
            focusedOrOpen && !hasValidationAccent,
            IsEnabled,
            ApplyElementOpacity,
            IsHovered);

        if (hasValidationAccent)
        {
            canvas.DrawRoundRect(
                Bounds,
                new MacCornerRadius(radius),
                fill: null,
                stroke: ApplyElementOpacity(validationColor.WithOpacity(focusedOrOpen ? 0.95 : 0.85)),
                strokeWidth: focusedOrOpen ? 1.25f : 1.15f,
                squircle: true);
        }

        PillLayout layout = ComputePillLayout(Bounds);
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);

        // 2. Subtle active endpoint indicator underline when dropdown is open
        if (_isOpen && IsEnabled)
        {
            bool pickingEnd = _startDate.HasValue && !_endDate.HasValue;
            MacRect activeSlot = pickingEnd ? layout.EndRect : layout.StartRect;
            if (activeSlot.Width > 14f)
            {
                float inset = Math.Min(8f, activeSlot.Width * 0.12f);
                float lineY = Bounds.Bottom - 2.2f;
                canvas.DrawLine(
                    new MacPoint(activeSlot.Left + inset, lineY),
                    new MacPoint(activeSlot.Right - inset, lineY),
                    ApplyElementOpacity(theme.AccentColor),
                    2f,
                    roundCap: true);
            }
        }

        // 3. Start date text or placeholder
        string startText = _startDate.HasValue
            ? MacDateChrome.FormatDateSafe(_startDate.Value, _dateFormat)
            : PlaceholderStart;
        MacTextStyle startStyle = theme.Typography.GetStyle(
            MacTypographyRole.Body,
            ApplyElementOpacity(_startDate.HasValue ? theme.LabelColor : theme.TertiaryLabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = fontSize,
            Weight = _startDate.HasValue ? MacFontWeight.Medium : MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        if (!layout.StartRect.IsEmpty)
            canvas.DrawText(startText, layout.StartRect, startStyle);

        // 4. Crisp right arrow separator between start and end date
        if (!layout.ArrowRect.IsEmpty)
        {
            float arrowSize = Math.Min(13f, Math.Min(layout.ArrowRect.Width, layout.ArrowRect.Height) * 0.72f);
            MacRect arrowGlyphRect = new(
                layout.ArrowRect.CenterX - arrowSize * 0.5f,
                layout.ArrowRect.CenterY - arrowSize * 0.5f,
                arrowSize,
                arrowSize);
            MacColor arrowColor = (_startDate.HasValue && _endDate.HasValue) || _isOpen
                ? theme.AccentColor.WithOpacity(0.85)
                : theme.TertiaryLabelColor;

            MacDateChrome.DrawArrowRightGlyph(canvas, arrowGlyphRect, ApplyElementOpacity(arrowColor), 1.35f);
        }

        // 5. End date text or placeholder
        string endText = _endDate.HasValue
            ? MacDateChrome.FormatDateSafe(_endDate.Value, _dateFormat)
            : PlaceholderEnd;
        MacTextStyle endStyle = theme.Typography.GetStyle(
            MacTypographyRole.Body,
            ApplyElementOpacity(_endDate.HasValue ? theme.LabelColor : theme.TertiaryLabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = fontSize,
            Weight = _endDate.HasValue ? MacFontWeight.Medium : MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        if (!layout.EndRect.IsEmpty)
            canvas.DrawText(endText, layout.EndRect, endStyle);

        // 6. Native clear pill when a date range is populated
        if (!layout.ClearRect.IsEmpty)
        {
            MacSelectorChrome.DrawClearPill(
                canvas,
                layout.ClearRect,
                theme,
                _clearHovered || _clearPressed,
                ApplyElementOpacity);
        }

        // 7. Trailing calendar icon trigger
        if (!layout.CalendarRect.IsEmpty)
        {
            if (_isOpen || _calendarHovered)
            {
                MacRect btnInner = layout.CalendarRect.Deflate(2f);
                MacColor btnFill = _isOpen
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                    : theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.08)
                        : MacColor.FromRgba(0, 0, 0, 0.05);
                canvas.DrawRoundRect(
                    btnInner,
                    new MacCornerRadius(Math.Max(3f, radius - 2f)),
                    new MacSolidBrush(ApplyElementOpacity(btnFill)),
                    squircle: true);
            }

            float iconSize = ControlSizeMetrics.GetIconSize(_controlSize);
            MacRect iconRect = new(
                layout.CalendarRect.CenterX - iconSize * 0.5f,
                layout.CalendarRect.CenterY - iconSize * 0.5f,
                iconSize,
                iconSize);
            MacColor iconColor = _isOpen
                ? theme.AccentColor
                : _calendarHovered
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
        return "Date Range Picker";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        if (_startDate.HasValue && _endDate.HasValue)
        {
            return string.Concat(
                MacDateChrome.FormatDateSafe(_startDate.Value, _dateFormat),
                " - ",
                MacDateChrome.FormatDateSafe(_endDate.Value, _dateFormat));
        }

        if (_startDate.HasValue)
            return MacDateChrome.FormatDateSafe(_startDate.Value, _dateFormat);

        if (_endDate.HasValue)
            return MacDateChrome.FormatDateSafe(_endDate.Value, _dateFormat);

        return null;
    }

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isOpen;

    /// <summary>
    /// Internal frosted dual-month popover panel hosting two linked consecutive <see cref="MacCalendar"/>
    /// instances with synchronized range selection, cross-month hover preview, and a status/action footer.
    /// </summary>
    private sealed class MacDateRangePopupHost : MacElement
    {
        private const float CalendarGap = 13f;
        private const float FooterHeight = 32f;
        private const float FooterGap = 6f;

        private readonly MacCalendar _leftCalendar;
        private readonly MacCalendar _rightCalendar;

        private DateTime _leftMonth;
        private DateTime? _startDate;
        private DateTime? _endDate;
        private string _dateFormat = "yyyy-MM-dd";
        private bool _syncing;

        private bool _todayHovered;
        private bool _todayPressed;
        private bool _clearHovered;
        private bool _clearPressed;

        public event Action<DateTime?, DateTime?, bool>? RangeSelected;
        public event Action? ClearRequested;

        public MacDateRangePopupHost()
        {
            Padding = new MacThickness(6f, 6f, 6f, 8f);
            IsFocusable = false;

            _leftMonth = ClampLeftMonth(MacDateChrome.FirstOfMonth(DateTime.Today));

            _leftCalendar = new MacCalendar
            {
                EnableRangeSelection = true,
                SuppressCardChrome = true,
                ShowTodayButton = false,
                ShowPrevButton = true,
                ShowNextButton = false,
                SyncDisplayMonthOnSelect = false,
                HideOutOfMonthRangeBand = true
            };

            _rightCalendar = new MacCalendar
            {
                EnableRangeSelection = true,
                SuppressCardChrome = true,
                ShowTodayButton = false,
                ShowPrevButton = false,
                ShowNextButton = true,
                SyncDisplayMonthOnSelect = false,
                HideOutOfMonthRangeBand = true
            };

            _leftCalendar.SetDisplayMonthSilent(_leftMonth);
            _rightCalendar.SetDisplayMonthSilent(MacDateChrome.SafeAddMonths(_leftMonth, 1));

            _leftCalendar.DisplayMonthChanged += OnLeftDisplayMonthChanged;
            _rightCalendar.DisplayMonthChanged += OnRightDisplayMonthChanged;
            _leftCalendar.RangeChanged += OnCalendarRangeChanged;
            _rightCalendar.RangeChanged += OnCalendarRangeChanged;
            _leftCalendar.HoveredDateChanged += d =>
            {
                _rightCalendar.ExternalHoverDate = d;
            };
            _rightCalendar.HoveredDateChanged += d =>
            {
                _leftCalendar.ExternalHoverDate = d;
            };

            AddChild(_leftCalendar);
            AddChild(_rightCalendar);
        }

        public void SyncFromOwner(
            DateTime? start,
            DateTime? end,
            DateTime? minDate,
            DateTime? maxDate,
            DayOfWeek firstDayOfWeek,
            Func<DateTime, bool>? isDateDisabled,
            string dateFormat,
            bool anchorToSelection)
        {
            _syncing = true;
            try
            {
                _startDate = start;
                _endDate = end;
                _dateFormat = dateFormat;

                _leftCalendar.MinDate = minDate;
                _leftCalendar.MaxDate = maxDate;
                _leftCalendar.FirstDayOfWeek = firstDayOfWeek;
                _leftCalendar.IsDateDisabled = isDateDisabled;
                _leftCalendar.SetRangeSilent(start, end);
                _leftCalendar.ExternalHoverDate = null;

                _rightCalendar.MinDate = minDate;
                _rightCalendar.MaxDate = maxDate;
                _rightCalendar.FirstDayOfWeek = firstDayOfWeek;
                _rightCalendar.IsDateDisabled = isDateDisabled;
                _rightCalendar.SetRangeSilent(start, end);
                _rightCalendar.ExternalHoverDate = null;

                if (anchorToSelection)
                {
                    _leftCalendar.ViewMode = MacCalendarViewMode.Month;
                    _rightCalendar.ViewMode = MacCalendarViewMode.Month;
                    DateTime anchor = start ?? end ?? DateTime.Today;
                    SetLinkedLeftMonth(anchor);
                }
            }
            finally
            {
                _syncing = false;
            }

            InvalidateVisual();
        }

        private static DateTime ClampLeftMonth(DateTime month)
        {
            DateTime first = MacDateChrome.FirstOfMonth(month);
            if (first.Year == 9999 && first.Month == 12)
                return new DateTime(9999, 11, 1);
            return first;
        }

        private void SetLinkedLeftMonth(DateTime targetLeft)
        {
            _leftMonth = ClampLeftMonth(targetLeft);
            _leftCalendar.SetDisplayMonthSilent(_leftMonth);
            _rightCalendar.SetDisplayMonthSilent(MacDateChrome.SafeAddMonths(_leftMonth, 1));
        }

        private void OnLeftDisplayMonthChanged(DateTime newLeft)
        {
            if (_syncing)
                return;

            _syncing = true;
            try
            {
                SetLinkedLeftMonth(newLeft);
            }
            finally
            {
                _syncing = false;
            }
            InvalidateVisual();
        }

        private void OnRightDisplayMonthChanged(DateTime newRight)
        {
            if (_syncing)
                return;

            _syncing = true;
            try
            {
                DateTime derivedLeft = MacDateChrome.SafeAddMonths(MacDateChrome.FirstOfMonth(newRight), -1);
                SetLinkedLeftMonth(derivedLeft);
            }
            finally
            {
                _syncing = false;
            }
            InvalidateVisual();
        }

        private void OnCalendarRangeChanged(DateTime? start, DateTime? end)
        {
            if (_syncing)
                return;

            _syncing = true;
            try
            {
                _startDate = start;
                _endDate = end;
                _leftCalendar.SetRangeSilent(start, end);
                _rightCalendar.SetRangeSilent(start, end);
                if (start.HasValue && end.HasValue)
                {
                    _leftCalendar.ExternalHoverDate = null;
                    _rightCalendar.ExternalHoverDate = null;
                }
            }
            finally
            {
                _syncing = false;
            }

            InvalidateVisual();
            bool completed = start.HasValue && end.HasValue;
            RangeSelected?.Invoke(start, end, completed);
        }

        private void ComputeFooterRects(
            MacRect bounds,
            out MacRect footerRect,
            out MacRect summaryRect,
            out MacRect todayRect,
            out MacRect clearRect)
        {
            MacRect inner = bounds.Deflate(Padding);
            footerRect = new MacRect(inner.X + 8f, inner.Bottom - FooterHeight, Math.Max(0f, inner.Width - 16f), FooterHeight);

            const float pillH = 22f;
            float pillY = footerRect.Y + (footerRect.Height - pillH) * 0.5f;
            float rightCursor = footerRect.Right;
            MacTextStyle pillMeasureStyle = EffectiveTheme.Typography.Subheadline with { FontSize = 11f, Weight = MacFontWeight.Medium };

            string todayText = MacDateChrome.GetTodayLabel();
            float todayW = Math.Max(52f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(todayText, pillMeasureStyle)) + 16f);
            todayRect = new MacRect(rightCursor - todayW, pillY, todayW, pillH);
            rightCursor = todayRect.Left - 6f;

            if (_startDate.HasValue || _endDate.HasValue)
            {
                string clearText = MacDateChrome.GetClearLabel();
                float clearW = Math.Max(48f, (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(clearText, pillMeasureStyle)) + 16f);
                clearRect = new MacRect(rightCursor - clearW, pillY, clearW, pillH);
                rightCursor = clearRect.Left - 8f;
            }
            else
            {
                clearRect = MacRect.Empty;
            }

            summaryRect = new MacRect(footerRect.X, footerRect.Y, Math.Max(0f, rightCursor - footerRect.X), footerRect.Height);
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            if (Bounds.IsEmpty)
                return;

            ComputeFooterRects(Bounds, out _, out _, out MacRect todayRect, out MacRect clearRect);
            bool tHover = !todayRect.IsEmpty && todayRect.Contains(e.Position);
            bool cHover = !clearRect.IsEmpty && clearRect.Contains(e.Position);

            if (tHover != _todayHovered || cHover != _clearHovered)
            {
                _todayHovered = tHover;
                _clearHovered = cHover;
                Cursor = (tHover || cHover) ? MacCursorType.Hand : MacCursorType.Arrow;
                InvalidateVisual();
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            if (_todayHovered || _clearHovered)
            {
                _todayHovered = false;
                _clearHovered = false;
                Cursor = MacCursorType.Arrow;
                InvalidateVisual();
            }
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || Bounds.IsEmpty)
                return;

            ComputeFooterRects(Bounds, out _, out _, out MacRect todayRect, out MacRect clearRect);
            if (!todayRect.IsEmpty && todayRect.Contains(e.Position))
            {
                _todayPressed = true;
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            if (!clearRect.IsEmpty && clearRect.Contains(e.Position))
            {
                _clearPressed = true;
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            e.Handled = true;
        }

        public override void OnPointerReleased(MacPointerEventArgs e)
        {
            if (!_todayPressed && !_clearPressed)
                return;

            bool wasToday = _todayPressed;
            bool wasClear = _clearPressed;
            _todayPressed = false;
            _clearPressed = false;
            e.Handled = true;

            ComputeFooterRects(Bounds, out _, out _, out MacRect todayRect, out MacRect clearRect);
            if (wasToday && !todayRect.IsEmpty && todayRect.Contains(e.Position))
            {
                _syncing = true;
                try
                {
                    _leftCalendar.ViewMode = MacCalendarViewMode.Month;
                    _rightCalendar.ViewMode = MacCalendarViewMode.Month;
                    SetLinkedLeftMonth(DateTime.Today);
                }
                finally
                {
                    _syncing = false;
                }
            }
            else if (wasClear && !clearRect.IsEmpty && clearRect.Contains(e.Position))
            {
                ClearRequested?.Invoke();
            }

            InvalidateVisual();
        }

        public override void OnPointerCaptureLost()
        {
            base.OnPointerCaptureLost();
            if (_todayPressed || _clearPressed)
            {
                _todayPressed = false;
                _clearPressed = false;
                InvalidateVisual();
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            MacSize calAvail = new(
                float.IsInfinity(availableSize.Width)
                    ? float.PositiveInfinity
                    : Math.Max(0f, (availableSize.Width - Padding.Horizontal - CalendarGap) * 0.5f),
                float.IsInfinity(availableSize.Height)
                    ? float.PositiveInfinity
                    : Math.Max(0f, availableSize.Height - Padding.Vertical - FooterHeight - FooterGap));

            MacSize leftSize = _leftCalendar.Measure(calAvail);
            MacSize rightSize = _rightCalendar.Measure(calAvail);

            float totalW = leftSize.Width + CalendarGap + rightSize.Width + Padding.Horizontal;
            float totalH = Math.Max(leftSize.Height, rightSize.Height) + FooterGap + FooterHeight + Padding.Vertical;
            return new MacSize(totalW, totalH);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            MacRect inner = bounds.Deflate(Padding);
            float calendarsH = Math.Max(0f, inner.Height - FooterHeight - FooterGap);
            float calW = Math.Max(0f, (inner.Width - CalendarGap) * 0.5f);

            _leftCalendar.Arrange(new MacRect(inner.X, inner.Y, calW, calendarsH));
            _rightCalendar.Arrange(new MacRect(inner.X + calW + CalendarGap, inner.Y, calW, calendarsH));
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacDateChrome.DrawPopupSurface(canvas, Bounds, theme, ApplyElementOpacity);

            MacRect inner = Bounds.Deflate(Padding);
            float calendarsH = Math.Max(0f, inner.Height - FooterHeight - FooterGap);

            // Vertical hairline separator between the two consecutive months
            float midX = inner.X + inner.Width * 0.5f;
            canvas.DrawLine(
                new MacPoint(midX, inner.Top + 10f),
                new MacPoint(midX, inner.Top + calendarsH - 8f),
                ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.75)),
                0.85f,
                roundCap: false);

            // Horizontal hairline separator above the footer summary bar
            float footerSepY = inner.Top + calendarsH + FooterGap * 0.5f;
            canvas.DrawLine(
                new MacPoint(inner.Left + 8f, footerSepY),
                new MacPoint(inner.Right - 8f, footerSepY),
                ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.75)),
                0.85f,
                roundCap: false);

            ComputeFooterRects(Bounds, out _, out MacRect summaryRect, out MacRect todayRect, out MacRect clearRect);

            // Range summary caption
            string summaryText;
            MacColor summaryColor;
            if (_startDate.HasValue && _endDate.HasValue)
            {
                int days = (int)((_endDate.Value - _startDate.Value).TotalDays) + 1;
                string dayWord = days == 1
                    ? MacLocalization.Current.Get("calendar.daySingular", "day")
                    : MacLocalization.Current.Get("calendar.dayPlural", "days");
                summaryText = MacLocalization.Current.Format(
                    "calendar.rangeSummaryFormat",
                    MacDateChrome.FormatDateSafe(_startDate.Value, _dateFormat),
                    MacDateChrome.FormatDateSafe(_endDate.Value, _dateFormat),
                    days,
                    dayWord);
                summaryColor = theme.LabelColor;
            }
            else if (_startDate.HasValue)
            {
                summaryText = MacLocalization.Current.Format(
                    "calendar.selectEndDateFormat",
                    MacDateChrome.FormatDateSafe(_startDate.Value, _dateFormat));
                summaryColor = theme.AccentColor;
            }
            else
            {
                summaryText = MacLocalization.Current.Get("calendar.selectRangePrompt", "Select start and end dates");
                summaryColor = theme.SecondaryLabelColor;
            }

            MacTextStyle summaryStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(summaryColor),
                MacTextAlignment.Start) with
            {
                FontSize = 11.5f,
                Weight = _startDate.HasValue ? MacFontWeight.Medium : MacFontWeight.Regular,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            if (!summaryRect.IsEmpty)
                canvas.DrawText(summaryText, summaryRect, summaryStyle);

            // Footer pills ("Clear" & "Today")
            if (!clearRect.IsEmpty)
                DrawFooterPill(canvas, clearRect, MacDateChrome.GetClearLabel(), theme, _clearHovered, _clearPressed, isAccentHint: false);

            if (!todayRect.IsEmpty)
                DrawFooterPill(canvas, todayRect, MacDateChrome.GetTodayLabel(), theme, _todayHovered, _todayPressed, isAccentHint: true);
        }

        private void DrawFooterPill(
            IMacCanvas canvas,
            MacRect rect,
            string text,
            MacTheme theme,
            bool isHovered,
            bool isPressed,
            bool isAccentHint)
        {
            MacCornerRadius corner = new(rect.Height * 0.5f);
            MacColor fill;
            MacColor border;
            MacColor fg;

            if (isAccentHint)
            {
                fill = isPressed
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.34 : 0.22)
                    : isHovered
                        ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                        : theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.08)
                            : MacColor.FromRgba(0, 0, 0, 0.05);
                border = isHovered || isPressed
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.48 : 0.35)
                    : theme.BorderLow;
                fg = isHovered || isPressed ? theme.AccentColor : theme.LabelColor;
            }
            else
            {
                fill = isPressed
                    ? theme.ControlPressedBackground
                    : isHovered
                        ? theme.ControlHoverBackground
                        : MacColor.Transparent;
                border = isHovered || isPressed ? theme.BorderMid : theme.BorderLow;
                fg = isHovered || isPressed ? theme.LabelColor : theme.SecondaryLabelColor;
            }

            canvas.DrawRoundRect(
                rect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 0.75f,
                squircle: false);

            MacTextStyle textStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(fg),
                MacTextAlignment.Center) with
            {
                FontSize = 11f,
                Weight = MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(text, rect, textStyle);
        }

        /// <inheritdoc />
        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

        /// <inheritdoc />
        public override string GetAccessibilityName() =>
            !string.IsNullOrWhiteSpace(AccessibilityName)
                ? AccessibilityName!
                : (!string.IsNullOrWhiteSpace(Name) ? Name! : "Date Range Picker Popup");
    }
}

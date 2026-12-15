using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS numeric input field paired with a right-aligned <see cref="MacStepper"/>.
/// Supports direct numeric typing (digits, leading minus sign, decimal point), configurable prefix/suffix,
/// Up/Down keyboard stepping, mouse-wheel stepping, press-and-hold stepper repetition, selection, and clipboard copy/paste.
/// </summary>
public class MacNumericUpDown : MacElement, IMacValidatable
{
    private const float StepperGap = 4f;
    private const float FieldHorizontalPadding = 8f;

    private readonly MacStepper _stepper;
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private double _value;
    private double _minimum = double.MinValue;
    private double _maximum = double.MaxValue;
    private double _step = 1.0;
    private int _decimalPlaces;
    private string _prefix = string.Empty;
    private string _suffix = string.Empty;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private MacValidationResult? _validation;

    private string _editBuffer = "0";
    private MacTextSelection _selection = MacTextSelection.CaretAt(1);
    private int _caretIndex = 1;
    private bool _isEditingText;
    private bool _isSelectingWithPointer;
    private bool _forwardedPressToStepper;
    private bool _syncingStepper;
    private double _caretTimer;
    private bool _caretVisible = true;
    private string _imeCompositionText = string.Empty;
    private int _imeCursorIndex;

    public event Action<double>? ValueChanged;
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacNumericUpDown(
        double value = 0.0,
        double minimum = double.MinValue,
        double maximum = double.MaxValue,
        double step = 1.0,
        int decimalPlaces = 0,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _minimum = minimum;
        _maximum = Math.Max(minimum, maximum);
        _step = Math.Max(0.000001, step);
        _decimalPlaces = MathHelper.Clamp(decimalPlaces, 0, 12);
        _controlSize = controlSize;
        _value = MathHelper.Clamp(value, _minimum, _maximum);
        _editBuffer = FormatNumericValue(_value);
        _caretIndex = _editBuffer.Length;
        _selection = MacTextSelection.CaretAt(_caretIndex);

        IsFocusable = true;
        Cursor = MacCursorType.IBeam;

        _stepper = new MacStepper(_value, _minimum, _maximum, _step, _controlSize)
        {
            IsFocusable = false
        };
        _stepper.ValueChanged += OnStepperValueChanged;
        AddChild(_stepper);
    }

    public MacStepper Stepper => _stepper;

    public double Value
    {
        get => _value;
        set
        {
            double clamped = ClampAndNormalize(value);
            bool changed = !MathHelper.Approximately(_value, clamped, 1e-9);
            _value = clamped;

            SyncStepperFromSelf();

            if (!_isEditingText)
            {
                ClearImeCompositionState();
                SyncEditBufferFromValue(collapseCaretToEnd: true);
            }

            if (changed)
            {
                InvalidateVisual();
                ValueChanged?.Invoke(_value);
            }
            else if (!_isEditingText)
            {
                InvalidateVisual();
            }
        }
    }

    public double Minimum
    {
        get => _minimum;
        set
        {
            if (MathHelper.Approximately(_minimum, value, 1e-9))
                return;

            _minimum = value;
            if (_maximum < _minimum)
                _maximum = _minimum;

            double clamped = ClampAndNormalize(_value);
            bool valueChanged = !MathHelper.Approximately(_value, clamped, 1e-9);
            _value = clamped;

            SyncStepperFromSelf();
            if (!_isEditingText)
                SyncEditBufferFromValue(collapseCaretToEnd: true);

            InvalidateVisual();
            if (valueChanged)
                ValueChanged?.Invoke(_value);
        }
    }

    public double Maximum
    {
        get => _maximum;
        set
        {
            if (MathHelper.Approximately(_maximum, value, 1e-9))
                return;

            _maximum = value;
            if (_minimum > _maximum)
                _minimum = _maximum;

            double clamped = ClampAndNormalize(_value);
            bool valueChanged = !MathHelper.Approximately(_value, clamped, 1e-9);
            _value = clamped;

            SyncStepperFromSelf();
            if (!_isEditingText)
                SyncEditBufferFromValue(collapseCaretToEnd: true);

            InvalidateVisual();
            if (valueChanged)
                ValueChanged?.Invoke(_value);
        }
    }

    public double Step
    {
        get => _step;
        set
        {
            double next = Math.Max(0.000001, value);
            if (MathHelper.Approximately(_step, next, 1e-9))
                return;

            _step = next;
            _stepper.Step = _step;
        }
    }

    public int DecimalPlaces
    {
        get => _decimalPlaces;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, 12);
            if (_decimalPlaces == clamped)
                return;

            _decimalPlaces = clamped;
            if (!_isEditingText)
                SyncEditBufferFromValue(collapseCaretToEnd: true);
            InvalidateVisual();
        }
    }

    public string Prefix
    {
        get => _prefix;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_prefix, next, StringComparison.Ordinal)) return;
            _prefix = next;
            InvalidateVisual();
        }
    }

    public string Suffix
    {
        get => _suffix;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_suffix, next, StringComparison.Ordinal)) return;
            _suffix = next;
            InvalidateVisual();
        }
    }

    public Theme.ControlSize ControlSize
    {
        get => _controlSize;
        set
        {
            if (_controlSize == value) return;
            _controlSize = value;
            _stepper.ControlSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public Func<double, MacValidationResult>? Validator { get; set; }

    public MacValidationResult? Validation
    {
        get => _validation;
        set
        {
            if (Equals(_validation, value)) return;
            MacValidationResult previousState = ValidationState;
            _validation = value;
            InvalidateMeasure();
            InvalidateVisual();
            MacValidationResult nextState = ValidationState;
            if (!Equals(previousState, nextState))
                ValidationStateChanged?.Invoke(nextState);
        }
    }

    public MacValidationResult ValidationState
    {
        get => _validation ?? MacValidationResult.Success;
        set => Validation = value ?? MacValidationResult.Success;
    }

    public MacValidationResult Validate()
    {
        Func<double, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_value) ?? MacValidationResult.Success;
        }
        return ValidationState;
    }

    public string DisplayText => _prefix + (_isEditingText ? _editBuffer : FormatNumericValue(_value)) + _suffix;

    private bool HasValidationError => _validation != null && !_validation.IsValid;

    private bool HasValidationCaption => HasValidationError && !string.IsNullOrWhiteSpace(_validation!.Message);

    public void Increment()
    {
        if (!IsEnabled)
            return;

        ClearImeCompositionState();
        CommitPendingEditIfNeeded();
        double next = _value + _step;
        if (double.IsInfinity(next) || next > _maximum)
            next = _maximum;
        else
            next = CleanStepDrift(next);

        _isEditingText = false;
        Value = next;
        SyncEditBufferFromValue(collapseCaretToEnd: true);
        ResetCaretBlink();
    }

    public void Decrement()
    {
        if (!IsEnabled)
            return;

        ClearImeCompositionState();
        CommitPendingEditIfNeeded();
        double next = _value - _step;
        if (double.IsInfinity(next) || next < _minimum)
            next = _minimum;
        else
            next = CleanStepDrift(next);

        _isEditingText = false;
        Value = next;
        SyncEditBufferFromValue(collapseCaretToEnd: true);
        ResetCaretBlink();
    }

    public void SelectAll()
    {
        ClearImeCompositionState();
        _isEditingText = true;
        _selection = MacTextSelection.SelectAll(_editBuffer);
        _caretIndex = _selection.Caret;
        ResetCaretBlink();
        InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        ClearImeCompositionState();

        if (!_stepper.Bounds.IsEmpty && _stepper.Bounds.Contains(e.Position))
        {
            _forwardedPressToStepper = true;
            _stepper.OnPointerPressed(e);
            return;
        }

        MacRect fieldRect = GetFieldRect();
        if (!fieldRect.Contains(e.Position))
            return;

        _isEditingText = true;
        int hitIndex = HitTestNumericBufferIndex(e.Position.X);

        if (e.ClickCount >= 2)
        {
            _isSelectingWithPointer = false;
            SelectAll();
        }
        else if (MacInputHelpers.HasShiftModifier(e.Modifiers))
        {
            _isSelectingWithPointer = true;
            _selection = _selection.ExtendTo(hitIndex);
            _caretIndex = _selection.Caret;
        }
        else
        {
            _isSelectingWithPointer = true;
            _caretIndex = hitIndex;
            _selection = MacTextSelection.CaretAt(hitIndex);
        }

        ResetCaretBlink();
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_forwardedPressToStepper)
        {
            _stepper.OnPointerMoved(e);
            return;
        }

        if (!_isSelectingWithPointer || !IsEnabled)
            return;

        int hitIndex = HitTestNumericBufferIndex(e.Position.X);
        _selection = _selection.ExtendTo(hitIndex);
        _caretIndex = _selection.Caret;
        ResetCaretBlink();
        InvalidateVisual();
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_forwardedPressToStepper)
        {
            _forwardedPressToStepper = false;
            _stepper.OnPointerReleased(e);
            return;
        }

        if (_isSelectingWithPointer)
        {
            _isSelectingWithPointer = false;
            e.Handled = true;
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool stepperActive = _forwardedPressToStepper || _stepper.HasActiveAnimation;
        bool changed = _isSelectingWithPointer || stepperActive;
        _isSelectingWithPointer = false;
        _forwardedPressToStepper = false;
        if (stepperActive)
        {
            _stepper.OnPointerCaptureLost();
            _stepper.OnPointerReleased(new MacPointerEventArgs(new MacPoint(-1f, -1f), MacPointerButton.Left));
        }

        if (changed)
            InvalidateVisual();
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f)
            return;

        if (e.DeltaY > 0f)
            Increment();
        else
            Decrement();

        e.Handled = true;
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        ClearImeCompositionState();
        InsertNumericCharacters(e.Text);
        e.Handled = true;
    }

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (e.IsCommitted)
        {
            bool hadComposition = ClearImeCompositionState();
            if (!string.IsNullOrEmpty(e.CompositionText))
            {
                InsertNumericCharacters(e.CompositionText);
            }
            else if (hadComposition)
            {
                ResetCaretBlink();
                InvalidateVisual();
            }

            e.Handled = true;
            return;
        }

        if (e.IsActive)
        {
            string composition = MacInputHelpers.SanitizeSingleLineText(e.CompositionText);
            _imeCompositionText = composition;
            _imeCursorIndex = MathHelper.Clamp(e.CursorIndex, 0, composition.Length);
            if (composition.Length > 0 && !_isEditingText)
            {
                _isEditingText = true;
                _selection = MacTextSelection.SelectAll(_editBuffer);
                _caretIndex = _selection.Caret;
            }
            ResetCaretBlink();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (ClearImeCompositionState())
        {
            ResetCaretBlink();
            InvalidateVisual();
        }

        e.Handled = true;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (_imeCompositionText.Length > 0)
        {
            e.Handled = true;
            return;
        }

        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary)
        {
            switch (e.Key)
            {
                case MacKey.A:
                    SelectAll();
                    e.Handled = true;
                    return;

                case MacKey.C:
                    CopySelection();
                    e.Handled = true;
                    return;

                case MacKey.X:
                    CutSelection();
                    e.Handled = true;
                    return;

                case MacKey.V:
                    PasteFromClipboard();
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case MacKey.Up:
                Increment();
                e.Handled = true;
                break;

            case MacKey.Down:
                Decrement();
                e.Handled = true;
                break;

            case MacKey.PageUp:
                _isEditingText = false;
                Value = CleanStepDrift(_value + _step * 10.0);
                SyncEditBufferFromValue(collapseCaretToEnd: true);
                e.Handled = true;
                break;

            case MacKey.PageDown:
                _isEditingText = false;
                Value = CleanStepDrift(_value - _step * 10.0);
                SyncEditBufferFromValue(collapseCaretToEnd: true);
                e.Handled = true;
                break;

            case MacKey.Backspace:
                _isEditingText = true;
                if (!_selection.IsEmpty)
                {
                    _editBuffer = _selection.ReplaceSelection(_editBuffer, string.Empty, out int newCaret);
                    _caretIndex = newCaret;
                    _selection = MacTextSelection.CaretAt(newCaret);
                    TryApplyEditBufferValue();
                }
                else if (_caretIndex > 0 && _editBuffer.Length > 0)
                {
                    int removeAt = _caretIndex - 1;
                    _editBuffer = _editBuffer.Remove(removeAt, 1);
                    _caretIndex = removeAt;
                    _selection = MacTextSelection.CaretAt(removeAt);
                    TryApplyEditBufferValue();
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Delete:
                _isEditingText = true;
                if (!_selection.IsEmpty)
                {
                    _editBuffer = _selection.ReplaceSelection(_editBuffer, string.Empty, out int newCaret);
                    _caretIndex = newCaret;
                    _selection = MacTextSelection.CaretAt(newCaret);
                    TryApplyEditBufferValue();
                }
                else if (_caretIndex < _editBuffer.Length)
                {
                    _editBuffer = _editBuffer.Remove(_caretIndex, 1);
                    _selection = MacTextSelection.CaretAt(_caretIndex);
                    TryApplyEditBufferValue();
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Left:
                _isEditingText = true;
                if (shift)
                    _selection = _selection.ExtendTo(Math.Max(0, _selection.Caret - 1));
                else if (!_selection.IsEmpty)
                    _selection = _selection.CollapseToStart();
                else
                    _selection = MacTextSelection.CaretAt(Math.Max(0, _caretIndex - 1));
                _caretIndex = _selection.Caret;
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Right:
                _isEditingText = true;
                if (shift)
                    _selection = _selection.ExtendTo(Math.Min(_editBuffer.Length, _selection.Caret + 1));
                else if (!_selection.IsEmpty)
                    _selection = _selection.CollapseToEnd();
                else
                    _selection = MacTextSelection.CaretAt(Math.Min(_editBuffer.Length, _caretIndex + 1));
                _caretIndex = _selection.Caret;
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Home:
                _isEditingText = true;
                _selection = shift ? _selection.ExtendTo(0) : MacTextSelection.CaretAt(0);
                _caretIndex = _selection.Caret;
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.End:
                _isEditingText = true;
                _selection = shift ? _selection.ExtendTo(_editBuffer.Length) : MacTextSelection.CaretAt(_editBuffer.Length);
                _caretIndex = _selection.Caret;
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Enter:
                CommitEditAndFormat();
                e.Handled = true;
                break;

            case MacKey.Escape:
                _isEditingText = false;
                SyncEditBufferFromValue(collapseCaretToEnd: true);
                MacInputHelpers.ClearFocusOnce(this);
                e.Handled = true;
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            ClearImeCompositionState();
            _editBuffer = FormatNumericValue(_value);
            _isEditingText = true;
            _selection = MacTextSelection.SelectAll(_editBuffer);
            _caretIndex = _selection.Caret;
            ResetCaretBlink();
        }
        else
        {
            ClearImeCompositionState();
            CommitEditAndFormat();
            _caretVisible = false;
            _isSelectingWithPointer = false;
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Current in-progress native IME pre-edit composition text, or empty when not composing.
    /// </summary>
    public string ImeCompositionText => _imeCompositionText;

    /// <summary>
    /// Indicates whether a native IME composition session is currently active in this numeric input.
    /// </summary>
    public bool IsImeComposing => _imeCompositionText.Length > 0;

    public override bool SupportsInlineImeComposition => true;

    public override bool IsAcceptingTextInput => IsEnabled;

    public override bool HasActiveAnimation => (IsFocused && IsEnabled) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (IsFocused && IsEnabled) ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsFocused || !IsEnabled || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool prevVisible = _caretVisible;
        _caretTimer += deltaTime;
        if (_caretTimer >= 0.53)
        {
            _caretTimer %= 0.53;
            _caretVisible = !_caretVisible;
        }

        if (prevVisible != _caretVisible)
            InvalidateCaretVisual();
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || Bounds.IsEmpty)
            return null;

        MacRect fieldRect = GetFieldRect();
        if (fieldRect.IsEmpty)
            return null;

        MacRect textRect = fieldRect.Deflate(new MacThickness(FieldHorizontalPadding, 0f));
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        string rawNumericText = _isEditingText ? _editBuffer : FormatNumericValue(_value);
        string numericText = BuildCompositionDisplay(rawNumericText, out _, out _, out int visualCaretIndex);
        string fullText = _prefix + numericText + _suffix;

        float caretOffset = MacTextMetrics.MeasurePrefixWidth(fullText, _prefix.Length + visualCaretIndex, style);
        float caretX = MathHelper.Clamp(textRect.X + caretOffset, textRect.Left, textRect.Right);
        float caretH = Math.Min(Math.Max(1f, textRect.Height - 8f), style.FontSize * 1.25f);
        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
        return new MacRect(caretX, caretY, 1.5f, Math.Max(1f, caretH));
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float controlH = GetControlHeight();
        MacSize stepperSize = _stepper.Measure(new MacSize(40f, controlH));

        float totalH = Math.Max(controlH, stepperSize.Height);
        if (HasValidationCaption)
            totalH += MacInputHelpers.ValidationCaptionGap + MacInputHelpers.ValidationCaptionHeight;

        float w = float.IsInfinity(availableSize.Width)
            ? 148f
            : Math.Max(stepperSize.Width + StepperGap + 48f, availableSize.Width);

        return new MacSize(w, totalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect rowRect = GetControlRowRect();
        MacSize stepperSize = _stepper.DesiredSize;
        if (stepperSize.IsEmpty)
            stepperSize = _stepper.Measure(new MacSize(40f, rowRect.Height));

        float stepperW = Math.Min(stepperSize.Width, Math.Max(0f, rowRect.Width * 0.4f));
        float stepperH = Math.Min(stepperSize.Height, rowRect.Height);
        float stepperX = rowRect.Right - stepperW;
        float stepperY = rowRect.Y + (rowRect.Height - stepperH) * 0.5f;

        _stepper.Arrange(new MacRect(stepperX, stepperY, stepperW, stepperH));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect fieldRect = GetFieldRect();
        if (fieldRect.IsEmpty)
            return;

        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);
        MacCornerRadius corner = new(radius);
        bool hasError = HasValidationError;
        MacColor errorRed = MacInputHelpers.ResolveValidationErrorColor(theme);

        // 1. 3px translucent focus ring halo around the numeric input field
        if (IsFocused && IsEnabled)
        {
            MacColor focusHalo = hasError
                ? errorRed.WithOpacity(theme.IsDark ? 0.42 : 0.32)
                : theme.FocusRingColor;

            canvas.DrawRoundRect(
                fieldRect.Inflate(2.5f, 2.5f),
                new MacCornerRadius(radius + 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(focusHalo),
                strokeWidth: 3f,
                squircle: true);
        }

        // 2. Recessed macOS input well
        MacColor borderColor = hasError
            ? errorRed.WithOpacity(IsFocused ? 0.95 : 0.85)
            : IsFocused
                ? theme.AccentColor.WithOpacity(0.82)
                : theme.BorderMid;

        canvas.DrawRoundRect(
            fieldRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
            stroke: ApplyElementOpacity(borderColor),
            strokeWidth: IsFocused || hasError ? 1.15f : 0.9f,
            squircle: true);

        canvas.DrawShadow(fieldRect, corner, theme.ControlRecessedShadow, squircle: true);

        // 3. Formatted display text, selection highlight, and blinking caret
        MacRect textRect = fieldRect.Deflate(new MacThickness(FieldHorizontalPadding, 0f));
        if (!textRect.IsEmpty)
        {
            MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
            string rawNumericText = _isEditingText ? _editBuffer : FormatNumericValue(_value);
            string numericText = BuildCompositionDisplay(rawNumericText, out int compStart, out int compLength, out int visualCaretIndex);
            bool hasComposition = compLength > 0;
            string fullText = _prefix + numericText + _suffix;

            canvas.Save();
            try
            {
                canvas.ClipRect(textRect.Inflate(1f, 0f));

                float prefixOffset = _prefix.Length > 0
                    ? MacInputHelpers.MeasurePrefixWidth(canvas, fullText, _prefix.Length, style)
                    : 0f;

                // Selection highlight strictly over the editable numeric range (hidden while IME pre-edit replaces it)
                if (!hasComposition && IsFocused && !_selection.IsEmpty && numericText.Length > 0)
                {
                    MacTextSelection clampedSel = _selection.Clamp(numericText.Length);
                    if (!clampedSel.IsEmpty)
                    {
                        float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, fullText, _prefix.Length + clampedSel.Start, style);
                        float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, fullText, _prefix.Length + clampedSel.End, style);
                        float selW = Math.Max(2f, selEndX - selStartX);
                        float selH = Math.Min(textRect.Height - 6f, style.FontSize * 1.32f);
                        float selY = textRect.Y + (textRect.Height - selH) * 0.5f;

                        canvas.DrawRoundRect(
                            new MacRect(textRect.X + selStartX, selY, selW, selH),
                            new MacCornerRadius(3f),
                            new MacSolidBrush(ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused))),
                            squircle: false);
                    }
                }

                canvas.DrawText(fullText, textRect, style);

                if (hasComposition)
                {
                    float compStartX = MacInputHelpers.MeasurePrefixWidth(canvas, fullText, _prefix.Length + compStart, style);
                    float compEndX = MacInputHelpers.MeasurePrefixWidth(canvas, fullText, _prefix.Length + compStart + compLength, style);
                    float underlineY = Math.Min(textRect.Bottom - 3f, textRect.CenterY + style.FontSize * 0.62f);
                    canvas.DrawLine(
                        new MacPoint(textRect.X + compStartX, underlineY),
                        new MacPoint(textRect.X + Math.Max(compStartX + 4f, compEndX), underlineY),
                        ApplyElementOpacity(hasError ? errorRed : theme.AccentColor),
                        1.5f,
                        roundCap: true);
                }

                if (IsFocused && _caretVisible && IsEnabled && (_selection.IsEmpty || hasComposition))
                {
                    float caretOffset = numericText.Length > 0
                        ? MacInputHelpers.MeasurePrefixWidth(canvas, fullText, _prefix.Length + visualCaretIndex, style)
                        : prefixOffset;
                    float caretX = textRect.X + caretOffset;
                    float caretH = Math.Min(textRect.Height - 8f, style.FontSize * 1.25f);
                    float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;

                    canvas.DrawLine(
                        new MacPoint(caretX, caretY),
                        new MacPoint(caretX, caretY + caretH),
                        ApplyElementOpacity(hasError ? errorRed : theme.AccentColor),
                        1.5f,
                        roundCap: true);
                }
            }
            finally
            {
                canvas.Restore();
            }
        }

        // 4. Optional validation error caption underneath
        if (HasValidationCaption)
        {
            MacRect rowRect = GetControlRowRect();
            float captionY = rowRect.Bottom + MacInputHelpers.ValidationCaptionGap;
            float captionH = Math.Max(MacInputHelpers.ValidationCaptionHeight, Bounds.Bottom - captionY);
            MacRect captionRect = new(rowRect.X + 2f, captionY, Math.Max(0f, rowRect.Width - 4f), captionH);
            MacInputHelpers.DrawValidationCaption(canvas, captionRect, _validation!.Message!, theme, ApplyElementOpacity);
        }
    }

    private void OnStepperValueChanged(double stepperValue)
    {
        if (_syncingStepper)
            return;

        _isEditingText = false;
        double next = ClampAndNormalize(CleanStepDrift(stepperValue));
        if (MathHelper.Approximately(_value, next, 1e-9))
            return;

        _value = next;
        SyncEditBufferFromValue(collapseCaretToEnd: true);
        ResetCaretBlink();
        InvalidateVisual();
        ValueChanged?.Invoke(_value);
    }

    private void SyncStepperFromSelf()
    {
        _syncingStepper = true;
        try
        {
            _stepper.Minimum = _minimum;
            _stepper.Maximum = _maximum;
            _stepper.Step = _step;
            _stepper.Value = _value;
        }
        finally
        {
            _syncingStepper = false;
        }
    }

    private void InsertNumericCharacters(string incoming)
    {
        if (!_isEditingText)
        {
            _isEditingText = true;
            _selection = MacTextSelection.SelectAll(_editBuffer);
            _caretIndex = _selection.Caret;
        }
        string remaining = _selection.ReplaceSelection(_editBuffer, string.Empty, out int insertPos);
        bool hasMinus = remaining.IndexOf('-') >= 0;
        bool hasDot = remaining.IndexOf('.') >= 0;

        var filtered = new StringBuilder(incoming.Length);
        for (int i = 0; i < incoming.Length; i++)
        {
            char c = NormalizeNumericChar(incoming[i]);
            if (c >= '0' && c <= '9')
            {
                filtered.Append(c);
            }
            else if (c == '-' && !hasMinus && insertPos == 0 && filtered.Length == 0)
            {
                filtered.Append('-');
                hasMinus = true;
            }
            else if (c == '.' && !hasDot)
            {
                filtered.Append('.');
                hasDot = true;
            }
        }

        if (filtered.Length == 0)
            return;

        string insert = filtered.ToString();
        _editBuffer = _selection.ReplaceSelection(_editBuffer, insert, out int newCaret);
        _caretIndex = newCaret;
        _selection = MacTextSelection.CaretAt(newCaret);
        TryApplyEditBufferValue();
        ResetCaretBlink();
        InvalidateVisual();
    }

    private void TryApplyEditBufferValue()
    {
        if (string.IsNullOrEmpty(_editBuffer) ||
            string.Equals(_editBuffer, "-", StringComparison.Ordinal) ||
            string.Equals(_editBuffer, ".", StringComparison.Ordinal) ||
            string.Equals(_editBuffer, "-.", StringComparison.Ordinal))
        {
            return;
        }

        if (double.TryParse(
                _editBuffer,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out double parsed))
        {
            double clamped = ClampAndNormalize(parsed);
            if (!MathHelper.Approximately(_value, clamped, 1e-9))
            {
                _value = clamped;
                SyncStepperFromSelf();
                ValueChanged?.Invoke(_value);
            }
        }
    }

    private void CommitPendingEditIfNeeded()
    {
        if (_isEditingText)
            TryApplyEditBufferValue();
    }

    private void CommitEditAndFormat()
    {
        TryApplyEditBufferValue();
        _isEditingText = false;
        SyncEditBufferFromValue(collapseCaretToEnd: true);
        InvalidateVisual();
    }

    private void SyncEditBufferFromValue(bool collapseCaretToEnd)
    {
        _editBuffer = FormatNumericValue(_value);
        _caretIndex = collapseCaretToEnd ? _editBuffer.Length : MathHelper.Clamp(_caretIndex, 0, _editBuffer.Length);
        _selection = MacTextSelection.CaretAt(_caretIndex);
    }

    private string FormatNumericValue(double val)
    {
        double normalized = Math.Abs(val) < 1e-12 ? 0.0 : val;
        return normalized.ToString("F" + _decimalPlaces.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private double ClampAndNormalize(double value)
    {
        if (double.IsNaN(value))
            return _value;

        return MathHelper.Clamp(value, _minimum, _maximum);
    }

    private double CleanStepDrift(double raw)
    {
        if (double.IsNaN(raw) || double.IsInfinity(raw))
            return MathHelper.Clamp(raw, _minimum, _maximum);

        // Eliminate IEEE 754 drift (e.g. 0.1 + 0.2 = 0.30000000000000004) without losing precision
        if (Math.Abs(raw) < 1e12)
        {
            int digits = MathHelper.Clamp(Math.Max(_decimalPlaces, 6), 0, 10);
            raw = Math.Round(raw, digits, MidpointRounding.AwayFromZero);
        }

        return MathHelper.Clamp(raw, _minimum, _maximum);
    }

    private int HitTestNumericBufferIndex(float pointerX)
    {
        MacRect fieldRect = GetFieldRect();
        MacTextStyle style = BuildTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
        float prefixW = _prefix.Length > 0 ? MacTextMetrics.MeasureSingleLineWidth(_prefix, style) : 0f;
        float localX = pointerX - (fieldRect.X + FieldHorizontalPadding + prefixW);
        return MacTextMetrics.HitTestCaretIndex(_editBuffer, localX, style);
    }

    private void CopySelection()
    {
        string text = _selection.IsEmpty ? FormatNumericValue(_value) : _selection.GetSelectedText(_editBuffer);
        if (text.Length > 0)
            MacInputHelpers.ResolveClipboard(this, _fallbackClipboard).SetText(text);
    }

    private void CutSelection()
    {
        if (_selection.IsEmpty)
            return;

        string selected = _selection.GetSelectedText(_editBuffer);
        if (selected.Length == 0)
            return;

        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard).SetText(selected);
        _isEditingText = true;
        _editBuffer = _selection.ReplaceSelection(_editBuffer, string.Empty, out int newCaret);
        _caretIndex = newCaret;
        _selection = MacTextSelection.CaretAt(newCaret);
        TryApplyEditBufferValue();
        ResetCaretBlink();
        InvalidateVisual();
    }

    private void PasteFromClipboard()
    {
        string? raw = MacInputHelpers.ResolveClipboard(this, _fallbackClipboard).GetText();
        if (!string.IsNullOrEmpty(raw))
            InsertNumericCharacters(raw!);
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

    private MacRect GetControlRowRect()
    {
        if (!HasValidationCaption)
            return Bounds;

        float rowH = GetControlHeight();
        if (Bounds.Height > rowH + 6f)
            return new MacRect(Bounds.X, Bounds.Y, Bounds.Width, rowH);

        return Bounds;
    }

    private MacRect GetFieldRect()
    {
        MacRect rowRect = GetControlRowRect();
        float stepperW = _stepper.Bounds.Width > 0f ? _stepper.Bounds.Width : _stepper.DesiredSize.Width;
        if (stepperW <= 0f)
            stepperW = 16f;

        float fieldW = Math.Max(0f, rowRect.Width - stepperW - StepperGap);
        return new MacRect(rowRect.X, rowRect.Y, fieldW, rowRect.Height);
    }

    private MacTextStyle BuildTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.GetStyle(MacTypographyRole.Body, ApplyElementOpacity(color), MacTextAlignment.Start) with
        {
            FontSize = ControlSizeMetrics.GetFontSize(_controlSize),
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private static char NormalizeNumericChar(char c)
    {
        if (c >= '\uFF10' && c <= '\uFF19')
            return (char)('0' + (c - '\uFF10'));
        if (c == '\uFF0D' || c == '\u2212')
            return '-';
        if (c == '\uFF0E' || c == '\u3002')
            return '.';
        return c;
    }

    private bool ClearImeCompositionState()
    {
        if (_imeCompositionText.Length == 0 && _imeCursorIndex == 0)
            return false;

        _imeCompositionText = string.Empty;
        _imeCursorIndex = 0;
        return true;
    }

    private string BuildCompositionDisplay(
        string baseNumericText,
        out int compositionStart,
        out int compositionLength,
        out int visualCaretIndex)
    {
        if (_imeCompositionText.Length == 0 || !IsEnabled)
        {
            compositionStart = 0;
            compositionLength = 0;
            visualCaretIndex = MathHelper.Clamp(_caretIndex, 0, baseNumericText.Length);
            return baseNumericText;
        }

        int insertStart = _selection.IsEmpty
            ? MathHelper.Clamp(_caretIndex, 0, baseNumericText.Length)
            : MathHelper.Clamp(_selection.Start, 0, baseNumericText.Length);
        int insertEnd = _selection.IsEmpty
            ? insertStart
            : MathHelper.Clamp(_selection.End, insertStart, baseNumericText.Length);

        compositionStart = insertStart;
        compositionLength = _imeCompositionText.Length;
        visualCaretIndex = insertStart + MathHelper.Clamp(_imeCursorIndex, 0, _imeCompositionText.Length);
        return baseNumericText.Substring(0, insertStart) + _imeCompositionText + baseNumericText.Substring(insertEnd);
    }

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Spinner;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Numeric Input";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => DisplayText;
}

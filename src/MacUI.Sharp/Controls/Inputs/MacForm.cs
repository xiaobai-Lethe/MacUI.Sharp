using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Controls how labels and inputs are arranged within a <see cref="MacForm"/> or <see cref="MacFormField"/>.
/// </summary>
public enum MacFormLayoutMode
{
    /// <summary>
    /// Places the field label row above the input control (default).
    /// </summary>
    Vertical = 0,

    /// <summary>
    /// Places the field label in a fixed-width column to the left of the input control and aligns
    /// helper hints and validation messages directly beneath the input column.
    /// </summary>
    Horizontal = 1
}

/// <summary>
/// Declarative form field wrapper combining a semantic macOS label, optional required indicator (<c>*</c>),
/// any input <see cref="MacElement"/>, optional helper hint text, and an inline validation message bar.
/// Implements <see cref="IMacValidatable"/> for direct integration with <see cref="MacForm"/> and
/// <see cref="MacDataErrorInfoBinder"/>.
/// </summary>
public sealed class MacFormField : MacElement, IMacValidatable
{
    private const float RequiredAsteriskGap = 3f;
    private const float StatusDotRadius = 2.25f;
    private const float StatusDotTextGap = 6f;
    private const float DefaultHorizontalLabelWidth = 120f;
    private const float DefaultHorizontalLabelGap = 12f;

    private readonly MacElement _input;
    private MacForm? _ownerForm;
    private string _label;
    private bool _isRequired;
    private string? _hint;
    private string? _requiredErrorMessage;
    private float _labelSpacing = 5f;
    private float _messageSpacing = 4f;
    private MacFormLayoutMode? _layoutModeOverride;
    private float? _labelWidthOverride;
    private float? _labelGapOverride;
    private MacTextAlignment? _labelAlignmentOverride;
    private object? _initialValue;
    private bool _hasInitialValue;
    private bool _suppressInputChanged;
    private MacValidationResult _validationState = MacValidationResult.Success;
    private MacValidationResult? _lastSyncedBorderValidation;
    private bool _syncingInputValidation;
    private Action? _unhookInputNotifications;
    private bool _isInputHooked;

    private MacRect _labelRect = MacRect.Empty;
    private MacRect _footerRect = MacRect.Empty;

    /// <summary>
    /// Raised whenever <see cref="ValidationState"/> changes.
    /// </summary>
    public event Action<MacValidationResult>? ValidationStateChanged;

    /// <summary>
    /// Raised whenever the wrapped <see cref="Input"/> control notifies a value or text change.
    /// </summary>
    public event Action? InputChanged;

    internal event Action? InputSubmitted;

    /// <summary>
    /// Initializes a new <see cref="MacFormField"/> wrapping <paramref name="input"/>.
    /// </summary>
    public MacFormField(
        string label,
        MacElement input,
        bool isRequired = false,
        Func<MacValidationResult>? validator = null,
        string? hint = null,
        Func<CancellationToken, Task<MacValidationResult>>? asyncValidator = null)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _label = label ?? string.Empty;
        _isRequired = isRequired;
        Validator = validator;
        _hint = hint;
        AsyncValidator = asyncValidator;

        AddChild(_input);
        HookInputNotifications(_input);
    }

    /// <summary>
    /// Field title rendered above <see cref="Input"/>.
    /// </summary>
    public string Label
    {
        get => _label;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_label, next, StringComparison.Ordinal))
                return;

            _label = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Wrapped input control hosted by this field.
    /// </summary>
    public MacElement Input => _input;

    /// <summary>
    /// When <see langword="true"/>, displays a red <c>*</c> indicator beside <see cref="Label"/> and enforces
    /// non-empty validation on built-in inputs unless superseded by <see cref="Validator"/>.
    /// </summary>
    public bool IsRequired
    {
        get => _isRequired;
        set
        {
            if (_isRequired == value)
                return;

            _isRequired = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional muted helper hint displayed below <see cref="Input"/> when no validation message is active.
    /// </summary>
    public string? Hint
    {
        get => _hint;
        set
        {
            if (string.Equals(_hint, value, StringComparison.Ordinal))
                return;

            _hint = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional custom error message used when <see cref="IsRequired"/> fails and no custom
    /// <see cref="Validator"/> produced an error.
    /// </summary>
    public string? RequiredErrorMessage
    {
        get => _requiredErrorMessage;
        set => _requiredErrorMessage = value;
    }

    /// <summary>
    /// Optional synchronous validation delegate evaluated when <see cref="Validate"/> or
    /// <see cref="ValidateAsync"/> runs.
    /// </summary>
    public Func<MacValidationResult>? Validator { get; set; }

    /// <summary>
    /// Optional asynchronous validation delegate evaluated during <see cref="ValidateAsync"/>.
    /// </summary>
    public Func<CancellationToken, Task<MacValidationResult>>? AsyncValidator { get; set; }

    /// <summary>
    /// Vertical gap in DIP between the label row and <see cref="Input"/> (default <c>5</c>).
    /// </summary>
    public float LabelSpacing
    {
        get => _labelSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_labelSpacing, clamped))
                return;

            _labelSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Vertical gap in DIP between <see cref="Input"/> and the hint / validation message bar (default <c>4</c>).
    /// </summary>
    public float MessageSpacing
    {
        get => _messageSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_messageSpacing, clamped))
                return;

            _messageSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls whether this field places <see cref="Label"/> above (<see cref="MacFormLayoutMode.Vertical"/>)
    /// or to the left of (<see cref="MacFormLayoutMode.Horizontal"/>) <see cref="Input"/>.
    /// When not explicitly assigned on this field, inherits from the owning <see cref="MacForm"/>
    /// (default <see cref="MacFormLayoutMode.Vertical"/>).
    /// </summary>
    public MacFormLayoutMode LayoutMode
    {
        get => _layoutModeOverride ?? ResolveOwnerForm()?.LayoutMode ?? MacFormLayoutMode.Vertical;
        set
        {
            if (_layoutModeOverride.HasValue && _layoutModeOverride.Value == value)
                return;

            _layoutModeOverride = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Fixed label column width in DIP used when <see cref="LayoutMode"/> is
    /// <see cref="MacFormLayoutMode.Horizontal"/>. Inherits from the owning <see cref="MacForm"/>
    /// when not explicitly assigned on this field (default <c>120</c>).
    /// </summary>
    public float LabelWidth
    {
        get => _labelWidthOverride ?? ResolveOwnerForm()?.LabelWidth ?? DefaultHorizontalLabelWidth;
        set
        {
            float clamped = Math.Max(0f, value);
            if (_labelWidthOverride.HasValue && MathHelper.Approximately(_labelWidthOverride.Value, clamped))
                return;

            _labelWidthOverride = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Horizontal gap in DIP between the label column and <see cref="Input"/> when
    /// <see cref="LayoutMode"/> is <see cref="MacFormLayoutMode.Horizontal"/>.
    /// Inherits from the owning <see cref="MacForm"/> when not explicitly assigned on this field (default <c>12</c>).
    /// </summary>
    public float LabelGap
    {
        get => _labelGapOverride ?? ResolveOwnerForm()?.LabelGap ?? DefaultHorizontalLabelGap;
        set
        {
            float clamped = Math.Max(0f, value);
            if (_labelGapOverride.HasValue && MathHelper.Approximately(_labelGapOverride.Value, clamped))
                return;

            _labelGapOverride = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Horizontal text alignment for <see cref="Label"/>. Inherits from the owning <see cref="MacForm"/>
    /// when explicitly configured there; otherwise defaults to <see cref="MacTextAlignment.End"/> in
    /// <see cref="MacFormLayoutMode.Horizontal"/> mode and <see cref="MacTextAlignment.Start"/> in
    /// <see cref="MacFormLayoutMode.Vertical"/> mode.
    /// </summary>
    public MacTextAlignment LabelAlignment
    {
        get
        {
            if (_labelAlignmentOverride.HasValue)
                return _labelAlignmentOverride.Value;

            MacForm? owner = ResolveOwnerForm();
            if (owner != null && owner.HasExplicitLabelAlignment)
                return owner.LabelAlignment;

            return LayoutMode == MacFormLayoutMode.Horizontal
                ? MacTextAlignment.End
                : MacTextAlignment.Start;
        }
        set
        {
            if (_labelAlignmentOverride.HasValue && _labelAlignmentOverride.Value == value)
                return;

            _labelAlignmentOverride = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional initial value restored onto supported built-in <see cref="Input"/> controls when
    /// <see cref="Reset"/> is called (for example, a <see cref="string"/> for <see cref="MacTextField"/>,
    /// a <see cref="bool"/> for <see cref="MacCheckBox"/> / <see cref="MacSwitch"/>, or a numeric value
    /// for <see cref="MacNumericUpDown"/> / <see cref="MacSlider"/>).
    /// </summary>
    public object? InitialValue
    {
        get => _initialValue;
        set
        {
            _initialValue = value;
            _hasInitialValue = true;
        }
    }

    /// <summary>
    /// Optional custom reset callback invoked by <see cref="Reset"/> to restore <see cref="Input"/>
    /// or associated state.
    /// </summary>
    public Action? OnReset { get; set; }

    /// <inheritdoc />
    public MacValidationResult ValidationState
    {
        get => _validationState;
        set => ApplyValidationState(value ?? MacValidationResult.Success, syncBorderToInput: true);
    }

    /// <summary>
    /// Indicates whether <see cref="ValidationState"/> is currently valid.
    /// </summary>
    public bool IsValid => _validationState.IsValid;

    /// <summary>
    /// Indicates whether <see cref="ValidationState"/> currently represents a validation error.
    /// </summary>
    public bool HasError => !_validationState.IsValid;

    /// <inheritdoc />
    public MacValidationResult Validate()
    {
        MacValidationResult result = EvaluateSynchronous(out bool fromExternalControlValidation);
        ApplyValidationState(result, syncBorderToInput: !fromExternalControlValidation);
        return _validationState;
    }

    /// <summary>
    /// Executes synchronous validation rules followed by <see cref="AsyncValidator"/> (when configured),
    /// updates <see cref="ValidationState"/>, and returns the resulting outcome.
    /// </summary>
    public async Task<MacValidationResult> ValidateAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        MacValidationResult syncResult = EvaluateSynchronous(out bool fromExternalControlValidation);
        if (!syncResult.IsValid)
        {
            ApplyValidationState(syncResult, syncBorderToInput: !fromExternalControlValidation);
            return _validationState;
        }

        Func<CancellationToken, Task<MacValidationResult>>? asyncValidator = AsyncValidator;
        if (asyncValidator == null)
        {
            ApplyValidationState(syncResult, syncBorderToInput: !fromExternalControlValidation);
            return _validationState;
        }

        ct.ThrowIfCancellationRequested();
        Task<MacValidationResult>? task = asyncValidator(ct);
        MacValidationResult asyncResult = (task != null ? await task : null) ?? MacValidationResult.Success;
        ct.ThrowIfCancellationRequested();

        MacValidationResult combined = SelectMoreSevere(syncResult, asyncResult);
        ApplyValidationState(combined, syncBorderToInput: true);
        return _validationState;
    }

    /// <summary>
    /// Resets <see cref="ValidationState"/> back to <see cref="MacValidationResult.Success"/> and clears
    /// any mirrored error state on the wrapped <see cref="Input"/>.
    /// </summary>
    public void ClearValidation()
    {
        if (!_syncingInputValidation)
        {
            _syncingInputValidation = true;
            try
            {
                if (_input is IMacValidatable validatable)
                    validatable.ValidationState = MacValidationResult.Success;

                ClearBuiltInControlValidation(_input);
            }
            finally
            {
                _syncingInputValidation = false;
            }
        }

        _lastSyncedBorderValidation = null;
        ApplyValidationState(MacValidationResult.Success, syncBorderToInput: false);
    }

    /// <summary>
    /// Restores <see cref="Input"/> to <see cref="InitialValue"/> (when configured), invokes
    /// <see cref="OnReset"/> (when configured), and clears all validation errors and mirrored
    /// error borders via <see cref="ClearValidation"/>.
    /// </summary>
    public void Reset()
    {
        _suppressInputChanged = true;
        try
        {
            if (_hasInitialValue)
                ApplyInitialValue(_input, _initialValue);

            OnReset?.Invoke();
        }
        finally
        {
            _suppressInputChanged = false;
        }

        ClearValidation();
    }

    internal void SetOwnerForm(MacForm? owner)
    {
        if (ReferenceEquals(_ownerForm, owner))
            return;

        _ownerForm = owner;
        InvalidateMeasure();
        InvalidateVisual();
    }

    internal void NotifyFormLayoutChanged()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    private MacForm? ResolveOwnerForm() => _ownerForm ?? (Parent as MacForm);

    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        HookInputNotifications(_input);
    }

    protected override void OnDetachedFromVisualTree()
    {
        UnhookInputNotifications();
        base.OnDetachedFromVisualTree();
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_label))
            return _label;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Form Field";
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacSize inner = availableSize.Deflate(Padding);
        float innerW = inner.Width;

        if (LayoutMode == MacFormLayoutMode.Horizontal)
        {
            float configuredLabelW = LabelWidth;
            float configuredGap = LabelGap;
            float effectiveLabelW = float.IsInfinity(innerW)
                ? configuredLabelW
                : Math.Min(configuredLabelW, Math.Max(0f, innerW));
            float effectiveGap = effectiveLabelW > 0f
                ? (float.IsInfinity(innerW)
                    ? configuredGap
                    : Math.Min(configuredGap, Math.Max(0f, innerW - effectiveLabelW)))
                : 0f;
            float inputAvailW = float.IsInfinity(innerW)
                ? float.PositiveInfinity
                : Math.Max(0f, innerW - effectiveLabelW - effectiveGap);

            float labelH = 0f;
            if (HasLabelRow())
            {
                MacTextStyle labelStyle = BuildLabelStyle(theme, LabelAlignment);
                labelH = Math.Max(16f, labelStyle.LineHeight);
            }

            float inputW = 0f;
            float inputH = 0f;
            if (_input.IsVisible)
            {
                MacSize inputSize = _input.Measure(new MacSize(inputAvailW, float.PositiveInfinity));
                inputW = inputSize.Width;
                inputH = inputSize.Height;
            }

            float rowH = Math.Max(labelH, inputH);
            float totalHorizontalH = rowH;
            float footerW = 0f;

            if (TryGetFooterContent(out string horizontalFooterText, out bool horizontalIsValidation))
            {
                MacTextStyle footerStyle = BuildFooterStyle(theme, horizontalIsValidation);
                float dotReserve = horizontalIsValidation ? StatusDotRadius * 2f + StatusDotTextGap : 0f;
                float textAvailW = float.IsInfinity(inputAvailW)
                    ? float.PositiveInfinity
                    : Math.Max(0f, inputAvailW - dotReserve);
                MacSize footerSize = MacTextMetrics.Measure(horizontalFooterText, footerStyle, textAvailW);
                footerW = footerSize.Width + dotReserve;
                totalHorizontalH += _messageSpacing + Math.Max(14f, footerSize.Height);
            }

            float rightColW = Math.Max(inputW, footerW);
            float contentW = effectiveLabelW + effectiveGap + rightColW;
            float desiredHorizontalW = float.IsInfinity(availableSize.Width)
                ? contentW + Padding.Horizontal
                : Math.Max(contentW + Padding.Horizontal, availableSize.Width);

            return new MacSize(desiredHorizontalW, totalHorizontalH + Padding.Vertical);
        }

        float maxW = 0f;
        float totalH = 0f;

        if (HasLabelRow())
        {
            MacTextStyle labelStyle = BuildLabelStyle(theme, LabelAlignment);
            float labelW = MeasureLabelRowWidth(labelStyle);
            float labelH = Math.Max(16f, labelStyle.LineHeight);
            if (labelW > maxW) maxW = labelW;
            totalH += labelH + _labelSpacing;
        }

        if (_input.IsVisible)
        {
            MacSize inputSize = _input.Measure(new MacSize(innerW, float.PositiveInfinity));
            if (inputSize.Width > maxW) maxW = inputSize.Width;
            totalH += inputSize.Height;
        }

        if (TryGetFooterContent(out string footerText, out bool isValidationMessage))
        {
            MacTextStyle footerStyle = BuildFooterStyle(theme, isValidationMessage);
            float textAvailW = float.IsInfinity(innerW)
                ? float.PositiveInfinity
                : Math.Max(0f, innerW - (isValidationMessage ? StatusDotRadius * 2f + StatusDotTextGap : 0f));
            MacSize footerSize = MacTextMetrics.Measure(footerText, footerStyle, textAvailW);
            float footerW = footerSize.Width + (isValidationMessage ? StatusDotRadius * 2f + StatusDotTextGap : 0f);
            if (footerW > maxW) maxW = footerW;
            totalH += _messageSpacing + Math.Max(14f, footerSize.Height);
        }

        float desiredW = float.IsInfinity(availableSize.Width)
            ? maxW + Padding.Horizontal
            : Math.Max(maxW + Padding.Horizontal, availableSize.Width);

        return new MacSize(desiredW, totalH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = bounds.Deflate(Padding);

        if (LayoutMode == MacFormLayoutMode.Horizontal)
        {
            float configuredLabelW = LabelWidth;
            float configuredGap = LabelGap;
            float effectiveLabelW = Math.Min(configuredLabelW, Math.Max(0f, inner.Width));
            float effectiveGap = effectiveLabelW > 0f
                ? Math.Min(configuredGap, Math.Max(0f, inner.Width - effectiveLabelW))
                : 0f;
            float inputColX = inner.X + effectiveLabelW + effectiveGap;
            float inputColW = Math.Max(0f, inner.Width - effectiveLabelW - effectiveGap);

            float labelH = 0f;
            if (HasLabelRow())
            {
                MacTextStyle labelStyle = BuildLabelStyle(theme, LabelAlignment);
                labelH = Math.Max(16f, labelStyle.LineHeight);
            }

            float inputH = _input.IsVisible ? _input.DesiredSize.Height : 0f;
            float rowH = Math.Max(labelH, inputH);

            if (HasLabelRow() && effectiveLabelW > 0f)
            {
                float labelOffsetY = inputH > 44f
                    ? Math.Min(Math.Max(0f, (rowH - labelH) * 0.5f), 8f)
                    : Math.Max(0f, (rowH - labelH) * 0.5f);
                _labelRect = new MacRect(inner.X, inner.Y + labelOffsetY, effectiveLabelW, labelH);
            }
            else
            {
                _labelRect = MacRect.Empty;
            }

            if (_input.IsVisible)
            {
                float inputOffsetY = Math.Max(0f, (rowH - inputH) * 0.5f);
                _input.Arrange(new MacRect(inputColX, inner.Y + inputOffsetY, inputColW, inputH));
            }

            if (TryGetFooterContent(out string horizontalFooterText, out bool horizontalIsValidation))
            {
                float footerY = inner.Y + rowH + _messageSpacing;
                MacTextStyle footerStyle = BuildFooterStyle(theme, horizontalIsValidation);
                float dotReserve = horizontalIsValidation ? StatusDotRadius * 2f + StatusDotTextGap : 0f;
                float textAvailW = Math.Max(0f, inputColW - dotReserve);
                MacSize footerSize = MacTextMetrics.Measure(horizontalFooterText, footerStyle, textAvailW);
                float footerH = Math.Max(14f, footerSize.Height);
                _footerRect = new MacRect(inputColX, footerY, inputColW, footerH);
            }
            else
            {
                _footerRect = MacRect.Empty;
            }

            return;
        }

        float cursorY = inner.Y;

        if (HasLabelRow())
        {
            MacTextStyle labelStyle = BuildLabelStyle(theme, LabelAlignment);
            float labelH = Math.Max(16f, labelStyle.LineHeight);
            _labelRect = new MacRect(inner.X, cursorY, inner.Width, labelH);
            cursorY += labelH + _labelSpacing;
        }
        else
        {
            _labelRect = MacRect.Empty;
        }

        if (_input.IsVisible)
        {
            float inputH = _input.DesiredSize.Height;
            _input.Arrange(new MacRect(inner.X, cursorY, inner.Width, inputH));
            cursorY += inputH;
        }

        if (TryGetFooterContent(out string footerText, out bool isValidationMessage))
        {
            cursorY += _messageSpacing;
            MacTextStyle footerStyle = BuildFooterStyle(theme, isValidationMessage);
            float textAvailW = Math.Max(0f, inner.Width - (isValidationMessage ? StatusDotRadius * 2f + StatusDotTextGap : 0f));
            MacSize footerSize = MacTextMetrics.Measure(footerText, footerStyle, textAvailW);
            float footerH = Math.Max(14f, footerSize.Height);
            _footerRect = new MacRect(inner.X, cursorY, inner.Width, footerH);
        }
        else
        {
            _footerRect = MacRect.Empty;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;

        if (HasLabelRow() && !_labelRect.IsEmpty)
        {
            MacTextAlignment alignment = LabelAlignment;
            MacTextStyle labelStyle = BuildLabelStyle(theme, alignment);
            bool hasLabelText = !string.IsNullOrEmpty(_label);

            if (!_isRequired)
            {
                if (hasLabelText)
                    canvas.DrawText(_label, _labelRect, labelStyle);
            }
            else
            {
                MacTextStyle asteriskStyle = labelStyle with
                {
                    Color = ApplyElementOpacity(MacInputHelpers.ResolveValidationErrorColor(theme)),
                    Weight = MacFontWeight.SemiBold,
                    Alignment = alignment,
                    Trimming = MacTextTrimming.None
                };

                if (!hasLabelText)
                {
                    canvas.DrawText("*", _labelRect, asteriskStyle);
                }
                else
                {
                    float starW = Math.Max(7f, Math.Min(10f, MacTextMetrics.MeasureSingleLineWidth("*", asteriskStyle) + 1f));
                    float labelTextWidth = MacTextMetrics.MeasureSingleLineWidth(_label, labelStyle);
                    float maxLabelW = Math.Max(0f, _labelRect.Width - RequiredAsteriskGap - starW);

                    if (alignment == MacTextAlignment.End)
                    {
                        float starX = Math.Max(_labelRect.X, _labelRect.Right - starW);
                        float labelAvailW = Math.Max(0f, starX - RequiredAsteriskGap - _labelRect.X);
                        if (labelAvailW > 0f)
                        {
                            canvas.DrawText(
                                _label,
                                new MacRect(_labelRect.X, _labelRect.Y, labelAvailW, _labelRect.Height),
                                labelStyle with { Alignment = MacTextAlignment.End });
                        }

                        canvas.DrawText(
                            "*",
                            new MacRect(starX, _labelRect.Y, Math.Max(0f, _labelRect.Right - starX), _labelRect.Height),
                            asteriskStyle with { Alignment = MacTextAlignment.End });
                    }
                    else if (alignment == MacTextAlignment.Center)
                    {
                        float clampedLabelW = Math.Min(labelTextWidth, maxLabelW);
                        float groupW = Math.Min(_labelRect.Width, clampedLabelW + RequiredAsteriskGap + starW);
                        float groupX = _labelRect.X + Math.Max(0f, (_labelRect.Width - groupW) * 0.5f);
                        float drawW = labelTextWidth <= maxLabelW
                            ? Math.Min(clampedLabelW + 2f, Math.Max(0f, _labelRect.Right - groupX - starW))
                            : maxLabelW;
                        if (drawW > 0f)
                        {
                            canvas.DrawText(
                                _label,
                                new MacRect(groupX, _labelRect.Y, drawW, _labelRect.Height),
                                labelStyle with { Alignment = MacTextAlignment.Start });
                        }

                        float starX = Math.Max(_labelRect.X, Math.Min(_labelRect.Right - starW, groupX + clampedLabelW + RequiredAsteriskGap));
                        canvas.DrawText(
                            "*",
                            new MacRect(starX, _labelRect.Y, Math.Max(0f, _labelRect.Right - starX), _labelRect.Height),
                            asteriskStyle with { Alignment = MacTextAlignment.Start });
                    }
                    else
                    {
                        float clampedLabelW = Math.Min(labelTextWidth, maxLabelW);
                        float drawW = labelTextWidth <= maxLabelW
                            ? Math.Min(labelTextWidth + 2f, Math.Max(0f, _labelRect.Width - starW))
                            : maxLabelW;
                        if (drawW > 0f)
                        {
                            canvas.DrawText(
                                _label,
                                new MacRect(_labelRect.X, _labelRect.Y, drawW, _labelRect.Height),
                                labelStyle with { Alignment = MacTextAlignment.Start });
                        }

                        float starX = Math.Max(_labelRect.X, Math.Min(_labelRect.Right - starW, _labelRect.X + clampedLabelW + RequiredAsteriskGap));
                        canvas.DrawText(
                            "*",
                            new MacRect(starX, _labelRect.Y, Math.Max(0f, _labelRect.Right - starX), _labelRect.Height),
                            asteriskStyle with { Alignment = MacTextAlignment.Start });
                    }
                }
            }
        }

        if (!_footerRect.IsEmpty && TryGetFooterContent(out string footerText, out bool isValidationMessage))
        {
            MacTextStyle footerStyle = BuildFooterStyle(theme, isValidationMessage);
            if (isValidationMessage)
            {
                MacColor statusColor = ResolveValidationSeverityColor(theme, _validationState);
                float dotCx = _footerRect.X + StatusDotRadius + 1f;
                float dotCy = _footerRect.Y + Math.Min(_footerRect.Height * 0.5f, 7f);
                canvas.DrawEllipse(
                    new MacRect(dotCx - StatusDotRadius, dotCy - StatusDotRadius, StatusDotRadius * 2f, StatusDotRadius * 2f),
                    new MacSolidBrush(ApplyElementOpacity(statusColor)));

                float textOffset = StatusDotRadius * 2f + StatusDotTextGap;
                MacRect textRect = new(
                    _footerRect.X + textOffset,
                    _footerRect.Y,
                    Math.Max(0f, _footerRect.Width - textOffset),
                    _footerRect.Height);
                canvas.DrawText(footerText, textRect, footerStyle);
            }
            else
            {
                canvas.DrawText(footerText, _footerRect, footerStyle);
            }
        }
    }

    private MacValidationResult EvaluateSynchronous(out bool fromExternalControlValidation)
    {
        fromExternalControlValidation = false;
        MacValidationResult? worst = null;

        if (Validator != null)
        {
            MacValidationResult custom = Validator() ?? MacValidationResult.Success;
            worst = SelectMoreSevere(worst, custom);
            if (!worst.IsValid)
                return worst;
        }

        if (_isRequired && IsInputEmpty(_input))
        {
            string message = !string.IsNullOrWhiteSpace(_requiredErrorMessage)
                ? _requiredErrorMessage!
                : ResolveDefaultRequiredMessage();
            return MacValidationResult.Error(message);
        }

        if (_input is IMacValidatable validatable)
        {
            if (_lastSyncedBorderValidation != null &&
                (ReferenceEquals(validatable.ValidationState, _lastSyncedBorderValidation) ||
                 Equals(validatable.ValidationState, _lastSyncedBorderValidation)))
            {
                _syncingInputValidation = true;
                try
                {
                    validatable.ValidationState = MacValidationResult.Success;
                }
                finally
                {
                    _syncingInputValidation = false;
                }

                _lastSyncedBorderValidation = null;
            }

            MacValidationResult inputResult = validatable.Validate() ?? MacValidationResult.Success;
            worst = SelectMoreSevere(worst, inputResult);
            if (!worst.IsValid)
            {
                fromExternalControlValidation = true;
                return worst;
            }
        }
        else if (Validator == null && AsyncValidator == null &&
                 TryReadExternalControlValidation(_input, out MacValidationResult? externalValidation) &&
                 externalValidation != null)
        {
            fromExternalControlValidation = true;
            worst = SelectMoreSevere(worst, externalValidation);
        }

        return worst ?? MacValidationResult.Success;
    }

    private void ApplyValidationState(MacValidationResult next, bool syncBorderToInput)
    {
        MacValidationResult normalized = next ?? MacValidationResult.Success;
        if (syncBorderToInput)
            SyncBorderValidationToControl(_input, normalized);

        if (Equals(_validationState, normalized))
            return;

        _validationState = normalized;
        InvalidateMeasure();
        InvalidateVisual();
        ValidationStateChanged?.Invoke(_validationState);
    }

    private void SyncBorderValidationToControl(MacElement input, MacValidationResult state)
    {
        if (_syncingInputValidation)
            return;

        // If the input already displays an external validation caption (not placed by MacFormField), leave it intact.
        if (TryReadExternalControlValidation(input, out MacValidationResult? existing) &&
            existing != null &&
            !existing.IsValid &&
            !string.IsNullOrWhiteSpace(existing.Message))
        {
            return;
        }

        MacValidationResult borderOnly = state.IsValid
            ? MacValidationResult.Success
            : (_lastSyncedBorderValidation != null &&
               !_lastSyncedBorderValidation.IsValid &&
               _lastSyncedBorderValidation.Severity == state.Severity &&
               _lastSyncedBorderValidation.Message == null
                ? _lastSyncedBorderValidation
                : new MacValidationResult(false, state.Severity, Message: null));

        _lastSyncedBorderValidation = state.IsValid ? null : borderOnly;

        if (input is IMacValidatable validatable)
        {
            if (state.IsValid &&
                validatable.ValidationState.IsValid &&
                validatable.ValidationState.Severity == MacValidationSeverity.None)
            {
                return;
            }

            _syncingInputValidation = true;
            try
            {
                validatable.ValidationState = borderOnly;
            }
            finally
            {
                _syncingInputValidation = false;
            }
        }
    }

    private bool TryReadExternalControlValidation(MacElement input, out MacValidationResult? result)
    {
        result = input switch
        {
            MacTextField tf => tf.Validation,
            MacTextArea ta => ta.Validation,
            MacNumericUpDown num => num.Validation,
            MacOtpInput otp => otp.Validation,
            IMacValidatable validatable => validatable.ValidationState,
            _ => null
        };

        if (result == null)
            return false;

        if (_lastSyncedBorderValidation != null &&
            (ReferenceEquals(result, _lastSyncedBorderValidation) || Equals(result, _lastSyncedBorderValidation)))
        {
            return false;
        }

        return true;
    }

    private static void ClearBuiltInControlValidation(MacElement input)
    {
        if (input is MacTextField tf)
            tf.Validation = null;
        else if (input is MacTextArea ta)
            ta.Validation = null;
        else if (input is MacNumericUpDown num)
            num.Validation = null;
        else if (input is MacOtpInput otp)
            otp.Validation = null;
    }

    private bool InputRendersOwnValidationCaption()
    {
        if (_validationState.IsValid || string.IsNullOrWhiteSpace(_validationState.Message))
            return false;

        MacValidationResult? controlValidation = _input switch
        {
            MacTextField tf => tf.Validation,
            MacTextArea ta => ta.Validation,
            MacNumericUpDown num => num.Validation,
            MacOtpInput otp => otp.Validation,
            _ => null
        };

        return controlValidation != null &&
               !controlValidation.IsValid &&
               !string.IsNullOrWhiteSpace(controlValidation.Message);
    }

    private void HookInputNotifications(MacElement input)
    {
        if (_isInputHooked)
            return;

        Action? unhook = null;

        if (input is MacTextField tf)
        {
            Action<string> handler = _ => NotifyInputChanged();
            Action<string> submittedHandler = _ => NotifyInputSubmitted();
            tf.TextChanged += handler;
            tf.Submitted += submittedHandler;
            unhook += () =>
            {
                tf.TextChanged -= handler;
                tf.Submitted -= submittedHandler;
            };
        }
        else if (input is MacTextArea ta)
        {
            Action<string> handler = _ => NotifyInputChanged();
            ta.TextChanged += handler;
            unhook += () => ta.TextChanged -= handler;
        }
        else if (input is MacCodeEditor ce)
        {
            Action<string> handler = _ => NotifyInputChanged();
            ce.TextChanged += handler;
            unhook += () => ce.TextChanged -= handler;
        }
        else if (input is MacNumericUpDown num)
        {
            Action<double> handler = _ => NotifyInputChanged();
            num.ValueChanged += handler;
            unhook += () => num.ValueChanged -= handler;
        }
        else if (input is MacOtpInput otp)
        {
            Action<string> handler = _ => NotifyInputChanged();
            otp.CodeChanged += handler;
            unhook += () => otp.CodeChanged -= handler;
        }
        else if (input is MacCheckBox cb)
        {
            Action<bool> handler = _ => NotifyInputChanged();
            cb.CheckedChanged += handler;
            unhook += () => cb.CheckedChanged -= handler;
        }
        else if (input is MacSwitch sw)
        {
            Action<bool> handler = _ => NotifyInputChanged();
            sw.Toggled += handler;
            unhook += () => sw.Toggled -= handler;
        }
        else if (input is MacRadioButton rb)
        {
            Action<bool> handler = _ => NotifyInputChanged();
            rb.SelectedChanged += handler;
            unhook += () => rb.SelectedChanged -= handler;
        }
        else if (input is MacSlider sl)
        {
            Action<double> handler = _ => NotifyInputChanged();
            sl.ValueChanged += handler;
            unhook += () => sl.ValueChanged -= handler;
        }
        else if (input is MacRangeSlider rs)
        {
            Action<double, double> handler = (_, _) => NotifyInputChanged();
            rs.RangeChanged += handler;
            unhook += () => rs.RangeChanged -= handler;
        }
        else if (input is MacRatingIndicator ri)
        {
            Action<double> handler = _ => NotifyInputChanged();
            ri.ValueChanged += handler;
            unhook += () => ri.ValueChanged -= handler;
        }
        else if (input is MacSegmentedControl sc)
        {
            Action<int> handler = _ => NotifyInputChanged();
            sc.SelectedIndexChanged += handler;
            unhook += () => sc.SelectedIndexChanged -= handler;
        }
        else if (input is MacPopUpButton pop)
        {
            Action<MacSelectOption?> handler = _ => NotifyInputChanged();
            pop.SelectionChanged += handler;
            unhook += () => pop.SelectionChanged -= handler;
        }
        else if (input is MacEditableComboBox ecb)
        {
            Action<string> textHandler = _ => NotifyInputChanged();
            Action<MacSelectOption?> selectionHandler = _ => NotifyInputChanged();
            Action<string> submittedHandler = _ => NotifyInputSubmitted();
            ecb.TextChanged += textHandler;
            ecb.SelectionChanged += selectionHandler;
            ecb.Submitted += submittedHandler;
            unhook += () =>
            {
                ecb.TextChanged -= textHandler;
                ecb.SelectionChanged -= selectionHandler;
                ecb.Submitted -= submittedHandler;
            };
        }
        else if (input is MacAutoCompleteBox acb)
        {
            Action<string> textHandler = _ => NotifyInputChanged();
            Action<string> itemHandler = _ => NotifyInputChanged();
            acb.TextChanged += textHandler;
            acb.ItemSelected += itemHandler;
            unhook += () =>
            {
                acb.TextChanged -= textHandler;
                acb.ItemSelected -= itemHandler;
            };
        }
        else if (input is MacMultiSelect ms)
        {
            Action<IReadOnlyList<string>> handler = _ => NotifyInputChanged();
            ms.SelectionChanged += handler;
            unhook += () => ms.SelectionChanged -= handler;
        }
        else if (input is MacTagInput ti)
        {
            Action<IReadOnlyList<string>> tagsHandler = _ => NotifyInputChanged();
            Action<string> inputHandler = _ => NotifyInputChanged();
            ti.TagsChanged += tagsHandler;
            ti.InputTextChanged += inputHandler;
            unhook += () =>
            {
                ti.TagsChanged -= tagsHandler;
                ti.InputTextChanged -= inputHandler;
            };
        }
        else if (input is MacCascader cas)
        {
            Action<IReadOnlyList<MacCascaderNode>> handler = _ => NotifyInputChanged();
            cas.SelectionChanged += handler;
            unhook += () => cas.SelectionChanged -= handler;
        }
        else if (input is MacTreeSelect ts)
        {
            Action<MacTreeNode?> handler = _ => NotifyInputChanged();
            ts.SelectionChanged += handler;
            unhook += () => ts.SelectionChanged -= handler;
        }
        else if (input is MacCheckBoxList cbl)
        {
            Action<IReadOnlyList<string>> handler = _ => NotifyInputChanged();
            cbl.CheckedChanged += handler;
            unhook += () => cbl.CheckedChanged -= handler;
        }
        else if (input is MacDatePicker dp)
        {
            Action<DateTime> handler = _ => NotifyInputChanged();
            dp.SelectedDateChanged += handler;
            unhook += () => dp.SelectedDateChanged -= handler;
        }
        else if (input is MacDateRangePicker drp)
        {
            Action<DateTime?, DateTime?> handler = (_, _) => NotifyInputChanged();
            drp.RangeChanged += handler;
            unhook += () => drp.RangeChanged -= handler;
        }
        else if (input is MacTimePicker tp)
        {
            Action<TimeSpan> handler = _ => NotifyInputChanged();
            tp.SelectedTimeChanged += handler;
            unhook += () => tp.SelectedTimeChanged -= handler;
        }
        else if (input is MacColorWell cw)
        {
            Action<MacColor> handler = _ => NotifyInputChanged();
            cw.ColorChanged += handler;
            unhook += () => cw.ColorChanged -= handler;
        }
        else if (input is MacToggleButton tb)
        {
            Action<bool> handler = _ => NotifyInputChanged();
            tb.CheckedChanged += handler;
            unhook += () => tb.CheckedChanged -= handler;
        }
        else if (input is MacFileUploadDragger fud)
        {
            Action<IReadOnlyList<string>> handler = _ => NotifyInputChanged();
            fud.FilesChanged += handler;
            unhook += () => fud.FilesChanged -= handler;
        }
        else if (input is MacTransfer tr)
        {
            Action<IReadOnlyList<MacSelectOption>, IReadOnlyList<MacSelectOption>> handler = (_, _) => NotifyInputChanged();
            tr.Transferred += handler;
            unhook += () => tr.Transferred -= handler;
        }

        if (input is IMacValidatable validatable)
        {
            validatable.ValidationStateChanged += OnWrappedValidatableChanged;
            unhook += () => validatable.ValidationStateChanged -= OnWrappedValidatableChanged;
        }

        _unhookInputNotifications = unhook;
        _isInputHooked = true;
    }

    private void UnhookInputNotifications()
    {
        if (!_isInputHooked)
            return;

        _isInputHooked = false;
        Action? unhook = _unhookInputNotifications;
        _unhookInputNotifications = null;
        unhook?.Invoke();
    }

    private void OnWrappedValidatableChanged(MacValidationResult result)
    {
        if (_syncingInputValidation)
            return;

        _lastSyncedBorderValidation = null;
        ApplyValidationState(result ?? MacValidationResult.Success, syncBorderToInput: false);
    }

    private void NotifyInputChanged()
    {
        if (_suppressInputChanged)
            return;

        InputChanged?.Invoke();
    }

    private void NotifyInputSubmitted()
    {
        if (_suppressInputChanged)
            return;

        InputSubmitted?.Invoke();
    }

    private bool HasLabelRow() => !string.IsNullOrEmpty(_label) || _isRequired;

    private bool TryGetFooterContent(out string text, out bool isValidationMessage)
    {
        bool hasValidationText =
            (!_validationState.IsValid || _validationState.Severity != MacValidationSeverity.None) &&
            !string.IsNullOrWhiteSpace(_validationState.Message) &&
            !InputRendersOwnValidationCaption();

        if (hasValidationText)
        {
            text = _validationState.Message!;
            isValidationMessage = true;
            return true;
        }

        if (!string.IsNullOrWhiteSpace(_hint))
        {
            text = _hint!;
            isValidationMessage = false;
            return true;
        }

        text = string.Empty;
        isValidationMessage = false;
        return false;
    }

    private MacTextStyle BuildLabelStyle(MacTheme theme, MacTextAlignment alignment) =>
        theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            ApplyElementOpacity(theme.LabelColor),
            alignment) with
        {
            FontSize = 12f,
            LineHeight = 16f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = Primitives.MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private MacTextStyle BuildFooterStyle(MacTheme theme, bool isValidationMessage)
    {
        MacColor color = isValidationMessage
            ? ResolveValidationSeverityColor(theme, _validationState)
            : theme.SecondaryLabelColor;

        return theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(color),
            MacTextAlignment.Start) with
        {
            FontSize = 11f,
            LineHeight = 14f,
            Weight = isValidationMessage ? MacFontWeight.Medium : MacFontWeight.Regular,
            VerticalAlignment = Primitives.MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };
    }

    private float MeasureLabelRowWidth(MacTextStyle labelStyle)
    {
        float w = string.IsNullOrEmpty(_label) ? 0f : MacTextMetrics.MeasureSingleLineWidth(_label, labelStyle);
        if (_isRequired)
            w += (w > 0f ? RequiredAsteriskGap : 0f) + 8f;
        return w;
    }

    private string ResolveDefaultRequiredMessage()
    {
        if (!string.IsNullOrWhiteSpace(_label))
        {
            return MacLocalization.Current.IsChinese
                ? _label + "为必填项。"
                : _label + " is required.";
        }

        return MacLocalization.Current.Pick("此项为必填项。", "This field is required.");
    }

    private static MacColor ResolveValidationSeverityColor(MacTheme theme, MacValidationResult result)
    {
        if (!result.IsValid || result.Severity == MacValidationSeverity.Error)
            return MacInputHelpers.ResolveValidationErrorColor(theme);

        return result.Severity switch
        {
            MacValidationSeverity.Warning => MacSystemColors.SystemOrange.Resolve(theme.IsDark),
            MacValidationSeverity.Info => theme.AccentColor,
            _ => theme.SecondaryLabelColor
        };
    }

    private static bool IsInputEmpty(MacElement input) =>
        input switch
        {
            MacTextField tf => string.IsNullOrWhiteSpace(tf.Text),
            MacTextArea ta => string.IsNullOrWhiteSpace(ta.Text),
            MacCodeEditor ce => string.IsNullOrWhiteSpace(ce.Text),
            MacAutoCompleteBox acb => string.IsNullOrWhiteSpace(acb.Text),
            MacEditableComboBox ecb => string.IsNullOrWhiteSpace(ecb.Text) && ecb.SelectedIndex < 0,
            MacOtpInput otp => !otp.IsComplete,
            MacPopUpButton pop => pop.SelectedIndex < 0,
            MacSegmentedControl sc => sc.SelectedIndex < 0,
            MacMultiSelect ms => ms.SelectedValues.Count == 0,
            MacTagInput ti => ti.Tags.Count == 0,
            MacCascader cas => cas.SelectedPath.Count == 0,
            MacTreeSelect ts => ts.SelectedNode == null,
            MacCheckBoxList cbl => cbl.CheckedValues.Count == 0,
            MacDateRangePicker drp => !drp.StartDate.HasValue || !drp.EndDate.HasValue,
            MacFileUploadDragger fud => fud.Files.Count == 0,
            MacTransfer tr => tr.TargetItems.Count == 0,
            MacRatingIndicator ri => ri.Value <= 0d,
            MacCheckBox cb => !cb.IsChecked,
            MacSwitch sw => !sw.IsOn,
            MacRadioButton rb => !rb.IsSelected,
            MacToggleButton tb => !tb.IsChecked,
            MacTimePicker => false,
            MacRangeSlider => false,
            _ => false
        };

    private static void ApplyInitialValue(MacElement input, object? value)
    {
        switch (input)
        {
            case MacTextField tf:
                tf.Text = ConvertToString(value);
                break;

            case MacTextArea ta:
                ta.Text = ConvertToString(value);
                break;

            case MacCodeEditor ce:
                ce.Text = ConvertToString(value);
                break;

            case MacAutoCompleteBox acb:
                acb.Text = ConvertToString(value);
                break;

            case MacEditableComboBox ecb:
                if (value == null)
                {
                    ecb.SelectedIndex = -1;
                    ecb.Text = string.Empty;
                }
                else if (value is string comboText)
                {
                    ecb.Text = comboText;
                }
                else if (TryConvertToInt(value, out int comboIndex))
                {
                    ecb.SelectedIndex = comboIndex;
                }
                else
                {
                    ecb.Text = ConvertToString(value);
                }
                break;

            case MacOtpInput otp:
                if (value == null)
                {
                    otp.Clear();
                }
                else
                {
                    string code = ConvertToString(value);
                    if (code.Length == 0)
                        otp.Clear();
                    else
                        otp.Code = code;
                }
                break;

            case MacNumericUpDown num:
                if (TryConvertToDouble(value, out double numValue))
                    num.Value = numValue;
                else if (value == null)
                    num.Value = num.Minimum;
                break;

            case MacSlider sl:
                if (TryConvertToDouble(value, out double sliderValue))
                    sl.Value = sliderValue;
                else if (value == null)
                    sl.Value = sl.Minimum;
                break;

            case MacRangeSlider rs:
                if (value is ValueTuple<double, double> rangePair)
                    rs.SetRange(rangePair.Item1, rangePair.Item2);
                else if (value == null)
                    rs.SetRange(rs.Minimum, rs.Maximum);
                break;

            case MacRatingIndicator ri:
                if (TryConvertToDouble(value, out double ratingValue))
                    ri.Value = ratingValue;
                else if (value == null)
                    ri.Value = 0d;
                break;

            case MacCheckBox cb:
                cb.IsChecked = ConvertToBool(value);
                break;

            case MacSwitch sw:
                sw.IsOn = ConvertToBool(value);
                break;

            case MacRadioButton rb:
                rb.IsSelected = ConvertToBool(value);
                break;

            case MacToggleButton tb:
                tb.IsChecked = ConvertToBool(value);
                break;

            case MacSegmentedControl sc:
                if (TryConvertToInt(value, out int segIndex))
                    sc.SelectedIndex = segIndex;
                else if (value == null)
                    sc.SelectedIndex = 0;
                break;

            case MacPopUpButton pop:
                if (value == null)
                    pop.SelectedIndex = -1;
                else if (value is string popValue)
                    pop.SelectedValue = popValue;
                else if (TryConvertToInt(value, out int popIndex))
                    pop.SelectedIndex = popIndex;
                break;

            case MacMultiSelect ms:
                ms.ClearSelection();
                if (value is IEnumerable<string> multiValues)
                {
                    foreach (string item in multiValues)
                    {
                        if (!ms.IsValueSelected(item))
                            ms.ToggleValue(item);
                    }
                }
                break;

            case MacTagInput ti:
                if (value == null)
                {
                    ti.ClearTags();
                    ti.InputText = string.Empty;
                }
                else if (value is IReadOnlyList<string> tagList)
                {
                    ti.Tags = tagList;
                    ti.InputText = string.Empty;
                }
                else if (value is IEnumerable<string> tagEnum)
                {
                    ti.Tags = new List<string>(tagEnum);
                    ti.InputText = string.Empty;
                }
                break;

            case MacCascader cas:
                if (value == null)
                    cas.ClearSelection();
                break;

            case MacTreeSelect ts:
                if (value is MacTreeNode node)
                    ts.SelectNode(node);
                else if (value == null)
                    ts.SelectNode(null);
                break;

            case MacCheckBoxList cbl:
                cbl.ClearAll();
                if (value is IEnumerable<string> checkedValues)
                {
                    foreach (string item in checkedValues)
                    {
                        if (!cbl.IsChecked(item))
                            cbl.ToggleItem(item);
                    }
                }
                break;

            case MacDatePicker dp:
                if (value is DateTime dt)
                    dp.SelectedDate = dt;
                break;

            case MacDateRangePicker drp:
                if (value == null)
                    drp.Clear();
                else if (value is ValueTuple<DateTime?, DateTime?> nullableRange)
                    drp.SetRange(nullableRange.Item1, nullableRange.Item2);
                else if (value is ValueTuple<DateTime, DateTime> concreteRange)
                    drp.SetRange(concreteRange.Item1, concreteRange.Item2);
                break;

            case MacTimePicker tp:
                if (value is TimeSpan time)
                    tp.SelectedTime = time;
                break;

            case MacColorWell cw:
                if (value is MacColor color)
                    cw.Color = color;
                break;

            case MacFileUploadDragger fud:
                if (value == null)
                    fud.ClearFiles();
                break;
        }
    }

    private static string ConvertToString(object? value) =>
        value switch
        {
            null => string.Empty,
            string s => s,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };

    private static bool ConvertToBool(object? value)
    {
        if (value == null)
            return false;
        if (value is bool b)
            return b;
        if (value is string s)
        {
            if (bool.TryParse(s, out bool parsed))
                return parsed;
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intParsed))
                return intParsed != 0;
            return false;
        }

        if (TryConvertToDouble(value, out double numeric))
            return Math.Abs(numeric) > double.Epsilon;

        return false;
    }

    private static bool TryConvertToDouble(object? value, out double result)
    {
        switch (value)
        {
            case double d:
                result = d;
                return true;
            case float f:
                result = f;
                return true;
            case int i:
                result = i;
                return true;
            case long l:
                result = l;
                return true;
            case decimal m:
                result = (double)m;
                return true;
            case short s:
                result = s;
                return true;
            case byte b:
                result = b;
                return true;
            case string str when double.TryParse(str, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double parsed):
                result = parsed;
                return true;
            default:
                result = 0d;
                return false;
        }
    }

    private static bool TryConvertToInt(object? value, out int result)
    {
        switch (value)
        {
            case int i:
                result = i;
                return true;
            case short s:
                result = s;
                return true;
            case byte b:
                result = b;
                return true;
            case long l when l >= int.MinValue && l <= int.MaxValue:
                result = (int)l;
                return true;
            case double d when !double.IsNaN(d) && !double.IsInfinity(d) && d >= int.MinValue && d <= int.MaxValue:
                result = (int)Math.Round(d);
                return true;
            case float f when !float.IsNaN(f) && !float.IsInfinity(f) && f >= int.MinValue && f <= int.MaxValue:
                result = (int)Math.Round(f);
                return true;
            case decimal m when m >= int.MinValue && m <= int.MaxValue:
                result = (int)Math.Round(m);
                return true;
            case string str when int.TryParse(str, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed):
                result = parsed;
                return true;
            default:
                result = 0;
                return false;
        }
    }

    internal static MacValidationResult SelectMoreSevere(MacValidationResult? current, MacValidationResult candidate)
    {
        if (current == null)
            return candidate;

        if (!candidate.IsValid && current.IsValid)
            return candidate;

        if (candidate.IsValid && !current.IsValid)
            return current;

        return candidate.Severity > current.Severity ? candidate : current;
    }
}

/// <summary>
/// Declarative form and validation coordinator supporting vertical and horizontal label layouts,
/// synchronous and asynchronous batch validation, dirty-state tracking, <see cref="MacKey.Enter"/>
/// form submission, state reset via <see cref="Reset"/>, submit-button gating, and automatic
/// focus + scroll-into-view on the first invalid field.
/// </summary>
public sealed class MacForm : MacElement
{
    private readonly List<MacFormField> _fields = new();
    private readonly Dictionary<MacFormField, FieldHandlers> _fieldHandlers = new();

    private float _spacing = 12f;
    private MacFormLayoutMode _layoutMode = MacFormLayoutMode.Vertical;
    private float _labelWidth = 120f;
    private float _labelGap = 12f;
    private MacTextAlignment? _labelAlignmentOverride;
    private bool _isDirty;
    private bool _validateOnChange;
    private bool _disableSubmitWhenInvalid = true;
    private bool _suppressFieldNotifications;
    private bool _isSubmitting;
    private int _resetGeneration;
    private CancellationTokenSource? _submitCts;
    private MacElement? _submitButton;
    private Action? _detachSubmitButton;

    /// <summary>
    /// Raised whenever form-level validation state updates via <see cref="ValidateAll"/>,
    /// <see cref="ValidateAllAsync"/>, <see cref="ClearValidation"/>, <see cref="Reset"/>,
    /// or an individual field change.
    /// </summary>
    public event Action<MacValidationResult>? ValidationChanged;

    /// <summary>
    /// Raised whenever <see cref="IsDirty"/> changes.
    /// </summary>
    public event Action<bool>? DirtyChanged;

    /// <summary>
    /// Raised by <see cref="TrySubmit"/>, <see cref="Submit"/>, <see cref="TrySubmitAsync"/>,
    /// or <see cref="SubmitAsync"/> only when every field passes validation.
    /// </summary>
    public event Action? Submitted;

    /// <summary>
    /// Raised after <see cref="Reset"/> restores fields and clears validation, dirty, and submitting state.
    /// </summary>
    public event Action? FormReset;

    /// <summary>
    /// Initializes a new <see cref="MacForm"/> with optional vertical field <paramref name="spacing"/>.
    /// </summary>
    public MacForm(float spacing = 12f)
    {
        _spacing = Math.Max(0f, spacing);
    }

    /// <summary>
    /// Ordered collection of <see cref="MacFormField"/> entries registered in this form.
    /// </summary>
    public IReadOnlyList<MacFormField> Fields => _fields;

    /// <summary>
    /// Vertical spacing in DIP between stacked form fields and child rows (default <c>12</c>).
    /// </summary>
    public float Spacing
    {
        get => _spacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_spacing, clamped))
                return;

            _spacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls whether child <see cref="MacFormField"/> entries render their labels above
    /// (<see cref="MacFormLayoutMode.Vertical"/>, default) or in a left-hand column beside
    /// their inputs (<see cref="MacFormLayoutMode.Horizontal"/>).
    /// </summary>
    public MacFormLayoutMode LayoutMode
    {
        get => _layoutMode;
        set
        {
            if (_layoutMode == value)
                return;

            _layoutMode = value;
            SyncFieldLayoutSettings();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Fixed label column width in DIP used when <see cref="LayoutMode"/> is
    /// <see cref="MacFormLayoutMode.Horizontal"/> (default <c>120</c>).
    /// </summary>
    public float LabelWidth
    {
        get => _labelWidth;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_labelWidth, clamped))
                return;

            _labelWidth = clamped;
            SyncFieldLayoutSettings();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Horizontal gap in DIP between the label column and the input column when
    /// <see cref="LayoutMode"/> is <see cref="MacFormLayoutMode.Horizontal"/> (default <c>12</c>).
    /// </summary>
    public float LabelGap
    {
        get => _labelGap;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_labelGap, clamped))
                return;

            _labelGap = clamped;
            SyncFieldLayoutSettings();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Horizontal alignment of field labels across the form. Defaults to
    /// <see cref="MacTextAlignment.End"/> when <see cref="LayoutMode"/> is
    /// <see cref="MacFormLayoutMode.Horizontal"/> and <see cref="MacTextAlignment.Start"/>
    /// when <see cref="MacFormLayoutMode.Vertical"/>, unless explicitly set.
    /// </summary>
    public MacTextAlignment LabelAlignment
    {
        get => _labelAlignmentOverride ?? (_layoutMode == MacFormLayoutMode.Horizontal
            ? MacTextAlignment.End
            : MacTextAlignment.Start);
        set
        {
            if (_labelAlignmentOverride.HasValue && _labelAlignmentOverride.Value == value)
                return;

            _labelAlignmentOverride = value;
            SyncFieldLayoutSettings();
            InvalidateVisual();
        }
    }

    internal bool HasExplicitLabelAlignment => _labelAlignmentOverride.HasValue;

    /// <summary>
    /// When <see langword="true"/> (default), pressing <see cref="MacKey.Enter"/> inside a single-line
    /// input descendant submits the form automatically (multi-line editors such as
    /// <see cref="MacTextArea"/> and <see cref="MacCodeEditor"/> are excluded).
    /// </summary>
    public bool SubmitOnEnter { get; set; } = true;

    /// <summary>
    /// When <see langword="true"/>, every input change immediately re-validates its owning field.
    /// Even when <see langword="false"/>, editing an already-invalid field automatically re-validates it
    /// so errors clear and <see cref="SubmitButton"/> re-enables smoothly.
    /// </summary>
    public bool ValidateOnChange
    {
        get => _validateOnChange;
        set => _validateOnChange = value;
    }

    /// <summary>
    /// When <see langword="true"/> (default), automatically synchronizes <see cref="MacElement.IsEnabled"/>
    /// on <see cref="SubmitButton"/> with <see cref="IsValid"/>.
    /// </summary>
    public bool DisableSubmitWhenInvalid
    {
        get => _disableSubmitWhenInvalid;
        set
        {
            if (_disableSubmitWhenInvalid == value)
                return;

            _disableSubmitWhenInvalid = value;
            SyncSubmitButtonState();
        }
    }

    /// <summary>
    /// Indicates whether every registered <see cref="MacFormField"/> currently has a valid
    /// <see cref="MacFormField.ValidationState"/>.
    /// </summary>
    public bool IsValid
    {
        get
        {
            for (int i = 0; i < _fields.Count; i++)
            {
                if (!_fields[i].ValidationState.IsValid)
                    return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Indicates whether any field has been modified since creation or the last <see cref="ResetDirty"/> or
    /// <see cref="Reset"/> call.
    /// </summary>
    public bool IsDirty => _isDirty;

    /// <summary>
    /// Indicates whether an asynchronous form submission is currently in progress.
    /// </summary>
    public bool IsSubmitting => _isSubmitting;

    /// <summary>
    /// Snapshot of all invalid <see cref="MacValidationResult"/> outcomes currently recorded across <see cref="Fields"/>.
    /// </summary>
    public IReadOnlyList<MacValidationResult> Errors
    {
        get
        {
            List<MacValidationResult>? errors = null;
            for (int i = 0; i < _fields.Count; i++)
            {
                MacValidationResult state = _fields[i].ValidationState;
                if (!state.IsValid)
                {
                    errors ??= new List<MacValidationResult>();
                    errors.Add(state);
                }
            }

            return errors != null
                ? (IReadOnlyList<MacValidationResult>)errors
                : Array.Empty<MacValidationResult>();
        }
    }

    /// <summary>
    /// Optional submit trigger button bound to this form. When set to a <see cref="MacPushButton"/> or
    /// <see cref="MacIconButton"/>, clicking it automatically invokes <see cref="TrySubmitAsync"/> when any
    /// field defines an <see cref="MacFormField.AsyncValidator"/> (or <see cref="TrySubmit"/> for purely
    /// synchronous forms), and its <see cref="MacElement.IsEnabled"/> tracks <see cref="IsValid"/> when
    /// <see cref="DisableSubmitWhenInvalid"/> is enabled.
    /// </summary>
    public MacElement? SubmitButton
    {
        get => _submitButton;
        set => BindSubmitButtonCore(value);
    }

    /// <summary>
    /// Registers an existing <see cref="MacFormField"/> and adds it to the form's visual stack.
    /// </summary>
    public MacForm AddField(MacFormField field)
    {
        if (field == null)
            throw new ArgumentNullException(nameof(field));

        if (!_fields.Contains(field))
        {
            _fields.Add(field);
            field.SetOwnerForm(this);
            AttachFieldHandlers(field);
        }

        if (!ReferenceEquals(field.Parent, this))
            AddChild(field);

        SyncSubmitButtonState();
        return this;
    }

    /// <summary>
    /// Creates and registers a <see cref="MacFormField"/> wrapping <paramref name="input"/>.
    /// </summary>
    public MacForm AddField(
        string label,
        MacElement input,
        bool required = false,
        Func<MacValidationResult>? validator = null,
        string? hint = null)
    {
        var field = new MacFormField(label, input, required, validator, hint);
        return AddField(field);
    }

    /// <summary>
    /// Creates and registers a <see cref="MacFormField"/> configured with an asynchronous validation rule.
    /// </summary>
    public MacForm AddAsyncField(
        string label,
        MacElement input,
        Func<CancellationToken, Task<MacValidationResult>> asyncValidator,
        bool required = false,
        Func<MacValidationResult>? validator = null,
        string? hint = null)
    {
        if (asyncValidator == null)
            throw new ArgumentNullException(nameof(asyncValidator));

        var field = new MacFormField(label, input, required, validator, hint, asyncValidator);
        return AddField(field);
    }

    /// <summary>
    /// Removes <paramref name="field"/> from this form and detaches its validation/dirty listeners.
    /// </summary>
    public bool RemoveField(MacFormField field)
    {
        if (field == null)
            return false;

        bool removed = DetachField(field);
        if (ReferenceEquals(field.Parent, this))
            RemoveChild(field);

        if (removed)
        {
            SyncSubmitButtonState();
            ValidationChanged?.Invoke(ComputeAggregateValidationResult());
        }

        return removed;
    }

    /// <summary>
    /// Removes all registered <see cref="MacFormField"/> entries from this form.
    /// </summary>
    public void ClearFields()
    {
        if (_fields.Count == 0)
            return;

        MacFormField[] snapshot = _fields.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            DetachField(snapshot[i]);
            if (ReferenceEquals(snapshot[i].Parent, this))
                RemoveChild(snapshot[i]);
        }

        SyncSubmitButtonState();
        ValidationChanged?.Invoke(MacValidationResult.Success);
    }

    /// <summary>
    /// Fluently binds <paramref name="submitButton"/> as this form's submit button.
    /// </summary>
    public MacForm BindSubmitButton(MacElement? submitButton)
    {
        BindSubmitButtonCore(submitButton);
        return this;
    }

    /// <summary>
    /// Synchronously validates every registered field, updates inline validation bars and
    /// <see cref="SubmitButton"/> state, raises <see cref="ValidationChanged"/>, and returns
    /// the aggregate <see cref="MacValidationResult"/>.
    /// </summary>
    public MacValidationResult ValidateAll()
    {
        MacValidationResult? aggregate = null;
        _suppressFieldNotifications = true;
        try
        {
            for (int i = 0; i < _fields.Count; i++)
            {
                MacValidationResult result = _fields[i].Validate();
                aggregate = MacFormField.SelectMoreSevere(aggregate, result);
            }
        }
        finally
        {
            _suppressFieldNotifications = false;
        }

        MacValidationResult finalResult = aggregate ?? MacValidationResult.Success;
        SyncSubmitButtonState();
        ValidationChanged?.Invoke(finalResult);
        return finalResult;
    }

    /// <summary>
    /// Asynchronously validates every registered field (including async validators), updates inline
    /// validation bars and <see cref="SubmitButton"/> state, raises <see cref="ValidationChanged"/>,
    /// and returns the aggregate <see cref="MacValidationResult"/>.
    /// </summary>
    public async Task<MacValidationResult> ValidateAllAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        MacFormField[] snapshot = _fields.ToArray();
        MacValidationResult? aggregate = null;

        _suppressFieldNotifications = true;
        try
        {
            for (int i = 0; i < snapshot.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                MacValidationResult result = await snapshot[i].ValidateAsync(ct);
                aggregate = MacFormField.SelectMoreSevere(aggregate, result);
            }
        }
        finally
        {
            _suppressFieldNotifications = false;
        }

        MacValidationResult finalResult = aggregate ?? MacValidationResult.Success;
        SyncSubmitButtonState();
        ValidationChanged?.Invoke(finalResult);
        return finalResult;
    }

    /// <summary>
    /// Clears validation errors from every registered field, refreshes <see cref="SubmitButton"/>,
    /// and raises <see cref="ValidationChanged"/> with <see cref="MacValidationResult.Success"/>.
    /// </summary>
    public void ClearValidation()
    {
        _suppressFieldNotifications = true;
        try
        {
            for (int i = 0; i < _fields.Count; i++)
            {
                _fields[i].ClearValidation();
            }
        }
        finally
        {
            _suppressFieldNotifications = false;
        }

        SyncSubmitButtonState();
        ValidationChanged?.Invoke(MacValidationResult.Success);
    }

    /// <summary>
    /// Marks this form as dirty (<see cref="IsDirty"/> becomes <see langword="true"/>).
    /// </summary>
    public void MarkDirty()
    {
        if (_isDirty)
            return;

        _isDirty = true;
        DirtyChanged?.Invoke(true);
    }

    /// <summary>
    /// Resets the dirty flag back to <see langword="false"/>.
    /// </summary>
    public void ResetDirty()
    {
        if (!_isDirty)
            return;

        _isDirty = false;
        DirtyChanged?.Invoke(false);
    }

    /// <summary>
    /// Resets the entire form: cancels any pending async submission and clears <see cref="IsSubmitting"/>,
    /// invokes <see cref="MacFormField.Reset"/> on every registered field (restoring configured
    /// <see cref="MacFormField.InitialValue"/> values, running <see cref="MacFormField.OnReset"/> callbacks,
    /// and clearing validation errors and error borders), clears <see cref="IsDirty"/>, refreshes
    /// <see cref="SubmitButton"/>, and raises <see cref="FormReset"/>.
    /// </summary>
    public void Reset()
    {
        _resetGeneration++;
        CancelPendingAsyncSubmit();
        _isSubmitting = false;

        _suppressFieldNotifications = true;
        try
        {
            for (int i = 0; i < _fields.Count; i++)
            {
                _fields[i].Reset();
            }
        }
        finally
        {
            _suppressFieldNotifications = false;
        }

        ResetDirty();
        SyncSubmitButtonState();
        ValidationChanged?.Invoke(MacValidationResult.Success);
        FormReset?.Invoke();
    }

    /// <summary>
    /// Synchronously validates and submits the form. Equivalent to <see cref="TrySubmit"/>.
    /// </summary>
    public bool Submit() => TrySubmit();

    /// <summary>
    /// Asynchronously validates and submits the form. Equivalent to <see cref="TrySubmitAsync"/>.
    /// </summary>
    public Task<bool> SubmitAsync(CancellationToken ct = default) => TrySubmitAsync(ct);

    /// <summary>
    /// Validates every field synchronously. When valid, raises <see cref="Submitted"/> and returns
    /// <see langword="true"/>; when invalid, focuses and scrolls the first invalid field into view
    /// and returns <see langword="false"/>.
    /// </summary>
    public bool TrySubmit()
    {
        MacValidationResult result = ValidateAll();
        if (!result.IsValid)
        {
            FocusAndScrollToFirstInvalidField();
            return false;
        }

        Submitted?.Invoke();
        return true;
    }

    /// <summary>
    /// Validates every field asynchronously (including async validators). When valid, raises
    /// <see cref="Submitted"/> and returns <see langword="true"/>; when invalid, focuses and scrolls
    /// the first invalid field into view and returns <see langword="false"/>.
    /// </summary>
    public async Task<bool> TrySubmitAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        int submitGeneration = _resetGeneration;
        bool ownsState = !_isSubmitting;
        CancellationTokenSource? localCts = null;
        CancellationToken effectiveToken = ct;

        if (ownsState)
        {
            _isSubmitting = true;
            localCts = ct.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(ct, CancellationToken.None)
                : new CancellationTokenSource();
            _submitCts = localCts;
            effectiveToken = localCts.Token;
            SyncSubmitButtonState();
        }

        try
        {
            MacValidationResult result = await ValidateAllAsync(effectiveToken);
            if (submitGeneration != _resetGeneration)
                return false;

            if (!result.IsValid)
            {
                FocusAndScrollToFirstInvalidField();
                return false;
            }

            Submitted?.Invoke();
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && submitGeneration != _resetGeneration)
        {
            return false;
        }
        finally
        {
            if (ownsState && localCts != null)
            {
                if (ReferenceEquals(_submitCts, localCts))
                {
                    _submitCts = null;
                    _isSubmitting = false;
                    SyncSubmitButtonState();
                }

                localCts.Dispose();
            }
        }
    }

    /// <summary>
    /// Handles an unmodified <see cref="MacKey.Enter"/> (or <see cref="MacKey.NumpadEnter"/>) key press
    /// when <see cref="SubmitOnEnter"/> is enabled and focus is not inside a multi-line text editor
    /// (<see cref="MacTextArea"/> or <see cref="MacCodeEditor"/>) or an open picker/dropdown.
    /// Triggers <see cref="SubmitAsync"/> (when async validators exist) or <see cref="Submit"/>,
    /// marks <see cref="MacKeyEventArgs.Handled"/> as <see langword="true"/>, and returns
    /// <see langword="true"/> when handled.
    /// </summary>
    public bool HandleSubmitKey(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !SubmitOnEnter || !IsEffectivelyEnabled)
            return false;

        if (e.Key != MacKey.Enter && e.Key != MacKey.NumpadEnter)
            return false;

        if (e.Modifiers != MacKeyModifiers.None || e.IsRepeat)
            return false;

        MacElement? focused = ResolveFocusedDescendant();
        if (focused != null && !IsEligibleEnterSubmitTarget(focused))
            return false;

        if (focused is MacNumericUpDown numericUpDown)
        {
            // Commit any typed edit buffer before validating and submitting.
            numericUpDown.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        }

        e.Handled = true;
        TriggerSubmit();
        return true;
    }

    /// <inheritdoc />
    public override void OnPreviewKeyDown(MacKeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        HandleSubmitKey(e);
    }

    /// <inheritdoc />
    public override void OnKeyDown(MacKeyEventArgs e)
    {
        base.OnKeyDown(e);
        HandleSubmitKey(e);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Form";
    }

    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        for (int i = 0; i < _fields.Count; i++)
        {
            AttachFieldHandlers(_fields[i]);
        }

        if (_submitButton != null && _detachSubmitButton == null)
        {
            AttachSubmitButtonHandler(_submitButton);
        }

        SyncSubmitButtonState();
    }

    protected override void OnDetachedFromVisualTree()
    {
        CancelPendingAsyncSubmit();
        _isSubmitting = false;
        DetachAllFieldHandlers();
        _detachSubmitButton?.Invoke();
        _detachSubmitButton = null;
        base.OnDetachedFromVisualTree();
    }

    protected override void OnChildRemoved(MacElement child)
    {
        base.OnChildRemoved(child);
        if (child is MacFormField field && DetachField(field))
        {
            SyncSubmitButtonState();
            ValidationChanged?.Invoke(ComputeAggregateValidationResult());
        }
    }

    protected override void OnChildrenCleared()
    {
        base.OnChildrenCleared();
        if (_fields.Count == 0)
            return;

        MacFormField[] snapshot = _fields.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
            DetachField(snapshot[i]);

        SyncSubmitButtonState();
        ValidationChanged?.Invoke(MacValidationResult.Success);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        MacSize childConstraint = new(inner.Width, float.PositiveInfinity);

        float totalH = 0f;
        float maxW = 0f;
        int visibleCount = 0;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            MacSize measured = child.Measure(childConstraint);
            if (visibleCount > 0)
                totalH += _spacing;

            totalH += measured.Height;
            if (measured.Width > maxW)
                maxW = measured.Width;

            visibleCount++;
        }

        return new MacSize(maxW + Padding.Horizontal, totalH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float cursorY = inner.Y;
        int visibleCount = 0;

        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible)
                continue;

            if (visibleCount > 0)
                cursorY += _spacing;

            float childH = child.DesiredSize.Height;
            child.Arrange(new MacRect(inner.X, cursorY, inner.Width, childH));
            cursorY += childH;
            visibleCount++;
        }
    }

    private void AttachFieldHandlers(MacFormField field)
    {
        if (_fieldHandlers.ContainsKey(field))
            return;

        Action<MacValidationResult> onValidationChanged = _ =>
        {
            if (_suppressFieldNotifications)
                return;

            SyncSubmitButtonState();
            ValidationChanged?.Invoke(ComputeAggregateValidationResult());
        };

        Action onInputChanged = () =>
        {
            if (_suppressFieldNotifications)
                return;

            MarkDirty();
            if (_validateOnChange || !field.ValidationState.IsValid)
            {
                field.Validate();
            }
        };

        Action onInputSubmitted = () =>
        {
            if (_suppressFieldNotifications || !SubmitOnEnter || !IsEffectivelyEnabled)
                return;

            TriggerSubmit();
        };

        field.ValidationStateChanged += onValidationChanged;
        field.InputChanged += onInputChanged;
        field.InputSubmitted += onInputSubmitted;
        _fieldHandlers[field] = new FieldHandlers(onValidationChanged, onInputChanged, onInputSubmitted);
    }

    private bool DetachField(MacFormField field)
    {
        bool removed = _fields.Remove(field);
        field.SetOwnerForm(null);
        if (_fieldHandlers.TryGetValue(field, out FieldHandlers handlers))
        {
            field.ValidationStateChanged -= handlers.OnValidationChanged;
            field.InputChanged -= handlers.OnInputChanged;
            field.InputSubmitted -= handlers.OnInputSubmitted;
            _fieldHandlers.Remove(field);
        }

        return removed;
    }

    private void DetachAllFieldHandlers()
    {
        if (_fieldHandlers.Count == 0)
            return;

        foreach (KeyValuePair<MacFormField, FieldHandlers> pair in _fieldHandlers)
        {
            pair.Key.ValidationStateChanged -= pair.Value.OnValidationChanged;
            pair.Key.InputChanged -= pair.Value.OnInputChanged;
            pair.Key.InputSubmitted -= pair.Value.OnInputSubmitted;
        }

        _fieldHandlers.Clear();
    }

    private void SyncFieldLayoutSettings()
    {
        for (int i = 0; i < _fields.Count; i++)
            _fields[i].NotifyFormLayoutChanged();

        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i] is MacFormField field && !_fields.Contains(field))
                field.NotifyFormLayoutChanged();
        }
    }

    private MacElement? ResolveFocusedDescendant()
    {
        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root != null)
        {
            MacElement? rootFocused = root.FocusManager.FocusedElement;
            if (rootFocused != null && IsSelfOrDescendant(rootFocused))
                return rootFocused;
        }

        if (IsFocused)
            return this;

        foreach (MacElement descendant in WalkVisualTree())
        {
            if (descendant.IsFocused)
                return descendant;
        }

        return null;
    }

    private bool IsSelfOrDescendant(MacElement element)
    {
        MacElement? cursor = element;
        while (cursor != null)
        {
            if (ReferenceEquals(cursor, this))
                return true;

            cursor = cursor.Parent;
        }

        return false;
    }

    private bool IsEligibleEnterSubmitTarget(MacElement target)
    {
        MacElement? cursor = target;
        while (cursor != null && !ReferenceEquals(cursor, this))
        {
            if (cursor is MacTextArea or MacCodeEditor)
                return false;

            cursor = cursor.Parent;
        }

        return target switch
        {
            MacTextArea => false,
            MacCodeEditor => false,
            MacPushButton => false,
            MacIconButton => false,
            MacToggleButton => false,
            MacCheckBox => false,
            MacSwitch => false,
            MacRadioButton => false,
            MacPopUpButton => false,
            MacMultiSelect => false,
            MacCascader => false,
            MacTreeSelect => false,
            MacDateRangePicker => false,
            MacColorWell => false,
            MacFileUploadDragger => false,
            MacTextField tf => !tf.IsImeComposing,
            MacAutoCompleteBox acb => !acb.IsDropDownOpen,
            MacEditableComboBox ecb => !ecb.IsOpen,
            MacDatePicker dp => !dp.IsCalendarOpen,
            MacTimePicker tp => !tp.IsClockOpen,
            MacTagInput ti => string.IsNullOrWhiteSpace(ti.InputText),
            _ => true
        };
    }

    private void BindSubmitButtonCore(MacElement? submitButton)
    {
        if (ReferenceEquals(_submitButton, submitButton))
        {
            if (_submitButton != null && _detachSubmitButton == null)
                AttachSubmitButtonHandler(_submitButton);
            SyncSubmitButtonState();
            return;
        }

        _detachSubmitButton?.Invoke();
        _detachSubmitButton = null;
        _submitButton = submitButton;

        if (submitButton != null)
            AttachSubmitButtonHandler(submitButton);

        SyncSubmitButtonState();
    }

    private void AttachSubmitButtonHandler(MacElement submitButton)
    {
        if (submitButton is MacPushButton pushButton)
        {
            Action onClicked = OnSubmitButtonClicked;
            pushButton.Clicked += onClicked;
            _detachSubmitButton = () => pushButton.Clicked -= onClicked;
        }
        else if (submitButton is MacIconButton iconButton)
        {
            Action onClicked = OnSubmitButtonClicked;
            iconButton.Clicked += onClicked;
            _detachSubmitButton = () => iconButton.Clicked -= onClicked;
        }
    }

    private bool HasAsyncValidators()
    {
        for (int i = 0; i < _fields.Count; i++)
        {
            if (_fields[i].AsyncValidator != null)
                return true;
        }

        return false;
    }

    private void OnSubmitButtonClicked()
    {
        TriggerSubmit();
    }

    private void TriggerSubmit()
    {
        if (!HasAsyncValidators())
        {
            TrySubmit();
            return;
        }

        _ = SubmitFromTriggerAsync();
    }

    private async Task SubmitFromTriggerAsync()
    {
        if (_isSubmitting)
            return;

        _isSubmitting = true;
        var cts = new CancellationTokenSource();
        _submitCts = cts;
        SyncSubmitButtonState();
        try
        {
            await TrySubmitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Form detached, reset, or submission canceled cleanly.
        }
        finally
        {
            if (ReferenceEquals(_submitCts, cts))
            {
                _submitCts = null;
                _isSubmitting = false;
                SyncSubmitButtonState();
            }

            cts.Dispose();
        }
    }

    private void CancelPendingAsyncSubmit()
    {
        CancellationTokenSource? cts = _submitCts;
        if (cts == null)
            return;

        _submitCts = null;
        try
        {
            if (!cts.IsCancellationRequested)
                cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Submission completed concurrently.
        }
    }

    private void SyncSubmitButtonState()
    {
        if (_submitButton != null && _disableSubmitWhenInvalid)
        {
            _submitButton.IsEnabled = !_isSubmitting && IsValid;
        }
    }

    private MacValidationResult ComputeAggregateValidationResult()
    {
        MacValidationResult? aggregate = null;
        for (int i = 0; i < _fields.Count; i++)
        {
            aggregate = MacFormField.SelectMoreSevere(aggregate, _fields[i].ValidationState);
        }

        return aggregate ?? MacValidationResult.Success;
    }

    private void FocusAndScrollToFirstInvalidField()
    {
        MacFormField? firstInvalid = null;
        for (int i = 0; i < _fields.Count; i++)
        {
            if (!_fields[i].ValidationState.IsValid)
            {
                firstInvalid = _fields[i];
                break;
            }
        }

        if (firstInvalid == null)
            return;

        ScrollFieldIntoView(firstInvalid);
        FocusFieldInput(firstInvalid);
    }

    private void FocusFieldInput(MacFormField field)
    {
        MacElement? focusTarget = FindFocusableTarget(field.Input);
        if (focusTarget == null)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root != null)
        {
            root.FocusManager.SetFocus(focusTarget);
            return;
        }

        // Standalone headless fallback when MacForm is not hosted inside a MacWindowRoot.
        for (int i = 0; i < _fields.Count; i++)
        {
            MacElement? candidate = FindFocusableTarget(_fields[i].Input);
            if (candidate != null && !ReferenceEquals(candidate, focusTarget) && candidate.IsFocused)
            {
                candidate.IsFocused = false;
                candidate.OnFocusChanged(false);
                candidate.InvalidateVisual();
            }
        }

        if (!focusTarget.IsFocused)
        {
            focusTarget.IsFocused = true;
            focusTarget.OnFocusChanged(true);
            focusTarget.InvalidateVisual();
        }
    }

    private static MacElement? FindFocusableTarget(MacElement root)
    {
        if (root.IsFocusable && root.IsEffectivelyEnabled)
            return root;

        foreach (MacElement descendant in root.WalkVisualTree())
        {
            if (descendant.IsFocusable && descendant.IsEffectivelyEnabled)
                return descendant;
        }

        return null;
    }

    private void ScrollFieldIntoView(MacFormField field)
    {
        if (field.Bounds.IsEmpty)
            return;

        const float ScrollComfortMargin = 8f;
        MacElement? ancestor = Parent;
        while (ancestor != null)
        {
            if (ancestor is MacScrollViewer scrollViewer &&
                scrollViewer.VerticalScrollEnabled &&
                !scrollViewer.Bounds.IsEmpty &&
                scrollViewer.MaxScrollOffsetY > 0.5f)
            {
                MacRect viewport = scrollViewer.Bounds.Deflate(scrollViewer.Padding);
                MacRect fieldBounds = field.Bounds;

                if (fieldBounds.Top < viewport.Top)
                {
                    float delta = fieldBounds.Top - viewport.Top - ScrollComfortMargin;
                    scrollViewer.ScrollTo(scrollViewer.ScrollOffsetX, scrollViewer.ScrollOffsetY + delta);
                }
                else if (fieldBounds.Bottom > viewport.Bottom)
                {
                    float neededDown = fieldBounds.Bottom - viewport.Bottom + ScrollComfortMargin;
                    float maxKeepTopVisible = Math.Max(0f, fieldBounds.Top - viewport.Top - ScrollComfortMargin);
                    float shift = Math.Min(neededDown, maxKeepTopVisible);
                    if (shift > 0.5f)
                        scrollViewer.ScrollTo(scrollViewer.ScrollOffsetX, scrollViewer.ScrollOffsetY + shift);
                }
            }

            ancestor = ancestor.Parent;
        }
    }

    private readonly struct FieldHandlers
    {
        public FieldHandlers(
            Action<MacValidationResult> onValidationChanged,
            Action onInputChanged,
            Action onInputSubmitted)
        {
            OnValidationChanged = onValidationChanged;
            OnInputChanged = onInputChanged;
            OnInputSubmitted = onInputSubmitted;
        }

        public Action<MacValidationResult> OnValidationChanged { get; }
        public Action OnInputChanged { get; }
        public Action OnInputSubmitted { get; }
    }
}

using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Apple ID two-factor authentication (2FA) style segmented verification code input featuring
/// Squircle digit boxes, optional 3-3 visual grouping for 6-digit codes, auto-advance typing,
/// Backspace step-back, full-code clipboard paste, security masking, and a crisp 3px focus ring on the active box.
/// </summary>
public class MacOtpInput : MacElement, IMacValidatable
{
    private const float DefaultBoxWidth = 42f;
    private const float DefaultBoxHeight = 48f;
    private const float BoxGap = 8f;
    private const float MidGroupExtraGap = 10f;

    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private int _length = 6;
    private char[] _slots;
    private bool _isMasked;
    private bool _digitsOnly = true;
    private int _activeIndex;
    private MacValidationResult? _validation;

    private double _caretTimer;
    private bool _caretVisible = true;
    private int _pressedBoxIndex = -1;
    private string _imeCompositionText = string.Empty;
    private int _imeCursorIndex;

    public event Action<string>? CodeChanged;
    public event Action<string>? Completed;
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacOtpInput(int length = 6)
    {
        _length = MathHelper.Clamp(length, 1, 12);
        _slots = new char[_length];
        IsFocusable = true;
        Cursor = MacCursorType.IBeam;
    }

    public int Length
    {
        get => _length;
        set
        {
            int clamped = MathHelper.Clamp(value, 1, 12);
            if (_length == clamped)
                return;

            string previousCode = Code;
            var nextSlots = new char[clamped];
            int copyCount = Math.Min(_slots.Length, clamped);
            for (int i = 0; i < copyCount; i++)
                nextSlots[i] = _slots[i];

            _length = clamped;
            _slots = nextSlots;
            _activeIndex = MathHelper.Clamp(_activeIndex, 0, _length - 1);
            ClearImeCompositionState();

            InvalidateMeasure();
            InvalidateVisual();

            string currentCode = Code;
            if (!string.Equals(previousCode, currentCode, StringComparison.Ordinal))
            {
                CodeChanged?.Invoke(currentCode);
                if (IsComplete)
                    Completed?.Invoke(currentCode);
            }
        }
    }

    public string Code
    {
        get
        {
            var sb = new StringBuilder(_length);
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] != '\0')
                    sb.Append(_slots[i]);
            }
            return sb.ToString();
        }
        set
        {
            string filtered = FilterAcceptedChars(value);
            if (filtered.Length > _length)
                filtered = filtered.Substring(0, _length);

            string previousCode = Code;
            for (int i = 0; i < _slots.Length; i++)
                _slots[i] = i < filtered.Length ? filtered[i] : '\0';

            _activeIndex = filtered.Length >= _length ? _length - 1 : filtered.Length;
            ClearImeCompositionState();
            ResetCaretBlink();
            InvalidateVisual();

            string currentCode = Code;
            if (!string.Equals(previousCode, currentCode, StringComparison.Ordinal))
            {
                CodeChanged?.Invoke(currentCode);
                if (IsComplete)
                    Completed?.Invoke(currentCode);
            }
        }
    }

    public bool IsMasked
    {
        get => _isMasked;
        set
        {
            if (_isMasked == value) return;
            _isMasked = value;
            InvalidateVisual();
        }
    }

    public bool DigitsOnly
    {
        get => _digitsOnly;
        set
        {
            if (_digitsOnly == value) return;
            _digitsOnly = value;
            if (_digitsOnly)
            {
                string previousCode = Code;
                bool mutated = false;
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_slots[i] != '\0' && !IsAcceptedChar(_slots[i]))
                    {
                        _slots[i] = '\0';
                        mutated = true;
                    }
                }
                if (mutated)
                {
                    InvalidateVisual();
                    string currentCode = Code;
                    if (!string.Equals(previousCode, currentCode, StringComparison.Ordinal))
                        CodeChanged?.Invoke(currentCode);
                }
            }
        }
    }

    public int ActiveIndex
    {
        get => _activeIndex;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _length - 1);
            if (_activeIndex == clamped) return;
            _activeIndex = clamped;
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public bool IsComplete
    {
        get
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] == '\0')
                    return false;
            }
            return _slots.Length > 0;
        }
    }

    public Func<string, MacValidationResult>? Validator { get; set; }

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
        Func<string, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(Code) ?? MacValidationResult.Success;
        }
        return ValidationState;
    }

    private bool HasValidationError => _validation != null && !_validation.IsValid;

    private bool HasValidationCaption => HasValidationError && !string.IsNullOrWhiteSpace(_validation!.Message);

    private bool HasMidGroupGap => _length == 6;

    public void Clear()
    {
        string previousCode = Code;
        for (int i = 0; i < _slots.Length; i++)
            _slots[i] = '\0';

        _activeIndex = 0;
        ClearImeCompositionState();
        ResetCaretBlink();
        InvalidateVisual();

        if (previousCode.Length > 0)
            CodeChanged?.Invoke(string.Empty);
    }

    public void Copy()
    {
        if (_isMasked)
            return;

        string current = Code;
        if (current.Length > 0)
            MacInputHelpers.ResolveClipboard(this, _fallbackClipboard).SetText(current);
    }

    public void Paste()
    {
        if (!IsEnabled)
            return;

        ClearImeCompositionState();
        string? raw = MacInputHelpers.ResolveClipboard(this, _fallbackClipboard).GetText();
        if (string.IsNullOrEmpty(raw))
            return;

        ApplyPastedText(raw!);
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        ClearImeCompositionState();
        MacRect[] boxRects = ComputeBoxRects();
        for (int i = 0; i < boxRects.Length; i++)
        {
            if (boxRects[i].Inflate(BoxGap * 0.5f, 2f).Contains(e.Position))
            {
                _pressedBoxIndex = i;
                _activeIndex = i;
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return;
            }
        }

        // Click anywhere in bounds selects nearest box horizontally
        if (Bounds.Contains(e.Position) && boxRects.Length > 0)
        {
            int nearest = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < boxRects.Length; i++)
            {
                float dist = Math.Abs(e.Position.X - boxRects[i].CenterX);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    nearest = i;
                }
            }
            _pressedBoxIndex = nearest;
            _activeIndex = nearest;
            ResetCaretBlink();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedBoxIndex >= 0)
        {
            _pressedBoxIndex = -1;
            InvalidateVisual();
            e.Handled = true;
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_pressedBoxIndex >= 0)
        {
            _pressedBoxIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        ClearImeCompositionState();
        if (ApplyIncomingText(e.Text))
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
                ApplyIncomingText(e.CompositionText);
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
        if (primary)
        {
            if (e.Key == MacKey.V)
            {
                Paste();
                e.Handled = true;
                return;
            }

            if (e.Key == MacKey.C)
            {
                Copy();
                e.Handled = true;
                return;
            }
        }

        switch (e.Key)
        {
            case MacKey.Backspace:
            {
                string previousCode = Code;
                if (_slots[_activeIndex] != '\0')
                {
                    _slots[_activeIndex] = '\0';
                }
                else if (_activeIndex > 0)
                {
                    _activeIndex--;
                    _slots[_activeIndex] = '\0';
                }

                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;

                string currentCode = Code;
                if (!string.Equals(previousCode, currentCode, StringComparison.Ordinal))
                    CodeChanged?.Invoke(currentCode);
                break;
            }

            case MacKey.Delete:
            {
                if (_slots[_activeIndex] != '\0')
                {
                    _slots[_activeIndex] = '\0';
                    ResetCaretBlink();
                    InvalidateVisual();
                    CodeChanged?.Invoke(Code);
                }
                e.Handled = true;
                break;
            }

            case MacKey.Left:
                ActiveIndex = Math.Max(0, _activeIndex - 1);
                e.Handled = true;
                break;

            case MacKey.Right:
                ActiveIndex = Math.Min(_length - 1, _activeIndex + 1);
                e.Handled = true;
                break;

            case MacKey.Home:
                ActiveIndex = 0;
                e.Handled = true;
                break;

            case MacKey.End:
                ActiveIndex = _length - 1;
                e.Handled = true;
                break;

            case MacKey.Escape:
                MacInputHelpers.ClearFocusOnce(this);
                e.Handled = true;
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            ResetCaretBlink();
        }
        else
        {
            ClearImeCompositionState();
            _caretVisible = false;
            _pressedBoxIndex = -1;
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Current in-progress native IME pre-edit composition text, or empty when not composing.
    /// </summary>
    public string ImeCompositionText => _imeCompositionText;

    /// <summary>
    /// Indicates whether a native IME composition session is currently active in this verification code input.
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

        MacRect[] boxRects = ComputeBoxRects();
        if (boxRects.Length == 0)
            return null;

        int activeIdx = MathHelper.Clamp(_activeIndex, 0, boxRects.Length - 1);
        MacRect box = boxRects[activeIdx];
        if (box.IsEmpty)
            return null;

        float caretH = Math.Max(1f, Math.Min(box.Height * 0.48f, 22f));
        float caretX = MathHelper.Clamp(box.CenterX, Bounds.Left, Bounds.Right);
        float caretY = MathHelper.Clamp(
            box.CenterY - caretH * 0.5f,
            Bounds.Top,
            Math.Max(Bounds.Top, Bounds.Bottom - caretH));
        return new MacRect(caretX, caretY, 1.75f, caretH);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float totalGap = (_length - 1) * BoxGap + (HasMidGroupGap ? MidGroupExtraGap : 0f);
        float desiredW = _length * DefaultBoxWidth + totalGap + Padding.Horizontal;
        float desiredH = DefaultBoxHeight + Padding.Vertical;

        if (HasValidationCaption)
            desiredH += MacInputHelpers.ValidationCaptionGap + MacInputHelpers.ValidationCaptionHeight;

        return new MacSize(desiredW, desiredH);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect[] boxRects = ComputeBoxRects();
        if (boxRects.Length == 0)
            return;

        float radius = theme.IsLiquidGlass ? 11f : 8f;
        MacCornerRadius corner = new(radius);
        bool hasError = HasValidationError;
        MacColor errorRed = MacInputHelpers.ResolveValidationErrorColor(theme);

        // Optional subtle midpoint divider dash between groups of 3 for 6-digit Apple ID 2FA codes
        if (HasMidGroupGap && boxRects.Length == 6)
        {
            float midX = (boxRects[2].Right + boxRects[3].Left) * 0.5f;
            float midY = boxRects[0].CenterY;
            canvas.DrawLine(
                new MacPoint(midX - 3f, midY),
                new MacPoint(midX + 3f, midY),
                ApplyElementOpacity(theme.TertiaryLabelColor),
                1.75f,
                roundCap: true);
        }

        for (int i = 0; i < boxRects.Length; i++)
        {
            MacRect box = boxRects[i];
            if (box.IsEmpty)
                continue;

            bool isActive = IsFocused && IsEnabled && i == _activeIndex;
            bool isFilled = _slots[i] != '\0';
            bool isBoxPressed = IsEnabled && i == _pressedBoxIndex;

            // 1. Crisp 3px focus ring halo on the active box
            if (isActive)
            {
                MacColor haloColor = hasError
                    ? errorRed.WithOpacity(theme.IsDark ? 0.42 : 0.32)
                    : theme.FocusRingColor;

                canvas.DrawRoundRect(
                    box.Inflate(2.5f, 2.5f),
                    new MacCornerRadius(radius + 2.5f),
                    fill: null,
                    stroke: ApplyElementOpacity(haloColor),
                    strokeWidth: 3f,
                    squircle: true);
            }

            // 2. Box surface (Liquid Glass frosted or Classic recessed)
            MacColor borderColor = hasError
                ? errorRed.WithOpacity(isActive ? 0.96 : 0.85)
                : isActive
                    ? theme.AccentColor.WithOpacity(0.90)
                    : isFilled
                        ? theme.BorderHigh
                        : theme.BorderMid;

            float strokeWidth = isActive || hasError ? 1.35f : 0.95f;
            MacColor boxBackground = isBoxPressed ? theme.ControlPressedBackground : theme.InputBackground;

            if (theme.IsLiquidGlass)
            {
                MacBackdropBlurStyle glass = new(
                    BlurRadius: 14f,
                    TintColor: ApplyElementOpacity(boxBackground.WithOpacity(theme.IsDark ? 0.78 : 0.88)),
                    SpecularBorderColor: ApplyElementOpacity(borderColor),
                    BorderThickness: strokeWidth,
                    NoiseOpacity: 0.015f,
                    TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.22 : 0.85)));

                canvas.DrawBackdropBlur(box, corner, glass, squircle: true);
                canvas.DrawShadow(box, corner, theme.ControlRecessedShadow, squircle: true);
            }
            else
            {
                canvas.DrawRoundRect(
                    box,
                    corner,
                    new MacSolidBrush(ApplyElementOpacity(boxBackground)),
                    stroke: ApplyElementOpacity(borderColor),
                    strokeWidth: strokeWidth,
                    squircle: true);

                canvas.DrawShadow(box, corner, theme.ControlRecessedShadow, squircle: true);
            }

            // 3. Inline IME pre-edit, digit / security bullet, or blinking caret
            bool hasInlineIme = isActive && _imeCompositionText.Length > 0;
            if (hasInlineIme)
            {
                string preview = _isMasked ? new string('\u2022', _imeCompositionText.Length) : _imeCompositionText;
                float fontSize = MathHelper.Clamp(box.Height * 0.40f, 13f, 22f);
                MacTextStyle imeStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Title2,
                    ApplyElementOpacity(theme.LabelColor),
                    MacTextAlignment.Center) with
                {
                    FontSize = fontSize,
                    Weight = MacFontWeight.Medium,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(preview, box.Deflate(new MacThickness(3f, 0f)), imeStyle);

                float underlineY = Math.Min(box.Bottom - 6f, box.CenterY + fontSize * 0.62f);
                canvas.DrawLine(
                    new MacPoint(box.Left + 7f, underlineY),
                    new MacPoint(box.Right - 7f, underlineY),
                    ApplyElementOpacity(hasError ? errorRed : theme.AccentColor),
                    1.5f,
                    roundCap: true);
            }
            else if (isFilled)
            {
                string glyphText = _isMasked ? "\u2022" : _slots[i].ToString();
                float fontSize = MathHelper.Clamp(box.Height * 0.44f, 14f, 24f);
                MacTextStyle style = theme.Typography.GetStyle(
                    MacTypographyRole.Title2,
                    ApplyElementOpacity(theme.LabelColor),
                    MacTextAlignment.Center) with
                {
                    FontSize = fontSize,
                    Weight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.None
                };

                canvas.DrawText(glyphText, box, style);
            }
            else if (isActive && _caretVisible)
            {
                float caretH = Math.Min(box.Height * 0.48f, 22f);
                float caretY = box.CenterY - caretH * 0.5f;
                canvas.DrawLine(
                    new MacPoint(box.CenterX, caretY),
                    new MacPoint(box.CenterX, caretY + caretH),
                    ApplyElementOpacity(hasError ? errorRed : theme.AccentColor),
                    1.75f,
                    roundCap: true);
            }
        }

        // 4. Optional validation error caption underneath
        if (HasValidationCaption)
        {
            float boxBottom = boxRects[0].Bottom;
            float captionY = boxBottom + MacInputHelpers.ValidationCaptionGap;
            float captionH = Math.Max(MacInputHelpers.ValidationCaptionHeight, Bounds.Bottom - captionY);
            MacRect captionRect = new(boxRects[0].Left, captionY, Math.Max(0f, boxRects[boxRects.Length - 1].Right - boxRects[0].Left), captionH);
            MacInputHelpers.DrawValidationCaption(canvas, captionRect, _validation!.Message!, theme, ApplyElementOpacity);
        }
    }

    private bool ApplyIncomingText(string raw)
    {
        string accepted = FilterAcceptedChars(raw);
        if (accepted.Length == 0)
            return false;

        if (accepted.Length > 1)
        {
            ApplyPastedText(accepted);
            return true;
        }

        string previousCode = Code;
        _slots[_activeIndex] = accepted[0];
        if (_activeIndex < _length - 1)
            _activeIndex++;

        ResetCaretBlink();
        InvalidateVisual();

        string currentCode = Code;
        if (!string.Equals(previousCode, currentCode, StringComparison.Ordinal))
        {
            CodeChanged?.Invoke(currentCode);
            if (IsComplete)
                Completed?.Invoke(currentCode);
        }

        return true;
    }

    private bool ClearImeCompositionState()
    {
        if (_imeCompositionText.Length == 0 && _imeCursorIndex == 0)
            return false;

        _imeCompositionText = string.Empty;
        _imeCursorIndex = 0;
        return true;
    }

    private void ApplyPastedText(string raw)
    {
        string accepted = FilterAcceptedChars(raw);
        if (accepted.Length == 0)
            return;

        string previousCode = Code;
        int startIdx = accepted.Length >= _length || accepted.Length > _length - _activeIndex
            ? 0
            : _activeIndex;

        int writeCount = Math.Min(accepted.Length, _length - startIdx);
        for (int i = 0; i < writeCount; i++)
            _slots[startIdx + i] = accepted[i];

        int lastWritten = startIdx + writeCount - 1;
        _activeIndex = Math.Min(lastWritten + 1, _length - 1);
        ResetCaretBlink();
        InvalidateVisual();

        string currentCode = Code;
        if (!string.Equals(previousCode, currentCode, StringComparison.Ordinal))
        {
            CodeChanged?.Invoke(currentCode);
            if (IsComplete)
                Completed?.Invoke(currentCode);
        }
    }

    private string FilterAcceptedChars(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
            return string.Empty;

        string source = raw!;
        var sb = new StringBuilder(source.Length);
        for (int i = 0; i < source.Length; i++)
        {
            char c = NormalizeOtpChar(source[i]);
            if (IsAcceptedChar(c))
                sb.Append(c);
        }
        return sb.ToString();
    }

    private static char NormalizeOtpChar(char c)
    {
        if (c >= '\uFF10' && c <= '\uFF19')
            return (char)('0' + (c - '\uFF10'));
        if (c >= '\uFF21' && c <= '\uFF3A')
            return (char)('A' + (c - '\uFF21'));
        if (c >= '\uFF41' && c <= '\uFF5A')
            return (char)('a' + (c - '\uFF41'));
        return c;
    }

    private bool IsAcceptedChar(char c)
    {
        if (_digitsOnly)
            return c >= '0' && c <= '9';

        return char.IsLetterOrDigit(c);
    }

    private MacRect[] ComputeBoxRects()
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return Array.Empty<MacRect>();

        float captionReserve = HasValidationCaption
            ? MacInputHelpers.ValidationCaptionGap + MacInputHelpers.ValidationCaptionHeight
            : 0f;
        float availH = Math.Max(20f, inner.Height - captionReserve);
        float boxH = Math.Min(DefaultBoxHeight, availH);

        float totalGap = (_length - 1) * BoxGap + (HasMidGroupGap ? MidGroupExtraGap : 0f);
        float maxBoxW = Math.Max(18f, (inner.Width - totalGap) / _length);
        float boxW = Math.Min(DefaultBoxWidth, maxBoxW);

        float totalW = _length * boxW + totalGap;
        float startX = inner.X + Math.Max(0f, (inner.Width - totalW) * 0.5f);
        float startY = inner.Y + Math.Max(0f, (availH - boxH) * 0.5f);

        var rects = new MacRect[_length];
        float x = startX;
        for (int i = 0; i < _length; i++)
        {
            rects[i] = new MacRect(x, startY, boxW, boxH);
            x += boxW + BoxGap;
            if (HasMidGroupGap && i == 2)
                x += MidGroupExtraGap;
        }

        return rects;
    }

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.TextBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Verification Code";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        string current = Code;
        if (_isMasked)
        {
            return current.Length == 0
                ? string.Format(CultureInfo.InvariantCulture, "0/{0}", _length)
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1}/{2})",
                    new string('\u2022', current.Length),
                    current.Length,
                    _length);
        }

        return current.Length == 0
            ? string.Format(CultureInfo.InvariantCulture, "0/{0}", _length)
            : current;
    }
}

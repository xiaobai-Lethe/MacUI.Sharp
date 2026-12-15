using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Immutable keyboard shortcut combination representing a primary <see cref="MacKey"/> and optional
/// <see cref="MacKeyModifiers"/>, with authentic Apple macOS symbol formatting (<c>⌘⇧K</c>) and
/// cross-platform textual formatting (<c>Ctrl+Shift+K</c>).
/// </summary>
public readonly record struct MacKeyGesture(MacKey Key, MacKeyModifiers Modifiers)
{
    public static MacKeyGesture Empty => new(MacKey.Unknown, MacKeyModifiers.None);

    public bool IsEmpty => Key == MacKey.Unknown;

    /// <summary>
    /// Formats the shortcut gesture using either Apple macOS glyphs (e.g. <c>⌘⇧K</c>)
    /// or cross-platform labels (e.g. <c>Ctrl+Shift+K</c>).
    /// </summary>
    public string FormatDisplay(bool macSymbols = true)
    {
        if (IsEmpty)
            return string.Empty;

        IReadOnlyList<string> tokens = GetKeycapTokens(macSymbols);
        if (tokens.Count == 0)
            return string.Empty;

        if (macSymbols)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < tokens.Count; i++)
                sb.Append(tokens[i]);
            return sb.ToString();
        }

        return string.Join("+", tokens);
    }

    /// <summary>
    /// Returns the ordered list of individual keycap labels for visual rendering (e.g. <c>["⌘", "⇧", "K"]</c>).
    /// </summary>
    public IReadOnlyList<string> GetKeycapTokens(bool macSymbols = true)
    {
        if (IsEmpty)
            return Array.Empty<string>();

        var tokens = new List<string>(5);
        if (macSymbols)
        {
            if ((Modifiers & MacKeyModifiers.Meta) != 0) tokens.Add("⌘");
            if ((Modifiers & MacKeyModifiers.Control) != 0) tokens.Add("⌃");
            if ((Modifiers & MacKeyModifiers.Alt) != 0) tokens.Add("⌥");
            if ((Modifiers & MacKeyModifiers.Shift) != 0) tokens.Add("⇧");
        }
        else
        {
            if ((Modifiers & MacKeyModifiers.Control) != 0) tokens.Add("Ctrl");
            if ((Modifiers & MacKeyModifiers.Alt) != 0) tokens.Add("Alt");
            if ((Modifiers & MacKeyModifiers.Shift) != 0) tokens.Add("Shift");
            if ((Modifiers & MacKeyModifiers.Meta) != 0) tokens.Add("Cmd");
        }

        string keyLabel = FormatKey(Key, macSymbols);
        if (!string.IsNullOrEmpty(keyLabel))
            tokens.Add(keyLabel);

        return tokens;
    }

    public override string ToString() => FormatDisplay(macSymbols: true);

    private static string FormatKey(MacKey key, bool macSymbols)
    {
        switch (key)
        {
            case MacKey.Unknown: return string.Empty;
            case MacKey.Space: return "Space";
            case MacKey.Enter: return macSymbols ? "↩" : "Enter";
            case MacKey.Escape: return macSymbols ? "⎋" : "Escape";
            case MacKey.Backspace: return macSymbols ? "⌫" : "Backspace";
            case MacKey.Tab: return macSymbols ? "⇥" : "Tab";
            case MacKey.Delete: return macSymbols ? "⌦" : "Delete";
            case MacKey.Left: return macSymbols ? "←" : "Left";
            case MacKey.Up: return macSymbols ? "↑" : "Up";
            case MacKey.Right: return macSymbols ? "→" : "Right";
            case MacKey.Down: return macSymbols ? "↓" : "Down";
            case MacKey.Home: return macSymbols ? "↖" : "Home";
            case MacKey.End: return macSymbols ? "↘" : "End";
            case MacKey.PageUp: return macSymbols ? "⇞" : "PageUp";
            case MacKey.PageDown: return macSymbols ? "⇟" : "PageDown";

            case MacKey.D0: return "0";
            case MacKey.D1: return "1";
            case MacKey.D2: return "2";
            case MacKey.D3: return "3";
            case MacKey.D4: return "4";
            case MacKey.D5: return "5";
            case MacKey.D6: return "6";
            case MacKey.D7: return "7";
            case MacKey.D8: return "8";
            case MacKey.D9: return "9";

            case MacKey.Minus: return "-";
            case MacKey.Equal: return "=";
            case MacKey.LeftBracket: return "[";
            case MacKey.RightBracket: return "]";
            case MacKey.Backslash: return "\\";
            case MacKey.Semicolon: return ";";
            case MacKey.Quote: return "'";
            case MacKey.Comma: return ",";
            case MacKey.Period: return ".";
            case MacKey.Slash: return "/";
            case MacKey.Grave: return "`";

            default:
                return key.ToString();
        }
    }
}

/// <summary>
/// Authentic Apple macOS System Settings keyboard shortcut recorder capsule featuring tactile Apple keycap pills,
/// hoverable circular clear (<c>×</c>) button, pulsing accent focus ring during capture mode, Escape cancellation,
/// Backspace clearing, and optional modifier requirement enforcement.
/// </summary>
public class MacKeyRecorder : MacElement
{
    private MacKeyGesture _gesture = MacKeyGesture.Empty;
    private bool _useMacSymbols = true;
    private bool _requireModifier;
    private bool _isRecording;
    private bool _allowClear = true;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private string? _customPlaceholder;
    private string? _customRecordingPrompt;

    private bool _isClearHovered;
    private bool _isClearPressed;
    private bool _pressedBody;
    private double _pulsePhase;

    /// <summary>
    /// Raised whenever <see cref="Gesture"/> changes.
    /// </summary>
    public event Action<MacKeyGesture>? GestureChanged;

    /// <summary>
    /// Raised whenever <see cref="IsRecording"/> transitions between active and idle.
    /// </summary>
    public event Action<bool>? RecordingChanged;

    public MacKeyRecorder(
        MacKeyGesture? initialGesture = null,
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _gesture = initialGesture ?? MacKeyGesture.Empty;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public MacKeyGesture Gesture
    {
        get => _gesture;
        set
        {
            if (_gesture == value)
                return;
            _gesture = value;
            InvalidateMeasure();
            InvalidateVisual();
            GestureChanged?.Invoke(_gesture);
        }
    }

    public bool UseMacSymbols
    {
        get => _useMacSymbols;
        set
        {
            if (_useMacSymbols == value)
                return;
            _useMacSymbols = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool RequireModifier
    {
        get => _requireModifier;
        set => _requireModifier = value;
    }

    public bool IsRecording
    {
        get => _isRecording;
        set
        {
            if (value)
                StartRecording();
            else
                StopRecording();
        }
    }

    public bool AllowClear
    {
        get => _allowClear;
        set
        {
            if (_allowClear == value)
                return;
            _allowClear = value;
            InvalidateVisual();
        }
    }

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

    public string Placeholder
    {
        get => _customPlaceholder ?? MacLocalization.Current.Pick("录制快捷键", "Record Shortcut");
        set
        {
            if (string.Equals(_customPlaceholder, value, StringComparison.Ordinal))
                return;
            _customPlaceholder = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string RecordingPrompt
    {
        get => _customRecordingPrompt ?? MacLocalization.Current.Pick("按下快捷键...", "Type Shortcut...");
        set
        {
            if (string.Equals(_customRecordingPrompt, value, StringComparison.Ordinal))
                return;
            _customRecordingPrompt = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public void StartRecording()
    {
        if (!IsEnabled || _isRecording)
            return;

        _isRecording = true;
        _pulsePhase = 0.0;
        _isClearHovered = false;
        _isClearPressed = false;
        InvalidateVisual();
        RecordingChanged?.Invoke(true);
    }

    public void StopRecording()
    {
        if (!_isRecording)
            return;

        _isRecording = false;
        _pulsePhase = 0.0;
        InvalidateVisual();
        RecordingChanged?.Invoke(false);
    }

    public void ClearGesture()
    {
        if (_gesture.IsEmpty)
            return;

        _gesture = MacKeyGesture.Empty;
        _isClearHovered = false;
        _isClearPressed = false;
        InvalidateMeasure();
        InvalidateVisual();
        GestureChanged?.Invoke(_gesture);
    }

    private bool ShouldShowClearButton() =>
        _allowClear && IsEnabled && !_isRecording && !_gesture.IsEmpty;

    private MacRect GetClearButtonRect()
    {
        if (!ShouldShowClearButton() || Bounds.IsEmpty)
            return MacRect.Empty;

        float size = _controlSize == Theme.ControlSize.Mini ? 12f : 14f;
        float rightInset = _controlSize == Theme.ControlSize.Mini ? 6f : 8f;
        return new MacRect(
            Bounds.Right - rightInset - size,
            Bounds.Y + (Bounds.Height - size) * 0.5f,
            size,
            size);
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused && _isRecording)
            StopRecording();
        InvalidateVisual();
    }

    public override bool HasActiveAnimation => (_isRecording && IsVisible) || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_isRecording || !IsVisible)
            return;

        _pulsePhase += deltaTime * 4.4;
        if (_pulsePhase > Math.PI * 2.0)
            _pulsePhase -= Math.PI * 2.0;
        InvalidateVisual();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        MacRect clearRect = GetClearButtonRect();
        bool overClear = !clearRect.IsEmpty && clearRect.Inflate(2.5f, 2.5f).Contains(e.Position);
        if (_isClearHovered != overClear)
        {
            _isClearHovered = overClear;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isClearHovered)
        {
            _isClearHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        MacRect clearRect = GetClearButtonRect();
        if (!clearRect.IsEmpty && clearRect.Inflate(2.5f, 2.5f).Contains(e.Position))
        {
            _isClearPressed = true;
            _pressedBody = false;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        _pressedBody = true;
        _isClearPressed = false;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isClearPressed)
        {
            _isClearPressed = false;
            e.Handled = true;
            InvalidateVisual();

            MacRect clearRect = GetClearButtonRect();
            if (IsEnabled && !clearRect.IsEmpty && clearRect.Inflate(3f, 3f).Contains(e.Position))
            {
                ClearGesture();
            }
            return;
        }

        if (!_pressedBody)
            return;

        _pressedBody = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && Bounds.Contains(e.Position))
        {
            if (!_isRecording)
                StartRecording();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (!_isRecording)
        {
            switch (e.Key)
            {
                case MacKey.Enter:
                case MacKey.Space:
                    StartRecording();
                    e.Handled = true;
                    break;

                case MacKey.Backspace:
                case MacKey.Delete:
                    if (e.Modifiers == MacKeyModifiers.None && _allowClear && !_gesture.IsEmpty)
                    {
                        ClearGesture();
                        e.Handled = true;
                    }
                    break;
            }
            return;
        }

        // Active recording mode
        if (e.Key == MacKey.Escape && e.Modifiers == MacKeyModifiers.None)
        {
            StopRecording();
            e.Handled = true;
            return;
        }

        if ((e.Key == MacKey.Backspace || e.Key == MacKey.Delete) && e.Modifiers == MacKeyModifiers.None)
        {
            ClearGesture();
            StopRecording();
            e.Handled = true;
            return;
        }

        if (e.Key == MacKey.Unknown)
            return;

        if (_requireModifier && e.Modifiers == MacKeyModifiers.None)
        {
            // Keep listening until user supplies at least one modifier key
            e.Handled = true;
            return;
        }

        Gesture = new MacKeyGesture(e.Key, e.Modifiers);
        StopRecording();
        e.Handled = true;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float height = MacSelectorChrome.GetSelectorHeight(_controlSize) + 2f;
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacTextStyle style = theme.Typography.Body with { FontSize = fontSize };

        float promptW = Math.Max(
            MacTextMetrics.MeasureSingleLineWidth(Placeholder, style),
            MacTextMetrics.MeasureSingleLineWidth(RecordingPrompt, style));

        float desiredW = Math.Max(168f, promptW + 46f);
        if (!_gesture.IsEmpty)
        {
            float keycapsW = MeasureKeycapsWidth(_gesture.GetKeycapTokens(_useMacSymbols), theme, fontSize);
            desiredW = Math.Max(desiredW, keycapsW + (ShouldShowClearButton() ? 42f : 24f));
        }

        float finalW = float.IsInfinity(availableSize.Width)
            ? desiredW
            : Math.Min(availableSize.Width, Math.Max(130f, desiredW));

        return new MacSize(finalW + Padding.Horizontal, height + Padding.Vertical);
    }

    private static float MeasureKeycapsWidth(IReadOnlyList<string> tokens, MacTheme theme, float fontSize)
    {
        if (tokens.Count == 0)
            return 0f;

        MacTextStyle pillStyle = theme.Typography.Callout with
        {
            FontSize = Math.Max(10f, fontSize - 1f),
            Weight = MacFontWeight.SemiBold
        };

        const float gap = 4f;
        float total = 0f;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (i > 0) total += gap;
            float textW = MacTextMetrics.MeasureSingleLineWidth(tokens[i], pillStyle);
            total += Math.Max(20f, textW + 10f);
        }
        return total;
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass
            ? Bounds.Height * 0.5f
            : ControlSizeMetrics.GetCornerRadius(_controlSize, isLiquidGlass: false);
        MacCornerRadius corner = new(radius);

        // Pulsing accent focus ring during recording or crisp macOS focus ring when focused
        if (IsEnabled && (_isRecording || IsFocused))
        {
            double pulseFactor = _isRecording
                ? 0.62 + 0.38 * (0.5 + 0.5 * Math.Sin(_pulsePhase))
                : 1.0;

            MacColor ringColor = _isRecording
                ? theme.AccentColor.WithOpacity((theme.IsDark ? 0.58 : 0.48) * pulseFactor)
                : theme.FocusRingColor;

            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(ringColor),
                squircle: !theme.IsLiquidGlass);
        }

        // Recorder capsule / squircle surface
        if (theme.IsLiquidGlass)
        {
            MacColor glassTint = _isRecording
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.16 : 0.10)
                : IsHovered
                    ? theme.ControlHoverBackground
                    : theme.ControlBackground;

            MacBackdropBlurStyle glass = new(
                BlurRadius: 16f,
                TintColor: ApplyElementOpacity(glassTint),
                SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, _isRecording ? 0.34 : 0.22)
                    : MacColor.FromRgba(255, 255, 255, 0.88)),
                BorderThickness: 1f,
                NoiseOpacity: 0.015f,
                TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.30 : 0.92)));

            canvas.DrawBackdropBlur(Bounds, corner, glass, squircle: false);

            MacColor strokeCol = _isRecording
                ? theme.AccentColor.WithOpacity(0.88)
                : IsFocused
                    ? theme.AccentColor.WithOpacity(0.75)
                    : theme.BorderMid;

            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(strokeCol),
                strokeWidth: _isRecording ? 1.25f : 0.85f,
                squircle: false);
        }
        else
        {
            MacSelectorChrome.DrawInputWell(
                canvas,
                Bounds,
                radius,
                theme,
                IsFocused || _isRecording,
                IsEnabled,
                ApplyElementOpacity,
                IsHovered);

            if (_isRecording)
            {
                canvas.DrawRoundRect(
                    Bounds.Deflate(0.75f),
                    new MacCornerRadius(Math.Max(1f, radius - 0.75f)),
                    new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.14 : 0.07))),
                    squircle: true);
            }
        }

        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        MacRect clearRect = GetClearButtonRect();
        float contentLeft = Bounds.X + 10f;
        float contentRight = (!clearRect.IsEmpty ? clearRect.Left - 6f : Bounds.Right - 10f);
        float contentWidth = Math.Max(0f, contentRight - contentLeft);

        if (_isRecording)
        {
            RenderRecordingState(canvas, new MacRect(contentLeft, Bounds.Y, contentWidth, Bounds.Height), theme, fontSize);
        }
        else if (_gesture.IsEmpty)
        {
            MacTextStyle phStyle = theme.Typography.GetStyle(
                MacTypographyRole.Body,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = Math.Max(10.5f, fontSize - 0.5f),
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(Placeholder, new MacRect(contentLeft, Bounds.Y, contentWidth, Bounds.Height), phStyle);
        }
        else
        {
            RenderKeycapPills(canvas, new MacRect(contentLeft, Bounds.Y, contentWidth, Bounds.Height), theme, fontSize);
        }

        if (!clearRect.IsEmpty)
        {
            MacSelectorChrome.DrawClearPill(
                canvas,
                clearRect,
                theme,
                _isClearHovered || _isClearPressed,
                ApplyElementOpacity);
        }
    }

    private void RenderRecordingState(IMacCanvas canvas, MacRect rect, MacTheme theme, float fontSize)
    {
        if (rect.IsEmpty)
            return;

        string prompt = RecordingPrompt;
        MacColor accentText = theme.IsDark ? theme.AccentLight : theme.AccentColor;
        MacTextStyle style = theme.Typography.GetStyle(
            MacTypographyRole.Body,
            ApplyElementOpacity(accentText),
            MacTextAlignment.Start) with
        {
            FontSize = Math.Max(10.5f, fontSize - 0.5f),
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        float dotSize = 6.5f;
        float gap = 6f;
        float textW = Math.Min(Math.Max(0f, rect.Width - dotSize - gap), canvas.MeasureText(prompt, style).Width + 2f);
        float groupW = dotSize + gap + textW;
        float startX = rect.X + Math.Max(0f, (rect.Width - groupW) * 0.5f);

        double pulseAlpha = 0.50 + 0.50 * (0.5 + 0.5 * Math.Sin(_pulsePhase));
        MacRect dotRect = new(startX, rect.Y + (rect.Height - dotSize) * 0.5f, dotSize, dotSize);
        canvas.DrawEllipse(
            dotRect,
            new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(pulseAlpha))));

        if (textW > 0f)
        {
            canvas.DrawText(prompt, new MacRect(dotRect.Right + gap, rect.Y, textW, rect.Height), style);
        }
    }

    private void RenderKeycapPills(IMacCanvas canvas, MacRect rect, MacTheme theme, float fontSize)
    {
        if (rect.IsEmpty)
            return;

        IReadOnlyList<string> tokens = _gesture.GetKeycapTokens(_useMacSymbols);
        if (tokens.Count == 0)
            return;

        float pillFontSize = Math.Max(10f, fontSize - 1f);
        MacTextStyle keyStyle = theme.Typography.GetStyle(
            MacTypographyRole.Callout,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = pillFontSize,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        const float gap = 4f;
        float pillH = Math.Max(16f, Math.Min(21f, rect.Height - 6f));
        float pillRadius = theme.IsLiquidGlass ? 6f : 4.5f;
        MacCornerRadius pillCorner = new(pillRadius);

        var widths = new float[tokens.Count];
        float totalW = 0f;
        for (int i = 0; i < tokens.Count; i++)
        {
            float w = Math.Max(20f, canvas.MeasureText(tokens[i], keyStyle).Width + 10f);
            widths[i] = w;
            totalW += w;
            if (i > 0) totalW += gap;
        }

        canvas.Save();
        canvas.ClipRect(rect);

        float x = rect.X + Math.Max(0f, (rect.Width - totalW) * 0.5f);
        float y = rect.Y + (rect.Height - pillH) * 0.5f;

        MacColor capTop = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, theme.IsLiquidGlass ? 0.16 : 0.14)
            : MacColor.FromHex("#FFFFFF");
        MacColor capBottom = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, theme.IsLiquidGlass ? 0.08 : 0.09)
            : MacColor.FromHex("#F1F1F4");
        MacColor capStroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.22)
            : MacColor.FromRgba(0, 0, 0, 0.16);
        MacBoxShadow capShadow = new(
            0f,
            1f,
            1.2f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.35 : 0.10));

        for (int i = 0; i < tokens.Count; i++)
        {
            MacRect capRect = new(x, y, widths[i], pillH);
            canvas.DrawShadow(capRect, pillCorner, capShadow, squircle: true);
            canvas.DrawRoundRect(
                capRect,
                pillCorner,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(capTop), ApplyElementOpacity(capBottom)),
                stroke: ApplyElementOpacity(capStroke),
                strokeWidth: 0.8f,
                squircle: true);

            canvas.DrawText(tokens[i], capRect, keyStyle);
            x += widths[i] + gap;
        }

        canvas.Restore();
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.TextBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_customPlaceholder))
            return _customPlaceholder!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Shortcut Recorder";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        _gesture.IsEmpty ? string.Empty : _gesture.FormatDisplay(_useMacSymbols);
}

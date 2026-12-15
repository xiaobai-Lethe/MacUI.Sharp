using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Floating Apple macOS Liquid Glass or Accent circular/pill action button with multi-layer
/// soft elevation shadows, crisp specular rim lighting, optional extended label, and optional
/// top-right Apple HIG notification badge pill.
/// </summary>
public class MacFloatButton : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacFloatButton)element).OnCommandCanExecuteChanged(subscription);

    private MacIconGlyph _icon;
    private string? _label;
    private string? _badgeText;
    private float _diameter = 44f;
    private bool _useAccent;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action? Clicked;

    public MacFloatButton(
        MacIconGlyph icon = MacIconGlyph.Plus,
        string? label = null,
        float diameter = 44f,
        bool useAccent = false)
    {
        _icon = icon;
        _label = label;
        _diameter = Math.Max(28f, diameter);
        _useAccent = useAccent;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public MacIconGlyph Icon
    {
        get => _icon;
        set
        {
            if (_icon == value) return;
            _icon = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string? Label
    {
        get => _label;
        set
        {
            if (string.Equals(_label, value, StringComparison.Ordinal)) return;
            _label = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string? BadgeText
    {
        get => _badgeText;
        set
        {
            if (string.Equals(_badgeText, value, StringComparison.Ordinal)) return;
            _badgeText = value;
            InvalidateVisual();
        }
    }

    public float Diameter
    {
        get => _diameter;
        set
        {
            float clamped = Math.Max(28f, value);
            if (Math.Abs(_diameter - clamped) < 0.001f) return;
            _diameter = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool UseAccent
    {
        get => _useAccent;
        set
        {
            if (_useAccent == value) return;
            _useAccent = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional <see cref="ICommand"/> invoked when the floating button is clicked or activated via keyboard.
    /// Automatically synchronizes <see cref="MacElement.IsEnabled"/> with <see cref="ICommand.CanExecute"/>
    /// via a leak-free weak <see cref="ICommand.CanExecuteChanged"/> listener and detaches immediately when
    /// removed from the visual tree.
    /// </summary>
    public ICommand? Command
    {
        get => _command;
        set
        {
            if (ReferenceEquals(_command, value))
                return;

            DetachCommandSubscription();
            _command = value;
            if (_command != null)
            {
                AttachCommandSubscription();
                SyncCommandCanExecute();
            }
        }
    }

    /// <summary>
    /// Optional parameter passed to <see cref="Command"/> during <see cref="ICommand.CanExecute"/> and <see cref="ICommand.Execute"/>.
    /// </summary>
    public object? CommandParameter
    {
        get => _commandParameter;
        set
        {
            if (Equals(_commandParameter, value))
                return;

            _commandParameter = value;
            SyncCommandCanExecute();
        }
    }

    /// <summary>
    /// Programmatically triggers the floating action button, raising <see cref="Clicked"/> and invoking <see cref="Command"/> when enabled.
    /// </summary>
    public void Click()
    {
        if (!IsEnabled)
            return;
        Clicked?.Invoke();
        ExecuteCommand();
    }

    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        if (_command != null)
        {
            AttachCommandSubscription();
            SyncCommandCanExecute();
        }
    }

    protected override void OnDetachedFromVisualTree()
    {
        DetachCommandSubscription();
        base.OnDetachedFromVisualTree();
    }

    private void AttachCommandSubscription()
    {
        if (_command == null || _commandSubscription != null)
            return;

        _commandSubscription = new MacWeakCommandSubscription(this, _command, s_onCommandCanExecuteChanged);
    }

    private void DetachCommandSubscription()
    {
        MacWeakCommandSubscription? subscription = _commandSubscription;
        if (subscription == null)
            return;

        _commandSubscription = null;
        subscription.Detach();
    }

    private void OnCommandCanExecuteChanged(MacWeakCommandSubscription subscription)
    {
        if (!ReferenceEquals(_commandSubscription, subscription))
            return;

        SyncCommandCanExecute();
    }

    private void SyncCommandCanExecute()
    {
        ICommand? command = _command;
        if (command != null)
            IsEnabled = command.CanExecute(_commandParameter);
    }

    private void ExecuteCommand()
    {
        ICommand? command = _command;
        if (command == null)
            return;

        object? parameter = _commandParameter;
        if (command.CanExecute(parameter))
            command.Execute(parameter);
    }

    public override void OnPointerCaptureLost()
    {
        if (_pressedInside)
        {
            _pressedInside = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _pressedInside = true;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_pressedInside)
            return;

        _pressedInside = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && Bounds.Contains(e.Position))
            Click();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            e.Handled = true;
            Click();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        bool hasLabel = !string.IsNullOrWhiteSpace(_label);
        if (!hasLabel)
            return new MacSize(_diameter + Padding.Horizontal, _diameter + Padding.Vertical);

        float fontSize = Math.Max(12f, Math.Min(15f, _diameter * 0.31f));
        float iconSize = Math.Max(14f, Math.Min(20f, _diameter * 0.40f));
        MacTextStyle style = EffectiveTheme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.SemiBold
        };

        float textW = MacTextMetrics.MeasureSingleLineWidth(_label!, style);
        bool hasIcon = _icon != MacIconGlyph.None;
        float gap = hasIcon ? 8f : 0f;
        float horizontalPad = _diameter * 0.84f;
        float width = Math.Max(_diameter + 24f, (hasIcon ? iconSize : 0f) + gap + textW + horizontalPad);

        return new MacSize(width + Padding.Horizontal, _diameter + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedInside;
        bool hasLabel = !string.IsNullOrWhiteSpace(_label);

        MacRect pillRect;
        if (hasLabel)
        {
            pillRect = Bounds;
        }
        else
        {
            float d = Math.Min(Bounds.Width, Bounds.Height);
            pillRect = new MacRect(
                Bounds.X + (Bounds.Width - d) * 0.5f,
                Bounds.Y + (Bounds.Height - d) * 0.5f,
                d,
                d);
        }

        float radius = pillRect.Height * 0.5f;
        MacCornerRadius corner = new(radius);

        // 1. Focus ring halo
        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                pillRect,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: false);
        }

        // 2. Multi-layer floating macOS elevation shadows (tighten cleanly while pressed)
        if (pressed)
        {
            MacBoxShadow pressedShadow = new(
                0f,
                2f,
                6f,
                0f,
                MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.38 : 0.18));
            canvas.DrawShadow(pillRect, corner, pressedShadow, squircle: false);
        }
        else
        {
            MacColor ambientColor = _useAccent
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.42 : 0.30)
                : MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.44 : 0.16);
            MacBoxShadow ambientShadow = new(0f, 6f, 18f, 0f, ApplyElementOpacity(ambientColor));
            MacBoxShadow contactShadow = new(
                0f,
                1.5f,
                4f,
                0f,
                ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.34 : 0.12)));

            canvas.DrawShadow(pillRect, corner, ambientShadow, squircle: false);
            canvas.DrawShadow(pillRect, corner, contactShadow, squircle: false);
        }

        // 3. Liquid Glass or Vibrant Accent surface
        MacColor foreground;
        if (_useAccent)
        {
            foreground = MacButtonChrome.DrawIlluminatedAccentSurface(
                canvas,
                pillRect,
                corner,
                theme,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: false,
                drawOuterShadow: false);
        }
        else
        {
            MacColor glassTint = theme.IsDark
                ? MacColor.FromRgba(44, 48, 58, pressed ? 0.82 : IsHovered ? 0.76 : 0.68)
                : MacColor.FromRgba(255, 255, 255, pressed ? 0.72 : IsHovered ? 0.90 : 0.80);

            MacBackdropBlurStyle floatGlass = new(
                BlurRadius: 24f,
                TintColor: ApplyElementOpacity(glassTint),
                SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.30)
                    : MacColor.FromRgba(255, 255, 255, 0.94)),
                BorderThickness: 1.1f,
                NoiseOpacity: 0.02f,
                TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.38 : 0.96)));

            canvas.DrawBackdropBlur(pillRect, corner, floatGlass, squircle: false);
            canvas.DrawRoundRect(
                pillRect,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(theme.BorderMid),
                strokeWidth: 0.8f,
                squircle: false);

            foreground = theme.LabelColor;
        }

        // 4. Optically centered icon + optional label via canvas.MeasureText
        float iconSize = Math.Max(14f, Math.Min(22f, pillRect.Height * 0.42f));
        float fontSize = Math.Max(12f, Math.Min(15f, pillRect.Height * 0.31f));
        MacColor effectiveFg = ApplyElementOpacity(foreground);

        MacTextStyle labelStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.SemiBold,
            Color = effectiveFg,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        MacButtonChrome.DrawCenteredIconAndText(
            canvas,
            pillRect,
            _icon,
            _label ?? string.Empty,
            iconSize,
            gap: 8f,
            labelStyle,
            effectiveFg,
            iconStrokeWidth: 1.9f,
            horizontalPadding: 12f);

        // 5. Optional top-right macOS HIG notification badge
        if (!string.IsNullOrWhiteSpace(_badgeText))
        {
            DrawNotificationBadge(canvas, pillRect, theme, _badgeText!);
        }
    }

    private void DrawNotificationBadge(IMacCanvas canvas, MacRect pillRect, MacTheme theme, string badgeText)
    {
        MacTextStyle badgeStyle = theme.Typography.Caption2 with
        {
            FontSize = 10.5f,
            Weight = MacFontWeight.Bold,
            Color = ApplyElementOpacity(MacColor.White),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        MacSize textSize = canvas.MeasureText(badgeText, badgeStyle);
        float badgeH = 18f;
        float badgeW = Math.Max(badgeH, textSize.Width + 10f);
        float badgeX = pillRect.Right - badgeW + 3f;
        float badgeY = pillRect.Top - 3f;

        MacRect badgeRect = new(badgeX, badgeY, badgeW, badgeH);
        MacCornerRadius badgeCorner = new(badgeH * 0.5f);

        MacBoxShadow badgeShadow = new(
            0f,
            1.5f,
            4f,
            0f,
            ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.45 : 0.24)));
        canvas.DrawShadow(badgeRect, badgeCorner, badgeShadow, squircle: false);

        MacColor badgeRed = MacSystemColors.SystemRed.Resolve(theme.IsDark);
        MacColor ringBorder = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.24)
            : MacColor.White;

        canvas.DrawRoundRect(
            badgeRect,
            badgeCorner,
            MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(badgeRed.Lighten(6)),
                ApplyElementOpacity(badgeRed)),
            stroke: ApplyElementOpacity(ringBorder),
            strokeWidth: 1.4f,
            squircle: false);

        float textX = badgeRect.X + (badgeRect.Width - textSize.Width) * 0.5f;
        MacRect textRect = new(textX, badgeRect.Y, Math.Max(textSize.Width + 2f, 4f), badgeRect.Height);
        canvas.DrawText(badgeText, textRect, badgeStyle);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_label))
            return _label!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Floating Action Button";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        !string.IsNullOrWhiteSpace(_badgeText) ? _badgeText : null;
}

using System.Threading;
using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Visual appearance variants for <see cref="MacPushButton"/> matching macOS Sequoia and Liquid Glass buttons.
/// </summary>
public enum MacButtonVariant
{
    Primary = 0,
    Secondary = 1,
    Destructive = 2,
    Borderless = 3,
    Glass = 4
}

/// <summary>
/// Authentic Apple macOS push button featuring top-to-bottom accent gradients, inner top specular rims,
/// elevated drop shadows, crisp hairline borders, optional SF-style glyph, and keyboard activation.
/// </summary>
public class MacPushButton : MacElement
{
    private static readonly Action<MacElement, MacWeakCommandSubscription> s_onCommandCanExecuteChanged =
        static (element, subscription) => ((MacPushButton)element).OnCommandCanExecuteChanged(subscription);

    private string _text;
    private MacIconGlyph _icon = MacIconGlyph.None;
    private MacButtonVariant _variant = MacButtonVariant.Secondary;
    private ControlSize _size = ControlSize.Regular;
    private bool _pressedInside;
    private ICommand? _command;
    private object? _commandParameter;
    private MacWeakCommandSubscription? _commandSubscription;

    public event Action? Clicked;

    public MacPushButton(
        string text = "",
        MacButtonVariant variant = MacButtonVariant.Secondary,
        ControlSize size = ControlSize.Regular)
    {
        _text = text ?? string.Empty;
        _variant = variant;
        _size = size;
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_text, next, StringComparison.Ordinal)) return;
            _text = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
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

    public MacButtonVariant Variant
    {
        get => _variant;
        set
        {
            if (_variant == value) return;
            _variant = value;
            InvalidateVisual();
        }
    }

    public ControlSize Size
    {
        get => _size;
        set
        {
            if (_size == value) return;
            _size = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional <see cref="ICommand"/> invoked when the button is clicked or activated via keyboard.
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
    /// Programmatically activates the button, raising <see cref="Clicked"/> and invoking <see cref="Command"/> when enabled.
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
        {
            Click();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled) return;
        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            e.Handled = true;
            Click();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float height = ControlSizeMetrics.GetHeight(_size);
        // Slightly taller tactile minimum on Regular (28px) for crisp desktop ergonomics while keeping Small/Mini/Large authentic
        if (_size == ControlSize.Regular) height = 28f;
        else if (_size == ControlSize.Large) height = 34f;

        MacThickness pad = ControlSizeMetrics.GetPadding(_size);
        float fontSize = ControlSizeMetrics.GetFontSize(_size);
        float iconSize = ControlSizeMetrics.GetIconSize(_size);

        MacTextStyle style = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive
                ? MacFontWeight.SemiBold
                : MacFontWeight.Medium
        };

        float contentW = 0f;
        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(_text);

        if (hasIcon) contentW += iconSize;
        if (hasText) contentW += MacTextMetrics.MeasureSingleLineWidth(_text, style);
        if (hasIcon && hasText) contentW += 6f;

        float totalW = hasText
            ? Math.Max(height + 16f, contentW + pad.Horizontal + 6f)
            : Math.Max(height, contentW + 12f);

        return new MacSize(totalW, height);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_text))
            return _text;
        return Name ?? string.Empty;
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        bool isGlassStyle = _variant == MacButtonVariant.Glass || (theme.IsLiquidGlass && _variant == MacButtonVariant.Secondary);
        float radiusValue = _variant == MacButtonVariant.Glass || theme.IsLiquidGlass
            ? Math.Min(Bounds.Height * 0.5f, ControlSizeMetrics.GetCornerRadius(_size, isLiquidGlass: true))
            : ControlSizeMetrics.GetCornerRadius(_size, isLiquidGlass: false);
        MacCornerRadius corner = new(radiusValue);

        bool pressed = IsPressed || _pressedInside;

        // 1. Focus ring halo
        DrawFocusRing(canvas, Bounds, radiusValue);

        MacColor foreground;

        switch (_variant)
        {
            case MacButtonVariant.Primary:
            {
                MacColor top = pressed
                    ? theme.AccentDark
                    : IsHovered
                        ? theme.AccentLight.Lighten(4)
                        : theme.AccentLight;
                MacColor bottom = pressed
                    ? theme.AccentDark2
                    : IsHovered
                        ? theme.AccentColor.Lighten(3)
                        : theme.AccentColor;

                if (!pressed)
                    canvas.DrawShadow(Bounds, corner, theme.ButtonShadow, squircle: true);

                canvas.DrawRoundRect(
                    Bounds,
                    corner,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                    stroke: ApplyElementOpacity(theme.AccentDark2.WithOpacity(0.55)),
                    strokeWidth: 0.75f,
                    squircle: true);

                // Inner 1px top specular bevel rim
                MacRect inset = Bounds.Deflate(1f);
                if (!inset.IsEmpty)
                {
                    canvas.DrawRoundRect(
                        inset,
                        new MacCornerRadius(Math.Max(1f, radiusValue - 1f)),
                        fill: null,
                        stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, pressed ? 0.14 : 0.28)),
                        strokeWidth: 0.85f,
                        squircle: true);
                }

                foreground = theme.AccentForegroundColor;
                break;
            }

            case MacButtonVariant.Destructive:
            {
                MacColor baseRed = theme.DestructiveColor;
                MacColor top = pressed ? baseRed.Darken(16) : IsHovered ? baseRed.Lighten(12) : baseRed.Lighten(8);
                MacColor bottom = pressed ? baseRed.Darken(24) : IsHovered ? baseRed.Lighten(4) : baseRed;

                if (!pressed)
                    canvas.DrawShadow(Bounds, corner, theme.ButtonShadow, squircle: true);

                canvas.DrawRoundRect(
                    Bounds,
                    corner,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                    stroke: ApplyElementOpacity(baseRed.Darken(22).WithOpacity(0.65)),
                    strokeWidth: 0.75f,
                    squircle: true);

                MacRect inset = Bounds.Deflate(1f);
                if (!inset.IsEmpty)
                {
                    canvas.DrawRoundRect(
                        inset,
                        new MacCornerRadius(Math.Max(1f, radiusValue - 1f)),
                        fill: null,
                        stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.24)),
                        strokeWidth: 0.85f,
                        squircle: true);
                }

                foreground = MacColor.White;
                break;
            }

            case MacButtonVariant.Borderless:
            {
                if (pressed || IsHovered)
                {
                    MacColor bg = pressed ? theme.ControlPressedBackground : theme.ControlHoverBackground;
                    canvas.DrawRoundRect(
                        Bounds,
                        corner,
                        new MacSolidBrush(ApplyElementOpacity(bg)),
                        squircle: true);
                }

                foreground = theme.LabelColor;
                break;
            }

            case MacButtonVariant.Glass:
            {
                if (!pressed)
                    canvas.DrawShadow(Bounds, corner, theme.ButtonShadow, squircle: true);

                MacColor tint = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, pressed ? 0.18 : IsHovered ? 0.14 : 0.09)
                    : MacColor.FromRgba(255, 255, 255, pressed ? 0.56 : IsHovered ? 0.78 : 0.66);

                MacBackdropBlurStyle glassStyle = new(
                    BlurRadius: 18f,
                    TintColor: ApplyElementOpacity(tint),
                    SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.28)
                        : MacColor.FromRgba(255, 255, 255, 0.90)),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.018f,
                    TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.36 : 0.95)));

                canvas.DrawBackdropBlur(Bounds, corner, glassStyle, squircle: true);
                canvas.DrawRoundRect(
                    Bounds,
                    corner,
                    fill: null,
                    stroke: ApplyElementOpacity(theme.BorderLow),
                    strokeWidth: 0.75f,
                    squircle: true);

                foreground = theme.LabelColor;
                break;
            }

            default: // Secondary
            {
                if (isGlassStyle)
                {
                    if (!pressed)
                        canvas.DrawShadow(Bounds, corner, theme.ButtonShadow, squircle: true);

                    MacColor tint = pressed
                        ? theme.ControlPressedBackground
                        : IsHovered
                            ? theme.ControlHoverBackground
                            : theme.ControlBackground;

                    MacBackdropBlurStyle glass = new(
                        BlurRadius: 16f,
                        TintColor: ApplyElementOpacity(tint),
                        SpecularBorderColor: ApplyElementOpacity(theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.22)
                            : MacColor.FromRgba(255, 255, 255, 0.86)),
                        BorderThickness: 1f,
                        NoiseOpacity: 0.015f,
                        TopSpecularHighlight: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.28 : 0.92)));

                    canvas.DrawBackdropBlur(Bounds, corner, glass, squircle: true);
                    canvas.DrawRoundRect(
                        Bounds,
                        corner,
                        fill: null,
                        stroke: ApplyElementOpacity(theme.BorderMid),
                        strokeWidth: 0.75f,
                        squircle: true);
                }
                else
                {
                    if (!pressed)
                        canvas.DrawShadow(Bounds, corner, theme.ButtonShadow, squircle: true);

                    MacColor fillBase = pressed
                        ? theme.ControlPressedBackground
                        : IsHovered
                            ? theme.ControlHoverBackground
                            : theme.ControlBackground;

                    MacColor top = theme.IsDark ? fillBase.Lighten(6) : fillBase;
                    MacColor bottom = theme.IsDark ? fillBase : fillBase.Darken(2);

                    canvas.DrawRoundRect(
                        Bounds,
                        corner,
                        MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                        stroke: ApplyElementOpacity(theme.BorderMid),
                        strokeWidth: 0.85f,
                        squircle: true);

                    // Top specular highlight inside dark mode secondary button
                    if (theme.IsDark && !pressed)
                    {
                        MacRect inset = Bounds.Deflate(0.75f);
                        canvas.DrawRoundRect(
                            inset,
                            new MacCornerRadius(Math.Max(1f, radiusValue - 0.75f)),
                            fill: null,
                            stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.12)),
                            strokeWidth: 0.75f,
                            squircle: true);
                    }
                }

                foreground = theme.LabelColor;
                break;
            }
        }

        // Draw centered icon + label
        float fontSize = ControlSizeMetrics.GetFontSize(_size);
        float iconSize = ControlSizeMetrics.GetIconSize(_size);
        MacTextStyle textStyle = theme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = _variant == MacButtonVariant.Primary || _variant == MacButtonVariant.Destructive
                ? MacFontWeight.SemiBold
                : MacFontWeight.Medium,
            Color = ApplyElementOpacity(foreground),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        bool hasIcon = _icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(_text);

        if (hasIcon && hasText)
        {
            float measuredTextW = canvas.MeasureText(_text, textStyle).Width;
            float textW = Math.Min(Math.Max(0f, Bounds.Width - iconSize - 18f), measuredTextW);
            float gap = 6f;
            float groupW = iconSize + gap + textW;
            float startX = Bounds.X + (Bounds.Width - groupW) * 0.5f;

            MacRect iconRect = new(startX, Bounds.Y + (Bounds.Height - iconSize) * 0.5f, iconSize, iconSize);
            MacGlyphPaths.DrawGlyph(canvas, _icon, iconRect, ApplyElementOpacity(foreground), 1.6f);

            MacRect textRect = new(iconRect.Right + gap, Bounds.Y, Math.Max(0f, textW + 2f), Bounds.Height);
            canvas.DrawText(_text, textRect, textStyle with { Alignment = MacTextAlignment.Start });
        }
        else if (hasIcon)
        {
            MacRect iconRect = new(
                Bounds.X + (Bounds.Width - iconSize) * 0.5f,
                Bounds.Y + (Bounds.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);
            MacGlyphPaths.DrawGlyph(canvas, _icon, iconRect, ApplyElementOpacity(foreground), 1.65f);
        }
        else if (hasText)
        {
            canvas.DrawText(_text, Bounds.Deflate(new MacThickness(6f, 0f)), textStyle);
        }
    }
}

/// <summary>
/// Leak-free weak <see cref="ICommand.CanExecuteChanged"/> subscription bridge shared by MacUI button controls.
/// Prevents long-lived commands from retaining detached, never-attached, or closed-window buttons while still
/// forwarding live updates and supporting deterministic unsubscription on visual-tree detachment.
/// </summary>
internal sealed class MacWeakCommandSubscription
{
    private readonly WeakReference<MacElement> _targetRef;
    private readonly Action<MacElement, MacWeakCommandSubscription> _onCanExecuteChanged;
    private readonly EventHandler _handler;
    private ICommand? _command;

    public MacWeakCommandSubscription(
        MacElement target,
        ICommand command,
        Action<MacElement, MacWeakCommandSubscription> onCanExecuteChanged)
    {
        _targetRef = new WeakReference<MacElement>(target);
        _onCanExecuteChanged = onCanExecuteChanged;
        _handler = OnCanExecuteChanged;
        _command = command;
        command.CanExecuteChanged += _handler;
    }

    public void Detach()
    {
        ICommand? command = Interlocked.Exchange(ref _command, null);
        if (command != null)
            command.CanExecuteChanged -= _handler;
    }

    private void OnCanExecuteChanged(object? sender, EventArgs e)
    {
        if (Volatile.Read(ref _command) == null)
            return;

        if (_targetRef.TryGetTarget(out MacElement? target) && target != null)
        {
            _onCanExecuteChanged(target, this);
        }
        else
        {
            Detach();
        }
    }
}

using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Classic Apple macOS disclosure triangle and Sequoia circular chevron disclosure button
/// (<c>NSButton.BezelStyle.disclosure</c> / <c>roundedDisclosure</c>) with smooth 0°–90°
/// RK4 <see cref="SpringAnimation"/> rotation progress.
/// </summary>
public class MacDisclosureButton : MacElement
{
    private readonly SpringAnimation _rotationSpring;
    private bool _isExpanded;
    private bool _showCircularBezel;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private bool _pressedInside;

    public event Action<bool>? ExpandedChanged;

    public MacDisclosureButton(bool isExpanded = false, bool showCircularBezel = false)
    {
        _isExpanded = isExpanded;
        _showCircularBezel = showCircularBezel;
        _rotationSpring = new SpringAnimation(MacSprings.Snappy, isExpanded ? 1.0 : 0.0);
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            _rotationSpring.SetTarget(_isExpanded ? 1.0 : 0.0);
            InvalidateVisual();
            ExpandedChanged?.Invoke(_isExpanded);
        }
    }

    public bool ShowCircularBezel
    {
        get => _showCircularBezel;
        set
        {
            if (_showCircularBezel == value) return;
            _showCircularBezel = value;
            InvalidateMeasure();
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
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current RK4 spring-animated rotation progress in <c>[0, 1]</c>, mapping 0° (collapsed) to 90° (expanded).
    /// </summary>
    public double RotationProgress => _rotationSpring.Value;

    /// <summary>
    /// Toggles <see cref="IsExpanded"/> when enabled.
    /// </summary>
    public void Toggle()
    {
        if (!IsEnabled)
            return;
        IsExpanded = !_isExpanded;
    }

    /// <summary>
    /// Immediately snaps <see cref="RotationProgress"/> to match <see cref="IsExpanded"/>.
    /// </summary>
    public void SnapAnimation()
    {
        _rotationSpring.SnapTo(_isExpanded ? 1.0 : 0.0);
        InvalidateVisual();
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
            Toggle();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        switch (e.Key)
        {
            case MacKey.Space:
            case MacKey.Enter:
                e.Handled = true;
                Toggle();
                break;

            case MacKey.Right:
                e.Handled = true;
                IsExpanded = true;
                break;

            case MacKey.Left:
                e.Handled = true;
                IsExpanded = false;
                break;
        }
    }

    public override bool HasActiveAnimation => !_rotationSpring.IsSettled || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_rotationSpring.IsSettled)
        {
            _rotationSpring.Step(deltaTime);
            InvalidateVisual();
        }
    }

    private float GetDimension()
    {
        if (_showCircularBezel)
        {
            return _controlSize switch
            {
                Theme.ControlSize.Mini => 18f,
                Theme.ControlSize.Small => 20f,
                Theme.ControlSize.Regular => 24f,
                Theme.ControlSize.Large => 28f,
                _ => 24f
            };
        }

        return _controlSize switch
        {
            Theme.ControlSize.Mini => 16f,
            Theme.ControlSize.Small => 18f,
            Theme.ControlSize.Regular => 22f,
            Theme.ControlSize.Large => 26f,
            _ => 22f
        };
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float side = GetDimension();
        return new MacSize(side + Padding.Horizontal, side + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool pressed = IsPressed || _pressedInside;
        float side = Math.Min(Bounds.Width, Bounds.Height);
        MacRect targetRect = new(
            Bounds.X + (Bounds.Width - side) * 0.5f,
            Bounds.Y + (Bounds.Height - side) * 0.5f,
            side,
            side);

        float radius = _showCircularBezel ? side * 0.5f : Math.Min(side * 0.5f, 5f);
        MacCornerRadius corner = new(radius);

        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                targetRect,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: !_showCircularBezel);
        }

        if (_showCircularBezel)
        {
            MacButtonVariant bgVariant = theme.IsLiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary;
            MacButtonChrome.DrawButtonSurface(
                canvas,
                targetRect,
                corner,
                theme,
                bgVariant,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: false);
        }
        else
        {
            MacButtonChrome.DrawSoftHoverPill(
                canvas,
                targetRect,
                corner,
                theme,
                IsHovered,
                pressed,
                ApplyElementOpacity,
                squircle: true);
        }

        float angleDegrees = (float)(MathHelper.Clamp(_rotationSpring.Value, -0.15, 1.15) * 90.0);
        float cx = targetRect.CenterX;
        float cy = targetRect.CenterY;

        canvas.Save();
        canvas.Rotate(angleDegrees, cx, cy);

        if (_showCircularBezel)
        {
            MacColor chevronColor = pressed || IsHovered
                ? theme.LabelColor
                : theme.LabelColor.MultiplyOpacity(0.82);

            float glyphSize = side * 0.58f;
            MacRect glyphRect = new(cx - glyphSize * 0.5f + 0.4f, cy - glyphSize * 0.5f, glyphSize, glyphSize);
            MacButtonChrome.DrawChevron(
                canvas,
                glyphRect,
                MacChevronDirection.Right,
                ApplyElementOpacity(chevronColor),
                strokeWidth: side <= 18f ? 1.45f : 1.7f);
        }
        else
        {
            // Classic Apple macOS rounded equilateral disclosure triangle pointing right at 0°
            MacColor triColor = pressed
                ? theme.LabelColor
                : IsHovered
                    ? theme.LabelColor.MultiplyOpacity(0.78)
                    : theme.SecondaryLabelColor;

            float triH = Math.Max(6f, side * 0.42f);
            float triW = triH * 0.82f;
            float leftX = cx - triW * 0.42f;
            float rightX = cx + triW * 0.58f;
            float topY = cy - triH * 0.5f;
            float botY = cy + triH * 0.5f;

            var triPath = new MacVectorPath();
            triPath.MoveTo(leftX, topY + 0.9f);
            triPath.QuadTo(leftX, topY, leftX + 0.9f, topY + 0.45f);
            triPath.LineTo(rightX - 0.7f, cy - 0.55f);
            triPath.QuadTo(rightX + 0.2f, cy, rightX - 0.7f, cy + 0.55f);
            triPath.LineTo(leftX + 0.9f, botY - 0.45f);
            triPath.QuadTo(leftX, botY, leftX, botY - 0.9f);
            triPath.Close();

            canvas.DrawPath(triPath, new MacSolidBrush(ApplyElementOpacity(triColor)));
        }

        canvas.Restore();
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Button;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Disclosure";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => _isExpanded ? "Expanded" : "Collapsed";

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isExpanded;
}

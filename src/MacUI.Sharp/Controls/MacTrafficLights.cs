using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS window traffic light controls (Close, Minimize, Zoom/Maximize)
/// with 12px circles, 8px spacing, hairline borders, inactive dimmed state, and group-hover glyphs.
/// </summary>
public class MacTrafficLights : MacElement
{
    public const float CircleDiameter = 12f;
    public const float CircleSpacing = 8f;

    private bool _isWindowActive = true;
    private bool _canMinimize = true;
    private bool _canMinimizeExplicit;
    private bool _canMaximize = true;
    private bool _canMaximizeExplicit;
    private int _pressedButtonIndex = -1;
    private int _hoveredButtonIndex = -1;

    public event Action? CloseClicked;
    public event Action? MinimizeClicked;
    public event Action? MaximizeClicked;

    public MacTrafficLights()
    {
        Width = CircleDiameter * 3f + CircleSpacing * 2f; // 52px
        Height = CircleDiameter + 4f; // 16px generous vertical hit target
        Cursor = MacCursorType.Arrow;
    }

    public bool IsWindowActive
    {
        get => _isWindowActive;
        set
        {
            if (_isWindowActive == value) return;
            _isWindowActive = value;
            InvalidateVisual();
        }
    }

    public bool CanMinimize
    {
        get => _canMinimizeExplicit ? _canMinimize : (MacWindowRoot.FindFor(this)?.CanMinimize ?? _canMinimize);
        set
        {
            bool prev = CanMinimize;
            _canMinimizeExplicit = true;
            _canMinimize = value;
            if (!_canMinimize && _pressedButtonIndex == 1)
                _pressedButtonIndex = -1;
            if (prev != value)
                InvalidateVisual();
        }
    }

    public bool CanMaximize
    {
        get => _canMaximizeExplicit ? _canMaximize : (MacWindowRoot.FindFor(this)?.CanMaximize ?? _canMaximize);
        set
        {
            bool prev = CanMaximize;
            _canMaximizeExplicit = true;
            _canMaximize = value;
            if (!_canMaximize && _pressedButtonIndex == 2)
                _pressedButtonIndex = -1;
            if (prev != value)
                InvalidateVisual();
        }
    }

    private bool IsButtonEnabled(int index) =>
        index switch
        {
            0 => true,
            1 => CanMinimize,
            2 => CanMaximize,
            _ => false
        };

    private MacRect GetCircleRect(int index)
    {
        float y = Bounds.Y + (Bounds.Height - CircleDiameter) * 0.5f;
        float x = Bounds.X + index * (CircleDiameter + CircleSpacing);
        return new MacRect(x, y, CircleDiameter, CircleDiameter);
    }

    private int HitTestButton(MacPoint point)
    {
        for (int i = 0; i < 3; i++)
        {
            MacRect rect = GetCircleRect(i).Inflate(2f, 2f);
            if (rect.Contains(point))
                return i;
        }
        return -1;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        int idx = HitTestButton(e.Position);
        if (idx >= 0 && !IsButtonEnabled(idx))
            idx = -1;
        if (_hoveredButtonIndex != idx)
        {
            _hoveredButtonIndex = idx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        _hoveredButtonIndex = -1;
        InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int idx = HitTestButton(e.Position);
        if (idx >= 0 && IsButtonEnabled(idx))
        {
            _pressedButtonIndex = idx;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedButtonIndex < 0)
            return;

        int releasedIdx = HitTestButton(e.Position);
        int clicked = _pressedButtonIndex;
        _pressedButtonIndex = -1;
        e.Handled = true;
        InvalidateVisual();

        if (releasedIdx == clicked && IsEnabled && IsButtonEnabled(clicked))
        {
            switch (clicked)
            {
                case 0:
                    CloseClicked?.Invoke();
                    break;
                case 1:
                    MinimizeClicked?.Invoke();
                    break;
                case 2:
                    MaximizeClicked?.Invoke();
                    break;
            }
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_pressedButtonIndex >= 0 || _hoveredButtonIndex >= 0)
        {
            _pressedButtonIndex = -1;
            _hoveredButtonIndex = -1;
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize) =>
        new(CircleDiameter * 3f + CircleSpacing * 2f, CircleDiameter + 4f);

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        bool showColor = _isWindowActive || IsHovered;

        for (int i = 0; i < 3; i++)
        {
            MacRect circle = GetCircleRect(i);
            bool buttonEnabled = IsButtonEnabled(i);
            bool buttonActiveColor = buttonEnabled && showColor;
            MacColor fill;
            MacColor border;
            MacColor glyphColor;

            if (!buttonActiveColor)
            {
                fill = MacSystemColors.TrafficLightInactive.Resolve(theme.IsDark);
                border = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.08)
                    : MacColor.FromRgba(0, 0, 0, 0.12);
                glyphColor = MacColor.Transparent;
            }
            else
            {
                switch (i)
                {
                    case 0:
                        fill = MacColor.FromHex("#FF5F56");
                        border = MacColor.FromHex("#E0443E");
                        glyphColor = MacColor.FromRgba(77, 0, 0, 0.72);
                        break;
                    case 1:
                        fill = MacColor.FromHex("#FFBD2E");
                        border = MacColor.FromHex("#DEA123");
                        glyphColor = MacColor.FromRgba(153, 87, 0, 0.78);
                        break;
                    default:
                        fill = MacColor.FromHex("#27C93F");
                        border = MacColor.FromHex("#1AAB29");
                        glyphColor = MacColor.FromRgba(0, 101, 0, 0.78);
                        break;
                }

                if (_pressedButtonIndex == i)
                {
                    fill = fill.Darken(18);
                }
            }

            // Subtle top-light fill + crisp 0.75px macOS ring
            canvas.DrawEllipse(
                circle,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 0.75f);

            // Subtle inner specular highlight dot on active dots
            if (buttonActiveColor)
            {
                MacRect specular = new(circle.X + 2.2f, circle.Y + 1.4f, circle.Width - 4.4f, 3.2f);
                canvas.DrawEllipse(
                    specular,
                    new MacSolidBrush(ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.24))));
            }

            // Group-hover glyphs (×, −, +) matching native macOS AppKit traffic lights
            if (IsHovered && buttonEnabled && glyphColor.A > 0)
            {
                DrawTrafficGlyph(canvas, i, circle, ApplyElementOpacity(glyphColor));
            }
        }
    }

    private static void DrawTrafficGlyph(IMacCanvas canvas, int index, MacRect circle, MacColor color)
    {
        float cx = circle.CenterX;
        float cy = circle.CenterY;

        switch (index)
        {
            case 0: // × close
                canvas.DrawLine(new MacPoint(cx - 2.6f, cy - 2.6f), new MacPoint(cx + 2.6f, cy + 2.6f), color, 1.25f, roundCap: true);
                canvas.DrawLine(new MacPoint(cx + 2.6f, cy - 2.6f), new MacPoint(cx - 2.6f, cy + 2.6f), color, 1.25f, roundCap: true);
                break;

            case 1: // − minimize
                canvas.DrawLine(new MacPoint(cx - 3.1f, cy), new MacPoint(cx + 3.1f, cy), color, 1.3f, roundCap: true);
                break;

            case 2: // + zoom / fullscreen
                canvas.DrawLine(new MacPoint(cx - 3.0f, cy), new MacPoint(cx + 3.0f, cy), color, 1.25f, roundCap: true);
                canvas.DrawLine(new MacPoint(cx, cy - 3.0f), new MacPoint(cx, cy + 3.0f), color, 1.25f, roundCap: true);
                break;
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Window Controls";
    }
}

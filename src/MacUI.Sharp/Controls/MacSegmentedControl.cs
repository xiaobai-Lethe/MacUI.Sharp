using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS segmented control (<c>NSSegmentedControl</c>) with recessed pill track,
/// RK4 spring-animated sliding elevated selection capsule, subtle inter-segment hairline dividers,
/// and keyboard arrow support.
/// </summary>
public class MacSegmentedControl : MacElement
{
    private readonly List<string> _segments = new();
    private readonly SpringAnimation _thumbSpring;
    private int _selectedIndex;
    private int _hoveredIndex = -1;
    private ControlSize _size = ControlSize.Regular;

    public event Action<int>? SelectedIndexChanged;

    public MacSegmentedControl(params string[] segments)
    {
        _thumbSpring = new SpringAnimation(MacSprings.Snappy, 0.0);
        if (segments != null && segments.Length > 0)
        {
            _segments.AddRange(segments);
            _selectedIndex = 0;
        }
        else
        {
            _selectedIndex = -1;
        }

        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public IReadOnlyList<string> Segments => _segments;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set => Select(value);
    }

    /// <summary>
    /// Current spring-animated thumb index position used for smooth sliding capsule rendering.
    /// </summary>
    public double AnimatedThumbIndex => _thumbSpring.Value;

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

    public MacSegmentedControl SetSegments(params string[] segments)
    {
        return SetSegments((IEnumerable<string>)segments);
    }

    public MacSegmentedControl SetSegments(IEnumerable<string> segments)
    {
        if (segments == null) throw new ArgumentNullException(nameof(segments));
        _segments.Clear();
        _segments.AddRange(segments);

        if (_segments.Count == 0)
        {
            _selectedIndex = -1;
            _thumbSpring.SnapTo(0.0);
        }
        else
        {
            _selectedIndex = MathHelper.Clamp(_selectedIndex, 0, _segments.Count - 1);
            _thumbSpring.SnapTo(_selectedIndex);
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacSegmentedControl AddSegment(string label)
    {
        _segments.Add(label ?? string.Empty);
        if (_segments.Count == 1)
        {
            _selectedIndex = 0;
            _thumbSpring.SnapTo(0.0);
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void Select(int index)
    {
        if (_segments.Count == 0)
            return;

        int clamped = MathHelper.Clamp(index, 0, _segments.Count - 1);
        if (_selectedIndex == clamped)
            return;

        _selectedIndex = clamped;
        _thumbSpring.SetTarget(_selectedIndex);
        InvalidateVisual();
        SelectedIndexChanged?.Invoke(_selectedIndex);
    }

    public void SnapAnimation()
    {
        _thumbSpring.SnapTo(Math.Max(0, _selectedIndex));
        InvalidateVisual();
    }

    private int HitTestSegment(MacPoint point)
    {
        if (_segments.Count == 0 || !Bounds.Contains(point))
            return -1;

        float segW = Bounds.Width / _segments.Count;
        int idx = (int)((point.X - Bounds.X) / Math.Max(1f, segW));
        return MathHelper.Clamp(idx, 0, _segments.Count - 1);
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        int idx = HitTestSegment(e.Position);
        if (_hoveredIndex != idx)
        {
            _hoveredIndex = idx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int idx = HitTestSegment(e.Position);
        if (idx >= 0)
        {
            Select(idx);
            e.Handled = true;
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _segments.Count == 0)
            return;

        switch (e.Key)
        {
            case MacKey.Left:
                Select(_selectedIndex - 1);
                e.Handled = true;
                break;
            case MacKey.Right:
                Select(_selectedIndex + 1);
                e.Handled = true;
                break;
            case MacKey.Home:
                Select(0);
                e.Handled = true;
                break;
            case MacKey.End:
                Select(_segments.Count - 1);
                e.Handled = true;
                break;
        }
    }

    public override bool HasActiveAnimation => !_thumbSpring.IsSettled || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_thumbSpring.IsSettled)
        {
            _thumbSpring.Step(deltaTime);
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float height = _size switch
        {
            ControlSize.Mini => 20f,
            ControlSize.Small => 24f,
            ControlSize.Regular => 28f,
            ControlSize.Large => 34f,
            _ => 28f
        };

        if (_segments.Count == 0)
            return new MacSize(80f, height);

        float fontSize = ControlSizeMetrics.GetFontSize(_size);
        MacTextStyle style = EffectiveTheme.Typography.Body with
        {
            FontSize = fontSize,
            Weight = MacFontWeight.Medium
        };

        float maxSegW = 54f;
        for (int i = 0; i < _segments.Count; i++)
        {
            float w = MacTextMetrics.MeasureSingleLineWidth(_segments[i], style) + 26f;
            if (w > maxSegW) maxSegW = w;
        }

        float totalW = maxSegW * _segments.Count + 4f;
        if (!float.IsInfinity(availableSize.Width))
            totalW = Math.Min(availableSize.Width, totalW);

        return new MacSize(totalW, height);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (_segments.Count == 0 || Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float trackRadiusVal = theme.IsLiquidGlass
            ? Bounds.Height * 0.5f
            : ControlSizeMetrics.GetCornerRadius(_size, isLiquidGlass: false) + 1.5f;
        MacCornerRadius trackCorner = new(trackRadiusVal);

        // Focus ring halo
        if (IsFocused && IsEnabled)
        {
            canvas.DrawRoundRect(
                Bounds.Inflate(2.5f, 2.5f),
                new MacCornerRadius(trackRadiusVal + 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 3f,
                squircle: !theme.IsLiquidGlass);
        }

        // Recessed macOS segmented track well
        MacColor trackBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.09)
            : MacColor.FromRgba(0, 0, 0, 0.065);

        canvas.DrawRoundRect(
            Bounds,
            trackCorner,
            new MacSolidBrush(ApplyElementOpacity(trackBg)),
            stroke: ApplyElementOpacity(theme.BorderLow),
            strokeWidth: 0.75f,
            squircle: !theme.IsLiquidGlass);

        canvas.DrawShadow(Bounds, trackCorner, theme.ControlRecessedShadow, squircle: !theme.IsLiquidGlass);

        float inset = 2.5f;
        float innerW = Math.Max(0f, Bounds.Width - inset * 2f);
        float innerH = Math.Max(0f, Bounds.Height - inset * 2f);
        float segW = innerW / _segments.Count;

        // Vertical hairline dividers between non-adjacent unselected segments
        double animIdx = _thumbSpring.Value;
        for (int i = 1; i < _segments.Count; i++)
        {
            double distLeft = Math.Abs(animIdx - (i - 1));
            double distRight = Math.Abs(animIdx - i);
            double proximity = Math.Min(distLeft, distRight);
            double sepOpacity = MathHelper.Clamp((proximity - 0.35) / 0.45, 0.0, 1.0);

            if (sepOpacity > 0.04)
            {
                float sx = Bounds.X + inset + i * segW;
                canvas.DrawLine(
                    new MacPoint(sx, Bounds.Top + 6f),
                    new MacPoint(sx, Bounds.Bottom - 6f),
                    ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(sepOpacity)),
                    1f,
                    roundCap: true);
            }
        }

        // Sliding elevated selection thumb
        if (_selectedIndex >= 0 && _selectedIndex < _segments.Count)
        {
            float clampedAnim = (float)MathHelper.Clamp(animIdx, -0.05, _segments.Count - 0.95);
            float thumbX = Bounds.X + inset + clampedAnim * segW;
            MacRect thumbRect = new(thumbX, Bounds.Y + inset, segW, innerH);
            float thumbRadiusVal = theme.IsLiquidGlass
                ? innerH * 0.5f
                : Math.Max(3f, trackRadiusVal - inset);
            MacCornerRadius thumbCorner = new(thumbRadiusVal);

            MacBoxShadow thumbShadow = new(
                0f,
                1f,
                3f,
                0f,
                MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.36 : 0.14));
            canvas.DrawShadow(thumbRect, thumbCorner, thumbShadow, squircle: !theme.IsLiquidGlass);

            if (theme.IsLiquidGlass)
            {
                MacColor glassThumb = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.22)
                    : MacColor.FromRgba(255, 255, 255, 0.92);
                MacColor glassRim = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.30)
                    : MacColor.FromRgba(255, 255, 255, 0.98);

                canvas.DrawRoundRect(
                    thumbRect,
                    thumbCorner,
                    new MacSolidBrush(ApplyElementOpacity(glassThumb)),
                    stroke: ApplyElementOpacity(glassRim),
                    strokeWidth: 0.85f,
                    squircle: false);
            }
            else
            {
                MacColor thumbTop = theme.IsDark ? MacColor.FromHex("#636366") : MacColor.White;
                MacColor thumbBottom = theme.IsDark ? MacColor.FromHex("#555558") : MacColor.FromHex("#FAFAFC");
                MacColor thumbStroke = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.12)
                    : MacColor.FromRgba(0, 0, 0, 0.08);

                canvas.DrawRoundRect(
                    thumbRect,
                    thumbCorner,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(thumbTop), ApplyElementOpacity(thumbBottom)),
                    stroke: ApplyElementOpacity(thumbStroke),
                    strokeWidth: 0.75f,
                    squircle: true);
            }
        }

        // Segment labels
        float fontSize = ControlSizeMetrics.GetFontSize(_size);
        for (int i = 0; i < _segments.Count; i++)
        {
            MacRect segRect = new(Bounds.X + inset + i * segW, Bounds.Y + inset, segW, innerH);
            bool selected = i == _selectedIndex;
            bool hovered = i == _hoveredIndex && !selected;

            MacColor textColor = selected
                ? theme.LabelColor
                : hovered
                    ? theme.LabelColor.MultiplyOpacity(0.85)
                    : theme.SecondaryLabelColor;

            MacTextStyle style = theme.Typography.GetStyle(
                MacTypographyRole.Body,
                ApplyElementOpacity(textColor),
                MacTextAlignment.Center) with
            {
                FontSize = fontSize,
                Weight = selected ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center
            };

            canvas.DrawText(_segments[i], segRect.Deflate(new MacThickness(6f, 0f)), style);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Tab;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Segmented Control";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        _selectedIndex >= 0 && _selectedIndex < _segments.Count ? _segments[_selectedIndex] : null;
}

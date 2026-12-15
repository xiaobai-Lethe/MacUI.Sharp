using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS star rating indicator (<c>NSLevelIndicator</c> rating style) featuring crisp
/// 5-point vector stars, clipped half-star rendering, interactive hover preview, pointer drag, and keyboard nudging.
/// </summary>
public class MacRatingIndicator : MacElement
{
    private double _value;
    private int _maxRating = 5;
    private bool _allowHalfStars = true;
    private bool _isReadOnly;
    private float _starSize = 18f;
    private float _starSpacing = 4f;
    private MacColor? _activeColor;
    private MacColor? _inactiveColor;

    private double? _hoverPreviewValue;
    private bool _isDragging;

    public event Action<double>? ValueChanged;

    public MacRatingIndicator(double value = 0d, int maxRating = 5, bool allowHalfStars = true)
    {
        _maxRating = Math.Max(1, maxRating);
        _allowHalfStars = allowHalfStars;
        _value = MathHelper.Clamp(value, 0d, _maxRating);
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public double Value
    {
        get => _value;
        set
        {
            double clamped = MathHelper.Clamp(value, 0d, _maxRating);
            if (MathHelper.Approximately(_value, clamped)) return;
            _value = clamped;
            InvalidateVisual();
            ValueChanged?.Invoke(_value);
        }
    }

    public int MaxRating
    {
        get => _maxRating;
        set
        {
            int clamped = Math.Max(1, value);
            if (_maxRating == clamped) return;
            _maxRating = clamped;
            if (_value > _maxRating)
            {
                _value = _maxRating;
                ValueChanged?.Invoke(_value);
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool AllowHalfStars
    {
        get => _allowHalfStars;
        set
        {
            if (_allowHalfStars == value) return;
            _allowHalfStars = value;
            InvalidateVisual();
        }
    }

    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (_isReadOnly == value) return;
            _isReadOnly = value;
            IsFocusable = !_isReadOnly;
            Cursor = _isReadOnly ? MacCursorType.Arrow : MacCursorType.Hand;
            if (_isReadOnly)
            {
                _hoverPreviewValue = null;
                _isDragging = false;
            }
            InvalidateVisual();
        }
    }

    public float StarSize
    {
        get => _starSize;
        set
        {
            float clamped = Math.Max(10f, value);
            if (MathHelper.Approximately(_starSize, clamped)) return;
            _starSize = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float StarSpacing
    {
        get => _starSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_starSpacing, clamped)) return;
            _starSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacColor? ActiveColor
    {
        get => _activeColor;
        set
        {
            if (_activeColor == value) return;
            _activeColor = value;
            InvalidateVisual();
        }
    }

    public MacColor? InactiveColor
    {
        get => _inactiveColor;
        set
        {
            if (_inactiveColor == value) return;
            _inactiveColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current rating value being hovered during interactive preview, or null when not hovering.
    /// </summary>
    public double? HoverPreviewValue => _hoverPreviewValue;

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_isReadOnly || !IsEnabled)
            return;

        double rated = ComputeRatingFromPointer(e.Position.X);
        if (_isDragging)
        {
            _hoverPreviewValue = null;
            Value = rated;
            e.Handled = true;
            return;
        }

        if (!_hoverPreviewValue.HasValue || !MathHelper.Approximately(_hoverPreviewValue.Value, rated))
        {
            _hoverPreviewValue = rated;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoverPreviewValue.HasValue)
        {
            _hoverPreviewValue = null;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || _isReadOnly || !IsEnabled)
            return;

        _isDragging = true;
        _hoverPreviewValue = null;
        Value = ComputeRatingFromPointer(e.Position.X);
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _isDragging || _hoverPreviewValue.HasValue;
        _isDragging = false;
        _hoverPreviewValue = null;
        if (changed)
            InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (_isReadOnly || !IsEnabled)
            return;

        double step = _allowHalfStars ? 0.5d : 1.0d;
        switch (e.Key)
        {
            case MacKey.Left:
            case MacKey.Down:
                Value -= step;
                e.Handled = true;
                break;
            case MacKey.Right:
            case MacKey.Up:
                Value += step;
                e.Handled = true;
                break;
            case MacKey.Home:
                Value = 0d;
                e.Handled = true;
                break;
            case MacKey.End:
                Value = _maxRating;
                e.Handled = true;
                break;
            case MacKey.D0:
                Value = 0d;
                e.Handled = true;
                break;
            case MacKey.D1:
            case MacKey.D2:
            case MacKey.D3:
            case MacKey.D4:
            case MacKey.D5:
            case MacKey.D6:
            case MacKey.D7:
            case MacKey.D8:
            case MacKey.D9:
                Value = Math.Min(_maxRating, (int)(e.Key - MacKey.D0));
                e.Handled = true;
                break;
        }
    }

    private double ComputeRatingFromPointer(float pointerX)
    {
        MacRect inner = Bounds.Deflate(Padding);
        float step = _starSize + _starSpacing;
        float relX = pointerX - inner.X;

        if (relX <= _starSize * 0.12f)
            return 0d;

        int index = (int)Math.Floor(relX / step);
        if (index >= _maxRating)
            return _maxRating;
        if (index < 0)
            return 0d;

        float localInStar = relX - index * step;
        if (_allowHalfStars)
        {
            return localInStar <= _starSize * 0.5f
                ? index + 0.5d
                : index + 1.0d;
        }

        return index + 1.0d;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = _maxRating * _starSize + Math.Max(0, _maxRating - 1) * _starSpacing;
        return new MacSize(w + Padding.Horizontal, _starSize + 4f + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        float totalW = _maxRating * _starSize + Math.Max(0, _maxRating - 1) * _starSpacing;
        float y = inner.Y + (inner.Height - _starSize) * 0.5f;

        if (IsFocused && !_isReadOnly && IsEnabled)
        {
            MacRect focusRect = new MacRect(inner.X, y, Math.Min(inner.Width, totalW), _starSize).Inflate(3f, 2f);
            canvas.DrawRoundRect(
                focusRect,
                new MacCornerRadius(6f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f,
                squircle: true);
        }

        bool isPreview = !_isReadOnly && _hoverPreviewValue.HasValue && !_isDragging;
        double displayedValue = isPreview ? _hoverPreviewValue!.Value : _value;

        MacColor starBase = _activeColor ?? (theme.IsDark ? MacColor.FromHex("#FF9F0A") : MacColor.FromHex("#FF9500"));
        MacColor starTop = isPreview ? starBase.Lighten(26) : starBase.Lighten(18);
        MacColor starBottom = isPreview ? starBase.Lighten(6) : starBase.Darken(4);
        MacColor starStroke = starBase.Darken(16).WithOpacity(0.65);

        MacColor emptyFill = _inactiveColor ?? (theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.12)
            : MacColor.FromRgba(0, 0, 0, 0.09));
        MacColor emptyStroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.24)
            : MacColor.FromRgba(0, 0, 0, 0.22);

        float step = _starSize + _starSpacing;
        MacBrush activeBrush = MacLinearGradientBrush.Vertical(
            ApplyElementOpacity(starTop),
            ApplyElementOpacity(starBottom));
        MacBrush emptyBrush = new MacSolidBrush(ApplyElementOpacity(emptyFill));

        for (int i = 0; i < _maxRating; i++)
        {
            float sx = inner.X + i * step;
            MacRect starRect = new(sx, y, _starSize, _starSize);
            MacVectorPath starPath = CreateStarPath(starRect);

            // Base unfilled star silhouette
            canvas.DrawPath(
                starPath,
                emptyBrush,
                stroke: ApplyElementOpacity(emptyStroke),
                strokeWidth: 0.9f,
                roundCap: true);

            double fillFraction = MathHelper.Clamp(displayedValue - i, 0d, 1d);
            if (fillFraction >= 0.999d)
            {
                canvas.DrawPath(
                    starPath,
                    activeBrush,
                    stroke: ApplyElementOpacity(starStroke),
                    strokeWidth: 0.85f,
                    roundCap: true);
            }
            else if (fillFraction > 0.001d)
            {
                // Half-star / partial star clipped cleanly to exact horizontal fraction
                MacRect clip = new(starRect.X, starRect.Y - 1f, starRect.Width * (float)fillFraction, starRect.Height + 2f);
                canvas.Save();
                canvas.ClipRect(clip);
                canvas.DrawPath(
                    starPath,
                    activeBrush,
                    stroke: ApplyElementOpacity(starStroke),
                    strokeWidth: 0.85f,
                    roundCap: true);
                canvas.Restore();
            }
        }
    }

    private static MacVectorPath CreateStarPath(MacRect rect)
    {
        float cx = rect.CenterX;
        float cy = rect.CenterY + rect.Height * 0.03f; // Optical vertical centering for 5-point star
        float outerR = Math.Min(rect.Width, rect.Height) * 0.47f;
        float innerR = outerR * 0.41f;

        var path = new MacVectorPath();
        for (int k = 0; k < 10; k++)
        {
            double angle = -Math.PI * 0.5 + k * (Math.PI / 5.0);
            float r = (k % 2 == 0) ? outerR : innerR;
            float px = cx + (float)Math.Cos(angle) * r;
            float py = cy + (float)Math.Sin(angle) * r;

            if (k == 0)
                path.MoveTo(px, py);
            else
                path.LineTo(px, py);
        }

        path.Close();
        return path;
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Slider;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Rating";
    }

    public override string? GetAccessibilityValue() =>
        string.Format(
            CultureInfo.InvariantCulture,
            "{0:0.##}/{1}",
            _value,
            _maxRating);
}

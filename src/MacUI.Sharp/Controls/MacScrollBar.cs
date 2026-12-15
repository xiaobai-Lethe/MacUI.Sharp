using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Slim, auto-hiding macOS overlay capsule scrollbar supporting both vertical and horizontal orientations,
/// thumb dragging, and track jumping.
/// </summary>
public class MacScrollBar : MacElement
{
    private MacOrientation _orientation = MacOrientation.Vertical;
    private float _viewportSize;
    private float _extentSize;
    private float _offset;
    private bool _autoHide = true;

    private bool _isDragging;
    private float _dragStartAxis;
    private float _dragStartOffset;
    private float _visibilityAlpha = 0.85f;
    private double _idleTimer;

    public event Action<float>? OffsetChanged;

    public MacScrollBar()
    {
        Width = 10f;
        Cursor = MacCursorType.Arrow;
    }

    public MacOrientation Orientation
    {
        get => _orientation;
        set
        {
            if (_orientation == value) return;
            _orientation = value;

            if (_orientation == MacOrientation.Horizontal)
            {
                if (Width.HasValue && MathHelper.Approximately(Width.Value, 10f))
                    Width = null;
                if (!Height.HasValue)
                    Height = 10f;
            }
            else
            {
                if (Height.HasValue && MathHelper.Approximately(Height.Value, 10f))
                    Height = null;
                if (!Width.HasValue)
                    Width = 10f;
            }

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float ViewportSize
    {
        get => _viewportSize;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_viewportSize, clamped)) return;
            _viewportSize = clamped;
            ClampOffset();
            InvalidateVisual();
        }
    }

    public float ExtentSize
    {
        get => _extentSize;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_extentSize, clamped)) return;
            _extentSize = clamped;
            ClampOffset();
            InvalidateVisual();
        }
    }

    public float Offset
    {
        get => _offset;
        set
        {
            float clamped = MathHelper.Clamp(value, 0f, MaxOffset);
            if (MathHelper.Approximately(_offset, clamped)) return;
            _offset = clamped;
            WakeOverlay();
            InvalidateVisual();
            OffsetChanged?.Invoke(_offset);
        }
    }

    public float MaxOffset => Math.Max(0f, _extentSize - _viewportSize);

    public bool CanScroll => MaxOffset > 0.5f;

    public bool AutoHide
    {
        get => _autoHide;
        set
        {
            if (_autoHide == value) return;
            _autoHide = value;
            if (!_autoHide)
                _visibilityAlpha = 1f;
            InvalidateVisual();
        }
    }

    public bool IsDragging => _isDragging;

    public override bool HasActiveAnimation
    {
        get
        {
            if (!CanScroll || !_autoHide)
                return false;
            if (IsHovered || _isDragging)
                return _visibilityAlpha < 0.999f;
            return _visibilityAlpha > 0.221f && _idleTimer < 2.2d;
        }
    }

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (!CanScroll)
            return null;
        if (!_autoHide)
            return null;
        if (IsHovered || _isDragging)
            return _visibilityAlpha < 0.999f ? 0.0 : (double?)null;
        if (_visibilityAlpha > 0.221f && _idleTimer < 2.2d)
        {
            if (_idleTimer < 1.2d)
                return Math.Max(0.02, 1.2d - _idleTimer);
            return 0.0;
        }
        return null;
    }

    /// <summary>
    /// Temporarily reveals the overlay scrollbar following scroll activity.
    /// </summary>
    public void WakeOverlay()
    {
        _visibilityAlpha = 1f;
        _idleTimer = 0d;
        InvalidateVisual();
    }

    public override void OnPointerEntered(MacPointerEventArgs e)
    {
        WakeOverlay();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !CanScroll || !IsEnabled)
            return;

        float axisPos = _orientation == MacOrientation.Horizontal ? e.Position.X : e.Position.Y;
        MacRect thumbRect = ComputeThumbRect();
        if (thumbRect.Contains(e.Position))
        {
            _isDragging = true;
            _dragStartAxis = axisPos;
            _dragStartOffset = _offset;
            WakeOverlay();
            e.Handled = true;
            return;
        }

        // Click on track jumps smoothly toward clicked position
        float clickRatio;
        if (_orientation == MacOrientation.Horizontal)
        {
            float trackW = Math.Max(1f, Bounds.Width - thumbRect.Width);
            clickRatio = MathHelper.Clamp((e.Position.X - Bounds.Left - thumbRect.Width * 0.5f) / trackW, 0f, 1f);
        }
        else
        {
            float trackH = Math.Max(1f, Bounds.Height - thumbRect.Height);
            clickRatio = MathHelper.Clamp((e.Position.Y - Bounds.Top - thumbRect.Height * 0.5f) / trackH, 0f, 1f);
        }

        Offset = clickRatio * MaxOffset;
        _isDragging = true;
        _dragStartAxis = axisPos;
        _dragStartOffset = _offset;
        e.Handled = true;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isDragging || !CanScroll)
            return;

        MacRect thumbRect = ComputeThumbRect();
        float axisPos = _orientation == MacOrientation.Horizontal ? e.Position.X : e.Position.Y;
        float trackScrollable = _orientation == MacOrientation.Horizontal
            ? Math.Max(1f, Bounds.Width - thumbRect.Width)
            : Math.Max(1f, Bounds.Height - thumbRect.Height);
        float deltaAxis = axisPos - _dragStartAxis;
        float deltaOffset = (deltaAxis / trackScrollable) * MaxOffset;
        Offset = _dragStartOffset + deltaOffset;
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            _dragStartAxis = 0f;
            _dragStartOffset = 0f;
            _idleTimer = 0d;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_isDragging)
        {
            _isDragging = false;
            _dragStartAxis = 0f;
            _dragStartOffset = 0f;
            _idleTimer = 0d;
            InvalidateVisual();
        }
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_autoHide || !CanScroll)
            return;

        if (IsHovered || _isDragging)
        {
            if (_visibilityAlpha < 1f)
            {
                _visibilityAlpha = Math.Min(1f, _visibilityAlpha + (float)(deltaTime * 6.0));
                InvalidateVisual();
            }
            _idleTimer = 0d;
            return;
        }

        double prevIdle = _idleTimer;
        _idleTimer += deltaTime;
        if (_idleTimer > 1.2 && _visibilityAlpha > 0.22f)
        {
            double fadeDt = prevIdle >= 1.2 ? deltaTime : (_idleTimer - 1.2);
            _visibilityAlpha = Math.Max(0.22f, _visibilityAlpha - (float)(fadeDt * 2.2));
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        if (_orientation == MacOrientation.Horizontal)
        {
            float w = float.IsInfinity(availableSize.Width) ? 120f : availableSize.Width;
            return new MacSize(w, 10f);
        }

        float h = float.IsInfinity(availableSize.Height) ? 120f : availableSize.Height;
        return new MacSize(10f, h);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (!CanScroll || Bounds.IsEmpty)
            return;

        float alpha = _autoHide ? _visibilityAlpha : 1f;
        if (alpha <= 0.01f)
            return;

        MacTheme theme = EffectiveTheme;
        bool active = IsHovered || _isDragging;
        bool horizontal = _orientation == MacOrientation.Horizontal;

        // Subtle track sheen when hovered or dragged
        if (active)
        {
            MacColor trackColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.06 * alpha)
                : MacColor.FromRgba(0, 0, 0, 0.05 * alpha);
            float trackRadius = (horizontal ? Bounds.Height : Bounds.Width) * 0.5f;
            canvas.DrawRoundRect(
                Bounds,
                new MacCornerRadius(trackRadius),
                new MacSolidBrush(ApplyElementOpacity(trackColor)),
                squircle: false);
        }

        MacRect thumb = ComputeThumbRect();
        if (thumb.IsEmpty)
            return;

        double thumbOpacity = active ? 0.54 : 0.34;
        MacColor thumbColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, thumbOpacity * alpha)
            : MacColor.FromRgba(0, 0, 0, thumbOpacity * alpha);

        MacColor rimColor = theme.IsDark
            ? MacColor.FromRgba(0, 0, 0, 0.25 * alpha)
            : MacColor.FromRgba(255, 255, 255, 0.35 * alpha);

        float thumbRadius = (horizontal ? thumb.Height : thumb.Width) * 0.5f;
        canvas.DrawRoundRect(
            thumb,
            new MacCornerRadius(thumbRadius),
            new MacSolidBrush(ApplyElementOpacity(thumbColor)),
            stroke: ApplyElementOpacity(rimColor),
            strokeWidth: 0.75f,
            squircle: false);
    }

    private MacRect ComputeThumbRect()
    {
        if (_orientation == MacOrientation.Horizontal)
        {
            float trackW = Math.Max(0f, Bounds.Width - 4f);
            if (trackW <= 0f || _extentSize <= 0f)
                return MacRect.Empty;

            float ratio = MathHelper.Clamp(_viewportSize / _extentSize, 0.08f, 1f);
            float thumbW = MathHelper.Clamp(trackW * ratio, 26f, trackW);
            float scrollable = Math.Max(0f, trackW - thumbW);
            float t = MaxOffset > 0.001f ? MathHelper.Clamp(_offset / MaxOffset, 0f, 1f) : 0f;

            bool active = IsHovered || _isDragging;
            float thumbH = active ? 7.5f : 5.5f;
            float x = Bounds.Left + 2f + scrollable * t;
            float y = Bounds.Bottom - thumbH - 1.5f;
            return new MacRect(x, y, thumbW, thumbH);
        }

        float trackH = Math.Max(0f, Bounds.Height - 4f);
        if (trackH <= 0f || _extentSize <= 0f)
            return MacRect.Empty;

        float vRatio = MathHelper.Clamp(_viewportSize / _extentSize, 0.08f, 1f);
        float thumbHVertical = MathHelper.Clamp(trackH * vRatio, 26f, trackH);
        float vScrollable = Math.Max(0f, trackH - thumbHVertical);
        float vt = MaxOffset > 0.001f ? MathHelper.Clamp(_offset / MaxOffset, 0f, 1f) : 0f;

        bool vActive = IsHovered || _isDragging;
        float thumbWVertical = vActive ? 7.5f : 5.5f;
        float vx = Bounds.Right - thumbWVertical - 1.5f;
        float vy = Bounds.Top + 2f + vScrollable * vt;
        return new MacRect(vx, vy, thumbWVertical, thumbHVertical);
    }

    private void ClampOffset()
    {
        float clamped = MathHelper.Clamp(_offset, 0f, MaxOffset);
        if (!MathHelper.Approximately(_offset, clamped))
        {
            _offset = clamped;
            OffsetChanged?.Invoke(_offset);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ScrollBar;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return _orientation == MacOrientation.Horizontal ? "Horizontal Scroll Bar" : "Vertical Scroll Bar";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        float maxOffset = MaxOffset;
        int percent = maxOffset > 0.001f
            ? (int)Math.Round(MathHelper.Clamp(_offset / maxOffset, 0f, 1f) * 100f)
            : 0;
        return percent.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
    }
}

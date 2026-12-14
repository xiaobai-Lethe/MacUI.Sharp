using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Layout;

/// <summary>
/// Scales a single child element proportionally or non-uniformly to fit the available viewport
/// using canvas transform operations (<see cref="IMacCanvas.Save"/>, <see cref="IMacCanvas.Translate"/>,
/// <see cref="IMacCanvas.Scale"/>, and <see cref="IMacCanvas.Restore"/>).
/// </summary>
public class MacViewbox : MacElement
{
    private MacElement? _content;
    private MacImageStretch _stretch = MacImageStretch.Uniform;
    private float _scaleX = 1f;
    private float _scaleY = 1f;
    private float _offsetX;
    private float _offsetY;

    public MacViewbox(MacElement? content = null, MacImageStretch stretch = MacImageStretch.Uniform)
    {
        _stretch = stretch;
        if (content != null)
        {
            Content = content;
        }
    }

    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value)) return;
            if (_content != null) RemoveChild(_content);
            _content = value;
            if (_content != null) AddChild(_content);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacImageStretch Stretch
    {
        get => _stretch;
        set
        {
            if (_stretch == value) return;
            _stretch = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Computed horizontal scale factor applied to <see cref="Content"/> during rendering.
    /// </summary>
    public float ScaleX => _scaleX;

    /// <summary>
    /// Computed vertical scale factor applied to <see cref="Content"/> during rendering.
    /// </summary>
    public float ScaleY => _scaleY;

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        if (_content == null || !_content.IsVisible)
        {
            return new MacSize(Padding.Horizontal, Padding.Vertical);
        }

        MacSize natural = _content.Measure(MacSize.Infinity);
        ComputeScaleFactors(inner, natural, _stretch, out float sx, out float sy);

        return new MacSize(
            (natural.Width * sx) + Padding.Horizontal,
            (natural.Height * sy) + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        if (_content == null || !_content.IsVisible)
        {
            _scaleX = 1f;
            _scaleY = 1f;
            _offsetX = inner.X;
            _offsetY = inner.Y;
            return;
        }

        MacSize natural = _content.DesiredSize;
        if (natural.IsEmpty)
        {
            natural = _content.Measure(MacSize.Infinity);
        }

        ComputeScaleFactors(inner.Size, natural, _stretch, out _scaleX, out _scaleY);

        float scaledW = natural.Width * _scaleX;
        float scaledH = natural.Height * _scaleY;
        _offsetX = inner.X + (inner.Width - scaledW) * 0.5f;
        _offsetY = inner.Y + (inner.Height - scaledH) * 0.5f;

        // Arrange child at its natural unscaled dimensions; RenderChildren transforms it into viewport space.
        _content.Arrange(new MacRect(0f, 0f, natural.Width, natural.Height));
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (_content == null || !_content.IsVisible || _scaleX <= 0.0001f || _scaleY <= 0.0001f)
        {
            return;
        }

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
        {
            return;
        }

        canvas.Save();
        try
        {
            if (_stretch == MacImageStretch.UniformToFill || _stretch == MacImageStretch.None)
            {
                canvas.ClipRect(inner);
            }

            canvas.Translate(_offsetX, _offsetY);
            canvas.Scale(_scaleX, _scaleY);
            using (MacRenderCullContext.SuspendCulling())
            {
                _content.Render(canvas);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    public override MacElement? HitTest(MacPoint point)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(point))
        {
            return null;
        }

        if (_content != null && _content.IsVisible && _scaleX > 0.0001f && _scaleY > 0.0001f)
        {
            MacPoint localChildPoint = new(
                (point.X - _offsetX) / _scaleX,
                (point.Y - _offsetY) / _scaleY);

            MacElement? hit = _content.HitTest(localChildPoint);
            if (hit != null)
            {
                return hit;
            }
        }

        return HitTestSelf(point) ? this : null;
    }

    private static void ComputeScaleFactors(
        MacSize available,
        MacSize content,
        MacImageStretch stretch,
        out float scaleX,
        out float scaleY)
    {
        if (stretch == MacImageStretch.None || content.Width <= 0.0001f || content.Height <= 0.0001f)
        {
            scaleX = 1f;
            scaleY = 1f;
            return;
        }

        bool infW = float.IsInfinity(available.Width) || float.IsNaN(available.Width);
        bool infH = float.IsInfinity(available.Height) || float.IsNaN(available.Height);

        if (infW && infH)
        {
            scaleX = 1f;
            scaleY = 1f;
            return;
        }

        float sx = infW ? 1f : Math.Max(0f, available.Width / content.Width);
        float sy = infH ? 1f : Math.Max(0f, available.Height / content.Height);

        if (infW)
        {
            scaleX = stretch == MacImageStretch.Fill ? 1f : sy;
            scaleY = sy;
            return;
        }

        if (infH)
        {
            scaleX = sx;
            scaleY = stretch == MacImageStretch.Fill ? 1f : sx;
            return;
        }

        switch (stretch)
        {
            case MacImageStretch.Fill:
                scaleX = sx;
                scaleY = sy;
                break;

            case MacImageStretch.UniformToFill:
                float maxScale = Math.Max(sx, sy);
                scaleX = maxScale;
                scaleY = maxScale;
                break;

            case MacImageStretch.Uniform:
            default:
                float minScale = Math.Min(sx, sy);
                scaleX = minScale;
                scaleY = minScale;
                break;
        }
    }
}

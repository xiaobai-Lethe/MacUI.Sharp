using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Displays a <see cref="MacImageSource"/> with Apple Squircle or circular corner clipping,
/// aspect-ratio stretch modes, and a refined macOS placeholder well when no source is assigned.
/// </summary>
public class MacImage : MacElement
{
    private const float FallbackWidth = 120f;
    private const float FallbackHeight = 90f;

    private MacImageSource? _source;
    private MacImageStretch _stretch = MacImageStretch.Uniform;
    private MacCornerRadius _cornerRadius = MacCornerRadius.Zero;
    private bool _useSquircle = true;
    private MacColor? _placeholderColor;

    public MacImage(MacImageSource? source = null, MacImageStretch stretch = MacImageStretch.Uniform)
    {
        _source = source;
        _stretch = stretch;
    }

    public MacImageSource? Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(_source, value)) return;
            _source = value;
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

    public MacCornerRadius CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value) return;
            _cornerRadius = value;
            InvalidateVisual();
        }
    }

    public bool UseSquircle
    {
        get => _useSquircle;
        set
        {
            if (_useSquircle == value) return;
            _useSquircle = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional fill color rendered when <see cref="Source"/> is <see langword="null"/> or behind
    /// letterboxed/transparent image areas.
    /// </summary>
    public MacColor? PlaceholderColor
    {
        get => _placeholderColor;
        set
        {
            if (_placeholderColor == value) return;
            _placeholderColor = value;
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        bool infW = float.IsInfinity(inner.Width) || float.IsNaN(inner.Width);
        bool infH = float.IsInfinity(inner.Height) || float.IsNaN(inner.Height);

        if (_source != null && _source.PixelWidth > 0 && _source.PixelHeight > 0)
        {
            float natW = _source.PixelWidth;
            float natH = _source.PixelHeight;
            MacSize fitted = FitNaturalSize(natW, natH, inner, infW, infH, _stretch);
            return new MacSize(fitted.Width + Padding.Horizontal, fitted.Height + Padding.Vertical);
        }

        float w = infW ? FallbackWidth : inner.Width;
        float h = infH ? FallbackHeight : inner.Height;
        return new MacSize(w + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool hasRadius = _cornerRadius.MaxRadius > 0.001f;

        if (_source == null)
        {
            MacColor wellFill = ApplyElementOpacity(
                _placeholderColor ?? (theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.065)
                    : MacColor.FromRgba(0, 0, 0, 0.048)));
            MacColor wellBorder = ApplyElementOpacity(theme.BorderLow);

            if (hasRadius)
            {
                canvas.DrawRoundRect(
                    inner,
                    _cornerRadius,
                    new MacSolidBrush(wellFill),
                    stroke: wellBorder,
                    strokeWidth: 1f,
                    squircle: _useSquircle);
            }
            else
            {
                canvas.DrawRect(inner, new MacSolidBrush(wellFill), stroke: wellBorder, strokeWidth: 1f);
            }

            DrawPlaceholderGlyph(canvas, inner, ApplyElementOpacity(theme.TertiaryLabelColor));
            return;
        }

        if (_placeholderColor.HasValue)
        {
            MacBrush backdrop = new MacSolidBrush(ApplyElementOpacity(_placeholderColor.Value));
            if (hasRadius)
            {
                canvas.DrawRoundRect(inner, _cornerRadius, backdrop, squircle: _useSquircle);
            }
            else
            {
                canvas.DrawRect(inner, backdrop);
            }
        }

        canvas.DrawImage(
            _source,
            inner,
            _stretch,
            EffectiveOpacity,
            hasRadius ? _cornerRadius : (MacCornerRadius?)null,
            _useSquircle);
    }

    private static MacSize FitNaturalSize(
        float natW,
        float natH,
        MacSize available,
        bool infW,
        bool infH,
        MacImageStretch stretch)
    {
        if (infW && infH)
            return new MacSize(natW, natH);

        if (stretch == MacImageStretch.None)
        {
            return new MacSize(
                infW ? natW : Math.Min(natW, available.Width),
                infH ? natH : Math.Min(natH, available.Height));
        }

        if (!infW && !infH)
        {
            if (stretch == MacImageStretch.Fill || stretch == MacImageStretch.UniformToFill)
            {
                return available;
            }

            float scale = Math.Min(available.Width / natW, available.Height / natH);
            return new MacSize(natW * scale, natH * scale);
        }

        if (!infW)
        {
            if (stretch == MacImageStretch.Fill)
                return new MacSize(available.Width, natH);

            float scale = available.Width / natW;
            return new MacSize(available.Width, natH * scale);
        }

        if (stretch == MacImageStretch.Fill)
            return new MacSize(natW, available.Height);

        float scaleH = available.Height / natH;
        return new MacSize(natW * scaleH, available.Height);
    }

    private static void DrawPlaceholderGlyph(IMacCanvas canvas, MacRect rect, MacColor color)
    {
        float glyphSize = Math.Min(30f, Math.Min(rect.Width, rect.Height) * 0.42f);
        if (glyphSize < 10f)
            return;

        float ox = rect.CenterX - (glyphSize * 0.5f);
        float oy = rect.CenterY - (glyphSize * 0.5f);
        float s = glyphSize / 24f;

        float X(float v) => ox + (v * s);
        float Y(float v) => oy + (v * s);

        // Rounded photo frame
        MacRect frame = new(X(3f), Y(4.5f), 18f * s, 15f * s);
        canvas.DrawRoundRect(
            frame,
            new MacCornerRadius(3f * s),
            fill: null,
            stroke: color,
            strokeWidth: Math.Max(1.1f, 1.5f * s),
            squircle: true);

        // Sun circle
        float sunR = 1.6f * s;
        canvas.DrawEllipse(
            new MacRect(X(8.6f) - sunR, Y(9.4f) - sunR, sunR * 2f, sunR * 2f),
            new MacSolidBrush(color));

        // Mountain silhouette ridge
        var ridge = new MacVectorPath();
        ridge.MoveTo(X(5.2f), Y(17.2f));
        ridge.LineTo(X(10.2f), Y(12.2f));
        ridge.LineTo(X(13.4f), Y(15.2f));
        ridge.LineTo(X(16.2f), Y(12.6f));
        ridge.LineTo(X(19.2f), Y(17.2f));
        canvas.DrawPath(ridge, fill: null, stroke: color, strokeWidth: Math.Max(1.1f, 1.5f * s), roundCap: true);
    }
}

using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Visual presentation style for <see cref="MacSignalIndicator"/>.
/// </summary>
public enum MacSignalStyle
{
    Bars = 0,
    WifiArcs = 1
}

/// <summary>
/// Photorealistic Apple macOS menu-bar signal strength indicator supporting either ascending
/// cellular signal bars or concentric Control Center Wi-Fi arcs.
/// </summary>
public class MacSignalIndicator : MacElement
{
    private int _strength = 3;
    private int _maxBars = 4;
    private MacSignalStyle _style = MacSignalStyle.Bars;
    private MacColor? _activeColor;
    private MacColor? _inactiveColor;

    public MacSignalIndicator(int strength = 3, int maxBars = 4, MacSignalStyle style = MacSignalStyle.Bars)
    {
        _maxBars = MathHelper.Clamp(maxBars, 1, 8);
        _strength = MathHelper.Clamp(strength, 0, _maxBars);
        _style = style;
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Current signal level in <c>[0, MaxBars]</c>.
    /// </summary>
    public int Strength
    {
        get => _strength;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _maxBars);
            if (_strength == clamped) return;
            _strength = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Total signal bar or concentric Wi-Fi ring count (clamped <c>1..8</c>, default <c>4</c>).
    /// </summary>
    public int MaxBars
    {
        get => _maxBars;
        set
        {
            int clamped = MathHelper.Clamp(value, 1, 8);
            if (_maxBars == clamped) return;
            _maxBars = clamped;
            _strength = MathHelper.Clamp(_strength, 0, _maxBars);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacSignalStyle Style
    {
        get => _style;
        set
        {
            if (_style == value) return;
            _style = value;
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

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        if (_style == MacSignalStyle.WifiArcs)
        {
            float w = Width ?? 20f;
            float h = Height ?? 15f;
            return new MacSize(w + Padding.Horizontal, h + Padding.Vertical);
        }

        float barW = 3f;
        float gap = 2f;
        float totalW = _maxBars * barW + Math.Max(0, _maxBars - 1) * gap;
        float totalH = Height ?? 14f;
        return new MacSize(totalW + Padding.Horizontal, totalH + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty || _maxBars <= 0)
            return;

        MacColor active = _activeColor ?? theme.LabelColor;
        MacColor inactive = _inactiveColor ?? (theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.20)
            : MacColor.FromRgba(0, 0, 0, 0.17));

        if (_style == MacSignalStyle.WifiArcs)
        {
            RenderWifiArcs(canvas, inner, active, inactive);
        }
        else
        {
            RenderSignalBars(canvas, inner, active, inactive);
        }
    }

    private void RenderSignalBars(IMacCanvas canvas, MacRect inner, MacColor active, MacColor inactive)
    {
        float drawH = Math.Min(inner.Height, Height ?? 14f);
        float maxDrawW = Math.Max(_maxBars * 3f + Math.Max(0, _maxBars - 1) * 2f, drawH * Math.Max(1.25f, _maxBars * 0.36f));
        float drawW = Math.Min(inner.Width, maxDrawW);
        float drawTop = inner.Y + (inner.Height - drawH) * 0.5f;
        float drawBottom = drawTop + drawH;

        float gap = Math.Max(1.5f, drawW * 0.10f);
        float barW = Math.Max(2f, (drawW - gap * (_maxBars - 1)) / _maxBars);
        float totalW = barW * _maxBars + gap * (_maxBars - 1);
        float startX = inner.X + Math.Max(0f, (drawW - totalW) * 0.5f);
        MacCornerRadius radius = new(barW * 0.5f);

        for (int i = 0; i < _maxBars; i++)
        {
            float t = _maxBars == 1 ? 1f : i / (float)(_maxBars - 1);
            float heightRatio = 0.28f + 0.72f * t;
            float barH = Math.Max(barW, drawH * heightRatio);
            float x = startX + i * (barW + gap);
            float y = drawBottom - barH;
            MacRect barRect = new(x, y, barW, barH);

            bool isActive = i < _strength;
            MacColor color = isActive ? active : inactive;
            canvas.DrawRoundRect(
                barRect,
                radius,
                new MacSolidBrush(ApplyElementOpacity(color)),
                squircle: false);
        }
    }

    private void RenderWifiArcs(IMacCanvas canvas, MacRect inner, MacColor active, MacColor inactive)
    {
        // Authentic 88-degree Apple macOS Control Center Wi-Fi fan centered above bottom dot
        const double halfAngleRad = 44.0 * Math.PI / 180.0;
        const double startAngle = -Math.PI * 0.5 - halfAngleRad;
        const double endAngle = -Math.PI * 0.5 + halfAngleRad;

        float drawH = Math.Min(inner.Height, Height ?? 15f);
        float drawW = Math.Min(inner.Width, Width ?? Math.Max(20f, drawH * 1.35f));
        float drawTop = inner.Y + (inner.Height - drawH) * 0.5f;
        float drawBottom = drawTop + drawH;

        float sinHalf = (float)Math.Sin(halfAngleRad);
        float maxRadiusFromW = (drawW * 0.5f) / sinHalf;
        float maxRadiusFromH = drawH * 0.86f;
        float maxRadius = Math.Max(4f, Math.Min(maxRadiusFromW, maxRadiusFromH));

        float strokeW = MathHelper.Clamp(maxRadius * 0.145f, 1.4f, 3.2f);
        float dotDiameter = Math.Max(2.4f, strokeW * 1.45f);
        float cx = inner.X + drawW * 0.5f;
        float cy = drawBottom - dotDiameter * 0.55f;

        // Level 1: Base Wi-Fi origin dot
        MacColor dotColor = _strength >= 1 ? active : inactive;
        MacRect dotRect = new(cx - dotDiameter * 0.5f, cy - dotDiameter * 0.5f, dotDiameter, dotDiameter);
        canvas.DrawEllipse(dotRect, new MacSolidBrush(ApplyElementOpacity(dotColor)));

        int arcCount = _maxBars - 1;
        if (arcCount <= 0)
            return;

        float usableRadius = maxRadius - strokeW * 0.5f;
        float minArcRadius = Math.Max(dotDiameter * 1.15f, usableRadius * 0.34f);

        for (int i = 0; i < arcCount; i++)
        {
            float frac = arcCount == 1 ? 1f : i / (float)(arcCount - 1);
            float radius = minArcRadius + (usableRadius - minArcRadius) * frac;

            MacVectorPath arcPath = CreateCircularArcPath(cx, cy, radius, startAngle, endAngle);
            bool isActive = (i + 2) <= _strength;
            MacColor arcColor = isActive ? active : inactive;

            canvas.DrawPath(
                arcPath,
                fill: null,
                stroke: ApplyElementOpacity(arcColor),
                strokeWidth: strokeW,
                roundCap: true);
        }
    }

    private static MacVectorPath CreateCircularArcPath(
        float cx,
        float cy,
        float radius,
        double startAngleRad,
        double endAngleRad)
    {
        double sweep = endAngleRad - startAngleRad;
        double k = (4.0 / 3.0) * Math.Tan(sweep * 0.25);

        double cos0 = Math.Cos(startAngleRad);
        double sin0 = Math.Sin(startAngleRad);
        double cos1 = Math.Cos(endAngleRad);
        double sin1 = Math.Sin(endAngleRad);

        float x0 = cx + (float)(radius * cos0);
        float y0 = cy + (float)(radius * sin0);
        float x3 = cx + (float)(radius * cos1);
        float y3 = cy + (float)(radius * sin1);

        float cx1 = x0 + (float)(k * radius * (-sin0));
        float cy1 = y0 + (float)(k * radius * cos0);
        float cx2 = x3 - (float)(k * radius * (-sin1));
        float cy2 = y3 - (float)(k * radius * cos1);

        var path = new MacVectorPath();
        path.MoveTo(x0, y0);
        path.CubicTo(cx1, cy1, cx2, cy2, x3, y3);
        return path;
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ProgressBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Signal Strength";
    }

    public override string? GetAccessibilityValue() =>
        string.Format(CultureInfo.InvariantCulture, "{0}/{1}", _strength, _maxBars);
}

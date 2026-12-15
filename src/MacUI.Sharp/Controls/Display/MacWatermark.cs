using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Non-intrusive diagonal repeating watermark container that renders subtle rotated text stamps
/// over its <see cref="Content"/> without intercepting or blocking pointer hit-testing.
/// </summary>
public class MacWatermark : MacElement
{
    private const int MaxGridStepsPerAxis = 64;

    private MacElement? _content;
    private string _text = "CONFIDENTIAL";
    private float _angleDegrees = -22f;
    private float _gapX = 120f;
    private float _gapY = 84f;
    private float _fontSize = 14f;
    private MacColor? _watermarkColor;

    public MacWatermark(string text = "CONFIDENTIAL", MacElement? content = null)
    {
        _text = text ?? string.Empty;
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

    public string Text
    {
        get => _text;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_text, next, StringComparison.Ordinal)) return;
            _text = next;
            InvalidateVisual();
        }
    }

    public float AngleDegrees
    {
        get => _angleDegrees;
        set
        {
            if (Math.Abs(_angleDegrees - value) < 0.001f) return;
            _angleDegrees = value;
            InvalidateVisual();
        }
    }

    public float GapX
    {
        get => _gapX;
        set
        {
            float clamped = Math.Max(16f, value);
            if (Math.Abs(_gapX - clamped) < 0.001f) return;
            _gapX = clamped;
            InvalidateVisual();
        }
    }

    public float GapY
    {
        get => _gapY;
        set
        {
            float clamped = Math.Max(16f, value);
            if (Math.Abs(_gapY - clamped) < 0.001f) return;
            _gapY = clamped;
            InvalidateVisual();
        }
    }

    public float FontSize
    {
        get => _fontSize;
        set
        {
            float clamped = Math.Max(6f, value);
            if (Math.Abs(_fontSize - clamped) < 0.001f) return;
            _fontSize = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional watermark ink color override. Defaults to a subtle theme-adapted translucent neutral tint.
    /// </summary>
    public MacColor? WatermarkColor
    {
        get => _watermarkColor;
        set
        {
            if (_watermarkColor == value) return;
            _watermarkColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Transparent watermark overlay never steals pointer events from content or elements behind it.
    /// </summary>
    protected override bool HitTestSelf(MacPoint point) => false;

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);

        if (_content != null && _content.IsVisible)
        {
            MacSize measured = _content.Measure(inner);
            return new MacSize(measured.Width + Padding.Horizontal, measured.Height + Padding.Vertical);
        }

        return base.MeasureOverride(availableSize);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        if (_content != null && _content.IsVisible)
        {
            _content.Arrange(inner);
            return;
        }

        base.ArrangeOverride(bounds);
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        // Render child content first so the watermark layer sits gently on top.
        base.RenderChildren(canvas);
        DrawWatermarkOverlay(canvas);
    }

    private void DrawWatermarkOverlay(IMacCanvas canvas)
    {
        if (string.IsNullOrWhiteSpace(_text) || Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacColor defaultInk = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.068)
            : MacColor.FromRgba(0, 0, 0, 0.062);

        MacColor ink = ApplyElementOpacity(_watermarkColor ?? defaultInk);
        if (ink.A == 0)
            return;

        MacTextStyle style = theme.Typography.GetStyle(
            MacTypographyRole.Headline,
            ink,
            MacTextAlignment.Center) with
        {
            FontSize = _fontSize,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = 1.4f,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        MacSize measured = canvas.MeasureText(_text, style);
        float stampW = Math.Max(24f, measured.Width + 8f);
        float stampH = Math.Max(14f, measured.Height + 4f);

        float stepX = Math.Max(stampW + _gapX, Bounds.Width / MaxGridStepsPerAxis);
        float stepY = Math.Max(stampH + _gapY, Bounds.Height / MaxGridStepsPerAxis);

        canvas.Save();
        try
        {
            canvas.ClipRect(Bounds);

            float startY = Bounds.Top - (stepY * 0.5f);
            float endY = Bounds.Bottom + (stepY * 0.5f);
            float startX = Bounds.Left - stepX;
            float endX = Bounds.Right + stepX;

            int rowIndex = 0;
            for (float cy = startY; cy <= endY; cy += stepY)
            {
                float rowStagger = (rowIndex & 1) == 1 ? stepX * 0.5f : 0f;
                for (float cx = startX + rowStagger; cx <= endX; cx += stepX)
                {
                    canvas.Save();
                    try
                    {
                        if (Math.Abs(_angleDegrees) > 0.001f)
                        {
                            canvas.Rotate(_angleDegrees, cx, cy);
                        }

                        MacRect stampRect = new(
                            cx - (stampW * 0.5f),
                            cy - (stampH * 0.5f),
                            stampW,
                            stampH);
                        canvas.DrawText(_text, stampRect, style);
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }

                rowIndex++;
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_text))
            return _text;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Watermark";
    }

    public override string? GetAccessibilityValue() =>
        string.IsNullOrWhiteSpace(_text) ? null : _text;
}

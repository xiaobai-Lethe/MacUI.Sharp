using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Horizontal rail alignment modes for <see cref="MacTimeline"/>.
/// </summary>
public enum MacTimelineMode
{
    Left = 0,
    Right = 1,
    Alternate = 2
}

/// <summary>
/// Event entry displayed along a <see cref="MacTimeline"/> vertical progression rail.
/// </summary>
public sealed record MacTimelineItem(
    string Title,
    string? Description = null,
    string? Timestamp = null,
    MacColor? DotColor = null,
    MacIconGlyph Icon = MacIconGlyph.None);

/// <summary>
/// Authentic Apple macOS activity and milestone timeline displaying a crisp vertical hairline rail,
/// luminous circular nodes (with inner specular ring or SF glyph medallion), bold titles,
/// subtle descriptions, and monospaced secondary timestamps.
/// </summary>
public sealed class MacTimeline : MacElement
{
    private const float RailColumnWidth = 28f;
    private const float RailContentGap = 12f;
    private const float ItemSpacing = 18f;
    private const float NodeCenterOffsetY = 10f;
    private const float TitleDescGap = 4f;
    private const float TimestampGap = 4f;
    private const float AlternateOppositeTimestampMinWidth = 320f;

    private readonly List<MacTimelineItem> _items = new();
    private MacTimelineMode _mode = MacTimelineMode.Left;

    public MacTimeline(MacTimelineMode mode = MacTimelineMode.Left)
    {
        _mode = mode;
        Padding = new MacThickness(4f);
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Ordered timeline entries rendered top-to-bottom along the vertical rail.
    /// </summary>
    public IReadOnlyList<MacTimelineItem> Items => _items;

    /// <summary>
    /// Controls whether the timeline rail sits on the left, right, or alternates items around a centered rail.
    /// </summary>
    public MacTimelineMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacTimeline AddItem(MacTimelineItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        _items.Add(item);
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacTimeline AddItem(
        string title,
        string? description = null,
        string? timestamp = null,
        MacColor? dotColor = null,
        MacIconGlyph icon = MacIconGlyph.None)
    {
        _items.Add(new MacTimelineItem(
            title ?? string.Empty,
            description,
            timestamp,
            dotColor,
            icon));
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacTimeline AddItems(IEnumerable<MacTimelineItem> items)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        foreach (MacTimelineItem item in items)
        {
            if (item != null)
                _items.Add(item);
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacTimeline ClearItems()
    {
        if (_items.Count == 0) return this;
        _items.Clear();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacSize innerAvail = availableSize.Deflate(Padding);
        float availW = float.IsInfinity(innerAvail.Width) ? 380f : Math.Max(120f, innerAvail.Width);

        List<ItemMetrics> layout = ComputeLayout(theme, availW);
        float totalH = 0f;
        for (int i = 0; i < layout.Count; i++)
        {
            totalH += layout[i].TotalHeight;
            if (i < layout.Count - 1)
                totalH += ItemSpacing;
        }

        return new MacSize(availW + Padding.Horizontal, (float)Math.Ceiling(totalH) + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty || _items.Count == 0)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        List<ItemMetrics> layout = ComputeLayout(theme, inner.Width);
        if (layout.Count == 0)
            return;

        float railCenterX = ResolveRailCenterX(inner);
        bool splitAlternateTimestamps = _mode == MacTimelineMode.Alternate && inner.Width >= AlternateOppositeTimestampMinWidth;

        // Precompute node centers so connecting rail segments draw cleanly beneath nodes
        var nodeCentersY = new float[layout.Count];
        var nodeRadii = new float[layout.Count];
        float cursorY = inner.Y;
        for (int i = 0; i < layout.Count; i++)
        {
            nodeCentersY[i] = cursorY + NodeCenterOffsetY;
            nodeRadii[i] = _items[i].Icon != MacIconGlyph.None ? 12f : 6f;
            cursorY += layout[i].TotalHeight + ItemSpacing;
        }

        // 1. Crisp vertical hairline rail connecting successive nodes
        MacColor railColor = ApplyElementOpacity(
            theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : MacColor.FromRgba(0, 0, 0, 0.11));

        for (int i = 0; i < layout.Count - 1; i++)
        {
            float segStartY = nodeCentersY[i] + nodeRadii[i] + 3.5f;
            float segEndY = nodeCentersY[i + 1] - nodeRadii[i + 1] - 3.5f;
            if (segEndY > segStartY + 1f)
            {
                canvas.DrawLine(
                    new MacPoint(railCenterX, segStartY),
                    new MacPoint(railCenterX, segEndY),
                    railColor,
                    1.5f,
                    roundCap: true);
            }
        }

        // 2. Render nodes and editorial content columns
        cursorY = inner.Y;
        for (int i = 0; i < layout.Count; i++)
        {
            MacTimelineItem item = _items[i];
            ItemMetrics metrics = layout[i];
            MacColor dotColor = item.DotColor ?? theme.AccentColor;

            DrawNode(canvas, theme, railCenterX, nodeCentersY[i], dotColor, item.Icon);

            bool contentOnRight = IsContentOnRight(i);
            MacTextAlignment textAlign = contentOnRight ? MacTextAlignment.Start : MacTextAlignment.End;

            float contentX;
            float contentW;
            if (_mode == MacTimelineMode.Alternate)
            {
                float halfW = Math.Max(40f, (inner.Width - RailColumnWidth) * 0.5f - RailContentGap);
                contentW = halfW;
                contentX = contentOnRight
                    ? railCenterX + RailColumnWidth * 0.5f + RailContentGap
                    : railCenterX - RailColumnWidth * 0.5f - RailContentGap - halfW;
            }
            else if (_mode == MacTimelineMode.Right)
            {
                contentW = Math.Max(40f, inner.Width - RailColumnWidth - RailContentGap);
                contentX = inner.X;
            }
            else
            {
                contentW = Math.Max(40f, inner.Width - RailColumnWidth - RailContentGap);
                contentX = inner.X + RailColumnWidth + RailContentGap;
            }

            float ty = cursorY;

            // Bold title
            if (!string.IsNullOrEmpty(item.Title))
            {
                MacTextStyle titleStyle = CreateTitleStyle(theme, textAlign);
                canvas.DrawText(item.Title, new MacRect(contentX, ty, contentW, metrics.TitleHeight + 2f), titleStyle);
                ty += metrics.TitleHeight;
            }

            // Subtle description
            if (!string.IsNullOrWhiteSpace(item.Description))
            {
                if (metrics.TitleHeight > 0f)
                    ty += TitleDescGap;

                MacTextStyle descStyle = CreateDescriptionStyle(theme, textAlign);
                canvas.DrawText(item.Description!, new MacRect(contentX, ty, contentW, metrics.DescriptionHeight + 2f), descStyle);
                ty += metrics.DescriptionHeight;
            }

            // Monospaced secondary timestamp
            if (!string.IsNullOrWhiteSpace(item.Timestamp))
            {
                if (splitAlternateTimestamps)
                {
                    // Place timestamp neatly on the opposite side of the center rail aligned with node
                    MacTextAlignment oppAlign = contentOnRight ? MacTextAlignment.End : MacTextAlignment.Start;
                    float oppW = Math.Max(40f, (inner.Width - RailColumnWidth) * 0.5f - RailContentGap);
                    float oppX = contentOnRight
                        ? railCenterX - RailColumnWidth * 0.5f - RailContentGap - oppW
                        : railCenterX + RailColumnWidth * 0.5f + RailContentGap;

                    MacTextStyle tsStyle = CreateTimestampStyle(theme, oppAlign);
                    canvas.DrawText(
                        item.Timestamp!,
                        new MacRect(oppX, cursorY + 2f, oppW, metrics.TimestampHeight + 2f),
                        tsStyle);
                }
                else
                {
                    if (metrics.TitleHeight > 0f || metrics.DescriptionHeight > 0f)
                        ty += TimestampGap;

                    MacTextStyle tsStyle = CreateTimestampStyle(theme, textAlign);
                    canvas.DrawText(
                        item.Timestamp!,
                        new MacRect(contentX, ty, contentW, metrics.TimestampHeight + 2f),
                        tsStyle);
                }
            }

            cursorY += metrics.TotalHeight + ItemSpacing;
        }
    }

    private void DrawNode(
        IMacCanvas canvas,
        MacTheme theme,
        float cx,
        float cy,
        MacColor dotColor,
        MacIconGlyph icon)
    {
        if (icon != MacIconGlyph.None)
        {
            // Ambient glow behind icon medallion
            MacRect haloRect = new(cx - 14f, cy - 14f, 28f, 28f);
            canvas.DrawEllipse(
                haloRect,
                new MacSolidBrush(ApplyElementOpacity(dotColor.WithOpacity(theme.IsDark ? 0.22 : 0.13))));

            MacRect badgeRect = new(cx - 12f, cy - 12f, 24f, 24f);
            MacColor baseFill = MacColor.AlphaBlend(
                dotColor.WithOpacity(theme.IsDark ? 0.28 : 0.15),
                theme.CardBackground);

            canvas.DrawEllipse(
                badgeRect,
                new MacSolidBrush(ApplyElementOpacity(baseFill)),
                stroke: ApplyElementOpacity(dotColor.WithOpacity(theme.IsDark ? 0.80 : 0.72)),
                strokeWidth: 1.35f);

            MacColor glyphColor = theme.IsDark ? dotColor.Lighten(14) : dotColor.Darken(8);
            MacGlyphPaths.DrawGlyph(
                canvas,
                icon,
                badgeRect.Deflate(5.2f),
                ApplyElementOpacity(glyphColor),
                strokeWidth: 1.65f);
            return;
        }

        // Luminous circular dot with translucent outer halo and bright Apple core ring
        MacRect glowRect = new(cx - 9.5f, cy - 9.5f, 19f, 19f);
        canvas.DrawEllipse(
            glowRect,
            new MacSolidBrush(ApplyElementOpacity(dotColor.WithOpacity(theme.IsDark ? 0.26 : 0.16))));

        MacRect dotRect = new(cx - 6f, cy - 6f, 12f, 12f);
        canvas.DrawEllipse(
            dotRect,
            MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(dotColor.Lighten(12)),
                ApplyElementOpacity(dotColor.Darken(8))),
            stroke: ApplyElementOpacity(dotColor.Darken(22).WithOpacity(0.45)),
            strokeWidth: 0.75f);

        // Crisp inner core ring
        MacRect innerCore = new(cx - 2.3f, cy - 2.3f, 4.6f, 4.6f);
        MacColor coreColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.90)
            : MacColor.White;
        canvas.DrawEllipse(innerCore, new MacSolidBrush(ApplyElementOpacity(coreColor)));
    }

    private float ResolveRailCenterX(MacRect inner) =>
        _mode switch
        {
            MacTimelineMode.Right => inner.Right - RailColumnWidth * 0.5f,
            MacTimelineMode.Alternate => inner.CenterX,
            _ => inner.X + RailColumnWidth * 0.5f
        };

    private bool IsContentOnRight(int index) =>
        _mode switch
        {
            MacTimelineMode.Right => false,
            MacTimelineMode.Alternate => (index % 2) == 0,
            _ => true
        };

    private List<ItemMetrics> ComputeLayout(MacTheme theme, float innerWidth)
    {
        var list = new List<ItemMetrics>(_items.Count);
        bool splitAlternateTimestamps = _mode == MacTimelineMode.Alternate && innerWidth >= AlternateOppositeTimestampMinWidth;

        float contentW = _mode == MacTimelineMode.Alternate
            ? Math.Max(40f, (innerWidth - RailColumnWidth) * 0.5f - RailContentGap)
            : Math.Max(40f, innerWidth - RailColumnWidth - RailContentGap);

        MacTextStyle titleStyle = CreateTitleStyle(theme, MacTextAlignment.Start);
        MacTextStyle descStyle = CreateDescriptionStyle(theme, MacTextAlignment.Start);
        MacTextStyle tsStyle = CreateTimestampStyle(theme, MacTextAlignment.Start);

        for (int i = 0; i < _items.Count; i++)
        {
            MacTimelineItem item = _items[i];
            float titleH = string.IsNullOrEmpty(item.Title)
                ? 0f
                : MacTextMetrics.Measure(item.Title, titleStyle, contentW).Height;
            float descH = string.IsNullOrWhiteSpace(item.Description)
                ? 0f
                : MacTextMetrics.Measure(item.Description!, descStyle, contentW).Height;
            float tsH = string.IsNullOrWhiteSpace(item.Timestamp)
                ? 0f
                : MacTextMetrics.Measure(item.Timestamp!, tsStyle, contentW).Height;

            float stackH = titleH;
            if (descH > 0f)
                stackH += (stackH > 0f ? TitleDescGap : 0f) + descH;
            if (tsH > 0f && !splitAlternateTimestamps)
                stackH += (stackH > 0f ? TimestampGap : 0f) + tsH;

            float minNodeH = item.Icon != MacIconGlyph.None ? 26f : 20f;
            float totalH = Math.Max(minNodeH, splitAlternateTimestamps ? Math.Max(stackH, tsH + 4f) : stackH);

            list.Add(new ItemMetrics(titleH, descH, tsH, (float)Math.Ceiling(totalH)));
        }

        return list;
    }

    private MacTextStyle CreateTitleStyle(MacTheme theme, MacTextAlignment alignment) =>
        theme.Typography.Headline with
        {
            FontSize = 13.5f,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = -0.06f,
            LineHeight = 18f,
            Color = ApplyElementOpacity(theme.LabelColor),
            Alignment = alignment,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private MacTextStyle CreateDescriptionStyle(MacTheme theme, MacTextAlignment alignment) =>
        theme.Typography.Body with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Regular,
            LetterSpacing = 0.02f,
            LineHeight = 17f,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = alignment,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private MacTextStyle CreateTimestampStyle(MacTheme theme, MacTextAlignment alignment) =>
        theme.Typography.Caption1 with
        {
            FontFamily = "SF Mono",
            FontSize = 10.5f,
            Weight = MacFontWeight.Medium,
            LetterSpacing = 0.02f,
            LineHeight = 14.5f,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor.MultiplyOpacity(0.84)),
            Alignment = alignment,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private readonly struct ItemMetrics
    {
        public ItemMetrics(float titleHeight, float descriptionHeight, float timestampHeight, float totalHeight)
        {
            TitleHeight = titleHeight;
            DescriptionHeight = descriptionHeight;
            TimestampHeight = timestampHeight;
            TotalHeight = totalHeight;
        }

        public float TitleHeight { get; }
        public float DescriptionHeight { get; }
        public float TimestampHeight { get; }
        public float TotalHeight { get; }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.List;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Timeline";
    }

    public override string? GetAccessibilityValue() =>
        _items.Count == 1
            ? "1 item"
            : string.Format(CultureInfo.InvariantCulture, "{0} items", _items.Count);
}

using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Photorealistic native Apple macOS data visualization control inspired by Apple Health,
/// Stocks, and Activity Monitor. Supports Line, Area, Bar, StackedBar, Pie, and Donut charts
/// with smooth Catmull-Rom cubic Bezier curves, Squircle rounded bars, cubic Bezier vector pie wedges,
/// Heckbert nice-scale axes, clickable legend pills, hover crosshairs, and frosted Liquid Glass tooltips.
/// </summary>
public sealed class MacChart : MacElement
{
    private const float DefaultPreferredWidth = 440f;
    private const float DefaultPreferredHeight = 260f;
    private const float LegendPillHeight = 22f;
    private const float LegendPillGap = 6f;
    private const float LegendDotSize = 7f;
    private const float XAxisHeight = 22f;
    private const float PiePopOutDistance = 6.5f;
    private const double HalfPi = Math.PI * 0.5;
    private const double TwoPi = Math.PI * 2.0;

    private readonly List<MacChartSeries> _series = new();
    private readonly HashSet<int> _hiddenPieSlices = new();
    private readonly SpringAnimation _piePopSpring = new(MacSprings.Snappy, 0d);

    private readonly List<LegendHitItem> _legendHitRects = new();
    private readonly List<BarHitItem> _barHitRects = new();
    private readonly List<PointHitItem> _pointHitItems = new();
    private readonly List<PieSliceLayout> _pieSlices = new();
    private readonly List<float> _categoryXs = new();

    private string? _title;
    private string? _subtitle;
    private string? _emptyText;
    private MacChartType _chartType = MacChartType.Area;
    private bool _showLegend = true;
    private bool _showGridLines = true;
    private bool _showTooltipOnHover = true;
    private bool _showDataPoints = true;
    private bool _showSurface = true;
    private string _valueFormat = "0.##";
    private int _hoveredIndex = -1;
    private int _hoveredSeriesIndex = -1;
    private int _hoveredLegendIndex = -1;
    private float _donutInnerRatio = 0.58f;

    private bool _hasAnimationTick;
    private MacPoint? _lastPointerPosition;
    private MacRect _cachedPlotRect = MacRect.Empty;
    private MacPoint _cachedPieCenter = MacPoint.Zero;
    private float _cachedPieOuterRadius;
    private float _cachedPieInnerRadius;
    private double _cachedPieTotal;
    private int _cachedCategoryCount;
    private MacChartScaleMath.NiceAxisScale _cachedScale;
    private bool _geometryDirty = true;

    /// <summary>
    /// Initializes a new <see cref="MacChart"/> with optional title, subtitle, and chart type.
    /// </summary>
    public MacChart(
        string? title = null,
        string? subtitle = null,
        MacChartType chartType = MacChartType.Area)
    {
        _title = title;
        _subtitle = subtitle;
        _chartType = chartType;
        Padding = new MacThickness(16f, 14f, 16f, 14f);
        MinWidth = 180f;
        MinHeight = 160f;
        ClipToBounds = false;
    }

    /// <summary>
    /// Optional header title displayed at the top-left of the chart.
    /// </summary>
    public string? Title
    {
        get => _title;
        set
        {
            if (string.Equals(_title, value, StringComparison.Ordinal))
                return;
            _title = value;
            MarkGeometryDirty();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional secondary subtitle displayed beneath <see cref="Title"/>.
    /// </summary>
    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            if (string.Equals(_subtitle, value, StringComparison.Ordinal))
                return;
            _subtitle = value;
            MarkGeometryDirty();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional custom empty-state message rendered when no visible chart data is available.
    /// When <see langword="null"/>, resolves dynamically from <see cref="MacLocalization.Current"/>.
    /// </summary>
    public string EmptyText
    {
        get => _emptyText ?? MacLocalization.Current.Get("common.noData", "No Data");
        set
        {
            if (string.Equals(_emptyText, value, StringComparison.Ordinal))
                return;
            _emptyText = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Active chart visualization mode (Line, Area, Bar, StackedBar, Pie, or Donut).
    /// </summary>
    public MacChartType ChartType
    {
        get => _chartType;
        set
        {
            if (_chartType == value)
                return;
            _chartType = value;
            _hiddenPieSlices.Clear();
            SetHoverState(-1, -1, raiseEvent: true);
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Data series plotted by this chart. Assigning replaces the current series list.
    /// </summary>
    public IReadOnlyList<MacChartSeries> Series
    {
        get => _series;
        set
        {
            _series.Clear();
            _hiddenPieSlices.Clear();
            if (value != null)
            {
                for (int i = 0; i < value.Count; i++)
                {
                    if (value[i] != null)
                        _series.Add(value[i]);
                }
            }

            SetHoverState(-1, -1, raiseEvent: true);
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether the clickable interactive legend pills are shown.
    /// </summary>
    public bool ShowLegend
    {
        get => _showLegend;
        set
        {
            if (_showLegend == value)
                return;
            _showLegend = value;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether horizontal gridlines and Y-axis ticks are rendered for Cartesian charts.
    /// </summary>
    public bool ShowGridLines
    {
        get => _showGridLines;
        set
        {
            if (_showGridLines == value)
                return;
            _showGridLines = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether a frosted Liquid Glass tooltip card is shown for the hovered datum.
    /// </summary>
    public bool ShowTooltipOnHover
    {
        get => _showTooltipOnHover;
        set
        {
            if (_showTooltipOnHover == value)
                return;
            _showTooltipOnHover = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether data point markers are drawn along Line and Area curves.
    /// </summary>
    public bool ShowDataPoints
    {
        get => _showDataPoints;
        set
        {
            if (_showDataPoints == value)
                return;
            _showDataPoints = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether the chart renders its own elevated macOS card/glass surface.
    /// Set to <see langword="false"/> when embedding inside an existing <see cref="MacCard"/>.
    /// </summary>
    public bool ShowSurface
    {
        get => _showSurface;
        set
        {
            if (_showSurface == value)
                return;
            _showSurface = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Standard .NET numeric format string used for axis labels, Donut KPI total, and tooltips.
    /// </summary>
    public string ValueFormat
    {
        get => _valueFormat;
        set
        {
            string next = string.IsNullOrWhiteSpace(value) ? "0.##" : value;
            if (string.Equals(_valueFormat, next, StringComparison.Ordinal))
                return;
            _valueFormat = next;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Currently hovered data point or slice index, or <c>-1</c> when nothing is hovered.
    /// </summary>
    public int HoveredIndex
    {
        get => _hoveredIndex;
        set => SetHoverState(_hoveredSeriesIndex, value, raiseEvent: true);
    }

    /// <summary>
    /// Currently hovered series index, or <c>-1</c> when nothing is hovered.
    /// </summary>
    public int HoveredSeriesIndex
    {
        get => _hoveredSeriesIndex;
        set => SetHoverState(value, _hoveredIndex, raiseEvent: true);
    }

    /// <summary>
    /// Ratio of the inner cutout radius to the outer radius for <see cref="MacChartType.Donut"/> charts (clamped to 0.25..0.85).
    /// </summary>
    public float DonutInnerRatio
    {
        get => _donutInnerRatio;
        set
        {
            float clamped = float.IsNaN(value) || float.IsInfinity(value)
                ? 0.58f
                : MathHelper.Clamp(value, 0.25f, 0.85f);
            if (MathHelper.Approximately(_donutInnerRatio, clamped))
                return;
            _donutInnerRatio = clamped;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Raised when a data point, bar segment, or Pie/Donut slice is clicked.
    /// Parameters: <c>(seriesIndex, pointIndex, point)</c>.
    /// </summary>
    public event Action<int, int, MacChartPoint>? PointClicked;

    /// <summary>
    /// Raised when the hovered series or point index changes.
    /// Parameters: <c>(seriesIndex, pointIndex)</c>, or <c>(-1, -1)</c> when cleared.
    /// </summary>
    public event Action<int, int>? HoverChanged;

    /// <summary>
    /// Appends an existing <see cref="MacChartSeries"/> to the chart.
    /// </summary>
    public MacChart AddSeries(MacChartSeries series)
    {
        if (series == null)
            throw new ArgumentNullException(nameof(series));

        _series.Add(series);
        MarkGeometryDirty();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Creates and appends a new <see cref="MacChartSeries"/> from the supplied points.
    /// </summary>
    public MacChart AddSeries(string name, IEnumerable<MacChartPoint> points, MacColor? color = null)
    {
        if (points == null)
            throw new ArgumentNullException(nameof(points));

        var series = new MacChartSeries(name ?? string.Empty, points, color);
        _series.Add(series);
        MarkGeometryDirty();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Removes all series from the chart and clears hover state.
    /// </summary>
    public void ClearSeries()
    {
        _series.Clear();
        _hiddenPieSlices.Clear();
        _hoveredLegendIndex = -1;
        SetHoverState(-1, -1, raiseEvent: true);
        MarkGeometryDirty();
        InvalidateVisual();
    }

    /// <summary>
    /// Toggles the visibility of the series at <paramref name="seriesIndex"/> and refreshes the chart.
    /// </summary>
    public void ToggleSeriesVisibility(int seriesIndex)
    {
        if (seriesIndex < 0 || seriesIndex >= _series.Count)
            return;

        _series[seriesIndex].IsVisible = !_series[seriesIndex].IsVisible;
        if (!_series[seriesIndex].IsVisible && _hoveredSeriesIndex == seriesIndex)
        {
            SetHoverState(-1, -1, raiseEvent: true);
        }

        MarkGeometryDirty();
        InvalidateVisual();
    }

    public override bool HasActiveAnimation => !_piePopSpring.IsSettled || base.HasActiveAnimation;

    public override void OnAnimationTick(double deltaTime)
    {
        _hasAnimationTick = true;
        if (!_piePopSpring.IsSettled)
        {
            _piePopSpring.Step(deltaTime);
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width)
            ? DefaultPreferredWidth
            : Math.Max(MinWidth, availableSize.Width);

        float h = float.IsInfinity(availableSize.Height)
            ? DefaultPreferredHeight
            : Math.Max(MinHeight, Math.Min(availableSize.Height, DefaultPreferredHeight));

        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        MarkGeometryDirty();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled || Bounds.IsEmpty)
            return;

        _lastPointerPosition = e.Position;
        EnsureGeometryLayout(EffectiveTheme);

        // 1. Check interactive legend pills first
        int hitLegend = HitTestLegend(e.Position);
        if (hitLegend >= 0)
        {
            bool legendChanged = _hoveredLegendIndex != hitLegend;
            _hoveredLegendIndex = hitLegend;
            Cursor = MacCursorType.Hand;
            SetHoverState(-1, -1, raiseEvent: true);
            if (legendChanged)
                InvalidateVisual();
            return;
        }

        if (_hoveredLegendIndex != -1)
        {
            _hoveredLegendIndex = -1;
            InvalidateVisual();
        }

        // 2. Hit-test active plot geometry
        if (TryHitTestPlot(e.Position, out int seriesIdx, out int pointIdx))
        {
            Cursor = MacCursorType.Hand;
            SetHoverState(seriesIdx, pointIdx, raiseEvent: true);
            InvalidateVisual();
        }
        else
        {
            Cursor = MacCursorType.Arrow;
            SetHoverState(-1, -1, raiseEvent: true);
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        _lastPointerPosition = null;
        bool hadLegendHover = _hoveredLegendIndex != -1;
        _hoveredLegendIndex = -1;
        Cursor = MacCursorType.Arrow;
        SetHoverState(-1, -1, raiseEvent: true);
        if (hadLegendHover)
            InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (!IsEnabled || e.Button != MacPointerButton.Left || Bounds.IsEmpty)
            return;

        _lastPointerPosition = e.Position;
        EnsureGeometryLayout(EffectiveTheme);

        // 1. Clickable legend pill toggling
        int hitLegend = HitTestLegend(e.Position);
        if (hitLegend >= 0 && hitLegend < _legendHitRects.Count)
        {
            LegendHitItem item = _legendHitRects[hitLegend];
            if (item.SliceIndex >= 0)
            {
                TogglePieSliceVisibility(item.SliceIndex);
            }
            else
            {
                ToggleSeriesVisibility(item.SeriesIndex);
            }

            e.Handled = true;
            return;
        }

        // 2. Plot datum click
        if (TryHitTestPlot(e.Position, out int seriesIdx, out int pointIdx))
        {
            SetHoverState(seriesIdx, pointIdx, raiseEvent: true);
            MacChartPoint? clickedPoint = ResolvePointForEvent(seriesIdx, pointIdx);
            if (clickedPoint != null)
            {
                PointClicked?.Invoke(seriesIdx, pointIdx, clickedPoint);
                e.Handled = true;
            }
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty || Bounds.Width < 4f || Bounds.Height < 4f)
            return;

        MacTheme theme = EffectiveTheme;
        if (_showSurface)
        {
            DrawSurfaceChrome(canvas, theme);
        }

        RecomputeLayout(theme);

        // Header (Title & Subtitle)
        DrawHeader(canvas, theme);

        // Interactive Legend
        if (_showLegend && _legendHitRects.Count > 0)
        {
            DrawLegend(canvas, theme);
        }

        // Chart Body
        if (IsPieChart())
        {
            DrawPieOrDonutChart(canvas, theme);
        }
        else
        {
            DrawCartesianChart(canvas, theme);
        }

        // Floating Frosted Liquid Glass Tooltip
        if (_showTooltipOnHover && (_hoveredIndex >= 0 || (IsPieChart() && _hoveredSeriesIndex >= 0)))
        {
            DrawFloatingTooltip(canvas, theme);
        }
    }

    private void DrawSurfaceChrome(IMacCanvas canvas, MacTheme theme)
    {
        float radius = theme.CardCornerRadius;
        MacCornerRadius corner = new(radius);

        canvas.DrawShadow(Bounds, corner, theme.CardShadow, squircle: true);

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(Bounds, corner, theme.CardGlass, squircle: true);
            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);

            if (theme.CardGlass.TopSpecularHighlight.HasValue)
            {
                float inset = Math.Min(radius, Bounds.Width * 0.25f);
                canvas.DrawLine(
                    new MacPoint(Bounds.Left + inset, Bounds.Top + 0.75f),
                    new MacPoint(Bounds.Right - inset, Bounds.Top + 0.75f),
                    ApplyElementOpacity(theme.CardGlass.TopSpecularHighlight.Value),
                    1f,
                    roundCap: true);
            }
        }
        else
        {
            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.09) : theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);

            if (theme.IsDark)
            {
                float inset = Math.Min(radius, Bounds.Width * 0.2f);
                canvas.DrawLine(
                    new MacPoint(Bounds.Left + inset, Bounds.Top + 0.75f),
                    new MacPoint(Bounds.Right - inset, Bounds.Top + 0.75f),
                    ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.10)),
                    0.85f,
                    roundCap: true);
            }
        }
    }

    private void DrawHeader(IMacCanvas canvas, MacTheme theme)
    {
        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSubtitle = !string.IsNullOrWhiteSpace(_subtitle);
        if (!hasTitle && !hasSubtitle)
            return;

        MacRect inner = Bounds.Deflate(Padding);
        float maxHeaderW = inner.Width;
        if (_showLegend && _legendHitRects.Count > 0 && _legendHitRects[0].IsTopPlaced)
        {
            float legendMinX = inner.Right;
            for (int i = 0; i < _legendHitRects.Count; i++)
            {
                if (_legendHitRects[i].Rect.Left < legendMinX)
                    legendMinX = _legendHitRects[i].Rect.Left;
            }

            maxHeaderW = Math.Max(40f, legendMinX - inner.Left - 12f);
        }

        float y = inner.Top;
        if (hasTitle)
        {
            MacTextStyle titleStyle = CreateTitleStyle(theme);
            canvas.DrawText(_title!, new MacRect(inner.Left, y, maxHeaderW, 20f), titleStyle);
            y += 21f;
        }

        if (hasSubtitle)
        {
            MacTextStyle subtitleStyle = CreateSubtitleStyle(theme);
            canvas.DrawText(_subtitle!, new MacRect(inner.Left, y, maxHeaderW, 16f), subtitleStyle);
        }
    }

    private void DrawLegend(IMacCanvas canvas, MacTheme theme)
    {
        MacTextStyle pillStyle = CreateLegendTextStyle(theme);

        for (int i = 0; i < _legendHitRects.Count; i++)
        {
            LegendHitItem item = _legendHitRects[i];
            MacRect rect = item.Rect;
            if (rect.IsEmpty)
                continue;

            bool isPillHovered = _hoveredLegendIndex == i;
            bool isItemVisible = item.IsVisible;
            MacCornerRadius pillCorner = new(rect.Height * 0.5f);

            MacColor pillBg;
            MacColor? pillStroke = null;
            if (isPillHovered)
            {
                pillBg = theme.ControlHoverBackground;
                pillStroke = theme.BorderLow;
            }
            else if (isItemVisible)
            {
                pillBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.05)
                    : MacColor.FromRgba(0, 0, 0, 0.035);
            }
            else
            {
                pillBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.025)
                    : MacColor.FromRgba(0, 0, 0, 0.02);
            }

            canvas.DrawRoundRect(
                rect,
                pillCorner,
                new MacSolidBrush(ApplyElementOpacity(pillBg)),
                stroke: pillStroke.HasValue ? ApplyElementOpacity(pillStroke.Value) : null,
                strokeWidth: 0.75f,
                squircle: false);

            float dotY = rect.CenterY - (LegendDotSize * 0.5f);
            MacRect dotRect = new(rect.Left + 7f, dotY, LegendDotSize, LegendDotSize);

            if (isItemVisible)
            {
                canvas.DrawEllipse(
                    dotRect,
                    new MacSolidBrush(ApplyElementOpacity(item.Color)),
                    stroke: ApplyElementOpacity(item.Color.Darken(18).WithOpacity(0.35)),
                    strokeWidth: 0.6f);
            }
            else
            {
                canvas.DrawEllipse(
                    dotRect,
                    fill: null,
                    stroke: ApplyElementOpacity(item.Color.WithOpacity(0.45)),
                    strokeWidth: 1.25f);
            }

            float textX = dotRect.Right + 5f;
            float textW = Math.Max(0f, rect.Right - 7f - textX);
            MacColor textColor = isItemVisible
                ? (isPillHovered ? theme.LabelColor : theme.SecondaryLabelColor)
                : theme.TertiaryLabelColor;

            MacTextStyle textStyle = pillStyle with { Color = ApplyElementOpacity(textColor) };
            MacRect textRect = new(textX, rect.Top, textW, rect.Height);
            canvas.DrawText(item.Label, textRect, textStyle);

            // Subtle strikethrough cue when a series or slice is toggled hidden
            if (!isItemVisible && textW > 4f)
            {
                float strikeY = rect.CenterY + 0.5f;
                canvas.DrawLine(
                    new MacPoint(textX, strikeY),
                    new MacPoint(textX + textW, strikeY),
                    ApplyElementOpacity(theme.TertiaryLabelColor),
                    0.85f,
                    roundCap: true);
            }
        }
    }

    private void DrawCartesianChart(IMacCanvas canvas, MacTheme theme)
    {
        MacRect plot = _cachedPlotRect;
        if (plot.Width < 8f || plot.Height < 8f)
            return;

        if (_cachedCategoryCount <= 0 || !HasVisibleCartesianData())
        {
            DrawEmptyState(canvas, theme, plot);
            return;
        }

        // 1. Horizontal gridlines & Y-axis labels
        DrawCartesianAxesAndGrid(canvas, theme, plot);

        // 2. Plot series according to active chart type
        switch (_chartType)
        {
            case MacChartType.Line:
                DrawLineOrAreaSeries(canvas, theme, plot, fillArea: false);
                break;

            case MacChartType.Area:
                DrawLineOrAreaSeries(canvas, theme, plot, fillArea: true);
                break;

            case MacChartType.Bar:
                DrawGroupedBarSeries(canvas, theme, plot);
                break;

            case MacChartType.StackedBar:
                DrawStackedBarSeries(canvas, theme, plot);
                break;
        }
    }

    private void DrawCartesianAxesAndGrid(IMacCanvas canvas, MacTheme theme, MacRect plot)
    {
        IReadOnlyList<double> ticks = _cachedScale.Ticks;
        MacTextStyle yLabelStyle = CreateAxisLabelStyle(theme, MacTextAlignment.End);
        MacTextStyle xLabelStyle = CreateAxisLabelStyle(theme, MacTextAlignment.Center);

        MacColor gridColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.08)
            : MacColor.FromRgba(0, 0, 0, 0.07);
        MacColor baselineColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.14);

        float yLabelRight = plot.Left - 8f;
        float yLabelLeft = Bounds.Left + Padding.Left;
        float yLabelWidth = Math.Max(16f, yLabelRight - yLabelLeft);

        if (_showGridLines && ticks != null)
        {
            for (int i = 0; i < ticks.Count; i++)
            {
                double tick = ticks[i];
                float y = (float)MacChartScaleMath.MapValueToCoordinate(
                    tick,
                    _cachedScale.Min,
                    _cachedScale.Max,
                    plot.Bottom,
                    plot.Top);

                bool isBaseline = i == 0 || Math.Abs(tick) <= 1e-9;
                if (isBaseline)
                {
                    canvas.DrawLine(
                        new MacPoint(plot.Left, y),
                        new MacPoint(plot.Right, y),
                        ApplyElementOpacity(baselineColor),
                        0.9f,
                        roundCap: false);
                }
                else
                {
                    DrawDashedHorizontalLine(
                        canvas,
                        plot.Left,
                        plot.Right,
                        y,
                        ApplyElementOpacity(gridColor),
                        strokeWidth: 0.75f,
                        dashLength: 3.5f,
                        gapLength: 3.5f);
                }

                string tickText = FormatAxisValue(tick);
                MacRect labelRect = new(yLabelLeft, y - 8f, yLabelWidth, 16f);
                canvas.DrawText(tickText, labelRect, yLabelStyle);
            }
        }

        // X-Axis category labels with anti-overlap auto-thinning
        if (_cachedCategoryCount <= 0 || _categoryXs.Count == 0)
            return;

        float maxLabelW = 0f;
        var labels = new string[_cachedCategoryCount];
        for (int i = 0; i < _cachedCategoryCount; i++)
        {
            string lbl = ResolveCategoryLabel(i);
            labels[i] = lbl;
            float w = MacTextMetrics.MeasureSingleLineWidth(lbl, xLabelStyle);
            if (w > maxLabelW)
                maxLabelW = w;
        }

        float spacing = _cachedCategoryCount > 1
            ? plot.Width / (_chartType == MacChartType.Bar || _chartType == MacChartType.StackedBar
                ? _cachedCategoryCount
                : (_cachedCategoryCount - 1))
            : plot.Width;

        int stride = spacing > 1f
            ? Math.Max(1, (int)Math.Ceiling((maxLabelW + 10f) / spacing))
            : 1;

        float labelSlotW = Math.Max(28f, Math.Min(plot.Width, spacing * stride));
        float labelTop = plot.Bottom + 5f;

        for (int i = 0; i < _cachedCategoryCount && i < _categoryXs.Count; i++)
        {
            bool isHoveredCategory = _hoveredIndex == i;
            if (i % stride != 0 && !(i == _cachedCategoryCount - 1 && stride == 1))
            {
                continue;
            }

            float cx = _categoryXs[i];
            float halfW = labelSlotW * 0.5f;
            float left = MathHelper.Clamp(cx - halfW, plot.Left - 8f, plot.Right + 8f - labelSlotW);

            MacTextStyle style = isHoveredCategory
                ? xLabelStyle with { Color = ApplyElementOpacity(theme.LabelColor), Weight = MacFontWeight.SemiBold }
                : xLabelStyle;

            canvas.DrawText(labels[i], new MacRect(left, labelTop, labelSlotW, 16f), style);
        }
    }

    private void DrawLineOrAreaSeries(IMacCanvas canvas, MacTheme theme, MacRect plot, bool fillArea)
    {
        float baselineY = MathHelper.Clamp(
            (float)MacChartScaleMath.MapValueToCoordinate(0d, _cachedScale.Min, _cachedScale.Max, plot.Bottom, plot.Top),
            plot.Top,
            plot.Bottom);

        // Pass 1: Area fills first (back-to-front) so curves remain crisp above translucent fills
        if (fillArea)
        {
            for (int s = 0; s < _series.Count; s++)
            {
                MacChartSeries series = _series[s];
                if (!series.IsVisible || series.Points.Count == 0)
                    continue;

                List<MacPoint> coords = BuildSeriesScreenPoints(series, plot);
                if (coords.Count < 2)
                    continue;

                MacColor seriesColor = ResolveSeriesColor(theme, series, s);
                MacVectorPath areaPath = BuildAreaFillPath(coords, series.SmoothCurve, baselineY, plot.Top, plot.Bottom);

                var areaBrush = new MacLinearGradientBrush(
                    new MacPoint(0f, 0f),
                    new MacPoint(0f, 1f),
                    new[]
                    {
                        new MacGradientStop(0f, ApplyElementOpacity(seriesColor.WithOpacity(theme.IsDark ? 0.36 : 0.27))),
                        new MacGradientStop(0.68f, ApplyElementOpacity(seriesColor.WithOpacity(theme.IsDark ? 0.11 : 0.08))),
                        new MacGradientStop(1f, ApplyElementOpacity(seriesColor.WithOpacity(0.0)))
                    });

                canvas.DrawPath(areaPath, fill: areaBrush, stroke: null, strokeWidth: 0f);
            }
        }

        // Pass 2: Vertical interactive hover crosshair behind strokes & dots
        if (_hoveredIndex >= 0 && _hoveredIndex < _categoryXs.Count)
        {
            float hoverX = _categoryXs[_hoveredIndex];
            MacColor crosshairColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.24)
                : MacColor.FromRgba(0, 0, 0, 0.18);

            DrawDashedVerticalLine(
                canvas,
                hoverX,
                plot.Top,
                plot.Bottom,
                ApplyElementOpacity(crosshairColor),
                strokeWidth: 1f,
                dashLength: 3f,
                gapLength: 3f);
        }

        // Pass 3: Smooth Bezier or straight line strokes + ambient dark-mode glow + data points
        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || series.Points.Count == 0)
                continue;

            List<MacPoint> coords = BuildSeriesScreenPoints(series, plot);
            if (coords.Count == 0)
                continue;

            MacColor seriesColor = ResolveSeriesColor(theme, series, s);

            if (coords.Count >= 2)
            {
                MacVectorPath linePath = BuildCurvePath(coords, series.SmoothCurve, plot.Top, plot.Bottom);

                // Subtle Apple Dark Mode neon-glass under-glow
                if (theme.IsDark)
                {
                    canvas.DrawPath(
                        linePath,
                        fill: null,
                        stroke: ApplyElementOpacity(seriesColor.WithOpacity(0.16)),
                        strokeWidth: series.StrokeWidth + 3.2f,
                        roundCap: true);
                }

                canvas.DrawPath(
                    linePath,
                    fill: null,
                    stroke: ApplyElementOpacity(seriesColor),
                    strokeWidth: series.StrokeWidth,
                    roundCap: true);
            }

            // Static data point dots (always show single-point series so it remains visible)
            if ((_showDataPoints && coords.Count <= 36) || coords.Count == 1)
            {
                MacColor dotCenterFill = theme.IsDark
                    ? MacColor.FromHex("#22242B")
                    : MacColor.White;

                for (int p = 0; p < coords.Count; p++)
                {
                    if (p == _hoveredIndex)
                        continue;

                    MacPoint pt = coords[p];
                    MacColor ptColor = series.Points[p].Color ?? seriesColor;
                    float r = 2.8f;
                    canvas.DrawEllipse(
                        new MacRect(pt.X - r, pt.Y - r, r * 2f, r * 2f),
                        new MacSolidBrush(ApplyElementOpacity(dotCenterFill)),
                        stroke: ApplyElementOpacity(ptColor),
                        strokeWidth: 1.75f);
                }
            }
        }

        // Pass 4: Glowing ringed active hover dot(s) on top of all strokes
        if (_hoveredIndex >= 0)
        {
            MacColor ringCoreFill = theme.IsDark ? MacColor.FromHex("#1D1F26") : MacColor.White;

            for (int s = 0; s < _series.Count; s++)
            {
                MacChartSeries series = _series[s];
                if (!series.IsVisible || _hoveredIndex >= series.Points.Count)
                    continue;

                if (_hoveredIndex >= _categoryXs.Count)
                    continue;

                MacChartPoint datum = series.Points[_hoveredIndex];
                if (!IsFiniteDouble(datum.Value))
                    continue;

                float x = _categoryXs[_hoveredIndex];
                float y = (float)MacChartScaleMath.MapValueToCoordinate(
                    datum.Value,
                    _cachedScale.Min,
                    _cachedScale.Max,
                    plot.Bottom,
                    plot.Top);

                MacColor seriesColor = datum.Color ?? ResolveSeriesColor(theme, series, s);
                bool isPrimaryHovered = _hoveredSeriesIndex == s;

                float haloR = isPrimaryHovered ? 9.5f : 7.5f;
                canvas.DrawEllipse(
                    new MacRect(x - haloR, y - haloR, haloR * 2f, haloR * 2f),
                    new MacSolidBrush(ApplyElementOpacity(seriesColor.WithOpacity(theme.IsDark ? 0.30 : 0.22))));

                float dotR = isPrimaryHovered ? 4.8f : 4.0f;
                canvas.DrawEllipse(
                    new MacRect(x - dotR, y - dotR, dotR * 2f, dotR * 2f),
                    new MacSolidBrush(ApplyElementOpacity(ringCoreFill)),
                    stroke: ApplyElementOpacity(seriesColor),
                    strokeWidth: 2.3f);

                if (isPrimaryHovered)
                {
                    float coreR = 2.1f;
                    canvas.DrawEllipse(
                        new MacRect(x - coreR, y - coreR, coreR * 2f, coreR * 2f),
                        new MacSolidBrush(ApplyElementOpacity(seriesColor)));
                }
            }
        }
    }

    private void DrawGroupedBarSeries(IMacCanvas canvas, MacTheme theme, MacRect plot)
    {
        if (_cachedCategoryCount <= 0)
            return;

        float slotW = plot.Width / _cachedCategoryCount;

        // Subtle vertical column highlight band on hovered category
        if (_hoveredIndex >= 0 && _hoveredIndex < _cachedCategoryCount)
        {
            MacRect bandRect = new(plot.Left + (_hoveredIndex * slotW), plot.Top, slotW, plot.Height);
            MacColor bandColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.04)
                : MacColor.FromRgba(0, 0, 0, 0.03);
            canvas.DrawRoundRect(
                bandRect,
                new MacCornerRadius(6f),
                new MacSolidBrush(ApplyElementOpacity(bandColor)),
                squircle: true);
        }

        for (int i = 0; i < _barHitRects.Count; i++)
        {
            BarHitItem bar = _barHitRects[i];
            if (bar.Rect.IsEmpty || bar.Rect.Height < 0.5f)
                continue;

            bool isBarHovered = _hoveredIndex == bar.PointIndex &&
                                (_hoveredSeriesIndex < 0 || _hoveredSeriesIndex == bar.SeriesIndex);
            bool isCategoryHovered = _hoveredIndex == bar.PointIndex;

            MacColor baseColor = bar.Color;
            MacColor topColor = isBarHovered
                ? baseColor.Lighten(16)
                : (isCategoryHovered ? baseColor.Lighten(10) : baseColor.Lighten(7));
            MacColor bottomColor = isBarHovered
                ? baseColor
                : baseColor.Darken(6);

            float maxR = Math.Min(6.5f, Math.Min(bar.Rect.Width * 0.42f, bar.Rect.Height * 0.48f));
            MacCornerRadius corner = bar.IsNegative
                ? new MacCornerRadius(0f, 0f, maxR, maxR)
                : new MacCornerRadius(maxR, maxR, 0f, 0f);

            MacColor? stroke = isBarHovered
                ? ApplyElementOpacity(baseColor.Lighten(24).WithOpacity(0.75))
                : ApplyElementOpacity(baseColor.Darken(12).WithOpacity(0.18));

            canvas.DrawRoundRect(
                bar.Rect,
                corner,
                MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(topColor),
                    ApplyElementOpacity(bottomColor)),
                stroke: stroke,
                strokeWidth: isBarHovered ? 1.1f : 0.6f,
                squircle: true);
        }
    }

    private void DrawStackedBarSeries(IMacCanvas canvas, MacTheme theme, MacRect plot)
    {
        if (_cachedCategoryCount <= 0)
            return;

        float slotW = plot.Width / _cachedCategoryCount;

        if (_hoveredIndex >= 0 && _hoveredIndex < _cachedCategoryCount)
        {
            MacRect bandRect = new(plot.Left + (_hoveredIndex * slotW), plot.Top, slotW, plot.Height);
            MacColor bandColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.04)
                : MacColor.FromRgba(0, 0, 0, 0.03);
            canvas.DrawRoundRect(
                bandRect,
                new MacCornerRadius(6f),
                new MacSolidBrush(ApplyElementOpacity(bandColor)),
                squircle: true);
        }

        MacColor dividerColor = theme.IsDark
            ? MacColor.FromHex("#24262E")
            : MacColor.White;

        for (int i = 0; i < _barHitRects.Count; i++)
        {
            BarHitItem seg = _barHitRects[i];
            if (seg.Rect.IsEmpty || seg.Rect.Height < 0.5f)
                continue;

            bool isSegHovered = _hoveredIndex == seg.PointIndex && _hoveredSeriesIndex == seg.SeriesIndex;
            bool isCatHovered = _hoveredIndex == seg.PointIndex;

            MacColor baseColor = seg.Color;
            MacColor topColor = isSegHovered
                ? baseColor.Lighten(18)
                : (isCatHovered ? baseColor.Lighten(9) : baseColor.Lighten(5));
            MacColor bottomColor = isSegHovered
                ? baseColor
                : baseColor.Darken(6);

            float maxR = Math.Min(6.5f, Math.Min(seg.Rect.Width * 0.42f, seg.Rect.Height * 0.48f));
            MacCornerRadius corner = MacCornerRadius.Zero;
            if (seg.RoundTop && !seg.IsNegative)
            {
                corner = new MacCornerRadius(maxR, maxR, 0f, 0f);
            }
            else if (seg.RoundBottom && seg.IsNegative)
            {
                corner = new MacCornerRadius(0f, 0f, maxR, maxR);
            }

            canvas.DrawRoundRect(
                seg.Rect,
                corner,
                MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(topColor),
                    ApplyElementOpacity(bottomColor)),
                stroke: isSegHovered
                    ? ApplyElementOpacity(baseColor.Lighten(26).WithOpacity(0.85))
                    : ApplyElementOpacity(dividerColor.WithOpacity(0.75)),
                strokeWidth: isSegHovered ? 1.15f : 0.85f,
                squircle: true);
        }
    }

    private void DrawPieOrDonutChart(IMacCanvas canvas, MacTheme theme)
    {
        if (_pieSlices.Count == 0 || _cachedPieOuterRadius <= 4f || _cachedPieTotal <= 0d)
        {
            DrawEmptyState(canvas, theme, _cachedPlotRect.IsEmpty ? Bounds.Deflate(Padding) : _cachedPlotRect);
            return;
        }

        bool isDonut = _chartType == MacChartType.Donut;
        float outerR = _cachedPieOuterRadius;
        float innerR = isDonut ? _cachedPieInnerRadius : 0f;
        MacColor separatorStroke = theme.IsDark
            ? MacColor.FromRgb(theme.CardBackground.R, theme.CardBackground.G, theme.CardBackground.B)
            : MacColor.White;

        float popFactor = _hasAnimationTick ? (float)MathHelper.Clamp(_piePopSpring.Value, 0d, 1.3d) : 1f;

        PieSliceLayout? hoveredSlice = null;

        for (int i = 0; i < _pieSlices.Count; i++)
        {
            PieSliceLayout slice = _pieSlices[i];
            bool isHovered = IsPieSliceHovered(slice);
            if (isHovered)
            {
                hoveredSlice = slice;
            }

            float cx = _cachedPieCenter.X;
            float cy = _cachedPieCenter.Y;
            if (isHovered && _pieSlices.Count > 1)
            {
                double midAngle = slice.StartAngle + (slice.SweepAngle * 0.5);
                float offset = PiePopOutDistance * popFactor;
                cx += (float)(Math.Cos(midAngle) * offset);
                cy += (float)(Math.Sin(midAngle) * offset);
            }

            MacVectorPath wedgePath = BuildPieWedgePath(cx, cy, innerR, outerR, slice.StartAngle, slice.SweepAngle);

            MacColor fillTop = isHovered ? slice.Color.Lighten(13) : slice.Color.Lighten(5);
            MacColor fillBottom = isHovered ? slice.Color : slice.Color.Darken(6);
            MacBrush brush = MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(fillTop),
                ApplyElementOpacity(fillBottom));

            MacColor? stroke = _pieSlices.Count > 1
                ? ApplyElementOpacity(separatorStroke)
                : (isHovered ? ApplyElementOpacity(slice.Color.Lighten(22)) : null);

            canvas.DrawPath(
                wedgePath,
                fill: brush,
                stroke: stroke,
                strokeWidth: _pieSlices.Count > 1 ? 1.8f : 1f,
                roundCap: true);
        }

        // Centered Total / Active Slice KPI Readout inside Donut Hole
        if (isDonut && innerR >= 22f)
        {
            DrawDonutCenterKpi(canvas, theme, innerR, hoveredSlice);
        }
    }

    private void DrawDonutCenterKpi(
        IMacCanvas canvas,
        MacTheme theme,
        float innerR,
        PieSliceLayout? hoveredSlice)
    {
        float boxW = innerR * 1.72f;
        float valueFontSize = MathHelper.Clamp(innerR * 0.42f, 13f, 24f);
        float labelFontSize = MathHelper.Clamp(innerR * 0.21f, 9.5f, 12f);

        string primaryText;
        string secondaryText;
        MacColor primaryColor = theme.LabelColor;

        if (hoveredSlice.HasValue && _cachedPieTotal > 0d)
        {
            PieSliceLayout active = hoveredSlice.Value;
            double pct = (active.Value / _cachedPieTotal) * 100d;
            primaryText = FormatValue(active.Value);
            secondaryText = string.Format(
                CultureInfo.InvariantCulture,
                "{0} ({1:0.#}%)",
                active.Label,
                pct);
        }
        else
        {
            primaryText = FormatValue(_cachedPieTotal);
            secondaryText = MacLocalization.Current.Get("common.total", "Total");
        }

        MacTextStyle valueStyle = theme.Typography.Title1 with
        {
            FontFamily = "SF Pro Display",
            FontSize = valueFontSize,
            Weight = MacFontWeight.Bold,
            LetterSpacing = -0.35f,
            Color = ApplyElementOpacity(primaryColor),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Bottom,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        MacTextStyle captionStyle = theme.Typography.Caption1 with
        {
            FontSize = labelFontSize,
            Weight = MacFontWeight.Medium,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Top,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        float valH = valueFontSize + 5f;
        float capH = labelFontSize + 5f;
        float totalH = valH + capH + 2f;
        float topY = _cachedPieCenter.Y - (totalH * 0.5f);
        float leftX = _cachedPieCenter.X - (boxW * 0.5f);

        canvas.DrawText(primaryText, new MacRect(leftX, topY, boxW, valH), valueStyle);
        canvas.DrawText(secondaryText, new MacRect(leftX, topY + valH + 2f, boxW, capH), captionStyle);
    }

    private void DrawFloatingTooltip(IMacCanvas canvas, MacTheme theme)
    {
        if (IsPieChart())
        {
            DrawPieTooltip(canvas, theme);
        }
        else
        {
            DrawCartesianTooltip(canvas, theme);
        }
    }

    private void DrawCartesianTooltip(IMacCanvas canvas, MacTheme theme)
    {
        if (_hoveredIndex < 0 || _hoveredIndex >= _categoryXs.Count)
            return;

        var rows = new List<TooltipRow>();
        double sum = 0d;
        float anchorY = _cachedPlotRect.CenterY;
        bool hasPrimaryAnchorY = false;

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || _hoveredIndex >= series.Points.Count)
                continue;

            MacChartPoint pt = series.Points[_hoveredIndex];
            if (!IsFiniteDouble(pt.Value))
                continue;

            MacColor color = pt.Color ?? ResolveSeriesColor(theme, series, s);
            bool isPrimary = _hoveredSeriesIndex == s;
            string name = string.IsNullOrWhiteSpace(series.Name)
                ? MacLocalization.Current.Format("common.seriesFormat", s + 1)
                : series.Name;
            rows.Add(new TooltipRow(name, FormatValue(pt.Value), color, isPrimary));
            sum += pt.Value;

            if (isPrimary || !hasPrimaryAnchorY)
            {
                anchorY = (float)MacChartScaleMath.MapValueToCoordinate(
                    pt.Value,
                    _cachedScale.Min,
                    _cachedScale.Max,
                    _cachedPlotRect.Bottom,
                    _cachedPlotRect.Top);
                if (isPrimary)
                    hasPrimaryAnchorY = true;
            }
        }

        if (rows.Count == 0)
            return;

        string headerText = ResolveCategoryLabel(_hoveredIndex);
        bool showTotalRow = _chartType == MacChartType.StackedBar && rows.Count > 1;
        string totalStr = showTotalRow ? FormatValue(sum) : string.Empty;

        MacTextStyle headerStyle = CreateTooltipHeaderStyle(theme);
        MacTextStyle nameStyle = CreateTooltipNameStyle(theme);
        MacTextStyle valueStyle = CreateTooltipValueStyle(theme);

        float padX = 11f;
        float padY = 8f;
        float headerH = 16f;
        float rowH = 17f;

        float contentW = MacTextMetrics.MeasureSingleLineWidth(headerText, headerStyle);
        for (int i = 0; i < rows.Count; i++)
        {
            float nameW = MacTextMetrics.MeasureSingleLineWidth(rows[i].Name, nameStyle);
            float valW = MacTextMetrics.MeasureSingleLineWidth(rows[i].ValueText, valueStyle);
            float rowW = 7f + 6f + nameW + 14f + valW;
            if (rowW > contentW)
                contentW = rowW;
        }

        string totalLabel = showTotalRow ? MacLocalization.Current.Get("common.total", "Total") : string.Empty;
        if (showTotalRow)
        {
            float totW = MacTextMetrics.MeasureSingleLineWidth(totalLabel, nameStyle) + 16f +
                         MacTextMetrics.MeasureSingleLineWidth(totalStr, valueStyle);
            if (totW > contentW)
                contentW = totW;
        }

        float cardW = Math.Min(Math.Max(92f, contentW + (padX * 2f)), Math.Max(92f, Bounds.Width - 16f));
        float cardH = (padY * 2f) + headerH + 5f + (rows.Count * rowH) + (showTotalRow ? (rowH + 6f) : 0f);

        float hoverX = _categoryXs[_hoveredIndex];
        float cardX = hoverX + 12f;
        if (cardX + cardW > Bounds.Right - 8f)
        {
            cardX = hoverX - 12f - cardW;
        }
        cardX = MathHelper.Clamp(cardX, Bounds.Left + 8f, Math.Max(Bounds.Left + 8f, Bounds.Right - cardW - 8f));

        float minCardY = Math.Max(Bounds.Top + 8f, _cachedPlotRect.Top - 2f);
        float maxCardY = Math.Max(minCardY, Bounds.Bottom - cardH - 8f);
        float cardY = MathHelper.Clamp(
            anchorY - (cardH * 0.5f),
            minCardY,
            maxCardY);

        MacRect cardRect = new(cardX, cardY, cardW, cardH);
        DrawLiquidGlassTooltipChrome(canvas, theme, cardRect);

        float y = cardRect.Top + padY;
        float innerX = cardRect.Left + padX;
        float innerW = cardRect.Width - (padX * 2f);

        canvas.DrawText(headerText, new MacRect(innerX, y, innerW, headerH), headerStyle);
        y += headerH + 5f;

        for (int i = 0; i < rows.Count; i++)
        {
            TooltipRow row = rows[i];
            float dotY = y + ((rowH - 7f) * 0.5f);
            canvas.DrawEllipse(
                new MacRect(innerX, dotY, 7f, 7f),
                new MacSolidBrush(ApplyElementOpacity(row.Color)));

            MacTextStyle rowNameStyle = row.IsPrimary
                ? nameStyle with { Color = ApplyElementOpacity(theme.LabelColor), Weight = MacFontWeight.Medium }
                : nameStyle;

            float valW = MacTextMetrics.MeasureSingleLineWidth(row.ValueText, valueStyle) + 4f;
            float nameX = innerX + 13f;
            float nameW = Math.Max(10f, innerW - 13f - valW - 6f);

            canvas.DrawText(row.Name, new MacRect(nameX, y, nameW, rowH), rowNameStyle);
            canvas.DrawText(row.ValueText, new MacRect(cardRect.Right - padX - valW, y, valW, rowH), valueStyle);
            y += rowH;
        }

        if (showTotalRow)
        {
            y += 2f;
            canvas.DrawLine(
                new MacPoint(innerX, y),
                new MacPoint(cardRect.Right - padX, y),
                ApplyElementOpacity(theme.SeparatorColor),
                0.75f,
                roundCap: false);
            y += 4f;

            float totValW = MacTextMetrics.MeasureSingleLineWidth(totalStr, valueStyle) + 4f;
            canvas.DrawText(totalLabel, new MacRect(innerX, y, Math.Max(10f, innerW - totValW - 6f), rowH),
                nameStyle with { Color = ApplyElementOpacity(theme.LabelColor), Weight = MacFontWeight.SemiBold });
            canvas.DrawText(totalStr, new MacRect(cardRect.Right - padX - totValW, y, totValW, rowH), valueStyle);
        }
    }

    private void DrawPieTooltip(IMacCanvas canvas, MacTheme theme)
    {
        PieSliceLayout? active = null;
        for (int i = 0; i < _pieSlices.Count; i++)
        {
            if (IsPieSliceHovered(_pieSlices[i]))
            {
                active = _pieSlices[i];
                break;
            }
        }

        if (!active.HasValue || _cachedPieTotal <= 0d)
            return;

        PieSliceLayout slice = active.Value;
        double pct = (slice.Value / _cachedPieTotal) * 100d;
        string detailText = string.Format(
            CultureInfo.InvariantCulture,
            "{0}  ({1:0.#}%)",
            FormatValue(slice.Value),
            pct);

        MacTextStyle headerStyle = CreateTooltipHeaderStyle(theme);
        MacTextStyle detailStyle = CreateTooltipValueStyle(theme) with
        {
            Alignment = MacTextAlignment.Start,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Weight = MacFontWeight.Medium
        };

        float padX = 11f;
        float padY = 8f;
        float titleW = 8f + 6f + MacTextMetrics.MeasureSingleLineWidth(slice.Label, headerStyle);
        float detailW = MacTextMetrics.MeasureSingleLineWidth(detailText, detailStyle);
        float cardW = Math.Min(Math.Max(96f, Math.Max(titleW, detailW) + (padX * 2f)), Math.Max(96f, Bounds.Width - 16f));
        float cardH = (padY * 2f) + 17f + 3f + 16f;

        MacPoint anchor;
        if (_lastPointerPosition.HasValue)
        {
            anchor = _lastPointerPosition.Value;
        }
        else
        {
            double mid = slice.StartAngle + (slice.SweepAngle * 0.5);
            float dist = _cachedPieOuterRadius * 0.72f;
            anchor = new MacPoint(
                _cachedPieCenter.X + (float)(Math.Cos(mid) * dist),
                _cachedPieCenter.Y + (float)(Math.Sin(mid) * dist));
        }

        float cardX = anchor.X + 14f;
        if (cardX + cardW > Bounds.Right - 8f)
        {
            cardX = anchor.X - 14f - cardW;
        }
        cardX = MathHelper.Clamp(cardX, Bounds.Left + 8f, Math.Max(Bounds.Left + 8f, Bounds.Right - cardW - 8f));
        float cardY = MathHelper.Clamp(anchor.Y - (cardH * 0.5f), Bounds.Top + 8f, Math.Max(Bounds.Top + 8f, Bounds.Bottom - cardH - 8f));

        MacRect cardRect = new(cardX, cardY, cardW, cardH);
        DrawLiquidGlassTooltipChrome(canvas, theme, cardRect);

        float innerX = cardRect.Left + padX;
        float innerY = cardRect.Top + padY;
        float innerW = cardRect.Width - (padX * 2f);

        canvas.DrawEllipse(
            new MacRect(innerX, innerY + 4.5f, 8f, 8f),
            new MacSolidBrush(ApplyElementOpacity(slice.Color)));

        canvas.DrawText(slice.Label, new MacRect(innerX + 14f, innerY, Math.Max(10f, innerW - 14f), 17f), headerStyle);
        canvas.DrawText(detailText, new MacRect(innerX, innerY + 20f, innerW, 16f), detailStyle);
    }

    private void DrawLiquidGlassTooltipChrome(IMacCanvas canvas, MacTheme theme, MacRect rect)
    {
        float radius = theme.IsLiquidGlass ? 11f : 8f;
        MacCornerRadius corner = new(radius);

        MacBoxShadow shadow = new(
            0f,
            6f,
            18f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.50 : 0.18));

        canvas.DrawShadow(rect, corner, shadow, squircle: true);
        canvas.DrawBackdropBlur(rect, corner, theme.OverlayGlass, squircle: true);
        canvas.DrawRoundRect(
            rect,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.22) : theme.BorderMid),
            strokeWidth: 0.9f,
            squircle: true);
    }

    private void DrawEmptyState(IMacCanvas canvas, MacTheme theme, MacRect area)
    {
        string text = EmptyText;
        if (string.IsNullOrEmpty(text))
            return;

        MacTextStyle style = theme.Typography.Subheadline with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Medium,
            Color = ApplyElementOpacity(theme.TertiaryLabelColor),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        canvas.DrawText(text, area, style);
    }

    // -------------------------------------------------------------------------
    // Geometry & Hit-Test Layout Calculation
    // -------------------------------------------------------------------------

    private void EnsureGeometryLayout(MacTheme theme)
    {
        if (!_geometryDirty && !Bounds.IsEmpty)
            return;

        RecomputeLayout(theme);
    }

    private void RecomputeLayout(MacTheme theme)
    {
        _geometryDirty = false;
        _legendHitRects.Clear();
        _barHitRects.Clear();
        _pointHitItems.Clear();
        _pieSlices.Clear();
        _categoryXs.Clear();
        _cachedPlotRect = MacRect.Empty;
        _cachedCategoryCount = 0;
        _cachedPieOuterRadius = 0f;
        _cachedPieInnerRadius = 0f;
        _cachedPieTotal = 0d;

        if (Bounds.IsEmpty || Bounds.Width < 12f || Bounds.Height < 12f)
            return;

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        bool hasTitle = !string.IsNullOrWhiteSpace(_title);
        bool hasSubtitle = !string.IsNullOrWhiteSpace(_subtitle);
        float titleBlockH = 0f;
        float titleBlockW = 0f;

        if (hasTitle)
        {
            titleBlockH += 20f;
            titleBlockW = Math.Max(titleBlockW, MacTextMetrics.MeasureSingleLineWidth(_title!, CreateTitleStyle(theme)));
        }

        if (hasSubtitle)
        {
            titleBlockH += (hasTitle ? 17f : 16f);
            titleBlockW = Math.Max(titleBlockW, MacTextMetrics.MeasureSingleLineWidth(_subtitle!, CreateSubtitleStyle(theme)));
        }

        // Build legend descriptors & compute top-right vs bottom placement
        List<LegendDescriptor> descriptors = BuildLegendDescriptors(theme);
        float headerTotalH = titleBlockH > 0f ? titleBlockH + 10f : 0f;
        float bottomLegendH = 0f;

        if (_showLegend && descriptors.Count > 0)
        {
            MacTextStyle legendStyle = CreateLegendTextStyle(theme);
            var pillWidths = new float[descriptors.Count];
            float singleRowW = 0f;
            for (int i = 0; i < descriptors.Count; i++)
            {
                float textW = MacTextMetrics.MeasureSingleLineWidth(descriptors[i].Label, legendStyle);
                float pillW = Math.Min(inner.Width, 7f + LegendDotSize + 5f + textW + 8f);
                pillWidths[i] = pillW;
                singleRowW += pillW + (i > 0 ? LegendPillGap : 0f);
            }

            float topAvailableW = titleBlockW > 0f ? (inner.Width - titleBlockW - 14f) : inner.Width;
            bool placeAtTopRight = !IsPieChart()
                ? (descriptors.Count <= 5 && singleRowW <= topAvailableW)
                : (descriptors.Count <= 4 && singleRowW <= topAvailableW);

            if (placeAtTopRight)
            {
                float rowY = titleBlockH > 0f
                    ? inner.Top + Math.Max(0f, (titleBlockH - LegendPillHeight) * 0.5f)
                    : inner.Top;

                float cursorX = inner.Right - singleRowW;
                for (int i = 0; i < descriptors.Count; i++)
                {
                    MacRect pillRect = new(cursorX, rowY, pillWidths[i], LegendPillHeight);
                    LegendDescriptor d = descriptors[i];
                    _legendHitRects.Add(new LegendHitItem(pillRect, d.Label, d.Color, d.IsVisible, d.SeriesIndex, d.SliceIndex, IsTopPlaced: true));
                    cursorX += pillWidths[i] + LegendPillGap;
                }

                headerTotalH = Math.Max(headerTotalH, LegendPillHeight + 10f);
            }
            else
            {
                // Wrapped centered bottom legend rows
                var rows = new List<(int Start, int Count, float TotalWidth)>();
                int rowStart = 0;
                float curW = 0f;
                for (int i = 0; i < descriptors.Count; i++)
                {
                    float nextW = curW == 0f ? pillWidths[i] : curW + LegendPillGap + pillWidths[i];
                    if (curW > 0f && nextW > inner.Width)
                    {
                        rows.Add((rowStart, i - rowStart, curW));
                        rowStart = i;
                        curW = pillWidths[i];
                    }
                    else
                    {
                        curW = nextW;
                    }
                }
                rows.Add((rowStart, descriptors.Count - rowStart, curW));

                float totalRowsH = (rows.Count * LegendPillHeight) + ((rows.Count - 1) * LegendPillGap);
                bottomLegendH = totalRowsH + 10f;
                float startY = inner.Bottom - totalRowsH;

                for (int r = 0; r < rows.Count; r++)
                {
                    (int start, int count, float rowW) = rows[r];
                    float rx = inner.Left + Math.Max(0f, (inner.Width - rowW) * 0.5f);
                    float ry = startY + (r * (LegendPillHeight + LegendPillGap));
                    for (int k = 0; k < count; k++)
                    {
                        int idx = start + k;
                        MacRect pillRect = new(rx, ry, pillWidths[idx], LegendPillHeight);
                        LegendDescriptor d = descriptors[idx];
                        _legendHitRects.Add(new LegendHitItem(pillRect, d.Label, d.Color, d.IsVisible, d.SeriesIndex, d.SliceIndex, IsTopPlaced: false));
                        rx += pillWidths[idx] + LegendPillGap;
                    }
                }
            }
        }

        float plotRegionTop = inner.Top + headerTotalH;
        float plotRegionBottom = inner.Bottom - bottomLegendH;
        float plotRegionH = Math.Max(12f, plotRegionBottom - plotRegionTop);

        if (IsPieChart())
        {
            _cachedPlotRect = new MacRect(inner.Left, plotRegionTop, inner.Width, plotRegionH);
            ComputePieGeometry(theme, _cachedPlotRect);
        }
        else
        {
            ComputeCartesianGeometry(theme, inner, plotRegionTop, plotRegionBottom);
        }
    }

    private void ComputeCartesianGeometry(MacTheme theme, MacRect inner, float regionTop, float regionBottom)
    {
        int maxPoints = 0;
        for (int s = 0; s < _series.Count; s++)
        {
            if (_series[s].IsVisible && _series[s].Points.Count > maxPoints)
                maxPoints = _series[s].Points.Count;
        }

        _cachedCategoryCount = maxPoints;

        float approxPlotH = Math.Max(40f, regionBottom - regionTop - XAxisHeight - 8f);
        int targetTicks = MathHelper.Clamp((int)Math.Floor(approxPlotH / 30f), 4, 6);

        ComputeCartesianDomain(out double dataMin, out double dataMax, out bool includeZero);
        _cachedScale = MacChartScaleMath.ComputeNiceScale(dataMin, dataMax, targetTicks, includeZero);

        // Dynamically measure widest Y-axis tick label
        float yAxisWidth = 0f;
        if (_showGridLines)
        {
            MacTextStyle yStyle = CreateAxisLabelStyle(theme, MacTextAlignment.End);
            float widestTick = 0f;
            for (int i = 0; i < _cachedScale.Ticks.Count; i++)
            {
                string label = FormatAxisValue(_cachedScale.Ticks[i]);
                float w = MacTextMetrics.MeasureSingleLineWidth(label, yStyle);
                if (w > widestTick)
                    widestTick = w;
            }

            yAxisWidth = MathHelper.Clamp(widestTick + 10f, 28f, 72f);
        }

        float plotLeft = inner.Left + yAxisWidth;
        float plotTop = regionTop + 8f;
        float plotW = Math.Max(16f, inner.Width - yAxisWidth - 10f);
        float plotH = Math.Max(16f, (regionBottom - plotTop) - XAxisHeight);
        _cachedPlotRect = new MacRect(plotLeft, plotTop, plotW, plotH);

        if (_cachedCategoryCount <= 0)
            return;

        if (_chartType == MacChartType.Line || _chartType == MacChartType.Area)
        {
            float insetX = _cachedCategoryCount > 1 ? Math.Min(8f, plotW * 0.03f) : 0f;
            float usableW = Math.Max(0f, plotW - (insetX * 2f));

            for (int i = 0; i < _cachedCategoryCount; i++)
            {
                float x = _cachedCategoryCount == 1
                    ? _cachedPlotRect.CenterX
                    : (_cachedPlotRect.Left + insetX + (usableW * i / (_cachedCategoryCount - 1)));
                _categoryXs.Add(x);
            }

            for (int s = 0; s < _series.Count; s++)
            {
                MacChartSeries series = _series[s];
                if (!series.IsVisible)
                    continue;

                for (int p = 0; p < series.Points.Count && p < _categoryXs.Count; p++)
                {
                    double val = series.Points[p].Value;
                    if (!IsFiniteDouble(val))
                        continue;

                    float y = (float)MacChartScaleMath.MapValueToCoordinate(
                        val,
                        _cachedScale.Min,
                        _cachedScale.Max,
                        _cachedPlotRect.Bottom,
                        _cachedPlotRect.Top);
                    _pointHitItems.Add(new PointHitItem(new MacPoint(_categoryXs[p], y), s, p));
                }
            }
        }
        else if (_chartType == MacChartType.Bar)
        {
            ComputeGroupedBarRects(theme, _cachedPlotRect);
        }
        else if (_chartType == MacChartType.StackedBar)
        {
            ComputeStackedBarRects(theme, _cachedPlotRect);
        }
    }

    private void ComputeGroupedBarRects(MacTheme theme, MacRect plot)
    {
        var visibleIndices = new List<int>();
        for (int s = 0; s < _series.Count; s++)
        {
            if (_series[s].IsVisible && _series[s].Points.Count > 0)
                visibleIndices.Add(s);
        }

        if (visibleIndices.Count == 0 || _cachedCategoryCount <= 0)
            return;

        float slotW = plot.Width / _cachedCategoryCount;
        float maxGroupW = Math.Min(slotW * 0.72f, (visibleIndices.Count * 42f) + ((visibleIndices.Count - 1) * 4f));
        float barGap = visibleIndices.Count > 1 ? Math.Min(4f, maxGroupW * 0.08f) : 0f;
        float barW = Math.Max(3f, (maxGroupW - (barGap * (visibleIndices.Count - 1))) / visibleIndices.Count);
        float actualGroupW = (barW * visibleIndices.Count) + (barGap * (visibleIndices.Count - 1));

        float baselineY = MathHelper.Clamp(
            (float)MacChartScaleMath.MapValueToCoordinate(0d, _cachedScale.Min, _cachedScale.Max, plot.Bottom, plot.Top),
            plot.Top,
            plot.Bottom);

        for (int i = 0; i < _cachedCategoryCount; i++)
        {
            float slotCenterX = plot.Left + (i * slotW) + (slotW * 0.5f);
            _categoryXs.Add(slotCenterX);
            float groupStartX = slotCenterX - (actualGroupW * 0.5f);

            for (int v = 0; v < visibleIndices.Count; v++)
            {
                int s = visibleIndices[v];
                MacChartSeries series = _series[s];
                if (i >= series.Points.Count)
                    continue;

                MacChartPoint pt = series.Points[i];
                if (!IsFiniteDouble(pt.Value))
                    continue;

                float valY = (float)MacChartScaleMath.MapValueToCoordinate(
                    pt.Value,
                    _cachedScale.Min,
                    _cachedScale.Max,
                    plot.Bottom,
                    plot.Top);
                valY = MathHelper.Clamp(valY, plot.Top, plot.Bottom);

                bool isNeg = pt.Value < 0d;
                float topY = isNeg ? baselineY : valY;
                float botY = isNeg ? valY : baselineY;
                float h = Math.Max(0f, botY - topY);

                MacRect barRect = new(groupStartX + (v * (barW + barGap)), topY, barW, h);
                MacColor color = pt.Color ?? ResolveSeriesColor(theme, series, s);
                _barHitRects.Add(new BarHitItem(barRect, s, i, color, isNeg, RoundTop: !isNeg, RoundBottom: isNeg));
            }
        }
    }

    private void ComputeStackedBarRects(MacTheme theme, MacRect plot)
    {
        if (_cachedCategoryCount <= 0)
            return;

        float slotW = plot.Width / _cachedCategoryCount;
        float barW = Math.Max(4f, Math.Min(slotW * 0.56f, 52f));

        for (int i = 0; i < _cachedCategoryCount; i++)
        {
            float slotCenterX = plot.Left + (i * slotW) + (slotW * 0.5f);
            _categoryXs.Add(slotCenterX);
            float barX = slotCenterX - (barW * 0.5f);

            // Identify topmost positive and bottommost negative series for Squircle end rounding
            int topPosSeries = -1;
            int bottomNegSeries = -1;
            for (int s = 0; s < _series.Count; s++)
            {
                MacChartSeries series = _series[s];
                if (!series.IsVisible || i >= series.Points.Count)
                    continue;

                double val = series.Points[i].Value;
                if (!IsFiniteDouble(val))
                    continue;

                if (val > 0d)
                    topPosSeries = s;
                else if (val < 0d)
                    bottomNegSeries = s;
            }

            double posAccum = 0d;
            double negAccum = 0d;

            for (int s = 0; s < _series.Count; s++)
            {
                MacChartSeries series = _series[s];
                if (!series.IsVisible || i >= series.Points.Count)
                    continue;

                MacChartPoint pt = series.Points[i];
                if (!IsFiniteDouble(pt.Value) || Math.Abs(pt.Value) <= 1e-12)
                    continue;

                bool isNeg = pt.Value < 0d;
                double v0;
                double v1;
                if (isNeg)
                {
                    v0 = negAccum;
                    negAccum += pt.Value;
                    v1 = negAccum;
                }
                else
                {
                    v0 = posAccum;
                    posAccum += pt.Value;
                    v1 = posAccum;
                }

                float y0 = MathHelper.Clamp(
                    (float)MacChartScaleMath.MapValueToCoordinate(v0, _cachedScale.Min, _cachedScale.Max, plot.Bottom, plot.Top),
                    plot.Top,
                    plot.Bottom);
                float y1 = MathHelper.Clamp(
                    (float)MacChartScaleMath.MapValueToCoordinate(v1, _cachedScale.Min, _cachedScale.Max, plot.Bottom, plot.Top),
                    plot.Top,
                    plot.Bottom);

                float topY = Math.Min(y0, y1);
                float h = Math.Max(0f, Math.Abs(y1 - y0));
                if (h < 0.25f)
                    continue;

                MacColor color = pt.Color ?? ResolveSeriesColor(theme, series, s);
                MacRect segRect = new(barX, topY, barW, h);
                _barHitRects.Add(new BarHitItem(
                    segRect,
                    s,
                    i,
                    color,
                    isNeg,
                    RoundTop: !isNeg && s == topPosSeries,
                    RoundBottom: isNeg && s == bottomNegSeries));
            }
        }
    }

    private void ComputePieGeometry(MacTheme theme, MacRect pieArea)
    {
        float diameter = Math.Max(20f, Math.Min(pieArea.Width, pieArea.Height) - (PiePopOutDistance * 2.5f));
        _cachedPieOuterRadius = diameter * 0.5f;
        _cachedPieInnerRadius = _chartType == MacChartType.Donut
            ? _cachedPieOuterRadius * _donutInnerRatio
            : 0f;
        _cachedPieCenter = new MacPoint(pieArea.CenterX, pieArea.CenterY);

        var rawSlices = new List<(string Label, double Value, MacColor Color, int SeriesIndex, int PointIndex)>();

        if (_series.Count == 1)
        {
            MacChartSeries single = _series[0];
            if (single.IsVisible)
            {
                for (int p = 0; p < single.Points.Count; p++)
                {
                    if (_hiddenPieSlices.Contains(p))
                        continue;

                    MacChartPoint pt = single.Points[p];
                    if (!IsFiniteDouble(pt.Value) || pt.Value <= 0d)
                        continue;

                    string lbl = string.IsNullOrWhiteSpace(pt.Label)
                        ? MacLocalization.Current.Format("common.sliceFormat", p + 1)
                        : pt.Label;
                    MacColor color = pt.Color ?? ResolvePaletteColor(theme, p);
                    rawSlices.Add((lbl, pt.Value, color, 0, p));
                }
            }
        }
        else
        {
            for (int s = 0; s < _series.Count; s++)
            {
                MacChartSeries series = _series[s];
                if (!series.IsVisible || series.Points.Count == 0)
                    continue;

                double sum = 0d;
                for (int p = 0; p < series.Points.Count; p++)
                {
                    double v = series.Points[p].Value;
                    if (IsFiniteDouble(v) && v > 0d)
                        sum += v;
                }

                if (sum <= 0d)
                    continue;

                string lbl = string.IsNullOrWhiteSpace(series.Name)
                    ? MacLocalization.Current.Format("common.seriesFormat", s + 1)
                    : series.Name;
                MacColor color = ResolveSeriesColor(theme, series, s);
                rawSlices.Add((lbl, sum, color, s, 0));
            }
        }

        double total = 0d;
        for (int i = 0; i < rawSlices.Count; i++)
            total += rawSlices[i].Value;

        _cachedPieTotal = total;
        if (total <= 0d)
            return;

        double currentAngle = -HalfPi; // 12 o'clock Apple Watch / Health start
        double currentOffset = 0d;
        for (int i = 0; i < rawSlices.Count; i++)
        {
            var entry = rawSlices[i];
            double sweep = (entry.Value / total) * TwoPi;
            _pieSlices.Add(new PieSliceLayout(
                entry.Label,
                entry.Value,
                entry.Color,
                currentAngle,
                currentOffset,
                sweep,
                entry.SeriesIndex,
                entry.PointIndex));
            currentAngle += sweep;
            currentOffset += sweep;
        }
    }

    private void ComputeCartesianDomain(out double dataMin, out double dataMax, out bool includeZero)
    {
        bool any = false;
        dataMin = double.MaxValue;
        dataMax = double.MinValue;

        if (_chartType == MacChartType.StackedBar)
        {
            includeZero = true;
            for (int i = 0; i < _cachedCategoryCount; i++)
            {
                double posSum = 0d;
                double negSum = 0d;
                bool catHasData = false;

                for (int s = 0; s < _series.Count; s++)
                {
                    MacChartSeries series = _series[s];
                    if (!series.IsVisible || i >= series.Points.Count)
                        continue;

                    double v = series.Points[i].Value;
                    if (!IsFiniteDouble(v))
                        continue;

                    catHasData = true;
                    if (v >= 0d)
                        posSum += v;
                    else
                        negSum += v;
                }

                if (catHasData)
                {
                    any = true;
                    if (posSum > dataMax) dataMax = posSum;
                    if (negSum < dataMin) dataMin = negSum;
                }
            }

            if (!any)
            {
                dataMin = 0d;
                dataMax = 100d;
            }

            return;
        }

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible)
                continue;

            for (int p = 0; p < series.Points.Count; p++)
            {
                double v = series.Points[p].Value;
                if (!IsFiniteDouble(v))
                    continue;

                any = true;
                if (v < dataMin) dataMin = v;
                if (v > dataMax) dataMax = v;
            }
        }

        if (!any)
        {
            dataMin = 0d;
            dataMax = 100d;
            includeZero = true;
            return;
        }

        // Anchor Bar & Area to zero for accurate magnitude encoding; allow Stocks-style tight range on Line
        if (_chartType == MacChartType.Line && dataMin > 0d && (dataMax - dataMin) < (dataMax * 0.35d))
        {
            includeZero = false;
        }
        else
        {
            includeZero = true;
        }
    }

    private List<LegendDescriptor> BuildLegendDescriptors(MacTheme theme)
    {
        var result = new List<LegendDescriptor>();

        if (IsPieChart() && _series.Count == 1)
        {
            MacChartSeries single = _series[0];
            for (int p = 0; p < single.Points.Count; p++)
            {
                MacChartPoint pt = single.Points[p];
                string lbl = string.IsNullOrWhiteSpace(pt.Label)
                    ? MacLocalization.Current.Format("common.sliceFormat", p + 1)
                    : pt.Label;
                MacColor color = pt.Color ?? ResolvePaletteColor(theme, p);
                bool visible = single.IsVisible && !_hiddenPieSlices.Contains(p);
                result.Add(new LegendDescriptor(lbl, color, visible, SeriesIndex: 0, SliceIndex: p));
            }

            return result;
        }

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            string lbl = string.IsNullOrWhiteSpace(series.Name)
                ? MacLocalization.Current.Format("common.seriesFormat", s + 1)
                : series.Name;
            MacColor color = ResolveSeriesColor(theme, series, s);
            result.Add(new LegendDescriptor(lbl, color, series.IsVisible, SeriesIndex: s, SliceIndex: -1));
        }

        return result;
    }

    // -------------------------------------------------------------------------
    // Hit Testing & Interaction Helpers
    // -------------------------------------------------------------------------

    private int HitTestLegend(MacPoint pos)
    {
        for (int i = 0; i < _legendHitRects.Count; i++)
        {
            if (_legendHitRects[i].Rect.Contains(pos))
                return i;
        }

        return -1;
    }

    private bool TryHitTestPlot(MacPoint pos, out int seriesIndex, out int pointIndex)
    {
        seriesIndex = -1;
        pointIndex = -1;

        if (IsPieChart())
        {
            if (_pieSlices.Count == 0 || _cachedPieOuterRadius <= 0f)
                return false;

            float dx = pos.X - _cachedPieCenter.X;
            float dy = pos.Y - _cachedPieCenter.Y;
            float dist = (float)Math.Sqrt((dx * dx) + (dy * dy));
            if (dist < _cachedPieInnerRadius || dist > _cachedPieOuterRadius + PiePopOutDistance + 2f)
                return false;

            double angle = Math.Atan2(dy, dx);
            double rel = NormalizeAnglePositive(angle - (-HalfPi));

            for (int i = 0; i < _pieSlices.Count; i++)
            {
                PieSliceLayout slice = _pieSlices[i];
                if (rel >= slice.StartOffset && rel <= slice.StartOffset + slice.SweepAngle + 1e-6)
                {
                    seriesIndex = slice.SeriesIndex;
                    pointIndex = slice.PointIndex;
                    return true;
                }
            }

            return false;
        }

        if (_cachedPlotRect.IsEmpty || _cachedCategoryCount <= 0)
            return false;

        MacRect hitZone = _cachedPlotRect.Inflate(8f, 6f);
        if (!hitZone.Contains(pos))
            return false;

        if (_chartType == MacChartType.Bar || _chartType == MacChartType.StackedBar)
        {
            // Direct bar hit takes highest priority
            for (int i = _barHitRects.Count - 1; i >= 0; i--)
            {
                BarHitItem bar = _barHitRects[i];
                if (bar.Rect.Inflate(1.5f, 1.5f).Contains(pos))
                {
                    seriesIndex = bar.SeriesIndex;
                    pointIndex = bar.PointIndex;
                    return true;
                }
            }

            // Otherwise resolve hovered category column & nearest bar within it
            float slotW = _cachedPlotRect.Width / _cachedCategoryCount;
            int catIdx = MathHelper.Clamp((int)Math.Floor((pos.X - _cachedPlotRect.Left) / slotW), 0, _cachedCategoryCount - 1);
            float bestDist = float.MaxValue;
            int bestSeries = -1;

            for (int i = 0; i < _barHitRects.Count; i++)
            {
                BarHitItem bar = _barHitRects[i];
                if (bar.PointIndex != catIdx)
                    continue;

                float dx = Math.Abs(pos.X - bar.Rect.CenterX);
                float dy = Math.Abs(pos.Y - bar.Rect.CenterY);
                float d = (dx * 0.6f) + dy;
                if (d < bestDist)
                {
                    bestDist = d;
                    bestSeries = bar.SeriesIndex;
                }
            }

            if (bestSeries >= 0)
            {
                seriesIndex = bestSeries;
                pointIndex = catIdx;
                return true;
            }

            return false;
        }

        // Line / Area: nearest category index in X, then nearest visible series in Y
        if (_categoryXs.Count == 0)
            return false;

        int nearestCat = 0;
        float minXDist = float.MaxValue;
        for (int i = 0; i < _categoryXs.Count; i++)
        {
            float d = Math.Abs(pos.X - _categoryXs[i]);
            if (d < minXDist)
            {
                minXDist = d;
                nearestCat = i;
            }
        }

        int nearestSeries = -1;
        float minYDist = float.MaxValue;
        for (int i = 0; i < _pointHitItems.Count; i++)
        {
            PointHitItem pt = _pointHitItems[i];
            if (pt.PointIndex != nearestCat)
                continue;

            float dy = Math.Abs(pos.Y - pt.Position.Y);
            if (dy < minYDist)
            {
                minYDist = dy;
                nearestSeries = pt.SeriesIndex;
            }
        }

        if (nearestSeries >= 0)
        {
            seriesIndex = nearestSeries;
            pointIndex = nearestCat;
            return true;
        }

        return false;
    }

    private MacChartPoint? ResolvePointForEvent(int seriesIdx, int pointIdx)
    {
        if (seriesIdx < 0 || seriesIdx >= _series.Count)
            return null;

        MacChartSeries series = _series[seriesIdx];

        if (IsPieChart() && _series.Count > 1)
        {
            for (int i = 0; i < _pieSlices.Count; i++)
            {
                if (_pieSlices[i].SeriesIndex == seriesIdx)
                {
                    PieSliceLayout slice = _pieSlices[i];
                    return new MacChartPoint(slice.Label, slice.Value, slice.Color);
                }
            }
        }

        if (pointIdx >= 0 && pointIdx < series.Points.Count)
            return series.Points[pointIdx];

        return null;
    }

    private void TogglePieSliceVisibility(int sliceIndex)
    {
        if (!_hiddenPieSlices.Remove(sliceIndex))
        {
            _hiddenPieSlices.Add(sliceIndex);
            if (_hoveredIndex == sliceIndex)
            {
                SetHoverState(-1, -1, raiseEvent: true);
            }
        }

        MarkGeometryDirty();
        InvalidateVisual();
    }

    private void SetHoverState(int seriesIndex, int pointIndex, bool raiseEvent)
    {
        int prevSeries = _hoveredSeriesIndex;
        int prevIndex = _hoveredIndex;

        if (prevSeries == seriesIndex && prevIndex == pointIndex)
            return;

        _hoveredSeriesIndex = seriesIndex;
        _hoveredIndex = pointIndex;

        if (IsPieChart())
        {
            if (pointIndex >= 0 || seriesIndex >= 0)
            {
                if (_hasAnimationTick)
                {
                    _piePopSpring.SnapTo(0d);
                    _piePopSpring.SetTarget(1d);
                }
                else
                {
                    _piePopSpring.SnapTo(1d);
                }
            }
            else
            {
                if (_hasAnimationTick)
                    _piePopSpring.SetTarget(0d);
                else
                    _piePopSpring.SnapTo(0d);
            }
        }

        if (raiseEvent)
        {
            HoverChanged?.Invoke(_hoveredSeriesIndex, _hoveredIndex);
        }

        InvalidateVisual();
    }

    private bool IsPieSliceHovered(PieSliceLayout slice)
    {
        if (_hoveredIndex < 0 && _hoveredSeriesIndex < 0)
            return false;

        if (_series.Count == 1)
        {
            return _hoveredIndex == slice.PointIndex &&
                   (_hoveredSeriesIndex < 0 || _hoveredSeriesIndex == slice.SeriesIndex);
        }

        if (_hoveredSeriesIndex >= 0)
        {
            return _hoveredSeriesIndex == slice.SeriesIndex;
        }

        return _hoveredIndex == slice.SeriesIndex;
    }

    // -------------------------------------------------------------------------
    // Vector Path Builders (Catmull-Rom Cubic Bezier, Circular Arc Beziers, Dashes)
    // -------------------------------------------------------------------------

    private List<MacPoint> BuildSeriesScreenPoints(MacChartSeries series, MacRect plot)
    {
        var pts = new List<MacPoint>(series.Points.Count);
        for (int p = 0; p < series.Points.Count && p < _categoryXs.Count; p++)
        {
            double val = series.Points[p].Value;
            if (!IsFiniteDouble(val))
                continue;

            float y = (float)MacChartScaleMath.MapValueToCoordinate(
                val,
                _cachedScale.Min,
                _cachedScale.Max,
                plot.Bottom,
                plot.Top);
            pts.Add(new MacPoint(_categoryXs[p], y));
        }

        return pts;
    }

    private static MacVectorPath BuildCurvePath(IReadOnlyList<MacPoint> points, bool smooth, float minY, float maxY)
    {
        var path = new MacVectorPath();
        if (points.Count == 0)
            return path;

        path.MoveTo(points[0].X, points[0].Y);
        AppendCurveSegments(path, points, smooth, minY, maxY);
        return path;
    }

    private static MacVectorPath BuildAreaFillPath(
        IReadOnlyList<MacPoint> points,
        bool smooth,
        float baselineY,
        float minY,
        float maxY)
    {
        var path = new MacVectorPath();
        if (points.Count < 2)
            return path;

        path.MoveTo(points[0].X, baselineY);
        path.LineTo(points[0].X, points[0].Y);
        AppendCurveSegments(path, points, smooth, minY, maxY);
        path.LineTo(points[points.Count - 1].X, baselineY);
        path.Close();
        return path;
    }

    private static void AppendCurveSegments(
        MacVectorPath path,
        IReadOnlyList<MacPoint> points,
        bool smooth,
        float minY,
        float maxY)
    {
        if (points.Count < 2)
            return;

        if (!smooth || points.Count == 2)
        {
            for (int i = 1; i < points.Count; i++)
            {
                path.LineTo(points[i].X, points[i].Y);
            }

            return;
        }

        // Uniform Catmull-Rom spline converted exactly to cubic Bezier segments
        for (int i = 0; i < points.Count - 1; i++)
        {
            MacPoint p0 = i > 0 ? points[i - 1] : points[i];
            MacPoint p1 = points[i];
            MacPoint p2 = points[i + 1];
            MacPoint p3 = i + 2 < points.Count ? points[i + 2] : p2;

            float cp1x = p1.X + ((p2.X - p0.X) / 6f);
            float cp1y = p1.Y + ((p2.Y - p0.Y) / 6f);
            float cp2x = p2.X - ((p3.X - p1.X) / 6f);
            float cp2y = p2.Y - ((p3.Y - p1.Y) / 6f);

            float segMinX = Math.Min(p1.X, p2.X);
            float segMaxX = Math.Max(p1.X, p2.X);
            cp1x = MathHelper.Clamp(cp1x, segMinX, segMaxX);
            cp2x = MathHelper.Clamp(cp2x, segMinX, segMaxX);
            cp1y = MathHelper.Clamp(cp1y, minY, maxY);
            cp2y = MathHelper.Clamp(cp2y, minY, maxY);

            path.CubicTo(cp1x, cp1y, cp2x, cp2y, p2.X, p2.Y);
        }
    }

    private static MacVectorPath BuildPieWedgePath(
        float cx,
        float cy,
        float innerR,
        float outerR,
        double startAngle,
        double sweepAngle)
    {
        var path = new MacVectorPath();
        if (outerR <= 0.1f || sweepAngle <= 1e-6)
            return path;

        bool isFullCircle = sweepAngle >= (TwoPi - 1e-4);
        if (isFullCircle)
        {
            path.MoveTo(cx + outerR, cy);
            AppendCircularArcBeziers(path, cx, cy, outerR, 0d, TwoPi);
            path.Close();

            if (innerR > 0.5f)
            {
                // Reverse winding inner ring cuts a crisp transparent Donut hole
                path.MoveTo(cx + innerR, cy);
                AppendCircularArcBeziers(path, cx, cy, innerR, 0d, -TwoPi);
                path.Close();
            }

            return path;
        }

        double endAngle = startAngle + sweepAngle;
        float outerStartX = cx + (float)(outerR * Math.Cos(startAngle));
        float outerStartY = cy + (float)(outerR * Math.Sin(startAngle));

        if (innerR > 0.5f)
        {
            float innerEndX = cx + (float)(innerR * Math.Cos(endAngle));
            float innerEndY = cy + (float)(innerR * Math.Sin(endAngle));

            path.MoveTo(outerStartX, outerStartY);
            AppendCircularArcBeziers(path, cx, cy, outerR, startAngle, sweepAngle);
            path.LineTo(innerEndX, innerEndY);
            AppendCircularArcBeziers(path, cx, cy, innerR, endAngle, -sweepAngle);
            path.Close();
        }
        else
        {
            path.MoveTo(cx, cy);
            path.LineTo(outerStartX, outerStartY);
            AppendCircularArcBeziers(path, cx, cy, outerR, startAngle, sweepAngle);
            path.Close();
        }

        return path;
    }

    private static void AppendCircularArcBeziers(
        MacVectorPath path,
        float cx,
        float cy,
        float radius,
        double startAngle,
        double sweepAngle)
    {
        if (Math.Abs(sweepAngle) <= 1e-6 || radius <= 0.1f)
            return;

        // Subdivide into <= 45-degree segments for sub-pixel cubic Bezier circular fidelity
        int segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweepAngle) / (Math.PI * 0.25)));
        double step = sweepAngle / segments;
        double k = (4.0 / 3.0) * Math.Tan(step * 0.25);

        for (int i = 0; i < segments; i++)
        {
            double a1 = startAngle + (i * step);
            double a2 = a1 + step;

            double cos1 = Math.Cos(a1);
            double sin1 = Math.Sin(a1);
            double cos2 = Math.Cos(a2);
            double sin2 = Math.Sin(a2);

            float x0 = cx + (float)(radius * cos1);
            float y0 = cy + (float)(radius * sin1);
            float x3 = cx + (float)(radius * cos2);
            float y3 = cy + (float)(radius * sin2);

            float cp1x = x0 - (float)(k * radius * sin1);
            float cp1y = y0 + (float)(k * radius * cos1);
            float cp2x = x3 + (float)(k * radius * sin2);
            float cp2y = y3 - (float)(k * radius * cos2);

            path.CubicTo(cp1x, cp1y, cp2x, cp2y, x3, y3);
        }
    }

    private static void DrawDashedHorizontalLine(
        IMacCanvas canvas,
        float x1,
        float x2,
        float y,
        MacColor color,
        float strokeWidth,
        float dashLength,
        float gapLength)
    {
        if (x2 <= x1)
            return;

        var path = new MacVectorPath();
        float x = x1;
        while (x < x2)
        {
            float endX = Math.Min(x2, x + dashLength);
            path.MoveTo(x, y);
            path.LineTo(endX, y);
            x += dashLength + gapLength;
        }

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: false);
    }

    private static void DrawDashedVerticalLine(
        IMacCanvas canvas,
        float x,
        float y1,
        float y2,
        MacColor color,
        float strokeWidth,
        float dashLength,
        float gapLength)
    {
        if (y2 <= y1)
            return;

        var path = new MacVectorPath();
        float y = y1;
        while (y < y2)
        {
            float endY = Math.Min(y2, y + dashLength);
            path.MoveTo(x, y);
            path.LineTo(x, endY);
            y += dashLength + gapLength;
        }

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: false);
    }

    // -------------------------------------------------------------------------
    // Palette, Formatting & Typography Helpers
    // -------------------------------------------------------------------------

    private bool IsPieChart() => _chartType == MacChartType.Pie || _chartType == MacChartType.Donut;

    private bool HasVisibleCartesianData()
    {
        for (int s = 0; s < _series.Count; s++)
        {
            if (_series[s].IsVisible && _series[s].Points.Count > 0)
                return true;
        }

        return false;
    }

    private string ResolveCategoryLabel(int index)
    {
        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (series.IsVisible && index < series.Points.Count && !string.IsNullOrWhiteSpace(series.Points[index].Label))
            {
                return series.Points[index].Label;
            }
        }

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (index < series.Points.Count && !string.IsNullOrWhiteSpace(series.Points[index].Label))
            {
                return series.Points[index].Label;
            }
        }

        return (index + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static MacColor ResolveSeriesColor(MacTheme theme, MacChartSeries series, int seriesIndex) =>
        series.Color ?? ResolvePaletteColor(theme, seriesIndex);

    /// <summary>
    /// Resolves Apple's 8 vibrant macOS HIG system palette colors automatically for Light and Dark modes.
    /// </summary>
    private static MacColor ResolvePaletteColor(MacTheme theme, int index)
    {
        int idx = ((index % 8) + 8) % 8;
        return idx switch
        {
            0 => MacSystemColors.SystemBlue.Resolve(theme.IsDark),
            1 => MacSystemColors.SystemGreen.Resolve(theme.IsDark),
            2 => MacSystemColors.SystemOrange.Resolve(theme.IsDark),
            3 => MacSystemColors.SystemPurple.Resolve(theme.IsDark),
            4 => MacSystemColors.SystemPink.Resolve(theme.IsDark),
            5 => MacSystemColors.SystemTeal.Resolve(theme.IsDark),
            6 => MacSystemColors.SystemIndigo.Resolve(theme.IsDark),
            _ => MacSystemColors.SystemYellow.Resolve(theme.IsDark)
        };
    }

    private string FormatValue(double value)
    {
        if (!IsFiniteDouble(value))
            return "0";

        try
        {
            return value.ToString(_valueFormat, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }

    private string FormatAxisValue(double value)
    {
        if (!IsFiniteDouble(value))
            return "0";

        if (string.Equals(_valueFormat, "0.##", StringComparison.Ordinal))
        {
            double abs = Math.Abs(value);
            if (abs >= 1_000_000_000d)
                return (value / 1_000_000_000d).ToString("0.#", CultureInfo.InvariantCulture) + "B";
            if (abs >= 1_000_000d)
                return (value / 1_000_000d).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            if (abs >= 10_000d)
                return (value / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "K";
        }

        return FormatValue(value);
    }

    private void MarkGeometryDirty()
    {
        _geometryDirty = true;
    }

    private static double NormalizeAnglePositive(double radians)
    {
        double normalized = radians % TwoPi;
        return normalized < 0d ? normalized + TwoPi : normalized;
    }

    private static bool IsFiniteDouble(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value);

    private MacTextStyle CreateTitleStyle(MacTheme theme) =>
        theme.Typography.GetStyle(
            MacTypographyRole.Headline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 14f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Top,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private MacTextStyle CreateSubtitleStyle(MacTheme theme) =>
        theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            ApplyElementOpacity(theme.SecondaryLabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Top,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private MacTextStyle CreateLegendTextStyle(MacTheme theme) =>
        theme.Typography.Caption2 with
        {
            FontSize = 11f,
            Weight = MacFontWeight.Medium,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private MacTextStyle CreateAxisLabelStyle(MacTheme theme, MacTextAlignment alignment) =>
        theme.Typography.Caption1 with
        {
            FontSize = 10.5f,
            Weight = MacFontWeight.Regular,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor.MultiplyOpacity(0.88)),
            Alignment = alignment,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private MacTextStyle CreateTooltipHeaderStyle(MacTheme theme) =>
        theme.Typography.Subheadline with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.SemiBold,
            Color = ApplyElementOpacity(theme.LabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private MacTextStyle CreateTooltipNameStyle(MacTheme theme) =>
        theme.Typography.Caption1 with
        {
            FontSize = 11f,
            Weight = MacFontWeight.Regular,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

    private MacTextStyle CreateTooltipValueStyle(MacTheme theme) =>
        theme.Typography.Caption2 with
        {
            FontSize = 11f,
            Weight = MacFontWeight.SemiBold,
            Color = ApplyElementOpacity(theme.LabelColor),
            Alignment = MacTextAlignment.End,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    // -------------------------------------------------------------------------
    // Internal Geometry & Tooltip Records
    // -------------------------------------------------------------------------

    private readonly record struct LegendDescriptor(
        string Label,
        MacColor Color,
        bool IsVisible,
        int SeriesIndex,
        int SliceIndex);

    private readonly record struct LegendHitItem(
        MacRect Rect,
        string Label,
        MacColor Color,
        bool IsVisible,
        int SeriesIndex,
        int SliceIndex,
        bool IsTopPlaced);

    private readonly record struct BarHitItem(
        MacRect Rect,
        int SeriesIndex,
        int PointIndex,
        MacColor Color,
        bool IsNegative,
        bool RoundTop,
        bool RoundBottom);

    private readonly record struct PointHitItem(
        MacPoint Position,
        int SeriesIndex,
        int PointIndex);

    private readonly record struct PieSliceLayout(
        string Label,
        double Value,
        MacColor Color,
        double StartAngle,
        double StartOffset,
        double SweepAngle,
        int SeriesIndex,
        int PointIndex);

    private readonly record struct TooltipRow(
        string Name,
        string ValueText,
        MacColor Color,
        bool IsPrimary);
}

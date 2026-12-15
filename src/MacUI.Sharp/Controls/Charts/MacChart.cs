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
/// Stocks, Watch Activity rings, and Activity Monitor. Supports Line, Area, Bar, StackedBar,
/// HorizontalBar, Pie, Donut, Scatter, Bubble, Gauge, and Sparkline charts with smooth Catmull-Rom
/// cubic Bezier curves, Squircle rounded bars, cubic Bezier vector pie wedges and gauge arcs,
/// Dual-Y axes, interactive X-axis Zoom &amp; Pan, Heckbert nice-scale axes, clickable legend pills,
/// NaN/Infinity gap resilience, hover crosshairs, and frosted Liquid Glass tooltips.
/// </summary>
public sealed class MacChart : MacElement
{
    private const float DefaultPreferredWidth = 440f;
    private const float DefaultPreferredHeight = 260f;
    private const float DefaultMinWidth = 180f;
    private const float DefaultMinHeight = 160f;
    private const float SparklineMinWidth = 36f;
    private const float SparklineMinHeight = 16f;
    private const float LegendPillHeight = 22f;
    private const float LegendPillGap = 6f;
    private const float LegendDotSize = 7f;
    private const float XAxisHeight = 22f;
    private const float PiePopOutDistance = 6.5f;
    private const float MinZoomX = 1f;
    private const float MaxZoomX = 20f;
    private const double HalfPi = Math.PI * 0.5;
    private const double TwoPi = Math.PI * 2.0;
    private const double GaugeStartAngle = (5.0 * Math.PI) / 6.0; // 150 deg (8 o'clock)
    private const double GaugeSweepAngle = (4.0 * Math.PI) / 3.0; // 240 deg clockwise to 30 deg (4 o'clock)

    private readonly List<MacChartSeries> _series = new();
    private readonly HashSet<int> _hiddenPieSlices = new();
    private readonly SpringAnimation _piePopSpring = new(MacSprings.Snappy, 0d);

    private readonly List<LegendHitItem> _legendHitRects = new();
    private readonly List<BarHitItem> _barHitRects = new();
    private readonly List<PointHitItem> _pointHitItems = new();
    private readonly List<ScatterHitItem> _scatterHitItems = new();
    private readonly List<PieSliceLayout> _pieSlices = new();
    private readonly List<float> _categoryXs = new();
    private readonly List<float> _categoryYs = new();
    private readonly List<string> _cachedCategoryLabels = new();
    private readonly List<CachedSeriesSegments> _cachedSeriesSegments = new();

    private string? _title;
    private string? _subtitle;
    private string? _emptyText;
    private MacChartType _chartType = MacChartType.Area;
    private bool _showLegend = true;
    private bool _showGridLines = true;
    private bool _showTooltipOnHover = true;
    private bool _showDataPoints = true;
    private bool _showSurface = true;
    private bool _showSecondaryYAxis;
    private string? _secondaryYAxisTitle;
    private string _valueFormat = "0.##";
    private int _hoveredIndex = -1;
    private int _hoveredSeriesIndex = -1;
    private int _hoveredLegendIndex = -1;
    private float _donutInnerRatio = 0.58f;

    // Gauge properties
    private double _gaugeMin;
    private double _gaugeMax = 100d;
    private double? _gaugeValue;
    private double? _gaugeTarget;
    private string? _gaugeUnit;

    // Zoom & Pan state
    private bool _allowZoomAndPan;
    private float _zoomX = 1f;
    private float _panOffsetX;
    private bool _isPanning;
    private bool _panDragMoved;
    private float _panStartX;
    private float _panStartOffset;

    // Animation & Pointer tracking
    private bool _hasAnimationTick;
    private MacPoint? _lastPointerPosition;

    // Cached geometry & extent metrics (recomputed only when data/bounds/zoom/pan/theme/locale change)
    private MacRect _cachedPlotRect = MacRect.Empty;
    private MacPoint _cachedPieCenter = MacPoint.Zero;
    private float _cachedPieOuterRadius;
    private float _cachedPieInnerRadius;
    private double _cachedPieTotal;
    private int _cachedCategoryCount;
    private MacChartScaleMath.NiceAxisScale _cachedScale;
    private MacChartScaleMath.NiceAxisScale _cachedSecondaryScale;
    private bool _hasSecondaryYAxis;
    private MacChartScaleMath.NiceAxisScale _cachedXScale;
    private double _cachedVisibleXMin;
    private double _cachedVisibleXMax;
    private float _cachedVirtualPlotLeft;
    private float _cachedVirtualPlotWidth;
    private float _cachedMaxXCategoryLabelWidth;
    private float _cachedHorizontalCategoryWidth;
    private float _cachedSecondaryYAxisWidth;
    private bool _cachedHasRenderableData;
    private CachedGaugeLayout _cachedGauge;

    private bool _geometryDirty = true;
    private bool _hasCachedGeometry;
    private long _dataVersion;
    private long _cachedDataStamp;
    private MacRect _cachedLayoutBounds = MacRect.Empty;
    private MacThickness _cachedLayoutPadding = MacThickness.Zero;
    private float _cachedLayoutZoomX = 1f;
    private float _cachedLayoutPanOffsetX;
    private MacTheme? _cachedTheme;
    private string? _cachedLanguage;
    private int _geometryRecomputeCount;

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
        if (chartType == MacChartType.Sparkline)
        {
            Padding = new MacThickness(4f, 4f, 6f, 4f);
            MinWidth = SparklineMinWidth;
            MinHeight = SparklineMinHeight;
            _showSurface = false;
            _showLegend = false;
            _showGridLines = false;
        }
        else
        {
            Padding = new MacThickness(16f, 14f, 16f, 14f);
            MinWidth = DefaultMinWidth;
            MinHeight = DefaultMinHeight;
        }

        ClipToBounds = false;
    }

    /// <summary>
    /// Internal counter incremented whenever axis/plot geometry metrics are recomputed.
    /// </summary>
    internal int GeometryRecomputeCount => _geometryRecomputeCount;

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
    /// Active chart visualization mode (Line, Area, Bar, StackedBar, HorizontalBar, Pie, Donut,
    /// Scatter, Bubble, Gauge, or Sparkline).
    /// </summary>
    public MacChartType ChartType
    {
        get => _chartType;
        set
        {
            if (_chartType == value)
                return;

            MacChartType prev = _chartType;
            _chartType = value;
            _hiddenPieSlices.Clear();
            _isPanning = false;
            _panDragMoved = false;

            if (_chartType == MacChartType.Sparkline &&
                MathHelper.Approximately(MinWidth, DefaultMinWidth) &&
                MathHelper.Approximately(MinHeight, DefaultMinHeight))
            {
                MinWidth = SparklineMinWidth;
                MinHeight = SparklineMinHeight;
                InvalidateMeasure();
            }
            else if (prev == MacChartType.Sparkline &&
                     MathHelper.Approximately(MinWidth, SparklineMinWidth) &&
                     MathHelper.Approximately(MinHeight, SparklineMinHeight))
            {
                MinWidth = DefaultMinWidth;
                MinHeight = DefaultMinHeight;
                InvalidateMeasure();
            }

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
    /// Gets or sets whether gridlines and primary axis ticks are rendered for Cartesian charts.
    /// </summary>
    public bool ShowGridLines
    {
        get => _showGridLines;
        set
        {
            if (_showGridLines == value)
                return;
            _showGridLines = value;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether the right-side secondary Y-axis is rendered for dual-axis Cartesian charts.
    /// Even when <see langword="false"/>, the secondary Y-axis is automatically enabled whenever any visible
    /// series has <see cref="MacChartSeries.AxisSide"/> set to <see cref="MacChartAxisSide.Secondary"/>.
    /// </summary>
    public bool ShowSecondaryYAxis
    {
        get => _showSecondaryYAxis;
        set
        {
            if (_showSecondaryYAxis == value)
                return;
            _showSecondaryYAxis = value;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional title displayed vertically along the right-side secondary Y-axis.
    /// </summary>
    public string? SecondaryYAxisTitle
    {
        get => _secondaryYAxisTitle;
        set
        {
            if (string.Equals(_secondaryYAxisTitle, value, StringComparison.Ordinal))
                return;
            _secondaryYAxisTitle = value;
            MarkGeometryDirty();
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
    /// Standard .NET numeric format string used for axis labels, Donut/Gauge KPI readouts, and tooltips.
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
            float clamped = !IsFiniteFloat(value)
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
    /// Minimum domain bound for <see cref="MacChartType.Gauge"/> charts (defaults to <c>0</c>).
    /// </summary>
    public double GaugeMin
    {
        get => _gaugeMin;
        set
        {
            double next = IsFinite(value) ? value : 0d;
            if (MathHelper.Approximately(_gaugeMin, next))
                return;
            _gaugeMin = next;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Maximum domain bound for <see cref="MacChartType.Gauge"/> charts (defaults to <c>100</c>).
    /// </summary>
    public double GaugeMax
    {
        get => _gaugeMax;
        set
        {
            double next = IsFinite(value) ? value : 100d;
            if (MathHelper.Approximately(_gaugeMax, next))
                return;
            _gaugeMax = next;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional explicit metric value for <see cref="MacChartType.Gauge"/> charts.
    /// When <see langword="null"/> or non-finite, falls back to the first finite value in the first visible series.
    /// </summary>
    public double? GaugeValue
    {
        get => _gaugeValue;
        set
        {
            if (NullableDoubleEqual(_gaugeValue, value))
                return;
            _gaugeValue = value;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional reference target marker rendered as a crisp radial tick along the <see cref="MacChartType.Gauge"/> arc.
    /// </summary>
    public double? GaugeTarget
    {
        get => _gaugeTarget;
        set
        {
            if (NullableDoubleEqual(_gaugeTarget, value))
                return;
            _gaugeTarget = value;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional unit label (e.g. <c>"%"</c>, <c>"ms"</c>, <c>"°C"</c>) displayed beneath the centered metric in <see cref="MacChartType.Gauge"/> charts.
    /// </summary>
    public string? GaugeUnit
    {
        get => _gaugeUnit;
        set
        {
            if (string.Equals(_gaugeUnit, value, StringComparison.Ordinal))
                return;
            _gaugeUnit = value;
            MarkGeometryDirty();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether mouse-wheel zooming and horizontal pointer-drag panning are enabled on Cartesian charts.
    /// Defaults to <see langword="false"/>.
    /// </summary>
    public bool AllowZoomAndPan
    {
        get => _allowZoomAndPan;
        set
        {
            if (_allowZoomAndPan == value)
                return;
            _allowZoomAndPan = value;
            if (!_allowZoomAndPan && _isPanning)
            {
                _isPanning = false;
                _panDragMoved = false;
                Cursor = MacCursorType.Arrow;
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Horizontal zoom magnification factor for Cartesian charts, clamped to <c>[1..20]</c>.
    /// </summary>
    public float ZoomX
    {
        get => _zoomX;
        set => SetZoomAndPan(value, _panOffsetX);
    }

    /// <summary>
    /// Normalized horizontal pan offset within the zoomed viewport, clamped to <c>[0..1]</c>.
    /// </summary>
    public float PanOffsetX
    {
        get => _panOffsetX;
        set => SetZoomAndPan(_zoomX, value);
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
    /// Raised whenever <see cref="ZoomX"/> or <see cref="PanOffsetX"/> changes.
    /// Parameters: <c>(zoomX, panOffsetX)</c>.
    /// </summary>
    public event Action<float, float>? ZoomPanChanged;

    /// <summary>
    /// Multiplies <see cref="ZoomX"/> by <paramref name="factor"/> (clamped to <c>[1..20]</c>).
    /// </summary>
    public void ZoomIn(float factor = 1.5f)
    {
        if (!IsFiniteFloat(factor) || factor <= 0f)
            return;

        float nextZoom = MathHelper.Clamp(_zoomX * factor, MinZoomX, MaxZoomX);
        float nextPan = ComputeAnchoredPanOffset(_zoomX, _panOffsetX, nextZoom, anchorFraction: 0.5f);
        SetZoomAndPan(nextZoom, nextPan);
    }

    /// <summary>
    /// Divides <see cref="ZoomX"/> by <paramref name="factor"/> (clamped to <c>[1..20]</c>).
    /// </summary>
    public void ZoomOut(float factor = 1.5f)
    {
        if (!IsFiniteFloat(factor) || factor <= 0f)
            return;

        float nextZoom = MathHelper.Clamp(_zoomX / factor, MinZoomX, MaxZoomX);
        float nextPan = nextZoom <= 1.0001f
            ? 0f
            : ComputeAnchoredPanOffset(_zoomX, _panOffsetX, nextZoom, anchorFraction: 0.5f);
        SetZoomAndPan(nextZoom, nextPan);
    }

    /// <summary>
    /// Resets <see cref="ZoomX"/> to <c>1</c> and <see cref="PanOffsetX"/> to <c>0</c>.
    /// </summary>
    public void ResetZoom()
    {
        SetZoomAndPan(1f, 0f);
    }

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
        if (_chartType == MacChartType.Sparkline)
        {
            float sw = float.IsInfinity(availableSize.Width)
                ? 120f
                : Math.Max(MinWidth, availableSize.Width);
            float sh = float.IsInfinity(availableSize.Height)
                ? 32f
                : Math.Max(MinHeight, Math.Min(availableSize.Height, 48f));
            return new MacSize(sw, sh);
        }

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

        // Active horizontal pan drag takes priority over hover hit-testing
        if (_isPanning)
        {
            float dx = e.Position.X - _panStartX;
            if (Math.Abs(dx) >= 3f)
                _panDragMoved = true;

            if (_zoomX > 1.0001f && _cachedPlotRect.Width > 1f)
            {
                float scrollableWidth = Math.Max(1f, _cachedPlotRect.Width * (_zoomX - 1f));
                float targetPan = _panStartOffset - (dx / scrollableWidth);
                SetZoomAndPan(_zoomX, targetPan);
            }

            Cursor = MacCursorType.Grabbing;
            e.Handled = true;
            return;
        }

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
            Cursor = (_allowZoomAndPan && SupportsZoomAndPan() && _zoomX > 1.001f)
                ? MacCursorType.Grab
                : MacCursorType.Hand;
            SetHoverState(seriesIdx, pointIdx, raiseEvent: true);
            InvalidateVisual();
        }
        else
        {
            Cursor = (_allowZoomAndPan && SupportsZoomAndPan() && _zoomX > 1.001f && _cachedPlotRect.Contains(e.Position))
                ? MacCursorType.Grab
                : MacCursorType.Arrow;
            SetHoverState(-1, -1, raiseEvent: true);
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isPanning)
            return;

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

        // 2. Zoom & Pan horizontal drag initiation (and double-click zoom reset)
        if (_allowZoomAndPan && SupportsZoomAndPan() && _zoomX > 1.001f && !_cachedPlotRect.IsEmpty && _cachedPlotRect.Contains(e.Position))
        {
            if (e.ClickCount >= 2)
            {
                ResetZoom();
                e.Handled = true;
                return;
            }

            _isPanning = true;
            _panDragMoved = false;
            _panStartX = e.Position.X;
            _panStartOffset = _panOffsetX;
            Cursor = MacCursorType.Grabbing;
            e.Handled = true;
            return;
        }

        // 3. Plot datum click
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

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_isPanning)
            return;

        bool dragged = _panDragMoved;
        _isPanning = false;
        _panDragMoved = false;

        Cursor = (_allowZoomAndPan && SupportsZoomAndPan() && _zoomX > 1.001f && _cachedPlotRect.Contains(e.Position))
            ? MacCursorType.Grab
            : MacCursorType.Arrow;

        if (!dragged && IsEnabled && !Bounds.IsEmpty)
        {
            EnsureGeometryLayout(EffectiveTheme);
            if (TryHitTestPlot(e.Position, out int seriesIdx, out int pointIdx))
            {
                SetHoverState(seriesIdx, pointIdx, raiseEvent: true);
                MacChartPoint? clickedPoint = ResolvePointForEvent(seriesIdx, pointIdx);
                if (clickedPoint != null)
                {
                    PointClicked?.Invoke(seriesIdx, pointIdx, clickedPoint);
                }
            }
        }

        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_isPanning)
        {
            _isPanning = false;
            _panDragMoved = false;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || !_allowZoomAndPan || !SupportsZoomAndPan() || Bounds.IsEmpty)
            return;

        EnsureGeometryLayout(EffectiveTheme);
        if (_cachedPlotRect.IsEmpty || !_cachedPlotRect.Inflate(8f, 8f).Contains(e.Position))
            return;

        // Horizontal scroll gesture pans when zoomed
        if (Math.Abs(e.DeltaX) > 0.001f && _zoomX > 1.0001f && Math.Abs(e.DeltaX) > Math.Abs(e.DeltaY))
        {
            float scrollableWidth = Math.Max(1f, _cachedPlotRect.Width * (_zoomX - 1f));
            float panDelta = -(e.DeltaX * 28f) / scrollableWidth;
            SetZoomAndPan(_zoomX, _panOffsetX + panDelta);
            e.Handled = true;
            return;
        }

        if (Math.Abs(e.DeltaY) <= 0.0001f)
            return;

        float factor = e.IsPrecisionTouchpad
            ? (float)Math.Pow(1.004, MathHelper.Clamp(e.DeltaY, -120f, 120f))
            : (e.DeltaY > 0f ? 1.25f : (1f / 1.25f));

        float nextZoom = MathHelper.Clamp(_zoomX * factor, MinZoomX, MaxZoomX);
        float anchor = _cachedPlotRect.Width > 1f
            ? MathHelper.Clamp((e.Position.X - _cachedPlotRect.Left) / _cachedPlotRect.Width, 0f, 1f)
            : 0.5f;

        float nextPan = nextZoom <= 1.0001f
            ? 0f
            : ComputeAnchoredPanOffset(_zoomX, _panOffsetX, nextZoom, anchor);

        SetZoomAndPan(nextZoom, nextPan);
        e.Handled = true;
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty || Bounds.Width < 4f || Bounds.Height < 4f)
            return;

        MacTheme theme = EffectiveTheme;

        // Fast-path cached geometry & extent metrics (hover-only repaints skip recomputing series extents)
        EnsureGeometryLayout(theme);

        // Sparkline is strictly compact & chromeless for inline KPI cards and DataGrid cells
        if (IsSparklineChart())
        {
            DrawSparklineChart(canvas, theme);
            if (_showTooltipOnHover && _hoveredIndex >= 0 && Bounds.Height >= 36f)
            {
                DrawSparklineTooltip(canvas, theme);
            }
            return;
        }

        if (_showSurface)
        {
            DrawSurfaceChrome(canvas, theme);
        }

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
        else if (IsGaugeChart())
        {
            DrawGaugeChart(canvas, theme);
        }
        else if (IsHorizontalBarChart())
        {
            DrawHorizontalBarChart(canvas, theme);
        }
        else if (IsScatterOrBubbleChart())
        {
            DrawScatterOrBubbleChart(canvas, theme);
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

    // -------------------------------------------------------------------------
    // Surface Chrome, Header & Interactive Legend
    // -------------------------------------------------------------------------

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

    // -------------------------------------------------------------------------
    // Cartesian Charts (Line, Area, Bar, StackedBar) + Dual-Y Axis
    // -------------------------------------------------------------------------

    private void DrawCartesianChart(IMacCanvas canvas, MacTheme theme)
    {
        MacRect plot = _cachedPlotRect;
        if (plot.Width < 8f || plot.Height < 8f)
            return;

        if (_cachedCategoryCount <= 0 || !_cachedHasRenderableData)
        {
            DrawEmptyState(canvas, theme, plot);
            return;
        }

        // 1. Horizontal gridlines, primary Y-axis, optional secondary Y-axis & X-axis labels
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
        DrawPrimaryAndSecondaryYAxes(canvas, theme, plot);

        // X-Axis category labels with anti-overlap auto-thinning (zoom-aware)
        if (_cachedCategoryCount <= 0 || _categoryXs.Count == 0)
            return;

        MacTextStyle xLabelStyle = CreateAxisLabelStyle(theme, MacTextAlignment.Center);

        int labelCount = Math.Min(_cachedCategoryCount, _cachedCategoryLabels.Count);
        float maxLabelW = _cachedMaxXCategoryLabelWidth;

        float effectiveW = _cachedVirtualPlotWidth > 0f ? _cachedVirtualPlotWidth : plot.Width;
        float spacing = _cachedCategoryCount > 1
            ? effectiveW / (_chartType == MacChartType.Bar || _chartType == MacChartType.StackedBar
                ? _cachedCategoryCount
                : (_cachedCategoryCount - 1))
            : effectiveW;

        int stride = spacing > 1f
            ? Math.Max(1, (int)Math.Ceiling((maxLabelW + 10f) / spacing))
            : 1;

        float labelSlotW = Math.Max(28f, Math.Min(plot.Width, spacing * stride));
        float labelTop = plot.Bottom + 5f;
        bool zoomed = _zoomX > 1.0001f;

        for (int i = 0; i < labelCount && i < _categoryXs.Count; i++)
        {
            if (i % stride != 0 && !(i == labelCount - 1 && stride == 1))
                continue;

            float cx = _categoryXs[i];
            if (zoomed && (cx < plot.Left - 4f || cx > plot.Right + 4f))
                continue;

            bool isHoveredCategory = _hoveredIndex == i;
            float halfW = labelSlotW * 0.5f;
            float left = MathHelper.Clamp(cx - halfW, plot.Left - 8f, plot.Right + 8f - labelSlotW);

            MacTextStyle style = isHoveredCategory
                ? xLabelStyle with { Color = ApplyElementOpacity(theme.LabelColor), Weight = MacFontWeight.SemiBold }
                : xLabelStyle;

            canvas.DrawText(_cachedCategoryLabels[i], new MacRect(left, labelTop, labelSlotW, 16f), style);
        }
    }

    private void DrawPrimaryAndSecondaryYAxes(IMacCanvas canvas, MacTheme theme, MacRect plot)
    {
        IReadOnlyList<double> ticks = _cachedScale.Ticks;
        MacTextStyle yLabelStyle = CreateAxisLabelStyle(theme, MacTextAlignment.End);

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

                if (!IsFiniteFloat(y))
                    continue;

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

        // Right-side Secondary Y-Axis (ticks, hairline axis rule, labels, and optional vertical title)
        if (_hasSecondaryYAxis && _cachedSecondaryScale.Ticks != null)
        {
            DrawSecondaryYAxis(canvas, theme, plot);
        }
    }

    private void DrawSecondaryYAxis(IMacCanvas canvas, MacTheme theme, MacRect plot)
    {
        IReadOnlyList<double> secTicks = _cachedSecondaryScale.Ticks;
        if (secTicks == null || secTicks.Count == 0)
            return;

        MacRect inner = Bounds.Deflate(Padding);
        MacColor axisLineColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.14);

        canvas.DrawLine(
            new MacPoint(plot.Right, plot.Top),
            new MacPoint(plot.Right, plot.Bottom),
            ApplyElementOpacity(axisLineColor),
            0.9f,
            roundCap: false);

        MacTextStyle secLabelStyle = CreateAxisLabelStyle(theme, MacTextAlignment.Start);
        float labelLeft = plot.Right + 7f;
        float labelWidth = Math.Max(16f, _cachedSecondaryYAxisWidth - 8f);

        for (int i = 0; i < secTicks.Count; i++)
        {
            double tick = secTicks[i];
            float y = (float)MacChartScaleMath.MapValueToCoordinate(
                tick,
                _cachedSecondaryScale.Min,
                _cachedSecondaryScale.Max,
                plot.Bottom,
                plot.Top);

            if (!IsFiniteFloat(y))
                continue;

            canvas.DrawLine(
                new MacPoint(plot.Right, y),
                new MacPoint(plot.Right + 3.5f, y),
                ApplyElementOpacity(axisLineColor),
                0.9f,
                roundCap: false);

            string tickText = FormatAxisValue(tick);
            canvas.DrawText(tickText, new MacRect(labelLeft, y - 8f, labelWidth, 16f), secLabelStyle);
        }

        if (!string.IsNullOrWhiteSpace(_secondaryYAxisTitle))
        {
            MacTextStyle titleStyle = CreateAxisLabelStyle(theme, MacTextAlignment.Center) with
            {
                FontSize = 10f,
                Weight = MacFontWeight.Medium,
                Color = ApplyElementOpacity(theme.SecondaryLabelColor)
            };

            float titleCenterX = inner.Right - 7f;
            float titleCenterY = plot.CenterY;
            float titleSpan = Math.Max(24f, plot.Height);

            canvas.Save();
            try
            {
                canvas.Rotate(90f, titleCenterX, titleCenterY);
                canvas.DrawText(
                    _secondaryYAxisTitle!,
                    new MacRect(titleCenterX - (titleSpan * 0.5f), titleCenterY - 8f, titleSpan, 16f),
                    titleStyle);
            }
            finally
            {
                canvas.Restore();
            }
        }
    }

    private void DrawLineOrAreaSeries(IMacCanvas canvas, MacTheme theme, MacRect plot, bool fillArea)
    {
        bool clipped = _zoomX > 1.0001f;
        if (clipped)
        {
            canvas.Save();
            canvas.ClipRect(new MacRect(plot.Left, plot.Top - 8f, plot.Width, plot.Height + 16f));
        }

        try
        {
            // Pass 1: Area fills first (back-to-front) so curves remain crisp above translucent fills
            if (fillArea)
            {
                for (int c = 0; c < _cachedSeriesSegments.Count; c++)
                {
                    CachedSeriesSegments cached = _cachedSeriesSegments[c];
                    MacChartSeries series = _series[cached.SeriesIndex];
                    if (cached.Segments.Count == 0)
                        continue;

                    MacColor seriesColor = cached.SeriesColor;
                    var areaBrush = new MacLinearGradientBrush(
                        new MacPoint(0f, 0f),
                        new MacPoint(0f, 1f),
                        new[]
                        {
                            new MacGradientStop(0f, ApplyElementOpacity(seriesColor.WithOpacity(theme.IsDark ? 0.36 : 0.27))),
                            new MacGradientStop(0.68f, ApplyElementOpacity(seriesColor.WithOpacity(theme.IsDark ? 0.11 : 0.08))),
                            new MacGradientStop(1f, ApplyElementOpacity(seriesColor.WithOpacity(0.0)))
                        });

                    for (int segIdx = 0; segIdx < cached.Segments.Count; segIdx++)
                    {
                        List<ScreenSeriesPoint> seg = cached.Segments[segIdx];
                        if (seg.Count < 2)
                            continue;

                        MacVectorPath areaPath = BuildAreaFillPath(seg, series.SmoothCurve, cached.BaselineY, plot.Top, plot.Bottom);
                        canvas.DrawPath(areaPath, fill: areaBrush, stroke: null, strokeWidth: 0f);
                    }
                }
            }

            // Pass 2: Vertical interactive hover crosshair behind strokes & dots
            if (_hoveredIndex >= 0 && _hoveredIndex < _categoryXs.Count)
            {
                float hoverX = _categoryXs[_hoveredIndex];
                if (!clipped || (hoverX >= plot.Left && hoverX <= plot.Right))
                {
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
            }

            // Pass 3: Smooth Bezier or straight line strokes (broken cleanly across NaN/Infinity gaps) + dots
            MacColor dotCenterFill = theme.IsDark
                ? MacColor.FromHex("#22242B")
                : MacColor.White;

            for (int c = 0; c < _cachedSeriesSegments.Count; c++)
            {
                CachedSeriesSegments cached = _cachedSeriesSegments[c];
                MacChartSeries series = _series[cached.SeriesIndex];
                MacColor seriesColor = cached.SeriesColor;
                int totalFinitePoints = cached.TotalPointCount;

                for (int segIdx = 0; segIdx < cached.Segments.Count; segIdx++)
                {
                    List<ScreenSeriesPoint> seg = cached.Segments[segIdx];
                    if (seg.Count >= 2)
                    {
                        MacVectorPath linePath = BuildCurvePath(seg, series.SmoothCurve, plot.Top, plot.Bottom);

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

                    // Static data point dots (always show isolated single-point segments so they stay visible)
                    bool showSegDots = (_showDataPoints && totalFinitePoints <= 36) || seg.Count == 1;
                    if (showSegDots)
                    {
                        for (int p = 0; p < seg.Count; p++)
                        {
                            ScreenSeriesPoint pt = seg[p];
                            if (pt.PointIndex == _hoveredIndex)
                                continue;

                            MacColor ptColor = pt.PointColor ?? seriesColor;
                            float r = 2.8f;
                            canvas.DrawEllipse(
                                new MacRect(pt.Position.X - r, pt.Position.Y - r, r * 2f, r * 2f),
                                new MacSolidBrush(ApplyElementOpacity(dotCenterFill)),
                                stroke: ApplyElementOpacity(ptColor),
                                strokeWidth: 1.75f);
                        }
                    }
                }
            }

            // Pass 4: Glowing ringed active hover dot(s) on top of all strokes
            if (_hoveredIndex >= 0)
            {
                MacColor ringCoreFill = theme.IsDark ? MacColor.FromHex("#1D1F26") : MacColor.White;

                for (int i = 0; i < _pointHitItems.Count; i++)
                {
                    PointHitItem hit = _pointHitItems[i];
                    if (hit.PointIndex != _hoveredIndex)
                        continue;

                    int s = hit.SeriesIndex;
                    if (s < 0 || s >= _series.Count)
                        continue;

                    MacChartSeries series = _series[s];
                    if (!series.IsVisible || _hoveredIndex >= series.Points.Count)
                        continue;

                    MacChartPoint datum = series.Points[_hoveredIndex];
                    MacColor seriesColor = datum.Color ?? ResolveSeriesColor(theme, series, s);
                    bool isPrimaryHovered = _hoveredSeriesIndex == s;

                    float x = hit.Position.X;
                    float y = hit.Position.Y;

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
        finally
        {
            if (clipped)
                canvas.Restore();
        }
    }

    private void DrawGroupedBarSeries(IMacCanvas canvas, MacTheme theme, MacRect plot)
    {
        if (_cachedCategoryCount <= 0)
            return;

        bool clipped = _zoomX > 1.0001f;
        if (clipped)
        {
            canvas.Save();
            canvas.ClipRect(plot);
        }

        try
        {
            float virtualW = _cachedVirtualPlotWidth > 0f ? _cachedVirtualPlotWidth : plot.Width;
            float virtualLeft = _cachedVirtualPlotWidth > 0f ? _cachedVirtualPlotLeft : plot.Left;
            float slotW = virtualW / _cachedCategoryCount;

            // Subtle vertical column highlight band on hovered category
            if (_hoveredIndex >= 0 && _hoveredIndex < _cachedCategoryCount)
            {
                MacRect bandRect = new(virtualLeft + (_hoveredIndex * slotW), plot.Top, slotW, plot.Height);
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
        finally
        {
            if (clipped)
                canvas.Restore();
        }
    }

    private void DrawStackedBarSeries(IMacCanvas canvas, MacTheme theme, MacRect plot)
    {
        if (_cachedCategoryCount <= 0)
            return;

        bool clipped = _zoomX > 1.0001f;
        if (clipped)
        {
            canvas.Save();
            canvas.ClipRect(plot);
        }

        try
        {
            float virtualW = _cachedVirtualPlotWidth > 0f ? _cachedVirtualPlotWidth : plot.Width;
            float virtualLeft = _cachedVirtualPlotWidth > 0f ? _cachedVirtualPlotLeft : plot.Left;
            float slotW = virtualW / _cachedCategoryCount;

            if (_hoveredIndex >= 0 && _hoveredIndex < _cachedCategoryCount)
            {
                MacRect bandRect = new(virtualLeft + (_hoveredIndex * slotW), plot.Top, slotW, plot.Height);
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
        finally
        {
            if (clipped)
                canvas.Restore();
        }
    }

    // -------------------------------------------------------------------------
    // Horizontal Bar Chart
    // -------------------------------------------------------------------------

    private void DrawHorizontalBarChart(IMacCanvas canvas, MacTheme theme)
    {
        MacRect plot = _cachedPlotRect;
        if (plot.Width < 8f || plot.Height < 8f)
            return;

        if (_cachedCategoryCount <= 0 || !_cachedHasRenderableData)
        {
            DrawEmptyState(canvas, theme, plot);
            return;
        }

        // 1. Vertical value gridlines & bottom value axis labels
        DrawNumericXAxisAndGrid(canvas, theme, plot, drawVerticalZeroBaseline: true);

        // 2. Category labels on left
        MacRect inner = Bounds.Deflate(Padding);
        MacTextStyle catStyle = CreateAxisLabelStyle(theme, MacTextAlignment.End);
        float catLabelLeft = inner.Left;
        float catLabelW = Math.Max(20f, _cachedHorizontalCategoryWidth - 8f);
        float slotH = plot.Height / _cachedCategoryCount;
        int stride = slotH > 1f ? Math.Max(1, (int)Math.Ceiling(16f / slotH)) : 1;

        for (int i = 0; i < _cachedCategoryCount && i < _categoryYs.Count && i < _cachedCategoryLabels.Count; i++)
        {
            if (i % stride != 0)
                continue;

            bool isHovered = _hoveredIndex == i;
            MacTextStyle rowStyle = isHovered
                ? catStyle with { Color = ApplyElementOpacity(theme.LabelColor), Weight = MacFontWeight.SemiBold }
                : catStyle;

            canvas.DrawText(
                _cachedCategoryLabels[i],
                new MacRect(catLabelLeft, _categoryYs[i] - 8f, catLabelW, 16f),
                rowStyle);
        }

        // 3. Subtle horizontal hover row highlight band + horizontal rounded squircle bars
        bool clipped = _zoomX > 1.0001f;
        if (clipped)
        {
            canvas.Save();
            canvas.ClipRect(plot);
        }

        try
        {
            if (_hoveredIndex >= 0 && _hoveredIndex < _cachedCategoryCount)
            {
                MacRect bandRect = new(plot.Left, plot.Top + (_hoveredIndex * slotH), plot.Width, slotH);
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
                if (bar.Rect.IsEmpty || bar.Rect.Width < 0.5f || bar.Rect.Height < 0.5f)
                    continue;

                bool isBarHovered = _hoveredIndex == bar.PointIndex &&
                                    (_hoveredSeriesIndex < 0 || _hoveredSeriesIndex == bar.SeriesIndex);
                bool isRowHovered = _hoveredIndex == bar.PointIndex;

                MacColor baseColor = bar.Color;
                MacColor tipColor = isBarHovered
                    ? baseColor.Lighten(16)
                    : (isRowHovered ? baseColor.Lighten(10) : baseColor.Lighten(7));
                MacColor rootColor = isBarHovered
                    ? baseColor
                    : baseColor.Darken(6);

                MacColor leftColor = bar.IsNegative ? tipColor : rootColor;
                MacColor rightColor = bar.IsNegative ? rootColor : tipColor;

                float maxR = Math.Min(6.5f, Math.Min(bar.Rect.Height * 0.44f, bar.Rect.Width * 0.48f));
                MacCornerRadius corner = bar.IsNegative
                    ? new MacCornerRadius(maxR, 0f, 0f, maxR)
                    : new MacCornerRadius(0f, maxR, maxR, 0f);

                MacColor? stroke = isBarHovered
                    ? ApplyElementOpacity(baseColor.Lighten(24).WithOpacity(0.75))
                    : ApplyElementOpacity(baseColor.Darken(12).WithOpacity(0.18));

                canvas.DrawRoundRect(
                    bar.Rect,
                    corner,
                    MacLinearGradientBrush.Horizontal(
                        ApplyElementOpacity(leftColor),
                        ApplyElementOpacity(rightColor)),
                    stroke: stroke,
                    strokeWidth: isBarHovered ? 1.1f : 0.6f,
                    squircle: true);
            }
        }
        finally
        {
            if (clipped)
                canvas.Restore();
        }
    }

    // -------------------------------------------------------------------------
    // Scatter & Bubble Charts
    // -------------------------------------------------------------------------

    private void DrawScatterOrBubbleChart(IMacCanvas canvas, MacTheme theme)
    {
        MacRect plot = _cachedPlotRect;
        if (plot.Width < 8f || plot.Height < 8f)
            return;

        if (!_cachedHasRenderableData || _scatterHitItems.Count == 0)
        {
            DrawEmptyState(canvas, theme, plot);
            return;
        }

        // 1. Horizontal gridlines, primary & secondary Y-axes
        DrawPrimaryAndSecondaryYAxes(canvas, theme, plot);

        // 2. Vertical dashed gridlines & numeric X-axis tick labels
        DrawNumericXAxisAndGrid(canvas, theme, plot, drawVerticalZeroBaseline: false);

        // 3. Plot points / frosted bubbles
        bool isBubble = _chartType == MacChartType.Bubble;
        bool clipped = _zoomX > 1.0001f;
        if (clipped)
        {
            canvas.Save();
            canvas.ClipRect(plot);
        }

        try
        {
            ScatterHitItem? hoveredItem = null;
            for (int i = 0; i < _scatterHitItems.Count; i++)
            {
                ScatterHitItem candidate = _scatterHitItems[i];
                if (candidate.SeriesIndex == _hoveredSeriesIndex && candidate.PointIndex == _hoveredIndex)
                {
                    hoveredItem = candidate;
                    break;
                }
            }

            // Subtle dashed hover crosshair guides to both axes
            if (hoveredItem.HasValue)
            {
                MacPoint hp = hoveredItem.Value.Position;
                MacColor guideColor = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.22)
                    : MacColor.FromRgba(0, 0, 0, 0.16);

                if (hp.X >= plot.Left && hp.X <= plot.Right)
                {
                    DrawDashedVerticalLine(canvas, hp.X, plot.Top, plot.Bottom, ApplyElementOpacity(guideColor), 0.9f, 3f, 3f);
                }

                if (hp.Y >= plot.Top && hp.Y <= plot.Bottom)
                {
                    DrawDashedHorizontalLine(canvas, plot.Left, plot.Right, hp.Y, ApplyElementOpacity(guideColor), 0.9f, 3f, 3f);
                }
            }

            MacColor scatterBorder = theme.IsDark
                ? MacColor.FromHex("#1D1F26").WithOpacity(0.82)
                : MacColor.White.WithOpacity(0.92);

            for (int i = 0; i < _scatterHitItems.Count; i++)
            {
                ScatterHitItem item = _scatterHitItems[i];
                if (item.SeriesIndex == _hoveredSeriesIndex && item.PointIndex == _hoveredIndex)
                    continue;

                if (isBubble)
                {
                    DrawBubbleCircle(canvas, theme, item, isHovered: false);
                }
                else
                {
                    float r = item.Radius;
                    canvas.DrawEllipse(
                        new MacRect(item.Position.X - r, item.Position.Y - r, r * 2f, r * 2f),
                        new MacSolidBrush(ApplyElementOpacity(item.Color.WithOpacity(theme.IsDark ? 0.90 : 0.86))),
                        stroke: ApplyElementOpacity(scatterBorder),
                        strokeWidth: 1.25f);
                }
            }

            // Render active hovered scatter dot / bubble on top for crisp visual focus
            if (hoveredItem.HasValue)
            {
                ScatterHitItem active = hoveredItem.Value;
                if (isBubble)
                {
                    DrawBubbleCircle(canvas, theme, active, isHovered: true);
                }
                else
                {
                    float x = active.Position.X;
                    float y = active.Position.Y;
                    float haloR = active.Radius + 6.2f;
                    canvas.DrawEllipse(
                        new MacRect(x - haloR, y - haloR, haloR * 2f, haloR * 2f),
                        new MacSolidBrush(ApplyElementOpacity(active.Color.WithOpacity(theme.IsDark ? 0.30 : 0.22))));

                    float r = active.Radius + 1.6f;
                    MacColor ringFill = theme.IsDark ? MacColor.FromHex("#1D1F26") : MacColor.White;
                    canvas.DrawEllipse(
                        new MacRect(x - r, y - r, r * 2f, r * 2f),
                        new MacSolidBrush(ApplyElementOpacity(ringFill)),
                        stroke: ApplyElementOpacity(active.Color),
                        strokeWidth: 2.3f);

                    float coreR = 2.2f;
                    canvas.DrawEllipse(
                        new MacRect(x - coreR, y - coreR, coreR * 2f, coreR * 2f),
                        new MacSolidBrush(ApplyElementOpacity(active.Color)));
                }
            }
        }
        finally
        {
            if (clipped)
                canvas.Restore();
        }
    }

    private void DrawBubbleCircle(IMacCanvas canvas, MacTheme theme, ScatterHitItem item, bool isHovered)
    {
        float x = item.Position.X;
        float y = item.Position.Y;
        float r = isHovered ? item.Radius + 1.2f : item.Radius;

        if (isHovered)
        {
            float haloR = r + 5f;
            canvas.DrawEllipse(
                new MacRect(x - haloR, y - haloR, haloR * 2f, haloR * 2f),
                new MacSolidBrush(ApplyElementOpacity(item.Color.WithOpacity(theme.IsDark ? 0.26 : 0.18))));
        }

        // Translucent frosted Apple glass radial gradient with soft top-left specular highlight
        var bubbleBrush = new MacRadialGradientBrush(
            new MacPoint(0.35f, 0.30f),
            0.78f,
            new[]
            {
                new MacGradientStop(0f, ApplyElementOpacity(item.Color.Lighten(36).WithOpacity(isHovered ? 0.74 : 0.58))),
                new MacGradientStop(0.55f, ApplyElementOpacity(item.Color.WithOpacity(isHovered ? 0.56 : 0.38))),
                new MacGradientStop(1f, ApplyElementOpacity(item.Color.Darken(10).WithOpacity(isHovered ? 0.68 : 0.48)))
            });

        MacColor rimColor = isHovered
            ? item.Color.Lighten(24).WithOpacity(0.95)
            : item.Color.Lighten(theme.IsDark ? 18 : 8).WithOpacity(theme.IsDark ? 0.78 : 0.68);

        canvas.DrawEllipse(
            new MacRect(x - r, y - r, r * 2f, r * 2f),
            bubbleBrush,
            stroke: ApplyElementOpacity(rimColor),
            strokeWidth: isHovered ? 1.75f : 1.0f);

        if (isHovered)
        {
            float pinR = 2.2f;
            canvas.DrawEllipse(
                new MacRect(x - pinR, y - pinR, pinR * 2f, pinR * 2f),
                new MacSolidBrush(ApplyElementOpacity(theme.IsDark ? MacColor.White : item.Color.Darken(20))));
        }
    }

    private void DrawNumericXAxisAndGrid(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect plot,
        bool drawVerticalZeroBaseline)
    {
        IReadOnlyList<double> xTicks = _cachedXScale.Ticks;
        if (xTicks == null || xTicks.Count == 0)
            return;

        MacTextStyle xLabelStyle = CreateAxisLabelStyle(theme, MacTextAlignment.Center);
        MacColor gridColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.08)
            : MacColor.FromRgba(0, 0, 0, 0.07);
        MacColor baselineColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.14);

        double visMin = _cachedVisibleXMin;
        double visMax = _cachedVisibleXMax;
        if (!IsFinite(visMin) || !IsFinite(visMax) || visMax - visMin <= 1e-12)
            return;

        float labelTop = plot.Bottom + 5f;
        float lastDrawnLabelRight = float.NegativeInfinity;

        for (int i = 0; i < xTicks.Count; i++)
        {
            double tick = xTicks[i];
            if (tick < visMin - 1e-9 || tick > visMax + 1e-9)
                continue;

            float x = (float)MacChartScaleMath.MapValueToCoordinate(tick, visMin, visMax, plot.Left, plot.Right);
            if (!IsFiniteFloat(x))
                continue;

            if (_showGridLines)
            {
                bool isZeroLine = drawVerticalZeroBaseline && Math.Abs(tick) <= 1e-9;
                if (isZeroLine)
                {
                    canvas.DrawLine(
                        new MacPoint(x, plot.Top),
                        new MacPoint(x, plot.Bottom),
                        ApplyElementOpacity(baselineColor),
                        0.95f,
                        roundCap: false);
                }
                else
                {
                    DrawDashedVerticalLine(
                        canvas,
                        x,
                        plot.Top,
                        plot.Bottom,
                        ApplyElementOpacity(gridColor),
                        strokeWidth: 0.75f,
                        dashLength: 3.5f,
                        gapLength: 3.5f);
                }
            }

            string text = FormatAxisValue(tick);
            float w = Math.Max(26f, MacTextMetrics.MeasureSingleLineWidth(text, xLabelStyle) + 8f);
            float left = MathHelper.Clamp(x - (w * 0.5f), plot.Left - 8f, plot.Right + 8f - w);
            if (left < lastDrawnLabelRight + 4f)
                continue;

            canvas.DrawText(text, new MacRect(left, labelTop, w, 16f), xLabelStyle);
            lastDrawnLabelRight = left + w;
        }

        // Crisp bottom horizontal baseline for horizontal bar chart
        if (drawVerticalZeroBaseline)
        {
            canvas.DrawLine(
                new MacPoint(plot.Left, plot.Bottom),
                new MacPoint(plot.Right, plot.Bottom),
                ApplyElementOpacity(baselineColor),
                0.9f,
                roundCap: false);
        }
    }

    // -------------------------------------------------------------------------
    // Pie & Donut Charts
    // -------------------------------------------------------------------------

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

    // -------------------------------------------------------------------------
    // Gauge Chart (240-degree Apple Watch / Activity-Inspired Arc)
    // -------------------------------------------------------------------------

    private void DrawGaugeChart(IMacCanvas canvas, MacTheme theme)
    {
        CachedGaugeLayout g = _cachedGauge;
        if (!g.HasValue || g.ArcRadius <= 6f)
        {
            DrawEmptyState(canvas, theme, _cachedPlotRect.IsEmpty ? Bounds.Deflate(Padding) : _cachedPlotRect);
            return;
        }

        float cx = g.Center.X;
        float cy = g.Center.Y;
        float arcR = g.ArcRadius;
        float thickness = g.Thickness;
        bool isHovered = _hoveredIndex >= 0;

        // 1. 240-degree rounded background track arc
        float startX = cx + (float)(arcR * Math.Cos(GaugeStartAngle));
        float startY = cy + (float)(arcR * Math.Sin(GaugeStartAngle));

        var trackPath = new MacVectorPath();
        trackPath.MoveTo(startX, startY);
        AppendCircularArcBeziers(trackPath, cx, cy, arcR, GaugeStartAngle, GaugeSweepAngle);

        MacColor trackColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.12)
            : MacColor.FromRgba(0, 0, 0, 0.085);

        canvas.DrawPath(
            trackPath,
            fill: null,
            stroke: ApplyElementOpacity(trackColor),
            strokeWidth: thickness,
            roundCap: true);

        // 2. Accent gradient active value arc
        MacColor accent = g.AccentColor;
        double valueSweep = GaugeSweepAngle * g.NormalizedProgress;
        if (valueSweep > 1e-4)
        {
            var valuePath = new MacVectorPath();
            valuePath.MoveTo(startX, startY);
            AppendCircularArcBeziers(valuePath, cx, cy, arcR, GaugeStartAngle, valueSweep);

            // Soft Apple Watch Activity dark-mode ambient glow
            if (theme.IsDark)
            {
                canvas.DrawPath(
                    valuePath,
                    fill: null,
                    stroke: ApplyElementOpacity(accent.WithOpacity(isHovered ? 0.28 : 0.18)),
                    strokeWidth: thickness + 5.5f,
                    roundCap: true);
            }

            if (canvas is IMacVectorCanvas vectorCanvas)
            {
                var arcGradient = new MacLinearGradientBrush(
                    new MacPoint(0f, 1f),
                    new MacPoint(1f, 0f),
                    new[]
                    {
                        new MacGradientStop(0f, ApplyElementOpacity(accent.Darken(8))),
                        new MacGradientStop(0.55f, ApplyElementOpacity(isHovered ? accent.Lighten(6) : accent)),
                        new MacGradientStop(1f, ApplyElementOpacity(accent.Lighten(isHovered ? 24 : 18)))
                    });

                vectorCanvas.DrawPath(
                    valuePath,
                    fill: null,
                    new MacStrokeStyle(
                        Width: thickness,
                        Cap: MacStrokeCap.Round,
                        Join: MacStrokeJoin.Round,
                        Brush: arcGradient));
            }
            else
            {
                canvas.DrawPath(
                    valuePath,
                    fill: null,
                    stroke: ApplyElementOpacity(isHovered ? accent.Lighten(8) : accent),
                    strokeWidth: thickness,
                    roundCap: true);
            }

            // Crisp luminous tip specular pip at active arc endpoint
            double tipAngle = GaugeStartAngle + valueSweep;
            float tipX = cx + (float)(arcR * Math.Cos(tipAngle));
            float tipY = cy + (float)(arcR * Math.Sin(tipAngle));
            float pipR = Math.Max(2.2f, thickness * 0.24f);
            canvas.DrawEllipse(
                new MacRect(tipX - pipR, tipY - pipR, pipR * 2f, pipR * 2f),
                new MacSolidBrush(ApplyElementOpacity(MacColor.White.WithOpacity(isHovered ? 0.88 : 0.70))));
        }

        // 3. Optional target marker radial tick
        if (g.HasTarget)
        {
            double targetAngle = GaugeStartAngle + (GaugeSweepAngle * g.NormalizedTarget);
            double cosT = Math.Cos(targetAngle);
            double sinT = Math.Sin(targetAngle);
            float innerTickR = Math.Max(2f, arcR - (thickness * 0.68f));
            float outerTickR = arcR + (thickness * 0.68f);

            MacPoint pInner = new(cx + (float)(innerTickR * cosT), cy + (float)(innerTickR * sinT));
            MacPoint pOuter = new(cx + (float)(outerTickR * cosT), cy + (float)(outerTickR * sinT));

            MacColor haloColor = theme.IsDark
                ? MacColor.FromRgba(0, 0, 0, 0.55)
                : MacColor.FromRgba(255, 255, 255, 0.85);
            MacColor tickColor = theme.IsDark
                ? MacColor.White
                : MacColor.FromHex("#1D1D1F");

            canvas.DrawLine(pInner, pOuter, ApplyElementOpacity(haloColor), 4.2f, roundCap: true);
            canvas.DrawLine(pInner, pOuter, ApplyElementOpacity(tickColor), 2.1f, roundCap: true);
        }

        // 4. Centered crisp SF Pro Display value & optional unit readout
        float innerBoxW = Math.Max(40f, (arcR - (thickness * 0.5f)) * 1.65f);
        float valueFontSize = MathHelper.Clamp(arcR * 0.40f, 14f, 30f);
        float unitFontSize = MathHelper.Clamp(arcR * 0.19f, 10f, 13.5f);

        string valueText = FormatValue(g.EffectiveValue);
        string? unitOrLabel = !string.IsNullOrWhiteSpace(_gaugeUnit)
            ? _gaugeUnit
            : g.FallbackLabel;

        MacTextStyle valueStyle = theme.Typography.Title1 with
        {
            FontFamily = "SF Pro Display",
            FontSize = valueFontSize,
            Weight = MacFontWeight.Bold,
            LetterSpacing = -0.4f,
            Color = ApplyElementOpacity(theme.LabelColor),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        float valH = valueFontSize + 6f;
        float leftX = cx - (innerBoxW * 0.5f);

        if (!string.IsNullOrWhiteSpace(unitOrLabel))
        {
            MacTextStyle unitStyle = theme.Typography.Caption1 with
            {
                FontSize = unitFontSize,
                Weight = MacFontWeight.Medium,
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Top,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            float unitH = unitFontSize + 5f;
            float totalH = valH + unitH;
            float topY = cy - (totalH * 0.52f);

            canvas.DrawText(valueText, new MacRect(leftX, topY, innerBoxW, valH), valueStyle);
            canvas.DrawText(unitOrLabel!, new MacRect(leftX, topY + valH, innerBoxW, unitH), unitStyle);
        }
        else
        {
            canvas.DrawText(valueText, new MacRect(leftX, cy - (valH * 0.5f), innerBoxW, valH), valueStyle);
        }

        // 5. Subtle min / max endpoint labels beneath the two 240-degree arc endpoints
        if (g.OuterRadius >= 46f)
        {
            MacTextStyle endStyle = CreateAxisLabelStyle(theme, MacTextAlignment.Center) with
            {
                FontSize = 10f,
                Color = ApplyElementOpacity(theme.TertiaryLabelColor)
            };

            double endAngle = GaugeStartAngle + GaugeSweepAngle;
            float labelR = arcR;
            float minX = cx + (float)(labelR * Math.Cos(GaugeStartAngle));
            float minY = cy + (float)(labelR * Math.Sin(GaugeStartAngle)) + (thickness * 0.5f) + 5f;
            float maxX = cx + (float)(labelR * Math.Cos(endAngle));
            float maxY = cy + (float)(labelR * Math.Sin(endAngle)) + (thickness * 0.5f) + 5f;

            string minText = FormatAxisValue(g.Min);
            string maxText = FormatAxisValue(g.Max);
            const float endBoxW = 48f;

            canvas.DrawText(minText, new MacRect(minX - (endBoxW * 0.5f), minY, endBoxW, 14f), endStyle);
            canvas.DrawText(maxText, new MacRect(maxX - (endBoxW * 0.5f), maxY, endBoxW, 14f), endStyle);
        }
    }

    // -------------------------------------------------------------------------
    // Sparkline Chart (Compact Chromeless Inline KPI & DataGrid Trend Line)
    // -------------------------------------------------------------------------

    private void DrawSparklineChart(IMacCanvas canvas, MacTheme theme)
    {
        MacRect plot = _cachedPlotRect;
        if (plot.Width < 4f || plot.Height < 4f)
            return;

        if (!_cachedHasRenderableData || _cachedSeriesSegments.Count == 0)
        {
            if (Bounds.Height >= 40f)
                DrawEmptyState(canvas, theme, plot);
            return;
        }

        // 1. Soft vertical gradient area tint beneath each finite segment
        for (int c = 0; c < _cachedSeriesSegments.Count; c++)
        {
            CachedSeriesSegments cached = _cachedSeriesSegments[c];
            MacChartSeries series = _series[cached.SeriesIndex];
            MacColor color = cached.SeriesColor;

            var areaBrush = new MacLinearGradientBrush(
                new MacPoint(0f, 0f),
                new MacPoint(0f, 1f),
                new[]
                {
                    new MacGradientStop(0f, ApplyElementOpacity(color.WithOpacity(theme.IsDark ? 0.28 : 0.20))),
                    new MacGradientStop(0.75f, ApplyElementOpacity(color.WithOpacity(theme.IsDark ? 0.08 : 0.05))),
                    new MacGradientStop(1f, ApplyElementOpacity(color.WithOpacity(0.0)))
                });

            for (int segIdx = 0; segIdx < cached.Segments.Count; segIdx++)
            {
                List<ScreenSeriesPoint> seg = cached.Segments[segIdx];
                if (seg.Count < 2)
                    continue;

                MacVectorPath areaPath = BuildAreaFillPath(seg, series.SmoothCurve, plot.Bottom, plot.Top, plot.Bottom);
                canvas.DrawPath(areaPath, fill: areaBrush, stroke: null, strokeWidth: 0f);
            }
        }

        // 2. Subtle hover hairline when inspecting sparkline
        if (_hoveredIndex >= 0 && _hoveredIndex < _categoryXs.Count)
        {
            float hx = _categoryXs[_hoveredIndex];
            MacColor hairColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.22)
                : MacColor.FromRgba(0, 0, 0, 0.16);
            canvas.DrawLine(
                new MacPoint(hx, plot.Top),
                new MacPoint(hx, plot.Bottom),
                ApplyElementOpacity(hairColor),
                0.85f,
                roundCap: false);
        }

        // 3. Crisp trend strokes + highlighted terminal dot at the last finite point
        MacColor rimColor = theme.IsDark ? MacColor.FromHex("#1D1F26") : MacColor.White;

        for (int c = 0; c < _cachedSeriesSegments.Count; c++)
        {
            CachedSeriesSegments cached = _cachedSeriesSegments[c];
            MacChartSeries series = _series[cached.SeriesIndex];
            MacColor color = cached.SeriesColor;
            float strokeW = MathHelper.Clamp(series.StrokeWidth, 1.25f, 2.25f);

            for (int segIdx = 0; segIdx < cached.Segments.Count; segIdx++)
            {
                List<ScreenSeriesPoint> seg = cached.Segments[segIdx];
                if (seg.Count >= 2)
                {
                    MacVectorPath linePath = BuildCurvePath(seg, series.SmoothCurve, plot.Top, plot.Bottom);

                    if (theme.IsDark)
                    {
                        canvas.DrawPath(
                            linePath,
                            fill: null,
                            stroke: ApplyElementOpacity(color.WithOpacity(0.18)),
                            strokeWidth: strokeW + 2.5f,
                            roundCap: true);
                    }

                    canvas.DrawPath(
                        linePath,
                        fill: null,
                        stroke: ApplyElementOpacity(color),
                        strokeWidth: strokeW,
                        roundCap: true);
                }
            }

            // Highlighted terminal dot (Apple Stocks inline sparkline signature)
            if (cached.TerminalPoint.HasValue)
            {
                ScreenSeriesPoint term = cached.TerminalPoint.Value;
                MacColor dotColor = term.PointColor ?? color;
                float haloR = MathHelper.Clamp(plot.Height * 0.16f, 4.2f, 6.0f);
                float coreR = MathHelper.Clamp(plot.Height * 0.08f, 2.2f, 3.0f);

                canvas.DrawEllipse(
                    new MacRect(term.Position.X - haloR, term.Position.Y - haloR, haloR * 2f, haloR * 2f),
                    new MacSolidBrush(ApplyElementOpacity(dotColor.WithOpacity(theme.IsDark ? 0.30 : 0.22))));

                canvas.DrawEllipse(
                    new MacRect(term.Position.X - coreR, term.Position.Y - coreR, coreR * 2f, coreR * 2f),
                    new MacSolidBrush(ApplyElementOpacity(dotColor)),
                    stroke: ApplyElementOpacity(rimColor),
                    strokeWidth: 1.0f);
            }
        }

        // 4. Hovered point ring marker
        if (_hoveredIndex >= 0)
        {
            for (int i = 0; i < _pointHitItems.Count; i++)
            {
                PointHitItem hit = _pointHitItems[i];
                if (hit.PointIndex != _hoveredIndex)
                    continue;
                if (hit.SeriesIndex < 0 || hit.SeriesIndex >= _series.Count)
                    continue;

                MacChartSeries series = _series[hit.SeriesIndex];
                if (hit.PointIndex < 0 || hit.PointIndex >= series.Points.Count)
                    continue;

                MacColor color = series.Points[hit.PointIndex].Color ?? ResolveSeriesColor(theme, series, hit.SeriesIndex);
                float r = 3.2f;
                canvas.DrawEllipse(
                    new MacRect(hit.Position.X - r, hit.Position.Y - r, r * 2f, r * 2f),
                    new MacSolidBrush(ApplyElementOpacity(rimColor)),
                    stroke: ApplyElementOpacity(color),
                    strokeWidth: 1.8f);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Floating Frosted Liquid Glass Tooltips
    // -------------------------------------------------------------------------

    private void DrawFloatingTooltip(IMacCanvas canvas, MacTheme theme)
    {
        if (IsPieChart())
        {
            DrawPieTooltip(canvas, theme);
        }
        else if (IsGaugeChart())
        {
            DrawGaugeTooltip(canvas, theme);
        }
        else if (IsScatterOrBubbleChart())
        {
            DrawScatterOrBubbleTooltip(canvas, theme);
        }
        else if (IsHorizontalBarChart())
        {
            DrawHorizontalBarTooltip(canvas, theme);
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

        float hoverX = _categoryXs[_hoveredIndex];
        if (_zoomX > 1.0001f && (hoverX < _cachedPlotRect.Left - 2f || hoverX > _cachedPlotRect.Right + 2f))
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
            if (!IsFinite(pt.Value))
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
                MacChartScaleMath.NiceAxisScale scale = GetScaleForSeries(series);
                anchorY = (float)MacChartScaleMath.MapValueToCoordinate(
                    pt.Value,
                    scale.Min,
                    scale.Max,
                    _cachedPlotRect.Bottom,
                    _cachedPlotRect.Top);
                if (isPrimary)
                    hasPrimaryAnchorY = true;
            }
        }

        if (rows.Count == 0)
            return;

        string headerText = ResolveCategoryLabel(_hoveredIndex);
        bool showTotalRow = _chartType == MacChartType.StackedBar && !_hasSecondaryYAxis && rows.Count > 1;
        string totalStr = showTotalRow ? FormatValue(sum) : string.Empty;

        DrawMultiRowTooltipCard(canvas, theme, headerText, rows, showTotalRow, totalStr, hoverX, anchorY);
    }

    private void DrawHorizontalBarTooltip(IMacCanvas canvas, MacTheme theme)
    {
        if (_hoveredIndex < 0 || _hoveredIndex >= _categoryYs.Count)
            return;

        var rows = new List<TooltipRow>();
        float anchorX = _cachedPlotRect.CenterX;
        float anchorY = _categoryYs[_hoveredIndex];
        bool hasAnchorX = false;

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || _hoveredIndex >= series.Points.Count)
                continue;

            MacChartPoint pt = series.Points[_hoveredIndex];
            if (!IsFinite(pt.Value))
                continue;

            MacColor color = pt.Color ?? ResolveSeriesColor(theme, series, s);
            bool isPrimary = _hoveredSeriesIndex == s;
            string name = string.IsNullOrWhiteSpace(series.Name)
                ? MacLocalization.Current.Format("common.seriesFormat", s + 1)
                : series.Name;
            rows.Add(new TooltipRow(name, FormatValue(pt.Value), color, isPrimary));

            if (isPrimary || !hasAnchorX)
            {
                float tipX = (float)MacChartScaleMath.MapValueToCoordinate(
                    pt.Value,
                    _cachedVisibleXMin,
                    _cachedVisibleXMax,
                    _cachedPlotRect.Left,
                    _cachedPlotRect.Right);
                anchorX = MathHelper.Clamp(tipX, _cachedPlotRect.Left, _cachedPlotRect.Right);
                if (isPrimary)
                    hasAnchorX = true;
            }
        }

        if (rows.Count == 0)
            return;

        string headerText = ResolveCategoryLabel(_hoveredIndex);
        DrawMultiRowTooltipCard(canvas, theme, headerText, rows, showTotalRow: false, totalStr: string.Empty, anchorX, anchorY);
    }

    private void DrawScatterOrBubbleTooltip(IMacCanvas canvas, MacTheme theme)
    {
        ScatterHitItem? activeOpt = null;
        for (int i = 0; i < _scatterHitItems.Count; i++)
        {
            if (_scatterHitItems[i].SeriesIndex == _hoveredSeriesIndex &&
                _scatterHitItems[i].PointIndex == _hoveredIndex)
            {
                activeOpt = _scatterHitItems[i];
                break;
            }
        }

        if (!activeOpt.HasValue)
            return;

        ScatterHitItem item = activeOpt.Value;
        if (item.SeriesIndex < 0 || item.SeriesIndex >= _series.Count)
            return;

        MacChartSeries series = _series[item.SeriesIndex];
        string seriesName = string.IsNullOrWhiteSpace(series.Name)
            ? MacLocalization.Current.Format("common.seriesFormat", item.SeriesIndex + 1)
            : series.Name;

        string headerText = !string.IsNullOrWhiteSpace(item.Label) ? item.Label : seriesName;
        var rows = new List<TooltipRow>(3)
        {
            new("X", FormatValue(item.XValue), item.Color, IsPrimary: true),
            new("Y", FormatValue(item.YValue), item.Color, IsPrimary: true)
        };

        if (_chartType == MacChartType.Bubble && IsFinite(item.BubbleSize))
        {
            rows.Add(new TooltipRow("Size", FormatValue(item.BubbleSize), item.Color, IsPrimary: false));
        }

        DrawMultiRowTooltipCard(
            canvas,
            theme,
            headerText,
            rows,
            showTotalRow: false,
            totalStr: string.Empty,
            item.Position.X + item.Radius * 0.35f,
            item.Position.Y);
    }

    private void DrawGaugeTooltip(IMacCanvas canvas, MacTheme theme)
    {
        CachedGaugeLayout g = _cachedGauge;
        if (!g.HasValue)
            return;

        string header = !string.IsNullOrWhiteSpace(_title)
            ? _title!
            : (!string.IsNullOrWhiteSpace(g.FallbackLabel) ? g.FallbackLabel! : "Gauge");

        string valueStr = !string.IsNullOrWhiteSpace(_gaugeUnit)
            ? string.Format(CultureInfo.InvariantCulture, "{0} {1}", FormatValue(g.EffectiveValue), _gaugeUnit)
            : FormatValue(g.EffectiveValue);

        var rows = new List<TooltipRow>(3)
        {
            new("Value", valueStr, g.AccentColor, IsPrimary: true),
            new("Range", string.Format(CultureInfo.InvariantCulture, "{0} – {1}", FormatValue(g.Min), FormatValue(g.Max)), theme.SecondaryLabelColor, IsPrimary: false)
        };

        if (g.HasTarget)
        {
            rows.Add(new TooltipRow("Target", FormatValue(g.TargetValue), theme.LabelColor, IsPrimary: false));
        }

        MacPoint anchor = _lastPointerPosition ?? g.Center;
        DrawMultiRowTooltipCard(canvas, theme, header, rows, showTotalRow: false, totalStr: string.Empty, anchor.X, anchor.Y);
    }

    private void DrawSparklineTooltip(IMacCanvas canvas, MacTheme theme)
    {
        if (_hoveredIndex < 0 || _hoveredIndex >= _categoryXs.Count)
            return;

        var rows = new List<TooltipRow>();
        float anchorY = _cachedPlotRect.CenterY;

        for (int i = 0; i < _pointHitItems.Count; i++)
        {
            PointHitItem hit = _pointHitItems[i];
            if (hit.PointIndex != _hoveredIndex)
                continue;
            if (hit.SeriesIndex < 0 || hit.SeriesIndex >= _series.Count)
                continue;

            MacChartSeries series = _series[hit.SeriesIndex];
            if (hit.PointIndex < 0 || hit.PointIndex >= series.Points.Count)
                continue;

            MacChartPoint pt = series.Points[hit.PointIndex];
            MacColor color = pt.Color ?? ResolveSeriesColor(theme, series, hit.SeriesIndex);
            string name = !string.IsNullOrWhiteSpace(series.Name)
                ? series.Name
                : ResolveCategoryLabel(_hoveredIndex);
            rows.Add(new TooltipRow(name, FormatValue(pt.Value), color, hit.SeriesIndex == _hoveredSeriesIndex));
            anchorY = hit.Position.Y;
        }

        if (rows.Count == 0)
            return;

        string header = ResolveCategoryLabel(_hoveredIndex);
        DrawMultiRowTooltipCard(canvas, theme, header, rows, showTotalRow: false, totalStr: string.Empty, _categoryXs[_hoveredIndex], anchorY);
    }

    private void DrawMultiRowTooltipCard(
        IMacCanvas canvas,
        MacTheme theme,
        string headerText,
        List<TooltipRow> rows,
        bool showTotalRow,
        string totalStr,
        float anchorX,
        float anchorY)
    {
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

        float cardX = anchorX + 12f;
        if (cardX + cardW > Bounds.Right - 8f)
        {
            cardX = anchorX - 12f - cardW;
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
    // Cached Geometry & Hit-Test Layout Calculation
    // -------------------------------------------------------------------------

    private void EnsureGeometryLayout(MacTheme theme)
    {
        if (Bounds.IsEmpty)
            return;

        long dataStamp = ComputeGeometryDataStamp();
        string currentLanguage = MacLocalization.Current.CurrentLanguage;

        if (!_geometryDirty &&
            _hasCachedGeometry &&
            dataStamp == _cachedDataStamp &&
            ApproximatelyRect(Bounds, _cachedLayoutBounds) &&
            _cachedLayoutPadding == Padding &&
            MathHelper.Approximately(_zoomX, _cachedLayoutZoomX) &&
            MathHelper.Approximately(_panOffsetX, _cachedLayoutPanOffsetX) &&
            ReferenceEquals(theme, _cachedTheme) &&
            string.Equals(currentLanguage, _cachedLanguage, StringComparison.Ordinal))
        {
            return;
        }

        RecomputeLayout(theme, dataStamp, currentLanguage);
    }

    private long ComputeGeometryDataStamp()
    {
        unchecked
        {
            long hash = 1469598103934665603L;
            hash = (hash ^ _dataVersion) * 1099511628211L;
            hash = (hash ^ _series.Count) * 1099511628211L;
            for (int i = 0; i < _series.Count; i++)
            {
                MacChartSeries s = _series[i];
                hash = (hash ^ s.ChangeVersion) * 1099511628211L;
                hash = (hash ^ s.Points.Count) * 1099511628211L;
                hash = (hash ^ (s.XValues != null ? s.XValues.Count : -1)) * 1099511628211L;
                hash = (hash ^ (s.BubbleSizes != null ? s.BubbleSizes.Count : -1)) * 1099511628211L;
            }
            return hash;
        }
    }

    private void RecomputeLayout(MacTheme theme, long dataStamp, string currentLanguage)
    {
        _geometryDirty = false;
        _hasCachedGeometry = true;
        _cachedDataStamp = dataStamp;
        _cachedLayoutBounds = Bounds;
        _cachedLayoutPadding = Padding;
        _cachedLayoutZoomX = _zoomX;
        _cachedLayoutPanOffsetX = _panOffsetX;
        _cachedTheme = theme;
        _cachedLanguage = currentLanguage;
        _geometryRecomputeCount++;

        _legendHitRects.Clear();
        _barHitRects.Clear();
        _pointHitItems.Clear();
        _scatterHitItems.Clear();
        _pieSlices.Clear();
        _categoryXs.Clear();
        _categoryYs.Clear();
        _cachedCategoryLabels.Clear();
        _cachedSeriesSegments.Clear();

        _cachedPlotRect = MacRect.Empty;
        _cachedCategoryCount = 0;
        _cachedPieOuterRadius = 0f;
        _cachedPieInnerRadius = 0f;
        _cachedPieTotal = 0d;
        _hasSecondaryYAxis = false;
        _cachedVirtualPlotLeft = 0f;
        _cachedVirtualPlotWidth = 0f;
        _cachedMaxXCategoryLabelWidth = 0f;
        _cachedHorizontalCategoryWidth = 0f;
        _cachedSecondaryYAxisWidth = 0f;
        _cachedVisibleXMin = 0d;
        _cachedVisibleXMax = 100d;
        _cachedHasRenderableData = false;
        _cachedGauge = default;

        if (Bounds.IsEmpty || Bounds.Width < 4f || Bounds.Height < 4f)
            return;

        if (IsSparklineChart())
        {
            ComputeSparklineGeometry(theme);
            return;
        }

        if (Bounds.Width < 12f || Bounds.Height < 12f)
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
        else if (IsGaugeChart())
        {
            _cachedPlotRect = new MacRect(inner.Left, plotRegionTop, inner.Width, plotRegionH);
            ComputeGaugeGeometry(theme, _cachedPlotRect);
        }
        else if (IsHorizontalBarChart())
        {
            ComputeHorizontalBarGeometry(theme, inner, plotRegionTop, plotRegionBottom);
        }
        else if (IsScatterOrBubbleChart())
        {
            ComputeScatterOrBubbleGeometry(theme, inner, plotRegionTop, plotRegionBottom);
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
        MacTextStyle xLabelStyle = CreateAxisLabelStyle(theme, MacTextAlignment.Center);
        float maxXLabelW = 0f;
        for (int i = 0; i < maxPoints; i++)
        {
            string lbl = ResolveCategoryLabel(i);
            _cachedCategoryLabels.Add(lbl);
            float w = MacTextMetrics.MeasureSingleLineWidth(lbl, xLabelStyle);
            if (w > maxXLabelW)
                maxXLabelW = w;
        }
        _cachedMaxXCategoryLabelWidth = maxXLabelW;

        float approxPlotH = Math.Max(40f, regionBottom - regionTop - XAxisHeight - 8f);
        int targetTicks = MathHelper.Clamp((int)Math.Floor(approxPlotH / 30f), 4, 6);

        _hasSecondaryYAxis = IsSecondaryYAxisActive();

        bool hasPrimaryData = ComputeCartesianDomainForAxis(
            MacChartAxisSide.Primary,
            out double primMin,
            out double primMax,
            out bool primIncludeZero);
        bool hasSecondaryData = false;
        double secMin = 0d;
        double secMax = 100d;
        bool secIncludeZero = true;

        if (_hasSecondaryYAxis)
        {
            hasSecondaryData = ComputeCartesianDomainForAxis(
                MacChartAxisSide.Secondary,
                out secMin,
                out secMax,
                out secIncludeZero);
        }

        _cachedHasRenderableData = hasPrimaryData || hasSecondaryData;

        _cachedScale = MacChartScaleMath.ComputeNiceScale(primMin, primMax, targetTicks, primIncludeZero);
        _cachedSecondaryScale = _hasSecondaryYAxis
            ? (hasSecondaryData
                ? MacChartScaleMath.ComputeNiceScale(secMin, secMax, targetTicks, secIncludeZero)
                : _cachedScale)
            : _cachedScale;

        ComputeDualYPlotRect(theme, inner, regionTop, regionBottom);

        if (_cachedCategoryCount <= 0 || !_cachedHasRenderableData)
            return;

        float virtualPlotW = _cachedPlotRect.Width * _zoomX;
        float maxScrollPx = Math.Max(0f, virtualPlotW - _cachedPlotRect.Width);
        float virtualLeft = _cachedPlotRect.Left - (maxScrollPx * _panOffsetX);
        _cachedVirtualPlotLeft = virtualLeft;
        _cachedVirtualPlotWidth = virtualPlotW;

        if (_chartType == MacChartType.Line || _chartType == MacChartType.Area)
        {
            float insetX = _cachedCategoryCount > 1 ? Math.Min(8f, _cachedPlotRect.Width * 0.03f) : 0f;
            float usableW = Math.Max(0f, virtualPlotW - (insetX * 2f));

            for (int i = 0; i < _cachedCategoryCount; i++)
            {
                float x = _cachedCategoryCount == 1
                    ? (virtualLeft + (virtualPlotW * 0.5f))
                    : (virtualLeft + insetX + (usableW * i / (_cachedCategoryCount - 1)));
                _categoryXs.Add(x);
            }

            for (int s = 0; s < _series.Count; s++)
            {
                MacChartSeries series = _series[s];
                if (!series.IsVisible || series.Points.Count == 0)
                    continue;

                MacChartScaleMath.NiceAxisScale scale = GetScaleForSeries(series);
                MacColor seriesColor = ResolveSeriesColor(theme, series, s);
                float baselineY = MathHelper.Clamp(
                    (float)MacChartScaleMath.MapValueToCoordinate(0d, scale.Min, scale.Max, _cachedPlotRect.Bottom, _cachedPlotRect.Top),
                    _cachedPlotRect.Top,
                    _cachedPlotRect.Bottom);

                BuildAndCacheFiniteSegments(series, s, seriesColor, scale, _cachedPlotRect, baselineY, recordHitItems: true);
            }
        }
        else if (_chartType == MacChartType.Bar)
        {
            ComputeGroupedBarRects(theme, _cachedPlotRect, virtualLeft, virtualPlotW);
        }
        else if (_chartType == MacChartType.StackedBar)
        {
            ComputeStackedBarRects(theme, _cachedPlotRect, virtualLeft, virtualPlotW);
        }
    }

    private void ComputeDualYPlotRect(MacTheme theme, MacRect inner, float regionTop, float regionBottom)
    {
        float yAxisLeftWidth = 0f;
        if (_showGridLines && _cachedScale.Ticks != null)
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

            yAxisLeftWidth = MathHelper.Clamp(widestTick + 10f, 28f, 72f);
        }

        float rightAxisReserve = 10f;
        _cachedSecondaryYAxisWidth = 0f;
        if (_hasSecondaryYAxis && _cachedSecondaryScale.Ticks != null)
        {
            MacTextStyle secStyle = CreateAxisLabelStyle(theme, MacTextAlignment.Start);
            float widestSec = 0f;
            for (int i = 0; i < _cachedSecondaryScale.Ticks.Count; i++)
            {
                string label = FormatAxisValue(_cachedSecondaryScale.Ticks[i]);
                float w = MacTextMetrics.MeasureSingleLineWidth(label, secStyle);
                if (w > widestSec)
                    widestSec = w;
            }

            _cachedSecondaryYAxisWidth = MathHelper.Clamp(widestSec + 12f, 30f, 74f);
            float secTitleStrip = !string.IsNullOrWhiteSpace(_secondaryYAxisTitle) ? 16f : 0f;
            rightAxisReserve = _cachedSecondaryYAxisWidth + secTitleStrip;
        }

        float plotLeft = inner.Left + yAxisLeftWidth;
        float plotTop = regionTop + 8f;
        float plotW = Math.Max(16f, inner.Width - yAxisLeftWidth - rightAxisReserve);
        float plotH = Math.Max(16f, (regionBottom - plotTop) - XAxisHeight);
        _cachedPlotRect = new MacRect(plotLeft, plotTop, plotW, plotH);
    }

    private void ComputeGroupedBarRects(MacTheme theme, MacRect plot, float virtualLeft, float virtualPlotW)
    {
        var visibleIndices = new List<int>();
        for (int s = 0; s < _series.Count; s++)
        {
            if (_series[s].IsVisible && _series[s].Points.Count > 0)
                visibleIndices.Add(s);
        }

        if (visibleIndices.Count == 0 || _cachedCategoryCount <= 0)
            return;

        float slotW = virtualPlotW / _cachedCategoryCount;
        float maxGroupW = Math.Min(slotW * 0.72f, (visibleIndices.Count * 42f) + ((visibleIndices.Count - 1) * 4f));
        float barGap = visibleIndices.Count > 1 ? Math.Min(4f, maxGroupW * 0.08f) : 0f;
        float barW = Math.Max(3f, (maxGroupW - (barGap * (visibleIndices.Count - 1))) / visibleIndices.Count);
        float actualGroupW = (barW * visibleIndices.Count) + (barGap * (visibleIndices.Count - 1));

        for (int i = 0; i < _cachedCategoryCount; i++)
        {
            float slotCenterX = virtualLeft + (i * slotW) + (slotW * 0.5f);
            _categoryXs.Add(slotCenterX);
            float groupStartX = slotCenterX - (actualGroupW * 0.5f);

            for (int v = 0; v < visibleIndices.Count; v++)
            {
                int s = visibleIndices[v];
                MacChartSeries series = _series[s];
                if (i >= series.Points.Count)
                    continue;

                MacChartPoint pt = series.Points[i];
                if (!IsFinite(pt.Value))
                    continue;

                MacChartScaleMath.NiceAxisScale scale = GetScaleForSeries(series);
                float baselineY = MathHelper.Clamp(
                    (float)MacChartScaleMath.MapValueToCoordinate(0d, scale.Min, scale.Max, plot.Bottom, plot.Top),
                    plot.Top,
                    plot.Bottom);

                float valY = (float)MacChartScaleMath.MapValueToCoordinate(
                    pt.Value,
                    scale.Min,
                    scale.Max,
                    plot.Bottom,
                    plot.Top);
                if (!IsFiniteFloat(valY))
                    continue;

                valY = MathHelper.Clamp(valY, plot.Top, plot.Bottom);

                bool isNeg = pt.Value < 0d;
                float topY = isNeg ? baselineY : valY;
                float botY = isNeg ? valY : baselineY;
                float h = Math.Max(0f, botY - topY);

                float bx = groupStartX + (v * (barW + barGap));
                if (_zoomX > 1.0001f && (bx + barW < plot.Left || bx > plot.Right))
                    continue;

                MacRect barRect = new(bx, topY, barW, h);
                MacColor color = pt.Color ?? ResolveSeriesColor(theme, series, s);
                _barHitRects.Add(new BarHitItem(barRect, s, i, color, isNeg, RoundTop: !isNeg, RoundBottom: isNeg));
            }
        }
    }

    private void ComputeStackedBarRects(MacTheme theme, MacRect plot, float virtualLeft, float virtualPlotW)
    {
        if (_cachedCategoryCount <= 0)
            return;

        bool hasPrimary = false;
        bool hasSecondary = false;
        for (int s = 0; s < _series.Count; s++)
        {
            if (!_series[s].IsVisible || _series[s].Points.Count == 0)
                continue;
            if (_series[s].AxisSide == MacChartAxisSide.Secondary && _hasSecondaryYAxis)
                hasSecondary = true;
            else
                hasPrimary = true;
        }

        bool splitDualAxisStacks = hasPrimary && hasSecondary;
        float slotW = virtualPlotW / _cachedCategoryCount;
        float singleBarW = Math.Max(4f, Math.Min(slotW * 0.56f, 52f));
        float dualGap = 4f;
        float dualBarW = Math.Max(4f, Math.Min((slotW * 0.72f - dualGap) * 0.5f, 36f));

        for (int i = 0; i < _cachedCategoryCount; i++)
        {
            float slotCenterX = virtualLeft + (i * slotW) + (slotW * 0.5f);
            _categoryXs.Add(slotCenterX);

            if (splitDualAxisStacks)
            {
                float leftStackX = slotCenterX - dualBarW - (dualGap * 0.5f);
                float rightStackX = slotCenterX + (dualGap * 0.5f);
                AppendStackedColumnForAxis(theme, plot, i, leftStackX, dualBarW, MacChartAxisSide.Primary, _cachedScale);
                AppendStackedColumnForAxis(theme, plot, i, rightStackX, dualBarW, MacChartAxisSide.Secondary, _cachedSecondaryScale);
            }
            else if (hasSecondary)
            {
                AppendStackedColumnForAxis(theme, plot, i, slotCenterX - (singleBarW * 0.5f), singleBarW, MacChartAxisSide.Secondary, _cachedSecondaryScale);
            }
            else
            {
                AppendStackedColumnForAxis(theme, plot, i, slotCenterX - (singleBarW * 0.5f), singleBarW, MacChartAxisSide.Primary, _cachedScale);
            }
        }
    }

    private void AppendStackedColumnForAxis(
        MacTheme theme,
        MacRect plot,
        int categoryIndex,
        float barX,
        float barW,
        MacChartAxisSide axisSide,
        MacChartScaleMath.NiceAxisScale scale)
    {
        if (_zoomX > 1.0001f && (barX + barW < plot.Left || barX > plot.Right))
            return;

        int topPosSeries = -1;
        int bottomNegSeries = -1;
        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || !SeriesMatchesAxis(series, axisSide) || categoryIndex >= series.Points.Count)
                continue;

            double val = series.Points[categoryIndex].Value;
            if (!IsFinite(val))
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
            if (!series.IsVisible || !SeriesMatchesAxis(series, axisSide) || categoryIndex >= series.Points.Count)
                continue;

            MacChartPoint pt = series.Points[categoryIndex];
            if (!IsFinite(pt.Value) || Math.Abs(pt.Value) <= 1e-12)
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
                (float)MacChartScaleMath.MapValueToCoordinate(v0, scale.Min, scale.Max, plot.Bottom, plot.Top),
                plot.Top,
                plot.Bottom);
            float y1 = MathHelper.Clamp(
                (float)MacChartScaleMath.MapValueToCoordinate(v1, scale.Min, scale.Max, plot.Bottom, plot.Top),
                plot.Top,
                plot.Bottom);

            if (!IsFiniteFloat(y0) || !IsFiniteFloat(y1))
                continue;

            float topY = Math.Min(y0, y1);
            float h = Math.Max(0f, Math.Abs(y1 - y0));
            if (h < 0.25f)
                continue;

            MacColor color = pt.Color ?? ResolveSeriesColor(theme, series, s);
            MacRect segRect = new(barX, topY, barW, h);
            _barHitRects.Add(new BarHitItem(
                segRect,
                s,
                categoryIndex,
                color,
                isNeg,
                RoundTop: !isNeg && s == topPosSeries,
                RoundBottom: isNeg && s == bottomNegSeries));
        }
    }

    private void ComputeHorizontalBarGeometry(MacTheme theme, MacRect inner, float regionTop, float regionBottom)
    {
        int maxPoints = 0;
        var visibleIndices = new List<int>();
        for (int s = 0; s < _series.Count; s++)
        {
            if (_series[s].IsVisible && _series[s].Points.Count > 0)
            {
                visibleIndices.Add(s);
                if (_series[s].Points.Count > maxPoints)
                    maxPoints = _series[s].Points.Count;
            }
        }

        _cachedCategoryCount = maxPoints;
        MacTextStyle catStyle = CreateAxisLabelStyle(theme, MacTextAlignment.End);
        float widestCat = 0f;
        for (int i = 0; i < maxPoints; i++)
        {
            string lbl = ResolveCategoryLabel(i);
            _cachedCategoryLabels.Add(lbl);
            float w = MacTextMetrics.MeasureSingleLineWidth(lbl, catStyle);
            if (w > widestCat)
                widestCat = w;
        }

        float leftCatW = maxPoints > 0
            ? MathHelper.Clamp(widestCat + 12f, 36f, Math.Min(132f, inner.Width * 0.34f))
            : 0f;
        _cachedHorizontalCategoryWidth = leftCatW;

        float plotLeft = inner.Left + leftCatW;
        float plotTop = regionTop + 6f;
        float plotW = Math.Max(16f, inner.Width - leftCatW - 10f);
        float plotH = Math.Max(16f, (regionBottom - plotTop) - XAxisHeight);
        _cachedPlotRect = new MacRect(plotLeft, plotTop, plotW, plotH);

        // Compute horizontal value domain across all visible series finite points
        bool any = false;
        double dataMin = double.MaxValue;
        double dataMax = double.MinValue;
        for (int v = 0; v < visibleIndices.Count; v++)
        {
            MacChartSeries series = _series[visibleIndices[v]];
            for (int p = 0; p < series.Points.Count; p++)
            {
                double val = series.Points[p].Value;
                if (!IsFinite(val))
                    continue;
                any = true;
                if (val < dataMin) dataMin = val;
                if (val > dataMax) dataMax = val;
            }
        }

        _cachedHasRenderableData = any;
        if (!any || maxPoints <= 0)
            return;

        int targetXTicks = MathHelper.Clamp((int)Math.Floor(plotW / 68f), 4, 7);
        _cachedScale = MacChartScaleMath.ComputeNiceScale(dataMin, dataMax, targetXTicks, includeZero: true);
        ApplyNumericXZoom(_cachedScale, targetXTicks);

        float slotH = plotH / maxPoints;
        int seriesCount = visibleIndices.Count;
        float maxGroupH = Math.Min(slotH * 0.72f, (seriesCount * 28f) + ((seriesCount - 1) * 3f));
        float barGap = seriesCount > 1 ? Math.Min(3f, maxGroupH * 0.10f) : 0f;
        float barH = Math.Max(3f, (maxGroupH - (barGap * (seriesCount - 1))) / seriesCount);
        float actualGroupH = (barH * seriesCount) + (barGap * (seriesCount - 1));

        float baselineX = MathHelper.Clamp(
            (float)MacChartScaleMath.MapValueToCoordinate(0d, _cachedVisibleXMin, _cachedVisibleXMax, plotLeft, plotLeft + plotW),
            plotLeft,
            plotLeft + plotW);

        for (int i = 0; i < maxPoints; i++)
        {
            float slotCenterY = plotTop + (i * slotH) + (slotH * 0.5f);
            _categoryYs.Add(slotCenterY);
            float groupStartY = slotCenterY - (actualGroupH * 0.5f);

            for (int v = 0; v < seriesCount; v++)
            {
                int s = visibleIndices[v];
                MacChartSeries series = _series[s];
                if (i >= series.Points.Count)
                    continue;

                MacChartPoint pt = series.Points[i];
                if (!IsFinite(pt.Value))
                    continue;

                float valX = (float)MacChartScaleMath.MapValueToCoordinate(
                    pt.Value,
                    _cachedVisibleXMin,
                    _cachedVisibleXMax,
                    plotLeft,
                    plotLeft + plotW);
                if (!IsFiniteFloat(valX))
                    continue;

                if (_zoomX <= 1.0001f)
                    valX = MathHelper.Clamp(valX, plotLeft, plotLeft + plotW);

                bool isNeg = pt.Value < 0d;
                float leftX = isNeg ? valX : baselineX;
                float rightX = isNeg ? baselineX : valX;
                float w = Math.Max(0f, rightX - leftX);

                if (_zoomX > 1.0001f && (rightX < plotLeft || leftX > plotLeft + plotW))
                    continue;

                MacRect barRect = new(leftX, groupStartY + (v * (barH + barGap)), w, barH);
                MacColor color = pt.Color ?? ResolveSeriesColor(theme, series, s);
                _barHitRects.Add(new BarHitItem(barRect, s, i, color, isNeg, RoundTop: !isNeg, RoundBottom: isNeg));
            }
        }
    }

    private void ComputeScatterOrBubbleGeometry(MacTheme theme, MacRect inner, float regionTop, float regionBottom)
    {
        bool isBubble = _chartType == MacChartType.Bubble;
        _hasSecondaryYAxis = IsSecondaryYAxisActive();

        bool anyPoint = false;
        bool anyPrimaryY = false;
        bool anySecondaryY = false;

        double xMin = double.MaxValue;
        double xMax = double.MinValue;
        double primYMin = double.MaxValue;
        double primYMax = double.MinValue;
        double secYMin = double.MaxValue;
        double secYMax = double.MinValue;
        double sizeMin = double.MaxValue;
        double sizeMax = double.MinValue;
        int totalPoints = 0;

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || series.Points.Count == 0)
                continue;

            bool isSecondary = _hasSecondaryYAxis && series.AxisSide == MacChartAxisSide.Secondary;

            for (int p = 0; p < series.Points.Count; p++)
            {
                double x = ResolvePointX(series, p);
                double y = series.Points[p].Value;
                if (!IsFinite(x) || !IsFinite(y))
                    continue;

                if (isBubble)
                {
                    double sz = ResolveBubbleSize(series, p);
                    if (!IsFinite(sz) || sz < 0d)
                        continue;

                    if (sz < sizeMin) sizeMin = sz;
                    if (sz > sizeMax) sizeMax = sz;
                }

                anyPoint = true;
                totalPoints++;
                if (x < xMin) xMin = x;
                if (x > xMax) xMax = x;

                if (isSecondary)
                {
                    anySecondaryY = true;
                    if (y < secYMin) secYMin = y;
                    if (y > secYMax) secYMax = y;
                }
                else
                {
                    anyPrimaryY = true;
                    if (y < primYMin) primYMin = y;
                    if (y > primYMax) primYMax = y;
                }
            }
        }

        _cachedHasRenderableData = anyPoint;

        float approxPlotH = Math.Max(40f, regionBottom - regionTop - XAxisHeight - 8f);
        int targetYTicks = MathHelper.Clamp((int)Math.Floor(approxPlotH / 30f), 4, 6);

        if (!anyPrimaryY)
        {
            primYMin = 0d;
            primYMax = 100d;
        }

        _cachedScale = MacChartScaleMath.ComputeNiceScale(primYMin, primYMax, targetYTicks, includeZero: false);
        _cachedSecondaryScale = _hasSecondaryYAxis
            ? (anySecondaryY
                ? MacChartScaleMath.ComputeNiceScale(secYMin, secYMax, targetYTicks, includeZero: false)
                : _cachedScale)
            : _cachedScale;

        ComputeDualYPlotRect(theme, inner, regionTop, regionBottom);

        if (!anyPoint)
            return;

        int targetXTicks = MathHelper.Clamp((int)Math.Floor(_cachedPlotRect.Width / 64f), 4, 8);
        MacChartScaleMath.NiceAxisScale baseXScale = MacChartScaleMath.ComputeNiceScale(xMin, xMax, targetXTicks, includeZero: false);
        ApplyNumericXZoom(baseXScale, targetXTicks);

        float minBubbleR = MathHelper.Clamp(Math.Min(_cachedPlotRect.Width, _cachedPlotRect.Height) * 0.026f, 5.5f, 8.5f);
        float maxBubbleR = MathHelper.Clamp(Math.Min(_cachedPlotRect.Width, _cachedPlotRect.Height) * 0.135f, 15f, 34f);
        float scatterR = totalPoints > 60 ? 3.5f : 4.2f;
        double sizeSpan = sizeMax - sizeMin;

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || series.Points.Count == 0)
                continue;

            MacChartScaleMath.NiceAxisScale yScale = GetScaleForSeries(series);
            MacColor seriesColor = ResolveSeriesColor(theme, series, s);

            for (int p = 0; p < series.Points.Count; p++)
            {
                double xVal = ResolvePointX(series, p);
                double yVal = series.Points[p].Value;
                if (!IsFinite(xVal) || !IsFinite(yVal))
                    continue;

                double bubbleSize = 0d;
                float radius = scatterR;
                if (isBubble)
                {
                    bubbleSize = ResolveBubbleSize(series, p);
                    if (!IsFinite(bubbleSize) || bubbleSize < 0d)
                        continue;

                    double norm = sizeSpan > 1e-12
                        ? MathHelper.Clamp((bubbleSize - sizeMin) / sizeSpan, 0d, 1d)
                        : 0.5d;
                    radius = minBubbleR + (float)(Math.Sqrt(norm) * (maxBubbleR - minBubbleR));
                }

                float sx = (float)MacChartScaleMath.MapValueToCoordinate(
                    xVal,
                    _cachedVisibleXMin,
                    _cachedVisibleXMax,
                    _cachedPlotRect.Left,
                    _cachedPlotRect.Right);
                float sy = (float)MacChartScaleMath.MapValueToCoordinate(
                    yVal,
                    yScale.Min,
                    yScale.Max,
                    _cachedPlotRect.Bottom,
                    _cachedPlotRect.Top);

                if (!IsFiniteFloat(sx) || !IsFiniteFloat(sy))
                    continue;

                if (_zoomX > 1.0001f && (sx + radius < _cachedPlotRect.Left || sx - radius > _cachedPlotRect.Right))
                    continue;

                MacChartPoint pt = series.Points[p];
                MacColor ptColor = pt.Color ?? seriesColor;
                _scatterHitItems.Add(new ScatterHitItem(
                    new MacPoint(sx, sy),
                    radius,
                    s,
                    p,
                    xVal,
                    yVal,
                    bubbleSize,
                    ptColor,
                    pt.Label));
            }
        }

        // Draw largest bubbles first so smaller bubbles stay readable and easy to hit-test on top
        if (isBubble && _scatterHitItems.Count > 1)
        {
            _scatterHitItems.Sort(static (a, b) => b.Radius.CompareTo(a.Radius));
        }
    }

    private void ComputeGaugeGeometry(MacTheme theme, MacRect area)
    {
        if (!TryResolveGaugeValue(out double effectiveValue, out string? fallbackLabel, out MacColor? explicitColor))
        {
            _cachedGauge = default;
            _cachedHasRenderableData = false;
            return;
        }

        double min = IsFinite(_gaugeMin) ? _gaugeMin : 0d;
        double max = IsFinite(_gaugeMax) ? _gaugeMax : 100d;
        if (max < min)
        {
            double tmp = min;
            min = max;
            max = tmp;
        }

        double span = max - min;
        if (span <= 1e-12)
        {
            max = min + 100d;
            span = 100d;
        }

        double progress = MathHelper.Clamp((effectiveValue - min) / span, 0d, 1d);
        bool hasTarget = _gaugeTarget.HasValue && IsFinite(_gaugeTarget.Value);
        double targetVal = hasTarget ? _gaugeTarget!.Value : 0d;
        double normTarget = hasTarget ? MathHelper.Clamp((targetVal - min) / span, 0d, 1d) : 0d;

        float maxRByW = (area.Width - 16f) * 0.5f;
        float maxRByH = (area.Height - 16f) / 1.62f;
        float outerR = Math.Max(14f, Math.Min(maxRByW, maxRByH));
        float thickness = MathHelper.Clamp(outerR * 0.18f, 7f, 20f);
        float arcR = Math.Max(6f, outerR - (thickness * 0.5f));
        MacPoint center = new(area.CenterX, area.CenterY + (outerR * 0.14f));
        MacColor accent = explicitColor ?? theme.AccentColor;

        _cachedHasRenderableData = true;
        _cachedGauge = new CachedGaugeLayout(
            HasValue: true,
            Center: center,
            OuterRadius: outerR,
            ArcRadius: arcR,
            Thickness: thickness,
            Min: min,
            Max: max,
            EffectiveValue: effectiveValue,
            NormalizedProgress: progress,
            HasTarget: hasTarget,
            TargetValue: targetVal,
            NormalizedTarget: normTarget,
            AccentColor: accent,
            FallbackLabel: fallbackLabel);
    }

    private void ComputeSparklineGeometry(MacTheme theme)
    {
        float padL = Math.Min(Padding.Left, Math.Max(2f, Bounds.Width * 0.06f));
        float padR = Math.Min(Math.Max(Padding.Right, 5f), Math.Max(4f, Bounds.Width * 0.10f));
        float padT = Math.Min(Padding.Top, Math.Max(2f, Bounds.Height * 0.10f));
        float padB = Math.Min(Padding.Bottom, Math.Max(2f, Bounds.Height * 0.10f));

        float plotW = Math.Max(4f, Bounds.Width - padL - padR);
        float plotH = Math.Max(4f, Bounds.Height - padT - padB);
        _cachedPlotRect = new MacRect(Bounds.Left + padL, Bounds.Top + padT, plotW, plotH);

        int maxPoints = 0;
        bool anyFinite = false;
        double dataMin = double.MaxValue;
        double dataMax = double.MinValue;

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || series.Points.Count == 0)
                continue;

            if (series.Points.Count > maxPoints)
                maxPoints = series.Points.Count;

            for (int p = 0; p < series.Points.Count; p++)
            {
                double v = series.Points[p].Value;
                if (!IsFinite(v))
                    continue;

                anyFinite = true;
                if (v < dataMin) dataMin = v;
                if (v > dataMax) dataMax = v;
            }
        }

        _cachedCategoryCount = maxPoints;
        _cachedHasRenderableData = anyFinite;
        if (!anyFinite || maxPoints <= 0)
            return;

        double span = dataMax - dataMin;
        if (!IsFinite(span) || span <= 1e-12)
        {
            double pad = Math.Max(Math.Abs(dataMin) * 0.1d, 1d);
            dataMin -= pad;
            dataMax += pad;
        }
        else
        {
            double pad = span * 0.10d;
            dataMin -= pad;
            dataMax += pad;
        }

        _cachedScale = new MacChartScaleMath.NiceAxisScale(dataMin, dataMax, Math.Max(1e-6, dataMax - dataMin), Array.Empty<double>());

        float startX = _cachedPlotRect.Left + 1.5f;
        float usableW = Math.Max(0f, _cachedPlotRect.Width - 4.5f);
        for (int i = 0; i < maxPoints; i++)
        {
            float x = maxPoints == 1
                ? _cachedPlotRect.CenterX
                : (startX + (usableW * i / (maxPoints - 1)));
            _categoryXs.Add(x);
        }

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || series.Points.Count == 0)
                continue;

            MacColor color = ResolveSeriesColor(theme, series, s);
            BuildAndCacheFiniteSegments(series, s, color, _cachedScale, _cachedPlotRect, _cachedPlotRect.Bottom, recordHitItems: true);
        }
    }

    private void BuildAndCacheFiniteSegments(
        MacChartSeries series,
        int seriesIndex,
        MacColor seriesColor,
        MacChartScaleMath.NiceAxisScale scale,
        MacRect plot,
        float baselineY,
        bool recordHitItems)
    {
        var segments = new List<List<ScreenSeriesPoint>>();
        List<ScreenSeriesPoint>? current = null;
        ScreenSeriesPoint? terminalPoint = null;
        int totalPoints = 0;

        int limit = Math.Min(series.Points.Count, _categoryXs.Count);
        for (int p = 0; p < limit; p++)
        {
            MacChartPoint datum = series.Points[p];
            if (!IsFinite(datum.Value))
            {
                if (current != null && current.Count > 0)
                {
                    segments.Add(current);
                    current = null;
                }
                continue;
            }

            float x = _categoryXs[p];
            float y = (float)MacChartScaleMath.MapValueToCoordinate(
                datum.Value,
                scale.Min,
                scale.Max,
                plot.Bottom,
                plot.Top);

            if (!IsFiniteFloat(x) || !IsFiniteFloat(y))
            {
                if (current != null && current.Count > 0)
                {
                    segments.Add(current);
                    current = null;
                }
                continue;
            }

            var screenPt = new ScreenSeriesPoint(new MacPoint(x, y), p, datum.Color);
            current ??= new List<ScreenSeriesPoint>();
            current.Add(screenPt);
            terminalPoint = screenPt;
            totalPoints++;

            if (recordHitItems)
            {
                _pointHitItems.Add(new PointHitItem(screenPt.Position, seriesIndex, p));
            }
        }

        if (current != null && current.Count > 0)
        {
            segments.Add(current);
        }

        if (segments.Count > 0)
        {
            _cachedSeriesSegments.Add(new CachedSeriesSegments(
                seriesIndex,
                seriesColor,
                baselineY,
                totalPoints,
                terminalPoint,
                segments));
        }
    }

    private void ApplyNumericXZoom(MacChartScaleMath.NiceAxisScale baseXScale, int targetXTicks)
    {
        double fullSpan = baseXScale.Max - baseXScale.Min;
        if (_zoomX > 1.0001f && IsFinite(fullSpan) && fullSpan > 1e-12)
        {
            double visSpan = fullSpan / _zoomX;
            double maxPan = Math.Max(0d, fullSpan - visSpan);
            _cachedVisibleXMin = baseXScale.Min + (maxPan * _panOffsetX);
            _cachedVisibleXMax = _cachedVisibleXMin + visSpan;
            _cachedXScale = MacChartScaleMath.ComputeNiceScale(
                _cachedVisibleXMin,
                _cachedVisibleXMax,
                targetXTicks,
                includeZero: false);
        }
        else
        {
            _cachedVisibleXMin = baseXScale.Min;
            _cachedVisibleXMax = baseXScale.Max;
            _cachedXScale = baseXScale;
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
                    if (!IsFinite(pt.Value) || pt.Value <= 0d)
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
                    if (IsFinite(v) && v > 0d)
                        sum += v;
                }

                if (!IsFinite(sum) || sum <= 0d)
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

        _cachedPieTotal = IsFinite(total) ? total : 0d;
        _cachedHasRenderableData = _cachedPieTotal > 0d;
        if (_cachedPieTotal <= 0d)
            return;

        double currentAngle = -HalfPi; // 12 o'clock Apple Watch / Health start
        double currentOffset = 0d;
        for (int i = 0; i < rawSlices.Count; i++)
        {
            var entry = rawSlices[i];
            double sweep = (entry.Value / _cachedPieTotal) * TwoPi;
            if (!IsFinite(sweep) || sweep <= 0d)
                continue;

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

    private bool ComputeCartesianDomainForAxis(
        MacChartAxisSide axisSide,
        out double dataMin,
        out double dataMax,
        out bool includeZero)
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
                    if (!series.IsVisible || !SeriesMatchesAxis(series, axisSide) || i >= series.Points.Count)
                        continue;

                    double v = series.Points[i].Value;
                    if (!IsFinite(v))
                        continue;

                    catHasData = true;
                    if (v >= 0d)
                        posSum += v;
                    else
                        negSum += v;
                }

                if (catHasData && IsFinite(posSum) && IsFinite(negSum))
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

            return any;
        }

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible || !SeriesMatchesAxis(series, axisSide))
                continue;

            for (int p = 0; p < series.Points.Count; p++)
            {
                double v = series.Points[p].Value;
                if (!IsFinite(v))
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
            return false;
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

        return true;
    }

    private List<LegendDescriptor> BuildLegendDescriptors(MacTheme theme)
    {
        var result = new List<LegendDescriptor>();

        if (IsGaugeChart() || IsSparklineChart())
            return result;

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

        if (IsGaugeChart())
        {
            if (!_cachedGauge.HasValue || _cachedGauge.ArcRadius <= 0f)
                return false;

            float dx = pos.X - _cachedGauge.Center.X;
            float dy = pos.Y - _cachedGauge.Center.Y;
            float dist = (float)Math.Sqrt((dx * dx) + (dy * dy));
            if (dist <= _cachedGauge.OuterRadius + 6f)
            {
                seriesIndex = 0;
                pointIndex = 0;
                return true;
            }

            return false;
        }

        if (_cachedPlotRect.IsEmpty || !_cachedHasRenderableData)
            return false;

        MacRect hitZone = _cachedPlotRect.Inflate(8f, 6f);
        if (!hitZone.Contains(pos))
            return false;

        if (IsScatterOrBubbleChart())
        {
            if (_scatterHitItems.Count == 0)
                return false;

            bool isBubble = _chartType == MacChartType.Bubble;
            if (isBubble)
            {
                // Iterate front-to-back (smallest bubbles are at the end of _scatterHitItems)
                for (int i = _scatterHitItems.Count - 1; i >= 0; i--)
                {
                    ScatterHitItem item = _scatterHitItems[i];
                    float dx = pos.X - item.Position.X;
                    float dy = pos.Y - item.Position.Y;
                    float distSq = (dx * dx) + (dy * dy);
                    float threshold = Math.Max(item.Radius + 3f, 10f);
                    if (distSq <= threshold * threshold)
                    {
                        seriesIndex = item.SeriesIndex;
                        pointIndex = item.PointIndex;
                        return true;
                    }
                }

                return false;
            }

            float bestDistSq = float.MaxValue;
            int bestIdx = -1;
            const float scatterMaxRadius = 18f;
            float maxDistSq = scatterMaxRadius * scatterMaxRadius;

            for (int i = 0; i < _scatterHitItems.Count; i++)
            {
                ScatterHitItem item = _scatterHitItems[i];
                float dx = pos.X - item.Position.X;
                float dy = pos.Y - item.Position.Y;
                float dSq = (dx * dx) + (dy * dy);
                if (dSq <= maxDistSq && dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                seriesIndex = _scatterHitItems[bestIdx].SeriesIndex;
                pointIndex = _scatterHitItems[bestIdx].PointIndex;
                return true;
            }

            return false;
        }

        if (_cachedCategoryCount <= 0)
            return false;

        if (IsHorizontalBarChart())
        {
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

            float slotH = _cachedPlotRect.Height / _cachedCategoryCount;
            int rowIdx = MathHelper.Clamp((int)Math.Floor((pos.Y - _cachedPlotRect.Top) / slotH), 0, _cachedCategoryCount - 1);
            float bestDist = float.MaxValue;
            int bestSeries = -1;

            for (int i = 0; i < _barHitRects.Count; i++)
            {
                BarHitItem bar = _barHitRects[i];
                if (bar.PointIndex != rowIdx)
                    continue;

                float dy = Math.Abs(pos.Y - bar.Rect.CenterY);
                if (dy < bestDist)
                {
                    bestDist = dy;
                    bestSeries = bar.SeriesIndex;
                }
            }

            if (bestSeries >= 0)
            {
                seriesIndex = bestSeries;
                pointIndex = rowIdx;
                return true;
            }

            return false;
        }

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
            float virtualW = _cachedVirtualPlotWidth > 0f ? _cachedVirtualPlotWidth : _cachedPlotRect.Width;
            float virtualLeft = _cachedVirtualPlotWidth > 0f ? _cachedVirtualPlotLeft : _cachedPlotRect.Left;
            float slotW = virtualW / _cachedCategoryCount;
            int catIdx = MathHelper.Clamp((int)Math.Floor((pos.X - virtualLeft) / slotW), 0, _cachedCategoryCount - 1);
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

        // Line / Area / Sparkline: nearest visible category index in X, then nearest visible series in Y
        if (_categoryXs.Count == 0)
            return false;

        int nearestCat = -1;
        float minXDist = float.MaxValue;
        bool zoomed = _zoomX > 1.0001f && !IsSparklineChart();
        for (int i = 0; i < _categoryXs.Count; i++)
        {
            float cx = _categoryXs[i];
            if (zoomed && (cx < _cachedPlotRect.Left - 8f || cx > _cachedPlotRect.Right + 8f))
                continue;

            float d = Math.Abs(pos.X - cx);
            if (d < minXDist)
            {
                minXDist = d;
                nearestCat = i;
            }
        }

        if (nearestCat < 0)
            return false;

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
        if (IsGaugeChart() && _cachedGauge.HasValue)
        {
            string label = !string.IsNullOrWhiteSpace(_gaugeUnit)
                ? _gaugeUnit!
                : (_cachedGauge.FallbackLabel ?? _title ?? "Gauge");
            return new MacChartPoint(label, _cachedGauge.EffectiveValue, _cachedGauge.AccentColor);
        }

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

    private void SetZoomAndPan(float zoomX, float panOffsetX)
    {
        float clampedZoom = !IsFiniteFloat(zoomX)
            ? 1f
            : MathHelper.Clamp(zoomX, MinZoomX, MaxZoomX);
        float clampedPan = !IsFiniteFloat(panOffsetX)
            ? 0f
            : MathHelper.Clamp(panOffsetX, 0f, 1f);

        if (MathHelper.Approximately(_zoomX, clampedZoom) &&
            MathHelper.Approximately(_panOffsetX, clampedPan))
        {
            return;
        }

        _zoomX = clampedZoom;
        _panOffsetX = clampedPan;
        MarkGeometryDirty();
        ZoomPanChanged?.Invoke(_zoomX, _panOffsetX);
        InvalidateVisual();
    }

    private static float ComputeAnchoredPanOffset(float oldZoom, float oldPan, float newZoom, float anchorFraction)
    {
        if (newZoom <= 1.0001f)
            return 0f;

        double u = MathHelper.Clamp(anchorFraction, 0f, 1f);
        double oldStart = oldZoom > 1.0001f ? oldPan * (1d - (1d / oldZoom)) : 0d;
        double dataU = oldStart + (u / Math.Max(1d, oldZoom));
        double newStart = dataU - (u / newZoom);
        double denom = 1d - (1d / newZoom);
        if (denom <= 1e-6)
            return 0f;

        return (float)MathHelper.Clamp(newStart / denom, 0d, 1d);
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

    private static MacVectorPath BuildCurvePath(IReadOnlyList<ScreenSeriesPoint> points, bool smooth, float minY, float maxY)
    {
        var path = new MacVectorPath();
        if (points.Count == 0)
            return path;

        path.MoveTo(points[0].Position.X, points[0].Position.Y);
        AppendCurveSegments(path, points, smooth, minY, maxY);
        return path;
    }

    private static MacVectorPath BuildAreaFillPath(
        IReadOnlyList<ScreenSeriesPoint> points,
        bool smooth,
        float baselineY,
        float minY,
        float maxY)
    {
        var path = new MacVectorPath();
        if (points.Count < 2)
            return path;

        path.MoveTo(points[0].Position.X, baselineY);
        path.LineTo(points[0].Position.X, points[0].Position.Y);
        AppendCurveSegments(path, points, smooth, minY, maxY);
        path.LineTo(points[points.Count - 1].Position.X, baselineY);
        path.Close();
        return path;
    }

    private static void AppendCurveSegments(
        MacVectorPath path,
        IReadOnlyList<ScreenSeriesPoint> points,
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
                path.LineTo(points[i].Position.X, points[i].Position.Y);
            }

            return;
        }

        // Uniform Catmull-Rom spline converted exactly to cubic Bezier segments
        for (int i = 0; i < points.Count - 1; i++)
        {
            MacPoint p0 = i > 0 ? points[i - 1].Position : points[i].Position;
            MacPoint p1 = points[i].Position;
            MacPoint p2 = points[i + 1].Position;
            MacPoint p3 = i + 2 < points.Count ? points[i + 2].Position : p2;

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
        if (Math.Abs(sweepAngle) <= 1e-6 || radius <= 0.1f || !IsFinite(startAngle) || !IsFinite(sweepAngle))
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
        if (!IsFiniteFloat(x1) || !IsFiniteFloat(x2) || !IsFiniteFloat(y) || x2 <= x1)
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
        if (!IsFiniteFloat(x) || !IsFiniteFloat(y1) || !IsFiniteFloat(y2) || y2 <= y1)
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
    // Mode Predicates, Palette, Formatting & Typography Helpers
    // -------------------------------------------------------------------------

    private bool IsPieChart() => _chartType == MacChartType.Pie || _chartType == MacChartType.Donut;
    private bool IsGaugeChart() => _chartType == MacChartType.Gauge;
    private bool IsSparklineChart() => _chartType == MacChartType.Sparkline;
    private bool IsScatterOrBubbleChart() => _chartType == MacChartType.Scatter || _chartType == MacChartType.Bubble;
    private bool IsHorizontalBarChart() => _chartType == MacChartType.HorizontalBar;

    private bool SupportsDualYAxis() =>
        _chartType == MacChartType.Line ||
        _chartType == MacChartType.Area ||
        _chartType == MacChartType.Bar ||
        _chartType == MacChartType.StackedBar ||
        _chartType == MacChartType.Scatter ||
        _chartType == MacChartType.Bubble;

    private bool SupportsZoomAndPan() =>
        _chartType == MacChartType.Line ||
        _chartType == MacChartType.Area ||
        _chartType == MacChartType.Bar ||
        _chartType == MacChartType.StackedBar ||
        _chartType == MacChartType.Scatter ||
        _chartType == MacChartType.Bubble ||
        _chartType == MacChartType.HorizontalBar;

    private bool IsSecondaryYAxisActive()
    {
        if (!SupportsDualYAxis())
            return false;

        if (_showSecondaryYAxis)
            return true;

        for (int s = 0; s < _series.Count; s++)
        {
            if (_series[s].IsVisible && _series[s].AxisSide == MacChartAxisSide.Secondary)
                return true;
        }

        return false;
    }

    private bool SeriesMatchesAxis(MacChartSeries series, MacChartAxisSide axisSide)
    {
        if (!_hasSecondaryYAxis)
            return axisSide == MacChartAxisSide.Primary;

        return series.AxisSide == axisSide;
    }

    private MacChartScaleMath.NiceAxisScale GetScaleForSeries(MacChartSeries series) =>
        _hasSecondaryYAxis && series.AxisSide == MacChartAxisSide.Secondary
            ? _cachedSecondaryScale
            : _cachedScale;

    private bool TryResolveGaugeValue(out double value, out string? fallbackLabel, out MacColor? explicitColor)
    {
        fallbackLabel = null;
        explicitColor = null;

        if (_gaugeValue.HasValue && IsFinite(_gaugeValue.Value))
        {
            value = _gaugeValue.Value;
            for (int s = 0; s < _series.Count; s++)
            {
                if (_series[s].IsVisible)
                {
                    explicitColor = _series[s].Color;
                    if (!string.IsNullOrWhiteSpace(_series[s].Name))
                        fallbackLabel = _series[s].Name;
                    break;
                }
            }
            return true;
        }

        for (int s = 0; s < _series.Count; s++)
        {
            MacChartSeries series = _series[s];
            if (!series.IsVisible)
                continue;

            for (int p = 0; p < series.Points.Count; p++)
            {
                MacChartPoint pt = series.Points[p];
                if (IsFinite(pt.Value))
                {
                    value = pt.Value;
                    fallbackLabel = !string.IsNullOrWhiteSpace(pt.Label) ? pt.Label : series.Name;
                    explicitColor = pt.Color ?? series.Color;
                    return true;
                }
            }
        }

        value = 0d;
        return false;
    }

    private static double ResolvePointX(MacChartSeries series, int pointIndex)
    {
        if (series.XValues != null && pointIndex < series.XValues.Count)
            return series.XValues[pointIndex];

        return pointIndex;
    }

    private static double ResolveBubbleSize(MacChartSeries series, int pointIndex)
    {
        if (series.BubbleSizes != null && pointIndex < series.BubbleSizes.Count)
            return series.BubbleSizes[pointIndex];

        double val = series.Points[pointIndex].Value;
        return IsFinite(val) ? Math.Abs(val) : double.NaN;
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
        if (!IsFinite(value))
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
        if (!IsFinite(value))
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
        _dataVersion++;
    }

    private static double NormalizeAnglePositive(double radians)
    {
        double normalized = radians % TwoPi;
        return normalized < 0d ? normalized + TwoPi : normalized;
    }

    private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

    private static bool IsFiniteFloat(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

    private static bool NullableDoubleEqual(double? a, double? b)
    {
        if (!a.HasValue && !b.HasValue)
            return true;
        if (!a.HasValue || !b.HasValue)
            return false;
        if (double.IsNaN(a.Value) && double.IsNaN(b.Value))
            return true;
        if (!IsFinite(a.Value) || !IsFinite(b.Value))
            return a.Value == b.Value;
        return MathHelper.Approximately(a.Value, b.Value);
    }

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

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Chart;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_title))
            return _title!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Chart";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        string chartTypeName = _chartType switch
        {
            MacChartType.Line => "Line",
            MacChartType.Area => "Area",
            MacChartType.Bar => "Bar",
            MacChartType.StackedBar => "StackedBar",
            MacChartType.Pie => "Pie",
            MacChartType.Donut => "Donut",
            MacChartType.Scatter => "Scatter",
            MacChartType.Bubble => "Bubble",
            MacChartType.HorizontalBar => "HorizontalBar",
            MacChartType.Gauge => "Gauge",
            MacChartType.Sparkline => "Sparkline",
            _ => "Chart"
        };

        return chartTypeName + ", " + _series.Count.ToString(CultureInfo.InvariantCulture) + " series";
    }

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

    private readonly record struct ScreenSeriesPoint(
        MacPoint Position,
        int PointIndex,
        MacColor? PointColor);

    private readonly record struct CachedSeriesSegments(
        int SeriesIndex,
        MacColor SeriesColor,
        float BaselineY,
        int TotalPointCount,
        ScreenSeriesPoint? TerminalPoint,
        List<List<ScreenSeriesPoint>> Segments);

    private readonly record struct ScatterHitItem(
        MacPoint Position,
        float Radius,
        int SeriesIndex,
        int PointIndex,
        double XValue,
        double YValue,
        double BubbleSize,
        MacColor Color,
        string Label);

    private readonly record struct CachedGaugeLayout(
        bool HasValue,
        MacPoint Center,
        float OuterRadius,
        float ArcRadius,
        float Thickness,
        double Min,
        double Max,
        double EffectiveValue,
        double NormalizedProgress,
        bool HasTarget,
        double TargetValue,
        double NormalizedTarget,
        MacColor AccentColor,
        string? FallbackLabel);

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

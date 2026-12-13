using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Supported native chart visualizations rendered by <see cref="MacChart"/>.
/// </summary>
public enum MacChartType
{
    Line = 0,
    Area = 1,
    Bar = 2,
    StackedBar = 3,
    Pie = 4,
    Donut = 5
}

/// <summary>
/// Represents a single labeled datum inside a <see cref="MacChartSeries"/>.
/// </summary>
/// <param name="Label">Category or slice label shown on the X-axis, legend, or hover tooltip.</param>
/// <param name="Value">Numeric value of the data point.</param>
/// <param name="Color">Optional per-point color override (especially useful for bar highlights and Pie/Donut slices).</param>
public sealed record MacChartPoint(string Label, double Value, MacColor? Color = null);

/// <summary>
/// Represents a named data series plotted by <see cref="MacChart"/>.
/// </summary>
public sealed class MacChartSeries
{
    private string _name = string.Empty;
    private IReadOnlyList<MacChartPoint> _points = Array.Empty<MacChartPoint>();
    private float _strokeWidth = 2.25f;

    /// <summary>
    /// Initializes an empty chart series for object-initializer usage.
    /// </summary>
    public MacChartSeries()
    {
    }

    /// <summary>
    /// Initializes a chart series with the specified name, points, and visual styling.
    /// </summary>
    public MacChartSeries(
        string name,
        IEnumerable<MacChartPoint> points,
        MacColor? color = null,
        bool smoothCurve = true,
        float strokeWidth = 2.25f)
    {
        Name = name;
        Points = points is null
            ? Array.Empty<MacChartPoint>()
            : points as IReadOnlyList<MacChartPoint> ?? new List<MacChartPoint>(points);
        Color = color;
        SmoothCurve = smoothCurve;
        StrokeWidth = strokeWidth;
    }

    /// <summary>
    /// Display name shown in the interactive legend and hover tooltip.
    /// </summary>
    public string Name
    {
        get => _name;
        set => _name = value ?? string.Empty;
    }

    /// <summary>
    /// Ordered collection of data points belonging to this series.
    /// </summary>
    public IReadOnlyList<MacChartPoint> Points
    {
        get => _points;
        set => _points = value ?? Array.Empty<MacChartPoint>();
    }

    /// <summary>
    /// Optional explicit series color. When <see langword="null"/>, <see cref="MacChart"/>
    /// automatically assigns a vibrant Apple HIG system palette color.
    /// </summary>
    public MacColor? Color { get; set; }

    /// <summary>
    /// Gets or sets whether this series is currently visible in the plot.
    /// Toggled dynamically when the user clicks the corresponding legend pill.
    /// </summary>
    public bool IsVisible { get; set; } = true;

    /// <summary>
    /// When <see langword="true"/>, Line and Area series are drawn using smooth cubic Bezier
    /// curves (Catmull-Rom to cubic Bezier conversion); otherwise straight line segments are drawn.
    /// </summary>
    public bool SmoothCurve { get; set; } = true;

    /// <summary>
    /// Stroke width in device-independent pixels (DIP) for Line and Area curves.
    /// </summary>
    public float StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                _strokeWidth = 2.25f;
                return;
            }

            _strokeWidth = MathHelper.Clamp(value, 0.5f, 16f);
        }
    }
}

/// <summary>
/// Axis scaling and coordinate mapping mathematics for <see cref="MacChart"/>,
/// implementing Paul Heckbert's "Nice Numbers for Graph Labels" algorithm.
/// </summary>
public static class MacChartScaleMath
{
    /// <summary>
    /// Immutable human-friendly axis scale produced by <see cref="ComputeNiceScale"/>.
    /// </summary>
    public readonly record struct NiceAxisScale(
        double Min,
        double Max,
        double Step,
        IReadOnlyList<double> Ticks);

    /// <summary>
    /// Computes clean, human-friendly axis bounds and tick intervals (e.g. 0, 20, 40, 60, 80, 100)
    /// using Heckbert's nice-numbers algorithm.
    /// </summary>
    /// <param name="dataMin">Minimum observed value in the dataset.</param>
    /// <param name="dataMax">Maximum observed value in the dataset.</param>
    /// <param name="targetTickCount">Approximate desired number of axis ticks (clamped to 2..20).</param>
    /// <param name="includeZero">When <see langword="true"/>, expands the domain to anchor at zero.</param>
    public static NiceAxisScale ComputeNiceScale(
        double dataMin,
        double dataMax,
        int targetTickCount = 5,
        bool includeZero = true)
    {
        int clampedTicks = MathHelper.Clamp(targetTickCount, 2, 20);

        bool minValid = IsFiniteDouble(dataMin);
        bool maxValid = IsFiniteDouble(dataMax);
        if (!minValid && !maxValid)
        {
            dataMin = 0d;
            dataMax = 100d;
        }
        else if (!minValid)
        {
            dataMin = dataMax;
        }
        else if (!maxValid)
        {
            dataMax = dataMin;
        }

        if (dataMin > dataMax)
        {
            double tmp = dataMin;
            dataMin = dataMax;
            dataMax = tmp;
        }

        if (includeZero)
        {
            if (dataMin > 0d)
                dataMin = 0d;
            if (dataMax < 0d)
                dataMax = 0d;
        }

        double rawRange = dataMax - dataMin;
        if (rawRange <= 1e-12)
        {
            if (Math.Abs(dataMin) <= 1e-12)
            {
                dataMin = 0d;
                dataMax = 100d;
            }
            else if (includeZero)
            {
                if (dataMin > 0d)
                {
                    dataMin = 0d;
                }
                else
                {
                    dataMax = 0d;
                }
            }
            else
            {
                double pad = Math.Max(Math.Abs(dataMin) * 0.1d, 1d);
                dataMin -= pad;
                dataMax += pad;
            }

            rawRange = dataMax - dataMin;
        }

        double niceRange = NiceNumber(rawRange, round: false);
        double step = NiceNumber(niceRange / (clampedTicks - 1), round: true);
        if (step <= 0d || !IsFiniteDouble(step))
        {
            step = 1d;
        }

        const double snapEpsilon = 1e-10;
        double niceMin = Math.Floor((dataMin / step) + snapEpsilon) * step;
        double niceMax = Math.Ceiling((dataMax / step) - snapEpsilon) * step;

        if (niceMin > dataMin + (step * 1e-9))
        {
            niceMin -= step;
        }

        if (niceMax < dataMax - (step * 1e-9))
        {
            niceMax += step;
        }

        if (niceMax <= niceMin)
        {
            niceMax = niceMin + step;
        }

        int decimals = ComputeRoundingDecimals(step);
        niceMin = CleanTickValue(niceMin, step, decimals);
        niceMax = CleanTickValue(niceMax, step, decimals);
        step = CleanTickValue(step, step, decimals);

        int count = (int)Math.Round((niceMax - niceMin) / step) + 1;
        count = MathHelper.Clamp(count, 2, 100);

        var ticks = new double[count];
        for (int i = 0; i < count; i++)
        {
            double tick = i == count - 1
                ? niceMax
                : CleanTickValue(niceMin + (i * step), step, decimals);
            ticks[i] = tick;
        }

        return new NiceAxisScale(niceMin, niceMax, step, ticks);
    }

    /// <summary>
    /// Maps a numeric data value linearly onto a vertical screen coordinate between
    /// <paramref name="plotBottom"/> (mapped to <paramref name="min"/>) and
    /// <paramref name="plotTop"/> (mapped to <paramref name="max"/>).
    /// </summary>
    public static double MapValueToCoordinate(
        double value,
        double min,
        double max,
        float plotBottom,
        float plotTop)
    {
        if (!IsFiniteDouble(value) || !IsFiniteDouble(min) || !IsFiniteDouble(max))
        {
            return plotBottom;
        }

        double span = max - min;
        if (Math.Abs(span) <= 1e-12)
        {
            return plotBottom;
        }

        double normalized = (value - min) / span;
        return plotBottom + ((plotTop - plotBottom) * normalized);
    }

    private static double NiceNumber(double range, bool round)
    {
        double absRange = Math.Abs(range);
        if (absRange <= 1e-15 || !IsFiniteDouble(absRange))
        {
            return 1d;
        }

        double exponent = Math.Floor(Math.Log10(absRange));
        double magnitude = Math.Pow(10d, exponent);
        double fraction = absRange / magnitude;
        double niceFraction;

        if (round)
        {
            if (fraction < 1.5d)
                niceFraction = 1d;
            else if (fraction < 3d)
                niceFraction = 2d;
            else if (fraction < 7d)
                niceFraction = 5d;
            else
                niceFraction = 10d;
        }
        else
        {
            if (fraction <= 1d)
                niceFraction = 1d;
            else if (fraction <= 2d)
                niceFraction = 2d;
            else if (fraction <= 5d)
                niceFraction = 5d;
            else
                niceFraction = 10d;
        }

        return niceFraction * magnitude;
    }

    private static int ComputeRoundingDecimals(double step)
    {
        if (step >= 1d)
        {
            double frac = Math.Abs(step - Math.Round(step));
            if (frac <= 1e-9)
                return 0;
        }

        int decimals = (int)Math.Ceiling(-Math.Log10(Math.Max(1e-12, Math.Abs(step)))) + 1;
        return MathHelper.Clamp(decimals, 0, 12);
    }

    private static double CleanTickValue(double value, double step, int decimals)
    {
        double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        if (Math.Abs(rounded) < Math.Abs(step) * 1e-9)
        {
            return 0d;
        }

        return rounded;
    }

    private static bool IsFiniteDouble(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value);
}

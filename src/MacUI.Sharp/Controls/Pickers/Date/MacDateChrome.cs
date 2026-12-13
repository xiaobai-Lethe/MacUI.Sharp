using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Shared internal date math, leap-year-safe calendar utilities, SF Symbols-inspired vector glyphs,
/// and macOS Sequoia / Liquid Glass chrome helpers for the Date &amp; Calendar picker family.
/// </summary>
internal static class MacDateChrome
{
    private const float IconViewBox = 24f;
    private const float Kappa = 0.55228475f;

    public static readonly string[] WeekdayShortLabels =
    {
        "Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"
    };

    public static readonly string[] MonthFullNames =
    {
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December"
    };

    public static readonly string[] MonthShortNames =
    {
        "Jan", "Feb", "Mar", "Apr", "May", "Jun",
        "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"
    };

    /// <summary>
    /// Returns the localized short weekday label for a 0-based day of week (<c>0 = Sunday .. 6 = Saturday</c>).
    /// </summary>
    public static string GetShortWeekdayLabel(int dayOfWeek) =>
        MacLocalization.Current.GetShortWeekdayName(dayOfWeek);

    /// <summary>
    /// Returns the localized full month name for a 1-based month (<c>1..12</c>).
    /// </summary>
    public static string GetMonthFullName(int month) =>
        MacLocalization.Current.GetMonthName(month);

    /// <summary>
    /// Returns the localized short month name for a 1-based month (<c>1..12</c>).
    /// </summary>
    public static string GetMonthShortName(int month) =>
        MacLocalization.Current.GetShortMonthName(month);

    /// <summary>
    /// Formats a localized month-and-year calendar header (e.g. <c>"June 2026"</c> or <c>"2026年6月"</c>).
    /// </summary>
    public static string FormatMonthYearHeader(DateTime month) =>
        MacLocalization.Current.FormatMonthYear(month.Year, month.Month);

    /// <summary>
    /// Formats a localized year calendar header (e.g. <c>"2026"</c> or <c>"2026年"</c>).
    /// </summary>
    public static string FormatYearHeader(int year) =>
        MacLocalization.Current.FormatYear(year);

    /// <summary>
    /// Returns the localized "Today" label.
    /// </summary>
    public static string GetTodayLabel() =>
        MacLocalization.Current.Get("common.today", "Today");

    /// <summary>
    /// Returns the localized "Clear" label.
    /// </summary>
    public static string GetClearLabel() =>
        MacLocalization.Current.Get("common.clear", "Clear");

    /// <summary>
    /// Strips time-of-day components while returning a normalized date-only <see cref="DateTime"/>.
    /// </summary>
    public static DateTime NormalizeDate(DateTime value) =>
        new DateTime(value.Year, value.Month, value.Day);

    /// <summary>
    /// Returns the first day of the month containing <paramref name="value"/>.
    /// </summary>
    public static DateTime FirstOfMonth(DateTime value) =>
        new DateTime(value.Year, value.Month, 1);

    /// <summary>
    /// Compares two nullable dates strictly by calendar year, month, and day.
    /// </summary>
    public static bool IsSameDay(DateTime? a, DateTime? b) =>
        a.HasValue &&
        b.HasValue &&
        a.Value.Year == b.Value.Year &&
        a.Value.Month == b.Value.Month &&
        a.Value.Day == b.Value.Day;

    /// <summary>
    /// Compares two dates strictly by calendar year and month.
    /// </summary>
    public static bool IsSameMonth(DateTime a, DateTime b) =>
        a.Year == b.Year && a.Month == b.Month;

    /// <summary>
    /// Adds <paramref name="months"/> while clamping day-of-month to the target month's actual length
    /// (e.g. Jan 31 -&gt; Feb 28/29) and clamping within valid <see cref="DateTime"/> year bounds [1..9999].
    /// </summary>
    public static DateTime SafeAddMonths(DateTime date, int months)
    {
        long zeroBased = ((long)(date.Year - 1) * 12L) + (date.Month - 1) + months;
        const long maxZeroBased = ((9999L - 1L) * 12L) + 11L;

        if (zeroBased < 0L)
            zeroBased = 0L;
        else if (zeroBased > maxZeroBased)
            zeroBased = maxZeroBased;

        int targetYear = (int)(zeroBased / 12L) + 1;
        int targetMonth = (int)(zeroBased % 12L) + 1;
        int targetDay = Math.Min(date.Day, DateTime.DaysInMonth(targetYear, targetMonth));
        return new DateTime(targetYear, targetMonth, targetDay);
    }

    /// <summary>
    /// Adds <paramref name="years"/> while clamping leap day (Feb 29 -&gt; Feb 28 in non-leap years)
    /// and clamping within valid <see cref="DateTime"/> year bounds [1..9999].
    /// </summary>
    public static DateTime SafeAddYears(DateTime date, int years)
    {
        long rawYear = (long)date.Year + years;
        int targetYear = rawYear < 1L ? 1 : (rawYear > 9999L ? 9999 : (int)rawYear);
        int targetDay = Math.Min(date.Day, DateTime.DaysInMonth(targetYear, date.Month));
        return new DateTime(targetYear, date.Month, targetDay);
    }

    /// <summary>
    /// Adds <paramref name="days"/> safely without throwing outside <see cref="DateTime.MinValue"/>..<see cref="DateTime.MaxValue"/>.
    /// </summary>
    public static DateTime SafeAddDays(DateTime date, int days)
    {
        DateTime normalized = NormalizeDate(date);
        long minTicks = DateTime.MinValue.Ticks;
        long maxTicks = new DateTime(9999, 12, 31).Ticks;
        long deltaTicks = days * TimeSpan.TicksPerDay;
        long targetTicks = normalized.Ticks + deltaTicks;

        if (targetTicks < minTicks)
            return DateTime.MinValue;
        if (targetTicks > maxTicks)
            return new DateTime(9999, 12, 31);

        return new DateTime(targetTicks);
    }

    /// <summary>
    /// Clamps <paramref name="date"/> cleanly into the optional [<paramref name="minDate"/>, <paramref name="maxDate"/>] window.
    /// </summary>
    public static DateTime ClampDate(DateTime date, DateTime? minDate, DateTime? maxDate)
    {
        DateTime normalized = NormalizeDate(date);
        DateTime? min = minDate.HasValue ? NormalizeDate(minDate.Value) : null;
        DateTime? max = maxDate.HasValue ? NormalizeDate(maxDate.Value) : null;

        if (min.HasValue && max.HasValue && min.Value > max.Value)
        {
            DateTime tmp = min.Value;
            min = max.Value;
            max = tmp;
        }

        if (min.HasValue && normalized < min.Value)
            normalized = min.Value;
        if (max.HasValue && normalized > max.Value)
            normalized = max.Value;

        return normalized;
    }

    /// <summary>
    /// Determines whether <paramref name="date"/> lies within [<paramref name="minDate"/>, <paramref name="maxDate"/>].
    /// </summary>
    public static bool IsWithinBounds(DateTime date, DateTime? minDate, DateTime? maxDate)
    {
        DateTime normalized = NormalizeDate(date);
        if (minDate.HasValue && normalized < NormalizeDate(minDate.Value))
            return false;
        if (maxDate.HasValue && normalized > NormalizeDate(maxDate.Value))
            return false;
        return true;
    }

    /// <summary>
    /// Formats <paramref name="date"/> safely using <paramref name="format"/> with fallback to ISO-8601.
    /// </summary>
    public static string FormatDateSafe(DateTime date, string? format)
    {
        string fmt = string.IsNullOrWhiteSpace(format) ? "yyyy-MM-dd" : format!;
        try
        {
            return date.ToString(fmt, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="element"/> is <paramref name="ancestor"/> or any descendant of it.
    /// </summary>
    public static bool IsDescendantOf(MacElement? element, MacElement? ancestor)
    {
        if (element == null || ancestor == null)
            return false;

        MacElement? cursor = element;
        while (cursor != null)
        {
            if (ReferenceEquals(cursor, ancestor))
                return true;
            cursor = cursor.Parent;
        }

        return false;
    }

    /// <summary>
    /// Draws a frosted macOS Sequoia / Liquid Glass floating calendar popup container shell
    /// with multi-layer ambient + elevation shadows, backdrop vibrancy, and specular top rim.
    /// </summary>
    public static void DrawPopupSurface(
        IMacCanvas canvas,
        MacRect bounds,
        MacTheme theme,
        Func<MacColor, MacColor> applyOpacity)
    {
        if (bounds.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 15f : 11f;
        MacCornerRadius corner = new(radius);

        MacBoxShadow contactShadow = new(
            0f,
            2f,
            6f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.38 : 0.10));

        canvas.DrawShadow(bounds, corner, theme.PopupShadow, squircle: true);
        canvas.DrawShadow(bounds, corner, contactShadow, squircle: true);
        canvas.DrawBackdropBlur(bounds, corner, theme.OverlayGlass, squircle: true);

        if (theme.IsDark)
        {
            canvas.DrawRoundRect(
                bounds.Inflate(0.5f, 0.5f),
                new MacCornerRadius(radius + 0.5f),
                fill: null,
                stroke: applyOpacity(MacColor.FromRgba(0, 0, 0, 0.44)),
                strokeWidth: 0.75f,
                squircle: true);
        }

        MacColor outerStroke = theme.IsDark
            ? theme.OverlayGlass.SpecularBorderColor
            : MacColor.FromRgba(0, 0, 0, 0.13);

        canvas.DrawRoundRect(
            bounds,
            corner,
            fill: null,
            stroke: applyOpacity(outerStroke),
            strokeWidth: 0.95f,
            squircle: true);

        if (theme.IsLiquidGlass)
        {
            MacRect inset = bounds.Deflate(0.85f);
            if (!inset.IsEmpty)
            {
                canvas.DrawRoundRect(
                    inset,
                    new MacCornerRadius(Math.Max(1f, radius - 0.85f)),
                    fill: null,
                    stroke: applyOpacity(theme.OverlayGlass.SpecularBorderColor),
                    strokeWidth: 0.75f,
                    squircle: true);
            }
        }

        if (theme.OverlayGlass.TopSpecularHighlight.HasValue && bounds.Width > radius * 2f)
        {
            float glintInset = Math.Min(radius, bounds.Width * 0.22f);
            canvas.DrawLine(
                new MacPoint(bounds.Left + glintInset, bounds.Top + 0.9f),
                new MacPoint(bounds.Right - glintInset, bounds.Top + 0.9f),
                applyOpacity(theme.OverlayGlass.TopSpecularHighlight.Value),
                1f,
                roundCap: true);
        }
    }

    /// <summary>
    /// Draws an authentic Apple macOS Sequoia / Liquid Glass standalone card surface for inline calendars.
    /// </summary>
    public static void DrawCalendarCardSurface(
        IMacCanvas canvas,
        MacRect bounds,
        MacTheme theme,
        bool isFocused,
        bool isEnabled,
        Func<MacColor, MacColor> applyOpacity)
    {
        if (bounds.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 15f : 11f;
        MacCornerRadius corner = new(radius);

        if (isFocused && isEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                bounds,
                radius,
                applyOpacity(theme.FocusRingColor),
                squircle: true);
        }

        canvas.DrawShadow(bounds, corner, theme.CardShadow, squircle: true);

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(bounds, corner, theme.CardGlass, squircle: true);

            MacColor stroke = isFocused && isEnabled
                ? theme.AccentColor.WithOpacity(0.75)
                : theme.CardGlass.SpecularBorderColor;

            canvas.DrawRoundRect(
                bounds,
                corner,
                fill: null,
                stroke: applyOpacity(stroke),
                strokeWidth: isFocused && isEnabled ? 1.15f : 0.95f,
                squircle: true);

            if (theme.CardGlass.TopSpecularHighlight.HasValue && bounds.Width > radius * 2f)
            {
                float glintInset = Math.Min(radius, bounds.Width * 0.22f);
                canvas.DrawLine(
                    new MacPoint(bounds.Left + glintInset, bounds.Top + 0.9f),
                    new MacPoint(bounds.Right - glintInset, bounds.Top + 0.9f),
                    applyOpacity(theme.CardGlass.TopSpecularHighlight.Value),
                    0.95f,
                    roundCap: true);
            }
        }
        else
        {
            MacColor stroke = isFocused && isEnabled
                ? theme.AccentColor.WithOpacity(0.78)
                : theme.BorderMid;

            canvas.DrawRoundRect(
                bounds,
                corner,
                new MacSolidBrush(applyOpacity(theme.CardBackground)),
                stroke: applyOpacity(stroke),
                strokeWidth: isFocused && isEnabled ? 1.15f : 0.9f,
                squircle: true);

            if (theme.IsDark)
            {
                MacButtonChrome.DrawInnerSpecularRim(
                    canvas,
                    bounds,
                    corner,
                    applyOpacity(MacColor.FromRgba(255, 255, 255, 0.08)),
                    strokeWidth: 0.75f,
                    squircle: true,
                    insetAmount: 0.85f);
            }
        }
    }

    /// <summary>
    /// Draws a crisp SF Symbols-inspired <c>calendar</c> vector icon scaled into <paramref name="bounds"/>.
    /// </summary>
    public static void DrawCalendarGlyph(
        IMacCanvas canvas,
        MacRect bounds,
        MacColor color,
        float strokeWidth = 1.45f)
    {
        if (bounds.IsEmpty)
            return;

        float size = Math.Min(bounds.Width, bounds.Height);
        float scale = size / IconViewBox;
        float ox = bounds.X + (bounds.Width - size) * 0.5f;
        float oy = bounds.Y + (bounds.Height - size) * 0.5f;

        float X(float v) => ox + v * scale;
        float Y(float v) => oy + v * scale;

        var path = new MacVectorPath();

        // Outer calendar rounded frame
        float rx = 3.2f;
        float ry = 5.0f;
        float rw = 17.6f;
        float rh = 15.6f;
        float cr = 2.6f;
        float k = cr * Kappa;

        path.MoveTo(X(rx + cr), Y(ry));
        path.LineTo(X(rx + rw - cr), Y(ry));
        path.CubicTo(X(rx + rw - cr + k), Y(ry), X(rx + rw), Y(ry + cr - k), X(rx + rw), Y(ry + cr));
        path.LineTo(X(rx + rw), Y(ry + rh - cr));
        path.CubicTo(X(rx + rw), Y(ry + rh - cr + k), X(rx + rw - cr + k), Y(ry + rh), X(rx + rw - cr), Y(ry + rh));
        path.LineTo(X(rx + cr), Y(ry + rh));
        path.CubicTo(X(rx + cr - k), Y(ry + rh), X(rx), Y(ry + rh - cr + k), X(rx), Y(ry + rh - cr));
        path.LineTo(X(rx), Y(ry + cr));
        path.CubicTo(X(rx), Y(ry + cr - k), X(rx + cr - k), Y(ry), X(rx + cr), Y(ry));
        path.Close();

        // Top binding rings
        path.MoveTo(X(8.0f), Y(2.8f));
        path.LineTo(X(8.0f), Y(6.5f));
        path.MoveTo(X(16.0f), Y(2.8f));
        path.LineTo(X(16.0f), Y(6.5f));

        // Header divider rule
        path.MoveTo(X(3.6f), Y(9.8f));
        path.LineTo(X(20.4f), Y(9.8f));

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: true);

        // Crisp 2x3 miniature date matrix dots inside the calendar body
        float dotDiameter = Math.Max(1.35f, size * 0.088f);
        float halfDot = dotDiameter * 0.5f;
        MacBrush dotBrush = new MacSolidBrush(color);

        float[] cols = { 7.6f, 12.0f, 16.4f };
        float[] rows = { 13.4f, 17.0f };

        for (int r = 0; r < rows.Length; r++)
        {
            for (int c = 0; c < cols.Length; c++)
            {
                canvas.DrawEllipse(
                    new MacRect(X(cols[c]) - halfDot, Y(rows[r]) - halfDot, dotDiameter, dotDiameter),
                    dotBrush);
            }
        }
    }

    /// <summary>
    /// Draws a crisp SF Symbols-inspired <c>arrow.right</c> vector glyph for range separators.
    /// </summary>
    public static void DrawArrowRightGlyph(
        IMacCanvas canvas,
        MacRect bounds,
        MacColor color,
        float strokeWidth = 1.4f)
    {
        if (bounds.IsEmpty)
            return;

        float size = Math.Min(bounds.Width, bounds.Height);
        float cx = bounds.CenterX;
        float cy = bounds.CenterY;
        float halfLen = size * 0.34f;
        float headSize = size * 0.22f;

        var path = new MacVectorPath();
        path.MoveTo(cx - halfLen, cy);
        path.LineTo(cx + halfLen, cy);
        path.MoveTo(cx + halfLen - headSize, cy - headSize);
        path.LineTo(cx + halfLen, cy);
        path.LineTo(cx + halfLen - headSize, cy + headSize);

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: true);
    }

    /// <summary>
    /// Parses segment display ordering (0=Year, 1=Month, 2=Day) and separator token from a date format string.
    /// </summary>
    public static void ParseDateFormatLayout(string? format, out int[] segmentOrder, out string separator)
    {
        string fmt = string.IsNullOrWhiteSpace(format) ? "yyyy-MM-dd" : format!;
        int yIdx = fmt.IndexOf('y');
        int mIdx = fmt.IndexOf('M');
        int dIdx = fmt.IndexOf('d');

        if (yIdx >= 0 && mIdx >= 0 && dIdx >= 0)
        {
            var pairs = new (int Pos, int Seg)[]
            {
                (yIdx, 0),
                (mIdx, 1),
                (dIdx, 2)
            };

            // Simple 3-element sort (zero allocations)
            if (pairs[0].Pos > pairs[1].Pos) { var t = pairs[0]; pairs[0] = pairs[1]; pairs[1] = t; }
            if (pairs[1].Pos > pairs[2].Pos) { var t = pairs[1]; pairs[1] = pairs[2]; pairs[2] = t; }
            if (pairs[0].Pos > pairs[1].Pos) { var t = pairs[0]; pairs[0] = pairs[1]; pairs[1] = t; }

            segmentOrder = new[] { pairs[0].Seg, pairs[1].Seg, pairs[2].Seg };
        }
        else
        {
            segmentOrder = new[] { 0, 1, 2 };
        }

        if (fmt.IndexOf('/') >= 0)
            separator = "/";
        else if (fmt.IndexOf('.') >= 0)
            separator = ".";
        else if (fmt.IndexOf('-') >= 0)
            separator = "-";
        else
            separator = "/";
    }
}

using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Photorealistic Apple macOS menu-bar battery indicator featuring a rounded capsule shell,
/// positive terminal nub, dynamic green/amber/red charge fill, low-power-mode yellow state,
/// crisp charging lightning bolt glyph, and optional percentage readout.
/// </summary>
public class MacBatteryIndicator : MacElement
{
    private const float BaseShellWidth = 25f;
    private const float BaseShellHeight = 12.5f;
    private const float TerminalGap = 1.2f;
    private const float TerminalWidth = 2.2f;
    private const float TerminalHeight = 4.6f;
    private const float TextGap = 5f;

    private double _level = 80d;
    private bool _isCharging;
    private bool _isLowPowerMode;
    private bool _showPercentage;

    public MacBatteryIndicator(double level = 80d, bool isCharging = false, bool showPercentage = false)
    {
        _level = MathHelper.Clamp(level, 0d, 100d);
        _isCharging = isCharging;
        _showPercentage = showPercentage;
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Battery charge percentage in <c>[0, 100]</c>.
    /// </summary>
    public double Level
    {
        get => _level;
        set
        {
            double clamped = MathHelper.Clamp(value, 0d, 100d);
            if (MathHelper.Approximately(_level, clamped)) return;
            _level = clamped;
            if (_showPercentage)
                InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool IsCharging
    {
        get => _isCharging;
        set
        {
            if (_isCharging == value) return;
            _isCharging = value;
            InvalidateVisual();
        }
    }

    public bool IsLowPowerMode
    {
        get => _isLowPowerMode;
        set
        {
            if (_isLowPowerMode == value) return;
            _isLowPowerMode = value;
            InvalidateVisual();
        }
    }

    public bool ShowPercentage
    {
        get => _showPercentage;
        set
        {
            if (_showPercentage == value) return;
            _showPercentage = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Resolves the dynamic Apple HIG semantic charge fill color based on level, charging, and low power mode.
    /// </summary>
    public MacColor ResolveFillColor(MacTheme theme)
    {
        if (_isLowPowerMode)
            return MacSystemColors.SystemYellow.Resolve(theme.IsDark);

        if (_isCharging)
            return MacSystemColors.SystemGreen.Resolve(theme.IsDark);

        if (_level <= 20d)
            return MacSystemColors.SystemRed.Resolve(theme.IsDark);

        if (_level <= 35d)
            return MacSystemColors.SystemOrange.Resolve(theme.IsDark);

        return MacSystemColors.SystemGreen.Resolve(theme.IsDark);
    }

    private string FormatPercentage() =>
        string.Format(CultureInfo.InvariantCulture, "{0}%", (int)Math.Round(_level));

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float capsuleTotalW = BaseShellWidth + TerminalGap + TerminalWidth;
        float totalW = capsuleTotalW;
        float h = Math.Max(BaseShellHeight + 4f, 16f);

        if (_showPercentage)
        {
            MacTextStyle style = CreatePercentageStyle(theme, theme.LabelColor);
            float textW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(FormatPercentage(), style));
            totalW += textW + TextGap;
        }

        return new MacSize(totalW + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        float capsuleTotalW = BaseShellWidth + TerminalGap + TerminalWidth;
        float shellX;

        if (_showPercentage)
        {
            string pctText = FormatPercentage();
            MacTextStyle style = CreatePercentageStyle(theme, ApplyElementOpacity(theme.LabelColor));
            float measuredTextW = (float)Math.Ceiling(Math.Max(
                MacTextMetrics.MeasureSingleLineWidth(pctText, style),
                canvas.MeasureText(pctText, style).Width));
            float textAreaW = Math.Min(measuredTextW, Math.Max(0f, inner.Width - capsuleTotalW - TextGap));
            MacRect textRect = new(inner.X, inner.Y, textAreaW, inner.Height);
            canvas.DrawText(pctText, textRect, style);
            shellX = textRect.Right + TextGap;
        }
        else
        {
            shellX = inner.X;
        }

        float shellY = inner.Y + (inner.Height - BaseShellHeight) * 0.5f;
        MacRect shellRect = new(shellX, shellY, BaseShellWidth, BaseShellHeight);
        MacCornerRadius shellRadius = new(3.5f);

        MacColor shellStroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.52)
            : MacColor.FromRgba(0, 0, 0, 0.48);
        MacColor shellInterior = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.08)
            : MacColor.FromRgba(0, 0, 0, 0.05);

        // Outer battery capsule
        canvas.DrawRoundRect(
            shellRect,
            shellRadius,
            new MacSolidBrush(ApplyElementOpacity(shellInterior)),
            stroke: ApplyElementOpacity(shellStroke),
            strokeWidth: 1.15f,
            squircle: true);

        // Rounded right-side positive terminal nub
        float nubX = shellRect.Right + TerminalGap;
        float nubY = shellRect.CenterY - TerminalHeight * 0.5f;
        MacRect nubRect = new(nubX, nubY, TerminalWidth, TerminalHeight);
        canvas.DrawRoundRect(
            nubRect,
            new MacCornerRadius(0.6f, 1.5f, 1.5f, 0.6f),
            new MacSolidBrush(ApplyElementOpacity(shellStroke)),
            squircle: false);

        // Inner dynamic charge bar
        MacRect chargeWell = shellRect.Deflate(2.1f);
        float fillRatio = (float)MathHelper.Clamp(_level / 100d, 0d, 1d);
        float fillW = chargeWell.Width * fillRatio;

        if (fillW > 0.6f)
        {
            MacRect fillRect = new(chargeWell.X, chargeWell.Y, Math.Max(2f, Math.Min(chargeWell.Width, fillW)), chargeWell.Height);
            MacColor fillColor = ResolveFillColor(theme);
            canvas.DrawRoundRect(
                fillRect,
                new MacCornerRadius(1.6f),
                MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(fillColor.Lighten(10)),
                    ApplyElementOpacity(fillColor)),
                squircle: false);
        }

        // Crisp centered lightning bolt when charging
        if (_isCharging)
        {
            DrawLightningBolt(canvas, theme, shellRect);
        }
    }

    private void DrawLightningBolt(IMacCanvas canvas, MacTheme theme, MacRect shellRect)
    {
        float cx = shellRect.CenterX;
        float cy = shellRect.CenterY;
        float w = shellRect.Height * 0.56f;
        float h = shellRect.Height * 0.88f;

        var bolt = new MacVectorPath();
        bolt.MoveTo(cx + w * 0.14f, cy - h * 0.52f);
        bolt.LineTo(cx - w * 0.46f, cy + h * 0.06f);
        bolt.LineTo(cx - w * 0.02f, cy + h * 0.06f);
        bolt.LineTo(cx - w * 0.16f, cy + h * 0.52f);
        bolt.LineTo(cx + w * 0.46f, cy - h * 0.06f);
        bolt.LineTo(cx + w * 0.02f, cy - h * 0.06f);
        bolt.Close();

        // Subtle contrast halo stroke keeps the bolt razor-sharp across filled/unfilled regions
        MacColor halo = theme.IsDark
            ? MacColor.FromRgba(20, 20, 22, 0.72)
            : MacColor.FromRgba(0, 0, 0, 0.35);

        canvas.DrawPath(bolt, fill: null, stroke: ApplyElementOpacity(halo), strokeWidth: 1.6f, roundCap: true);
        canvas.DrawPath(bolt, new MacSolidBrush(ApplyElementOpacity(MacColor.White)));
    }

    private static MacTextStyle CreatePercentageStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Callout with
        {
            FontSize = 12f,
            Weight = MacFontWeight.Medium,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ProgressBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Battery";
    }

    public override string? GetAccessibilityValue()
    {
        string percentage = FormatPercentage();
        if (_isCharging && _isLowPowerMode)
            return string.Concat(percentage, ", Charging, Low Power Mode");
        if (_isCharging)
            return string.Concat(percentage, ", Charging");
        if (_isLowPowerMode)
            return string.Concat(percentage, ", Low Power Mode");
        return percentage;
    }
}

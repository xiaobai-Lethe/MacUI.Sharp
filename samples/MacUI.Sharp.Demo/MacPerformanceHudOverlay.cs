using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo;

/// <summary>
/// Ultra-lightweight, zero-wakeup macOS-style floating telemetry HUD displaying real-time FPS,
/// CPU frame time, dirty-rect partial repaint efficiency, viewport culling, active animations,
/// and GPU layer/cache status without using backdrop blur or scheduling its own repaints.
/// </summary>
public sealed class MacPerformanceHudOverlay : MacElement
{
    public const float DefaultWidth = 276f;
    public const float DefaultHeight = 152f;
    private const string MonoFontFamily = "SF Mono";

    private readonly Func<MacFrameTelemetry> _telemetryProvider;

    public MacPerformanceHudOverlay(Func<MacFrameTelemetry> telemetryProvider)
    {
        _telemetryProvider = telemetryProvider ?? throw new ArgumentNullException(nameof(telemetryProvider));
        IsHitTestVisible = false;
        IsVisible = false;
        Width = DefaultWidth;
        Height = DefaultHeight;
    }

    /// <inheritdoc />
    public override bool HasActiveAnimation => false;

    /// <inheritdoc />
    public override double? GetNextAnimationWakeDelaySeconds() => null;

    /// <inheritdoc />
    protected override bool HitTestSelf(MacPoint point) => false;

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize) =>
        new(DefaultWidth, DefaultHeight);

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool isDark = theme.IsDark;
        MacFrameTelemetry telemetry = _telemetryProvider();

        // Handle Frame 1 before MacWindowRoot finishes populating its first Telemetry snapshot.
        bool isTelemetryUninitialized = string.IsNullOrEmpty(telemetry.ActiveBackend) &&
                                        telemetry.LastFrameCpuMs <= 0.0 &&
                                        telemetry.AverageFrameCpuMs <= 0.0 &&
                                        telemetry.LastDirtyAreaPercent <= 0f;

        MacPerformanceMode perfMode = isTelemetryUninitialized
            ? MacConfig.PerformanceMode
            : telemetry.PerformanceMode;
        MacFrameRateLimitMode fpsMode = isTelemetryUninitialized
            ? MacConfig.FrameRateMode
            : telemetry.FrameRateMode;
        int targetFps = isTelemetryUninitialized
            ? MacConfig.TargetFps
            : telemetry.TargetFps;
        string rawBackend = isTelemetryUninitialized
            ? (MacWindowRoot.FindFor(this)?.ActiveBackendLabel ?? "Skia")
            : telemetry.ActiveBackend;

        // 1. Lightweight translucent frosted pill surface (intentionally NO DrawBackdropBlur).
        MacCornerRadius cardCorner = new(14f);
        MacColor cardFill = isDark
            ? MacColor.FromRgba(18, 22, 30, 0.90)
            : MacColor.FromRgba(248, 250, 253, 0.93);
        MacColor cardBorder = isDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(15, 23, 42, 0.15);
        MacColor topGlint = isDark
            ? MacColor.FromRgba(255, 255, 255, 0.18)
            : MacColor.FromRgba(255, 255, 255, 0.92);
        MacColor dividerColor = isDark
            ? MacColor.FromRgba(255, 255, 255, 0.09)
            : MacColor.FromRgba(15, 23, 42, 0.08);
        MacColor primaryText = isDark
            ? MacColor.FromHex("#F8FAFC")
            : MacColor.FromHex("#0F172A");
        MacColor secondaryText = isDark
            ? MacColor.FromHex("#CBD5E1")
            : MacColor.FromHex("#334155");
        MacColor mutedText = isDark
            ? MacColor.FromHex("#94A3B8")
            : MacColor.FromHex("#64748B");

        canvas.DrawRoundRect(
            Bounds,
            cardCorner,
            new MacSolidBrush(ApplyElementOpacity(cardFill)),
            stroke: ApplyElementOpacity(cardBorder),
            strokeWidth: 1f,
            squircle: true);

        canvas.DrawLine(
            new MacPoint(Bounds.X + 14f, Bounds.Y + 1f),
            new MacPoint(Bounds.Right - 14f, Bounds.Y + 1f),
            ApplyElementOpacity(topGlint),
            1f,
            roundCap: true);

        MacRect inner = Bounds.Deflate(new MacThickness(12f, 10f));
        float left = inner.X;
        float right = inner.Right;
        float width = inner.Width;

        // --- Row 1: Header (Status dot + PERF HUD + Mode badge + FPS Cap badge) ---
        float row1Y = inner.Y;
        const float row1H = 18f;

        MacColor statusDotColor = telemetry.ActiveAnimationCount > 0 || telemetry.Fps >= 1f
            ? MacColor.FromHex("#34C759")
            : (telemetry.ScheduledWakeCount > 0
                ? MacColor.FromHex("#0A84FF")
                : MacColor.FromHex("#8E8E93"));

        canvas.DrawEllipse(
            new MacRect(left, row1Y + (row1H - 7f) * 0.5f, 7f, 7f),
            new MacSolidBrush(ApplyElementOpacity(statusDotColor)));

        MacTextStyle headerStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption2,
            ApplyElementOpacity(primaryText),
            MacTextAlignment.Start) with
        {
            FontSize = 10.5f,
            Weight = MacFontWeight.Bold,
            LetterSpacing = 0.4f,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        string fpsBadgeText = FormatFpsCapBadge(fpsMode, targetFps);
        MacColor fpsBadgeFg = fpsMode == MacFrameRateLimitMode.Unlimited
            ? (isDark ? MacColor.FromHex("#FBBF24") : MacColor.FromHex("#B45309"))
            : (fpsMode == MacFrameRateLimitMode.FixedCap && targetFps > 0
                ? (isDark ? MacColor.FromHex("#38BDF8") : MacColor.FromHex("#0369A1"))
                : secondaryText);
        MacColor fpsBadgeBg = fpsMode == MacFrameRateLimitMode.Unlimited
            ? MacColor.FromRgba(245, 158, 11, isDark ? 0.22 : 0.16)
            : (fpsMode == MacFrameRateLimitMode.FixedCap && targetFps > 0
                ? MacColor.FromRgba(14, 165, 233, isDark ? 0.22 : 0.14)
                : (isDark ? MacColor.FromRgba(255, 255, 255, 0.10) : MacColor.FromRgba(15, 23, 42, 0.07)));

        string modeBadgeText = FormatModeBadge(perfMode);
        (MacColor modeBadgeBg, MacColor modeBadgeFg) = GetModeBadgeColors(perfMode, isDark);

        float badgeCursorRight = right;
        badgeCursorRight = DrawRightAlignedPill(canvas, theme, badgeCursorRight, row1Y + 1f, 16f, fpsBadgeText, fpsBadgeBg, fpsBadgeFg) - 5f;
        badgeCursorRight = DrawRightAlignedPill(canvas, theme, badgeCursorRight, row1Y + 1f, 16f, modeBadgeText, modeBadgeBg, modeBadgeFg) - 6f;

        float headerTitleW = Math.Max(40f, badgeCursorRight - (left + 11f));
        canvas.DrawText(
            DemoStrings.Get("perf.hud.title"),
            new MacRect(left + 11f, row1Y, headerTitleW, row1H),
            headerStyle);

        // Divider 1
        float div1Y = row1Y + row1H + 4f;
        canvas.DrawLine(
            new MacPoint(left, div1Y),
            new MacPoint(right, div1Y),
            ApplyElementOpacity(dividerColor),
            1f,
            roundCap: false);

        // --- Row 2: Big FPS readout + CPU Frame Time (last / avg) ---
        float row2Y = div1Y + 4f;
        const float row2H = 28f;

        float safeFps = float.IsNaN(telemetry.Fps) || float.IsInfinity(telemetry.Fps)
            ? 0f
            : MathHelper.Clamp(telemetry.Fps, 0f, 9999.9f);
        string fpsNumber = safeFps.ToString("0.0", CultureInfo.InvariantCulture);

        MacTextStyle fpsBigStyle = theme.Typography.GetStyle(
            MacTypographyRole.Title2,
            ApplyElementOpacity(primaryText),
            MacTextAlignment.Start) with
        {
            FontFamily = MonoFontFamily,
            FontSize = 18.5f,
            Weight = MacFontWeight.Bold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
        MacTextStyle fpsUnitStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(mutedText),
            MacTextAlignment.Start) with
        {
            FontFamily = MonoFontFamily,
            FontSize = 10f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        float fpsNumW = canvas.MeasureText(fpsNumber, fpsBigStyle).Width;
        canvas.DrawText(fpsNumber, new MacRect(left, row2Y, fpsNumW + 4f, row2H), fpsBigStyle);
        canvas.DrawText("FPS", new MacRect(left + fpsNumW + 4f, row2Y + 4f, 34f, row2H - 4f), fpsUnitStyle);

        double lastCpuMs = double.IsNaN(telemetry.LastFrameCpuMs) || double.IsInfinity(telemetry.LastFrameCpuMs)
            ? 0.0
            : Math.Max(0.0, telemetry.LastFrameCpuMs);
        double avgCpuMs = double.IsNaN(telemetry.AverageFrameCpuMs) || double.IsInfinity(telemetry.AverageFrameCpuMs)
            ? 0.0
            : Math.Max(0.0, telemetry.AverageFrameCpuMs);

        MacTextStyle cpuPrimaryStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(secondaryText),
            MacTextAlignment.End) with
        {
            FontFamily = MonoFontFamily,
            FontSize = 10f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };
        MacTextStyle cpuSubStyle = cpuPrimaryStyle with
        {
            Color = ApplyElementOpacity(mutedText),
            FontSize = 9.5f,
            Weight = MacFontWeight.Regular
        };

        float rightColX = left + Math.Min(116f, fpsNumW + 38f);
        float rightColW = Math.Max(70f, right - rightColX);
        canvas.DrawText(
            DemoStrings.F("帧耗 {0:0.00} ms", "CPU {0:0.00} ms", lastCpuMs),
            new MacRect(rightColX, row2Y + 1f, rightColW, 13f),
            cpuPrimaryStyle);
        canvas.DrawText(
            DemoStrings.F("均值 {0:0.00} ms", "AVG {0:0.00} ms", avgCpuMs),
            new MacRect(rightColX, row2Y + 15f, rightColW, 12f),
            cpuSubStyle);

        // Divider 2
        float div2Y = row2Y + row2H + 4f;
        canvas.DrawLine(
            new MacPoint(left, div2Y),
            new MacPoint(right, div2Y),
            ApplyElementOpacity(dividerColor),
            1f,
            roundCap: false);

        // --- Row 3: Partial Repaint Ratio badge + Dirty Area % ---
        float row3Y = div2Y + 5f;
        const float row3H = 18f;

        int partialPct = (int)Math.Round(MathHelper.Clamp(telemetry.PartialRepaintRatio * 100f, 0f, 100f));
        float dirtyPct = MathHelper.Clamp(
            isTelemetryUninitialized ? 100f : telemetry.LastDirtyAreaPercent,
            0f,
            100f);

        bool lastWasPartial = telemetry.LastFrameWasPartialRepaint;
        MacColor partialBg = lastWasPartial
            ? MacColor.FromRgba(52, 199, 89, isDark ? 0.22 : 0.16)
            : MacColor.FromRgba(245, 158, 11, isDark ? 0.22 : 0.16);
        MacColor partialFg = lastWasPartial
            ? (isDark ? MacColor.FromHex("#4ADE80") : MacColor.FromHex("#15803D"))
            : (isDark ? MacColor.FromHex("#FBBF24") : MacColor.FromHex("#B45309"));
        string partialLabel = DemoStrings.F("局部 {0}%", "Partial {0}%", partialPct);

        float partialPillEndX = DrawLeftAlignedPill(canvas, theme, left, row3Y + 1f, 16f, partialLabel, partialBg, partialFg);

        MacTextStyle metricMonoStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(secondaryText),
            MacTextAlignment.End) with
        {
            FontFamily = MonoFontFamily,
            FontSize = 10f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        string dirtyText = DemoStrings.F("脏区 {0:0.0}%", "Dirty {0:0.0}%", dirtyPct);
        canvas.DrawText(
            dirtyText,
            new MacRect(partialPillEndX + 6f, row3Y, Math.Max(40f, right - partialPillEndX - 6f), row3H),
            metricMonoStyle);

        // --- Row 4: Culled count · Active Animations / Timed Wakeups ---
        float row4Y = row3Y + row3H + 5f;
        const float row4H = 18f;

        MacTextStyle leftMonoStyle = metricMonoStyle with
        {
            Alignment = MacTextAlignment.Start,
            Color = ApplyElementOpacity(mutedText),
            Weight = MacFontWeight.Regular
        };

        string culledText = DemoStrings.F("裁剪 {0}", "Culled {0}", telemetry.CulledElementCount);
        string animWakeText = DemoStrings.F(
            "动画 {0} / 唤醒 {1}",
            "Anim {0} / Wake {1}",
            telemetry.ActiveAnimationCount,
            telemetry.ScheduledWakeCount);

        float culledW = Math.Min(96f, width * 0.42f);
        canvas.DrawText(culledText, new MacRect(left, row4Y, culledW, row4H), leftMonoStyle);
        canvas.DrawText(
            animWakeText,
            new MacRect(left + culledW, row4Y, Math.Max(60f, width - culledW), row4H),
            metricMonoStyle with { Color = ApplyElementOpacity(mutedText), Weight = MacFontWeight.Regular });

        // --- Row 5: GPU Layer status · VRAM · Compact backend ---
        float row5Y = row4Y + row4H + 5f;
        const float row5H = 18f;

        string compactBackend = FormatCompactBackend(rawBackend);
        bool isSoftware = IsSoftwareBackend(rawBackend);

        string layerLabel;
        MacColor layerBg;
        MacColor layerFg;
        if (telemetry.RetainedGpuLayerActive)
        {
            layerLabel = DemoStrings.T("GPU 保留层", "GPU Layer ON");
            layerBg = MacColor.FromRgba(20, 184, 166, isDark ? 0.24 : 0.16);
            layerFg = isDark ? MacColor.FromHex("#5EEAD4") : MacColor.FromHex("#0F766E");
        }
        else if (isSoftware)
        {
            layerLabel = DemoStrings.T("软件渲染", "Software");
            layerBg = isDark ? MacColor.FromRgba(255, 255, 255, 0.10) : MacColor.FromRgba(15, 23, 42, 0.08);
            layerFg = secondaryText;
        }
        else
        {
            layerLabel = DemoStrings.T("GPU 直绘", "GPU Direct");
            layerBg = MacColor.FromRgba(59, 130, 246, isDark ? 0.22 : 0.14);
            layerFg = isDark ? MacColor.FromHex("#93C5FD") : MacColor.FromHex("#1D4ED8");
        }

        float layerPillEndX = DrawLeftAlignedPill(canvas, theme, left, row5Y + 1f, 16f, layerLabel, layerBg, layerFg);

        double vramMb = Math.Max(0.0, telemetry.GpuResourceCacheMegabytes);
        string vramAndBackend = vramMb >= 0.05
            ? string.Format(CultureInfo.InvariantCulture, "VRAM {0:0.0}M · {1}", vramMb, compactBackend)
            : string.Format(CultureInfo.InvariantCulture, "VRAM 0M · {0}", compactBackend);

        canvas.DrawText(
            vramAndBackend,
            new MacRect(layerPillEndX + 6f, row5Y, Math.Max(40f, right - layerPillEndX - 6f), row5H),
            metricMonoStyle with { FontSize = 9.5f, Color = ApplyElementOpacity(mutedText), Weight = MacFontWeight.Regular });
    }

    private float DrawLeftAlignedPill(
        IMacCanvas canvas,
        MacTheme theme,
        float x,
        float y,
        float height,
        string text,
        MacColor fill,
        MacColor foreground)
    {
        MacTextStyle pillStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption2,
            ApplyElementOpacity(foreground),
            MacTextAlignment.Center) with
        {
            FontSize = 9.5f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        float textW = canvas.MeasureText(text, pillStyle).Width;
        float pillW = Math.Max(28f, (float)Math.Ceiling(textW) + 12f);
        var rect = new MacRect(x, y, pillW, height);

        canvas.DrawRoundRect(
            rect,
            new MacCornerRadius(height * 0.5f),
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: null,
            strokeWidth: 0f,
            squircle: false);
        canvas.DrawText(text, rect, pillStyle);
        return rect.Right;
    }

    private float DrawRightAlignedPill(
        IMacCanvas canvas,
        MacTheme theme,
        float rightX,
        float y,
        float height,
        string text,
        MacColor fill,
        MacColor foreground)
    {
        MacTextStyle pillStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption2,
            ApplyElementOpacity(foreground),
            MacTextAlignment.Center) with
        {
            FontSize = 9.5f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        float textW = canvas.MeasureText(text, pillStyle).Width;
        float pillW = Math.Max(26f, (float)Math.Ceiling(textW) + 12f);
        var rect = new MacRect(rightX - pillW, y, pillW, height);

        canvas.DrawRoundRect(
            rect,
            new MacCornerRadius(height * 0.5f),
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: null,
            strokeWidth: 0f,
            squircle: false);
        canvas.DrawText(text, rect, pillStyle);
        return rect.X;
    }

    private static string FormatModeBadge(MacPerformanceMode mode) => mode switch
    {
        MacPerformanceMode.HighQuality => DemoStrings.T("高画质", "High"),
        MacPerformanceMode.PowerSaver => DemoStrings.T("省电", "Power"),
        _ => DemoStrings.T("均衡", "Balanced")
    };

    private static (MacColor Background, MacColor Foreground) GetModeBadgeColors(MacPerformanceMode mode, bool isDark) => mode switch
    {
        MacPerformanceMode.HighQuality => (
            MacColor.FromRgba(168, 85, 247, isDark ? 0.24 : 0.15),
            isDark ? MacColor.FromHex("#D8B4FE") : MacColor.FromHex("#7E22CE")),
        MacPerformanceMode.PowerSaver => (
            MacColor.FromRgba(34, 197, 94, isDark ? 0.22 : 0.15),
            isDark ? MacColor.FromHex("#86EFAC") : MacColor.FromHex("#15803D")),
        _ => (
            MacColor.FromRgba(59, 130, 246, isDark ? 0.24 : 0.15),
            isDark ? MacColor.FromHex("#93C5FD") : MacColor.FromHex("#1D4ED8"))
    };

    private static string FormatFpsCapBadge(MacFrameRateLimitMode mode, int targetFps)
    {
        if (mode == MacFrameRateLimitMode.Unlimited)
            return "MAX";

        if (mode == MacFrameRateLimitMode.FixedCap && targetFps > 0)
            return targetFps.ToString(CultureInfo.InvariantCulture);

        return "VSync";
    }

    private static bool IsSoftwareBackend(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return true;

        return raw!.IndexOf("Software", StringComparison.OrdinalIgnoreCase) >= 0 ||
               raw.IndexOf("DIB", StringComparison.OrdinalIgnoreCase) >= 0 ||
               raw.IndexOf("XPutImage", StringComparison.OrdinalIgnoreCase) >= 0 ||
               raw.IndexOf("WaylandShm", StringComparison.OrdinalIgnoreCase) >= 0 ||
               raw.IndexOf("Snapshot", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string FormatCompactBackend(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Software";

        string text = raw!.Trim();
        if (text.IndexOf("Angle", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("D3D11", StringComparison.OrdinalIgnoreCase) >= 0)
            return "ANGLE";

        if (text.IndexOf("Wgl", StringComparison.OrdinalIgnoreCase) >= 0)
            return "WGL";

        if (text.IndexOf("WaylandEgl", StringComparison.OrdinalIgnoreCase) >= 0)
            return "WL-EGL";

        if (text.IndexOf("WaylandShm", StringComparison.OrdinalIgnoreCase) >= 0)
            return "WL-SHM";

        if (text.IndexOf("Egl", StringComparison.OrdinalIgnoreCase) >= 0)
            return "EGL";

        if (text.IndexOf("Glx", StringComparison.OrdinalIgnoreCase) >= 0)
            return "GLX";

        if (text.IndexOf("Vulkan", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Vulkan";

        if (text.IndexOf("Software", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("DIB", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("XPutImage", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Software";

        if (text.IndexOf("Retina", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("Snapshot", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Skia 2x";

        return text.Length <= 10 ? text : text.Substring(0, 9) + "…";
    }
}

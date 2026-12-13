using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

internal enum MacChevronDirection
{
    Left = 0,
    Right = 1,
    Up = 2,
    Down = 3
}

/// <summary>
/// Shared internal Apple macOS Sequoia &amp; Liquid Glass button surface, bezel, chevron,
/// focus halo, and canvas-measured optical content centering utilities for the button control family.
/// </summary>
internal static class MacButtonChrome
{
    public static float GetButtonHeight(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => 18f,
            ControlSize.Small => 22f,
            ControlSize.Regular => 28f,
            ControlSize.Large => 34f,
            _ => 28f
        };

    public static float GetIconButtonSize(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => 20f,
            ControlSize.Small => 24f,
            ControlSize.Regular => 28f,
            ControlSize.Large => 34f,
            _ => 28f
        };

    public static float GetButtonCornerRadius(MacRect bounds, ControlSize size, bool isLiquidGlass, bool isPill = false)
    {
        if (isPill)
            return bounds.Height * 0.5f;

        if (isLiquidGlass)
            return Math.Min(bounds.Height * 0.5f, ControlSizeMetrics.GetCornerRadius(size, isLiquidGlass: true));

        return ControlSizeMetrics.GetCornerRadius(size, isLiquidGlass: false);
    }

    public static void DrawFocusRing(
        IMacCanvas canvas,
        MacRect bounds,
        float radius,
        MacColor focusColor,
        bool squircle = true)
    {
        if (bounds.IsEmpty)
            return;

        canvas.DrawRoundRect(
            bounds.Inflate(2.5f, 2.5f),
            new MacCornerRadius(radius + 2.5f),
            fill: null,
            stroke: focusColor,
            strokeWidth: 3f,
            squircle: squircle);
    }

    public static void DrawSoftHoverPill(
        IMacCanvas canvas,
        MacRect bounds,
        MacCornerRadius corner,
        MacTheme theme,
        bool isHovered,
        bool isPressed,
        Func<MacColor, MacColor> applyOpacity,
        bool squircle = true)
    {
        if (!isHovered && !isPressed)
            return;

        if (theme.IsLiquidGlass)
        {
            MacColor tint = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.18 : 0.11)
                : MacColor.FromRgba(0, 0, 0, isPressed ? 0.12 : 0.065);

            MacColor rim = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.24 : 0.16)
                : MacColor.FromRgba(255, 255, 255, isPressed ? 0.65 : 0.80);

            canvas.DrawRoundRect(
                bounds,
                corner,
                new MacSolidBrush(applyOpacity(tint)),
                stroke: applyOpacity(rim),
                strokeWidth: 0.75f,
                squircle: squircle);
        }
        else
        {
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.17 : 0.095)
                : MacColor.FromRgba(0, 0, 0, isPressed ? 0.115 : 0.06);

            canvas.DrawRoundRect(
                bounds,
                corner,
                new MacSolidBrush(applyOpacity(fill)),
                squircle: squircle);
        }
    }

    public static MacColor DrawButtonSurface(
        IMacCanvas canvas,
        MacRect bounds,
        MacCornerRadius corner,
        MacTheme theme,
        MacButtonVariant variant,
        bool isHovered,
        bool isPressed,
        Func<MacColor, MacColor> applyOpacity,
        bool squircle = true,
        bool drawOuterShadow = true)
    {
        float maxRadius = corner.MaxRadius;
        bool isGlassStyle = variant == MacButtonVariant.Glass || (theme.IsLiquidGlass && variant == MacButtonVariant.Secondary);

        switch (variant)
        {
            case MacButtonVariant.Primary:
            {
                MacColor top = isPressed
                    ? theme.AccentDark
                    : isHovered
                        ? theme.AccentLight.Lighten(4)
                        : theme.AccentLight;
                MacColor bottom = isPressed
                    ? theme.AccentDark2
                    : isHovered
                        ? theme.AccentColor.Lighten(3)
                        : theme.AccentColor;

                if (drawOuterShadow && !isPressed)
                    canvas.DrawShadow(bounds, corner, theme.ButtonShadow, squircle: squircle);

                canvas.DrawRoundRect(
                    bounds,
                    corner,
                    MacLinearGradientBrush.Vertical(applyOpacity(top), applyOpacity(bottom)),
                    stroke: applyOpacity(theme.AccentDark2.WithOpacity(0.55)),
                    strokeWidth: 0.75f,
                    squircle: squircle);

                DrawInnerSpecularRim(
                    canvas,
                    bounds,
                    corner,
                    applyOpacity(MacColor.FromRgba(255, 255, 255, isPressed ? 0.14 : 0.28)),
                    0.85f,
                    squircle);

                return theme.AccentForegroundColor;
            }

            case MacButtonVariant.Destructive:
            {
                MacColor baseRed = theme.DestructiveColor;
                MacColor top = isPressed ? baseRed.Darken(16) : isHovered ? baseRed.Lighten(12) : baseRed.Lighten(8);
                MacColor bottom = isPressed ? baseRed.Darken(24) : isHovered ? baseRed.Lighten(4) : baseRed;

                if (drawOuterShadow && !isPressed)
                    canvas.DrawShadow(bounds, corner, theme.ButtonShadow, squircle: squircle);

                canvas.DrawRoundRect(
                    bounds,
                    corner,
                    MacLinearGradientBrush.Vertical(applyOpacity(top), applyOpacity(bottom)),
                    stroke: applyOpacity(baseRed.Darken(22).WithOpacity(0.65)),
                    strokeWidth: 0.75f,
                    squircle: squircle);

                DrawInnerSpecularRim(
                    canvas,
                    bounds,
                    corner,
                    applyOpacity(MacColor.FromRgba(255, 255, 255, isPressed ? 0.12 : 0.24)),
                    0.85f,
                    squircle);

                return MacColor.White;
            }

            case MacButtonVariant.Borderless:
            {
                DrawSoftHoverPill(canvas, bounds, corner, theme, isHovered, isPressed, applyOpacity, squircle);
                return theme.LabelColor;
            }

            case MacButtonVariant.Glass:
            {
                if (drawOuterShadow && !isPressed)
                    canvas.DrawShadow(bounds, corner, theme.ButtonShadow, squircle: squircle);

                MacColor tint = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.18 : isHovered ? 0.14 : 0.09)
                    : MacColor.FromRgba(255, 255, 255, isPressed ? 0.56 : isHovered ? 0.78 : 0.66);

                MacBackdropBlurStyle glassStyle = new(
                    BlurRadius: 18f,
                    TintColor: applyOpacity(tint),
                    SpecularBorderColor: applyOpacity(theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.28)
                        : MacColor.FromRgba(255, 255, 255, 0.90)),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.018f,
                    TopSpecularHighlight: applyOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.36 : 0.95)));

                canvas.DrawBackdropBlur(bounds, corner, glassStyle, squircle: squircle);
                canvas.DrawRoundRect(
                    bounds,
                    corner,
                    fill: null,
                    stroke: applyOpacity(theme.BorderLow),
                    strokeWidth: 0.75f,
                    squircle: squircle);

                return theme.LabelColor;
            }

            default: // Secondary
            {
                if (isGlassStyle)
                {
                    if (drawOuterShadow && !isPressed)
                        canvas.DrawShadow(bounds, corner, theme.ButtonShadow, squircle: squircle);

                    MacColor tint = isPressed
                        ? theme.ControlPressedBackground
                        : isHovered
                            ? theme.ControlHoverBackground
                            : theme.ControlBackground;

                    MacBackdropBlurStyle glass = new(
                        BlurRadius: 16f,
                        TintColor: applyOpacity(tint),
                        SpecularBorderColor: applyOpacity(theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.22)
                            : MacColor.FromRgba(255, 255, 255, 0.86)),
                        BorderThickness: 1f,
                        NoiseOpacity: 0.015f,
                        TopSpecularHighlight: applyOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.28 : 0.92)));

                    canvas.DrawBackdropBlur(bounds, corner, glass, squircle: squircle);
                    canvas.DrawRoundRect(
                        bounds,
                        corner,
                        fill: null,
                        stroke: applyOpacity(theme.BorderMid),
                        strokeWidth: 0.75f,
                        squircle: squircle);
                }
                else
                {
                    if (drawOuterShadow && !isPressed)
                        canvas.DrawShadow(bounds, corner, theme.ButtonShadow, squircle: squircle);

                    MacColor fillBase = isPressed
                        ? theme.ControlPressedBackground
                        : isHovered
                            ? theme.ControlHoverBackground
                            : theme.ControlBackground;

                    MacColor top = theme.IsDark ? fillBase.Lighten(6) : fillBase;
                    MacColor bottom = theme.IsDark ? fillBase : fillBase.Darken(2);

                    canvas.DrawRoundRect(
                        bounds,
                        corner,
                        MacLinearGradientBrush.Vertical(applyOpacity(top), applyOpacity(bottom)),
                        stroke: applyOpacity(theme.BorderMid),
                        strokeWidth: 0.85f,
                        squircle: squircle);

                    if (theme.IsDark && !isPressed && maxRadius > 0f)
                    {
                        DrawInnerSpecularRim(
                            canvas,
                            bounds,
                            corner,
                            applyOpacity(MacColor.FromRgba(255, 255, 255, 0.12)),
                            0.75f,
                            squircle,
                            insetAmount: 0.75f);
                    }
                }

                return theme.LabelColor;
            }
        }
    }

    public static MacColor DrawIlluminatedAccentSurface(
        IMacCanvas canvas,
        MacRect bounds,
        MacCornerRadius corner,
        MacTheme theme,
        bool isHovered,
        bool isPressed,
        Func<MacColor, MacColor> applyOpacity,
        bool squircle = true,
        bool drawOuterShadow = true)
    {
        if (theme.IsLiquidGlass)
        {
            if (drawOuterShadow && !isPressed)
            {
                MacBoxShadow accentGlow = new(
                    0f,
                    1.5f,
                    6f,
                    0f,
                    applyOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.36 : 0.26)));
                canvas.DrawShadow(bounds, corner, accentGlow, squircle: squircle);
            }

            MacColor baseAccent = isPressed
                ? theme.AccentDark
                : isHovered
                    ? theme.AccentLight
                    : theme.AccentColor;

            MacBackdropBlurStyle accentGlass = new(
                BlurRadius: 16f,
                TintColor: applyOpacity(baseAccent.WithOpacity(theme.IsDark ? 0.84 : 0.90)),
                SpecularBorderColor: applyOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.34 : 0.55)),
                BorderThickness: 1f,
                NoiseOpacity: 0.015f,
                TopSpecularHighlight: applyOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.40 : 0.60)));

            canvas.DrawBackdropBlur(bounds, corner, accentGlass, squircle: squircle);
            canvas.DrawRoundRect(
                bounds,
                corner,
                fill: null,
                stroke: applyOpacity(theme.AccentDark2.WithOpacity(0.50)),
                strokeWidth: 0.75f,
                squircle: squircle);

            return theme.AccentForegroundColor;
        }

        return DrawButtonSurface(
            canvas,
            bounds,
            corner,
            theme,
            MacButtonVariant.Primary,
            isHovered,
            isPressed,
            applyOpacity,
            squircle,
            drawOuterShadow);
    }

    public static void DrawInnerSpecularRim(
        IMacCanvas canvas,
        MacRect bounds,
        MacCornerRadius corner,
        MacColor strokeColor,
        float strokeWidth = 0.85f,
        bool squircle = true,
        float insetAmount = 1f)
    {
        MacRect inset = bounds.Deflate(insetAmount);
        if (inset.IsEmpty)
            return;

        MacCornerRadius insetCorner = new(
            corner.TopLeft > 0f ? Math.Max(0.5f, corner.TopLeft - insetAmount) : 0f,
            corner.TopRight > 0f ? Math.Max(0.5f, corner.TopRight - insetAmount) : 0f,
            corner.BottomRight > 0f ? Math.Max(0.5f, corner.BottomRight - insetAmount) : 0f,
            corner.BottomLeft > 0f ? Math.Max(0.5f, corner.BottomLeft - insetAmount) : 0f);

        canvas.DrawRoundRect(
            inset,
            insetCorner,
            fill: null,
            stroke: strokeColor,
            strokeWidth: strokeWidth,
            squircle: squircle);
    }

    public static void DrawChevron(
        IMacCanvas canvas,
        MacRect rect,
        MacChevronDirection direction,
        MacColor color,
        float strokeWidth = 1.6f)
    {
        if (rect.IsEmpty)
            return;

        float size = Math.Min(rect.Width, rect.Height);
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        float halfSpan = size * 0.27f;
        float depth = size * 0.18f;

        var path = new MacVectorPath();
        switch (direction)
        {
            case MacChevronDirection.Left:
                path.MoveTo(cx + depth, cy - halfSpan);
                path.LineTo(cx - depth, cy);
                path.LineTo(cx + depth, cy + halfSpan);
                break;

            case MacChevronDirection.Right:
                path.MoveTo(cx - depth, cy - halfSpan);
                path.LineTo(cx + depth, cy);
                path.LineTo(cx - depth, cy + halfSpan);
                break;

            case MacChevronDirection.Up:
                path.MoveTo(cx - halfSpan, cy + depth);
                path.LineTo(cx, cy - depth);
                path.LineTo(cx + halfSpan, cy + depth);
                break;

            default: // Down
                path.MoveTo(cx - halfSpan, cy - depth);
                path.LineTo(cx, cy + depth);
                path.LineTo(cx + halfSpan, cy - depth);
                break;
        }

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: true);
    }

    public static void DrawCenteredIconAndText(
        IMacCanvas canvas,
        MacRect bounds,
        MacIconGlyph icon,
        string text,
        float iconSize,
        float gap,
        MacTextStyle textStyle,
        MacColor iconColor,
        float iconStrokeWidth = 1.6f,
        float horizontalPadding = 6f)
    {
        if (bounds.IsEmpty)
            return;

        bool hasIcon = icon != MacIconGlyph.None;
        bool hasText = !string.IsNullOrEmpty(text);

        if (hasIcon && hasText)
        {
            float measuredTextW = canvas.MeasureText(text, textStyle).Width;
            float maxTextW = Math.Max(0f, bounds.Width - iconSize - gap - horizontalPadding * 2f);
            float textW = Math.Min(maxTextW, measuredTextW);
            float groupW = iconSize + gap + textW;
            float startX = bounds.X + (bounds.Width - groupW) * 0.5f;

            MacRect iconRect = new(
                startX,
                bounds.Y + (bounds.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);
            MacGlyphPaths.DrawGlyph(canvas, icon, iconRect, iconColor, iconStrokeWidth);

            bool fitsWithoutTrim = measuredTextW <= maxTextW + 0.5f;
            MacRect textRect = new(
                iconRect.Right + gap,
                bounds.Y,
                Math.Max(0f, fitsWithoutTrim ? measuredTextW + 2f : maxTextW),
                bounds.Height);

            canvas.DrawText(
                text,
                textRect,
                textStyle with
                {
                    Alignment = MacTextAlignment.Start,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = fitsWithoutTrim ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
                });
        }
        else if (hasIcon)
        {
            MacRect iconRect = new(
                bounds.X + (bounds.Width - iconSize) * 0.5f,
                bounds.Y + (bounds.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);
            MacGlyphPaths.DrawGlyph(canvas, icon, iconRect, iconColor, iconStrokeWidth);
        }
        else if (hasText)
        {
            MacRect padded = bounds.Deflate(new MacThickness(horizontalPadding, 0f));
            float measuredTextW = canvas.MeasureText(text, textStyle).Width;
            bool fitsWithoutTrim = measuredTextW <= padded.Width + 0.5f;

            canvas.DrawText(
                text,
                padded,
                textStyle with
                {
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = fitsWithoutTrim ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
                });
        }
    }
}

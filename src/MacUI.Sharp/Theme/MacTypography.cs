using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Theme;

/// <summary>
/// Apple macOS Human Interface Guidelines typography scale using SF Pro Text sizing, weights,
/// line heights, and optical letter spacing.
/// </summary>
public sealed class MacTypography
{
    public const string DefaultFontFamily = "SF Pro Text";

    public MacTextStyle LargeTitle { get; }
    public MacTextStyle Title1 { get; }
    public MacTextStyle Title2 { get; }
    public MacTextStyle Title3 { get; }
    public MacTextStyle Headline { get; }
    public MacTextStyle Body { get; }
    public MacTextStyle Callout { get; }
    public MacTextStyle Subheadline { get; }
    public MacTextStyle Footnote { get; }
    public MacTextStyle Caption1 { get; }
    public MacTextStyle Caption2 { get; }

    private MacTypography(
        MacTextStyle largeTitle,
        MacTextStyle title1,
        MacTextStyle title2,
        MacTextStyle title3,
        MacTextStyle headline,
        MacTextStyle body,
        MacTextStyle callout,
        MacTextStyle subheadline,
        MacTextStyle footnote,
        MacTextStyle caption1,
        MacTextStyle caption2)
    {
        LargeTitle = largeTitle;
        Title1 = title1;
        Title2 = title2;
        Title3 = title3;
        Headline = headline;
        Body = body;
        Callout = callout;
        Subheadline = subheadline;
        Footnote = footnote;
        Caption1 = caption1;
        Caption2 = caption2;
    }

    /// <summary>
    /// Creates a complete macOS HIG typography scale tinted with <paramref name="defaultColor"/>.
    /// </summary>
    public static MacTypography Create(MacColor defaultColor, string? fontFamily = null)
    {
        string family = string.IsNullOrWhiteSpace(fontFamily) ? DefaultFontFamily : fontFamily!;

        return new MacTypography(
            largeTitle: new MacTextStyle(family, 26f, MacFontWeight.Regular, LetterSpacing: 0.22f, LineHeight: 32f, Color: defaultColor),
            title1: new MacTextStyle(family, 22f, MacFontWeight.Regular, LetterSpacing: -0.26f, LineHeight: 26f, Color: defaultColor),
            title2: new MacTextStyle(family, 17f, MacFontWeight.Regular, LetterSpacing: -0.43f, LineHeight: 22f, Color: defaultColor),
            title3: new MacTextStyle(family, 15f, MacFontWeight.Regular, LetterSpacing: -0.23f, LineHeight: 20f, Color: defaultColor),
            headline: new MacTextStyle(family, 13f, MacFontWeight.Bold, LetterSpacing: -0.08f, LineHeight: 16f, Color: defaultColor),
            body: new MacTextStyle(family, 13f, MacFontWeight.Regular, LetterSpacing: 0.06f, LineHeight: 16f, Color: defaultColor),
            callout: new MacTextStyle(family, 12f, MacFontWeight.Regular, LetterSpacing: 0f, LineHeight: 15f, Color: defaultColor),
            subheadline: new MacTextStyle(family, 11f, MacFontWeight.Regular, LetterSpacing: 0.06f, LineHeight: 14f, Color: defaultColor),
            footnote: new MacTextStyle(family, 10f, MacFontWeight.Regular, LetterSpacing: 0.12f, LineHeight: 13f, Color: defaultColor),
            caption1: new MacTextStyle(family, 10f, MacFontWeight.Regular, LetterSpacing: 0.12f, LineHeight: 13f, Color: defaultColor),
            caption2: new MacTextStyle(family, 10f, MacFontWeight.Medium, LetterSpacing: 0.12f, LineHeight: 13f, Color: defaultColor));
    }

    /// <summary>
    /// Resolves a semantic <see cref="MacTypographyRole"/> with optional color and alignment overrides.
    /// </summary>
    public MacTextStyle GetStyle(
        MacTypographyRole role,
        MacColor? color = null,
        MacTextAlignment alignment = MacTextAlignment.Start)
    {
        MacTextStyle baseStyle = role switch
        {
            MacTypographyRole.LargeTitle => LargeTitle,
            MacTypographyRole.Title1 => Title1,
            MacTypographyRole.Title2 => Title2,
            MacTypographyRole.Title3 => Title3,
            MacTypographyRole.Headline => Headline,
            MacTypographyRole.Body => Body,
            MacTypographyRole.Callout => Callout,
            MacTypographyRole.Subheadline => Subheadline,
            MacTypographyRole.Footnote => Footnote,
            MacTypographyRole.Caption1 => Caption1,
            MacTypographyRole.Caption2 => Caption2,
            _ => Body
        };

        return baseStyle with
        {
            Color = color ?? baseStyle.Color,
            Alignment = alignment
        };
    }
}

/// <summary>
/// Apple HIG control dimension metrics for <see cref="ControlSize"/> variants
/// (Mini, Small, Regular, and Large).
/// </summary>
public static class ControlSizeMetrics
{
    public static float GetHeight(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => 16f,
            ControlSize.Small => 20f,
            ControlSize.Regular => 24f,
            ControlSize.Large => 32f,
            _ => 24f
        };

    public static float GetControlHeight(ControlSize size) => GetHeight(size);

    public static float GetFontSize(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => 10f,
            ControlSize.Small => 11f,
            ControlSize.Regular => 13f,
            ControlSize.Large => 14f,
            _ => 13f
        };

    public static MacThickness GetPadding(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => new MacThickness(6f, 2f),
            ControlSize.Small => new MacThickness(10f, 3f),
            ControlSize.Regular => new MacThickness(12f, 4f),
            ControlSize.Large => new MacThickness(16f, 6f),
            _ => new MacThickness(12f, 4f)
        };

    public static float GetCornerRadius(ControlSize size, bool isLiquidGlass = false)
    {
        if (isLiquidGlass)
        {
            return size switch
            {
                ControlSize.Mini => 5f,
                ControlSize.Small => 7f,
                ControlSize.Regular => 10f,
                ControlSize.Large => 12f,
                _ => 10f
            };
        }

        return size switch
        {
            ControlSize.Mini => 3.5f,
            ControlSize.Small => 4.5f,
            ControlSize.Regular => 6f,
            ControlSize.Large => 8f,
            _ => 6f
        };
    }

    public static float GetIconSize(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => 10f,
            ControlSize.Small => 12f,
            ControlSize.Regular => 14f,
            ControlSize.Large => 16f,
            _ => 14f
        };

    public static float GetCheckboxSize(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => 12f,
            ControlSize.Small => 14f,
            ControlSize.Regular => 16f,
            ControlSize.Large => 18f,
            _ => 16f
        };

    public static (float Width, float Height) GetSwitchSize(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => (26f, 15f),
            ControlSize.Small => (32f, 18f),
            ControlSize.Regular => (38f, 22f),
            ControlSize.Large => (46f, 26f),
            _ => (38f, 22f)
        };

    public static float GetSliderThumbDiameter(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => 12f,
            ControlSize.Small => 14f,
            ControlSize.Regular => 18f,
            ControlSize.Large => 22f,
            _ => 18f
        };

    public static float GetSliderTrackHeight(ControlSize size) =>
        size switch
        {
            ControlSize.Mini => 3f,
            ControlSize.Small => 3.5f,
            ControlSize.Regular => 4f,
            ControlSize.Large => 5f,
            _ => 4f
        };
}

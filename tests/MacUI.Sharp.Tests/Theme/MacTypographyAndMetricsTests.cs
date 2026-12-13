using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Theme;

public sealed class MacTypographyAndMetricsTests
{
    [Theory]
    [InlineData(MacTypographyRole.LargeTitle, 26f, 32f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Title1, 22f, 26f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Title2, 17f, 22f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Title3, 15f, 20f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Headline, 13f, 16f, MacFontWeight.Bold)]
    [InlineData(MacTypographyRole.Body, 13f, 16f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Callout, 12f, 15f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Subheadline, 11f, 14f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Footnote, 10f, 13f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Caption1, 10f, 13f, MacFontWeight.Regular)]
    [InlineData(MacTypographyRole.Caption2, 10f, 13f, MacFontWeight.Medium)]
    public void MacTypography_AllElevenAppleHigRoles_MatchSpecification(
        MacTypographyRole role,
        float expectedFontSize,
        float expectedLineHeight,
        MacFontWeight expectedWeight)
    {
        MacTheme theme = MacTheme.Light();
        MacTextStyle style = theme.Typography.GetStyle(role);

        Assert.Equal(MacTypography.DefaultFontFamily, style.FontFamily);
        Assert.Equal(expectedFontSize, style.FontSize);
        Assert.Equal(expectedLineHeight, style.LineHeight);
        Assert.Equal(expectedWeight, style.Weight);
        Assert.Equal(theme.LabelColor, style.Color);
    }

    [Fact]
    public void MacTypography_SupportsColorAlignmentAndCustomFamilyOverrides()
    {
        MacColor customTint = MacColor.FromHex("#123456");
        MacTypography typography = MacTypography.Create(customTint, "Inter");

        MacTextStyle headline = typography.GetStyle(
            MacTypographyRole.Headline,
            color: MacColor.FromHex("#FF2D55"),
            alignment: MacTextAlignment.Center);

        Assert.Equal("Inter", headline.FontFamily);
        Assert.Equal(MacColor.FromHex("#FF2D55"), headline.Color);
        Assert.Equal(MacTextAlignment.Center, headline.Alignment);

        MacTextStyle body = typography.GetStyle(MacTypographyRole.Body);
        Assert.Equal(customTint, body.Color);
    }

    [Fact]
    public void MacTypography_ScaleIsMonotonicallyNonIncreasingFromLargeTitleToCaption2()
    {
        MacTypography typo = MacTheme.Dark().Typography;
        float[] sizes =
        {
            typo.LargeTitle.FontSize,
            typo.Title1.FontSize,
            typo.Title2.FontSize,
            typo.Title3.FontSize,
            typo.Headline.FontSize,
            typo.Body.FontSize,
            typo.Callout.FontSize,
            typo.Subheadline.FontSize,
            typo.Footnote.FontSize,
            typo.Caption1.FontSize,
            typo.Caption2.FontSize
        };

        Assert.Equal(11, sizes.Length);
        Assert.Equal(26f, sizes[0]);
        Assert.Equal(10f, sizes[sizes.Length - 1]);

        for (int i = 1; i < sizes.Length; i++)
        {
            Assert.True(sizes[i] <= sizes[i - 1], $"Expected monotonic font scale at index {i}: {sizes[i - 1]} -> {sizes[i]}");
        }
    }

    [Theory]
    [InlineData(ControlSize.Mini, 16f, 10f, 3.5f, 5f, 10f, 12f, 26f, 15f, 12f, 3f)]
    [InlineData(ControlSize.Small, 20f, 11f, 4.5f, 7f, 12f, 14f, 32f, 18f, 14f, 3.5f)]
    [InlineData(ControlSize.Regular, 24f, 13f, 6f, 10f, 14f, 16f, 38f, 22f, 18f, 4f)]
    [InlineData(ControlSize.Large, 32f, 14f, 8f, 12f, 16f, 18f, 46f, 26f, 22f, 5f)]
    public void ControlSizeMetrics_AllFourTiers_MatchAppleHigProportions(
        ControlSize size,
        float height,
        float fontSize,
        float classicRadius,
        float glassRadius,
        float iconSize,
        float checkboxSize,
        float switchW,
        float switchH,
        float sliderThumb,
        float sliderTrack)
    {
        Assert.Equal(height, ControlSizeMetrics.GetHeight(size));
        Assert.Equal(height, ControlSizeMetrics.GetControlHeight(size));
        Assert.Equal(fontSize, ControlSizeMetrics.GetFontSize(size));
        Assert.Equal(classicRadius, ControlSizeMetrics.GetCornerRadius(size, isLiquidGlass: false));
        Assert.Equal(glassRadius, ControlSizeMetrics.GetCornerRadius(size, isLiquidGlass: true));
        Assert.Equal(iconSize, ControlSizeMetrics.GetIconSize(size));
        Assert.Equal(checkboxSize, ControlSizeMetrics.GetCheckboxSize(size));
        Assert.Equal((switchW, switchH), ControlSizeMetrics.GetSwitchSize(size));
        Assert.Equal(sliderThumb, ControlSizeMetrics.GetSliderThumbDiameter(size));
        Assert.Equal(sliderTrack, ControlSizeMetrics.GetSliderTrackHeight(size));

        MacThickness padding = ControlSizeMetrics.GetPadding(size);
        Assert.True(padding.Horizontal > 0f);
        Assert.True(padding.Vertical > 0f);
    }

    [Fact]
    public void ControlSizeMetrics_StrictlyIncreaseAcrossMiniSmallRegularLarge()
    {
        ControlSize[] order = { ControlSize.Mini, ControlSize.Small, ControlSize.Regular, ControlSize.Large };

        for (int i = 1; i < order.Length; i++)
        {
            Assert.True(ControlSizeMetrics.GetHeight(order[i]) > ControlSizeMetrics.GetHeight(order[i - 1]));
            Assert.True(ControlSizeMetrics.GetFontSize(order[i]) > ControlSizeMetrics.GetFontSize(order[i - 1]));
            Assert.True(ControlSizeMetrics.GetCornerRadius(order[i], false) > ControlSizeMetrics.GetCornerRadius(order[i - 1], false));
            Assert.True(ControlSizeMetrics.GetCornerRadius(order[i], true) > ControlSizeMetrics.GetCornerRadius(order[i - 1], true));
            Assert.True(ControlSizeMetrics.GetCheckboxSize(order[i]) > ControlSizeMetrics.GetCheckboxSize(order[i - 1]));
            Assert.True(ControlSizeMetrics.GetSliderThumbDiameter(order[i]) > ControlSizeMetrics.GetSliderThumbDiameter(order[i - 1]));
        }
    }
}

namespace MacUI.Sharp.Theme;

/// <summary>
/// Appearance brightness mode (Light or Dark) for macOS windows and controls.
/// </summary>
public enum MacThemeMode
{
    Light = 0,
    Dark = 1
}

/// <summary>
/// macOS visual aesthetic generation: Classic (Sequoia) or LiquidGlass (macOS 26 Tahoe).
/// </summary>
public enum MacVisualStyle
{
    Classic = 0,
    LiquidGlass = 1
}

/// <summary>
/// Standard Apple macOS system accent color choices.
/// </summary>
public enum MacAccentColor
{
    Blue = 0,
    Purple = 1,
    Pink = 2,
    Red = 3,
    Orange = 4,
    Yellow = 5,
    Green = 6,
    Graphite = 7
}

/// <summary>
/// Standard Apple HIG macOS control sizing scale (NSControl.ControlSize).
/// </summary>
public enum ControlSize
{
    Mini = 0,
    Small = 1,
    Regular = 2,
    Large = 3
}

/// <summary>
/// Semantic Apple HIG macOS typography roles.
/// </summary>
public enum MacTypographyRole
{
    LargeTitle,
    Title1,
    Title2,
    Title3,
    Headline,
    Body,
    Callout,
    Subheadline,
    Footnote,
    Caption1,
    Caption2
}

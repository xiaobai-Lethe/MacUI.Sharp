namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Preferred popup placement relative to an anchor rectangle.
/// </summary>
public enum MacPopupPlacement
{
    BottomStart = 0,
    BottomCenter = 1,
    BottomEnd = 2,
    TopStart = 3,
    TopCenter = 4,
    TopEnd = 5,
    RightStart = 6,
    LeftStart = 7,
    Center = 8
}

/// <summary>
/// Validation severity levels for form inputs and data binding.
/// </summary>
public enum MacValidationSeverity
{
    None = 0,
    Info = 1,
    Warning = 2,
    Error = 3
}

/// <summary>
/// Immutable validation outcome attached to inputs or view models.
/// </summary>
public sealed record MacValidationResult(
    bool IsValid,
    MacValidationSeverity Severity = MacValidationSeverity.None,
    string? Message = null)
{
    public static MacValidationResult Success { get; } = new(true, MacValidationSeverity.None, null);

    public static MacValidationResult Info(string message) =>
        new(true, MacValidationSeverity.Info, message);

    public static MacValidationResult Warning(string message) =>
        new(true, MacValidationSeverity.Warning, message);

    public static MacValidationResult Error(string message) =>
        new(false, MacValidationSeverity.Error, message);
}

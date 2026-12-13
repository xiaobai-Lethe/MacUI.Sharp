using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Pluggable real-font text measurement provider (e.g. backed by SkiaSharp <c>SKFont</c>)
/// used during layout passes to eliminate heuristic estimation drift for CJK and proportional Latin text.
/// </summary>
public interface IMacTextMeasurer
{
    /// <summary>
    /// Measures the exact single-line advance width of <paramref name="text"/> using <paramref name="style"/>.
    /// </summary>
    float MeasureSingleLineWidth(string text, MacTextStyle style);

    /// <summary>
    /// Measures the advance width of the first <paramref name="length"/> characters of <paramref name="text"/>.
    /// </summary>
    float MeasurePrefixWidth(string text, int length, MacTextStyle style);

    /// <summary>
    /// Maps a local horizontal pixel/DIP offset inside single-line <paramref name="text"/> to the closest caret index.
    /// </summary>
    int HitTestCaretIndex(string text, float localX, MacTextStyle style);

    /// <summary>
    /// Measures single-line or wrapped multi-line text within <paramref name="maxWidth"/>,
    /// supporting both Latin word boundaries and CJK character wrapping.
    /// </summary>
    MacSize Measure(string? text, MacTextStyle style, float maxWidth = float.PositiveInfinity);
}

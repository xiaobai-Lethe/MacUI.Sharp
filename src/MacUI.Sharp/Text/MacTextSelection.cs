using MacUI.Sharp.Compatibility;

namespace MacUI.Sharp.Text;

/// <summary>
/// Represents an immutable directional text selection defined by an <see cref="Anchor"/>
/// and an active <see cref="Caret"/> character index.
/// </summary>
public readonly record struct MacTextSelection(int Anchor, int Caret)
{
    /// <summary>
    /// Empty collapsed selection at character index 0.
    /// </summary>
    public static MacTextSelection Empty => new(0, 0);

    /// <summary>
    /// Inclusive lower character index of the selection range.
    /// </summary>
    public int Start => Math.Min(Anchor, Caret);

    /// <summary>
    /// Exclusive upper character index of the selection range.
    /// </summary>
    public int End => Math.Max(Anchor, Caret);

    /// <summary>
    /// Number of selected characters.
    /// </summary>
    public int Length => End - Start;

    /// <summary>
    /// Returns <see langword="true"/> when no characters are selected (<see cref="Anchor"/> equals <see cref="Caret"/>).
    /// </summary>
    public bool IsEmpty => Anchor == Caret;

    /// <summary>
    /// Returns <see langword="true"/> when the selection was extended backwards (<see cref="Caret"/> precedes <see cref="Anchor"/>).
    /// </summary>
    public bool IsBackward => Caret < Anchor;

    /// <summary>
    /// Creates a collapsed caret selection at <paramref name="position"/>.
    /// </summary>
    public static MacTextSelection CaretAt(int position)
    {
        int clamped = Math.Max(0, position);
        return new MacTextSelection(clamped, clamped);
    }

    /// <summary>
    /// Returns a selection spanning the entire <paramref name="text"/> string.
    /// </summary>
    public static MacTextSelection SelectAll(string? text) =>
        new(0, text?.Length ?? 0);

    /// <summary>
    /// Clamps both <see cref="Anchor"/> and <see cref="Caret"/> within <c>[0, textLength]</c>.
    /// </summary>
    public MacTextSelection Clamp(int textLength)
    {
        int max = Math.Max(0, textLength);
        return new MacTextSelection(
            MathHelper.Clamp(Anchor, 0, max),
            MathHelper.Clamp(Caret, 0, max));
    }

    /// <summary>
    /// Extracts the substring covered by this selection from <paramref name="text"/>.
    /// </summary>
    public string GetSelectedText(string? text)
    {
        if (string.IsNullOrEmpty(text) || IsEmpty)
            return string.Empty;

        string source = text!;
        int start = MathHelper.Clamp(Start, 0, source.Length);
        int end = MathHelper.Clamp(End, 0, source.Length);
        if (end <= start)
            return string.Empty;

        return source.Substring(start, end - start);
    }

    /// <summary>
    /// Replaces the selected range in <paramref name="text"/> with <paramref name="replacement"/>
    /// and outputs <paramref name="newCaret"/> positioned immediately after the inserted text.
    /// </summary>
    public string ReplaceSelection(string? text, string? replacement, out int newCaret)
    {
        string source = text ?? string.Empty;
        string insert = replacement ?? string.Empty;

        int start = MathHelper.Clamp(Start, 0, source.Length);
        int end = MathHelper.Clamp(End, 0, source.Length);

        newCaret = start + insert.Length;

        if (start == 0 && end == source.Length)
            return insert;

        string prefix = start > 0 ? source.Substring(0, start) : string.Empty;
        string suffix = end < source.Length ? source.Substring(end) : string.Empty;
        return prefix + insert + suffix;
    }

    /// <summary>
    /// Collapses the selection to a zero-length caret at <see cref="Start"/>.
    /// </summary>
    public MacTextSelection CollapseToStart() => new(Start, Start);

    /// <summary>
    /// Collapses the selection to a zero-length caret at <see cref="End"/>.
    /// </summary>
    public MacTextSelection CollapseToEnd() => new(End, End);

    /// <summary>
    /// Keeps <see cref="Anchor"/> fixed and moves <see cref="Caret"/> to <paramref name="newCaret"/>.
    /// </summary>
    public MacTextSelection ExtendTo(int newCaret) => new(Anchor, Math.Max(0, newCaret));
}

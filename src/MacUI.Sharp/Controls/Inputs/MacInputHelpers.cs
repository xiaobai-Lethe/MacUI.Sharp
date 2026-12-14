using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Represents a single visual line mapped back to exact character indices in the underlying text buffer.
/// </summary>
internal readonly record struct MacTextLineSpan(
    int LogicalLineIndex,
    int StartIndex,
    int Length,
    bool IsFirstVisualOfLogical)
{
    public int EndIndex => StartIndex + Length;
}

/// <summary>
/// Shared internal helpers for MacUI.Sharp text editors, advanced inputs, validation chrome,
/// clipboard resolution, word boundaries, dashed Squircle geometry, and SF-style glyphs.
/// </summary>
internal static class MacInputHelpers
{
    public const float ValidationCaptionGap = 4f;
    public const float ValidationCaptionHeight = 14f;

    public static IMacClipboard ResolveClipboard(MacElement element, IMacClipboard fallback) =>
        MacWindowRoot.FindFor(element)?.Clipboard ?? fallback;

    /// <summary>
    /// Steps backward by one Unicode scalar value (2 UTF-16 code units across a valid surrogate pair, else 1),
    /// clamped to <c>0</c>.
    /// </summary>
    public static int StepPreviousCodePoint(string text, int index)
    {
        if (string.IsNullOrEmpty(text) || index <= 0)
            return 0;

        int clamped = Math.Min(index, text.Length);
        if (clamped >= 2 && char.IsLowSurrogate(text[clamped - 1]) && char.IsHighSurrogate(text[clamped - 2]))
            return clamped - 2;

        return clamped - 1;
    }

    /// <summary>
    /// Steps forward by one Unicode scalar value (2 UTF-16 code units across a valid surrogate pair, else 1),
    /// clamped to <paramref name="text"/> length.
    /// </summary>
    public static int StepNextCodePoint(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        if (index < 0)
            index = 0;

        if (index >= text.Length)
            return text.Length;

        if (index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]))
            return index + 2;

        return index + 1;
    }

    /// <summary>
    /// Clears keyboard focus from <paramref name="element"/> strictly once, routing through the owning
    /// <see cref="MacWindowRoot.FocusManager"/> when attached so <see cref="MacElement.OnFocusChanged"/>
    /// never fires twice.
    /// </summary>
    public static void ClearFocusOnce(MacElement element)
    {
        MacWindowRoot? root = MacWindowRoot.FindFor(element);
        if (root != null && ReferenceEquals(root.FocusManager.FocusedElement, element))
        {
            root.FocusManager.ClearFocus();
            return;
        }

        if (element.IsFocused)
        {
            element.IsFocused = false;
            element.OnFocusChanged(false);
            element.InvalidateVisual();
        }
    }

    public static bool HasPrimaryShortcutModifier(MacKeyModifiers modifiers) =>
        (modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;

    public static bool HasShiftModifier(MacKeyModifiers modifiers) =>
        (modifiers & MacKeyModifiers.Shift) != 0;

    public static MacColor ResolveValidationErrorColor(MacTheme theme) =>
        theme.IsDark ? MacColor.FromHex("#FF453A") : MacColor.FromHex("#FF3B30");

    public static MacColor ResolveSelectionHighlightColor(MacTheme theme, bool isFocused)
    {
        if (isFocused)
            return theme.AccentSelection;

        return theme.IsDark
            ? MacColor.FromRgba(150, 150, 158, 0.34)
            : MacColor.FromRgba(128, 128, 134, 0.24);
    }

    public static string NormalizeLineEndings(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string source = text!;
        if (source.IndexOf('\r') < 0)
            return source;

        return source.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    public static string SanitizeSingleLineText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string source = text!;
        var sb = new StringBuilder(source.Length);
        bool lastWasBreak = false;

        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '\r' || c == '\n')
            {
                if (!lastWasBreak && sb.Length > 0)
                {
                    sb.Append(' ');
                    lastWasBreak = true;
                }
                continue;
            }

            if (c == '\t')
            {
                sb.Append(' ');
                lastWasBreak = false;
                continue;
            }

            if (!char.IsControl(c))
            {
                sb.Append(c);
                lastWasBreak = false;
            }
        }

        return sb.ToString();
    }

    public static string SanitizeMultiLineText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string normalized = NormalizeLineEndings(text);
        var sb = new StringBuilder(normalized.Length);
        for (int i = 0; i < normalized.Length; i++)
        {
            char c = normalized[i];
            if (c == '\n' || c == '\t' || !char.IsControl(c))
                sb.Append(c);
        }

        return sb.ToString();
    }

    public static float MeasurePrefixWidth(IMacCanvas canvas, string line, int charIndex, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(line) || charIndex <= 0)
            return 0f;

        int len = Math.Min(charIndex, line.Length);
        if (len > 0 && len < line.Length && char.IsHighSurrogate(line[len - 1]) && char.IsLowSurrogate(line[len]))
            len--;

        if (len <= 0)
            return 0f;

        MacTextStyle singleLine = style with
        {
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        if (MacTextMetrics.CustomMeasurer != null)
            return Math.Max(0f, MacTextMetrics.MeasurePrefixWidth(line, len, singleLine));

        float width = canvas.MeasureText(line.Substring(0, len), singleLine).Width;
        return Math.Max(0f, width);
    }

    public static float MeasureLineWidth(IMacCanvas canvas, string line, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(line))
            return 0f;

        MacTextStyle singleLine = style with
        {
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        return Math.Max(0f, canvas.MeasureText(line, singleLine).Width);
    }

    public static float ComputeLineAlignmentOffsetX(float contentWidth, float lineWidth, MacTextAlignment alignment) =>
        alignment switch
        {
            MacTextAlignment.Center => Math.Max(0f, (contentWidth - lineWidth) * 0.5f),
            MacTextAlignment.End => Math.Max(0f, contentWidth - lineWidth),
            _ => 0f
        };

    public static MacTextSelection SelectWordRange(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
            return MacTextSelection.Empty;

        int clamped = MathHelper.Clamp(index, 0, text.Length);
        int probe = clamped == text.Length ? text.Length - 1 : clamped;

        // If user double-clicked right at the trailing edge of a word, favor the word on the left.
        if (clamped > 0 && clamped < text.Length && !IsWordChar(text[probe]) && IsWordChar(text[clamped - 1]))
            probe = clamped - 1;

        char pivot = text[probe];
        if (pivot == '\n')
            return MacTextSelection.CaretAt(clamped);

        int category = ClassifySelectionChar(pivot);
        int start = probe;
        while (start > 0 && text[start - 1] != '\n' && ClassifySelectionChar(text[start - 1]) == category)
            start--;

        int end = probe + 1;
        while (end < text.Length && text[end] != '\n' && ClassifySelectionChar(text[end]) == category)
            end++;

        return new MacTextSelection(start, end);
    }

    public static int CountLogicalLines(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 1;

        int count = 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
                count++;
        }

        return count;
    }

    public static int ComputeRestoredCaretIndex(string beforeText, string afterText)
    {
        if (string.IsNullOrEmpty(afterText))
            return 0;
        if (string.IsNullOrEmpty(beforeText))
            return afterText.Length;

        int minLen = Math.Min(beforeText.Length, afterText.Length);
        int prefix = 0;
        while (prefix < minLen && beforeText[prefix] == afterText[prefix])
            prefix++;

        int suffix = 0;
        int maxSuffix = minLen - prefix;
        while (suffix < maxSuffix &&
               beforeText[beforeText.Length - 1 - suffix] == afterText[afterText.Length - 1 - suffix])
            suffix++;

        return MathHelper.Clamp(afterText.Length - suffix, 0, afterText.Length);
    }

    public static List<MacTextLineSpan> BuildVisualLines(
        string text,
        float maxWidth,
        MacTextStyle style,
        bool wordWrap)
    {
        var lines = new List<MacTextLineSpan>();
        if (string.IsNullOrEmpty(text))
        {
            lines.Add(new MacTextLineSpan(0, 0, 0, true));
            return lines;
        }

        bool canWrap = wordWrap && !float.IsInfinity(maxWidth) && !float.IsNaN(maxWidth) && maxWidth > 4f;
        int logicalIndex = 0;
        int paraStart = 0;

        while (paraStart <= text.Length)
        {
            int newlineIdx = paraStart < text.Length ? text.IndexOf('\n', paraStart) : -1;
            int paraEnd = newlineIdx >= 0 ? newlineIdx : text.Length;
            int paraLen = paraEnd - paraStart;

            if (paraLen == 0 || !canWrap)
            {
                lines.Add(new MacTextLineSpan(logicalIndex, paraStart, paraLen, true));
            }
            else
            {
                WrapParagraph(text, paraStart, paraEnd, logicalIndex, maxWidth, style, lines);
            }

            if (newlineIdx < 0)
                break;

            logicalIndex++;
            paraStart = newlineIdx + 1;
        }

        if (lines.Count == 0)
            lines.Add(new MacTextLineSpan(0, 0, 0, true));

        return lines;
    }

    private static void WrapParagraph(
        string text,
        int paraStart,
        int paraEnd,
        int logicalIndex,
        float maxWidth,
        MacTextStyle style,
        List<MacTextLineSpan> output)
    {
        MacTextStyle singleLineStyle = style with
        {
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        bool monotonicSpacing = style.LetterSpacing >= 0f;
        int cursor = paraStart;
        bool isFirst = true;

        while (cursor < paraEnd)
        {
            int remainingLen = paraEnd - cursor;
            if (MacTextMetrics.MeasureSingleLineWidth(text.Substring(cursor, remainingLen), singleLineStyle) <= maxWidth)
            {
                output.Add(new MacTextLineSpan(logicalIndex, cursor, remainingLen, isFirst));
                break;
            }

            int fitEnd = FindMaxFittingCodePointEnd(text, cursor, paraEnd, maxWidth, singleLineStyle, monotonicSpacing);
            int lastBreakOpportunity = FindLastBreakOpportunity(text, cursor, fitEnd);
            int splitAt = lastBreakOpportunity > cursor ? lastBreakOpportunity : fitEnd;

            output.Add(new MacTextLineSpan(logicalIndex, cursor, splitAt - cursor, isFirst));
            cursor = splitAt;
            isFirst = false;
        }
    }

    private static int StepNextCodePointWithin(string text, int index, int limit)
    {
        if (index >= limit)
            return limit;

        int next = StepNextCodePoint(text, index);
        return next <= limit ? next : limit;
    }

    private static int FindMaxFittingCodePointEnd(
        string text,
        int cursor,
        int paraEnd,
        float maxWidth,
        MacTextStyle singleLineStyle,
        bool allowBinarySearch)
    {
        int firstEnd = StepNextCodePointWithin(text, cursor, paraEnd);
        if (firstEnd >= paraEnd)
            return paraEnd;

        if (MacTextMetrics.MeasureSingleLineWidth(text.Substring(cursor, firstEnd - cursor), singleLineStyle) > maxWidth)
            return firstEnd;

        if (!allowBinarySearch)
        {
            int lastFit = firstEnd;
            int idx = firstEnd;
            while (idx < paraEnd)
            {
                int nextIdx = StepNextCodePointWithin(text, idx, paraEnd);
                float w = MacTextMetrics.MeasureSingleLineWidth(text.Substring(cursor, nextIdx - cursor), singleLineStyle);
                if (w > maxWidth)
                    break;
                lastFit = nextIdx;
                idx = nextIdx;
            }

            return lastFit;
        }

        // Exponential gallop followed by code-point-aligned binary search keeps real-font wrapping O(log N)
        // per wrapped line while guaranteeing UTF-16 surrogate pairs (Emoji / CJK Extension-B) are never split.
        int low = firstEnd;
        int high = paraEnd;
        int stepChars = 8;

        while (true)
        {
            int probe = low + stepChars;
            if (probe >= paraEnd)
            {
                high = paraEnd;
                break;
            }

            if (probe > cursor && char.IsHighSurrogate(text[probe - 1]) && char.IsLowSurrogate(text[probe]))
                probe++;

            if (probe >= paraEnd)
            {
                high = paraEnd;
                break;
            }

            float probeW = MacTextMetrics.MeasureSingleLineWidth(text.Substring(cursor, probe - cursor), singleLineStyle);
            if (probeW <= maxWidth)
            {
                low = probe;
                int remaining = paraEnd - low;
                stepChars = stepChars >= remaining / 2 ? remaining : stepChars * 2;
            }
            else
            {
                high = probe;
                break;
            }
        }

        while (true)
        {
            int nextLow = StepNextCodePointWithin(text, low, paraEnd);
            if (nextLow >= high)
                break;

            int mid = low + (high - low) / 2;
            if (mid > cursor && mid < paraEnd && char.IsHighSurrogate(text[mid - 1]) && char.IsLowSurrogate(text[mid]))
            {
                mid = mid + 1 < high ? mid + 1 : mid - 1;
            }

            if (mid <= low)
                mid = nextLow;
            if (mid >= high)
                break;

            float midW = MacTextMetrics.MeasureSingleLineWidth(text.Substring(cursor, mid - cursor), singleLineStyle);
            if (midW <= maxWidth)
                low = mid;
            else
                high = mid;
        }

        return low;
    }

    private static int FindLastBreakOpportunity(string text, int cursor, int fitEnd)
    {
        int lastBreak = -1;
        int scan = cursor;

        while (scan < fitEnd)
        {
            int nextScan = StepNextCodePointWithin(text, scan, fitEnd);
            char ch = text[scan];

            if (ch == ' ' || ch == '\t' || ch == '-')
            {
                lastBreak = nextScan;
            }
            else if (ch >= 0x2E80 || (nextScan - scan) == 2)
            {
                lastBreak = nextScan;
            }
            else if (nextScan < fitEnd && (text[nextScan] >= 0x2E80 || char.IsHighSurrogate(text[nextScan])))
            {
                lastBreak = nextScan;
            }

            scan = nextScan;
        }

        return lastBreak;
    }

    public static void DrawValidationCaption(
        IMacCanvas canvas,
        MacRect captionRect,
        string message,
        MacTheme theme,
        Func<MacColor, MacColor> applyOpacity)
    {
        if (captionRect.IsEmpty || string.IsNullOrWhiteSpace(message))
            return;

        MacColor errorColor = applyOpacity(ResolveValidationErrorColor(theme));
        MacTextStyle captionStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            errorColor,
            MacTextAlignment.Start) with
        {
            FontSize = 11f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Top,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        canvas.DrawText(message, captionRect, captionStyle);
    }

    /// <summary>
    /// Builds a smooth, evenly spaced dashed rounded-rectangle/Squircle vector path
    /// that renders identically across Skia and RecordingCanvas.
    /// </summary>
    public static MacVectorPath BuildDashedRoundRectPath(
        MacRect rect,
        float cornerRadius,
        float dashLength = 6.5f,
        float gapLength = 4.5f)
    {
        var path = new MacVectorPath();
        if (rect.IsEmpty || dashLength <= 0.1f)
            return path;

        float r = MathHelper.Clamp(cornerRadius, 0f, Math.Min(rect.Width, rect.Height) * 0.5f);
        var perimeter = new List<MacPoint>(64);

        const int cornerSteps = 8;

        void AddCornerArc(float cx, float cy, float startDeg, float endDeg)
        {
            for (int i = 0; i <= cornerSteps; i++)
            {
                float t = i / (float)cornerSteps;
                double rad = (startDeg + (endDeg - startDeg) * t) * (Math.PI / 180.0);
                // Mild superellipse shaping for authentic Apple Squircle shoulder curvature
                double cos = Math.Cos(rad);
                double sin = Math.Sin(rad);
                float sx = (float)(Math.Sign(cos) * Math.Pow(Math.Abs(cos), 0.88));
                float sy = (float)(Math.Sign(sin) * Math.Pow(Math.Abs(sin), 0.88));
                perimeter.Add(new MacPoint(cx + sx * r, cy + sy * r));
            }
        }

        if (r > 0.5f)
        {
            // Top-right -> Bottom-right -> Bottom-left -> Top-left (clockwise)
            AddCornerArc(rect.Right - r, rect.Top + r, -90f, 0f);
            AddCornerArc(rect.Right - r, rect.Bottom - r, 0f, 90f);
            AddCornerArc(rect.Left + r, rect.Bottom - r, 90f, 180f);
            AddCornerArc(rect.Left + r, rect.Top + r, 180f, 270f);
            perimeter.Add(perimeter[0]);
        }
        else
        {
            perimeter.Add(new MacPoint(rect.Left, rect.Top));
            perimeter.Add(new MacPoint(rect.Right, rect.Top));
            perimeter.Add(new MacPoint(rect.Right, rect.Bottom));
            perimeter.Add(new MacPoint(rect.Left, rect.Bottom));
            perimeter.Add(new MacPoint(rect.Left, rect.Top));
        }

        bool isDrawing = true;
        float remaining = dashLength;
        bool penDown = false;

        for (int i = 0; i < perimeter.Count - 1; i++)
        {
            MacPoint a = perimeter[i];
            MacPoint b = perimeter[i + 1];
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float segLen = (float)Math.Sqrt(dx * dx + dy * dy);
            if (segLen < 0.0001f)
                continue;

            float traveled = 0f;
            while (traveled < segLen - 0.0001f)
            {
                float step = Math.Min(remaining, segLen - traveled);
                float t0 = traveled / segLen;
                float t1 = (traveled + step) / segLen;

                float x0 = a.X + dx * t0;
                float y0 = a.Y + dy * t0;
                float x1 = a.X + dx * t1;
                float y1 = a.Y + dy * t1;

                if (isDrawing)
                {
                    if (!penDown)
                    {
                        path.MoveTo(x0, y0);
                        penDown = true;
                    }
                    path.LineTo(x1, y1);
                }

                traveled += step;
                remaining -= step;

                if (remaining <= 0.001f)
                {
                    isDrawing = !isDrawing;
                    remaining = isDrawing ? dashLength : Math.Max(0.5f, gapLength);
                    if (!isDrawing)
                        penDown = false;
                }
            }
        }

        return path;
    }

    /// <summary>
    /// Draws an SF Symbols-inspired iCloud upload vector glyph (cloud contour + upward arrow).
    /// </summary>
    public static void DrawCloudUploadGlyph(IMacCanvas canvas, MacRect bounds, MacColor color, float strokeWidth = 1.75f)
    {
        if (bounds.IsEmpty)
            return;

        float size = Math.Min(bounds.Width, bounds.Height);
        float scale = size / 24f;
        float ox = bounds.X + (bounds.Width - size) * 0.5f;
        float oy = bounds.Y + (bounds.Height - size) * 0.5f;

        float X(float v) => ox + v * scale;
        float Y(float v) => oy + v * scale;

        var path = new MacVectorPath();

        // Cloud canopy silhouette (open cleanly at bottom center for the upload arrow)
        path.MoveTo(X(7.5f), Y(17.5f));
        path.LineTo(X(6.4f), Y(17.5f));
        path.CubicTo(X(3.8f), Y(17.5f), X(2.2f), Y(15.6f), X(2.2f), Y(13.2f));
        path.CubicTo(X(2.2f), Y(11.1f), X(3.7f), Y(9.4f), X(5.7f), Y(9.1f));
        path.CubicTo(X(6.4f), Y(6.1f), X(9.0f), Y(4.2f), X(12.2f), Y(4.2f));
        path.CubicTo(X(15.7f), Y(4.2f), X(18.4f), Y(6.7f), X(18.7f), Y(9.9f));
        path.CubicTo(X(20.6f), Y(10.3f), X(21.8f), Y(11.9f), X(21.8f), Y(13.7f));
        path.CubicTo(X(21.8f), Y(15.9f), X(20.1f), Y(17.5f), X(17.8f), Y(17.5f));
        path.LineTo(X(16.5f), Y(17.5f));

        // Crisp upward arrow stem + chevron head
        path.MoveTo(X(12f), Y(20.2f));
        path.LineTo(X(12f), Y(11.5f));
        path.MoveTo(X(9.0f), Y(14.3f));
        path.LineTo(X(12f), Y(11.3f));
        path.LineTo(X(15.0f), Y(14.3f));

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: true);
    }

    /// <summary>
    /// Draws a crisp mini macOS folded-corner document vector glyph for file chips.
    /// </summary>
    public static void DrawDocumentGlyph(IMacCanvas canvas, MacRect bounds, MacColor color, float strokeWidth = 1.35f)
    {
        if (bounds.IsEmpty)
            return;

        float size = Math.Min(bounds.Width, bounds.Height);
        float scale = size / 24f;
        float ox = bounds.X + (bounds.Width - size) * 0.5f;
        float oy = bounds.Y + (bounds.Height - size) * 0.5f;

        float X(float v) => ox + v * scale;
        float Y(float v) => oy + v * scale;

        var path = new MacVectorPath();
        path.MoveTo(X(6.2f), Y(3.2f));
        path.LineTo(X(13.8f), Y(3.2f));
        path.LineTo(X(18.2f), Y(7.6f));
        path.LineTo(X(18.2f), Y(19.6f));
        path.CubicTo(X(18.2f), Y(20.5f), X(17.5f), Y(21.2f), X(16.6f), Y(21.2f));
        path.LineTo(X(7.4f), Y(21.2f));
        path.CubicTo(X(6.5f), Y(21.2f), X(5.8f), Y(20.5f), X(5.8f), Y(19.6f));
        path.LineTo(X(5.8f), Y(4.8f));
        path.CubicTo(X(5.8f), Y(3.9f), X(6.5f), Y(3.2f), X(7.4f), Y(3.2f));

        // Dog-ear fold
        path.MoveTo(X(13.5f), Y(3.4f));
        path.LineTo(X(13.5f), Y(7.8f));
        path.LineTo(X(18.0f), Y(7.8f));

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: true);
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static int ClassifySelectionChar(char c)
    {
        if (IsWordChar(c)) return 1;
        if (char.IsWhiteSpace(c)) return 2;
        return 3;
    }
}

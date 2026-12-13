using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Real SkiaSharp <see cref="SKFont"/> implementation of <see cref="IMacTextMeasurer"/> providing
/// exact Latin, CJK, and mixed-script text measurement, caret hit-testing, and multi-line wrapping
/// matching <see cref="SkiaMacCanvas"/> rendering.
/// </summary>
public sealed class SkiaTextMeasurer : IMacTextMeasurer
{
    private const string Ellipsis = "\u2026";
    private const float GeometryEpsilon = 0.001f;

    private readonly SkiaTypefaceCache _typefaceCache;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaTextMeasurer"/> backed by
    /// <see cref="SkiaTypefaceCache.Shared"/>.
    /// </summary>
    public static SkiaTextMeasurer Shared { get; } = new(SkiaTypefaceCache.Shared);

    /// <summary>
    /// Initializes a new <see cref="SkiaTextMeasurer"/> backed by <paramref name="typefaceCache"/>
    /// (defaults to <see cref="SkiaTypefaceCache.Shared"/>).
    /// </summary>
    public SkiaTextMeasurer(SkiaTypefaceCache? typefaceCache = null)
    {
        _typefaceCache = typefaceCache ?? SkiaTypefaceCache.Shared;
    }

    /// <summary>
    /// Registers <see cref="Shared"/> as <see cref="MacTextMetrics.CustomMeasurer"/> when no custom
    /// measurer has been configured yet.
    /// </summary>
    public static void EnsureRegistered()
    {
        MacTextMetrics.CustomMeasurer ??= Shared;
    }

    /// <inheritdoc />
    public float MeasureSingleLineWidth(string text, MacTextStyle style)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text))
        {
            return 0f;
        }

        using SKFont primaryFont = CreatePrimaryFont(style, text);
        return MeasureLineWidth(text, primaryFont, style);
    }

    /// <inheritdoc />
    public float MeasurePrefixWidth(string text, int length, MacTextStyle style)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text) || length <= 0)
        {
            return 0f;
        }

        int clamped = AlignToCodePointBoundary(text, Math.Min(length, text.Length));
        if (clamped <= 0)
        {
            return 0f;
        }

        // Resolve typeface using the full text context so prefix metrics match SkiaMacCanvas.DrawText(text).
        using SKFont primaryFont = CreatePrimaryFont(style, text);
        string prefix = clamped == text.Length ? text : text.Substring(0, clamped);
        return MeasureLineWidth(prefix, primaryFont, style);
    }

    /// <inheritdoc />
    public int HitTestCaretIndex(string text, float localX, MacTextStyle style)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text) || localX <= 0f || float.IsNaN(localX))
        {
            return 0;
        }

        if (float.IsPositiveInfinity(localX))
        {
            return text.Length;
        }

        using SKFont primaryFont = CreatePrimaryFont(style, text);
        float letterSpacing = style.LetterSpacing;
        bool hasLetterSpacing = Math.Abs(letterSpacing) >= GeometryEpsilon;
        float cursorX = 0f;
        int globalGlyphIndex = 0;

        if (!TryGetFallbackRuns(text, primaryFont, style, out List<TextRun>? runs) || runs is null)
        {
            float[] widths = primaryFont.GetGlyphWidths(text);
            int charIndex = 0;
            while (charIndex < text.Length)
            {
                int nextIndex = AdvanceOneCodePoint(text, charIndex);
                float glyphW = globalGlyphIndex < widths.Length
                    ? widths[globalGlyphIndex]
                    : primaryFont.MeasureText(text.Substring(charIndex, nextIndex - charIndex));
                float step = Math.Max(0f, glyphW + (hasLetterSpacing && globalGlyphIndex > 0 ? letterSpacing : 0f));
                if (localX < cursorX + (step * 0.5f))
                {
                    return charIndex;
                }

                cursorX += step;
                globalGlyphIndex++;
                charIndex = nextIndex;
            }

            return text.Length;
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        for (int r = 0; r < runs.Count; r++)
        {
            TextRun run = runs[r];
            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            SKFont? ownedRunFont = usePrimary ? null : CreateFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = ownedRunFont ?? primaryFont;
                float[] runWidths = activeFont.GetGlyphWidths(segment);
                int segOffset = 0;
                int localGlyphIndex = 0;

                while (segOffset < segment.Length)
                {
                    int nextSegOffset = AdvanceOneCodePoint(segment, segOffset);
                    float glyphW = localGlyphIndex < runWidths.Length
                        ? runWidths[localGlyphIndex]
                        : activeFont.MeasureText(segment.Substring(segOffset, nextSegOffset - segOffset));
                    float step = Math.Max(0f, glyphW + (hasLetterSpacing && globalGlyphIndex > 0 ? letterSpacing : 0f));
                    if (localX < cursorX + (step * 0.5f))
                    {
                        return run.Start + segOffset;
                    }

                    cursorX += step;
                    globalGlyphIndex++;
                    localGlyphIndex++;
                    segOffset = nextSegOffset;
                }
            }
            finally
            {
                ownedRunFont?.Dispose();
            }
        }

        return text.Length;
    }

    /// <inheritdoc />
    public MacSize Measure(string? text, MacTextStyle style, float maxWidth = float.PositiveInfinity)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        using SKFont primaryFont = CreatePrimaryFont(style, text);
        float lineHeight = ResolveLineHeight(primaryFont, style);

        if (string.IsNullOrEmpty(text))
        {
            return new MacSize(0f, lineHeight);
        }

        List<string> lines = LayoutTextLines(text!, primaryFont, style, maxWidth);
        if (lines.Count == 0)
        {
            return new MacSize(0f, lineHeight);
        }

        bool shouldTrim = !style.WordWrap &&
                          style.Trimming != MacTextTrimming.None &&
                          !float.IsPositiveInfinity(maxWidth) &&
                          !float.IsNaN(maxWidth) &&
                          maxWidth > 0f;

        float widest = 0f;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (shouldTrim)
            {
                line = TruncateLine(line, primaryFont, style, maxWidth, style.Trimming);
            }

            float width = MeasureLineWidth(line, primaryFont, style);
            if (width > widest)
            {
                widest = width;
            }
        }

        return new MacSize(widest, lines.Count * lineHeight);
    }

    internal SKFont CreatePrimaryFont(MacTextStyle style, string? sampleText)
    {
        SKTypeface typeface = _typefaceCache.Resolve(style.FontFamily, style.Weight, sampleText);
        return CreateFont(typeface, style.FontSize);
    }

    internal static SKFont CreateFont(SKTypeface typeface, float fontSize)
    {
        float safeSize = fontSize > 0f && !float.IsNaN(fontSize) && !float.IsInfinity(fontSize)
            ? fontSize
            : 13f;

        MacTextRenderingMode mode = MacTextMetrics.TextRenderingMode;
        SKFontEdging edging;
        SKFontHinting hinting;
        bool baselineSnap;

        switch (mode)
        {
            case MacTextRenderingMode.AntiAliasGridFit:
                edging = SKFontEdging.Antialias;
                hinting = SKFontHinting.Normal;
                baselineSnap = true;
                break;
            case MacTextRenderingMode.SmoothAntiAlias:
                edging = SKFontEdging.Antialias;
                hinting = SKFontHinting.Slight;
                baselineSnap = false;
                break;
            case MacTextRenderingMode.ClearTypeGridFit:
            case MacTextRenderingMode.Auto:
            default:
                edging = SKFontEdging.SubpixelAntialias;
                hinting = SKFontHinting.Normal;
                baselineSnap = true;
                break;
        }

        return new SKFont(typeface, safeSize)
        {
            Edging = edging,
            Subpixel = true,
            Hinting = hinting,
            BaselineSnap = baselineSnap
        };
    }

    internal static float ResolveLineHeight(SKFont font, MacTextStyle style)
    {
        if (style.LineHeight > 0f && !float.IsNaN(style.LineHeight) && !float.IsInfinity(style.LineHeight))
        {
            return style.LineHeight;
        }

        SKFontMetrics metrics = font.Metrics;
        float natural = (-metrics.Ascent) + metrics.Descent + Math.Max(0f, metrics.Leading);
        return natural > 0f ? natural : font.Size * 1.25f;
    }

    internal float MeasureLineWidth(string line, SKFont primaryFont, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(line))
        {
            return 0f;
        }

        float letterSpacing = style.LetterSpacing;
        bool hasLetterSpacing = Math.Abs(letterSpacing) >= GeometryEpsilon;

        if (!TryGetFallbackRuns(line, primaryFont, style, out List<TextRun>? runs) || runs is null)
        {
            if (!hasLetterSpacing)
            {
                if (SkiaHarfBuzzTextShaper.Shared.RequiresComplexShaping(line, style) &&
                    SkiaHarfBuzzTextShaper.Shared.TryMeasureShapedWidth(line, primaryFont, out float shapedWidth))
                {
                    return shapedWidth;
                }

                return Math.Max(0f, primaryFont.MeasureText(line));
            }

            float[] widths = primaryFont.GetGlyphWidths(line);
            return ComputeGlyphTotalWidth(widths, letterSpacing);
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float totalWidth = 0f;
        int totalGlyphs = 0;

        for (int r = 0; r < runs.Count; r++)
        {
            TextRun run = runs[r];
            string segment = line.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            SKFont? ownedRunFont = usePrimary ? null : CreateFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = ownedRunFont ?? primaryFont;
                if (!hasLetterSpacing)
                {
                    if (SkiaHarfBuzzTextShaper.Shared.RequiresComplexShaping(segment, style) &&
                        SkiaHarfBuzzTextShaper.Shared.TryMeasureShapedWidth(segment, activeFont, out float shapedSegmentWidth))
                    {
                        totalWidth += shapedSegmentWidth;
                    }
                    else
                    {
                        totalWidth += activeFont.MeasureText(segment);
                    }
                }
                else
                {
                    float[] widths = activeFont.GetGlyphWidths(segment);
                    for (int j = 0; j < widths.Length; j++)
                    {
                        totalWidth += widths[j];
                    }

                    totalGlyphs += widths.Length;
                }
            }
            finally
            {
                ownedRunFont?.Dispose();
            }
        }

        if (hasLetterSpacing && totalGlyphs > 1)
        {
            totalWidth += (totalGlyphs - 1) * letterSpacing;
        }

        return Math.Max(0f, totalWidth);
    }

    internal bool TryGetFallbackRuns(
        string text,
        SKFont primaryFont,
        MacTextStyle style,
        out List<TextRun>? runs)
    {
        runs = null;
        if (string.IsNullOrEmpty(text) || !HasMissingGlyphs(text, primaryFont))
        {
            return false;
        }

        List<TextRun> segmented = SegmentRuns(text, primaryFont, style);
        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        if (segmented.Count == 0 ||
            (segmented.Count == 1 && segmented[0].Typeface.Handle == primaryTypeface.Handle))
        {
            return false;
        }

        runs = segmented;
        return true;
    }

    internal List<string> LayoutTextLines(string text, SKFont primaryFont, MacTextStyle style, float maxWidth)
    {
        var result = new List<string>();
        bool shouldWrap = style.WordWrap &&
                          maxWidth > 0f &&
                          !float.IsPositiveInfinity(maxWidth) &&
                          !float.IsNaN(maxWidth);

        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            bool isEnd = i == text.Length;
            bool isNewLine = !isEnd && (text[i] == '\n' || text[i] == '\r');
            if (!isEnd && !isNewLine)
            {
                continue;
            }

            string paragraph = text.Substring(start, i - start);
            if (!shouldWrap || paragraph.Length == 0)
            {
                result.Add(paragraph);
            }
            else
            {
                WrapParagraph(paragraph, primaryFont, style, maxWidth, result);
            }

            if (!isEnd && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            start = i + 1;
        }

        return result;
    }

    internal string TruncateLine(
        string line,
        SKFont primaryFont,
        MacTextStyle style,
        float maxWidth,
        MacTextTrimming trimming)
    {
        if (string.IsNullOrEmpty(line) || trimming == MacTextTrimming.None)
        {
            return line;
        }

        if (MeasureLineWidth(line, primaryFont, style) <= maxWidth)
        {
            return line;
        }

        float ellipsisWidth = MeasureLineWidth(Ellipsis, primaryFont, style);
        if (ellipsisWidth >= maxWidth)
        {
            return maxWidth > 0f ? Ellipsis : string.Empty;
        }

        // Binary search for the longest prefix that fits with the trailing ellipsis.
        int low = 0;
        int high = line.Length;
        int bestLength = 0;

        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            int adjustedMid = AlignToCodePointBoundary(line, mid);
            string candidate = line.Substring(0, adjustedMid).TrimEnd() + Ellipsis;

            if (MeasureLineWidth(candidate, primaryFont, style) <= maxWidth)
            {
                bestLength = adjustedMid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        if (bestLength <= 0)
        {
            return Ellipsis;
        }

        if (trimming == MacTextTrimming.WordEllipsis)
        {
            int wordBreak = FindPreviousWordBoundary(line, bestLength);
            if (wordBreak > 0)
            {
                bestLength = wordBreak;
            }
        }

        string prefix = line.Substring(0, bestLength).TrimEnd();
        return prefix.Length == 0 ? Ellipsis : prefix + Ellipsis;
    }

    internal static float ComputeGlyphTotalWidth(float[] widths, float letterSpacing)
    {
        if (widths.Length == 0)
        {
            return 0f;
        }

        float total = 0f;
        for (int i = 0; i < widths.Length; i++)
        {
            total += widths[i];
        }

        if (widths.Length > 1)
        {
            total += (widths.Length - 1) * letterSpacing;
        }

        return Math.Max(0f, total);
    }

    internal static bool IsCjkChar(char ch) => ch >= 0x2E80;

    private void WrapParagraph(
        string paragraph,
        SKFont primaryFont,
        MacTextStyle style,
        float maxWidth,
        List<string> output)
    {
        if (MeasureLineWidth(paragraph, primaryFont, style) <= maxWidth)
        {
            output.Add(paragraph);
            return;
        }

        int beforeCount = output.Count;
        List<string> tokens = TokenizeForWrap(paragraph);
        string currentLine = string.Empty;

        for (int i = 0; i < tokens.Count; i++)
        {
            string token = tokens[i];
            if (currentLine.Length == 0 && IsAllWhitespace(token))
            {
                continue;
            }

            string candidate = currentLine.Length == 0 ? token : currentLine + token;
            if (MeasureLineWidth(candidate, primaryFont, style) <= maxWidth)
            {
                currentLine = candidate;
                continue;
            }

            if (currentLine.Length > 0)
            {
                output.Add(currentLine.TrimEnd());
                currentLine = string.Empty;
            }

            if (IsAllWhitespace(token))
            {
                continue;
            }

            if (MeasureLineWidth(token, primaryFont, style) <= maxWidth)
            {
                currentLine = token;
            }
            else
            {
                // Single token exceeds maxWidth (e.g., long URL/identifier): break cleanly by code point.
                BreakLongToken(token, primaryFont, style, maxWidth, output, out currentLine);
            }
        }

        if (currentLine.Length > 0)
        {
            output.Add(currentLine.TrimEnd());
        }
        else if (output.Count == beforeCount)
        {
            output.Add(string.Empty);
        }
    }

    private void BreakLongToken(
        string token,
        SKFont primaryFont,
        MacTextStyle style,
        float maxWidth,
        List<string> output,
        out string remainder)
    {
        int index = 0;
        while (index < token.Length)
        {
            int bestEnd = FindMaxFittingPrefix(token, index, primaryFont, style, maxWidth);
            if (bestEnd <= index)
            {
                bestEnd = AdvanceOneCodePoint(token, index);
            }

            string piece = token.Substring(index, bestEnd - index);
            index = bestEnd;

            if (index < token.Length)
            {
                output.Add(piece);
            }
            else
            {
                remainder = piece;
                return;
            }
        }

        remainder = string.Empty;
    }

    private int FindMaxFittingPrefix(
        string text,
        int startIndex,
        SKFont primaryFont,
        MacTextStyle style,
        float maxWidth)
    {
        int low = startIndex + 1;
        int high = text.Length;
        int best = startIndex;

        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            int adjusted = AlignToCodePointBoundary(text, mid);
            if (adjusted <= startIndex)
            {
                low = mid + 1;
                continue;
            }

            string sub = text.Substring(startIndex, adjusted - startIndex);
            if (MeasureLineWidth(sub, primaryFont, style) <= maxWidth)
            {
                best = adjusted;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return best;
    }

    private List<TextRun> SegmentRuns(string text, SKFont primaryFont, MacTextStyle style)
    {
        var runs = new List<TextRun>();
        if (text.Length == 0)
        {
            return runs;
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        SKTypeface currentTypeface = primaryTypeface;
        int runStart = 0;
        int charIndex = 0;

        while (charIndex < text.Length)
        {
            int nextIndex = AdvanceOneCodePoint(text, charIndex);
            int codePoint = DecodeCodePoint(text, charIndex, nextIndex);

            SKTypeface charTypeface;
            if (IsJoinerOrVariationSelector(codePoint))
            {
                // Keep Emoji ZWJ, ZWNJ, and variation selectors attached to the active run so
                // HarfBuzz receives intact grapheme clusters without splitting across typefaces.
                charTypeface = charIndex > 0 ? currentTypeface : primaryTypeface;
            }
            else if (IsIgnoredForFallback(codePoint) || primaryTypeface.ContainsGlyph(codePoint))
            {
                charTypeface = primaryTypeface;
            }
            else if (currentTypeface.Handle != primaryTypeface.Handle && currentTypeface.ContainsGlyph(codePoint))
            {
                charTypeface = currentTypeface;
            }
            else
            {
                string glyphText = text.Substring(charIndex, nextIndex - charIndex);
                SKTypeface fallback = _typefaceCache.Resolve(style.FontFamily, style.Weight, glyphText);
                charTypeface = fallback.ContainsGlyph(codePoint) ? fallback : primaryTypeface;
            }

            if (charIndex == 0)
            {
                currentTypeface = charTypeface;
                runStart = 0;
            }
            else if (charTypeface.Handle != currentTypeface.Handle)
            {
                runs.Add(new TextRun(runStart, charIndex - runStart, currentTypeface));
                currentTypeface = charTypeface;
                runStart = charIndex;
            }

            charIndex = nextIndex;
        }

        if (runStart < text.Length)
        {
            runs.Add(new TextRun(runStart, text.Length - runStart, currentTypeface));
        }

        return runs;
    }

    private static bool HasMissingGlyphs(string text, SKFont primaryFont)
    {
        if (text.Length == 0)
        {
            return false;
        }

        ushort[] glyphs = primaryFont.GetGlyphs(text);
        if (glyphs.Length == 0)
        {
            return false;
        }

        int charIndex = 0;
        int glyphIndex = 0;
        while (charIndex < text.Length && glyphIndex < glyphs.Length)
        {
            int nextIndex = AdvanceOneCodePoint(text, charIndex);
            if (glyphs[glyphIndex] == 0)
            {
                int codePoint = DecodeCodePoint(text, charIndex, nextIndex);
                if (!IsIgnoredForFallback(codePoint))
                {
                    return true;
                }
            }

            charIndex = nextIndex;
            glyphIndex++;
        }

        return false;
    }

    private static bool IsIgnoredForFallback(int codePoint) =>
        codePoint < 0x20 ||
        codePoint == 0x00AD ||
        codePoint == 0x200B ||
        codePoint == 0xFEFF ||
        IsJoinerOrVariationSelector(codePoint);

    private static bool IsJoinerOrVariationSelector(int codePoint) =>
        codePoint == 0x200C ||
        codePoint == 0x200D ||
        codePoint == 0x20E3 ||
        codePoint == 0xFE0E ||
        codePoint == 0xFE0F;

    private static List<string> TokenizeForWrap(string text)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                int start = i;
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                {
                    i++;
                }

                tokens.Add(text.Substring(start, i - start));
            }
            else if (IsCjkChar(c))
            {
                int next = AdvanceOneCodePoint(text, i);
                tokens.Add(text.Substring(i, next - i));
                i = next;
            }
            else
            {
                int start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && !IsCjkChar(text[i]))
                {
                    char current = text[i];
                    i = AdvanceOneCodePoint(text, i);
                    if (current == '-' && i < text.Length)
                    {
                        break;
                    }
                }

                tokens.Add(text.Substring(start, i - start));
            }
        }

        return tokens;
    }

    private static int FindPreviousWordBoundary(string text, int maxLength)
    {
        if (maxLength < text.Length && char.IsWhiteSpace(text[maxLength]))
        {
            return maxLength;
        }

        for (int i = maxLength - 1; i > 0; i--)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return i;
            }
        }

        return 0;
    }

    private static int AlignToCodePointBoundary(string text, int index)
    {
        if (index <= 0)
        {
            return 0;
        }

        if (index >= text.Length)
        {
            return text.Length;
        }

        // Avoid splitting a UTF-16 surrogate pair in half.
        if (char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
        {
            return index - 1;
        }

        return index;
    }

    private static int AdvanceOneCodePoint(string text, int index)
    {
        if (index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]))
        {
            return index + 2;
        }

        return index + 1;
    }

    private static int DecodeCodePoint(string text, int startIndex, int endIndex)
    {
        if (endIndex - startIndex == 2 &&
            char.IsHighSurrogate(text[startIndex]) &&
            char.IsLowSurrogate(text[startIndex + 1]))
        {
            return char.ConvertToUtf32(text[startIndex], text[startIndex + 1]);
        }

        return text[startIndex];
    }

    private static bool IsAllWhitespace(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (!char.IsWhiteSpace(value[i]))
            {
                return false;
            }
        }

        return true;
    }

    internal readonly struct TextRun
    {
        public TextRun(int start, int length, SKTypeface typeface)
        {
            Start = start;
            Length = length;
            Typeface = typeface;
        }

        public int Start { get; }
        public int Length { get; }
        public SKTypeface Typeface { get; }
    }
}

using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;

namespace MacUI.Sharp.Core;

/// <summary>
/// Text measurement service supporting pluggable real-font measurement via <see cref="CustomMeasurer"/>
/// with a deterministic SF Pro / CJK fallback estimator for headless layout and unit testing.
/// </summary>
public static class MacTextMetrics
{
    /// <summary>
    /// Optional real-font text measurer (for example backed by SkiaSharp <c>SKFont</c>).
    /// When set, all measurement and caret hit-testing methods delegate to this provider.
    /// </summary>
    public static IMacTextMeasurer? CustomMeasurer { get; set; }

    /// <summary>
    /// Controls text anti-aliasing and grid-fitting sharpness across Skia font creation and rendering.
    /// </summary>
    public static MacTextRenderingMode TextRenderingMode { get; set; } = MacTextRenderingMode.Auto;

    /// <summary>
    /// Optional complex-script text shaper (implemented via SkiaSharp.HarfBuzz) for ligatures,
    /// RTL/BiDi shaping, and Emoji ZWJ cluster analysis.
    /// </summary>
    public static IMacTextShaper? TextShaper { get; set; }

    public static float EstimateCharWidth(char c, float fontSize, MacFontWeight weight)
    {
        float weightFactor = weight >= MacFontWeight.SemiBold ? 1.045f : 1f;
        float ratio;

        if (c == ' ')
        {
            ratio = 0.29f;
        }
        else if (c == '\t')
        {
            ratio = 1.16f;
        }
        else if (c >= 0x2E80)
        {
            // CJK / full-width glyphs (calibrated for Microsoft YaHei UI & Noto Sans CJK)
            ratio = 1.08f;
        }
        else if (c == 'i' || c == 'l' || c == 'I' || c == 'j' || c == 't' || c == 'f' || c == 'r' ||
                 c == '.' || c == ',' || c == ':' || c == ';' || c == '!' || c == '|' || c == '\'' || c == '`')
        {
            ratio = 0.34f;
        }
        else if (c == 'm' || c == 'w' || c == 'M' || c == 'W' || c == '@' || c == '%')
        {
            ratio = 0.84f;
        }
        else if (char.IsUpper(c))
        {
            ratio = 0.67f;
        }
        else if (char.IsDigit(c))
        {
            ratio = 0.60f;
        }
        else
        {
            ratio = 0.56f;
        }

        return fontSize * ratio * weightFactor;
    }

    public static float MeasureSingleLineWidth(string text, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;

        IMacTextMeasurer? measurer = CustomMeasurer;
        if (measurer != null)
            return Math.Max(0f, measurer.MeasureSingleLineWidth(text, style));

        float width = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            width += EstimateCharWidth(text[i], style.FontSize, style.Weight);
            if (i > 0)
                width += style.LetterSpacing;
        }

        return Math.Max(0f, width);
    }

    public static float MeasurePrefixWidth(string text, int length, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(text) || length <= 0)
            return 0f;

        int clamped = Math.Min(length, text.Length);

        IMacTextMeasurer? measurer = CustomMeasurer;
        if (measurer != null)
            return Math.Max(0f, measurer.MeasurePrefixWidth(text, clamped, style));

        float width = 0f;
        for (int i = 0; i < clamped; i++)
        {
            width += EstimateCharWidth(text[i], style.FontSize, style.Weight);
            if (i > 0)
                width += style.LetterSpacing;
        }

        return Math.Max(0f, width);
    }

    public static int HitTestCaretIndex(string text, float localX, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(text) || localX <= 0f)
            return 0;

        IMacTextMeasurer? measurer = CustomMeasurer;
        if (measurer != null)
            return MathHelper.Clamp(measurer.HitTestCaretIndex(text, localX, style), 0, text.Length);

        float cursorX = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            float charW = EstimateCharWidth(text[i], style.FontSize, style.Weight) + (i > 0 ? style.LetterSpacing : 0f);
            if (localX < cursorX + charW * 0.5f)
                return i;
            cursorX += charW;
        }

        return text.Length;
    }

    public static MacSize Measure(string? text, MacTextStyle style, float maxWidth = float.PositiveInfinity)
    {
        IMacTextMeasurer? measurer = CustomMeasurer;
        if (measurer != null)
            return measurer.Measure(text, style, maxWidth);

        float lineHeight = style.LineHeight > 0f ? style.LineHeight : style.FontSize * 1.32f;
        if (string.IsNullOrEmpty(text))
            return new MacSize(0f, lineHeight);

        string normalized = text!.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] paragraphs = normalized.Split('\n');

        float maxLineWidth = 0f;
        int totalLines = 0;
        bool shouldWrap = style.WordWrap && !float.IsInfinity(maxWidth) && !float.IsNaN(maxWidth) && maxWidth > 1f;

        for (int p = 0; p < paragraphs.Length; p++)
        {
            string para = paragraphs[p];
            if (para.Length == 0)
            {
                totalLines++;
                continue;
            }

            if (!shouldWrap)
            {
                float w = MeasureSingleLineWidth(para, style);
                if (w > maxLineWidth) maxLineWidth = w;
                totalLines++;
                continue;
            }

            int cursor = 0;
            int paraLines = 0;

            while (cursor < para.Length)
            {
                float lineW = 0f;
                int lastBreakEnd = -1;
                float lastBreakWidth = 0f;
                int idx = cursor;

                while (idx < para.Length)
                {
                    char c = para[idx];
                    float charW = EstimateCharWidth(c, style.FontSize, style.Weight);
                    float advance = charW + (idx > cursor ? style.LetterSpacing : 0f);

                    if (idx > cursor && lineW + advance > maxWidth)
                    {
                        if (c == ' ' || c == '\t')
                        {
                            // Whitespace at wrap edge acts as a clean break without pushing preceding word down
                            lastBreakEnd = idx + 1;
                            lastBreakWidth = lineW;
                        }
                        break;
                    }

                    lineW += advance;
                    idx++;

                    if (c == ' ' || c == '\t')
                    {
                        lastBreakEnd = idx;
                        lastBreakWidth = Math.Max(0f, lineW - advance);
                    }
                    else if (c >= 0x2E80 || c == '-')
                    {
                        // CJK ideographs/full-width characters and hyphens wrap cleanly per character
                        lastBreakEnd = idx;
                        lastBreakWidth = lineW;
                    }
                    else if (idx < para.Length && para[idx] >= 0x2E80)
                    {
                        // Transition boundary from Latin to CJK is also a valid break opportunity
                        lastBreakEnd = idx;
                        lastBreakWidth = lineW;
                    }
                }

                if (idx >= para.Length)
                {
                    if (lineW > maxLineWidth) maxLineWidth = lineW;
                    paraLines++;
                    break;
                }

                int splitAt;
                float committedW;
                if (lastBreakEnd > cursor)
                {
                    splitAt = lastBreakEnd;
                    committedW = lastBreakWidth;
                }
                else
                {
                    splitAt = Math.Max(cursor + 1, idx);
                    committedW = lineW;
                }

                if (committedW > maxLineWidth) maxLineWidth = committedW;
                paraLines++;
                cursor = splitAt;

                // Trim leading spaces on wrapped continuation lines
                while (cursor < para.Length && para[cursor] == ' ')
                    cursor++;
            }

            totalLines += Math.Max(1, paraLines);
        }

        float finalW = shouldWrap ? Math.Min(maxWidth, maxLineWidth) : maxLineWidth;
        return new MacSize((float)Math.Ceiling(finalW) + 2f, (float)Math.Ceiling(Math.Max(1, totalLines) * lineHeight));
    }

    /// <summary>
    /// Measures a multi-style inline <see cref="MacFormattedText"/> sequence on top of <paramref name="baseStyle"/>,
    /// delegating span run width and font line-height queries through <see cref="MeasureSingleLineWidth"/> and
    /// <see cref="Measure"/> (including any registered <see cref="CustomMeasurer"/>), with extended grapheme-cluster-safe
    /// wrapping within <paramref name="maxWidth"/> and inter-line <paramref name="lineSpacing"/>.
    /// </summary>
    /// <param name="formattedText">Styled inline span sequence to measure.</param>
    /// <param name="baseStyle">Default base typography style inherited by each span.</param>
    /// <param name="maxWidth">Optional maximum line width before wrapping (defaults to unconstrained single-paragraph lines).</param>
    /// <param name="lineSpacing">Extra vertical spacing inserted between consecutive visual lines (in DIPs).</param>
    /// <returns>Bounding <see cref="MacSize"/> required to render <paramref name="formattedText"/>.</returns>
    public static MacSize MeasureFormattedText(
        MacFormattedText? formattedText,
        MacTextStyle baseStyle,
        float maxWidth = float.PositiveInfinity,
        float lineSpacing = 4f)
    {
        if (baseStyle == null)
            throw new ArgumentNullException(nameof(baseStyle));

        float baseLineHeight = ResolveEffectiveLineHeight(baseStyle);
        if (formattedText == null || formattedText.IsEmpty)
            return new MacSize(0f, baseLineHeight);

        float safeLineSpacing = float.IsNaN(lineSpacing) || float.IsInfinity(lineSpacing)
            ? 0f
            : Math.Max(0f, lineSpacing);
        bool shouldWrap = !float.IsInfinity(maxWidth) && !float.IsNaN(maxWidth) && maxWidth > 1f;

        float currentLineWidth = 0f;
        float trailingWhitespaceWidth = 0f;
        float currentLineHeight = baseLineHeight;
        bool currentLineHasContent = false;
        bool isWrappedContinuation = false;
        bool endedWithExplicitNewline = false;
        float maxLineWidth = 0f;
        float totalHeight = 0f;
        int lineCount = 0;

        void CommitLine(bool trimTrailingWhitespace)
        {
            float committedWidth = trimTrailingWhitespace
                ? Math.Max(0f, currentLineWidth - trailingWhitespaceWidth)
                : currentLineWidth;
            if (committedWidth > maxLineWidth)
                maxLineWidth = committedWidth;

            if (lineCount > 0)
                totalHeight += safeLineSpacing;

            totalHeight += currentLineHeight;
            lineCount++;

            currentLineWidth = 0f;
            trailingWhitespaceWidth = 0f;
            currentLineHeight = baseLineHeight;
            currentLineHasContent = false;
        }

        IReadOnlyList<MacTextSpan> spans = formattedText.Spans;
        for (int s = 0; s < spans.Count; s++)
        {
            MacTextSpan span = spans[s];
            if (span == null || string.IsNullOrEmpty(span.Text))
                continue;

            MacTextStyle style = span.ResolveStyle(baseStyle);
            float spanLineHeight = ResolveEffectiveLineHeight(style);
            float baselineAbs = float.IsNaN(span.BaselineOffset) || float.IsInfinity(span.BaselineOffset)
                ? 0f
                : Math.Abs(span.BaselineOffset);
            float spanRequiredHeight = spanLineHeight + baselineAbs;

            string text = span.Text;
            int segStart = 0;

            for (int i = 0; i <= text.Length; i++)
            {
                bool isEnd = i == text.Length;
                bool isNewline = !isEnd && (text[i] == '\n' || text[i] == '\r');
                if (!isEnd && !isNewline)
                    continue;

                if (i > segStart)
                {
                    string segment = (segStart == 0 && i == text.Length)
                        ? text
                        : text.Substring(segStart, i - segStart);

                    endedWithExplicitNewline = false;

                    if (!shouldWrap)
                    {
                        float segWidth = MeasureSingleLineWidth(segment, style);
                        currentLineWidth += segWidth;
                        UpdateTrailingWhitespaceWidth(segment, segWidth, style, ref trailingWhitespaceWidth);
                        if (spanRequiredHeight > currentLineHeight)
                            currentLineHeight = spanRequiredHeight;
                        currentLineHasContent = true;
                    }
                    else
                    {
                        bool needsContinuationTrim = isWrappedContinuation &&
                                                     !currentLineHasContent &&
                                                     IsHorizontalWhitespace(segment[0]);
                        if (!needsContinuationTrim)
                        {
                            float wholeWidth = MeasureSingleLineWidth(segment, style);
                            if (currentLineWidth + wholeWidth <= maxWidth)
                            {
                                currentLineWidth += wholeWidth;
                                UpdateTrailingWhitespaceWidth(segment, wholeWidth, style, ref trailingWhitespaceWidth);
                                if (spanRequiredHeight > currentLineHeight)
                                    currentLineHeight = spanRequiredHeight;
                                currentLineHasContent = true;
                                goto AfterSegment;
                            }
                        }

                        int cursor = 0;
                        while (cursor < segment.Length)
                        {
                            int tokenStart = cursor;
                            bool isWhitespace;

                            if (IsHorizontalWhitespace(segment[cursor]))
                            {
                                isWhitespace = true;
                                while (cursor < segment.Length && IsHorizontalWhitespace(segment[cursor]))
                                    cursor++;
                            }
                            else
                            {
                                isWhitespace = false;
                                MacGraphemeSlice firstSlice = MacGraphemeCluster.NextSlice(segment, cursor);
                                int firstEnd = firstSlice.EndIndex;
                                int firstCp = DecodeFirstCodePoint(segment, cursor, firstEnd);

                                if (firstSlice.ContainsEmojiPresentation || IsCjkOrWideBreakCodePoint(firstCp))
                                {
                                    cursor = firstEnd;
                                }
                                else
                                {
                                    cursor = firstEnd;
                                    bool endedOnHyphen = firstSlice.Length == 1 && segment[tokenStart] == '-';
                                    while (!endedOnHyphen && cursor < segment.Length && !IsHorizontalWhitespace(segment[cursor]))
                                    {
                                        MacGraphemeSlice nextSlice = MacGraphemeCluster.NextSlice(segment, cursor);
                                        int nextEnd = nextSlice.EndIndex;
                                        int nextCp = DecodeFirstCodePoint(segment, cursor, nextEnd);
                                        if (nextSlice.ContainsEmojiPresentation || IsCjkOrWideBreakCodePoint(nextCp))
                                            break;

                                        bool isHyphen = nextSlice.Length == 1 && segment[cursor] == '-';
                                        cursor = nextEnd;
                                        if (isHyphen)
                                            break;
                                    }
                                }
                            }

                            if (isWhitespace && isWrappedContinuation && !currentLineHasContent)
                                continue;

                            string token = (tokenStart == 0 && cursor == segment.Length)
                                ? segment
                                : segment.Substring(tokenStart, cursor - tokenStart);

                            float tokenWidth = MeasureSingleLineWidth(token, style);

                            if (currentLineHasContent && currentLineWidth + tokenWidth > maxWidth)
                            {
                                if (isWhitespace)
                                {
                                    CommitLine(trimTrailingWhitespace: true);
                                    isWrappedContinuation = true;
                                    continue;
                                }

                                CommitLine(trimTrailingWhitespace: true);
                                isWrappedContinuation = true;
                            }

                            if (!isWhitespace && tokenWidth > maxWidth)
                            {
                                int tokPos = 0;
                                while (tokPos < token.Length)
                                {
                                    int bestEnd = FindMaxFittingClusterPrefix(token, tokPos, style, maxWidth, out float pieceWidth);
                                    if (bestEnd <= tokPos)
                                    {
                                        bestEnd = MacGraphemeCluster.GetNextClusterEnd(token, tokPos);
                                        pieceWidth = MeasureSingleLineWidth(token.Substring(tokPos, bestEnd - tokPos), style);
                                    }

                                    currentLineWidth += pieceWidth;
                                    trailingWhitespaceWidth = 0f;
                                    if (spanRequiredHeight > currentLineHeight)
                                        currentLineHeight = spanRequiredHeight;
                                    currentLineHasContent = true;

                                    tokPos = bestEnd;
                                    if (tokPos < token.Length)
                                    {
                                        CommitLine(trimTrailingWhitespace: false);
                                        isWrappedContinuation = true;
                                    }
                                }
                            }
                            else
                            {
                                currentLineWidth += tokenWidth;
                                trailingWhitespaceWidth = isWhitespace ? trailingWhitespaceWidth + tokenWidth : 0f;
                                if (spanRequiredHeight > currentLineHeight)
                                    currentLineHeight = spanRequiredHeight;
                                currentLineHasContent = true;
                            }
                        }
                    }
                }

                AfterSegment:
                if (isNewline)
                {
                    CommitLine(trimTrailingWhitespace: false);
                    isWrappedContinuation = false;
                    endedWithExplicitNewline = true;

                    if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                        i++;
                    segStart = i + 1;
                }
            }
        }

        if (currentLineHasContent || endedWithExplicitNewline || lineCount == 0)
            CommitLine(trimTrailingWhitespace: false);

        float finalWidth = maxLineWidth <= 0f
            ? 0f
            : (shouldWrap ? Math.Min(maxWidth, (float)Math.Ceiling(maxLineWidth)) : (float)Math.Ceiling(maxLineWidth));

        return new MacSize(finalWidth, (float)Math.Ceiling(totalHeight));
    }

    private static float ResolveEffectiveLineHeight(MacTextStyle style)
    {
        if (style.LineHeight > 0f && !float.IsNaN(style.LineHeight) && !float.IsInfinity(style.LineHeight))
            return style.LineHeight;

        IMacTextMeasurer? measurer = CustomMeasurer;
        if (measurer != null)
        {
            float measured = measurer.Measure(string.Empty, style).Height;
            if (measured > 0f && !float.IsNaN(measured) && !float.IsInfinity(measured))
                return measured;
        }

        float fontSize = style.FontSize > 0f && !float.IsNaN(style.FontSize) && !float.IsInfinity(style.FontSize)
            ? style.FontSize
            : 13f;
        return fontSize * 1.32f;
    }

    private static void UpdateTrailingWhitespaceWidth(
        string segment,
        float segmentWidth,
        MacTextStyle style,
        ref float trailingWhitespaceWidth)
    {
        int trailingStart = segment.Length;
        while (trailingStart > 0 && IsHorizontalWhitespace(segment[trailingStart - 1]))
            trailingStart--;

        if (trailingStart == segment.Length)
        {
            trailingWhitespaceWidth = 0f;
        }
        else if (trailingStart == 0)
        {
            trailingWhitespaceWidth += segmentWidth;
        }
        else
        {
            trailingWhitespaceWidth = MeasureSingleLineWidth(segment.Substring(trailingStart), style);
        }
    }

    private static int FindMaxFittingClusterPrefix(
        string token,
        int startIndex,
        MacTextStyle style,
        float maxWidth,
        out float measuredWidth)
    {
        int pos = startIndex;
        int bestEnd = startIndex;
        measuredWidth = 0f;

        while (pos < token.Length)
        {
            int next = MacGraphemeCluster.GetNextClusterEnd(token, pos);
            if (next <= pos)
                break;

            string candidate = token.Substring(startIndex, next - startIndex);
            float candidateWidth = MeasureSingleLineWidth(candidate, style);
            if (candidateWidth <= maxWidth)
            {
                bestEnd = next;
                measuredWidth = candidateWidth;
                pos = next;
            }
            else
            {
                break;
            }
        }

        return bestEnd;
    }

    private static bool IsHorizontalWhitespace(char c) => c == ' ' || c == '\t';

    private static int DecodeFirstCodePoint(string text, int startIndex, int endIndex)
    {
        if (endIndex - startIndex >= 2 &&
            char.IsHighSurrogate(text[startIndex]) &&
            char.IsLowSurrogate(text[startIndex + 1]))
        {
            return char.ConvertToUtf32(text[startIndex], text[startIndex + 1]);
        }

        return text[startIndex];
    }

    private static bool IsCjkOrWideBreakCodePoint(int cp) =>
        (cp >= 0x2E80 && cp <= 0x9FFF) ||
        (cp >= 0xF900 && cp <= 0xFAFF) ||
        (cp >= 0xFE30 && cp <= 0xFE6F) ||
        (cp >= 0xFF00 && cp <= 0xFFEF) ||
        (cp >= 0x20000 && cp <= 0x3FFFF);
}

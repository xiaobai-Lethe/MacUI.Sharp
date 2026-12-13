using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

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
}

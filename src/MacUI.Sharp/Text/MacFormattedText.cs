using System;
using System.Collections.Generic;
using System.Text;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Text;

/// <summary>
/// Represents a single styled inline run inside a <see cref="MacFormattedText"/> paragraph.
/// </summary>
public sealed record MacTextSpan(
    string Text,
    MacTextStyle? StyleOverride = null,
    MacColor? Foreground = null,
    MacColor? Background = null,
    MacFontWeight? Weight = null,
    MacFontSlant? Slant = null,
    float? FontSize = null,
    string? FontFamily = null,
    MacTextDecorations? Decorations = null,
    float BaselineOffset = 0f,
    object? Tag = null)
{
    /// <summary>
    /// Resolves this span's effective <see cref="MacTextStyle"/> on top of <paramref name="baseStyle"/>.
    /// </summary>
    public MacTextStyle ResolveStyle(MacTextStyle baseStyle)
    {
        if (baseStyle == null)
            throw new ArgumentNullException(nameof(baseStyle));

        MacTextStyle effective = StyleOverride ?? baseStyle;

        if (FontFamily == null &&
            !FontSize.HasValue &&
            !Weight.HasValue &&
            !Slant.HasValue &&
            !Foreground.HasValue &&
            !Decorations.HasValue)
        {
            return effective;
        }

        return effective with
        {
            FontFamily = FontFamily ?? effective.FontFamily,
            FontSize = FontSize ?? effective.FontSize,
            Weight = Weight ?? effective.Weight,
            Slant = Slant ?? effective.Slant,
            Color = Foreground ?? effective.Color,
            Decorations = Decorations ?? effective.Decorations
        };
    }
}

/// <summary>
/// Composable multi-style inline text sequence supporting mixed weights, slants, colors,
/// backgrounds, decorations, baseline offsets, and clickable link tags.
/// </summary>
public sealed class MacFormattedText
{
    private readonly List<MacTextSpan> _spans = new();

    public MacFormattedText()
    {
    }

    public MacFormattedText(IEnumerable<MacTextSpan> spans)
    {
        if (spans == null)
            throw new ArgumentNullException(nameof(spans));
        foreach (MacTextSpan span in spans)
        {
            if (span != null && !string.IsNullOrEmpty(span.Text))
                _spans.Add(span);
        }
    }

    public IReadOnlyList<MacTextSpan> Spans => _spans;

    public bool IsEmpty => _spans.Count == 0;

    /// <summary>
    /// Concatenated plain-text content of all spans in logical order.
    /// </summary>
    public string PlainText
    {
        get
        {
            if (_spans.Count == 0)
                return string.Empty;
            if (_spans.Count == 1)
                return _spans[0].Text;

            var sb = new StringBuilder();
            for (int i = 0; i < _spans.Count; i++)
                sb.Append(_spans[i].Text);
            return sb.ToString();
        }
    }

    public MacFormattedText Append(MacTextSpan span)
    {
        if (span == null)
            throw new ArgumentNullException(nameof(span));
        if (!string.IsNullOrEmpty(span.Text))
            _spans.Add(span);
        return this;
    }

    public MacFormattedText Append(
        string text,
        MacColor? foreground = null,
        MacColor? background = null,
        MacFontWeight? weight = null,
        MacFontSlant? slant = null,
        float? fontSize = null,
        string? fontFamily = null,
        MacTextDecorations? decorations = null,
        float baselineOffset = 0f,
        object? tag = null)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _spans.Add(new MacTextSpan(
                text,
                Foreground: foreground,
                Background: background,
                Weight: weight,
                Slant: slant,
                FontSize: fontSize,
                FontFamily: fontFamily,
                Decorations: decorations,
                BaselineOffset: baselineOffset,
                Tag: tag));
        }

        return this;
    }

    public MacFormattedText AppendBold(string text, MacColor? foreground = null) =>
        Append(text, foreground: foreground, weight: MacFontWeight.Bold);

    public MacFormattedText AppendItalic(string text, MacColor? foreground = null) =>
        Append(text, foreground: foreground, slant: MacFontSlant.Italic);

    public MacFormattedText AppendUnderline(string text, MacColor? foreground = null) =>
        Append(text, foreground: foreground, decorations: MacTextDecorations.Underline);

    public MacFormattedText AppendStrikethrough(string text, MacColor? foreground = null) =>
        Append(text, foreground: foreground, decorations: MacTextDecorations.Strikethrough);

    public MacFormattedText AppendCode(string text, MacColor? foreground = null, MacColor? background = null, string fontFamily = "JetBrains Mono") =>
        Append(text, foreground: foreground, background: background, fontFamily: fontFamily);

    public MacFormattedText AppendLink(string text, string url, MacColor? linkColor = null) =>
        Append(text, foreground: linkColor, decorations: MacTextDecorations.Underline, tag: url);

    public MacFormattedText Clear()
    {
        _spans.Clear();
        return this;
    }
}

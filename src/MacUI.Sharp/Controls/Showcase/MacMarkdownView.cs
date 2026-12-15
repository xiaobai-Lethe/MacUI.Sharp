using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Structural block kinds produced by <see cref="MacMarkdownParser"/> and rendered natively by <see cref="MacMarkdownView"/>.
/// </summary>
public enum MacMarkdownBlockKind
{
    Heading1 = 0,
    Heading2 = 1,
    Heading3 = 2,
    Paragraph = 3,
    CodeBlock = 4,
    BlockQuote = 5,
    BulletList = 6,
    NumberedList = 7,
    HorizontalRule = 8,
    Table = 9,
    Heading4 = 10,
    Heading5 = 11,
    Heading6 = 12,
    TaskList = 13
}

/// <summary>
/// Immutable task item entry inside a GFM task list (<c>- [ ]</c> / <c>- [x]</c>).
/// </summary>
public sealed record MacMarkdownTaskItem(
    string Text,
    bool IsChecked);

/// <summary>
/// Immutable structural block node parsed from Markdown source text.
/// </summary>
public sealed record MacMarkdownBlock(
    MacMarkdownBlockKind Kind,
    string Text,
    string? Language = null,
    IReadOnlyList<string>? Items = null,
    IReadOnlyList<IReadOnlyList<string>>? TableRows = null,
    IReadOnlyList<MacMarkdownTaskItem>? TaskItems = null);

/// <summary>
/// Inline formatting span kinds supported inside paragraphs, headings, lists, blockquotes, and table cells.
/// </summary>
public enum MacMarkdownInlineKind
{
    Plain = 0,
    Bold = 1,
    Italic = 2,
    Code = 3,
    Link = 4,
    BoldItalic = 5,
    Strikethrough = 6
}

/// <summary>
/// Immutable inline text span produced by <see cref="MacMarkdownParser.ParseInlines(string?)"/>.
/// </summary>
public sealed record MacMarkdownInlineSpan(
    MacMarkdownInlineKind Kind,
    string Text,
    string? Url = null);

/// <summary>
/// Zero-dependency, pure-C# Markdown parser supporting ATX headings (<c>#</c>–<c>######</c>),
/// paragraphs with inline code/bold/italic/bold-italic/strikethrough/links, fenced code blocks with language tags,
/// blockquotes, GFM task lists (<c>- [ ]</c>/<c>- [x]</c>), bullet and numbered lists, horizontal rules, and GFM pipe tables.
/// </summary>
public static class MacMarkdownParser
{
    /// <summary>
    /// Parses Markdown source text into an ordered sequence of <see cref="MacMarkdownBlock"/> nodes.
    /// </summary>
    public static IReadOnlyList<MacMarkdownBlock> Parse(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return Array.Empty<MacMarkdownBlock>();

        string normalized = markdown!.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] lines = normalized.Split('\n');
        var blocks = new List<MacMarkdownBlock>();

        int i = 0;
        while (i < lines.Length)
        {
            string line = lines[i];
            string trimmed = line.Trim();

            if (trimmed.Length == 0)
            {
                i++;
                continue;
            }

            // 1. Fenced code block (```lang or ~~~lang)
            if (TryParseFenceStart(line, out char fenceChar, out int fenceLen, out string? language))
            {
                i++;
                var codeBuilder = new StringBuilder();
                bool firstLine = true;

                while (i < lines.Length)
                {
                    if (IsFenceEnd(lines[i], fenceChar, fenceLen))
                    {
                        i++;
                        break;
                    }

                    if (!firstLine)
                        codeBuilder.Append('\n');
                    codeBuilder.Append(lines[i]);
                    firstLine = false;
                    i++;
                }

                blocks.Add(new MacMarkdownBlock(
                    MacMarkdownBlockKind.CodeBlock,
                    codeBuilder.ToString(),
                    Language: language));
                continue;
            }

            // 2. Horizontal rule (---, ***, ___) — checked before bullet lists
            if (IsHorizontalRule(trimmed))
            {
                blocks.Add(new MacMarkdownBlock(MacMarkdownBlockKind.HorizontalRule, string.Empty));
                i++;
                continue;
            }

            // 3. ATX Heading (# .. ######)
            if (TryParseHeading(trimmed, out MacMarkdownBlockKind headingKind, out string headingText))
            {
                blocks.Add(new MacMarkdownBlock(headingKind, headingText));
                i++;
                continue;
            }

            // 4. Blockquote (> ...)
            if (IsBlockQuoteLine(line))
            {
                var quoteLines = new List<string>();
                while (i < lines.Length && IsBlockQuoteLine(lines[i]))
                {
                    quoteLines.Add(StripBlockQuoteMarker(lines[i]));
                    i++;
                }

                blocks.Add(new MacMarkdownBlock(
                    MacMarkdownBlockKind.BlockQuote,
                    string.Join("\n", quoteLines).Trim()));
                continue;
            }

            // 5. GFM Pipe Table (header line + delimiter row + data rows)
            if (i + 1 < lines.Length && IsTableStart(lines[i], lines[i + 1]))
            {
                List<string> headerCells = ParseTableRow(lines[i]);
                int columnCount = headerCells.Count;
                var rows = new List<IReadOnlyList<string>> { headerCells };

                i += 2; // skip header + delimiter
                while (i < lines.Length)
                {
                    string rowLine = lines[i];
                    string rowTrimmed = rowLine.Trim();
                    if (rowTrimmed.Length == 0 ||
                        rowTrimmed.IndexOf('|') < 0 ||
                        TryParseFenceStart(rowLine, out _, out _, out _) ||
                        IsHorizontalRule(rowTrimmed) ||
                        TryParseHeading(rowTrimmed, out _, out _))
                    {
                        break;
                    }

                    List<string> cells = ParseTableRow(rowLine);
                    while (cells.Count < columnCount)
                    {
                        cells.Add(string.Empty);
                    }

                    rows.Add(cells);
                    i++;
                }

                blocks.Add(new MacMarkdownBlock(
                    MacMarkdownBlockKind.Table,
                    string.Empty,
                    TableRows: rows));
                continue;
            }

            // 6. GFM Task list (- [ ] / - [x] / - [X]) — checked before plain bullet lists
            if (TryParseTaskItem(line, out bool firstChecked, out string firstTaskText))
            {
                var taskItems = new List<MacMarkdownTaskItem> { new(firstTaskText, firstChecked) };
                var itemTexts = new List<string> { firstTaskText };
                i++;

                while (i < lines.Length)
                {
                    string nextLine = lines[i];
                    string nextTrimmed = nextLine.Trim();
                    if (nextTrimmed.Length == 0)
                        break;

                    if (TryParseTaskItem(nextLine, out bool nextChecked, out string nextTaskText))
                    {
                        taskItems.Add(new MacMarkdownTaskItem(nextTaskText, nextChecked));
                        itemTexts.Add(nextTaskText);
                        i++;
                    }
                    else if (IsIndentedContinuation(nextLine) && !IsBlockBoundary(lines, i))
                    {
                        int lastIdx = taskItems.Count - 1;
                        MacMarkdownTaskItem prev = taskItems[lastIdx];
                        string merged = prev.Text.Length > 0 ? prev.Text + " " + nextTrimmed : nextTrimmed;
                        taskItems[lastIdx] = prev with { Text = merged };
                        itemTexts[lastIdx] = merged;
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                blocks.Add(new MacMarkdownBlock(
                    MacMarkdownBlockKind.TaskList,
                    string.Join("\n", itemTexts),
                    Items: itemTexts,
                    TaskItems: taskItems));
                continue;
            }

            // 7. Bullet list (-, *, +)
            if (TryParseBulletItem(line, out string firstBullet))
            {
                var items = new List<string> { firstBullet };
                i++;

                while (i < lines.Length)
                {
                    string nextLine = lines[i];
                    string nextTrimmed = nextLine.Trim();
                    if (nextTrimmed.Length == 0)
                        break;

                    if (TryParseTaskItem(nextLine, out _, out _))
                        break;

                    if (TryParseBulletItem(nextLine, out string nextBullet))
                    {
                        items.Add(nextBullet);
                        i++;
                    }
                    else if (IsIndentedContinuation(nextLine) && !IsBlockBoundary(lines, i))
                    {
                        items[items.Count - 1] = items[items.Count - 1] + " " + nextTrimmed;
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                blocks.Add(new MacMarkdownBlock(
                    MacMarkdownBlockKind.BulletList,
                    string.Join("\n", items),
                    Items: items));
                continue;
            }

            // 8. Numbered list (1. item)
            if (TryParseNumberedItem(line, out string firstNumbered))
            {
                var items = new List<string> { firstNumbered };
                i++;

                while (i < lines.Length)
                {
                    string nextLine = lines[i];
                    string nextTrimmed = nextLine.Trim();
                    if (nextTrimmed.Length == 0)
                        break;

                    if (TryParseNumberedItem(nextLine, out string nextNumbered))
                    {
                        items.Add(nextNumbered);
                        i++;
                    }
                    else if (IsIndentedContinuation(nextLine) && !IsBlockBoundary(lines, i))
                    {
                        items[items.Count - 1] = items[items.Count - 1] + " " + nextTrimmed;
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                blocks.Add(new MacMarkdownBlock(
                    MacMarkdownBlockKind.NumberedList,
                    string.Join("\n", items),
                    Items: items));
                continue;
            }

            // 9. Paragraph (join consecutive soft-wrapped lines until blank line or next block)
            var paraBuilder = new StringBuilder();
            while (i < lines.Length)
            {
                string current = lines[i];
                string currentTrim = current.Trim();
                if (currentTrim.Length == 0)
                    break;

                if (paraBuilder.Length > 0 && IsBlockBoundary(lines, i))
                    break;

                if (paraBuilder.Length > 0)
                    paraBuilder.Append(' ');
                paraBuilder.Append(currentTrim);
                i++;
            }

            if (paraBuilder.Length > 0)
            {
                blocks.Add(new MacMarkdownBlock(MacMarkdownBlockKind.Paragraph, paraBuilder.ToString()));
            }
        }

        return blocks;
    }

    /// <summary>
    /// Tokenizes inline Markdown syntax (<c>`code`</c>, <c>***bold italic***</c>, <c>**bold**</c>,
    /// <c>*italic*</c>/<c>_italic_</c>, <c>~~strikethrough~~</c>, and <c>[label](url)</c>)
    /// into ordered <see cref="MacMarkdownInlineSpan"/> elements.
    /// </summary>
    public static IReadOnlyList<MacMarkdownInlineSpan> ParseInlines(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return Array.Empty<MacMarkdownInlineSpan>();

        string source = text!;
        var spans = new List<MacMarkdownInlineSpan>();
        var plain = new StringBuilder();
        int i = 0;

        void FlushPlain()
        {
            if (plain.Length > 0)
            {
                spans.Add(new MacMarkdownInlineSpan(MacMarkdownInlineKind.Plain, plain.ToString()));
                plain.Length = 0;
            }
        }

        while (i < source.Length)
        {
            char ch = source[i];

            // Backslash escape for punctuation
            if (ch == '\\' && i + 1 < source.Length && IsEscapable(source[i + 1]))
            {
                plain.Append(source[i + 1]);
                i += 2;
                continue;
            }

            // Inline code span: `code` or ``code``
            if (ch == '`')
            {
                int tickCount = 0;
                while (i + tickCount < source.Length && source[i + tickCount] == '`')
                    tickCount++;

                int contentStart = i + tickCount;
                int closeIdx = FindClosingBackticks(source, contentStart, tickCount);
                if (closeIdx > contentStart)
                {
                    FlushPlain();
                    string code = source.Substring(contentStart, closeIdx - contentStart);
                    if (code.Length >= 2 && code[0] == ' ' && code[code.Length - 1] == ' ')
                        code = code.Substring(1, code.Length - 2);
                    spans.Add(new MacMarkdownInlineSpan(MacMarkdownInlineKind.Code, code));
                    i = closeIdx + tickCount;
                    continue;
                }
            }

            // Link: [label](url)
            if (ch == '[' && TryParseLink(source, i, out string label, out string url, out int nextIdx))
            {
                FlushPlain();
                spans.Add(new MacMarkdownInlineSpan(MacMarkdownInlineKind.Link, label, url));
                i = nextIdx;
                continue;
            }

            // GFM Strikethrough: ~~deleted~~
            if (ch == '~' &&
                i + 2 < source.Length &&
                source[i + 1] == '~' &&
                !char.IsWhiteSpace(source[i + 2]) &&
                source[i + 2] != '~')
            {
                int closeIdx = FindClosingMultiMarker(source, i + 2, '~', count: 2, requireWordBoundary: false);
                if (closeIdx > i + 2)
                {
                    FlushPlain();
                    string strikeText = source.Substring(i + 2, closeIdx - (i + 2));
                    spans.Add(new MacMarkdownInlineSpan(MacMarkdownInlineKind.Strikethrough, strikeText));
                    i = closeIdx + 2;
                    continue;
                }
            }

            // Bold + Italic: ***text*** or ___text___
            if ((ch == '*' || ch == '_') &&
                i + 3 < source.Length &&
                source[i + 1] == ch &&
                source[i + 2] == ch &&
                !char.IsWhiteSpace(source[i + 3]) &&
                source[i + 3] != ch &&
                (ch == '*' || i == 0 || !IsAsciiAlphaNumeric(source[i - 1])))
            {
                int closeIdx = FindClosingMultiMarker(source, i + 3, ch, count: 3, requireWordBoundary: ch == '_');
                if (closeIdx > i + 3)
                {
                    FlushPlain();
                    string boldItalicText = source.Substring(i + 3, closeIdx - (i + 3));
                    spans.Add(new MacMarkdownInlineSpan(MacMarkdownInlineKind.BoldItalic, boldItalicText));
                    i = closeIdx + 3;
                    continue;
                }
            }

            // Bold: **text** or __text__ (also unwraps **_text_** and __*text*__ into BoldItalic)
            if ((ch == '*' || ch == '_') &&
                i + 2 < source.Length &&
                source[i + 1] == ch &&
                !char.IsWhiteSpace(source[i + 2]) &&
                source[i + 2] != ch &&
                (ch == '*' || i == 0 || !IsAsciiAlphaNumeric(source[i - 1])))
            {
                int closeIdx = FindClosingMultiMarker(source, i + 2, ch, count: 2, requireWordBoundary: ch == '_');
                if (closeIdx > i + 2)
                {
                    FlushPlain();
                    string boldText = source.Substring(i + 2, closeIdx - (i + 2));
                    char innerAlt = ch == '*' ? '_' : '*';
                    if (boldText.Length >= 3 &&
                        boldText[0] == innerAlt &&
                        boldText[boldText.Length - 1] == innerAlt &&
                        !char.IsWhiteSpace(boldText[1]) &&
                        !char.IsWhiteSpace(boldText[boldText.Length - 2]) &&
                        boldText[1] != innerAlt &&
                        boldText[boldText.Length - 2] != innerAlt &&
                        FindSingleDelimiterClose(boldText, 1, innerAlt, requireWordBoundary: innerAlt == '_') == boldText.Length - 1)
                    {
                        spans.Add(new MacMarkdownInlineSpan(
                            MacMarkdownInlineKind.BoldItalic,
                            boldText.Substring(1, boldText.Length - 2)));
                    }
                    else
                    {
                        spans.Add(new MacMarkdownInlineSpan(MacMarkdownInlineKind.Bold, boldText));
                    }

                    i = closeIdx + 2;
                    continue;
                }
            }

            // Italic: *text* or _text_ (also unwraps *__text__* and _**text**_ into BoldItalic)
            if ((ch == '*' || ch == '_') &&
                i + 1 < source.Length &&
                !char.IsWhiteSpace(source[i + 1]) &&
                source[i + 1] != ch &&
                (ch == '*' || i == 0 || !IsAsciiAlphaNumeric(source[i - 1])))
            {
                int closeIdx = FindSingleDelimiterClose(source, i + 1, ch, requireWordBoundary: ch == '_');
                if (closeIdx > i + 1)
                {
                    FlushPlain();
                    string italicText = source.Substring(i + 1, closeIdx - (i + 1));
                    char innerAlt = ch == '*' ? '_' : '*';
                    if (italicText.Length >= 5 &&
                        italicText[0] == innerAlt &&
                        italicText[1] == innerAlt &&
                        italicText[italicText.Length - 2] == innerAlt &&
                        italicText[italicText.Length - 1] == innerAlt &&
                        !char.IsWhiteSpace(italicText[2]) &&
                        !char.IsWhiteSpace(italicText[italicText.Length - 3]) &&
                        italicText[2] != innerAlt &&
                        FindClosingMultiMarker(italicText, 2, innerAlt, count: 2, requireWordBoundary: innerAlt == '_') == italicText.Length - 2)
                    {
                        spans.Add(new MacMarkdownInlineSpan(
                            MacMarkdownInlineKind.BoldItalic,
                            italicText.Substring(2, italicText.Length - 4)));
                    }
                    else
                    {
                        spans.Add(new MacMarkdownInlineSpan(MacMarkdownInlineKind.Italic, italicText));
                    }

                    i = closeIdx + 1;
                    continue;
                }
            }

            plain.Append(ch);
            i++;
        }

        FlushPlain();
        return spans;
    }

    private static bool TryParseFenceStart(string line, out char fenceChar, out int fenceLen, out string? language)
    {
        fenceChar = '\0';
        fenceLen = 0;
        language = null;

        int pos = SkipUpToThreeSpaces(line);
        if (pos >= line.Length)
            return false;

        char ch = line[pos];
        if (ch != '`' && ch != '~')
            return false;

        int count = 0;
        while (pos + count < line.Length && line[pos + count] == ch)
            count++;

        if (count < 3)
            return false;

        string info = line.Substring(pos + count).Trim();
        // Backtick info strings cannot contain backticks per CommonMark
        if (ch == '`' && info.IndexOf('`') >= 0)
            return false;

        fenceChar = ch;
        fenceLen = count;
        if (info.Length > 0)
        {
            int spaceIdx = info.IndexOfAny(new[] { ' ', '\t' });
            language = spaceIdx > 0 ? info.Substring(0, spaceIdx) : info;
        }

        return true;
    }

    private static bool IsFenceEnd(string line, char fenceChar, int minLen)
    {
        int pos = SkipUpToThreeSpaces(line);
        int count = 0;
        while (pos + count < line.Length && line[pos + count] == fenceChar)
            count++;

        if (count < minLen)
            return false;

        for (int i = pos + count; i < line.Length; i++)
        {
            if (line[i] != ' ' && line[i] != '\t')
                return false;
        }

        return true;
    }

    private static bool IsHorizontalRule(string trimmed)
    {
        if (trimmed.Length < 3)
            return false;

        char marker = trimmed[0];
        if (marker != '-' && marker != '*' && marker != '_')
            return false;

        int count = 0;
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (c == marker)
                count++;
            else if (c != ' ' && c != '\t')
                return false;
        }

        return count >= 3;
    }

    private static bool TryParseHeading(string trimmed, out MacMarkdownBlockKind kind, out string text)
    {
        kind = MacMarkdownBlockKind.Heading1;
        text = string.Empty;

        int hashes = 0;
        while (hashes < trimmed.Length && hashes < 6 && trimmed[hashes] == '#')
            hashes++;

        if (hashes == 0)
            return false;

        if (hashes < trimmed.Length && trimmed[hashes] != ' ' && trimmed[hashes] != '\t')
            return false;

        string raw = hashes < trimmed.Length ? trimmed.Substring(hashes).Trim() : string.Empty;
        // Strip optional closing ATX hashes preceded by space
        int end = raw.Length;
        while (end > 0 && raw[end - 1] == '#')
            end--;
        if (end < raw.Length && (end == 0 || raw[end - 1] == ' ' || raw[end - 1] == '\t'))
        {
            raw = raw.Substring(0, end).TrimEnd();
        }

        kind = hashes switch
        {
            1 => MacMarkdownBlockKind.Heading1,
            2 => MacMarkdownBlockKind.Heading2,
            3 => MacMarkdownBlockKind.Heading3,
            4 => MacMarkdownBlockKind.Heading4,
            5 => MacMarkdownBlockKind.Heading5,
            _ => MacMarkdownBlockKind.Heading6
        };
        text = raw;
        return true;
    }

    private static bool IsBlockQuoteLine(string line)
    {
        int pos = SkipUpToThreeSpaces(line);
        return pos < line.Length && line[pos] == '>';
    }

    private static string StripBlockQuoteMarker(string line)
    {
        int pos = SkipUpToThreeSpaces(line);
        if (pos < line.Length && line[pos] == '>')
        {
            pos++;
            if (pos < line.Length && line[pos] == ' ')
                pos++;
        }

        return pos < line.Length ? line.Substring(pos) : string.Empty;
    }

    internal static bool TryParseTaskPrefix(string rawItem, out bool isChecked, out string itemText)
    {
        isChecked = false;
        itemText = string.Empty;

        if (string.IsNullOrEmpty(rawItem) || rawItem.Length < 3 || rawItem[0] != '[' || rawItem[2] != ']')
            return false;

        char state = rawItem[1];
        if (state == ' ')
        {
            isChecked = false;
        }
        else if (state == 'x' || state == 'X')
        {
            isChecked = true;
        }
        else
        {
            return false;
        }

        if (rawItem.Length == 3)
        {
            itemText = string.Empty;
            return true;
        }

        if (rawItem[3] != ' ' && rawItem[3] != '\t')
            return false;

        itemText = rawItem.Substring(4).Trim();
        return true;
    }

    private static bool TryParseTaskItem(string line, out bool isChecked, out string itemText)
    {
        isChecked = false;
        itemText = string.Empty;
        return TryParseBulletItem(line, out string rawItem) &&
               TryParseTaskPrefix(rawItem, out isChecked, out itemText);
    }

    private static bool TryParseBulletItem(string line, out string itemText)
    {
        itemText = string.Empty;
        int pos = 0;
        while (pos < line.Length && (line[pos] == ' ' || line[pos] == '\t'))
            pos++;

        if (pos + 1 >= line.Length)
            return false;

        char ch = line[pos];
        if ((ch == '-' || ch == '*' || ch == '+') && (line[pos + 1] == ' ' || line[pos + 1] == '\t'))
        {
            itemText = line.Substring(pos + 2).Trim();
            return true;
        }

        return false;
    }

    private static bool TryParseNumberedItem(string line, out string itemText)
    {
        itemText = string.Empty;
        int pos = 0;
        while (pos < line.Length && (line[pos] == ' ' || line[pos] == '\t'))
            pos++;

        int digitStart = pos;
        while (pos < line.Length && char.IsDigit(line[pos]))
            pos++;

        if (pos == digitStart || pos + 1 >= line.Length)
            return false;

        char sep = line[pos];
        if ((sep == '.' || sep == ')') && (line[pos + 1] == ' ' || line[pos + 1] == '\t'))
        {
            itemText = line.Substring(pos + 2).Trim();
            return true;
        }

        return false;
    }

    private static bool IsTableStart(string headerLine, string delimiterLine)
    {
        if (headerLine.IndexOf('|') < 0 || delimiterLine.IndexOf('|') < 0)
            return false;

        List<string> headerCells = ParseTableRow(headerLine);
        List<string> delimCells = ParseTableRow(delimiterLine);
        if (headerCells.Count == 0 || delimCells.Count == 0)
            return false;

        for (int i = 0; i < delimCells.Count; i++)
        {
            string cell = delimCells[i].Trim();
            if (cell.Length == 0)
                return false;

            int dashCount = 0;
            for (int c = 0; c < cell.Length; c++)
            {
                char ch = cell[c];
                if (ch == '-')
                {
                    dashCount++;
                }
                else if (ch == ':')
                {
                    if (c != 0 && c != cell.Length - 1)
                        return false;
                }
                else if (ch != ' ' && ch != '\t')
                {
                    return false;
                }
            }

            if (dashCount == 0)
                return false;
        }

        return true;
    }

    private static List<string> ParseTableRow(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith("|", StringComparison.Ordinal))
            trimmed = trimmed.Substring(1);
        if (trimmed.EndsWith("|", StringComparison.Ordinal) &&
            (trimmed.Length < 2 || trimmed[trimmed.Length - 2] != '\\'))
            trimmed = trimmed.Substring(0, trimmed.Length - 1);

        var cells = new List<string>();
        var current = new StringBuilder();

        for (int i = 0; i < trimmed.Length; i++)
        {
            char ch = trimmed[i];
            if (ch == '\\' && i + 1 < trimmed.Length && trimmed[i + 1] == '|')
            {
                current.Append('|');
                i++;
                continue;
            }

            if (ch == '|')
            {
                cells.Add(current.ToString().Trim());
                current.Length = 0;
                continue;
            }

            current.Append(ch);
        }

        cells.Add(current.ToString().Trim());
        return cells;
    }

    private static bool IsBlockBoundary(string[] lines, int index)
    {
        string line = lines[index];
        string trimmed = line.Trim();
        if (trimmed.Length == 0)
            return true;

        if (TryParseFenceStart(line, out _, out _, out _))
            return true;
        if (IsHorizontalRule(trimmed))
            return true;
        if (TryParseHeading(trimmed, out _, out _))
            return true;
        if (IsBlockQuoteLine(line))
            return true;
        if (TryParseBulletItem(line, out _))
            return true;
        if (TryParseNumberedItem(line, out _))
            return true;
        if (index + 1 < lines.Length && IsTableStart(line, lines[index + 1]))
            return true;

        return false;
    }

    private static bool IsIndentedContinuation(string line) =>
        line.Length >= 2 && (line[0] == ' ' && line[1] == ' ' || line[0] == '\t');

    private static int SkipUpToThreeSpaces(string line)
    {
        int pos = 0;
        while (pos < line.Length && pos < 3 && line[pos] == ' ')
            pos++;
        return pos;
    }

    private static int FindClosingBackticks(string source, int startIndex, int tickCount)
    {
        int i = startIndex;
        while (i < source.Length)
        {
            if (source[i] == '`')
            {
                int run = 0;
                while (i + run < source.Length && source[i + run] == '`')
                    run++;

                if (run == tickCount)
                    return i;

                i += run;
                continue;
            }

            i++;
        }

        return -1;
    }

    private static bool TryParseLink(string source, int start, out string label, out string url, out int nextIndex)
    {
        label = string.Empty;
        url = string.Empty;
        nextIndex = start;

        int pos = start + 1;
        int bracketDepth = 1;
        var labelBuilder = new StringBuilder();

        while (pos < source.Length && bracketDepth > 0)
        {
            char ch = source[pos];
            if (ch == '\\' && pos + 1 < source.Length)
            {
                labelBuilder.Append(source[pos + 1]);
                pos += 2;
                continue;
            }

            if (ch == '[')
            {
                bracketDepth++;
                labelBuilder.Append(ch);
            }
            else if (ch == ']')
            {
                bracketDepth--;
                if (bracketDepth > 0)
                    labelBuilder.Append(ch);
            }
            else
            {
                labelBuilder.Append(ch);
            }

            pos++;
        }

        if (bracketDepth != 0 || pos >= source.Length || source[pos] != '(')
            return false;

        pos++; // skip '('
        int parenDepth = 1;
        int urlStart = pos;
        while (pos < source.Length && parenDepth > 0)
        {
            char ch = source[pos];
            if (ch == '(') parenDepth++;
            else if (ch == ')') parenDepth--;
            if (parenDepth > 0)
                pos++;
        }

        if (parenDepth != 0)
            return false;

        string parsedUrl = source.Substring(urlStart, pos - urlStart).Trim();
        if (parsedUrl.Length == 0)
            return false;

        label = labelBuilder.ToString();
        url = parsedUrl;
        nextIndex = pos + 1;
        return true;
    }

    private static int FindClosingMultiMarker(
        string source,
        int start,
        char marker,
        int count,
        bool requireWordBoundary)
    {
        int i = start;
        while (i <= source.Length - count)
        {
            if (source[i] == '\\' && i + 1 < source.Length)
            {
                i += 2;
                continue;
            }

            if (source[i] == marker)
            {
                int run = 0;
                while (i + run < source.Length && source[i + run] == marker)
                    run++;

                if (run == count)
                {
                    bool validPrev = i > start && !char.IsWhiteSpace(source[i - 1]);
                    bool validNext = !requireWordBoundary ||
                                     i + count >= source.Length ||
                                     !IsAsciiAlphaNumeric(source[i + count]);
                    if (validPrev && validNext)
                        return i;
                }

                i += run;
                continue;
            }

            i++;
        }

        return -1;
    }

    private static int FindSingleDelimiterClose(
        string source,
        int start,
        char delimiter,
        bool requireWordBoundary)
    {
        int i = start;
        while (i < source.Length)
        {
            if (source[i] == '\\' && i + 1 < source.Length)
            {
                i += 2;
                continue;
            }

            if (source[i] == delimiter)
            {
                int run = 0;
                while (i + run < source.Length && source[i + run] == delimiter)
                    run++;

                if (run == 1)
                {
                    bool validPrev = i > start && !char.IsWhiteSpace(source[i - 1]);
                    bool validNext = !requireWordBoundary ||
                                     i + 1 >= source.Length ||
                                     !IsAsciiAlphaNumeric(source[i + 1]);
                    if (validPrev && validNext)
                        return i;
                }

                i += run;
                continue;
            }

            i++;
        }

        return -1;
    }

    private static bool IsAsciiAlphaNumeric(char c) =>
        (c >= 'a' && c <= 'z') ||
        (c >= 'A' && c <= 'Z') ||
        (c >= '0' && c <= '9');

    private static bool IsEscapable(char c) =>
        c == '\\' || c == '`' || c == '*' || c == '_' || c == '~' || c == '[' || c == ']' || c == '(' || c == ')' || c == '#' || c == '|';
}

/// <summary>
/// Apple-editorial quality native Markdown display control backed by <see cref="MacMarkdownParser"/>
/// and rendered directly through <see cref="IMacCanvas"/> with SF headings (H1–H6), true italic/bold-italic,
/// GFM strikethrough, underlined clickable links, Xcode syntax-highlighted monospaced code cards with
/// interactive Copy pill buttons, accent-bordered frosted blockquotes, GFM task lists with macOS checkboxes,
/// bullet/numbered lists, macOS Squircle tables, interactive text selection with clipboard copy,
/// and vertical wheel scrolling with an overlay <see cref="MacScrollBar"/>.
/// </summary>
public sealed class MacMarkdownView : MacElement
{
    private const float ScrollStep = 42f;
    private const float BlockSpacing = 12f;
    private const float HeadingTopSpacing = 8f;
    private const float MinorHeadingTopSpacing = 4f;
    private const float CodeHeaderHeight = 28f;
    private const float CodeCopyButtonWidth = 68f;
    private const float CodeCopyButtonHeight = 20f;
    private const float CodeCopyButtonRightInset = 10f;
    private const float CodePadX = 14f;
    private const float CodePadY = 12f;
    private const int CodeTabSize = 4;
    private const float BlockQuoteBarWidth = 3.5f;
    private const float BlockQuotePadX = 14f;
    private const float BlockQuotePadY = 10f;
    private const float ListItemGap = 6f;
    private const float BulletGutterWidth = 20f;
    private const float NumberGutterWidth = 26f;
    private const float TaskCheckboxLeftInset = 1f;
    private const float TaskCheckboxSize = 14.5f;
    private const float TaskCheckboxGap = 8.5f;
    private const float TaskGutterWidth = TaskCheckboxLeftInset + TaskCheckboxSize + TaskCheckboxGap;
    private const float ScrollbarTrackWidth = 10f;
    private const float ScrollbarRightEdgeInset = 11f;
    private const float ScrollbarContentGap = 5f;
    private const float ScrollbarMinRightReserve = ScrollbarRightEdgeInset + ScrollbarContentGap;
    private const float WrapRightSafetyMargin = 4f;
    private const float MinWrapTextWidth = 16f;
    private const float TableCellPadX = 12f;
    private const float TableCellPadY = 8f;
    private const float InlineCodePadX = 5f;
    private const float ViewportCullSafetyMargin = 2f;
    private const float LinkHitInflate = 1.5f;
    private const float CopyButtonHitInflate = 1.5f;
    private const float DragThresholdSquared = 9f; // 3 DIP drag dead-zone distinguishing link clicks from drag selection
    private const double CopiedFeedbackDurationSeconds = 1.6;

    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();
    private readonly MacScrollBar _scrollBar;

    private string _markdown = string.Empty;
    private IReadOnlyList<MacMarkdownBlock> _blocks = Array.Empty<MacMarkdownBlock>();
    private int _codeBlockCount;
    private long _documentVersion;
    private DocumentLayoutCache? _layoutCache;
    private string? _fallbackPlainText;
    private long _fallbackPlainTextVersion = -1;
    private float _scrollOffsetY;
    private float _maxScrollOffsetY;
    private float _contentExtentHeight;
    private string? _hoveredLinkUrl;
    private string? _pressedLinkUrl;
    private int _hoveredCopyButtonIndex = -1;
    private int _pressedCopyButtonIndex = -1;
    private int _copiedCodeBlockIndex = -1;
    private double _copiedFeedbackRemainingSeconds;
    private bool _allowSelection = true;
    private MacTextSelection _selection = MacTextSelection.Empty;
    private bool _isDraggingSelection;
    private bool _hasDraggedSelection;
    private MacPoint _pressOrigin = MacPoint.Zero;
    private bool _suppressChildLayoutInvalidation;
    private bool _strikethroughCompletedTasks = true;

    /// <summary>
    /// Raised when the user clicks a rendered Markdown link without performing a drag selection.
    /// </summary>
    public event Action<string>? LinkClicked;

    /// <summary>
    /// Raised whenever the active text selection changes due to pointer, keyboard, or programmatic updates,
    /// passing the current <see cref="SelectedText"/>.
    /// </summary>
    public event Action<string>? SelectionChanged;

    /// <summary>
    /// Raised when a fenced code block's Copy button is clicked or <see cref="CopyCodeBlock(int)"/> is invoked,
    /// passing the raw code text and optional fenced language tag.
    /// </summary>
    public event Action<string, string?>? CodeBlockCopied;

    public MacMarkdownView(string? markdown = null)
    {
        ClipToBounds = true;
        IsFocusable = true;
        Padding = new MacThickness(16f, 14f, 18f, 14f);

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);

        if (!string.IsNullOrEmpty(markdown))
        {
            Markdown = markdown!;
        }
    }

    /// <summary>
    /// Raw Markdown source text. Assigning re-parses <see cref="Blocks"/> and invalidates layout.
    /// </summary>
    public string Markdown
    {
        get => _markdown;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_markdown, next, StringComparison.Ordinal))
                return;

            bool hadSelection = !_selection.IsEmpty;

            _markdown = next;
            _blocks = MacMarkdownParser.Parse(_markdown);
            _codeBlockCount = CountCodeBlocks(_blocks);
            _documentVersion++;
            _layoutCache = null;
            _fallbackPlainText = null;
            _fallbackPlainTextVersion = -1;
            _scrollOffsetY = 0f;
            _scrollBar.Offset = 0f;
            _hoveredLinkUrl = null;
            _pressedLinkUrl = null;
            _hoveredCopyButtonIndex = -1;
            _pressedCopyButtonIndex = -1;
            _copiedCodeBlockIndex = -1;
            _copiedFeedbackRemainingSeconds = 0.0;
            _isDraggingSelection = false;
            _hasDraggedSelection = false;
            _selection = MacTextSelection.Empty;

            InvalidateMeasure();
            InvalidateVisual();

            if (hadSelection)
                SelectionChanged?.Invoke(string.Empty);
        }
    }

    /// <summary>
    /// Parsed structural Markdown blocks currently rendered by this view.
    /// </summary>
    public IReadOnlyList<MacMarkdownBlock> Blocks => _blocks;

    /// <summary>
    /// Total number of fenced code blocks parsed in the current document.
    /// </summary>
    public int CodeBlockCount => _codeBlockCount;

    /// <summary>
    /// Controls whether interactive text selection (pointer drag, double/triple click, <c>Ctrl/Cmd+A</c>,
    /// and <c>Ctrl/Cmd+C</c>) is enabled. Defaults to <see langword="true"/>.
    /// </summary>
    public bool AllowSelection
    {
        get => _allowSelection;
        set
        {
            if (_allowSelection == value)
                return;

            _allowSelection = value;
            if (!_allowSelection)
            {
                bool hadSelection = !_selection.IsEmpty;
                _isDraggingSelection = false;
                _hasDraggedSelection = false;
                _selection = MacTextSelection.Empty;
                if (Cursor == MacCursorType.IBeam)
                    Cursor = MacCursorType.Arrow;

                InvalidateVisual();
                if (hadSelection)
                    SelectionChanged?.Invoke(string.Empty);
            }
            else
            {
                InvalidateVisual();
            }
        }
    }

    /// <summary>
    /// Flattened plain-text index across all rendered document blocks, paragraphs, headings,
    /// list items, quotes, tables, and fenced code blocks.
    /// </summary>
    public string PlainText => GetDocumentPlainText();

    /// <summary>
    /// Gets or sets the current directional character selection over <see cref="PlainText"/>.
    /// </summary>
    public MacTextSelection Selection
    {
        get => _allowSelection ? GetClampedSelection() : MacTextSelection.Empty;
        set => SetSelection(value);
    }

    /// <summary>
    /// Inclusive starting character index of the current selection in <see cref="PlainText"/>,
    /// or <c>0</c> when <see cref="AllowSelection"/> is <see langword="false"/>.
    /// </summary>
    public int SelectionStart => _allowSelection ? GetClampedSelection().Start : 0;

    /// <summary>
    /// Number of selected characters in <see cref="PlainText"/>, or <c>0</c> when no selection is active.
    /// </summary>
    public int SelectionLength => _allowSelection ? GetClampedSelection().Length : 0;

    /// <summary>
    /// Returns <see langword="true"/> when <see cref="AllowSelection"/> is enabled and at least one character is selected.
    /// </summary>
    public bool HasSelection => _allowSelection && !GetClampedSelection().IsEmpty;

    /// <summary>
    /// Currently selected plain text, or an empty string when no selection is active.
    /// </summary>
    public string SelectedText
    {
        get
        {
            if (!_allowSelection || _selection.IsEmpty)
                return string.Empty;

            string plain = GetDocumentPlainText();
            return _selection.Clamp(plain.Length).GetSelectedText(plain);
        }
    }

    /// <summary>
    /// Total number of times the cached block and wrapped-line document layout has been rebuilt.
    /// Repeated measure, arrange, render, scroll, hover, selection, copy-click, and pointer hit-test passes
    /// reuse the cached layout in O(1) without incrementing this counter while the document, quantized width,
    /// font size, theme mode, and active <see cref="IMacTextMeasurer"/> remain unchanged.
    /// </summary>
    public long LayoutRebuildCount { get; private set; }

    /// <summary>
    /// Current vertical scroll offset in DIPs, clamped to <c>[0, MaxScrollOffsetY]</c>.
    /// </summary>
    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set => ScrollTo(value);
    }

    /// <summary>
    /// Maximum vertical scroll offset available for the current viewport and content extent.
    /// </summary>
    public float MaxScrollOffsetY => _maxScrollOffsetY;

    /// <summary>
    /// Overlay macOS capsule scrollbar managed by this view.
    /// </summary>
    public MacScrollBar ScrollBar => _scrollBar;

    /// <summary>
    /// When <see langword="true"/> (default), completed GFM task list items (<c>- [x]</c>)
    /// render with a subtle muted foreground tint and strikethrough text decoration.
    /// </summary>
    public bool StrikethroughCompletedTasks
    {
        get => _strikethroughCompletedTasks;
        set
        {
            if (_strikethroughCompletedTasks == value)
                return;

            _strikethroughCompletedTasks = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Maps a fenced Markdown code block info language tag to the corresponding <see cref="MacCodeLanguage"/>.
    /// </summary>
    public static MacCodeLanguage ResolveCodeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return MacCodeLanguage.PlainText;

        switch (language!.Trim().ToLowerInvariant())
        {
            case "cs":
            case "csharp":
            case "c#":
                return MacCodeLanguage.CSharp;

            case "json":
            case "jsonc":
                return MacCodeLanguage.Json;

            case "xml":
            case "html":
            case "htm":
            case "xaml":
            case "axaml":
            case "svg":
            case "csproj":
                return MacCodeLanguage.Xml;

            case "md":
            case "markdown":
                return MacCodeLanguage.Markdown;

            case "sql":
                return MacCodeLanguage.Sql;

            default:
                return MacCodeLanguage.PlainText;
        }
    }

    /// <summary>
    /// Selects the specified character range <c>[start, start + length)</c> within <see cref="PlainText"/>
    /// when <see cref="AllowSelection"/> is <see langword="true"/>.
    /// </summary>
    public void Select(int start, int length)
    {
        if (!_allowSelection)
            return;

        string plain = GetDocumentPlainText();
        int clampedStart = MathHelper.Clamp(start, 0, plain.Length);
        int clampedLength = Math.Max(0, length);
        int clampedEnd = MathHelper.Clamp(clampedStart + clampedLength, clampedStart, plain.Length);
        SetSelection(new MacTextSelection(clampedStart, clampedEnd));
    }

    /// <summary>
    /// Selects all plain text across the document when <see cref="AllowSelection"/> is <see langword="true"/>.
    /// </summary>
    public void SelectAll()
    {
        if (!_allowSelection)
            return;

        string plain = GetDocumentPlainText();
        SetSelection(MacTextSelection.SelectAll(plain));
    }

    /// <summary>
    /// Clears any active text selection.
    /// </summary>
    public void ClearSelection()
    {
        SetSelection(MacTextSelection.Empty);
    }

    /// <summary>
    /// Copies <see cref="SelectedText"/> to the active <see cref="IMacClipboard"/>
    /// when a non-empty selection exists, and returns the copied string (or <see cref="string.Empty"/> if nothing is selected).
    /// </summary>
    public string CopySelection()
    {
        if (!_allowSelection)
            return string.Empty;

        string selected = SelectedText;
        if (selected.Length == 0)
            return string.Empty;

        ResolveClipboard().SetText(selected);
        return selected;
    }

    /// <summary>
    /// Returns the window-space DIP bounding rectangle of the <paramref name="codeBlockIndex"/>-th fenced
    /// code block's interactive Copy pill button at the current <see cref="ScrollOffsetY"/>,
    /// or <see cref="MacRect.Empty"/> when out of range or before the control has been arranged.
    /// </summary>
    public MacRect GetCodeBlockCopyButtonBounds(int codeBlockIndex)
    {
        if (codeBlockIndex < 0 || Bounds.IsEmpty || _blocks.Count == 0)
            return MacRect.Empty;

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.Width <= 1f)
            return MacRect.Empty;

        DocumentLayoutCache cache = EnsureLayoutCache(EffectiveTheme, inner.Width);
        if (codeBlockIndex >= cache.CodeBlockIndices.Length)
            return MacRect.Empty;

        CachedCodeBlockLayout? code = cache.Blocks[cache.CodeBlockIndices[codeBlockIndex]].CodeBlock;
        if (code == null || code.CopyButtonContentRect.IsEmpty)
            return MacRect.Empty;

        MacRect contentRect = code.CopyButtonContentRect;
        return new MacRect(
            inner.X + contentRect.X,
            inner.Y + contentRect.Y - _scrollOffsetY,
            contentRect.Width,
            contentRect.Height);
    }

    /// <summary>
    /// Copies the raw source text of the <paramref name="codeBlockIndex"/>-th fenced code block to the
    /// active clipboard, briefly switches its pill button to <c>"Copied"</c> / <c>"已复制"</c>,
    /// raises <see cref="CodeBlockCopied"/>, and returns the copied code text.
    /// </summary>
    public string CopyCodeBlock(int codeBlockIndex)
    {
        if (codeBlockIndex < 0 || _blocks.Count == 0)
            return string.Empty;

        int seen = 0;
        for (int i = 0; i < _blocks.Count; i++)
        {
            MacMarkdownBlock block = _blocks[i];
            if (block.Kind != MacMarkdownBlockKind.CodeBlock)
                continue;

            if (seen == codeBlockIndex)
            {
                string rawCode = block.Text ?? string.Empty;
                ResolveClipboard().SetText(rawCode);
                _copiedCodeBlockIndex = codeBlockIndex;
                _copiedFeedbackRemainingSeconds = CopiedFeedbackDurationSeconds;
                InvalidateVisual();
                CodeBlockCopied?.Invoke(rawCode, block.Language);
                return rawCode;
            }

            seen++;
        }

        return string.Empty;
    }

    /// <summary>
    /// Scrolls vertically to <paramref name="offsetY"/>, clamped to valid document bounds.
    /// </summary>
    public void ScrollTo(float offsetY)
    {
        float clamped = MathHelper.Clamp(offsetY, 0f, _maxScrollOffsetY);
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        _scrollBar.Offset = _scrollOffsetY;
        _scrollBar.WakeOverlay();
        InvalidateVisual();
    }

    public override bool HasActiveAnimation => _copiedFeedbackRemainingSeconds > 0.0 || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        _copiedFeedbackRemainingSeconds > 0.0
            ? Math.Max(0.02, _copiedFeedbackRemainingSeconds)
            : base.GetNextAnimationWakeDelaySeconds();

    public override void OnAnimationTick(double deltaTime)
    {
        if (_copiedFeedbackRemainingSeconds <= 0.0 ||
            double.IsNaN(deltaTime) ||
            double.IsInfinity(deltaTime) ||
            deltaTime <= 0.0)
        {
            return;
        }

        _copiedFeedbackRemainingSeconds -= deltaTime;
        if (_copiedFeedbackRemainingSeconds <= 0.0)
        {
            _copiedFeedbackRemainingSeconds = 0.0;
            _copiedCodeBlockIndex = -1;
            InvalidateVisual();
        }
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            MacElement? barHit = _scrollBar.HitTest(localPoint);
            if (barHit != null)
                return barHit;
        }

        return this;
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || _maxScrollOffsetY <= 0.5f)
            return;

        float before = _scrollOffsetY;
        ScrollTo(_scrollOffsetY - e.DeltaY * ScrollStep);

        if (!MathHelper.Approximately(before, _scrollOffsetY))
            e.Handled = true;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (_pressedCopyButtonIndex >= 0)
        {
            int nextHoveredCopy = HitTestCopyButton(e.Position);
            Cursor = MacCursorType.Hand;
            if (_hoveredCopyButtonIndex != nextHoveredCopy)
            {
                _hoveredCopyButtonIndex = nextHoveredCopy;
                InvalidateVisual();
            }

            e.Handled = true;
            return;
        }

        if (_isDraggingSelection && _allowSelection)
        {
            if (TryHitTestSelectablePosition(e.Position, out int hitIndex, out _, out _))
            {
                float dx = e.Position.X - _pressOrigin.X;
                float dy = e.Position.Y - _pressOrigin.Y;
                bool exceededThreshold = (dx * dx + dy * dy) >= DragThresholdSquared;
                bool startedOnLink = _pressedLinkUrl != null;

                if (_hasDraggedSelection || exceededThreshold || (!startedOnLink && hitIndex != _selection.Anchor))
                {
                    if (exceededThreshold || (!startedOnLink && hitIndex != _selection.Anchor))
                        _hasDraggedSelection = true;

                    SetSelection(_selection.ExtendTo(hitIndex));
                }

                if (_hasDraggedSelection || !startedOnLink)
                    Cursor = MacCursorType.IBeam;
            }

            e.Handled = true;
            return;
        }

        UpdateHoverAndCursor(e.Position);
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isDraggingSelection || _pressedCopyButtonIndex >= 0)
            return;

        Cursor = MacCursorType.Arrow;
        if (_hoveredLinkUrl != null || _hoveredCopyButtonIndex >= 0)
        {
            _hoveredLinkUrl = null;
            _hoveredCopyButtonIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        // 1. Interactive code block Copy pill button has highest hit priority
        int hitCopyBtn = HitTestCopyButton(e.Position);
        if (hitCopyBtn >= 0)
        {
            _pressedCopyButtonIndex = hitCopyBtn;
            _hoveredCopyButtonIndex = hitCopyBtn;
            _pressedLinkUrl = null;
            _isDraggingSelection = false;
            _hasDraggedSelection = false;
            Cursor = MacCursorType.Hand;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);
        string? hitUrl = HitTestLink(e.Position);
        _pressOrigin = e.Position;
        _hasDraggedSelection = false;

        if (hitUrl != null && e.ClickCount == 1 && !shift)
        {
            _pressedLinkUrl = hitUrl;
        }
        else
        {
            _pressedLinkUrl = null;
        }

        if (_allowSelection && TryHitTestSelectablePosition(e.Position, out int hitIndex, out _, out SelectableLine hitLine))
        {
            if (e.ClickCount >= 3)
            {
                _isDraggingSelection = false;
                _pressedLinkUrl = null;
                if (hitLine.UnitEnd > hitLine.UnitStart)
                    SetSelection(new MacTextSelection(hitLine.UnitStart, hitLine.UnitEnd));
                else
                    SelectAll();
            }
            else if (e.ClickCount == 2)
            {
                _isDraggingSelection = false;
                _pressedLinkUrl = null;
                string plain = GetDocumentPlainText();
                SetSelection(MacInputHelpers.SelectWordRange(plain, hitIndex));
            }
            else if (shift)
            {
                _isDraggingSelection = true;
                _hasDraggedSelection = true;
                SetSelection(_selection.ExtendTo(hitIndex));
            }
            else
            {
                _isDraggingSelection = true;
                SetSelection(MacTextSelection.CaretAt(hitIndex));
            }

            if (_pressedLinkUrl != null)
                InvalidateVisual();

            e.Handled = true;
            return;
        }

        if (hitUrl != null)
        {
            e.Handled = true;
            InvalidateVisual();
        }
        else if (_allowSelection && HasSelection)
        {
            ClearSelection();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        if (_pressedCopyButtonIndex >= 0)
        {
            int pressedIdx = _pressedCopyButtonIndex;
            _pressedCopyButtonIndex = -1;
            int releasedIdx = IsEnabled ? HitTestCopyButton(e.Position) : -1;
            _hoveredCopyButtonIndex = releasedIdx;
            e.Handled = true;
            InvalidateVisual();

            if (IsEnabled && releasedIdx == pressedIdx)
            {
                CopyCodeBlock(pressedIdx);
            }

            UpdateHoverAndCursor(e.Position);
            return;
        }

        bool wasDragging = _isDraggingSelection;
        bool draggedSelection = _hasDraggedSelection || (_allowSelection && HasSelection);
        string? pressedLink = _pressedLinkUrl;

        _isDraggingSelection = false;
        _hasDraggedSelection = false;
        _pressedLinkUrl = null;

        UpdateHoverAndCursor(e.Position);

        if (IsEnabled && pressedLink != null && !draggedSelection)
        {
            string? released = HitTestLink(e.Position);
            e.Handled = true;
            InvalidateVisual();

            if (string.Equals(pressedLink, released, StringComparison.Ordinal))
            {
                LinkClicked?.Invoke(pressedLink);
            }
            return;
        }

        if (wasDragging || pressedLink != null)
        {
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();

        bool hadActiveState =
            _pressedLinkUrl != null ||
            _pressedCopyButtonIndex >= 0 ||
            _isDraggingSelection ||
            _hasDraggedSelection ||
            _hoveredLinkUrl != null ||
            _hoveredCopyButtonIndex >= 0;

        _pressedLinkUrl = null;
        _pressedCopyButtonIndex = -1;
        _hoveredLinkUrl = null;
        _hoveredCopyButtonIndex = -1;
        _isDraggingSelection = false;
        _hasDraggedSelection = false;
        Cursor = MacCursorType.Arrow;

        if (hadActiveState)
            InvalidateVisual();
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused)
        {
            _isDraggingSelection = false;
            _hasDraggedSelection = false;
        }

        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree()
    {
        _isDraggingSelection = false;
        _hasDraggedSelection = false;
        _pressedLinkUrl = null;
        _hoveredLinkUrl = null;
        _pressedCopyButtonIndex = -1;
        _hoveredCopyButtonIndex = -1;
        _copiedCodeBlockIndex = -1;
        _copiedFeedbackRemainingSeconds = 0.0;
        base.OnDetachedFromVisualTree();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        if (primary && _allowSelection)
        {
            if (e.Key == MacKey.A)
            {
                SelectAll();
                e.Handled = true;
                return;
            }

            if (e.Key == MacKey.C)
            {
                CopySelection();
                e.Handled = true;
                return;
            }
        }

        if (e.Key == MacKey.Escape && _allowSelection && HasSelection)
        {
            ClearSelection();
            e.Handled = true;
            return;
        }

        if (_maxScrollOffsetY <= 0.5f)
            return;

        float pageStep = Math.Max(60f, Bounds.Height - 40f);
        switch (e.Key)
        {
            case MacKey.Down:
                ScrollTo(_scrollOffsetY + ScrollStep);
                e.Handled = true;
                break;

            case MacKey.Up:
                ScrollTo(_scrollOffsetY - ScrollStep);
                e.Handled = true;
                break;

            case MacKey.PageDown:
                ScrollTo(_scrollOffsetY + pageStep);
                e.Handled = true;
                break;

            case MacKey.PageUp:
                ScrollTo(_scrollOffsetY - pageStep);
                e.Handled = true;
                break;

            case MacKey.Home:
                ScrollTo(0f);
                e.Handled = true;
                break;

            case MacKey.End:
                ScrollTo(_maxScrollOffsetY);
                e.Handled = true;
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacSize inner = availableSize.Deflate(Padding);
        float availW = float.IsInfinity(inner.Width) ? 560f : Math.Max(120f, inner.Width);

        DocumentLayoutCache cache = EnsureLayoutCache(theme, availW);
        _contentExtentHeight = cache.ExtentHeight;

        float desiredW = float.IsInfinity(inner.Width) ? availW : inner.Width;
        float desiredH = float.IsInfinity(inner.Height) ? _contentExtentHeight : inner.Height;

        if (!float.IsInfinity(inner.Height))
        {
            _maxScrollOffsetY = Math.Max(0f, _contentExtentHeight - inner.Height);
            _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);
        }

        _scrollBar.Measure(new MacSize(ScrollbarTrackWidth, desiredH));
        return new MacSize(desiredW + Padding.Horizontal, desiredH + Padding.Vertical);
    }

    public override void InvalidateMeasure()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateMeasure();
    }

    public override void InvalidateArrange()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateArrange();
    }

    public override void InvalidateVisual(MacRect? dirtyBounds)
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateVisual(dirtyBounds);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        MacTheme theme = EffectiveTheme;

        DocumentLayoutCache cache = inner.Width > 1f
            ? EnsureLayoutCache(theme, inner.Width)
            : DocumentLayoutCache.Empty;
        _contentExtentHeight = cache.ExtentHeight;

        _maxScrollOffsetY = Math.Max(0f, _contentExtentHeight - inner.Height);
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);

        _suppressChildLayoutInvalidation = true;
        try
        {
            _scrollBar.ViewportSize = inner.Height;
            _scrollBar.ExtentSize = _contentExtentHeight;
            _scrollBar.Offset = _scrollOffsetY;
            _scrollBar.IsVisible = _scrollBar.CanScroll;
            MacRect barRect = new(
                bounds.Right - ScrollbarRightEdgeInset,
                bounds.Top + 4f,
                ScrollbarTrackWidth,
                Math.Max(0f, bounds.Height - 8f));
            if (_scrollBar.IsVisible && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(barRect.Size);
            _scrollBar.Arrange(barRect);
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty || _blocks.Count == 0)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        DocumentLayoutCache cache = EnsureLayoutCache(theme, inner.Width);

        // Keep scroll range accurately synced if theme mode or active text measurer changed
        // since ArrangeOverride without mutating scrollbar visibility or arranging during OnRender.
        if (!MathHelper.Approximately(_contentExtentHeight, cache.ExtentHeight))
        {
            _contentExtentHeight = cache.ExtentHeight;
            _maxScrollOffsetY = Math.Max(0f, _contentExtentHeight - inner.Height);
            _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);

            _suppressChildLayoutInvalidation = true;
            try
            {
                _scrollBar.ViewportSize = inner.Height;
                _scrollBar.ExtentSize = _contentExtentHeight;
                _scrollBar.Offset = _scrollOffsetY;
            }
            finally
            {
                _suppressChildLayoutInvalidation = false;
            }
        }

        if (cache.Blocks.Length == 0)
            return;

        MacRect visibleClip = ResolveVisibleClipRect();
        if (visibleClip.IsEmpty)
            return;

        canvas.Save();
        try
        {
            canvas.ClipRect(Bounds);
            RenderCachedDocument(canvas, theme, inner, visibleClip, cache);
        }
        finally
        {
            canvas.Restore();
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            _scrollBar.Render(canvas);
        }
    }

    private MacRect ResolveVisibleClipRect()
    {
        MacRect? activeClip = MacRenderCullContext.ActiveClipRect;
        return activeClip.HasValue ? Bounds.Intersect(activeClip.Value) : Bounds;
    }

    private float ResolveContentWidth(float availableInnerWidth)
    {
        if (float.IsNaN(availableInnerWidth) || availableInnerWidth <= 1f)
            return 0f;

        float rawWidth = float.IsInfinity(availableInnerWidth) ? 560f : availableInnerWidth;
        float scrollbarExtraInset = Math.Max(0f, ScrollbarMinRightReserve - Padding.Right);
        return Math.Max(1f, rawWidth - scrollbarExtraInset);
    }

    private DocumentLayoutCache EnsureLayoutCache(MacTheme theme, float availableWidth)
    {
        if (_blocks.Count == 0 || float.IsNaN(availableWidth) || availableWidth <= 1f)
            return DocumentLayoutCache.Empty;

        float safeWidth = ResolveContentWidth(availableWidth);
        int quantizedWidthHalfDips = QuantizeHalfDip(safeWidth);
        if (quantizedWidthHalfDips <= 2)
            return DocumentLayoutCache.Empty;

        float baseFontSize = theme.Typography.Body.FontSize > 0f ? theme.Typography.Body.FontSize : 13f;
        LayoutCacheKey key = new(
            _documentVersion,
            quantizedWidthHalfDips,
            QuantizeTenths(baseFontSize),
            theme.Mode,
            MacTextMetrics.CustomMeasurer,
            MacFontRegistry.Revision);

        DocumentLayoutCache? cached = _layoutCache;
        if (cached != null && cached.Key.Equals(key))
            return cached;

        float layoutWidth = quantizedWidthHalfDips * 0.5f;
        DocumentLayoutCache rebuilt = BuildDocumentLayout(key, theme, layoutWidth);
        _layoutCache = rebuilt;
        LayoutRebuildCount++;
        return rebuilt;
    }

    private DocumentLayoutCache BuildDocumentLayout(LayoutCacheKey key, MacTheme theme, float contentWidth)
    {
        int blockCount = _blocks.Count;
        if (blockCount == 0)
            return DocumentLayoutCache.Empty;

        var cachedBlocks = new CachedBlockLayout[blockCount];
        var measureContext = new LayoutMeasureContext();
        var plainBuilder = new StringBuilder();
        var selectableLines = new List<SelectableLine>(blockCount * 2);
        var codeBlockIndices = new List<int>();
        MacTextStyle bodyStyle = CreateBodyStyle(theme, theme.LabelColor, applyOpacity: false);
        MacTextStyle? quoteStyle = null;
        MacTextStyle? codeStyle = null;
        MacTextStyle? codeLangStyle = null;
        MacTextStyle? taskCompletedStyle = null;
        MacTextStyle? tableHeaderStyle = null;
        MacTextStyle? tableCellStyle = null;

        float y = 0f;
        bool hasLinks = false;
        bool hasAnyPlainText = false;
        int nextCodeBlockIndex = 0;

        for (int i = 0; i < blockCount; i++)
        {
            MacMarkdownBlock block = _blocks[i];
            if (i > 0)
            {
                y += BlockSpacing;
                if (IsHeading(block.Kind))
                    y += GetHeadingTopSpacing(block.Kind);
            }

            CachedBlockLayout cachedBlock = LayoutBlock(
                theme,
                block,
                y,
                contentWidth,
                bodyStyle,
                ref nextCodeBlockIndex,
                ref quoteStyle,
                ref codeStyle,
                ref codeLangStyle,
                ref taskCompletedStyle,
                ref tableHeaderStyle,
                ref tableCellStyle,
                ref measureContext);

            int firstSelectableLine = selectableLines.Count;
            IndexBlockSelectableText(
                cachedBlock,
                blockIndex: i,
                contentWidth,
                plainBuilder,
                selectableLines,
                ref hasAnyPlainText);
            cachedBlock.SetSelectableLineRange(firstSelectableLine, selectableLines.Count - firstSelectableLine);

            cachedBlocks[i] = cachedBlock;
            if (cachedBlock.LinkRegions.Length > 0)
                hasLinks = true;
            if (cachedBlock.CodeBlock != null)
                codeBlockIndices.Add(i);

            y += cachedBlock.Height;
        }

        return new DocumentLayoutCache(
            key,
            theme,
            _strikethroughCompletedTasks,
            contentWidth,
            cachedBlocks,
            (float)Math.Ceiling(y),
            hasLinks,
            plainBuilder.ToString(),
            selectableLines.Count > 0 ? selectableLines.ToArray() : Array.Empty<SelectableLine>(),
            codeBlockIndices.Count > 0 ? codeBlockIndices.ToArray() : Array.Empty<int>());
    }

    private CachedBlockLayout LayoutBlock(
        MacTheme theme,
        MacMarkdownBlock block,
        float blockY,
        float width,
        MacTextStyle bodyStyle,
        ref int nextCodeBlockIndex,
        ref MacTextStyle? quoteStyle,
        ref MacTextStyle? codeStyle,
        ref MacTextStyle? codeLangStyle,
        ref MacTextStyle? taskCompletedStyle,
        ref MacTextStyle? tableHeaderStyle,
        ref MacTextStyle? tableCellStyle,
        ref LayoutMeasureContext measureContext)
    {
        switch (block.Kind)
        {
            case MacMarkdownBlockKind.Heading1:
            case MacMarkdownBlockKind.Heading2:
            case MacMarkdownBlockKind.Heading3:
            case MacMarkdownBlockKind.Heading4:
            case MacMarkdownBlockKind.Heading5:
            case MacMarkdownBlockKind.Heading6:
                return LayoutHeadingBlock(theme, block, blockY, width, ref measureContext);

            case MacMarkdownBlockKind.Paragraph:
                return LayoutParagraphBlock(theme, block, blockY, width, bodyStyle, ref measureContext);

            case MacMarkdownBlockKind.CodeBlock:
                codeStyle ??= CreateCodeStyle(theme, applyOpacity: false);
                return LayoutCodeBlock(theme, block, blockY, width, nextCodeBlockIndex++, codeStyle, ref codeLangStyle);

            case MacMarkdownBlockKind.BlockQuote:
                quoteStyle ??= CreateBodyStyle(theme, GetBlockQuoteTextColor(theme), applyOpacity: false);
                return LayoutBlockQuoteBlock(theme, block, blockY, width, quoteStyle, ref measureContext);

            case MacMarkdownBlockKind.TaskList:
                taskCompletedStyle ??= CreateTaskCompletedStyle(theme, bodyStyle, applyOpacity: false);
                return LayoutTaskListBlock(theme, block, blockY, width, bodyStyle, taskCompletedStyle, ref measureContext);

            case MacMarkdownBlockKind.BulletList:
                return LayoutListBlock(theme, block, blockY, width, ordered: false, bodyStyle, ref measureContext);

            case MacMarkdownBlockKind.NumberedList:
                return LayoutListBlock(theme, block, blockY, width, ordered: true, bodyStyle, ref measureContext);

            case MacMarkdownBlockKind.HorizontalRule:
                return new CachedBlockLayout(block, blockY, height: 12f);

            case MacMarkdownBlockKind.Table:
                tableHeaderStyle ??= CreateTableHeaderStyle(theme, applyOpacity: false);
                tableCellStyle ??= CreateTableCellStyle(theme, applyOpacity: false);
                return LayoutTableBlock(theme, block, blockY, width, tableHeaderStyle, tableCellStyle, ref measureContext);

            default:
                return new CachedBlockLayout(block, blockY, height: 0f);
        }
    }

    private CachedBlockLayout LayoutHeadingBlock(
        MacTheme theme,
        MacMarkdownBlock block,
        float blockY,
        float width,
        ref LayoutMeasureContext measureContext)
    {
        MacTextStyle style = CreateHeadingStyle(theme, block.Kind, applyOpacity: false);
        RichTextLayout layout = LayoutRichText(theme, block.Text, style, width, ref measureContext);
        float extraRuleH = block.Kind == MacMarkdownBlockKind.Heading1 ? 10f : 0f;
        float totalH = layout.Height + extraRuleH;

        List<LinkHitRegion>? links = null;
        CollectLayoutLinks(layout, originX: 0f, originY: blockY, ref links);
        return new CachedBlockLayout(block, blockY, totalH, richText: layout, linkRegions: links?.ToArray());
    }

    private CachedBlockLayout LayoutParagraphBlock(
        MacTheme theme,
        MacMarkdownBlock block,
        float blockY,
        float width,
        MacTextStyle bodyStyle,
        ref LayoutMeasureContext measureContext)
    {
        RichTextLayout layout = LayoutRichText(theme, block.Text, bodyStyle, width, ref measureContext);

        List<LinkHitRegion>? links = null;
        CollectLayoutLinks(layout, originX: 0f, originY: blockY, ref links);
        return new CachedBlockLayout(block, blockY, layout.Height, richText: layout, linkRegions: links?.ToArray());
    }

    private CachedBlockLayout LayoutCodeBlock(
        MacTheme theme,
        MacMarkdownBlock block,
        float blockY,
        float width,
        int codeBlockIndex,
        MacTextStyle codeStyle,
        ref MacTextStyle? codeLangStyle)
    {
        bool hasLanguage = !string.IsNullOrWhiteSpace(block.Language);
        float headerH = CodeHeaderHeight;
        MacCodeLanguage syntaxLanguage = ResolveCodeLanguage(block.Language);
        string[] codeLines = string.IsNullOrEmpty(block.Text)
            ? new[] { string.Empty }
            : block.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        var lineTokens = new IReadOnlyList<MacCodeToken>[codeLines.Length];
        var lineWidths = new float[codeLines.Length];
        var linePlainStarts = new int[codeLines.Length];
        bool multiLineState = false;

        for (int l = 0; l < codeLines.Length; l++)
        {
            string lineText = codeLines[l];
            lineTokens[l] = MacCodeSyntaxTokenizer.TokenizeLine(
                lineText,
                syntaxLanguage,
                multiLineState,
                out multiLineState);
            lineWidths[l] = MeasureCodeLineWidthWithTabs(lineText, codeStyle);
        }

        float lineH = codeStyle.LineHeight;
        float codeBodyH = Math.Max(lineH, codeLines.Length * lineH);
        float totalH = headerH + codeBodyH + CodePadY * 2f;

        string? langLabel = null;
        float pillW = 0f;
        MacTextStyle? langStyle = null;
        if (hasLanguage)
        {
            langLabel = block.Language!.Trim().ToUpperInvariant();
            codeLangStyle ??= CreateCodeLanguageStyle(theme, applyOpacity: false);
            langStyle = codeLangStyle;
            float pillTextW = MeasureSpanWidth(langLabel, langStyle);
            pillW = Math.Max(34f, (float)Math.Ceiling(pillTextW) + 14f);
        }

        float leftOccupied = hasLanguage ? (CodePadX + pillW + 8f) : (CodePadX + 34f);
        float maxCopyBtnW = Math.Max(36f, width - CodeCopyButtonRightInset - leftOccupied);
        float copyBtnW = Math.Min(CodeCopyButtonWidth, maxCopyBtnW);
        float copyBtnX = Math.Max(CodePadX, width - CodeCopyButtonRightInset - copyBtnW);
        float copyBtnY = blockY + (headerH - CodeCopyButtonHeight) * 0.5f;
        MacRect copyBtnContentRect = new(copyBtnX, copyBtnY, copyBtnW, CodeCopyButtonHeight);

        var codePayload = new CachedCodeBlockLayout(
            codeBlockIndex,
            codeLines,
            lineTokens,
            lineWidths,
            linePlainStarts,
            lineH,
            codeStyle,
            langLabel,
            headerH,
            pillW,
            langStyle,
            copyBtnContentRect);

        return new CachedBlockLayout(block, blockY, totalH, codeBlock: codePayload);
    }

    private CachedBlockLayout LayoutBlockQuoteBlock(
        MacTheme theme,
        MacMarkdownBlock block,
        float blockY,
        float width,
        MacTextStyle quoteStyle,
        ref LayoutMeasureContext measureContext)
    {
        float innerOffsetX = BlockQuoteBarWidth + BlockQuotePadX;
        float textW = Math.Max(MinWrapTextWidth, width - innerOffsetX - BlockQuotePadX);
        RichTextLayout layout = LayoutRichText(theme, block.Text, quoteStyle, textW, ref measureContext);
        float totalH = layout.Height + BlockQuotePadY * 2f;

        List<LinkHitRegion>? links = null;
        CollectLayoutLinks(layout, originX: innerOffsetX, originY: blockY + BlockQuotePadY, ref links);
        return new CachedBlockLayout(block, blockY, totalH, richText: layout, linkRegions: links?.ToArray());
    }

    private CachedBlockLayout LayoutListBlock(
        MacTheme theme,
        MacMarkdownBlock block,
        float blockY,
        float width,
        bool ordered,
        MacTextStyle bodyStyle,
        ref LayoutMeasureContext measureContext)
    {
        IReadOnlyList<string> items = block.Items ?? Array.Empty<string>();
        if (items.Count == 0)
            return new CachedBlockLayout(block, blockY, height: 0f);

        float gutterW = ordered ? NumberGutterWidth : BulletGutterWidth;
        float textW = Math.Max(MinWrapTextWidth, width - gutterW);

        var cachedItems = new CachedListItemLayout[items.Count];
        List<LinkHitRegion>? links = null;
        float cursorY = 0f;

        for (int i = 0; i < items.Count; i++)
        {
            RichTextLayout itemLayout = LayoutRichText(theme, items[i], bodyStyle, textW, ref measureContext);
            string? marker = ordered ? (i + 1).ToString(CultureInfo.InvariantCulture) + "." : null;
            cachedItems[i] = new CachedListItemLayout(cursorY, itemLayout, isChecked: false, marker: marker);
            CollectLayoutLinks(itemLayout, originX: gutterW, originY: blockY + cursorY, ref links);

            cursorY += itemLayout.Height;
            if (i < items.Count - 1)
                cursorY += ListItemGap;
        }

        return new CachedBlockLayout(block, blockY, cursorY, listItems: cachedItems, linkRegions: links?.ToArray());
    }

    private CachedBlockLayout LayoutTaskListBlock(
        MacTheme theme,
        MacMarkdownBlock block,
        float blockY,
        float width,
        MacTextStyle pendingStyle,
        MacTextStyle completedStyle,
        ref LayoutMeasureContext measureContext)
    {
        IReadOnlyList<MacMarkdownTaskItem>? taskItems = block.TaskItems;
        IReadOnlyList<string>? fallbackItems = block.Items;
        int itemCount = taskItems?.Count ?? fallbackItems?.Count ?? 0;
        if (itemCount == 0)
            return new CachedBlockLayout(block, blockY, height: 0f);

        float textW = Math.Max(MinWrapTextWidth, width - TaskGutterWidth);
        var cachedItems = new CachedListItemLayout[itemCount];
        List<LinkHitRegion>? links = null;
        float cursorY = 0f;

        for (int i = 0; i < itemCount; i++)
        {
            MacMarkdownTaskItem item;
            if (taskItems != null)
            {
                item = taskItems[i];
            }
            else
            {
                string raw = fallbackItems![i];
                if (MacMarkdownParser.TryParseTaskPrefix(raw, out bool parsedChecked, out string parsedText))
                    item = new MacMarkdownTaskItem(parsedText, parsedChecked);
                else
                    item = new MacMarkdownTaskItem(raw, IsChecked: false);
            }

            MacTextStyle itemStyle = item.IsChecked ? completedStyle : pendingStyle;
            RichTextLayout itemLayout = LayoutRichText(theme, item.Text, itemStyle, textW, ref measureContext);
            cachedItems[i] = new CachedListItemLayout(cursorY, itemLayout, isChecked: item.IsChecked);
            CollectLayoutLinks(itemLayout, originX: TaskGutterWidth, originY: blockY + cursorY, ref links);

            cursorY += itemLayout.Height;
            if (i < itemCount - 1)
                cursorY += ListItemGap;
        }

        return new CachedBlockLayout(block, blockY, cursorY, listItems: cachedItems, linkRegions: links?.ToArray());
    }

    private CachedBlockLayout LayoutTableBlock(
        MacTheme theme,
        MacMarkdownBlock block,
        float blockY,
        float width,
        MacTextStyle headerStyle,
        MacTextStyle cellStyle,
        ref LayoutMeasureContext measureContext)
    {
        IReadOnlyList<IReadOnlyList<string>> rows = block.TableRows ?? Array.Empty<IReadOnlyList<string>>();
        if (rows.Count == 0)
            return new CachedBlockLayout(block, blockY, height: 0f);

        int colCount = 0;
        for (int r = 0; r < rows.Count; r++)
        {
            if (rows[r].Count > colCount)
                colCount = rows[r].Count;
        }

        if (colCount <= 0)
            return new CachedBlockLayout(block, blockY, height: 0f);

        float colW = width / colCount;
        float cellTextW = Math.Max(MinWrapTextWidth, colW - TableCellPadX * 2f);

        var rowOffsets = new float[rows.Count];
        var rowHeights = new float[rows.Count];
        var cellLayouts = new RichTextLayout[rows.Count][];
        List<LinkHitRegion>? links = null;
        float totalH = 0f;

        for (int r = 0; r < rows.Count; r++)
        {
            IReadOnlyList<string> row = rows[r];
            cellLayouts[r] = new RichTextLayout[colCount];
            MacTextStyle style = r == 0 ? headerStyle : cellStyle;
            float maxCellH = 18f;

            for (int c = 0; c < colCount; c++)
            {
                string cellText = c < row.Count ? row[c] : string.Empty;
                RichTextLayout cellLayout = LayoutRichText(theme, cellText, style, cellTextW, ref measureContext);
                cellLayouts[r][c] = cellLayout;
                if (cellLayout.Height > maxCellH)
                    maxCellH = cellLayout.Height;
            }

            float rh = (float)Math.Ceiling(maxCellH + TableCellPadY * 2f);
            rowOffsets[r] = totalH;
            rowHeights[r] = rh;

            for (int c = 0; c < colCount; c++)
            {
                RichTextLayout cellLayout = cellLayouts[r][c];
                float cellX = c * colW + TableCellPadX;
                float textY = blockY + totalH + Math.Max(TableCellPadY, (rh - cellLayout.Height) * 0.5f);
                CollectLayoutLinks(cellLayout, originX: cellX, originY: textY, ref links);
            }

            totalH += rh;
        }

        var tablePayload = new CachedTableLayout(colCount, rowOffsets, rowHeights, cellLayouts);
        return new CachedBlockLayout(block, blockY, totalH, table: tablePayload, linkRegions: links?.ToArray());
    }

    private void RenderCachedDocument(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect inner,
        MacRect visibleClip,
        DocumentLayoutCache cache)
    {
        float cullTop = visibleClip.Top - ViewportCullSafetyMargin;
        float cullBottom = visibleClip.Bottom + ViewportCullSafetyMargin;

        float visibleContentTop = cullTop - inner.Y + _scrollOffsetY;
        float visibleContentBottom = cullBottom - inner.Y + _scrollOffsetY;

        CachedBlockLayout[] blocks = cache.Blocks;
        int startIndex = FindFirstBlockEndingAtOrAfter(blocks, visibleContentTop);
        if (startIndex >= blocks.Length)
            return;

        bool needsStyleOverride = EffectiveOpacity < 0.999f || !ReferenceEquals(cache.Theme, theme);
        float drawWidth = cache.ContentWidth > 1f ? Math.Min(inner.Width, cache.ContentWidth) : inner.Width;

        for (int i = startIndex; i < blocks.Length; i++)
        {
            CachedBlockLayout cachedBlock = blocks[i];
            if (cachedBlock.Y > visibleContentBottom)
                break;

            float drawY = inner.Y + cachedBlock.Y - _scrollOffsetY;
            RenderCachedBlock(
                canvas,
                theme,
                cache,
                cachedBlock,
                inner.X,
                drawY,
                drawWidth,
                cullTop,
                cullBottom,
                needsStyleOverride);
        }
    }

    private void RenderCachedBlock(
        IMacCanvas canvas,
        MacTheme theme,
        DocumentLayoutCache cache,
        CachedBlockLayout cachedBlock,
        float x,
        float drawY,
        float width,
        float cullTop,
        float cullBottom,
        bool needsStyleOverride)
    {
        switch (cachedBlock.Block.Kind)
        {
            case MacMarkdownBlockKind.Heading1:
            case MacMarkdownBlockKind.Heading2:
            case MacMarkdownBlockKind.Heading3:
            case MacMarkdownBlockKind.Heading4:
            case MacMarkdownBlockKind.Heading5:
            case MacMarkdownBlockKind.Heading6:
                DrawHeading(canvas, theme, cachedBlock, x, drawY, width, cullTop, cullBottom, needsStyleOverride);
                break;

            case MacMarkdownBlockKind.Paragraph:
                DrawParagraph(canvas, theme, cachedBlock, x, drawY, cullTop, cullBottom, needsStyleOverride);
                break;

            case MacMarkdownBlockKind.CodeBlock:
                DrawCodeBlock(canvas, theme, cachedBlock, x, drawY, width, cullTop, cullBottom, needsStyleOverride);
                break;

            case MacMarkdownBlockKind.BlockQuote:
                DrawBlockQuote(canvas, theme, cachedBlock, x, drawY, width, cullTop, cullBottom, needsStyleOverride);
                break;

            case MacMarkdownBlockKind.TaskList:
                DrawTaskList(canvas, theme, cache, cachedBlock, x, drawY, cullTop, cullBottom, needsStyleOverride);
                break;

            case MacMarkdownBlockKind.BulletList:
                DrawList(canvas, theme, cachedBlock, x, drawY, ordered: false, cullTop, cullBottom, needsStyleOverride);
                break;

            case MacMarkdownBlockKind.NumberedList:
                DrawList(canvas, theme, cachedBlock, x, drawY, ordered: true, cullTop, cullBottom, needsStyleOverride);
                break;

            case MacMarkdownBlockKind.HorizontalRule:
                DrawHorizontalRule(canvas, theme, x, drawY, width, cachedBlock.Height);
                break;

            case MacMarkdownBlockKind.Table:
                DrawTable(canvas, theme, cachedBlock, x, drawY, width, cullTop, cullBottom, needsStyleOverride);
                break;
        }
    }

    private void DrawHeading(
        IMacCanvas canvas,
        MacTheme theme,
        CachedBlockLayout cachedBlock,
        float x,
        float drawY,
        float width,
        float cullTop,
        float cullBottom,
        bool needsStyleOverride)
    {
        RichTextLayout? layout = cachedBlock.RichText;
        if (layout == null)
            return;

        MacTextStyle? overrideBase = needsStyleOverride
            ? CreateHeadingStyle(theme, cachedBlock.Block.Kind, applyOpacity: true)
            : null;
        DrawRichText(canvas, theme, layout, x, drawY, cullTop, cullBottom, overrideBase);

        if (cachedBlock.Block.Kind == MacMarkdownBlockKind.Heading1)
        {
            float ruleY = drawY + layout.Height + 6f;
            if (ruleY >= cullTop && ruleY <= cullBottom)
            {
                canvas.DrawLine(
                    new MacPoint(x, ruleY),
                    new MacPoint(x + width, ruleY),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }
        }
    }

    private void DrawParagraph(
        IMacCanvas canvas,
        MacTheme theme,
        CachedBlockLayout cachedBlock,
        float x,
        float drawY,
        float cullTop,
        float cullBottom,
        bool needsStyleOverride)
    {
        RichTextLayout? layout = cachedBlock.RichText;
        if (layout == null)
            return;

        MacTextStyle? overrideBase = needsStyleOverride
            ? CreateBodyStyle(theme, theme.LabelColor, applyOpacity: true)
            : null;
        DrawRichText(canvas, theme, layout, x, drawY, cullTop, cullBottom, overrideBase);
    }

    private void DrawCodeBlock(
        IMacCanvas canvas,
        MacTheme theme,
        CachedBlockLayout cachedBlock,
        float x,
        float drawY,
        float width,
        float cullTop,
        float cullBottom,
        bool needsStyleOverride)
    {
        CachedCodeBlockLayout? code = cachedBlock.CodeBlock;
        if (code == null)
            return;

        float totalH = cachedBlock.Height;
        MacRect cardRect = new(x, drawY, width, totalH);
        float radius = theme.IsLiquidGlass ? 12f : 9f;
        MacCornerRadius corner = new(radius);

        MacColor cardBg = theme.IsDark
            ? MacColor.FromHex("#15171D")
            : MacColor.FromHex("#F4F5F8");
        MacColor cardBorder = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.11)
            : MacColor.FromRgba(0, 0, 0, 0.09);

        canvas.DrawRoundRect(
            cardRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(cardBg)),
            stroke: ApplyElementOpacity(cardBorder),
            strokeWidth: 1f,
            squircle: true);

        canvas.DrawShadow(
            cardRect,
            corner,
            new MacBoxShadow(0f, 1f, 3f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.30 : 0.045), IsInset: true),
            squircle: true);

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(cardRect, corner, squircle: true);

            float headerH = code.HeaderHeight;
            if (headerH > 0f && drawY + headerH >= cullTop && drawY <= cullBottom)
            {
                MacColor headerTint = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.038)
                    : MacColor.FromRgba(0, 0, 0, 0.028);
                canvas.DrawRect(new MacRect(x, drawY, width, headerH), new MacSolidBrush(ApplyElementOpacity(headerTint)));

                if (theme.IsLiquidGlass)
                {
                    MacColor topSpecular = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.08)
                        : MacColor.FromRgba(255, 255, 255, 0.55);
                    canvas.DrawLine(
                        new MacPoint(x, drawY + 0.5f),
                        new MacPoint(x + width, drawY + 0.5f),
                        ApplyElementOpacity(topSpecular),
                        1f,
                        roundCap: false);
                }

                if (code.LanguageLabel != null)
                {
                    // Language pill badge in top-left of header strip
                    MacTextStyle langStyle = needsStyleOverride || code.LanguageStyle == null
                        ? CreateCodeLanguageStyle(theme, applyOpacity: true)
                        : code.LanguageStyle;

                    MacRect langPill = new(x + CodePadX, drawY + (headerH - 18f) * 0.5f, code.LanguagePillWidth, 18f);
                    MacColor pillFill = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.08)
                        : MacColor.FromRgba(0, 0, 0, 0.055);
                    canvas.DrawRoundRect(
                        langPill,
                        new MacCornerRadius(9f),
                        new MacSolidBrush(ApplyElementOpacity(pillFill)),
                        stroke: ApplyElementOpacity(theme.BorderLow),
                        strokeWidth: 0.65f,
                        squircle: false);
                    canvas.DrawText(code.LanguageLabel, langPill, langStyle);
                }
                else
                {
                    // Subtle macOS traffic-dot accents on top-left when no language badge is present
                    float dotY = drawY + headerH * 0.5f - 3f;
                    MacColor dotMuted = ApplyElementOpacity(
                        theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.16)
                            : MacColor.FromRgba(0, 0, 0, 0.14));
                    for (int d = 0; d < 3; d++)
                    {
                        float dx = x + CodePadX + d * 10f;
                        canvas.DrawEllipse(new MacRect(dx, dotY, 6f, 6f), new MacSolidBrush(dotMuted));
                    }
                }

                // Interactive frosted Copy / Copied pill button in top-right of code card header
                MacRect copyBtnRect = new(
                    x + code.CopyButtonContentRect.X,
                    drawY + (code.CopyButtonContentRect.Y - cachedBlock.Y),
                    code.CopyButtonContentRect.Width,
                    code.CopyButtonContentRect.Height);
                bool isCopied = _copiedCodeBlockIndex == code.CodeBlockIndex && _copiedFeedbackRemainingSeconds > 0.0;
                bool isPressed = _pressedCopyButtonIndex == code.CodeBlockIndex;
                bool isHovered = _hoveredCopyButtonIndex == code.CodeBlockIndex;
                DrawCodeCopyButton(canvas, theme, copyBtnRect, isHovered, isPressed, isCopied);

                // Hairline divider beneath code header
                canvas.DrawLine(
                    new MacPoint(x, drawY + headerH),
                    new MacPoint(x + width, drawY + headerH),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }

            float textX = x + CodePadX;
            float codeStartY = drawY + headerH + CodePadY;
            float lineH = code.LineHeight;
            string[] codeLines = code.Lines;

            int firstLine = lineH > 0f
                ? Math.Max(0, (int)Math.Floor((cullTop - codeStartY) / lineH))
                : 0;
            int lastLine = lineH > 0f
                ? Math.Min(codeLines.Length - 1, (int)Math.Floor((cullBottom - codeStartY) / lineH))
                : codeLines.Length - 1;

            float codeClipW = width - CodePadX * 2f;
            float codeClipH = totalH - headerH - CodePadY;
            if (firstLine <= lastLine && codeClipW > 1f && codeClipH > 1f)
            {
                MacRect codeBodyClipRect = new(
                    x + CodePadX,
                    drawY + headerH + CodePadY * 0.5f,
                    codeClipW,
                    codeClipH);

                MacTextStyle drawCodeStyle = needsStyleOverride
                    ? CreateCodeStyle(theme, applyOpacity: true)
                    : code.CodeStyle;
                bool drawSelection = _allowSelection && !_selection.IsEmpty;
                MacColor selectionFill = drawSelection
                    ? ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused))
                    : MacColor.Transparent;

                canvas.Save();
                try
                {
                    canvas.ClipRect(codeBodyClipRect);

                    for (int l = firstLine; l <= lastLine; l++)
                    {
                        float lineY = codeStartY + l * lineH;
                        if (lineY + lineH >= cullTop && lineY <= cullBottom)
                        {
                            string lineText = codeLines[l];
                            if (drawSelection)
                            {
                                DrawCodeLineSelection(
                                    canvas,
                                    code,
                                    l,
                                    lineText,
                                    textX,
                                    lineY,
                                    lineH,
                                    drawCodeStyle,
                                    selectionFill);
                            }

                            if (lineText.Length > 0)
                            {
                                DrawSyntaxHighlightedCodeLine(
                                    canvas,
                                    lineText,
                                    code.LineTokens[l],
                                    textX,
                                    lineY,
                                    lineH,
                                    drawCodeStyle,
                                    theme);
                            }
                        }
                    }
                }
                finally
                {
                    canvas.Restore();
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void DrawBlockQuote(
        IMacCanvas canvas,
        MacTheme theme,
        CachedBlockLayout cachedBlock,
        float x,
        float drawY,
        float width,
        float cullTop,
        float cullBottom,
        bool needsStyleOverride)
    {
        RichTextLayout? layout = cachedBlock.RichText;
        if (layout == null)
            return;

        float totalH = cachedBlock.Height;
        float innerLeft = x + BlockQuoteBarWidth + BlockQuotePadX;
        MacRect quoteRect = new(x, drawY, width, totalH);
        float radius = theme.IsLiquidGlass ? 11f : 8f;
        MacCornerRadius corner = new(radius);

        if (theme.IsLiquidGlass)
        {
            MacColor glassTint = MacColor.AlphaBlend(
                theme.AccentColor.WithOpacity(theme.IsDark ? 0.12 : 0.065),
                theme.CardGlass.TintColor);
            MacBackdropBlurStyle quoteGlass = new(
                BlurRadius: 20f,
                TintColor: ApplyElementOpacity(glassTint),
                SpecularBorderColor: ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.18)),
                BorderThickness: 0.9f,
                NoiseOpacity: 0.018f,
                TopSpecularHighlight: ApplyElementOpacity(
                    MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.20 : 0.72)));

            canvas.DrawBackdropBlur(quoteRect, corner, quoteGlass, squircle: true);
            canvas.DrawRoundRect(
                quoteRect,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.22 : 0.16)),
                strokeWidth: 0.9f,
                squircle: true);
        }
        else
        {
            MacColor fill = theme.AccentColor.WithOpacity(theme.IsDark ? 0.12 : 0.065);
            canvas.DrawRoundRect(
                quoteRect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.22 : 0.14)),
                strokeWidth: 0.85f,
                squircle: true);
        }

        // Crisp left vertical accent bar
        MacRect barRect = new(x + 2f, drawY + 5f, BlockQuoteBarWidth, Math.Max(8f, totalH - 10f));
        canvas.DrawRoundRect(
            barRect,
            new MacCornerRadius(BlockQuoteBarWidth * 0.5f),
            new MacSolidBrush(ApplyElementOpacity(theme.AccentColor)),
            squircle: false);

        MacTextStyle? overrideBase = needsStyleOverride
            ? CreateBodyStyle(theme, GetBlockQuoteTextColor(theme), applyOpacity: true)
            : null;
        DrawRichText(canvas, theme, layout, innerLeft, drawY + BlockQuotePadY, cullTop, cullBottom, overrideBase);
    }

    private void DrawList(
        IMacCanvas canvas,
        MacTheme theme,
        CachedBlockLayout cachedBlock,
        float x,
        float drawY,
        bool ordered,
        float cullTop,
        float cullBottom,
        bool needsStyleOverride)
    {
        CachedListItemLayout[]? items = cachedBlock.ListItems;
        if (items == null || items.Length == 0)
            return;

        float localCullTop = cullTop - drawY;
        float localCullBottom = cullBottom - drawY;
        int startIndex = FindFirstVisibleListItemIndex(items, localCullTop);
        if (startIndex >= items.Length)
            return;

        float gutterW = ordered ? NumberGutterWidth : BulletGutterWidth;
        float textX = x + gutterW;
        MacTextStyle? overrideBase = needsStyleOverride
            ? CreateBodyStyle(theme, theme.LabelColor, applyOpacity: true)
            : null;
        MacTextStyle? numberStyle = ordered
            ? theme.Typography.Subheadline with
            {
                FontFamily = "SF Mono",
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.End,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            }
            : null;
        MacSolidBrush? bulletBrush = ordered
            ? null
            : new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(0.88)));

        for (int i = startIndex; i < items.Length; i++)
        {
            CachedListItemLayout item = items[i];
            if (item.LocalY > localCullBottom)
                break;

            float itemDrawY = drawY + item.LocalY;
            float firstLineH = item.Layout.Lines.Count > 0 ? item.Layout.Lines[0].Height : 20f;
            if (ordered)
            {
                string marker = item.Marker ?? ((i + 1).ToString(CultureInfo.InvariantCulture) + ".");
                canvas.DrawText(marker, new MacRect(x, itemDrawY, gutterW - 6f, firstLineH), numberStyle!);
            }
            else
            {
                float dotSize = 5f;
                float dotX = x + (gutterW - dotSize) * 0.5f - 1f;
                float dotY = itemDrawY + (firstLineH - dotSize) * 0.5f;
                canvas.DrawEllipse(new MacRect(dotX, dotY, dotSize, dotSize), bulletBrush);
            }

            DrawRichText(canvas, theme, item.Layout, textX, itemDrawY, cullTop, cullBottom, overrideBase);
        }
    }

    private void DrawTaskList(
        IMacCanvas canvas,
        MacTheme theme,
        DocumentLayoutCache cache,
        CachedBlockLayout cachedBlock,
        float x,
        float drawY,
        float cullTop,
        float cullBottom,
        bool needsStyleOverride)
    {
        CachedListItemLayout[]? items = cachedBlock.ListItems;
        if (items == null || items.Length == 0)
            return;

        float localCullTop = cullTop - drawY;
        float localCullBottom = cullBottom - drawY;
        int startIndex = FindFirstVisibleListItemIndex(items, localCullTop);
        if (startIndex >= items.Length)
            return;

        float textX = x + TaskGutterWidth;
        bool strikeChanged = _strikethroughCompletedTasks != cache.StrikethroughCompletedTasks;
        MacTextStyle? pendingOverride = needsStyleOverride
            ? CreateBodyStyle(theme, theme.LabelColor, applyOpacity: true)
            : null;
        MacTextStyle? completedOverride = (needsStyleOverride || strikeChanged)
            ? CreateTaskCompletedStyle(theme, CreateBodyStyle(theme, theme.LabelColor, applyOpacity: true), applyOpacity: true)
            : null;

        for (int i = startIndex; i < items.Length; i++)
        {
            CachedListItemLayout item = items[i];
            if (item.LocalY > localCullBottom)
                break;

            float itemDrawY = drawY + item.LocalY;
            float firstLineH = item.Layout.Lines.Count > 0 ? item.Layout.Lines[0].Height : 20f;
            float boxX = x + TaskCheckboxLeftInset;
            float boxY = itemDrawY + (firstLineH - TaskCheckboxSize) * 0.5f;
            DrawTaskCheckbox(canvas, theme, new MacRect(boxX, boxY, TaskCheckboxSize, TaskCheckboxSize), item.IsChecked);

            if (item.Layout.Lines.Count > 0)
            {
                MacTextStyle? itemOverride = item.IsChecked ? completedOverride : pendingOverride;
                DrawRichText(canvas, theme, item.Layout, textX, itemDrawY, cullTop, cullBottom, itemOverride);
            }
        }
    }

    private void DrawTaskCheckbox(IMacCanvas canvas, MacTheme theme, MacRect boxRect, bool isChecked)
    {
        float boxSize = boxRect.Width;
        float radius = boxSize * (4.5f / 16f);
        MacCornerRadius corner = new(radius);

        if (isChecked)
        {
            canvas.DrawRoundRect(
                boxRect,
                corner,
                MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(theme.AccentLight),
                    ApplyElementOpacity(theme.AccentColor)),
                stroke: ApplyElementOpacity(theme.AccentDark2.WithOpacity(0.50)),
                strokeWidth: 0.75f,
                squircle: true);

            // Subtle inner top specular highlight matching MacCheckBox
            canvas.DrawRoundRect(
                boxRect.Deflate(0.75f),
                new MacCornerRadius(Math.Max(1f, radius - 0.75f)),
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.24)),
                strokeWidth: 0.65f,
                squircle: true);

            var check = new MacVectorPath()
                .MoveTo(boxRect.X + boxSize * 0.22f, boxRect.Y + boxSize * 0.53f)
                .LineTo(boxRect.X + boxSize * 0.42f, boxRect.Y + boxSize * 0.74f)
                .LineTo(boxRect.X + boxSize * 0.79f, boxRect.Y + boxSize * 0.28f);

            canvas.DrawPath(
                check,
                fill: null,
                stroke: ApplyElementOpacity(MacColor.White),
                strokeWidth: Math.Max(1.65f, boxSize * 0.13f),
                roundCap: true);
        }
        else
        {
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.05)
                : theme.InputBackground;

            canvas.DrawRoundRect(
                boxRect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(theme.BorderHigh),
                strokeWidth: 1f,
                squircle: true);

            canvas.DrawShadow(boxRect, corner, theme.ControlRecessedShadow, squircle: true);
        }
    }

    private void DrawHorizontalRule(
        IMacCanvas canvas,
        MacTheme theme,
        float x,
        float drawY,
        float width,
        float ruleH)
    {
        float midY = drawY + ruleH * 0.5f;
        canvas.DrawLine(
            new MacPoint(x, midY),
            new MacPoint(x + width, midY),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);
    }

    private void DrawTable(
        IMacCanvas canvas,
        MacTheme theme,
        CachedBlockLayout cachedBlock,
        float x,
        float drawY,
        float width,
        float cullTop,
        float cullBottom,
        bool needsStyleOverride)
    {
        CachedTableLayout? table = cachedBlock.Table;
        if (table == null || table.ColumnCount <= 0 || table.RowHeights.Length == 0)
            return;

        float totalH = cachedBlock.Height;
        MacRect tableRect = new(x, drawY, width, totalH);
        float radius = theme.IsLiquidGlass ? 11f : 8f;
        MacCornerRadius corner = new(radius);

        MacColor tableBg = theme.IsLiquidGlass
            ? (theme.IsDark ? MacColor.FromRgba(38, 42, 50, 0.54) : MacColor.FromRgba(255, 255, 255, 0.66))
            : theme.CardBackground;

        canvas.DrawRoundRect(
            tableRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(tableBg)),
            stroke: null,
            strokeWidth: 0f,
            squircle: true);

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(tableRect, corner, squircle: true);

            MacColor headerBg = ApplyElementOpacity(
                theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.065)
                    : MacColor.FromRgba(0, 0, 0, 0.042));
            MacColor zebraBg = ApplyElementOpacity(
                theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.022)
                    : MacColor.FromRgba(0, 0, 0, 0.018));
            MacColor divider = ApplyElementOpacity(theme.SeparatorColor);

            float colW = width / table.ColumnCount;
            float localCullTop = cullTop - drawY;
            float localCullBottom = cullBottom - drawY;
            int firstRow = FindFirstVisibleTableRowIndex(table.RowOffsets, table.RowHeights, localCullTop);

            MacTextStyle? headerOverride = needsStyleOverride ? CreateTableHeaderStyle(theme, applyOpacity: true) : null;
            MacTextStyle? cellOverride = needsStyleOverride ? CreateTableCellStyle(theme, applyOpacity: true) : null;

            for (int r = firstRow; r < table.RowHeights.Length; r++)
            {
                float rowOffset = table.RowOffsets[r];
                if (rowOffset > localCullBottom)
                    break;

                float ry = drawY + rowOffset;
                float rh = table.RowHeights[r];

                if (r == 0)
                {
                    canvas.DrawRect(new MacRect(x, ry, width, rh), new MacSolidBrush(headerBg));
                }
                else if (r % 2 == 0)
                {
                    canvas.DrawRect(new MacRect(x, ry, width, rh), new MacSolidBrush(zebraBg));
                }

                if (r > 0)
                {
                    canvas.DrawLine(new MacPoint(x, ry), new MacPoint(x + width, ry), divider, 1f, roundCap: false);
                }

                RichTextLayout[] rowCells = table.CellLayouts[r];
                MacTextStyle? rowOverride = r == 0 ? headerOverride : cellOverride;
                for (int c = 0; c < table.ColumnCount; c++)
                {
                    float cellX = x + c * colW;
                    if (c > 0)
                    {
                        canvas.DrawLine(new MacPoint(cellX, ry), new MacPoint(cellX, ry + rh), divider, 1f, roundCap: false);
                    }

                    RichTextLayout cellLayout = rowCells[c];
                    float textY = ry + Math.Max(TableCellPadY, (rh - cellLayout.Height) * 0.5f);
                    DrawRichText(canvas, theme, cellLayout, cellX + TableCellPadX, textY, cullTop, cullBottom, rowOverride);
                }
            }
        }
        finally
        {
            canvas.Restore();
        }

        // Crisp outer Squircle border
        MacColor tableStroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.12)
            : theme.BorderLow;
        canvas.DrawRoundRect(
            tableRect,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(tableStroke),
            strokeWidth: 1f,
            squircle: true);
    }

    private RichTextLayout LayoutRichText(
        MacTheme theme,
        string text,
        MacTextStyle baseStyle,
        float maxWidth,
        ref LayoutMeasureContext measureContext)
    {
        float lineHeight = baseStyle.LineHeight > 0f ? baseStyle.LineHeight : baseStyle.FontSize * 1.45f;
        float clampedMaxW = Math.Max(MinWrapTextWidth, maxWidth);
        var lines = new List<RichLine>();
        if (string.IsNullOrEmpty(text))
        {
            return new RichTextLayout(lines, lineHeight, clampedMaxW);
        }

        float safetyMargin = Math.Min(WrapRightSafetyMargin, Math.Max(0f, (clampedMaxW - MinWrapTextWidth) * 0.25f));
        float safeMaxW = Math.Max(MinWrapTextWidth, clampedMaxW - safetyMargin);
        string[] hardLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (int hl = 0; hl < hardLines.Length; hl++)
        {
            string hardLine = hardLines[hl];
            if (hardLine.Length == 0)
            {
                lines.Add(new RichLine(new List<RichSegment>(), lineHeight, startsHardLine: true));
                continue;
            }

            IReadOnlyList<MacMarkdownInlineSpan> spans = MacMarkdownParser.ParseInlines(hardLine);
            var currentLine = new List<RichSegment>();
            float cursorX = 0f;
            bool isFirstVisualOfHardLine = true;

            void CommitLine(bool endedWithSoftBreakSpace)
            {
                lines.Add(new RichLine(
                    currentLine,
                    lineHeight,
                    startsHardLine: isFirstVisualOfHardLine,
                    endedWithSoftBreakSpace: endedWithSoftBreakSpace));
                currentLine = new List<RichSegment>();
                cursorX = 0f;
                isFirstVisualOfHardLine = false;
            }

            void WrapCurrentLineBeforeNext()
            {
                bool trimmedSpace = TrimTrailingSpaceAndRemeasure(currentLine);
                if (currentLine.Count > 0)
                {
                    CommitLine(endedWithSoftBreakSpace: trimmedSpace);
                }
                else
                {
                    cursorX = 0f;
                    if (trimmedSpace && !isFirstVisualOfHardLine && lines.Count > 0)
                        lines[lines.Count - 1].MarkEndedWithSoftBreakSpace();
                }
            }

            void AppendOverlongToken(
                string token,
                MacMarkdownInlineKind kind,
                string? url,
                MacTextStyle style)
            {
                var clusterBounds = new List<int>(Math.Min(token.Length + 1, 64)) { 0 };
                int scan = 0;
                while (scan < token.Length)
                {
                    int next = MacGraphemeCluster.GetNextClusterEnd(token, scan);
                    scan = next > scan ? next : scan + 1;
                    clusterBounds.Add(scan);
                }

                int startCluster = 0;
                int lastCluster = clusterBounds.Count - 1;
                while (startCluster < lastCluster)
                {
                    int startChar = clusterBounds[startCluster];
                    int lo = startCluster + 1;
                    int hi = lastCluster;
                    int bestCluster = startCluster + 1;
                    float bestWidth = -1f;

                    while (lo <= hi)
                    {
                        int mid = lo + ((hi - lo) >> 1);
                        string candidate = token.Substring(startChar, clusterBounds[mid] - startChar);
                        float measured = MeasureSpanWidth(candidate, style);
                        float fitW = ComputeWrapFitWidth(measured, candidate, style);
                        if (fitW <= safeMaxW)
                        {
                            bestCluster = mid;
                            bestWidth = measured;
                            lo = mid + 1;
                        }
                        else
                        {
                            hi = mid - 1;
                        }
                    }

                    string piece = token.Substring(startChar, clusterBounds[bestCluster] - startChar);
                    if (bestWidth < 0f)
                        bestWidth = MeasureSpanWidth(piece, style);

                    currentLine.Add(new RichSegment(
                        piece,
                        kind,
                        url,
                        cursorX,
                        bestWidth,
                        style));
                    cursorX += bestWidth;
                    startCluster = bestCluster;

                    if (startCluster < lastCluster)
                    {
                        CommitLine(endedWithSoftBreakSpace: false);
                    }
                }
            }

            for (int s = 0; s < spans.Count; s++)
            {
                MacMarkdownInlineSpan span = spans[s];
                MacTextStyle spanStyle = ResolveInlineStyle(theme, baseStyle, span.Kind, applyOpacity: false);

                if (span.Kind == MacMarkdownInlineKind.Code)
                {
                    float innerW = MeasureSpanWidth(span.Text, spanStyle);
                    float pillW = innerW + InlineCodePadX * 2f;
                    float pillFitW = ComputeWrapFitWidth(innerW, span.Text, spanStyle) + InlineCodePadX * 2f;

                    if (cursorX > 0f && cursorX + pillFitW > safeMaxW)
                    {
                        WrapCurrentLineBeforeNext();
                    }

                    currentLine.Add(new RichSegment(
                        span.Text,
                        MacMarkdownInlineKind.Code,
                        url: null,
                        x: cursorX,
                        width: pillW,
                        style: spanStyle));
                    cursorX += pillW;
                    continue;
                }

                // Split non-code runs into word, CJK/wide-cluster, and whitespace tokens for natural line wrapping
                List<string> tokens = TokenizeWordsAndSpaces(span.Text);
                float spaceAdvance = measureContext.MeasureSpaceAdvance(spanStyle);

                for (int t = 0; t < tokens.Count; t++)
                {
                    string token = tokens[t];
                    bool isSpace = token.Length > 0 && token[0] == ' ';

                    if (isSpace)
                    {
                        if (cursorX <= 0f)
                        {
                            if (!isFirstVisualOfHardLine && lines.Count > 0)
                                lines[lines.Count - 1].MarkEndedWithSoftBreakSpace();
                            continue; // omit leading whitespace at start of wrapped line
                        }

                        if (CanMergeIntoLastSegment(currentLine, span.Kind, span.Url))
                        {
                            int lastIdx = currentLine.Count - 1;
                            RichSegment last = currentLine[lastIdx];
                            string mergedWithSpace = last.Text + token;
                            float mergedWidth = MeasureSpanWidth(mergedWithSpace, last.Style);
                            currentLine[lastIdx] = new RichSegment(
                                mergedWithSpace,
                                last.Kind,
                                last.Url,
                                last.X,
                                mergedWidth,
                                last.Style);
                            cursorX = last.X + mergedWidth;
                        }
                        else
                        {
                            float w = spaceAdvance * token.Length;
                            currentLine.Add(new RichSegment(
                                token,
                                span.Kind,
                                span.Url,
                                cursorX,
                                w,
                                spanStyle));
                            cursorX += w;
                        }

                        continue;
                    }

                    // Measure the exact candidate merged run before accepting a token onto the current line
                    // so script/typeface promotion (e.g. Latin -> mixed CJK+ASCII fallback font), kerning,
                    // and inter-token letter-spacing match the rendered DrawText call accurately.
                    if (CanMergeIntoLastSegment(currentLine, span.Kind, span.Url))
                    {
                        int lastIdx = currentLine.Count - 1;
                        RichSegment last = currentLine[lastIdx];
                        string candidateMerged = last.Text + token;
                        float candidateWidth = MeasureSpanWidth(candidateMerged, last.Style);
                        float candidateFitRight = last.X + ComputeWrapFitWidth(candidateWidth, candidateMerged, last.Style);

                        if (candidateFitRight <= safeMaxW)
                        {
                            currentLine[lastIdx] = new RichSegment(
                                candidateMerged,
                                last.Kind,
                                last.Url,
                                last.X,
                                candidateWidth,
                                last.Style);
                            cursorX = last.X + candidateWidth;
                            continue;
                        }

                        WrapCurrentLineBeforeNext();
                    }

                    float tokenW = MeasureSpanWidth(token, spanStyle);
                    float tokenFitW = ComputeWrapFitWidth(tokenW, token, spanStyle);
                    if (cursorX > 0f && cursorX + tokenFitW > safeMaxW)
                    {
                        WrapCurrentLineBeforeNext();
                    }

                    if (cursorX <= 0f && tokenFitW > safeMaxW && token.Length > 1)
                    {
                        AppendOverlongToken(token, span.Kind, span.Url, spanStyle);
                        continue;
                    }

                    currentLine.Add(new RichSegment(
                        token,
                        span.Kind,
                        span.Url,
                        cursorX,
                        tokenW,
                        spanStyle));
                    cursorX += tokenW;
                }
            }

            if (currentLine.Count > 0 || isFirstVisualOfHardLine)
            {
                TrimTrailingSpaceAndRemeasure(currentLine);
                lines.Add(new RichLine(
                    currentLine,
                    lineHeight,
                    startsHardLine: isFirstVisualOfHardLine,
                    endedWithSoftBreakSpace: false));
            }
        }

        float totalH = Math.Max(lineHeight, lines.Count * lineHeight);
        return new RichTextLayout(lines, totalH, clampedMaxW);
    }

    private void DrawRichText(
        IMacCanvas canvas,
        MacTheme theme,
        RichTextLayout layout,
        float originX,
        float originY,
        float cullTop,
        float cullBottom,
        MacTextStyle? overrideBaseStyle)
    {
        List<RichLine> lines = layout.Lines;
        if (lines.Count == 0 || originY + layout.Height < cullTop || originY > cullBottom)
            return;

        float y = originY;
        float maxRightX = layout.MaxWidth > 0f ? originX + layout.MaxWidth : float.PositiveInfinity;
        bool clipRichText = layout.MaxWidth > 0f;
        bool drawSelection = _allowSelection && !_selection.IsEmpty;
        MacColor selectionFill = drawSelection
            ? ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused))
            : MacColor.Transparent;

        if (clipRichText)
            canvas.Save();

        try
        {
            if (clipRichText)
            {
                canvas.ClipRect(new MacRect(originX - 1f, originY - 2f, layout.MaxWidth + 1f, layout.Height + 4f));
            }

            for (int l = 0; l < lines.Count; l++)
            {
                RichLine line = lines[l];
                float lineH = line.Height;
                if (y + lineH < cullTop)
                {
                    y += lineH;
                    continue;
                }

                if (y > cullBottom)
                    break;

                if (drawSelection && line.PlainLength > 0)
                {
                    DrawRichLineSelection(canvas, line, originX, y, lineH, selectionFill);
                }

                List<RichSegment> segments = line.Segments;
                for (int s = 0; s < segments.Count; s++)
                {
                    RichSegment seg = segments[s];
                    float sx = originX + seg.X;
                    if (sx >= maxRightX)
                        continue;

                    float availableFromSx = Math.Max(1f, maxRightX - sx);
                    float overhang = seg.Style.Slant != MacFontSlant.Upright ? 3f : 2f;
                    float drawSegW = Math.Min(Math.Max(1f, seg.Width + overhang), availableFromSx);
                    MacRect segRect = new(sx, y, drawSegW, lineH);

                    if (seg.Kind == MacMarkdownInlineKind.Code)
                    {
                        float pillH = Math.Min(lineH - 2f, seg.Style.FontSize + 6f);
                        float pillY = y + (lineH - pillH) * 0.5f;
                        float pillW = Math.Min(seg.Width, availableFromSx);
                        MacRect pillRect = new(sx, pillY, pillW, pillH);

                        MacColor pillBg = theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.10)
                            : MacColor.FromRgba(0, 0, 0, 0.055);
                        MacColor pillStroke = theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.13)
                            : MacColor.FromRgba(0, 0, 0, 0.08);

                        canvas.DrawRoundRect(
                            pillRect,
                            new MacCornerRadius(4.5f),
                            new MacSolidBrush(ApplyElementOpacity(pillBg)),
                            stroke: ApplyElementOpacity(pillStroke),
                            strokeWidth: 0.7f,
                            squircle: true);

                        MacTextStyle codeStyle = overrideBaseStyle != null
                            ? ResolveInlineStyle(theme, overrideBaseStyle, MacMarkdownInlineKind.Code, applyOpacity: true)
                            : seg.Style;
                        float innerCodeW = Math.Max(1f, pillW - InlineCodePadX * 2f);
                        MacRect codeTextRect = new(
                            sx + InlineCodePadX,
                            y,
                            Math.Min(Math.Max(1f, seg.Width - InlineCodePadX * 2f + 2f), innerCodeW + 2f),
                            lineH);
                        if (pillW < seg.Width - 0.5f && innerCodeW > 1f)
                        {
                            canvas.Save();
                            try
                            {
                                canvas.ClipRect(new MacRect(sx + InlineCodePadX, y, innerCodeW, lineH));
                                canvas.DrawText(seg.Text, codeTextRect, codeStyle);
                            }
                            finally
                            {
                                canvas.Restore();
                            }
                        }
                        else
                        {
                            canvas.DrawText(seg.Text, codeTextRect, codeStyle);
                        }
                        continue;
                    }

                    if (seg.Kind == MacMarkdownInlineKind.Link && seg.Url != null)
                    {
                        bool isHovered = string.Equals(_hoveredLinkUrl, seg.Url, StringComparison.Ordinal);
                        bool isPressed = string.Equals(_pressedLinkUrl, seg.Url, StringComparison.Ordinal);
                        MacTextStyle linkStyle;
                        if (overrideBaseStyle == null && !isHovered && !isPressed)
                        {
                            linkStyle = seg.Style;
                        }
                        else
                        {
                            MacTextStyle baseForLink = overrideBaseStyle != null
                                ? ResolveInlineStyle(theme, overrideBaseStyle, MacMarkdownInlineKind.Link, applyOpacity: true)
                                : seg.Style;
                            MacColor linkColor = isPressed
                                ? theme.LinkColor.Darken(18)
                                : isHovered
                                    ? theme.LinkColor.Lighten(10)
                                    : theme.LinkColor;

                            linkStyle = baseForLink with
                            {
                                Color = ApplyElementOpacity(linkColor),
                                Decorations = baseForLink.Decorations | MacTextDecorations.Underline,
                                DecorationColor = ApplyElementOpacity(linkColor.WithOpacity(isHovered || isPressed ? 0.94 : 0.52))
                            };
                        }

                        canvas.DrawText(seg.Text, segRect, linkStyle);
                        continue;
                    }

                    MacTextStyle drawStyle = overrideBaseStyle != null
                        ? ResolveInlineStyle(theme, overrideBaseStyle, seg.Kind, applyOpacity: true)
                        : seg.Style;
                    canvas.DrawText(seg.Text, segRect, drawStyle);
                }

                y += lineH;
            }
        }
        finally
        {
            if (clipRichText)
                canvas.Restore();
        }
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private static int CountCodeBlocks(IReadOnlyList<MacMarkdownBlock> blocks)
    {
        int count = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            if (blocks[i].Kind == MacMarkdownBlockKind.CodeBlock)
                count++;
        }

        return count;
    }

    private string GetDocumentPlainText()
    {
        DocumentLayoutCache? cached = _layoutCache;
        if (cached != null && cached.Key.DocumentVersion == _documentVersion)
            return cached.PlainText;

        if (_blocks.Count == 0)
            return string.Empty;

        if (_fallbackPlainText == null || _fallbackPlainTextVersion != _documentVersion)
        {
            _fallbackPlainText = BuildPlainTextFromBlocks(_blocks);
            _fallbackPlainTextVersion = _documentVersion;
        }

        return _fallbackPlainText;
    }

    private static string BuildPlainTextFromBlocks(IReadOnlyList<MacMarkdownBlock> blocks)
    {
        if (blocks.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        bool hasAny = false;

        for (int i = 0; i < blocks.Count; i++)
        {
            MacMarkdownBlock block = blocks[i];
            switch (block.Kind)
            {
                case MacMarkdownBlockKind.Heading1:
                case MacMarkdownBlockKind.Heading2:
                case MacMarkdownBlockKind.Heading3:
                case MacMarkdownBlockKind.Heading4:
                case MacMarkdownBlockKind.Heading5:
                case MacMarkdownBlockKind.Heading6:
                case MacMarkdownBlockKind.Paragraph:
                case MacMarkdownBlockKind.BlockQuote:
                    if (hasAny)
                        sb.Append('\n');
                    AppendRichTextPlainFallback(block.Text, sb);
                    hasAny = true;
                    break;

                case MacMarkdownBlockKind.CodeBlock:
                    if (hasAny)
                        sb.Append('\n');
                    if (!string.IsNullOrEmpty(block.Text))
                        sb.Append(block.Text.Replace("\r\n", "\n").Replace('\r', '\n'));
                    hasAny = true;
                    break;

                case MacMarkdownBlockKind.BulletList:
                case MacMarkdownBlockKind.NumberedList:
                {
                    IReadOnlyList<string> items = block.Items ?? Array.Empty<string>();
                    if (items.Count == 0)
                        break;

                    if (hasAny)
                        sb.Append('\n');
                    for (int idx = 0; idx < items.Count; idx++)
                    {
                        if (idx > 0)
                            sb.Append('\n');
                        AppendRichTextPlainFallback(items[idx], sb);
                    }
                    hasAny = true;
                    break;
                }

                case MacMarkdownBlockKind.TaskList:
                {
                    IReadOnlyList<MacMarkdownTaskItem>? taskItems = block.TaskItems;
                    IReadOnlyList<string>? fallbackItems = block.Items;
                    int itemCount = taskItems?.Count ?? fallbackItems?.Count ?? 0;
                    if (itemCount == 0)
                        break;

                    if (hasAny)
                        sb.Append('\n');
                    for (int idx = 0; idx < itemCount; idx++)
                    {
                        if (idx > 0)
                            sb.Append('\n');

                        string itemText;
                        if (taskItems != null)
                        {
                            itemText = taskItems[idx].Text;
                        }
                        else
                        {
                            string raw = fallbackItems![idx];
                            itemText = MacMarkdownParser.TryParseTaskPrefix(raw, out _, out string parsedText)
                                ? parsedText
                                : raw;
                        }

                        AppendRichTextPlainFallback(itemText, sb);
                    }
                    hasAny = true;
                    break;
                }

                case MacMarkdownBlockKind.Table:
                {
                    IReadOnlyList<IReadOnlyList<string>> rows = block.TableRows ?? Array.Empty<IReadOnlyList<string>>();
                    int colCount = 0;
                    for (int r = 0; r < rows.Count; r++)
                    {
                        if (rows[r].Count > colCount)
                            colCount = rows[r].Count;
                    }

                    if (rows.Count == 0 || colCount <= 0)
                        break;

                    if (hasAny)
                        sb.Append('\n');

                    for (int r = 0; r < rows.Count; r++)
                    {
                        if (r > 0)
                            sb.Append('\n');

                        IReadOnlyList<string> row = rows[r];
                        for (int c = 0; c < colCount; c++)
                        {
                            if (c > 0)
                                sb.Append('\t');
                            if (c < row.Count && !string.IsNullOrEmpty(row[c]))
                                AppendRichTextPlainFallback(row[c], sb);
                        }
                    }

                    hasAny = true;
                    break;
                }
            }
        }

        return sb.ToString();
    }

    private static void AppendRichTextPlainFallback(string? text, StringBuilder sb)
    {
        if (string.IsNullOrEmpty(text))
            return;

        string[] hardLines = text!.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int hl = 0; hl < hardLines.Length; hl++)
        {
            if (hl > 0)
                sb.Append('\n');

            string hardLine = hardLines[hl];
            if (hardLine.Length == 0)
                continue;

            IReadOnlyList<MacMarkdownInlineSpan> spans = MacMarkdownParser.ParseInlines(hardLine);
            bool hasContentOnLine = false;
            bool pendingSpace = false;

            for (int s = 0; s < spans.Count; s++)
            {
                MacMarkdownInlineSpan span = spans[s];
                if (span.Kind == MacMarkdownInlineKind.Code)
                {
                    if (pendingSpace && hasContentOnLine)
                        sb.Append(' ');
                    pendingSpace = false;
                    sb.Append(span.Text);
                    hasContentOnLine = true;
                    continue;
                }

                List<string> tokens = TokenizeWordsAndSpaces(span.Text);
                for (int t = 0; t < tokens.Count; t++)
                {
                    string token = tokens[t];
                    if (token.Length > 0 && token[0] == ' ')
                    {
                        if (hasContentOnLine)
                            pendingSpace = true;
                        continue;
                    }

                    if (pendingSpace && hasContentOnLine)
                        sb.Append(' ');
                    pendingSpace = false;
                    sb.Append(token);
                    hasContentOnLine = true;
                }
            }
        }
    }

    private MacTextSelection GetClampedSelection()
    {
        string plain = GetDocumentPlainText();
        return _selection.Clamp(plain.Length);
    }

    private void SetSelection(MacTextSelection next)
    {
        string plain = GetDocumentPlainText();
        MacTextSelection previous = _selection.Clamp(plain.Length);
        MacTextSelection clamped = _allowSelection ? next.Clamp(plain.Length) : MacTextSelection.Empty;

        if (_selection == clamped && previous == clamped)
            return;

        bool rangeChanged =
            (previous.Length > 0 || clamped.Length > 0) &&
            (previous.Start != clamped.Start || previous.Length != clamped.Length);

        _selection = clamped;
        InvalidateVisual();

        if (rangeChanged)
            SelectionChanged?.Invoke(clamped.GetSelectedText(plain));
    }

    private void UpdateHoverAndCursor(MacPoint windowPoint)
    {
        if (!IsEnabled || !Bounds.Contains(windowPoint))
        {
            Cursor = MacCursorType.Arrow;
            if (_hoveredLinkUrl != null || _hoveredCopyButtonIndex >= 0)
            {
                _hoveredLinkUrl = null;
                _hoveredCopyButtonIndex = -1;
                InvalidateVisual();
            }
            return;
        }

        int hitCopyBtn = HitTestCopyButton(windowPoint);
        string? hitUrl = hitCopyBtn < 0 ? HitTestLink(windowPoint) : null;

        if (hitCopyBtn >= 0 || hitUrl != null)
        {
            Cursor = MacCursorType.Hand;
        }
        else if (_allowSelection &&
                 TryHitTestSelectablePosition(windowPoint, out _, out bool isOverText, out _) &&
                 isOverText)
        {
            Cursor = MacCursorType.IBeam;
        }
        else
        {
            Cursor = MacCursorType.Arrow;
        }

        if (_hoveredCopyButtonIndex != hitCopyBtn || !string.Equals(_hoveredLinkUrl, hitUrl, StringComparison.Ordinal))
        {
            _hoveredCopyButtonIndex = hitCopyBtn;
            _hoveredLinkUrl = hitUrl;
            InvalidateVisual();
        }
    }

    private static void IndexBlockSelectableText(
        CachedBlockLayout cachedBlock,
        int blockIndex,
        float contentWidth,
        StringBuilder sb,
        List<SelectableLine> selectableLines,
        ref bool hasAnyPlainText)
    {
        switch (cachedBlock.Block.Kind)
        {
            case MacMarkdownBlockKind.Heading1:
            case MacMarkdownBlockKind.Heading2:
            case MacMarkdownBlockKind.Heading3:
            case MacMarkdownBlockKind.Heading4:
            case MacMarkdownBlockKind.Heading5:
            case MacMarkdownBlockKind.Heading6:
            case MacMarkdownBlockKind.Paragraph:
                if (cachedBlock.RichText != null)
                {
                    if (hasAnyPlainText)
                        sb.Append('\n');
                    AppendRichTextIndex(cachedBlock.RichText, 0f, cachedBlock.Y, blockIndex, sb, selectableLines);
                    hasAnyPlainText = true;
                }
                break;

            case MacMarkdownBlockKind.BlockQuote:
                if (cachedBlock.RichText != null)
                {
                    if (hasAnyPlainText)
                        sb.Append('\n');
                    AppendRichTextIndex(
                        cachedBlock.RichText,
                        BlockQuoteBarWidth + BlockQuotePadX,
                        cachedBlock.Y + BlockQuotePadY,
                        blockIndex,
                        sb,
                        selectableLines);
                    hasAnyPlainText = true;
                }
                break;

            case MacMarkdownBlockKind.CodeBlock:
            {
                CachedCodeBlockLayout? code = cachedBlock.CodeBlock;
                if (code == null)
                    break;

                if (hasAnyPlainText)
                    sb.Append('\n');

                float codeStartY = cachedBlock.Y + code.HeaderHeight + CodePadY;
                for (int l = 0; l < code.Lines.Length; l++)
                {
                    if (l > 0)
                        sb.Append('\n');

                    int lineStart = sb.Length;
                    code.LinePlainStarts[l] = lineStart;
                    string lineText = code.Lines[l];
                    sb.Append(lineText);
                    int lineEnd = sb.Length;

                    selectableLines.Add(new SelectableLine(
                        contentX: CodePadX,
                        contentY: codeStartY + l * code.LineHeight,
                        width: code.LineWidths[l],
                        height: code.LineHeight,
                        textStart: lineStart,
                        textLength: lineText.Length,
                        unitStart: lineStart,
                        unitEnd: lineEnd,
                        blockIndex: blockIndex,
                        isCodeLine: true,
                        richLine: null,
                        codeLineIndex: l,
                        codeStyle: code.CodeStyle));
                }

                hasAnyPlainText = true;
                break;
            }

            case MacMarkdownBlockKind.BulletList:
            case MacMarkdownBlockKind.NumberedList:
            {
                CachedListItemLayout[]? items = cachedBlock.ListItems;
                if (items == null || items.Length == 0)
                    break;

                if (hasAnyPlainText)
                    sb.Append('\n');

                float gutterW = cachedBlock.Block.Kind == MacMarkdownBlockKind.NumberedList
                    ? NumberGutterWidth
                    : BulletGutterWidth;

                for (int idx = 0; idx < items.Length; idx++)
                {
                    if (idx > 0)
                        sb.Append('\n');
                    AppendRichTextIndex(
                        items[idx].Layout,
                        gutterW,
                        cachedBlock.Y + items[idx].LocalY,
                        blockIndex,
                        sb,
                        selectableLines);
                }

                hasAnyPlainText = true;
                break;
            }

            case MacMarkdownBlockKind.TaskList:
            {
                CachedListItemLayout[]? items = cachedBlock.ListItems;
                if (items == null || items.Length == 0)
                    break;

                if (hasAnyPlainText)
                    sb.Append('\n');

                for (int idx = 0; idx < items.Length; idx++)
                {
                    if (idx > 0)
                        sb.Append('\n');
                    AppendRichTextIndex(
                        items[idx].Layout,
                        TaskGutterWidth,
                        cachedBlock.Y + items[idx].LocalY,
                        blockIndex,
                        sb,
                        selectableLines);
                }

                hasAnyPlainText = true;
                break;
            }

            case MacMarkdownBlockKind.Table:
            {
                CachedTableLayout? table = cachedBlock.Table;
                if (table == null || table.ColumnCount <= 0 || table.RowHeights.Length == 0)
                    break;

                if (hasAnyPlainText)
                    sb.Append('\n');

                float colW = contentWidth / table.ColumnCount;
                for (int r = 0; r < table.RowHeights.Length; r++)
                {
                    if (r > 0)
                        sb.Append('\n');

                    float ry = cachedBlock.Y + table.RowOffsets[r];
                    float rh = table.RowHeights[r];
                    RichTextLayout[] rowCells = table.CellLayouts[r];

                    for (int c = 0; c < table.ColumnCount; c++)
                    {
                        if (c > 0)
                            sb.Append('\t');

                        RichTextLayout cellLayout = rowCells[c];
                        float cellX = c * colW + TableCellPadX;
                        float textY = ry + Math.Max(TableCellPadY, (rh - cellLayout.Height) * 0.5f);
                        AppendRichTextIndex(cellLayout, cellX, textY, blockIndex, sb, selectableLines);
                    }
                }

                hasAnyPlainText = true;
                break;
            }
        }
    }

    private static void AppendRichTextIndex(
        RichTextLayout layout,
        float originX,
        float originY,
        int blockIndex,
        StringBuilder sb,
        List<SelectableLine> selectableLines)
    {
        List<RichLine> lines = layout.Lines;
        if (lines.Count == 0)
            return;

        int unitStart = sb.Length;
        int firstAddedIndex = selectableLines.Count;
        float y = originY;

        for (int l = 0; l < lines.Count; l++)
        {
            RichLine line = lines[l];
            if (l > 0)
            {
                if (line.StartsHardLine)
                    sb.Append('\n');
                else if (lines[l - 1].EndedWithSoftBreakSpace)
                    sb.Append(' ');
            }

            int linePlainStart = sb.Length;
            List<RichSegment> segments = line.Segments;
            float lineWidth = 0f;

            for (int s = 0; s < segments.Count; s++)
            {
                RichSegment seg = segments[s];
                int segStart = sb.Length;
                segments[s] = seg.WithPlainStart(segStart);
                sb.Append(seg.Text);

                float segRight = seg.X + seg.Width;
                if (segRight > lineWidth)
                    lineWidth = segRight;
            }

            int linePlainLen = sb.Length - linePlainStart;
            line.SetPlainRange(linePlainStart, linePlainLen);

            selectableLines.Add(new SelectableLine(
                contentX: originX,
                contentY: y,
                width: lineWidth,
                height: line.Height,
                textStart: linePlainStart,
                textLength: linePlainLen,
                unitStart: unitStart,
                unitEnd: unitStart,
                blockIndex: blockIndex,
                isCodeLine: false,
                richLine: line,
                codeLineIndex: -1,
                codeStyle: null));

            y += line.Height;
        }

        int unitEnd = sb.Length;
        for (int idx = firstAddedIndex; idx < selectableLines.Count; idx++)
        {
            selectableLines[idx] = selectableLines[idx].WithUnitRange(unitStart, unitEnd);
        }
    }

    private void DrawRichLineSelection(
        IMacCanvas canvas,
        RichLine line,
        float originX,
        float lineY,
        float lineH,
        MacColor selectionFill)
    {
        int selStart = Math.Max(_selection.Start, line.PlainStart);
        int selEnd = Math.Min(_selection.End, line.PlainEnd);
        if (selEnd <= selStart)
            return;

        float x0 = MeasureRichLineXForPlainIndex(line, selStart);
        float x1 = MeasureRichLineXForPlainIndex(line, selEnd);
        float selH = Math.Max(4f, lineH - 2f);
        float selY = lineY + (lineH - selH) * 0.5f;

        canvas.DrawRoundRect(
            new MacRect(originX + x0, selY, Math.Max(3f, x1 - x0), selH),
            new MacCornerRadius(3f),
            new MacSolidBrush(selectionFill),
            squircle: false);
    }

    private void DrawCodeLineSelection(
        IMacCanvas canvas,
        CachedCodeBlockLayout code,
        int lineIndex,
        string lineText,
        float textX,
        float lineY,
        float lineH,
        MacTextStyle codeStyle,
        MacColor selectionFill)
    {
        int lineStart = code.LinePlainStarts[lineIndex];
        int lineEnd = lineStart + lineText.Length;
        int selStart = Math.Max(_selection.Start, lineStart);
        int selEnd = Math.Min(_selection.End, lineEnd);
        bool includesLineBreak = _selection.Start <= lineEnd &&
                                 _selection.End > lineEnd &&
                                 lineIndex < code.Lines.Length - 1;

        if (selEnd <= selStart && !includesLineBreak)
            return;

        int relStart = MathHelper.Clamp(selStart - lineStart, 0, lineText.Length);
        int relEnd = MathHelper.Clamp(selEnd - lineStart, 0, lineText.Length);
        float x0 = MeasureCodePrefixWithTabs(lineText, relStart, codeStyle);
        float x1 = MeasureCodePrefixWithTabs(lineText, relEnd, codeStyle);
        if (includesLineBreak)
            x1 += codeStyle.FontSize * 0.5f;

        canvas.DrawRoundRect(
            new MacRect(textX + x0, lineY + 1f, Math.Max(3f, x1 - x0), Math.Max(4f, lineH - 2f)),
            new MacCornerRadius(2.5f),
            new MacSolidBrush(selectionFill),
            squircle: false);
    }

    private void DrawSyntaxHighlightedCodeLine(
        IMacCanvas canvas,
        string lineText,
        IReadOnlyList<MacCodeToken> tokens,
        float originX,
        float lineY,
        float lineHeight,
        MacTextStyle baseCodeStyle,
        MacTheme theme)
    {
        if (string.IsNullOrEmpty(lineText) || tokens.Count == 0)
            return;

        float cursorX = originX;
        int col = 0;

        for (int t = 0; t < tokens.Count; t++)
        {
            MacCodeToken tok = tokens[t];
            if (tok.Length <= 0 || tok.Start >= lineText.Length)
                continue;

            int safeLen = Math.Min(tok.Length, lineText.Length - tok.Start);
            string seg = lineText.Substring(tok.Start, safeLen);
            string displaySeg = ExpandCodeTabsSegment(seg, ref col);
            float segW = MeasureSpanWidth(displaySeg, baseCodeStyle);

            if (!IsAllHorizontalSpaces(seg))
            {
                MacColor color = ApplyElementOpacity(MacCodeSyntaxTokenizer.ResolveTokenColor(tok.Kind, theme));
                MacFontWeight weight = tok.Kind == MacCodeTokenKind.Keyword || tok.Kind == MacCodeTokenKind.Heading
                    ? MacFontWeight.SemiBold
                    : MacFontWeight.Regular;

                MacTextStyle tokenStyle = baseCodeStyle with
                {
                    Color = color,
                    Weight = weight
                };

                canvas.DrawText(displaySeg, new MacRect(cursorX, lineY, Math.Max(segW + 4f, 8f), lineHeight + 1f), tokenStyle);
            }

            cursorX += segW;
        }
    }

    private void DrawCodeCopyButton(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect rect,
        bool isHovered,
        bool isPressed,
        bool isCopied)
    {
        if (rect.IsEmpty)
            return;

        MacColor accentGreen = theme.IsDark ? MacColor.FromHex("#30D158") : MacColor.FromHex("#248A3D");

        MacColor fill;
        MacColor stroke;
        MacColor fg;

        if (isCopied)
        {
            fill = accentGreen.WithOpacity(theme.IsDark ? 0.22 : 0.14);
            stroke = accentGreen.WithOpacity(theme.IsDark ? 0.48 : 0.36);
            fg = accentGreen;
        }
        else if (isPressed)
        {
            fill = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : MacColor.FromRgba(0, 0, 0, 0.10);
            stroke = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.24) : MacColor.FromRgba(0, 0, 0, 0.16);
            fg = theme.LabelColor;
        }
        else if (isHovered)
        {
            fill = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.12) : MacColor.FromRgba(0, 0, 0, 0.075);
            stroke = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.20) : MacColor.FromRgba(0, 0, 0, 0.13);
            fg = theme.LabelColor;
        }
        else
        {
            fill = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.065) : MacColor.FromRgba(0, 0, 0, 0.042);
            stroke = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.12) : MacColor.FromRgba(0, 0, 0, 0.09);
            fg = theme.SecondaryLabelColor;
        }

        MacCornerRadius pillRadius = new(rect.Height * 0.5f);
        canvas.DrawRoundRect(
            rect,
            pillRadius,
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: ApplyElementOpacity(stroke),
            strokeWidth: 0.75f,
            squircle: false);

        MacColor effectiveFg = ApplyElementOpacity(fg);
        string label = isCopied
            ? MacLocalization.Current.Pick("已复制", "Copied")
            : MacLocalization.Current.Pick("复制", "Copy");

        MacTextStyle labelStyle = theme.Typography.Caption2 with
        {
            FontSize = 10f,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = 0.15f,
            Color = effectiveFg,
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None,
            WordWrap = false
        };

        if (rect.Width >= 50f)
        {
            float iconSize = 9.5f;
            float iconX = rect.X + 7f;
            float iconY = rect.Y + (rect.Height - iconSize) * 0.5f;
            MacRect iconRect = new(iconX, iconY, iconSize, iconSize);

            if (isCopied)
            {
                var checkPath = new MacVectorPath()
                    .MoveTo(iconRect.X + iconSize * 0.14f, iconRect.Y + iconSize * 0.54f)
                    .LineTo(iconRect.X + iconSize * 0.42f, iconRect.Y + iconSize * 0.80f)
                    .LineTo(iconRect.X + iconSize * 0.88f, iconRect.Y + iconSize * 0.24f);
                canvas.DrawPath(checkPath, fill: null, stroke: effectiveFg, strokeWidth: 1.4f, roundCap: true);
            }
            else
            {
                MacRect backSheet = new(iconRect.X + 0.5f, iconRect.Y + 0.5f, iconSize * 0.62f, iconSize * 0.72f);
                MacRect frontSheet = new(iconRect.X + iconSize * 0.34f, iconRect.Y + iconSize * 0.24f, iconSize * 0.62f, iconSize * 0.72f);
                canvas.DrawRoundRect(backSheet, new MacCornerRadius(1.5f), fill: null, stroke: effectiveFg.MultiplyOpacity(0.75), strokeWidth: 1f, squircle: false);
                canvas.DrawRoundRect(frontSheet, new MacCornerRadius(1.5f), fill: null, stroke: effectiveFg, strokeWidth: 1f, squircle: false);
            }

            MacRect textRect = new(iconRect.Right + 2f, rect.Y, Math.Max(1f, rect.Right - (iconRect.Right + 2f) - 4f), rect.Height);
            canvas.DrawText(label, textRect, labelStyle);
        }
        else
        {
            canvas.DrawText(label, rect, labelStyle);
        }
    }

    private int HitTestCopyButton(MacPoint windowPoint)
    {
        if (Bounds.IsEmpty || !Bounds.Contains(windowPoint) || _blocks.Count == 0)
            return -1;

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.Width <= 1f)
            return -1;

        DocumentLayoutCache cache = EnsureLayoutCache(EffectiveTheme, inner.Width);
        if (cache.CodeBlockIndices.Length == 0 || cache.Blocks.Length == 0)
            return -1;

        MacPoint contentPoint = new(windowPoint.X - inner.X, windowPoint.Y - inner.Y + _scrollOffsetY);
        CachedBlockLayout[] blocks = cache.Blocks;
        int startBlock = FindFirstBlockEndingAtOrAfter(blocks, contentPoint.Y - CopyButtonHitInflate);

        for (int i = startBlock; i < blocks.Length; i++)
        {
            CachedBlockLayout block = blocks[i];
            if (block.Y - CopyButtonHitInflate > contentPoint.Y)
                break;

            CachedCodeBlockLayout? code = block.CodeBlock;
            if (code != null && code.CopyButtonContentRect.Inflate(CopyButtonHitInflate, CopyButtonHitInflate).Contains(contentPoint))
                return code.CodeBlockIndex;
        }

        return -1;
    }

    private bool TryHitTestSelectablePosition(
        MacPoint windowPoint,
        out int charIndex,
        out bool isOverSelectableText,
        out SelectableLine hitLine)
    {
        charIndex = 0;
        isOverSelectableText = false;
        hitLine = default;

        if (Bounds.IsEmpty || _blocks.Count == 0)
            return false;

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.Width <= 1f)
            return false;

        DocumentLayoutCache cache = EnsureLayoutCache(EffectiveTheme, inner.Width);
        SelectableLine[] lines = cache.SelectableLines;
        if (lines.Length == 0)
            return false;

        CachedBlockLayout[] blocks = cache.Blocks;
        if (blocks.Length == 0)
            return false;

        float contentX = windowPoint.X - inner.X;
        float contentY = windowPoint.Y - inner.Y + _scrollOffsetY;

        if (contentY < blocks[0].Y)
        {
            hitLine = lines[0];
            charIndex = contentY < blocks[0].Y - 6f ? 0 : HitTestLineCharacterIndex(cache, hitLine, contentX);
            return true;
        }

        if (contentY > blocks[blocks.Length - 1].Bottom)
        {
            hitLine = lines[lines.Length - 1];
            charIndex = contentY > blocks[blocks.Length - 1].Bottom + 6f
                ? cache.PlainText.Length
                : HitTestLineCharacterIndex(cache, hitLine, contentX);
            return true;
        }

        int blockIdx = FindFirstBlockEndingAtOrAfter(blocks, contentY);
        if (blockIdx >= blocks.Length)
            blockIdx = blocks.Length - 1;

        bool foundDirect = false;
        bool foundNearest = false;
        float bestVDist = float.MaxValue;
        float bestHDist = float.MaxValue;
        SelectableLine bestLine = lines[0];

        void InspectBlock(int bIdx)
        {
            CachedBlockLayout blk = blocks[bIdx];
            int first = blk.FirstSelectableLineIndex;
            int count = blk.SelectableLineCount;
            for (int i = 0; i < count; i++)
            {
                SelectableLine line = lines[first + i];
                float lineRight = line.ContentX + Math.Max(line.Width, 4f);
                if (contentY >= line.ContentY &&
                    contentY <= line.ContentBottom &&
                    contentX >= line.ContentX - 2f &&
                    contentX <= lineRight + 4f)
                {
                    bestLine = line;
                    foundDirect = true;
                    foundNearest = true;
                    return;
                }

                float vDist = contentY < line.ContentY
                    ? (line.ContentY - contentY)
                    : (contentY > line.ContentBottom ? (contentY - line.ContentBottom) : 0f);
                float hDist = contentX < line.ContentX
                    ? (line.ContentX - contentX)
                    : (contentX > lineRight ? (contentX - lineRight) : 0f);

                bool isBetter = !foundNearest ||
                                vDist < bestVDist - 0.5f ||
                                (Math.Abs(vDist - bestVDist) <= 0.5f && hDist < bestHDist);
                if (isBetter)
                {
                    bestVDist = vDist;
                    bestHDist = hDist;
                    bestLine = line;
                    foundNearest = true;
                }
            }
        }

        InspectBlock(blockIdx);

        if (!foundDirect && (blocks[blockIdx].SelectableLineCount == 0 || contentY < blocks[blockIdx].Y))
        {
            for (int prev = blockIdx - 1; prev >= 0; prev--)
            {
                if (blocks[prev].SelectableLineCount > 0)
                {
                    InspectBlock(prev);
                    break;
                }
            }

            if (!foundDirect)
            {
                for (int next = blockIdx + 1; next < blocks.Length; next++)
                {
                    if (blocks[next].SelectableLineCount > 0)
                    {
                        InspectBlock(next);
                        break;
                    }
                }
            }
        }

        if (!foundNearest)
            return false;

        hitLine = bestLine;
        isOverSelectableText = foundDirect;
        charIndex = HitTestLineCharacterIndex(cache, hitLine, contentX);
        return true;
    }

    private static int HitTestLineCharacterIndex(DocumentLayoutCache cache, SelectableLine line, float contentX)
    {
        if (line.TextLength <= 0)
            return line.TextStart;

        float localX = contentX - line.ContentX;
        if (localX <= 0f)
            return line.TextStart;

        if (line.IsCodeLine)
        {
            CachedCodeBlockLayout? code = cache.Blocks[line.BlockIndex].CodeBlock;
            if (code == null || line.CodeLineIndex < 0 || line.CodeLineIndex >= code.Lines.Length)
                return line.TextStart;

            string codeLine = code.Lines[line.CodeLineIndex];
            int col = HitTestCodeLineWithTabs(codeLine, localX, line.CodeStyle ?? code.CodeStyle);
            return line.TextStart + col;
        }

        RichLine? richLine = line.RichLine;
        if (richLine == null || richLine.Segments.Count == 0)
            return line.TextStart;

        List<RichSegment> segments = richLine.Segments;
        for (int s = 0; s < segments.Count; s++)
        {
            RichSegment seg = segments[s];
            if (localX <= seg.X)
                return seg.PlainStart;

            if (localX < seg.X + seg.Width)
            {
                float relX = seg.Kind == MacMarkdownInlineKind.Code
                    ? (localX - (seg.X + InlineCodePadX))
                    : (localX - seg.X);
                MacTextStyle singleLine = (!seg.Style.WordWrap && seg.Style.Trimming == MacTextTrimming.None)
                    ? seg.Style
                    : seg.Style with { WordWrap = false, Trimming = MacTextTrimming.None };
                int offset = MacTextMetrics.HitTestCaretIndex(seg.Text, relX, singleLine);
                return seg.PlainStart + offset;
            }
        }

        return line.TextEnd;
    }

    private static float MeasureRichLineXForPlainIndex(RichLine line, int plainIndex)
    {
        List<RichSegment> segments = line.Segments;
        if (segments.Count == 0 || plainIndex <= line.PlainStart)
            return 0f;

        for (int s = 0; s < segments.Count; s++)
        {
            RichSegment seg = segments[s];
            if (plainIndex <= seg.PlainStart)
                return seg.X;

            if (plainIndex < seg.PlainEnd)
            {
                int localLen = plainIndex - seg.PlainStart;
                float prefixW = MeasurePrefixWidth(seg.Text, localLen, seg.Style);
                if (seg.Kind == MacMarkdownInlineKind.Code)
                    return Math.Min(seg.X + seg.Width, seg.X + InlineCodePadX + prefixW);

                return Math.Min(seg.X + seg.Width, seg.X + prefixW);
            }
        }

        RichSegment last = segments[segments.Count - 1];
        return last.X + last.Width;
    }

    private static float MeasurePrefixWidth(string text, int length, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(text) || length <= 0)
            return 0f;

        int clamped = Math.Min(length, text.Length);
        if (clamped > 0 && clamped < text.Length &&
            char.IsHighSurrogate(text[clamped - 1]) && char.IsLowSurrogate(text[clamped]))
        {
            clamped--;
        }

        if (clamped <= 0)
            return 0f;

        MacTextStyle singleLine = (!style.WordWrap && style.Trimming == MacTextTrimming.None)
            ? style
            : style with { WordWrap = false, Trimming = MacTextTrimming.None };
        return MacTextMetrics.MeasurePrefixWidth(text, clamped, singleLine);
    }

    private static string ExpandCodeTabs(string text)
    {
        int col = 0;
        return ExpandCodeTabsSegment(text, ref col);
    }

    private static string ExpandCodeTabsSegment(string text, ref int column)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        if (text.IndexOf('\t') < 0)
        {
            column = AdvanceVisualColumn(text, 0, text.Length, column);
            return text;
        }

        var sb = new StringBuilder(text.Length + CodeTabSize * 2);
        int len = text.Length;
        for (int i = 0; i < len; i++)
        {
            char ch = text[i];
            if (ch == '\t')
            {
                int spaces = CodeTabSize - (column % CodeTabSize);
                sb.Append(' ', spaces);
                column += spaces;
            }
            else if (char.IsHighSurrogate(ch) && i + 1 < len && char.IsLowSurrogate(text[i + 1]))
            {
                sb.Append(ch);
                sb.Append(text[i + 1]);
                column++;
                i++;
            }
            else
            {
                sb.Append(ch);
                column++;
            }
        }

        return sb.ToString();
    }

    private static int AdvanceVisualColumn(string text, int start, int length, int column)
    {
        int end = start + length;
        for (int i = start; i < end; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < end && char.IsLowSurrogate(text[i + 1]))
                i++;
            column++;
        }

        return column;
    }

    private static bool IsAllHorizontalSpaces(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != ' ' && text[i] != '\t')
                return false;
        }

        return true;
    }

    private static float MeasureCodeLineWidthWithTabs(string lineText, MacTextStyle codeStyle)
    {
        if (string.IsNullOrEmpty(lineText))
            return 0f;

        return MeasureSpanWidth(ExpandCodeTabs(lineText), codeStyle);
    }

    private static float MeasureCodePrefixWithTabs(string lineText, int charCount, MacTextStyle codeStyle)
    {
        if (string.IsNullOrEmpty(lineText) || charCount <= 0)
            return 0f;

        int safe = Math.Min(charCount, lineText.Length);
        if (safe > 0 && safe < lineText.Length &&
            char.IsHighSurrogate(lineText[safe - 1]) && char.IsLowSurrogate(lineText[safe]))
        {
            safe--;
        }

        if (safe <= 0)
            return 0f;

        string prefix = safe == lineText.Length ? lineText : lineText.Substring(0, safe);
        return MeasureSpanWidth(ExpandCodeTabs(prefix), codeStyle);
    }

    private static int HitTestCodeLineWithTabs(string lineText, float localX, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(lineText) || localX <= 0f)
            return 0;

        MacTextStyle singleLine = (!style.WordWrap && style.Trimming == MacTextTrimming.None)
            ? style
            : style with { WordWrap = false, Trimming = MacTextTrimming.None };

        if (lineText.IndexOf('\t') < 0)
            return MacTextMetrics.HitTestCaretIndex(lineText, localX, singleLine);

        string expanded = ExpandCodeTabs(lineText);
        int visIdx = MacTextMetrics.HitTestCaretIndex(expanded, localX, singleLine);
        if (visIdx <= 0)
            return 0;
        if (visIdx >= expanded.Length)
            return lineText.Length;

        int col = 0;
        int visPos = 0;
        int len = lineText.Length;
        for (int i = 0; i < len; i++)
        {
            char ch = lineText[i];
            if (ch == '\t')
            {
                int spaces = CodeTabSize - (col % CodeTabSize);
                int nextVis = visPos + spaces;
                if (visIdx <= visPos)
                    return i;
                if (visIdx < nextVis)
                {
                    float x0 = visPos > 0 ? MeasureSpanWidth(expanded.Substring(0, visPos), singleLine) : 0f;
                    float x1 = MeasureSpanWidth(expanded.Substring(0, nextVis), singleLine);
                    return localX < (x0 + x1) * 0.5f ? i : i + 1;
                }

                visPos = nextVis;
                col += spaces;
            }
            else if (char.IsHighSurrogate(ch) && i + 1 < len && char.IsLowSurrogate(lineText[i + 1]))
            {
                int nextVis = visPos + 2;
                if (visIdx <= visPos || visIdx < nextVis)
                    return i;

                visPos = nextVis;
                col++;
                i++;
            }
            else
            {
                int nextVis = visPos + 1;
                if (visIdx <= visPos)
                    return i;

                visPos = nextVis;
                col++;
            }
        }

        return len;
    }

    private static void CollectLayoutLinks(
        RichTextLayout layout,
        float originX,
        float originY,
        ref List<LinkHitRegion>? target)
    {
        float y = originY;
        List<RichLine> lines = layout.Lines;
        for (int l = 0; l < lines.Count; l++)
        {
            RichLine line = lines[l];
            List<RichSegment> segments = line.Segments;
            for (int s = 0; s < segments.Count; s++)
            {
                RichSegment seg = segments[s];
                if (seg.Kind == MacMarkdownInlineKind.Link && !string.IsNullOrEmpty(seg.Url))
                {
                    target ??= new List<LinkHitRegion>();
                    target.Add(new LinkHitRegion(
                        new MacRect(originX + seg.X, y, seg.Width, line.Height),
                        seg.Url!));
                }
            }

            y += line.Height;
        }
    }

    private string? HitTestLink(MacPoint windowPoint)
    {
        if (Bounds.IsEmpty || !Bounds.Contains(windowPoint) || _blocks.Count == 0)
            return null;

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.Width <= 1f)
            return null;

        DocumentLayoutCache cache = EnsureLayoutCache(EffectiveTheme, inner.Width);
        if (!cache.HasLinks || cache.Blocks.Length == 0)
            return null;

        MacPoint contentPoint = new(windowPoint.X - inner.X, windowPoint.Y - inner.Y + _scrollOffsetY);
        float queryY = contentPoint.Y;
        CachedBlockLayout[] blocks = cache.Blocks;
        int startIndex = FindFirstBlockEndingAtOrAfter(blocks, queryY - LinkHitInflate);

        for (int i = startIndex; i < blocks.Length; i++)
        {
            CachedBlockLayout block = blocks[i];
            if (block.Y - LinkHitInflate > queryY)
                break;

            LinkHitRegion[] regions = block.LinkRegions;
            for (int r = 0; r < regions.Length; r++)
            {
                if (regions[r].Bounds.Inflate(LinkHitInflate, LinkHitInflate).Contains(contentPoint))
                    return regions[r].Url;
            }
        }

        return null;
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        float clamped = MathHelper.Clamp(newOffset, 0f, _maxScrollOffsetY);
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private MacColor ResolveColor(MacColor color, bool applyOpacity) =>
        applyOpacity ? ApplyElementOpacity(color) : color;

    private static MacColor GetBlockQuoteTextColor(MacTheme theme) =>
        theme.IsDark
            ? theme.LabelColor.MultiplyOpacity(0.84)
            : theme.LabelColor.MultiplyOpacity(0.76);

    private MacTextStyle ResolveInlineStyle(
        MacTheme theme,
        MacTextStyle baseStyle,
        MacMarkdownInlineKind kind,
        bool applyOpacity)
    {
        switch (kind)
        {
            case MacMarkdownInlineKind.Bold:
                return baseStyle with
                {
                    Weight = baseStyle.Weight >= MacFontWeight.SemiBold ? MacFontWeight.Bold : MacFontWeight.SemiBold
                };

            case MacMarkdownInlineKind.Italic:
                return baseStyle with
                {
                    Slant = MacFontSlant.Italic
                };

            case MacMarkdownInlineKind.BoldItalic:
                return baseStyle with
                {
                    Weight = MacFontWeight.Bold,
                    Slant = MacFontSlant.Italic
                };

            case MacMarkdownInlineKind.Strikethrough:
            {
                bool alreadyStruck = (baseStyle.Decorations & MacTextDecorations.Strikethrough) != 0;
                MacColor strikeForeground = alreadyStruck
                    ? (baseStyle.Color ?? ResolveColor(theme.SecondaryLabelColor, applyOpacity))
                    : (baseStyle.Color.HasValue
                        ? baseStyle.Color.Value.MultiplyOpacity(0.62)
                        : ResolveColor(theme.SecondaryLabelColor, applyOpacity));

                return baseStyle with
                {
                    Color = strikeForeground,
                    Decorations = baseStyle.Decorations | MacTextDecorations.Strikethrough,
                    DecorationColor = strikeForeground.MultiplyOpacity(0.92)
                };
            }

            case MacMarkdownInlineKind.Code:
                return baseStyle with
                {
                    FontFamily = "SF Mono",
                    FontSize = Math.Max(10.5f, baseStyle.FontSize - 1.2f),
                    Weight = MacFontWeight.Medium,
                    LetterSpacing = 0f,
                    Color = ResolveColor(theme.IsDark ? MacColor.FromHex("#FF7AB2") : MacColor.FromHex("#C41A16"), applyOpacity)
                };

            case MacMarkdownInlineKind.Link:
                return baseStyle with
                {
                    Weight = MacFontWeight.Medium,
                    Color = ResolveColor(theme.LinkColor, applyOpacity),
                    Decorations = baseStyle.Decorations | MacTextDecorations.Underline,
                    DecorationColor = ResolveColor(theme.LinkColor.WithOpacity(0.52), applyOpacity)
                };

            default:
                return baseStyle;
        }
    }

    private MacTextStyle CreateHeadingStyle(MacTheme theme, MacMarkdownBlockKind kind, bool applyOpacity) =>
        kind switch
        {
            MacMarkdownBlockKind.Heading1 => theme.Typography.Title1 with
            {
                FontFamily = "SF Pro Display",
                FontSize = 22f,
                Weight = MacFontWeight.Bold,
                LetterSpacing = -0.35f,
                LineHeight = 28f,
                Color = ResolveColor(theme.LabelColor, applyOpacity),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            },
            MacMarkdownBlockKind.Heading2 => theme.Typography.Title2 with
            {
                FontFamily = "SF Pro Display",
                FontSize = 17f,
                Weight = MacFontWeight.SemiBold,
                LetterSpacing = -0.25f,
                LineHeight = 23f,
                Color = ResolveColor(theme.LabelColor, applyOpacity),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            },
            MacMarkdownBlockKind.Heading3 => theme.Typography.Title3 with
            {
                FontSize = 14.5f,
                Weight = MacFontWeight.SemiBold,
                LetterSpacing = -0.10f,
                LineHeight = 20f,
                Color = ResolveColor(theme.LabelColor, applyOpacity),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            },
            MacMarkdownBlockKind.Heading4 => theme.Typography.Headline with
            {
                FontSize = 13.5f,
                Weight = MacFontWeight.SemiBold,
                LetterSpacing = -0.05f,
                LineHeight = 19f,
                Color = ResolveColor(theme.LabelColor, applyOpacity),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            },
            MacMarkdownBlockKind.Heading5 => theme.Typography.Callout with
            {
                FontSize = 12.5f,
                Weight = MacFontWeight.SemiBold,
                LetterSpacing = 0.04f,
                LineHeight = 18f,
                Color = ResolveColor(theme.LabelColor.MultiplyOpacity(0.84), applyOpacity),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            },
            _ => theme.Typography.Subheadline with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                LetterSpacing = 0.16f,
                LineHeight = 16.5f,
                Color = ResolveColor(theme.SecondaryLabelColor, applyOpacity),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            }
        };

    private MacTextStyle CreateBodyStyle(MacTheme theme, MacColor color, bool applyOpacity) =>
        theme.Typography.Body with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Regular,
            LetterSpacing = 0.02f,
            LineHeight = 20f,
            Color = ResolveColor(color, applyOpacity),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private MacTextStyle CreateTaskCompletedStyle(MacTheme theme, MacTextStyle pendingStyle, bool applyOpacity) =>
        _strikethroughCompletedTasks
            ? CreateBodyStyle(theme, theme.SecondaryLabelColor, applyOpacity) with
            {
                Decorations = MacTextDecorations.Strikethrough,
                DecorationColor = ResolveColor(theme.SecondaryLabelColor.WithOpacity(0.75), applyOpacity)
            }
            : pendingStyle;

    private MacTextStyle CreateTableHeaderStyle(MacTheme theme, bool applyOpacity) =>
        CreateBodyStyle(theme, theme.LabelColor, applyOpacity) with
        {
            FontSize = 12f,
            Weight = MacFontWeight.SemiBold,
            LineHeight = 17f
        };

    private MacTextStyle CreateTableCellStyle(MacTheme theme, bool applyOpacity) =>
        CreateBodyStyle(theme, theme.LabelColor, applyOpacity) with
        {
            FontSize = 12.5f,
            LineHeight = 18f
        };

    private MacTextStyle CreateCodeStyle(MacTheme theme, bool applyOpacity) =>
        theme.Typography.Body with
        {
            FontFamily = "SF Mono",
            FontSize = 12f,
            Weight = MacFontWeight.Regular,
            LetterSpacing = 0f,
            LineHeight = 18f,
            Color = ResolveColor(theme.IsDark ? MacColor.FromHex("#E6EDF3") : MacColor.FromHex("#1F2328"), applyOpacity),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private MacTextStyle CreateCodeLanguageStyle(MacTheme theme, bool applyOpacity) =>
        theme.Typography.Caption2 with
        {
            FontFamily = "SF Mono",
            FontSize = 10f,
            Weight = MacFontWeight.SemiBold,
            LetterSpacing = 0.35f,
            Color = ResolveColor(theme.SecondaryLabelColor, applyOpacity),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private static float MeasureSpanWidth(string text, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;

        MacTextStyle singleLine = (!style.WordWrap && style.Trimming == MacTextTrimming.None)
            ? style
            : style with { WordWrap = false, Trimming = MacTextTrimming.None };
        return MacTextMetrics.MeasureSingleLineWidth(text, singleLine);
    }

    private static float MeasureSpaceAdvance(MacTextStyle style)
    {
        if (MacTextMetrics.CustomMeasurer != null)
        {
            float ab = MeasureSpanWidth("ab", style);
            float aSpaceB = MeasureSpanWidth("a b", style);
            float diff = aSpaceB - ab;
            if (diff > 0.5f)
                return diff;
        }

        return MacTextMetrics.EstimateCharWidth(' ', style.FontSize, style.Weight) + style.LetterSpacing;
    }

    private static float ComputeWrapFitWidth(float measuredWidth, string text, MacTextStyle style)
    {
        if (measuredWidth <= 0f || string.IsNullOrEmpty(text))
            return 0f;

        float fitWidth = measuredWidth;

        // Account for italic / synthetic-oblique rightward ascender overhang (~14% of em size).
        if (style.Slant != MacFontSlant.Upright)
        {
            fitWidth += Math.Max(1.5f, style.FontSize * 0.14f);
        }

        // In fallback heuristic mode (no Skia / platform measurer registered), widen mixed CJK+ASCII
        // and wide punctuation estimates conservatively because CJK fallback fonts (Microsoft YaHei UI,
        // Noto Sans CJK SC) carry noticeably wider Latin and space advances than pure Latin UI fonts.
        if (MacTextMetrics.CustomMeasurer == null)
        {
            bool hasCjk = false;
            bool hasAscii = false;
            float wideSymbolExtra = 0f;

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch >= 0x2E80)
                {
                    hasCjk = true;
                }
                else if (ch >= 0x20 && ch <= 0x7E)
                {
                    hasAscii = true;
                }
                else if (ch == '\u2014' || ch == '\u2013' || ch == '\u2026')
                {
                    wideSymbolExtra += style.FontSize * 0.42f;
                }
            }

            fitWidth += wideSymbolExtra;
            if (hasCjk)
            {
                fitWidth *= hasAscii ? 1.09f : 1.04f;
            }
            else if (style.Weight >= MacFontWeight.Bold)
            {
                fitWidth *= 1.03f;
            }
        }

        return fitWidth;
    }

    private static int QuantizeHalfDip(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            return 0;

        double scaled = value * 2.0;
        if (scaled >= int.MaxValue)
            return int.MaxValue;

        return (int)Math.Floor(scaled);
    }

    private static int QuantizeTenths(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            return 0;

        double scaled = value * 10.0;
        if (scaled >= int.MaxValue)
            return int.MaxValue;

        return (int)Math.Round(scaled, MidpointRounding.AwayFromZero);
    }

    private static int FindFirstBlockEndingAtOrAfter(CachedBlockLayout[] blocks, float yThreshold)
    {
        int lo = 0;
        int hi = blocks.Length;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (blocks[mid].Bottom < yThreshold)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    private static int FindFirstVisibleListItemIndex(CachedListItemLayout[] items, float localCullTop)
    {
        int lo = 0;
        int hi = items.Length;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (items[mid].LocalY + items[mid].Layout.Height < localCullTop)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    private static int FindFirstVisibleTableRowIndex(float[] rowOffsets, float[] rowHeights, float localCullTop)
    {
        int lo = 0;
        int hi = rowOffsets.Length;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (rowOffsets[mid] + rowHeights[mid] < localCullTop)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    private static List<string> TokenizeWordsAndSpaces(string text)
    {
        var tokens = new List<string>();
        int len = text.Length;
        int i = 0;

        while (i < len)
        {
            if (text[i] == ' ' || text[i] == '\t')
            {
                while (i < len && (text[i] == ' ' || text[i] == '\t'))
                    i++;
                tokens.Add(" ");
                continue;
            }

            int start = i;
            MacGraphemeSlice firstSlice = MacGraphemeCluster.NextSlice(text, i);
            int firstEnd = firstSlice.EndIndex > i ? firstSlice.EndIndex : i + 1;
            int firstCp = DecodeCodePoint(text, i, firstEnd);

            if (firstSlice.ContainsEmojiPresentation || IsCjkOrWideBreakCodePoint(firstCp))
            {
                i = firstEnd;
                int attachedPunct = 0;
                while (i < len && attachedPunct < 3 && IsNoBreakBeforePunctuation(text[i]))
                {
                    int punctEnd = MacGraphemeCluster.GetNextClusterEnd(text, i);
                    i = punctEnd > i ? punctEnd : i + 1;
                    attachedPunct++;
                }

                tokens.Add(text.Substring(start, i - start));
                continue;
            }

            i = firstEnd;
            while (i < len && text[i] != ' ' && text[i] != '\t')
            {
                MacGraphemeSlice nextSlice = MacGraphemeCluster.NextSlice(text, i);
                int nextEnd = nextSlice.EndIndex > i ? nextSlice.EndIndex : i + 1;
                int nextCp = DecodeCodePoint(text, i, nextEnd);
                if (nextSlice.ContainsEmojiPresentation || IsCjkOrWideBreakCodePoint(nextCp))
                {
                    if (nextEnd - i == 1 && IsNoBreakBeforePunctuation(text[i]))
                    {
                        int attachedPunct = 0;
                        while (i < len && attachedPunct < 3 && IsNoBreakBeforePunctuation(text[i]))
                        {
                            int punctEnd = MacGraphemeCluster.GetNextClusterEnd(text, i);
                            i = punctEnd > i ? punctEnd : i + 1;
                            attachedPunct++;
                        }
                    }

                    break;
                }

                bool isBreakableHyphen = (nextEnd - i) == 1 && text[i] == '-' && text[i - 1] != '-';
                i = nextEnd;
                if (isBreakableHyphen)
                    break;
            }

            tokens.Add(text.Substring(start, i - start));
        }

        return tokens;
    }

    private static int DecodeCodePoint(string text, int startIndex, int endIndex)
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
        (cp >= 0xAC00 && cp <= 0xD7AF) ||
        (cp >= 0xF900 && cp <= 0xFAFF) ||
        (cp >= 0xFE30 && cp <= 0xFE6F) ||
        (cp >= 0xFF00 && cp <= 0xFFEF) ||
        (cp >= 0x20000 && cp <= 0x3FFFF);

    private static bool IsNoBreakBeforePunctuation(char c) =>
        c == '\uFF0C' || // ，
        c == '\u3002' || // 。
        c == '\u3001' || // 、
        c == '\uFF1B' || // ；
        c == '\uFF1A' || // ：
        c == '\uFF1F' || // ？
        c == '\uFF01' || // ！
        c == '\uFF09' || // ）
        c == '\u3011' || // 】
        c == '\u300B' || // 》
        c == '\u300D' || // 」
        c == '\u300F' || // 』
        c == '\u3009' || // 〉
        c == '\u3015' || // 〕
        c == '\u201D' || // ”
        c == '\u2019' || // ’
        c == '\uFF3D' || // ］
        c == '\uFF5D' || // ｝
        c == '\uFF05' || // ％
        c == '\u2026' || // …
        c == ',' ||
        c == '.' ||
        c == ';' ||
        c == ':' ||
        c == '?' ||
        c == '!' ||
        c == ')' ||
        c == ']' ||
        c == '}';

    private static bool CanMergeIntoLastSegment(
        List<RichSegment> segments,
        MacMarkdownInlineKind kind,
        string? url)
    {
        if (segments.Count == 0 || kind == MacMarkdownInlineKind.Code)
            return false;

        RichSegment last = segments[segments.Count - 1];
        return last.Kind == kind && string.Equals(last.Url, url, StringComparison.Ordinal);
    }

    private static bool TrimTrailingSpaceAndRemeasure(List<RichSegment> segments)
    {
        bool trimmed = false;
        while (segments.Count > 0)
        {
            int lastIdx = segments.Count - 1;
            RichSegment last = segments[lastIdx];
            if (last.Kind == MacMarkdownInlineKind.Code)
                break;

            string text = last.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                segments.RemoveAt(lastIdx);
                trimmed = true;
                continue;
            }

            int end = text.Length;
            while (end > 0 && (text[end - 1] == ' ' || text[end - 1] == '\t'))
                end--;

            if (end < text.Length)
            {
                string trimmedText = text.Substring(0, end);
                float trimmedWidth = MeasureSpanWidth(trimmedText, last.Style);
                segments[lastIdx] = new RichSegment(
                    trimmedText,
                    last.Kind,
                    last.Url,
                    last.X,
                    trimmedWidth,
                    last.Style);
                trimmed = true;
            }

            break;
        }

        return trimmed;
    }

    private static bool IsHeading(MacMarkdownBlockKind kind) =>
        kind == MacMarkdownBlockKind.Heading1 ||
        kind == MacMarkdownBlockKind.Heading2 ||
        kind == MacMarkdownBlockKind.Heading3 ||
        kind == MacMarkdownBlockKind.Heading4 ||
        kind == MacMarkdownBlockKind.Heading5 ||
        kind == MacMarkdownBlockKind.Heading6;

    private static float GetHeadingTopSpacing(MacMarkdownBlockKind kind) =>
        kind == MacMarkdownBlockKind.Heading1 ||
        kind == MacMarkdownBlockKind.Heading2 ||
        kind == MacMarkdownBlockKind.Heading3
            ? HeadingTopSpacing
            : MinorHeadingTopSpacing;

    private struct LayoutMeasureContext
    {
        private MacTextStyle? _lastSpaceStyle;
        private float _lastSpaceAdvance;

        public float MeasureSpaceAdvance(MacTextStyle style)
        {
            if (ReferenceEquals(_lastSpaceStyle, style))
                return _lastSpaceAdvance;

            float advance = MacMarkdownView.MeasureSpaceAdvance(style);
            _lastSpaceStyle = style;
            _lastSpaceAdvance = advance;
            return advance;
        }
    }

    private readonly struct LayoutCacheKey : IEquatable<LayoutCacheKey>
    {
        public LayoutCacheKey(
            long documentVersion,
            int quantizedWidthHalfDips,
            int quantizedBaseFontSizeTenths,
            MacThemeMode themeMode,
            IMacTextMeasurer? measurer,
            int fontRegistryRevision)
        {
            DocumentVersion = documentVersion;
            QuantizedWidthHalfDips = quantizedWidthHalfDips;
            QuantizedBaseFontSizeTenths = quantizedBaseFontSizeTenths;
            ThemeMode = themeMode;
            Measurer = measurer;
            FontRegistryRevision = fontRegistryRevision;
        }

        public long DocumentVersion { get; }
        public int QuantizedWidthHalfDips { get; }
        public int QuantizedBaseFontSizeTenths { get; }
        public MacThemeMode ThemeMode { get; }
        public IMacTextMeasurer? Measurer { get; }
        public int FontRegistryRevision { get; }

        public bool Equals(LayoutCacheKey other) =>
            DocumentVersion == other.DocumentVersion &&
            QuantizedWidthHalfDips == other.QuantizedWidthHalfDips &&
            QuantizedBaseFontSizeTenths == other.QuantizedBaseFontSizeTenths &&
            ThemeMode == other.ThemeMode &&
            ReferenceEquals(Measurer, other.Measurer) &&
            FontRegistryRevision == other.FontRegistryRevision;

        public override bool Equals(object? obj) => obj is LayoutCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + DocumentVersion.GetHashCode();
                hash = hash * 31 + QuantizedWidthHalfDips;
                hash = hash * 31 + QuantizedBaseFontSizeTenths;
                hash = hash * 31 + (int)ThemeMode;
                hash = hash * 31 + (Measurer != null ? RuntimeHelpers.GetHashCode(Measurer) : 0);
                hash = hash * 31 + FontRegistryRevision;
                return hash;
            }
        }
    }

    private sealed class DocumentLayoutCache
    {
        public static readonly DocumentLayoutCache Empty = new(
            default,
            theme: null,
            strikethroughCompletedTasks: true,
            contentWidth: 0f,
            blocks: Array.Empty<CachedBlockLayout>(),
            extentHeight: 0f,
            hasLinks: false,
            plainText: string.Empty,
            selectableLines: Array.Empty<SelectableLine>(),
            codeBlockIndices: Array.Empty<int>());

        public DocumentLayoutCache(
            LayoutCacheKey key,
            MacTheme? theme,
            bool strikethroughCompletedTasks,
            float contentWidth,
            CachedBlockLayout[] blocks,
            float extentHeight,
            bool hasLinks,
            string plainText,
            SelectableLine[] selectableLines,
            int[] codeBlockIndices)
        {
            Key = key;
            Theme = theme;
            StrikethroughCompletedTasks = strikethroughCompletedTasks;
            ContentWidth = contentWidth;
            Blocks = blocks;
            ExtentHeight = extentHeight;
            HasLinks = hasLinks;
            PlainText = plainText;
            SelectableLines = selectableLines;
            CodeBlockIndices = codeBlockIndices;
        }

        public LayoutCacheKey Key { get; }
        public MacTheme? Theme { get; }
        public bool StrikethroughCompletedTasks { get; }
        public float ContentWidth { get; }
        public CachedBlockLayout[] Blocks { get; }
        public float ExtentHeight { get; }
        public bool HasLinks { get; }
        public string PlainText { get; }
        public SelectableLine[] SelectableLines { get; }
        public int[] CodeBlockIndices { get; }
    }

    private sealed class CachedBlockLayout
    {
        public CachedBlockLayout(
            MacMarkdownBlock block,
            float y,
            float height,
            RichTextLayout? richText = null,
            CachedCodeBlockLayout? codeBlock = null,
            CachedListItemLayout[]? listItems = null,
            CachedTableLayout? table = null,
            LinkHitRegion[]? linkRegions = null)
        {
            Block = block;
            Y = y;
            Height = height;
            RichText = richText;
            CodeBlock = codeBlock;
            ListItems = listItems;
            Table = table;
            LinkRegions = linkRegions ?? Array.Empty<LinkHitRegion>();
        }

        public MacMarkdownBlock Block { get; }
        public float Y { get; }
        public float Height { get; }
        public float Bottom => Y + Height;
        public RichTextLayout? RichText { get; }
        public CachedCodeBlockLayout? CodeBlock { get; }
        public CachedListItemLayout[]? ListItems { get; }
        public CachedTableLayout? Table { get; }
        public LinkHitRegion[] LinkRegions { get; }
        public int FirstSelectableLineIndex { get; private set; }
        public int SelectableLineCount { get; private set; }

        public void SetSelectableLineRange(int firstIndex, int count)
        {
            FirstSelectableLineIndex = firstIndex;
            SelectableLineCount = count;
        }
    }

    private sealed class CachedCodeBlockLayout
    {
        public CachedCodeBlockLayout(
            int codeBlockIndex,
            string[] lines,
            IReadOnlyList<MacCodeToken>[] lineTokens,
            float[] lineWidths,
            int[] linePlainStarts,
            float lineHeight,
            MacTextStyle codeStyle,
            string? languageLabel,
            float headerHeight,
            float languagePillWidth,
            MacTextStyle? languageStyle,
            MacRect copyButtonContentRect)
        {
            CodeBlockIndex = codeBlockIndex;
            Lines = lines;
            LineTokens = lineTokens;
            LineWidths = lineWidths;
            LinePlainStarts = linePlainStarts;
            LineHeight = lineHeight;
            CodeStyle = codeStyle;
            LanguageLabel = languageLabel;
            HeaderHeight = headerHeight;
            LanguagePillWidth = languagePillWidth;
            LanguageStyle = languageStyle;
            CopyButtonContentRect = copyButtonContentRect;
        }

        public int CodeBlockIndex { get; }
        public string[] Lines { get; }
        public IReadOnlyList<MacCodeToken>[] LineTokens { get; }
        public float[] LineWidths { get; }
        public int[] LinePlainStarts { get; }
        public float LineHeight { get; }
        public MacTextStyle CodeStyle { get; }
        public string? LanguageLabel { get; }
        public float HeaderHeight { get; }
        public float LanguagePillWidth { get; }
        public MacTextStyle? LanguageStyle { get; }
        public MacRect CopyButtonContentRect { get; }
    }

    private readonly struct SelectableLine
    {
        public SelectableLine(
            float contentX,
            float contentY,
            float width,
            float height,
            int textStart,
            int textLength,
            int unitStart,
            int unitEnd,
            int blockIndex,
            bool isCodeLine,
            RichLine? richLine,
            int codeLineIndex,
            MacTextStyle? codeStyle)
        {
            ContentX = contentX;
            ContentY = contentY;
            Width = width;
            Height = height;
            TextStart = textStart;
            TextLength = textLength;
            UnitStart = unitStart;
            UnitEnd = unitEnd;
            BlockIndex = blockIndex;
            IsCodeLine = isCodeLine;
            RichLine = richLine;
            CodeLineIndex = codeLineIndex;
            CodeStyle = codeStyle;
        }

        public float ContentX { get; }
        public float ContentY { get; }
        public float Width { get; }
        public float Height { get; }
        public float ContentBottom => ContentY + Height;
        public int TextStart { get; }
        public int TextLength { get; }
        public int TextEnd => TextStart + TextLength;
        public int UnitStart { get; }
        public int UnitEnd { get; }
        public int BlockIndex { get; }
        public bool IsCodeLine { get; }
        public RichLine? RichLine { get; }
        public int CodeLineIndex { get; }
        public MacTextStyle? CodeStyle { get; }

        public SelectableLine WithUnitRange(int unitStart, int unitEnd) =>
            new(
                ContentX,
                ContentY,
                Width,
                Height,
                TextStart,
                TextLength,
                unitStart,
                unitEnd,
                BlockIndex,
                IsCodeLine,
                RichLine,
                CodeLineIndex,
                CodeStyle);
    }

    private readonly struct CachedListItemLayout
    {
        public CachedListItemLayout(float localY, RichTextLayout layout, bool isChecked = false, string? marker = null)
        {
            LocalY = localY;
            Layout = layout;
            IsChecked = isChecked;
            Marker = marker;
        }

        public float LocalY { get; }
        public RichTextLayout Layout { get; }
        public bool IsChecked { get; }
        public string? Marker { get; }
    }

    private sealed class CachedTableLayout
    {
        public CachedTableLayout(
            int columnCount,
            float[] rowOffsets,
            float[] rowHeights,
            RichTextLayout[][] cellLayouts)
        {
            ColumnCount = columnCount;
            RowOffsets = rowOffsets;
            RowHeights = rowHeights;
            CellLayouts = cellLayouts;
        }

        public int ColumnCount { get; }
        public float[] RowOffsets { get; }
        public float[] RowHeights { get; }
        public RichTextLayout[][] CellLayouts { get; }
    }

    private readonly struct LinkHitRegion
    {
        public LinkHitRegion(MacRect bounds, string url)
        {
            Bounds = bounds;
            Url = url;
        }

        public MacRect Bounds { get; }
        public string Url { get; }
    }

    private readonly struct RichSegment
    {
        public RichSegment(
            string text,
            MacMarkdownInlineKind kind,
            string? url,
            float x,
            float width,
            MacTextStyle style,
            int plainStart = 0)
        {
            Text = text;
            Kind = kind;
            Url = url;
            X = x;
            Width = width;
            Style = style;
            PlainStart = plainStart;
        }

        public string Text { get; }
        public MacMarkdownInlineKind Kind { get; }
        public string? Url { get; }
        public float X { get; }
        public float Width { get; }
        public MacTextStyle Style { get; }
        public int PlainStart { get; }
        public int PlainEnd => PlainStart + Text.Length;

        public RichSegment WithPlainStart(int plainStart) =>
            new(Text, Kind, Url, X, Width, Style, plainStart);
    }

    private sealed class RichLine
    {
        public RichLine(
            List<RichSegment> segments,
            float height,
            bool startsHardLine = false,
            bool endedWithSoftBreakSpace = false)
        {
            Segments = segments;
            Height = height;
            StartsHardLine = startsHardLine;
            EndedWithSoftBreakSpace = endedWithSoftBreakSpace;
        }

        public List<RichSegment> Segments { get; }
        public float Height { get; }
        public bool StartsHardLine { get; }
        public bool EndedWithSoftBreakSpace { get; private set; }
        public int PlainStart { get; private set; }
        public int PlainLength { get; private set; }
        public int PlainEnd => PlainStart + PlainLength;

        public void MarkEndedWithSoftBreakSpace()
        {
            EndedWithSoftBreakSpace = true;
        }

        public void SetPlainRange(int start, int length)
        {
            PlainStart = start;
            PlainLength = length;
        }
    }

    private sealed class RichTextLayout
    {
        public RichTextLayout(List<RichLine> lines, float height, float maxWidth)
        {
            Lines = lines;
            Height = height;
            MaxWidth = maxWidth;
        }

        public List<RichLine> Lines { get; }
        public float Height { get; }
        public float MaxWidth { get; }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Document;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Markdown View";
    }

    public override string? GetAccessibilityValue()
    {
        string selected = SelectedText;
        if (!string.IsNullOrEmpty(selected))
            return selected;

        string plain = PlainText;
        if (string.IsNullOrWhiteSpace(plain))
            return null;

        string trimmed = plain.Trim();
        const int maxSummaryLength = 240;
        if (trimmed.Length <= maxSummaryLength)
            return trimmed;

        int cut = maxSummaryLength;
        if (cut > 0 && cut < trimmed.Length && char.IsHighSurrogate(trimmed[cut - 1]))
            cut--;

        return trimmed.Substring(0, cut).TrimEnd() + "\u2026";
    }
}

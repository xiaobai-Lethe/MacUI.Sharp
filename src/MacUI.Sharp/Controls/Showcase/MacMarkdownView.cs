using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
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
/// GFM strikethrough, underlined clickable links, rounded monospaced code cards, accent-bordered frosted
/// blockquotes, GFM task lists with macOS checkboxes, bullet/numbered lists, macOS Squircle tables,
/// and vertical wheel scrolling with an overlay <see cref="MacScrollBar"/>.
/// </summary>
public sealed class MacMarkdownView : MacElement
{
    private const float ScrollStep = 42f;
    private const float BlockSpacing = 12f;
    private const float HeadingTopSpacing = 8f;
    private const float MinorHeadingTopSpacing = 4f;
    private const float CodeHeaderHeight = 28f;
    private const float CodePadX = 14f;
    private const float CodePadY = 12f;
    private const float BlockQuoteBarWidth = 3.5f;
    private const float BlockQuotePadX = 14f;
    private const float BlockQuotePadY = 10f;
    private const float ListItemGap = 6f;
    private const float BulletGutterWidth = 20f;
    private const float NumberGutterWidth = 26f;
    private const float TaskGutterWidth = 24f;
    private const float TableCellPadX = 12f;
    private const float TableCellPadY = 8f;
    private const float InlineCodePadX = 5f;

    private readonly MacScrollBar _scrollBar;
    private readonly List<LinkHitRegion> _linkRegions = new();

    private string _markdown = string.Empty;
    private IReadOnlyList<MacMarkdownBlock> _blocks = Array.Empty<MacMarkdownBlock>();
    private float _scrollOffsetY;
    private float _maxScrollOffsetY;
    private float _contentExtentHeight;
    private string? _hoveredLinkUrl;
    private string? _pressedLinkUrl;
    private bool _suppressChildLayoutInvalidation;
    private bool _strikethroughCompletedTasks = true;

    public event Action<string>? LinkClicked;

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

            _markdown = next;
            _blocks = MacMarkdownParser.Parse(_markdown);
            _scrollOffsetY = 0f;
            _scrollBar.Offset = 0f;
            _linkRegions.Clear();
            _hoveredLinkUrl = null;
            _pressedLinkUrl = null;

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Parsed structural Markdown blocks currently rendered by this view.
    /// </summary>
    public IReadOnlyList<MacMarkdownBlock> Blocks => _blocks;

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
        if (!IsEnabled)
            return;

        string? hitUrl = HitTestLink(e.Position);
        Cursor = hitUrl != null ? MacCursorType.Hand : MacCursorType.Arrow;
        if (!string.Equals(_hoveredLinkUrl, hitUrl, StringComparison.Ordinal))
        {
            _hoveredLinkUrl = hitUrl;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_hoveredLinkUrl != null)
        {
            _hoveredLinkUrl = null;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        string? hitUrl = HitTestLink(e.Position);
        if (hitUrl != null)
        {
            _pressedLinkUrl = hitUrl;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedLinkUrl == null)
            return;

        string pressed = _pressedLinkUrl;
        _pressedLinkUrl = null;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled)
        {
            string? released = HitTestLink(e.Position);
            if (string.Equals(pressed, released, StringComparison.Ordinal))
            {
                LinkClicked?.Invoke(pressed);
            }
        }
    }

    public override void OnPointerCaptureLost()
    {
        if (_pressedLinkUrl != null)
        {
            _pressedLinkUrl = null;
            InvalidateVisual();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _maxScrollOffsetY <= 0.5f)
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

        _contentExtentHeight = MeasureDocumentHeight(theme, canvas: null, availW, recordLinks: false, contentOrigin: MacPoint.Zero);

        float desiredW = float.IsInfinity(inner.Width) ? availW : inner.Width;
        float desiredH = float.IsInfinity(inner.Height) ? _contentExtentHeight : inner.Height;

        if (!float.IsInfinity(inner.Height))
        {
            _maxScrollOffsetY = Math.Max(0f, _contentExtentHeight - inner.Height);
            _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);
        }

        _scrollBar.Measure(new MacSize(10f, desiredH));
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

        _linkRegions.Clear();
        _contentExtentHeight = inner.Width > 1f
            ? MeasureDocumentHeight(theme, canvas: null, inner.Width, recordLinks: true, contentOrigin: inner.Location)
            : 0f;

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
                bounds.Right - 11f,
                bounds.Top + 4f,
                10f,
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

        _linkRegions.Clear();

        canvas.Save();
        try
        {
            canvas.ClipRect(Bounds);
            float renderedExtent = RenderDocument(canvas, theme, inner);

            // Keep scroll range accurately synced with actual renderer text metrics
            // without mutating scrollbar visibility or arranging during OnRender.
            if (!MathHelper.Approximately(_contentExtentHeight, renderedExtent))
            {
                _contentExtentHeight = renderedExtent;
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

    private float MeasureDocumentHeight(
        MacTheme theme,
        IMacCanvas? canvas,
        float contentWidth,
        bool recordLinks,
        MacPoint contentOrigin)
    {
        float y = 0f;
        for (int i = 0; i < _blocks.Count; i++)
        {
            MacMarkdownBlock block = _blocks[i];
            if (i > 0)
            {
                y += BlockSpacing;
                if (IsHeading(block.Kind))
                    y += GetHeadingTopSpacing(block.Kind);
            }

            float blockH = LayoutOrRenderBlock(
                canvas,
                theme,
                block,
                contentOrigin.X,
                contentOrigin.Y + y,
                contentWidth,
                viewportTop: float.NegativeInfinity,
                viewportBottom: float.PositiveInfinity,
                draw: false,
                recordLinks: recordLinks,
                linkBaseY: contentOrigin.Y + y);

            y += blockH;
        }

        return (float)Math.Ceiling(y);
    }

    private float RenderDocument(IMacCanvas canvas, MacTheme theme, MacRect inner)
    {
        float y = 0f;
        float viewportTop = Bounds.Top - 24f;
        float viewportBottom = Bounds.Bottom + 24f;

        for (int i = 0; i < _blocks.Count; i++)
        {
            MacMarkdownBlock block = _blocks[i];
            if (i > 0)
            {
                y += BlockSpacing;
                if (IsHeading(block.Kind))
                    y += GetHeadingTopSpacing(block.Kind);
            }

            float drawY = inner.Y + y - _scrollOffsetY;
            float blockH = LayoutOrRenderBlock(
                canvas,
                theme,
                block,
                inner.X,
                drawY,
                inner.Width,
                viewportTop,
                viewportBottom,
                draw: true,
                recordLinks: true,
                linkBaseY: inner.Y + y);

            y += blockH;
        }

        return (float)Math.Ceiling(y);
    }

    private float LayoutOrRenderBlock(
        IMacCanvas? canvas,
        MacTheme theme,
        MacMarkdownBlock block,
        float x,
        float drawY,
        float width,
        float viewportTop,
        float viewportBottom,
        bool draw,
        bool recordLinks,
        float linkBaseY)
    {
        switch (block.Kind)
        {
            case MacMarkdownBlockKind.Heading1:
            case MacMarkdownBlockKind.Heading2:
            case MacMarkdownBlockKind.Heading3:
            case MacMarkdownBlockKind.Heading4:
            case MacMarkdownBlockKind.Heading5:
            case MacMarkdownBlockKind.Heading6:
                return ProcessHeading(canvas, theme, block, x, drawY, width, viewportTop, viewportBottom, draw, recordLinks, linkBaseY);

            case MacMarkdownBlockKind.Paragraph:
                return ProcessParagraph(canvas, theme, block, x, drawY, width, viewportTop, viewportBottom, draw, recordLinks, linkBaseY);

            case MacMarkdownBlockKind.CodeBlock:
                return ProcessCodeBlock(canvas, theme, block, x, drawY, width, viewportTop, viewportBottom, draw);

            case MacMarkdownBlockKind.BlockQuote:
                return ProcessBlockQuote(canvas, theme, block, x, drawY, width, viewportTop, viewportBottom, draw, recordLinks, linkBaseY);

            case MacMarkdownBlockKind.TaskList:
                return ProcessTaskList(canvas, theme, block, x, drawY, width, viewportTop, viewportBottom, draw, recordLinks, linkBaseY);

            case MacMarkdownBlockKind.BulletList:
                return ProcessList(canvas, theme, block, x, drawY, width, ordered: false, viewportTop, viewportBottom, draw, recordLinks, linkBaseY);

            case MacMarkdownBlockKind.NumberedList:
                return ProcessList(canvas, theme, block, x, drawY, width, ordered: true, viewportTop, viewportBottom, draw, recordLinks, linkBaseY);

            case MacMarkdownBlockKind.HorizontalRule:
                return ProcessHorizontalRule(canvas, theme, x, drawY, width, viewportTop, viewportBottom, draw);

            case MacMarkdownBlockKind.Table:
                return ProcessTable(canvas, theme, block, x, drawY, width, viewportTop, viewportBottom, draw, recordLinks, linkBaseY);

            default:
                return 0f;
        }
    }

    private float ProcessHeading(
        IMacCanvas? canvas,
        MacTheme theme,
        MacMarkdownBlock block,
        float x,
        float drawY,
        float width,
        float viewportTop,
        float viewportBottom,
        bool draw,
        bool recordLinks,
        float linkBaseY)
    {
        MacTextStyle style = CreateHeadingStyle(theme, block.Kind);
        RichTextLayout layout = LayoutRichText(canvas, theme, block.Text, style, width);
        float extraRuleH = block.Kind == MacMarkdownBlockKind.Heading1 ? 10f : 0f;
        float totalH = layout.Height + extraRuleH;

        if (recordLinks)
        {
            RecordLayoutLinks(layout, x, linkBaseY);
        }

        if (draw && canvas != null && drawY + totalH >= viewportTop && drawY <= viewportBottom)
        {
            DrawRichText(canvas, theme, layout, x, drawY);

            if (block.Kind == MacMarkdownBlockKind.Heading1)
            {
                float ruleY = drawY + layout.Height + 6f;
                canvas.DrawLine(
                    new MacPoint(x, ruleY),
                    new MacPoint(x + width, ruleY),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }
        }

        return totalH;
    }

    private float ProcessParagraph(
        IMacCanvas? canvas,
        MacTheme theme,
        MacMarkdownBlock block,
        float x,
        float drawY,
        float width,
        float viewportTop,
        float viewportBottom,
        bool draw,
        bool recordLinks,
        float linkBaseY)
    {
        MacTextStyle style = CreateBodyStyle(theme, theme.LabelColor);
        RichTextLayout layout = LayoutRichText(canvas, theme, block.Text, style, width);

        if (recordLinks)
        {
            RecordLayoutLinks(layout, x, linkBaseY);
        }

        if (draw && canvas != null && drawY + layout.Height >= viewportTop && drawY <= viewportBottom)
        {
            DrawRichText(canvas, theme, layout, x, drawY);
        }

        return layout.Height;
    }

    private float ProcessCodeBlock(
        IMacCanvas? canvas,
        MacTheme theme,
        MacMarkdownBlock block,
        float x,
        float drawY,
        float width,
        float viewportTop,
        float viewportBottom,
        bool draw)
    {
        bool hasLanguage = !string.IsNullOrWhiteSpace(block.Language);
        float headerH = hasLanguage ? CodeHeaderHeight : 0f;
        string[] codeLines = string.IsNullOrEmpty(block.Text)
            ? new[] { string.Empty }
            : block.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        MacTextStyle codeStyle = CreateCodeStyle(theme);
        float lineH = codeStyle.LineHeight;
        float codeBodyH = Math.Max(lineH, codeLines.Length * lineH);
        float totalH = headerH + codeBodyH + CodePadY * 2f;

        if (!draw || canvas == null || drawY + totalH < viewportTop || drawY > viewportBottom)
            return totalH;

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

            if (hasLanguage)
            {
                MacColor headerTint = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.035)
                    : MacColor.FromRgba(0, 0, 0, 0.028);
                canvas.DrawRect(new MacRect(x, drawY, width, headerH), new MacSolidBrush(ApplyElementOpacity(headerTint)));

                // Language pill badge in top-left of header strip
                string langLabel = block.Language!.Trim().ToUpperInvariant();
                MacTextStyle langStyle = theme.Typography.Caption2 with
                {
                    FontFamily = "SF Mono",
                    FontSize = 10f,
                    Weight = MacFontWeight.SemiBold,
                    LetterSpacing = 0.35f,
                    Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.None
                };

                float pillTextW = MeasureSpanWidth(canvas, langLabel, langStyle);
                float pillW = Math.Max(34f, (float)Math.Ceiling(pillTextW) + 14f);
                MacRect langPill = new(x + CodePadX, drawY + (headerH - 18f) * 0.5f, pillW, 18f);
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
                canvas.DrawText(langLabel, langPill, langStyle);

                // Subtle macOS traffic-dot accents on top-right of code card header
                float dotY = drawY + headerH * 0.5f - 3f;
                float dotRight = x + width - CodePadX;
                MacColor dotMuted = ApplyElementOpacity(
                    theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.16)
                        : MacColor.FromRgba(0, 0, 0, 0.14));
                for (int d = 0; d < 3; d++)
                {
                    float dx = dotRight - 6f - d * 10f;
                    canvas.DrawEllipse(new MacRect(dx, dotY, 6f, 6f), new MacSolidBrush(dotMuted));
                }

                // Hairline divider beneath code header
                canvas.DrawLine(
                    new MacPoint(x, drawY + headerH),
                    new MacPoint(x + width, drawY + headerH),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }

            float textX = x + CodePadX;
            float textW = Math.Max(20f, width - CodePadX * 2f);
            float lineY = drawY + headerH + CodePadY;

            for (int l = 0; l < codeLines.Length; l++)
            {
                if (lineY + lineH >= viewportTop && lineY <= viewportBottom)
                {
                    canvas.DrawText(codeLines[l], new MacRect(textX, lineY, textW, lineH + 1f), codeStyle);
                }

                lineY += lineH;
            }
        }
        finally
        {
            canvas.Restore();
        }

        return totalH;
    }

    private float ProcessBlockQuote(
        IMacCanvas? canvas,
        MacTheme theme,
        MacMarkdownBlock block,
        float x,
        float drawY,
        float width,
        float viewportTop,
        float viewportBottom,
        bool draw,
        bool recordLinks,
        float linkBaseY)
    {
        float innerLeft = x + BlockQuoteBarWidth + BlockQuotePadX;
        float textW = Math.Max(40f, width - BlockQuoteBarWidth - BlockQuotePadX * 2f);

        MacColor quoteColor = theme.IsDark
            ? theme.LabelColor.MultiplyOpacity(0.84)
            : theme.LabelColor.MultiplyOpacity(0.76);
        MacTextStyle quoteStyle = CreateBodyStyle(theme, quoteColor);
        RichTextLayout layout = LayoutRichText(canvas, theme, block.Text, quoteStyle, textW);
        float totalH = layout.Height + BlockQuotePadY * 2f;

        if (recordLinks)
        {
            RecordLayoutLinks(layout, innerLeft, linkBaseY + BlockQuotePadY);
        }

        if (!draw || canvas == null || drawY + totalH < viewportTop || drawY > viewportBottom)
            return totalH;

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

        DrawRichText(canvas, theme, layout, innerLeft, drawY + BlockQuotePadY);
        return totalH;
    }

    private float ProcessList(
        IMacCanvas? canvas,
        MacTheme theme,
        MacMarkdownBlock block,
        float x,
        float drawY,
        float width,
        bool ordered,
        float viewportTop,
        float viewportBottom,
        bool draw,
        bool recordLinks,
        float linkBaseY)
    {
        IReadOnlyList<string> items = block.Items ?? Array.Empty<string>();
        if (items.Count == 0)
            return 0f;

        float gutterW = ordered ? NumberGutterWidth : BulletGutterWidth;
        float textX = x + gutterW;
        float textW = Math.Max(40f, width - gutterW);

        MacTextStyle bodyStyle = CreateBodyStyle(theme, theme.LabelColor);
        MacTextStyle numberStyle = theme.Typography.Subheadline with
        {
            FontFamily = "SF Mono",
            FontSize = 11.5f,
            Weight = MacFontWeight.SemiBold,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.End,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        float cursorY = 0f;
        for (int i = 0; i < items.Count; i++)
        {
            RichTextLayout layout = LayoutRichText(canvas, theme, items[i], bodyStyle, textW);
            float itemDrawY = drawY + cursorY;
            float itemLinkY = linkBaseY + cursorY;

            if (recordLinks)
            {
                RecordLayoutLinks(layout, textX, itemLinkY);
            }

            if (draw && canvas != null && itemDrawY + layout.Height >= viewportTop && itemDrawY <= viewportBottom)
            {
                float firstLineH = layout.Lines.Count > 0 ? layout.Lines[0].Height : bodyStyle.LineHeight;
                if (ordered)
                {
                    string marker = (i + 1).ToString(CultureInfo.InvariantCulture) + ".";
                    canvas.DrawText(marker, new MacRect(x, itemDrawY, gutterW - 6f, firstLineH), numberStyle);
                }
                else
                {
                    float dotSize = 5f;
                    float dotX = x + (gutterW - dotSize) * 0.5f - 1f;
                    float dotY = itemDrawY + (firstLineH - dotSize) * 0.5f;
                    canvas.DrawEllipse(
                        new MacRect(dotX, dotY, dotSize, dotSize),
                        new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(0.88))));
                }

                DrawRichText(canvas, theme, layout, textX, itemDrawY);
            }

            cursorY += layout.Height;
            if (i < items.Count - 1)
                cursorY += ListItemGap;
        }

        return cursorY;
    }

    private float ProcessTaskList(
        IMacCanvas? canvas,
        MacTheme theme,
        MacMarkdownBlock block,
        float x,
        float drawY,
        float width,
        float viewportTop,
        float viewportBottom,
        bool draw,
        bool recordLinks,
        float linkBaseY)
    {
        IReadOnlyList<MacMarkdownTaskItem>? taskItems = block.TaskItems;
        IReadOnlyList<string>? fallbackItems = block.Items;
        int itemCount = taskItems?.Count ?? fallbackItems?.Count ?? 0;
        if (itemCount == 0)
            return 0f;

        float textX = x + TaskGutterWidth;
        float textW = Math.Max(40f, width - TaskGutterWidth);

        MacTextStyle pendingStyle = CreateBodyStyle(theme, theme.LabelColor);
        MacTextStyle completedStyle = _strikethroughCompletedTasks
            ? CreateBodyStyle(theme, theme.SecondaryLabelColor) with
            {
                Decorations = MacTextDecorations.Strikethrough,
                DecorationColor = ApplyElementOpacity(theme.SecondaryLabelColor.WithOpacity(0.75))
            }
            : pendingStyle;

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
            RichTextLayout layout = LayoutRichText(canvas, theme, item.Text, itemStyle, textW);
            float itemDrawY = drawY + cursorY;
            float itemLinkY = linkBaseY + cursorY;

            if (recordLinks)
            {
                RecordLayoutLinks(layout, textX, itemLinkY);
            }

            if (draw && canvas != null && itemDrawY + layout.Height >= viewportTop && itemDrawY <= viewportBottom)
            {
                const float boxSize = 14.5f;
                float firstLineH = layout.Lines.Count > 0 ? layout.Lines[0].Height : itemStyle.LineHeight;
                float boxX = x + 1f;
                float boxY = itemDrawY + (firstLineH - boxSize) * 0.5f;
                DrawTaskCheckbox(canvas, theme, new MacRect(boxX, boxY, boxSize, boxSize), item.IsChecked);

                if (layout.Lines.Count > 0)
                {
                    DrawRichText(canvas, theme, layout, textX, itemDrawY);
                }
            }

            cursorY += layout.Height;
            if (i < itemCount - 1)
                cursorY += ListItemGap;
        }

        return cursorY;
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

    private float ProcessHorizontalRule(
        IMacCanvas? canvas,
        MacTheme theme,
        float x,
        float drawY,
        float width,
        float viewportTop,
        float viewportBottom,
        bool draw)
    {
        const float ruleH = 12f;
        if (draw && canvas != null && drawY + ruleH >= viewportTop && drawY <= viewportBottom)
        {
            float midY = drawY + ruleH * 0.5f;
            canvas.DrawLine(
                new MacPoint(x, midY),
                new MacPoint(x + width, midY),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }

        return ruleH;
    }

    private float ProcessTable(
        IMacCanvas? canvas,
        MacTheme theme,
        MacMarkdownBlock block,
        float x,
        float drawY,
        float width,
        float viewportTop,
        float viewportBottom,
        bool draw,
        bool recordLinks,
        float linkBaseY)
    {
        IReadOnlyList<IReadOnlyList<string>> rows = block.TableRows ?? Array.Empty<IReadOnlyList<string>>();
        if (rows.Count == 0)
            return 0f;

        int colCount = 0;
        for (int r = 0; r < rows.Count; r++)
        {
            if (rows[r].Count > colCount)
                colCount = rows[r].Count;
        }

        if (colCount <= 0)
            return 0f;

        float colW = width / colCount;
        float cellTextW = Math.Max(28f, colW - TableCellPadX * 2f);

        MacTextStyle headerStyle = CreateBodyStyle(theme, theme.LabelColor) with
        {
            FontSize = 12f,
            Weight = MacFontWeight.SemiBold,
            LineHeight = 17f
        };
        MacTextStyle cellStyle = CreateBodyStyle(theme, theme.LabelColor) with
        {
            FontSize = 12.5f,
            LineHeight = 18f
        };

        var rowHeights = new float[rows.Count];
        var cellLayouts = new RichTextLayout[rows.Count][];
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
                RichTextLayout cellLayout = LayoutRichText(canvas, theme, cellText, style, cellTextW);
                cellLayouts[r][c] = cellLayout;
                if (cellLayout.Height > maxCellH)
                    maxCellH = cellLayout.Height;
            }

            rowHeights[r] = (float)Math.Ceiling(maxCellH + TableCellPadY * 2f);
            totalH += rowHeights[r];
        }

        if (recordLinks)
        {
            float ly = linkBaseY;
            for (int r = 0; r < rows.Count; r++)
            {
                for (int c = 0; c < colCount; c++)
                {
                    float cellX = x + c * colW + TableCellPadX;
                    float textY = ly + Math.Max(TableCellPadY, (rowHeights[r] - cellLayouts[r][c].Height) * 0.5f);
                    RecordLayoutLinks(cellLayouts[r][c], cellX, textY);
                }
                ly += rowHeights[r];
            }
        }

        if (!draw || canvas == null || drawY + totalH < viewportTop || drawY > viewportBottom)
            return totalH;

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

            float ry = drawY;
            for (int r = 0; r < rows.Count; r++)
            {
                float rh = rowHeights[r];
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

                for (int c = 0; c < colCount; c++)
                {
                    float cellX = x + c * colW;
                    if (c > 0)
                    {
                        canvas.DrawLine(new MacPoint(cellX, ry), new MacPoint(cellX, ry + rh), divider, 1f, roundCap: false);
                    }

                    RichTextLayout cellLayout = cellLayouts[r][c];
                    float textY = ry + Math.Max(TableCellPadY, (rh - cellLayout.Height) * 0.5f);
                    DrawRichText(canvas, theme, cellLayout, cellX + TableCellPadX, textY);
                }

                ry += rh;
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

        return totalH;
    }

    private RichTextLayout LayoutRichText(
        IMacCanvas? canvas,
        MacTheme theme,
        string text,
        MacTextStyle baseStyle,
        float maxWidth)
    {
        float lineHeight = baseStyle.LineHeight > 0f ? baseStyle.LineHeight : baseStyle.FontSize * 1.45f;
        var lines = new List<RichLine>();
        if (string.IsNullOrEmpty(text))
        {
            return new RichTextLayout(lines, lineHeight);
        }

        float safeMaxW = Math.Max(32f, maxWidth);
        string[] hardLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (int hl = 0; hl < hardLines.Length; hl++)
        {
            string hardLine = hardLines[hl];
            if (hardLine.Length == 0)
            {
                lines.Add(new RichLine(new List<RichSegment>(), lineHeight));
                continue;
            }

            IReadOnlyList<MacMarkdownInlineSpan> spans = MacMarkdownParser.ParseInlines(hardLine);
            var currentLine = new List<RichSegment>();
            float cursorX = 0f;

            void CommitLine()
            {
                lines.Add(new RichLine(MergeAdjacentPlainSegments(currentLine), lineHeight));
                currentLine = new List<RichSegment>();
                cursorX = 0f;
            }

            for (int s = 0; s < spans.Count; s++)
            {
                MacMarkdownInlineSpan span = spans[s];
                MacTextStyle spanStyle = ResolveInlineStyle(theme, baseStyle, span.Kind);

                if (span.Kind == MacMarkdownInlineKind.Code)
                {
                    float innerW = MeasureSpanWidth(canvas, span.Text, spanStyle);
                    float pillW = innerW + InlineCodePadX * 2f;

                    if (cursorX > 0f && cursorX + pillW > safeMaxW)
                    {
                        CommitLine();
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

                // Split non-code runs into word and whitespace tokens for natural line wrapping
                List<string> tokens = TokenizeWordsAndSpaces(span.Text);
                float spaceAdvance = MeasureSpaceAdvance(canvas, spanStyle);

                for (int t = 0; t < tokens.Count; t++)
                {
                    string token = tokens[t];
                    bool isSpace = token.Length > 0 && token[0] == ' ';

                    if (isSpace)
                    {
                        if (cursorX <= 0f)
                            continue; // omit leading whitespace at start of wrapped line

                        float w = spaceAdvance * token.Length;
                        currentLine.Add(new RichSegment(
                            token,
                            span.Kind,
                            span.Url,
                            cursorX,
                            w,
                            spanStyle));
                        cursorX += w;
                        continue;
                    }

                    float tokenW = MeasureSpanWidth(canvas, token, spanStyle);
                    if (cursorX > 0f && cursorX + tokenW > safeMaxW)
                    {
                        TrimTrailingSpace(currentLine);
                        CommitLine();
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

            if (currentLine.Count > 0 || lines.Count == 0)
            {
                TrimTrailingSpace(currentLine);
                lines.Add(new RichLine(MergeAdjacentPlainSegments(currentLine), lineHeight));
            }
        }

        float totalH = Math.Max(lineHeight, lines.Count * lineHeight);
        return new RichTextLayout(lines, totalH);
    }

    private void DrawRichText(IMacCanvas canvas, MacTheme theme, RichTextLayout layout, float originX, float originY)
    {
        float y = originY;

        for (int l = 0; l < layout.Lines.Count; l++)
        {
            RichLine line = layout.Lines[l];
            for (int s = 0; s < line.Segments.Count; s++)
            {
                RichSegment seg = line.Segments[s];
                float sx = originX + seg.X;
                float overhang = seg.Style.Slant != MacFontSlant.Upright ? 3f : 2f;
                MacRect segRect = new(sx, y, Math.Max(1f, seg.Width + overhang), line.Height);

                if (seg.Kind == MacMarkdownInlineKind.Code)
                {
                    float pillH = Math.Min(line.Height - 2f, seg.Style.FontSize + 6f);
                    float pillY = y + (line.Height - pillH) * 0.5f;
                    MacRect pillRect = new(sx, pillY, seg.Width, pillH);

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

                    MacRect codeTextRect = new(sx + InlineCodePadX, y, Math.Max(1f, seg.Width - InlineCodePadX * 2f + 2f), line.Height);
                    canvas.DrawText(seg.Text, codeTextRect, seg.Style);
                    continue;
                }

                MacTextStyle drawStyle = seg.Style;
                if (seg.Kind == MacMarkdownInlineKind.Link && seg.Url != null)
                {
                    bool isHovered = string.Equals(_hoveredLinkUrl, seg.Url, StringComparison.Ordinal);
                    bool isPressed = string.Equals(_pressedLinkUrl, seg.Url, StringComparison.Ordinal);
                    MacColor linkColor = isPressed
                        ? theme.LinkColor.Darken(18)
                        : isHovered
                            ? theme.LinkColor.Lighten(10)
                            : theme.LinkColor;

                    drawStyle = drawStyle with
                    {
                        Color = ApplyElementOpacity(linkColor),
                        Decorations = drawStyle.Decorations | MacTextDecorations.Underline,
                        DecorationColor = ApplyElementOpacity(linkColor.WithOpacity(isHovered || isPressed ? 0.94 : 0.52))
                    };
                    canvas.DrawText(seg.Text, segRect, drawStyle);
                    continue;
                }

                canvas.DrawText(seg.Text, segRect, drawStyle);
            }

            y += line.Height;
        }
    }

    private void RecordLayoutLinks(RichTextLayout layout, float originX, float originY)
    {
        float y = originY;
        for (int l = 0; l < layout.Lines.Count; l++)
        {
            RichLine line = layout.Lines[l];
            for (int s = 0; s < line.Segments.Count; s++)
            {
                RichSegment seg = line.Segments[s];
                if (seg.Kind == MacMarkdownInlineKind.Link && !string.IsNullOrEmpty(seg.Url))
                {
                    _linkRegions.Add(new LinkHitRegion(
                        new MacRect(originX + seg.X, y, seg.Width, line.Height),
                        seg.Url!));
                }
            }
            y += line.Height;
        }
    }

    private string? HitTestLink(MacPoint windowPoint)
    {
        if (_linkRegions.Count == 0 || Bounds.IsEmpty || !Bounds.Contains(windowPoint))
            return null;

        MacPoint contentPoint = new(windowPoint.X, windowPoint.Y + _scrollOffsetY);
        for (int i = 0; i < _linkRegions.Count; i++)
        {
            if (_linkRegions[i].Bounds.Inflate(1.5f, 1.5f).Contains(contentPoint))
                return _linkRegions[i].Url;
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

    private MacTextStyle ResolveInlineStyle(MacTheme theme, MacTextStyle baseStyle, MacMarkdownInlineKind kind)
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
                    ? (baseStyle.Color ?? ApplyElementOpacity(theme.SecondaryLabelColor))
                    : (baseStyle.Color.HasValue
                        ? baseStyle.Color.Value.MultiplyOpacity(0.62)
                        : ApplyElementOpacity(theme.SecondaryLabelColor));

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
                    Color = ApplyElementOpacity(theme.IsDark ? MacColor.FromHex("#FF7AB2") : MacColor.FromHex("#C41A16"))
                };

            case MacMarkdownInlineKind.Link:
                return baseStyle with
                {
                    Weight = MacFontWeight.Medium,
                    Color = ApplyElementOpacity(theme.LinkColor),
                    Decorations = baseStyle.Decorations | MacTextDecorations.Underline,
                    DecorationColor = ApplyElementOpacity(theme.LinkColor.WithOpacity(0.52))
                };

            default:
                return baseStyle;
        }
    }

    private MacTextStyle CreateHeadingStyle(MacTheme theme, MacMarkdownBlockKind kind) =>
        kind switch
        {
            MacMarkdownBlockKind.Heading1 => theme.Typography.Title1 with
            {
                FontFamily = "SF Pro Display",
                FontSize = 22f,
                Weight = MacFontWeight.Bold,
                LetterSpacing = -0.35f,
                LineHeight = 28f,
                Color = ApplyElementOpacity(theme.LabelColor),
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
                Color = ApplyElementOpacity(theme.LabelColor),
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
                Color = ApplyElementOpacity(theme.LabelColor),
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
                Color = ApplyElementOpacity(theme.LabelColor),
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
                Color = ApplyElementOpacity(theme.LabelColor.MultiplyOpacity(0.84)),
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
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            }
        };

    private MacTextStyle CreateBodyStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 13f,
            Weight = MacFontWeight.Regular,
            LetterSpacing = 0.02f,
            LineHeight = 20f,
            Color = ApplyElementOpacity(color),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private MacTextStyle CreateCodeStyle(MacTheme theme) =>
        theme.Typography.Body with
        {
            FontFamily = "SF Mono",
            FontSize = 12f,
            Weight = MacFontWeight.Regular,
            LetterSpacing = 0f,
            LineHeight = 18f,
            Color = ApplyElementOpacity(theme.IsDark ? MacColor.FromHex("#E6EDF3") : MacColor.FromHex("#1F2328")),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

    private static float MeasureSpanWidth(IMacCanvas? canvas, string text, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;

        if (canvas != null)
        {
            MacTextStyle singleLine = style with { WordWrap = false, Trimming = MacTextTrimming.None };
            return canvas.MeasureText(text, singleLine, float.PositiveInfinity).Width;
        }

        return MacTextMetrics.MeasureSingleLineWidth(text, style);
    }

    private static float MeasureSpaceAdvance(IMacCanvas? canvas, MacTextStyle style)
    {
        if (canvas != null)
        {
            float ab = MeasureSpanWidth(canvas, "ab", style);
            float aSpaceB = MeasureSpanWidth(canvas, "a b", style);
            float diff = aSpaceB - ab;
            if (diff > 0.5f)
                return diff;
        }

        return MacTextMetrics.EstimateCharWidth(' ', style.FontSize, style.Weight) + style.LetterSpacing;
    }

    private static List<string> TokenizeWordsAndSpaces(string text)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < text.Length)
        {
            bool isSpace = text[i] == ' ' || text[i] == '\t';
            int start = i;
            if (isSpace)
            {
                while (i < text.Length && (text[i] == ' ' || text[i] == '\t'))
                    i++;
                tokens.Add(" ");
            }
            else
            {
                while (i < text.Length && text[i] != ' ' && text[i] != '\t')
                    i++;
                tokens.Add(text.Substring(start, i - start));
            }
        }

        return tokens;
    }

    private static void TrimTrailingSpace(List<RichSegment> segments)
    {
        while (segments.Count > 0)
        {
            RichSegment last = segments[segments.Count - 1];
            if (last.Kind != MacMarkdownInlineKind.Code && string.IsNullOrWhiteSpace(last.Text))
            {
                segments.RemoveAt(segments.Count - 1);
            }
            else
            {
                break;
            }
        }
    }

    private static List<RichSegment> MergeAdjacentPlainSegments(List<RichSegment> raw)
    {
        if (raw.Count <= 1)
            return raw;

        var merged = new List<RichSegment>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            RichSegment seg = raw[i];
            if (merged.Count > 0)
            {
                RichSegment prev = merged[merged.Count - 1];
                bool canMerge =
                    seg.Kind != MacMarkdownInlineKind.Code &&
                    prev.Kind == seg.Kind &&
                    string.Equals(prev.Url, seg.Url, StringComparison.Ordinal);

                if (canMerge)
                {
                    merged[merged.Count - 1] = new RichSegment(
                        prev.Text + seg.Text,
                        prev.Kind,
                        prev.Url,
                        prev.X,
                        (seg.X + seg.Width) - prev.X,
                        prev.Style);
                    continue;
                }
            }

            merged.Add(seg);
        }

        return merged;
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
            MacTextStyle style)
        {
            Text = text;
            Kind = kind;
            Url = url;
            X = x;
            Width = width;
            Style = style;
        }

        public string Text { get; }
        public MacMarkdownInlineKind Kind { get; }
        public string? Url { get; }
        public float X { get; }
        public float Width { get; }
        public MacTextStyle Style { get; }
    }

    private sealed class RichLine
    {
        public RichLine(List<RichSegment> segments, float height)
        {
            Segments = segments;
            Height = height;
        }

        public List<RichSegment> Segments { get; }
        public float Height { get; }
    }

    private sealed class RichTextLayout
    {
        public RichTextLayout(List<RichLine> lines, float height)
        {
            Lines = lines;
            Height = height;
        }

        public List<RichLine> Lines { get; }
        public float Height { get; }
    }
}

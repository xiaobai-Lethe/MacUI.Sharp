using System;
using System.Collections.Generic;
using System.Text;
using MacUI.Sharp.Controls;

namespace MacNotes.Models;

/// <summary>
/// Represents a sidebar folder or smart collection in MacNotes.
/// </summary>
public sealed class NoteFolder
{
    /// <summary>
    /// Initializes a new instance of <see cref="NoteFolder"/>.
    /// </summary>
    public NoteFolder()
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="NoteFolder"/> with explicit metadata.
    /// </summary>
    public NoteFolder(
        string id,
        string name,
        string chineseName,
        MacIconGlyph icon = MacIconGlyph.Folder,
        bool isSystem = false)
    {
        Id = id ?? string.Empty;
        Name = name ?? string.Empty;
        ChineseName = chineseName ?? string.Empty;
        Icon = icon;
        IsSystem = isSystem;
    }

    /// <summary>
    /// Gets or sets the stable unique identifier for this folder.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the English display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Simplified Chinese display name.
    /// </summary>
    public string ChineseName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the SF Symbols-inspired vector icon displayed in the sidebar.
    /// </summary>
    public MacIconGlyph Icon { get; set; } = MacIconGlyph.Folder;

    /// <summary>
    /// Gets or sets a value indicating whether this folder is a built-in smart/system collection
    /// (such as All Notes, Pinned, or Trash).
    /// </summary>
    public bool IsSystem { get; set; }

    /// <summary>
    /// Creates a copy of this folder definition.
    /// </summary>
    public NoteFolder Clone()
    {
        return new NoteFolder
        {
            Id = Id,
            Name = Name,
            ChineseName = ChineseName,
            Icon = Icon,
            IsSystem = IsSystem
        };
    }
}

/// <summary>
/// Represents a single Markdown note document managed by MacNotes.
/// </summary>
public sealed class NoteDocument
{
    private const int DefaultExcerptMaxLength = 90;

    /// <summary>
    /// Gets or sets the stable unique identifier of the note.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the identifier of the content folder containing this note.
    /// </summary>
    public string FolderId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the display title of the note.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the raw Markdown content of the note.
    /// </summary>
    public string MarkdownBody { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the tags attached to this note for filtering and search.
    /// </summary>
    public List<string> Tags { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether this note is pinned to the top of note lists.
    /// </summary>
    public bool IsPinned { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this note has been moved to Trash.
    /// </summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when this note was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Gets or sets the UTC timestamp when this note was last modified.
    /// </summary>
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Gets the word count of <see cref="MarkdownBody"/>, counting both Latin/numeric words
    /// and individual CJK ideographs/kana/hangul cleanly.
    /// </summary>
    public int WordCount => CountWords(MarkdownBody);

    /// <summary>
    /// Gets a clean plain-text excerpt derived from the first non-heading line of
    /// <see cref="MarkdownBody"/>, truncated to at most 90 characters.
    /// </summary>
    public string Excerpt => ExtractExcerpt(MarkdownBody, DefaultExcerptMaxLength);

    /// <summary>
    /// Creates a deep copy of this <see cref="NoteDocument"/>, including its <see cref="Tags"/> list.
    /// </summary>
    public NoteDocument Clone()
    {
        return new NoteDocument
        {
            Id = Id,
            FolderId = FolderId,
            Title = Title,
            MarkdownBody = MarkdownBody,
            Tags = Tags != null ? new List<string>(Tags) : new List<string>(),
            IsPinned = IsPinned,
            IsDeleted = IsDeleted,
            CreatedUtc = CreatedUtc,
            UpdatedUtc = UpdatedUtc
        };
    }

    /// <summary>
    /// Counts words and individual CJK characters in the supplied text without regular expressions or reflection.
    /// </summary>
    public static int CountWords(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        int count = 0;
        bool inWord = false;
        int length = text!.Length;

        for (int i = 0; i < length; i++)
        {
            char c = text[i];

            if (char.IsHighSurrogate(c) && i + 1 < length && char.IsLowSurrogate(text[i + 1]))
            {
                inWord = false;
                int codePoint = char.ConvertToUtf32(c, text[i + 1]);
                if (IsCjkExtensionCodePoint(codePoint))
                    count++;

                i++;
                continue;
            }

            if (IsCjkCharacter(c))
            {
                inWord = false;
                count++;
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                if (!inWord)
                {
                    count++;
                    inWord = true;
                }

                continue;
            }

            if (inWord &&
                (c == '\'' || c == '\u2019' || c == '-' || c == '_') &&
                i + 1 < length &&
                !IsCjkCharacter(text[i + 1]) &&
                char.IsLetterOrDigit(text[i + 1]))
            {
                continue;
            }

            inWord = false;
        }

        return count;
    }

    private static string ExtractExcerpt(string? markdown, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return string.Empty;

        string source = markdown!;
        int length = source.Length;
        int lineStart = 0;
        bool inCodeFence = false;
        string? fallbackCodeLine = null;

        while (lineStart < length)
        {
            int lineEnd = source.IndexOf('\n', lineStart);
            if (lineEnd < 0)
                lineEnd = length;

            int contentEnd = lineEnd;
            if (contentEnd > lineStart && source[contentEnd - 1] == '\r')
                contentEnd--;

            string trimmed = TrimSpan(source, lineStart, contentEnd - lineStart);
            lineStart = lineEnd + 1;

            if (trimmed.Length == 0)
                continue;

            if (IsFenceDelimiter(trimmed))
            {
                inCodeFence = !inCodeFence;
                continue;
            }

            if (inCodeFence)
            {
                if (fallbackCodeLine == null)
                {
                    string collapsedCode = CollapseWhitespace(trimmed);
                    if (collapsedCode.Length > 0)
                        fallbackCodeLine = collapsedCode;
                }

                continue;
            }

            if (IsAtxHeading(trimmed) || IsRuleOrDivider(trimmed))
                continue;

            string plain = StripLineMarkdown(trimmed);
            if (plain.Length > 0)
                return TruncateExcerpt(plain, maxLength);
        }

        if (fallbackCodeLine != null)
            return TruncateExcerpt(fallbackCodeLine, maxLength);

        return string.Empty;
    }

    private static string TrimSpan(string source, int start, int length)
    {
        int end = start + length;
        while (start < end && char.IsWhiteSpace(source[start]))
            start++;
        while (end > start && char.IsWhiteSpace(source[end - 1]))
            end--;

        return end > start ? source.Substring(start, end - start) : string.Empty;
    }

    private static bool IsFenceDelimiter(string trimmedLine)
    {
        return trimmedLine.StartsWith("```", StringComparison.Ordinal) ||
               trimmedLine.StartsWith("~~~", StringComparison.Ordinal);
    }

    private static bool IsAtxHeading(string trimmedLine)
    {
        int hashes = 0;
        while (hashes < trimmedLine.Length && hashes < 6 && trimmedLine[hashes] == '#')
            hashes++;

        if (hashes == 0)
            return false;

        return hashes == trimmedLine.Length ||
               trimmedLine[hashes] == ' ' ||
               trimmedLine[hashes] == '\t';
    }

    private static bool IsRuleOrDivider(string trimmedLine)
    {
        int markerCount = 0;
        for (int i = 0; i < trimmedLine.Length; i++)
        {
            char c = trimmedLine[i];
            if (c == '-' || c == '*' || c == '_' || c == '=' || c == '|' || c == ':')
            {
                markerCount++;
                continue;
            }

            if (char.IsWhiteSpace(c))
                continue;

            return false;
        }

        return markerCount >= 2;
    }

    private static string StripLineMarkdown(string line)
    {
        int start = 0;
        int length = line.Length;

        // Strip leading blockquote markers (> )
        while (start < length && line[start] == '>')
        {
            start++;
            while (start < length && (line[start] == ' ' || line[start] == '\t'))
                start++;
        }

        // Strip leading unordered list / task list markers (- , * , + , - [x] , - [ ] )
        if (start + 1 < length &&
            (line[start] == '-' || line[start] == '*' || line[start] == '+') &&
            (line[start + 1] == ' ' || line[start + 1] == '\t'))
        {
            start += 2;
            while (start < length && (line[start] == ' ' || line[start] == '\t'))
                start++;

            if (start + 2 < length &&
                line[start] == '[' &&
                (line[start + 1] == ' ' || line[start + 1] == 'x' || line[start + 1] == 'X') &&
                line[start + 2] == ']')
            {
                start += 3;
                while (start < length && (line[start] == ' ' || line[start] == '\t'))
                    start++;
            }
        }
        else
        {
            // Strip leading ordered list markers (1. , 2) )
            int digitEnd = start;
            while (digitEnd < length && line[digitEnd] >= '0' && line[digitEnd] <= '9')
                digitEnd++;

            if (digitEnd > start &&
                digitEnd + 1 < length &&
                (line[digitEnd] == '.' || line[digitEnd] == ')') &&
                (line[digitEnd + 1] == ' ' || line[digitEnd + 1] == '\t'))
            {
                start = digitEnd + 2;
                while (start < length && (line[start] == ' ' || line[start] == '\t'))
                    start++;
            }
        }

        if (start >= length)
            return string.Empty;

        var sb = new StringBuilder(length - start);
        bool previousSpace = false;

        for (int i = start; i < length; i++)
        {
            char c = line[i];

            // Escaped markdown punctuation
            if (c == '\\' && i + 1 < length && IsMarkdownEscapable(line[i + 1]))
            {
                AppendNormalizedChar(sb, line[i + 1], ref previousSpace);
                i++;
                continue;
            }

            // Inline image ![alt](url) or link [label](url)
            if ((c == '!' && i + 1 < length && line[i + 1] == '[') || c == '[')
            {
                int labelStart = c == '!' ? i + 2 : i + 1;
                if (TryMatchInlineLink(line, labelStart, out int labelEnd, out int afterLink))
                {
                    AppendInlineText(sb, line, labelStart, labelEnd, ref previousSpace);
                    i = afterLink - 1;
                    continue;
                }
            }

            // Inline code backticks
            if (c == '`')
                continue;

            // Strikethrough ~~
            if (c == '~' && i + 1 < length && line[i + 1] == '~')
            {
                i++;
                continue;
            }

            // Bold / italic markers (** or single * not used as spaced multiplication operator)
            if (c == '*')
            {
                if (i + 1 < length && line[i + 1] == '*')
                {
                    i++;
                    continue;
                }

                bool flankedBySpaces =
                    i > start &&
                    i + 1 < length &&
                    char.IsWhiteSpace(line[i - 1]) &&
                    char.IsWhiteSpace(line[i + 1]);

                if (!flankedBySpaces)
                    continue;
            }

            // Underline emphasis (__ or _ outside word_identifiers)
            if (c == '_')
            {
                if (i + 1 < length && line[i + 1] == '_')
                {
                    i++;
                    continue;
                }

                bool insideWord =
                    i > start &&
                    i + 1 < length &&
                    char.IsLetterOrDigit(line[i - 1]) &&
                    char.IsLetterOrDigit(line[i + 1]);

                if (!insideWord)
                    continue;
            }

            AppendNormalizedChar(sb, c, ref previousSpace);
        }

        while (sb.Length > 0 && sb[sb.Length - 1] == ' ')
            sb.Length--;

        return sb.ToString();
    }

    private static void AppendInlineText(
        StringBuilder sb,
        string source,
        int start,
        int end,
        ref bool previousSpace)
    {
        for (int i = start; i < end; i++)
        {
            char c = source[i];
            if (c == '`' || c == '*')
                continue;

            AppendNormalizedChar(sb, c, ref previousSpace);
        }
    }

    private static bool TryMatchInlineLink(string line, int labelStart, out int labelEnd, out int afterLink)
    {
        labelEnd = -1;
        afterLink = -1;

        int closeBracket = line.IndexOf(']', labelStart);
        if (closeBracket < 0 || closeBracket + 1 >= line.Length || line[closeBracket + 1] != '(')
            return false;

        int depth = 1;
        int pos = closeBracket + 2;
        while (pos < line.Length && depth > 0)
        {
            char ch = line[pos];
            if (ch == '(')
                depth++;
            else if (ch == ')')
                depth--;
            pos++;
        }

        if (depth != 0)
            return false;

        labelEnd = closeBracket;
        afterLink = pos;
        return true;
    }

    private static string CollapseWhitespace(string value)
    {
        var sb = new StringBuilder(value.Length);
        bool previousSpace = false;

        for (int i = 0; i < value.Length; i++)
            AppendNormalizedChar(sb, value[i], ref previousSpace);

        while (sb.Length > 0 && sb[sb.Length - 1] == ' ')
            sb.Length--;

        return sb.ToString();
    }

    private static void AppendNormalizedChar(StringBuilder sb, char c, ref bool previousSpace)
    {
        if (char.IsWhiteSpace(c))
        {
            if (sb.Length > 0 && !previousSpace)
            {
                sb.Append(' ');
                previousSpace = true;
            }

            return;
        }

        sb.Append(c);
        previousSpace = false;
    }

    private static string TruncateExcerpt(string text, int maxLength)
    {
        if (text.Length <= maxLength)
            return text;

        if (maxLength <= 1)
            return "\u2026";

        int cut = maxLength - 1;

        if (cut < text.Length && !char.IsWhiteSpace(text[cut]) && !IsCjkCharacter(text[cut]))
        {
            int minBoundary = cut - 18;
            if (minBoundary < 1)
                minBoundary = 1;

            for (int i = cut; i >= minBoundary; i--)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    cut = i;
                    break;
                }
            }
        }

        while (cut > 0 && char.IsWhiteSpace(text[cut - 1]))
            cut--;

        if (cut > 0 && char.IsHighSurrogate(text[cut - 1]))
            cut--;

        return text.Substring(0, cut) + "\u2026";
    }

    private static bool IsMarkdownEscapable(char c)
    {
        return c == '\\' || c == '`' || c == '*' || c == '_' || c == '{' || c == '}' ||
               c == '[' || c == ']' || c == '(' || c == ')' || c == '#' || c == '+' ||
               c == '-' || c == '.' || c == '!' || c == '~' || c == '|';
    }

    private static bool IsCjkCharacter(char c)
    {
        // CJK Unified Ideographs
        if (c >= '\u4E00' && c <= '\u9FFF')
            return true;

        // CJK Unified Ideographs Extension A
        if (c >= '\u3400' && c <= '\u4DBF')
            return true;

        // CJK Compatibility Ideographs
        if (c >= '\uF900' && c <= '\uFAFF')
            return true;

        // Hiragana
        if (c >= '\u3041' && c <= '\u309F')
            return true;

        // Katakana (excluding U+30A0 double hyphen and U+30FB middle dot)
        if ((c >= '\u30A1' && c <= '\u30FA') || (c >= '\u30FC' && c <= '\u30FF'))
            return true;

        // Hangul Syllables
        if (c >= '\uAC00' && c <= '\uD7AF')
            return true;

        return false;
    }

    private static bool IsCjkExtensionCodePoint(int codePoint)
    {
        return (codePoint >= 0x20000 && codePoint <= 0x2FA1F) ||
               (codePoint >= 0x30000 && codePoint <= 0x323AF);
    }
}

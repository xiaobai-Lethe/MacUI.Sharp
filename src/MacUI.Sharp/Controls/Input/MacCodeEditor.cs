using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Supported syntax highlighting languages for <see cref="MacCodeEditor"/> and <see cref="MacCodeSyntaxTokenizer"/>.
/// </summary>
public enum MacCodeLanguage
{
    PlainText = 0,
    CSharp = 1,
    Json = 2,
    Xml = 3,
    Markdown = 4,
    Sql = 5
}

/// <summary>
/// Lexical token classification produced by <see cref="MacCodeSyntaxTokenizer"/>.
/// </summary>
public enum MacCodeTokenKind
{
    Plain = 0,
    Keyword = 1,
    TypeName = 2,
    String = 3,
    Comment = 4,
    Number = 5,
    PropertyKey = 6,
    Tag = 7,
    Attribute = 8,
    Heading = 9,
    InlineCode = 10,
    Punctuation = 11,
    Preprocessor = 12,
    Operator = 13
}

/// <summary>
/// Immutable lexical span inside a single source line.
/// </summary>
public readonly record struct MacCodeToken(int Start, int Length, MacCodeTokenKind Kind)
{
    public int End => Start + Length;
}

/// <summary>
/// Fast, zero-dependency lexical syntax tokenizer supporting C#, JSON, XML, Markdown, SQL, and PlainText,
/// paired with authentic Apple Xcode Light and Xcode Dark color palettes.
/// </summary>
public static class MacCodeSyntaxTokenizer
{
    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "async", "await", "base", "bool", "break", "byte", "case", "catch",
        "char", "checked", "class", "const", "continue", "decimal", "default", "delegate", "do", "double",
        "else", "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "get", "global", "goto", "if", "implicit", "in", "init", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "nint", "notnull", "nuint", "null",
        "object", "operator", "out", "override", "params", "partial", "private", "protected", "public", "readonly",
        "record", "ref", "required", "return", "sbyte", "sealed", "set", "short", "sizeof", "stackalloc",
        "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint",
        "ulong", "unchecked", "unsafe", "ushort", "using", "value", "var", "virtual", "void", "volatile",
        "when", "where", "while", "with", "yield"
    };

    private static readonly HashSet<string> CSharpTypeContexts = new(StringComparer.Ordinal)
    {
        "class", "struct", "interface", "record", "enum", "new", "is", "as", "typeof"
    };

    private static readonly HashSet<string> SqlKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "FROM", "WHERE", "JOIN", "INNER", "LEFT", "RIGHT", "OUTER", "FULL", "CROSS",
        "ON", "AS", "AND", "OR", "NOT", "IN", "IS", "NULL", "TRUE", "FALSE",
        "ORDER", "BY", "GROUP", "HAVING", "LIMIT", "OFFSET", "TOP", "DISTINCT", "INSERT", "INTO",
        "VALUES", "UPDATE", "SET", "DELETE", "CREATE", "ALTER", "DROP", "TABLE", "VIEW", "INDEX",
        "DATABASE", "PRIMARY", "KEY", "FOREIGN", "REFERENCES", "CONSTRAINT", "DEFAULT", "UNIQUE", "CHECK", "CASE",
        "WHEN", "THEN", "ELSE", "END", "UNION", "ALL", "EXISTS", "BETWEEN", "LIKE", "ASC",
        "DESC", "WITH", "RECURSIVE", "BEGIN", "COMMIT", "ROLLBACK", "TRANSACTION", "COUNT", "SUM", "AVG",
        "MIN", "MAX", "COALESCE", "CAST", "OVER", "PARTITION", "IF", "EXEC", "EXECUTE", "DECLARE"
    };

    private static readonly HashSet<string> SqlTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "INT", "INTEGER", "BIGINT", "SMALLINT", "TINYINT", "BIT", "DECIMAL", "NUMERIC", "FLOAT", "REAL",
        "DOUBLE", "VARCHAR", "NVARCHAR", "CHAR", "NCHAR", "TEXT", "NTEXT", "DATE", "TIME", "DATETIME",
        "DATETIME2", "TIMESTAMP", "UUID", "GUID", "BLOB", "BINARY", "VARBINARY", "JSON", "JSONB", "BOOLEAN", "BOOL"
    };

    /// <summary>
    /// Tokenizes a single line of source code assuming no prior multi-line state.
    /// </summary>
    public static IReadOnlyList<MacCodeToken> TokenizeLine(string? line, MacCodeLanguage language) =>
        TokenizeLine(line, language, inMultiLineState: false, out _);

    /// <summary>
    /// Tokenizes a single line of source code while propagating multi-line block comment or code fence state.
    /// </summary>
    public static IReadOnlyList<MacCodeToken> TokenizeLine(
        string? line,
        MacCodeLanguage language,
        bool inMultiLineState,
        out bool endsInMultiLineState)
    {
        endsInMultiLineState = inMultiLineState;
        if (string.IsNullOrEmpty(line))
            return Array.Empty<MacCodeToken>();

        string source = line!;
        switch (language)
        {
            case MacCodeLanguage.CSharp:
                return TokenizeCSharpLine(source, inMultiLineState, out endsInMultiLineState);

            case MacCodeLanguage.Json:
                return TokenizeJsonLine(source, inMultiLineState, out endsInMultiLineState);

            case MacCodeLanguage.Xml:
                return TokenizeXmlLine(source, inMultiLineState, out endsInMultiLineState);

            case MacCodeLanguage.Markdown:
                return TokenizeMarkdownLine(source, inMultiLineState, out endsInMultiLineState);

            case MacCodeLanguage.Sql:
                return TokenizeSqlLine(source, inMultiLineState, out endsInMultiLineState);

            default:
                endsInMultiLineState = false;
                return new[] { new MacCodeToken(0, source.Length, MacCodeTokenKind.Plain) };
        }
    }

    /// <summary>
    /// Tokenizes an entire multi-line document into per-line token lists with accurate multi-line state propagation.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<MacCodeToken>> TokenizeDocument(string? text, MacCodeLanguage language)
    {
        string normalized = MacInputHelpers.NormalizeLineEndings(text);
        string[] lines = normalized.Split('\n');
        var result = new List<IReadOnlyList<MacCodeToken>>(lines.Length);
        bool multiLineState = false;

        for (int i = 0; i < lines.Length; i++)
        {
            IReadOnlyList<MacCodeToken> tokens = TokenizeLine(lines[i], language, multiLineState, out multiLineState);
            result.Add(tokens);
        }

        return result;
    }

    /// <summary>
    /// Resolves the authentic Apple Xcode Light or Xcode Dark foreground color for <paramref name="kind"/>.
    /// </summary>
    public static MacColor ResolveTokenColor(MacCodeTokenKind kind, MacTheme theme)
    {
        if (theme.IsDark)
        {
            return kind switch
            {
                MacCodeTokenKind.Keyword => MacColor.FromHex("#FC5FA3"),
                MacCodeTokenKind.TypeName => MacColor.FromHex("#5DD8FF"),
                MacCodeTokenKind.String => MacColor.FromHex("#FC6A5D"),
                MacCodeTokenKind.Comment => MacColor.FromHex("#6C7986"),
                MacCodeTokenKind.Number => MacColor.FromHex("#D0BF69"),
                MacCodeTokenKind.PropertyKey => MacColor.FromHex("#67B7A4"),
                MacCodeTokenKind.Tag => MacColor.FromHex("#5DD8FF"),
                MacCodeTokenKind.Attribute => MacColor.FromHex("#D0A8FF"),
                MacCodeTokenKind.Heading => MacColor.FromHex("#6BDFFF"),
                MacCodeTokenKind.InlineCode => MacColor.FromHex("#FC6A5D"),
                MacCodeTokenKind.Preprocessor => MacColor.FromHex("#FD8F3F"),
                MacCodeTokenKind.Operator => MacColor.FromHex("#D4D4DC"),
                MacCodeTokenKind.Punctuation => MacColor.FromHex("#A1A1AA"),
                _ => MacColor.FromHex("#EAEAEF")
            };
        }

        return kind switch
        {
            MacCodeTokenKind.Keyword => MacColor.FromHex("#9B2393"),
            MacCodeTokenKind.TypeName => MacColor.FromHex("#0B4F79"),
            MacCodeTokenKind.String => MacColor.FromHex("#C41A16"),
            MacCodeTokenKind.Comment => MacColor.FromHex("#5D6C79"),
            MacCodeTokenKind.Number => MacColor.FromHex("#1C00CF"),
            MacCodeTokenKind.PropertyKey => MacColor.FromHex("#326D74"),
            MacCodeTokenKind.Tag => MacColor.FromHex("#0E5A8A"),
            MacCodeTokenKind.Attribute => MacColor.FromHex("#836C28"),
            MacCodeTokenKind.Heading => MacColor.FromHex("#0F68A0"),
            MacCodeTokenKind.InlineCode => MacColor.FromHex("#C41A16"),
            MacCodeTokenKind.Preprocessor => MacColor.FromHex("#643820"),
            MacCodeTokenKind.Operator => MacColor.FromHex("#3A3A3C"),
            MacCodeTokenKind.Punctuation => MacColor.FromHex("#52525A"),
            _ => theme.LabelColor
        };
    }

    internal static bool ComputeNextMultiLineState(string text, int start, int length, MacCodeLanguage language, bool currentState)
    {
        if (language == MacCodeLanguage.PlainText || length <= 0)
            return currentState;

        if (language == MacCodeLanguage.Markdown)
        {
            int pos = start;
            int end = start + length;
            while (pos < end && (text[pos] == ' ' || text[pos] == '\t'))
                pos++;

            if (pos + 2 < end)
            {
                char ch = text[pos];
                if ((ch == '`' || ch == '~') && text[pos + 1] == ch && text[pos + 2] == ch)
                    return !currentState;
            }

            return currentState;
        }

        if (language == MacCodeLanguage.Xml)
        {
            return ScanXmlCommentState(text, start, length, currentState);
        }

        // C#, JSON, SQL share /* ... */ block comments
        return ScanCStyleBlockCommentState(text, start, length, language, currentState);
    }

    private static bool ScanXmlCommentState(string text, int start, int length, bool inComment)
    {
        int i = start;
        int end = start + length;
        while (i < end)
        {
            if (inComment)
            {
                if (i + 2 < end && text[i] == '-' && text[i + 1] == '-' && text[i + 2] == '>')
                {
                    inComment = false;
                    i += 3;
                    continue;
                }
                i++;
            }
            else
            {
                if (i + 3 < end && text[i] == '<' && text[i + 1] == '!' && text[i + 2] == '-' && text[i + 3] == '-')
                {
                    inComment = true;
                    i += 4;
                    continue;
                }
                i++;
            }
        }

        return inComment;
    }

    private static bool ScanCStyleBlockCommentState(string text, int start, int length, MacCodeLanguage language, bool inComment)
    {
        int i = start;
        int end = start + length;
        while (i < end)
        {
            if (inComment)
            {
                if (i + 1 < end && text[i] == '*' && text[i + 1] == '/')
                {
                    inComment = false;
                    i += 2;
                    continue;
                }
                i++;
                continue;
            }

            char ch = text[i];
            if (language == MacCodeLanguage.Sql)
            {
                if (ch == '-' && i + 1 < end && text[i + 1] == '-')
                    break;
                if (ch == '\'')
                {
                    i++;
                    while (i < end)
                    {
                        if (text[i] == '\'')
                        {
                            i++;
                            if (i < end && text[i] == '\'') { i++; continue; }
                            break;
                        }
                        i++;
                    }
                    continue;
                }
            }
            else
            {
                if (ch == '/' && i + 1 < end && text[i + 1] == '/')
                    break;

                if (ch == '"' || (language == MacCodeLanguage.CSharp && ch == '\''))
                {
                    char quote = ch;
                    bool verbatim = language == MacCodeLanguage.CSharp && quote == '"' && i > start && text[i - 1] == '@';
                    i++;
                    while (i < end)
                    {
                        if (verbatim)
                        {
                            if (text[i] == '"')
                            {
                                i++;
                                if (i < end && text[i] == '"') { i++; continue; }
                                break;
                            }
                        }
                        else
                        {
                            if (text[i] == '\\')
                            {
                                i += 2;
                                continue;
                            }
                            if (text[i] == quote)
                            {
                                i++;
                                break;
                            }
                        }
                        i++;
                    }
                    continue;
                }
            }

            if (ch == '/' && i + 1 < end && text[i + 1] == '*')
            {
                inComment = true;
                i += 2;
                continue;
            }

            i++;
        }

        return inComment;
    }

    private static IReadOnlyList<MacCodeToken> TokenizeCSharpLine(string line, bool inBlockComment, out bool endsInBlockComment)
    {
        var tokens = new List<MacCodeToken>();
        int len = line.Length;
        int i = 0;
        bool seenNonWhitespace = false;
        string? prevKeyword = null;
        endsInBlockComment = inBlockComment;

        while (i < len)
        {
            if (endsInBlockComment)
            {
                int close = line.IndexOf("*/", i, StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                    return tokens;
                }

                int segEnd = close + 2;
                tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Comment));
                endsInBlockComment = false;
                i = segEnd;
                seenNonWhitespace = true;
                continue;
            }

            char ch = line[i];

            // Whitespace run
            if (ch == ' ' || ch == '\t')
            {
                int start = i;
                while (i < len && (line[i] == ' ' || line[i] == '\t'))
                    i++;
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Plain));
                continue;
            }

            // Preprocessor directive (#if, #region, #pragma, etc.)
            if (!seenNonWhitespace && ch == '#')
            {
                tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Preprocessor));
                return tokens;
            }

            seenNonWhitespace = true;

            // Single-line comment
            if (ch == '/' && i + 1 < len && line[i + 1] == '/')
            {
                tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                return tokens;
            }

            // Block comment start
            if (ch == '/' && i + 1 < len && line[i + 1] == '*')
            {
                int close = line.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                    endsInBlockComment = true;
                    return tokens;
                }

                int segEnd = close + 2;
                tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Comment));
                i = segEnd;
                continue;
            }

            // Verbatim / interpolated strings: $@"...", @$"...", @"...", $"...", "..."
            if (TryReadCSharpString(line, i, out int strEnd))
            {
                tokens.Add(new MacCodeToken(i, strEnd - i, MacCodeTokenKind.String));
                i = strEnd;
                prevKeyword = null;
                continue;
            }

            // Char literal '...'
            if (ch == '\'')
            {
                int start = i++;
                while (i < len)
                {
                    if (line[i] == '\\' && i + 1 < len)
                    {
                        i += 2;
                        continue;
                    }
                    if (line[i] == '\'')
                    {
                        i++;
                        break;
                    }
                    i++;
                }
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.String));
                prevKeyword = null;
                continue;
            }

            // Number literal
            if (IsAsciiDigit(ch) || (ch == '.' && i + 1 < len && IsAsciiDigit(line[i + 1])))
            {
                int start = i;
                i = ReadNumberLiteral(line, i, allowCSharpSuffix: true);
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Number));
                prevKeyword = null;
                continue;
            }

            // Identifier / keyword / type name
            if (IsIdentifierStart(ch) || (ch == '@' && i + 1 < len && IsIdentifierStart(line[i + 1])))
            {
                int start = i;
                bool isEscaped = ch == '@';
                if (isEscaped) i++;
                while (i < len && IsIdentifierPart(line[i]))
                    i++;

                string word = line.Substring(start, i - start);
                MacCodeTokenKind kind;
                if (!isEscaped && CSharpKeywords.Contains(word))
                {
                    kind = MacCodeTokenKind.Keyword;
                    prevKeyword = CSharpTypeContexts.Contains(word) ? word : null;
                }
                else if ((prevKeyword != null && !isEscaped) || IsLikelyTypeName(isEscaped ? word.Substring(1) : word))
                {
                    kind = MacCodeTokenKind.TypeName;
                    prevKeyword = null;
                }
                else
                {
                    kind = MacCodeTokenKind.Plain;
                    prevKeyword = null;
                }

                tokens.Add(new MacCodeToken(start, i - start, kind));
                continue;
            }

            // Operators & Punctuation
            prevKeyword = null;
            if (IsOperatorChar(ch))
            {
                int start = i++;
                while (i < len && IsOperatorChar(line[i]) &&
                       !(line[i] == '/' && i + 1 < len && (line[i + 1] == '/' || line[i + 1] == '*')))
                {
                    i++;
                }
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Operator));
                continue;
            }

            tokens.Add(new MacCodeToken(i, 1, IsPunctuationChar(ch) ? MacCodeTokenKind.Punctuation : MacCodeTokenKind.Plain));
            i++;
        }

        return tokens;
    }

    private static bool TryReadCSharpString(string line, int start, out int end)
    {
        int len = line.Length;
        end = start;
        bool isVerbatim = false;
        int quotePos = -1;

        if (line[start] == '"')
        {
            quotePos = start;
        }
        else if (line[start] == '@' && start + 1 < len && line[start + 1] == '"')
        {
            isVerbatim = true;
            quotePos = start + 1;
        }
        else if (line[start] == '$' && start + 1 < len && line[start + 1] == '"')
        {
            quotePos = start + 1;
        }
        else if (start + 2 < len &&
                 ((line[start] == '$' && line[start + 1] == '@') || (line[start] == '@' && line[start + 1] == '$')) &&
                 line[start + 2] == '"')
        {
            isVerbatim = true;
            quotePos = start + 2;
        }

        if (quotePos < 0)
            return false;

        int i = quotePos + 1;
        while (i < len)
        {
            if (isVerbatim)
            {
                if (line[i] == '"')
                {
                    i++;
                    if (i < len && line[i] == '"')
                    {
                        i++;
                        continue;
                    }
                    break;
                }
            }
            else
            {
                if (line[i] == '\\' && i + 1 < len)
                {
                    i += 2;
                    continue;
                }
                if (line[i] == '"')
                {
                    i++;
                    break;
                }
            }
            i++;
        }

        end = i;
        return true;
    }

    private static IReadOnlyList<MacCodeToken> TokenizeJsonLine(string line, bool inBlockComment, out bool endsInBlockComment)
    {
        var tokens = new List<MacCodeToken>();
        int len = line.Length;
        int i = 0;
        endsInBlockComment = inBlockComment;

        while (i < len)
        {
            if (endsInBlockComment)
            {
                int close = line.IndexOf("*/", i, StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                    return tokens;
                }
                int segEnd = close + 2;
                tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Comment));
                endsInBlockComment = false;
                i = segEnd;
                continue;
            }

            char ch = line[i];
            if (ch == ' ' || ch == '\t')
            {
                int start = i;
                while (i < len && (line[i] == ' ' || line[i] == '\t'))
                    i++;
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Plain));
                continue;
            }

            if (ch == '/' && i + 1 < len && line[i + 1] == '/')
            {
                tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                return tokens;
            }

            if (ch == '/' && i + 1 < len && line[i + 1] == '*')
            {
                int close = line.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                    endsInBlockComment = true;
                    return tokens;
                }
                int segEnd = close + 2;
                tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Comment));
                i = segEnd;
                continue;
            }

            if (ch == '"')
            {
                int start = i++;
                while (i < len)
                {
                    if (line[i] == '\\' && i + 1 < len)
                    {
                        i += 2;
                        continue;
                    }
                    if (line[i] == '"')
                    {
                        i++;
                        break;
                    }
                    i++;
                }

                // Look ahead past whitespace to distinguish JSON property key vs string value
                int look = i;
                while (look < len && (line[look] == ' ' || line[look] == '\t'))
                    look++;

                MacCodeTokenKind kind = look < len && line[look] == ':'
                    ? MacCodeTokenKind.PropertyKey
                    : MacCodeTokenKind.String;

                tokens.Add(new MacCodeToken(start, i - start, kind));
                continue;
            }

            if (IsAsciiDigit(ch) || (ch == '-' && i + 1 < len && IsAsciiDigit(line[i + 1])))
            {
                int start = i;
                if (line[i] == '-') i++;
                i = ReadNumberLiteral(line, i, allowCSharpSuffix: false);
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Number));
                continue;
            }

            if (IsAsciiLetter(ch))
            {
                int start = i;
                while (i < len && IsAsciiLetter(line[i]))
                    i++;
                string word = line.Substring(start, i - start);
                MacCodeTokenKind kind =
                    string.Equals(word, "true", StringComparison.Ordinal) ||
                    string.Equals(word, "false", StringComparison.Ordinal) ||
                    string.Equals(word, "null", StringComparison.Ordinal)
                        ? MacCodeTokenKind.Keyword
                        : MacCodeTokenKind.Plain;
                tokens.Add(new MacCodeToken(start, i - start, kind));
                continue;
            }

            tokens.Add(new MacCodeToken(i, 1, IsPunctuationChar(ch) ? MacCodeTokenKind.Punctuation : MacCodeTokenKind.Plain));
            i++;
        }

        return tokens;
    }

    private static IReadOnlyList<MacCodeToken> TokenizeXmlLine(string line, bool inComment, out bool endsInComment)
    {
        var tokens = new List<MacCodeToken>();
        int len = line.Length;
        int i = 0;
        bool inTag = false;
        endsInComment = inComment;

        while (i < len)
        {
            if (endsInComment)
            {
                int close = line.IndexOf("-->", i, StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                    return tokens;
                }
                int segEnd = close + 3;
                tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Comment));
                endsInComment = false;
                i = segEnd;
                continue;
            }

            if (inTag)
            {
                char ch = line[i];
                if (ch == ' ' || ch == '\t')
                {
                    int start = i;
                    while (i < len && (line[i] == ' ' || line[i] == '\t'))
                        i++;
                    tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Plain));
                    continue;
                }

                if (ch == '/' && i + 1 < len && line[i + 1] == '>')
                {
                    tokens.Add(new MacCodeToken(i, 2, MacCodeTokenKind.Tag));
                    i += 2;
                    inTag = false;
                    continue;
                }

                if (ch == '>')
                {
                    tokens.Add(new MacCodeToken(i, 1, MacCodeTokenKind.Tag));
                    i++;
                    inTag = false;
                    continue;
                }

                if (ch == '=')
                {
                    tokens.Add(new MacCodeToken(i, 1, MacCodeTokenKind.Punctuation));
                    i++;
                    continue;
                }

                if (ch == '"' || ch == '\'')
                {
                    char quote = ch;
                    int start = i++;
                    while (i < len && line[i] != quote)
                        i++;
                    if (i < len) i++;
                    tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.String));
                    continue;
                }

                if (IsXmlNameStart(ch))
                {
                    int start = i++;
                    while (i < len && IsXmlNameChar(line[i]))
                        i++;
                    tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Attribute));
                    continue;
                }

                tokens.Add(new MacCodeToken(i, 1, MacCodeTokenKind.Punctuation));
                i++;
                continue;
            }

            // Outside tag
            char cur = line[i];
            if (cur == '<')
            {
                if (i + 3 < len && line[i + 1] == '!' && line[i + 2] == '-' && line[i + 3] == '-')
                {
                    int close = line.IndexOf("-->", i + 4, StringComparison.Ordinal);
                    if (close < 0)
                    {
                        tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                        endsInComment = true;
                        return tokens;
                    }
                    int segEnd = close + 3;
                    tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Comment));
                    i = segEnd;
                    continue;
                }

                if (i + 1 < len && (line[i + 1] == '?' || line[i + 1] == '!'))
                {
                    int close = line.IndexOf('>', i + 2);
                    int segEnd = close >= 0 ? close + 1 : len;
                    tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Preprocessor));
                    i = segEnd;
                    continue;
                }

                int tagStart = i++;
                if (i < len && line[i] == '/')
                    i++;
                while (i < len && IsXmlNameChar(line[i]))
                    i++;
                tokens.Add(new MacCodeToken(tagStart, i - tagStart, MacCodeTokenKind.Tag));
                inTag = true;
                continue;
            }

            if (cur == '&')
            {
                int semi = line.IndexOf(';', i + 1);
                if (semi > i + 1 && semi - i <= 12)
                {
                    tokens.Add(new MacCodeToken(i, semi - i + 1, MacCodeTokenKind.Keyword));
                    i = semi + 1;
                    continue;
                }
            }

            int plainStart = i++;
            while (i < len && line[i] != '<' && line[i] != '&')
                i++;
            tokens.Add(new MacCodeToken(plainStart, i - plainStart, MacCodeTokenKind.Plain));
        }

        return tokens;
    }

    private static IReadOnlyList<MacCodeToken> TokenizeMarkdownLine(string line, bool inCodeFence, out bool endsInCodeFence)
    {
        var tokens = new List<MacCodeToken>();
        int len = line.Length;
        endsInCodeFence = inCodeFence;

        int trimStart = 0;
        while (trimStart < len && (line[trimStart] == ' ' || line[trimStart] == '\t'))
            trimStart++;

        // Fenced code block delimiter (``` or ~~~)
        if (trimStart + 2 < len &&
            ((line[trimStart] == '`' && line[trimStart + 1] == '`' && line[trimStart + 2] == '`') ||
             (line[trimStart] == '~' && line[trimStart + 1] == '~' && line[trimStart + 2] == '~')))
        {
            endsInCodeFence = !inCodeFence;
            tokens.Add(new MacCodeToken(0, len, MacCodeTokenKind.Preprocessor));
            return tokens;
        }

        if (inCodeFence)
        {
            tokens.Add(new MacCodeToken(0, len, MacCodeTokenKind.InlineCode));
            return tokens;
        }

        // Heading (#, ##, ### ...)
        if (trimStart < len && line[trimStart] == '#')
        {
            int hashes = trimStart;
            while (hashes < len && hashes - trimStart < 6 && line[hashes] == '#')
                hashes++;
            if (hashes == len || line[hashes] == ' ' || line[hashes] == '\t')
            {
                tokens.Add(new MacCodeToken(0, len, MacCodeTokenKind.Heading));
                return tokens;
            }
        }

        // Blockquote (> ...)
        if (trimStart < len && line[trimStart] == '>')
        {
            if (trimStart > 0)
                tokens.Add(new MacCodeToken(0, trimStart, MacCodeTokenKind.Plain));
            tokens.Add(new MacCodeToken(trimStart, 1, MacCodeTokenKind.Punctuation));
            if (trimStart + 1 < len)
                tokens.Add(new MacCodeToken(trimStart + 1, len - (trimStart + 1), MacCodeTokenKind.Comment));
            return tokens;
        }

        int i = 0;
        if (trimStart > 0)
        {
            tokens.Add(new MacCodeToken(0, trimStart, MacCodeTokenKind.Plain));
            i = trimStart;
        }

        // Leading bullet / numbered list marker
        if (i + 1 < len && (line[i] == '-' || line[i] == '*' || line[i] == '+') && line[i + 1] == ' ')
        {
            tokens.Add(new MacCodeToken(i, 2, MacCodeTokenKind.Punctuation));
            i += 2;
        }
        else if (i < len && IsAsciiDigit(line[i]))
        {
            int d = i;
            while (d < len && IsAsciiDigit(line[d]))
                d++;
            if (d + 1 < len && (line[d] == '.' || line[d] == ')') && line[d + 1] == ' ')
            {
                tokens.Add(new MacCodeToken(i, d - i + 2, MacCodeTokenKind.Punctuation));
                i = d + 2;
            }
        }

        // Inline spans: `code`, **bold**, [text](url)
        while (i < len)
        {
            char ch = line[i];

            if (ch == '`')
            {
                int close = line.IndexOf('`', i + 1);
                if (close > i)
                {
                    tokens.Add(new MacCodeToken(i, close - i + 1, MacCodeTokenKind.InlineCode));
                    i = close + 1;
                    continue;
                }
            }

            if ((ch == '*' || ch == '_') && i + 1 < len && line[i + 1] == ch)
            {
                string marker = ch == '*' ? "**" : "__";
                int close = line.IndexOf(marker, i + 2, StringComparison.Ordinal);
                if (close > i + 2)
                {
                    tokens.Add(new MacCodeToken(i, close - i + 2, MacCodeTokenKind.Keyword));
                    i = close + 2;
                    continue;
                }
            }

            if (ch == '[')
            {
                int closeBracket = line.IndexOf(']', i + 1);
                if (closeBracket > i + 1 && closeBracket + 1 < len && line[closeBracket + 1] == '(')
                {
                    int closeParen = line.IndexOf(')', closeBracket + 2);
                    if (closeParen > closeBracket + 2)
                    {
                        tokens.Add(new MacCodeToken(i, 1, MacCodeTokenKind.Punctuation));
                        tokens.Add(new MacCodeToken(i + 1, closeBracket - (i + 1), MacCodeTokenKind.Tag));
                        tokens.Add(new MacCodeToken(closeBracket, 2, MacCodeTokenKind.Punctuation));
                        tokens.Add(new MacCodeToken(closeBracket + 2, closeParen - (closeBracket + 2), MacCodeTokenKind.String));
                        tokens.Add(new MacCodeToken(closeParen, 1, MacCodeTokenKind.Punctuation));
                        i = closeParen + 1;
                        continue;
                    }
                }
            }

            int start = i++;
            while (i < len && line[i] != '`' && line[i] != '*' && line[i] != '_' && line[i] != '[')
                i++;
            tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Plain));
        }

        return tokens;
    }

    private static IReadOnlyList<MacCodeToken> TokenizeSqlLine(string line, bool inBlockComment, out bool endsInBlockComment)
    {
        var tokens = new List<MacCodeToken>();
        int len = line.Length;
        int i = 0;
        endsInBlockComment = inBlockComment;

        while (i < len)
        {
            if (endsInBlockComment)
            {
                int close = line.IndexOf("*/", i, StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                    return tokens;
                }
                int segEnd = close + 2;
                tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Comment));
                endsInBlockComment = false;
                i = segEnd;
                continue;
            }

            char ch = line[i];
            if (ch == ' ' || ch == '\t')
            {
                int start = i;
                while (i < len && (line[i] == ' ' || line[i] == '\t'))
                    i++;
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Plain));
                continue;
            }

            if (ch == '-' && i + 1 < len && line[i + 1] == '-')
            {
                tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                return tokens;
            }

            if (ch == '/' && i + 1 < len && line[i + 1] == '*')
            {
                int close = line.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(new MacCodeToken(i, len - i, MacCodeTokenKind.Comment));
                    endsInBlockComment = true;
                    return tokens;
                }
                int segEnd = close + 2;
                tokens.Add(new MacCodeToken(i, segEnd - i, MacCodeTokenKind.Comment));
                i = segEnd;
                continue;
            }

            // SQL string literal '...'
            if (ch == '\'')
            {
                int start = i++;
                while (i < len)
                {
                    if (line[i] == '\'')
                    {
                        i++;
                        if (i < len && line[i] == '\'')
                        {
                            i++;
                            continue;
                        }
                        break;
                    }
                    i++;
                }
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.String));
                continue;
            }

            // Quoted identifier "...", [...], `...`
            if (ch == '"' || ch == '`' || ch == '[')
            {
                char closeChar = ch == '[' ? ']' : ch;
                int start = i++;
                while (i < len && line[i] != closeChar)
                    i++;
                if (i < len) i++;
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.PropertyKey));
                continue;
            }

            if (IsAsciiDigit(ch))
            {
                int start = i;
                i = ReadNumberLiteral(line, i, allowCSharpSuffix: false);
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Number));
                continue;
            }

            if (IsIdentifierStart(ch) || ch == '@')
            {
                int start = i++;
                while (i < len && IsIdentifierPart(line[i]))
                    i++;
                string word = line.Substring(start, i - start);
                MacCodeTokenKind kind;
                if (word[0] == '@')
                    kind = MacCodeTokenKind.Attribute;
                else if (SqlKeywords.Contains(word))
                    kind = MacCodeTokenKind.Keyword;
                else if (SqlTypes.Contains(word))
                    kind = MacCodeTokenKind.TypeName;
                else
                    kind = MacCodeTokenKind.Plain;

                tokens.Add(new MacCodeToken(start, i - start, kind));
                continue;
            }

            if (IsOperatorChar(ch))
            {
                int start = i++;
                while (i < len && IsOperatorChar(line[i]) &&
                       !(line[i] == '-' && i + 1 < len && line[i + 1] == '-') &&
                       !(line[i] == '/' && i + 1 < len && line[i + 1] == '*'))
                {
                    i++;
                }
                tokens.Add(new MacCodeToken(start, i - start, MacCodeTokenKind.Operator));
                continue;
            }

            tokens.Add(new MacCodeToken(i, 1, IsPunctuationChar(ch) ? MacCodeTokenKind.Punctuation : MacCodeTokenKind.Plain));
            i++;
        }

        return tokens;
    }

    private static int ReadNumberLiteral(string line, int start, bool allowCSharpSuffix)
    {
        int len = line.Length;
        int i = start;

        if (i + 1 < len && line[i] == '0' && (line[i + 1] == 'x' || line[i + 1] == 'X'))
        {
            i += 2;
            while (i < len && (IsHexDigit(line[i]) || line[i] == '_'))
                i++;
        }
        else if (i + 1 < len && line[i] == '0' && (line[i + 1] == 'b' || line[i + 1] == 'B'))
        {
            i += 2;
            while (i < len && (line[i] == '0' || line[i] == '1' || line[i] == '_'))
                i++;
        }
        else
        {
            while (i < len && (IsAsciiDigit(line[i]) || line[i] == '_'))
                i++;

            if (i < len && line[i] == '.' && i + 1 < len && IsAsciiDigit(line[i + 1]))
            {
                i++;
                while (i < len && (IsAsciiDigit(line[i]) || line[i] == '_'))
                    i++;
            }

            if (i < len && (line[i] == 'e' || line[i] == 'E'))
            {
                int expStart = i + 1;
                if (expStart < len && (line[expStart] == '+' || line[expStart] == '-'))
                    expStart++;
                if (expStart < len && IsAsciiDigit(line[expStart]))
                {
                    i = expStart;
                    while (i < len && (IsAsciiDigit(line[i]) || line[i] == '_'))
                        i++;
                }
            }
        }

        if (allowCSharpSuffix)
        {
            while (i < len && (line[i] == 'f' || line[i] == 'F' || line[i] == 'd' || line[i] == 'D' ||
                               line[i] == 'm' || line[i] == 'M' || line[i] == 'u' || line[i] == 'U' ||
                               line[i] == 'l' || line[i] == 'L'))
            {
                i++;
            }
        }

        return i;
    }

    private static bool IsLikelyTypeName(string word)
    {
        if (string.IsNullOrEmpty(word) || word.Length < 2)
            return false;

        char first = word[0];
        if (first < 'A' || first > 'Z')
            return false;

        for (int i = 1; i < word.Length; i++)
        {
            char c = word[i];
            if (c >= 'a' && c <= 'z')
                return true;
        }

        return false;
    }

    private static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';

    private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

    private static bool IsHexDigit(char c) =>
        IsAsciiDigit(c) || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

    private static bool IsIdentifierStart(char c) => c == '_' || char.IsLetter(c);

    private static bool IsIdentifierPart(char c) => c == '_' || char.IsLetterOrDigit(c);

    private static bool IsXmlNameStart(char c) => IsAsciiLetter(c) || c == '_' || c == ':';

    private static bool IsXmlNameChar(char c) => IsAsciiLetter(c) || IsAsciiDigit(c) || c == '_' || c == '-' || c == '.' || c == ':';

    private static bool IsOperatorChar(char c) =>
        c == '=' || c == '+' || c == '-' || c == '*' || c == '/' || c == '%' ||
        c == '<' || c == '>' || c == '!' || c == '&' || c == '|' || c == '^' || c == '~' || c == '?';

    private static bool IsPunctuationChar(char c) =>
        c == '(' || c == ')' || c == '{' || c == '}' || c == '[' || c == ']' ||
        c == '.' || c == ',' || c == ';' || c == ':';
}

/// <summary>
/// Apple Xcode-style syntax-highlighted code and log editor supporting C#, JSON, XML, Markdown, SQL,
/// and PlainText with virtualized 10,000+ line rendering, crisp line-number gutter, active-line highlight band,
/// matching bracket highlights, search match highlights, auto-indent, clipboard, and bounded undo/redo history.
/// </summary>
public class MacCodeEditor : MacElement
{
    public const string DefaultMonospaceFontFamily = "SF Mono";

    private const float HorizontalPadding = 12f;
    private const float VerticalPadding = 8f;
    private const float ScrollWheelStep = 42f;
    private const float ScrollBarInsetRight = 2f;
    private const int MaxBracketScanDistance = 20000;
    private const int MaxCachedTokenLines = 512;

    private readonly MacUndoRedoStack<CodeSnapshot> _undoStack = new(120);
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();
    private readonly MacScrollBar _scrollBar;
    private readonly List<LineRecord> _lines = new();
    private readonly Dictionary<int, IReadOnlyList<MacCodeToken>> _tokenCache = new();

    private string _text = string.Empty;
    private string? _placeholder;
    private MacCodeLanguage _language = MacCodeLanguage.CSharp;
    private bool _showLineNumbers = true;
    private bool _highlightCurrentLine = true;
    private bool _highlightMatchingBrackets = true;
    private bool _enableLigatures = true;
    private bool _isReadOnly;
    private int _tabSize = 4;
    private string? _highlightQuery;
    private float _fontSize = 12.5f;
    private string? _fontFamily;

    private MacTextSelection _selection = MacTextSelection.Empty;
    private int _caretIndex;
    private int _caretLine;
    private int _caretColumn;
    private int _preferredColumn = -1;
    private float _scrollOffsetY;
    private bool _syncingScrollBar;
    private bool _isSelectingWithPointer;
    private double _caretTimer;
    private bool _caretVisible = true;
    private string _imeCompositionText = string.Empty;
    private int _imeCursorIndex;

    public event Action<string>? TextChanged;
    public event Action<int, int>? CaretMoved;

    public MacCodeEditor()
    {
        IsFocusable = true;
        ClipToBounds = true;
        Cursor = MacCursorType.IBeam;

        _scrollBar = new MacScrollBar
        {
            AutoHide = true,
            IsHitTestVisible = false
        };
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);

        RebuildLineIndex();
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = MacInputHelpers.NormalizeLineEndings(value);
            if (string.Equals(_text, next, StringComparison.Ordinal))
                return;

            _text = next;
            _undoStack.Clear();
            ClearImeCompositionState();
            RebuildLineIndex();
            _caretIndex = MathHelper.Clamp(_caretIndex, 0, _text.Length);
            _selection = MacTextSelection.CaretAt(_caretIndex);
            _preferredColumn = -1;
            UpdateCaretLineColumn(raiseEvent: true);
            SyncScrollMetrics();
            ResetCaretBlink();
            InvalidateVisual();
            TextChanged?.Invoke(_text);
        }
    }

    public string Placeholder
    {
        get => _placeholder ?? MacLocalization.Current.Pick("输入代码或日志...", "Enter code or logs...");
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_placeholder, next, StringComparison.Ordinal))
                return;
            _placeholder = next;
            InvalidateVisual();
        }
    }

    public MacCodeLanguage Language
    {
        get => _language;
        set
        {
            if (_language == value)
                return;
            _language = value;
            RebuildLineIndex();
            InvalidateVisual();
        }
    }

    public bool ShowLineNumbers
    {
        get => _showLineNumbers;
        set
        {
            if (_showLineNumbers == value)
                return;
            _showLineNumbers = value;
            InvalidateVisual();
        }
    }

    public bool HighlightCurrentLine
    {
        get => _highlightCurrentLine;
        set
        {
            if (_highlightCurrentLine == value)
                return;
            _highlightCurrentLine = value;
            InvalidateVisual();
        }
    }

    public bool HighlightMatchingBrackets
    {
        get => _highlightMatchingBrackets;
        set
        {
            if (_highlightMatchingBrackets == value)
                return;
            _highlightMatchingBrackets = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Enables OpenType programming ligatures (<c>"liga,calt"</c>) when <see langword="true"/>,
    /// or explicitly disables them (<c>"-liga,-calt"</c>) when <see langword="false"/>.
    /// </summary>
    public bool EnableLigatures
    {
        get => _enableLigatures;
        set
        {
            if (_enableLigatures == value)
                return;
            _enableLigatures = value;
            InvalidateVisual();
        }
    }

    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (_isReadOnly == value)
                return;
            _isReadOnly = value;
            if (_isReadOnly)
                ClearImeCompositionState();
            InvalidateVisual();
        }
    }

    public int TabSize
    {
        get => _tabSize;
        set
        {
            int clamped = MathHelper.Clamp(value, 1, 16);
            if (_tabSize == clamped)
                return;
            _tabSize = clamped;
            InvalidateVisual();
        }
    }

    public string? HighlightQuery
    {
        get => _highlightQuery;
        set
        {
            string? next = string.IsNullOrEmpty(value) ? null : value;
            if (string.Equals(_highlightQuery, next, StringComparison.Ordinal))
                return;
            _highlightQuery = next;
            InvalidateVisual();
        }
    }

    public float FontSize
    {
        get => _fontSize;
        set
        {
            float clamped = MathHelper.Clamp(value, 9f, 32f);
            if (MathHelper.Approximately(_fontSize, clamped))
                return;
            _fontSize = clamped;
            SyncScrollMetrics();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional monospace font family override (for example <c>"JetBrains Mono"</c>, <c>"Cascadia Code"</c>,
    /// or <c>"Fira Code"</c>). When <see langword="null"/> or whitespace, resolves to
    /// <see cref="DefaultMonospaceFontFamily"/>.
    /// </summary>
    public string? FontFamily
    {
        get => _fontFamily;
        set
        {
            string? next = string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
            if (string.Equals(_fontFamily, next, StringComparison.Ordinal))
                return;
            _fontFamily = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public int CaretLine => _caretLine;

    public int CaretColumn => _caretColumn;

    public int LineCount => _lines.Count;

    public int CaretIndex
    {
        get => _caretIndex;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _text.Length);
            MacTextSelection collapsed = MacTextSelection.CaretAt(clamped);
            if (_caretIndex == clamped && _selection == collapsed)
                return;

            _caretIndex = clamped;
            _selection = collapsed;
            _preferredColumn = -1;
            UpdateCaretLineColumn(raiseEvent: true);
            ResetCaretBlink();
            EnsureCaretVisible();
            InvalidateVisual();
        }
    }

    public MacTextSelection Selection
    {
        get => _selection;
        set
        {
            MacTextSelection clamped = value.Clamp(_text.Length);
            if (_selection == clamped && _caretIndex == clamped.Caret)
                return;

            _selection = clamped;
            _caretIndex = clamped.Caret;
            UpdateCaretLineColumn(raiseEvent: true);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public string SelectedText => _selection.GetSelectedText(_text);

    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set
        {
            float clamped = MathHelper.Clamp(value, 0f, ComputeMaxScrollOffsetY());
            if (MathHelper.Approximately(_scrollOffsetY, clamped))
                return;

            _scrollOffsetY = clamped;
            if (!_syncingScrollBar)
            {
                _syncingScrollBar = true;
                try
                {
                    _scrollBar.Offset = _scrollOffsetY;
                }
                finally
                {
                    _syncingScrollBar = false;
                }
            }
            InvalidateVisual();
        }
    }

    public bool CanUndo => _undoStack.CanUndo;

    public bool CanRedo => _undoStack.CanRedo;

    /// <summary>
    /// Enables the built-in bilingual right-click edit context menu (Undo, Redo, Cut, Copy, Paste, Select All).
    /// </summary>
    public bool EnableDefaultContextMenu { get; set; } = true;

    /// <summary>
    /// Current in-progress native IME pre-edit composition text, or empty when not composing.
    /// </summary>
    public string ImeCompositionText => _imeCompositionText;

    /// <summary>
    /// Indicates whether a native IME composition session is currently active in this editor.
    /// </summary>
    public bool IsImeComposing => _imeCompositionText.Length > 0;

    public override bool SupportsInlineImeComposition => true;

    public override bool IsAcceptingTextInput => IsEnabled;

    public MacScrollBar ScrollBar => _scrollBar;

    /// <summary>
    /// Counts all case-insensitive occurrences of <see cref="HighlightQuery"/> across the document.
    /// </summary>
    public int HighlightMatchCount
    {
        get
        {
            if (string.IsNullOrEmpty(_highlightQuery) || _text.Length == 0)
                return 0;

            string query = _highlightQuery!;
            int count = 0;
            int idx = 0;
            while (idx <= _text.Length - query.Length)
            {
                int found = _text.IndexOf(query, idx, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                    break;
                count++;
                idx = found + query.Length;
            }
            return count;
        }
    }

    /// <summary>
    /// Moves the caret to a 0-based <paramref name="line"/> and <paramref name="column"/>.
    /// </summary>
    public void SetCaretPosition(int line, int column)
    {
        int clampedLine = MathHelper.Clamp(line, 0, Math.Max(0, _lines.Count - 1));
        LineRecord rec = _lines[clampedLine];
        int clampedCol = MathHelper.Clamp(column, 0, rec.Length);
        CaretIndex = rec.Start + clampedCol;
    }

    /// <summary>
    /// Finds a matching bracket pair (<c>()</c>, <c>{}</c>, or <c>[]</c>) adjacent to the current caret.
    /// </summary>
    public bool TryFindMatchingBracket(out int sourceIndex, out int matchIndex)
    {
        sourceIndex = -1;
        matchIndex = -1;

        if (!_highlightMatchingBrackets || _text.Length < 2)
            return false;

        int probe = -1;
        if (_caretIndex < _text.Length && IsBracketChar(_text[_caretIndex]))
        {
            probe = _caretIndex;
        }
        else if (_caretIndex > 0 && _caretIndex <= _text.Length && IsBracketChar(_text[_caretIndex - 1]))
        {
            probe = _caretIndex - 1;
        }

        if (probe < 0)
            return false;

        char ch = _text[probe];
        if (TryGetClosingBracket(ch, out char closing))
        {
            int depth = 0;
            int limit = Math.Min(_text.Length, probe + MaxBracketScanDistance);
            for (int i = probe; i < limit; i++)
            {
                char cur = _text[i];
                if (cur == ch) depth++;
                else if (cur == closing)
                {
                    depth--;
                    if (depth == 0)
                    {
                        sourceIndex = probe;
                        matchIndex = i;
                        return true;
                    }
                }
            }
        }
        else if (TryGetOpeningBracket(ch, out char opening))
        {
            int depth = 0;
            int limit = Math.Max(0, probe - MaxBracketScanDistance);
            for (int i = probe; i >= limit; i--)
            {
                char cur = _text[i];
                if (cur == ch) depth++;
                else if (cur == opening)
                {
                    depth--;
                    if (depth == 0)
                    {
                        sourceIndex = probe;
                        matchIndex = i;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    public void SelectAll()
    {
        Selection = MacTextSelection.SelectAll(_text);
        _preferredColumn = -1;
    }

    public bool Undo()
    {
        if (!IsEnabled || _isReadOnly)
            return false;

        bool hadComposition = _imeCompositionText.Length > 0;
        ClearImeCompositionState();
        if (!_undoStack.TryUndo(new CodeSnapshot(_text, _caretIndex), out CodeSnapshot previous))
        {
            if (hadComposition)
                InvalidateVisual();
            return false;
        }

        ApplySnapshot(previous);
        return true;
    }

    public bool Redo()
    {
        if (!IsEnabled || _isReadOnly)
            return false;

        bool hadComposition = _imeCompositionText.Length > 0;
        ClearImeCompositionState();
        if (!_undoStack.TryRedo(new CodeSnapshot(_text, _caretIndex), out CodeSnapshot next))
        {
            if (hadComposition)
                InvalidateVisual();
            return false;
        }

        ApplySnapshot(next);
        return true;
    }

    public void Copy()
    {
        if (_selection.IsEmpty)
            return;

        string selected = SelectedText;
        if (selected.Length > 0)
            ResolveClipboard().SetText(selected);
    }

    public void Cut()
    {
        if (!IsEnabled || _isReadOnly)
            return;

        bool hadComposition = _imeCompositionText.Length > 0;
        ClearImeCompositionState();
        if (_selection.IsEmpty)
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        string selected = SelectedText;
        if (selected.Length == 0)
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        ResolveClipboard().SetText(selected);
        CommitEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
    }

    public void Paste()
    {
        if (!IsEnabled || _isReadOnly)
            return;

        bool hadComposition = _imeCompositionText.Length > 0;
        ClearImeCompositionState();
        string? raw = ResolveClipboard().GetText();
        if (string.IsNullOrEmpty(raw))
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        string sanitized = MacInputHelpers.SanitizeMultiLineText(raw);
        if (sanitized.Length == 0)
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        CommitEdit(_selection.ReplaceSelection(_text, sanitized, out int newCaret), newCaret);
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

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (e.Button == MacPointerButton.Right)
        {
            if (EnableDefaultContextMenu)
            {
                bool editable = !_isReadOnly;
                bool hasSelection = !_selection.IsEmpty;
                if (MacTextEditContextMenu.TryShow(
                    this,
                    e.Position,
                    canUndo: editable && CanUndo,
                    canRedo: editable && CanRedo,
                    canCut: editable && hasSelection,
                    canCopy: hasSelection,
                    canPaste: editable && MacTextEditContextMenu.HasClipboardText(ResolveClipboard()),
                    canSelectAll: _text.Length > 0,
                    onUndo: () => Undo(),
                    onRedo: () => Redo(),
                    onCut: Cut,
                    onCopy: Copy,
                    onPaste: Paste,
                    onSelectAll: SelectAll))
                {
                    e.Handled = true;
                }
            }
            return;
        }

        if (e.Button != MacPointerButton.Left)
            return;

        ClearImeCompositionState();

        int hitIndex = HitTestCharacterIndex(e.Position);
        if (e.ClickCount >= 3)
        {
            _isSelectingWithPointer = false;
            int lineIdx = FindLineForIndex(hitIndex);
            LineRecord rec = _lines[lineIdx];
            Selection = new MacTextSelection(rec.Start, rec.End);
        }
        else if (e.ClickCount == 2)
        {
            _isSelectingWithPointer = false;
            Selection = MacInputHelpers.SelectWordRange(_text, hitIndex);
        }
        else if (MacInputHelpers.HasShiftModifier(e.Modifiers))
        {
            _isSelectingWithPointer = true;
            Selection = _selection.ExtendTo(hitIndex);
        }
        else
        {
            _isSelectingWithPointer = true;
            _caretIndex = hitIndex;
            _selection = MacTextSelection.CaretAt(hitIndex);
            UpdateCaretLineColumn(raiseEvent: true);
        }

        _preferredColumn = -1;
        ResetCaretBlink();
        EnsureCaretVisible();
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isSelectingWithPointer || !IsEnabled)
            return;

        int hitIndex = HitTestCharacterIndex(e.Position);
        Selection = _selection.ExtendTo(hitIndex);
        _preferredColumn = -1;
        EnsureCaretVisible();
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isSelectingWithPointer)
        {
            _isSelectingWithPointer = false;
            e.Handled = true;
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_isSelectingWithPointer)
        {
            _isSelectingWithPointer = false;
            InvalidateVisual();
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f)
            return;

        float maxScroll = ComputeMaxScrollOffsetY();
        if (maxScroll <= 0.5f)
            return;

        float before = _scrollOffsetY;
        ScrollOffsetY = _scrollOffsetY - e.DeltaY * ScrollWheelStep;
        if (!MathHelper.Approximately(before, _scrollOffsetY))
        {
            _scrollBar.WakeOverlay();
            e.Handled = true;
        }
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || _isReadOnly || string.IsNullOrEmpty(e.Text))
            return;

        ClearImeCompositionState();

        string sanitized = MacInputHelpers.SanitizeMultiLineText(e.Text);
        if (sanitized.Length == 0)
            return;

        CommitEdit(_selection.ReplaceSelection(_text, sanitized, out int newCaret), newCaret);
        e.Handled = true;
    }

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || !IsEnabled || !IsFocused || _isReadOnly)
            return;

        if (e.IsCommitted)
        {
            ClearImeCompositionState();

            if (!string.IsNullOrEmpty(e.CompositionText))
            {
                string sanitized = MacInputHelpers.SanitizeMultiLineText(e.CompositionText);
                if (sanitized.Length > 0)
                {
                    CommitEdit(_selection.ReplaceSelection(_text, sanitized, out int newCaret), newCaret);
                }
            }
            else
            {
                ResetCaretBlink();
                InvalidateVisual();
            }

            e.Handled = true;
            return;
        }

        if (e.IsActive)
        {
            string composition = MacInputHelpers.SanitizeSingleLineText(e.CompositionText);
            _imeCompositionText = composition;
            _imeCursorIndex = MathHelper.Clamp(e.CursorIndex, 0, composition.Length);
            ResetCaretBlink();
            EnsureCaretVisible();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_imeCompositionText.Length > 0)
        {
            ClearImeCompositionState();
            ResetCaretBlink();
            InvalidateVisual();
        }

        e.Handled = true;
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || _isReadOnly || Bounds.IsEmpty)
            return null;

        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        MacRect codeViewport = GetCodeViewportRect(gutterW);
        if (codeViewport.IsEmpty)
            return null;

        bool hasComposition = _imeCompositionText.Length > 0;
        int anchorIndex = hasComposition && !_selection.IsEmpty
            ? MathHelper.Clamp(_selection.Start, 0, _text.Length)
            : MathHelper.Clamp(_caretIndex, 0, _text.Length);

        int activeLine = FindLineForIndex(anchorIndex);
        LineRecord rec = _lines[activeLine];
        string lineText = rec.Length > 0 ? _text.Substring(rec.Start, rec.Length) : string.Empty;

        string measuredLine;
        int visualCol;
        if (hasComposition)
        {
            int insertStart = MathHelper.Clamp(anchorIndex - rec.Start, 0, lineText.Length);
            int insertEnd = !_selection.IsEmpty
                ? MathHelper.Clamp(Math.Min(_selection.End, rec.End) - rec.Start, insertStart, lineText.Length)
                : insertStart;
            measuredLine = lineText.Substring(0, insertStart) + _imeCompositionText + lineText.Substring(insertEnd);
            visualCol = insertStart + MathHelper.Clamp(_imeCursorIndex, 0, _imeCompositionText.Length);
        }
        else
        {
            measuredLine = lineText;
            visualCol = MathHelper.Clamp(_caretIndex - rec.Start, 0, lineText.Length);
        }

        MacTheme theme = EffectiveTheme;
        MacTextStyle baseStyle = BuildCodeTextStyle(theme, theme.LabelColor);
        float caretOffsetX = MacTextMetrics.MeasurePrefixWidth(measuredLine, visualCol, baseStyle);
        float caretX = MathHelper.Clamp(codeViewport.X + caretOffsetX, codeViewport.Left, codeViewport.Right);
        float lineY = codeViewport.Y + activeLine * lineHeight - _scrollOffsetY;
        float caretH = Math.Min(lineHeight - 2f, _fontSize * 1.28f);
        float caretY = lineY + (lineHeight - caretH) * 0.5f;
        float clampedY = MathHelper.Clamp(caretY, codeViewport.Top, Math.Max(codeViewport.Top, codeViewport.Bottom - caretH));

        return new MacRect(caretX, clampedY, 1.6f, Math.Max(1f, caretH));
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (_imeCompositionText.Length > 0)
        {
            e.Handled = true;
            return;
        }

        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary)
        {
            switch (e.Key)
            {
                case MacKey.A:
                    SelectAll();
                    e.Handled = true;
                    return;

                case MacKey.C:
                    Copy();
                    e.Handled = true;
                    return;

                case MacKey.X:
                    Cut();
                    e.Handled = true;
                    return;

                case MacKey.V:
                    Paste();
                    e.Handled = true;
                    return;

                case MacKey.Z:
                    if (shift) Redo();
                    else Undo();
                    e.Handled = true;
                    return;

                case MacKey.Y:
                    Redo();
                    e.Handled = true;
                    return;

                case MacKey.Home:
                    _preferredColumn = -1;
                    MoveCaretTo(0, shift);
                    e.Handled = true;
                    return;

                case MacKey.End:
                    _preferredColumn = -1;
                    MoveCaretTo(_text.Length, shift);
                    e.Handled = true;
                    return;

                case MacKey.Left:
                    _preferredColumn = -1;
                    MoveCaretTo(StepPreviousWord(_text, _selection.Caret), extend: shift);
                    e.Handled = true;
                    return;

                case MacKey.Right:
                    _preferredColumn = -1;
                    MoveCaretTo(StepNextWord(_text, _selection.Caret), extend: shift);
                    e.Handled = true;
                    return;

                case MacKey.Backspace:
                    if (!_isReadOnly)
                    {
                        if (!_selection.IsEmpty)
                        {
                            CommitEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                        }
                        else if (_caretIndex > 0 && _text.Length > 0)
                        {
                            int removeAt = StepPreviousWord(_text, _caretIndex);
                            int removeLen = _caretIndex - removeAt;
                            if (removeLen > 0)
                                CommitEdit(_text.Remove(removeAt, removeLen), removeAt);
                        }
                    }
                    e.Handled = true;
                    return;

                case MacKey.Delete:
                    if (!_isReadOnly)
                    {
                        if (!_selection.IsEmpty)
                        {
                            CommitEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                        }
                        else if (_caretIndex < _text.Length)
                        {
                            int nextIndex = StepNextWord(_text, _caretIndex);
                            int removeLen = nextIndex - _caretIndex;
                            if (removeLen > 0)
                                CommitEdit(_text.Remove(_caretIndex, removeLen), _caretIndex);
                        }
                    }
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case MacKey.Enter:
                if (!_isReadOnly)
                    InsertNewLineWithAutoIndent();
                e.Handled = true;
                break;

            case MacKey.Tab:
                if (!_isReadOnly)
                {
                    string spaces = new(' ', _tabSize);
                    CommitEdit(_selection.ReplaceSelection(_text, spaces, out int newCaret), newCaret);
                    e.Handled = true;
                }
                break;

            case MacKey.Backspace:
                if (!_isReadOnly)
                {
                    if (!_selection.IsEmpty)
                    {
                        CommitEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                    }
                    else if (_caretIndex > 0 && _text.Length > 0)
                    {
                        int removeAt = MacGraphemeCluster.GetPreviousClusterStart(_text, _caretIndex);
                        int removeEnd = Math.Min(_text.Length, Math.Max(_caretIndex, MacGraphemeCluster.GetNextClusterEnd(_text, removeAt)));
                        int removeLen = removeEnd - removeAt;
                        if (removeLen > 0)
                            CommitEdit(_text.Remove(removeAt, removeLen), removeAt);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Delete:
                if (!_isReadOnly)
                {
                    if (!_selection.IsEmpty)
                    {
                        CommitEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                    }
                    else if (_caretIndex < _text.Length)
                    {
                        int removeAt = _caretIndex;
                        int nextIndex = Math.Min(_text.Length, MacGraphemeCluster.GetNextClusterEnd(_text, _caretIndex));
                        if (removeAt > 0)
                        {
                            int prevStart = MacGraphemeCluster.GetPreviousClusterStart(_text, removeAt);
                            int prevEnd = Math.Min(_text.Length, MacGraphemeCluster.GetNextClusterEnd(_text, prevStart));
                            if (prevEnd > removeAt)
                            {
                                removeAt = prevStart;
                                nextIndex = prevEnd;
                            }
                        }

                        int removeLen = nextIndex - removeAt;
                        if (removeLen > 0)
                            CommitEdit(_text.Remove(removeAt, removeLen), removeAt);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                _preferredColumn = -1;
                if (shift)
                    MoveCaretTo(MacGraphemeCluster.GetPreviousClusterStart(_text, _selection.Caret), extend: true);
                else if (!_selection.IsEmpty)
                    MoveCaretTo(_selection.Start, extend: false);
                else
                    MoveCaretTo(MacGraphemeCluster.GetPreviousClusterStart(_text, _caretIndex), extend: false);
                e.Handled = true;
                break;

            case MacKey.Right:
                _preferredColumn = -1;
                if (shift)
                    MoveCaretTo(MacGraphemeCluster.GetNextClusterEnd(_text, _selection.Caret), extend: true);
                else if (!_selection.IsEmpty)
                    MoveCaretTo(_selection.End, extend: false);
                else
                    MoveCaretTo(MacGraphemeCluster.GetNextClusterEnd(_text, _caretIndex), extend: false);
                e.Handled = true;
                break;

            case MacKey.Up:
                MoveCaretVertically(-1, shift);
                e.Handled = true;
                break;

            case MacKey.Down:
                MoveCaretVertically(1, shift);
                e.Handled = true;
                break;

            case MacKey.PageUp:
                MoveCaretVertically(-Math.Max(1, ComputeVisibleLineCount()), shift);
                e.Handled = true;
                break;

            case MacKey.PageDown:
                MoveCaretVertically(Math.Max(1, ComputeVisibleLineCount()), shift);
                e.Handled = true;
                break;

            case MacKey.Home:
            {
                _preferredColumn = -1;
                LineRecord line = _lines[_caretLine];
                MoveCaretTo(line.Start, shift);
                e.Handled = true;
                break;
            }

            case MacKey.End:
            {
                _preferredColumn = -1;
                LineRecord line = _lines[_caretLine];
                MoveCaretTo(line.End, shift);
                e.Handled = true;
                break;
            }

            case MacKey.Escape:
                MacInputHelpers.ClearFocusOnce(this);
                e.Handled = true;
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            _selection = _selection.Clamp(_text.Length);
            _caretIndex = _selection.Caret;
            UpdateCaretLineColumn(raiseEvent: false);
            ResetCaretBlink();
        }
        else
        {
            _caretVisible = false;
            _isSelectingWithPointer = false;
            ClearImeCompositionState();
        }

        InvalidateVisual();
    }

    public override bool HasActiveAnimation => (IsFocused && IsEnabled && !_isReadOnly) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (IsFocused && IsEnabled && !_isReadOnly) ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsFocused || !IsEnabled || _isReadOnly || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool prevVisible = _caretVisible;
        _caretTimer += deltaTime;
        if (_caretTimer >= 0.53)
        {
            _caretTimer %= 0.53;
            _caretVisible = !_caretVisible;
        }

        if (prevVisible != _caretVisible)
            InvalidateCaretVisual();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 460f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 240f : Math.Max(72f, availableSize.Height);
        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, h - 6f)));
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        float sbH = Math.Max(0f, bounds.Height - 6f);
        _scrollBar.Arrange(new MacRect(
            bounds.Right - 10f - ScrollBarInsetRight,
            bounds.Top + 3f,
            10f,
            sbH));

        SyncScrollMetrics();
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius corner = new(radius);

        // 1. Xcode surface (Classic crisp surface or Liquid Glass frosted backdrop)
        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(Bounds, corner, theme.CardGlass, squircle: true);
            MacColor glassTint = theme.IsDark
                ? MacColor.FromRgba(24, 26, 33, _isReadOnly ? 0.84 : 0.78)
                : MacColor.FromRgba(255, 255, 255, _isReadOnly ? 0.80 : 0.86);
            MacColor border = IsFocused
                ? theme.AccentColor.WithOpacity(0.82)
                : theme.CardGlass.SpecularBorderColor;

            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(glassTint)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: IsFocused ? 1.25f : 1f,
                squircle: true);
        }
        else
        {
            MacColor surfaceColor = theme.IsDark
                ? (_isReadOnly ? MacColor.FromHex("#1A1B1E") : MacColor.FromHex("#1F1F24"))
                : (_isReadOnly ? MacColor.FromHex("#F9F9FB") : MacColor.White);

            MacColor border = IsFocused
                ? theme.AccentColor.WithOpacity(0.85)
                : theme.BorderMid;

            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(surfaceColor)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: IsFocused ? 1.2f : 0.9f,
                squircle: true);

            canvas.DrawShadow(Bounds, corner, theme.ControlRecessedShadow, squircle: true);
        }

        // 3. Clipped virtualized code area
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        MacRect codeViewport = GetCodeViewportRect(gutterW);
        SyncScrollMetrics(codeViewport.Height, lineHeight);

        MacTextStyle baseStyle = BuildCodeTextStyle(theme, theme.LabelColor);
        bool hasBracketMatch = TryFindMatchingBracket(out int bracketA, out int bracketB);
        int bracketLineA = hasBracketMatch ? FindLineForIndex(bracketA) : -1;
        int bracketLineB = hasBracketMatch ? FindLineForIndex(bracketB) : -1;

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(Bounds.Deflate(1f), new MacCornerRadius(Math.Max(0f, radius - 1f)), squircle: true);

            // Gutter column surface & vertical divider
            if (_showLineNumbers && gutterW > 0f)
            {
                MacRect gutterRect = new(Bounds.X, Bounds.Y, gutterW, Bounds.Height);
                MacColor gutterBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.032)
                    : MacColor.FromRgba(0, 0, 0, 0.028);
                canvas.DrawRect(gutterRect, new MacSolidBrush(ApplyElementOpacity(gutterBg)));
                canvas.DrawLine(
                    new MacPoint(gutterRect.Right, gutterRect.Top),
                    new MacPoint(gutterRect.Right, gutterRect.Bottom),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }

            if (!codeViewport.IsEmpty)
            {
                canvas.ClipRect(new MacRect(
                    Bounds.X + 1f,
                    codeViewport.Y,
                    Math.Max(0f, Bounds.Width - 2f),
                    codeViewport.Height));
            }

            int firstVisible = Math.Max(0, (int)Math.Floor(_scrollOffsetY / lineHeight));
            int visibleBudget = (int)Math.Ceiling(Math.Max(lineHeight, codeViewport.Height) / lineHeight) + 1;
            int lastVisible = Math.Min(_lines.Count - 1, firstVisible + visibleBudget);

            MacColor activeLineFill = ApplyElementOpacity(
                theme.IsDark
                    ? theme.AccentColor.WithOpacity(0.11)
                    : theme.AccentColor.WithOpacity(0.065));
            MacColor selectionFill = ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused));
            MacColor queryFill = ApplyElementOpacity(
                theme.IsDark
                    ? MacColor.FromRgba(255, 196, 0, 0.34)
                    : MacColor.FromRgba(255, 196, 0, 0.38));
            MacColor queryBorder = ApplyElementOpacity(MacColor.FromRgba(255, 159, 10, 0.78));
            MacColor bracketFill = ApplyElementOpacity(
                theme.IsDark
                    ? theme.AccentColor.WithOpacity(0.22)
                    : theme.AccentColor.WithOpacity(0.16));
            MacColor bracketStroke = ApplyElementOpacity(theme.AccentColor.WithOpacity(0.75));

            bool hasComposition = IsFocused && IsEnabled && !_isReadOnly && _imeCompositionText.Length > 0;
            int compositionAnchor = hasComposition && !_selection.IsEmpty
                ? MathHelper.Clamp(_selection.Start, 0, _text.Length)
                : MathHelper.Clamp(_caretIndex, 0, _text.Length);
            int compositionLine = hasComposition ? FindLineForIndex(compositionAnchor) : -1;

            if (_text.Length == 0 && !hasComposition)
            {
                if (_highlightCurrentLine)
                {
                    canvas.DrawRect(
                        new MacRect(Bounds.X + 1f, codeViewport.Y, Math.Max(0f, Bounds.Width - 2f), lineHeight),
                        new MacSolidBrush(activeLineFill));
                }

                if (_showLineNumbers && gutterW > 0f)
                    DrawGutterNumber(canvas, gutterW, codeViewport.Y, lineHeight, 1, isActive: true, theme);

                string ph = Placeholder;
                if (!string.IsNullOrEmpty(ph))
                {
                    MacTextStyle phStyle = BuildCodeTextStyle(theme, theme.TertiaryLabelColor);
                    canvas.DrawText(ph, new MacRect(codeViewport.X, codeViewport.Y, codeViewport.Width, lineHeight), phStyle);
                }

                if (IsFocused && _caretVisible && IsEnabled && !_isReadOnly)
                    DrawCaret(canvas, codeViewport.X + 0.5f, codeViewport.Y, lineHeight, theme.AccentColor);
            }
            else
            {
                for (int lineIdx = firstVisible; lineIdx <= lastVisible; lineIdx++)
                {
                    LineRecord rec = _lines[lineIdx];
                    float y = codeViewport.Y + lineIdx * lineHeight - _scrollOffsetY;

                    if (y + lineHeight < Bounds.Top - lineHeight || y > Bounds.Bottom + lineHeight)
                        continue;

                    bool isActiveLine = hasComposition ? (lineIdx == compositionLine) : (lineIdx == _caretLine);
                    if (_highlightCurrentLine && isActiveLine)
                    {
                        canvas.DrawRect(
                            new MacRect(Bounds.X + 1f, y, Math.Max(0f, Bounds.Width - 2f), lineHeight),
                            new MacSolidBrush(activeLineFill));
                    }

                    if (_showLineNumbers && gutterW > 0f)
                    {
                        DrawGutterNumber(canvas, gutterW, y, lineHeight, lineIdx + 1, isActive: isActiveLine, theme);
                    }

                    string lineText = rec.Length > 0 ? _text.Substring(rec.Start, rec.Length) : string.Empty;
                    bool isCompositionLine = hasComposition && lineIdx == compositionLine;

                    if (isCompositionLine)
                    {
                        int insertStart = MathHelper.Clamp(compositionAnchor - rec.Start, 0, lineText.Length);
                        int insertEnd = !_selection.IsEmpty
                            ? MathHelper.Clamp(Math.Min(_selection.End, rec.End) - rec.Start, insertStart, lineText.Length)
                            : insertStart;

                        string composedLine = lineText.Substring(0, insertStart) + _imeCompositionText + lineText.Substring(insertEnd);
                        if (composedLine.Length > 0)
                        {
                            IReadOnlyList<MacCodeToken> composedTokens = MacCodeSyntaxTokenizer.TokenizeLine(
                                composedLine,
                                _language,
                                rec.StartsInMultiLineState,
                                out _);
                            DrawTokenList(canvas, composedLine, composedTokens, codeViewport, y, lineHeight, baseStyle, theme);
                        }

                        // Crisp macOS IME pre-edit underline under the active composition span
                        float u0 = MeasurePrefix(canvas, composedLine, insertStart, baseStyle);
                        float u1 = Math.Max(u0 + 2f, MeasurePrefix(canvas, composedLine, insertStart + _imeCompositionText.Length, baseStyle));
                        float underlineY = y + lineHeight - 2.5f;
                        MacColor underlineColor = theme.AccentColor.WithOpacity(theme.IsDark ? 0.85 : 0.78);
                        canvas.DrawLine(
                            new MacPoint(codeViewport.X + u0, underlineY),
                            new MacPoint(codeViewport.X + u1, underlineY),
                            ApplyElementOpacity(underlineColor),
                            1.5f,
                            roundCap: true);

                        if (_caretVisible)
                        {
                            int visualCol = insertStart + MathHelper.Clamp(_imeCursorIndex, 0, _imeCompositionText.Length);
                            float caretX = codeViewport.X + MeasurePrefix(canvas, composedLine, visualCol, baseStyle);
                            DrawCaret(canvas, caretX, y, lineHeight, theme.AccentColor);
                        }

                        continue;
                    }

                    // Search query amber highlights
                    if (!string.IsNullOrEmpty(_highlightQuery) && lineText.Length > 0)
                    {
                        DrawQueryHighlights(canvas, lineText, _highlightQuery!, codeViewport, y, lineHeight, baseStyle, queryFill, queryBorder);
                    }

                    // Selection highlight
                    if (!hasComposition && !_selection.IsEmpty)
                    {
                        DrawLineSelection(canvas, rec, lineText, codeViewport, y, lineHeight, baseStyle, selectionFill);
                    }

                    // Matching bracket highlights
                    if (hasBracketMatch)
                    {
                        if (lineIdx == bracketLineA)
                            DrawBracketHighlight(canvas, lineText, bracketA - rec.Start, codeViewport.X, y, lineHeight, baseStyle, bracketFill, bracketStroke);
                        if (lineIdx == bracketLineB)
                            DrawBracketHighlight(canvas, lineText, bracketB - rec.Start, codeViewport.X, y, lineHeight, baseStyle, bracketFill, bracketStroke);
                    }

                    // Syntax-highlighted tokens
                    if (lineText.Length > 0)
                    {
                        DrawSyntaxTokens(canvas, lineIdx, rec, lineText, codeViewport, y, lineHeight, baseStyle, theme);
                    }

                    // Active caret
                    if (IsFocused && _caretVisible && IsEnabled && !_isReadOnly && _selection.IsEmpty && isActiveLine)
                    {
                        int col = MathHelper.Clamp(_caretIndex - rec.Start, 0, lineText.Length);
                        float caretX = codeViewport.X + MeasurePrefix(canvas, lineText, col, baseStyle);
                        DrawCaret(canvas, caretX, y, lineHeight, theme.AccentColor);
                    }
                }
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 4. Inset focus ring halo drawn inside Bounds so ClipToBounds never clips it away
        if (IsFocused && IsEffectivelyEnabled && ShowFocusRing && IsFocusable && (IsFocusVisible || IsAcceptingTextInput))
        {
            MacRect focusRect = Bounds.Deflate(1.5f);
            if (!focusRect.IsEmpty)
            {
                canvas.DrawRoundRect(
                    focusRect,
                    new MacCornerRadius(Math.Max(0f, radius - 1.5f)),
                    fill: null,
                    stroke: ApplyElementOpacity(theme.FocusRingColor),
                    strokeWidth: 3f,
                    squircle: true);
            }
        }
    }

    private void DrawSyntaxTokens(
        IMacCanvas canvas,
        int lineIndex,
        LineRecord rec,
        string lineText,
        MacRect codeViewport,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacTheme theme)
    {
        IReadOnlyList<MacCodeToken> tokens = GetOrTokenizeLine(lineIndex, rec, lineText);
        DrawTokenList(canvas, lineText, tokens, codeViewport, y, lineHeight, baseStyle, theme);
    }

    private void DrawTokenList(
        IMacCanvas canvas,
        string lineText,
        IReadOnlyList<MacCodeToken> tokens,
        MacRect codeViewport,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacTheme theme)
    {
        float cursorX = codeViewport.X;

        for (int t = 0; t < tokens.Count; t++)
        {
            MacCodeToken tok = tokens[t];
            if (tok.Length <= 0 || tok.Start >= lineText.Length)
                continue;

            int safeLen = Math.Min(tok.Length, lineText.Length - tok.Start);
            string seg = lineText.Substring(tok.Start, safeLen);
            float segW = MeasureSegment(canvas, seg, baseStyle);

            if (!IsAllSpaces(seg))
            {
                MacColor color = ApplyElementOpacity(MacCodeSyntaxTokenizer.ResolveTokenColor(tok.Kind, theme));
                MacFontWeight weight = tok.Kind == MacCodeTokenKind.Keyword || tok.Kind == MacCodeTokenKind.Heading
                    ? MacFontWeight.SemiBold
                    : MacFontWeight.Regular;

                MacTextStyle tokenStyle = baseStyle with
                {
                    Color = color,
                    Weight = weight
                };

                canvas.DrawText(seg, new MacRect(cursorX, y, Math.Max(segW + 4f, 8f), lineHeight), tokenStyle);
            }

            cursorX += segW;
        }
    }

    private void DrawQueryHighlights(
        IMacCanvas canvas,
        string lineText,
        string query,
        MacRect codeViewport,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacColor fill,
        MacColor border)
    {
        int searchPos = 0;
        while (searchPos <= lineText.Length - query.Length)
        {
            int found = lineText.IndexOf(query, searchPos, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
                break;

            float x0 = codeViewport.X + MeasurePrefix(canvas, lineText, found, baseStyle);
            float x1 = codeViewport.X + MeasurePrefix(canvas, lineText, found + query.Length, baseStyle);
            MacRect matchRect = new(x0 - 1f, y + 1.5f, Math.Max(4f, x1 - x0 + 2f), Math.Max(4f, lineHeight - 3f));
            canvas.DrawRoundRect(
                matchRect,
                new MacCornerRadius(3f),
                new MacSolidBrush(fill),
                stroke: border,
                strokeWidth: 0.75f,
                squircle: false);

            searchPos = found + query.Length;
        }
    }

    private void DrawLineSelection(
        IMacCanvas canvas,
        LineRecord rec,
        string lineText,
        MacRect codeViewport,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacColor selectionFill)
    {
        int lineSelStart = Math.Max(_selection.Start, rec.Start);
        int lineSelEnd = Math.Min(_selection.End, rec.End);
        bool includesLineBreak = _selection.Start <= rec.End &&
                                 _selection.End > rec.End &&
                                 rec.End < _text.Length &&
                                 _text[rec.End] == '\n';

        if (lineSelEnd <= lineSelStart && !includesLineBreak)
            return;

        int relStart = MathHelper.Clamp(lineSelStart - rec.Start, 0, lineText.Length);
        int relEnd = MathHelper.Clamp(lineSelEnd - rec.Start, 0, lineText.Length);
        float x0 = MeasurePrefix(canvas, lineText, relStart, baseStyle);
        float x1 = MeasurePrefix(canvas, lineText, relEnd, baseStyle);
        if (includesLineBreak)
            x1 += _fontSize * 0.55f;

        MacRect selRect = new(
            codeViewport.X + x0,
            y + 1f,
            Math.Max(3f, x1 - x0),
            Math.Max(4f, lineHeight - 2f));

        canvas.DrawRoundRect(
            selRect,
            new MacCornerRadius(2.5f),
            new MacSolidBrush(selectionFill),
            squircle: false);
    }

    private void DrawBracketHighlight(
        IMacCanvas canvas,
        string lineText,
        int col,
        float originX,
        float y,
        float lineHeight,
        MacTextStyle baseStyle,
        MacColor fill,
        MacColor stroke)
    {
        if (col < 0 || col >= lineText.Length)
            return;

        float x0 = originX + MeasurePrefix(canvas, lineText, col, baseStyle);
        float x1 = originX + MeasurePrefix(canvas, lineText, col + 1, baseStyle);
        MacRect box = new(x0 - 1f, y + 1.5f, Math.Max(6f, x1 - x0 + 2f), Math.Max(4f, lineHeight - 3f));
        canvas.DrawRoundRect(
            box,
            new MacCornerRadius(3f),
            new MacSolidBrush(fill),
            stroke: stroke,
            strokeWidth: 1f,
            squircle: false);
    }

    private void DrawGutterNumber(
        IMacCanvas canvas,
        float gutterW,
        float lineY,
        float lineHeight,
        int lineNumber,
        bool isActive,
        MacTheme theme)
    {
        MacColor color = isActive ? theme.LabelColor : theme.TertiaryLabelColor;
        MacTextStyle style = new(
            ResolveFontFamily(),
            Math.Max(9.5f, _fontSize - 1.5f),
            isActive ? MacFontWeight.SemiBold : MacFontWeight.Regular,
            LetterSpacing: 0f,
            LineHeight: lineHeight,
            Color: ApplyElementOpacity(color),
            Alignment: MacTextAlignment.End,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.None,
            WordWrap: false);

        MacRect rect = new(Bounds.X + 4f, lineY, Math.Max(0f, gutterW - 12f), lineHeight);
        canvas.DrawText(lineNumber.ToString(CultureInfo.InvariantCulture), rect, style);
    }

    private void DrawCaret(IMacCanvas canvas, float caretX, float lineY, float lineHeight, MacColor color)
    {
        float caretH = Math.Min(lineHeight - 2f, _fontSize * 1.28f);
        float caretY = lineY + (lineHeight - caretH) * 0.5f;
        canvas.DrawLine(
            new MacPoint(caretX, caretY),
            new MacPoint(caretX, caretY + caretH),
            ApplyElementOpacity(color),
            1.6f,
            roundCap: true);
    }

    private IReadOnlyList<MacCodeToken> GetOrTokenizeLine(int lineIndex, LineRecord rec, string lineText)
    {
        if (_tokenCache.TryGetValue(lineIndex, out IReadOnlyList<MacCodeToken>? cached))
            return cached;

        if (_tokenCache.Count >= MaxCachedTokenLines)
            _tokenCache.Clear();

        IReadOnlyList<MacCodeToken> tokens = MacCodeSyntaxTokenizer.TokenizeLine(
            lineText,
            _language,
            rec.StartsInMultiLineState,
            out _);

        _tokenCache[lineIndex] = tokens;
        return tokens;
    }

    private void InsertNewLineWithAutoIndent()
    {
        int editPos = _selection.Start;
        int lineIdx = FindLineForIndex(editPos);
        LineRecord rec = _lines[lineIdx];

        int indentEnd = rec.Start;
        int maxScan = Math.Min(editPos, rec.End);
        while (indentEnd < maxScan && (_text[indentEnd] == ' ' || _text[indentEnd] == '\t'))
            indentEnd++;

        string baseIndent = indentEnd > rec.Start ? _text.Substring(rec.Start, indentEnd - rec.Start) : string.Empty;

        // Add one extra indentation level when pressing Enter immediately after an opening block brace '{'
        int prevNonSpace = editPos - 1;
        while (prevNonSpace >= rec.Start && (_text[prevNonSpace] == ' ' || _text[prevNonSpace] == '\t'))
            prevNonSpace--;

        string extraIndent = prevNonSpace >= rec.Start && _text[prevNonSpace] == '{'
            ? new string(' ', _tabSize)
            : string.Empty;

        string insertion = "\n" + baseIndent + extraIndent;
        CommitEdit(_selection.ReplaceSelection(_text, insertion, out int newCaret), newCaret);
    }

    private void RebuildLineIndex()
    {
        _lines.Clear();
        _tokenCache.Clear();

        if (_text.Length == 0)
        {
            _lines.Add(new LineRecord(0, 0, false));
            return;
        }

        bool multiLineState = false;
        int start = 0;

        while (start <= _text.Length)
        {
            int nl = start < _text.Length ? _text.IndexOf('\n', start) : -1;
            int end = nl >= 0 ? nl : _text.Length;
            int length = end - start;

            _lines.Add(new LineRecord(start, length, multiLineState));
            multiLineState = MacCodeSyntaxTokenizer.ComputeNextMultiLineState(_text, start, length, _language, multiLineState);

            if (nl < 0)
                break;

            start = nl + 1;
        }

        if (_lines.Count == 0)
            _lines.Add(new LineRecord(0, 0, false));
    }

    private int FindLineForIndex(int charIndex)
    {
        int clamped = MathHelper.Clamp(charIndex, 0, _text.Length);
        int lo = 0;
        int hi = _lines.Count - 1;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            LineRecord rec = _lines[mid];
            if (clamped < rec.Start)
            {
                hi = mid - 1;
            }
            else if (clamped > rec.End)
            {
                lo = mid + 1;
            }
            else
            {
                return mid;
            }
        }

        return MathHelper.Clamp(lo, 0, _lines.Count - 1);
    }

    private void UpdateCaretLineColumn(bool raiseEvent)
    {
        int nextLine = FindLineForIndex(_caretIndex);
        int nextCol = Math.Max(0, _caretIndex - _lines[nextLine].Start);
        bool changed = nextLine != _caretLine || nextCol != _caretColumn;
        _caretLine = nextLine;
        _caretColumn = nextCol;
        if (raiseEvent && changed)
            CaretMoved?.Invoke(_caretLine, _caretColumn);
    }

    private void MoveCaretTo(int index, bool extend)
    {
        int clamped = MathHelper.Clamp(index, 0, _text.Length);
        if (extend)
        {
            Selection = _selection.ExtendTo(clamped);
        }
        else
        {
            _caretIndex = clamped;
            _selection = MacTextSelection.CaretAt(clamped);
            UpdateCaretLineColumn(raiseEvent: true);
            ResetCaretBlink();
            InvalidateVisual();
        }

        EnsureCaretVisible();
    }

    private void MoveCaretVertically(int lineDelta, bool extend)
    {
        if (_preferredColumn < 0)
            _preferredColumn = _caretColumn;

        int targetLine = MathHelper.Clamp(_caretLine + lineDelta, 0, _lines.Count - 1);
        int targetIndex;
        if (targetLine == _caretLine && lineDelta < 0)
        {
            targetIndex = 0;
        }
        else if (targetLine == _caretLine && lineDelta > 0)
        {
            targetIndex = _text.Length;
        }
        else
        {
            LineRecord targetRec = _lines[targetLine];
            int targetCol = Math.Min(_preferredColumn, targetRec.Length);
            targetIndex = targetRec.Start + targetCol;
            if (targetIndex > targetRec.Start && targetIndex < targetRec.End)
            {
                int prevStart = MacGraphemeCluster.GetPreviousClusterStart(_text, targetIndex);
                int prevEnd = MacGraphemeCluster.GetNextClusterEnd(_text, prevStart);
                if (prevEnd > targetIndex)
                    targetIndex = prevStart;
            }
        }

        MoveCaretTo(targetIndex, extend);
    }

    private int HitTestCharacterIndex(MacPoint point)
    {
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        MacRect viewport = GetCodeViewportRect(gutterW);

        float relY = point.Y - viewport.Y + _scrollOffsetY;
        int lineIdx = MathHelper.Clamp((int)Math.Floor(relY / lineHeight), 0, _lines.Count - 1);
        LineRecord rec = _lines[lineIdx];
        if (rec.Length == 0)
            return rec.Start;

        string lineText = _text.Substring(rec.Start, rec.Length);
        float localX = point.X - viewport.X;
        MacTextStyle style = BuildCodeTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
        int col = MacTextMetrics.HitTestCaretIndex(lineText, localX, style);
        return rec.Start + col;
    }

    private void CommitEdit(string nextText, int newCaret)
    {
        ClearImeCompositionState();
        string normalized = MacInputHelpers.NormalizeLineEndings(nextText);
        if (string.Equals(_text, normalized, StringComparison.Ordinal))
        {
            CaretIndex = newCaret;
            return;
        }

        _undoStack.Push(new CodeSnapshot(_text, _caretIndex));
        _text = normalized;
        RebuildLineIndex();
        _caretIndex = MathHelper.Clamp(newCaret, 0, _text.Length);
        _selection = MacTextSelection.CaretAt(_caretIndex);
        _preferredColumn = -1;
        UpdateCaretLineColumn(raiseEvent: true);
        SyncScrollMetrics();
        EnsureCaretVisible();
        ResetCaretBlink();
        InvalidateVisual();
        TextChanged?.Invoke(_text);
    }

    private void ApplySnapshot(CodeSnapshot snapshot)
    {
        ClearImeCompositionState();
        _text = MacInputHelpers.NormalizeLineEndings(snapshot.Text);
        RebuildLineIndex();
        _caretIndex = MathHelper.Clamp(snapshot.CaretIndex, 0, _text.Length);
        _selection = MacTextSelection.CaretAt(_caretIndex);
        _preferredColumn = -1;
        UpdateCaretLineColumn(raiseEvent: true);
        SyncScrollMetrics();
        EnsureCaretVisible();
        ResetCaretBlink();
        InvalidateVisual();
        TextChanged?.Invoke(_text);
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private string ResolveFontFamily() =>
        string.IsNullOrWhiteSpace(_fontFamily) ? DefaultMonospaceFontFamily : _fontFamily!;

    private MacTextStyle BuildCodeTextStyle(MacTheme theme, MacColor color) =>
        new(
            ResolveFontFamily(),
            _fontSize,
            MacFontWeight.Regular,
            LetterSpacing: 0f,
            LineHeight: ResolveLineHeight(),
            Color: ApplyElementOpacity(color),
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.None,
            WordWrap: false)
        {
            OpenTypeFeatures = _enableLigatures ? "liga,calt" : "-liga,-calt"
        };

    private float ResolveLineHeight() => (float)Math.Ceiling(_fontSize * 1.52f);

    private float GetGutterWidth()
    {
        if (!_showLineNumbers)
            return 0f;

        int lines = Math.Max(1, _lines.Count);
        int digits = lines < 10 ? 2 : (int)Math.Floor(Math.Log10(lines)) + 1;
        return Math.Max(38f, digits * (_fontSize * 0.64f) + 18f);
    }

    private MacRect GetCodeViewportRect(float gutterWidth)
    {
        float left = Bounds.X + gutterWidth + HorizontalPadding;
        float right = Bounds.Right - HorizontalPadding - (_scrollBar.CanScroll ? 8f : 0f);
        float top = Bounds.Y + VerticalPadding;
        float bottom = Bounds.Bottom - VerticalPadding;
        return new MacRect(left, top, Math.Max(0f, right - left), Math.Max(0f, bottom - top));
    }

    private float GetViewportHeightFallback()
    {
        if (!Bounds.IsEmpty)
            return Math.Max(ResolveLineHeight(), Bounds.Height - VerticalPadding * 2f);

        float fallbackH = Height ?? 240f;
        return Math.Max(ResolveLineHeight(), fallbackH - VerticalPadding * 2f);
    }

    private int ComputeVisibleLineCount() =>
        Math.Max(1, (int)Math.Floor(GetViewportHeightFallback() / ResolveLineHeight()));

    private float ComputeMaxScrollOffsetY()
    {
        float extent = Math.Max(ResolveLineHeight(), _lines.Count * ResolveLineHeight());
        return Math.Max(0f, extent - GetViewportHeightFallback());
    }

    private void SyncScrollMetrics() =>
        SyncScrollMetrics(GetViewportHeightFallback(), ResolveLineHeight());

    private void SyncScrollMetrics(float viewportHeight, float lineHeight)
    {
        float extentH = Math.Max(lineHeight, _lines.Count * lineHeight);
        float maxScroll = Math.Max(0f, extentH - viewportHeight);
        float clampedOffset = MathHelper.Clamp(_scrollOffsetY, 0f, maxScroll);
        _scrollOffsetY = clampedOffset;

        _syncingScrollBar = true;
        try
        {
            _scrollBar.ViewportSize = viewportHeight;
            _scrollBar.ExtentSize = extentH;
            _scrollBar.Offset = clampedOffset;
            _scrollBar.IsHitTestVisible = _scrollBar.CanScroll;
        }
        finally
        {
            _syncingScrollBar = false;
        }
    }

    private void EnsureCaretVisible()
    {
        if (Bounds.IsEmpty)
            return;

        float viewportH = Math.Max(0f, Bounds.Height - VerticalPadding * 2f);
        if (viewportH <= 0f)
            return;

        float lineHeight = ResolveLineHeight();
        float lineTop = _caretLine * lineHeight;
        float lineBottom = lineTop + lineHeight;

        if (lineTop < _scrollOffsetY)
            ScrollOffsetY = lineTop;
        else if (lineBottom > _scrollOffsetY + viewportH)
            ScrollOffsetY = lineBottom - viewportH;
    }

    private void OnScrollBarOffsetChanged(float offset)
    {
        if (_syncingScrollBar)
            return;

        _scrollOffsetY = MathHelper.Clamp(offset, 0f, ComputeMaxScrollOffsetY());
        InvalidateVisual();
    }

    private void ClearImeCompositionState()
    {
        _imeCompositionText = string.Empty;
        _imeCursorIndex = 0;
    }

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    private static float MeasurePrefix(IMacCanvas canvas, string line, int charCount, MacTextStyle baseStyle)
    {
        if (string.IsNullOrEmpty(line) || charCount <= 0)
            return 0f;

        int safe = Math.Min(charCount, line.Length);
        return MeasureSegment(canvas, line.Substring(0, safe), baseStyle);
    }

    private static float MeasureSegment(IMacCanvas canvas, string text, MacTextStyle baseStyle)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;

        return Math.Max(0f, canvas.MeasureText(text, baseStyle).Width);
    }

    private static bool IsAllSpaces(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != ' ' && text[i] != '\t')
                return false;
        }
        return true;
    }

    private static bool IsBracketChar(char c) =>
        c == '(' || c == ')' || c == '{' || c == '}' || c == '[' || c == ']';

    private static bool TryGetClosingBracket(char open, out char close)
    {
        switch (open)
        {
            case '(': close = ')'; return true;
            case '{': close = '}'; return true;
            case '[': close = ']'; return true;
            default: close = '\0'; return false;
        }
    }

    private static bool TryGetOpeningBracket(char close, out char open)
    {
        switch (close)
        {
            case ')': open = '('; return true;
            case '}': open = '{'; return true;
            case ']': open = '['; return true;
            default: open = '\0'; return false;
        }
    }

    private enum WordClusterClass
    {
        Newline = 0,
        Whitespace = 1,
        Word = 2,
        Punctuation = 3
    }

    private static WordClusterClass ClassifyCluster(string text, int clusterStart)
    {
        char c = text[clusterStart];
        if (c == '\n' || c == '\r')
            return WordClusterClass.Newline;

        if (c == '_')
            return WordClusterClass.Word;

        if (!char.IsSurrogate(c))
        {
            if (char.IsWhiteSpace(c))
                return WordClusterClass.Whitespace;
            if (char.IsLetterOrDigit(c))
                return WordClusterClass.Word;
            return WordClusterClass.Punctuation;
        }

        UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(text, clusterStart);
        return cat switch
        {
            UnicodeCategory.UppercaseLetter or
            UnicodeCategory.LowercaseLetter or
            UnicodeCategory.TitlecaseLetter or
            UnicodeCategory.ModifierLetter or
            UnicodeCategory.OtherLetter or
            UnicodeCategory.DecimalDigitNumber or
            UnicodeCategory.LetterNumber or
            UnicodeCategory.OtherNumber => WordClusterClass.Word,
            UnicodeCategory.SpaceSeparator or
            UnicodeCategory.LineSeparator or
            UnicodeCategory.ParagraphSeparator => WordClusterClass.Whitespace,
            _ => WordClusterClass.Punctuation
        };
    }

    private static int StepPreviousWord(string text, int index)
    {
        if (string.IsNullOrEmpty(text) || index <= 0)
            return 0;

        int pos = Math.Min(index, text.Length);
        int prev = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
        if (prev >= pos)
            return 0;

        WordClusterClass firstClass = ClassifyCluster(text, prev);
        if (firstClass == WordClusterClass.Newline)
            return prev;

        pos = prev;

        if (firstClass == WordClusterClass.Whitespace)
        {
            while (pos > 0)
            {
                int nextPrev = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
                if (nextPrev >= pos)
                    break;

                WordClusterClass cls = ClassifyCluster(text, nextPrev);
                if (cls == WordClusterClass.Newline)
                    return pos;
                if (cls != WordClusterClass.Whitespace)
                    break;

                pos = nextPrev;
            }

            if (pos == 0)
                return 0;

            int tokenStart = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
            if (tokenStart >= pos)
                return pos;

            firstClass = ClassifyCluster(text, tokenStart);
            if (firstClass == WordClusterClass.Newline)
                return pos;

            pos = tokenStart;
        }

        while (pos > 0)
        {
            int nextPrev = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
            if (nextPrev >= pos)
                break;

            if (ClassifyCluster(text, nextPrev) != firstClass)
                break;

            pos = nextPrev;
        }

        return pos;
    }

    private static int StepNextWord(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        int len = text.Length;
        if (index >= len)
            return len;

        int pos = Math.Max(0, index);
        WordClusterClass firstClass = ClassifyCluster(text, pos);
        int next = MacGraphemeCluster.GetNextClusterEnd(text, pos);
        if (next <= pos)
            return len;

        if (firstClass == WordClusterClass.Newline)
            return next;

        pos = next;

        if (firstClass == WordClusterClass.Whitespace)
        {
            while (pos < len)
            {
                WordClusterClass cls = ClassifyCluster(text, pos);
                if (cls == WordClusterClass.Newline)
                    return pos;
                if (cls != WordClusterClass.Whitespace)
                    break;

                int afterWs = MacGraphemeCluster.GetNextClusterEnd(text, pos);
                if (afterWs <= pos)
                    return len;
                pos = afterWs;
            }

            if (pos >= len)
                return len;

            firstClass = ClassifyCluster(text, pos);
            if (firstClass == WordClusterClass.Newline)
                return pos;

            int tokenEnd = MacGraphemeCluster.GetNextClusterEnd(text, pos);
            if (tokenEnd <= pos)
                return len;
            pos = tokenEnd;
        }

        while (pos < len)
        {
            if (ClassifyCluster(text, pos) != firstClass)
                break;

            int after = MacGraphemeCluster.GetNextClusterEnd(text, pos);
            if (after <= pos)
                return len;
            pos = after;
        }

        return pos;
    }

    private readonly record struct LineRecord(int Start, int Length, bool StartsInMultiLineState)
    {
        public int End => Start + Length;
    }

    private readonly record struct CodeSnapshot(string Text, int CaretIndex);
}
